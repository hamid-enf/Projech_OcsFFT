using System;
using System.Globalization;   // GPT-F14: the provenance summary's numbers are culture-stable

namespace Enf.OcsFFT.Core.Signals
{
    // ======================================================================
    // R235 — THE VERTICAL CHANNEL (the researched canon, part 1 of the gap
    // list: the per-channel conditioning every real scope's front end
    // carries and we lacked). The chain, in the analog order the canon
    // prescribes:
    //
    //   (scale + offset)  ->  probe  ->  coupling  ->  BW limit  ->  invert
    //
    //   * SCALE + OFFSET (R267, his high-voltage front end: «سیگنال‌های
    //     ورودی ما حداکثر 1000 وولته … تقسیم ولتاژ بزنم و بعد حتی شیفت
    //     ولتاژی ایجاد کنم و بعد نمونه‌برداری کنم … ADC ما که نمی‌تونه
    //     منفی اندازه‌گیری کنه»): the EXTERNAL front end the signal
    //     crosses before the BNC — a divider and a bias. The channel
    //     recovers the true tip voltage: v = raw x probe x scale + offset
    //     (his 1000 V behind a /200 divider biased up for the unipolar
    //     ADC: scale 200, offset -330 V — entered at FULL double
    //     precision, the milli-amp and milli-volt digits included). The
    //     stage runs FIRST, before the scope's own coupling: it is the
    //     world outside the instrument, not a stage inside it.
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

    /// <summary>GPT-F14 (the report's provenance item): the immutable
    /// front-end state — what the channel's Process ACTUALLY applied to
    /// the data a consumer is about to judge. Built ONLY by
    /// SnapshotFrontEnd() (from the same private fields Process just
    /// walked — never a parallel truth recomputed from the UI) and
    /// latched at the FEED site, so the analyzers can name the volts
    /// they are reading. Applied=false means the feed bypassed the
    /// channel front end (RAW pin volts) — the RAW/pre-coupling phrase
    /// may only be DISPLAYED in that case; when coupling/probe/scale
    /// ran, the summary names them instead (the report's own display
    /// law). Remove DC stays a SEPARATE notion: it is optional analysis
    /// preprocessing, never ADC/coupling compensation and never proof
    /// of rawness.</summary>
    public sealed class ChannelFrontEndState
    {
        /// <summary>Did the channel front end run on this data?</summary>
        public readonly bool Applied;
        /// <summary>The coupling the stage applied (DC/AC/GND).</summary>
        public readonly ChannelCoupling Coupling;
        /// <summary>The probe attenuation the stage recovered (1/10/100/1000).</summary>
        public readonly double Probe;
        /// <summary>R267: the external divider/amplifier scale the stage recovered.</summary>
        public readonly double Scale;
        /// <summary>R267: the external bias the stage removed.</summary>
        public readonly double Offset;
        /// <summary>Was the 20 MHz bandwidth limiter in the chain?</summary>
        public readonly bool BwLimit;
        /// <summary>Was the invert stage in the chain?</summary>
        public readonly bool Invert;
        /// <summary>True when the chain is a numeric passthrough (DC, 1X,
        /// scale 1, offset 0, no BW limit, no invert) — the stage RAN and
        /// the volts equal the pin volts, but it is still NOT 'RAW': the
        /// stage is armed, and a config flip applies to the very next
        /// chunk (the RAW phrase stays reserved for !Applied).</summary>
        public readonly bool Passthrough;
        /// <summary>The honest one-line summary for a readout —
        /// "RAW, pre-coupling" when !Applied; otherwise the applied
        /// chain by name ("applied · AC · 10X · inverted", and the
        /// passthrough note when the chain is the identity).</summary>
        public readonly string Summary;
        /// <summary>R184: true when underlying ADC samples carry active metrology calibration.</summary>
        public bool Calibrated { get; private set; }
        /// <summary>R184: calibration provenance note ("Calibrated ..." vs "Uncalibrated (Vref nominal 3.3000 V)").</summary>
        public string CalibrationSummary { get; private set; }

