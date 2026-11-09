// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / SeamRuns.cs
// ---------------------------------------------------------------------------
// R651 — A-PC-09, the half R646 deliberately left open.
//
// R646 counted the fleet: of the sixteen decoders, twelve build a seam
// index array and walk the capture segment by segment; four never ask
// whether there is a gap — NEC-IR, DMX, CAN and CAN-FD. For those four
// it installed SeamSafeRows, which DELETES any row that strictly
// contains a discontinuity, and said plainly in its own summary that
// the pass is SUBTRACTIVE: "it refuses false rows, it does not recover
// the rows a segment-aware decoder would find by resynchronising after
// the gap, which is why A-PC-09 is named and left open."
//
// THE ROOT CAUSE IS ONE LINE, REPEATED FOUR TIMES. Each of the four
// begins by merging equal-level samples into runs:
//
//     while (j < n && Level(words[j]) == level) j++;
//
// That loop walks straight through a seam. The run it produces has a
// LENGTH measured between two samples that were never adjacent on the
// wire, with an unknown amount of missing time between them. Deleting
// the row afterwards hides the lie; it does not stop the decoder from
// telling it, and it throws away every frame that was perfectly well
// formed on the far side of the gap.
//
// CAN IS THE WORST OF THE FOUR, because it does not merely time the
// run — it DIVIDES it by the bit period and emits a bit per quotient:
//
//     int k = Math.Max(1, (int)Math.Round(length / samplesPerBit));
//
// The missing samples are not in the array, so the damage is not
// padding — it is FUSION. The tail of one segment and the head of the
// next become a single run and are then re-tiled as one continuous
// level: the bit count becomes round((a+b)/spb) rather than
// round(a/spb) + round(b/spb), and every bit placed after the seam is
// stamped at a time that assumes continuity across a gap whose length
// nobody measured.
//
// WHAT THIS FILE IS. One primitive, used four times, rather than four
// copies of the arithmetic — the shape R635 and R637 established in
// this repository. It answers a single question: where does the
// segment containing this sample end? A run builder that caps its
// inner loop at that answer can no longer merge across a gap, and a
// state machine that resets when it sees a segment boundary RESYNCS
// after the gap instead of losing the frames that follow it.
//
// It adds no policy of its own: the seam positions come from the same
// LogicFilter.BuildSeamIndexArray the other twelve decoders use, so
// there is exactly one definition of where a capture is discontinuous.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>R651 (A-PC-09): segment bounds for the four decoders
    /// that used to merge runs across a capture discontinuity.</summary>
    public static class SeamRuns
    {
        /// <summary>The discontinuities of this capture, through the one
        /// law the whole fleet shares. Never null.</summary>
        public static int[] SeamsOf(LogicCapture capture)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            int[] seams = LogicFilter.BuildSeamIndexArray(
                capture.SampleCount, capture.SegmentLength,
                capture.SegmentOffset, capture.SegmentStarts);
            return seams ?? new int[0];
        }

        /// <summary>Where the segment holding <paramref name="from"/>
        /// ends: the first seam strictly greater than it, or
        /// <paramref name="sampleCount"/> when no seam follows.
        ///
        /// A run builder caps its inner loop at this value, so a run can
        /// touch a seam but never straddle one — the same "touching is
        /// allowed, straddling is not" rule SeamSafeRows applies to
        /// finished rows, moved to where the measurement is actually
        /// made.</summary>
        public static int SegmentEndAfter(int[] seams, int from, int sampleCount)
        {
            if (sampleCount < 0) throw new ArgumentOutOfRangeException("sampleCount");
            if (seams == null || seams.Length == 0) return sampleCount;
            // The seam array is ascending; these captures hold few
            // segments, and a linear probe from a remembered cursor is
            // what the twelve seam-aware decoders already do.
            for (int k = 0; k < seams.Length; k++)
            {
                int s = seams[k];
                if (s > from) return s < sampleCount ? s : sampleCount;
            }
            return sampleCount;
        }

        /// <summary>True when a run that ends at <paramref name="end"/>
        /// was cut short by a discontinuity rather than by a level
        /// change — the signal for a state machine to resynchronise
        /// instead of trusting what it has half-collected.</summary>
        public static bool EndsAtSeam(int[] seams, int end, int sampleCount)
        {
            if (seams == null || seams.Length == 0) return false;
            if (end >= sampleCount) return false;
            for (int k = 0; k < seams.Length; k++)
            {
                if (seams[k] == end) return true;
                if (seams[k] > end) break;
            }
            return false;
        }
    }
}
