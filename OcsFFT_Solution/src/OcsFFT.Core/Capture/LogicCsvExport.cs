// =====================================================================
// ENF OcsFFT — Core / Capture / LogicCsvExport.cs
// ---------------------------------------------------------------------------
// R159 (the Logic Analyzer gap he named: «خروجی رکورد خام»). VCD exists and
// the decode rows export as CSV, but the RECORD itself did not — so no
// spreadsheet, no Python, no second opinion on our own numbers.
//
// TWO exports, because they answer two different questions:
//   * RunLength — lossless and small: one row per CHANGE (sample, time, the
//     bus word, every lane). A 5 M-sample capture with 400 k edges is 400 k
//     rows, and no edge is lost. This is the default.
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

        private static void Header(TextWriter writer, LogicCapture capture, string comment, bool[] laneMask,
            DeviceCapabilities caps)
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
        }

        private static void Row(TextWriter writer, LogicCapture capture, int sample, bool[] laneMask, uint wordMask)
        {
            uint word = capture.Words[sample] & wordMask;
            writer.Write(sample.ToString(CultureInfo.InvariantCulture));
            writer.Write(',');
            writer.Write(Inv(sample / capture.SampleRateHz, "0.#########"));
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

        /// <summary>Lossless, one row per change (plus the first sample).
        /// Returns the number of data rows written.</summary>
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
            uint wordMask = LogicLaws.ExportWordMask(laneMask, capture.LaneCount);
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                Header(writer, capture, "run-length: one row per selected-lane CHANGE (lossless for selected lanes)", laneMask, caps);
                Row(writer, capture, 0, laneMask, wordMask);
                rows++;
                uint previous = capture.Words[0] & wordMask;
                for (int i = 1; i < capture.SampleCount; i++)
                {
                    uint here = capture.Words[i] & wordMask;
                    if (here == previous) continue;
                    Row(writer, capture, i, laneMask, wordMask);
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
            uint wordMask = LogicLaws.ExportWordMask(laneMask, capture.LaneCount);
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                Header(writer, capture, "uniform grid, stride " + stride.ToString(CultureInfo.InvariantCulture), laneMask, caps);
                for (int i = 0; i < capture.SampleCount; i += stride)
                {
                    Row(writer, capture, i, laneMask, wordMask);
                    rows++;
                }
                int last = capture.SampleCount - 1;
                if (last >= 0 && last % stride != 0)
                {
                    Row(writer, capture, last, laneMask, wordMask);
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
