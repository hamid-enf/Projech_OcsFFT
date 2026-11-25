// =====================================================================
// ENF OcsFFT — Transport / WireDevice.cs
// ---------------------------------------------------------------------------
// Epoch 2.3 (R114): the near end of the wire — an IAcquisitionDevice over
// any ITransport. A read pump decodes FrameCodec frames, reassembles
// WireProtocol analog chunks and raises DataAvailable in index order.
//
// HONESTY ACCOUNTING (the no-silent-loss rule, wire edition):
//   * a MID-STREAM dropped or CRC-corrupted frame shows up as a GAP:
//     first-index accounting per channel -> GapCount / GapSamples say
//     exactly how many samples were lost, and the stream CONTINUES at
//     the right index (FirstSampleIndex jumps — consumers always know
//     where they are). A TAIL loss is NOT detectable this way — it is
//     indistinguishable from silence until a further frame or an end
//     marker arrives (v0 has no EOS frame; the 2.6 extension adds one,
//     and until then the far end's own counters are the truth);
//   * a duplicated frame is skipped whole (DuplicateFramesSkipped);
//   * R88 (S1-22/23/24): a restart is a FRESH ledger (Start clears the
//     expected indexes + the honesty counters); a channel is chosen by
//     its NAME (the requested-id set — any order, any subset); a
//     consumer's exception is the consumer's (the raise is isolated,
//     the pump lives) and Stop's Join is bounded (500 ms);
//   * FrameDecoder's own stats (frames/corrupt/dropped-bytes) are exposed.
// This is the CI-without-hardware rehearsal of the 2.6 H7 wire: the fault
// hooks of WireSource prove every one of these paths.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Streams;

namespace Enf.OcsFFT.Transport
{
    public sealed class WireDevice : IAcquisitionDevice
    {
        private readonly DeviceCapabilities _caps;
        private readonly ITransport _transport;
        private readonly object _gate = new object();
        private readonly FrameDecoder _decoder = new FrameDecoder();
        private readonly Dictionary<int, long> _expectedIndex = new Dictionary<int, long>();
        private Thread _pump;
        private bool _stopRequested;
        private DeviceState _state = DeviceState.Disconnected;
        private AcquisitionRequest _request;

        public WireDevice(DeviceCapabilities caps, ITransport transport)
        {
            if (caps == null) throw new ArgumentNullException("caps");
            if (transport == null) throw new ArgumentNullException("transport");
            _caps = caps;
            _transport = transport;
        }

        public DeviceCapabilities Capabilities { get { return _caps; } }
        public DeviceState State { get { lock (_gate) { return _state; } } }

        // ---- honesty accounting (atomic reads safe during streaming as well
        //      as after Stop/join — TR-05) ----
        private int _gapCount;
        private long _gapSamples;
        private int _duplicateFramesSkipped;

        public int CorruptFrames { get { return _decoder.CorruptFrames; } }
        public long DroppedBytes { get { return _decoder.DroppedBytes; } }
        public int GapCount { get { return System.Threading.Volatile.Read(ref _gapCount); } }
        public long GapSamples { get { return System.Threading.Interlocked.Read(ref _gapSamples); } }
        public int DuplicateFramesSkipped { get { return System.Threading.Volatile.Read(ref _duplicateFramesSkipped); } }

        public event EventHandler<DeviceDataEventArgs> DataAvailable;
        public event EventHandler<DeviceErrorEventArgs> Error;

        /// <summary>Never raised — a live wire has no end (the interface
        /// contract documents this; subscriptions are accepted and never
        /// invoked — the honest encoding, not a suppression).</summary>
        public event EventHandler Completed { add { } remove { } }

        public void Open()
        {
            lock (_gate)
            {
                if (_state != DeviceState.Disconnected)
                {
                    throw new InvalidOperationException("Open: the device is already open (" + _state + ").");
                }
            }
            _transport.Open();
            lock (_gate)
            {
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
            if (problem != null) throw new ArgumentException(problem);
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
                AcquisitionRequest request = _request;
                _stopRequested = false;
                // R88 (S1-22): a new run starts with a FRESH ledger. The
                // old shape kept the previous run's expected indexes, so
                // a device restarting from index 0 had 19 of 20 frames
                // counted DUPLICATES and the last one SEWN onto the
                // stale head (the time-compression lie). The honesty
                // counters reset with the run — per-run accounting,
                // EnfProtocol.Reset's own law.
                _expectedIndex.Clear();
                System.Threading.Interlocked.Exchange(ref _gapCount, 0);
                System.Threading.Interlocked.Exchange(ref _gapSamples, 0L);
                System.Threading.Interlocked.Exchange(ref _duplicateFramesSkipped, 0);
                _pump = new Thread(delegate() { PumpLoop(request); });   // () list: unambiguous ThreadStart (catch #15)
                _pump.IsBackground = true;
                _pump.Name = "WireDevice pump";
                _state = DeviceState.Streaming;
                _pump.Start();
            }
        }

        public void Stop()
        {
            Thread pump;
            lock (_gate)
            {
                if (_state != DeviceState.Streaming) return;   // documented no-op
                _stopRequested = true;
                pump = _pump;
            }
            if (pump != null)
            {
                // R88 (S1-24): bounded — a consumer blocked on the UI
                // thread (Dispatcher.Invoke) plus an unbounded Join here
                // was the classic deadlock: Stop ON the UI thread waited
                // for the pump while the pump waited for the UI thread.
                // 500 ms is EnfDevice's own number; a zombie pump is
                // background and exits once the invoke completes.
                pump.Join(500);
            }
            lock (_gate)
            {
                if (_state == DeviceState.Streaming) _state = DeviceState.Idle;
                _pump = null;
            }
        }

