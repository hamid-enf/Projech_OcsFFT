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
        private readonly int _sourceCount;

        public int Levels { get { return _lo.Length; } }
        public int SourceCount { get { return _sourceCount; } }

        /// <summary>Samples per block at the given level.</summary>
        public int BlockSize(int level) { return 1 << (BaseBlockLog + level); }

        /// <summary>Blocks held at the given level.</summary>
        public int BlockCount(int level) { return _count[level]; }

        /// <summary>Build every dyadic level of the supplied window. Level 0
        /// folds the source; each later level combines two blocks of the one
        /// below, which is exact because min and max are associative.</summary>
        public NativeEnvelopePyramid(float[] samples)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (samples.Length < 2)
                throw new ArgumentException("A window needs at least two samples.");
            if (samples.Length > MaxSamples)
                throw new ArgumentException("At most " + MaxSamples + " samples.");
            _sourceCount = samples.Length;

            int levels = 0;
            for (int log = BaseBlockLog; ; log++)
            {
                int blocks = (samples.Length + (1 << log) - 1) >> log;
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
                _count[l] = blocks;
                _lo[l] = new float[blocks];
                _hi[l] = new float[blocks];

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
    }
}
