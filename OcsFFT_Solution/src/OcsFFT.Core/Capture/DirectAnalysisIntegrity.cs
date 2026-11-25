// =====================================================================
// ENF OcsFFT — Core / Capture / DirectAnalysisIntegrity.cs
// ---------------------------------------------------------------------
// Conservative preflight for consumers that turn an entire loaded capture
// into plain arrays, without a place to retain integrity metadata.
// =====================================================================
using System;

namespace Enf.OcsFFT.Core.Capture
{
    public static class DirectAnalysisIntegrity
    {
        /// <summary>A visible reminder, NOT a claim that a recording was lossless.</summary>
        public const string UnverifiedLabel = "[continuity and sample provenance unverified]";

        /// <summary>Refuse integrity facts that a plain-array analyzer cannot
        /// represent. Use the normal checksum-verifying file loader first;
        /// this method cannot verify a payload by itself. The entire capture
        /// is checked, including every digital group, because cross-domain
        /// timing cannot be reconstructed by these consumers. V2/v3 do not
        /// assign the v1-like gap keys to an analog channel.
        ///
        /// Absence of a reported gap or provenance is not proof of a
        /// physically continuous, raw capture. The caller must keep the
        /// capture stable during and after this preflight; public arrays and
        /// source metadata can be modified, and this is not an atomic snapshot.</summary>
        public static void RequireSupported(UnifiedCapture capture)
        {
            ValidateCapture(capture);
            if (capture.Analog.Count == 0)
                throw new ArgumentException("This analyzer needs an analog channel.", "capture");
            RequireRepresentableIntegrity(capture);
        }

        /// <summary>Copy one channel into probe-tip volts for volt-labelled
        /// direct analyzers. Other units must not be silently called volts.</summary>
        public static double[] CopyVolts(AnalogChannel channel)
        {
            if (channel == null || channel.Samples == null)
                throw new ArgumentException("The analog channel has no samples.", "channel");
            if (channel.Unit == null || !string.Equals(channel.Unit.Trim(), "V", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("This analyzer requires a voltage channel (unit V).", "channel");
            double scale = channel.ProbeScale;
            if (!(scale > 0.0) || double.IsInfinity(scale))
                throw new ArgumentException("The probe scale must be positive and finite.", "channel");
            var volts = new double[channel.Samples.Length];
            for (int i = 0; i < volts.Length; i++)
            {
                double raw = channel.Samples[i];
                double value = raw * scale;
                if (!double.IsNaN(raw) && !double.IsInfinity(raw) && double.IsInfinity(value))
                    throw new ArgumentException("Probe scaling exceeds the voltage range.", "channel");
                volts[i] = value;
            }
            return volts;
        }

        /// <summary>The same whole-file integrity policy for MSO conversion,
        /// where a digital-only file is also a supported source. The caller
        /// must use the checksum-verifying loader first and keep the capture
        /// stable; this is not a seam-aware or atomic snapshot.</summary>
        public static void RequireForMixedCapture(UnifiedCapture capture)
        {
            ValidateCapture(capture);
            if (capture.Analog.Count == 0 && capture.Digital.Count == 0)
                throw new ArgumentException("The capture has no analog or digital samples.", "capture");
            RequireRepresentableIntegrity(capture);
        }

        private static void ValidateCapture(UnifiedCapture capture)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            string problem = capture.Validate();
            if (problem != null) throw new ArgumentException("Capture invalid: " + problem, "capture");
        }

        private static void RequireRepresentableIntegrity(UnifiedCapture capture)
        {
            if (capture.HasV1AnalogOrigin)
            {
                // ToAnalog checks the saved v1 gap snapshot and its owner;
                // it does not guess, repair, or erase a changed ledger.
                CaptureData analog = capture.ToAnalog();
                if ((analog.Gaps != null && analog.Gaps.Length != 0)
                    || analog.GapsTotalMissing != 0 || analog.GapsTruncated)
                    throw new NotSupportedException("This analyzer cannot represent the reported v1 analog gaps; keep the original capture.");
                if (analog.Interrupted || analog.Recovered)
                    throw new NotSupportedException("This analyzer cannot represent v1 interruption or recovery status; keep the original capture.");
                if (analog.Provenance != null)
                    throw new NotSupportedException("This analyzer cannot preserve the recorded v1 sample provenance; keep the original capture.");
            }
            else if (capture.SourceParams != null && (capture.SourceParams.ContainsKey("gaps")
                || capture.SourceParams.ContainsKey("gaps_total_missing")
                || capture.SourceParams.ContainsKey("gaps_truncated")))
            {
                throw new NotSupportedException("This analyzer cannot assign unowned v2/v3 gap metadata to a channel; keep the original capture.");
            }

            foreach (DigitalGroup group in capture.Digital)
            {
                if (group.SegmentStarts != null && group.SegmentStarts.Length != 0)
                    throw new NotSupportedException("This analyzer cannot represent digital segment boundaries in group '"
                        + group.Name + "'; keep the original capture.");
            }
        }
    }
}
