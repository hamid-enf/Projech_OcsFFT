// =====================================================================
// ENF OcsFFT — Core / Fft / WelchPsdCaptureSnapshot.cs
// ---------------------------------------------------------------------
// A bounded copy of a validated analog-file prefix and its OWN metadata.
// The caller must keep the CaptureData stable while this copy is created.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Fft
{
    public sealed class WelchPsdCaptureSnapshot
    {
        public double[] Samples { get; private set; }
        public double SampleRateHz { get; private set; }
        public int[] Boundaries { get; private set; }
        public string SourceName { get; private set; }
        public string ProvenanceNote { get; private set; }
        public int OriginalSamples { get; private set; }
        public int LedgerEntries { get; private set; }
        public long TotalReportedMissing { get; private set; }
        public bool Interrupted { get; private set; }

        private WelchPsdCaptureSnapshot() { }

        /// <summary>Copy at most maxSamples from the beginning of the file.
        /// Both the payload and its relevant seam indices are copied; later
        /// changes to the original capture do not alter this snapshot. The
        /// caller must establish payload integrity (for files, use the normal
        /// checksum-verifying loader); Recovered=false on an arbitrary
        /// CaptureData object does not itself prove a checksum was verified.
        /// No absence of REPORTED gaps proves uninterrupted physical capture.</summary>
        public static WelchPsdCaptureSnapshot FromCapture(CaptureData capture, int maxSamples, string sourceName)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            if (maxSamples < 2) throw new ArgumentOutOfRangeException("maxSamples");
            int[] allBoundaries = WelchPsd.CheckedCaptureBoundaries(capture);
            int count = Math.Min(maxSamples, capture.Samples.Length);
            if (count < 2) throw new ArgumentException("The capture contains fewer than two samples.", "capture");
            var data = new double[count];
            Array.Copy(capture.Samples, data, count);
            var inside = new List<int>();
            for (int i = 0; i < allBoundaries.Length && allBoundaries[i] < count; i++)
                inside.Add(allBoundaries[i]);
            string provenance = capture.Provenance == null
                ? "legacy provenance absent: RAW assumed, not verified"
                : SpectrumEligibility.Evaluate(capture.Provenance).RepresentationName + " (recorded provenance)";
            return new WelchPsdCaptureSnapshot
            {
                Samples = data,
                SampleRateHz = capture.SampleRateHz,
                Boundaries = inside.ToArray(),
                SourceName = string.IsNullOrEmpty(sourceName) ? "capture" : sourceName,
                ProvenanceNote = provenance,
                OriginalSamples = capture.Samples.Length,
                LedgerEntries = capture.Gaps == null ? 0 : capture.Gaps.Length,
                TotalReportedMissing = capture.GapsTotalMissing,
                Interrupted = capture.Interrupted
            };
        }
    }

    public static class WelchPsdCsv
    {
        /// <summary>Write full-resolution, linear PSD bins (including true
        /// zeros), plus # metadata rows. The caller owns the writer. Input
        /// units are not inferred: V²/Hz applies only if input values are in
        /// volts. The source name is a display label, not a path authority.</summary>
        public static void Write(TextWriter writer, WelchPsdResult result, WelchPsdCaptureSnapshot source)
        {
            if (writer == null) throw new ArgumentNullException("writer");
            if (result == null) throw new ArgumentNullException("result");
            if (source == null) throw new ArgumentNullException("source");
            if (result.SampleRateHz != source.SampleRateHz || result.GateEndExclusive > source.Samples.Length)
                throw new ArgumentException("The result does not match the supplied source snapshot.", "source");
            if (result.FrequenciesHz == null || result.Density == null || result.FrequenciesHz.Length != result.Density.Length)
                throw new ArgumentException("The result has inconsistent arrays.", "result");
            Row(writer, "# source", source.SourceName);
            Row(writer, "# provenance", source.ProvenanceNote);
            Row(writer, "# continuity", "known seams split frames; unreported gaps are not ruled out");
            Row(writer, "# interrupted", source.Interrupted ? "yes, stored prefix only" : "no flag");
            Row(writer, "# source_samples_retained", source.Samples.Length.ToString(CultureInfo.InvariantCulture));
            Row(writer, "# source_samples_original", source.OriginalSamples.ToString(CultureInfo.InvariantCulture));
            Row(writer, "# ledger_entries_original", source.LedgerEntries.ToString(CultureInfo.InvariantCulture));
            Row(writer, "# reported_missing_samples_original", source.TotalReportedMissing.ToString(CultureInfo.InvariantCulture));
            Row(writer, "# fs_hz", Format(result.SampleRateHz));
            Row(writer, "# gate_start_inclusive", result.GateStartIndex.ToString(CultureInfo.InvariantCulture));
            Row(writer, "# gate_end_exclusive", result.GateEndExclusive.ToString(CultureInfo.InvariantCulture));
            Row(writer, "# known_boundaries_inside_gate", result.BoundariesInsideGate.ToString(CultureInfo.InvariantCulture));
            var seamIndices = new string[source.Boundaries.Length];
            for (int i = 0; i < seamIndices.Length; i++)
                seamIndices[i] = source.Boundaries[i].ToString(CultureInfo.InvariantCulture);
            Row(writer, "# seam_indices_retained_prefix", string.Join("|", seamIndices));
            Row(writer, "# window", result.Window.ToString());
            if (result.WindowParameter.HasValue)
                Row(writer, "# window_parameter", Format(result.WindowParameter.Value));
            Row(writer, "# remove_mean_per_frame", result.MeanRemovedPerFrame ? "yes" : "no");
            Row(writer, "# frame_length", result.FrameLength.ToString(CultureInfo.InvariantCulture));
            Row(writer, "# overlap_samples", result.OverlapSamples.ToString(CultureInfo.InvariantCulture));
            Row(writer, "# averages", result.Averages.ToString(CultureInfo.InvariantCulture));
            Row(writer, "# runs_used", result.RunsUsed.ToString(CultureInfo.InvariantCulture));
            Row(writer, "# runs_too_short", result.RunsTooShort.ToString(CultureInfo.InvariantCulture));
            Row(writer, "# unused_samples", result.UnusedSamples.ToString(CultureInfo.InvariantCulture));
            Row(writer, "# bin_width_hz", Format(result.BinWidthHz));
            Row(writer, "# enbw_hz", Format(result.EquivalentNoiseBandwidthHz));
            Row(writer, "# units", "input-unit squared per Hz; V^2/Hz only if the input is volts");
            writer.WriteLine("frequency_hz,psd_input_unit_squared_per_hz");
            for (int i = 0; i < result.Density.Length; i++)
                writer.WriteLine(Format(result.FrequenciesHz[i]) + "," + Format(result.Density[i]));
        }

        private static string Format(double value) { return value.ToString("R", CultureInfo.InvariantCulture); }
        private static void Row(TextWriter writer, string key, string value)
        {
            writer.Write(key);
            writer.Write(',');
            // Prefixing the nonnumeric text also prevents a filename that
            // starts with '=', '+', '-' or '@' becoming a spreadsheet formula.
            // The leading apostrophe is metadata, not a measured value.
            int first = 0;
            while (first < value.Length && char.IsWhiteSpace(value[first])) first++;
            if (first < value.Length && (value[first] == '=' || value[first] == '+' || value[first] == '-' || value[first] == '@'))
                value = "'" + value;
            writer.Write('"');
            writer.Write(value.Replace("\"", "\"\""));
            writer.WriteLine('"');
        }
    }
}