        public void Close()
        {
            Stop();
            lock (_gate)
            {
                _request = null;
                if (_state != DeviceState.Faulted) _state = DeviceState.Disconnected;
            }
            try
            {
                _transport.Close();
            }
            catch (Exception)
            {
                // closing a dead transport is not an error worth masking state over
            }
        }

        public void Dispose()
        {
            Close();
        }

        private void PumpLoop(AcquisitionRequest request)
        {
            // R88 (S1-23): a channel is chosen by its NAME, not its
            // position. The wire channel index is the CAPS order; the
            // old positional map (request.Channels[wireIndex]) only
            // worked when the request was a PREFIX of the caps order —
            // requesting CH2 alone on a CH1+CH2 wire wanted null for
            // wire 1 and NOTHING ever arrived. Validation guarantees
            // every requested id exists in caps, so the set is exact.
            var requestedIds = new HashSet<string>();
            foreach (ChannelRequest channelRequest in request.Channels)
            {
                requestedIds.Add(channelRequest.ChannelId);
            }
            var buffer = new byte[4096];
            int idlePolls = 0;   // R147/C-01: consecutive silent polls — the stall-expiry clock
            try
            {
                while (true)
                {
                    lock (_gate)
                    {
                        if (_stopRequested) return;
                    }
                    int available = _transport.BytesAvailable;
                    List<DecodedFrame> frames;
                    if (available <= 0)
                    {
                        Thread.Sleep(1);
                        idlePolls++;
                        // R147 (Report V3 C-01): a partial frame head on a
                        // silent wire is a fake-length stall — the decoder
                        // waits for payload bytes that may never come while
                        // real frames queue behind it. After ~100 idle
                        // polls (orders of magnitude past an atomic frame
                        // write, so never a slow-but-live sender), surrender
                        // one head byte; frames the re-drain completes ride
                        // the same path as Push's.
                        if (idlePolls < 100) continue;
                        idlePolls = 0;
                        frames = _decoder.ExpirePartial();
                    }
                    else
                    {
                        idlePolls = 0;
                        int read = _transport.Read(buffer, 0, Math.Min(available, buffer.Length));
                        if (read <= 0) continue;
                        frames = _decoder.Push(buffer, 0, read);
                    }
                    foreach (DecodedFrame frame in frames)
                    {
                        if (frame.Type != WireProtocol.FrameTypeAnalogChunk) continue;
                        int channelIndex;
                        long firstIndex;
                        double[] samples;
                        if (!WireProtocol.TryDecodeAnalogChunk(frame.Payload, out channelIndex, out firstIndex, out samples))
                        {
                            continue;   // malformed chunk: counted as corrupt by the decoder's CRC already
                        }
                        if (channelIndex < 0 || channelIndex >= _caps.Channels.Count) continue;
                        DeviceChannel channel = _caps.Channels[channelIndex];
                        if (!requestedIds.Contains(channel.Id)) continue;   // R88 (S1-23): the NAME decides

                        long expected;
                        if (!_expectedIndex.TryGetValue(channelIndex, out expected)) expected = 0;
                        if (firstIndex < expected)
                        {
                            System.Threading.Interlocked.Increment(ref _duplicateFramesSkipped);
                            continue;
                        }
                        if (firstIndex > expected)
                        {
                            System.Threading.Interlocked.Increment(ref _gapCount);
                            System.Threading.Interlocked.Add(ref _gapSamples, firstIndex - expected);
                        }
                        _expectedIndex[channelIndex] = firstIndex + samples.Length;

                        var data = new DeviceChannelData
                        {
                            ChannelId = channel.Id,
                            Unit = channel.Profile != null ? channel.Profile.Unit : "V",
                            Analog = samples
                        };
                        var deviceFrame = new DeviceFrame
                        {
                            FirstSampleIndex = firstIndex,
                            SampleRateHz = request.SampleRateHz,
                            Channels = { data }
                        };
                        EventHandler<DeviceDataEventArgs> handler = DataAvailable;
                        if (handler != null)
                        {
                            // R88 (S1-24): the consumer's exception is the
                            // consumer's — the raise is isolated (EnfDevice's
                            // own law at its DataAvailable raise), the
                            // failure is NAMED, and the pump LIVES (the old
                            // shape let one throwing handler fault the
                            // device as "Wire read failed" and kill the
                            // stream for every other consumer).
                            try { handler(this, new DeviceDataEventArgs(deviceFrame)); }
                            catch (Exception ex)
                            {
                                EventHandler<DeviceErrorEventArgs> errorHandler = Error;
                                if (errorHandler != null)
                                {
                                    errorHandler(this, new DeviceErrorEventArgs(
                                        "DataAvailable consumer failed: " + ex.Message, ex));
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                lock (_gate) { _state = DeviceState.Faulted; }
                EventHandler<DeviceErrorEventArgs> handler = Error;
                if (handler != null)
                {
                    handler(this, new DeviceErrorEventArgs("Wire read failed: " + ex.Message, ex));
                }
            }
        }

    }
}
