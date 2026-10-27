// =====================================================================
// ENF OcsFFT — Core / Capture / LaneMeasurementExport.cs
// ---------------------------------------------------------------------------
// R174.5 — the per-lane MEASUREMENT table, written out.
//
// His bench: «اینا را هم بایستی وقت داده بشن با داده واقعی» — the lanes must be
// measured against the real record, in real units, not shown as a column of
// sample counts. LaneMeasurements already computes the honest report (complete
// pulses only, NaN when not measurable); this class writes those numbers and
// nothing else.
//
// THE LAW:
//   * one row per lane the analyzer READS — a lane switched off is not in the
//     file (the same mask the CSV and the VCD honour);
//   * every time is in SECONDS (a sample count is a property of the rate, and
//     the rate is the user's — a file must survive it);
//   * a number that cannot be measured is written as `n/a`, never as 0;
//   * the header names the rate and each lane's MCU pin, so the file explains
//     itself without the window that produced it.
// =====================================================================

using System;
using System.Globalization;
using System.IO;
using System.Text;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Devices;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>R174.5: the measurement table as CSV.</summary>
    public static class LaneMeasurementExport
    {
        /// <summary>The columns, in order — the header is this list, so a
        /// reader can rely on the position.</summary>
        public static readonly string[] Columns =
        {
            "lane", "pin", "edges", "rising", "falling",
            "f_hz", "duty_pct", "duty_res_pct",
            "high_min_s", "high_mean_s", "high_max_s", "high_sd_s",
            "low_min_s", "low_mean_s", "low_max_s", "low_sd_s",
            "period_mean_s", "period_sd_s",
            "first_edge_s", "last_edge_s"
        };

        private static string Num(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return "n/a";
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }

        private static bool Shown(bool[] laneMask, int lane)
        {
            return laneMask == null || (lane < laneMask.Length && laneMask[lane]);
        }

        /// <summary>Write the table and return the number of lane rows.
        /// <paramref name="laneCount"/> is the catalogue's size (16); only the
        /// lanes the mask keeps are measured and written.</summary>
        public static int Save(string path, LogicCapture capture, bool[] laneMask, int laneCount)
        {
            return Save(path, capture, laneMask, laneCount, null);
        }

        /// <summary>Write selected lanes, naming pins from the given board profile.</summary>
        public static int Save(string path, LogicCapture capture, bool[] laneMask, int laneCount, DeviceCapabilities caps)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A CSV path is required.");
            if (capture == null) throw new ArgumentNullException("capture");
            if (laneCount <= 0 || laneCount > 32) laneCount = capture.LaneCount;
            laneCount = Math.Min(laneCount, capture.LaneCount);
            int rows = 0;
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                writer.Write("# ENF logic measurement — one row per lane the analyzer reads\n");
                writer.Write("# sample rate ");
                writer.Write(capture.SampleRateHz.ToString("G17", CultureInfo.InvariantCulture));
                writer.Write(" Hz · ");
                writer.Write(capture.SampleCount.ToString(CultureInfo.InvariantCulture));
                writer.WriteLine(" samples");
                writer.Write("# times in SECONDS · n/a = not measurable (never zero) · ");
                writer.WriteLine("complete pulses only (a leading or trailing partial pulse is never invented)");
                writer.Write("# lanes:");
                for (int lane = 0; lane < laneCount; lane++)
                {
                    if (!Shown(laneMask, lane)) continue;
                    writer.Write(' ');
                    writer.Write(LogicLaws.BoardLaneName(caps, lane, capture.LaneCount));
                }
                writer.WriteLine();
                for (int c = 0; c < Columns.Length; c++)
                {
                    if (c > 0) writer.Write(',');
                    writer.Write(Columns[c]);
                }
                writer.WriteLine();

                for (int lane = 0; lane < laneCount; lane++)
                {
                    if (!Shown(laneMask, lane)) continue;
                    LaneMeasurementReport r = LaneMeasurements.Measure(capture, lane);
                    writer.Write(lane.ToString(CultureInfo.InvariantCulture));
                    writer.Write(',');
                    string pinName = LogicLaws.BoardPinName(caps, lane);
                    writer.Write(pinName.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) >= 0
                        ? "\"" + pinName.Replace("\"", "\"\"") + "\"" : pinName);
                    writer.Write(',');
                    writer.Write(r.EdgeCount.ToString(CultureInfo.InvariantCulture));
                    writer.Write(',');
                    writer.Write(r.RisingCount.ToString(CultureInfo.InvariantCulture));
                    writer.Write(',');
                    writer.Write(r.FallingCount.ToString(CultureInfo.InvariantCulture));
                    writer.Write(',');
                    writer.Write(Num(r.FrequencyHz));
                    writer.Write(',');
                    writer.Write(Num(r.DutyCyclePercent));
                    writer.Write(',');
                    writer.Write(Num(r.DutyResolutionPercent));
                    writer.Write(',');
                    writer.Write(Num(r.HighMinSeconds));
                    writer.Write(',');
                    writer.Write(Num(r.HighMeanSeconds));
                    writer.Write(',');
                    writer.Write(Num(r.HighMaxSeconds));
                    writer.Write(',');
                    writer.Write(Num(r.HighStdSeconds));
                    writer.Write(',');
                    writer.Write(Num(r.LowMinSeconds));
                    writer.Write(',');
                    writer.Write(Num(r.LowMeanSeconds));
                    writer.Write(',');
                    writer.Write(Num(r.LowMaxSeconds));
                    writer.Write(',');
                    writer.Write(Num(r.LowStdSeconds));
                    writer.Write(',');
                    writer.Write(Num(r.PeriodMeanSeconds));
                    writer.Write(',');
                    writer.Write(Num(r.PeriodStdSeconds));
                    writer.Write(',');
                    writer.Write(Num(r.FirstEdgeSeconds));
                    writer.Write(',');
                    writer.Write(Num(r.LastEdgeSeconds));
                    writer.WriteLine();
                    rows++;
                }
            }
            return rows;
        }
    }
}
