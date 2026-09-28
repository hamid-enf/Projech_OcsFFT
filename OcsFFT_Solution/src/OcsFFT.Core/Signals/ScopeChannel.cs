using System;

namespace Enf.OcsFFT.Core.Signals
{
    // ======================================================================
    // R235 — THE VERTICAL CHANNEL (the researched canon, part 1 of the gap
    // list: the per-channel conditioning every real scope's front end
    // carries and we lacked). The chain, in the analog order the canon
    // prescribes:
    //
    //   probe  ->  coupling  ->  BW limit  ->  invert
    //
    //   * PROBE 1X/10X/100X/1000X: the probe divides the tip voltage on
    //     its way to the BNC; the channel multiplies it back, so every
    //     readout (display, cursors, DMM, measurements, recorder) carries
    //     the TIP voltage: v = raw x attenuation.
    //   * COUPLING DC/AC/GND: DC passes everything; AC is the input
    //     capacitor — a first-order high-pass at the classic 10 Hz corner
    //     (the DC component drains away); GND grounds the front end: the
    //     stage outputs exactly 0 V while the cap drains (feeding it 0 —
    //     physically what the input switch does), so returning to AC has
    //     no recharge thump.
    //   * BW LIMIT 20 MHz: the classic front-end low-pass — a one-pole
    //     with the EXACT pole mapping a = 1 - e^(-2*pi*fc*dt) (DC passes
    //     exactly; -3 dB at the corner; HF folds away).
    //   * INVERT: negates the displayed (and measured) volts — LAST in
    //     the chain, exactly like the front-end amplifier's invert stage.
    //
    // Everything downstream of Process sees the CONDITIONED volts — the
    // acquisition modes, the chart, the cursors, the DMM, the measurements,
    // the recorder, the deep buffer, X-Y, persistence and the math engine:
    // exactly what a real scope shows after its front end.
    //
    // The engine is STATEFUL across chunks (the filter states are the
    // capacitor and the amplifier's memory) and processes IN PLACE with
    // ZERO allocation per call.
    // ======================================================================

    /// <summary>The input coupling switch: DC passes everything, AC blocks
    /// the DC component through the input capacitor (10 Hz corner), GND
    /// grounds the front end.</summary>
    public enum ChannelCoupling
    {
        DC = 0,
        AC = 1,
        GND = 2
    }

    /// <summary>One analog channel's front end: probe attenuation, input
    /// coupling, the 20 MHz bandwidth limiter and the invert stage, in the
    /// canon's analog order. Stateful and in-place.</summary>
    public sealed class ScopeChannel
    {
        /// <summary>The AC-coupling capacitor's corner — the classic
        /// front-end value (the DC component drains at 10 Hz).</summary>
        public const double AcCornerHz = 10.0;

        /// <summary>The bandwidth limiter's corner — the classic 20 MHz
        /// front-end filter.</summary>
        public const double BwLimitHz = 20e6;

        private double _probe = 1.0;                    // 1, 10, 100, 1000
        private ChannelCoupling _coupling = ChannelCoupling.DC;
        private bool _bwLimit;
        private bool _invert;
        private double _fs = 1.0;

        // the AC high-pass: y[n] = a * (y[n-1] + x[n] - x[n-1]),
        // a = e^(-2*pi*fc*dt) — the exact pole (the DC-blocker form)
        private double _hpfA = 1.0;
        private double _hpfY;
        private double _hpfPrevX;

        // the BW low-pass: y[n] = y[n-1] + a * (x[n] - y[n-1]),
        // a = 1 - e^(-2*pi*fc*dt) — the exact pole
        private double _lpfA;
        private double _lpfY;

        /// <summary>The probe attenuation factor (1, 10, 100, 1000).</summary>
        public double Probe { get { return _probe; } }

        /// <summary>The input coupling.</summary>
        public ChannelCoupling Coupling { get { return _coupling; } }

        /// <summary>The 20 MHz bandwidth limiter's state.</summary>
        public bool BwLimit { get { return _bwLimit; } }

        /// <summary>The invert stage's state.</summary>
        public bool Invert { get { return _invert; } }

        /// <summary>Set the channel's configuration. The filter STATES
        /// survive (the capacitor keeps its charge across a coupling
        /// change — the honest analog behavior).</summary>
        public void Configure(double probe, ChannelCoupling coupling, bool bwLimit, bool invert)
        {
            if (probe != 1.0 && probe != 10.0 && probe != 100.0 && probe != 1000.0)
            {
                throw new ArgumentOutOfRangeException("probe", "Probe attenuation must be 1, 10, 100 or 1000 (got " + probe + ").");
            }
            _probe = probe;
            _coupling = coupling;
            _bwLimit = bwLimit;
            _invert = invert;
        }

        /// <summary>Tell the channel its sample rate (the coefficients
        /// follow the rate; the states do not). Recomputes only on a real
        /// change — safe to call every tick.</summary>
        public void SetSampleRate(double sampleRateHz)
        {
            if (sampleRateHz <= 0.0) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (sampleRateHz == _fs) return;
            _fs = sampleRateHz;
            double dt = 1.0 / _fs;
            _hpfA = Math.Exp(-2.0 * Math.PI * AcCornerHz * dt);
            _lpfA = 1.0 - Math.Exp(-2.0 * Math.PI * BwLimitHz * dt);
        }

        /// <summary>Condition the chunk IN PLACE (the raw BNC volts become
        /// the conditioned channel volts) and return it. Zero allocation.
        /// An empty/null chunk passes through untouched.</summary>
        public double[] Process(double[] chunk)
        {
            if (chunk == null || chunk.Length == 0) return chunk;

            double probe = _probe;
            bool invert = _invert;
            for (int i = 0; i < chunk.Length; i++)
            {
                double v = chunk[i] * probe;                       // the probe recovers the tip voltage

                double coupled = 0.0;
                if (_coupling == ChannelCoupling.DC)
                {
                    coupled = v;
                }
                else if (_coupling == ChannelCoupling.AC)
                {
                    // the input capacitor: the DC component drains
                    _hpfY = _hpfA * (_hpfY + v - _hpfPrevX);
                    _hpfPrevX = v;
                    coupled = _hpfY;
                }
                else
                {
                    // GND: the front end is grounded — the stage outputs
                    // exactly 0 V while the capacitor drains (it is fed 0,
                    // which is what the input switch physically does)
                    _hpfY = _hpfA * (_hpfY + 0.0 - _hpfPrevX);
                    _hpfPrevX = 0.0;
                    coupled = 0.0;
                }

                if (_bwLimit)
                {
                    _lpfY += _lpfA * (coupled - _lpfY);
                    coupled = _lpfY;
                }

                chunk[i] = invert ? -coupled : coupled;             // the invert stage is LAST
            }
            return chunk;
        }

        /// <summary>Forget the filter states (a new run is a new
        /// experiment — the capacitor starts discharged).</summary>
        public void Reset()
        {
            _hpfY = 0.0;
            _hpfPrevX = 0.0;
            _lpfY = 0.0;
        }
    }
}
