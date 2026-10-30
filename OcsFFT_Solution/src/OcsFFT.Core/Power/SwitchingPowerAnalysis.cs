// =====================================================================
// ENF OcsFFT — Core / Power / SwitchingPowerAnalysis.cs
// ---------------------------------------------------------------------
// Signed sampled power over EXPLICIT, inclusive sample windows. The
// integration rule is the trapezoid of sampled P = V*I, not a fit to V
// and I separately. No transition, timing, unit or calibration is inferred.
// A caller must keep the captures, their metadata and sample arrays stable
// throughout a call. This is not a standard-conforming DPT measurement.
// =====================================================================
using System;
using System.Threading;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core.Power
{
    /// <summary>A user-selected interval from one sample instant to another.
    /// The endpoints are zero-based and inclusive; at least one sample
    /// interval is required. No event edge is detected or inferred.</summary>
    public sealed class SwitchingSampleWindow
    {
        public int FirstIndex { get; private set; }
        public int LastIndex { get; private set; }

        public SwitchingSampleWindow(int firstIndex, int lastIndex)
        {
            if (firstIndex < 0 || lastIndex <= firstIndex)
                throw new ArgumentException("A window needs two increasing, nonnegative sample indices.");
            FirstIndex = firstIndex;
            LastIndex = lastIndex;
        }
    }

    /// <summary>Signed trapezoidal energy and sampled power bounds for one
    /// explicitly selected window. These values are not certified loss or
    /// evidence that the window contains a switching transition.</summary>
    public sealed class SwitchingWindowResult
    {
        public int FirstIndex { get; internal set; }
        public int LastIndex { get; internal set; }
        public double DurationSeconds { get; internal set; }
        public double SignedEnergyJoules { get; internal set; }
        public double MinimumSampledPowerWatts { get; internal set; }
        public double MaximumSampledPowerWatts { get; internal set; }
        public bool HasNegativeSampledPower { get; internal set; }
    }

    /// <summary>Two user-labelled windows and, only when a positive repetition
    /// frequency is supplied, an estimate assuming these same two events occur
    /// exactly once per cycle under unchanged conditions. No conduction or
    /// other losses are included and no physical alignment is established.</summary>
    public sealed class SwitchingPairResult
    {
        public SwitchingWindowResult OnWindow { get; internal set; }
        public SwitchingWindowResult OffWindow { get; internal set; }
        public double SumSignedEnergyJoules { get; internal set; }
        public double? AssumedFrequencyHz { get; internal set; }
        public double? EstimatedRepeatedPowerWatts { get; internal set; }
        public bool ContainsInterruptedPrefix { get; internal set; }
        public bool LegacyProvenanceAssumed { get; internal set; }
        /// <summary>User-supplied integer offset: I_aligned[i] = I_raw[i + offset].
        /// This does not establish or measure physical synchronization.</summary>
        public int CurrentOffsetSamples { get; internal set; }
    }

    /// <summary>Explicit-window sampled-power integration, not event detection.</summary>
    public static class SwitchingPowerAnalysis
    {
        /// <summary>Trapezoid of sampled power over one selected interval.
        /// Arrays must be stable, equal-length paired samples. Values outside
        /// the selected interval are not inspected. Finite numeric results
        /// can still contain ordinary floating-point rounding/cancellation.</summary>
        public static SwitchingWindowResult IntegrateWindow(double[] volts, double[] amps,
            double sampleRateHz, SwitchingSampleWindow window)
        {
            return IntegrateWindow(volts, amps, sampleRateHz, window, CancellationToken.None);
        }

        /// <summary>Cooperatively cancellable variant. Cancellation observed at
        /// a checkpoint throws; a partly integrated window is never returned.</summary>
        public static SwitchingWindowResult IntegrateWindow(double[] volts, double[] amps,
            double sampleRateHz, SwitchingSampleWindow window, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ValidatePair(volts, amps, sampleRateHz);
            ValidateWindow(window, volts.Length, "window");
            return IntegrateChecked(volts, amps, sampleRateHz, window, 0.0, cancellationToken);
        }

        /// <summary>Calculate user-labelled on/off windows. They may occur in
        /// either order and may share a single endpoint, but their time
        /// intervals must not overlap. No sample is used to choose boundaries.
        /// A nullable positive frequency enables only a repeated-event estimate.</summary>
        public static SwitchingPairResult Analyze(double[] volts, double[] amps,
            double sampleRateHz, SwitchingSampleWindow onWindow,
            SwitchingSampleWindow offWindow, double? assumedFrequencyHz)
        {
            return Analyze(volts, amps, sampleRateHz, onWindow, offWindow, assumedFrequencyHz, CancellationToken.None);
        }

        /// <summary>Cooperatively cancellable variant. Neither event result is
        /// published if cancellation is observed during the pair.</summary>
        public static SwitchingPairResult Analyze(double[] volts, double[] amps,
            double sampleRateHz, SwitchingSampleWindow onWindow,
            SwitchingSampleWindow offWindow, double? assumedFrequencyHz, CancellationToken cancellationToken)
        {
            return AnalyzeChecked(volts, amps, sampleRateHz, onWindow, offWindow,
                assumedFrequencyHz, 0.0, false, false, cancellationToken);
        }

        /// <summary>Analyze already-loaded captures after the caller explicitly
        /// acknowledges sample alignment and unit assumptions. A caller using
        /// files must first load them through the checksum-verifying loader.
        /// Equal rates, counts and clean ledgers do not prove shared timing,
        /// probe deskew, units, calibration or physical continuity. Blank
        /// shunt means the current samples are already amperes; a nonblank
        /// positive shunt means volts/ohms. Only selected samples are converted.</summary>
        public static SwitchingPairResult AnalyzeCapturesAssumingAligned(
            CaptureData voltage, CaptureData current, string shuntText,
            bool alignmentAssumed, SwitchingSampleWindow onWindow,
            SwitchingSampleWindow offWindow, double? assumedFrequencyHz)
        {
            return AnalyzeCapturesAssumingAligned(voltage, current, shuntText, alignmentAssumed,
                onWindow, offWindow, assumedFrequencyHz, CancellationToken.None);
        }

        /// <summary>Cooperatively cancellable file-snapshot variant. Ledger
        /// validation and integration check the token cooperatively; no
        /// fixed cancellation-latency bound is promised.</summary>
        public static SwitchingPairResult AnalyzeCapturesAssumingAligned(
            CaptureData voltage, CaptureData current, string shuntText,
            bool alignmentAssumed, SwitchingSampleWindow onWindow,
            SwitchingSampleWindow offWindow, double? assumedFrequencyHz, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PowerCaptureGuard.ValidateAlignedSet(alignmentAssumed, cancellationToken, voltage, current);
            cancellationToken.ThrowIfCancellationRequested();
            double shunt = PowerCaptureGuard.ParseOptionalPositive(shuntText, "Shunt resistance");
            return AnalyzeChecked(voltage.Samples, current.Samples, voltage.SampleRateHz,
                onWindow, offWindow, assumedFrequencyHz, shunt,
                voltage.Interrupted || current.Interrupted,
                voltage.Provenance == null || current.Provenance == null, cancellationToken);
        }

        /// <summary>Apply a known, user-supplied integer current offset. The
        /// selected windows use voltage indices; current is read at i + offset.
        /// Out-of-range windows are rejected, never truncated or padded.</summary>
        public static SwitchingPairResult AnalyzeCapturesAssumingAligned(
            CaptureData voltage, CaptureData current, string shuntText,
            bool alignmentAssumed, SwitchingSampleWindow onWindow,
            SwitchingSampleWindow offWindow, double? assumedFrequencyHz,
            int currentOffsetSamples, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PowerCaptureGuard.ValidateAlignedSet(alignmentAssumed, cancellationToken, voltage, current);
            cancellationToken.ThrowIfCancellationRequested();
            double shunt = PowerCaptureGuard.ParseOptionalPositive(shuntText, "Shunt resistance");
            return AnalyzeChecked(voltage.Samples, current.Samples, voltage.SampleRateHz,
                onWindow, offWindow, assumedFrequencyHz, shunt,
                voltage.Interrupted || current.Interrupted,
                voltage.Provenance == null || current.Provenance == null, cancellationToken, currentOffsetSamples);
        }

        // Internal only so detection can validate the complete capture ledger
        // once and use the exact same integration and bounds checks afterwards.
        internal static SwitchingPairResult AnalyzeChecked(double[] volts, double[] current,
            double sampleRateHz, SwitchingSampleWindow onWindow,
            SwitchingSampleWindow offWindow, double? assumedFrequencyHz,
            double shunt, bool interrupted, bool legacy, CancellationToken cancellationToken,
            int currentOffsetSamples = 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ValidatePair(volts, current, sampleRateHz);
            ValidateWindow(onWindow, volts.Length, "onWindow");
            ValidateWindow(offWindow, volts.Length, "offWindow");
            ValidateShiftedWindow(onWindow, current.Length, currentOffsetSamples);
            ValidateShiftedWindow(offWindow, current.Length, currentOffsetSamples);
            // Endpoints can meet: [a,b] and [b,c] share a sample, not an interval.
            if (onWindow.FirstIndex < offWindow.LastIndex
                && offWindow.FirstIndex < onWindow.LastIndex)
                throw new ArgumentException("The on and off windows must not overlap in time.");
            if (assumedFrequencyHz.HasValue
                && (!(assumedFrequencyHz.Value > 0.0) || !PowerProfiler.IsFinite(assumedFrequencyHz.Value)))
                throw new ArgumentException("The assumed repetition frequency must be finite and positive.");
            SwitchingWindowResult on = IntegrateChecked(volts, current, sampleRateHz, onWindow, shunt, cancellationToken, currentOffsetSamples);
            cancellationToken.ThrowIfCancellationRequested();
            SwitchingWindowResult off = IntegrateChecked(volts, current, sampleRateHz, offWindow, shunt, cancellationToken, currentOffsetSamples);
            cancellationToken.ThrowIfCancellationRequested();
            double total = PowerProfiler.CheckedSum(on.SignedEnergyJoules, off.SignedEnergyJoules, "event energy sum");
            double? estimate = assumedFrequencyHz.HasValue
                ? (double?)PowerProfiler.CheckedProduct(total, assumedFrequencyHz.Value, "repeated-event power estimate")
                : null;
            cancellationToken.ThrowIfCancellationRequested();
            return new SwitchingPairResult
            {
                OnWindow = on, OffWindow = off, SumSignedEnergyJoules = total,
                AssumedFrequencyHz = assumedFrequencyHz, EstimatedRepeatedPowerWatts = estimate,
                ContainsInterruptedPrefix = interrupted, LegacyProvenanceAssumed = legacy,
                CurrentOffsetSamples = currentOffsetSamples
            };
        }

        private static void ValidatePair(double[] volts, double[] current, double sampleRateHz)
        {
            if (volts == null || current == null || volts.Length < 2 || current.Length != volts.Length)
                throw new ArgumentException("Voltage and current need equal-length arrays of at least two samples.");
            if (!(sampleRateHz > 0.0) || !PowerProfiler.IsFinite(sampleRateHz))
                throw new ArgumentException("The sample rate must be finite and positive.");
        }

        private static void ValidateWindow(SwitchingSampleWindow window, int length, string name)
        {
            if (window == null) throw new ArgumentNullException(name);
            if (window.FirstIndex < 0 || window.LastIndex <= window.FirstIndex || window.LastIndex >= length)
                throw new ArgumentException("The selected window must fit the paired sample arrays.", name);
        }

        internal static void ValidateShiftedWindow(SwitchingSampleWindow window, int currentLength, int currentOffsetSamples)
        {
            if (window == null) throw new ArgumentNullException("window");
            // Widen before adding: even Int32.MinValue/MaxValue must reject
            // rather than wrap to a seemingly valid array index.
            long first = (long)window.FirstIndex + currentOffsetSamples;
            long last = (long)window.LastIndex + currentOffsetSamples;
            if (first < 0 || last >= currentLength)
                throw new ArgumentException("The current offset puts a selected window outside the current capture.");
        }

        private static SwitchingWindowResult IntegrateChecked(double[] volts, double[] current,
            double sampleRateHz, SwitchingSampleWindow window, double shunt, CancellationToken cancellationToken,
            int currentOffsetSamples = 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            double dt = PowerProfiler.CheckedQuotient(1.0, sampleRateHz, "sample interval");
            double duration = PowerProfiler.CheckedProduct(window.LastIndex - window.FirstIndex, dt, "window duration");
            double sum = 0.0, correction = 0.0, min = 0.0, max = 0.0;
            bool negative = false;
            for (int i = window.FirstIndex; i <= window.LastIndex; i++)
            {
                if (((i - window.FirstIndex) & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
                double voltage = volts[i], amps = current[(int)((long)i + currentOffsetSamples)];
                if (!PowerProfiler.IsFinite(voltage) || !PowerProfiler.IsFinite(amps))
                    throw new ArgumentException("A selected voltage or current sample is non-finite at index " + i + ".");
                if (shunt != 0.0)
                    amps = PowerProfiler.CheckedQuotient(amps, shunt, "shunt current");
                double power = PowerProfiler.CheckedProduct(voltage, amps, "sampled power");
                if (i == window.FirstIndex) min = max = power;
                else { if (power < min) min = power; if (power > max) max = power; }
                if (power < 0.0) negative = true;
                double weight = i == window.FirstIndex || i == window.LastIndex ? 0.5 : 1.0;
                double term = PowerProfiler.CheckedProduct(power, weight, "weighted sampled power");
                AddCompensated(ref sum, ref correction, term);
            }
            cancellationToken.ThrowIfCancellationRequested();
            double weightedPower = PowerProfiler.CheckedSum(sum, correction, "weighted power sum");
            return new SwitchingWindowResult
            {
                FirstIndex = window.FirstIndex, LastIndex = window.LastIndex,
                DurationSeconds = duration,
                SignedEnergyJoules = PowerProfiler.CheckedProduct(weightedPower, dt, "window energy"),
                MinimumSampledPowerWatts = min, MaximumSampledPowerWatts = max,
                HasNegativeSampledPower = negative
            };
        }

        // Neumaier compensation reduces loss when large signed contributions
        // cancel. It is not exact arithmetic; any nonfinite intermediate is
        // refused, even if a different summation order might be representable.
        private static void AddCompensated(ref double sum, ref double correction, double term)
        {
            double next = PowerProfiler.CheckedSum(sum, term, "sampled power sum");
            double error = Math.Abs(sum) >= Math.Abs(term)
                ? (sum - next) + term : (term - next) + sum;
            if (!PowerProfiler.IsFinite(error))
                throw new ArgumentException("The sampled power correction is outside the supported numeric range.");
            correction = PowerProfiler.CheckedSum(correction, error, "sampled power correction");
            sum = next;
        }
    }
}
