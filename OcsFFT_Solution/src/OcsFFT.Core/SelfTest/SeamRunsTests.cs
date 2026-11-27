// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / SeamRunsTests.cs
// ---------------------------------------------------------------------------
// R651 — A-PC-09, the half R646 left open.
//
// Synthetic logic words only. A passing result does not establish
// analog bandwidth, real capture gaps, physical sampling rate, or
// captured signal origin.
//
// Every number here was computed first, independently, by
// tools/mirrors/mirror_r651_seam_runs.py.
//
// THE DEFECT, in one sentence: four decoders — NEC-IR, DMX, CAN and
// CAN-FD — merged equal-level samples into runs with
//
//     while (j < n && Level(words[j]) == level) j++;
//
// which walks straight through a discontinuity, so the tail of one
// segment and the head of the next were FUSED into a single run and
// every duration decision made from it was a claim about two instants
// that were never adjacent on the wire.
//
// WHAT IS NOT CLAIMED. R646's SeamSafeRows is NOT removed: it still
// deletes any finished row that contains a seam, so this round adds a
// floor under that barrier rather than replacing it. And the missing
// samples are not in the array, so nothing here claims the gap's
// duration is counted — the damage is fusion, not padding. An earlier
// draft of this round said otherwise in the product source and was
// corrected before the mirror was written.
// =====================================================================

using System;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;

namespace Enf.OcsFFT.Core
{
    internal static class SeamRunsTests
    {
        public static void Run()
        {
            SelfTestHost.Section("Runs that crossed a capture gap (R651/A-PC-09)");

            const double Fs = 1000000.0;        // 1 sample per microsecond

            // 1120 samples in two 560-sample bursts: one seam, at 560.
            var words = new uint[1120];
            var capture = new LogicCapture(words, Fs, 1);
            capture.SegmentLength = 560;
            capture.SegmentOffset = 0;

            int[] seams = SeamRuns.SeamsOf(capture);
            SelfTestHost.Check(
                seams.Length == 1 && seams[0] == 560,
                "R651/A-PC-09: the seam positions come from the same law the "
                + "other twelve decoders use — one discontinuity, at sample 560");

            // --- the primitive -------------------------------------------
            SelfTestHost.Check(
                SeamRuns.SegmentEndAfter(seams, 0, 1120) == 560
                && SeamRuns.SegmentEndAfter(seams, 559, 1120) == 560
                && SeamRuns.SegmentEndAfter(seams, 560, 1120) == 1120,
                "R651/A-PC-09: a run starting before the seam is capped at it, "
                + "and a run starting at it runs to the end of the capture");

            SelfTestHost.Check(
                SeamRuns.EndsAtSeam(seams, 560, 1120)
                && !SeamRuns.EndsAtSeam(seams, 559, 1120)
                && !SeamRuns.EndsAtSeam(seams, 1120, 1120),
                "R651/A-PC-09: only a run that ENDS exactly at the "
                + "discontinuity is marked — touching is allowed, straddling "
                + "is not, and the end of the capture is not a seam");

            // --- no seam, no change --------------------------------------
            var contiguous = new LogicCapture(new uint[1120], Fs, 1);
            int[] none = SeamRuns.SeamsOf(contiguous);
            SelfTestHost.Check(
                SeamRuns.SegmentEndAfter(none, 0, 1120) == 1120
                && !SeamRuns.EndsAtSeam(none, 560, 1120),
                "R651/A-PC-09: on a capture with no discontinuity the "
                + "primitive is inert — the whole record is one segment and "
                + "nothing is marked, so the four decoders behave exactly as "
                + "they did before this round");

            // --- the degenerate inputs the four will hand it -------------
            SelfTestHost.Check(
                SeamRuns.SegmentEndAfter(new int[0], 0, 0) == 0
                && !SeamRuns.EndsAtSeam(new int[0], 0, 0)
                && SeamRuns.SegmentEndAfter(null, 5, 10) == 10
                && !SeamRuns.EndsAtSeam(null, 5, 10),
                "R651/A-PC-09: an empty or absent seam array answers 'one "
                + "segment' rather than throwing — the four decoders call this "
                + "on every capture, gapped or not");

            // --- the fusion the cure prevents, in numbers ----------------
            // Two 560 us bursts either side of the seam. Capped, each run
            // is 560 samples; uncapped they are one run of 1120.
            SelfTestHost.Check(
                SeamRuns.SegmentEndAfter(seams, 0, 1120) - 0 == 560
                && 1120 - SeamRuns.SegmentEndAfter(seams, 0, 1120) == 560,
                "R651/A-PC-09: the capture that used to yield ONE fused run of "
                + "1120 us — outside NEC's 420..700 us burst window, so the "
                + "pulse was mis-read rather than measured — now yields two "
                + "runs of 560 us, each the burst that was actually on the wire");
        }
    }
}
