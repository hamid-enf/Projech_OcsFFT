// =====================================================================
// ENF OcsFFT — Core / Signals / SegmentedTrigger.cs
// Trigger a retained sample grid without carrying state across DECLARED
// discontinuities. This does not detect unreported loss or recover time.
// =====================================================================
using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>
    /// Adapts a fresh single-channel stream trigger to [0, sampleCount),
    /// resetting its state before the first retained sample after each known
    /// seam. Boundaries are distinct, sorted, strictly inside the span, and
    /// are copied so later caller edits cannot alter a running scan. Samples
    /// must be fed once in consecutive order. Ordinary chunk boundaries do
    /// not reset the trigger. No seam list proves physical continuity.
    /// </summary>
    public sealed class SegmentedTrigger : IStreamTrigger
    {
        private readonly IStreamTrigger _inner;
        private readonly int[] _seams;
        private readonly long _count;
        private int _nextSeam;
        private long _nextSample;
        private long _segmentStart;

        public SegmentedTrigger(IStreamTrigger inner, long sampleCount, int[] seams)
        {
            if (inner == null) throw new ArgumentNullException("inner");
            if (sampleCount < 0) throw new ArgumentOutOfRangeException("sampleCount");
            if (seams == null) throw new ArgumentNullException("seams");
            _inner = inner;
            _count = sampleCount;
            _seams = (int[])seams.Clone();
            int previous = 0;
            for (int i = 0; i < _seams.Length; i++)
            {
                int seam = _seams[i];
                if (seam <= previous || seam >= sampleCount)
                    throw new ArgumentException("Seams must be distinct, increasing and strictly inside the sample span.", "seams");
                previous = seam;
            }
            Reset();
        }

        public void Reset()
        {
            _inner.Reset();
            _nextSeam = 0;
            _nextSample = 0;
            _segmentStart = 0;
        }

        public long Feed(long index, double sample)
        {
            if (index != _nextSample || index >= _count)
                throw new InvalidOperationException("Trigger samples must be fed once in consecutive order within the claimed span.");
            if (double.IsNaN(sample) || double.IsInfinity(sample))
                throw new InvalidOperationException("A non-finite sample cannot be fed to the trigger.");
            if (_nextSeam < _seams.Length && index == _seams[_nextSeam])
            {
                _inner.Reset();
                _segmentStart = index;
                _nextSeam++;
            }
            long hit = _inner.Feed(index, sample);
            _nextSample++;
            // Delayed triggers can report an earlier crossing, but never one
            // from before the current segment or after the observed sample.
            if (hit >= 0 && (hit < _segmentStart || hit > index))
                throw new InvalidOperationException("Trigger reported a position outside the observed segment.");
            return hit;
        }

        /// <summary>Find the inclusive retained-sample bounds of the segment
        /// containing an observed index. This is a software index boundary,
        /// not an estimate of missing samples or wall-clock duration.</summary>
        public void BoundsAt(int index, out int first, out int last)
        {
            if (_count > int.MaxValue || index < 0 || index >= _count)
                throw new ArgumentOutOfRangeException("index");
            int where = Array.BinarySearch(_seams, index);
            int next = where >= 0 ? where + 1 : ~where;
            first = next == 0 ? 0 : _seams[next - 1];
            last = next == _seams.Length ? (int)_count - 1 : _seams[next] - 1;
        }

        /// <summary>
        /// Is a candidate-relative zone contained on its side of every known
        /// internal seam? A zone clipped only by the outer window retains the
        /// existing ZoneTrigger visible-part behavior. A zone reaching beyond
        /// an internal boundary is incomplete: neither MustEnter nor
        /// MustNotEnter may claim a verdict from the opposite side.
        /// </summary>
        public bool ZoneWithinSegment(int index, double startSeconds, double endSeconds, double sampleRateHz)
        {
            if (double.IsNaN(startSeconds) || double.IsInfinity(startSeconds)
                || double.IsNaN(endSeconds) || double.IsInfinity(endSeconds)
                || endSeconds <= startSeconds)
                throw new ArgumentException("Zone times must be finite and end after they start.");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
                throw new ArgumentException("The sample rate must be finite and positive.", "sampleRateHz");
            int first, last;
            BoundsAt(index, out first, out last);
            double begin = index + startSeconds * sampleRateHz;
            double end = index + endSeconds * sampleRateHz;
            // Finite seconds can overflow when converted to sample offsets.
            // Do not let an infinite extent certify an empty/untouched zone.
            if (double.IsNaN(begin) || double.IsInfinity(begin)
                || double.IsNaN(end) || double.IsInfinity(end))
                throw new ArgumentException("Zone sample offsets must be finite.");
            // Match ZoneTrigger's sample-boundary floating-point tolerance.
            if (first > 0 && begin < first - 1e-9) return false;
            if (last < _count - 1 && end > last + 1e-9) return false;
            return true;
        }
    }
}
