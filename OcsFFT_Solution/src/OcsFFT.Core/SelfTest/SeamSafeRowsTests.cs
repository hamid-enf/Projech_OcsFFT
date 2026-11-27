// =====================================================================
// R646 — A-PC-06 (segment-aware decode AND display, no fake stitching)
// and B-7 (a bit boundary says where it came from).
//
// EVERY EXPECTED VALUE IN THIS FILE WAS MEASURED, NOT GUESSED.
// tools/mirrors/mirror_r646_gap_decode.py models the same refusal and
// censuses the sixteen decoders. If this battery and the mirror ever
// disagree, the mirror is the one that actually ran.
// =====================================================================
using System;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;

namespace Enf.OcsFFT.Core
{
    internal static class SeamSafeRowsTests
    {
        private static LogicCapture SegmentedCapture(int samples, int segmentLength, double fs)
        {
            uint[] words = new uint[samples];
            LogicCapture capture = new LogicCapture(words, fs, 1);
            capture.SegmentLength = segmentLength;
            capture.SegmentOffset = 0;
            return capture;
        }

        public static void Run()
        {
            SelfTestHost.Section("Seam-safe decoded rows (R646/A-PC-06, B-7)");

            // 1000 samples at 1 MHz in bursts of 250: seams at 250, 500, 750.
            const double Fs = 1000000.0;
            LogicCapture capture = SegmentedCapture(1000, 250, Fs);
            int[] seams = LogicFilter.BuildSeamIndexArray(capture.SampleCount,
                capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            SelfTestHost.Check(seams.Length == 3 && seams[0] == 250 && seams[1] == 500
                && seams[2] == 750,
                "R646/A-PC-06: a 1000-sample capture in 250-sample bursts has "
                    + "three discontinuities",
                "seams at 250, 500, 750");

            // --- the law itself -----------------------------------------
            SelfTestHost.Check(SeamSafeRows.SpansSeam(240e-6, 260e-6, seams, Fs),
                "R646/A-PC-06: a row from 240 us to 260 us spans the seam at "
                    + "250 us and is a claim about two instants that were never "
                    + "adjacent",
                "250 us lies strictly inside [240, 260]");
            SelfTestHost.Check(!SeamSafeRows.SpansSeam(200e-6, 250e-6, seams, Fs)
                && !SeamSafeRows.SpansSeam(250e-6, 300e-6, seams, Fs),
                "R646/A-PC-06: a row that ENDS where the burst ends, or BEGINS "
                    + "where the next one starts, is honest and is kept",
                "touching a seam is allowed; straddling it is not");
            SelfTestHost.Check(!SeamSafeRows.SpansSeam(10e-6, 900e-6, null, Fs)
                && !SeamSafeRows.SpansSeam(10e-6, 900e-6, new int[0], Fs),
                "R646/A-PC-06: a continuous capture refuses nothing",
                "no seams, no refusal");

            // --- the pass ------------------------------------------------
            DecoderResult result = new DecoderResult();
            result.Rows.Add(new DecoderRow(10e-6, 90e-6, "byte", "kept A"));
            result.Rows.Add(new DecoderRow(240e-6, 260e-6, "byte", "spliced 1"));
            result.Rows.Add(new DecoderRow(300e-6, 400e-6, "byte", "kept B"));
            result.Rows.Add(new DecoderRow(490e-6, 520e-6, "byte", "spliced 2"));
            result.Rows.Add(new DecoderRow(740e-6, 760e-6, "byte", "spliced 3"));
            result.Annotations.Add(new DecoderAnnotation(20e-6, 40e-6, 0, "kept"));
            result.Annotations.Add(new DecoderAnnotation(745e-6, 755e-6, 0, "spliced"));
            result.BitAnnotations.Add(new DecoderAnnotation(249e-6, 251e-6, 0, "b0=1", 1));
            result.BitAnnotations.Add(new DecoderAnnotation(251e-6, 253e-6, 0, "b1=0", 1));

            SeamSafeVerdict verdict = SeamSafeRows.EnforceAndReport(capture, result);
            SelfTestHost.Check(verdict.Seams == 3 && verdict.RowsDropped == 3
                && verdict.AnnotationsDropped == 1 && verdict.BitCellsDropped == 1
                && verdict.Refused,
                "R646/A-PC-06: every artefact that spanned a gap is removed and "
                    + "counted - 3 rows, 1 word, 1 bit cell",
                "3 seams, 3 + 1 + 1 refused");
            SelfTestHost.Check(result.Rows.Count == 2 && result.Annotations.Count == 1
                && result.BitAnnotations.Count == 1
                && result.Rows[0].Text == "kept A" && result.Rows[1].Text == "kept B",
                "R646/A-PC-06: what survives is exactly what lay inside one "
                    + "continuous burst, in order",
                "kept A and kept B survive");
            SelfTestHost.Check(result.Warnings.Count == 1
                && result.Warnings[0].IndexOf("Nothing was stitched across the gap",
                    StringComparison.Ordinal) >= 0
                && result.Warnings[0].IndexOf("never adjacent on the wire",
                    StringComparison.Ordinal) >= 0,
                "R646/A-PC-06: the refusal is stated, not implied",
                "one sentence naming the counts and the reason");

            // --- a segment-aware decoder's output is untouched -----------
            DecoderResult clean = new DecoderResult();
            clean.Rows.Add(new DecoderRow(10e-6, 90e-6, "byte", "A"));
            clean.Rows.Add(new DecoderRow(260e-6, 300e-6, "byte", "B"));
            clean.Rows.Add(new DecoderRow(760e-6, 900e-6, "byte", "C"));
            SeamSafeVerdict none = SeamSafeRows.EnforceAndReport(capture, clean);
            SelfTestHost.Check(!none.Refused && clean.Rows.Count == 3
                && none.Seams == 3
                && clean.Warnings[0].IndexOf("no decoded row crossed one",
                    StringComparison.Ordinal) >= 0,
                "R646/A-PC-06 CONTROL: a decoder that already walks its segments "
                    + "loses nothing to the backstop",
                "3 rows in, 3 rows out, across 3 seams");

            // --- a continuous capture is not touched at all --------------
            LogicCapture continuous = new LogicCapture(new uint[1000], Fs, 1);
            DecoderResult onLine = new DecoderResult();
            onLine.Rows.Add(new DecoderRow(240e-6, 260e-6, "byte", "legitimate"));
            SeamSafeVerdict quiet = SeamSafeRows.EnforceAndReport(continuous, onLine);
            SelfTestHost.Check(quiet.Seams == 0 && !quiet.Refused
                && onLine.Rows.Count == 1 && onLine.Warnings.Count == 0,
                "R646/A-PC-06 CONTROL: with no discontinuity the pass is silent "
                    + "and keeps the row that spans 250 us",
                "no seams, no warning, nothing removed");

            // --- B-7: the boundary says where it came from ---------------
            DecoderResult uart = new DecoderResult();
            UartBytes.DeclareInferredBitCells(uart);
            UartBytes.DeclareInferredBitCells(uart);
            SelfTestHost.Check(uart.Warnings.Count == 1
                && uart.Warnings[0].IndexOf("DERIVED from the configured baud",
                    StringComparison.Ordinal) >= 0
                && uart.Warnings[0].IndexOf("No cell is produced by dividing a word's span",
                    StringComparison.Ordinal) >= 0,
                "R646/B-7: an asynchronous bit cell declares that its boundary "
                    + "is a guide from the baud, said once, not a measurement",
                "one declaration, idempotent");
        }
    }
}
