// =====================================================================
// ENF OcsFFT — Core / Acquisition / PowerLabPlanarDevice.cs
// ---------------------------------------------------------------------------
// 2026-12-24 (1 MHz program, slice 1 — producer side only): the Power
// Lab bench feed as a first-class IPlanarAcquisitionDevice, so bench
// samples enter the SAME planar pipeline as the physical board
// (EnfDevice) and the simulated board (SimulatedEnfBoard) instead of
// the legacy side ring (R286 law: an internal engine is published
// through the ordinary session and everything downstream behaves
// exactly as it does against the real board).
//
// Deliberately narrow, and honest about it:
//   * Float64 codes with identity maps. Bench volts are exact here --
//     no full-scale/quantization/clipping decision exists yet, and an
//     invented one would silently corrupt peaks. Int16 quantization
//     (with a stated full-scale policy) is a later slice.
//   * Push-driven by the caller (the bench feed worker owns the
//     production clock). This device never invents samples, never
//     stretches a step, and has no paced background thread.
//   * Plane buffers are read synchronously during the
//     PlanarDataAvailable callback (the PlanarLiveSession copy law,
//     same as SyntheticCounterDevice's reusable planes) and may be
//     reused by the caller as soon as PushFrame returns.
//   * Lifecycle mirrors SyntheticCounterDevice. Start() begins a new
//     sample-index epoch at G=0, so a restart must pair with a new
//     PlanarLiveSession (the App feed service owns that pairing).
// =====================================================================

