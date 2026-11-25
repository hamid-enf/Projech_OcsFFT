using System;
using System.Diagnostics;
using System.Threading;
using Enf.OcsFFT.Core.Devices;

namespace Enf.OcsFFT.Core.Acquisition
{
    public enum SyntheticWaveformKind
    {
        MonotonicCounter = 0,
        Sine = 1,
        Square = 2
    }

    /// <summary>
    /// Hardware-independent synthetic high-speed &amp; ultra-low-speed acquisition device
    /// implementing IPlanarAcquisitionDevice, IAcquisitionDevice, and IDeviceChannelClockDomains.
    ///
    /// Accepts finite nominal rates from 1 S/s upward without a product-specific
    /// GS/s ceiling. A configured rate is not a real-time throughput guarantee:
    /// the paced generator can fall behind, and bursts run at host memory speed.
    /// It provides deterministic counters, wire-gap injection and synthetic waveforms.
    /// </summary>
    public sealed class SyntheticCounterDevice : IPlanarAcquisitionDevice, IDeviceChannelClockDomains
    {
        private readonly object _gate = new object();
        private readonly object _emitGate = new object();
        private bool _emitting;
        private readonly object _sharedClockToken = new object();
        private readonly DeviceCapabilities _capabilities;
        private readonly SampleCodeFormat _format;
        private readonly SyntheticWaveformKind _waveform;
        private readonly bool _pacedBackgroundThread;

        private DeviceState _state = DeviceState.Disconnected;
        private AcquisitionRequest _request;
        private Thread _worker;
        private volatile bool _stopRequested;
        private long _nextSampleIndex;
        private double _pacedBacklogSamples;
        private Exception _lastFault;
        private double _signalFrequencyHz = 1000.0;
        private double _amplitudeVolts = 1.0;
        private double _dcOffsetVolts;

        private sbyte[][] _reusableI8;
        private short[][] _reusableI16;
        private double[][] _reusableF64;
        private sbyte[][] _counterI8Cycle;
        private short[][] _counterI16Cycle;
        private ChannelLinearMap[] _maps;
        private string[] _channelIds;

        public event EventHandler<DeviceDataEventArgs> DataAvailable;
        public event EventHandler<PlanarFrameEventArgs> PlanarDataAvailable;
        public event EventHandler<DeviceErrorEventArgs> Error;
        public event EventHandler Completed;

        public SyntheticCounterDevice(
            SampleCodeFormat format,
            SyntheticWaveformKind waveform,
            bool pacedBackgroundThread)
        {
            _format = format;
            _waveform = waveform;
            _pacedBackgroundThread = pacedBackgroundThread;
            _capabilities = new DeviceCapabilities
            {
                DeviceId = "SYNTH-PLANAR-GS",
                Model = "ENF Synthetic Planar Acquisition Generator",
                MaxSampleRateHz = double.MaxValue,
                SupportsTrigger = false,
                // No physical link is modeled; zero means unspecified here.
                LinkBudgetBytesPerSecond = 0L
            };
            for (int ch = 1; ch <= 4; ch++)
            {
                _capabilities.Channels.Add(new DeviceChannel
                {
                    Id = "CH" + ch.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Name = "CH" + ch.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Digital = false,
                    MinRateHz = 1.0,
                    MaxRateHz = double.MaxValue,
                    Profile = SensorProfile.Volts()
                });
            }
        }

        public DeviceCapabilities Capabilities { get { return _capabilities; } }
        public DeviceState State { get { lock (_gate) { return _state; } } }
        public bool SupportsPlanarFrames { get { return true; } }

        public double SignalFrequencyHz
        {
            get { return _signalFrequencyHz; }
            set { if (value > 0.0) _signalFrequencyHz = value; }
        }

        public double AmplitudeVolts
        {
            get { return _amplitudeVolts; }
            set { if (value > 0.0) _amplitudeVolts = value; }
        }

        public double DcOffsetVolts
        {
            get { return _dcOffsetVolts; }
            set { _dcOffsetVolts = value; }
        }

        public long NextSampleIndex
        {
            get { lock (_gate) { return _nextSampleIndex; } }
        }

        /// <summary>Unemitted nominal samples per channel in paced mode. A growing
        /// value indicates that generation or its consumers cannot keep up.</summary>
        public double PacedBacklogSamples { get { return Volatile.Read(ref _pacedBacklogSamples); } }
        public Exception LastFault { get { return Volatile.Read(ref _lastFault); } }

