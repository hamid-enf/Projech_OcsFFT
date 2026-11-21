// =====================================================================
// ENF OcsFFT — Core / Capture / LiveRecord.cs
// ---------------------------------------------------------------------------
// R170 (his order, verbatim: «کپچر اینجا باید به صورت ریل‌تایم باشه، نه اینکه
// مثلا من 10,000 نمونه بردارم … من زمانی که کانکت اینجا زدم دیبا پیوسته نمونه
// دریافت کنه. و اون حافظه داشته باشه … می‌تونم مثلا تعیین کنم 100 مگابایت، 1
// گیگابایت، 10 گیگابایت، 100 گیگابایت»).
//
// The logic analyzer is a LIVE instrument: once the board is connected it
// keeps receiving, and the PC keeps the record. The board's own SRAM cannot
// hold minutes of 14 lanes — the HOST's memory can — so this type is the
// host-side record:
//
//   * chunked storage (1 M samples per chunk, 4 MB), so the budget can pass
//     the 2 GB single-array ceiling without pretending otherwise;
//   * a RING when the budget is reached: the OLDEST samples go (a whole
//     sample at a time, never a cliff), the newest always survive, and the
//     drop is COUNTED (DroppedSamples) — never silent;
//   * Append / Tail / Snapshot / Reset, with Count always the truth.
//
// The unit law: one sample is one uint (14 lanes) = 4 bytes. Every budget in
// the UI is bytes; the sample capacity is bytes/4, said out loud in the
// status line.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>A host-side, budgeted record of live logic samples.</summary>
    public sealed class LiveRecord
    {
        /// <summary>Samples per storage chunk (4 MB at 4 bytes/sample).</summary>
        public const int ChunkSamples = 1 << 20;

        /// <summary>The budgets the window offers, in bytes: 100 MB, 1 GB,
        /// 10 GB, 100 GB (his four numbers).</summary>
        public static readonly long[] BudgetBytes =
        {
            100L * 1024 * 1024,
            1024L * 1024 * 1024,
            10L * 1024 * 1024 * 1024,
            100L * 1024 * 1024 * 1024
        };

        private readonly int _chunkSamples = ChunkSamples;
        private readonly List<uint[]> _chunks = new List<uint[]>();
        private readonly List<int> _chunkCounts = new List<int>();
        private readonly List<long> _burstStartsAbs = new List<long>(); // R182: exact cumulative burst start indices
        // R647 (B05): how many samples are MISSING immediately before the
        // burst that starts at the same position in _burstStartsAbs.
        // LogicGap.Unknown unless somebody who was in a position to know
        // said otherwise — which is the normal case, because a readout
        // dead time is not measurable from this side of the cable.
        private readonly List<long> _burstGapsAbs = new List<long>();
        // Gaps evicted with their seam cannot vanish from the time origin.
        // Unknown poisons the elapsed axis even if every visible seam is known.
        private long _prunedGapSamples;

        private static long AddElapsedGap(long total, long gap)
        {
            return total < 0 || gap < 0 || gap > long.MaxValue - total
                ? LogicGap.Unknown : total + gap;
        }
        private long _pendingMissing = LogicGap.Unknown;
        private int _head;          // samples consumed at the FRONT of _chunks[0]
        private long _count;
        private long _dropped;
        private long _totalAppended;
        private int _lastFrameSamples; // R179: newest unbroken hardware burst length
        private bool _pendingDiscontinuity;
        // R666 (A-PC-04): the allocation ledger. Counting is the whole
        // point — the row asked for pooling to be TESTED, and a pool that
        // cannot say how many allocations it avoided has not been.
        private long _sliceAllocations;
        private long _sliceAllocatedBytes;
        private long _sliceCopiesIntoCallerBuffer;

        public LiveRecord(long budgetBytes)
            : this(budgetBytes, ChunkSamples)
        {
        }

        /// <summary>The same ring with a chosen chunk size (the self-test's
        /// door: a 64-byte budget cannot be proved with 4 MB chunks).</summary>
        public LiveRecord(long budgetBytes, int chunkSamples)
        {
            if (chunkSamples < 16) chunkSamples = 16;
            if (chunkSamples > ChunkSamples) chunkSamples = ChunkSamples;
            _chunkSamples = chunkSamples;
            if (budgetBytes < (long)_chunkSamples * 4L)
            {
                budgetBytes = (long)_chunkSamples * 4L;   // at least one whole chunk
            }
            CapacitySamples = budgetBytes / 4L;
        }

        /// <summary>How many samples the budget holds (bytes / 4).</summary>
        public long CapacitySamples { get; private set; }

        /// <summary>Samples currently held.</summary>
        public long Count { get { return _count; } }

        /// <summary>Monotonic samples received since Reset, including samples
        /// later evicted by the ring budget. Used for honest live throughput.</summary>
        public long TotalAppendedSamples { get { return _totalAppended; } }

        /// <summary>Samples that had to leave the ring because the budget
        /// was reached — the honest "this is a window, not the whole story".</summary>
        public long DroppedSamples { get { return _dropped; } }

        /// <summary>True once the ring has wrapped at least once.</summary>
        public bool Overflowed { get { return _dropped > 0; } }

        /// <summary>R712 (v2 audit C/C1): the newest unbroken hardware burst,
        /// in samples — the quantity that silently decides how much of the
        /// requested decode span the caller actually gets.
        ///
        /// <para>Every window method here returns
        /// <c>min(maxSamples, this)</c>, because splicing two DMA bursts
        /// separated by readout dead time would invent edges (R179). That is
        /// the right slice and always has been; what was missing is that
        /// nobody OUTSIDE could see it. A span control that is inert
        /// whenever a seam lands in the span, beside three sentences telling
        /// the reader to widen or narrow that span, is the whole of audit
        /// v2-3's C1 — and it is a reporting defect, not a slicing one. The
        /// record always knew this number; it just never handed it
        /// out.</para></summary>
        public int NewestUnbrokenRunSamples { get { return _lastFrameSamples; } }

        /// <summary>R712: THE clamp, in one place. It was spelled out four
        /// times in this file and nowhere else, so the screen had no way to
        /// say the same thing the slice does. A run of 0 means nothing has
        /// been appended yet and the span stands alone.</summary>
        public static int WindowCap(int maxSamples, int newestRunSamples)
        {
            return newestRunSamples > 0 ? Math.Min(maxSamples, newestRunSamples) : maxSamples;
        }

        /// <summary>R603: the ABSOLUTE index of the oldest sample still held.
        ///
        /// <para>The bug this closes: the live chart computed its time axis as
        /// <c>t0 = (Count - tail)/rate</c> and the decode offset as
        /// <c>(Count - window)/rate</c>. Both use Count alone, so once the
        /// budget is reached and the ring starts rotating, Count stops growing
        /// while the stream keeps running: every timestamp is DroppedSamples/rate
        /// seconds too early and the axis freezes. The record always KNEW the
        /// dropped count; it just never handed it out. Record sample 0 is
        /// absolute sample DroppedSamples — never 0 after a wrap.</para></summary>
        public long OldestAbsoluteSample { get { return _dropped; } }

        /// <summary>R603: one past the absolute index of the newest sample
        /// held. Equals TotalAppendedSamples for every reachable state.</summary>
        public long NewestAbsoluteSampleExclusive { get { return _dropped + _count; } }

        /// <summary>R603: the honest elapsed stream time of the newest sample,
        /// dropped samples included. Returns 0 for a non-positive rate rather
        /// than inventing an infinity.</summary>
        public double NewestSampleSeconds(double sampleRateHz)
        {
            if (sampleRateHz <= 0.0) return 0.0;
            return (_dropped + _count) / sampleRateHz;
        }

        public double CapacityMegabytes { get { return CapacitySamples * 4.0 / (1024.0 * 1024.0); } }

        public void Reset()
        {
            _chunks.Clear();
            _chunkCounts.Clear();
            _burstStartsAbs.Clear();
            _burstGapsAbs.Clear();
            _prunedGapSamples = 0;
            _pendingMissing = LogicGap.Unknown;
            _head = 0;
            _count = 0;
            _dropped = 0;
            _totalAppended = 0;
            _lastFrameSamples = 0;
            _pendingDiscontinuity = false;
        }

        /// <summary>Remember a stream gap reported without a sample payload.
        /// The next non-empty append starts a new segment. Like Append, call
        /// this under the record's external lock when shared across threads.</summary>
        public void MarkNextAppendDiscontinuous()
        {
            _pendingDiscontinuity = true;
            _pendingMissing = LogicGap.Unknown; // a newly unknown hole poisons any earlier count
        }

        /// <summary>R647 (B05): the same mark, WITH the number of samples
        /// the gap swallowed — 64-bit, because a dead time on a long
        /// acquisition is not an int. Pass LogicGap.Unknown (the default
        /// everywhere else) when nobody counted; the exports then behave
        /// exactly as they always have. A negative value other than
        /// Unknown is refused rather than rounded into one.</summary>
        public void MarkNextAppendDiscontinuous(long missingSamples)
        {
            if (missingSamples < LogicGap.Unknown)
                throw new ArgumentOutOfRangeException("missingSamples",
                    "A gap is either a non-negative sample count or LogicGap.Unknown.");
            _pendingMissing = _pendingDiscontinuity
                ? AddElapsedGap(_pendingMissing, missingSamples) : missingSamples;
            _pendingDiscontinuity = true;
        }

        /// <summary>Append one block. Returns the number of samples that had
        /// to be dropped to make room (0 when everything fit).</summary>
        public long Append(uint[] words, int count)
        {
            return Append(words, count, true);
        }

        /// <summary>R185: append samples either as a new segmented burst
        /// (<paramref name="isDiscontinuity"/> = true) or as a gapless
        /// continuation of an active circular-DMA hardware stream
        /// (<paramref name="isDiscontinuity"/> = false, zero missed clocks).</summary>
        public long Append(uint[] words, int count, bool isDiscontinuity)
        {
            if (words == null || count <= 0) return 0;
            if (count > words.Length) count = words.Length;
            if (count <= 0) return 0; // an empty append must not consume a pending gap
            bool explicitGap = _pendingDiscontinuity;
            isDiscontinuity = isDiscontinuity || explicitGap;
            _pendingDiscontinuity = false;
            long pendingMissing = _pendingMissing;
            _pendingMissing = LogicGap.Unknown;
            _totalAppended += count;
            long burstStartAbs = _dropped + _count;
            // An ordinary first burst has no preceding hole. An explicitly
            // marked pre-first gap remains unknown unless its count was given.
            if (burstStartAbs == 0 && !explicitGap) pendingMissing = 0;
            if (isDiscontinuity || _count == 0)
            {
                if (_burstStartsAbs.Count == 0 || _burstStartsAbs[_burstStartsAbs.Count - 1] < burstStartAbs)
                {
                    _burstStartsAbs.Add(burstStartAbs);
                    _burstGapsAbs.Add(pendingMissing);
                }
                _lastFrameSamples = SaturateFrameSamples(count, CapacitySamples);
            }
            else
            {
                _lastFrameSamples = SaturateFrameSamples((long)_lastFrameSamples + count, CapacitySamples);
            }
            long droppedNow = 0;
            int at = 0;
            while (at < count)
            {
                uint[] tail = _chunks.Count == 0 ? null : _chunks[_chunks.Count - 1];
                int used = tail == null ? _chunkSamples : _chunkCounts[_chunkCounts.Count - 1];
                if (tail == null || used >= tail.Length)
                {
                    // a new chunk: never larger than the budget
                    int size = (int)Math.Min((long)_chunkSamples,
                        Math.Max(1L, CapacitySamples));
                    tail = new uint[size];
                    _chunks.Add(tail);
                    _chunkCounts.Add(0);
                    used = 0;
                }
                int room = tail.Length - used;
                if (room <= 0) break;
                int take = Math.Min(room, count - at);
                Array.Copy(words, at, tail, used, take);
                _chunkCounts[_chunkCounts.Count - 1] = used + take;
                _count += take;
                at += take;
                droppedNow += TrimToCapacity();
            }
            _dropped += droppedNow;
            PruneBurstStarts();
            return droppedNow;
        }

        // A long-running stream can exceed Int32.MaxValue even when the host
        // budget is larger. LatestContiguous only needs a saturated length;
        // wrapping this counter negative could make it cross an older seam.
        internal static int SaturateFrameSamples(long samples, long capacity)
        {
            return (int)Math.Min((long)int.MaxValue, Math.Min(samples, capacity));
        }

        private void PruneBurstStarts()
        {
            long windowStartAbs = _dropped;
            int dropIdx = 0;
            while (dropIdx < _burstStartsAbs.Count && _burstStartsAbs[dropIdx] <= windowStartAbs)
            {
                dropIdx++;
            }
            if (dropIdx > 0)
            {
                for (int i = 0; i < dropIdx; i++)
                {
                    long gap = i < _burstGapsAbs.Count ? _burstGapsAbs[i] : LogicGap.Unknown;
                    // The initial ordinary burst carries zero; an explicitly
                    // marked unknown pre-first gap must remain unknown.
                    _prunedGapSamples = AddElapsedGap(_prunedGapSamples, gap);
                }
                _burstStartsAbs.RemoveRange(0, dropIdx);
                _burstGapsAbs.RemoveRange(0, Math.Min(dropIdx, _burstGapsAbs.Count));
            }
        }

        private int[] ProjectBurstStarts(long sliceStartAbs, int sliceLength)
        {
            if (sliceLength <= 1 || _burstStartsAbs.Count == 0) return new int[0];
            long sliceEndAbs = sliceStartAbs + sliceLength;
            var list = new List<int>();
            int first = _burstStartsAbs.BinarySearch(sliceStartAbs);
            first = first < 0 ? ~first : first + 1; // seam at first sample is not interior
            for (int i = first; i < _burstStartsAbs.Count; i++)
            {
                long b = _burstStartsAbs[i];
                if (b >= sliceEndAbs) break;
                list.Add((int)(b - sliceStartAbs));
            }
            return list.ToArray();
        }

        /// <summary>R647 (B05): the measured gap length for each seam that
        /// ProjectBurstStarts would report for the same slice — one entry
        /// per seam, in the same order, LogicGap.Unknown where nobody
        /// counted. The two lists are built by the same walk so they
        /// cannot fall out of step.</summary>
        private long[] ProjectBurstGaps(long sliceStartAbs, int sliceLength)
        {
            if (sliceLength <= 1 || _burstStartsAbs.Count == 0) return new long[0];
            long sliceEndAbs = sliceStartAbs + sliceLength;
            var list = new List<long>();
            int first = _burstStartsAbs.BinarySearch(sliceStartAbs);
            first = first < 0 ? ~first : first + 1;
            for (int i = first; i < _burstStartsAbs.Count; i++)
            {
                long b = _burstStartsAbs[i];
                if (b >= sliceEndAbs) break;
                list.Add(i < _burstGapsAbs.Count ? _burstGapsAbs[i] : LogicGap.Unknown);
            }
            return list.ToArray();
        }

        /// <summary>R647 (B05): the gap lengths for the slice a Tail or
        /// Snapshot of <paramref name="sliceLength"/> samples just
        /// returned. Call it with the length of the array you were handed;
        /// the result lines up with that call's burstStarts, entry for
        /// entry.</summary>
        public long[] SegmentGapsFor(int sliceLength)
        {
            if (sliceLength <= 0) return new long[0];
            long want = Math.Min((long)sliceLength, _count);
            long sliceStartAbs = _dropped + (_count - want);
            return ProjectBurstGaps(sliceStartAbs, (int)want);
        }

        /// <summary>R647 (B05): the acquisition index of the first sample
        /// a slice of <paramref name="sliceLength"/> samples starts at.
        /// Zero only when nothing was ever dropped or skipped.</summary>
        public long SliceStartSample(int sliceLength)
        {
            if (sliceLength <= 0) return _dropped + _count;
            long want = Math.Min((long)sliceLength, _count);
            return _dropped + (_count - want);
        }

        /// <summary>Elapsed acquisition index of a retained tail's first
        /// word, or LogicGap.Unknown if any earlier seam lost its duration.
        /// Unlike SliceStartSample, includes measured gaps already evicted
        /// from the ring as well as seams cropped out of this tail.</summary>
        public long ElapsedSliceStartSample(int sliceLength)
        {
            long start = SliceStartSample(sliceLength);
            long missing = _prunedGapSamples;
            for (int i = 0; i < _burstStartsAbs.Count && _burstStartsAbs[i] <= start; i++)
                missing = AddElapsedGap(missing,
                    i < _burstGapsAbs.Count ? _burstGapsAbs[i] : LogicGap.Unknown);
            return missing < 0 || start > long.MaxValue - missing
                ? LogicGap.Unknown : start + missing;
        }

        /// <summary>Drop the OLDEST samples until the record fits the budget.
        /// Whole chunks leave at once when they are fully consumed; the front
        /// chunk gives up only what is needed (so Count lands exactly on the
        /// capacity, never under it). The newest data is never dropped.</summary>
        private long TrimToCapacity()
        {
            long dropped = 0;
            while (_count > CapacitySamples && _chunks.Count > 0)
            {
                int have = _chunkCounts[0] - _head;
                if (have <= 0)
                {
                    // an exhausted (or empty) front chunk goes as a whole
                    _chunks.RemoveAt(0);
                    _chunkCounts.RemoveAt(0);
                    _head = 0;
                    continue;
                }
                long need = _count - CapacitySamples;
                int take = (int)Math.Min((long)have, need);
                _head += take;
                _count -= take;
                dropped += take;
                if (_head >= _chunkCounts[0])
                {
                    _chunks.RemoveAt(0);
                    _chunkCounts.RemoveAt(0);
                    _head = 0;
                }
            }
            return dropped;
        }

        /// <summary>R179: returns the newest unbroken hardware burst (up to
        /// <paramref name="maxSamples"/>) so live chart painting and live
        /// duty-cycle / pulse-width statistics never splice disjoint DMA
        /// bursts separated by UART/UDP readout dead time.</summary>
        public uint[] LatestContiguous(int maxSamples)
        {
            if (maxSamples <= 0 || _count <= 0) return new uint[0];
            int cap = WindowCap(maxSamples, _lastFrameSamples);
            return Tail(cap);
        }

        /// <summary>Return the newest contiguous decode window with one real
        /// preceding sample and an explicit seam when the retained window
        /// starts exactly at a reported discontinuity. The extra sample lets
        /// seam-aware decoders reset before processing the new segment; it is
        /// not an invented edge. If the ring has evicted it or the bounded
        /// tail starts inside a segment, no seam can be projected here.</summary>
        public uint[] LatestContiguousWithGapContext(int maxSamples, out int[] burstStarts)
        {
            burstStarts = new int[0];
            if (maxSamples <= 0 || _count <= 0) return new uint[0];
            int cap = WindowCap(maxSamples, _lastFrameSamples);
            int want = (int)Math.Min((long)cap, _count);
            long sliceStart = _dropped + (_count - want);
            if (want < int.MaxValue && _count > want && _burstStartsAbs.Count > 0
                && _burstStartsAbs[_burstStartsAbs.Count - 1] == sliceStart)
            {
                return Tail(want + 1, out burstStarts);
            }
            return Tail(want);
        }

        /// <summary>R620 (audit defect #11) — how many samples
        /// <see cref="LatestContiguousWithGapContext"/> is about to return,
        /// WITHOUT allocating anything.
        ///
        /// <para>The caller holds the record lock while it calls that method,
        /// and the method's first act is <c>new uint[want]</c> — up to 32 MB
        /// on the Large Object Heap, every decode pass, inside the one lock
        /// the live drain needs. Asking the size first lets the caller own
        /// (and reuse) the buffer, so the lock covers only the copy.</para></summary>
        public int PlanLatestContiguousWithGapContext(int maxSamples)
        {
            if (maxSamples <= 0 || _count <= 0) return 0;
            int cap = WindowCap(maxSamples, _lastFrameSamples);
            int want = (int)Math.Min((long)cap, _count);
            long sliceStart = _dropped + (_count - want);
            if (want < int.MaxValue && _count > want && _burstStartsAbs.Count > 0
                && _burstStartsAbs[_burstStartsAbs.Count - 1] == sliceStart)
            {
                want = want + 1;   // the same one-sample lead-in that method takes
            }
            return (int)Math.Min((long)want, _count);
        }

        /// <summary>R620 (audit defect #11) — the same slice as
        /// <see cref="LatestContiguousWithGapContext"/>, written into a buffer
        /// the CALLER owns and reuses. Returns the number of samples written.
        ///
        /// <para>Identical selection logic, zero allocation for the samples
        /// themselves. <paramref name="destination"/> must be at least
        /// <see cref="PlanLatestContiguousWithGapContext"/> long; a short one
        /// is refused rather than quietly truncated, because a silently short
        /// decode window is exactly the class of bug this file keeps
        /// fixing.</para></summary>
        public int CopyLatestContiguousWithGapContext(uint[] destination, int maxSamples,
            out int[] burstStarts)
        {
            burstStarts = new int[0];
            if (destination == null) throw new ArgumentNullException("destination");
            int want = PlanLatestContiguousWithGapContext(maxSamples);
            if (want <= 0) return 0;
            if (destination.Length < want)
            {
                throw new ArgumentException("The destination holds " + destination.Length
                    + " samples but this slice needs " + want
                    + "; call PlanLatestContiguousWithGapContext first.", "destination");
            }
            long skip = _count - want;
            long written = 0;
            long chunkStart = 0;
            for (int c = 0; c < _chunks.Count && written < want; c++)
            {
                int front = c == 0 ? _head : 0;
                int have = _chunkCounts[c] - front;
                long chunkEnd = chunkStart + have;
                if (chunkEnd > skip)
                {
                    long localStart = Math.Max(0L, skip - chunkStart);
                    int take = (int)Math.Min((long)(have - localStart), want - written);
                    Array.Copy(_chunks[c], front + (int)localStart, destination, (int)written, take);
                    written += take;
                }
                chunkStart = chunkEnd;
            }
            burstStarts = ProjectBurstStarts(_dropped + (_count - written), (int)written);
            return (int)written;
        }

        /// <summary>R666 (A-PC-04): THE ONE COPY LAW. Every slice this class
        /// hands out — allocated or into a caller's buffer — walks the chunk
        /// list here, so the pooled path and the allocating path cannot
        /// drift apart by a sample.
        ///
        /// <para>Writes the newest <paramref name="want"/> samples into
        /// <paramref name="destination"/> and returns how many were really
        /// written (fewer only if the chunk list holds fewer).</para></summary>
        private long CopyNewestInto(uint[] destination, long want)
        {
            long skip = _count - want;
            long written = 0;
            long chunkStart = 0;
            for (int c = 0; c < _chunks.Count && written < want; c++)
            {
                int front = c == 0 ? _head : 0;
                int have = _chunkCounts[c] - front;
                long chunkEnd = chunkStart + have;
                if (chunkEnd > skip)
                {
                    long localStart = Math.Max(0L, skip - chunkStart);
                    int take = (int)Math.Min((long)(have - localStart), want - written);
                    Array.Copy(_chunks[c], front + (int)localStart, destination, (int)written, take);
                    written += take;
                }
                chunkStart = chunkEnd;
            }
            return written;
        }

        /// <summary>R666 (A-PC-04): how many samples
        /// <see cref="LatestContiguous"/> would return — WITHOUT allocating
        /// anything.
        ///
        /// <para>The live chart asks for 32,768 samples on every repaint, and
        /// LatestContiguous' first act is <c>new uint[want]</c>: 131,072
        /// bytes, which is OVER the 85,000-byte Large Object Heap threshold.
        /// Every live frame therefore put an LOH array on the heap — at 60
        /// frames per second that is ~7.5 MB/s of large-object garbage on a
        /// heap that is NOT compacted and is collected only by a gen-2
        /// collection, which is the one that stops every thread. The pause it
        /// causes lands in the middle of a capture.</para>
        ///
        /// <para>Ask the size, own the buffer, copy into it. The record
        /// itself is untouched — this is pooling of the SLICE, never of the
        /// data: nothing is overwritten, compressed or evicted to pay for
        /// it.</para></summary>
        public int PlanLatestContiguous(int maxSamples)
        {
            if (maxSamples <= 0 || _count <= 0) return 0;
            int cap = WindowCap(maxSamples, _lastFrameSamples);
            return (int)Math.Min((long)cap, _count);
        }

        /// <summary>R666 (A-PC-04): the same slice as
        /// <see cref="LatestContiguous"/>, written into a buffer the CALLER
        /// owns and reuses. Returns the number of samples written.
        ///
        /// <para>A destination shorter than <see cref="PlanLatestContiguous"/>
        /// is REFUSED, never quietly truncated: a live window that is
        /// silently short is the exact class of bug this file keeps
        /// fixing.</para></summary>
        public int CopyLatestContiguous(uint[] destination, int maxSamples)
        {
            if (destination == null) throw new ArgumentNullException("destination");
            int want = PlanLatestContiguous(maxSamples);
            if (want <= 0) return 0;
            if (destination.Length < want)
            {
                throw new ArgumentException("The destination holds " + destination.Length
                    + " samples but this slice needs " + want
                    + "; call PlanLatestContiguous first.", "destination");
            }
            _sliceCopiesIntoCallerBuffer++;
            return (int)CopyNewestInto(destination, want);
        }

        /// <summary>R666 (A-PC-04): slices this record ALLOCATED.</summary>
        public long SliceAllocations { get { return _sliceAllocations; } }

        /// <summary>R666 (A-PC-04): bytes those allocations cost. Anything
        /// at or above 85,000 bytes went to the Large Object Heap.</summary>
        public long SliceAllocatedBytes { get { return _sliceAllocatedBytes; } }

        /// <summary>R666 (A-PC-04): slices served into a caller's own buffer,
        /// costing nothing on the heap. The point of the row is that this
        /// number grows while the two above stand still.</summary>
        public long SliceCopiesIntoCallerBuffer { get { return _sliceCopiesIntoCallerBuffer; } }

        /// <summary>R666 (A-PC-04): the allocation ledger as one line — the
        /// measurement the row asked for, not a claim that it got better.</summary>
        public string DescribeAllocation()
        {
            // R666 (A-PC-04): read through the PROPERTIES, not the fields.
            // The status line and any outside reader must never be able to
            // quote two different numbers for the same counter, so there is
            // exactly one read path and this is it.
            long allocated = SliceAllocations;
            long allocatedBytes = SliceAllocatedBytes;
            long intoCaller = SliceCopiesIntoCallerBuffer;
            long served = allocated + intoCaller;
            double pooled = served > 0 ? 100.0 * intoCaller / served : 0.0;
            return "slices " + served.ToString(CultureInfo.InvariantCulture)
                + ": " + intoCaller.ToString(CultureInfo.InvariantCulture)
                + " into caller buffers (" + pooled.ToString("0.0", CultureInfo.InvariantCulture)
                + "%), " + allocated.ToString(CultureInfo.InvariantCulture)
                + " allocated = " + (allocatedBytes / 1024.0 / 1024.0).ToString("0.00",
                    CultureInfo.InvariantCulture) + " MB"
                + (allocatedBytes > 0 ? " (LOH above 85,000 B per slice)" : "");
        }

        /// <summary>The newest <paramref name="maxSamples"/> samples (fewer when
        /// the record is shorter). This is what a live chart draws.</summary>
        public uint[] Tail(int maxSamples)
        {
            int[] unused;
            return Tail(maxSamples, out unused);
        }

        /// <summary>R182: returns the newest <paramref name="maxSamples"/> samples
        /// plus exact relative burst-start indices in [1 .. result.Length - 1].</summary>
        public uint[] Tail(int maxSamples, out int[] burstStarts)
        {
            burstStarts = new int[0];
            if (maxSamples <= 0 || _count <= 0) return new uint[0];
            long want = Math.Min((long)maxSamples, _count);
            var result = new uint[want];
            _sliceAllocations++;
            _sliceAllocatedBytes += want * 4L;
            long written = CopyNewestInto(result, want);
            if (written < want)
            {
                var shorter = new uint[written];
                Array.Copy(result, shorter, (int)written);
                result = shorter;
            }
            burstStarts = ProjectBurstStarts(_dropped + (_count - result.Length), result.Length);
            return result;
        }

        /// <summary>Bounded Live chart snapshot, including ALL retained bursts
        /// in this tail. Unlike LatestContiguous (which is right for a decoder
        /// that cannot cross a gap), the renderer can draw several bursts if
        /// it receives the real seam indices. Allocate the caller buffer
        /// outside the record lock; copy words and project seams under the
        /// SAME lock as the caller's acquisition-index/rate snapshot.</summary>
        public int CopyTailWithSegments(uint[] destination, int maxSamples, out int[] segmentStarts)
        {
            segmentStarts = new int[0];
            if (destination == null) throw new ArgumentNullException("destination");
            if (maxSamples <= 0 || _count <= 0) return 0;
            int want = (int)Math.Min((long)maxSamples, _count);
            if (destination.Length < want)
                throw new ArgumentException("The destination is shorter than the requested Live tail.", "destination");
            int written = (int)CopyNewestInto(destination, want);
            if (written != want)
                throw new InvalidOperationException("The retained Live tail changed while being copied.");
            segmentStarts = ProjectBurstStarts(_dropped + (_count - written), written);
            _sliceCopiesIntoCallerBuffer++;
            return written;
        }

        /// <summary>Copy exactly [first, after) on the acquisition sample axis.
        /// Never replace a missing start with the ring's newer tail. Caller
        /// holds the external live-record lock. Seam indices and gap counts
        /// are projected onto the returned slice without bridging bursts.</summary>
        public uint[] SliceAbsolute(long first, long after, int maximum,
            out int[] segmentStarts, out long[] segmentGaps)
        {
            segmentStarts = new int[0];
            segmentGaps = new long[0];
            if (maximum < 1 || first < _dropped || after > _dropped + _count
                || after <= first || after - first > maximum || after - first > int.MaxValue)
                throw new InvalidOperationException("Requested LA interval is not fully retained or exceeds the record limit.");
            int length = (int)(after - first);
            var result = new uint[length];
            long absolute = _dropped;
            int written = 0;
            for (int c = 0; c < _chunks.Count && written < length; c++)
            {
                int front = c == 0 ? _head : 0;
                int have = _chunkCounts[c] - front;
                long from = Math.Max(first, absolute);
                long to = Math.Min(after, absolute + have);
                if (to > from)
                {
                    int count = (int)(to - from);
                    Array.Copy(_chunks[c], front + (int)(from - absolute), result, written, count);
                    written += count;
                }
                absolute += have;
            }
            if (written != length)
                throw new InvalidOperationException("The retained LA interval changed while being copied.");
            segmentStarts = ProjectBurstStarts(first, length);
            segmentGaps = ProjectBurstGaps(first, length);
            _sliceAllocations++;
            _sliceAllocatedBytes += (long)length * sizeof(uint);
            return result;
        }

        /// <summary>The whole record in one array. Past the array ceiling it
        /// hands back the newest samples it can hold instead of throwing
        /// OutOfMemory mid-copy.</summary>
        public uint[] Snapshot()
        {
            int[] unused;
            return Snapshot(out unused);
        }

        /// <summary>R182: returns the whole record in one array plus exact
        /// relative burst-start seam indices in [1 .. result.Length - 1].</summary>
        public uint[] Snapshot(out int[] burstStarts)
        {
            if (_count > int.MaxValue - 64)
            {
                return Tail(int.MaxValue - 64, out burstStarts);
            }
            var all = new uint[_count];
            _sliceAllocations++;                       // R666 (A-PC-04)
            _sliceAllocatedBytes += _count * 4L;
            long written = 0;
            for (int c = 0; c < _chunks.Count; c++)
            {
                int front = c == 0 ? _head : 0;
                int have = _chunkCounts[c] - front;
                if (have <= 0) continue;
                Array.Copy(_chunks[c], front, all, (int)written, have);
                written += have;
            }
            if (written < _count)
            {
                var shorter = new uint[written];
                Array.Copy(all, shorter, (int)written);
                all = shorter;
            }
            burstStarts = ProjectBurstStarts(_dropped + (_count - all.Length), all.Length);
            return all;
        }

        /// <summary>The honest one-line summary the status bar prints.</summary>
        public string Describe()
        {
            const double MB = 1024.0 * 1024.0;
            return Count.ToString("N0", CultureInfo.InvariantCulture)
                + " samples held ("
                + (Count * 4.0 / MB).ToString("0.0", CultureInfo.InvariantCulture)
                + " MB of a "
                + CapacityMegabytes.ToString("0.#", CultureInfo.InvariantCulture)
                + " MB budget)"
                + (Overflowed
                    ? " \u00b7 " + DroppedSamples.ToString("N0", CultureInfo.InvariantCulture)
                      + " oldest samples rotated out"
                    : "");
        }
    }
}