using System;
using System.Threading;
using Enf.OcsFFT.Core.Devices;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>
    /// Push-driven planar acquisition device fed by the Power Lab
    /// simulation engine's probe traces. One shared sample clock for
    /// all planes (lockstep), exactly like the hardware session.
    /// </summary>
    public sealed class PowerLabPlanarDevice : IPlanarAcquisitionDevice, IDeviceChannelClockDomains
    {
        /// <summary>Product session cap for v1 (owner decision,
        /// 2026-12-24): the bench output grid tops at 100 MS/s, which
        /// is 100 samples per 1 MHz period. The host planar pipeline
        /// itself is proven far above this (simulated-board benches);
        /// the cap belongs to the bench SESSION, not the pipeline.</summary>
        public const double MaxSessionRateHz = 100e6;

        private readonly object _gate = new object();
        private readonly object _emitGate = new object();
        private bool _emitting;
        private readonly object _sharedClockToken = new object();
        private readonly DeviceCapabilities _capabilities;
        private readonly int _channelCount;

        private DeviceState _state = DeviceState.Disconnected;
        private AcquisitionRequest _request;
        private string[] _channelIds;
        private ChannelLinearMap[] _maps;
        private long _nextSampleIndex;
        private long _publishedFrames;
        private long _publishedSamplesPerChannel;

        /// <summary>Planar-only device: the legacy non-planar channel is
        /// never raised (consumers subscribe to PlanarDataAvailable --
        /// PlanarLiveSession does). Empty accessors rather than a field
        /// event: a stored handler that is never invoked is exactly what
        /// CS0067 flags, and not storing it changes nothing observable.</summary>
        public event EventHandler<DeviceDataEventArgs> DataAvailable { add { } remove { } }

        public event EventHandler<PlanarFrameEventArgs> PlanarDataAvailable;

        /// <summary>Never raised: this push-driven device reports failures
        /// synchronously by throwing to the pusher (the feed service counts
        /// and logs them). There is no background thread that could fault
        /// silently, which is the case Error exists for.</summary>
        public event EventHandler<DeviceErrorEventArgs> Error { add { } remove { } }

        /// <summary>Never raised -- Completed means a finite acquisition
        /// delivered its last frame (file replay); the bench feed is live
        /// and unbounded. Same law as EnfDevice.Completed.</summary>
        public event EventHandler Completed { add { } remove { } }

        public PowerLabPlanarDevice(int channelCount)
        {
            if (channelCount < 1 || channelCount > 16)
                throw new ArgumentOutOfRangeException("channelCount");
            _channelCount = channelCount;
            _capabilities = new DeviceCapabilities
            {
                DeviceId = "POWERLAB-PLANAR",
                Model = "ENF Power Lab bench planar feed",
                MaxSampleRateHz = MaxSessionRateHz,
                SupportsTrigger = false,
                // No physical link is modeled; zero means unspecified here.
                LinkBudgetBytesPerSecond = 0L
            };
            for (int ch = 1; ch <= channelCount; ch++)
            {
                string id = "CH" + ch.ToString(System.Globalization.CultureInfo.InvariantCulture);
                _capabilities.Channels.Add(new DeviceChannel
                {
                    Id = id,
                    Name = id,
                    Digital = false,
                    MinRateHz = 1.0,
                    MaxRateHz = MaxSessionRateHz,
                    Profile = SensorProfile.Volts()
                });
            }
        }

        public DeviceCapabilities Capabilities { get { return _capabilities; } }
        public DeviceState State { get { lock (_gate) { return _state; } } }
        public bool SupportsPlanarFrames { get { return true; } }

        public long NextSampleIndex
        {
            get { lock (_gate) { return _nextSampleIndex; } }
        }

        public long PublishedFrames
        {
            get { lock (_gate) { return _publishedFrames; } }
        }

        /// <summary>Samples pushed per channel since Start (all planes
        /// are lockstep, so one number describes every plane).</summary>
        public long PublishedSamplesPerChannel
        {
            get { lock (_gate) { return _publishedSamplesPerChannel; } }
        }

        public object ClockIdentityForChannel(string channelId)
        {
            // Every plane of a PushFrame group shares the one bench
            // sample clock G by construction (see PushFrameCore).
            return _sharedClockToken;
        }

        public void Open()
        {
            lock (_gate)
            {
                if (_state != DeviceState.Disconnected)
                {
                    throw new InvalidOperationException("PowerLabPlanarDevice is already open.");
                }
                _state = DeviceState.Idle;
            }
        }

        public void Configure(AcquisitionRequest request)
        {
            if (request == null) throw new ArgumentNullException("request");
            string err = request.Validate(_capabilities);
            if (err != null) throw new ArgumentException(err, "request");
            lock (_gate)
            {
                if (_state != DeviceState.Idle && _state != DeviceState.Armed)
                {
                    throw new InvalidOperationException("Configure requires Idle or Armed state.");
                }
                _request = request;
                int chCount = request.Channels.Count;
                _channelIds = new string[chCount];
                _maps = new ChannelLinearMap[chCount];
                for (int c = 0; c < chCount; c++)
                {
                    _channelIds[c] = request.Channels[c].ChannelId;
                    // Float64 identity: stored code == engineering volts.
                    _maps[c] = ChannelLinearMap.Identity(64);
                }
                _state = DeviceState.Armed;
            }
        }

        public void Start()
        {
            lock (_gate)
            {
                if (_state != DeviceState.Armed)
                    throw new InvalidOperationException("Start requires Armed state.");
                _nextSampleIndex = 0L;
                _publishedFrames = 0L;
                _publishedSamplesPerChannel = 0L;
                _state = DeviceState.Streaming;
            }
        }

        public void Stop()
        {
            lock (_emitGate)
            {
                if (_emitting)
                    throw new InvalidOperationException("Stop from a synchronous PushFrame callback is not supported.");
                lock (_gate)
                {
                    if (_state == DeviceState.Streaming) _state = DeviceState.Idle;
                }
            }
        }

        public void Close()
        {
            Stop();
            lock (_gate)
            {
                if (_state == DeviceState.Streaming)
                    throw new InvalidOperationException("The bench feed has not retired.");
                _state = DeviceState.Disconnected;
            }
        }

        public void Dispose()
        {
            Close();
        }

        /// <summary>
        /// Publish one lockstep group of synchronized volts planes.
        /// Planes are read synchronously by PlanarDataAvailable
        /// subscribers (the session copies them into its store) and
        /// may be reused by the caller after this method returns.
        /// sampleCount is the valid prefix length of every plane.
        /// </summary>
        public void PushFrame(double[][] float64Planes, int sampleCount)
        {
            if (sampleCount <= 0) return;
            lock (_emitGate)
            {
                if (_emitting)
                    throw new InvalidOperationException("Reentrant PushFrame is not supported.");
                _emitting = true;
                try { PushFrameCore(float64Planes, sampleCount); }
                finally { _emitting = false; }
            }
        }

        private void PushFrameCore(double[][] float64Planes, int sampleCount)
        {
            if (float64Planes == null) throw new ArgumentNullException("float64Planes");
            long startG;
            string[] channelIds;
            ChannelLinearMap[] maps;
            double rateHz;
            lock (_gate)
            {
                if (_state != DeviceState.Streaming || _request == null)
                {
                    throw new InvalidOperationException("PushFrame requires Streaming state.");
                }
                if (float64Planes.Length != _channelCount || _channelIds == null
                    || float64Planes.Length != _channelIds.Length)
                {
                    throw new ArgumentException(
                        "Plane count must match the configured channel count.", "float64Planes");
                }
                for (int p = 0; p < float64Planes.Length; p++)
                {
                    if (float64Planes[p] == null || float64Planes[p].Length < sampleCount)
                    {
                        throw new ArgumentException(
                            "Plane " + p + " is null or shorter than sampleCount.", "float64Planes");
                    }
                }
                startG = _nextSampleIndex;
                if (startG > long.MaxValue - sampleCount)
                    throw new InvalidOperationException("Bench sample index would overflow Int64.");
                _nextSampleIndex += sampleCount;
                _publishedFrames++;
                _publishedSamplesPerChannel += sampleCount;
                channelIds = _channelIds;
                maps = _maps;
                rateHz = _request.SampleRateHz;
            }

            EventHandler<PlanarFrameEventArgs> planarHandlers = PlanarDataAvailable;
            if (planarHandlers != null)
            {
                PlanarFrameGroup grp = new PlanarFrameGroup
                {
                    FirstSampleIndex = startG,
                    SampleCount = sampleCount,
                    SampleRateHz = rateHz,
                    SampleIndexEstimated = false,
                    Format = SampleCodeFormat.Float64,
                    ChannelIds = channelIds,
                    LinearMaps = maps,
                    Float64Planes = float64Planes
                };
                planarHandlers(this, new PlanarFrameEventArgs(grp));
            }
        }
    }
}
