// =====================================================================
// ENF OcsFFT — Core / Fft / StftAnalyzer.cs
// ---------------------------------------------------------------------------
// Short-Time Fourier Transform — the C# mirror of FFTA's STFT engine
// (libs/FFT_lib/src/ffta_stft.c), block variant for static spectrograms.
//
// FFTA-aligned semantics:
//   * frame k covers samples [k·hop, k·hop + N) — the classic scheduler
//     (first frame once N samples have arrived, then one every hop), so
//     the frame count is 1 + floor((L - N) / hop) with automatic overlap
//     (hop = N/2 -> 50%). FFTA used to phrase this as
//     "(samplesBuffered - N) % hop == 0"; R691 m-4 replaced that modulus
//     with a countdown because the 32-bit counter wrapped after 24.85 h
//     at 48 kHz, costing a frame and shifting the cadence permanently.
//     The cadence is unchanged — verified identical over 275 geometries
//     — so this block engine, which never streams, is unaffected;
//   * hop is valid in 1..N; N must be a power of two >= 8;
//   * per frame: window -> real FFT -> single-sided CG-compensated PEAK
//     amplitudes (the app-wide convention of SpectrumAnalyzer) -> dB with
//     the documented -240 floor. FFTA stores raw magnitudes and converts
//     with a user reference (STFT_MagToDb); the amplitude convention here
//     is the equivalent calibrated form (ref = N·CG/2 per bin);
//   * no DC removal by default (DC is displayed, never silently removed —
//     same honest-metrology rule as the analyzer).
//
// The native bridge (stage 5.3) verifies the underlying FFT against the
// same library; this engine is the host display path for the spectrogram.
// =====================================================================

