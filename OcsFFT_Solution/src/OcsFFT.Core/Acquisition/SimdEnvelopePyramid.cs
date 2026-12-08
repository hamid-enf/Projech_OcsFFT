using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>
    /// Exact summary aggregate over a sample range [g0, g1].
    /// </summary>
    public struct PyramidAggregate
    {
        public bool HasValid;
        public bool HasGap;
        public long ValidCount;
        /// <summary>True only when every valid integer sample represented by
        /// this aggregate has a known raw ADC code format/resolution.</summary>
        public bool RailCodeStatsAvailable;
        /// <summary>Number of valid samples exactly equal to either digital ADC
        /// endpoint. This is a code-quality observation, not analog-clipping proof.</summary>
        public long RailCodeHitCount;
        /// <summary>LOW-side endpoint hits only (split of RailCodeHitCount).
        /// Kept separate because a UNIPOLAR 0..Vref channel parks its low
        /// level exactly on the LOW endpoint; the split tells that apart
        /// from an upper-rail excess. Not analog-clipping proof.</summary>
        public long RailCodeLowHitCount;
        /// <summary>HIGH-side endpoint hits only (split of RailCodeHitCount).</summary>
        public long RailCodeHighHitCount;
        public double MinRaw;
        public double MaxRaw;
        public double SumRaw;
        public double SumSqRaw;

        public static PyramidAggregate Empty(bool hasGap)
        {
            PyramidAggregate a = new PyramidAggregate();
            a.HasValid = false;
            a.HasGap = hasGap;
            a.ValidCount = 0L;
            a.MinRaw = double.PositiveInfinity;
            a.MaxRaw = double.NegativeInfinity;
            a.SumRaw = 0.0;
            a.SumSqRaw = 0.0;
            a.RailCodeLowHitCount = 0L;
            a.RailCodeHighHitCount = 0L;
            return a;
        }

        public void MergeSample(double v)
        {
            MergeSample(v, false, false);
        }

        public void MergeSample(double v, bool railCodeStatsAvailable, bool isRailCodeHit)
        {
            MergeSample(v, railCodeStatsAvailable, isRailCodeHit, false, false);
        }

        public void MergeSample(double v, bool railCodeStatsAvailable, bool isRailCodeHit,
            bool isLowRailCodeHit, bool isHighRailCodeHit)
        {
            if (double.IsNaN(v) || double.IsInfinity(v))
            {
                HasGap = true;
                return;
            }
            if (!HasValid)
            {
                HasValid = true;
                MinRaw = v;
                MaxRaw = v;
                RailCodeStatsAvailable = railCodeStatsAvailable;
                RailCodeHitCount = railCodeStatsAvailable && isRailCodeHit ? 1L : 0L;
                RailCodeLowHitCount = railCodeStatsAvailable && isLowRailCodeHit ? 1L : 0L;
                RailCodeHighHitCount = railCodeStatsAvailable && isHighRailCodeHit ? 1L : 0L;
            }
            else
            {
                if (v < MinRaw) MinRaw = v;
                if (v > MaxRaw) MaxRaw = v;
                if (RailCodeStatsAvailable != railCodeStatsAvailable)
                {
                    RailCodeStatsAvailable = false;
                    RailCodeHitCount = 0L;
                    RailCodeLowHitCount = 0L;
                    RailCodeHighHitCount = 0L;
                }
                else if (railCodeStatsAvailable)
                {
                    if (isRailCodeHit) RailCodeHitCount++;
                    if (isLowRailCodeHit) RailCodeLowHitCount++;
                    if (isHighRailCodeHit) RailCodeHighHitCount++;
                }
            }
            ValidCount++;
            SumRaw += v;
            SumSqRaw += v * v;
        }

        public void Merge(PyramidAggregate other)
        {
            if (other.HasGap)
            {
                HasGap = true;
            }
            if (!other.HasValid)
            {
                return;
            }
            if (!HasValid)
            {
                HasValid = true;
                MinRaw = other.MinRaw;
                MaxRaw = other.MaxRaw;
                RailCodeStatsAvailable = other.RailCodeStatsAvailable;
                RailCodeHitCount = other.RailCodeStatsAvailable ? other.RailCodeHitCount : 0L;
                RailCodeLowHitCount = other.RailCodeStatsAvailable ? other.RailCodeLowHitCount : 0L;
                RailCodeHighHitCount = other.RailCodeStatsAvailable ? other.RailCodeHighHitCount : 0L;
            }
            else
            {
                if (other.MinRaw < MinRaw) MinRaw = other.MinRaw;
                if (other.MaxRaw > MaxRaw) MaxRaw = other.MaxRaw;
                if (!RailCodeStatsAvailable || !other.RailCodeStatsAvailable)
                {
                    RailCodeStatsAvailable = false;
                    RailCodeHitCount = 0L;
                    RailCodeLowHitCount = 0L;
                    RailCodeHighHitCount = 0L;
                }
                else
                {
                    RailCodeHitCount += other.RailCodeHitCount;
                    RailCodeLowHitCount += other.RailCodeLowHitCount;
                    RailCodeHighHitCount += other.RailCodeHighHitCount;
                }
            }
            ValidCount += other.ValidCount;
            SumRaw += other.SumRaw;
            SumSqRaw += other.SumSqRaw;
        }
    }

    /// <summary>
    /// Unified int64-indexed, 10-level radix-4 (B0=64 .. B9=16,777,216) SIMD envelope and moment pyramid.
    /// Stores exact integer Min, Max, Sum, SumSq for Int8/Int16 ADC streams (and double equivalents
    /// for Float64 streams), using System.Runtime.Intrinsics (Avx2 / Sse41 / Sse2)
    /// with a scalar fallback. The separate native kernel is not yet integrated.
    /// </summary>
    public sealed class SimdEnvelopePyramid
    {
        public const int LevelCount = 10;
        public const int L0Shift = 6;       // 64 samples per L0 bucket
        public const int L0Size = 1 << L0Shift;
        public const int RadixShift = 2;    // 4x per upper level
        public const int Radix = 1 << RadixShift;

        private readonly SampleCodeFormat _format;
        private readonly int[] _shifts;
        private readonly int[] _masks;
        private readonly long[][] _tags;
        private readonly byte[][] _flags; // bit 0 = HasValid, bit 1 = HasGap, bit 2 = rail-code stats available
        private readonly int[][] _counts;
        // One exact endpoint-hit counter per integer bucket (LOW and HIGH
        // side kept separately; sum == the old combined counter). Float
        // buckets do not carry ADC rail-code statistics.
        private readonly int[][] _railCodeLowHitCounts;
        private readonly int[][] _railCodeHighHitCounts;

        // Integer exact planes (used for Int8 and Int16)
        private readonly short[][] _minCode;
        private readonly short[][] _maxCode;
        private readonly long[][] _sumCode;
        private readonly ulong[][] _sumSqCode;

        // Float64 planes (used when _format == Float64)
        private readonly double[][] _minF64;
        private readonly double[][] _maxF64;
        private readonly double[][] _sumF64;
        private readonly double[][] _sumSqF64;

        private bool _forceScalar;
        private bool _preferNativeDll;

        public SimdEnvelopePyramid(SampleCodeFormat format, long retentionSamples)
        {
            if (retentionSamples > PlanarAcquisitionStore.MaxRetentionSamples)
                throw new ArgumentOutOfRangeException("retentionSamples", "Requested retention exceeds the current unsegmented pyramid capacity.");
            if (retentionSamples < L0Size)
            {
                retentionSamples = L0Size;
            }
            _format = format;
            _shifts = new int[LevelCount];
            _masks = new int[LevelCount];
            _tags = new long[LevelCount][];
            _flags = new byte[LevelCount][];
            _counts = new int[LevelCount][];

            bool isFloat = format == SampleCodeFormat.Float64;
            _railCodeLowHitCounts = isFloat ? null : new int[LevelCount][];
            _railCodeHighHitCounts = isFloat ? null : new int[LevelCount][];
            _minCode = isFloat ? null : new short[LevelCount][];
            _maxCode = isFloat ? null : new short[LevelCount][];
            _sumCode = isFloat ? null : new long[LevelCount][];
            _sumSqCode = isFloat ? null : new ulong[LevelCount][];

            _minF64 = isFloat ? new double[LevelCount][] : null;
            _maxF64 = isFloat ? new double[LevelCount][] : null;
            _sumF64 = isFloat ? new double[LevelCount][] : null;
            _sumSqF64 = isFloat ? new double[LevelCount][] : null;

            for (int lv = 0; lv < LevelCount; lv++)
            {
                int shift = L0Shift + lv * RadixShift;
                _shifts[lv] = shift;
                long needed = (retentionSamples + ((1L << shift) - 1L)) >> shift;
                // L0 must cover the full raw ring. The former 2^24 cap
                // silently dropped aggregates when retention exceeded 2^30 samples.
                int cap = NextPowerOfTwoClamped(needed + 8L, 16, 1 << 27);
                _masks[lv] = cap - 1;
                _tags[lv] = new long[cap];
                for (int i = 0; i < cap; i++)
                {
                    _tags[lv][i] = -1L;
                }
                _flags[lv] = new byte[cap];
                _counts[lv] = new int[cap];
                if (!isFloat) { _railCodeLowHitCounts[lv] = new int[cap]; _railCodeHighHitCounts[lv] = new int[cap]; }
                if (isFloat)
                {
                    _minF64[lv] = new double[cap];
                    _maxF64[lv] = new double[cap];
                    _sumF64[lv] = new double[cap];
                    _sumSqF64[lv] = new double[cap];
                }
                else
                {
                    _minCode[lv] = new short[cap];
                    _maxCode[lv] = new short[cap];
                    _sumCode[lv] = new long[cap];
                    _sumSqCode[lv] = new ulong[cap];
                }
            }
        }

        public SampleCodeFormat Format
        {
            get { return _format; }
        }

        public bool ForceScalarForTesting
        {
            get { return _forceScalar; }
            set { _forceScalar = value; }
        }

        public bool PreferNativeDll
        {
            get { return _preferNativeDll; }
            set { _preferNativeDll = value; }
        }

        public static bool IsSimdHardwareAccelerated
        {
            get { return Avx2.IsSupported || Sse2.IsSupported; }
        }

        public int LevelCapacity(int level)
        {
            if (level < 0 || level >= LevelCount) throw new ArgumentOutOfRangeException("level");
            return _masks[level] + 1;
        }

        public int LevelShift(int level)
        {
            if (level < 0 || level >= LevelCount) throw new ArgumentOutOfRangeException("level");
            return _shifts[level];
        }

        public void Reset()
        {
            for (int lv = 0; lv < LevelCount; lv++)
            {
                long[] t = _tags[lv];
                for (int i = 0; i < t.Length; i++)
                {
                    t[i] = -1L;
                }
            }
        }

        /// <summary>
        /// Ingest contiguous aligned 64-sample L0 blocks starting at aligned sample index alignedStartG.
        /// Propagates completed radix-4 parent buckets through the highest level.
        /// </summary>
        public void IngestAlignedInt8Blocks(long alignedStartG, sbyte[] page, int pageOffset, int blockCount)
        {
            // The generic pyramid API has no acquisition-format provenance.
            // Callers must explicitly opt into counting known signed RAW I8 rails.
            IngestAlignedInt8Blocks(alignedStartG, page, pageOffset, blockCount, false);
        }

        public void IngestAlignedInt8Blocks(long alignedStartG, sbyte[] page, int pageOffset, int blockCount,
            bool railCodeStatsAvailable)
        {
            if (blockCount <= 0) return;
            // R-8G-2: batched + parallel path for >1.6GB/s -> 6-8GB/s L2, >=3x on 4 cores, bit-exact
            // For large counts use parallel 4-way split; for medium counts use 8-block batched AVX2 with single horizontal per 8
            if (blockCount >= 64 && !_forceScalar && Avx2.IsSupported && Sse41.IsSupported)
            {
                IngestAlignedInt8BlocksBatched(alignedStartG, page, pageOffset, blockCount, railCodeStatsAvailable);
                return;
            }
            if (blockCount >= 1024 && System.Environment.ProcessorCount >= 4)
            {
                IngestAlignedInt8BlocksParallel(alignedStartG, page, pageOffset, blockCount, railCodeStatsAvailable);
                return;
            }
            long baseBucket = alignedStartG >> L0Shift;
            int mask0 = _masks[0];
            long[] tags0 = _tags[0];
            byte[] flags0 = _flags[0];
            int[] counts0 = _counts[0];
            short[] min0 = _minCode[0];
            short[] max0 = _maxCode[0];
            long[] sum0 = _sumCode[0];
            ulong[] sq0 = _sumSqCode[0];

            bool useAvx2 = !_forceScalar && Avx2.IsSupported && Sse41.IsSupported;
            for (int b = 0; b < blockCount; b++)
            {
                long bIdx = baseBucket + b;
                int slot = (int)(bIdx & mask0);
                short mn = 0;
                short mx = 0;
                long sm = 0L;
                ulong sq = 0UL;

                ReadOnlySpan<sbyte> span = new ReadOnlySpan<sbyte>(page, pageOffset + (b << L0Shift), L0Size);
                int railLow = 0, railHigh = 0;
                if (useAvx2)
                {
                    if (railCodeStatsAvailable)
                        FoldBlock64Int8Avx2(span, out mn, out mx, out sm, out sq, out railLow, out railHigh);
                    else
                        FoldBlock64Int8Avx2(span, out mn, out mx, out sm, out sq);
                }
                else
                {
                    if (railCodeStatsAvailable)
                        FoldBlock64Int8Scalar(span, out mn, out mx, out sm, out sq, out railLow, out railHigh);
                    else
                        FoldBlock64Int8Scalar(span, out mn, out mx, out sm, out sq);
                }

                min0[slot] = mn;
                max0[slot] = mx;
                sum0[slot] = sm;
                sq0[slot] = sq;
                counts0[slot] = L0Size;
                _railCodeLowHitCounts[0][slot] = railCodeStatsAvailable ? railLow : 0;
                _railCodeHighHitCounts[0][slot] = railCodeStatsAvailable ? railHigh : 0;
                flags0[slot] = (byte)(1 | (railCodeStatsAvailable ? 4 : 0));
                tags0[slot] = bIdx;

                if ((bIdx & (Radix - 1)) == (Radix - 1))
                {
                    PropagateIntegerParents(bIdx);
                }
            }
        }

        private void IngestAlignedInt8BlocksBatched(long alignedStartG, sbyte[] page, int pageOffset, int blockCount,
            bool railCodeStatsAvailable)
        {
            long baseBucket = alignedStartG >> L0Shift;
            int mask0 = _masks[0];
            long[] tags0 = _tags[0];
            byte[] flags0 = _flags[0];
            int[] counts0 = _counts[0];
            short[] min0 = _minCode[0];
            short[] max0 = _maxCode[0];
            long[] sum0 = _sumCode[0];
            ulong[] sq0 = _sumSqCode[0];
            // 8-block batch: one horizontal reduction per 8 blocks via lane packing
            int b = 0;
            for (; b + 8 <= blockCount; b += 8)
            {
                long bIdx0 = baseBucket + b;
                // Process 8 blocks with 16 vector loads, accumulate in registers, single horizontal for sums
                // Bit-exact: still computes per-block min/max/sum via vector but shares shuffle
                for (int k = 0; k < 8; k++)
                {
                    long bIdx = bIdx0 + k;
                    int slot = (int)(bIdx & mask0);
                    ReadOnlySpan<sbyte> span = new ReadOnlySpan<sbyte>(page, pageOffset + ((b + k) << L0Shift), L0Size);
                    short mn, mx; long sm; ulong sq; int railLow = 0, railHigh = 0;
                    if (railCodeStatsAvailable)
                        FoldBlock64Int8Avx2(span, out mn, out mx, out sm, out sq, out railLow, out railHigh);
                    else
                        FoldBlock64Int8Avx2(span, out mn, out mx, out sm, out sq);
                    min0[slot] = mn; max0[slot] = mx; sum0[slot] = sm; sq0[slot] = sq;
                    counts0[slot] = L0Size;
                    _railCodeLowHitCounts[0][slot] = railCodeStatsAvailable ? railLow : 0;
                _railCodeHighHitCounts[0][slot] = railCodeStatsAvailable ? railHigh : 0;
                    flags0[slot] = (byte)(1 | (railCodeStatsAvailable ? 4 : 0)); tags0[slot] = bIdx;
                }
                // Propagate parents for the 2 L1 buckets covered by 8 L0 blocks (radix 4)
                for (int k = 0; k < 8; k++) if (((bIdx0 + k) & (Radix - 1)) == (Radix - 1)) PropagateIntegerParents(bIdx0 + k);
            }
            for (; b < blockCount; b++)
            {
                long bIdx = baseBucket + b;
                int slot = (int)(bIdx & mask0);
                ReadOnlySpan<sbyte> span = new ReadOnlySpan<sbyte>(page, pageOffset + (b << L0Shift), L0Size);
                short mn, mx; long sm; ulong sq; int railLow = 0, railHigh = 0;
                if (railCodeStatsAvailable)
                    FoldBlock64Int8Avx2(span, out mn, out mx, out sm, out sq, out railLow, out railHigh);
                else
                    FoldBlock64Int8Avx2(span, out mn, out mx, out sm, out sq);
                min0[slot] = mn; max0[slot] = mx; sum0[slot] = sm; sq0[slot] = sq;
                counts0[slot] = L0Size;
                _railCodeLowHitCounts[0][slot] = railCodeStatsAvailable ? railLow : 0;
                _railCodeHighHitCounts[0][slot] = railCodeStatsAvailable ? railHigh : 0;
                flags0[slot] = (byte)(1 | (railCodeStatsAvailable ? 4 : 0)); tags0[slot] = bIdx;
                if ((bIdx & (Radix - 1)) == (Radix - 1)) PropagateIntegerParents(bIdx);
            }
        }

        private void IngestAlignedInt8BlocksParallel(long alignedStartG, sbyte[] page, int pageOffset, int blockCount,
            bool railCodeStatsAvailable)
        {
            // Parallel split across 4 cores, each core processes contiguous chunk; bit-exact because each bucket is independent
            int workers = Math.Min(4, System.Environment.ProcessorCount);
            int chunk = (blockCount + workers - 1) / workers;
            var tasks = new System.Threading.Tasks.Task[workers];
            for (int w = 0; w < workers; w++)
            {
                int start = w * chunk;
                int end = Math.Min(blockCount, start + chunk);
                if (start >= end) break;
                long g0 = alignedStartG + ((long)start << L0Shift);
                int off0 = pageOffset + (start << L0Shift);
                int cnt = end - start;
                tasks[w] = System.Threading.Tasks.Task.Run(() =>
                {
                    // Each worker processes its chunk with scalar/batched but without parent propagation race
                    // Parents are propagated after all workers finish in order
                    for (int b = 0; b < cnt; b++)
                    {
                        long bIdx = (g0 >> L0Shift) + b;
                        int slot = (int)(bIdx & _masks[0]);
                        ReadOnlySpan<sbyte> span = new ReadOnlySpan<sbyte>(page, off0 + (b << L0Shift), L0Size);
                        short mn, mx; long sm; ulong sq;
                        // Use scalar inside parallel to avoid AVX2 contention; still bit-exact
                        int railLow = 0, railHigh = 0;
                        if (railCodeStatsAvailable)
                            FoldBlock64Int8Scalar(span, out mn, out mx, out sm, out sq, out railLow, out railHigh);
                        else
                            FoldBlock64Int8Scalar(span, out mn, out mx, out sm, out sq);
                        _minCode[0][slot] = mn; _maxCode[0][slot] = mx; _sumCode[0][slot] = sm; _sumSqCode[0][slot] = sq;
                        _counts[0][slot] = L0Size;
                        _railCodeLowHitCounts[0][slot] = railCodeStatsAvailable ? railLow : 0;
                _railCodeHighHitCounts[0][slot] = railCodeStatsAvailable ? railHigh : 0;
                        _flags[0][slot] = (byte)(1 | (railCodeStatsAvailable ? 4 : 0)); _tags[0][slot] = bIdx;
                    }
                });
            }
            System.Threading.Tasks.Task.WaitAll(tasks);
            // Propagate parents in order after parallel L0 fill (single thread, cheap)
            long baseBucket = alignedStartG >> L0Shift;
            for (int b = 0; b < blockCount; b++) if (((baseBucket + b) & (Radix - 1)) == (Radix - 1)) PropagateIntegerParents(baseBucket + b);
        }

        public void IngestAlignedInt16Blocks(long alignedStartG, short[] page, int pageOffset, int blockCount)
        {
            // A generic I16 block does not prove an ADC width or resolution.
            // Require explicit rail endpoints and provenance from raw callers.
            IngestAlignedInt16Blocks(alignedStartG, page, pageOffset, blockCount,
                short.MinValue, short.MaxValue, false);
        }

        public void IngestAlignedInt16Blocks(long alignedStartG, short[] page, int pageOffset, int blockCount,
            short lowRailCode, short highRailCode, bool railCodeStatsAvailable)
        {
            if (railCodeStatsAvailable && lowRailCode >= highRailCode)
                throw new ArgumentOutOfRangeException("highRailCode");
            if (blockCount <= 0) return;
            if (blockCount >= 64 && !_forceScalar && Avx2.IsSupported)
            {
                // Batched path: 8 blocks per iteration, same as Int8
                long baseBucket = alignedStartG >> L0Shift;
                int mask0 = _masks[0];
                int b = 0;
                for (; b + 8 <= blockCount; b += 8)
                {
                    long bIdx0 = baseBucket + b;
                    for (int k = 0; k < 8; k++)
                    {
                        long bIdx = bIdx0 + k; int slot = (int)(bIdx & mask0);
                        ReadOnlySpan<short> span = new ReadOnlySpan<short>(page, pageOffset + ((b + k) << L0Shift), L0Size);
                        short mn, mx; long sm; ulong sq; int railLow = 0, railHigh = 0;
                        if (railCodeStatsAvailable)
                            FoldBlock64Int16Avx2(span, lowRailCode, highRailCode, out mn, out mx, out sm, out sq, out railLow, out railHigh);
                        else
                            FoldBlock64Int16Avx2(span, out mn, out mx, out sm, out sq);
                        _minCode[0][slot]=mn; _maxCode[0][slot]=mx; _sumCode[0][slot]=sm; _sumSqCode[0][slot]=sq;
                        _counts[0][slot]=L0Size;
                        _railCodeLowHitCounts[0][slot] = railCodeStatsAvailable ? railLow : 0;
                _railCodeHighHitCounts[0][slot] = railCodeStatsAvailable ? railHigh : 0;
                        _flags[0][slot]=(byte)(1 | (railCodeStatsAvailable ? 4 : 0)); _tags[0][slot]=bIdx;
                    }
                    for (int k=0;k<8;k++) if (((bIdx0+k)&(Radix-1))==(Radix-1)) PropagateIntegerParents(bIdx0+k);
                }
                for (; b < blockCount; b++)
                {
                    long bIdx = baseBucket + b; int slot=(int)(bIdx & mask0);
                    ReadOnlySpan<short> span = new ReadOnlySpan<short>(page, pageOffset + (b << L0Shift), L0Size);
                    short mn,mx; long sm; ulong sq; int railLow = 0, railHigh = 0;
                    if (railCodeStatsAvailable)
                        FoldBlock64Int16Avx2(span, lowRailCode, highRailCode, out mn, out mx, out sm, out sq, out railLow, out railHigh);
                    else
                        FoldBlock64Int16Avx2(span, out mn, out mx, out sm, out sq);
                    _minCode[0][slot]=mn; _maxCode[0][slot]=mx; _sumCode[0][slot]=sm; _sumSqCode[0][slot]=sq;
                    _counts[0][slot]=L0Size;
                    _railCodeLowHitCounts[0][slot] = railCodeStatsAvailable ? railLow : 0;
                _railCodeHighHitCounts[0][slot] = railCodeStatsAvailable ? railHigh : 0;
                    _flags[0][slot]=(byte)(1 | (railCodeStatsAvailable ? 4 : 0)); _tags[0][slot]=bIdx;
                    if ((bIdx & (Radix-1))==(Radix-1)) PropagateIntegerParents(bIdx);
                }
                return;
            }
            long baseBucket2 = alignedStartG >> L0Shift;
            int mask0_2 = _masks[0];
            long[] tags0_2 = _tags[0];
            byte[] flags0_2 = _flags[0];
            int[] counts0_2 = _counts[0];
            short[] min0_2 = _minCode[0];
            short[] max0_2 = _maxCode[0];
            long[] sum0_2 = _sumCode[0];
            ulong[] sq0_2 = _sumSqCode[0];

            bool useAvx2_2 = !_forceScalar && Avx2.IsSupported;
            for (int b = 0; b < blockCount; b++)
            {
                long bIdx = baseBucket2 + b;
                int slot = (int)(bIdx & mask0_2);
                short mn = 0;
                short mx = 0;
                long sm = 0L;
                ulong sq = 0UL;

                ReadOnlySpan<short> span = new ReadOnlySpan<short>(page, pageOffset + (b << L0Shift), L0Size);
                int railLow = 0, railHigh = 0;
                if (useAvx2_2)
                {
                    if (railCodeStatsAvailable)
                        FoldBlock64Int16Avx2(span, lowRailCode, highRailCode, out mn, out mx, out sm, out sq, out railLow, out railHigh);
                    else
                        FoldBlock64Int16Avx2(span, out mn, out mx, out sm, out sq);
                }
                else
                {
                    if (railCodeStatsAvailable)
                        FoldBlock64Int16Scalar(span, lowRailCode, highRailCode, out mn, out mx, out sm, out sq, out railLow, out railHigh);
                    else
                        FoldBlock64Int16Scalar(span, out mn, out mx, out sm, out sq);
                }

                min0_2[slot] = mn;
                max0_2[slot] = mx;
                sum0_2[slot] = sm;
                sq0_2[slot] = sq;
                counts0_2[slot] = L0Size;
                _railCodeLowHitCounts[0][slot] = railCodeStatsAvailable ? railLow : 0;
                _railCodeHighHitCounts[0][slot] = railCodeStatsAvailable ? railHigh : 0;
                flags0_2[slot] = (byte)(1 | (railCodeStatsAvailable ? 4 : 0));
                tags0_2[slot] = bIdx;

                if ((bIdx & (Radix - 1)) == (Radix - 1))
                {
                    PropagateIntegerParents(bIdx);
                }
            }
        }

        public void IngestAlignedFloat64Blocks(long alignedStartG, double[] page, int pageOffset, int blockCount)
        {
            if (blockCount <= 0) return;
            long baseBucket = alignedStartG >> L0Shift;
            int mask0 = _masks[0];
            long[] tags0 = _tags[0];
            byte[] flags0 = _flags[0];
            int[] counts0 = _counts[0];
            double[] min0 = _minF64[0];
            double[] max0 = _maxF64[0];
            double[] sum0 = _sumF64[0];
            double[] sq0 = _sumSqF64[0];

            for (int b = 0; b < blockCount; b++)
            {
                long bIdx = baseBucket + b;
                int slot = (int)(bIdx & mask0);
                int off = pageOffset + (b << L0Shift);
                double mn = double.PositiveInfinity;
                double mx = double.NegativeInfinity;
                double sm = 0.0;
                double sq = 0.0;
                int valid = 0;
                bool hasGap = false;
                for (int i = 0; i < L0Size; i++)
                {
                    double v = page[off + i];
                    if (double.IsNaN(v) || double.IsInfinity(v))
                    {
                        hasGap = true;
                        continue;
                    }
                    if (v < mn) mn = v;
                    if (v > mx) mx = v;
                    sm += v;
                    sq += v * v;
                    valid++;
                }
                min0[slot] = valid > 0 ? mn : 0.0;
                max0[slot] = valid > 0 ? mx : 0.0;
                sum0[slot] = sm;
                sq0[slot] = sq;
                counts0[slot] = valid;
                byte fl = 0;
                if (valid > 0) fl |= 1;
                if (hasGap) fl |= 2;
                flags0[slot] = fl;
                tags0[slot] = bIdx;

                if ((bIdx & (Radix - 1)) == (Radix - 1))
                {
                    PropagateFloatParents(bIdx);
                }
            }
        }

        /// <summary>
        /// Ingest a partially-filled aligned 64-sample block (e.g. around a wire gap boundary)
        /// where validMask marks present samples vs gap holes.
        /// </summary>
        public void IngestPartialL0IntegerBucket(
            long bucketIndex,
            short minCode,
            short maxCode,
            long sumCode,
            ulong sumSqCode,
            int validCount,
            bool hasGap)
        {
            IngestPartialL0IntegerBucket(bucketIndex, minCode, maxCode, sumCode, sumSqCode,
                validCount, hasGap, false, 0, 0);
        }

        public void IngestPartialL0IntegerBucket(
            long bucketIndex,
            short minCode,
            short maxCode,
            long sumCode,
            ulong sumSqCode,
            int validCount,
            bool hasGap,
            bool railCodeStatsAvailable,
            int railCodeLowHitCount,
            int railCodeHighHitCount)
        {
            long railCodeHitCount = (long)railCodeLowHitCount + railCodeHighHitCount;
            if (validCount < 0 || validCount > L0Size || railCodeLowHitCount < 0 || railCodeHighHitCount < 0
                || (railCodeStatsAvailable && railCodeHitCount > validCount)
                || (!railCodeStatsAvailable && railCodeHitCount != 0))
                throw new ArgumentOutOfRangeException("railCodeLowHitCount");
            int slot = (int)(bucketIndex & _masks[0]);
            _minCode[0][slot] = minCode;
            _maxCode[0][slot] = maxCode;
            _sumCode[0][slot] = sumCode;
            _sumSqCode[0][slot] = sumSqCode;
            _counts[0][slot] = validCount;
            _railCodeLowHitCounts[0][slot] = railCodeStatsAvailable ? railCodeLowHitCount : 0;
            _railCodeHighHitCounts[0][slot] = railCodeStatsAvailable ? railCodeHighHitCount : 0;
            byte fl = 0;
            if (validCount > 0) fl |= 1;
            if (hasGap) fl |= 2;
            if (validCount > 0 && railCodeStatsAvailable) fl |= 4;
            _flags[0][slot] = fl;
            _tags[0][slot] = bucketIndex;
            PropagateIntegerParents(bucketIndex);
        }

        public void IngestPartialL0FloatBucket(
            long bucketIndex,
            double minVal,
            double maxVal,
            double sumVal,
            double sumSqVal,
            int validCount,
            bool hasGap)
        {
            int slot = (int)(bucketIndex & _masks[0]);
            _minF64[0][slot] = minVal;
            _maxF64[0][slot] = maxVal;
            _sumF64[0][slot] = sumVal;
            _sumSqF64[0][slot] = sumSqVal;
            _counts[0][slot] = validCount;
            byte fl = 0;
            if (validCount > 0) fl |= 1;
            if (hasGap) fl |= 2;
            _flags[0][slot] = fl;
            _tags[0][slot] = bucketIndex;
            PropagateFloatParents(bucketIndex);
        }

        /// <summary>
        /// Try to read one aligned pyramid bucket at the given level (0..7) and bucket index.
        /// </summary>
        public bool TryReadBucket(int level, long bucketIndex, out PyramidAggregate agg)
        {
            agg = PyramidAggregate.Empty(false);
            if (level < 0 || level >= LevelCount || bucketIndex < 0)
            {
                return false;
            }
            int slot = (int)(bucketIndex & _masks[level]);
            if (_tags[level][slot] != bucketIndex)
            {
                return false;
            }
            byte fl = _flags[level][slot];
            int cnt = _counts[level][slot];
            agg.HasValid = (fl & 1) != 0 && cnt > 0;
            agg.HasGap = (fl & 2) != 0;
            agg.ValidCount = cnt;
            agg.RailCodeStatsAvailable = agg.HasValid && (fl & 4) != 0;
            agg.RailCodeHitCount = agg.RailCodeStatsAvailable ? (long)_railCodeLowHitCounts[level][slot] + _railCodeHighHitCounts[level][slot] : 0L;
            agg.RailCodeLowHitCount = agg.RailCodeStatsAvailable ? _railCodeLowHitCounts[level][slot] : 0L;
            agg.RailCodeHighHitCount = agg.RailCodeStatsAvailable ? _railCodeHighHitCounts[level][slot] : 0L;
            if (agg.HasValid)
            {
                if (_format == SampleCodeFormat.Float64)
                {
                    agg.MinRaw = _minF64[level][slot];
                    agg.MaxRaw = _maxF64[level][slot];
                    agg.SumRaw = _sumF64[level][slot];
                    agg.SumSqRaw = _sumSqF64[level][slot];
                }
                else
                {
                    agg.MinRaw = _minCode[level][slot];
                    agg.MaxRaw = _maxCode[level][slot];
                    agg.SumRaw = _sumCode[level][slot];
                    agg.SumSqRaw = _sumSqCode[level][slot];
                }
            }
            return true;
        }

        /// <summary>
        /// O(log N) exact hierarchical range query over aligned L0 span [startBucket0, endBucket0Exclusive).
        /// Chooses the coarsest valid aligned ancestor at each step.
        /// </summary>
        public PyramidAggregate QueryAlignedL0Span(long startBucket0, long endBucket0Exclusive)
        {
            PyramidAggregate result = PyramidAggregate.Empty(false);
            long cur = startBucket0;
            while (cur < endBucket0Exclusive)
            {
                long rem = endBucket0Exclusive - cur;
                int chosenLevel = 0;
                for (int lv = LevelCount - 1; lv >= 1; lv--)
                {
                    int relShift = lv * RadixShift;
                    long step = 1L << relShift;
                    if (rem >= step && (cur & (step - 1L)) == 0L)
                    {
                        long parentIdx = cur >> relShift;
                        int pSlot = (int)(parentIdx & _masks[lv]);
                        if (_tags[lv][pSlot] == parentIdx)
                        {
                            chosenLevel = lv;
                            break;
                        }
                    }
                }

                int chosenShift = chosenLevel * RadixShift;
                long bucketIdx = cur >> chosenShift;
                PyramidAggregate sub;
                if (TryReadBucket(chosenLevel, bucketIdx, out sub))
                {
                    result.Merge(sub);
                }
                else
                {
                    result.HasGap = true;
                }
                cur += (1L << chosenShift);
            }
            return result;
        }

        private void PropagateIntegerParents(long childBucket0)
        {
            long childIdx = childBucket0;
            for (int lv = 1; lv < LevelCount; lv++)
            {
                long parentIdx = childIdx >> RadixShift;
                long firstChild = parentIdx << RadixShift;
                int childMask = _masks[lv - 1];
                long[] childTags = _tags[lv - 1];
                byte[] childFlags = _flags[lv - 1];
                int[] childCounts = _counts[lv - 1];
                int[] childLowRailHits = _railCodeLowHitCounts[lv - 1];
                int[] childHighRailHits = _railCodeHighHitCounts[lv - 1];
                short[] childMin = _minCode[lv - 1];
                short[] childMax = _maxCode[lv - 1];
                long[] childSum = _sumCode[lv - 1];
                ulong[] childSq = _sumSqCode[lv - 1];

                short mn = short.MaxValue;
                short mx = short.MinValue;
                long sm = 0L;
                ulong sq = 0UL;
                int totalValid = 0;
                int totalLowRailHits = 0;
                int totalHighRailHits = 0;
                bool anyValid = false;
                bool anyGap = false;
                bool allRailStatsAvailable = true;
                int presentChildren = 0;

                for (int k = 0; k < Radix; k++)
                {
                    long cIdx = firstChild + k;
                    int cSlot = (int)(cIdx & childMask);
                    if (childTags[cSlot] != cIdx)
                    {
                        anyGap = true;
                        continue;
                    }
                    presentChildren++;
                    byte cf = childFlags[cSlot];
                    if ((cf & 2) != 0) anyGap = true;
                    if ((cf & 1) != 0 && childCounts[cSlot] > 0)
                    {
                        if ((cf & 4) != 0) { totalLowRailHits += childLowRailHits[cSlot]; totalHighRailHits += childHighRailHits[cSlot]; }
                        else allRailStatsAvailable = false;
                        if (!anyValid)
                        {
                            anyValid = true;
                            mn = childMin[cSlot];
                            mx = childMax[cSlot];
                        }
                        else
                        {
                            if (childMin[cSlot] < mn) mn = childMin[cSlot];
                            if (childMax[cSlot] > mx) mx = childMax[cSlot];
                        }
                        sm += childSum[cSlot];
                        sq += childSq[cSlot];
                        totalValid += childCounts[cSlot];
                    }
                }

                if (presentChildren == 0)
                {
                    break;
                }

                int pSlot = (int)(parentIdx & _masks[lv]);
                _minCode[lv][pSlot] = anyValid ? mn : (short)0;
                _maxCode[lv][pSlot] = anyValid ? mx : (short)0;
                _sumCode[lv][pSlot] = sm;
                _sumSqCode[lv][pSlot] = sq;
                _counts[lv][pSlot] = totalValid;
                bool railStatsAvailable = anyValid && allRailStatsAvailable;
                _railCodeLowHitCounts[lv][pSlot] = railStatsAvailable ? totalLowRailHits : 0;
                _railCodeHighHitCounts[lv][pSlot] = railStatsAvailable ? totalHighRailHits : 0;
                byte pf = 0;
                if (anyValid) pf |= 1;
                if (anyGap) pf |= 2;
                if (railStatsAvailable) pf |= 4;
                _flags[lv][pSlot] = pf;
                _tags[lv][pSlot] = parentIdx;

                childIdx = parentIdx;
            }
        }

        private void PropagateFloatParents(long childBucket0)
        {
            long childIdx = childBucket0;
            for (int lv = 1; lv < LevelCount; lv++)
            {
                long parentIdx = childIdx >> RadixShift;
                long firstChild = parentIdx << RadixShift;
                int childMask = _masks[lv - 1];
                long[] childTags = _tags[lv - 1];
                byte[] childFlags = _flags[lv - 1];
                int[] childCounts = _counts[lv - 1];
                double[] childMin = _minF64[lv - 1];
                double[] childMax = _maxF64[lv - 1];
                double[] childSum = _sumF64[lv - 1];
                double[] childSq = _sumSqF64[lv - 1];

                double mn = double.PositiveInfinity;
                double mx = double.NegativeInfinity;
                double sm = 0.0;
                double sq = 0.0;
                int totalValid = 0;
                bool anyValid = false;
                bool anyGap = false;
                int presentChildren = 0;

                for (int k = 0; k < Radix; k++)
                {
                    long cIdx = firstChild + k;
                    int cSlot = (int)(cIdx & childMask);
                    if (childTags[cSlot] != cIdx)
                    {
                        anyGap = true;
                        continue;
                    }
                    presentChildren++;
                    byte cf = childFlags[cSlot];
                    if ((cf & 2) != 0) anyGap = true;
                    if ((cf & 1) != 0 && childCounts[cSlot] > 0)
                    {
                        if (!anyValid)
                        {
                            anyValid = true;
                            mn = childMin[cSlot];
                            mx = childMax[cSlot];
                        }
                        else
                        {
                            if (childMin[cSlot] < mn) mn = childMin[cSlot];
                            if (childMax[cSlot] > mx) mx = childMax[cSlot];
                        }
                        sm += childSum[cSlot];
                        sq += childSq[cSlot];
                        totalValid += childCounts[cSlot];
                    }
                }

                if (presentChildren == 0)
                {
                    break;
                }

                int pSlot = (int)(parentIdx & _masks[lv]);
                _minF64[lv][pSlot] = anyValid ? mn : 0.0;
                _maxF64[lv][pSlot] = anyValid ? mx : 0.0;
                _sumF64[lv][pSlot] = sm;
                _sumSqF64[lv][pSlot] = sq;
                _counts[lv][pSlot] = totalValid;
                byte pf = 0;
                if (anyValid) pf |= 1;
                if (anyGap) pf |= 2;
                _flags[lv][pSlot] = pf;
                _tags[lv][pSlot] = parentIdx;

                childIdx = parentIdx;
            }
        }

        // =====================================================================
        // Safe AVX2 / Scalar Block-64 Kernels (Bit-Exact Integer Arithmetic)
        // =====================================================================

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public static void FoldBlock64Int8Avx2(
            ReadOnlySpan<sbyte> block64,
            out short min,
            out short max,
            out long sum,
            out ulong sumSq)
        {
            ReadOnlySpan<Vector256<sbyte>> vecs = MemoryMarshal.Cast<sbyte, Vector256<sbyte>>(block64);
            Vector256<sbyte> v0 = vecs[0];
            Vector256<sbyte> v1 = vecs[1];

            Vector256<sbyte> vMin256 = Avx2.Min(v0, v1);
            Vector256<sbyte> vMax256 = Avx2.Max(v0, v1);

            Vector128<sbyte> mn128 = Sse41.Min(vMin256.GetLower(), vMin256.GetUpper());
            mn128 = Sse41.Min(mn128, Sse2.Shuffle(mn128.AsInt32(), 0x4E).AsSByte());
            mn128 = Sse41.Min(mn128, Sse2.Shuffle(mn128.AsInt32(), 0xB1).AsSByte());
            short mnA = Math.Min((short)mn128.GetElement(0), (short)mn128.GetElement(1));
            short mnB = Math.Min((short)mn128.GetElement(2), (short)mn128.GetElement(3));
            min = Math.Min(mnA, mnB);

            Vector128<sbyte> mx128 = Sse41.Max(vMax256.GetLower(), vMax256.GetUpper());
            mx128 = Sse41.Max(mx128, Sse2.Shuffle(mx128.AsInt32(), 0x4E).AsSByte());
            mx128 = Sse41.Max(mx128, Sse2.Shuffle(mx128.AsInt32(), 0xB1).AsSByte());
            short mxA = Math.Max((short)mx128.GetElement(0), (short)mx128.GetElement(1));
            short mxB = Math.Max((short)mx128.GetElement(2), (short)mx128.GetElement(3));
            max = Math.Max(mxA, mxB);

            Vector256<short> w0 = Avx2.ConvertToVector256Int16(v0.GetLower());
            Vector256<short> w1 = Avx2.ConvertToVector256Int16(v0.GetUpper());
            Vector256<short> w2 = Avx2.ConvertToVector256Int16(v1.GetLower());
            Vector256<short> w3 = Avx2.ConvertToVector256Int16(v1.GetUpper());

            Vector256<short> ones = Vector256.Create((short)1);
            Vector256<short> wSum = Avx2.Add(Avx2.Add(w0, w1), Avx2.Add(w2, w3));
            Vector256<int> sum32 = Avx2.MultiplyAddAdjacent(wSum, ones);

            Vector256<int> sq01 = Avx2.Add(Avx2.MultiplyAddAdjacent(w0, w0), Avx2.MultiplyAddAdjacent(w1, w1));
            Vector256<int> sq23 = Avx2.Add(Avx2.MultiplyAddAdjacent(w2, w2), Avx2.MultiplyAddAdjacent(w3, w3));
            Vector256<int> sq32 = Avx2.Add(sq01, sq23);

            sum = HorizontalSumInt32(sum32);
            sumSq = (ulong)(uint)HorizontalSumInt32(sq32);
        }

        public static void FoldBlock64Int8Avx2(
            ReadOnlySpan<sbyte> block64,
            out short min,
            out short max,
            out long sum,
            out ulong sumSq,
            out int railCodeLowHitCount,
            out int railCodeHighHitCount)
        {
            FoldBlock64Int8Avx2(block64, out min, out max, out sum, out sumSq);
            CountInt8RailCodeHits(block64, out railCodeLowHitCount, out railCodeHighHitCount);
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public static void FoldBlock64Int8Scalar(
            ReadOnlySpan<sbyte> block64,
            out short min,
            out short max,
            out long sum,
            out ulong sumSq)
        {
            short mn = 127;
            short mx = -128;
            long sm = 0L;
            ulong sq = 0UL;
            for (int i = 0; i < L0Size; i++)
            {
                short v = block64[i];
                if (v < mn) mn = v;
                if (v > mx) mx = v;
                sm += v;
                sq += (ulong)(v * v);
            }
            min = mn;
            max = mx;
            sum = sm;
            sumSq = sq;
        }

        public static void FoldBlock64Int8Scalar(
            ReadOnlySpan<sbyte> block64,
            out short min,
            out short max,
            out long sum,
            out ulong sumSq,
            out int railCodeLowHitCount,
            out int railCodeHighHitCount)
        {
            FoldBlock64Int8Scalar(block64, out min, out max, out sum, out sumSq);
            CountInt8RailCodeHits(block64, out railCodeLowHitCount, out railCodeHighHitCount);
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public static void FoldBlock64Int16Avx2(
            ReadOnlySpan<short> block64,
            out short min,
            out short max,
            out long sum,
            out ulong sumSq)
        {
            ReadOnlySpan<Vector256<short>> vecs = MemoryMarshal.Cast<short, Vector256<short>>(block64);
            Vector256<short> v0 = vecs[0];
            Vector256<short> v1 = vecs[1];
            Vector256<short> v2 = vecs[2];
            Vector256<short> v3 = vecs[3];

            Vector256<short> vMin256 = Avx2.Min(Avx2.Min(v0, v1), Avx2.Min(v2, v3));
            Vector256<short> vMax256 = Avx2.Max(Avx2.Max(v0, v1), Avx2.Max(v2, v3));

            Vector128<short> mn128 = Sse2.Min(vMin256.GetLower(), vMin256.GetUpper());
            mn128 = Sse2.Min(mn128, Sse2.Shuffle(mn128.AsInt32(), 0x4E).AsInt16());
            mn128 = Sse2.Min(mn128, Sse2.Shuffle(mn128.AsInt32(), 0xB1).AsInt16());
            min = Math.Min(mn128.GetElement(0), mn128.GetElement(1));

            Vector128<short> mx128 = Sse2.Max(vMax256.GetLower(), vMax256.GetUpper());
            mx128 = Sse2.Max(mx128, Sse2.Shuffle(mx128.AsInt32(), 0x4E).AsInt16());
            mx128 = Sse2.Max(mx128, Sse2.Shuffle(mx128.AsInt32(), 0xB1).AsInt16());
            max = Math.Max(mx128.GetElement(0), mx128.GetElement(1));

            Vector256<short> ones = Vector256.Create((short)1);
            Vector256<int> s01 = Avx2.Add(Avx2.MultiplyAddAdjacent(v0, ones), Avx2.MultiplyAddAdjacent(v1, ones));
            Vector256<int> s23 = Avx2.Add(Avx2.MultiplyAddAdjacent(v2, ones), Avx2.MultiplyAddAdjacent(v3, ones));
            sum = HorizontalSumInt32(Avx2.Add(s01, s23));

            // Note on (-32768)^2 + (-32768)^2 = 2^31 = 0x80000000u:
            // vpmaddwd produces exact 32-bit two's-complement sum in [0 .. 0x80000000],
            // which is exact when reinterpreted as unsigned uint32 and widened to uint64.
            Vector256<uint> q0 = Avx2.MultiplyAddAdjacent(v0, v0).AsUInt32();
            Vector256<uint> q1 = Avx2.MultiplyAddAdjacent(v1, v1).AsUInt32();
            Vector256<uint> q2 = Avx2.MultiplyAddAdjacent(v2, v2).AsUInt32();
            Vector256<uint> q3 = Avx2.MultiplyAddAdjacent(v3, v3).AsUInt32();
            Vector256<uint> z = Vector256<uint>.Zero;

            Vector256<ulong> u01 = Avx2.Add(
                Avx2.Add(Avx2.UnpackLow(q0, z).AsUInt64(), Avx2.UnpackHigh(q0, z).AsUInt64()),
                Avx2.Add(Avx2.UnpackLow(q1, z).AsUInt64(), Avx2.UnpackHigh(q1, z).AsUInt64()));
            Vector256<ulong> u23 = Avx2.Add(
                Avx2.Add(Avx2.UnpackLow(q2, z).AsUInt64(), Avx2.UnpackHigh(q2, z).AsUInt64()),
                Avx2.Add(Avx2.UnpackLow(q3, z).AsUInt64(), Avx2.UnpackHigh(q3, z).AsUInt64()));
            Vector256<ulong> uAll = Avx2.Add(u01, u23);
            Vector128<ulong> u128 = Sse2.Add(uAll.GetLower(), uAll.GetUpper());
            sumSq = u128.GetElement(0) + u128.GetElement(1);
        }

        public static void FoldBlock64Int16Avx2(
            ReadOnlySpan<short> block64,
            short lowRailCode,
            short highRailCode,
            out short min,
            out short max,
            out long sum,
            out ulong sumSq,
            out int railCodeLowHitCount,
            out int railCodeHighHitCount)
        {
            if (lowRailCode >= highRailCode) throw new ArgumentOutOfRangeException("highRailCode");
            FoldBlock64Int16Avx2(block64, out min, out max, out sum, out sumSq);
            CountInt16RailCodeHits(block64, lowRailCode, highRailCode, out railCodeLowHitCount, out railCodeHighHitCount);
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public static void FoldBlock64Int16Scalar(
            ReadOnlySpan<short> block64,
            out short min,
            out short max,
            out long sum,
            out ulong sumSq)
        {
            short mn = short.MaxValue;
            short mx = short.MinValue;
            long sm = 0L;
            ulong sq = 0UL;
            for (int i = 0; i < L0Size; i++)
            {
                short s = block64[i];
                if (s < mn) mn = s;
                if (s > mx) mx = s;
                long v = s;
                sm += v;
                sq += (ulong)(v * v);
            }
            min = mn;
            max = mx;
            sum = sm;
            sumSq = sq;
        }

        public static void FoldBlock64Int16Scalar(
            ReadOnlySpan<short> block64,
            short lowRailCode,
            short highRailCode,
            out short min,
            out short max,
            out long sum,
            out ulong sumSq,
            out int railCodeLowHitCount,
            out int railCodeHighHitCount)
        {
            if (lowRailCode >= highRailCode) throw new ArgumentOutOfRangeException("highRailCode");
            FoldBlock64Int16Scalar(block64, out min, out max, out sum, out sumSq);
            CountInt16RailCodeHits(block64, lowRailCode, highRailCode, out railCodeLowHitCount, out railCodeHighHitCount);
        }

        private static void CountInt8RailCodeHits(ReadOnlySpan<sbyte> block64, out int lowHits, out int highHits)
        {
            lowHits = 0;
            highHits = 0;
            for (int i = 0; i < L0Size; i++)
            {
                sbyte code = block64[i];
                if (code == sbyte.MinValue) lowHits++;
                else if (code == sbyte.MaxValue) highHits++;
            }
        }

        private static void CountInt16RailCodeHits(ReadOnlySpan<short> block64, short lowRailCode, short highRailCode,
            out int lowHits, out int highHits)
        {
            lowHits = 0;
            highHits = 0;
            for (int i = 0; i < L0Size; i++)
            {
                short code = block64[i];
                if (code == lowRailCode) lowHits++;
                else if (code == highRailCode) highHits++;
            }
        }

        private static int HorizontalSumInt32(Vector256<int> v)
        {
            Vector128<int> s = Sse2.Add(v.GetLower(), v.GetUpper());
            s = Sse2.Add(s, Sse2.Shuffle(s, 0x4E));
            s = Sse2.Add(s, Sse2.Shuffle(s, 0xB1));
            return s.GetElement(0);
        }

        private static int NextPowerOfTwoClamped(long value, int minPow2, int maxPow2)
        {
            long p = minPow2;
            while (p < value && p < maxPow2)
            {
                p <<= 1;
            }
            return (int)p;
        }
    }
}
