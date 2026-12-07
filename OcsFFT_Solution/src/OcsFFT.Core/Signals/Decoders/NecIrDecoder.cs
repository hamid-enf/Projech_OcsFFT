// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / NecIrDecoder.cs
// ---------------------------------------------------------------------
// R188 (the decoder exotic tail, wave 1): the NEC infrared remote
// control protocol — the demodulated BASEBAND line an IR receiver
// module outputs (the 38 kHz carrier is already gone; this decoder
// reads the envelope, the honest thing a logic analyzer sees).
//
//   leader  = LOW 9 ms + HIGH space (4.5 ms = data frame, 2.25 ms =
//             the repeat code)
//   32 bits = LOW 560 µs burst + space (560 µs = 0, 1687.5 µs = 1)
//   order   = addr, ~addr, cmd, ~cmd — each byte LSB first
//   tail    = one final 560 µs burst
//
// HONESTY RULES (the IDecoder discipline):
//   * the space after a leader MERGES with the idle on a real line
//     (the line just stays high), so a repeat is recognised as "a
//     leader with no burst-shaped low after it and a long-enough
//     space" — only the space's START is observable, and the repeat
//     row covers the nominal 9 ms + 2.25 ms extent, never the idle;
//   * a run that fits no window (an erratic burst, an erratic bit
//     space, a bad leader space, a missing trailing burst) aborts
//     the frame with a LOUD error row and the scan resyncs at the
//     next leader — never a silent drop;
//   * a capture cut mid-frame never invents the partial frame — it is
//     reported as Incomplete (amber, missing data), never as a good frame;
//   * the tolerance is a percent in (0, 33] — past 33% the 1-space
//     and repeat-space windows overlap too much to stay honest; the
//     0-space and 1-space windows overlap at 50.2%, and the (narrower)
//     1-space and repeat-space windows begin overlapping at 14.3%
//     (the repeat window is Rs*(1±tol), already symmetric in code).
//   * the ~addr/~cmd inverses are VALIDATED, not assumed: a mismatch
//     flags the row (extended NEC addressing) instead of failing it.
//
// All semantics were verified by the Python mirror (mirror_r188.py,
// 20/20 pins) BEFORE this file existed — timings, texts and resync
// paths are mirror-exact.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>
    /// The NEC IR remote-control decoder (demodulated baseband): one
    /// required pin, one optional tolerance option.
    /// </summary>
    public sealed class NecIrDecoder : IDecoder
    {
        /// <summary>Pin role of the (demodulated) IR line (required).</summary>
        public const string IrPin = "ir";
        /// <summary>Option: acceptance tolerance in percent (default "25").</summary>
        public const string ToleranceOption = "tolerance";
        /// <summary>Option: active pulse level, low (usual demodulator) or high (inverted input).</summary>
        public const string ActiveLevelOption = "active_level";

        private const double LeaderUs = 9000.0;
        private const double FspaceUs = 4500.0;
        private const double RspaceUs = 2250.0;
        private const double BurstUs = 560.0;
        private const double ZeroUs = 560.0;
        private const double OneUs = 1687.5;

        private struct NecRun
        {
            public int Level;
            public int Start;
            public int Length;
            /// <summary>R651 (A-PC-09): this run was cut short by a
            /// capture discontinuity, not by a level change. Its length
            /// is a lower bound, and the state machine must resync.</summary>
            public bool SeamEnded;
        }

        public string Name { get { return "NEC-IR"; } }
        public string Description
        {
            get
            {
                return "NEC infrared remote frames on a demodulated line: "
                    + "9 ms leader, 32 pulse-distance bits (addr · !addr · cmd · !cmd, LSB first), "
                    + "the repeat code, selectable active-low/high polarity, and loud refusals for erratic timings.";
            }
        }
        public DecoderPin[] Pins
        {
            get { return new[] { new DecoderPin(IrPin, true) }; }
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();

            int? ir = config.LaneOf(IrPin);
            if (ir == null)
            {
                result.Error = "NEC-IR needs the '" + IrPin + "' pin mapped to a lane.";
                return result;
            }
            if (ir.Value < 0 || ir.Value >= capture.LaneCount)
            {
                result.Error = IrPin + " lane " + ir.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            double tolerancePercent;
            if (!double.TryParse(config.Option(ToleranceOption, "25"),
                NumberStyles.Float, CultureInfo.InvariantCulture, out tolerancePercent)
                || double.IsNaN(tolerancePercent) || tolerancePercent <= 0 || tolerancePercent > 33)
            {
                // F-25: above 33% the tolerance windows overlap - a one
                // space (1690 us) stops being distinguishable from the
                // repeat space (2250 us) and from a zero space at the wide
                // end, so readings become ambiguous without saying so.
                result.Error = "The tolerance must be a percent in (0, 33].";
                return result;
            }
            string activeLevelText = config.Option(ActiveLevelOption, "low");
            int activeLevel = activeLevelText == "low" ? 0
                : (activeLevelText == "high" ? 1 : -1);
            if (activeLevel < 0)
            {
                result.Error = "NEC active level must be low or high, got '" + activeLevelText + "'.";
                return result;
            }

            double fs = capture.SampleRateHz;
            double burstSamples = BurstUs * fs / 1e6;
            if (burstSamples < 4)
            {
                result.Error = "The 560 \u00b5s burst spans only "
                    + ((int)burstSamples).ToString(CultureInfo.InvariantCulture)
                    + " sample(s) at this rate \u2014 4+ needed.";
                return result;
            }

            double tol = tolerancePercent / 100.0;
            double leaderLo = LeaderUs * (1 - tol), leaderHi = LeaderUs * (1 + tol);
            double fspaceLo = FspaceUs * (1 - tol), fspaceHi = FspaceUs * (1 + tol);
            double rspaceLo = RspaceUs * (1 - tol);
            double burstLo = BurstUs * (1 - tol), burstHi = BurstUs * (1 + tol);
            double zeroLo = ZeroUs * (1 - tol), zeroHi = ZeroUs * (1 + tol);
            double oneLo = OneUs * (1 - tol), oneHi = OneUs * (1 + tol);
            int rspaceSamples = (int)Math.Round(RspaceUs * fs / 1e6);

            var runs = BuildRuns(capture, ir.Value, activeLevel);
            // F-25: a run whose Start is exactly a seam position is the
            // first run of a resumed segment - its leading edge was never
            // observed (the pulse began on the far side of the gap). It can
            // time nothing, so it is skipped as a frame anchor exactly like
            // a seam-cut run. Without this, a seam-cut burst anchored a
            // spurious nec-repeat with no start edge observed anywhere.
            var seamStarts = new HashSet<int>(LogicFilter.BuildSeamIndexArray(
                capture.SampleCount, capture.SegmentLength,
                capture.SegmentOffset, capture.SegmentStarts));
            int i = 0;
            while (i < runs.Count)
            {
                // R651 (A-PC-09): a run the capture cut short is a lower
                // bound, not a duration. A leader that ends at a seam was
                // never seen to end; the decoder RESYNCS on the next run,
                // which starts the new segment, instead of timing a pulse
                // across missing time.
                if (runs[i].SeamEnded
                    || seamStarts.Contains(runs[i].Start)
                    || runs[i].Level != 0
                    || !(Micros(runs[i].Length, fs) >= leaderLo && Micros(runs[i].Length, fs) <= leaderHi))
                {
                    i++;
                    continue;
                }
                int start = runs[i].Start;
                if (i + 1 >= runs.Count)
                {
                    break;   // the leader itself is cut - nothing decodes
                }
                NecRun space = runs[i + 1];
                double spaceMicros = Micros(space.Length, fs);
                bool afterShort = !space.SeamEnded && i + 2 < runs.Count && runs[i + 2].Level == 0
                    && Micros(runs[i + 2].Length, fs) < leaderLo;
                bool inFspace = spaceMicros >= fspaceLo && spaceMicros <= fspaceHi;
                bool repeatSpace = spaceMicros >= rspaceLo && spaceMicros <= RspaceUs * (1 + tol);
                if (repeatSpace && afterShort && !space.SeamEnded
                    && !runs[i + 2].SeamEnded)
                {
                    NecRun tail = runs[i + 2];
                    double tailUs = Micros(tail.Length, fs);
                    if (tailUs >= burstLo && tailUs <= burstHi)
                    {
                        int endSample = tail.Start + tail.Length;
                        result.Rows.Add(new DecoderRow(start / fs, endSample / fs,
                            "nec-repeat", "repeat"));
                        result.Annotations.Add(new DecoderAnnotation(start / fs,
                            endSample / fs, ir.Value, "repeat"));
                        i += 3;
                        continue;
                    }
                }
                if (afterShort && !inFspace)
                {
                    AddError(result, runs, i + 1, "bad leader space " + Ms(space.Length, fs), fs);
                    i += 2;
                    continue;
                }
                if (space.SeamEnded)
                {
                    AddError(result, runs, i + 1, "cut at a capture gap", fs, true);
                    i += 2;
                    continue;
                }
                if (!afterShort)
                {
                    // A repeat requires the observed short trailing burst.
                    // A long space followed by another leader is NOT one.
                    AddError(result, runs, i + 1,
                        "repeat missing trailing burst or bad leader space " + Ms(space.Length, fs), fs);
                    i += 2;
                    continue;
                }

                // a data frame: 32 bits, then the trailing burst
                int j = i + 2;
                int bits = 0;
                string failure = null;
                int offender = -1;
                for (int k = 0; k < 32; k++)
                {
                    if (j >= runs.Count) { failure = "cut"; break; }
                    // R651 (A-PC-09): the frame does not continue across a
                    // discontinuity. Abandon it here and let the scan
                    // resynchronise in the next segment.
                    if (runs[j].SeamEnded) { failure = "cut at a capture gap"; offender = j; break; }
                    double burstMicros = Micros(runs[j].Length, fs);
                    if (runs[j].Level != 0 || burstMicros < burstLo || burstMicros > burstHi)
                    {
                        failure = "erratic burst " + Ms(runs[j].Length, fs);
                        offender = j;
                        break;
                    }
                    if (j + 1 >= runs.Count) { failure = "cut"; break; }
                    NecRun bitSpace = runs[j + 1];
                    double bitMicros = Micros(bitSpace.Length, fs);
                    if (bitSpace.SeamEnded)
                    {
                        failure = "cut at a capture gap";
                        offender = j + 1;
                        break;
                    }
                    if (bitSpace.Level != 1)
                    {
                        failure = "erratic bit space " + Ms(bitSpace.Length, fs);
                        offender = j + 1;
                        break;
                    }
                    if (bitMicros >= zeroLo && bitMicros <= zeroHi)
                    {
                        // a zero bit
                    }
                    else if (bitMicros >= oneLo && bitMicros <= oneHi)
                    {
                        bits |= 1 << k;
                    }
                    else
                    {
                        failure = "erratic bit space " + Ms(bitSpace.Length, fs);
                        offender = j + 1;
                        break;
                    }
                    j += 2;
                }
                int trailingEnd = -1;
                if (failure == null)
                {
                    if (j >= runs.Count)
                    {
                        failure = "cut";
                    }
                    else
                    {
                        double trailingMicros = Micros(runs[j].Length, fs);
                        if (runs[j].SeamEnded)
                        {
                            failure = "cut at a capture gap";
                            offender = j;
                        }
                        else if (runs[j].Level != 0 || trailingMicros < burstLo || trailingMicros > burstHi)
                        {
                            failure = "missing trailing burst (" + Ms(runs[j].Length, fs) + ")";
                            offender = j;
                        }
                        else
                        {
                            trailingEnd = runs[j].Start + runs[j].Length;
                        }
                    }
                }
                if (failure != null)
                {
                    if (failure != "cut")
                    {
                        AddError(result, runs, offender, failure, fs,
                        failure == "cut at a capture gap");
                        i = offender;   // resync: the scan continues from here
                    }
                    else
                    {
                        // A capture cut mid-frame was previously a SILENT
                        // drop (no row at all) — the one place this decoder
                        // said nothing. Emit an Incomplete (amber) row, as
                        // CAN/DMX/Modbus and this decoder's own gap-cut path
                        // already do: missing data, not a wire verdict.
                        int anchor = j < runs.Count ? j : runs.Count - 1;
                        if (anchor >= 0)
                            AddError(result, runs, anchor,
                                "frame cut at the capture end (" + bits + " of 32 bits observed)",
                                fs, true);
                        i = runs.Count;   // nothing left to decode anyway
                    }
                    continue;
                }
                int addr = bits & 0xFF;
                int invAddr = (bits >> 8) & 0xFF;
                int cmd = (bits >> 16) & 0xFF;
                int invCmd = (bits >> 24) & 0xFF;
                string text = "addr " + Hex(addr) + " \u00b7 cmd " + Hex(cmd);
                if (invAddr != (addr ^ 0xFF) || invCmd != (cmd ^ 0xFF))
                {
                    text += " \u00b7 inverse mismatch (extended address?)";
                }
                result.Rows.Add(new DecoderRow(start / fs, trailingEnd / fs, "nec-frame", text));
                result.Annotations.Add(new DecoderAnnotation(start / fs, trailingEnd / fs,
                    ir.Value, Hex(addr) + ":" + Hex(cmd)));
                i = j + 1;
            }
            // Surface typed decoder faults on the actual wire, not just in
            // the text table. The point marker is never a fabricated frame.
            var markedErrors = new HashSet<double>();
            foreach (DecoderAnnotation a in result.Annotations)
                if (a.Label == "ERR") markedErrors.Add(a.StartSeconds);
            foreach (DecoderRow fault in result.Rows)
                if (fault.Kind == "nec-error" && markedErrors.Add(fault.StartSeconds))
                    result.Annotations.Add(new DecoderAnnotation(fault.StartSeconds,
                        fault.StartSeconds, ir.Value, "ERR"));
            result.AssignUnknownRowLanes(config.LaneOf(IrPin));
            return result;
        }

        private static List<NecRun> BuildRuns(LogicCapture capture, int lane, int activeLevel)
        {
            var runs = new List<NecRun>();
            uint[] words = capture.Words;
            // R651 (A-PC-09): a pulse may touch a discontinuity but never
            // span one. Without this cap the 560 us burst either side of a
            // gap was timed as ONE run whose length includes the missing
            // time, and NEC decides every symbol by duration.
            int[] seams = SeamRuns.SeamsOf(capture);
            int segEnd = SeamRuns.SegmentEndAfter(seams, -1, words.Length);
            int i = 0;
            while (i < words.Length)
            {
                if (i >= segEnd)
                    segEnd = SeamRuns.SegmentEndAfter(seams, i, words.Length);
                int raw = (int)((words[i] >> lane) & 1);
                int level = raw == activeLevel ? 0 : 1; // normalize active pulse to low
                int j = i;
                while (j < segEnd)
                {
                    int currentRaw = (int)((words[j] >> lane) & 1);
                    int currentLevel = currentRaw == activeLevel ? 0 : 1;
                    if (currentLevel != level) break;
                    j++;
                }
                NecRun run;
                run.Level = level;
                run.Start = i;
                run.Length = j - i;
                run.SeamEnded = SeamRuns.EndsAtSeam(seams, j, words.Length);
                runs.Add(run);
                i = j;
            }
            return runs;
        }

        private static void AddError(DecoderResult result, List<NecRun> runs,
            int runIndex, string text, double fs, bool incomplete = false)
        {
            // F-25: a frame cut by a capture discontinuity is INCOMPLETE,
            // not a failed decode - the bus may have been perfect. It carries
            // the Incomplete diagnostic so gates and frozen guides treat it
            // as missing data, not as a wire fault.
            NecRun run = runs[runIndex];
            result.Rows.Add(new DecoderRow(run.Start / fs,
                (run.Start + run.Length) / fs, "nec-error", text)
            { Diagnostic = incomplete
                ? DecoderRowDiagnostic.Incomplete : DecoderRowDiagnostic.Unspecified });
        }

        private static double Micros(int lengthSamples, double fs)
        {
            return lengthSamples / fs * 1e6;
        }

        private static string Ms(int lengthSamples, double fs)
        {
            return (lengthSamples / fs * 1000.0).ToString("0.###", CultureInfo.InvariantCulture)
                + " ms";
        }

        private static string Hex(int value)
        {
            return "0x" + value.ToString("X2", CultureInfo.InvariantCulture);
        }
    }
}