        internal ChannelFrontEndState(bool applied, ChannelCoupling coupling, double probe, double scale, double offset, bool bwLimit, bool invert, double sampleRateHz)
        {
            Applied = applied;
            Coupling = coupling;
            Probe = probe;
            Scale = scale;
            Offset = offset;
            Calibrated = false;
            CalibrationSummary = "Uncalibrated (Vref nominal 3.3000 V)";
            BwLimit = bwLimit;
            Invert = invert;
            Passthrough = applied
                && coupling == ChannelCoupling.DC && probe == 1.0 && scale == 1.0
                && offset == 0.0 && !bwLimit && !invert;
            if (!applied)
            {
                Summary = "RAW, pre-coupling";
            }
            else if (Passthrough)
            {
                Summary = "applied · DC · 1X (a numeric passthrough — the volts are the pin volts)";
            }
            else
            {
                var sb = new System.Text.StringBuilder();
                sb.Append("applied · ");
                sb.Append(coupling == ChannelCoupling.AC ? "AC" : coupling == ChannelCoupling.GND ? "GND" : "DC");
                sb.Append(" · ").Append(probe.ToString("0.#", CultureInfo.InvariantCulture)).Append("X");
                if (scale != 1.0)
                {
                    sb.Append(" · x").Append(scale.ToString("0.###", CultureInfo.InvariantCulture));
                }
                if (offset != 0.0)
                {
                    sb.Append(" · offset ").Append(offset.ToString("0.###", CultureInfo.InvariantCulture)).Append(" V");
                }
                if (bwLimit)
                {
                    // R126 (A-06): the label must not claim a filter the
                    // rate cannot express -- below twice the corner the
                    // pole sits above Nyquist and the stage is a numeric
                    // passthrough (alpha ~ 1 at 1 MSa/s).
                    sb.Append(sampleRateHz >= 2.0 * ScopeChannel.BwLimitHz
                        ? " · BW 20 MHz"
                        : " · BW limit inactive (Nyquist below 20 MHz)");
                }
                if (invert) sb.Append(" · inverted");
                Summary = sb.ToString();
            }
        }

        internal ChannelFrontEndState WithCalibration(bool calibrated, string calibrationSummary)
        {
            Calibrated = calibrated;
            CalibrationSummary = string.IsNullOrEmpty(calibrationSummary)
                ? (calibrated ? "Calibrated" : "Uncalibrated (Vref nominal 3.3000 V)")
                : calibrationSummary;
            return this;
        }

        /// <summary>The not-applied verdict: a feed that genuinely
        /// bypassed the channel front end. The only state whose summary
        /// may be shown as RAW/pre-coupling (GPT-F14).</summary>
        public static ChannelFrontEndState Raw()
        {
            return new ChannelFrontEndState(false, ChannelCoupling.DC, 1.0, 1.0, 0.0, false, false, 0.0);
        }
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
        private double _scale = 1.0;                     // R267: the external divider/amplifier recovery (any positive factor)
        private double _offset;                          // R267: the external bias recovery (volts, full precision)
        private ChannelCoupling _coupling = ChannelCoupling.DC;
        private bool _bwLimit;
        private bool _invert;
        private double _fs = 1.0;
        private bool _isCalibrated;
        private string _calibrationLabel = "Uncalibrated (Vref nominal 3.3000 V)";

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

        /// <summary>R267: the external front end's scale (the divider /
        /// amplifier recovery factor, arbitrary positive — the probe
        /// family's continuous sibling).</summary>
        public double Scale { get { return _scale; } }

        /// <summary>R269 (his external front end meets the trigger): the
        /// INVERSE of the linear stage — the raw PIN volts that display as
        /// v. The trigger comparator sits on the RAW stream (before the
        /// front end — the hardware's own comparator position), while the
        /// level box speaks DISPLAYED volts; this maps the box onto the
        /// comparator's scale. The coupling stages are not inverted (the
        /// trigger engines carry their own AC blocker — the map covers the
        /// divider/bias algebra, the part the user wires).</summary>
        public double RawFromVolts(double v)
        {
            double k = _probe * _scale;
            return k != 0 ? (v - _offset) / k : v;
        }

