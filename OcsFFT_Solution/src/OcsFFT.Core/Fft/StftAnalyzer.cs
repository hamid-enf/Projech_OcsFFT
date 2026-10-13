// =====================================================================
// ENF OcsFFT — Core / Fft / StftAnalyzer.cs
// ---------------------------------------------------------------------------
// Short-Time Fourier Transform — the C# mirror of FFTA's STFT engine
// (libs/FFT_lib/src/ffta_stft.c), block variant for static spectrograms.
//
// FFTA-aligned semantics:
//   * frame k covers samples [k·hop, k·hop + N) — the classic scheduler
//     ("a new frame is computed when samplesBuffered >= N and
//     (samplesBuffered - N) % hop == 0"), so the frame count is
//     1 + floor((L - N) / hop) with automatic overlap (hop = N/2 -> 50%);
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
                for (int i = 0; i < n; i++)
                {
                    w[i] = customWindow[i];
                }
                cg = WindowFunctions.ValidateCustomWindow(customWindow, n);
            }
            else
            {
                for (int i = 0; i < n; i++) w[i] = WindowFunctions.Value(window, i, n, windowParams);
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
                        frame[i] = (samples[start + i] - frameMean) * w[i];
                    }
                }
                else
                {
                    for (int i = 0; i < n; i++)
                    {
                        frame[i] = samples[start + i] * w[i];
                    }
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
    }
}
