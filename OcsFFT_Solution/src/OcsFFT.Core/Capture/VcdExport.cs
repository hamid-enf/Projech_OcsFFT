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
// (e.g. 3 MS/s), the file falls back to 1 ps with rounded steps and SAYS
// SO in a $comment — never a silent distortion.
//
// Deterministic by construction: no $date (same capture -> identical
// file; the golden tests rely on it).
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
            if (capture == null) throw new ArgumentNullException("capture");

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

            var sb = new StringBuilder();
            sb.Append("$version ENF OcsFFT ").Append(RoundToken()).Append(" $end\n");
            if (quantized)
            {
                sb.Append("$comment times quantized to 1 ps (the sample period is not an integer multiple) $end\n");
            }
            sb.Append("$timescale ").Append(label).Append(" $end\n");
            sb.Append("$scope module enf $end\n");
            for (int lane = 0; lane < capture.LaneCount; lane++)
            {
                sb.Append("$var wire 1 ").Append((char)(33 + lane))
                  .Append(" D").Append(lane.ToString(CultureInfo.InvariantCulture)).Append(" $end\n");
            }
            sb.Append("$upscope $end\n");
            sb.Append("$enddefinitions $end\n");

            // ---- the initial vector, then CHANGES ONLY --------------------
            sb.Append("#0\n");
            for (int lane = 0; lane < capture.LaneCount; lane++)
            {
                sb.Append(Bit(capture.Words[0], lane)).Append((char)(33 + lane)).Append('\n');
            }
            uint previous = capture.Words[0];
            for (int s = 1; s < capture.Words.Length; s++)
            {
                uint word = capture.Words[s];
                if (word == previous) continue;   // no change -> no timestamp
                sb.Append('#').Append((s * step).ToString(CultureInfo.InvariantCulture)).Append('\n');
                for (int lane = 0; lane < capture.LaneCount; lane++)
                {
                    if (Bit(word, lane) != Bit(previous, lane))
                    {
                        sb.Append(Bit(word, lane)).Append((char)(33 + lane)).Append('\n');
                    }
                }
                previous = word;
            }
            return sb.ToString();
        }

        /// <summary>Write the VCD file.</summary>
        public static void Save(string path, LogicCapture capture)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            File.WriteAllText(path, Export(capture), new UTF8Encoding(false));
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
