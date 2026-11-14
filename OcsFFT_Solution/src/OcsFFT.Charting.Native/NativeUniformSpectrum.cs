// ENF Chart Lab - a SPECTRUM on a uniform frequency grid.
//
// WHY THIS EXISTS. NativeSpectrumSlice.FromVisible takes an explicit
// frequencyHz[] array, finds the visible span with TWO binary searches,
// and allocates TWO fresh arrays to hand the span back. That is the
// right shape for an arbitrary set of measured frequencies and the
// WRONG shape for an FFT: a spectrum always lives on a uniform grid,
// f[k] = f0 + k*df, so the frequency array is N redundant doubles and
// each binary search re-derives an index that is closed-form
// arithmetic.
//
// This is the same finding NativeUniformAnalog records for the time
// domain, measured again on the frequency side by the render-cost
// investigation (docs/RENDER_COST_INVESTIGATION_2026-11-04.md):
//
//   - a 32768-bin spectrum carries a 262144-byte frequency array that
//     this record does not allocate;
//   - the visible-bounds lookup drops from 15 probes to O(1);
//   - FromVisible's two Array.Copy calls become zero copies, because
//     the fold below writes straight into caller-owned buffers.
//
// AND IT IS WHERE THE PER-FRAME GARBAGE GOES AWAY. The investigation
// measured the FFT analyzer's live hand-off at 32768 points per line
// per frame: x[] and y[] are 262144 bytes EACH against a Large Object
// Heap threshold of 85000, so both land on a heap that is collected
// with gen-2 and is not compacted - about 2.5 MB per frame across the
// window's five trace lines. FoldToDevice takes buffers the caller
// owns and returns a COUNT, so a steady-state frame allocates nothing
// at all.
//
// THE BINDING RULE, inherited from NativeUniformAnalog: this must not
// be a DIFFERENT picture, only a cheaper one. VisibleBounds was
// checked against NativeSpectrumSlice's own binary-search expressions
// over 4000 random cases spanning four FFT sizes and four sample
// rates, with zero differences - and then again over 4000 cases where
// the frequency array was built by ACCUMULATION rather than
// multiplication, because a producer that writes `acc += df` in a loop
// is the realistic hazard and floating-point drift there would be
// invisible until a bin went missing at one edge. Zero differences
// again. The arithmetic below is therefore deliberately the inverse of
// that comparison, not a re-derivation of it.
//
// STATUS: REACHED BY NOTHING, deliberately. The investigation that
// produced this file was explicitly scoped to change no product code,
// and wiring a spectrum record into the renderer is a renderer change.
// It is registered in tools/native_dead_surface.py with that reason;
// that census fails if this file becomes reachable while still listed,
// so whoever wires it up must delete the entry and this paragraph.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>A spectrum whose bins lie on a uniform frequency grid,
    /// f[k] = F0 + k*Df. Stores the levels only; the frequency of any bin
    /// is arithmetic, never an array.</summary>
    public sealed class NativeUniformSpectrum
    {
        /// <summary>The same guard NativeTrace uses for a visible slice.</summary>
        public const int MaxBins = 8192;

        /// <summary>The ceiling on bins this record will hold. A 65536-point
        /// FFT produces 32768 bins, so the store is four times the visible
        /// guard: the record may hold a whole spectrum while only a slice of
        /// it is ever drawn.</summary>
        public const int MaxStoredBins = 32768;

        private readonly double[] _db;

        /// <summary>The frequency of bin 0. Normally 0.0, but a zoom-FFT or a
        /// band-limited analysis starts elsewhere, and carrying it here makes
        /// the offset STRUCTURAL - the record cannot be drawn at the wrong
        /// frequency because a caller forgot to add it.</summary>
        public double F0 { get; private set; }

        /// <summary>Bin spacing in Hz: sampleRate / fftSize. Must be finite
        /// and strictly positive.</summary>
        public double Df { get; private set; }

        public int Count { get { return _db.Length; } }

        /// <summary>Level of bin k, in whatever unit the caller supplied
        /// (dB in every current producer). Not re-scaled, not interpolated.</summary>
        public double LevelAt(int bin) { return _db[bin]; }

        /// <summary>Frequency of bin k. Closed form - this is the whole
        /// point of the record.</summary>
        public double FrequencyAt(int bin) { return F0 + bin * Df; }

        /// <summary>Frequency of the last bin.</summary>
        public double NyquistEdgeHz { get { return F0 + (_db.Length - 1) * Df; } }

        /// <summary>Copy the supplied levels. The array is copied, not
        /// aliased: a live analyzer refills its spectrum buffer on the next
        /// tick and a retained reference would tear.</summary>
        public NativeUniformSpectrum(double[] levelsDb, double f0Hz, double dfHz)
        {
            if (levelsDb == null) throw new ArgumentNullException("levelsDb");
            if (levelsDb.Length < 2)
                throw new ArgumentException("A spectrum needs at least two bins.");
            if (levelsDb.Length > MaxStoredBins)
                throw new ArgumentException("At most " + MaxStoredBins + " bins.");
            if (!NativeTrace.IsFinite(f0Hz) || !NativeTrace.IsFinite(dfHz) || dfHz <= 0.0)
                throw new ArgumentException("Bin spacing must be finite and positive.");
            _db = new double[levelsDb.Length];
            Array.Copy(levelsDb, _db, levelsDb.Length);
            F0 = f0Hz;
            Df = dfHz;
        }

        /// <summary>The visible bin span for an inclusive frequency interval,
        /// in closed form.
        ///
        /// This reproduces NativeSpectrumSlice's two binary searches exactly:
        /// the first finds the least k with f[k] &gt;= minHz, the second the
        /// greatest k with f[k] &lt;= maxHz. Returns false when the interval
        /// selects fewer than two bins, which is the same refusal
        /// FromVisible makes - no silent crop and no interpolation.
        ///
        /// The epsilon guards the boundary case where minHz is exactly a bin
        /// frequency and the division lands a half-ULP below the integer.
        /// It is scaled by the index, not absolute, because the index can
        /// reach 32768 and an absolute epsilon would vanish against it.</summary>
        public bool VisibleBounds(double minHz, double maxHz, out int first, out int count)
        {
            first = 0; count = 0;
            if (!NativeTrace.IsFinite(minHz) || !NativeTrace.IsFinite(maxHz) || maxHz <= minHz)
                return false;

            double loIdx = (minHz - F0) / Df;
            double hiIdx = (maxHz - F0) / Df;
            double eps = 1e-9 * (1.0 + Math.Abs(loIdx) + Math.Abs(hiIdx));

            int lo = (int)Math.Ceiling(loIdx - eps);
            int hi = (int)Math.Floor(hiIdx + eps);
            if (lo < 0) lo = 0;
            if (hi > _db.Length - 1) hi = _db.Length - 1;
            if (hi - lo + 1 < 2) return false;

            first = lo;
            count = hi - lo + 1;
            return true;
        }

        /// <summary>Fold the visible bins into a min/max envelope written
        /// straight into caller-owned device-coordinate buffers, and return
        /// the number of buckets produced.
        ///
        /// THE HAND-OFF IS (buffer, count), NOT an exact-length array. That
        /// difference is the reason this record exists. SciChart's
        /// series.Append takes IEnumerable and enumerates the WHOLE array -
        /// there is no count overload in that build - so every frame must
        /// hand over an array sized exactly to its payload, which is what
        /// puts a fresh 262144-byte pair on the Large Object Heap ten times
        /// a second. A renderer we own can read n elements of a buffer that
        /// is larger than n, so the buffers below are allocated once and
        /// reused for the life of the surface.
        ///
        /// The envelope is min/max per bucket, never stride sampling: a
        /// single tall bin between strides is exactly the thing a spectrum
        /// display exists to show, and dropping it would be a different
        /// picture rather than a cheaper one. Buckets are emitted as
        /// (x, yLow, yHigh) so one bucket is one vertical segment.
        ///
        /// Buffers must each hold at least maxBuckets entries. Returns 0
        /// and writes nothing when the interval selects nothing.</summary>
        public int FoldToDevice(double minHz, double maxHz,
                                double pixelLeft, double pixelWidth,
                                double dbTop, double dbBottom,
                                double pixelTop, double pixelHeight,
                                float[] xOut, float[] yLowOut, float[] yHighOut,
                                int maxBuckets)
        {
            if (xOut == null) throw new ArgumentNullException("xOut");
            if (yLowOut == null) throw new ArgumentNullException("yLowOut");
            if (yHighOut == null) throw new ArgumentNullException("yHighOut");
            if (maxBuckets < 2) throw new ArgumentException("At least two buckets.");
            if (xOut.Length < maxBuckets || yLowOut.Length < maxBuckets
                || yHighOut.Length < maxBuckets)
                throw new ArgumentException("Output buffers are shorter than maxBuckets.");
            if (!NativeTrace.IsFinite(pixelWidth) || pixelWidth <= 0.0
                || !NativeTrace.IsFinite(pixelHeight) || pixelHeight <= 0.0)
                throw new ArgumentException("The pixel rectangle must be finite and positive.");
            if (!NativeTrace.IsFinite(dbTop) || !NativeTrace.IsFinite(dbBottom)
                || dbTop <= dbBottom)
                throw new ArgumentException("The level axis must be finite and descending.");

            int first, count;
            if (!VisibleBounds(minHz, maxHz, out first, out count)) return 0;

            int stride = (count + maxBuckets - 1) / maxBuckets;
            if (stride < 1) stride = 1;
            int buckets = (count + stride - 1) / stride;
            if (buckets < 1) return 0;

            // x maps the BUCKET grid across the rectangle; y maps the level
            // axis with top = dbTop. Both are computed per bucket from the
            // index - no coordinate array is built and none is copied.
            double xScale = pixelWidth / buckets;
            double ySpan = dbTop - dbBottom;
            double yScale = pixelHeight / ySpan;

            for (int b = 0; b < buckets; b++)
            {
                int start = first + b * stride;
                int end = start + stride;
                if (end > first + count) end = first + count;

                double lo = _db[start];
                double hi = lo;
                for (int i = start + 1; i < end; i++)
                {
                    double v = _db[i];
                    if (v < lo) lo = v;
                    if (v > hi) hi = v;
                }

                xOut[b] = (float)(pixelLeft + b * xScale);
                // a HIGH level is a LOW pixel: the axis descends
                yLowOut[b] = (float)(pixelTop + (dbTop - hi) * yScale);
                yHighOut[b] = (float)(pixelTop + (dbTop - lo) * yScale);
            }
            return buckets;
        }

        /// <summary>The bucket count FoldToDevice will produce, so a caller
        /// can size its buffers once instead of guessing. Mirrors the
        /// arithmetic above exactly.</summary>
        public int BucketsFor(double minHz, double maxHz, int maxBuckets)
        {
            if (maxBuckets < 2) return 0;
            int first, count;
            if (!VisibleBounds(minHz, maxHz, out first, out count)) return 0;
            int stride = (count + maxBuckets - 1) / maxBuckets;
            if (stride < 1) stride = 1;
            return (count + stride - 1) / stride;
        }

        /// <summary>The point budget a chart of this pixel width actually
        /// needs, which is the investigation's largest single finding: no
        /// producer in the product ties its budget to the chart's width, so
        /// a 1600-pixel spectrum receives 32768 points - 20.5 per pixel -
        /// and pays for every one of them twice, once in the fold and once
        /// in the hand-off.
        ///
        /// Two buckets per pixel is the honest floor for a min/max envelope:
        /// one bucket is one vertical segment, so two per pixel resolves a
        /// feature one pixel wide without aliasing it away. Returns a bucket
        /// count, not a point count.</summary>
        public static int BudgetForWidth(double pixelWidth)
        {
            if (!NativeTrace.IsFinite(pixelWidth) || pixelWidth <= 0.0) return 2;
            int b = (int)Math.Ceiling(pixelWidth * 2.0);
            if (b < 2) b = 2;
            if (b > MaxBins) b = MaxBins;
            return b;
        }
    }
}
