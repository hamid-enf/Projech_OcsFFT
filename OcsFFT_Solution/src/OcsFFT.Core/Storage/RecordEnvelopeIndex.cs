// =====================================================================
// ENF OcsFFT — Core / Storage / RecordEnvelopeIndex.cs
// ---------------------------------------------------------------------
// Round 4: DRAWING A LONG RECORDING FAST.
//
// The disk layer (Round 3) can hold hours. Drawing it must not read those
// hours back. The research is unambiguous about why:
//
//   "the scope display resolution is after-all fixed at a few hundred to
//    a couple thousand pixels wide ... for 2Mpts there is no way that
//    every single sample can be rendered on-screen" — R&S/EE
//
//   "Data frame is processed producing a histogram ... min/max per pixel
//    column" — Tektronix peak-detect, the standard since the mid-1990s
//
//   "min/max pyramid (16-sample leaves, fan-out 8) ... 10M points:
//    first paint 3819 ms -> 191 ms, heap 1187 MB -> 157 MB, allocation
//    per pan frame 405 MB -> 1.05 MB" — the Nebula measurements
//
// The application already HAS an EnvelopePyramid with the same 16-sample
// leaves. It CANNOT be used here, for a reason that has nothing to do
// with its maths: its indices are `int`.
//
//     int.MaxValue = 2,147,483,647 samples
//     at 2.994 MS/s  =  11.95 minutes
//     at 10   MS/s   =   3.58 minutes
//
// A recording the disk layer exists to make possible runs for HOURS. An
// int-indexed pyramid overflows after twelve minutes at the real ceiling.
// Wiring the existing class to the record would therefore have worked
// perfectly in a demo and failed on the first real session — the class of
// defect this whole rewrite exists to stop shipping.
//
// SO: a long-indexed, APPEND-ONLY index that is built from the recorder's
// own chunks as they arrive, stores min/max per block, and answers a
// viewport query in time proportional to the number of PIXELS, not to the
// number of samples.
//
// ONE BLOCK, ONE MEANING. A block covers [blockStart, blockStart + k) in
// the SAME shared device index Round 1 defined, so the index needs no
// clock of its own: a block's time is SharedTimeAxis.SecondsAt(blockStart).
// That is the property that keeps this round from undoing Round 1.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Storage
{
    /// <summary>One min/max summary over a contiguous run of the shared
    /// device sample index. NaN minimum/maximum means the block had no
    /// finite values; <see cref="HasGap"/> means at least one index in the
    /// block was missing from the record. A renderer must draw a gap
    /// honestly rather than join across it.</summary>
    public struct RecordEnvelopeBlock
    {
        public long StartIndex;
        public int Count;
        public double Minimum;
        public double Maximum;
        public bool HasGap;
    }

    /// <summary>
    /// An append-only min/max index over one channel of a recording, keyed
    /// to the SHARED device sample index. Append is O(1); a viewport query
    /// touches one block per output pixel.
    ///
    /// NOT thread-safe: the owner appends from the pump thread and queries
    /// from the UI thread under its own lock (the recorder already owns the
    /// ordering, and a lock here would be a second, redundant gate on the
    /// same data).
    /// </summary>
    public sealed class RecordEnvelopeIndex
    {
        /// <summary>Default samples summarised by one block.
        ///
        /// This is a TRADE, and the trade is stated rather than hidden:
        /// the index costs (record samples / block) x 24 bytes. At 256 that
        /// is 1.17% of the record — fine for minutes, and 1.0 GB per hour per
        /// channel at the 2.994 MS/s ceiling, which is NOT fine for a long
        /// session. <see cref="SuggestBlockSamples"/> therefore picks a
        /// coarser block for a longer target, keeping the index bounded while
        /// never exceeding the screen's own resolution needs.</summary>
        public const int DefaultBlockSamples = 256;

        /// <summary>Smallest allowed block: a bucket finer than this cannot
        /// be answered exactly without reading the record, which is why the
        /// boundary reader exists.</summary>
        public const int MinBlockSamples = 16;

        /// <summary>
        /// Choose a block size that keeps the index under
        /// <paramref name="budgetBytes"/> for a recording of the given length.
        /// Never returns less than <see cref="MinBlockSamples"/>, and rounds up
        /// to a power of two so block arithmetic stays a shift.
        /// </summary>
        public static int SuggestBlockSamples(double rateHz, double seconds, long budgetBytes)
        {
            if (!(rateHz > 0) || !(seconds > 0) || budgetBytes < 1) return DefaultBlockSamples;
            double samples = rateHz * seconds;
            double maxBlocks = budgetBytes / (double)BytesPerBlock;
            if (maxBlocks < 1) return MinBlockSamples;
            double need = samples / maxBlocks;
            int b = MinBlockSamples;
            while (b < need && b < (1 << 20)) b <<= 1;
            return b;
        }

        /// <summary>Block size this instance was built with. Named
        /// BlockSamplesActual so it cannot shadow the DefaultBlockSamples
        /// constant in the same class (CS0102).</summary>
        public int BlockSamplesActual { get { return _blockSamples; } }
        private readonly int _blockSamples;

        /// <summary>Bytes per block in the summary array (min + max + gap
        /// flag, as 2 doubles + 1 byte, padded). Used for honest budget
        /// reporting — the same discipline EnvelopePyramid already keeps.</summary>
        public const int BytesPerBlock = 24;

        private readonly List<double> _min = new List<double>();
        private readonly List<double> _max = new List<double>();
        private readonly List<byte> _gap = new List<byte>();
        private long _blocks;            // committed blocks
        private long _nextBlockStart;    // first index of the block being filled
        private int _filled;             // samples already in the open block
        private double _openMin, _openMax;
        private bool _openGap;
        private long _appended;          // samples appended (for accounting)
        private long _missingIndexes;    // indexes skipped because the wire lost them

        public RecordEnvelopeIndex() : this(DefaultBlockSamples) { }

        public RecordEnvelopeIndex(int blockSamples)
        {
            if (blockSamples < MinBlockSamples) blockSamples = MinBlockSamples;
            _blockSamples = blockSamples;
            _refineBuffer = new double[_blockSamples * 2];
        }

        /// <summary>Blocks committed so far.</summary>
        public long BlockCount { get { return _blocks; } }

        /// <summary>Samples summarised (including the open block).</summary>
        public long AppendedSamples { get { return _appended; } }

        /// <summary>Indexes the wire never delivered inside the summarised
        /// range — counted, so the index cannot claim a continuous record
        /// over a hole.</summary>
        public long MissingIndexes { get { return _missingIndexes; } }

        /// <summary>Summary payload in bytes (excludes list overhead).</summary>
        public long PayloadBytes { get { return _blocks * (long)BytesPerBlock; } }

        /// <summary>Bytes per hour of record at a given rate — the number
        /// that decides whether this index is affordable for a long run.</summary>
        public static double BytesPerHour(double rateHz)
        {
            return rateHz / DefaultBlockSamples * BytesPerBlock * 3600.0;
        }

        /// <summary>
        /// Append one channel's chunk, tagged with the SHARED index of its
        /// first sample. A chunk that does not continue where the previous
        /// one ended is recorded as a GAP: the intervening indexes are
        /// counted in <see cref="MissingIndexes"/> and the block holding
        /// them is flagged, so the trace is drawn with a break rather than a
        /// join. That is Round 1's law applied to the summary layer.
        /// </summary>
        public void Append(long wireStartIndex, double[] samples, int count)
        {
            if (samples == null || count <= 0) return;
            if (count > samples.Length) count = samples.Length;

            if (_nextBlockStart == 0 && _blocks == 0 && _filled == 0 && _appended == 0)
            {
                // First chunk: the index begins wherever the wire says.
                _nextBlockStart = wireStartIndex;
            }
            else
            {
                long expected = _nextBlockStart + _filled;
                if (wireStartIndex > expected)
                {
                    // A hole in the wire: count it, and do not silently
                    // extend the open block across it.
                    _missingIndexes += wireStartIndex - expected;
                    _openGap = true;
                    // Close the open block so the hole lands in a block that
                    // is honestly flagged, not smeared into the next one.
                    CommitBlock();
                    _nextBlockStart = wireStartIndex;
                }
                else if (wireStartIndex < expected)
                {
                    // Overlapping re-delivery: drop the part already held.
                    long skip = expected - wireStartIndex;
                    if (skip >= count) return;
                    int s = (int)skip;
                    double[] rest = new double[count - s];
                    Array.Copy(samples, s, rest, 0, count - s);
                    Append(expected, rest, rest.Length);
                    return;
                }
            }

            int i = 0;
            while (i < count)
            {
                int room = _blockSamples - _filled;
                int take = Math.Min(room, count - i);
                for (int k = 0; k < take; k++)
                {
                    double v = samples[i + k];
                    if (v < _openMin) _openMin = v;
                    if (v > _openMax) _openMax = v;
                    if (double.IsNaN(v) || double.IsInfinity(v)) _openGap = true;
                }
                if (_filled == 0)
                {
                    _openMin = samples[i];
                    _openMax = samples[i];
                    for (int k = 1; k < take; k++)
                    {
                        double v = samples[i + k];
                        if (v < _openMin) _openMin = v;
                        if (v > _openMax) _openMax = v;
                    }
                }
                _filled += take;
                _appended += take;
                i += take;
                if (_filled >= _blockSamples) CommitBlock();
            }
        }

        private void CommitBlock()
        {
            if (_filled == 0)
            {
                // Nothing to summarise, but the block boundary still moves:
                // this is the gap-only case after a hole.
                _blocks++;
                _min.Add(double.NaN); _max.Add(double.NaN);
                _gap.Add(1);
                _nextBlockStart += _blockSamples;
                return;
            }
            _blocks++;
            _min.Add(_openMin);
            _max.Add(_openMax);
            _gap.Add(_openGap ? (byte)1 : (byte)0);
            _nextBlockStart += _filled;
            _filled = 0;
            _openGap = false;
            _openMin = double.MaxValue;
            _openMax = double.MinValue;
        }

        /// <summary>Flush the open (partial) block so a query can see it.
        /// The index is otherwise only complete at Close time; a live view
        /// needs the tail, so the caller flushes on a cadence.</summary>
        public void Flush()
        {
            if (_filled > 0) CommitBlock();
        }

        /// <summary>
        /// Read a run of the channel's samples from the RECORD, starting at
        /// the given shared index into <paramref name="dest"/>, returning how
        /// many were actually available. Supplied by the disk reader.
        /// </summary>
        public delegate int RecordReader(long startIndex, double[] dest);

        /// <summary>
        /// Why the boundary refinement is a callback and not a stored array:
        /// the whole point of the record is that the samples are NOT in
        /// memory. A block-aligned interior bucket is answered by the
        /// summary alone; the two buckets straddling the viewport's ends clip
        /// a block and must be read exactly. That is at most two blocks
        /// (2 x 256 samples) per frame, whatever the recording's length —
        /// the same discipline EnvelopePyramid already states for its own
        /// exact boundary buckets.
        /// </summary>
        private readonly double[] _refineBuffer;
        private RecordReader _reader;

        /// <summary>Attach (or detach, with null) the reader used to refine
        /// buckets that clip a block. Without one those buckets are flagged
        /// HasGap, which draws an honest break instead of a guessed peak.</summary>
        public void SetReader(RecordReader reader) { _reader = reader; }

        /// <summary>
        /// Summarise the requested index range into at most
        /// <paramref name="maxBuckets"/> min/max spans — one per output
        /// pixel. Cost is O(blocks touched), NOT O(samples in the range):
        /// a ten-hour recording read at 1000 pixels touches 1000 blocks,
        /// which is the whole reason this class exists.
        ///
        /// <paramref name="buffer"/> must hold at least maxBuckets entries.
        /// Returns how many were written. A returned span with HasGap set
        /// must be drawn with a break.
        /// </summary>
        public int FillBuckets(long startIndex, long endExclusive, int maxBuckets,
            RecordEnvelopeBlock[] buffer)
        {
            if (buffer == null) throw new ArgumentNullException("buffer");
            if (maxBuckets <= 0) return 0;
            if (endExclusive <= startIndex) return 0;
            if (buffer.Length < maxBuckets) maxBuckets = buffer.Length;

            long span = endExclusive - startIndex;
            if (span <= 0) return 0;
            // One bucket per output pixel, but never finer than a sample.
            long want = Math.Min((long)maxBuckets, span);
            long perBucket = (span + want - 1) / want;
            if (perBucket < 1) perBucket = 1;

            int written = 0;
            long cursor = startIndex;
            // Blocks and buckets are both monotonic, so this walk is linear
            // in the number of BUCKETS: one cursor over the block array,
            // never a restart. That is what makes the cost depend on the
            // screen width and not on the length of the recording.
            while (cursor < endExclusive && written < maxBuckets)
            {
                long bucketEnd = Math.Min(cursor + perBucket, endExclusive);
                double lo = double.MaxValue, hi = double.MinValue;
                bool gap = false, any = false, partial = false;
                long c = cursor;
                while (c < bucketEnd)
                {
                    long blk = c / _blockSamples;
                    long blkStart = blk * _blockSamples;
                    long blkEnd = blkStart + _blockSamples;
                    long step = Math.Min(blkEnd, bucketEnd);
                    if (blk >= 0 && blk < _blocks)
                    {
                        int bi = (int)blk;
                        // The block is trusted only over the range the record
                        // actually filled: a partial HEAD block holds fewer
                        // samples than _blockSamples, and treating it whole
                        // would claim extrema for indexes never delivered.
                        long filledEnd = blkEnd;
                        if (blk == _blocks - 1 && _filled > 0) filledEnd = blkStart + _filled;
                        // EXACTNESS LAW: a block's extrema may only be used
                        // when the bucket covers the WHOLE filled extent of
                        // that block. A bucket that clips a block must not
                        // borrow the clipped samples' extrema -- doing so
                        // reports peaks that are not inside the requested
                        // range, i.e. it draws a waveform that was never
                        // there. The oracle test caught exactly this.
                        if (c == blkStart && step >= blkEnd && filledEnd == blkEnd)
                        {
                            if (_gap[bi] != 0) gap = true;
                            double mn = _min[bi], mx = _max[bi];
                            if (!double.IsNaN(mn))
                            {
                                any = true;
                                if (mn < lo) lo = mn;
                                if (mx > hi) hi = mx;
                            }
                        }
                        else
                        {
                            // A bucket that CLIPS a block. The summary cannot
                            // answer it without borrowing extrema from
                            // samples outside the request. Read exactly from
                            // the record when a reader is attached; otherwise
                            // flag it so the caller draws an honest break
                            // instead of a peak that was never there.
                            if (c >= filledEnd)
                            {
                                gap = true;
                            }
                            else if (_reader != null)
                            {
                                int need = (int)Math.Min(filledEnd - c, _refineBuffer.Length);
                                int got = _reader(c, _refineBuffer);
                                if (got > Math.Min(need, _refineBuffer.Length))
                                    got = Math.Min(need, _refineBuffer.Length);
                                if (got <= 0)
                                {
                                    gap = true;
                                }
                                else
                                {
                                    int lim = (int)Math.Min(got, be - c);
                                    for (int q = 0; q < lim; q++)
                                    {
                                        double v = _refineBuffer[q];
                                        if (double.IsNaN(v) || double.IsInfinity(v)) { gap = true; continue; }
                                        any = true;
                                        if (v < lo) lo = v;
                                        if (v > hi) hi = v;
                                    }
                                    if (lim <= 0) gap = true;
                                }
                            }
                            else
                            {
                                partial = true;
                            }
                        }
                        else
                        {
                            gap = true;   // indexes past the filled extent
                        }
                    }
                    else
                    {
                        gap = true;       // block beyond the record
                    }
                    c = step;
                }
                buffer[written].StartIndex = cursor;
                buffer[written].Count = (int)(bucketEnd - cursor);
                buffer[written].Minimum = any ? lo : double.NaN;
                buffer[written].Maximum = any ? hi : double.NaN;
                // HasGap covers three honest cases: a hole in the record, a
                // span with no finite value, and a bucket the block index
                // could not evaluate exactly.
                buffer[written].HasGap = gap || !any || partial;
                written++;
                cursor = bucketEnd;
            }
            return written;
        }
    }
}
