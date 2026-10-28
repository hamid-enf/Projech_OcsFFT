// =====================================================================
// ENF OcsFFT — Core / Devices / FileBackend.cs
// ---------------------------------------------------------------------------
// Epoch 2.1: file REPLAY as an IAcquisitionDevice — a .enfcap (v2 or v1)
// streams through the official border exactly like hardware would. This
// is the free-SKU on-ramp (A5): the whole analysis stack is device-blind,
// so replay exercises every instrument without any device at all.
//
// Capabilities are built FROM the file (channels, rates, units, lanes).
// The request may select a channel subset; the requested rate must match
// each channel's stored rate (the samples are never resampled).
// DeviceFrame cannot carry the saved loss, interruption or v1 provenance
// metadata. Known unsupported integrity is refused BEFORE opening the device,
// not replayed as if continuous. An absent report is not proof of continuity.
// Finite by nature: Completed fires after the last frame.
// =====================================================================

using System;
using System.Threading;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core.Devices
{
    public sealed class FileBackend : IAcquisitionDevice
    {
        private readonly string _path;
        private readonly object _gate = new object();
        private UnifiedCapture _capture;
        private DeviceCapabilities _caps;
        private DeviceState _state = DeviceState.Disconnected;
        private AcquisitionRequest _request;
        private Thread _thread;
        private bool _stopRequested;

        /// <summary>Samples per delivered frame (set before Start).</summary>
        public int SamplesPerFrame = 4096;

        /// <summary>R110 (S2-08): the faithful replay's BACKPRESSURE —
        /// a consumer-owned wait, checked between frames. Set it to a
        /// delegate that reports whether the CONSUMER's buffer is above
        /// its own high-water mark (e.g. a DeviceStreamSource tap's
        /// BufferedCount vs its capacity minus a frame); the replay then
        /// PACES itself in 5 ms slices instead of overflowing the
        /// consumer's bounded ring — this file's own header promises
        /// "replay is faithful, never resampled", and the promise broke
        /// under backpressure. The wait holds NO lock and re-checks the
        /// stop flag every slice, so Stop's Join can never deadlock;
        /// null (the default) keeps the old unpaced shape for
        /// eagerly-draining test consumers.</summary>
        public volatile Func<bool> WaitForRoom;

        public FileBackend(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            _path = path;
        }

        public DeviceCapabilities Capabilities
        {
            get { return _caps; }
        }

        public DeviceState State
        {
            get { lock (_gate) { return _state; } }
        }

        public event EventHandler<DeviceDataEventArgs> DataAvailable;
        public event EventHandler<DeviceErrorEventArgs> Error;
        public event EventHandler Completed;

        // This preflight is deliberately whole-file: an acquisition request
        // is mutable and a clean selected channel cannot safely stand in for
        // another group's unknown timing. Re-enable such subsets only after the
        // frame contract and consumers can carry per-channel integrity.
        private static void RequireReplayableIntegrity(UnifiedCapture capture)
        {
            if (capture.HasV1AnalogOrigin)
            {
                if (capture.V1HasReportedLoss)
                    throw new NotSupportedException("File replay cannot carry v1 analog gap metadata; keep the original capture.");
                if (capture.V1Interrupted || capture.V1Recovered)
                    throw new NotSupportedException("File replay cannot carry v1 interruption or recovery status; keep the original capture.");
                if (capture.V1Provenance != null)
                    throw new NotSupportedException("File replay cannot carry v1 acquisition provenance; keep the original capture.");
            }
            else if (capture.SourceParams != null && (capture.SourceParams.ContainsKey("gaps")
                || capture.SourceParams.ContainsKey("gaps_total_missing")
                || capture.SourceParams.ContainsKey("gaps_truncated")))
            {
                // V2/v3 define no analog owner for these v1-like keys, even
                // if a value looks empty. Never guess their domain or meaning.
                throw new NotSupportedException("File replay cannot assign unowned v2/v3 gap metadata to a channel; keep the original capture.");
            }
            foreach (DigitalGroup group in capture.Digital)
            {
                if (group.SegmentStarts != null && group.SegmentStarts.Length != 0)
                    throw new NotSupportedException("File replay cannot carry digital segment boundaries for group '"
                        + group.Name + "'; keep the original capture.");
            }
        }

        public void Open()
        {
            lock (_gate)
            {
                if (_state != DeviceState.Disconnected)
                {
                    throw new InvalidOperationException("Open: the device is already open (" + _state + ").");
                }
            }
            UnifiedCapture capture = CaptureFile.LoadUnified(_path);   // strict: throws on corruption
            RequireReplayableIntegrity(capture);   // reject before publishing capabilities or starting frames
            long totalSamples = 0;
            foreach (AnalogChannel channel in capture.Analog) totalSamples += channel.Samples.Length;
            foreach (DigitalGroup group in capture.Digital) totalSamples += group.Words.Length;
            var caps = new DeviceCapabilities
            {
                DeviceId = "file:" + System.IO.Path.GetFileName(_path),
                Model = "File replay (.enfcap)",
                IsReplayOnly = true,
                Firmware = "",
                MaxSampleRateHz = capture.PrimarySampleRateHz,
                MemorySamples = totalSamples,
                SupportsTrigger = false
            };
            foreach (AnalogChannel channel in capture.Analog)
            {
                caps.Channels.Add(new DeviceChannel
                {
                    Id = channel.Name,
                    Name = channel.Name,
                    Digital = false,
                    MinRateHz = channel.SampleRateHz,
                    MaxRateHz = channel.SampleRateHz,
                    Profile = new SensorProfile { SensorType = "replay", Unit = channel.Unit, Slope = 1.0 }
                });
            }
            foreach (DigitalGroup group in capture.Digital)
            {
                caps.Channels.Add(new DeviceChannel
                {
                    Id = group.Name,
                    Name = group.Name,
                    Digital = true,
                    LaneCount = group.LaneCount,
                    MinRateHz = group.SampleRateHz,
                    MaxRateHz = group.SampleRateHz
                });
            }
            lock (_gate)
            {
                _capture = capture;
                _caps = caps;
                _state = DeviceState.Idle;
            }
        }

        public void Configure(AcquisitionRequest request)
        {
            if (request == null) throw new ArgumentNullException("request");
            lock (_gate)
            {
                if (_state == DeviceState.Disconnected)
                {
                    throw new InvalidOperationException("Configure: open the device first.");
                }
                if (_state == DeviceState.Streaming)
                {
                    throw new InvalidOperationException("Configure: stop the running acquisition first.");
                }
            }
            string problem = request.Validate(_caps);
            if (problem != null)
            {
                throw new ArgumentException(problem);
            }
            lock (_gate)
            {
                _request = request;
                _state = DeviceState.Armed;
            }
        }

        public void Start()
        {
            lock (_gate)
            {
                if (_state != DeviceState.Armed)
                {
                    throw new InvalidOperationException("Start: configure a request first (state " + _state + ").");
                }
                if (SamplesPerFrame < 1)
                {
                    throw new InvalidOperationException("Start: SamplesPerFrame must be >= 1.");
                }
                _stopRequested = false;
                AcquisitionRequest request = _request;
                UnifiedCapture capture = _capture;
                int chunk = SamplesPerFrame;
                _thread = new Thread(delegate() { RunReplay(capture, request, chunk); });   // () list: unambiguous ThreadStart
                _thread.IsBackground = true;
                _thread.Name = "FileBackend replay";
                _state = DeviceState.Streaming;
                _thread.Start();
            }
        }

        public void Stop()
        {
            Thread thread;
            lock (_gate)
            {
                if (_state != DeviceState.Streaming) return;   // documented no-op
                _stopRequested = true;
                thread = _thread;
            }
            if (thread != null) thread.Join();
            lock (_gate)
            {
                if (_state == DeviceState.Streaming) _state = DeviceState.Idle;
                _thread = null;
            }
        }

        public void Close()
        {
            Stop();
            lock (_gate)
            {
                _request = null;
                _capture = null;
                if (_state != DeviceState.Faulted) _state = DeviceState.Disconnected;
            }
        }

        public void Dispose()
        {
            Close();
        }

        private void RunReplay(UnifiedCapture capture, AcquisitionRequest request, int chunk)
        {
            try
            {
                // Lockstep slicing: frame k carries [k*chunk .. min(count, (k+1)*chunk))
                // of EVERY requested channel (channels may differ in length — a
                // channel that ran out simply stops contributing frames).
                long frameIndex = 0;
                while (true)
                {
                    lock (_gate)
                    {
                        if (_stopRequested) return;
                    }
                    // R110 (S2-08): the paced replay — wait while the
                    // consumer's buffer is above ITS high-water mark
                    // (5 ms slices, stop re-checked every slice, no lock
                    // held in the wait)
                    while (true)
                    {
                        Func<bool> waitForRoom = WaitForRoom;
                        if (waitForRoom == null || !waitForRoom()) break;
                        lock (_gate)
                        {
                            if (_stopRequested) return;
                        }
                        Thread.Sleep(5);
                    }
                    long first = frameIndex * chunk;
                    bool any = false;
                    var frame = new DeviceFrame { FirstSampleIndex = first, SampleRateHz = request.SampleRateHz };
                    foreach (ChannelRequest channelRequest in request.Channels)
                    {
                        DeviceChannel channel = _caps.FindChannel(channelRequest.ChannelId);
                        if (channel == null) continue;
                        if (channel.Digital)
                        {
                            foreach (DigitalGroup group in capture.Digital)
                            {
                                if (group.Name != channel.Id) continue;
                                int count = group.Words.Length;
                                if (first >= count) break;
                                int length = (int)Math.Min(chunk, count - first);
                                var words = new uint[length];
                                Array.Copy(group.Words, first, words, 0, length);
                                frame.Channels.Add(new DeviceChannelData
                                {
                                    ChannelId = channel.Id,
                                    LaneCount = group.LaneCount,
                                    Digital = words
                                });
                                any = true;
                                break;
                            }
                        }
                        else
                        {
                            foreach (AnalogChannel analog in capture.Analog)
                            {
                                if (analog.Name != channel.Id) continue;
                                int count = analog.Samples.Length;
                                if (first >= count) break;
                                int length = (int)Math.Min(chunk, count - first);
                                var values = new double[length];
                                Array.Copy(analog.Samples, first, values, 0, length);
                                frame.Channels.Add(new DeviceChannelData
                                {
                                    ChannelId = channel.Id,
                                    Unit = channel.Profile != null ? channel.Profile.Unit : analog.Unit,
                                    Analog = values
                                });
                                any = true;
                                break;
                            }
                        }
                    }
                    if (!any)
                    {
                        // every requested channel is exhausted — replay complete
                        EventHandler completed = Completed;
                        if (completed != null) completed(this, EventArgs.Empty);
                        lock (_gate)
                        {
                            if (_state == DeviceState.Streaming) _state = DeviceState.Idle;
                        }
                        return;
                    }
                    frameIndex++;
                    EventHandler<DeviceDataEventArgs> handler = DataAvailable;
                    if (handler != null) handler(this, new DeviceDataEventArgs(frame));
                }
            }
            catch (Exception ex)
            {
                lock (_gate) { _state = DeviceState.Faulted; }
                EventHandler<DeviceErrorEventArgs> handler = Error;
                if (handler != null) handler(this, new DeviceErrorEventArgs("Replay failed: " + ex.Message, ex));
            }
        }
    }
}
