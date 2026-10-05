// =====================================================================
// ENF OcsFFT — Core / Signals / StreamEnvelope.cs
// ---------------------------------------------------------------------------
// R251e (the render-density law): the live stream's DISPLAY decimator.
// The scope's rolling window shows 10 x s/div of a stream that can run
// at 2 MS/s — at a wide timebase that is TENS OF THOUSANDS of visible
// samples per channel, and the chart walks every one of them EVERY
// render frame (min/max resampling to pixels). On the R251 board round
// (three channels, 200 kS/s, a timebase wide enough to see 50 Hz) the
// render frames ran 30-90 ms: the FPS see-sawed 11-45 and — because
// WPF schedules INPUT BELOW RENDER — even opening a combo took seconds.
//
// THE LAW (R71's display canon, applied to the live path): when the
// window holds more samples than the display budget, feed the chart
// ONE MIN/MAX PAIR PER BUCKET instead of every sample. A bucket is
// about one pixel wide, so the drawn trace is IDENTICAL to what the
// resampler would have produced — and no excursion can hide (any
// spike becomes the vertical line of its bucket). The RAW stream is
// untouched: the mirror, the cursors, the measurements and the
// overview keep every sample (they never read the render series).
// Below the budget the stride is 1 and the exact path runs.
//
// THE BOARD LESSON (R251e fix — SciChart threw "unsorted in the
// X-Direction" ONCE mid-run): the first design had two flaws. (a) Each
// pair carried DUPLICATE X — (bucketStart,min),(bucketStart,max) — and
// a strict sorted check rejects that (a FLAT bucket, or a trailing
// one-sample bucket, cannot avoid it in that design at all). (b) The
// pair's absolute index was seeded from a PARALLEL counter in the
// window — any mid-run event that divorced the two counters (a
// display-mode restart, sinc, an interleaved exact chunk) could land
// the next pair BEHIND the series' last X. THE FIX IS STRUCTURAL, on
// both axes:
//   1. Each pair carries the TRUE indices of its extrema, in TIME
//      order — whichever came first leads, so the pair draws the real
//      direction of the excursion and X ascends STRICTLY by
//      construction: a flat bucket emits (first,last) of the bucket,
//      a trailing one-sample bucket rides a sub-sample +0.5 second
//      point. No duplicate X can ever reach the series.
//   2. The chart re-anchors EVERY call onto ITS OWN stream position
//      (AnchorXs below): the decimator's numbering only ORDERS the
//      pairs within one chunk, so no counter divergence — real or
//      hypothetical — can ever bend the time axis backward.
//
// THE ZERO-ALLOC CONTRACT: buckets restart at each call's start, so a
// call over a FIXED chunk size (the live path only processes gated
// FIXED-SIZE slices — the length is the tick-budget-adaptive per-run
// constant, min(4096, budget), so the law engages at EVERY rate)
// completes a CONSTANT number of pairs per stride. The caller sizes its pair
// arrays EXACTLY (once per stride, reallocated only when the timebase
// or the rate moves the stride) and the chart appends WHOLE arrays —
// no per-call allocation, no partial-packet lag, verified API shapes.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The live stream's min/max bucket decimator (R251e).</summary>
    public sealed class StreamEnvelope
    {
        private readonly int _stride;
        private readonly long _origin;     // the numbering origin (Reset returns here)
        private long _streamIndex;         // the next sample's number

        /// <summary>Stride must be >= 2 (stride 1 is the caller's exact
        /// path — the envelope is only for the over-budget regime).
        /// streamStart sets the NUMBERING ORIGIN only: the chart anchors
        /// every call onto its own stream position (see AnchorXs), so the
        /// origin does not position the time axis — it numbers the
        /// decimator's output (diagnostics, tests, and the caller's
        /// per-chunk anchor base).</summary>
        public StreamEnvelope(int stride, long streamStart)
        {
            if (stride < 2)
            {
                throw new ArgumentOutOfRangeException("stride",
                    "The envelope stride must be >= 2 (below budget the exact path runs).");
            }
            if (streamStart < 0)
            {
                throw new ArgumentOutOfRangeException("streamStart");
            }
            _stride = stride;
            _origin = streamStart;
            _streamIndex = streamStart;
        }

        public int Stride
        {
            get { return _stride; }
        }

        /// <summary>The next sample's number. BEFORE an Append this is the
        /// incoming chunk's first-sample number — the anchor base the
        /// caller passes to the chart alongside the pairs; after it, the
        /// next chunk's base.</summary>
        public long StreamIndex
        {
            get { return _streamIndex; }
        }

        /// <summary>Decimate count samples into min/max pairs. Buckets
        /// restart at the call's start (the zero-alloc contract above); a
        /// trailing partial bucket still emits its pair. Writes into
        /// xs/ys: for each bucket TWO values — its TRUE extrema at their
        /// ACTUAL indices, in TIME order (whichever extreme came first
        /// leads, so the pair draws the real direction of the excursion).
        /// Degenerate buckets keep X strictly ascending by construction:
        /// a flat bucket (min == max) emits (first,last) of the bucket, a
        /// trailing one-sample bucket rides a sub-sample +0.5 second
        /// point. The output is STRICTLY ascending in X — SciChart's
        /// sorted-series law holds by construction, never by hope. xs
        /// carries sample numbers (the caller anchors them to seconds).
        /// Returns the number of values written (twice the pairs).
        /// xs/ys must hold 2 * ((count + stride - 1) / stride) values.</summary>
        public int Append(double[] samples, int count, double[] xs, double[] ys)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (xs == null || ys == null) throw new ArgumentNullException("xs/ys");
            if (count < 0 || count > samples.Length)
            {
                throw new ArgumentOutOfRangeException("count");
            }
            int needed = 2 * ((count + _stride - 1) / _stride);
            if (xs.Length < needed || ys.Length < needed)
            {
                throw new ArgumentException(
                    "The pair scratch must hold 2*ceil(count/stride) values (" + needed + ").");
            }
            int written = 0;
            int i = 0;
            while (i < count)
            {
                int end = Math.Min(i + _stride, count);
                double lo = samples[i];
                double hi = lo;
                int iLo = i;   // first occurrence of the min
                int iHi = i;   // first occurrence of the max
                for (int j = i + 1; j < end; j++)
                {
                    double v = samples[j];
                    if (v < lo) { lo = v; iLo = j; }
                    else if (v > hi) { hi = v; iHi = j; }
                }
                if (iLo != iHi)
                {
                    // the true extrema, in TIME order — the pair draws the
                    // real direction of the excursion
                    if (iLo < iHi)
                    {
                        xs[written] = _streamIndex + iLo; ys[written] = lo; written++;
                        xs[written] = _streamIndex + iHi; ys[written] = hi; written++;
                    }
                    else
                    {
                        xs[written] = _streamIndex + iHi; ys[written] = hi; written++;
                        xs[written] = _streamIndex + iLo; ys[written] = lo; written++;
                    }
                }
                else if (end - i >= 2)
                {
                    // FLAT bucket (min == max): span the bucket — first and
                    // last sample, strictly ascending X, no duplicate
                    xs[written] = _streamIndex + i;         ys[written] = lo; written++;
                    xs[written] = _streamIndex + end - 1;   ys[written] = lo; written++;
                }
                else
                {
                    // a trailing ONE-SAMPLE bucket: the second point rides a
                    // sub-sample offset (+0.5) — the pair count stays
                    // constant and X still strictly ascends (the next call
                    // anchors past it: t0 grows by the full count)
                    xs[written] = _streamIndex + i;       ys[written] = lo; written++;
                    xs[written] = _streamIndex + i + 0.5; ys[written] = lo; written++;
                }
                i = end;
            }
            _streamIndex += count;
            return written;
        }

        /// <summary>R251e fix (the anti-backward law): re-base the pairs
        /// onto the CHART'S OWN time grid — x = t0 + (idx - baseIndex)*dt,
        /// in place. t0 is the chart's stream position for this line (the
        /// SAME grid the exact path appends on), baseIndex the
        /// decimator's number of this chunk's first sample (StreamIndex
        /// captured before Append). Every call re-anchors, so the
        /// decimator's numbering only ORDERS the pairs within the chunk:
        /// no parallel-counter divergence — a display-mode restart, sinc,
        /// an interleaved exact chunk — can ever land a pair behind the
        /// series' last X.</summary>
        public static void AnchorXs(double[] xs, long baseIndex, double t0, double dt)
        {
            if (xs == null) throw new ArgumentNullException("xs");
            for (int i = 0; i < xs.Length; i++)
            {
                xs[i] = t0 + (xs[i] - baseIndex) * dt;
            }
        }

        /// <summary>Back to a fresh stream (the numbering returns to the
        /// origin).</summary>
        public void Reset()
        {
            _streamIndex = _origin;
        }
    }
}
