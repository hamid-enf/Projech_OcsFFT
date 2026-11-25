// =====================================================================
// Clocked decoder bit guides. Boundaries are observed opposite clock
// edges, never extrapolated from word duration or neighbouring frames.
// =====================================================================
using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    internal static class ObservedClockBitGuide
    {
        internal const int MaxAnnotations = 8192;

        /// <summary>Try to surround one decoder's actual sampling edge with
        /// observed opposite-polarity edges in the same capture segment.
        /// Return false if either boundary is missing or the guide budget is
        /// full. The sample value is the same lane value the decoder used.</summary>
        internal static bool TryAdd(LogicCapture capture, int clockLane, int dataLane,
            int sampleEdge, bool sampleRising, string labelPrefix, int[] seams,
            DecoderResult result)
        {
            if (result.BitAnnotations.Count >= MaxAnnotations || sampleEdge <= 0
                || sampleEdge >= capture.SampleCount) return false;
            int start, end;
            LogicFilter.SegmentBoundsAt(capture.SampleCount, sampleEdge, seams, out start, out end);
            if (sampleEdge <= start) return false;
            int before = capture.Level(clockLane, sampleEdge - 1);
            int after = capture.Level(clockLane, sampleEdge);
            if (sampleRising ? (before != 0 || after != 1) : (before != 1 || after != 0))
                return false;
            int left = -1, right = -1;
            for (int i = sampleEdge - 1; i > start; i--)
            {
                if (capture.Level(clockLane, i - 1) != capture.Level(clockLane, i))
                {
                    left = i;
                    break;
                }
            }
            for (int i = sampleEdge + 1; i < end; i++)
            {
                if (capture.Level(clockLane, i - 1) != capture.Level(clockLane, i))
                {
                    right = i;
                    break;
                }
            }
            if (left < 0 || right <= sampleEdge) return false;
            int bit = capture.Level(dataLane, sampleEdge);
            result.BitAnnotations.Add(new DecoderAnnotation(left / capture.SampleRateHz,
                right / capture.SampleRateHz, dataLane, labelPrefix + "="
                    + bit.ToString(CultureInfo.InvariantCulture), 1));
            return true;
        }

        /// <summary>A decoded frame can only donate guides if all its sample
        /// edges are in the same continuous segment.</summary>
        internal static bool SameSegment(LogicCapture capture, int first, int last, int[] seams)
        {
            if (first < 0 || last < first || last >= capture.SampleCount) return false;
            int start, end;
            LogicFilter.SegmentBoundsAt(capture.SampleCount, first, seams, out start, out end);
            return first > start && last < end;
        }
    }
}