        public object ClockIdentityForChannel(string channelId)
        {
            return _sharedClockToken;
        }

        public void Open()
        {
            lock (_gate)
            {
                if (_state != DeviceState.Disconnected)
                {
                    throw new InvalidOperationException("SyntheticCounterDevice is already open.");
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
                _counterI8Cycle = null;
                _counterI16Cycle = null;
                for (int c = 0; c < chCount; c++)
                {
                    _channelIds[c] = request.Channels[c].ChannelId;
                    if (_format == SampleCodeFormat.Int8)
                    {
                        ChannelLinearMap m = new ChannelLinearMap();
                        m.Slope = 1.65 / 128.0;
                        m.Intercept = 0.0;
                        m.IsValid = true;
                        m.ResolutionBits = 8;
                        m.Unit = "V";
                        _maps[c] = m;
                    }
                    else if (_format == SampleCodeFormat.Int16)
                    {
                        ChannelLinearMap m = new ChannelLinearMap();
                        m.Slope = 1.65 / 32768.0;
                        m.Intercept = 0.0;
                        m.IsValid = true;
                        m.ResolutionBits = 16;
                        m.Unit = "V";
                        _maps[c] = m;
                    }
                    else
                    {
                        _maps[c] = ChannelLinearMap.Identity(64);
                    }
                }
                _state = DeviceState.Armed;
            }
        }

        public void Start()
        {
            lock (_gate)
            {
                if (_state != DeviceState.Armed || _worker != null)
                    throw new InvalidOperationException("Start requires Armed state and a retired worker.");
                _nextSampleIndex = 0L;
                Volatile.Write(ref _pacedBacklogSamples, 0.0);
                Volatile.Write(ref _lastFault, null);
                _stopRequested = false;
                _state = DeviceState.Streaming;
                if (_pacedBackgroundThread)
                {
                    _worker = new Thread(PacedWorkerLoop);
                    _worker.IsBackground = true;
                    _worker.Name = "SyntheticCounterDevice.Paced";
                    try { _worker.Start(); }
                    catch { _worker = null; _state = DeviceState.Armed; throw; }
                }
            }
        }

        public void Stop()
        {
            Thread worker;
            lock (_gate)
            {
                if (_state != DeviceState.Streaming) return;
                _stopRequested = true;
                worker = _worker;
            }
            if (worker == Thread.CurrentThread) return; // worker finally owns the transition
            if (worker != null)
            {
                if (!worker.Join(2000))
                    throw new TimeoutException("Synthetic worker is still in a consumer callback; the run remains owned until it exits.");
                return; // worker finally retired it
            }
            // A manually pushed burst also borrows the reusable planes while
            // callbacks run. Never announce Idle before that borrower exits.
            lock (_emitGate)
            {
                if (_emitting) throw new InvalidOperationException("Stop from a synchronous burst callback is not supported.");
                lock (_gate) { if (_state == DeviceState.Streaming) _state = DeviceState.Idle; }
            }
        }

        public void Close()
        {
            Stop();
            lock (_gate)
            {
                if (_worker != null || _state == DeviceState.Streaming)
                    throw new InvalidOperationException("The synthetic worker has not retired.");
                _state = DeviceState.Disconnected;
            }
        }

        public void Dispose()
        {
            Close();
        }

        /// <summary>
        /// Advance the wire sample index without emitting samples, simulating a deterministic transport gap.
        /// </summary>
        public void InjectWireGap(long missingSamples)
        {
            if (missingSamples <= 0) return;
            lock (_gate)
            {
                if (_nextSampleIndex > long.MaxValue - missingSamples)
                    throw new InvalidOperationException("Synthetic sample index would overflow Int64.");
                _nextSampleIndex += missingSamples;
            }
        }

        /// <summary>
        /// Deterministic formula for MonotonicCounter mode so automated tests can verify every
        /// channel and every sample index across arbitrary wraps and gaps.
        /// </summary>
        public static sbyte ExpectedCounterInt8(long sampleIndex, int channelIndex)
        {
            return unchecked((sbyte)((sampleIndex + channelIndex * 37L) & 0xFF));
        }

        public static short ExpectedCounterInt16(long sampleIndex, int channelIndex)
        {
            return unchecked((short)((sampleIndex * 13L + channelIndex * 257L) & 0xFFFF));
        }

        /// <summary>
        /// Synchronously emit a burst of samples across all configured channels at full memory speed.
        /// </summary>
        public void PushBurst(int sampleCount)
        {
            if (sampleCount <= 0) return;
            lock (_emitGate)
            {
                if (_emitting) throw new InvalidOperationException("Reentrant synthetic emission is not supported.");
                _emitting = true;
                try { PushBurstCore(sampleCount); }
                finally { _emitting = false; }
            }
        }

        private void PushBurstCore(int sampleCount)
        {
            AcquisitionRequest req;
            long startG;
            string[] channelIds;
            ChannelLinearMap[] maps;

            lock (_gate)
            {
                if (_state != DeviceState.Streaming || _request == null)
                {
                    throw new InvalidOperationException("PushBurst requires Streaming state.");
                }
                req = _request;
                startG = _nextSampleIndex;
                if (startG > long.MaxValue - sampleCount)
                    throw new InvalidOperationException("Synthetic sample index would overflow Int64.");
                _nextSampleIndex += sampleCount;
                channelIds = _channelIds;
                maps = _maps;
                EnsureBuffersLocked(channelIds.Length, sampleCount);
                FillBuffersLocked(startG, sampleCount, req.SampleRateHz, channelIds.Length);
            }

            EmitCurrentBurst(req, startG, sampleCount, channelIds, maps);
        }

        /// <summary>
        /// Zero-generation fast replay of pre-filled buffers to benchmark pure downstream ingestion
        /// throughput (PlanarAcquisitionStore + SimdEnvelopePyramid) at multi-GS/s without trig overhead.
        /// </summary>
        public void PushPreparedRawBurst(int sampleCount, sbyte[][] i8Planes, short[][] i16Planes)
        {
            if (sampleCount <= 0) return;
            lock (_emitGate)
            {
                if (_emitting) throw new InvalidOperationException("Reentrant synthetic emission is not supported.");
                _emitting = true;
                try { PushPreparedRawBurstCore(sampleCount, i8Planes, i16Planes); }
                finally { _emitting = false; }
            }
        }

        private void PushPreparedRawBurstCore(int sampleCount, sbyte[][] i8Planes, short[][] i16Planes)
        {
            AcquisitionRequest req;
            long startG;
            string[] channelIds;
            ChannelLinearMap[] maps;
            lock (_gate)
            {
                if (_state != DeviceState.Streaming || _request == null)
                {
                    throw new InvalidOperationException("PushPreparedRawBurst requires Streaming state.");
                }
                req = _request;
                startG = _nextSampleIndex;
                if (startG > long.MaxValue - sampleCount)
                    throw new InvalidOperationException("Synthetic sample index would overflow Int64.");
                _nextSampleIndex += sampleCount;
                channelIds = _channelIds;
                maps = _maps;
            }

            EventHandler<PlanarFrameEventArgs> planarHandlers = PlanarDataAvailable;
            if (planarHandlers != null)
            {
                PlanarFrameGroup grp = new PlanarFrameGroup
                {
                    FirstSampleIndex = startG,
                    SampleCount = sampleCount,
                    SampleRateHz = req.SampleRateHz,
                    SampleIndexEstimated = false,
                    Format = _format,
                    ChannelIds = channelIds,
                    LinearMaps = maps,
                    Int8Planes = i8Planes,
                    Int16Planes = i16Planes
                };
                planarHandlers(this, new PlanarFrameEventArgs(grp));
            }
        }

        private void PacedWorkerLoop()
        {
            try { PacedWorkerBody(); }
            finally
            {
                lock (_gate)
                {
                    if (object.ReferenceEquals(_worker, Thread.CurrentThread))
                    {
                        _worker = null;
                        if (_state == DeviceState.Streaming) _state = DeviceState.Idle;
                    }
                }
            }
        }

        private void PacedWorkerBody()
        {
            long lastTicks = Stopwatch.GetTimestamp();
            double carrySamples = 0.0;

            while (!_stopRequested)
            {
                AcquisitionRequest req;
                lock (_gate)
                {
                    if (_state != DeviceState.Streaming || _request == null) return;
                    req = _request;
                }

                long nowTicks = Stopwatch.GetTimestamp();
                double dt = (nowTicks - lastTicks) / (double)Stopwatch.Frequency;
                lastTicks = nowTicks;
                if (dt < 0.0) dt = 0.0;

                try
                {
                    // Bound each burst without throwing away a long stall.
                    // If the floating-point debt itself overflows, stop and
                    // report it rather than emitting forever with infinite debt.
                    carrySamples = AccumulatePacedDebt(carrySamples, dt, req.SampleRateHz);
                    int emit = carrySamples >= 262144.0 ? 262144 : (int)Math.Floor(carrySamples);
                    if (emit > 0)
                    {
                        carrySamples -= emit;
                        Volatile.Write(ref _pacedBacklogSamples, carrySamples);
                        PushBurst(emit);
                    }
                    else
                    {
                        Thread.Sleep(5);
                    }
                }
                catch (Exception ex)
                {
                    Volatile.Write(ref _lastFault, ex);
                    EventHandler<DeviceErrorEventArgs> err = Error;
                    if (err != null)
                    {
                        try { err(this, new DeviceErrorEventArgs("SyntheticCounterDevice fault: " + ex.Message, ex)); }
                        catch (Exception) { /* the original fault remains observable */ }
                    }
                    return;
                }
            }
            EventHandler done = Completed;
            if (done != null && false) done(this, EventArgs.Empty); // keep event referenced cleanly
        }

        internal static double AccumulatePacedDebt(double carry, double elapsed, double rate)
        {
            double total = carry + elapsed * rate;
            if (double.IsInfinity(total) || double.IsNaN(total))
                throw new InvalidOperationException("Synthetic paced sample debt exceeded its numeric range.");
            return total;
        }

        private void EnsureBuffersLocked(int chCount, int sampleCount)
        {
            if (_format == SampleCodeFormat.Int8)
            {
                if (_reusableI8 == null || _reusableI8.Length != chCount || _reusableI8[0].Length < sampleCount)
                {
                    _reusableI8 = new sbyte[chCount][];
                    for (int c = 0; c < chCount; c++) _reusableI8[c] = new sbyte[sampleCount];
                }
            }
            else if (_format == SampleCodeFormat.Int16)
            {
                if (_reusableI16 == null || _reusableI16.Length != chCount || _reusableI16[0].Length < sampleCount)
                {
                    _reusableI16 = new short[chCount][];
                    for (int c = 0; c < chCount; c++) _reusableI16[c] = new short[sampleCount];
                }
            }
            else
            {
                if (_reusableF64 == null || _reusableF64.Length != chCount || _reusableF64[0].Length < sampleCount)
                {
                    _reusableF64 = new double[chCount][];
                    for (int c = 0; c < chCount; c++) _reusableF64[c] = new double[sampleCount];
                }
            }
        }

        // Integer counters repeat exactly with periods 2^8 and 2^16.
        // Array.Copy is a generation optimization, not a transport benchmark.
        private static void CopyCounterCycle<T>(T[] cycle, T[] destination, long start, int count)
        {
            int offset = (int)(start & (cycle.Length - 1));
            int written = 0;
            while (written < count)
            {
                int take = Math.Min(count - written, cycle.Length - offset);
                Array.Copy(cycle, offset, destination, written, take);
                written += take;
                offset = 0;
            }
        }

        private void FillBuffersLocked(long startG, int n, double fs, int chCount)
        {
            double twoPiFOverFs = 2.0 * Math.PI * _signalFrequencyHz / fs;
            for (int c = 0; c < chCount; c++)
            {
                double phaseShift = c * (Math.PI * 0.5); // 90 deg quadrature between CH1 and CH2
                if (_format == SampleCodeFormat.Int8)
                {
                    sbyte[] dst = _reusableI8[c];
                    ChannelLinearMap map = _maps[c];
                    double invSlope = 1.0 / map.Slope;
                    if (_waveform == SyntheticWaveformKind.MonotonicCounter)
                    {
                        if (_counterI8Cycle == null) _counterI8Cycle = new sbyte[chCount][];
                        if (_counterI8Cycle[c] == null)
                        {
                            // Repeating the 256-value cycle in a larger block
                            // avoids one Array.Copy per 256 samples.
                            _counterI8Cycle[c] = new sbyte[65536];
                            for (int i = 0; i < 65536; i++) _counterI8Cycle[c][i] = ExpectedCounterInt8(i, c);
                        }
                        CopyCounterCycle(_counterI8Cycle[c], dst, startG, n);
                    }
                    else
                    {
                        for (int i = 0; i < n; i++)
                        {
                            double ph = (startG + i) * twoPiFOverFs + phaseShift;
                            double s = _waveform == SyntheticWaveformKind.Square
                                ? (Math.Sin(ph) >= 0.0 ? 1.0 : -1.0)
                                : Math.Sin(ph);
                            double v = _dcOffsetVolts + _amplitudeVolts * s;
                            int code = (int)Math.Round((v - map.Intercept) * invSlope);
                            if (code < -128) code = -128;
                            if (code > 127) code = 127;
                            dst[i] = (sbyte)code;
                        }
                    }
                }
                else if (_format == SampleCodeFormat.Int16)
                {
                    short[] dst = _reusableI16[c];
                    ChannelLinearMap map = _maps[c];
                    double invSlope = 1.0 / map.Slope;
                    if (_waveform == SyntheticWaveformKind.MonotonicCounter)
                    {
                        if (_counterI16Cycle == null) _counterI16Cycle = new short[chCount][];
                        if (_counterI16Cycle[c] == null)
                        {
                            _counterI16Cycle[c] = new short[65536];
                            for (int i = 0; i < 65536; i++) _counterI16Cycle[c][i] = ExpectedCounterInt16(i, c);
                        }
                        CopyCounterCycle(_counterI16Cycle[c], dst, startG, n);
                    }
                    else
                    {
                        for (int i = 0; i < n; i++)
                        {
                            double ph = (startG + i) * twoPiFOverFs + phaseShift;
                            double s = _waveform == SyntheticWaveformKind.Square
                                ? (Math.Sin(ph) >= 0.0 ? 1.0 : -1.0)
                                : Math.Sin(ph);
                            double v = _dcOffsetVolts + _amplitudeVolts * s;
                            int code = (int)Math.Round((v - map.Intercept) * invSlope);
                            if (code < -32768) code = -32768;
                            if (code > 32767) code = 32767;
                            dst[i] = (short)code;
                        }
                    }
                }
                else
                {
                    double[] dst = _reusableF64[c];
                    if (_waveform == SyntheticWaveformKind.MonotonicCounter)
                    {
                        for (int i = 0; i < n; i++) dst[i] = (startG + i) + c * 0.25;
                    }
                    else
                    {
                        for (int i = 0; i < n; i++)
                        {
                            double ph = (startG + i) * twoPiFOverFs + phaseShift;
                            double s = _waveform == SyntheticWaveformKind.Square
                                ? (Math.Sin(ph) >= 0.0 ? 1.0 : -1.0)
                                : Math.Sin(ph);
                            dst[i] = _dcOffsetVolts + _amplitudeVolts * s;
                        }
                    }
                }
            }
        }

        private void EmitCurrentBurst(
            AcquisitionRequest req,
            long startG,
            int sampleCount,
            string[] channelIds,
            ChannelLinearMap[] maps)
        {
            EventHandler<PlanarFrameEventArgs> planarHandlers = PlanarDataAvailable;
            if (planarHandlers != null)
            {
                PlanarFrameGroup grp = new PlanarFrameGroup
                {
                    FirstSampleIndex = startG,
                    SampleCount = sampleCount,
                    SampleRateHz = req.SampleRateHz,
                    SampleIndexEstimated = false,
                    Format = _format,
                    ChannelIds = channelIds,
                    LinearMaps = maps,
                    Int8Planes = _reusableI8,
                    Int16Planes = _reusableI16,
                    Float64Planes = _reusableF64
                };
                planarHandlers(this, new PlanarFrameEventArgs(grp));
            }

            EventHandler<DeviceDataEventArgs> legacyHandlers = DataAvailable;
            if (legacyHandlers != null)
            {
                DeviceFrame frame = new DeviceFrame
                {
                    FirstSampleIndex = startG,
                    SampleIndexEstimated = false,
                    SampleRateHz = req.SampleRateHz
                };
                for (int c = 0; c < channelIds.Length; c++)
                {
                    double[] analog = new double[sampleCount];
                    ChannelLinearMap map = maps[c];
                    if (_format == SampleCodeFormat.Int8)
                    {
                        sbyte[] src = _reusableI8[c];
                        for (int i = 0; i < sampleCount; i++) analog[i] = map.MapValue(src[i]);
                    }
                    else if (_format == SampleCodeFormat.Int16)
                    {
                        short[] src = _reusableI16[c];
                        for (int i = 0; i < sampleCount; i++) analog[i] = map.MapValue(src[i]);
                    }
                    else
                    {
                        Array.Copy(_reusableF64[c], 0, analog, 0, sampleCount);
                    }
                    frame.Channels.Add(new DeviceChannelData
                    {
                        ChannelId = channelIds[c],
                        Unit = "V",
                        Analog = analog
                    });
                }
                legacyHandlers(this, new DeviceDataEventArgs(frame));
            }
        }

        private void RaiseCompletedIfAny()
        {
            EventHandler h = Completed;
            if (h != null) h(this, EventArgs.Empty);
        }
    }
}
