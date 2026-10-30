// =====================================================================
// ENF OcsFFT — Core / Power / PowerCaptureGuard.cs
// ---------------------------------------------------------------------
// A conservative boundary for file-only AC, polyphase and current-profile
// analysis. It checks recorded information, not physical time, calibration or units.
// The caller must keep each CaptureData and its arrays unchanged during use.
// =====================================================================
using System;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Power
{
    public static class PowerCaptureGuard
    {
        /// <summary>Validate a fully loaded analog capture for this analyzer.
        /// Known gaps (including boundary gaps) and truncated/recovered or
        /// inconsistent loss ledgers are refused: these power analyses do not
        /// split at seams. A caller using a file must first use the
        /// checksum-verifying loader. Recovered=false on an arbitrary object
        /// does not prove a checksum. Unknown/unreported gaps remain unknown.</summary>
        public static void ValidateCapture(CaptureData capture)
        {
            ValidateCapture(capture, CancellationToken.None);
        }

        public static void ValidateCapture(CaptureData capture, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (capture == null) throw new ArgumentNullException("capture");
            if (capture.Samples == null || capture.Samples.Length == 0)
                throw new ArgumentException("The capture is empty.", "capture");
            // This shared boundary checks the rate, typed/raw ledger agreement,
            // recovery state and eligibility of recorded acquisition provenance.
            WelchPsd.CheckedCaptureBoundaries(capture, cancellationToken);
            if (capture.GapsTotalMissing != 0 || (capture.Gaps != null && capture.Gaps.Length != 0))
                throw new ArgumentException("A reported gap cannot be used in this power analysis; the analysis is not seam-aware.", "capture");
        }

        /// <summary>Blank is the explicitly documented disabled/already-in-units
        /// case. A nonblank value must be an invariant, positive finite number;
        /// malformed input is never silently treated as blank.</summary>
        public static double ParseOptionalPositive(string text, string fieldName)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0.0;
            double value;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || !(value > 0.0) || double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentException(fieldName + " must be blank or a positive finite number (use a decimal point).");
            return value;
        }

        /// <summary>Validate a set of file snapshots under an explicitly
        /// acknowledged sample-for-sample alignment assumption. Every capture
        /// must already have passed the checksum-verifying loader; retain and
        /// keep the objects and their samples unchanged during analysis. Equal
        /// rate and count do not establish a common clock, trigger, physical
        /// phase, operating point, units or calibration.</summary>
        public static void ValidateAlignedSet(bool alignmentAssumed, params CaptureData[] captures)
        {
            ValidateAlignedSet(alignmentAssumed, CancellationToken.None, captures);
        }

        public static void ValidateAlignedSet(bool alignmentAssumed, CancellationToken cancellationToken,
            params CaptureData[] captures)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!alignmentAssumed)
                throw new ArgumentException("Alignment and units are unverified; explicitly acknowledge the assumption first.");
            if (captures == null || captures.Length < 2)
                throw new ArgumentException("At least two captures are required.", "captures");
            foreach (CaptureData capture in captures) ValidateCapture(capture, cancellationToken);
            CaptureData first = captures[0];
            for (int i = 1; i < captures.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (captures[i].SampleRateHz != first.SampleRateHz)
                    throw new ArgumentException("The capture sample rates differ; resampling and clock alignment are not provided.", "captures");
                if (captures[i].Samples.Length != first.Samples.Length)
                    throw new ArgumentException("The captures must have the same sample count.", "captures");
            }
        }

        /// <summary>Analyze two file snapshots under an explicitly acknowledged
        /// sample-for-sample alignment assumption. Equal rate and count cannot
        /// prove a common clock, trigger, calibration, units or physical phase.
        /// Data, metadata and optional shunt remain stable during this call.</summary>
        public static PowerMetrics AnalyzeAssumingAligned(CaptureData voltage, CaptureData current,
            string shuntText, bool alignmentAssumed, int maxOrder)
        {
            return AnalyzeAssumingAligned(voltage, current, shuntText, alignmentAssumed,
                maxOrder, CancellationToken.None);
        }

        /// <summary>Cooperatively cancellable file-pair analysis. Each capture
        /// and its arrays/metadata must remain unchanged until completion.
        /// Ledger checks are cooperative; each spectrum computation is not
        /// itself interruptible. Cancellation has no promised latency bound.</summary>
        public static PowerMetrics AnalyzeAssumingAligned(CaptureData voltage, CaptureData current,
            string shuntText, bool alignmentAssumed, int maxOrder, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!alignmentAssumed)
                throw new ArgumentException("The separate file alignment is unverified; explicitly acknowledge the assumption first.");
            ValidateCapture(voltage, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            ValidateCapture(current, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (voltage.SampleRateHz != current.SampleRateHz)
                throw new ArgumentException("The voltage and current file sample rates differ; resampling and clock alignment are not provided.");
            if (voltage.Samples.Length != current.Samples.Length)
                throw new ArgumentException("The voltage and current captures must have the same sample count.");
            double shunt = ParseOptionalPositive(shuntText, "Shunt resistance");
            double[] amps = shunt == 0.0 ? current.Samples : PowerProfiler.FromShunt(current.Samples, shunt, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return PowerAnalysis.Analyze(voltage.Samples, amps, voltage.SampleRateHz, maxOrder, cancellationToken);
        }
    }
}
