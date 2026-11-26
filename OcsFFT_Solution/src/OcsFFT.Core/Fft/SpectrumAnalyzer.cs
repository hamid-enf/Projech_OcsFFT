// =====================================================================
// ENF OcsFFT — Core / Fft / SpectrumAnalyzer.cs
// ---------------------------------------------------------------------------
// Block spectrum analysis, FFTA-aligned (capabilities: FftF32, Windows,
// PeakDetection, Harmonics, NoiseFloor, Rms, DcRemoval is reported not
// applied — DC is measured and shown, never silently removed).
//
// Pipeline (every number traces to real samples — nothing smoothed or
// invented silently):
//   samples (power-of-two block) -> window -> FFT ->
//   single-sided amplitude spectrum (CG-compensated) ->
//   measurements (fundamental, harmonics, THD, noise floor, DC, RMS).
//
// Honest-metrology notes (documented in the UI):
//   * bin resolution is fs/N — frequencies are quantized to it;
//   * the fundamental is the largest bin (peak detection, no sub-bin
//     interpolation in this stage — FFTA's PeakInterpolation arrives
//     with the native integration);
//   * THD covers harmonics 2..harmonicCount that fall below Nyquist;
//   * the noise floor is the MEDIAN of the single-sided dB spectrum —
//     a robust standard estimator that ignores a few strong tones.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>Result of one spectrum analysis.</summary>
    public sealed class SpectrumResult
    {
        /// <summary>Analysis block length N (power of two).</summary>
        public int Length;
        /// <summary>Sample rate in Hz.</summary>
        public double SampleRateHz;
        /// <summary>Window used.</summary>
        public WindowKind Window;

        /// <summary>Bin frequencies, k·fs/N (N/2+1 entries).</summary>
        public double[] Frequencies;
        /// <summary>Single-sided CG-compensated amplitudes (N/2+1 entries).</summary>
        public double[] Amplitudes;
        /// <summary>Amplitudes in dB (20·log10, floor -240 dB).</summary>
        public double[] Db;

        /// <summary>Full unscaled forward transform (editor/IFFT round-trip, stage 5.2).</summary>
        public double[] Re;
        /// <summary>Imaginary part of the same.</summary>
        public double[] Im;

        /// <summary>Measured DC offset (mean of the raw samples).</summary>
        public double DcOffset;
        /// <summary>RMS of the raw samples.</summary>
        public double TotalRms;
        /// <summary>Fundamental frequency (Hz) — largest non-DC bin.</summary>
        public double FundamentalHz;
        /// <summary>Fundamental amplitude.</summary>
        public double FundamentalAmplitude;
        /// <summary>Harmonic amplitudes, index h-2 = harmonic 2..harmonicCount (0 when above Nyquist).</summary>
        public double[] HarmonicAmplitudes;
        /// <summary>Total harmonic distortion, percent (0 when no fundamental found).</summary>
        public double ThdPercent;
        /// <summary>Median of the single-sided dB spectrum (robust noise-floor estimate).</summary>
        public double NoiseFloorDb;


        /// <summary>R653 (A07): the SAME floor with the window's ENBW
        /// divided out, in dB. The plain floor carries 10*log10(ENBW) of
        /// the window the operator happened to pick -- MEASURED at
        /// +1.755 dB for Hann against Rect on identical white noise (the
        /// theory says 1.761) -- which is why the panel has always had to
        /// warn that "a window swap moves the floor". This number does
        /// not move: it is the noise the SIGNAL has, not the noise the
        /// WINDOW added, and it is the number to compare across windows,
        /// across sessions and against a datasheet. The un-normalised
        /// field stays exactly as it was: nothing that pinned it is
        /// redefined by this round.</summary>
        public double NoiseFloorEnbwDb;
        /// <summary>Bin resolution fs/N.</summary>
        public double BinWidthHz;
        /// <summary>R60 (S13-03): non-finite samples (NaN/±Inf) in the
        /// measured waveform — the raw block for Analyze, the IFFT frame
        /// for editor re-measures. The Db array still floors at -240
        /// (display-safe), but broken input is INVALID, not silent: when
        /// this is non-zero the spectrum is not a measurement.</summary>
        public int NonFiniteSamples;

        /// <summary>R240: the fundamental after SUB-BIN interpolation
        /// (equals FundamentalHz when the method is None).</summary>
        public double InterpolatedFundamentalHz;
        /// <summary>R240: the interpolated delta in bins (the estimator's
        /// sub-bin offset at the fundamental).</summary>
        public double FundamentalDeltaBins;
        /// <summary>R240: the interpolation method that produced the above.</summary>
        public InterpolationMethod Interpolation;
        /// <summary>R240: the window's equivalent noise bandwidth in bins
        /// (N*sum(w^2)/sum(w)^2 — FFTA's definition).</summary>
        public double EnbwBins;

        /// <summary>R272 (his «1.5 dB» peak chip vs the panel's -88 floor):
        /// the WINDOW-MATCHED fit's amplitude — the true tone level the lobe
        /// model implies (scalloping-free, unlike the peak-bin law). Zero
        /// when the fit did not run or did not bracket (the caller falls
        /// back to the compensated peak-bin amplitude).</summary>
        public double LobeFitAmplitude;

        /// <summary>R90 (S15-07) + R98b (the compile shadow): the memberwise
        /// half of the export snapshot. MemberwiseClone is PROTECTED — the
        /// copy must be minted INSIDE the type (SpectrumExport calls this
        /// and clones the arrays on top; the strings and scalars ride the
        /// memberwise copy untouched — strings are immutable).</summary>
        internal SpectrumResult MemberwiseCloneForExport()
        {
            return (SpectrumResult)MemberwiseClone();
        }
    }

    /// <summary>R241: the amplitude-unit law (FFTA's AmplitudeUnit) —
    /// what a spectrum bin's magnitude MEANS after normalization.</summary>
    public enum AmplitudeUnit
    {
        /// <summary>The untouched magnitude (no scaling at all).</summary>
        Raw = 0,
        /// <summary>The calibrated peak amplitude: 2/(N·CG), DC and
        /// Nyquist at half (the app-wide convention).</summary>
        Peak,
        /// <summary>Peak / sqrt(2) on every bin except DC.</summary>
        Rms
    }

    public static class SpectrumAnalyzer
    {
        /// <summary> dB floor for display (amplitude 0 maps here).</summary>
        public const double DbFloor = -240.0;

        /// <summary>P3-02 (2026-11-27 few-sample): zero-pad short record to N when allowZeroPad.
        /// When samples.Length < N and allowZeroPad is true, the block is copied and padded with zeros
        /// to N (honest — no interpolation, no reflection). When false (default) the old exception is kept.
        /// Correct overload: fftSize is block length, harmonicCount derived as 8 (default).</summary>
        public static SpectrumResult AnalyzeWithZeroPad(double[] samples, double sampleRateHz, WindowKind window, int fftSize,
            WindowParams windowParams, InterpolationMethod interpolation, bool allowZeroPad)
        {
            if (samples != null && samples.Length < fftSize && allowZeroPad)
            {
                var padded = new double[fftSize];
                Array.Copy(samples, padded, samples.Length);
                // harmonicCount 8 is the classic THD default; caller can re-measure with other count if needed
                return Analyze(padded, sampleRateHz, window, 8, windowParams, interpolation, true, false, false);
            }
            return Analyze(samples, sampleRateHz, window, 8, windowParams, interpolation, true, false, false);
        }

        /// <summary>R7-2 (the audit's floor item): the exact Rayleigh law
        /// the noise floor's correction rides — for Gaussian noise the FFT
        /// bin POWER is exponential, so the mean power is the median power
        /// divided by ln(2): +1.5917 dB (the audit's own 1.6 dB). ONE
        /// owner; the analyzer's floor, the SNR preset's floor and the
        /// mask editor's level fit all ride it.</summary>
        public static readonly double RayleighMedianToMeanPowerDb =
            10.0 * Math.Log10(1.0 / Math.Log(2.0));

        /// <summary>R7-2: the noise floor's ONE law — the median dB of the
        /// band, corrected to the MEAN NOISE POWER by the exact Rayleigh
        /// constant (the raw median read 1.59 dB low as a power estimate);
        /// at the display clamp the floor IS the clamp (the correction
        /// rides statistics, never the clamp artifact — a numerically
        /// empty band reports DbFloor itself). MUTATES the band: the
        /// median comes from the in-place Hoare selection — no sorted
        /// copy, no per-frame sort (the audit's sort-every-frame).</summary>
        public static double MedianNoiseFloorDb(double[] band)
        {
            if (band == null || band.Length == 0) return DbFloor;
            double m = SelectKth(band, band.Length / 2);
            return m > DbFloor ? m + RayleighMedianToMeanPowerDb : m;
        }

        /// <summary>R7-2: the in-place k-th smallest (Hoare selection, the
        /// middle-element pivot — expected O(n), graceful on the display
        /// clamp's duplicate sea). Returns the SAME element a full sort's
        /// index k would — bit-identical, never a sorted copy.</summary>
        private static double SelectKth(double[] a, int k)
        {
            int lo = 0, hi = a.Length - 1;
            while (lo < hi)
            {
                double p = a[(lo + hi) >> 1];
                int i = lo - 1, j = hi + 1;
                while (true)
                {
                    do { i++; } while (a[i] < p);
                    do { j--; } while (a[j] > p);
                    if (i >= j) break;
                    double t = a[i]; a[i] = a[j]; a[j] = t;
                }
                if (k <= j) hi = j;
                else lo = j + 1;
            }
            return a[k];
        }


        /// <summary>
        /// R258 (ENF's bench verdict: "the dB numbers pile on top of each
        /// other"): the strongest LOCAL maxima of a one-sided dB trace,
        /// strongest-first, with a MINIMUM SEPARATION — a peak within
        /// minSeparationBins of an already-kept STRONGER peak is dropped
        /// (its label would land on the stronger one's chip). PLATEAU
        /// interiors never qualify (a flat noise floor is not a row of
        /// peaks), and an array-edge bin qualifies only by STRICTLY beating
        /// its single neighbour. The CALLER decides whether DC belongs on a
        /// marker (the span fit skips it — DC is not a signal frequency).
        /// </summary>
        /// <param name="db">One-sided dB trace (bin 0 = DC).</param>
        /// <param name="maxCount">At most this many peaks (strongest first).</param>
        /// <param name="minSeparationBins">Kept peaks differ by at least
        /// this many bins (0 = no separation rule).</param>
        /// <summary>R273 (his window sweep — the A07 confirmation): the
        /// IEEE POWER-RATIO SNR, window-invariant by construction. The
        /// preset's SNR was a bin-HEIGHT spread (the peak bin vs the median
        /// bin) — the window's ENBW lifts every floor bin and scalloping
        /// drops the peak bin, so the SAME tone read 7.0 bit under Rect and
        /// 5.2 under Kaiser on his bench. This law sums POWERS instead: the
        /// fundamental's full lobe (peakBin ± guardBins, guard generous —
        /// ceil(ENBW)+4) vs every other bin below Nyquist (the DC pocket
        /// and each harmonic's lobe excluded). NO ENBW factor: the window's
        /// sum(w^2) appears on BOTH sides of the ratio and cancels — ENBW
        /// normalization belongs to per-BIN density readings, not to the
        /// summed power (mirror_r273: Blackman/FlatTop land on the analytic
        /// SNR within 0.1 dB with no factor; the factor overshot by exactly
        /// 10log10(ENBW)). Rect stays a documented LOWER bound — its sinc
        /// tails sit above a 45 dB noise floor and the leakage is real,
        /// which is why real analysers measure SNR under Blackman-class
        /// windows. Returns NaN when either side is empty.</summary>
        public static double SnrPowerRatioDb(double[] re, double[] im,
            int peakBin, int guardBins, int dcPocketBins, int[] harmonicBins)
        {
            if (re == null || im == null) throw new ArgumentNullException();
            int len = Math.Min(re.Length, im.Length);
            int bins = FftEngine.IsPowerOfTwo(len) ? len / 2 + 1 : len;   // shape-aware one-sided prefix
            if (peakBin < 1 || peakBin >= bins || guardBins < 0) return double.NaN;
            double ps = 0.0, pn = 0.0;
            for (int k = 1; k < bins; k++)
            {
                double p = re[k] * re[k] + im[k] * im[k];
                if (k >= peakBin - guardBins && k <= peakBin + guardBins)
                {
                    ps += p;   // the fundamental's own lobe — ALL of the tone's energy, whatever the window spread it over
                    continue;
                }
                if (k <= dcPocketBins) continue;   // the DC pocket (window leakage of any offset)
                if (harmonicBins != null)
                {
                    bool harmonic = false;
                    for (int h = 0; h < harmonicBins.Length; h++)
                    {
                        if (harmonicBins[h] > 0 && Math.Abs(k - harmonicBins[h]) <= guardBins)
                        {
                            harmonic = true;   // a PWM/square's harmonics are SIGNAL, never noise
                            break;
                        }
                    }
                    if (harmonic) continue;
                }
                pn += p;
            }
            if (!(ps > 0) || !(pn > 0)) return double.NaN;
            return 10.0 * Math.Log10(ps / pn);
        }

        public static int[] DominantPeaks(double[] db, int maxCount, int minSeparationBins)
        {
            // R653 (A08): the shipped three-argument law, unchanged and
            // still the one the C battery pins -- a zero guard IS the old
            // behaviour, bin for bin.
            return DominantPeaks(db, maxCount, minSeparationBins, 0);
        }

        /// <summary>R653 (A08, the R271 inventory's AUDIT row): the same
        /// scan with DC's own LEAKAGE SKIRT excluded from the CANDIDATE
        /// set. A03 fixed bin 0 itself; this is bins 1..ceil(ENBW), where
        /// a large un-removed DC puts a skirt that is the loudest thing
        /// on the screen after DC. MEASURED (2.5 V DC, five tones, Hann,
        /// N=4096): the unguarded scan spent a chip slot on BIN 1 and
        /// never reached the fifth real tone; with the guard all five are
        /// found and no pocket bin is kept. The min-separation rule could
        /// never have helped -- it only spaces peaks ALREADY KEPT, and the
        /// skirt is kept first precisely because it is loud.
        ///
        /// This is a CANDIDATE rule, not a measurement rule (A03's
        /// distinction): DC stays in the spectrum, stays drawn, stays
        /// available to a user marker, and FftMetrics' exclusion
        /// arithmetic is untouched. DECLARED COST: a genuine tone inside
        /// the first ceil(ENBW) bins is not auto-chipped -- at 4096 and
        /// 48 kS/s that is below ~24 Hz, and such a tone is
        /// indistinguishable from the DC skirt by construction.</summary>
        public static int[] DominantPeaks(double[] db, int maxCount, int minSeparationBins, int dcGuardBins)
        {
            if (db == null) throw new ArgumentNullException("db");
            return DominantPeaks(db, maxCount, minSeparationBins, dcGuardBins, 0, db.Length - 1);
        }

        public static int[] DominantPeaks(double[] db, int maxCount, int minSeparationBins, int dcGuardBins,
            int minBinInclusive, int maxBinInclusive)
        {
            if (db == null) throw new ArgumentNullException("db");
            if (db.Length == 0 || maxCount <= 0) return new int[0];
            if (minSeparationBins < 0) minSeparationBins = 0;
            int lo = Math.Max(0, minBinInclusive);
            int hi = Math.Min(db.Length - 1, maxBinInclusive);
            if (lo > hi) return new int[0];

            // Pass 1: the local maxima within [lo..hi], strongest-first.
            var maxima = new List<int>();
            if (db.Length == 1)
            {
                if (dcGuardBins <= 0 && lo == 0 && hi == 0) maxima.Add(0);
            }
            else
            {
                for (int k = lo; k <= hi; k++)
                {
                    bool leftOk = k == 0 || db[k] >= db[k - 1];
                    bool rightOk = k == db.Length - 1 || db[k] >= db[k + 1];
                    bool strict = (k > 0 && db[k] > db[k - 1])
                        || (k < db.Length - 1 && db[k] > db[k + 1]);
                    bool guarded = dcGuardBins > 0 && k <= dcGuardBins;
                    if (leftOk && rightOk && strict && !guarded) maxima.Add(k);
                }
            }
            maxima.Sort(delegate(int x, int y) { return db[y].CompareTo(db[x]); });

            // Pass 2: keep strongest-first, drop anything too close to an
            // already-kept peak (the weaker neighbour loses, always).
            var kept = new List<int>();
            for (int i = 0; i < maxima.Count && kept.Count < maxCount; i++)
            {
                int k = maxima[i];
                bool separated = true;
                for (int j = 0; j < kept.Count; j++)
                {
                    if (Math.Abs(k - kept[j]) < minSeparationBins)
                    {
                        separated = false;
                        break;
                    }
                }
                if (separated) kept.Add(k);
            }
            return kept.ToArray();
        }

        // ------------------------------------------------------------------
        // R259a: THE STANDARD DISPLAY MODES (ENF's ask: «سایر نمایش‌های
        // استاندارد رو هم برای بخش fft or stft در نظر بگیر — مثلا نمایش
        // قله‌ای یا میله‌ای»). The BAR display's engine side, here in Core
        // where the console battery can pin it: the per-bar LEVEL (the
        // positive-peak detector — a bar shows the LOUDEST bin in its
        // bucket, the spectrum analyzer's standard) and the STAIRCASE (the
        // bar trace's shape as a uniform-sampled polyline: 4 samples per
        // bar, [floor, h, h, h] — the rise, the top, the drop into the
        // next bar — so the chart's ordinary line machinery draws bars).
        // ------------------------------------------------------------------

        /// <summary>The bar levels of a one-sided dB trace over a bin
        /// window: barCount buckets divide [fromBin, toBin) evenly, each
        /// bar reads the MAXIMUM dB in its bucket (the positive-peak
        /// detector — a narrow spike inside the bucket is the bucket's
        /// reading, never averaged away). An empty bucket (fewer bins
        /// than bars) reads the DbFloor.</summary>
        public static double[] BarLevels(double[] db, int fromBin, int toBin, int barCount)
        {
            if (db == null) throw new ArgumentNullException("db");
            if (barCount < 1) throw new ArgumentOutOfRangeException("barCount");
            if (fromBin < 0) fromBin = 0;
            if (toBin > db.Length) toBin = db.Length;
            var levels = new double[barCount];
            int bins = toBin - fromBin;
            if (bins <= 0)
            {
                for (int i = 0; i < barCount; i++) levels[i] = DbFloor;
                return levels;
            }
            for (int i = 0; i < barCount; i++)
            {
                int lo = fromBin + (int)((long)i * bins / barCount);
                int hi = fromBin + (int)((long)(i + 1) * bins / barCount);
                if (hi <= lo)
                {
                    levels[i] = DbFloor;   // fewer bins than bars: this bucket is empty
                    continue;
                }
                double max = DbFloor;
                for (int k = lo; k < hi; k++)
                {
                    if (db[k] > max) max = db[k];
                }
                levels[i] = max;
            }
            return levels;
        }

        /// <summary>The bar STAIRCASE: a uniform-sampled polyline that the
        /// chart's ordinary line machinery renders as bars — 4 samples per
        /// bar, [floor, level, level, level]: the rise from the floor, the
        /// flat top, and the drop into the next bar's rise. length =
        /// 4 x levels.Length.</summary>
        public static double[] BarStaircase(double[] levels, double floorDb)
        {
            if (levels == null) throw new ArgumentNullException("levels");
            var ys = new double[levels.Length * 4];
            for (int i = 0; i < levels.Length; i++)
            {
                int o = i * 4;
                ys[o] = floorDb;
                ys[o + 1] = levels[i];
                ys[o + 2] = levels[i];
                ys[o + 3] = levels[i];
            }
            return ys;
        }

        // ------------------------------------------------------------------
        // R241: the FFTA spectrum-helpers parity.
        // ------------------------------------------------------------------

        /// <summary>FFTA_ComputePhaseF32 — the phase array atan2(im, re)
        /// over the one-sided bins (rad).</summary>
        public static double[] ComputePhase(double[] re, double[] im)
        {
            if (re == null || im == null) throw new ArgumentNullException();
            if (re.Length != im.Length) throw new ArgumentException("re/im must have equal length.");
            var phase = new double[re.Length];
            for (int k = 0; k < re.Length; k++)
            {
                phase[k] = Math.Atan2(im[k], re[k]);
            }
            return phase;
        }

        /// <summary>FFTA_NormalizeOneSidedAmplitudeF32 — the exact unit
        /// law: RAW untouched; PEAK = 2/(N·CG) with DC and Nyquist at
        /// half; RMS = PEAK/sqrt(2) except DC. Returns a NEW array.</summary>
        public static double[] NormalizeOneSidedAmplitude(double[] magnitude,
                                                          int fftSize, double coherentGain,
                                                          AmplitudeUnit unit)
        {
            if (magnitude == null) throw new ArgumentNullException("magnitude");
            if (fftSize <= 0) throw new ArgumentOutOfRangeException("fftSize");
            if (coherentGain == 0) throw new ArgumentOutOfRangeException("coherentGain");
            if (unit == AmplitudeUnit.Raw) return (double[])magnitude.Clone();

            int bins = fftSize / 2 + 1;
            if (magnitude.Length < bins)
                throw new ArgumentException("The magnitude array must hold N/2+1 bins.");
            var output = new double[bins];
            double inv = 1.0 / ((double)fftSize * coherentGain);
            for (int k = 0; k < bins; k++)
            {
                double scale = inv;
                bool isDc = k == 0;
                bool isNyquist = (fftSize % 2 == 0) && k == fftSize / 2;
                if (!isDc && !isNyquist) scale *= 2.0;
                double v = magnitude[k] * scale;
                if (unit == AmplitudeUnit.Rms && !isDc) v *= 0.7071067811865475;
                output[k] = v;
            }
            return output;
        }

        /// <summary>FFTA_EstimateNoiseFloorMeanF32 — the MEAN magnitude
        /// over the non-excluded finite bins (the exclusion mask marks
        /// signal bins; null = include everything).</summary>
        public static double EstimateNoiseFloorMean(double[] magnitude, bool[] excludeMask)
        {
            if (magnitude == null) throw new ArgumentNullException("magnitude");
            if (magnitude.Length == 0) throw new ArgumentException("The magnitude array is empty.");
            double sum = 0.0;
            int count = 0;
            for (int k = 0; k < magnitude.Length; k++)
            {
                if (excludeMask != null && excludeMask[k]) continue;
                if (double.IsNaN(magnitude[k]) || double.IsInfinity(magnitude[k])) continue;
                sum += magnitude[k];
                count++;
            }
            return count > 0 ? sum / count : 0.0;
        }


        /// <summary>
        /// Analyze one power-of-two block. Throws ArgumentException for a
        /// non-power-of-two length or a non-positive sample rate.
        /// </summary>
        public static SpectrumResult Analyze(double[] samples, double sampleRateHz,
                                             WindowKind window, int harmonicCount)
        {
            // R240: the classic entry point keeps its exact behaviour
            // (no preprocess, no interpolation, default windows).
            return Analyze(samples, sampleRateHz, window, harmonicCount,
                null, InterpolationMethod.None, true, false, false);
        }

        /// <summary>R240: the COMPLETE analysis entry — the software
        /// equivalent of FFTA's config-driven pipeline. The preprocess
        /// options (removeDc, detrend) are EXPLICIT and default-off (the
        /// R95 honest-metrology law: DC is reported, never silently
        /// removed); the interpolation method refines the fundamental to
        /// sub-bin resolution (FFTA's four estimators).</summary>
        public static SpectrumResult Analyze(double[] samples, double sampleRateHz,
                                             WindowKind window, int harmonicCount,
                                             WindowParams windowParams,
                                             InterpolationMethod interpolation, bool clampDelta,
                                             bool removeDc, bool detrend)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (!FftEngine.IsPowerOfTwo(samples.Length))
                throw new ArgumentException("Analysis block length must be a power of two, got " + samples.Length + ".");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (harmonicCount < 1) harmonicCount = 1;

            int n = samples.Length;

            // R240: the preprocess pair, in FFTA's spirit — the trend is
            // removed BEFORE the window (the window would otherwise smear
            // the trend into every bin); DC first, then the linear trend
            // (a detrend already removes the mean; applying both is the
            // user's explicit call, and both removed values are measured
            // on the raw block, never invented).
            double[] block = samples;
            if (detrend)
            {
                double slope, intercept;
                block = SpectrumPreprocess.DetrendLinear(block, out slope, out intercept);
            }
            if (removeDc)
            {
                double removedMean;
                block = SpectrumPreprocess.RemoveDc(block, out removedMean);
            }

            // Window + FFT (the parametric windows take their parameters).
            // R282aq (the analyzer GC-diet — the dead clone): the windowed
            // frame was cloned into re and then never read again — one
            // full N-array allocation + copy per analysis, pure waste (at
            // a 131072 block that is 1 MB of LOH garbage per live frame;
            // his FFT tax: median pull 621k/ch with the pane open vs 994k
            // closed, the gen2 storms the R258/R282j comments themselves
            // diagnosed). re IS the windowed frame now; the transform
            // consumes it in place.
            double[] re = WindowFunctions.Apply(window, block, windowParams);
            double[] im = new double[n];
            FftEngine.Forward(re, im);

            // Measurements — DC/RMS are computed inside on the RAW samples
            // (the waveform parameter IS the raw block here; the metrology
            // reference is the signal itself, never the windowed frame).
            // The result keeps the FULL transform for the editor.
            return MeasureFromSpectrum(re, im, samples, sampleRateHz, window, harmonicCount,
                windowParams, interpolation, clampDelta);
        }

        /// <summary>
        /// Compute the full measurement set directly from a forward
        /// transform — used by Analyze and by the spectrum editor to
        /// re-measure an EDITED spectrum without re-windowing. re/im must
        /// hold at least N/2+1 bins (full-length arrays are fine — only
        /// the one-sided prefix is read). DC/RMS come from the given
        /// waveform (raw samples for Analyze; for editor results,
        /// SpectrumEditor.ToFilteredWaveform(rawBlock) — never the windowed
        /// IFFT frame, whose scaling is the window's own (R146/B-01));
        /// pass null to skip them (reported as 0).
        /// </summary>
        public static SpectrumResult MeasureFromSpectrum(double[] re, double[] im,
                                                         double[] waveform,
                                                         double sampleRateHz,
                                                         WindowKind window, int harmonicCount)
        {
            return MeasureFromSpectrum(re, im, waveform, sampleRateHz, window, harmonicCount,
                null, InterpolationMethod.None, true);
        }

        /// <summary>R240: the measuring entry with the window parameters
        /// and the sub-bin interpolation (the editor re-measures an edited
        /// spectrum through here too).</summary>
        public static SpectrumResult MeasureFromSpectrum(double[] re, double[] im,
                                                         double[] waveform,
                                                         double sampleRateHz,
                                                         WindowKind window, int harmonicCount,
                                                         WindowParams windowParams,
                                                         InterpolationMethod interpolation, bool clampDelta)
        {
            if (re == null) throw new ArgumentNullException("re");
            if (im == null) throw new ArgumentNullException("im");
            if (re.Length != im.Length) throw new ArgumentException("re/im must have equal length.");
            // Accept either a full N-bin transform (power of two) or a
            // one-sided N/2+1 buffer (the editor's domain).
            int n;
            if (FftEngine.IsPowerOfTwo(re.Length))
            {
                n = re.Length;
            }
            else
            {
                n = 2 * (re.Length - 1);
                if (n < 2 || !FftEngine.IsPowerOfTwo(n))
                {
                    throw new ArgumentException("Spectrum length must be N (power of two) or N/2+1, got " + re.Length + ".");
                }
            }
            int half = n / 2;
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (harmonicCount < 1) harmonicCount = 1;

            double dc = 0;
            double rms = 0;
            int nonFinite = 0;
            if (waveform != null)
            {
                if (waveform.Length != n)
                {
                    throw new ArgumentException("Waveform must have one sample per FFT bin (N = " + n + ").");
                }
                double sum = 0;
                double sumSquares = 0;
                for (int i = 0; i < n; i++)
                {
                    sum += waveform[i];
                    sumSquares += waveform[i] * waveform[i];
                    // R60 (S13-03): the honest non-finite count, measured
                    // on the given waveform (the raw block for Analyze,
                    // the IFFT frame for editor re-measures) — never
                    // invented, never preprocessed away. One NaN sample
                    // poisons EVERY bin of the transform, and the Db
                    // floor below would pass the whole thing off as
                    // silence; the counter says INVALID instead.
                    if (double.IsNaN(waveform[i]) || double.IsInfinity(waveform[i])) nonFinite++;
                }
                dc = sum / n;
                rms = Math.Sqrt(sumSquares / n);
            }

            var measured = MeasureCore(re, im, n, dc, rms, sampleRateHz, window, harmonicCount,
                windowParams, interpolation, clampDelta);
            measured.NonFiniteSamples = nonFinite;
            return measured;
        }

        private static SpectrumResult MeasureCore(double[] re, double[] im, int n,
                                                  double dc, double rms,
                                                  double sampleRateHz,
                                                  WindowKind window, int harmonicCount,
                                                  WindowParams windowParams,
                                                  InterpolationMethod interpolation, bool clampDelta)
        {
            int half = n / 2;

            // Single-sided CG-compensated amplitude spectrum (the parametric
            // windows' gain is N-aware — R240).
            // P3-02 high-Fs few-sample guard: taper on <=16 nulls the record
            if (n <= 16 && window != WindowKind.Rect)
            {
                window = WindowKind.Rect; // forced, honest — status will name it
            }
            double cg = WindowFunctions.CoherentGain(window, n, windowParams);
            var result = new SpectrumResult
            {
                Length = n,
                SampleRateHz = sampleRateHz,
                Window = window,
                Frequencies = new double[half + 1],
                Amplitudes = new double[half + 1],
                Db = new double[half + 1],
                Re = re,
                Im = im,
                DcOffset = dc,
                TotalRms = rms,
                BinWidthHz = sampleRateHz / n
            };

            for (int k = 0; k <= half; k++)
            {
                double mag = Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
                double scale = (k == 0 || k == half) ? 1.0 / n : 2.0 / n;
                result.Frequencies[k] = (double)k * result.BinWidthHz;
                result.Amplitudes[k] = mag * scale / cg;
                double amp = result.Amplitudes[k];
                // dB clamped at the documented display floor: exact zeros AND
                // numerically-tiny bins (clean captures can sit below -300 dB,
                // which would stretch any auto-ranged axis into uselessness).
                double db = amp > 0 ? 20.0 * Math.Log10(amp) : DbFloor;
                if (db < DbFloor) db = DbFloor;
                result.Db[k] = db;
            }

            // Peak detection: largest non-DC, non-Nyquist bin.
            int peakBin = -1;
            double peak = 0;
            for (int k = 1; k < half; k++)
            {
                if (result.Amplitudes[k] > peak)
                {
                    peak = result.Amplitudes[k];
                    peakBin = k;
                }
            }

            result.Interpolation = interpolation;   // R270: refined to the ACTUAL method below (WindowMatched may fall back)
            result.EnbwBins = WindowFunctions.EnbwBins(window, n, windowParams);
            result.HarmonicAmplitudes = new double[Math.Max(0, harmonicCount - 1)];
            if (peakBin > 0 && peak > 0)
            {
                result.FundamentalHz = peakBin * result.BinWidthHz;
                result.FundamentalAmplitude = peak;

                // R240: the sub-bin refinement (FFTA's estimators). The
                // parabolic method also corrects the amplitude; the complex
                // estimators refine the frequency only.
                // R270: the window-matched estimator — the window's OWN
                // main lobe fit to the measured neighbour ratio (the
                // classic estimators carry up to half a bin of window
                // bias under Blackman; the parametric windows fall back
                // to Jacobsen, stated in result.Interpolation).
                double delta;
                double[] thdKernel = null;   // R7-1/F-08: set when the lobe fit succeeded — THD's ratio rides it
                InterpolationMethod used = interpolation;
                if (interpolation == InterpolationMethod.WindowMatched)
                {
                    double[] windowCoefficients = null;
                    try
                    {
                        windowCoefficients = WindowFunctions.Coefficients(window);
                    }
                    catch (ArgumentException)
                    {
                        // Kaiser/Gaussian: no cosine coefficients — the
                        // classic complex estimator takes over.
                    }
                    if (windowCoefficients != null)
                    {
                        double lobeAmplitude;
                        delta = PeakInterpolation.EstimateDeltaWindowMatched(
                            re, im, peakBin, windowCoefficients, clampDelta,
                            out lobeAmplitude);
                        result.LobeFitAmplitude = lobeAmplitude;   // R272: 0 unless the fit succeeded
                        if (lobeAmplitude > 0)
                        {
                            thdKernel = PeakInterpolation.CenteredLobeKernel(windowCoefficients);
                        }
                    }
                    else
                    {
                        delta = PeakInterpolation.EstimateDelta(
                            re, im, result.Amplitudes, peakBin,
                            InterpolationMethod.Jacobsen, clampDelta);
                        used = InterpolationMethod.Jacobsen;
                    }
                }
                else
                {
                    delta = PeakInterpolation.EstimateDelta(
                        re, im, result.Amplitudes, peakBin, interpolation, clampDelta);
                }
                result.Interpolation = used;
                result.FundamentalDeltaBins = delta;
                result.InterpolatedFundamentalHz = (peakBin + delta) * result.BinWidthHz;
                if (interpolation == InterpolationMethod.Parabolic)
                {
                    result.FundamentalAmplitude = PeakInterpolation.ParabolicAmplitude(
                        result.Amplitudes[peakBin - 1], result.Amplitudes[peakBin],
                        result.Amplitudes[peakBin + 1], delta);
                }

                double harmonicSquareSum = 0;
                // R274 (his from-scratch audit): the harmonics ride the
                // INTERPOLATED fundamental, not the raw integer bin. His
                // bench tone sits at bin 20.48 (50 Hz, 10 kS/s, 4096): the
                // old round(peakBin*h) law parked H8 at bin 160 while the
                // true harmonic lives at 163.84 — 3.8 bins away, reading
                // Hann's skirt at -50 dB instead of the lobe (H4 was off by
                // -36 dB; mirror_r274 part D). delta is exactly 0 under
                // InterpolationMethod.None, so those readings are unchanged.
                //
                // R7-1/F-08 (the cloud+GPT audit): THD's ratio is ONE law —
                // every term is estimated the way the FUNDAMENTAL is
                // estimated, never a corrected tone divided by (or beside)
                // raw bins. The old law divided the harmonic sum by the RAW
                // peak bin while the readouts carried the corrected
                // amplitude: two numbers on one screen disagreed about the
                // same tone, and an off-bin fundamental's scalloped peak
                // shrank the denominator and INFLATED THD (the 20.45-bin
                // bench class under Hann: the peak bin reads 0.876 of the
                // truth while H2/H3 sit near-bin — 25.012 % on a 22.361 %
                // truth, +12 % relative). The R277 audit's raw-ratio verdict
                // ("scalloping-cancelling, partially self-compensating")
                // holds only when the harmonics share the fundamental's
                // sub-bin scalloping — the 20.45 case proves they need not.
                // Under Parabolic every harmonic rides the same 3-point
                // parabola at its OWN sub-bin offset (FFTA's amplitude
                // correction applied uniformly); under a successful
                // WindowMatched fit every term rides the window's own lobe —
                // the denominator is the fit's scale (R272), the harmonics
                // divide by the lobe gain at their offset. None/Jacobsen/
                // Quinn refine the frequency only: their ratio stays the
                // raw-bin law, bit-identical to the R274 era (the on-bin
                // goldens read the same numbers).
                double fundamentalBins = peakBin + delta;
                for (int h = 2; h <= harmonicCount; h++)
                {
                    // R50 (S14-10, the alias item): THE ALIAS LAW — one law
                    // everywhere. A harmonic beyond Nyquist folds into the
                    // band (bins: b mod N, mirrored around N/2 — the exact
                    // bin-domain image of FftHarmonics.AliasFrequency) and
                    // is MEASURED at its alias: the ADC already folded the
                    // analog harmonic into the record (a 49.2 kHz 7th on a
                    // 48 kS/s run IS the 1.22 kHz bin); the old guard
                    // DROPPED it and silently under-read THD — the report's
                    // own inconsistency: Extract folded while MeasureCore
                    // dropped. Below Nyquist the fold is the identity —
                    // every below-Nyquist golden is bit-identical. A fold
                    // landing at DC (bin 0) or the Nyquist bin stays
                    // honestly unmeasured (indistinguishable from offset);
                    // a fold landing on another tone's bin reads the MERGED
                    // bin — the collision honesty (sampling itself merged
                    // the energies).
                    double harmonicBins = fundamentalBins * h;
                    double foldedBins = harmonicBins % n;
                    if (foldedBins > half) foldedBins = n - foldedBins;
                    int bin = (int)Math.Round(foldedBins, MidpointRounding.AwayFromZero);
                    double amplitude = 0;
                    if (bin >= 1 && bin < half)
                    {
                        amplitude = result.Amplitudes[bin];
                        if (interpolation == InterpolationMethod.Parabolic
                            && bin >= 2 && bin + 1 < half)
                        {
                            // the harmonic's own sub-bin offset — the same
                            // parabola the fundamental wears
                            amplitude = PeakInterpolation.ParabolicAmplitude(
                                result.Amplitudes[bin - 1], result.Amplitudes[bin],
                                result.Amplitudes[bin + 1], foldedBins - bin);
                        }
                        else if (thdKernel != null)
                        {
                            // the window's own lobe at the harmonic's
                            // sub-bin offset — the raw bin's scalloping undone
                            amplitude /= PeakInterpolation.WindowLobeGain(
                                thdKernel, foldedBins - bin);
                        }
                        harmonicSquareSum += amplitude * amplitude;
                    }
                    result.HarmonicAmplitudes[h - 2] = amplitude;
                }
                // R7-1/F-08: the denominator is the SAME amplitude the
                // readouts carry — the raw peak only where no amplitude
                // model exists (None/Jacobsen/Quinn; a failed WindowMatched
                // fit leaves LobeFitAmplitude 0 and falls back here too).
                double thdFundamental = peak;
                if (interpolation == InterpolationMethod.Parabolic)
                {
                    thdFundamental = result.FundamentalAmplitude;   // the parabola-corrected tone (set above)
                }
                else if (result.LobeFitAmplitude > 0)
                {
                    thdFundamental = result.LobeFitAmplitude;   // R272: the fit's scale is the tone's amplitude
                }
                result.ThdPercent = thdFundamental > 0
                    ? 100.0 * Math.Sqrt(harmonicSquareSum) / thdFundamental
                    : 0;
            }
            else
            {
                result.FundamentalHz = 0;
                result.FundamentalAmplitude = 0;
                result.ThdPercent = 0;
                result.FundamentalDeltaBins = 0;
                result.InterpolatedFundamentalHz = 0;
            }

            // R7-2 (the audit's floor item): the floor's robust core STAYS
            // the median of the band's dB (bins 1..half-1) — immune to any
            // contamination under half the band; a display floor on an
            // UNKNOWN spectrum cannot take the mean power (a full-scale
            // stranger tone +90 dB over the grass reads the mean +54 dB
            // high on a 4096-bin band — proven in the mirror). What the
            // audit flagged, fixed: (1) THE BIAS — for Gaussian noise the
            // bin power is exponential, so E[P] = median(P)/ln(2): the raw
            // median read 1.5917 dB below the MEAN NOISE POWER (the
            // audit's own 1.6 dB); the reported floor carries the exact
            // Rayleigh correction and reads the mean-power estimate now
            // (the DANL convention), the median's robustness intact.
            // (2) THE SORT — the median no longer sorts the band every
            // frame: the in-place Hoare selection picks the SAME element
            // the sort's middle picked, bit-identical (proven in the
            // mirror). One law, three sites (the SNR preset's floor and
            // the mask editor's level fit ride the same constant).
            var dbCopy = new double[Math.Max(1, half - 1)];
            for (int k = 1; k < half; k++)
            {
                dbCopy[k - 1] = result.Db[k];
            }
            result.NoiseFloorDb = MedianNoiseFloorDb(dbCopy);
            // R653 (A07): the ENBW-divided companion. Noise power per bin
            // is ENBW*sigma^2 (Parseval; Harris 1978), so a dB floor
            // carries exactly 10*log10(ENBW) of the window.
            result.NoiseFloorEnbwDb = result.NoiseFloorDb
                - 10.0 * Math.Log10(result.EnbwBins > 0 ? result.EnbwBins : 1.0);

            return result;
        }
    }
}
