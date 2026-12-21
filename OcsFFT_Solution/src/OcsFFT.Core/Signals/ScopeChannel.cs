using System;
using System.Threading;
using System.Globalization;   // GPT-F14: the provenance summary's numbers are culture-stable
using Enf.OcsFFT.Core.Units;  // LX-01: live channel physical quantity / unit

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

    /// <summary>GPT-F14: the immutable front-end state observed by a
    /// SnapshotFrontEnd() call. Used alone, it does not freeze settings or
    /// prove what Process applied. The optimistic observation API rejects a
    /// label when a configuration writer overlaps processing or the snapshot;
    /// it does not synchronize filter state or certify physical behavior.
    /// Applied=false is the caller's explicit bypass
    /// declaration; only that case may be labelled RAW/pre-coupling. Remove
    /// DC is separate analysis preprocessing, not ADC compensation or proof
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
        /// <summary>Rate used to compute the front-end filter coefficients;
        /// this is not necessarily the post-acquisition output rate. A RAW
        /// bypass has no channel processing rate and reports zero.</summary>
        public readonly double ProcessingSampleRateHz;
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
            ProcessingSampleRateHz = sampleRateHz;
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
        private ChannelQuantity _quantity = ChannelQuantity.Voltage(); // LX-01: channel unit/quantity
        private ChannelCoupling _coupling = ChannelCoupling.AC;
        private bool _bwLimit;
        private bool _invert;
        private double _fs = 1.0;
        private bool _isCalibrated;
        private string _calibrationLabel = "Uncalibrated (Vref nominal 3.3000 V)";

        // Writers and per-chunk snapshots are short and serialized; processing
        // never holds this gate while walking the samples.
        // Even revisions are stable, odd revisions denote an in-progress
        // write. An observation spanning a write is refused rather than
        // claiming that one label describes the resulting chunk.
        private readonly object _frontEndConfigGate = new object();
        private long _frontEndRevision;
        // Tracks only settings that change sample values, not sample-rate or
        // calibration labels. Saturation disables this optional observation.
        private long _displaySettingsRevision;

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
        /// v. The software trigger comparator is fed the raw stream (before
        /// the display front end), not proof of an on-board comparator, while the
        /// level box speaks DISPLAYED volts. In DC with no BW limiter the
        /// last-stage invert is undone before the divider and bias. This is
        /// only a static algebraic map: AC, GND and the stateful BW filter
        /// cannot be recovered from one displayed value.</summary>
        public double RawFromVolts(double v)
        {
            double beforeInvert = _invert ? -v : v;
            double delta = beforeInvert - _offset;
            // Opposite, finite endpoints can overflow on subtraction even
            // when the final divided result is representable. Divide the
            // terms separately only in that exceptional case; keep the
            // normal path's exact rounding and threshold semantics.
            if (double.IsInfinity(delta) && !double.IsInfinity(beforeInvert) && !double.IsNaN(beforeInvert))
                return DivideByFrontEnd(beforeInvert, _probe, _scale) - DivideByFrontEnd(_offset, _probe, _scale);
            return DivideByFrontEnd(delta, _probe, _scale);
        }

        private static double DivideByFrontEnd(double value, double probe, double scale)
        {
            double k = probe * scale;
            // probe*scale may overflow although the source's sequential
            // multiplication and its inverse are both finite. Since probe
            // is >= 1 and scale is positive, dividing by scale first avoids
            // an artificial infinite denominator without changing normal k.
            if (double.IsInfinity(k)) return (value / scale) / probe;
            return k != 0 ? value / k : value;
        }

        /// <summary>Threshold for a comparator fed raw pin samples, negated
        /// when this channel is inverted. Keeping the comparator oriented like
        /// the display preserves direction and exact-threshold semantics.</summary>
        public double TriggerLevelFromVolts(double v)
        {
            double raw = RawFromVolts(v);
            return _invert ? -raw : raw;
        }

        /// <summary>Map a displayed voltage difference to raw scale. Supply a
        /// nonnegative magnitude for a band; offset and invert do not affect it.</summary>
        public double RawDeltaFromVolts(double v)
        {
            return DivideByFrontEnd(v, _probe, _scale);
        }

        /// <summary>R267: the external front end's offset (the bias
        /// recovery, volts — full double precision, the milli-digits).</summary>
        public double Offset { get { return _offset; } }

        /// <summary>The input coupling.</summary>
        public ChannelCoupling Coupling { get { return _coupling; } }

        /// <summary>GPT-F14: observe the same channel fields that Process
        /// reads (_probe, _scale, _offset, _coupling, _bwLimit, _invert).
        /// A tap may latch this observed label beside a feed; this separate
        /// read does not prove an atomic, unchanged configuration during
        /// processing or while a triggered window waited for display.</summary>
        public ChannelFrontEndState SnapshotFrontEnd()
        {
            var state = new ChannelFrontEndState(true, _coupling, _probe, _scale, _offset, _bwLimit, _invert, _fs);
            return state.WithCalibration(_isCalibrated, _calibrationLabel);
        }

        /// <summary>Begin an optimistic observation BEFORE processing the
        /// data, including any trigger priming. This is a software revision,
        /// not a hardware time or a guarantee of physical calibration.</summary>
        public long BeginFrontEndObservation()
        {
            return Interlocked.Read(ref _frontEndRevision);
        }

        // Cheap optimistic validation for consumers that already captured
        // their own numeric settings. This is not a lock or future guarantee.
        internal bool IsFrontEndObservationCurrent(long started)
        {
            return (started & 1L) == 0 && started == Interlocked.Read(ref _frontEndRevision);
        }

        /// <summary>Capture a label only if no configuration writer overlapped
        /// the observation and no writer overlapped the snapshot itself.
        /// A refusal does not undo local processing; consumers must not label
        /// or silently join the unverified output to a trusted tap epoch.</summary>
        public bool TryCompleteFrontEndObservation(long started, out ChannelFrontEndState observed)
        {
            observed = null;
            if ((started & 1L) != 0 || started != Interlocked.Read(ref _frontEndRevision)) return false;
            ChannelFrontEndState candidate = SnapshotFrontEnd();
            if (started != Interlocked.Read(ref _frontEndRevision)) return false;
            observed = candidate;
            return true;
        }

        /// <summary>Freeze a strictly numeric passthrough configuration for
        /// an optional direct-display run. Any later settings edit makes that
        /// run ineligible, even if the settings are subsequently restored.</summary>
        public bool TryCapturePassthroughSettings(out long revision)
        {
            lock (_frontEndConfigGate)
            {
                revision = _displaySettingsRevision;
                return revision != long.MaxValue && IsPassthroughLocked();
            }
        }

        public bool IsUnchangedPassthroughSettings(long revision)
        {
            lock (_frontEndConfigGate)
                return revision != long.MaxValue && revision == _displaySettingsRevision && IsPassthroughLocked();
        }

        private bool IsPassthroughLocked()
        {
            return _coupling == ChannelCoupling.DC && !_bwLimit && !_invert
                && _probe == 1.0 && _scale == 1.0 && _offset == 0.0;
        }

        /// <summary>Freeze the numeric front-end for the composed
        /// direct-display run. Every combination except a bandwidth limit
        /// that is actually in effect (fs at/above twice its pole) collapses
        /// into ONE affine map over the planar store, tracked the same way
        /// the pyramid metrology composes it. Any later settings edit makes
        /// that run ineligible, even if the settings are restored.</summary>
        public bool TryCaptureDisplaySettings(out long revision)
        {
            lock (_frontEndConfigGate)
            {
                revision = _displaySettingsRevision;
                return revision != long.MaxValue && !IsEffectiveBwLimitLocked();
            }
        }

        public bool IsUnchangedDisplaySettings(long revision)
        {
            lock (_frontEndConfigGate)
                return revision != long.MaxValue && revision == _displaySettingsRevision
                    && !IsEffectiveBwLimitLocked();
        }

        private bool IsEffectiveBwLimitLocked()
        {
            return _bwLimit && _fs >= 2.0 * BwLimitHz;
        }

        private void NoteDisplaySettingsChangedLocked()
        {
            if (_displaySettingsRevision < long.MaxValue) _displaySettingsRevision++;
        }

        /// <summary>R184: true when the ADC feed driving this channel carries active metrology calibration.</summary>
        public bool IsCalibrated { get { return _isCalibrated; } }

        /// <summary>R184: calibration provenance string attached to this channel.</summary>
        public string CalibrationLabel { get { return _calibrationLabel; } }

        /// <summary>R184: updates metrology provenance so ScopeTapHub and .enfcap exports reflect real calibration state.</summary>
        public void SetCalibrationProvenance(bool calibrated, string label)
        {
            string normalized = string.IsNullOrWhiteSpace(label)
                ? (calibrated ? "Calibrated" : "Uncalibrated (Vref nominal 3.3000 V)")
                : label.Trim();
            lock (_frontEndConfigGate)
            {
                if (_isCalibrated == calibrated && string.Equals(_calibrationLabel, normalized, StringComparison.Ordinal)) return;
                Interlocked.Increment(ref _frontEndRevision);
                try { _isCalibrated = calibrated; _calibrationLabel = normalized; }
                finally { Interlocked.Increment(ref _frontEndRevision); }
            }
        }

        /// <summary>The 20 MHz bandwidth limiter's state.</summary>
        public bool BwLimit { get { return _bwLimit; } }

        /// <summary>The invert stage's state.</summary>
        public bool Invert { get { return _invert; } }

        /// <summary>LX-01: Active display engineering unit ("V", "A", ...).</summary>
        public string Unit
        {
            get
            {
                ChannelQuantity q = _quantity;
                return q != null ? ChannelUnits.Normalize(q.Unit) : "V";
            }
        }

        /// <summary>LX-01: Snapshot copy of the channel quantity / shunt configuration.</summary>
        public ChannelQuantity Quantity
        {
            get
            {
                lock (_frontEndConfigGate)
                {
                    return _quantity != null ? _quantity.Clone() : ChannelQuantity.Voltage(_scale, _offset);
                }
            }
        }

        /// <summary>LX-01: Configure the channel from a ChannelQuantity (Voltage,
        /// Current via external shunt+amp, or Custom) without double-scaling
        /// device pin volts.</summary>
        public void ConfigureQuantity(ChannelQuantity quantity, double probe,
            ChannelCoupling coupling, bool bwLimit, bool invert)
        {
            if (quantity == null) throw new ArgumentNullException("quantity");
            double scale = quantity.ToScale();
            double offset = quantity.ToDisplayOffset();
            if (probe != 1.0 && probe != 10.0 && probe != 100.0 && probe != 1000.0)
                throw new ArgumentOutOfRangeException("probe", "Probe attenuation must be 1, 10, 100 or 1000.");
            if (double.IsNaN(scale) || double.IsInfinity(scale) || scale <= 0.0)
                throw new ArgumentOutOfRangeException("scale", "Scale must be a positive number.");
            if (double.IsNaN(offset) || double.IsInfinity(offset))
                throw new ArgumentOutOfRangeException("offset", "Offset must be finite.");

            ChannelQuantity copy = quantity.Clone();
            copy.Unit = ChannelUnits.Normalize(copy.Unit);
            lock (_frontEndConfigGate)
            {
                Interlocked.Increment(ref _frontEndRevision);
                try
                {
                    NoteDisplaySettingsChangedLocked();
                    _quantity = copy;
                    _probe = probe;
                    _scale = scale;
                    _offset = offset;
                    _coupling = coupling;
                    _bwLimit = bwLimit;
                    _invert = invert;
                }
                finally { Interlocked.Increment(ref _frontEndRevision); }
            }
        }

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
            lock (_frontEndConfigGate)
            {
                if (_probe == probe && _scale == scale && _offset == offset && _coupling == coupling
                    && _bwLimit == bwLimit && _invert == invert) return;
                Interlocked.Increment(ref _frontEndRevision);
                try
                {
                    NoteDisplaySettingsChangedLocked();
                    _probe = probe;
                    _scale = scale;
                    _offset = offset;
                    _coupling = coupling;
                    _bwLimit = bwLimit;
                    _invert = invert;
                }
                finally { Interlocked.Increment(ref _frontEndRevision); }
            }
        }

        /// <summary>Tell the channel its sample rate (the coefficients
        /// follow the rate; the states do not). Recomputes only on a real
        /// change — safe to call every tick.</summary>
        public void SetSampleRate(double sampleRateHz)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (sampleRateHz == Volatile.Read(ref _fs)) return;
            lock (_frontEndConfigGate)
            {
                if (sampleRateHz == _fs) return;
                Interlocked.Increment(ref _frontEndRevision);
                try
                {
                    _fs = sampleRateHz;
                    double dt = 1.0 / _fs;
                    _hpfA = Math.Exp(-2.0 * Math.PI * AcCornerHz * dt);
                    _lpfA = 1.0 - Math.Exp(-2.0 * Math.PI * BwLimitHz * dt);
                }
                finally { Interlocked.Increment(ref _frontEndRevision); }
            }
        }

        /// <summary>Condition the chunk IN PLACE (the raw BNC volts become
        /// the conditioned channel volts) and return it. Zero allocation.
        /// An empty/null chunk passes through untouched.</summary>
        public double[] Process(double[] chunk)
        {
            if (chunk == null || chunk.Length == 0) return chunk;

            double probe, scale, offset, hpfA, lpfA;
            bool invert, bwLimit;
            ChannelCoupling coupling;
            // Snapshot one complete configuration under the short writer
            // gate. No gate is held while processing, so a setting changed
            // during this chunk applies on the next chunk, not half-way
            // through it. Filter history remains owned by the caller as
            // before; this does not synchronize two simultaneous Process calls.
            lock (_frontEndConfigGate)
            {
                probe = _probe; scale = _scale; offset = _offset;
                invert = _invert; coupling = _coupling;
                // Match the published front-end policy and the planar path:
                // the 20 MHz pole is inactive below Nyquist and on GND.
                bwLimit = IsEffectiveBwLimitLocked() && coupling != ChannelCoupling.GND;
                hpfA = _hpfA; lpfA = _lpfA;
            }
            // Fast path for the common unfiltered DC front end. The
            // coupling and bandwidth choices are constant for this whole
            // chunk, so do not re-test them for every sample. Keep the
            // multiply/add order and non-finite gap semantics identical
            // to the general path below.
            if (coupling == ChannelCoupling.DC && !bwLimit)
            {
                if (invert)
                {
                    for (int i = 0; i < chunk.Length; i++)
                    {
                        double v = chunk[i] * probe * scale + offset;
                        chunk[i] = double.IsNaN(v) || double.IsInfinity(v)
                            ? double.NaN : -v;
                    }
                }
                else
                {
                    for (int i = 0; i < chunk.Length; i++)
                    {
                        double v = chunk[i] * probe * scale + offset;
                        chunk[i] = double.IsNaN(v) || double.IsInfinity(v)
                            ? double.NaN : v;
                    }
                }
                return chunk;
            }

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
                if (coupling == ChannelCoupling.DC)
                {
                    coupled = v;
                }
                else if (coupling == ChannelCoupling.AC)
                {
                    // the input capacitor: the DC component drains
                    _hpfY = hpfA * (_hpfY + v - _hpfPrevX);
                    _hpfPrevX = v;
                    coupled = _hpfY;
                }
                else
                {
                    // GND: the front end is grounded — the stage outputs
                    // exactly 0 V while the capacitor drains (it is fed 0,
                    // which is what the input switch physically does)
                    _hpfY = hpfA * (_hpfY + 0.0 - _hpfPrevX);
                    _hpfPrevX = 0.0;
                    coupled = 0.0;
                }

                if (bwLimit)
                {
                    _lpfY += lpfA * (coupled - _lpfY);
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
