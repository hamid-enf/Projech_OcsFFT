// =====================================================================
// ENF OcsFFT — Core / Capture / LogicCsvExport.cs
// ---------------------------------------------------------------------------
// R159 (the Logic Analyzer gap he named: «خروجی رکورد خام»). VCD exists and
// the decode rows export as CSV, but the RECORD itself did not — so no
// spreadsheet, no Python, no second opinion on our own numbers.
//
// TWO exports, because they answer two different questions:
//   * RunLength — preserves selected RETAINED levels: one row per CHANGE
//     and one at each known segment start. This cannot recover missing samples
//     or prove raw hardware capture. This is the default.
//   * Samples — every Nth sample, for tools that want a uniform time grid;
//     the stride is written into the header so nobody re-guesses it.
//
// Numbers are invariant (a machine reads this file, not a locale), the lane
// order is fixed (D0 first), and the file says which lane is which.
// =====================================================================

using System;
using System.Globalization;
using System.IO;
using System.Text;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Devices;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>Write a logic capture as CSV.</summary>
    public static class LogicCsvExport
    {
        private static string Inv(double value, string format)
        {
            return value.ToString(format, CultureInfo.InvariantCulture);
        }

        /// <summary>R174.2: the lane mask the analyzer's Lanes page sets —
        /// null (or all-true) means every lane. A lane that is switched OFF
        /// is not a column in the file and is not a net in the VCD, so an
        /// export can never disagree with the picture the user framed.</summary>
        private static bool LaneShown(bool[] laneMask, int lane)
        {
            return laneMask == null || (lane < laneMask.Length && laneMask[lane]);
        }

        /// <summary>R647 (B05): the axis this file is drawn on — the same
        /// decision the VCD makes, from the same rule, so the two exports
        /// of one capture can never disagree about when a sample
        /// happened.</summary>
        private struct CsvAxis
        {
            public long Start;
            public int[] Seams;
            public long[] Gaps;
            public bool Elapsed;

            public static CsvAxis For(LogicCapture capture, int[] seams)
            {
                var axis = new CsvAxis();
                if (capture.StartSampleIndex < 0)
                    throw new NotSupportedException("A record cannot start before the acquisition did.");
                axis.Start = capture.AxisStartSampleIndex;
                axis.Seams = seams;
                axis.Gaps = LogicGap.Aligned(seams, capture.SegmentGapSamples)
                    ? capture.SegmentGapSamples : null;
                axis.Elapsed = LogicGap.AxisIsElapsed(axis.Start, seams, axis.Gaps);
                return axis;
            }

            public long IndexOf(int sample)
            {
                return Elapsed
                    ? LogicGap.ElapsedIndex(Start, sample, Seams, Gaps)
                    : sample;
            }
        }

        private static void Header(TextWriter writer, LogicCapture capture, string comment, bool[] laneMask,
            DeviceCapabilities caps, int[] seams, CsvAxis axis)
        {
            writer.Write("# ENF logic record — ");
            writer.WriteLine(comment);
            writer.Write("# sample rate ");
            writer.Write(Inv(capture.SampleRateHz, "0.###"));
            writer.Write(" Hz · ");
            writer.Write(capture.SampleCount.ToString("N0", CultureInfo.InvariantCulture));
            writer.Write(" samples · ");
            int shown = 0;
            for (int lane = 0; lane < capture.LaneCount; lane++)
            {
                if (LaneShown(laneMask, lane)) shown++;
            }
            writer.Write(shown.ToString(CultureInfo.InvariantCulture));
            writer.WriteLine(" of " + capture.LaneCount.ToString(CultureInfo.InvariantCulture)
                + " lanes (a lane switched off in the analyzer is not a column here)");
            // R174.2: the column NAMES the MCU pin — the map has one home
            // (LogicLaws.PinName) and a spreadsheet reads the same names the
            // analyzer's rail shows.
            writer.Write("sample,time_s,word");
            for (int lane = 0; lane < capture.LaneCount; lane++)
            {
                if (!LaneShown(laneMask, lane)) continue;
                writer.Write(',');
                writer.Write("D" + lane.ToString(CultureInfo.InvariantCulture));
            }
            writer.WriteLine();
            writer.Write("# lanes:");
            for (int lane = 0; lane < capture.LaneCount; lane++)
            {
                if (!LaneShown(laneMask, lane)) continue;
                writer.Write(' ');
                writer.Write(LogicLaws.BoardLaneName(caps, lane, capture.LaneCount));
            }
            writer.WriteLine();
            if (axis.Elapsed && seams.Length == 0)
            {
                writer.WriteLine("# ENF record_start_sample="
                    + axis.Start.ToString(CultureInfo.InvariantCulture)
                    + "; time_s is elapsed acquisition time, not time since this record");
            }
            if (seams.Length > 0)
            {
                if (axis.Elapsed)
                {
                    // R647 (B05): every hole measured, so time_s is real
                    // elapsed time and the sample column stays the
                    // retained index it has always been.
                    writer.WriteLine("# ENF discontinuity metadata: retained sample indices; "
                        + "every missing duration is measured; time_s is elapsed acquisition time");
                    writer.WriteLine("# ENF record_start_sample="
                        + axis.Start.ToString(CultureInfo.InvariantCulture)
                        + "; total missing samples="
                        + LogicGap.TotalMissing(seams, axis.Gaps).ToString(CultureInfo.InvariantCulture));
                }
                else
                {
                    writer.WriteLine("# ENF discontinuity metadata: retained sample indices; missing duration unknown; time_s uses concatenated retained samples, not elapsed time");
                }
                for (int i = 0; i < seams.Length; i++)
                {
                    writer.Write("# ENF discontinuity before retained sample="
                        + seams[i].ToString(CultureInfo.InvariantCulture));
                    long missing = LogicGap.MissingAt(seams, axis.Gaps, i);
                    if (LogicGap.IsKnown(missing))
                        writer.Write(" missing_samples=" + missing.ToString(CultureInfo.InvariantCulture));
                    writer.WriteLine();
                }
            }
        }

        private static void Row(TextWriter writer, LogicCapture capture, int sample, bool[] laneMask,
            uint wordMask, CsvAxis axis)
        {
            uint word = capture.Words[sample] & wordMask;
            writer.Write(sample.ToString(CultureInfo.InvariantCulture));
            writer.Write(',');
            // The legacy nine fractional digits are sufficient through
            // 1 GHz. Above that, fixed nanosecond rounding can collapse
            // adjacent samples, so use a round-trip numeric representation.
            // R647 (B05): the time column follows the axis — the retained
            // index when nobody measured the holes (today's file), the
            // acquisition index when everybody did.
            writer.Write(Inv(axis.IndexOf(sample) / capture.SampleRateHz,
                capture.SampleRateHz > 1e9 ? "R" : "0.#########"));
            writer.Write(',');
            writer.Write(word.ToString(CultureInfo.InvariantCulture));
            for (int lane = 0; lane < capture.LaneCount; lane++)
            {
                if (!LaneShown(laneMask, lane)) continue;
                writer.Write(',');
                writer.Write(((word >> lane) & 1u) == 1u ? '1' : '0');
            }
            writer.WriteLine();
        }

        /// <summary>One row per selected-lane change, first sample, and known
        /// segment start. Preserves retained levels, not missing data or wall
        /// time. Returns the number of data rows written.</summary>
        public static int SaveRunLength(string path, LogicCapture capture)
        {
            return SaveRunLength(path, capture, null);
        }

        /// <summary>The same file with a lane mask (R174.2).</summary>
        public static int SaveRunLength(string path, LogicCapture capture, bool[] laneMask)
        {
            return SaveRunLength(path, capture, laneMask, null);
        }

        /// <summary>Selected lanes only, with optional board-specific labels.</summary>
        public static int SaveRunLength(string path, LogicCapture capture, bool[] laneMask, DeviceCapabilities caps)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A CSV path is required.");
            if (capture == null) throw new ArgumentNullException("capture");
            int rows = 0;
            int[] seams = LogicFilter.BuildSeamIndexArray(capture.SampleCount,
                capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            uint wordMask = LogicLaws.ExportWordMask(laneMask, capture.LaneCount);
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                string description = seams.Length == 0
                    ? "run-length: one row per selected-lane CHANGE (lossless for selected lanes)"
                    : "run-length: one row per selected-lane CHANGE (lossless for selected retained samples)";
                CsvAxis axis = CsvAxis.For(capture, seams);
                Header(writer, capture, description, laneMask, caps, seams, axis);
                Row(writer, capture, 0, laneMask, wordMask, axis);
                rows++;
                uint previous = capture.Words[0] & wordMask;
                int seamIndex = 0;
                for (int i = 1; i < capture.SampleCount; i++)
                {
                    uint here = capture.Words[i] & wordMask;
                    bool isSeam = seamIndex < seams.Length && i == seams[seamIndex];
                    if (isSeam) seamIndex++;
                    // Even an unchanged level starts a distinct segment: a
                    // reader must never infer continuity through the gap.
                    if (here == previous && !isSeam) continue;
                    Row(writer, capture, i, laneMask, wordMask, axis);
                    rows++;
                    previous = here;
                }
            }
            return rows;
        }

        /// <summary>Every <paramref name="stride"/>-th sample on a uniform
        /// grid (the last sample always included). Returns the rows written.</summary>
        public static int SaveSamples(string path, LogicCapture capture, int stride)
        {
            return SaveSamples(path, capture, stride, null);
        }

        /// <summary>The same grid with a lane mask (R174.2).</summary>
        public static int SaveSamples(string path, LogicCapture capture, int stride, bool[] laneMask)
        {
            return SaveSamples(path, capture, stride, laneMask, null);
        }

        /// <summary>Selected lanes on a uniform grid, with optional board-specific labels.</summary>
        public static int SaveSamples(string path, LogicCapture capture, int stride, bool[] laneMask, DeviceCapabilities caps)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A CSV path is required.");
            if (capture == null) throw new ArgumentNullException("capture");
            if (stride < 1) stride = 1;
            int rows = 0;
            int[] seams = LogicFilter.BuildSeamIndexArray(capture.SampleCount,
                capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            uint wordMask = LogicLaws.ExportWordMask(laneMask, capture.LaneCount);
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                CsvAxis axis = CsvAxis.For(capture, seams);
                Header(writer, capture, "uniform stride in retained sample indices "
                    + stride.ToString(CultureInfo.InvariantCulture)
                    + " (last retained sample also included; elapsed time need not be uniform)",
                    laneMask, caps, seams, axis);
                for (long i = 0; i < capture.SampleCount; i += stride)
                {
                    Row(writer, capture, (int)i, laneMask, wordMask, axis);
                    rows++;
                }
                int last = capture.SampleCount - 1;
                if (last >= 0 && last % stride != 0)
                {
                    Row(writer, capture, last, laneMask, wordMask, axis);
                    rows++;
                }
            }
            return rows;
        }

        /// <summary>The stride a 1 s record needs to stay near
        /// <paramref name="maxRows"/> rows (the UI's honest default).</summary>
        public static int StrideFor(int sampleCount, int maxRows)
        {
            if (maxRows < 2) maxRows = 2;
            if (sampleCount <= maxRows) return 1;
            return (int)Math.Ceiling(sampleCount / (double)maxRows);
        }
    }
}
