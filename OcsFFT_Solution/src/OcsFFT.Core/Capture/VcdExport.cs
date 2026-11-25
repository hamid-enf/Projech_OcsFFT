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
// and SAYS SO in a $comment. A near-integer step is disclosed and only used
// if end-of-record error remains at most a quarter tick. Known seams use a
// finer scale when necessary for an X placeholder between retained samples;
// missing duration remains unknown and the time axis remains compressed.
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
            // Validate timing before opening/truncating an existing file.
            int[] seams = SeamsFor(capture);
            VcdTiming timing = TimingFor(capture, seams);
            ValidateGapIntervals(seams, timing);
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(false), 64 * 1024))
            {
                WriteVcd(writer, capture, laneMask, seams, timing);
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

        private struct VcdTiming
        {
            public string Label;
            public long Step;
            public double Period;
            public bool Quantized;
            public bool ApproximateStep;
            // R647 (B05): the axis this file is drawn on. Elapsed only
            // when nothing on it is guessed — see LogicGap.AxisIsElapsed.
            public bool Elapsed;
            public long StartIndex;
            public int[] Seams;
            public long[] Gaps;

            /// <summary>The index this file puts a retained sample at:
            /// the acquisition index when the lengths are known, the
            /// retained index — today's file — when they are not.</summary>
            public long AxisIndex(int sample)
            {
                return Elapsed
                    ? LogicGap.ElapsedIndex(StartIndex, sample, Seams, Gaps)
                    : sample;
            }
        }

        private static int[] SeamsFor(LogicCapture capture)
        {
            return LogicFilter.BuildSeamIndexArray(capture.SampleCount, capture.SegmentLength,
                capture.SegmentOffset, capture.SegmentStarts);
        }

        /// <summary>R647 (B05): the measured hole lengths, but only if
        /// they line up with the seams this export actually writes. A
        /// capture may carry a list built for a different slice; using it
        /// would re-time every sample after the misalignment.</summary>
        private static long[] GapsFor(LogicCapture capture, int[] seams)
        {
            return LogicGap.Aligned(seams, capture.SegmentGapSamples)
                ? capture.SegmentGapSamples : null;
        }

        private static VcdTiming TimingFor(LogicCapture capture, int[] seams)
        {
            bool hasSeams = seams.Length > 0;
            long[] gaps = GapsFor(capture, seams);
            if (capture.StartSampleIndex < 0)
                throw new NotSupportedException("A record cannot start before the acquisition did.");
            long startIndex = capture.AxisStartSampleIndex;
            bool elapsed = LogicGap.AxisIsElapsed(startIndex, seams, gaps);
            double period = 1.0 / capture.SampleRateHz;
            // An X placeholder needs at least one representable tick strictly
            // between adjacent retained samples. Otherwise refuse rather than
            // erase a sample or invent a physical missing duration.
            if (double.IsInfinity(period) || period <= 0.0 || period < (hasSeams ? 2e-12 : 1e-12))
                throw new NotSupportedException("VCD cannot represent this sample period or an unknown gap at 1 ps resolution.");
            string label = null;
            long step = 0;
            bool approximate = false;
            // R647 (B05): the index of the LAST stamp this file will carry.
            // On an elapsed axis that is the last retained sample plus
            // every hole before it — so every range guard below, and the
            // unit choice itself, is made against the axis the file is
            // actually drawn on.
            long last = elapsed
                ? LogicGap.ElapsedIndex(startIndex, capture.SampleCount - 1, seams, gaps)
                : capture.SampleCount - 1;
            for (int i = 0; i < UnitSeconds.Length; i++)
            {
                double raw = period / UnitSeconds[i];
                double deviation = Math.Abs(raw - Math.Round(raw));
                // A tiny per-sample deviation can become a whole coarse
                // tick on a long record. Bound the end-of-record error too.
                if (raw >= (hasSeams ? 2.0 : 1.0) && raw < 9223372036854774784.0
                    && deviation < 1e-6 && deviation * last <= 0.25)
                {
                    label = UnitLabels[i];
                    step = (long)Math.Round(raw);
                    approximate = deviation != 0.0;
                    break;
                }
            }
            bool quantized = label == null;
            if (quantized)
            {
                label = "1 ps";
                // Keep double timestamps well below the range where adjacent
                // ticks cease to be distinguishable. This is conservative.
                double lastTick = last * period / 1e-12;
                if (double.IsInfinity(lastTick) || lastTick >= 4503599627370496.0)
                    throw new NotSupportedException("VCD quantized timestamp range exceeds reliable precision.");
            }
            else if (last > 0 && step > long.MaxValue / last)
            {
                throw new NotSupportedException("VCD timestamp exceeds its signed 64-bit range.");
            }
            return new VcdTiming { Label = label, Step = step, Period = period,
                Quantized = quantized, ApproximateStep = approximate,
                Elapsed = elapsed, StartIndex = startIndex, Seams = seams, Gaps = gaps };
        }

        private static long Timestamp(int s, VcdTiming timing)
        {
            double period = timing.Period;
            long step = timing.Step;
            long at = timing.AxisIndex(s);
            return timing.Quantized
                ? (long)Math.Round(at * period / 1e-12)
                : at * step;
        }

        private static void ValidateGapIntervals(int[] seams, VcdTiming timing)
        {
            for (int i = 0; i < seams.Length; i++)
                if (Timestamp(seams[i], timing) - Timestamp(seams[i] - 1, timing) < 2)
                    throw new NotSupportedException("VCD cannot represent an unknown gap between retained samples at this precision.");
        }

        /// <summary>The VCD body, writer-agnostic; the save path plans before
        /// opening the file. The same seam snapshot reaches the emitted body.</summary>
        private static void WriteVcd(TextWriter writer, LogicCapture capture, bool[] laneMask)
        {
            int[] seams = SeamsFor(capture);
            VcdTiming timing = TimingFor(capture, seams);
            ValidateGapIntervals(seams, timing);
            WriteVcd(writer, capture, laneMask, seams, timing);
        }

        private static void WriteVcd(TextWriter writer, LogicCapture capture, bool[] laneMask,
            int[] seams, VcdTiming timing)
        {
            string label = timing.Label;
            bool quantized = timing.Quantized;
            writer.Write("$version ENF Instrument Studio ");
            writer.Write(RoundToken());
            writer.Write(" $end\n");
            if (quantized)
            {
                // R102: the honest story the code now keeps — each stamp is
                // the NEAREST tick to the true time; the error is bounded
                // and cannot accumulate (the old stamp multiplied one
                // rounding through every sample that followed)
                writer.Write("$comment times quantized to 1 ps (the sample period is not an integer multiple) - each timestamp is rounded from the floating-point sample time; the error is bounded at 0.5 ps and never accumulates for quantization, while floating-point calculation can add rounding error $end\n");
            }
            if (timing.ApproximateStep)
                writer.Write("$comment sample period approximated by the chosen tick; maximum accumulated step error is at most one quarter tick plus floating-point rounding $end\n");
            if (timing.Elapsed && seams.Length == 0)
            {
                // R647 (B05): no holes, but the window does not start at
                // the beginning of the acquisition — and the ring counted
                // exactly how much it threw away.
                writer.Write("$comment ENF record_start_sample="
                    + timing.StartIndex.ToString(CultureInfo.InvariantCulture)
                    + "; the time axis is elapsed acquisition time, not time since this record $end\n");
            }
            if (seams.Length > 0)
            {
                if (timing.Elapsed)
                {
                    // R647 (B05): every hole was measured, so the axis is
                    // real and X spans the time that is actually missing.
                    writer.Write("$comment ENF discontinuity: elapsed acquisition axis; every missing duration is measured; X spans the real gap $end\n");
                    writer.Write("$comment ENF record_start_sample="
                        + timing.StartIndex.ToString(CultureInfo.InvariantCulture)
                        + "; total missing samples="
                        + LogicGap.TotalMissing(seams, timing.Gaps).ToString(CultureInfo.InvariantCulture)
                        + " $end\n");
                }
                else
                {
                    writer.Write("$comment ENF discontinuity: retained sample axis; missing duration unknown; X is a symbolic interval, not elapsed time $end\n");
                }
                for (int i = 0; i < seams.Length; i++)
                {
                    writer.Write("$comment ENF segment_start=" + seams[i].ToString(CultureInfo.InvariantCulture));
                    // R647 (B05): a length that IS known is published even
                    // when the axis cannot use it — the reader deserves
                    // the number either way.
                    long missing = LogicGap.MissingAt(seams, timing.Gaps, i);
                    if (LogicGap.IsKnown(missing))
                        writer.Write(" missing_samples=" + missing.ToString(CultureInfo.InvariantCulture));
                    writer.Write(" $end\n");
                }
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
            writer.Write('#');
            writer.Write(Timestamp(0, timing).ToString(CultureInfo.InvariantCulture));
            writer.Write('\n');
            for (int lane = 0; lane < capture.LaneCount; lane++)
            {
                if (!Shown(laneMask, lane)) continue;
                writer.Write(Bit(capture.Words[0], lane));
                writer.Write((char)(33 + lane));
                writer.Write('\n');
            }
            uint wordMask = LogicLaws.ExportWordMask(laneMask, capture.LaneCount);
            uint previous = capture.Words[0] & wordMask;
            int seamIndex = 0;
            for (int s = 1; s < capture.Words.Length; s++)
            {
                uint word = capture.Words[s] & wordMask;
                bool isSeam = seamIndex < seams.Length && s == seams[seamIndex];
                if (isSeam)
                {
                    seamIndex++;
                    long unknownAt = Timestamp(s - 1, timing) + 1;
                    long resumeAt = Timestamp(s, timing);
                    if (unknownAt >= resumeAt)
                        throw new InvalidOperationException("VCD gap placeholder has no representable interval.");
                    writer.Write('#');
                    writer.Write(unknownAt.ToString(CultureInfo.InvariantCulture));
                    writer.Write('\n');
                    for (int lane = 0; lane < capture.LaneCount; lane++)
                    {
                        if (!Shown(laneMask, lane)) continue;
                        writer.Write('x');
                        writer.Write((char)(33 + lane));
                        writer.Write('\n');
                    }
                    writer.Write('#');
                    writer.Write(resumeAt.ToString(CultureInfo.InvariantCulture));
                    writer.Write('\n');
                    for (int lane = 0; lane < capture.LaneCount; lane++)
                    {
                        if (!Shown(laneMask, lane)) continue;
                        writer.Write(Bit(word, lane));
                        writer.Write((char)(33 + lane));
                        writer.Write('\n');
                    }
                    previous = word;
                    continue;
                }
                if (word == previous) continue;   // no change -> no timestamp
                long stamp = Timestamp(s, timing);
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
