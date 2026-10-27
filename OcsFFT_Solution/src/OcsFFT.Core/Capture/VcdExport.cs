// =====================================================================
// ENF OcsFFT — Core / Capture / VcdExport.cs
// ---------------------------------------------------------------------------
// R126 (Epoch 3.5, A1 — the FPGA path): the VCD (Value Change Dump)
// writer. A logic capture (LogicCapture: packed bus words) becomes a
// standard IEEE-1364 VCD that GTKWave, Icarus, ModelSim and Vivado open
// natively.
//
// Honest time handling: the timescale is chosen from the standard ladder
// (1 s .. 1 ps) as the COARSEST unit whose per-sample step is an integer
// (1 MS/s -> "1 us", step 1; 10 GS/s -> "100 ps"; 2.5 MS/s -> "100 ns",
// step 4). When the sample period is not an integer multiple of any unit
// (e.g. 3 MS/s), the file falls back to 1 ps with per-sample rounding
// and SAYS SO in a $comment — never a silent distortion.
//
// Deterministic by construction: no $date (same capture -> identical
// file; the golden tests rely on it).
//
// R102 (S17a3-08, his V2 line-by-line report — «ظرفیت خالی و رانش
// کوانتیزه»):
//   * THE DRIFT LAW: the quantized arm used to stamp s * step with
//     step = round(period in ps) — the error accumulated LINEARLY (at
//     3 MS/s, a third of a picosecond per sample: sample 1,000,000
//     landed 333 ns late) while the $comment claimed "never a silent
//     distortion". Now the timestamp of sample s is the NEAREST
//     picosecond to its true time — round(s * period / 1 ps) — the
//     error bounded at half a tick at EVERY sample, never accumulating.
//     The integral arm keeps s * step (exact long arithmetic,
//     bit-identical to every existing golden).
//   * THE CAPACITY LAW: the builder was born EMPTY (capacity 16) and
//     doubled its way up through every growth event (each a full copy).
//     Now a counting pass sizes it from the capture's own truth (the
//     change count — a flat capture sizes tiny, a busy capture sizes
//     full; never a magic constant), and Save() STREAMS to the file
//     through a TextWriter — the whole string is never alive.
// =====================================================================

