// ENF OcsFFT — R681 (B17): the compressed logic EDGE store.
// ---------------------------------------------------------------------------
// WHAT THIS IS NOT: a replacement for acquisition. LiveIngestBuffer keeps
// owning the raw uint[] sample words, and nothing here deletes, trims or
// rewrites them. B17 asked for a compressed store, pooling and edge
// statistics *without removing acquisition*, so this is a SECOND, derived
// view that is built by reading the raw words and never by consuming them.
//
// WHY A SECOND STORE AT ALL. The raw form costs 4 bytes per SAMPLE whether
// or not anything happened. Logic traffic is overwhelmingly quiet — the
// firmware's own note (enf.h, R604) measures roughly one edge every ten
// samples on a busy three-lane SPI bus — so a store that costs bytes per
// EDGE instead of bytes per SAMPLE is the difference between holding a
// second of a 10 MS/s capture and holding a minute of it.
//
// THE ENCODING, and why it is this one:
//
//   per edge:  varint(sampleDelta)  varint(changedLaneMask)
//
// Both numbers are small almost always and the varint pays for itself:
// a delta under 128 is one byte, and a single-lane change is one byte.
// The mask, not the level, is stored because XOR composes — replaying the
// masks from a known word reconstructs every intermediate word exactly, so
// this is LOSSLESS and the oracle in the mirror proves it sample for
// sample rather than statistically.
//
// POOLING. Pages are fixed-size byte[] taken from a free list and returned
// on Reset. A capture that is cleared and re-run a hundred times allocates
// its pages once; the counters below report exactly how often that promise
// was kept, because a pool whose hit rate nobody measures is just an
// allocation with extra steps.
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>R681 (B17) — one decoded edge, as the store yields it.</summary>
    public struct LogicEdge
    {
        /// <summary>Absolute sample index of the transition, counted from
        /// the first word ever appended to this store.</summary>
        public long Sample;
        /// <summary>Lanes that changed AT this sample (XOR of the previous
        /// word and this one). Never zero: a word equal to its predecessor
        /// is not an edge and is not stored.</summary>
        public uint ChangedMask;
        /// <summary>The full lane word AFTER the transition.</summary>
        public uint Word;
    }

    /// <summary>R681 (B17) — a lossless, varint-compressed edge store with
    /// a page pool and running statistics, derived from the raw acquisition
    /// words and owning none of them.</summary>
    public sealed class LogicEdgeStore
    {
        /// <summary>Bytes in one page. Big enough that the per-page
        /// bookkeeping disappears, small enough that a mostly-empty store
        /// does not reserve a megabyte.</summary>
        public const int PageBytes = 64 * 1024;

        /// <summary>The widest a single edge can encode to: a 64-bit
        /// varint delta (10 bytes) plus a 32-bit varint mask (5 bytes).
        /// A page with less than this left is retired rather than split,
        /// so no edge ever straddles two pages and a reader never has to
        /// stitch.</summary>
        public const int MaxEdgeBytes = 15;

        private readonly List<byte[]> _pages = new List<byte[]>();
        private readonly List<int> _pageLengths = new List<int>();
        private readonly Stack<byte[]> _free = new Stack<byte[]>();

        private byte[] _page;
        private int _at;

        private long _samples;        // total samples appended
        private long _edges;          // total edges stored
        private uint _lastWord;
        private bool _started;
        private long _lastEdgeSample;
        // A DMA seam is a new observed base state, NOT a transition. Keep
        // these sparse checkpoints so reconstruction stays lossless without
        // counting a fabricated edge or a run across unobserved time.
        private readonly List<long> _seamSamples = new List<long>();
        private readonly List<uint> _seamWords = new List<uint>();
        private bool _firstEdgeInSegment;

        private readonly long[] _laneEdges = new long[32];
        private long _minRun = long.MaxValue;
        private long _maxRun;

        private long _pagesTaken;
        private long _pagesAllocated;
        private long _pagesRecycled;

        // ---- statistics ----------------------------------------------------

        /// <summary>Samples appended since the last <see cref="Reset"/>.</summary>
        public long Samples { get { return _samples; } }

        /// <summary>Edges stored. The first word of a capture is a state,
        /// not a transition, and is deliberately NOT counted.</summary>
        public long EdgeCount { get { return _edges; } }

        /// <summary>Compressed bytes actually written.</summary>
        public long BytesStored
        {
            get
            {
                long total = 0;
                for (int i = 0; i < _pageLengths.Count; i++) total += _pageLengths[i];
                return total + _at;
            }
        }

        /// <summary>What the same span costs as raw words. The honest
        /// comparison for <see cref="BytesStored"/>, and the reason this
        /// store exists.</summary>
        public long RawEquivalentBytes { get { return _samples * 4L; } }

        /// <summary>RawEquivalentBytes / BytesStored. 1.0 when the signal
        /// changes every sample; unbounded when it is idle. NaN before
        /// anything is stored, because a ratio of nothing is not 1.</summary>
        public double CompressionRatio
        {
            get
            {
                long stored = BytesStored;
                if (stored <= 0) return double.NaN;
                return RawEquivalentBytes / (double)stored;
            }
        }

        /// <summary>Edges seen on one lane (0..31).</summary>
        public long LaneEdges(int lane)
        {
            if (lane < 0 || lane > 31)
            {
                throw new ArgumentOutOfRangeException("lane",
                    "Lane must be 0..31, got " + lane + ".");
            }
            return _laneEdges[lane];
        }

        /// <summary>Shortest gap between two consecutive edges, in
        /// samples; 0 when fewer than two edges have been stored. This is
        /// the number that decides whether a capture is decodable at all,
        /// so it is measured rather than estimated.</summary>
        public long MinRunSamples { get { return _minRun == long.MaxValue ? 0 : _minRun; } }

        /// <summary>Longest gap between two consecutive edges.</summary>
        public long MaxRunSamples { get { return _maxRun; } }

        /// <summary>Lanes that moved at least once.</summary>
        public uint ActiveLaneMask
        {
            get
            {
                uint mask = 0;
                for (int i = 0; i < 32; i++)
                {
                    if (_laneEdges[i] != 0) mask |= 1u << i;
                }
                return mask;
            }
        }

        // ---- pool ----------------------------------------------------------

        /// <summary>Pages handed out since construction.</summary>
        public long PagesTaken { get { return _pagesTaken; } }
        /// <summary>Pages that had to be allocated because the free list
        /// was empty.</summary>
        public long PagesAllocated { get { return _pagesAllocated; } }
        /// <summary>Pages returned to the free list by <see cref="Reset"/>.</summary>
        public long PagesRecycled { get { return _pagesRecycled; } }
        /// <summary>Pages sitting in the free list right now.</summary>
        public int PagesPooled { get { return _free.Count; } }

        /// <summary>Fraction of page requests served without allocating.
        /// NaN before the first request — a pool that has never been asked
        /// for anything has not got a 100% hit rate.</summary>
        public double PoolHitRate
        {
            get
            {
                if (_pagesTaken <= 0) return double.NaN;
                return (_pagesTaken - _pagesAllocated) / (double)_pagesTaken;
            }
        }

        private byte[] TakePage()
        {
            _pagesTaken++;
            if (_free.Count > 0) return _free.Pop();
            _pagesAllocated++;
            return new byte[PageBytes];
        }

        // ---- writing -------------------------------------------------------

        /// <summary>Append one capture without inventing edges across its
        /// sorted segment starts. A seam changes the observed base word but
        /// does not count as an edge; ReadEdges and Reconstruct retain it.</summary>
        public long AppendSegmented(uint[] words, int[] segmentStarts)
        {
            if (words == null) throw new ArgumentNullException("words");
            if (segmentStarts == null || segmentStarts.Length == 0)
                return Append(words, 0, words.Length);
            int previous = 0;
            foreach (int seam in segmentStarts)
            {
                if (seam <= previous || seam >= words.Length)
                    throw new ArgumentException("Segment starts must be unique, increasing and inside the capture");
                previous = seam;
            }
            long added = 0;
            int from = 0;
            foreach (int seam in segmentStarts)
            {
                added += Append(words, from, seam - from);
                _seamSamples.Add(_samples);
                _seamWords.Add(words[seam]);
                _lastWord = words[seam];
                _firstEdgeInSegment = true;
                from = seam;
            }
            return added + Append(words, from, words.Length - from);
        }

        /// <summary>Append raw acquisition words. The caller keeps the
        /// array — this reads it and copies nothing but the transitions.
        /// Returns the number of edges this call added.</summary>
        public long Append(uint[] words, int offset, int count)
        {
            if (words == null) throw new ArgumentNullException("words");
            if (offset < 0 || count < 0 || offset + count > words.Length)
            {
                throw new ArgumentOutOfRangeException("count",
                    "The span must sit inside the array.");
            }
            long added = 0;
            for (int i = 0; i < count; i++)
            {
                uint w = words[offset + i];
                long sample = _samples + i;
                if (!_started)
                {
                    // The opening word is the state everything else is a
                    // delta from. Storing it as an "edge from zero" would
                    // invent a transition on every lane that happens to
                    // start high.
                    // A stream that never changes still has a state, and
                    // Reconstruct has to be able to return it.
                    _started = true;
                    FirstWord = w;
                    _lastWord = w;
                    _lastEdgeSample = sample;
                    continue;
                }
                uint changed = w ^ _lastWord;
                if (changed == 0) continue;
                WriteEdge(sample - _lastEdgeSample, changed);
                long run = sample - _lastEdgeSample;
                // The gap BEFORE the first edge is truncated by the start
                // of the capture, so it is a lower bound on a run, not a
                // run. Counting it would understate MinRunSamples, which is
                // the one statistic a decodability check leans on.
                if (_edges > 0 && !_firstEdgeInSegment)
                {
                    if (run < _minRun) _minRun = run;
                    if (run > _maxRun) _maxRun = run;
                }
                _firstEdgeInSegment = false;
                // R688 (LA audit M8): walk the lanes that CHANGED, not all
                // 32. This loop ran 32 times per edge no matter how many
                // lanes moved, and on a real bus almost every edge moves
                // one lane: at the audit's 5 M / 90 % case that is 4 501 477
                // edges x 32 = 144 million iterations to do about 4.5
                // million increments. Append was the single largest term in
                // the publish path (180.9 ms of 407.4 ms) and the audit
                // attributed most of it to exactly this loop.
                //
                // `m & (0u - m)` isolates the lowest set bit; clearing it
                // with `m &= m - 1` walks the set bits in order and stops
                // when there are none left. Identical counts, popcount
                // iterations instead of 32.
                uint remaining = changed;
                while (remaining != 0u)
                {
                    uint lowest = remaining & (0u - remaining);
                    _laneEdges[LaneOfLowestBit(lowest)]++;
                    remaining &= remaining - 1u;
                }
                _edges++;
                added++;
                _lastWord = w;
                _lastEdgeSample = sample;
            }
            _samples += count;
            return added;
        }

        /// <summary>The first word ever appended — the base state every
        /// stored mask is relative to.</summary>
        public uint FirstWord { get; private set; }

        /// <summary>R688: the index of the single set bit in
        /// <paramref name="isolated"/>, which must be a power of two.
        ///
        /// <para>A de Bruijn sequence, not BitOperations.TrailingZeroCount:
        /// that lives in System.Numerics and does not exist on net472, and
        /// this assembly targets net472 as well as net10.0. The multiply
        /// maps each of the 32 powers of two onto a distinct top-5-bit
        /// pattern, so one multiply, one shift and one table read replace a
        /// loop. No branch, and the same answer on both frameworks.</para>
        /// </summary>
        private static int LaneOfLowestBit(uint isolated)
        {
            return DeBruijnLane[(isolated * 0x077CB531u) >> 27];
        }

        private static readonly int[] DeBruijnLane =
        {
             0,  1, 28,  2, 29, 14, 24,  3, 30, 22, 20, 15, 25, 17,  4,  8,
            31, 27, 13, 23, 21, 19, 16,  7, 26, 12, 18,  6, 11,  5, 10,  9
        };

        private void WriteEdge(long sampleDelta, uint changedMask)
        {
            if (_page == null)
            {
                _page = TakePage();
                _at = 0;
            }
            else if (_at + MaxEdgeBytes > PageBytes)
            {
                // Retire the page whole. An edge never straddles, so a
                // reader walks each page start to finish with no state.
                _pages.Add(_page);
                _pageLengths.Add(_at);
                _page = TakePage();
                _at = 0;
            }
            _at = WriteVarint(_page, _at, (ulong)sampleDelta);
            _at = WriteVarint(_page, _at, changedMask);
        }

        private static int WriteVarint(byte[] buffer, int at, ulong value)
        {
            while (value >= 0x80)
            {
                buffer[at++] = (byte)(value | 0x80);
                value >>= 7;
            }
            buffer[at++] = (byte)value;
            return at;
        }

        private static int ReadVarint(byte[] buffer, int at, out ulong value)
        {
            value = 0;
            int shift = 0;
            while (true)
            {
                byte b = buffer[at++];
                value |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0) return at;
                shift += 7;
            }
        }

        // ---- reading -------------------------------------------------------

        /// <summary>Walk measured edges in sample order, AND the seam base
        /// words, so a consumer that paints level runs can restart its word
        /// at every segment boundary. Seam entries carry ChangedMask == 0 and
        /// Word == the base word of the following segment; they are NOT
        /// counted as edges anywhere. ReadEdges() remains the edge-only view.</summary>
        public IEnumerable<LogicEdge> ReadEdgesIncludingSeams()
        {
            return ReadTransitions();
        }

        /// <summary>Walk measured edges in sample order. DMA seam base
        /// states are NOT edges and are not yielded; use Reconstruct when
        /// exact words across discontinuities are required.</summary>
        public IEnumerable<LogicEdge> ReadEdges()
        {
            foreach (LogicEdge transition in ReadTransitions())
                if (transition.ChangedMask != 0) yield return transition;
        }

        // Merge the compressed real edges with the sparse seam base states.
        // Seam markers are used ONLY for reconstruction and never appear in
        // edge totals, the pyramid or the hardware FIFO.
        private IEnumerable<LogicEdge> ReadTransitions()
        {
            uint word = FirstWord;
            long sample = 0, emitted = 0;
            int nextSeam = 0;
            for (int p = 0; p <= _pages.Count; p++)
            {
                byte[] page = p < _pages.Count ? _pages[p] : _page;
                if (page == null) break;
                int limit = p < _pages.Count ? _pageLengths[p] : _at;
                int at = 0;
                while (at < limit && emitted < _edges)
                {
                    ulong delta, mask;
                    at = ReadVarint(page, at, out delta);
                    at = ReadVarint(page, at, out mask);
                    sample += (long)delta;
                    while (nextSeam < _seamSamples.Count && _seamSamples[nextSeam] <= sample)
                    {
                        word = _seamWords[nextSeam];
                        yield return new LogicEdge { Sample = _seamSamples[nextSeam++], Word = word };
                    }
                    word ^= (uint)mask;
                    emitted++;
                    yield return new LogicEdge { Sample = sample, ChangedMask = (uint)mask, Word = word };
                }
            }
            while (nextSeam < _seamSamples.Count)
            {
                word = _seamWords[nextSeam];
                yield return new LogicEdge { Sample = _seamSamples[nextSeam++], Word = word };
            }
        }

        /// <summary>Reconstruct the raw words for a span — the proof that
        /// nothing was lost, and the path a renderer takes when it wants
        /// samples rather than edges.</summary>
        public uint[] Reconstruct(long from, int count)
        {
            if (from < 0) throw new ArgumentOutOfRangeException("from");
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            var output = new uint[count];
            uint word = FirstWord;
            long cursor = 0;
            foreach (LogicEdge edge in ReadTransitions())
            {
                if (edge.Sample >= from + count) break;
                for (long s = Math.Max(cursor, from); s < edge.Sample && s < from + count; s++)
                {
                    output[s - from] = word;
                }
                word = edge.Word;
                cursor = edge.Sample;
            }
            for (long s = Math.Max(cursor, from); s < from + count; s++)
            {
                output[s - from] = word;
            }
            return output;
        }

        /// <summary>Drop the contents and return every page to the pool.
        /// The acquisition buffer this was derived from is untouched —
        /// clearing a derived index must never be a way to lose data.</summary>
        public void Reset()
        {
            for (int i = 0; i < _pages.Count; i++)
            {
                _free.Push(_pages[i]);
                _pagesRecycled++;
            }
            _pages.Clear();
            _pageLengths.Clear();
            if (_page != null)
            {
                _free.Push(_page);
                _pagesRecycled++;
                _page = null;
            }
            _at = 0;
            _samples = 0;
            _edges = 0;
            _started = false;
            _lastWord = 0;
            _lastEdgeSample = 0;
            _seamSamples.Clear(); _seamWords.Clear(); _firstEdgeInSegment = false;
            FirstWord = 0;
            _minRun = long.MaxValue;
            _maxRun = 0;
            for (int i = 0; i < _laneEdges.Length; i++) _laneEdges[i] = 0;
        }
    }
}
