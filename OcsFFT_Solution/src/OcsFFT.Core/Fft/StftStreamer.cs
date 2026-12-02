// =====================================================================
// ENF OcsFFT — Core / Fft / StftStreamer.cs
// ---------------------------------------------------------------------------
// Stage 5.7: the STREAMING variant of the STFT engine — the live waterfall's
// core. Same FFTA scheduler semantics as StftAnalyzer.Analyze (frame k
// covers [k·hop, k·hop+N)), same per-frame numerics (window -> real FFT ->
// single-sided CG-compensated PEAK amplitudes -> dB, −240 floor), so a
// streamed spectrogram matches the batch one for ordinary finite arithmetic
// — the self-test asserts exact equality, chunking however samples arrive.
// Overflowed/non-finite magnitudes follow the explicit diagnostic below;
// parity with the batch analyzer is not asserted for that exceptional range.
//
// Buffering: a fixed N-sample staging buffer. Feed() fills it, computes a
// frame whenever it holds >= N samples, then drops exactly `hop` samples
// from the front. Invariant after every Feed: fewer than N samples staged
// (nothing is fabricated, nothing dropped). Verified against the batch
// scheduler by an independent Python mirror over 200 randomized
// (N, hop, length, chunking) trials before this file was written.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Threading;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>
    /// Stateful STFT engine for live streams. Create with the analysis
    /// parameters, then Feed() sample chunks; each call returns the dB rows
    /// that became ready (possibly none — an honest pause, like every
    /// ISampleSource in this app). Rows use the app-wide amplitude
    /// convention; row i of a Feed result is GLOBAL frame
    /// (FramesEmitted − rows.Count + i), i.e. its window starts at that
    /// frame index × hop samples. Feed, Gap, SkipGap and Reset are exclusive;
    /// concurrent or callback-reentrant operations are rejected. A callback
    /// exception may follow delivery of earlier rows and partial consumption:
    /// discard the instance or Reset it before any further feed/gap. Input and
    /// row buffers must be distinct; callers must not mutate input during Feed.
    /// Invalid arguments and position overflow are rejected before state changes.
    /// </summary>
    public sealed class StftStreamer
    {
        private readonly int _n;
        private readonly int _hop;
        // R282k: _cg moved into the WindowSet holder (one volatile swap:
        // coefficients + coherent gain travel together).
        // R282h: no longer readonly — the tick turns LIVE (his verdict:
        // the remove-DC state had to survive a whole stop/start cycle to
        // change anything). Volatile: the Feed runs on a worker while the
        // toggle lands on the UI thread.
        private volatile bool _removeDc;   // R240: FFTA cfg.removeDc
        private readonly bool _computePhase;   // R241: FFTA cfg.computePhase
        private double[] _lastPhase;            // R241: the newest frame's phase
        // R282k: the window coefficients + their coherent gain travel as
        // ONE volatile reference — a live swap (UpdateWindow) replaces the
        // whole set atomically, so a frame in flight on the worker uses
        // either the old set or the new one, never a mix. (A volatile
        // double field is forbidden by the repo's CS0677 law; the holder
        // is the clean shape.)
        private volatile WindowSet _windowSet;
        private readonly double[] _buf;
        private int _bufCount;
        // Feed/Gap/Reset are single-owner operations. A failed in-flight feed
        // may already have delivered rows and advanced the grid: retire it
        // until Reset rather than let callers mistake a partial feed for a retry.
        private int _inOperation;
        private bool _faulted;

        private void EnterOperation(bool allowFaulted)
        {
            if (Interlocked.CompareExchange(ref _inOperation, 1, 0) != 0)
                throw new InvalidOperationException("STFT stream is already in use (including from a frame callback).");
            if (_faulted && !allowFaulted)
            {
                Volatile.Write(ref _inOperation, 0);
                throw new InvalidOperationException("STFT stream faulted during a feed; Reset is required.");
            }
        }
        private void LeaveOperation() { Volatile.Write(ref _inOperation, 0); }
        private static void ValidateInput(double[] samples, int offset, int count)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (offset < 0 || count < 0 || offset > samples.Length || count > samples.Length - offset)
                throw new ArgumentOutOfRangeException("count");
        }
        private void ValidateAdvance(int count)
        {
            if (SamplesConsumed > long.MaxValue - count)
                throw new OverflowException("STFT sample position exceeds Int64 range.");
        }

        /// <summary>GPT-F07 (the external audit's STFT grid item): the
        /// ABSOLUTE GRID FRONT — after a gap, the position the staging must
        /// reach before a frame is built (the first grid slot at/after the
        /// hole's end). Feed CONSUMES-but-discards the post-gap samples that
        /// fall before it (they belong to blanked partial frames): a frame
        /// is built only from the exact global aligned start. THE INVARIANT
        /// the whole streamer now carries:
        /// FramesEmitted*hop == Max(SamplesConsumed, _gridSkipUntil) - _bufCount
        /// — the frame index IS the grid position, before and after every
        /// hole.</summary>
        private long _gridSkipUntil;
        private readonly double[] _re;
        private readonly double[] _im;
        // P2-11: the packed real transform's own buffers — the windowed
        // REAL frame (the packed input) and the N/2 packing scratch. All
        // instance-owned, allocated once in the ctor: the packed path
        // allocates nothing per frame (the F-10 sink law survives).
        private readonly double[] _frame;
        private readonly double[] _zr;
        private readonly double[] _zi;

        /// <summary>FFT size N (power of two, >= 8).</summary>
        public int FftSize { get { return _n; } }
        /// <summary>Hop in samples (1..N).</summary>
        public int Hop { get { return _hop; } }
        /// <summary>One-sided bins per frame (N/2 + 1).</summary>
        public int Bins { get { return _n / 2 + 1; } }
        /// <summary>Total frames emitted since construction/Reset.</summary>
        public long FramesEmitted { get; private set; }

        /// <summary>R282h (his live verdict): the per-frame remove-DC,
        /// LIVE — settable any moment; the very next frame obeys it. (The
        /// frame GRID — N, hop, window — still owns its shape and needs a
        /// restart; this flag is per-frame data prep, safe to turn.)</summary>
        public bool RemoveDcPerFrame
        {
            get { return _removeDc; }
            set { _removeDc = value; }
        }

        /// <summary>R241: the newest frame's PHASE (rad; null when
        /// computePhase is off) — FFTA's STFT_GetSpectrum phase half.</summary>
        /// <summary>Total samples consumed since construction/Reset.</summary>
        public long SamplesConsumed { get; private set; }

        /// <summary>F-10 (the audit's allocation item): the allocation
        /// census — the CROSSING rows allocated for callers on the LIST
        /// law (Feed/Gap) since construction. The sink law (FeedFrames)
        /// allocates none. bytes = RowsAllocated * Bins * 8; the live
        /// run's stop names the number (the audit's own measure-first
        /// step).</summary>
        public long RowsAllocated { get; private set; }

        /// <summary>
        /// Create a streamer. Throws the same ArgumentExceptions as
        /// StftAnalyzer.Analyze for an invalid window/hop.
        /// </summary>
        public StftStreamer(int fftSize, int hop, WindowKind window, double sampleRateHz)
            : this(fftSize, hop, window, sampleRateHz, null, false)
        {
        }

        /// <summary>R240: the full streamer — parametric windows + the
        /// per-frame removeDc option (FFTA cfg.removeDc).</summary>
        public StftStreamer(int fftSize, int hop, WindowKind window, double sampleRateHz,
                            WindowParams windowParams, bool removeDcPerFrame)
            : this(fftSize, hop, window, sampleRateHz, windowParams, removeDcPerFrame, false, null)
        {
        }

        /// <summary>R241: the COMPLETE streamer — FFTA's cfg.computePhase
        /// (the last frame's phase rides LastPhase) and cfg.customWindow
        /// (a caller-supplied window that overrides the named one).</summary>
        public StftStreamer(int fftSize, int hop, WindowKind window, double sampleRateHz,
                            WindowParams windowParams, bool removeDcPerFrame,
                            bool computePhase, double[] customWindow)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (fftSize < 8 || !FftEngine.IsPowerOfTwo(fftSize))
            {
                throw new ArgumentException("STFT window length must be a power of two >= 8, got " + fftSize + ".");
            }
            if (hop < 1 || hop > fftSize)
            {
                throw new ArgumentException("STFT hop must be in 1.." + fftSize + " samples, got " + hop + ".");
            }
            _n = fftSize;
            _hop = hop;
            _removeDc = removeDcPerFrame;
            _computePhase = computePhase;
            if (customWindow != null)
            {
                // The custom window's coherent gain is its numeric mean
                // (the calibrated-amplitude law must survive the override).
                // GPT-F11: the mean now comes from the ONE shared validator
                // (WindowFunctions.ValidateCustomWindow — the batch
                // analyzer's own boundary): a non-finite coefficient or a
                // ~0/non-positive gain never reaches the dB loop, where it
                // used to turn every cell into the DISPLAY FLOOR (an error
                // masquerading as a very weak signal).
                if (customWindow.Length < fftSize)
                    throw new ArgumentException("The custom window must hold fftSize samples.");
                var custom = new double[fftSize];
                Array.Copy(customWindow, custom, fftSize);
                // Validate the owned coefficients, not the caller's array:
                // the gain and FFT must use the very same snapshot.
                _windowSet = new WindowSet(custom, WindowFunctions.ValidateCustomWindow(custom, fftSize));
            }
            else
            {
                _windowSet = BuildWindowSet(window, fftSize, windowParams);
            }
            _buf = new double[fftSize];
            _frame = new double[fftSize];
            _re = new double[fftSize / 2 + 1];
            _im = new double[fftSize / 2 + 1];
            _zr = new double[fftSize / 2];
            _zi = new double[fftSize / 2];
        }

        // GPT-F11 (the report's never-silent ask): the invalid-amplitude
        // counter — a cell whose amplitude came out NaN/+Inf displays the
        // floor but is COUNTED here (the diagnostics read it; the validator
        // above stops the window classes at the boundary, so a positive
        // count names the DATA itself as non-finite).
        private long _invalidAmplitudeCells;
        private long _nonFiniteFrames;   // R91 (S16-06): frames whose windowed values are non-finite
        private long _fastForwardedFrames;   // R92 (S16-04): frames the budget skipped (the grid advanced, the FFT never ran)

        /// <summary>GPT-F11: how many cells produced a non-finite amplitude
        /// (NaN/+Inf samples in the stream — the window classes are
        /// rejected at the boundary, so this counts the data's own
        /// fault). Never silent: the cells display the floor, the counter
        /// names them.</summary>
        public long InvalidAmplitudeCells
        {
            get { return _invalidAmplitudeCells; }
        }

        /// <summary>R91 (S16-06, his V2 report): how many FRAMES carried a
        /// non-finite sample (or a NaN mean under removeDc — one bad
        /// sample poisons the whole frame's windowed values). Such a
        /// frame is a BROKEN frame, not silence: its row is the HOLE row
        /// (all NaN, the Gap rendering) and the FFT is skipped. The
        /// cell-level class (finite samples, a non-finite AMPLITUDE from
        /// an overflow in mag^2) keeps its own counter — the two classes
        /// never merge.</summary>
        public long NonFiniteFrames
        {
            get { return _nonFiniteFrames; }
        }

        /// <summary>R92 (S16-04, his V2 report): how many frames a
        /// budgeted feed FAST-FORWARDED — their samples passed through
        /// WITHOUT the FFT (the display ring would have evicted them
        /// unseen; the axis still advanced the full distance, so the
        /// skip is a display-budget decision, never data loss — the
        /// ring-wrap class keeps its own dropped accounting). Never
        /// silent: the counter names every frame the grid moved past
        /// without computing. Reset with the run.</summary>
        public long FastForwardedFrames
        {
            get { return _fastForwardedFrames; }
        }

        /// <summary>The window coefficients and their coherent gain —
        /// one immutable set, swapped by reference (see _windowSet).</summary>
        private sealed class WindowSet
        {
            public readonly double[] Coefficients;
            public readonly double CoherentGain;

            public WindowSet(double[] coefficients, double coherentGain)
            {
                Coefficients = coefficients;
                CoherentGain = coherentGain;
            }
        }

        private static WindowSet BuildWindowSet(WindowKind window, int fftSize, WindowParams windowParams)
        {
            double cg = WindowFunctions.CoherentGain(window, fftSize, windowParams);
            var coefficients = new double[fftSize];
            WindowParams clampedParams = null;
            if (windowParams != null)
            {
                clampedParams = new WindowParams { KaiserBeta = windowParams.KaiserBeta, GaussianSigma = windowParams.GaussianSigma };
                clampedParams.Clamp();
            }
            for (int i = 0; i < fftSize; i++)
            {
                coefficients[i] = WindowFunctions.Value(window, i, fftSize, clampedParams);
            }
            return new WindowSet(coefficients, cg);
        }

        /// <summary>R282k (his verdict: «مقدار آلفا و بتا به صورت
        /// ریل تایم در پنل STFT آپدیت نمیشم» — a stop/start cycle was
        /// the only way a typed β/σ ever reached the waterfall): swap the
        /// window COEFFICIENTS live. The frame GRID (N, hop) keeps its
        /// shape — only the shaping changes, so the very NEXT frame is
        /// windowed with the new numbers (the swap is one volatile
        /// reference write; a frame in flight on the worker completes on
        /// the old set, whole). Returns true when the coefficients
        /// actually changed (a no-op re-type of the same number swaps
        /// nothing and says so).</summary>
        public bool UpdateWindow(WindowKind window, WindowParams windowParams)
        {
            WindowSet fresh = BuildWindowSet(window, _n, windowParams);
            WindowSet current = _windowSet;
            if (current != null)
            {
                bool same = current.CoherentGain == fresh.CoherentGain;
                for (int i = 0; same && i < _n; i++)
                {
                    if (current.Coefficients[i] != fresh.Coefficients[i]) same = false;
                }
                if (same) return false;
            }
            _windowSet = fresh;
            return true;
        }

        /// <summary>
        /// Feed samples (any chunk size). Returns the dB rows that became
        /// ready, oldest first. Row i of the returned list is global frame
        /// (FramesEmitted − Count + i) — its window starts at that frame
        /// index × hop samples into the stream.
        /// </summary>
        public List<double[]> Feed(double[] samples, int offset, int count)
        {
            ValidateInput(samples, offset, count);
            EnterOperation(false);
            try
            {
                ValidateAdvance(count);
                try
                {
                    var rows = new List<double[]>();
                    FeedCore(samples, offset, count, rows, null, null);
                    return rows;
                }
                catch { _faulted = true; throw; }
            }
            finally { LeaveOperation(); }
        }

        /// <summary>R92 (S16-04, his V2 report — the live worker's frame
        /// budget): the BUDGETED feed. The live worker computed EVERY
        /// frame of a repaid backlog — at 1 MS/s, N=4096, hop=N/8 that
        /// is ~1953 frames/s x 16 KB of row = ~32 MB/s of allocation
        /// and ~1953 FFT/s — even though the display ring keeps only
        /// the last `capacity` frames (300..4800) and evicts the rest
        /// with RemoveAt(0) UNSEEN (at N=256/hop=32 a 100 ms tick
        /// brings 3125 frames into a 300-deep ring: 90% of the FFTs
        /// burned for rows that never survive a render). THE LAW (his
        /// own fix): at most maxFrames frames are BUILT per call; when
        /// the staged + incoming samples would produce more, the
        /// EXCESS OLDEST frames are FAST-FORWARDED — their samples
        /// pass through WITHOUT the FFT (Gap-like: the grid front
        /// advances the full distance, FastForwardedFrames names the
        /// skip, no row is allocated) and only the newest frames are
        /// computed. The fast-forward rides Gap's own machinery: the
        /// staged samples below the new front die (a frame is never
        /// built across a skip) and the incoming head below the front
        /// is consumed by the alignment discard (_gridSkipUntil) — the
        /// next computed frame is the TRUE global frame at its TRUE
        /// window position; the axis law (FramesEmitted x hop == the
        /// next frame's start) never bends. When the backlog fits the
        /// budget the call is BIT-IDENTICAL to Feed (the steady state
        /// never skips); every skipped sample is still consumed (a
        /// display-budget decision, never data loss — the ring-wrap
        /// class keeps its own dropped accounting). maxFrames == 0 is
        /// the pure fast-forward; a negative budget refuses by
        /// name.</summary>
        public List<double[]> Feed(double[] samples, int offset, int count, int maxFrames)
        {
            ValidateInput(samples, offset, count);
            if (maxFrames < 0)
                throw new ArgumentException("The frame budget cannot be negative (S16-04), got " + maxFrames + ".");
            EnterOperation(false);
            try
            {
                ValidateAdvance(count);
                try
                {
                    FastForwardForBudget(count, maxFrames);
                    var rows = new List<double[]>();
                    FeedCore(samples, offset, count, rows, null, null);
                    return rows;
                }
                catch { _faulted = true; throw; }
            }
            finally { LeaveOperation(); }
        }

        private void FastForwardForBudget(int count, int maxFrames)
        {
            long discardPending = _gridSkipUntil - SamplesConsumed;
            if (discardPending < 0) discardPending = 0;
            long effectiveIncoming = count - Math.Min(count, discardPending);
            long totalStaged = _bufCount + effectiveIncoming;
            long producible = totalStaged >= _n ? (totalStaged - _n) / _hop + 1 : 0;
            if (producible > maxFrames) FastForwardCore(producible - maxFrames);
        }

        /// <summary>R92 (S16-04): the budget's skip — advance the grid
        /// front over `frames` frames WITHOUT computing them (their
        /// samples pass through; the ring would have evicted them
        /// unseen anyway). The staged samples below the new front die
        /// (exactly Gap's staged law — a frame is never built across a
        /// skip); the incoming head below the front is consumed by the
        /// alignment discard on the next FeedCore (the _gridSkipUntil
        /// law — zero new mechanics); the counter names every skipped
        /// frame (the never-silent law: the axis moved, the FFT did
        /// not). The grid never moves backward and the next computed
        /// frame is the true global frame at its true window
        /// position.</summary>
        private void FastForwardCore(long frames)
        {
            if (frames <= 0) return;
            long skipSamples = frames * _hop;
            if (_bufCount > skipSamples)
            {
                int skip = (int)skipSamples;   // <= _bufCount < N: always in range
                Array.Copy(_buf, skip, _buf, 0, _bufCount - skip);
                _bufCount -= skip;
            }
            else
            {
                _bufCount = 0;
            }
            FramesEmitted += frames;
            long front = FramesEmitted * _hop;
            if (front > _gridSkipUntil) _gridSkipUntil = front;
            _fastForwardedFrames += frames;
        }

        /// <summary>F-10 (the audit's allocation item): the FRAME-SINK
        /// law — ZERO streamer allocations in the steady state. The
        /// caller owns the row buffer (exactly Bins long, REUSED every
        /// frame); frameSink fires once per frame with (row, the GLOBAL
        /// frame index — the same grid the batch analyzer labels: frame
        /// k covers [k·hop, k·hop+N)). THE OWNERSHIP CONTRACT: the row is
        /// the working buffer — valid only INSIDE the callback; a
        /// consumer that keeps a row must COPY it. (The live UI path
        /// stays on the LIST law: its rows cross threads, they ARE the
        /// payload — named by the census, never silently pooled before
        /// the UI consumes them.) Returns the frames emitted this
        /// call.</summary>
        public int FeedFrames(double[] samples, int offset, int count,
                              double[] rowBuffer, Action<double[], long> frameSink)
        {
            ValidateSinkInput(samples, offset, count, rowBuffer, frameSink);
            EnterOperation(false);
            try
            {
                ValidateAdvance(count);
                try
                {
                    long before = FramesEmitted;
                    FeedCore(samples, offset, count, null, rowBuffer, frameSink);
                    return (int)(FramesEmitted - before);
                }
                catch { _faulted = true; throw; }
            }
            finally { LeaveOperation(); }
        }

        /// <summary>Budget-bounded frame-sink feed. If the sink throws, some
        /// rows may already have escaped and this instance must be Reset or
        /// discarded before reuse. Callbacks must not re-enter the streamer.</summary>
        public int FeedFrames(double[] samples, int offset, int count, int maxFrames,
                              double[] rowBuffer, Action<double[], long> frameSink)
        {
            ValidateSinkInput(samples, offset, count, rowBuffer, frameSink);
            if (maxFrames < 0)
                throw new ArgumentException("The frame budget cannot be negative (S16-04), got " + maxFrames + ".");
            EnterOperation(false);
            try
            {
                ValidateAdvance(count);
                try
                {
                    FastForwardForBudget(count, maxFrames);
                    long before = FramesEmitted;
                    FeedCore(samples, offset, count, null, rowBuffer, frameSink);
                    return (int)(FramesEmitted - before);
                }
                catch { _faulted = true; throw; }
            }
            finally { LeaveOperation(); }
        }

        private void ValidateSinkInput(double[] samples, int offset, int count,
                                       double[] rowBuffer, Action<double[], long> frameSink)
        {
            ValidateInput(samples, offset, count);
            if (rowBuffer == null) throw new ArgumentNullException("rowBuffer");
            // A generated row overwrites its buffer while FeedCore may still
            // need unread samples from this same chunk.
            if (object.ReferenceEquals(samples, rowBuffer))
                throw new ArgumentException("STFT row buffer must not alias the input samples.", "rowBuffer");
            if (frameSink == null) throw new ArgumentNullException("frameSink");
            if (rowBuffer.Length != Bins)
                throw new ArgumentException("The row buffer must hold exactly N/2+1 bins ("
                    + Bins + "), got " + rowBuffer.Length + ".");
        }

        /// <summary>F-10: the ONE frame loop both laws ride (bit-identical
        /// by construction — there is no second copy of the numerics).
        /// rows != null = the LIST law (a fresh row per frame, counted by
        /// the census); rowBuffer != null = the SINK law (the caller's
        /// buffer, reused — zero allocations).</summary>
        private void FeedCore(double[] samples, int offset, int count,
                              List<double[]> rows, double[] rowBuffer,
                              Action<double[], long> frameSink)
        {
            int taken = 0;
            // GPT-F07: the ALIGNMENT DISCARD — after a gap the grid front
            // sits ahead of the arrival data; the samples below it belong
            // to blanked partial frames (their window would sit before the
            // grid or span the hole). Consumed, never staged — a frame is
            // built only from the exact global aligned start.
            if (_gridSkipUntil > SamplesConsumed)
            {
                long pending = _gridSkipUntil - SamplesConsumed;
                if (pending > count) pending = count;
                taken = (int)pending;
            }
            SamplesConsumed += count;
            while (true)
            {
                int need = _n - _bufCount;
                if (need > 0 && taken < count)
                {
                    int take = Math.Min(need, count - taken);
                    Array.Copy(samples, offset + taken, _buf, _bufCount, take);
                    _bufCount += take;
                    taken += take;
                }
                if (_bufCount < _n) break;   // honest pause: not enough for a frame

                // One frame — the exact batch numerics (bit-identical rows).
                // R240: the per-frame DC removal happens BEFORE the window,
                // exactly like the block analyzer (the mean is computed ONCE
                // per frame, never inside the multiply loop).
                double frameMean = 0;
                if (_removeDc)
                {
                    for (int q = 0; q < _n; q++) frameMean += _buf[q];
                    frameMean /= _n;
                }
                WindowSet windowSet = _windowSet;   // R282k: one read — a live swap lands between frames, whole
                // P2-11: the frame is REAL by construction — it rides the
                // packed core (FftEngine.RealForward) at ~1.65-1.76x fewer
                // multiplies; the work buffers are the instance's own, so
                // the F-10 sink law's zero-allocation steady state
                // survives. The old complex Forward with im=0 burned half
                // its butterflies on zeros (the audit's P2-11 item).
                bool nonFiniteFrame = false;   // R91 (S16-06): the fused detection — zero extra passes
                for (int i = 0; i < _n; i++)
                {
                    double v = (_buf[i] - frameMean) * windowSet.Coefficients[i];
                    _frame[i] = v;
                    if (double.IsNaN(v) || double.IsInfinity(v)) nonFiniteFrame = true;
                }
                if (nonFiniteFrame)
                {
                    // R91 (S16-06): a frame whose windowed values are
                    // non-finite is BROKEN, not silent — the old shape's
                    // dB loop floored every cell (amp > 0 is false for
                    // NaN) and corrupt data read as a real quiet signal.
                    // THE LAW: the row is the HOLE row (all NaN — the
                    // same rendering as Gap's blanks), the frame-level
                    // counter names the class, the FFT is SKIPPED
                    // (nothing worth transforming), and the hop
                    // bookkeeping is EXACTLY a clean frame's (the next
                    // frame is clean, the axis never shifts).
                    int binsNf = Bins;
                    double[] rowNf;
                    if (rows != null)
                    {
                        rowNf = new double[binsNf];
                        RowsAllocated++;
                    }
                    else
                    {
                        rowNf = rowBuffer;
                    }
                    for (int k = 0; k < binsNf; k++) rowNf[k] = double.NaN;
                    if (rows != null)
                    {
                        rows.Add(rowNf);
                    }
                    else if (frameSink != null)
                    {
                        frameSink(rowNf, FramesEmitted);
                    }
                    _nonFiniteFrames++;
                    FramesEmitted++;
                    int keepNf = _bufCount - _hop;
                    if (keepNf > 0) Array.Copy(_buf, _hop, _buf, 0, keepNf);
                    _bufCount = keepNf;
                    continue;
                }
                FftEngine.RealForward(_frame, _re, _im, _zr, _zi);

                int bins = Bins;
                // F-10: the row law — the LIST law allocates the crossing
                // row (counted by the census); the SINK law reuses the
                // caller's buffer, zero allocations.
                double[] row;
                if (rows != null)
                {
                    row = new double[bins];
                    RowsAllocated++;
                }
                else
                {
                    row = rowBuffer;
                }
                if (_computePhase)
                {
                    if (_lastPhase == null || _lastPhase.Length != bins) _lastPhase = new double[bins];
                    for (int k = 0; k < bins; k++) _lastPhase[k] = Math.Atan2(_im[k], _re[k]);
                }
                for (int k = 0; k < bins; k++)
                {
                    double mag = Math.Sqrt(_re[k] * _re[k] + _im[k] * _im[k]);
                    double scale = (k == 0 || k == bins - 1) ? 1.0 / _n : 2.0 / _n;
                    double amp = mag * scale / windowSet.CoherentGain;
                    double db;
                    if (double.IsNaN(amp) || double.IsInfinity(amp))
                    {
                        // Infinity is positive too, so check finiteness before
                        // the positive-amplitude branch. Finite input can
                        // still overflow during the FFT or magnitude square.
                        db = SpectrumAnalyzer.DbFloor;
                        _invalidAmplitudeCells++;
                    }
                    else if (amp > 0)
                    {
                        db = 20.0 * Math.Log10(amp);
                        if (db < SpectrumAnalyzer.DbFloor) db = SpectrumAnalyzer.DbFloor;
                    }
                    else
                    {
                        db = SpectrumAnalyzer.DbFloor;
                    }
                    row[k] = db;
                }
                if (rows != null)
                {
                    rows.Add(row);
                }
                else if (frameSink != null)
                {
                    frameSink(row, FramesEmitted);   // the global frame index, delivered before the counter moves
                }
                FramesEmitted++;

                // Drop exactly hop samples (the scheduler's overlap rule).
                int keep = _bufCount - _hop;
                if (keep > 0) Array.Copy(_buf, _hop, _buf, 0, keep);
                _bufCount = keep;
            }
            // F-10b: this was `return rows;` — the tail of the OLD Feed body,
            // left behind when the loop became the shared void FeedCore (the
            // user's compiler caught it: CS0127, a value on a void return).
        }

        /// <summary>E-2 (the audit's P1-3) + GPT-F07 (the external audit's
        /// STFT grid item): a HOLE in the stream — the samples
        /// [cursor, cursor+dropped) never arrived (the tap ring wrapped
        /// past them, or the wire lost them — the F-01 honest axis). The
        /// staged half-frame is PRE-hole data: keeping it would sew the
        /// post-gap frames onto the pre-hole tail (exactly the seam the
        /// scope's staging ledger bans). THE LAWS: (1) the staged samples
        /// are dropped — a frame is never built across a hole; (2) THE
        /// ABSOLUTE GRID (GPT-F07): the next valid frame starts at the
        /// FIRST GRID SLOT at/after the hole's end —
        /// nextStart = ceil(gapEnd/hop)*hop — and the frame index IS the
        /// grid: FramesEmitted*hop == the next frame's start, always. The
        /// old law advanced the index by dropped/hop alone, which is only
        /// right when the staging front sits exactly on a grid line: the
        /// staged overlap (up to N-hop samples) and the sub-hop residue
        /// were lost, and the post-gap frames restarted at the ARRIVAL
        /// point under the old index math — the time axis lied by up to
        /// ceil((N-1+dropped)/hop)-floor(dropped/hop) frames (the report's
        /// 4096/512 example: EIGHT frames). Every slot from the old front
        /// to nextStart is BLANK (double.NaN = "no data", never a
        /// fabricated silence) — a hole of even ONE sample kills the frame
        /// whose window covers it; (3) at most BlankRowCap PHYSICAL rows
        /// are materialized (the newest of the range) while the FRAME INDEX
        /// advances the FULL distance — the axis stays honest even when
        /// rows are capped; (4) Feed discards the post-gap samples below
        /// nextStart (the _gridSkipUntil law) — a frame is built only from
        /// the exact global aligned start. THE INVARIANT after every Gap:
        /// FramesEmitted*hop == Max(SamplesConsumed, _gridSkipUntil).
        /// Returns the blank rows, oldest first; row i is global frame
        /// (FramesEmitted - Count + i).</summary>
        public List<double[]> Gap(long dropped)
        {
            EnterOperation(false);
            try
            {
                var rows = new List<double[]>();
                // SkipGapCore checks overflow before changing state.
                long blankFrames = SkipGapCore(dropped);
                if (blankFrames <= 0) return rows;
                try
                {
                    long materialized = Math.Min(blankFrames, BlankRowCap);
                    int bins = Bins;
                    for (long i = 0; i < materialized; i++)
                    {
                        var row = new double[bins];
                        for (int k = 0; k < bins; k++) row[k] = double.NaN;
                        rows.Add(row);
                    }
                    return rows;
                }
                catch { _faulted = true; throw; }
            }
            finally { LeaveOperation(); }
        }

        /// <summary>Advance grid state across a gap without materializing
        /// blank row arrays. Returns how many blank frames the gap spanned.</summary>
        public long SkipGap(long dropped)
        {
            EnterOperation(false);
            try { return SkipGapCore(dropped); }
            finally { LeaveOperation(); }
        }

        private long SkipGapCore(long dropped)
        {
            if (dropped <= 0) return 0;
            if (SamplesConsumed > long.MaxValue - dropped)
                throw new OverflowException("STFT gap end exceeds Int64 range.");
            long gapEnd = SamplesConsumed + dropped;
            long rem = gapEnd % _hop;
            long adjustment = rem == 0 ? 0 : _hop - rem;
            if (gapEnd > long.MaxValue - adjustment)
                throw new OverflowException("STFT aligned gap end exceeds Int64 range.");
            long nextStart = gapEnd + adjustment;
            long gridFront = FramesEmitted * _hop;
            if (nextStart < gridFront) nextStart = gridFront;
            long blankFrames = nextStart / _hop - FramesEmitted;
            _bufCount = 0;
            SamplesConsumed = gapEnd;
            _gridSkipUntil = nextStart;
            FramesEmitted = nextStart / _hop;
            return blankFrames;
        }

        /// <summary>E-2: the physical cap on Gap's materialized blank
        /// rows (the AXIS advance is never capped — only the
        /// allocation).</summary>
        public const int BlankRowCap = 4096;

        /// <summary>Forget the staged samples and counters (a fresh stream).</summary>
        public void Reset()
        {
            EnterOperation(true);
            try
            {
                _bufCount = 0;
                _gridSkipUntil = 0;
                FramesEmitted = 0;
                SamplesConsumed = 0;
                _nonFiniteFrames = 0;
                _fastForwardedFrames = 0;
                _invalidAmplitudeCells = 0;
                _lastPhase = null;
                _faulted = false;
            }
            finally { LeaveOperation(); }
        }
    }
}
