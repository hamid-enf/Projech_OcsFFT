// =====================================================================
// ENF OcsFFT — Core / Devices / SimulationBackend.cs
// ---------------------------------------------------------------------------
// Epoch 2.1: the reference IAcquisitionDevice — synthetic channels over
// the Core SignalGenerator (deterministic per seed), chunked into frames
// by a worker thread. This is what the scope runs on today, behind the
// official border; it also proves the interface end to end with zero
// hardware. FramesPerSecond 0 = as fast as possible (the self-test mode).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Devices
{
    public sealed class SimulationBackend : IAcquisitionDevice
    {
        private readonly DeviceCapabilities _caps;
        private readonly Dictionary<string, ISampleSource> _sources;
        private readonly int _samplesPerFrame;
        private readonly double _framesPerSecond;
        private readonly object _gate = new object();
        private Thread _thread;
        private bool _stopRequested;
        private DeviceState _state = DeviceState.Disconnected;
        private AcquisitionRequest _request;

        /// <summary>Builds a simulation device. Channels and sources must
        /// describe the same channel ids (sources generate RAW volts; the
        /// channel profile converts to engineering units).</summary>
        public SimulationBackend(DeviceCapabilities caps,
            Dictionary<string, ISampleSource> sources,
            int samplesPerFrame, double framesPerSecond)
        {
            if (caps == null) throw new ArgumentNullException("caps");
            if (sources == null) throw new ArgumentNullException("sources");
            if (samplesPerFrame < 1)
            {
                throw new ArgumentOutOfRangeException("samplesPerFrame", "Need >= 1 sample per frame.");
            }
            if (framesPerSecond < 0)
            {
                throw new ArgumentOutOfRangeException("framesPerSecond", "Need >= 0 (0 = as fast as possible).");
            }
            foreach (DeviceChannel channel in caps.Channels)
            {
                if (channel == null || string.IsNullOrWhiteSpace(channel.Id))
                {
                    throw new ArgumentException("Every capability channel needs an id.");
                }
                if (channel.Digital)
                {
                    throw new ArgumentException("SimulationBackend has no digital sources (channel '"
                        + channel.Id + "') — use FileBackend for mixed-signal replay.");
                }
                if (!sources.ContainsKey(channel.Id))
                {
                    throw new ArgumentException("Analog channel '" + channel.Id + "' has no sample source.");
                }
            }
            _caps = caps;
            _sources = new Dictionary<string, ISampleSource>(sources);
            _samplesPerFrame = samplesPerFrame;
            _framesPerSecond = framesPerSecond;
        }

        public DeviceCapabilities Capabilities { get { return _caps; } }

        public DeviceState State
        {
            get { lock (_gate) { return _state; } }
        }

        public event EventHandler<DeviceDataEventArgs> DataAvailable;
        public event EventHandler<DeviceErrorEventArgs> Error;

        /// <summary>Never raised — the simulation is endless (the interface
        /// contract documents this). Subscriptions are accepted and never
        /// invoked: the honest encoding of "this source never completes"
        /// (and the compiler's never-used warning answered, not silenced).</summary>
        public event EventHandler Completed { add { } remove { } }

        public void Open()
        {
            lock (_gate)
            {
                if (_state != DeviceState.Disconnected)
                {
                    throw new InvalidOperationException("Open: the device is already open (" + _state + ").");
                }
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
            AcquisitionRequest request;
            lock (_gate)
            {
                if (_state != DeviceState.Armed)
                {
                    throw new InvalidOperationException("Start: configure a request first (state " + _state + ").");
                }
                request = _request;
                _stopRequested = false;
                _thread = new Thread(delegate() { RunLoop(request); });   // () list: unambiguous ThreadStart (catch #15)
                _thread.IsBackground = true;
                _thread.Name = "SimulationBackend";
                _state = DeviceState.Streaming;
            }
            _thread.Start();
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
            if (thread != null)
            {
                thread.Join();   // the worker is never blocking long: one frame at most
            }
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
                if (_state != DeviceState.Faulted) _state = DeviceState.Disconnected;
            }
        }

        public void Dispose()
        {
            Close();
        }

        private void RunLoop(AcquisitionRequest request)
        {
            long index = 0;
            int sleepMs = _framesPerSecond > 0
                ? (int)Math.Max(1.0, Math.Round(1000.0 / _framesPerSecond)) : 0;
            try
            {
                while (true)
                {
                    lock (_gate)
                    {
                        if (_stopRequested) return;
                    }
                    var frame = new DeviceFrame
                    {
                        FirstSampleIndex = index,
                        SampleRateHz = request.SampleRateHz
                    };
                    // R63 (S2-09): the lockstep law (EnfDevice's own) — the
                    // frame's length is the SHORTEST actual channel.
                    // ArbitrarySignal (finite, non-looping) returns SHORT
                    // chunks when its table runs out; the old index advanced
                    // by the REQUESTED length and the axis ran past the data
                    // (a 10-sample table at 4/frame claimed indexes
                    // 0,4,8,12 — a synthetic hole at 10..12, and the empty
                    // frames kept racing one frame per spin). The axis never
                    // advances past the data.
                    int frameLen = int.MaxValue;
                    foreach (ChannelRequest channelRequest in request.Channels)
                    {
                        DeviceChannel channel = _caps.FindChannel(channelRequest.ChannelId);
                        if (channel == null) continue;
                        if (channel.Digital) continue;   // the simulation has no digital sources
                        double[] raw = _sources[channel.Id].Generate(_samplesPerFrame);
                        var data = new DeviceChannelData
                        {
                            ChannelId = channel.Id,
                            Unit = channel.Profile != null ? channel.Profile.Unit : "V"
                        };
                        if (channel.Profile != null && (channel.Profile.Slope != 1.0 || channel.Profile.Offset != 0.0))
                        {
                            var scaled = new double[raw.Length];
                            for (int i = 0; i < raw.Length; i++)
                            {
                                scaled[i] = channel.Profile.ToEngineering(raw[i]);
                            }
                            data.Analog = scaled;
                        }
                        else
                        {
                            data.Analog = raw;
                        }
                        if (data.Analog.Length < frameLen) frameLen = data.Analog.Length;
                        frame.Channels.Add(data);
                    }
                    if (frameLen == int.MaxValue) frameLen = 0;   // no channel contributed — no axis progress
                    index += frameLen;
                    EventHandler<DeviceDataEventArgs> handler = DataAvailable;
                    if (handler != null) handler(this, new DeviceDataEventArgs(frame));
                    if (sleepMs > 0) Thread.Sleep(sleepMs);
                }
            }
            catch (Exception ex)
            {
                lock (_gate)
                {
                    _state = DeviceState.Faulted;
                }
                EventHandler<DeviceErrorEventArgs> handler = Error;
                if (handler != null) handler(this, new DeviceErrorEventArgs("Simulation failed: " + ex.Message, ex));
            }
        }
    }
}