using System;
using System.Threading;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>Result of one STFT analysis (a static spectrogram).</summary>
    public sealed class StftResult
    {
        /// <summary>FFT size N (power of two).</summary>
        public int FftSize;
        /// <summary>Hop in samples (1..N).</summary>
        public int Hop;
        /// <summary>Number of frames (rows of the spectrogram).</summary>
        public int FrameCount;
        /// <summary>One-sided bins per frame (N/2 + 1).</summary>
        public int Bins;
        /// <summary>Sample rate in Hz.</summary>
        public double SampleRateHz;
        /// <summary>Window used for every frame.</summary>
        public WindowKind Window;
        /// <summary>Bin resolution fs/N.</summary>
        public double BinWidthHz;
        /// <summary>Time between frame starts (hop / fs).</summary>
        public double HopSeconds;
        /// <summary>Window length in seconds (N / fs).</summary>
        public double WindowSeconds;
        /// <summary>dB spectrogram: [frame][bin], floored at -240.</summary>
        public double[][] Db;
        /// <summary>GPT-F11: how many cells produced a non-finite amplitude
        /// (NaN/+Inf in the samples — the window classes are rejected at
        /// the boundary). The cells display the floor, the counter names
        /// them: an error never masquerades as a very weak signal.</summary>
        public long InvalidAmplitudeCells;
        /// <summary>R91 (S16-06): how many FRAMES carried a non-finite
        /// sample (or a NaN mean under removeDc) — the HOLE rows, never
        /// silent floor cells.</summary>
        public long NonFiniteFrames;
        /// <summary>P2-9 (the audit's frame-label item): the start time of
        /// each frame's DRAWN CELL — (k·hop + (N−hop)/2)/fs. The cell
        /// [t, t + hop/fs) is centered on its window's center (the
        /// window itself spans [k·hop, k·hop + N) — its midline is the
        /// cell's midline; scipy's segment-center convention). The old law
        /// labeled the WINDOW's start: the data sat N/2 after its label and
        /// an onset read early by up to (N − hop). N == hop: the offset is
        /// zero and every label is bit-identical to the old law.</summary>
        public double[] FrameStartSeconds;
        /// <summary>Strongest dB value in the spectrogram (color-scale ceiling reference).</summary>
        public double MaxDb;
        /// <summary>R241: the per-frame PHASE rows (atan2, rad) — null when
        /// computePhase is off (FFTA cfg.computePhase; the phase costs an
        /// atan2 per bin per frame, so it is optional).</summary>
        public double[][] Phase;
    }

    /// <summary>R84 (S16-02, his V2 line-by-line report): the BOUNDED
    /// static spectrogram. The old law materialized the WHOLE frames x
    /// bins grid (~1.6 GB of rows for a 100M-sample capture at
    /// N=4096/hop=N/4) and the view copied it AGAIN into the display
    /// matrix — OOM or a multi-minute freeze on the UI thread. THIS
    /// result carries ONE display matrix Z[bins, columns]: the frame
    /// rows ride the streamer's sink law (one reused row buffer)
    /// straight into it, max-pooled, and the full grid NEVER exists —
    /// not even transiently. When the frames fit, Columns == FrameCount
    /// and Z IS the matrix (the identity: every existing golden keeps
    /// passing untouched, and ColumnSeconds is HopSeconds BIT-EXACT —
    /// the axis does not move by one ulp). FrameCount always carries
    /// the TRUE count: pooling shapes the DISPLAY, never the axis or
    /// the duration (the honest-duration law).</summary>
    public sealed class PooledStft
    {
        /// <summary>FFT size N (power of two).</summary>
        public int FftSize;
        /// <summary>Hop in samples (1..N).</summary>
        public int Hop;
        /// <summary>One-sided bins per frame (N/2 + 1).</summary>
        public int Bins;
        /// <summary>The TRUE frame count — 1 + (L − N)/hop, pooled or
        /// not. The axis span and the duration ride THIS number.</summary>
        public long FrameCount;
        /// <summary>The display columns — == FrameCount when the frames
        /// fit (identity); at most MaxPooledColumns otherwise, each
        /// column the MAX over its block of frames (peaks kept).</summary>
        public int Columns;
        /// <summary>Sample rate in Hz.</summary>
        public double SampleRateHz;
        /// <summary>Bin resolution fs/N.</summary>
        public double BinWidthHz;
        /// <summary>Time between frame starts (hop / fs).</summary>
        public double HopSeconds;
        /// <summary>Window length in seconds (N / fs).</summary>
        public double WindowSeconds;
        /// <summary>Window used for every frame.</summary>
        public WindowKind Window;
        /// <summary>THE ONE display matrix [bin, column], max-pooled
        /// when Columns &lt; FrameCount (peaks kept — his own words).
        /// Bounded: Bins x Columns &lt;= PooledCellBudget.</summary>
        public double[,] Z;
        /// <summary>Strongest dB value in the spectrogram (the max of
        /// maxes — pooling never loses the peak).</summary>
        public double MaxDb;
        /// <summary>GPT-F11's law rides the pooled path too: how many
        /// cells produced a non-finite amplitude — counted, never
        /// silently floored.</summary>
        public long InvalidAmplitudeCells;
        /// <summary>R91 (S16-06): frames whose windowed values were
        /// non-finite — counted across the streamer boundary (the hole
        /// rows; a poisoned frame never lifts a pooled cell, so the
        /// counter is the honest name for a blank band).</summary>
        public long NonFiniteFrames;
        /// <summary>P2-9: the first drawn cell's left edge —
        /// (N − hop)/(2·fs). The renderer AND the marker readout read
        /// this ONE number (the readout always inverts the cell the
        /// renderer drew).</summary>
        public double CellOffsetSeconds;
        /// <summary>The drawn column's width — HopSeconds BIT-EXACT at
        /// identity; FrameCount·HopSeconds/Columns when pooled, so
        /// Columns·ColumnSeconds spans the TRUE duration (the span
        /// stays exact under pooling).</summary>
        public double ColumnSeconds;
        /// <summary>True when the display was max-pooled (Columns &lt;
        /// FrameCount) — the UI names it, never silently.</summary>
        public bool Pooled { get { return Columns < FrameCount; } }
    }

    public static class StftAnalyzer
    {
        /// <summary>
        /// Analyze one block as a spectrogram. Throws ArgumentException for a
        /// non-power-of-two (or &lt; 8) window, a hop outside 1..N, or a block
        /// shorter than the window.
        /// </summary>
        public static StftResult Analyze(double[] samples, double sampleRateHz,
                                         WindowKind window, int fftSize, int hop)
        {
            // R240: the classic entry keeps its exact behaviour.
            return Analyze(samples, sampleRateHz, window, fftSize, hop, null, false);
        }

        /// <summary>R240: the full STFT entry — the parametric windows
        /// (Kaiser beta / Gaussian sigma) and FFTA's per-frame removeDc
        /// option (cfg.removeDc; default OFF — the honest-metrology law:
        /// DC is displayed, never silently removed).</summary>
        public static StftResult Analyze(double[] samples, double sampleRateHz,
                                         WindowKind window, int fftSize, int hop,
                                         WindowParams windowParams, bool removeDcPerFrame)
        {
            return Analyze(samples, sampleRateHz, window, fftSize, hop,
                windowParams, removeDcPerFrame, false, null);
        }

        /// <summary>R241: the COMPLETE entry — FFTA's cfg.computePhase
        /// (the per-frame phase rows, off by default: one atan2 per bin
        /// per frame) and cfg.customWindow (a caller-supplied window of
        /// fftSize floats that overrides the named window — FFTA's
        /// customWindow pointer).</summary>
        public static StftResult Analyze(double[] samples, double sampleRateHz,
                                         WindowKind window, int fftSize, int hop,
                                         WindowParams windowParams, bool removeDcPerFrame,
                                         bool computePhase, double[] customWindow)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (fftSize < 8 || !FftEngine.IsPowerOfTwo(fftSize))
            {
                throw new ArgumentException("STFT window length must be a power of two >= 8, got " + fftSize + ".");
            }
            if (hop < 1 || hop > fftSize)
            {
                throw new ArgumentException("STFT hop must be in 1.." + fftSize + " samples, got " + hop + ".");
            }
            // P3-02 few-sample: when block < N and caller wants spectrum, use SpectrumAnalyzer zero-pad path instead of STFT (STFT needs ≥1 full window). This throw is honest for STFT.
            if (samples.Length < fftSize)
            {
                throw new ArgumentException("Block shorter than the STFT window: " + samples.Length +
                    " samples < N = " + fftSize + ". Pick a smaller window.");
            }

            int n = fftSize;
            int length = samples.Length;
            int frames = 1 + (length - n) / hop;
            int bins = n / 2 + 1;
            double cg = WindowFunctions.CoherentGain(window, n, windowParams);

            // Window table computed once (the periodic cosine family; the
            // parametric kinds take their parameters — R240). R241: a
            // caller-supplied customWindow overrides the named window
            // (FFTA cfg.customWindow).
            var w = new double[n];
            if (customWindow != null)
            {
                // E-2 (the audit's F-04): the custom window's coherent gain
                // is its numeric MEAN — the same law the streamer's ctor has
                // always used. The old shape kept the NAMED window's gain
                // while the coefficients rode the custom array: every batch
                // amplitude was biased by the two means' ratio (and the
                // batch-vs-streamer "bit-identical" contract broke the
                // moment a custom window was set).
                // GPT-F11: the mean now comes from the ONE shared validator
                // — a non-finite coefficient or a ~0/non-positive gain used
                // to reach the dB loop, where amp = mag/cg quietly became
                // NaN/+Inf and the 'amp > 0' test turned BOTH into the
                // DISPLAY FLOOR (an error masquerading as a very weak
                // signal, the report's exact catch). The gain law is
                // unchanged: the mean of the coefficients.
                if (customWindow.Length < n)
                    throw new ArgumentException("The custom window must hold fftSize samples.");
                Array.Copy(customWindow, w, n);
                // Validate the exact owned coefficients used by every frame;
                // a later caller mutation cannot desynchronize gain and FFT.
                cg = WindowFunctions.ValidateCustomWindow(w, n);
            }
            else
            {
                WindowParams clampedParams = null;
            if (windowParams != null)
            {
                clampedParams = new WindowParams { KaiserBeta = windowParams.KaiserBeta, GaussianSigma = windowParams.GaussianSigma };
                clampedParams.Clamp();
            }
            for (int i = 0; i < n; i++) w[i] = WindowFunctions.Value(window, i, n, clampedParams);
            }

            var result = new StftResult
            {
                FftSize = n,
                Hop = hop,
                FrameCount = frames,
                Bins = bins,
                SampleRateHz = sampleRateHz,
                Window = window,
                BinWidthHz = sampleRateHz / n,
                HopSeconds = (double)hop / sampleRateHz,
                WindowSeconds = (double)n / sampleRateHz,
                Db = new double[frames][],
                FrameStartSeconds = new double[frames],
                MaxDb = SpectrumAnalyzer.DbFloor,
                Phase = computePhase ? new double[frames][] : null
            };

            // P2-11 (the audit's real-FFT item): the STFT frame is REAL by
            // construction — it rides the PACKED real transform (the R241
            // surface) at ~1.65-1.76x fewer multiplies (mirror_p211's
            // butterfly count). The one-sided bins are the SAME spectrum:
            // the row drift vs the old complex path is <= ~1e-7 dB on the
            // adversarial family (a kV tone over uV noise — the
            // cancellation-heavy case), silence stays BIT-EXACT at the
            // floor, and the batch/live bit-parity contract is untouched
            // (both frame loops ride the SAME packed core). The packing
            // buffers live HERE, outside the frame loop — the packed path
            // allocates nothing per frame.
            var frame = new double[n];
            var re = new double[bins];
            var im = new double[bins];
            var zr = new double[n / 2];
            var zi = new double[n / 2];
            for (int f = 0; f < frames; f++)
            {
                int start = f * hop;
                bool nonFiniteFrame = false;   // R91 (S16-06): the fused detection — zero extra passes
                if (removeDcPerFrame)
                {
                    // FFTA cfg.removeDc: the frame's mean is subtracted
                    // BEFORE the window (the window would smear a DC offset
                    // into every bin of the row).
                    double frameMean = 0;
                    for (int i = 0; i < n; i++) frameMean += samples[start + i];
                    frameMean /= n;
                    for (int i = 0; i < n; i++)
                    {
                        double v = (samples[start + i] - frameMean) * w[i];
                        frame[i] = v;
                        if (double.IsNaN(v) || double.IsInfinity(v)) nonFiniteFrame = true;
                    }
                }
                else
                {
                    for (int i = 0; i < n; i++)
                    {
                        double v = samples[start + i] * w[i];
                        frame[i] = v;
                        if (double.IsNaN(v) || double.IsInfinity(v)) nonFiniteFrame = true;
                    }
                }
                if (nonFiniteFrame)
                {
                    // R91 (S16-06, his V2 report): the HOLE ROW — a frame
                    // with a non-finite sample (or a NaN mean under
                    // removeDc, which poisons the whole window) is BROKEN,
                    // not silent: the old dB loop floored every cell and
                    // corrupt data read as a real quiet signal. The row is
                    // all NaN (the Gap rendering), the counter names the
                    // class, the FFT is skipped, and the cell's label keeps
                    // its P2-9 position (the hole owns its cell).
                    var holeRow = new double[bins];
                    for (int k = 0; k < bins; k++) holeRow[k] = double.NaN;
                    result.Db[f] = holeRow;
                    if (computePhase)
                    {
                        var holePhase = new double[bins];
                        for (int k = 0; k < bins; k++) holePhase[k] = double.NaN;
                        result.Phase[f] = holePhase;
                    }
                    result.FrameStartSeconds[f] = (start + (n - hop) / 2.0) / sampleRateHz;
                    result.NonFiniteFrames++;
                    continue;
                }
                FftEngine.RealForward(frame, re, im, zr, zi);

                var row = new double[bins];
                double[] phaseRow = computePhase ? new double[bins] : null;
                for (int k = 0; k < bins; k++)
                {
                    double mag = Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
                    double scale = (k == 0 || k == bins - 1) ? 1.0 / n : 2.0 / n;
                    double amp = mag * scale / cg;
                    double db;
                    if (amp > 0)
                    {
                        db = 20.0 * Math.Log10(amp);
                        if (db < SpectrumAnalyzer.DbFloor) db = SpectrumAnalyzer.DbFloor;
                    }
                    else
                    {
                        db = SpectrumAnalyzer.DbFloor;
                        if (double.IsNaN(amp) || double.IsInfinity(amp))
                        {
                            result.InvalidAmplitudeCells++;   // GPT-F11: a non-finite amplitude is COUNTED, never silently floored
                        }
                    }
                    row[k] = db;
                    if (computePhase) phaseRow[k] = Math.Atan2(im[k], re[k]);
                    if (db > result.MaxDb) result.MaxDb = db;
                }
                result.Db[f] = row;
                if (computePhase) result.Phase[f] = phaseRow;
                // P2-9: the frame's CELL is centered on its window's center —
                // the label is the cell's left edge, so the drawn cell (one
                // hop wide) sits where its data is (the midlines coincide;
                // N == hop keeps the old label bit-identical).
                result.FrameStartSeconds[f] = (start + (n - hop) / 2.0) / sampleRateHz;
            }
            return result;
        }

        /// <summary>R241: STFT_MagToDb — the FFTA-exact reference dB:
        /// 20·log10(mag/ref) floored at floorDb (ref &lt;= 0 means 1.0;
        /// non-positive magnitudes read as the floor).</summary>
        public static double[] MagToDb(double[] mag, double reference, double floorDb)
        {
            if (mag == null) throw new ArgumentNullException("mag");
            double r = reference > 0 ? reference : 1.0;
            var db = new double[mag.Length];
            for (int i = 0; i < mag.Length; i++)
            {
                double v = mag[i] > 0 ? 20.0 * Math.Log10(mag[i] / r) : floorDb;
                if (v < floorDb) v = floorDb;
                db[i] = v;
            }
            return db;
        }

        /// <summary>P2-9: the frame-cell offset — (N − hop)/(2·fs), the
        /// distance from a window's start to its cell's left edge. ONE
        /// owner: the analyzer's labels, the heatmap axes and every marker
        /// readout (batch and live alike) read THIS law, so the readout
        /// always inverts the cell the renderer drew.</summary>
        public static double CellStartOffsetSeconds(int fftSize, int hop, double sampleRateHz)
        {
            if (fftSize < 2) throw new ArgumentOutOfRangeException("fftSize");
            if (hop < 1 || hop > fftSize) throw new ArgumentOutOfRangeException("hop");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            return (fftSize - hop) / (2.0 * sampleRateHz);
        }

        /// <summary>
        /// Stage 5.7: the cell readout under a (time, frequency) point, for
        /// the draggable spectrogram markers. Uniform-grid semantics (the
        /// heatmap's own mapping): frame k's CELL covers
        /// [offset + k·hop/fs, offset + (k+1)·hop/fs) in time — the offset
        /// centers each cell on its window (P2-9) — and bin j covers
        /// [j·fs/N, (j+1)·fs/N) in frequency — the Nyquist bin is the LAST
        /// cell and stays readable. Returns null anywhere outside the grid
        /// (honest "—"), including negative time or frequency and the
        /// [0, offset) span before the first cell.
        /// </summary>
        public static double? CellDb(StftResult result, double timeSeconds, double frequencyHz)
        {
            int ignoredFrame, ignoredBin;
            return CellDb(result, timeSeconds, frequencyHz, out ignoredFrame, out ignoredBin);
        }

        /// <summary>P2-9: the cell readout that NAMES its cell — the out
        /// parameters carry the (frame, bin) the value came from, so the
        /// marker readout can say WHICH cell it read (a marker at 1950 Hz
        /// with bw 976.56 sits inside cell 1's span [976.56, 1953.12) — the
        /// readout matches the pixels, and now it says so). The BIN mapping
        /// is Math.floor — SciChart's own uniform-heatmap hit-test law
        /// (getNearestUniformHeatmapPoint: index = floor((v − start)/step));
        /// rounding would read the neighbor cell the marker is NOT on.</summary>
        public static double? CellDb(StftResult result, double timeSeconds, double frequencyHz,
            out int cellFrame, out int cellBin)
        {
            cellFrame = -1;
            cellBin = -1;
            if (result == null || result.Db == null || result.FrameCount == 0 || result.Bins == 0)
            {
                return null;
            }
            if (double.IsNaN(timeSeconds) || double.IsNaN(frequencyHz)) return null;
            if (timeSeconds < 0 || frequencyHz < 0) return null;
            // P2-9: the time inversion rides the SAME cell law the axis
            // draws (offset + k·hop); the bin inversion is SciChart's own
            // floor. One law each, renderer and readout.
            int frame = (int)Math.Floor((timeSeconds * result.SampleRateHz
                - (result.FftSize - result.Hop) / 2.0) / result.Hop);
            int bin = (int)Math.Floor(frequencyHz / result.BinWidthHz);
            if (frame < 0 || frame >= result.FrameCount || bin < 0 || bin >= result.Bins)
            {
                return null;
            }
            cellFrame = frame;
            cellBin = bin;
            return result.Db[frame][bin];
        }

        // ==================================================================
        // R84 (S16-02, his V2 report): the BOUNDED static analysis
        // ==================================================================

        /// <summary>R84: the display column cap — HIS OWN NUMBER
        /// («حداکثر ۴۰۹۶ ستون با max-pool»): a spectrogram drawn wider
        /// than 4096 columns pools (max) down to it. The streamer's
        /// BlankRowCap twin.</summary>
        public const int MaxPooledColumns = 4096;

        /// <summary>R84: the total cell budget — Bins x Columns never
        /// exceeds 8 Mi cells (64 MB of doubles), so a big-N window
        /// (N = 65536: 32,769 bins) bounds its columns by the BUDGET
        /// before the cap. A 100M-sample capture costs the samples (the
        /// caller's own) + at most 64 MB — his acceptance was
        /// &lt; 200 MB extra.</summary>
        public const long PooledCellBudget = 8L * 1024 * 1024;

        /// <summary>R84: the column law — min(frames, MaxPooledColumns)
        /// AND the cell budget, never below one column.</summary>
        public static int PooledColumnCount(long frames, int bins)
        {
            if (frames < 1) throw new ArgumentOutOfRangeException("frames");
            if (bins < 1) throw new ArgumentOutOfRangeException("bins");
            long byColumns = frames < MaxPooledColumns ? frames : MaxPooledColumns;
            long byBudget = PooledCellBudget / bins;
            long columns = byColumns < byBudget ? byColumns : byBudget;
            return columns < 1 ? 1 : (int)columns;
        }

        /// <summary>R84: the pooling BLOCK law — column c owns frames
        /// [frameStart, frameEndExclusive): integer block edges, the
        /// last block absorbs the remainder, every block non-empty. The
        /// chart's own PoolGrid shape — ONE law at every layer, display
        /// and analysis alike.</summary>
        public static void ColumnFrameBlock(long frames, int columns, int column,
            out long frameStart, out long frameEndExclusive)
        {
            if (frames < 1) throw new ArgumentOutOfRangeException("frames");
            if (columns < 1 || columns > frames) throw new ArgumentOutOfRangeException("columns");
            if (column < 0 || column >= columns) throw new ArgumentOutOfRangeException("column");
            frameStart = column * frames / columns;
            long next = (column + 1L) * frames / columns;
            frameEndExclusive = next > frameStart + 1 ? next : frameStart + 1;
        }

        /// <summary>R84 (S16-02): the memory-bounded static analysis —
        /// the law the report asked for. Validates exactly like Analyze
        /// (the same refusals, the same messages), then feeds the
        /// samples through the STREAMER (the stage-5.7 engine —
        /// bit-identical rows by contract, one engine, no second copy
        /// of the numerics) in 64k-sample chunks, pooling each row
        /// straight into the ONE display matrix: the caller's row
        /// buffer is reused (the F-10 sink law — zero steady-state
        /// allocation), the full frames x bins grid NEVER exists.
        /// cancellationToken is checked every chunk (the UI's cancel
        /// arm); progress(done, total) fires once per chunk. The
        /// identity case (frames fit) needs no branch: a 1-frame block
        /// pools to the row itself, so z IS the batch matrix.</summary>
        public static PooledStft AnalyzePooled(double[] samples, double sampleRateHz,
            WindowKind window, int fftSize, int hop, WindowParams windowParams, bool removeDcPerFrame,
            CancellationToken cancellationToken, Action<long, long> progress)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (fftSize < 8 || !FftEngine.IsPowerOfTwo(fftSize))
            {
                throw new ArgumentException("STFT window length must be a power of two >= 8, got " + fftSize + ".");
            }
            if (hop < 1 || hop > fftSize)
            {
                throw new ArgumentException("STFT hop must be in 1.." + fftSize + " samples, got " + hop + ".");
            }
            // P3-02 few-sample: when block < N and caller wants spectrum, use SpectrumAnalyzer zero-pad path instead of STFT (STFT needs ≥1 full window). This throw is honest for STFT.
            if (samples.Length < fftSize)
            {
                throw new ArgumentException("Block shorter than the STFT window: " + samples.Length +
                    " samples < N = " + fftSize + ". Pick a smaller window.");
            }
            cancellationToken.ThrowIfCancellationRequested();

            int n = fftSize;
            long length = samples.Length;
            long frames = 1 + (length - n) / hop;
            int bins = n / 2 + 1;
            int columns = PooledColumnCount(frames, bins);

            // THE ONE MATRIX — seeded at the dB FLOOR (the seed law: a
            // silent block pools to the floor bit-exact, never 0 dB,
            // never -inf leaking into the display).
            var z = new double[bins, columns];
            for (int k = 0; k < bins; k++)
            {
                for (int c = 0; c < columns; c++) z[k, c] = SpectrumAnalyzer.DbFloor;
            }

            var streamer = new StftStreamer(n, hop, window, sampleRateHz, windowParams, removeDcPerFrame);
            var rowBuffer = new double[bins];   // the ONE reused row (the sink law)
            int column = 0;
            long columnF0 = 0, columnF1 = 0;
            ColumnFrameBlock(frames, columns, 0, out columnF0, out columnF1);
            const int ChunkSamples = 65536;
            long offset = 0;
            while (offset < length)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int take = (int)Math.Min(ChunkSamples, length - offset);
                streamer.FeedFrames(samples, (int)offset, take, rowBuffer,
                    delegate(double[] row, long frameIndex)
                    {
                        // the sink: advance to the frame's column by the
                        // BLOCK law (frames arrive in order — one walk)
                        while (frameIndex >= columnF1)
                        {
                            column++;
                            ColumnFrameBlock(frames, columns, column, out columnF0, out columnF1);
                        }
                        for (int k = 0; k < bins; k++)
                        {
                            if (row[k] > z[k, column]) z[k, column] = row[k];   // peaks kept
                        }
                    });
                offset += take;
                if (progress != null) progress(offset, length);
            }
            // the scheduler emitted every frame of the grid (the
            // stage-5.7 contract); the < N tail stays staged and dies
            // with the streamer. MaxDb is the max of maxes — pooling
            // never loses the peak (associative, one end pass).
            double maxDb = SpectrumAnalyzer.DbFloor;
            for (int k = 0; k < bins; k++)
            {
                for (int c = 0; c < columns; c++)
                {
                    if (z[k, c] > maxDb) maxDb = z[k, c];
                }
            }
            double hopSeconds = (double)hop / sampleRateHz;
            return new PooledStft
            {
                FftSize = n,
                Hop = hop,
                Bins = bins,
                FrameCount = frames,
                Columns = columns,
                SampleRateHz = sampleRateHz,
                BinWidthHz = sampleRateHz / n,
                HopSeconds = hopSeconds,
                WindowSeconds = (double)n / sampleRateHz,
                Window = window,
                Z = z,
                MaxDb = maxDb,
                InvalidAmplitudeCells = streamer.InvalidAmplitudeCells,
                NonFiniteFrames = streamer.NonFiniteFrames,   // R91 (S16-06): the frame-level class crosses the boundary
                CellOffsetSeconds = CellStartOffsetSeconds(n, hop, sampleRateHz),
                ColumnSeconds = (columns == frames) ? hopSeconds : frames * hopSeconds / columns
            };
        }

        /// <summary>R84: the pooled cell readout — the marker level
        /// under a (time, frequency) point. ONE law with the renderer:
        /// the readout inverts THE DRAWN CELL (floor((t − offset) /
        /// ColumnSeconds), the bin SciChart's own floor) — the same two
        /// numbers the heatmap was drawn from (CellOffsetSeconds,
        /// ColumnSeconds: one owner each). Returns null anywhere
        /// outside the grid (honest "—"), including the [0, offset)
        /// span before the first drawn cell and past the TRUE
        /// duration.</summary>
        public static double? PooledCellDb(PooledStft result, double timeSeconds, double frequencyHz,
            out int cellColumn, out int cellBin)
        {
            cellColumn = -1;
            cellBin = -1;
            if (result == null || result.Z == null || result.FrameCount == 0 || result.Columns == 0)
            {
                return null;
            }
            if (double.IsNaN(timeSeconds) || double.IsNaN(frequencyHz)) return null;
            if (timeSeconds < 0 || frequencyHz < 0) return null;
            if (timeSeconds < result.CellOffsetSeconds) return null;
            int column = (int)Math.Floor((timeSeconds - result.CellOffsetSeconds) / result.ColumnSeconds);
            int bin = (int)Math.Floor(frequencyHz / result.BinWidthHz);
            if (column < 0 || column >= result.Columns || bin < 0 || bin >= result.Bins)
            {
                return null;
            }
            cellColumn = column;
            cellBin = bin;
            return result.Z[bin, column];
        }
    }
}