        /// <summary>R267: the external front end's offset (the bias
        /// recovery, volts — full double precision, the milli-digits).</summary>
        public double Offset { get { return _offset; } }

        /// <summary>The input coupling.</summary>
        public ChannelCoupling Coupling { get { return _coupling; } }

        /// <summary>GPT-F14: the immutable provenance of what Process
        /// applies — the SAME private fields Process walks (_probe,
        /// _scale, _offset, _coupling, _bwLimit, _invert), read at the
        /// feed site right where the transform ran. The scope passes
        /// THIS channel into the tap feed; the hub latches the snapshot
        /// beside the data, so the analyzer's source label can never
        /// drift from the volts it is actually reading (the old hint
        /// claimed 'triggered windows are RAW, pre-coupling' while the
        /// data had been coupled in place since R260 — the report's
        /// exact catch).</summary>
        public ChannelFrontEndState SnapshotFrontEnd()
        {
            var state = new ChannelFrontEndState(true, _coupling, _probe, _scale, _offset, _bwLimit, _invert, _fs);
            return state.WithCalibration(_isCalibrated, _calibrationLabel);
        }

        /// <summary>R184: true when the ADC feed driving this channel carries active metrology calibration.</summary>
        public bool IsCalibrated { get { return _isCalibrated; } }

        /// <summary>R184: calibration provenance string attached to this channel.</summary>
        public string CalibrationLabel { get { return _calibrationLabel; } }

        /// <summary>R184: updates metrology provenance so ScopeTapHub and .enfcap exports reflect real calibration state.</summary>
        public void SetCalibrationProvenance(bool calibrated, string label)
        {
            _isCalibrated = calibrated;
            _calibrationLabel = string.IsNullOrWhiteSpace(label)
                ? (calibrated ? "Calibrated" : "Uncalibrated (Vref nominal 3.3000 V)")
                : label.Trim();
        }

        /// <summary>The 20 MHz bandwidth limiter's state.</summary>
        public bool BwLimit { get { return _bwLimit; } }

        /// <summary>The invert stage's state.</summary>
        public bool Invert { get { return _invert; } }

        /// <summary>Set the channel's configuration. The filter STATES
        /// survive (the capacitor keeps its charge across a coupling
        /// change — the honest analog behavior).</summary>
        public void Configure(double probe, ChannelCoupling coupling, bool bwLimit, bool invert)
        {
            // R267: the legacy 4-argument form keeps its exact contract
            // (the self-tests pin it) — no external front end.
            Configure(probe, coupling, bwLimit, invert, 1.0, 0.0);
        }

        /// <summary>R267 (his high-voltage front end): Configure with the
        /// EXTERNAL scale + offset — the divider and the bias the signal
        /// crossed before the BNC. v = raw x probe x scale + offset, run
        /// BEFORE the scope's own coupling (it is the world outside the
        /// instrument). Scale must be a positive finite number; the offset
        /// any finite volts.</summary>
        public void Configure(double probe, ChannelCoupling coupling, bool bwLimit, bool invert,
            double scale, double offset)
        {
            if (probe != 1.0 && probe != 10.0 && probe != 100.0 && probe != 1000.0)
            {
                throw new ArgumentOutOfRangeException("probe", "Probe attenuation must be 1, 10, 100 or 1000 (got " + probe + ").");
            }
            if (double.IsNaN(scale) || double.IsInfinity(scale) || scale <= 0.0)
            {
                throw new ArgumentOutOfRangeException("scale", "Scale must be a positive number (got " + scale + ").");
            }
            if (double.IsNaN(offset) || double.IsInfinity(offset))
            {
                throw new ArgumentOutOfRangeException("offset", "Offset must be a finite number (got " + offset + ").");
            }
            _probe = probe;
            _scale = scale;
            _offset = offset;
            _coupling = coupling;
            _bwLimit = bwLimit;
            _invert = invert;
        }

