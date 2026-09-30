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
// THE ZERO-ALLOC CONTRACT: buckets restart at each call's start, so a
// call over a FIXED chunk size (the live path only processes full
// 4096-sample slices — the BufferedCount gate guarantees it) completes
// a CONSTANT number of pairs per stride. The caller sizes its pair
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
        private long _streamIndex;      // absolute index of the next sample

        /// <summary>Stride must be >= 2 (stride 1 is the caller's exact
        /// path — the envelope is only for the over-budget regime).
        /// streamStart seeds the absolute index: the live decimator is
        /// created lazily (the first OVER-BUDGET slice) while the chart's
        /// stream is already running — an unseeded index would send the
        /// trace back to t=0. The caller passes the samples it has
        /// already appended.</summary>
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
            _streamIndex = streamStart;
        }

        public int Stride
        {
            get { return _stride; }
        }

        /// <summary>Decimate count samples into min/max pairs. Buckets
        /// restart at the call's start (the zero-alloc contract above);
        /// a trailing partial bucket still emits its pair. Writes into
        /// xs/ys: for each bucket, TWO values — (bucketStart, min) then
        /// (bucketStart, max); bucket starts are non-decreasing, so the
        /// series stays sorted. xs carries ABSOLUTE sample indices (the
        /// caller maps them to seconds). Returns the number of values
        /// written (twice the pairs). xs/ys must hold
        /// 2 * ((count + stride - 1) / stride) values.</summary>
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
                for (int j = i + 1; j < end; j++)
                {
                    double v = samples[j];
                    if (v < lo) lo = v;
                    if (v > hi) hi = v;
                }
                xs[written] = _streamIndex + i;
                ys[written] = lo;
                written++;
                xs[written] = _streamIndex + i;
                ys[written] = hi;
                written++;
                i = end;
            }
            _streamIndex += count;
            return written;
        }

        /// <summary>Back to a fresh stream (a new run starts at index 0).</summary>
        public void Reset()
        {
            _streamIndex = 0;
        }
    }
}
