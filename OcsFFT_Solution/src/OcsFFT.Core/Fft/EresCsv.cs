// =====================================================================
// ENF OcsFFT — Core / Fft / EresCsv.cs
// Full-resolution block means paired with the bounded capture snapshot.
// =====================================================================
using System;
using System.Globalization;
using System.IO;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Fft
{
    public static class EresCsv
    {
        /// <summary>Write the output blocks and their retained input indices.
        /// The same arrays used by Apply must belong to source, and must not
        /// have been mutated since analysis. Reference identity prevents an
        /// accidental pairing with a different snapshot; it does not verify
        /// a checksum or detect external mutation. The writer remains owned
        /// by the caller. Input units are not inferred.</summary>
        public static void Write(TextWriter writer, EresResult result, WelchPsdCaptureSnapshot source)
        {
            if (writer == null) throw new ArgumentNullException("writer");
            if (result == null) throw new ArgumentNullException("result");
            if (source == null) throw new ArgumentNullException("source");
            if (!ReferenceEquals(result.SourceSamples, source.Samples)
                || !ReferenceEquals(result.SourceBoundaries, source.Boundaries)
                || result.InputSampleRateHz != source.SampleRateHz)
                throw new ArgumentException("The result was not calculated from this snapshot.", "source");
            Validate(result, source);

            Row(writer, "# source", source.SourceName);
            Row(writer, "# provenance", source.ProvenanceNote);
            Row(writer, "# analysis", "block mean; ideal independent-noise model is not measured ENOB");
            Row(writer, "# continuity", "reported seams split blocks; unreported gaps cannot be ruled out");
            Row(writer, "# index_clock", "retained sample indices, not wall time across gaps");
            Row(writer, "# interrupted", source.Interrupted ? "yes, stored prefix only" : "no flag");
            Row(writer, "# source_samples_retained", Integer(source.Samples.Length));
            Row(writer, "# source_samples_original", Integer(source.OriginalSamples));
            Row(writer, "# ledger_entries_original", Integer(source.LedgerEntries));
            Row(writer, "# reported_missing_samples_original", source.TotalReportedMissing.ToString(CultureInfo.InvariantCulture));
            writer.Write("# seam_indices_retained_prefix,\"");
            for (int i = 0; i < source.Boundaries.Length; i++)
            {
                if (i != 0) writer.Write('|');
                writer.Write(Integer(source.Boundaries[i]));
            }
            writer.WriteLine('"');
            Row(writer, "# input_fs_hz", Number(result.InputSampleRateHz));
            Row(writer, "# output_fs_hz", Number(result.OutputSampleRateHz));
            Row(writer, "# factor", Integer(result.Factor));
            Row(writer, "# center_delay_input_samples", Number(result.GroupDelayInputSamples));
            Row(writer, "# ideal_noise_sigma_ratio", Number(result.IdealNoiseStandardDeviationRatio));
            Row(writer, "# ideal_noise_equivalent_bits_not_enob", Number(result.IdealNoiseBits));
            Row(writer, "# boxcar_gain_at_output_nyquist", Number(result.OutputNyquistMagnitude));
            Row(writer, "# input_runs", Integer(result.InputRuns));
            Row(writer, "# runs_too_short", Integer(result.RunsTooShort));
            Row(writer, "# discarded_tail_samples", Integer(result.DiscardedTailSamples));
            Row(writer, "# units", "input units; volts only if the input is volts");
            writer.WriteLine("source_run_1_based,block_start_inclusive,block_end_exclusive,center_retained_sample,value_input_units");
            for (int r = 0; r < result.Runs.Length; r++)
            {
                EresRun run = result.Runs[r];
                for (int i = 0; i < run.OutputCount; i++)
                {
                    int start = run.InputStart + i * result.Factor;
                    writer.Write(Integer(run.SourceRun));
                    writer.Write(','); writer.Write(Integer(start));
                    writer.Write(','); writer.Write(Integer(start + result.Factor));
                    writer.Write(','); writer.Write(Number(start + result.GroupDelayInputSamples));
                    writer.Write(','); writer.WriteLine(Number(result.Values[run.OutputStart + i]));
                }
            }
        }

        private static void Validate(EresResult result, WelchPsdCaptureSnapshot source)
        {
            if (result.Values == null || result.Runs == null || source.Boundaries == null
                || result.InputSamples != source.Samples.Length
                || result.Factor < 2 || result.Factor > 64 || (result.Factor & (result.Factor - 1)) != 0
                || result.OutputSampleRateHz != result.InputSampleRateHz / result.Factor
                || result.InputRuns != source.Boundaries.Length + 1)
                throw new ArgumentException("The result metadata is inconsistent.", "result");
            int start = 0, outAt = 0, runAt = 0, shortRuns = 0, discarded = 0;
            for (int r = 0; r < result.InputRuns; r++)
            {
                int end = r < source.Boundaries.Length ? source.Boundaries[r] : source.Samples.Length;
                if (end <= start || end > source.Samples.Length
                    || (r < source.Boundaries.Length && end == source.Samples.Length))
                    throw new ArgumentException("The source boundaries changed or are invalid.", "source");
                int complete = (end - start) / result.Factor;
                int tail = end - start - complete * result.Factor;
                discarded += tail;
                if (complete == 0) shortRuns++;
                else
                {
                    if (runAt >= result.Runs.Length) throw new ArgumentException("The result run mapping is incomplete.", "result");
                    EresRun run = result.Runs[runAt++];
                    if (run.SourceRun != r + 1 || run.InputStart != start || run.InputEndExclusive != end
                        || run.OutputStart != outAt || run.OutputCount != complete || run.DiscardedTailSamples != tail)
                        throw new ArgumentException("The result run mapping is inconsistent.", "result");
                    outAt += complete;
                }
                start = end;
            }
            if (runAt != result.Runs.Length || outAt != result.Values.Length
                || shortRuns != result.RunsTooShort || discarded != result.DiscardedTailSamples)
                throw new ArgumentException("The result counts are inconsistent.", "result");
            for (int i = 0; i < result.Values.Length; i++)
                if (double.IsNaN(result.Values[i]) || double.IsInfinity(result.Values[i]))
                    throw new ArgumentException("The result contains a non-finite value.", "result");
        }

        private static string Integer(int value) { return value.ToString(CultureInfo.InvariantCulture); }
        private static string Number(double value) { return value.ToString("R", CultureInfo.InvariantCulture); }
        private static void Row(TextWriter writer, string key, string value)
        {
            writer.Write(key); writer.Write(',');
            // Source names are data, not spreadsheet formulas. Some
            // importers trim leading whitespace before interpreting a cell.
            int first = 0;
            while (first < value.Length && char.IsWhiteSpace(value[first])) first++;
            if (first < value.Length && (value[first] == '=' || value[first] == '+'
                || value[first] == '-' || value[first] == '@'))
                value = "'" + value;
            writer.Write('"'); writer.Write(value.Replace("\"", "\"\"")); writer.WriteLine('"');
        }
    }
}