using System;
using System.Globalization;
using System.IO;
using System.Text;
using Enf.OcsFFT.Core.Signals;   // LogicCapture (caught in desk-check: a Capture-namespace file referencing the Signals model)

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>Writes logic captures as standard VCD files.</summary>
    public static class VcdExport
    {
        // coarsest first: the first unit with an integral step wins
        private static readonly double[] UnitSeconds =
        {
            1e0, 1e-1, 1e-2, 1e-3, 1e-4, 1e-5, 1e-6, 1e-7, 1e-8, 1e-9, 1e-10, 1e-11, 1e-12
        };
        private static readonly string[] UnitLabels =
        {
            "1 s", "100 ms", "10 ms", "1 ms", "100 us", "10 us", "1 us",
            "100 ns", "10 ns", "1 ns", "100 ps", "10 ps", "1 ps"
        };

        /// <summary>The VCD text for a logic capture.</summary>
        public static string Export(LogicCapture capture)
        {
            return Export(capture, null);
        }

        /// <summary>R174.2: the same document with the analyzer's lane mask —
        /// a lane switched OFF is not a net in the VCD.</summary>
        public static string Export(LogicCapture capture, bool[] laneMask)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            // R102: the counting pass sizes the builder — never born empty
            // to double its way up (a flat capture sizes tiny, a busy one
            // full; the capture's own truth, never a magic constant)
            var sb = new StringBuilder(CapacityFor(capture, laneMask));
            using (var writer = new StringWriter(sb, CultureInfo.InvariantCulture))
            {
                WriteVcd(writer, capture, laneMask);
            }
            return sb.ToString();
        }

        /// <summary>Write the VCD file (R102: STREAMED through a
        /// TextWriter — the whole string is never alive).</summary>
        public static void Save(string path, LogicCapture capture)
        {
            Save(path, capture, null);
        }

        /// <summary>R174.2: the same file with the analyzer's lane mask.</summary>
        public static void Save(string path, LogicCapture capture, bool[] laneMask)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            if (capture == null) throw new ArgumentNullException("capture");
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(false), 64 * 1024))
            {
                WriteVcd(writer, capture, laneMask);
            }
        }

        private static bool Shown(bool[] laneMask, int lane)
        {
            return laneMask == null || (lane < laneMask.Length && laneMask[lane]);
        }

        /// <summary>R102: the builder's capacity, from the capture's own
        /// truth — one O(N) counting pass (no allocation) over the change
        /// count. lanes x 36 covers the $var line (~24 with a two-digit id)
        /// plus the #0 initial value line (3) plus header slack; a change
        /// block is '#'+digits+'\\n' plus 3 chars per changed lane (an
        /// upper bound at every lane width).</summary>
        private static int CapacityFor(LogicCapture capture, bool[] laneMask)
        {
            int changes = 0;
            uint mask = LogicLaws.ExportWordMask(laneMask, capture.LaneCount);
            uint previous = capture.Words[0] & mask;
            for (int s = 1; s < capture.Words.Length; s++)
            {
                uint word = capture.Words[s] & mask;
                if (word != previous) changes++;
                previous = word;
            }
            return 96 + capture.LaneCount * 36 + changes * (24 + 3 * capture.LaneCount);
        }

        /// <summary>The VCD body, writer-agnostic (R102): Export rides a
        /// pre-sized StringWriter, Save rides a StreamWriter to the file —
        /// the text is identical by construction (determinism).</summary>
        private static void WriteVcd(TextWriter writer, LogicCapture capture, bool[] laneMask)
        {
            // ---- the timescale: coarsest integral unit, else 1 ps + note --
            double period = 1.0 / capture.SampleRateHz;
            string label = null;
            long step = 0;
            for (int i = 0; i < UnitSeconds.Length; i++)
            {
                double raw = period / UnitSeconds[i];
                if (raw >= 1.0 && Math.Abs(raw - Math.Round(raw)) < 1e-6)
                {
                    label = UnitLabels[i];
                    step = (long)Math.Round(raw);
                    break;
                }
            }
            bool quantized = label == null;
            if (quantized)
            {
                label = "1 ps";
                step = Math.Max(1, (long)Math.Round(period / 1e-12));
            }

            writer.Write("$version ENF OcsFFT ");
            writer.Write(RoundToken());
            writer.Write(" $end\n");
            if (quantized)
            {
                // R102: the honest story the code now keeps — each stamp is
                // the NEAREST tick to the true time; the error is bounded
                // and cannot accumulate (the old stamp multiplied one
                // rounding through every sample that followed)
                writer.Write("$comment times quantized to 1 ps (the sample period is not an integer multiple) - each timestamp is the nearest picosecond to the true sample time; the error is bounded at 0.5 ps and never accumulates $end\n");
            }
            writer.Write("$timescale ");
            writer.Write(label);
            writer.Write(" $end\n");
            writer.Write("$scope module enf $end\n");
            for (int lane = 0; lane < capture.LaneCount; lane++)
            {
                if (!Shown(laneMask, lane)) continue;   // R174.2: an off lane has no net
                writer.Write("$var wire 1 ");
                writer.Write((char)(33 + lane));
                writer.Write(" D");
                writer.Write(lane.ToString(CultureInfo.InvariantCulture));
                writer.Write(" $end\n");
            }
            writer.Write("$upscope $end\n");
            writer.Write("$enddefinitions $end\n");

            // ---- the initial vector, then CHANGES ONLY --------------------
            writer.Write("#0\n");
            for (int lane = 0; lane < capture.LaneCount; lane++)
            {
                if (!Shown(laneMask, lane)) continue;
                writer.Write(Bit(capture.Words[0], lane));
                writer.Write((char)(33 + lane));
                writer.Write('\n');
            }
            uint wordMask = LogicLaws.ExportWordMask(laneMask, capture.LaneCount);
            uint previous = capture.Words[0] & wordMask;
            for (int s = 1; s < capture.Words.Length; s++)
            {
                uint word = capture.Words[s] & wordMask;
                if (word == previous) continue;   // no change -> no timestamp
                // R102 (S17a3-08) THE DRIFT LAW: the integral arm keeps the
                // exact long arithmetic (s * step — bit-identical to every
                // existing golden); the quantized arm stamps the NEAREST
                // picosecond to the TRUE sample time — the error is bounded
                // at half a tick at every sample, never accumulating (the
                // old s * step carried one rounding error forward through
                // every sample that followed: at 3 MS/s, sample 1,000,000
                // landed 333 ns late).
                long stamp = quantized
                    ? (long)Math.Round(s * period / 1e-12)
                    : s * step;
                writer.Write('#');
                writer.Write(stamp.ToString(CultureInfo.InvariantCulture));
                writer.Write('\n');
                for (int lane = 0; lane < capture.LaneCount; lane++)
                {
                    if (!Shown(laneMask, lane)) continue;
                    if (Bit(word, lane) != Bit(previous, lane))
                    {
                        writer.Write(Bit(word, lane));
                        writer.Write((char)(33 + lane));
                        writer.Write('\n');
                    }
                }
                previous = word;
            }
        }

        private static int Bit(uint word, int lane)
        {
            return (int)((word >> lane) & 1u);
        }

        /// <summary>The build tag's round token ("R126 · …" -> "R126") —
        /// ASCII-safe for the $version line. Internal: the VCD self-test
        /// derives its expected $version line from the same token.</summary>
        internal static string RoundToken()
        {
            string tag = BuildInfo.Tag;
            int cut = tag.IndexOf('·');
            string token = cut > 0 ? tag.Substring(0, cut).Trim() : tag.Trim();
            foreach (char c in token)
            {
                if (c >= 128) return "ENF";   // never a non-ASCII byte in VCD
            }
            return token.Length == 0 ? "ENF" : token;
        }
    }
}