        /// <summary>Tell the channel its sample rate (the coefficients
        /// follow the rate; the states do not). Recomputes only on a real
        /// change — safe to call every tick.</summary>
        public void SetSampleRate(double sampleRateHz)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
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
            double scale = _scale;
            double offset = _offset;
            bool invert = _invert;
            for (int i = 0; i < chunk.Length; i++)
            {
                // R267: the EXTERNAL front end's recovery — the divider
                // and the bias the signal crossed before the BNC. Both
                // multiplicative factors commute (probe x scale); the
                // offset lands with them, BEFORE the scope's coupling
                // (the world outside the instrument comes first).
                double v = chunk[i] * probe * scale + offset;

                // R125 (A-05, the R19 law in the StreamAverager's shape):
                // a non-finite sample — a NaN from a compute feed, or an
                // Inf born of probe*scale overflow — is SKIPPED: it reads
                // NaN (the honest gap) and never touches the capacitor or
                // BW state. Fed to the recursions it poisoned the whole
                // channel (every later sample NaN) until Reset.
                if (double.IsNaN(v) || double.IsInfinity(v))
                {
                    chunk[i] = double.NaN;
                    continue;
                }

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

        /// <summary>The filter states, captured/restored around a
        /// self-contained walk (R131): the rolling drain's capacitor
        /// charge is neither inherited by a triggered window nor
        /// disturbed by it.</summary>
        public struct FilterState
        {
            internal double HpfY;
            internal double HpfPrevX;
            internal double LpfY;
        }

        /// <summary>Capture the filter states (R131).</summary>
        public FilterState CaptureFilterState()
        {
            return new FilterState { HpfY = _hpfY, HpfPrevX = _hpfPrevX, LpfY = _lpfY };
        }

        /// <summary>Restore states captured by CaptureFilterState (R131).</summary>
        public void RestoreFilterState(FilterState state)
        {
            _hpfY = state.HpfY;
            _hpfPrevX = state.HpfPrevX;
            _lpfY = state.LpfY;
        }

        /// <summary>R131 (AUDIT V3 A-04): prime the filters to the
        /// STEADY STATE of a record whose input has sat at
        /// firstRawSample forever — what a real AC-coupled front end
        /// looks like a moment after the probe lands on a steady node.
        /// Triggered windows are DISJOINT records: the pre-R131 walk
        /// inherited the PREVIOUS capture's capacitor charge, so a DC
        /// step between captures opened the window with an
        /// exponential ghost (measured: +1.69 V decaying over ~450
        /// samples on a 3.3 -> 5 V step at 10 kSa/s). The rolling
        /// drain is truly continuous and never primes; the triggered
        /// feed primes per window and restores the shared state
        /// afterwards (CaptureFilterState). A non-finite seed falls
        /// back to Reset (the honest cold state).
        /// Mirror-first: mirror_r131_ac_prime.py.</summary>
        public void Prime(double firstRawSample)
        {
            double v = firstRawSample * _probe * _scale + _offset;
            if (double.IsNaN(v) || double.IsInfinity(v))
            {
                Reset();
                return;
            }
            if (_coupling == ChannelCoupling.AC)
            {
                _hpfY = 0.0;          // a DC-blocked steady state reads 0
                _hpfPrevX = v;        // ... and sits charged at the input level
                _lpfY = 0.0;          // the first coupled value after priming
            }
            else if (_coupling == ChannelCoupling.GND)
            {
                _hpfY = 0.0;
                _hpfPrevX = 0.0;      // the grounded input switch feeds 0 forever
                _lpfY = 0.0;
            }
            else
            {
                _hpfY = 0.0;
                _hpfPrevX = v;
                _lpfY = v;            // DC path: the BW filter sits at the level
            }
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
