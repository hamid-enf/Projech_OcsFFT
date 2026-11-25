// =====================================================================
// ENF OcsFFT — Core / Capture / LogicGap.cs
// ---------------------------------------------------------------------------
// R647 (B05): HOW LONG WAS THE HOLE?
//
// Since R159 the exports have been honest about discontinuities and
// deliberately silent about their size: "missing duration unknown; X is
// a symbolic interval, not elapsed time". That is the right answer when
// nobody counted. It is the WRONG answer when somebody did — a board
// that reports its own dropped-sample count, a ring that threw samples
// away and counted them on the way out, an importer reading a file that
// recorded it. B05 asks for the other half of the sentence.
//
// This is the whole vocabulary, in one place, so that the two exporters
// cannot drift apart on it:
//
//   Unknown        the count nobody measured. The default, always.
//   Aligned        a gap list is only a gap list if it has exactly one
//                  entry per seam. A list that does not line up would
//                  re-time every sample after the misalignment, so it
//                  is refused outright rather than used carefully.
//   AllKnown       every seam measured. Anything less and the axis stays
//                  retained: half an elapsed axis is a lie with a
//                  timestamp on it.
//   ElapsedIndex   start + retained index + every measured hole before
//                  it. A STEP at each hole — no retained interval is
//                  re-timed, because no retained interval changed.
//   AxisIsElapsed  THE STRICT RULE: elapsed only when nothing on the
//                  axis is guessed.
//
// WHAT THIS DOES NOT DO. It does not detect a gap, measure one, or
// decide that a record is contiguous. It carries a number that somebody
// else was in a position to know, and it refuses to invent one.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>R647 (B05): the length of a discontinuity, and the time
    /// axis that follows from it.</summary>
    public static class LogicGap
    {
        /// <summary>Nobody counted. Every default is this.</summary>
        public const long Unknown = -1;

        /// <summary>True when a count was actually measured.</summary>
        public static bool IsKnown(long missingSamples)
        {
            return missingSamples >= 0;
        }

        /// <summary>A gap list is only usable when it has exactly one
        /// entry per seam. Anything else is refused — a silent
        /// misalignment would move every sample after it.</summary>
        public static bool Aligned(int[] seams, long[] gaps)
        {
            return seams != null && gaps != null && gaps.Length == seams.Length;
        }

        /// <summary>Every seam measured.</summary>
        public static bool AllKnown(int[] seams, long[] gaps)
        {
            if (!Aligned(seams, gaps) || seams.Length == 0) return false;
            for (int i = 0; i < gaps.Length; i++)
                if (!IsKnown(gaps[i])) return false;
            return true;
        }

        /// <summary>THE STRICT RULE. With no seams, a non-zero start index
        /// is enough — the window simply begins later. With seams, every
        /// one of them must be measured, or the stamps after the first
        /// unmeasured hole would be wrong while looking exact.</summary>
        public static bool AxisIsElapsed(long startSampleIndex, int[] seams, long[] gaps)
        {
            if (startSampleIndex < 0) return false; // prior origin is unknown
            if (seams == null || seams.Length == 0) return startSampleIndex > 0;
            return AllKnown(seams, gaps);
        }

        /// <summary>The acquisition index of a retained sample: the start,
        /// plus the sample, plus every measured hole at or before it.
        /// Throws rather than wrap if the sum leaves 64-bit range.</summary>
        public static long ElapsedIndex(long startSampleIndex, int sample, int[] seams, long[] gaps)
        {
            if (startSampleIndex < 0)
                throw new ArgumentOutOfRangeException("startSampleIndex",
                    "A record cannot start before the acquisition did.");
            if (sample < 0)
                throw new ArgumentOutOfRangeException("sample", "A sample index starts at zero.");
            if (sample > long.MaxValue - startSampleIndex)
                throw new NotSupportedException("The acquisition index exceeds the 64-bit sample axis.");
            long total = startSampleIndex + sample;
            if (Aligned(seams, gaps))
            {
                for (int i = 0; i < seams.Length; i++)
                {
                    if (seams[i] > sample || !IsKnown(gaps[i])) continue;
                    if (gaps[i] > long.MaxValue - total)
                        throw new NotSupportedException(
                            "The measured gap lengths exceed the 64-bit sample axis.");
                    total += gaps[i];
                }
            }
            return total;
        }

        /// <summary>The index the FILE should use for a sample: elapsed
        /// when the rule above allows it, the plain retained index
        /// otherwise. This is the single decision both exporters make.</summary>
        public static long AxisIndex(long startSampleIndex, int sample, int[] seams, long[] gaps)
        {
            return AxisIsElapsed(startSampleIndex, seams, gaps)
                ? ElapsedIndex(startSampleIndex, sample, seams, gaps)
                : sample;
        }

        /// <summary>Every measured hole added up, for a header line.
        /// Unknown when any of them is.</summary>
        public static long TotalMissing(int[] seams, long[] gaps)
        {
            if (!AllKnown(seams, gaps)) return Unknown;
            long total = 0;
            for (int i = 0; i < gaps.Length; i++)
            {
                if (gaps[i] > long.MaxValue - total)
                    throw new NotSupportedException(
                        "The measured gap lengths exceed the 64-bit sample axis.");
                total += gaps[i];
            }
            return total;
        }

        /// <summary>The count at one seam, or Unknown — including when
        /// there is no usable list at all.</summary>
        public static long MissingAt(int[] seams, long[] gaps, int seamOrdinal)
        {
            if (!Aligned(seams, gaps) || seamOrdinal < 0 || seamOrdinal >= gaps.Length)
                return Unknown;
            return IsKnown(gaps[seamOrdinal]) ? gaps[seamOrdinal] : Unknown;
        }

        /// <summary>A gap list the caller can hand back safely: a private
        /// copy, with every out-of-contract value normalised to
        /// Unknown.</summary>
        public static long[] Normalize(long[] gaps)
        {
            if (gaps == null) return null;
            var copy = new long[gaps.Length];
            for (int i = 0; i < gaps.Length; i++)
                copy[i] = IsKnown(gaps[i]) ? gaps[i] : Unknown;
            return copy;
        }
    }
}
