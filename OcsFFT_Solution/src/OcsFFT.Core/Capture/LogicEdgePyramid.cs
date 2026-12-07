// ENF OcsFFT — R681 (B18): the edge PYRAMID and the single-pass renderer.
// ---------------------------------------------------------------------------
// THE PROBLEM THIS SOLVES. Drawing a 10-second, 10 MS/s logic capture into a
// 1200-pixel strip means asking "what did lane 3 do between sample 814,221
// and sample 897,554?" twelve hundred times. Answered from the edge store
// that is twelve hundred walks over the same edges, and the cost of a frame
// grows with the CAPTURE instead of with the WINDOW — which is the shape of
// every "it gets slower the longer you leave it running" complaint.
//
// THE PYRAMID. Level 0 buckets the edges by a fixed sample span; each higher
// level merges pairs of buckets below it. A bucket stores three things:
//
//   changed   lanes that moved anywhere inside it     (OR of the masks)
//   high      lanes that were EVER high inside it     (OR of the words)
//   low       lanes that were EVER low inside it      (OR of ~words)
//
// `high` and `low` together are what a renderer actually needs: both set
// means that lane is BUSY across this pixel and must be drawn as a band,
// exactly one set means it held a level and must be drawn as a line. That
// is the whole of the digital-lane drawing decision, so the pyramid answers
// it in one lookup rather than by replaying the signal.
//
// THE MERGE IS EXACT. OR is associative and idempotent, so a level-N bucket
// built by merging equals the same bucket built from the raw edges. This is
// not an approximation with an error budget; it is the same answer computed
// in fewer steps, and mirror_r681_edge_pyramid.py proves it level by level
// against a direct computation (the DATA oracle).
//
// SINGLE PASS. Render picks the coarsest level whose buckets are no wider
// than one pixel, then walks that level's buckets ONCE, advancing the pixel
// cursor as it goes. No bucket is read twice and no pixel is revisited, so
// the cost is O(pixels + bucketsInWindow) — the PERFORMANCE oracle counts
// the reads and the mirror fails if that bound is ever exceeded.
using System;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>R681 (B18) — what one pixel column of one lane looks like.</summary>
    public enum LaneColumn : byte
    {
        /// <summary>No samples cover this column.</summary>
        Empty = 0,
        /// <summary>Held low for the whole column.</summary>
        Low = 1,
        /// <summary>Held high for the whole column.</summary>
        High = 2,
        /// <summary>Changed inside the column — draw a band, not a line.</summary>
        Busy = 3
    }

    /// <summary>R681 (B18) — a multi-resolution index over a
    /// <see cref="LogicEdgeStore"/>, and the single-pass renderer that
    /// reads it.</summary>
    public sealed class LogicEdgePyramid
    {
        /// <summary>Samples in one level-0 bucket. A power of two so every
        /// higher level is an exact pairwise merge and no bucket boundary
        /// ever lands mid-bucket on the level below.</summary>
        public const int BaseBucketSamples = 256;

        /// <summary>Levels are built until a level has this few buckets —
        /// below it the merge saves nothing a linear walk would not.</summary>
        public const int MinBucketsPerLevel = 2;

        private uint[][] _changed;   // [level][bucket]
        private uint[][] _high;
        private uint[][] _low;
        // R682e (B18): transitions per bucket. The masks answer WHICH
        // lanes moved; a density render needs HOW OFTEN, and no amount of
        // OR-ing produces a count. Merged by ADDITION up the levels,
        // which is exact for the same reason OR is exact for the masks:
        // a transition belongs to exactly one base bucket, so summing a
        // pair of children double-counts nothing.
        private int[][] _counts;
        /// <summary>True when <see cref="High"/>, <see cref="Low"/> and
        /// <see cref="RenderLane"/> have data to read. False after
        /// <see cref="BuildCounts"/> -- see the comment there.</summary>
        private bool _masksBuilt;
        private long _samples;
        private long _reads;         // the performance oracle's counter

        /// <summary>Levels built. Always at least 1 once
        /// <see cref="Build"/> has run over a non-empty store.</summary>
        public int Levels { get { return _changed == null ? 0 : _changed.Length; } }

        /// <summary>Samples the pyramid covers.</summary>
        public long Samples { get { return _samples; } }

        /// <summary>Buckets at one level.</summary>
        public int BucketCount(int level)
        {
            RequireLevel(level);
            return _changed[level].Length;
        }

        /// <summary>Samples spanned by one bucket at this level.</summary>
        public long BucketSamples(int level)
        {
            RequireLevel(level);
            return (long)BaseBucketSamples << level;
        }

        /// <summary>Bucket reads since the last <see cref="ResetReadCount"/>.
        /// The PERFORMANCE oracle: a renderer that is not single-pass shows
        /// up here as a number that grows with the capture instead of with
        /// the window.</summary>
        public long BucketReads { get { return _reads; } }

        /// <summary>R682e (B18): transitions inside one bucket. A
        /// transition is one word differing from its predecessor,
        /// counted once however many lanes moved with it -- the same
        /// quantity RecordNavigator's density bars count, which is what
        /// makes a pyramid-driven profile comparable to the per-sample
        /// one rather than merely similar.</summary>
        public int Transitions(int level, int bucket)
        {
            RequireLevel(level);
            if (bucket < 0 || bucket >= _counts[level].Length)
            {
                throw new ArgumentOutOfRangeException("bucket");
            }
            _reads++;
            return _counts[level][bucket];
        }

        public void ResetReadCount() { _reads = 0; }

        private void RequireLevel(int level)
        {
            if (_changed == null)
            {
                throw new InvalidOperationException("The pyramid has not been built.");
            }
            if (level < 0 || level >= _changed.Length)
            {
                throw new ArgumentOutOfRangeException("level",
                    "Level must be 0.." + (_changed.Length - 1) + ", got " + level + ".");
            }
        }

        /// <summary>Lanes that changed inside a bucket.</summary>
        public uint Changed(int level, int bucket)
        {
            RequireLevel(level);
            _reads++;
            return _changed[level][bucket];
        }

        private void RequireMasks(string member)
        {
            if (!_masksBuilt)
            {
                throw new InvalidOperationException(
                    member + " needs the high/low masks, and this pyramid was "
                    + "built with BuildCounts, which skips them. Call Build "
                    + "instead when a renderer actually reads them.");
            }
        }

        /// <summary>Lanes that were high at any point inside a bucket.</summary>
        public uint High(int level, int bucket)
        {
            RequireLevel(level);
            RequireMasks("High");
            _reads++;
            return _high[level][bucket];
        }

        /// <summary>Lanes that were low at any point inside a bucket.</summary>
        public uint Low(int level, int bucket)
        {
            RequireLevel(level);
            RequireMasks("Low");
            _reads++;
            return _low[level][bucket];
        }

        // ---- build ---------------------------------------------------------

        /// <summary>Build every level from the store. One pass over the
        /// edges for level 0, then one pass per level over the level
        /// below — so the whole build is linear in the edge count, not in
        /// the sample count.</summary>
        public void Build(LogicEdgeStore store)
        {
            BuildCore(store, true);
        }

        /// <summary>Build the transition COUNTS only, skipping the high and
        /// low masks.
        ///
        /// <para>R696 (LA storage audit M2). The masks are read by
        /// <see cref="RenderLane"/>, <see cref="High"/> and
        /// <see cref="Low"/>, and none of those three has a caller in the
        /// product -- the renderer they were built for was never wired up.
        /// <c>DensityProfile</c>, the only consumer the product does have,
        /// reads <c>_counts</c> alone. On the publish path the masks were
        /// therefore pure overhead, and they are the EXPENSIVE part:
        /// PaintRun ORs two words into every bucket of every constant run,
        /// so the work is O(buckets x runs), not O(edges).</para>
        ///
        /// <para>Measured over the audit's own geometry -- the level-0 pass
        /// plus the pairwise merge, transcribed into optimised C:</para>
        /// <code>
        ///   5 000 000 samples, 90% density   47.45 ms -> 18.87 ms  (2.52x)
        ///   5 000 000 samples, 20% density   10.38 ms ->  4.16 ms  (2.49x)
        ///   2 000 000 samples, 90% density   18.32 ms ->  7.38 ms  (2.48x)
        ///     262 144 samples, 90% density    2.42 ms ->  0.93 ms  (2.59x)
        /// </code>
        /// <para>plus the two jagged mask arrays, half the pyramid's whole
        /// allocation, freshly allocated on every publish and never
        /// reused.</para>
        ///
        /// <para>This is not a claim that the masks are useless -- it is
        /// that nothing reads them yet. <see cref="Build"/> still produces
        /// them, and the three readers say plainly which build they need
        /// rather than dereferencing null.</para>
        /// </summary>
        public void BuildCounts(LogicEdgeStore store)
        {
            BuildCore(store, false);
        }

        /// <summary>R705m (LA storage C1): forget the record, keeping the
        /// instance.
        ///
        /// Callers gate the pyramid on Samples matching the record they
        /// are about to draw. That test is sound only while the pyramid
        /// is rebuilt synchronously with every publish; once the build is
        /// deferred, a pyramid left over from a PREVIOUS record of the
        /// same length satisfies it and the wrong bars are drawn from
        /// stale buckets.
        ///
        /// The deferring caller therefore says this first. It is the same
        /// state BuildCore reaches for an empty store -- expressed as
        /// what it means, rather than by building from nothing, which
        /// read as a build and counted as one.</summary>
        public void Invalidate()
        {
            _samples = 0;
            _reads = 0;
            _changed = null;
            _high = null;
            _low = null;
            _counts = null;
            _masksBuilt = false;
        }

        private void BuildCore(LogicEdgeStore store, bool withMasks)
        {
            if (store == null) throw new ArgumentNullException("store");
            _masksBuilt = withMasks;
            _samples = store.Samples;
            _reads = 0;
            if (_samples <= 0)
            {
                _changed = null;
                _high = null;
                _low = null;
                _counts = null;
                _masksBuilt = false;
                return;
            }

            int baseBuckets = (int)((_samples + BaseBucketSamples - 1) / BaseBucketSamples);
            if (baseBuckets < 1) baseBuckets = 1;

            int levels = 1;
            for (int n = baseBuckets; n > MinBucketsPerLevel; n = (n + 1) / 2) levels++;

            _changed = new uint[levels][];
            _counts = new int[levels][];
            _changed[0] = new uint[baseBuckets];
            _counts[0] = new int[baseBuckets];
            if (withMasks)
            {
                _high = new uint[levels][];
                _low = new uint[levels][];
                _high[0] = new uint[baseBuckets];
                _low[0] = new uint[baseBuckets];
            }
            else
            {
                _high = null;
                _low = null;
            }

            // Level 0: walk the edges once. Between two edges the word is
            // CONSTANT, so a run paints the same high/low bits into every
            // bucket it covers without being visited sample by sample.
            // F-08: the walk INCLUDES the seam base words (ChangedMask == 0).
            // A seam starts a fresh segment whose base word is unrelated to
            // the word in flight; skipping it painted every post-seam bucket
            // up to the next edge with the pre-seam level (and vice versa).
            // Seam entries repaint the running word only - they paint no
            // bucket and count as no edge.
            uint word = store.FirstWord;
            long cursor = 0;
            foreach (LogicEdge edge in store.ReadEdgesIncludingSeams())
            {
                if (edge.ChangedMask == 0u && edge.Word != word)
                {
                    // A seam: close the run at the boundary, then adopt the
                    // next segment's base word. No bucket is painted for the
                    // boundary itself and no edge is counted.
                    if (withMasks) PaintRun(cursor, edge.Sample, word, baseBuckets);
                    word = edge.Word;
                    cursor = edge.Sample;
                    continue;
                }
                if (edge.ChangedMask == 0u)
                {
                    // A seam whose base word equals the running word: still
                    // closes the run so nothing straddles the boundary.
                    if (withMasks) PaintRun(cursor, edge.Sample, word, baseBuckets);
                    cursor = edge.Sample;
                    continue;
                }
                if (withMasks) PaintRun(cursor, edge.Sample, word, baseBuckets);
                int b = (int)(edge.Sample / BaseBucketSamples);
                if (b >= baseBuckets) b = baseBuckets - 1;
                _changed[0][b] |= edge.ChangedMask;
                _counts[0][b]++;
                word = edge.Word;
                cursor = edge.Sample;
            }
            if (withMasks) PaintRun(cursor, _samples, word, baseBuckets);

            // Higher levels: pairwise OR. Exact, because OR is associative
            // and idempotent — a merged bucket is the same set of bits the
            // raw edges would have produced, never a sample of them.
            for (int level = 1; level < levels; level++)
            {
                int below = _changed[level - 1].Length;
                int here = (below + 1) / 2;
                _changed[level] = new uint[here];
                _counts[level] = new int[here];
                if (withMasks)
                {
                    _high[level] = new uint[here];
                    _low[level] = new uint[here];
                }
                for (int i = 0; i < here; i++)
                {
                    int a = i * 2;
                    int b = a + 1;
                    uint c = _changed[level - 1][a];
                    int n2 = _counts[level - 1][a];
                    if (b < below)
                    {
                        c |= _changed[level - 1][b];
                        n2 += _counts[level - 1][b];
                    }
                    _changed[level][i] = c;
                    _counts[level][i] = n2;
                    if (withMasks)
                    {
                        uint h = _high[level - 1][a];
                        uint l = _low[level - 1][a];
                        if (b < below)
                        {
                            h |= _high[level - 1][b];
                            l |= _low[level - 1][b];
                        }
                        _high[level][i] = h;
                        _low[level][i] = l;
                    }
                }
            }
        }

        /// <summary>
        /// R682e (B18): the single-pass density render the row asks for.
        ///
        /// <para>Produces the same array <c>RecordNavigator.DensityProfile</c>
        /// produces -- transitions per column -- by reading BUCKETS instead
        /// of samples, so the cost follows the window and not the capture.
        /// That is the whole point of a pyramid, and it is also the one
        /// thing a pyramid can get subtly wrong, so this method REFUSES
        /// rather than approximates.</para>
        ///
        /// <para>It returns null unless every column is an exact whole
        /// number of buckets at some level. When a bucket straddles a
        /// column boundary its transitions have no positions left inside
        /// it -- the counts are totals, not a list -- so splitting one
        /// would be a guess, and a guess here draws a bar in the wrong
        /// column. Deep captures, which are the only ones where this
        /// matters, divide: a 524288-sample record over 1024 columns is
        /// 512 samples a column, exactly two base buckets.</para>
        ///
        /// <para>A null is not a failure. It means "ask the per-sample
        /// fold", and the caller keeps that path for exactly this
        /// reason.</para>
        /// </summary>
        public int[] DensityProfile(int columns)
        {
            if (_counts == null || columns < 1 || _samples <= 0) return null;
            if (_samples % columns != 0) return null;
            long span = _samples / columns;
            if (span < BaseBucketSamples) return null;
            if (span % BaseBucketSamples != 0) return null;

            // The level whose bucket is as large as possible while still
            // dividing the column: the fewest reads that stay exact.
            int level = 0;
            while (level + 1 < _counts.Length
                   && span % ((long)BaseBucketSamples << (level + 1)) == 0)
            {
                level++;
            }
            long bucketSpan = (long)BaseBucketSamples << level;
            long perColumn = span / bucketSpan;
            int bucketCount = _counts[level].Length;
            var profile = new int[columns];
            int at = 0;
            for (int c = 0; c < columns; c++)
            {
                int total = 0;
                for (long k = 0; k < perColumn && at < bucketCount; k++, at++)
                {
                    // Through Transitions(), not into _counts: the bucket
                    // read is the thing BucketReads has to count, and a
                    // second way to reach the same array is how an
                    // accounting law quietly stops being true.
                    total += Transitions(level, at);
                }
                profile[c] = total;
            }
            return profile;
        }

        /// <summary>R688 (LA audit C2): the same exact profile, for a column
        /// count the pyramid gets to choose.
        ///
        /// <para>WHY THIS EXISTS. <see cref="DensityProfile"/> refuses unless
        /// <c>samples % columns == 0</c> and the quotient is a whole number of
        /// base buckets. The refusal is right — a bucket straddling a column
        /// boundary has no positions left inside it, so splitting one would be
        /// a guess — but the two conditions together are satisfiable only when
        /// the sample count is a multiple of <c>256 * columns</c>, and
        /// <c>columns</c> comes from a PIXEL WIDTH, which has no arithmetic
        /// relationship to how many samples were captured. The audit searched
        /// the whole range: at 2 000 000 and at 5 000 000 samples, NO column
        /// count in [64, 4096] is accepted. The gate passes at 262 144 and
        /// 524 288 — the board's single-shot depth and its double — and fails
        /// at every capture that actually reaches streaming, freezing or
        /// loading. So the fast path existed and never ran.</para>
        ///
        /// <para>THE ACTUAL MISTAKE was asking a question about SAMPLES of
        /// data that is stored in BUCKETS. Nothing requires a column to be an
        /// exact 1/columns slice of the record; what exactness requires is
        /// that no bucket is split. So this method keeps the bucket boundaries
        /// and moves the column boundaries onto them: it picks the level whose
        /// buckets are closest to one column wide, gives every column the same
        /// whole number of those buckets, and reports how many columns that
        /// came to. The caller asks for at most <paramref name="maxColumns"/>
        /// and is told what it got.</para>
        ///
        /// <para>The result is exact in the only sense that matters: every
        /// edge is counted exactly once, in the column that contains it, and
        /// every column boundary is a real sample position
        /// (<paramref name="samplesPerColumn"/> apart). The final column is
        /// short whenever the record does not end on a bucket boundary —
        /// which is also true of the record.</para>
        ///
        /// <para>Cost is bounded by twice the column count in bucket reads,
        /// never by the sample count: the level is chosen so the level has at
        /// least <paramref name="maxColumns"/> buckets and fewer than twice
        /// that.</para>
        ///
        /// <para>Returns null only when there is nothing to profile.</para>
        /// </summary>
        public int[] DensityProfileAligned(int maxColumns, out int columnsUsed,
                                           out long samplesPerColumn)
        {
            columnsUsed = 0;
            samplesPerColumn = 0;
            if (_counts == null || maxColumns < 1 || _samples <= 0) return null;

            int baseBuckets = _counts[0].Length;
            if (baseBuckets < 1) return null;

            // The coarsest level that still has at least maxColumns buckets.
            // One level finer than this would read twice as many buckets for
            // no extra columns; one coarser could not fill the request.
            int level = 0;
            while (level + 1 < _counts.Length
                   && _counts[level + 1] != null
                   && _counts[level + 1].Length >= maxColumns)
            {
                level++;
            }
            int bucketsHere = _counts[level].Length;
            if (bucketsHere < 1) return null;

            // Whole buckets per column: 1 when the level already has about the
            // right number, 2 when it has up to twice too many, and so on for
            // a record too short to have reached the requested width.
            long perColumn = (bucketsHere + (long)maxColumns - 1) / maxColumns;
            if (perColumn < 1) perColumn = 1;

            int columns = (int)((bucketsHere + perColumn - 1) / perColumn);
            if (columns < 1) return null;

            long bucketSpan = (long)BaseBucketSamples << level;
            samplesPerColumn = perColumn * bucketSpan;
            columnsUsed = columns;

            var profile = new int[columns];
            int at = 0;
            for (int c = 0; c < columns; c++)
            {
                int total = 0;
                for (long k = 0; k < perColumn && at < bucketsHere; k++, at++)
                {
                    // Through Transitions(), not into _counts: the bucket read
                    // is the thing BucketReads has to count, and a second way
                    // to reach the same array is how an accounting law quietly
                    // stops being true.
                    total += Transitions(level, at);
                }
                profile[c] = total;
            }
            return profile;
        }

        private void PaintRun(long from, long to, uint word, int baseBuckets)
        {
            if (to <= from) return;
            int first = (int)(from / BaseBucketSamples);
            int last = (int)((to - 1) / BaseBucketSamples);
            if (last >= baseBuckets) last = baseBuckets - 1;
            uint inverted = ~word;
            for (int b = first; b <= last; b++)
            {
                _high[0][b] |= word;
                _low[0][b] |= inverted;
            }
        }

        // ---- render --------------------------------------------------------

        /// <summary>The coarsest level whose buckets still fit inside one
        /// pixel. Choosing a finer level is correct but slow; choosing a
        /// coarser one would smear two pixels together, so this picks the
        /// largest bucket that is no wider than a pixel and never more.</summary>
        public int LevelForWindow(long fromSample, long toSample, int pixels)
        {
            if (pixels < 1) throw new ArgumentOutOfRangeException("pixels");
            if (toSample <= fromSample) return 0;
            if (_changed == null) return 0;
            double samplesPerPixel = (toSample - fromSample) / (double)pixels;
            int best = 0;
            for (int level = 0; level < _changed.Length; level++)
            {
                if (BucketSamples(level) <= samplesPerPixel) best = level;
                else break;
            }
            return best;
        }

        /// <summary>Render one lane across <paramref name="pixels"/>
        /// columns in a SINGLE pass over the chosen level.
        ///
        /// <para>Each bucket is read exactly once and each column is
        /// written in order, so <see cref="BucketReads"/> after this call
        /// is bounded by the buckets the window covers plus the columns —
        /// never by the size of the capture. The mirror asserts that
        /// bound, which is what makes "single-pass" a checked claim rather
        /// than a comment.</para></summary>
        public LaneColumn[] RenderLane(int lane, long fromSample, long toSample, int pixels)
        {
            if (lane < 0 || lane > 31) throw new ArgumentOutOfRangeException("lane");
            if (pixels < 1) throw new ArgumentOutOfRangeException("pixels");
            var columns = new LaneColumn[pixels];
            if (_changed == null || toSample <= fromSample) return columns;
            RequireMasks("RenderLane");

            int level = LevelForWindow(fromSample, toSample, pixels);
            long span = BucketSamples(level);
            int buckets = _changed[level].Length;
            uint bit = 1u << lane;
            double pxPerSample = pixels / (double)(toSample - fromSample);

            int firstBucket = (int)(fromSample / span);
            if (firstBucket < 0) firstBucket = 0;
            long lastSample = toSample - 1;
            int lastBucket = (int)(lastSample / span);
            if (lastBucket >= buckets) lastBucket = buckets - 1;

            // ONE walk. The pixel cursor only ever moves forward, and a
            // bucket is touched once, so neither loop can revisit.
            for (int b = firstBucket; b <= lastBucket; b++)
            {
                _reads++;
                uint c = _changed[level][b];
                uint h = _high[level][b];
                uint l = _low[level][b];

                LaneColumn value;
                if ((c & bit) != 0) value = LaneColumn.Busy;
                else if ((h & bit) != 0 && (l & bit) != 0) value = LaneColumn.Busy;
                else if ((h & bit) != 0) value = LaneColumn.High;
                else if ((l & bit) != 0) value = LaneColumn.Low;
                else value = LaneColumn.Empty;

                long bucketFrom = (long)b * span;
                long bucketTo = bucketFrom + span;
                if (bucketFrom < fromSample) bucketFrom = fromSample;
                if (bucketTo > toSample) bucketTo = toSample;

                int px0 = (int)((bucketFrom - fromSample) * pxPerSample);
                int px1 = (int)Math.Ceiling((bucketTo - fromSample) * pxPerSample);
                if (px0 < 0) px0 = 0;
                if (px1 > pixels) px1 = pixels;

                for (int x = px0; x < px1; x++)
                {
                    // A column covered by two buckets takes the stronger
                    // verdict: Busy beats a held level, and a held level
                    // beats Empty. Promoting (rather than overwriting) is
                    // what keeps a one-sample glitch from being erased by
                    // the quiet bucket next to it.
                    if (columns[x] == LaneColumn.Empty) columns[x] = value;
                    else if (columns[x] != value) columns[x] = LaneColumn.Busy;
                }
            }
            return columns;
        }
    }
}
