// =====================================================================
// ENF OcsFFT — Core / Streams / LiveEnvelopeIndex.cs
// ---------------------------------------------------------------------------
// R283 (the render-cost law): the rolling scope previously re-folded the
// whole window from raw samples on every rewrite — O(fs x 10 x time/div)
// work per line (5,000,000 sample-iterations at 1 MS/s x 500 ms/div).
// This class is the LIVE ENVELOPE INDEX (LEI): per-block min/max maintained
// incrementally at ingest and queried per frame by the native renderer in
// O(window/BlockSize + buckets).
//
// THE LAWS (each one is pinned by LiveEnvelopeIndexTests):
//  1. DISPLAY ACCELERATOR ONLY. The index reads samples to compute order
//     statistics (min/max); it never writes, scales, rounds or replaces a
//     sample. Cursors, measurements, the trigger, the recorder and the FFT
//     taps never read it.
//  2. BIT-EXACT WITH THE LEGACY FOLD. Min/max are order statistics (no
//     arithmetic on values), and the legacy bucket index is monotone
//     non-decreasing in the sample index. A block whose first and last
//     sample fall in ONE bucket is therefore exactly equivalent to folding
//     its samples one by one. Blocks that straddle a bucket edge, blocks
//     that contain a window-edge sample, and blocks that carry a
//     non-finite sample are NOT approximated: the caller folds their RAW
//     samples with the legacy per-sample loop (FoldRawRange), and a
//     non-finite sample anywhere in the window refuses the whole frame
//     (the caller runs the legacy fold — NaN poisoning is order-dependent
//     in the legacy loop, so only the legacy loop may reproduce it).
//  3. INDEX-KEYED, NEVER X-KEYED. Blocks are keyed by the global sample
//     index. X is derived from the epoch table at query time, so a live
//     deskew (SetLineSkew rebases every epoch's X0), a ring grow (head
//     moves) or a rate change (a new epoch) can never desynchronise it.
//  4. BLOCKS NEVER SPAN AN EPOCH. The caller seals the open block when an
//     epoch opens (a wire hole or a rate change).
//  5. NO PARTIAL TRUTH. Any doubt (a gap in coverage, a missing block, a
//     flagged block) returns false and the caller runs the legacy fold.
//
// THREADING: none inside. The owner holds the line's leaf gate for every
// call (the writer: Append/Seal/EvictBefore/Reset; the reader: FoldEpoch).
// FoldEpoch is O(blocks in the window) of cheap compares — ~0.1-0.3 ms at
// a 5 M-sample window — and runs UNDER the gate; the raw ranges it returns
// are copied under the same gate and folded OUTSIDE it.
//
// C# 7.3 / net472: no Span, no stackalloc, no ranges. Requires deterministic
// IEEE double evaluation (x64 / SSE2) for the bucket expression to match the
// legacy fold bit for bit — the same requirement the legacy fold already has.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Streams
{
    /// <summary>The raw sample ranges a LiveEnvelopeIndex query could not
    /// answer from block summaries (window-edge blocks, bucket-straddling
    /// blocks). Ascending, merged when adjacent. The caller copies each
    /// range from its ring (under the gate) and folds it with
    /// <see cref="LiveEnvelopeIndex.FoldRawRange"/>.</summary>
    public sealed class LeiRawRanges
    {
        public long[] Start = new long[64];
        public int[] Count = new int[64];
        /// <summary>The caller's tag for each range (the epoch index the
        /// range belongs to): set CurrentTag before each FoldEpoch call.
        /// A raw range must be folded with ITS epoch's Start/X0/Dx.</summary>
        public int[] Tag = new int[64];
        public int CurrentTag;
        public int N;
        public long TotalSamples;

        public void Clear()
        {
            N = 0;
            TotalSamples = 0;
        }

        public void Add(long start, int count)
        {
            if (count <= 0) return;
            TotalSamples += count;
            if (N > 0 && Tag[N - 1] == CurrentTag && Start[N - 1] + Count[N - 1] == start)
            {
                Count[N - 1] += count;
                return;
            }
            if (N == Start.Length)
            {
                Array.Resize(ref Start, N * 2);
                Array.Resize(ref Count, N * 2);
                Array.Resize(ref Tag, N * 2);
            }
            Start[N] = start;
            Count[N] = count;
            Tag[N] = CurrentTag;
            N++;
        }
    }

    public sealed class LiveEnvelopeIndex
    {
        /// <summary>Samples per block. A constant: the bit-exactness proof
        /// does not depend on it; the cost model does (smaller = more
        /// blocks per window, fewer raw samples per straddler).</summary>
        public const int BlockSize = 64;

        private const byte FlagNonFinite = 1;

        // The block table: a power-of-two circular buffer, structure of
        // arrays (sequential scans touch only the arrays they need).
        private long[] _start;
        private byte[] _cnt;
        private double[] _min;
        private double[] _max;
        private byte[] _flags;
        private int _mask;
        private int _head;
        private int _n;

        private long _next;            // the next global index the writer must supply
        private bool _hasNext;
        private bool _open;            // the LAST block still accepts samples
        private long _generation;
        private long _sumCount;        // sum of held block counts (conservation)
        private long _appended;
        private long _evicted;
        private int _tableGrows;

        // The fold context (set per FoldEpoch call; avoids closures/allocs).
        private long _fes;
        private double _fx0, _fdx, _fleft, _fspan;
        private int _fbuckets;

        public LiveEnvelopeIndex()
        {
            Allocate(256);
        }

        /// <summary>Bumped by every Reset: a holder that cached a
        /// generation knows the index was rebuilt under it.</summary>
        public long Generation { get { return _generation; } }
        /// <summary>The next global index Append expects.</summary>
        public long NextIndex { get { return _next; } }
        public int BlockCount { get { return _n; } }
        /// <summary>Sum of the held block counts.</summary>
        public long HeldSamples { get { return _sumCount; } }
        public long AppendedTotal { get { return _appended; } }
        public long EvictedTotal { get { return _evicted; } }
        public int TableGrowCount { get { return _tableGrows; } }
        public int TableCapacity { get { return _mask + 1; } }

        /// <summary>Start index of the oldest held block (-1 when empty).</summary>
        public long FirstHeldIndex
        {
            get { return _n == 0 ? -1L : _start[_head]; }
        }

        private void Allocate(int capacityPow2)
        {
            _start = new long[capacityPow2];
            _cnt = new byte[capacityPow2];
            _min = new double[capacityPow2];
            _max = new double[capacityPow2];
            _flags = new byte[capacityPow2];
            _mask = capacityPow2 - 1;
            _head = 0;
            _n = 0;
        }

        /// <summary>Drop everything (a ring restart, a static switch, a
        /// stream restart). The generation advances.</summary>
        public void Reset()
        {
            _head = 0;
            _n = 0;
            _open = false;
            _hasNext = false;
            _next = 0;
            _sumCount = 0;
            _appended = 0;
            _evicted = 0;
            _generation++;
        }

        /// <summary>Size the table for a ring of the given capacity (call
        /// when the ring is allocated or grown). Cheap when already
        /// large enough. Append also grows on demand.</summary>
        public void Reserve(long ringCapacitySamples)
        {
            long need = ringCapacitySamples / BlockSize + 64;
            int cap = _mask + 1;
            if (need <= cap) return;
            int newCap = cap;
            while (newCap < need && newCap < (1 << 30)) newCap <<= 1;
            Grow(newCap);
        }

        private void Grow(int newCap)
        {
            long[] s = new long[newCap];
            byte[] c = new byte[newCap];
            double[] mn = new double[newCap];
            double[] mx = new double[newCap];
            byte[] f = new byte[newCap];
            for (int i = 0; i < _n; i++)
            {
                int ix = (_head + i) & _mask;
                s[i] = _start[ix];
                c[i] = _cnt[ix];
                mn[i] = _min[ix];
                mx[i] = _max[ix];
                f[i] = _flags[ix];
            }
            _start = s;
            _cnt = c;
            _min = mn;
            _max = mx;
            _flags = f;
            _mask = newCap - 1;
            _head = 0;
            _tableGrows++;
        }

        /// <summary>Seal the open block: the next appended sample starts a
        /// NEW block. Call when an epoch opens (a hole or a rate change),
        /// so no block ever spans two epochs.</summary>
        public void Seal()
        {
            _open = false;
        }

        /// <summary>Ingest ys[offset .. offset+count) whose first sample has
        /// global index firstIndex. firstIndex normally equals NextIndex;
        /// a larger value (an over-capacity chunk whose head never reached
        /// the ring) seals the open block and continues at firstIndex.
        /// A smaller value is a caller bug and throws (the chart's
        /// backward-chunk guard drops such chunks BEFORE the ring write,
        /// so the index never sees them).</summary>
        public void Append(double[] ys, int offset, int count, long firstIndex)
        {
            if (count <= 0) return;
            if (ys == null) throw new ArgumentNullException("ys");
            if (offset < 0 || offset + count > ys.Length)
            {
                throw new ArgumentOutOfRangeException("count");
            }
            if (!_hasNext)
            {
                _next = firstIndex;
                _hasNext = true;
                _open = false;
            }
            else if (firstIndex != _next)
            {
                if (firstIndex < _next)
                {
                    throw new ArgumentException("LEI: a backward chunk (index " + firstIndex
                        + " < next " + _next + ") must never reach the index");
                }
                _open = false;            // a gap: nothing spans it
                _next = firstIndex;
            }

            int i = offset;
            int end = offset + count;
            while (i < end)
            {
                int ix;
                int have;
                if (_open && _n > 0)
                {
                    ix = (_head + _n - 1) & _mask;
                    have = _cnt[ix];
                }
                else
                {
                    if (_n == _mask + 1) Grow((_mask + 1) << 1);
                    ix = (_head + _n) & _mask;
                    _n++;
                    _start[ix] = _next;
                    _cnt[ix] = 0;
                    _min[ix] = double.PositiveInfinity;
                    _max[ix] = double.NegativeInfinity;
                    _flags[ix] = 0;
                    have = 0;
                    _open = true;
                }
                int take = BlockSize - have;
                if (take > end - i) take = end - i;
                double mn = _min[ix];
                double mx = _max[ix];
                bool nf = false;
                int stop = i + take;
                for (int j = i; j < stop; j++)
                {
                    double v = ys[j];
                    if (v < mn) mn = v;
                    if (v > mx) mx = v;
                    if (v - v != 0.0) nf = true;     // NaN or +/-Inf (v - v is 0 only for finite v)
                }
                _min[ix] = mn;
                _max[ix] = mx;
                if (nf) _flags[ix] |= FlagNonFinite;
                have += take;
                _cnt[ix] = (byte)have;
                if (have >= BlockSize) _open = false;
                _next += take;
                _sumCount += take;
                _appended += take;
                i = stop;
            }
        }

        /// <summary>Drop every block that lies entirely before
        /// firstKeptIndex (the ring's new oldest sample). A block that
        /// straddles it is kept: its stale min/max is never used because
        /// any query whose window starts at or after firstKeptIndex treats
        /// that block as a window-edge block and reads raw samples.</summary>
        public void EvictBefore(long firstKeptIndex)
        {
            while (_n > 0)
            {
                int ix = _head;
                long endExclusive = _start[ix] + _cnt[ix];
                if (endExclusive > firstKeptIndex) break;
                _sumCount -= _cnt[ix];
                _evicted += _cnt[ix];
                _head = (_head + 1) & _mask;
                _n--;
            }
            if (_n == 0) _open = false;
        }

        // ------------------------------------------------------------------
        // The query
        // ------------------------------------------------------------------

        private int BucketOf(long g)
        {
            // THE legacy expression, character for character (RenderStreamWindow):
            //   xv = ep.X0 + (g - ep.Start) * ep.Dx;
            //   b  = (int)((xv - left) / bucketSpan + 1e-9);  clamp [0, buckets-1]
            double xv = _fx0 + (g - _fes) * _fdx;
            int b = (int)((xv - _fleft) / _fspan + 1e-9);
            if (b < 0) b = 0;
            if (b >= _fbuckets) b = _fbuckets - 1;
            return b;
        }

        /// <summary>The last index g in [lo, hi] whose legacy bucket is
        /// &lt;= b (the bucket is monotone non-decreasing in g, so a guess
        /// from the continuous inverse plus exact local correction against
        /// BucketOf is exact by construction).</summary>
        private long LastIndexOfBucket(int b, long lo, long hi)
        {
            if (b >= _fbuckets - 1) return hi;
            double t = (_fleft + (b + 1 - 1e-9) * _fspan - _fx0) / _fdx;
            long g;
            if (t > 4.0e15) g = hi;
            else if (t < -4.0e15) g = lo - 1;
            else g = _fes + (long)Math.Ceiling(t) - 1;
            return LastIndexOfBucketWithGuess(b, lo, hi, g);
        }

        /// <summary>The exact correction loops, split out so the tests can
        /// feed a deliberately WRONG guess and prove the result does not
        /// depend on it (the guess is a speed hint, never a truth).</summary>
        internal long LastIndexOfBucketWithGuess(int b, long lo, long hi, long g)
        {
            if (g > hi) g = hi;
            if (g < lo - 1) g = lo - 1;
            while (g + 1 <= hi && BucketOf(g + 1) <= b) g++;
            while (g >= lo && BucketOf(g) > b) g--;
            return g;
        }

        internal int BucketOfForTest(long g) { return BucketOf(g); }

        internal void SetFoldContextForTest(long epochStart, double x0, double dx, double left, double bucketSpan, int buckets)
        {
            _fes = epochStart;
            _fx0 = x0;
            _fdx = dx;
            _fleft = left;
            _fspan = bucketSpan;
            _fbuckets = buckets;
        }

        /// <summary>Fold ONE epoch's index range [iLo, iHi] (the same range
        /// the legacy fold derives under the gate) into the bucket arrays
        /// from block summaries. Interior blocks lying wholly in one bucket
        /// merge their min/max; every other sample the query could not
        /// summarise is returned in <paramref name="raw"/> for
        /// <see cref="FoldRawRange"/>. Returns false when the index cannot
        /// answer EXACTLY (coverage gap, flagged block, bad parameters):
        /// the caller must discard this frame's partial buckets and run the
        /// legacy fold. Caller holds the line gate.</summary>
        public bool FoldEpoch(long iLo, long iHi, long epochStart, double x0, double dx,
            double left, double bucketSpan, int buckets,
            double[] bMin, double[] bMax, bool[] bHas, LeiRawRanges raw,
            ref bool any, out int interiorBlocks)
        {
            interiorBlocks = 0;
            if (iHi < iLo) return true;                       // nothing to fold (legacy skips such an epoch too)
            if (_n == 0) return false;
            if (!(dx > 0.0) || !(bucketSpan > 0.0) || buckets < 1) return false;
            if (double.IsNaN(left) || double.IsInfinity(left)) return false;

            _fes = epochStart;
            _fx0 = x0;
            _fdx = dx;
            _fleft = left;
            _fspan = bucketSpan;
            _fbuckets = buckets;

            // the last block whose start <= iLo (starts are strictly increasing)
            int lo = 0, hi = _n - 1, p = -1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                if (_start[(_head + mid) & _mask] <= iLo) { p = mid; lo = mid + 1; }
                else hi = mid - 1;
            }
            if (p < 0) return false;                          // the table starts after iLo: not covered

            long expect = _start[(_head + p) & _mask];
            long curEnd = long.MinValue;
            int curB = -1;
            int interior = 0;
            for (int k = p; k < _n; k++)
            {
                int ix = (_head + k) & _mask;
                long s = _start[ix];
                if (s != expect) return false;                // a gap inside the window
                int c = _cnt[ix];
                long e = s + c - 1;
                expect = e + 1;
                if (s > iHi) break;
                if (e < iLo) return false;                    // cannot happen while contiguous; refuse, never guess
                if (_flags[ix] != 0) return false;            // non-finite: only the legacy loop may reproduce its semantics
                if (s <= iLo || e >= iHi)
                {
                    // a window-edge block: its samples are folded raw, clipped to the window
                    long a = s > iLo ? s : iLo;
                    long z = e < iHi ? e : iHi;
                    raw.Add(a, (int)(z - a + 1));
                    continue;
                }
                if (s > curEnd)
                {
                    curB = BucketOf(s);
                    curEnd = LastIndexOfBucket(curB, s, iHi);
                }
                if (e <= curEnd)
                {
                    double mn = _min[ix];
                    double mx = _max[ix];
                    if (!bHas[curB]) { bHas[curB] = true; bMin[curB] = mn; bMax[curB] = mx; }
                    else
                    {
                        if (mn < bMin[curB]) bMin[curB] = mn;
                        if (mx > bMax[curB]) bMax[curB] = mx;
                    }
                    any = true;
                    interior++;
                }
                else
                {
                    raw.Add(s, c);                            // straddles a bucket edge: exact raw fold
                }
            }
            if (expect <= iHi) return false;                  // the table ended before the window did
            interiorBlocks = interior;
            return true;
        }

        /// <summary>The legacy per-sample fold of one contiguous run, the
        /// code of RenderStreamWindow's raw branch verbatim (the window
        /// filter, the epsilon law, the clamp, the NaN-first semantics).
        /// samples[sampleOffset + i] is the sample of global index
        /// startIndex + i. Used by the LEI path for raw ranges and by the
        /// tests as the single definition of the legacy loop.</summary>
        public static void FoldRawRange(double[] samples, int sampleOffset, long startIndex, int count,
            long epochStart, double x0, double dx, double left, double right, double bucketSpan, int buckets,
            double[] bMin, double[] bMax, bool[] bHas, ref bool any)
        {
            for (int i = 0; i < count; i++)
            {
                long g = startIndex + i;
                double xv = x0 + (g - epochStart) * dx;
                if (xv < left || xv > right) continue;
                double v = samples[sampleOffset + i];
                int b = (int)((xv - left) / bucketSpan + 1e-9);
                if (b < 0) b = 0;
                if (b >= buckets) b = buckets - 1;
                if (!bHas[b]) { bHas[b] = true; bMin[b] = v; bMax[b] = v; }
                else
                {
                    if (v < bMin[b]) bMin[b] = v;
                    if (v > bMax[b]) bMax[b] = v;
                }
                any = true;
            }
        }

        /// <summary>Structural self-check (debug / census): contiguity
        /// inside runs, counts, ordering, conservation. Returns null when
        /// healthy, otherwise the first violation.</summary>
        public string CheckInvariants()
        {
            long sum = 0;
            long prevEnd = long.MinValue;
            for (int k = 0; k < _n; k++)
            {
                int ix = (_head + k) & _mask;
                int c = _cnt[ix];
                if (c < 1 || c > BlockSize) return "block " + k + " count " + c;
                long s = _start[ix];
                if (prevEnd != long.MinValue && s <= prevEnd) return "block " + k + " overlaps its predecessor";
                if (_flags[ix] == 0 && !(_min[ix] <= _max[ix])) return "block " + k + " min > max";
                if (c < BlockSize && k < _n - 1 && _start[(_head + k + 1) & _mask] == s + c)
                {
                    // a short block followed by a contiguous one is legal ONLY after Seal();
                    // nothing to assert here (the epoch table owns that fact)
                }
                prevEnd = s + c - 1;
                sum += c;
            }
            if (sum != _sumCount) return "held sum " + sum + " != tracked " + _sumCount;
            if (_appended - _evicted != _sumCount) return "appended - evicted " + (_appended - _evicted) + " != held " + _sumCount;
            return null;
        }
    }
}
