// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / SeamSafeRows.cs
// ---------------------------------------------------------------------
// R646 / A-PC-06 — nothing is stitched across a gap, including the
// display.
//
// Eleven of the sixteen decoders walk the capture segment by segment
// and never carry state across a discontinuity. Four never ask whether
// there is one: DMX, NEC-IR, CAN and CAN-FD. For those the window used
// to add a sentence —
//
//     "This decoder has not been verified for capture discontinuities;
//      rows may combine samples across a gap."
//
// — which tells the user the picture may be a lie and then draws it
// anyway. Worse, the hand-maintained list of "verified" decoders behind
// that sentence named seven protocols while ELEVEN handle seams, so six
// correct decoders were being apologised for and four wrong ones were
// not singled out at all.
//
// A decoded row that spans a seam is not a doubtful row. It is a
// statement about two instants that were never adjacent on the wire,
// built from samples with an unknown amount of missing time between
// them. It cannot be shown, and it cannot be repaired by a warning.
//
// This pass is the backstop: after any decoder runs, every row, word
// and bit cell that crosses a discontinuity is REMOVED and counted, and
// the count is stated. It is deliberately subtractive — it refuses
// false rows, it does not recover the rows a segment-aware decoder
// would have found by resynchronising after the gap. That half belongs
// to A-PC-09 and is still open.
//
// THE DECODER CONTRACT (V2 LA audit, MIN-7 — the implicit invariant,
// written down): every IDecoder MUST NOT emit a row, annotation or bit
// cell whose span crosses a discontinuity. This enforcement point is a
// BACKSTOP, not the contract — and it is reached only on the
// display/decode-all merge. The trigger paths (DecodeTrigger /
// ProtocolTrigger) consume decoder output WITHOUT passing through it,
// and are safe today solely because every shipped decoder honours this
// contract by walking its segments internally (UartBytes.cs, I2cBytes.cs
// and the SegmentStarts/direct walkers in the rest). A decoder added
// without seam handling would fire triggers on stitched, invented
// timing with no display-layer backstop. If you add or change a
// decoder, prove it against a seam-chopped capture before it ships.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>What a seam-safety pass removed from one decoder result.</summary>
    public sealed class SeamSafeVerdict
    {
        /// <summary>Discontinuities in the capture that was decoded.</summary>
        public int Seams;
        /// <summary>Decoded rows that spanned one of them.</summary>
        public int RowsDropped;
        /// <summary>Word annotations that spanned one of them.</summary>
        public int AnnotationsDropped;
        /// <summary>Bit cells that spanned one of them.</summary>
        public int BitCellsDropped;

        /// <summary>True when anything at all was refused.</summary>
        public bool Refused
        {
            get { return RowsDropped > 0 || AnnotationsDropped > 0 || BitCellsDropped > 0; }
        }

        /// <summary>The sentence for the decoder's warning list.</summary>
        public string Sentence
        {
            get
            {
                if (Seams <= 0) return "This capture is continuous; no row was refused.";
                if (!Refused)
                {
                    return "This capture has " + Seams
                        + " discontinuity/ies; no decoded row crossed one.";
                }
                return "Refused " + RowsDropped + " row(s), " + AnnotationsDropped
                    + " word annotation(s) and " + BitCellsDropped + " bit cell(s) "
                    + "that spanned one of " + Seams + " capture discontinuity/ies: "
                    + "the samples on the two sides were never adjacent on the wire. "
                    + "Nothing was stitched across the gap.";
            }
        }
    }

    /// <summary>R646: the law that no decoded artefact may span a capture
    /// discontinuity, applied to any decoder's output.
    ///
    /// <para>The DECODER CONTRACT this law enforces: every IDecoder must
    /// produce no row/annotation/bit cell spanning a seam. Call sites that
    /// consume decoder output WITHOUT calling this (the live trigger paths —
    /// DecodeTrigger and ProtocolTrigger) rely on each shipped decoder
    /// honouring the contract internally; they do not get a second backstop
    /// here.</para></summary>
    public static class SeamSafeRows
    {
        /// <summary>True when [startSeconds, endSeconds] strictly contains a
        /// seam instant. Touching a seam with an endpoint is allowed: a row
        /// may end where the capture stops and another may begin where it
        /// resumes.</summary>
        public static bool SpansSeam(double startSeconds, double endSeconds,
            int[] seams, double sampleRateHz)
        {
            if (seams == null || seams.Length == 0) return false;
            if (!(sampleRateHz > 0.0)) return false;
            if (double.IsNaN(startSeconds) || double.IsNaN(endSeconds)) return false;
            double lo = Math.Min(startSeconds, endSeconds);
            double hi = Math.Max(startSeconds, endSeconds);
            for (int i = 0; i < seams.Length; i++)
            {
                double at = seams[i] / sampleRateHz;
                if (at > lo && at < hi) return true;
            }
            return false;
        }

        /// <summary>Remove every row, word and bit cell that spans a seam of
        /// this capture, and say how many. Safe to call on any result,
        /// including ones a segment-aware decoder produced (it finds
        /// nothing).</summary>
        public static SeamSafeVerdict Enforce(LogicCapture capture, DecoderResult result)
        {
            SeamSafeVerdict verdict = new SeamSafeVerdict();
            if (capture == null || result == null) return verdict;
            int[] seams = LogicFilter.BuildSeamIndexArray(capture.SampleCount,
                capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            verdict.Seams = seams.Length;
            if (seams.Length == 0) return verdict;

            double fs = capture.SampleRateHz;
            verdict.RowsDropped = DropRows(result.Rows, seams, fs);
            verdict.AnnotationsDropped = DropAnnotations(result.Annotations, seams, fs);
            verdict.BitCellsDropped = DropAnnotations(result.BitAnnotations, seams, fs);
            return verdict;
        }

        /// <summary>Enforce and record the verdict in the result's warnings.</summary>
        public static SeamSafeVerdict EnforceAndReport(LogicCapture capture, DecoderResult result)
        {
            SeamSafeVerdict verdict = Enforce(capture, result);
            if (result != null && verdict.Seams > 0)
            {
                if (verdict.Refused)
                    result.AddCountedWarning(new[] { "Refused ", " row(s), ",
                        " word annotation(s) and ", " bit cell(s) that spanned one of ",
                        " capture discontinuity/ies: the samples on the two sides were never adjacent on the wire. Nothing was stitched across the gap." },
                        new long[] { verdict.RowsDropped, verdict.AnnotationsDropped,
                            verdict.BitCellsDropped, verdict.Seams });
                else
                    result.AddCountedWarning("This capture has ", verdict.Seams,
                        " discontinuity/ies; no decoded row crossed one.");
            }
            return verdict;
        }

        private static int DropRows(List<DecoderRow> rows, int[] seams, double fs)
        {
            if (rows == null) return 0;
            int dropped = 0;
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                DecoderRow row = rows[i];
                if (row == null) continue;
                if (SpansSeam(row.StartSeconds, row.EndSeconds, seams, fs))
                {
                    rows.RemoveAt(i);
                    dropped++;
                }
            }
            return dropped;
        }

        private static int DropAnnotations(List<DecoderAnnotation> list, int[] seams, double fs)
        {
            if (list == null) return 0;
            int dropped = 0;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                DecoderAnnotation ann = list[i];
                if (ann == null) continue;
                if (SpansSeam(ann.StartSeconds, ann.EndSeconds, seams, fs))
                {
                    list.RemoveAt(i);
                    dropped++;
                }
            }
            return dropped;
        }
    }
}
