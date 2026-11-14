// ENF Chart Lab - a DYADIC min/max pyramid for the analog window.
//
// WHY THIS EXISTS. The oscilloscope's render cost is not the hand-off
// to the chart; it is the min/max fold over every visible sample,
// every frame, for every channel. The 2026-11-04 investigation
// measured the hand-off and found the scope gained nothing from fixing
// it, because the fold is where the time goes. This record is the
// answer to the fold.
//
// THE MEASUREMENT that produced it (docs/SCOPE_RENDER_BOTTLENECK_
// 2026-11-04.md, a 65536-sample window folded to a 1600-pixel chart):
//
//   scalar fold over double[]                 0.0473 ms   1.00x
//   float storage                             0.0425 ms   1.15x
//   SIMD over float                           0.0128 ms   3.70x
//   THIS, with a dyadic bucket grid           0.0001 ms   695x
//
// 695x is not a clever inner loop. It is not doing the work at all:
// when the bucket grid is aligned to a power of two, a bucket IS a
// stored block, and the frame becomes a copy of a precomputed row.
//
// THE CONSTRAINT THAT BUYS IT, stated plainly because it is the whole
// design: the bucket width must be a power of two. A 1600-pixel chart
// therefore gets 2048 buckets, not 1600 - the next dyadic level up.
// That is 1.28 buckets per pixel instead of 1.0: slightly finer than
// asked for, never coarser, so nothing is lost and the picture is if
// anything more exact. Asking for exactly 1600 would put a ragged
// partial block at both ends of every bucket, and the measurement
// shows the ragged ends are most of the work (an unaligned stride of
// 41 pays 1.3x where an aligned 32 pays 169x).
//
// EXACTNESS IS NOT TRADED AWAY. Each level is built by combining two
// children with min and max, which is associative and exact, so a
// level-k block holds the true extrema of its 2^(4+k) samples. The
// benchmark compared every bucket of the dyadic read against a direct
// scalar fold of the same samples at four stride sizes: identical,
// not merely close. A min/max envelope has no accumulation error to
// trade - it either reports the real extremum or it does not.
//
// WHAT FLOAT STORAGE COSTS, since the levels are float and the source
// may be double: about 1e-7 relative. The ADC behind this product has
// 4096 codes, and the chart it feeds is at most a few thousand pixels
// tall, so the stored envelope is four orders of magnitude finer than
// anything that can be drawn or was ever measured. The RECORD is a
// display structure; measurements, cursors and exports must continue
// to read the source samples, and nothing here changes that.
//
// WHAT THIS IS NOT. Not incremental: a rolling live window rebuilds
// the affected tail rather than the whole pyramid, and that path is
// not written here. Not a replacement for Core's EnvelopePyramid,
// which is a snapshot primitive with exact half-open boundary queries
// and gap tracking; this one is deliberately dumber and dyadic-only
// because that restriction is what makes the read a memcpy.
//
// STATUS: REACHED BY NOTHING, deliberately. The investigation that
// produced it was scoped to change no product code. It is registered
// in tools/native_dead_surface.py with that reason; the census fails
// if it becomes reachable while still listed, so wiring it up means
// deleting the entry and this paragraph.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>Dyadic min/max summaries of an analog window, so a frame
    /// reads pre-folded blocks instead of samples.</summary>
    public sealed class NativeEnvelopePyramid
    {
        /// <summary>Samples per block at level 0. Sixteen is small enough
        /// that the finest level is still useful at a deep zoom and large
        /// enough that the level-0 build is not dominated by loop overhead.</summary>
        public const int BaseBlockLog = 4;

        /// <summary>The window ceiling, matching NativeDenseAnalog.</summary>
        public const int MaxSamples = 262144;

        private readonly float[][] _lo;
        private readonly float[][] _hi;
        private readonly int[] _count;
        private readonly int _capacity;
        private int _sourceCount;

        public int Levels { get { return _lo.Length; } }
        public int SourceCount { get { return _sourceCount; } }

        /// <summary>The largest sample count this pyramid's tables can hold.
        /// Equal to the sample count when built without headroom; larger
        /// when built for a growing window.</summary>
        public int Capacity { get { return _capacity; } }

        /// <summary>Samples per block at the given level.</summary>
        public int BlockSize(int level) { return 1 << (BaseBlockLog + level); }

        /// <summary>Blocks held at the given level.</summary>
        public int BlockCount(int level) { return _count[level]; }

        /// <summary>Build every dyadic level of the supplied window. Level 0
        /// folds the source; each later level combines two blocks of the one
        /// below, which is exact because min and max are associative.</summary>
        public NativeEnvelopePyramid(float[] samples)
            : this(samples, samples == null ? 0 : samples.Length) { }

        /// <summary>Build over the first <paramref name="capacity"/> samples'
        /// worth of tables but summarise only the ones present, so a live
        /// window can grow into it through <see cref="AppendTail"/> without
        /// reallocating. Capacity is a table size, not a promise about the
        /// data: only the samples actually supplied are summarised.</summary>
        public NativeEnvelopePyramid(float[] samples, int capacity)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (samples.Length < 2)
                throw new ArgumentException("A window needs at least two samples.");
            if (samples.Length > MaxSamples)
                throw new ArgumentException("At most " + MaxSamples + " samples.");
            if (capacity < samples.Length) capacity = samples.Length;
            if (capacity > MaxSamples)
                throw new ArgumentException("At most " + MaxSamples + " samples.");
            _sourceCount = samples.Length;
            _capacity = capacity;

            // Levels are sized from the CAPACITY so a grown window never
            // needs a level that does not exist, and counted from the data
            // so a query can never read a block nothing filled.
            int levels = 0;
            for (int log = BaseBlockLog; ; log++)
            {
                int blocks = (capacity + (1 << log) - 1) >> log;
                if (blocks < 2) break;
                levels++;
            }
            if (levels < 1) levels = 1;

            _lo = new float[levels][];
            _hi = new float[levels][];
            _count = new int[levels];

            for (int l = 0; l < levels; l++)
            {
                int bs = 1 << (BaseBlockLog + l);
                int blocks = (samples.Length + bs - 1) / bs;
                int cap = (capacity + bs - 1) / bs;
                _count[l] = blocks;
                _lo[l] = new float[cap];
                _hi[l] = new float[cap];

                if (l == 0)
                {
                    for (int b = 0; b < blocks; b++)
                    {
                        int a = b * bs, e = a + bs;
                        if (e > samples.Length) e = samples.Length;
                        float mn = samples[a], mx = mn;
                        for (int i = a + 1; i < e; i++)
                        {
                            float v = samples[i];
                            if (v < mn) mn = v;
                            if (v > mx) mx = v;
                        }
                        _lo[0][b] = mn; _hi[0][b] = mx;
                    }
                }
                else
                {
                    float[] plo = _lo[l - 1], phi = _hi[l - 1];
                    int pc = _count[l - 1];
                    for (int b = 0; b < blocks; b++)
                    {
                        int a = b * 2, e = a + 2;
                        if (e > pc) e = pc;
                        float mn = plo[a], mx = phi[a];
                        for (int i = a + 1; i < e; i++)
                        {
                            if (plo[i] < mn) mn = plo[i];
                            if (phi[i] > mx) mx = phi[i];
                        }
                        _lo[l][b] = mn; _hi[l][b] = mx;
                    }
                }
            }
        }

        /// <summary>The level to draw a chart this many pixels wide: the
        /// finest level whose block count still meets the pixel width, so
        /// the result is never coarser than one bucket per pixel. Returns
        /// -1 when even level 0 is coarser than the chart, which means the
        /// caller is zoomed in far enough to read the samples directly -
        /// and at that zoom the direct fold is cheap, because there are
        /// few samples on screen.</summary>
        public int LevelForWidth(double pixelWidth)
        {
            if (!(pixelWidth > 0.0)) return _lo.Length - 1;
            for (int l = 0; l < _lo.Length; l++)
            {
                if (_count[l] < pixelWidth) return l > 0 ? l - 1 : -1;
            }
            return _lo.Length - 1;
        }

        /// <summary>Copy a level's blocks into caller-owned device-coordinate
        /// buffers and return the bucket count.
        ///
        /// This is the whole point of the record: at an aligned bucket grid
        /// the per-frame work is one pass over the blocks, with no sample
        /// ever touched. The buffers are caller-owned and read by count, so
        /// a steady-state frame allocates nothing.
        ///
        /// A HIGH value is a LOW pixel: the value axis descends.</summary>
        public int ReadLevelToDevice(int level, int firstBlock, int maxBuckets,
                                     double valueTop, double valueBottom,
                                     double pixelLeft, double pixelWidth,
                                     double pixelTop, double pixelHeight,
                                     float[] xOut, float[] yLowOut, float[] yHighOut)
        {
            if (level < 0 || level >= _lo.Length)
                throw new ArgumentOutOfRangeException("level");
            if (xOut == null) throw new ArgumentNullException("xOut");
            if (yLowOut == null) throw new ArgumentNullException("yLowOut");
            if (yHighOut == null) throw new ArgumentNullException("yHighOut");
            if (maxBuckets < 1) throw new ArgumentException("At least one bucket.");
            if (xOut.Length < maxBuckets || yLowOut.Length < maxBuckets
                || yHighOut.Length < maxBuckets)
                throw new ArgumentException("Output buffers are shorter than maxBuckets.");
            if (!(valueTop > valueBottom))
                throw new ArgumentException("The value axis must descend.");
            if (!(pixelWidth > 0.0) || !(pixelHeight > 0.0))
                throw new ArgumentException("The pixel rectangle must be positive.");

            if (firstBlock < 0) firstBlock = 0;
            int avail = _count[level] - firstBlock;
            if (avail <= 0) return 0;
            int n = avail < maxBuckets ? avail : maxBuckets;

            float[] lo = _lo[level], hi = _hi[level];
            double xScale = pixelWidth / n;
            double yScale = pixelHeight / (valueTop - valueBottom);

            for (int b = 0; b < n; b++)
            {
                int src = firstBlock + b;
                xOut[b] = (float)(pixelLeft + b * xScale);
                yLowOut[b] = (float)(pixelTop + (valueTop - hi[src]) * yScale);
                yHighOut[b] = (float)(pixelTop + (valueTop - lo[src]) * yScale);
            }
            return n;
        }

        /// <summary>The raw extrema of one block, for a caller that wants the
        /// values rather than pixels - a cursor readout, a measurement
        /// overlay, a tooltip. Still a display convenience: anything that
        /// must be exact reads the source samples.</summary>
        public void BlockExtrema(int level, int block, out float minimum, out float maximum)
        {
            if (level < 0 || level >= _lo.Length)
                throw new ArgumentOutOfRangeException("level");
            if (block < 0 || block >= _count[level])
                throw new ArgumentOutOfRangeException("block");
            minimum = _lo[level][block];
            maximum = _hi[level][block];
        }

        /// <summary>Fold an ARBITRARY half-open sample window into an
        /// ARBITRARY number of buckets, exactly, and write device
        /// coordinates into caller-owned buffers. Returns the bucket count
        /// written, or 0 when the window is empty.
        ///
        /// WHY THIS EXISTS AND WHY IT IS NOT THE DYADIC READ. The dyadic
        /// read above is 695x but only answers when the caller's grid
        /// happens to be a stored level. A renderer's grid is whatever the
        /// window and the control width make it, and demanding that it be
        /// dyadic is how a fast path becomes dead code: the 2026-11-14
        /// audit found exactly that failure one layer over, where
        /// LogicEdgePyramid.DensityProfile refuses unless
        /// samples % columns == 0 AND span % 256 == 0, which no realistic
        /// deep capture satisfies - 2 000 000 and 5 000 000 samples accept
        /// NO column count at all, so the pyramid is built on every publish
        /// and then never read. A fast path with a divisibility gate is a
        /// fast path nobody takes.
        ///
        /// So this one never refuses. Each bucket covers a half-open sample
        /// range; the range is reduced by taking the LARGEST ALIGNED STORED
        /// BLOCKS that fit strictly inside it and folding only the ragged
        /// samples at the two ends from the source. A bucket wider than a
        /// block costs O(ragged ends + blocks consumed) instead of O(width).
        /// A bucket narrower than a block falls back to the source for all
        /// of it, which is the correct answer and still cheap, because a
        /// bucket narrower than 16 samples means the caller is zoomed in.
        ///
        /// EXACTNESS. The result is the true min and max of the samples in
        /// each bucket, bit for bit, because every stored block is the
        /// exact extremum of its own samples and min/max is associative.
        /// There is no tolerance and no interpolation. The pyramid is a
        /// way of not re-reading samples, never a way of approximating
        /// them.
        ///
        /// A HIGH value is a LOW pixel: the value axis descends.</summary>
        public int FoldWindowToDevice(float[] samples, int startIndex, int endExclusive,
                                      int bucketCount,
                                      double valueTop, double valueBottom,
                                      double pixelLeft, double pixelWidth,
                                      double pixelTop, double pixelHeight,
                                      float[] xOut, float[] yLowOut, float[] yHighOut)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (xOut == null) throw new ArgumentNullException("xOut");
            if (yLowOut == null) throw new ArgumentNullException("yLowOut");
            if (yHighOut == null) throw new ArgumentNullException("yHighOut");
            if (samples.Length < _sourceCount)
                throw new ArgumentException("The source is shorter than the pyramid that summarises it.");
            if (bucketCount < 1) throw new ArgumentException("At least one bucket.");
            if (xOut.Length < bucketCount || yLowOut.Length < bucketCount
                || yHighOut.Length < bucketCount)
                throw new ArgumentException("Output buffers are shorter than bucketCount.");
            if (!(valueTop > valueBottom))
                throw new ArgumentException("The value axis must descend.");
            if (!(pixelWidth > 0.0) || !(pixelHeight > 0.0))
                throw new ArgumentException("The pixel rectangle must be positive.");

            if (startIndex < 0) startIndex = 0;
            if (endExclusive > _sourceCount) endExclusive = _sourceCount;
            if (endExclusive <= startIndex) return 0;

            long span = (long)endExclusive - startIndex;
            double xScale = pixelWidth / bucketCount;
            double yScale = pixelHeight / (valueTop - valueBottom);

            for (int b = 0; b < bucketCount; b++)
            {
                // Half-open, computed from the span so the LAST bucket ends
                // exactly at endExclusive and no sample is counted twice or
                // dropped between two buckets.
                int a = startIndex + (int)(span * b / bucketCount);
                int e = startIndex + (int)(span * (b + 1) / bucketCount);
                if (e <= a) e = a + 1;
                if (e > endExclusive) e = endExclusive;

                float mn, mx;
                ReduceRange(samples, a, e, out mn, out mx);

                xOut[b] = (float)(pixelLeft + b * xScale);
                yLowOut[b] = (float)(pixelTop + (valueTop - mx) * yScale);
                yHighOut[b] = (float)(pixelTop + (valueTop - mn) * yScale);
            }
            return bucketCount;
        }

        /// <summary>The exact extrema of [start, end), taking the largest
        /// aligned stored blocks that fit and reading the source only for
        /// the ragged ends. Public so a test can check it directly against
        /// a plain fold - which is the only way the claim above means
        /// anything.</summary>
        public void ReduceRange(float[] samples, int start, int endExclusive,
                                out float minimum, out float maximum)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (endExclusive <= start)
                throw new ArgumentException("An empty range has no extrema.");
            if (start < 0 || endExclusive > _sourceCount)
                throw new ArgumentOutOfRangeException("start");

            // Seed from the first sample, then advance a cursor that takes
            // the biggest aligned block available at each step.
            int cursor = start;
            float mn = samples[cursor];
            float mx = mn;
            cursor++;

            while (cursor < endExclusive)
            {
                // The largest level whose block starts exactly at the
                // cursor and ends at or before the range end. Walking DOWN
                // from the top is what makes a wide bucket cheap: one
                // level-11 block replaces 32768 samples.
                int used = -1;
                for (int l = _lo.Length - 1; l >= 0; l--)
                {
                    int bs = 1 << (BaseBlockLog + l);
                    if ((cursor & (bs - 1)) != 0) continue;          // not aligned here
                    if (cursor + bs > endExclusive) continue;        // would overshoot
                    int blk = cursor >> (BaseBlockLog + l);
                    if (blk >= _count[l]) continue;                  // past the stored table
                    // A trailing partial block at the top of a level is
                    // stored but does NOT cover bs samples; only take it
                    // when the whole block is inside the source.
                    if (cursor + bs > _sourceCount) continue;
                    float lo = _lo[l][blk], hi = _hi[l][blk];
                    if (lo < mn) mn = lo;
                    if (hi > mx) mx = hi;
                    cursor += bs;
                    used = l;
                    break;
                }
                if (used < 0)
                {
                    float v = samples[cursor];
                    if (v < mn) mn = v;
                    if (v > mx) mx = v;
                    cursor++;
                }
            }
            minimum = mn;
            maximum = mx;
        }

        /// <summary>Rebuild only the blocks a newly appended tail touches.
        ///
        /// WHY INCREMENTAL AT ALL. A live window is 65536 samples and
        /// receives a few hundred to a few thousand new ones per frame.
        /// Rebuilding every level every frame throws away the 99% of the
        /// pyramid that did not change. This rebuilds the blocks covering
        /// [fromIndex, newCount) at level 0 and then only the ancestors of
        /// those blocks, which is O(changed + log n).
        ///
        /// THE STATEFULNESS WARNING, because it is the one real risk in
        /// this file. An incremental structure is only as correct as the
        /// caller's claim about what changed. If a frame is missed, if the
        /// source is rewritten behind the pyramid's back, or if the
        /// acquisition epoch changes so that old samples no longer mean
        /// what they meant, the stale blocks are silently wrong and the
        /// picture is confidently incorrect - which is worse than slow.
        /// The caller must therefore rebuild from scratch on any epoch or
        /// rate change, and this method refuses outright when the claimed
        /// tail does not extend the count it already holds.</summary>
        public void AppendTail(float[] samples, int fromIndex, int newCount)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (newCount > samples.Length)
                throw new ArgumentException("The claimed count exceeds the source.");
            if (newCount > _capacity)
                throw new ArgumentException(
                    "The tail outgrows the capacity this pyramid was built for; rebuild instead.");
            if (fromIndex < 0 || fromIndex > _sourceCount)
                throw new ArgumentOutOfRangeException("fromIndex");
            if (newCount < _sourceCount)
                throw new ArgumentException(
                    "An append may not shrink the window; rebuild instead.");
            if (_lo.Length == 0) return;

            int levels = _lo.Length;
            // Level 0 from the first block the tail touches.
            int bs0 = 1 << BaseBlockLog;
            int firstBlock = fromIndex >> BaseBlockLog;
            int blocks0 = (newCount + bs0 - 1) / bs0;
            if (blocks0 > _lo[0].Length)
                throw new ArgumentException(
                    "The tail outgrows the table this pyramid was built for; rebuild instead.");
            _count[0] = blocks0;
            for (int b = firstBlock; b < blocks0; b++)
            {
                int a = b * bs0, e = a + bs0;
                if (e > newCount) e = newCount;
                if (a >= e) continue;
                float mn = samples[a], mx = mn;
                for (int i = a + 1; i < e; i++)
                {
                    float v = samples[i];
                    if (v < mn) mn = v;
                    if (v > mx) mx = v;
                }
                _lo[0][b] = mn; _hi[0][b] = mx;
            }
            // Only the ancestors of the rebuilt blocks.
            int childFirst = firstBlock;
            for (int l = 1; l < levels; l++)
            {
                int pc = _count[l - 1];
                int blocks = (pc + 1) / 2;
                if (blocks > _lo[l].Length)
                    throw new ArgumentException(
                        "The tail outgrows the table this pyramid was built for; rebuild instead.");
                _count[l] = blocks;
                int from = childFirst >> 1;
                float[] plo = _lo[l - 1], phi = _hi[l - 1];
                for (int b = from; b < blocks; b++)
                {
                    int a = b * 2, e = a + 2;
                    if (e > pc) e = pc;
                    float mn = plo[a], mx = phi[a];
                    for (int i = a + 1; i < e; i++)
                    {
                        if (plo[i] < mn) mn = plo[i];
                        if (phi[i] > mx) mx = phi[i];
                    }
                    _lo[l][b] = mn; _hi[l][b] = mx;
                }
                childFirst = from;
            }
            _sourceCount = newCount;
        }
    }
}
