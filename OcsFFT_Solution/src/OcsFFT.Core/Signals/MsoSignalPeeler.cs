// =====================================================================
// ENF OcsFFT — Core / Signals / MsoSignalPeeler.cs
// ---------------------------------------------------------------------------
// R185 — ADAPTIVE PHASE-LOCKED SIGNAL PEELER, ZERO-PHASE FILTER, AND
//        MODULATION RECOVERY ENGINE FOR MIXED SIGNAL OSCILLOSCOPE (MSO).
//
// Solves the real-world composite de-mixing problem ("برگشت به گذشته"):
// given a composite capture x[n] = s_1[n] + s_2[n] + s_3[n] + w[n] where the
// operator only knows APPROXIMATE carrier / modulation parameters and NEVER
// knows the initial carrier phase, modulation phase, or exact amplitude,
// naive subtraction fails (phase mismatch causes constructive addition or
// waveform distortion). This engine locks exact frequency, phase, and
// complex envelope before subtracting or decoding:
//
//   1. PeelToneHarmonics  — coarse-to-fine Golden-Section spectral lock +
//                           exact 2x2 normal-equation [I, Q] Least-Squares
//                           projection across 1..H harmonics.
//   2. PeelAmLayer        — sub-Hz carrier lock + reflected zero-phase
//                           (filtfilt) complex-baseband envelope lock +
//                           exact passband reconstruction & subtraction.
//   3. PeelFmLayer        — reflected zero-phase complex-passband capture +
//                           instantaneous phase trajectory + 2x2 constant-
//                           envelope Least-Squares projection & subtraction.
//   4. CancelReference    — symmetric 13-tap Wiener / FIR Least-Squares
//                           cross-channel gain, polarity & delay/phase lock.
//   5. ZeroPhaseFilter    — reflected 4th-order (filtfilt) zero-phase
//                           Butterworth LPF / HPF / BandPass / BandStop.
//   6. Demodulate         — AM Envelope, FM Frequency Discriminator,
//                           BPSK Costas 2*theta Squaring-Loop Phase Lock,
//                           and ASK/OOK adaptive slicer with bit recovery.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public enum MsoPeelerMode
    {
        PeelToneHarmonics = 0,
        PeelAmLayer = 1,
        PeelFmLayer = 2,
        CancelReferenceChannel = 3,
        ZeroPhaseLowPass = 4,
        ZeroPhaseHighPass = 5,
        ZeroPhaseBandPass = 6,
        ZeroPhaseBandStop = 7,
        DemodAmEnvelope = 8,
        DemodFmDiscriminator = 9,
        DemodBpskCostas = 10,
        DemodAskOok = 11,
        PeelAskLayer = 12,
        PeelBpskLayer = 13
    }

    public sealed class MsoPeelerRequest
    {
        public MsoPeelerMode Mode = MsoPeelerMode.PeelAmLayer;
        public double SampleRateHz = 200000.0;
        public double ApproxFreqHz = 20000.0;
        public double BandwidthOrModHz = 2500.0;
        public double SearchTolerancePct = 8.0;
        public int Harmonics = 1;
        public bool OutputExtractedLayer = false;

        /// <summary>R654 (MS-05): the KNOWN pattern, for the BPSK decode.
        /// A bit error rate measured without one is a self-graded exam —
        /// the row's own words were «با بردار مرجع». Null is the normal
        /// case and the result says so rather than inventing a number.
        /// </summary>
        public int[] ReferenceBits;

        /// <summary>R654 (MS-05): decode transitions instead of levels.
        /// Immune to the 180° phase ambiguity without any reference, at
        /// the measured price of 2p(1-p) in the raw error rate p.
        /// </summary>
        public bool DifferentialDecode = false;
    }

    /// <summary>R648 (MS-07): how much the locked frequency is worth.
    ///
    /// The peeler's lock ALWAYS returned a double. With fewer than eight
    /// samples that double was 0.5*(fLo+fHi) - the midpoint of the
    /// user's own search band, handed back as if it had been measured -
    /// and on a record with no tone in it at all the double is the
    /// argmax of noise. Both reached the window as "Fc=3.500 kHz".
    ///
    /// The statistic is the prominence of the chosen peak over the
    /// MEDIAN of the search band, in dB, taken from the spectrum the
    /// lock already builds, so it costs one pass over a band that is
    /// already in memory.
    ///
    /// THE FLOOR IS MEASURED, NOT CHOSEN (tools/mirrors/mirror_r648_lock_quality.py,
    /// 8192-sample records at 1 MS/s over an 820-bin band), PER SNR ROW:
    ///   * a row in which every one of the trials lands inside half a
    ///     record bin - every row down to -18 dB SNR - never scores
    ///     below 16.04 dB;
    ///   * rows that are wrong by whole bins (-24 dB SNR and below,
    ///     where the error jumps to 268 bins) never median above
    ///     10.84 dB;
    ///   * 200 noise-only records, no tone present, never score above
    ///     12.81 dB.
    ///
    /// R649 CORRECTION - READ THIS BEFORE TRUSTING THE NUMBER. Those are
    /// statements about POPULATIONS, not about one lock. Under a
    /// per-trial test the two populations OVERLAP: an individual
    /// accurate lock can score as low as 10.25 dB while an individual
    /// broken one reaches 11.16 dB (mirror_r648_lock_quality.py L17).
    /// So this is a PRESENCE screen - it answers "was there a carrier
    /// here at all" - and it is NOT a guarantee that a lock above the
    /// floor is accurate. The error it makes is the safe one: a good
    /// lock that scores low is flagged as not found, never the
    /// reverse. The product prints the dB number itself so the reader
    /// can judge rather than trust a label.</summary>
    public struct LockQuality
    {
        /// <summary>False when no measurement happened at all and the
        /// frequency is a fabrication (too few samples, an empty band,
        /// or no spectral energy to compare against).</summary>
        public bool Measured;
        /// <summary>Peak over band-median, in dB. NaN when !Measured.</summary>
        public double ProminenceDb;
        /// <summary>Why it was not measured. Null when it was.</summary>
        public string Reason;

        /// <summary>The measured boundary for the Welch-band tone lock
        /// (R648). See the class remark.</summary>
        public const double FloorDb = 14.0;

        /// <summary>R649: the measured boundary for the squaring-loop
        /// lock, whose prominence is taken over the 97 points of its own
        /// coarse scan rather than over an 820-bin Welch band. It is a
        /// DIFFERENT statistic and it was measured separately
        /// (tools/mirrors/mirror_r649_costas_quality.py): 200 noise-only
        /// records never exceed 12.59 dB, and at every SNR where the
        /// lock is reliable - all 24 trials inside half a resolution
        /// cell, down to -13 dB SNR - the worst score is still 18.93 dB.
        /// 15 dB sits between them, 2.4 dB above the measured noise
        /// ceiling and 3.9 dB below the reliable worst case. Like
        /// FloorDb it is a PRESENCE screen: per individual trial the
        /// accurate and broken populations overlap here too, and this
        /// round says so rather than selling the number as a
        /// guarantee.</summary>
        public const double ScanFloorDb = 15.0;

        /// <summary>R650: the measured boundary for the FM paths, whose
        /// statistic is neither of the other two. An FM carrier has a
        /// CONSTANT ENVELOPE by definition - the modulation is in the
        /// phase - so the evidence is 20*log10(mean|z| / std|z|) over
        /// the baseband the demodulator has already built.
        ///
        /// THIS FLOOR HAS A THEORETICAL ANCHOR, which neither of the
        /// others had: the envelope of a Gaussian baseband is Rayleigh,
        /// whose mean/std ratio is 1.913 - that is 5.64 dB - no matter
        /// what bandwidth it was filtered to. Measured through the
        /// product's own filter (mirror_r650_fm_quality.py): 5.62 dB at
        /// a 40 kHz cutoff, 5.18 dB at 12 kHz and 2.21 dB at 4 kHz,
        /// where the band carries only about sixteen independent
        /// samples. The narrow case errs DOWNWARD, away from a false
        /// carrier. Over 40 noise-only records the ceiling was 6.09 dB,
        /// while every SNR at which the carrier is recovered reliably
        /// scores at least 19.01 dB. 12 dB sits between them with
        /// 5.9 dB of clearance above the noise and 7.0 dB below the
        /// reliable worst case - the widest margin of the three.</summary>
        public const double EnvelopeFloorDb = 12.0;

        /// <summary>The floor this particular measurement was judged
        /// against - the three statistics do not share one.</summary>
        public double AppliedFloorDb;

        /// <summary>R667 (MS-03): the strongest OTHER peak in the search
        /// band, in dB below the chosen one, measured outside the chosen
        /// peak's own main lobe. NaN when it was not measured.
        ///
        /// Prominence over a band median answers "is anything here?".
        /// It does not answer "was there a second thing just as big?",
        /// and with two tones in the band the median stays down in the
        /// noise, so a 50 dB prominence is reported for a lock that is
        /// a coin toss. The two statistics are not interchangeable and
        /// this round stops pretending the first one covers the
        /// second.</summary>
        public double CompetitorDb;

        /// <summary>R667 (MS-03): how far clear of the runner-up the
        /// chosen peak must be before the answer is called unambiguous.
        ///
        /// This is a RESOLUTION statement, not a noise one. Two tones
        /// inside one main lobe are not two peaks - the transform
        /// cannot separate them - so the competitor search excludes the
        /// lobe and what is left is genuinely resolvable. A 6 dB margin
        /// means the loser carries at most a quarter of the winner's
        /// power; below that the ordering of two independent noisy
        /// estimates is not reliable, and the honest report is
        /// "ambiguous", not a frequency with no warning attached.</summary>
        public const double AmbiguityMarginDb = 6.0;

        /// <summary>R667 (MS-03): true when a second, resolvable peak
        /// sits within AmbiguityMarginDb of the one that was picked.
        /// False when nothing competed, and false when there was no
        /// competitor measurement at all - absence of evidence is not
        /// reported as evidence of ambiguity.</summary>
        public bool Ambiguous
        {
            get
            {
                return Measured && !double.IsNaN(CompetitorDb)
                    && CompetitorDb < AmbiguityMarginDb;
            }
        }

        /// <summary>R667 (MS-03): true when the fine stage stopped on an
        /// edge of the span it was given rather than on a peak inside
        /// it - which means the real maximum is OUTSIDE the span and the
        /// coarse stage pointed the wrong way. The number returned is
        /// then a boundary, not a measurement.</summary>
        public bool PinnedToSpanEdge;

        public bool AboveFloor
        {
            get { return Measured && ProminenceDb >= AppliedFloorDb; }
        }

        /// <summary>R667 (MS-03): every reason to distrust the number,
        /// in one place. A caller that only ever asked AboveFloor was
        /// told nothing about competing peaks or a pinned refinement.</summary>
        public bool Trustworthy
        {
            get { return AboveFloor && !Ambiguous && !PinnedToSpanEdge; }
        }

        public static LockQuality NotMeasured(string reason)
        {
            return new LockQuality
            {
                Measured = false,
                ProminenceDb = double.NaN,
                AppliedFloorDb = double.NaN,
                // R667 (MS-03): NaN, never 0. A default-constructed
                // double here would read as "a competitor of exactly
                // equal power" and mark every lock in the product
                // ambiguous - the opposite of the honesty this field
                // exists for.
                CompetitorDb = double.NaN,
                PinnedToSpanEdge = false,
                Reason = reason
            };
        }

        public static LockQuality From(double prominenceDb)
        {
            return From(prominenceDb, FloorDb);
        }

        /// <summary>R649: the same measurement judged against the floor
        /// that was measured for THIS statistic.</summary>
        public static LockQuality From(double prominenceDb, double floorDb)
        {
            if (double.IsNaN(prominenceDb) || double.IsInfinity(prominenceDb))
                return NotMeasured("no spectral energy in the search band");
            return new LockQuality
            {
                Measured = true,
                ProminenceDb = prominenceDb,
                AppliedFloorDb = floorDb,
                // R667 (MS-03): not measured here. The caller that CAN
                // measure it (the Welch band lock) fills it in; the
                // squaring-loop and envelope statistics do not have a
                // comparable grid to search, and NaN says exactly that
                // rather than inventing a margin.
                CompetitorDb = double.NaN,
                PinnedToSpanEdge = false,
                Reason = null
            };
        }

        /// <summary>The phrase the window shows. A weak lock is not
        /// hidden and not silently dropped - it is printed with the
        /// number that makes it weak.</summary>
        public string Describe()
        {
            if (!Measured)
                return "lock NOT MEASURED (" + (Reason ?? "unknown") + ")";
            string q = ProminenceDb.ToString("0.0", CultureInfo.InvariantCulture);
            // R667 (MS-03): a lock that cleared the floor can still be
            // the wrong one of two peaks, or a span boundary rather than
            // a maximum. Saying only "lock OK" in those cases is the
            // defect, not the formatting.
            if (Ambiguous)
            {
                return "lock AMBIGUOUS (" + q + " dB prominence, but a second peak is only "
                    + CompetitorDb.ToString("0.0", CultureInfo.InvariantCulture)
                    + " dB down - under the "
                    + AmbiguityMarginDb.ToString("0", CultureInfo.InvariantCulture)
                    + " dB resolvable margin)";
            }
            if (PinnedToSpanEdge)
            {
                return "lock PINNED TO SPAN EDGE (" + q
                    + " dB prominence; the refinement stopped on a boundary, "
                    + "so the true peak lies outside the span the coarse stage chose)";
            }
            // R667 (MS-03): the ONE verdict, read here rather than
            // re-derived. Trustworthy is the AND of the three clauses
            // above, so this branch and the two before it cannot drift
            // apart from what the rest of the product is told.
            if (Trustworthy) return "lock " + q + " dB";
            return "lock " + q + " dB - BELOW the "
                + AppliedFloorDb.ToString("0", CultureInfo.InvariantCulture)
                + " dB floor; treat as NOT FOUND";
        }
    }

    public sealed class MsoPeelerResult
    {
        public double[] OutputSamples;
        public double[] ExtractedComponent;
        public double LockedFrequencyHz;
        public double LockedPhaseDeg;
        public double LockedAmplitudeVolts;
        public double InputRmsVolts;
        public double OutputRmsVolts;
        public double SuppressionDb;
        public string DecodedBitsPreview;
        public string TelemetrySummary;
        /// <summary>R648 (MS-07): the prominence behind LockedFrequencyHz,
        /// in dB, or NaN when the frequency was not measured from a
        /// spectrum at all. A reader that only wants the number can have
        /// it without parsing the summary string.</summary>
        public double LockQualityDb;

        /// <summary>R654 (MS-05): the measured bit error rate, or NaN
        /// when no reference vector was supplied. NaN is the honest
        /// answer, and it is not zero.</summary>
        public double BitErrorRate = double.NaN;

        /// <summary>R654 (MS-05): how many bits that BER was measured
        /// over — a rate without a denominator is a rumour.</summary>
        public int BitsCompared;

        /// <summary>R654 (MS-05): true when the recovered stream had to
        /// be inverted to match the reference — the 180° ambiguity, named
        /// instead of silently halving or doubling the BER.</summary>
        public bool PhaseInverted;

        /// <summary>R654 (MS-05): the eye opening at the recovered
        /// instants, and whether it is open enough to trust the bits.
        /// </summary>
        public double EyeOpening = double.NaN;
        public bool SymbolClockLocked;
    }

    public static class MsoSignalPeeler
    {
        public static string ModeDisplayName(MsoPeelerMode mode)
        {
            switch (mode)
            {
                case MsoPeelerMode.PeelToneHarmonics: return "Peel Tone + Harmonics (Phase-Lock)";
                case MsoPeelerMode.PeelAmLayer: return "Peel AM Layer (Carrier + Sidebands)";
                case MsoPeelerMode.PeelAskLayer: return "Peel ASK / OOK Layer (Exact Gate Lock)";
                case MsoPeelerMode.PeelFmLayer: return "Peel FM Layer (Inst-Phase Lock)";
                case MsoPeelerMode.PeelBpskLayer: return "Peel BPSK Layer (Costas Symbol Lock)";
                case MsoPeelerMode.CancelReferenceChannel: return "Cancel Ref B (41-Tap Wiener)";
                case MsoPeelerMode.ZeroPhaseLowPass: return "Zero-Phase LPF (filtfilt 0\u00b0)";
                case MsoPeelerMode.ZeroPhaseHighPass: return "Zero-Phase HPF (filtfilt 0\u00b0)";
                case MsoPeelerMode.ZeroPhaseBandPass: return "Zero-Phase Band-Pass (0\u00b0)";
                case MsoPeelerMode.ZeroPhaseBandStop: return "Zero-Phase Notch / Band-Stop (0\u00b0)";
                case MsoPeelerMode.DemodAmEnvelope: return "Demod AM \u2192 Envelope Wave";
                case MsoPeelerMode.DemodFmDiscriminator: return "Demod FM \u2192 Freq Discriminator";
                case MsoPeelerMode.DemodBpskCostas: return "Decode BPSK (Costas Phase-Lock)";
                case MsoPeelerMode.DemodAskOok: return "Decode ASK / OOK \u2192 Bits";
                default: return mode.ToString();
            }
        }

        public static bool UsesReferenceChannel(MsoPeelerMode mode)
        {
            return mode == MsoPeelerMode.CancelReferenceChannel;
        }

        public static bool IsDemodMode(MsoPeelerMode mode)
        {
            return mode == MsoPeelerMode.DemodAmEnvelope
                || mode == MsoPeelerMode.DemodFmDiscriminator
                || mode == MsoPeelerMode.DemodBpskCostas
                || mode == MsoPeelerMode.DemodAskOok;
        }

        public static bool UsesPrimaryFrequencyParam(MsoPeelerMode mode)
        {
            return mode != MsoPeelerMode.CancelReferenceChannel;
        }

        public static bool UsesBandwidthParam(MsoPeelerMode mode)
        {
            switch (mode)
            {
                case MsoPeelerMode.PeelToneHarmonics:
                case MsoPeelerMode.CancelReferenceChannel:
                case MsoPeelerMode.ZeroPhaseLowPass:
                case MsoPeelerMode.ZeroPhaseHighPass:
                    return false;
                default:
                    return true;
            }
        }

        public static bool UsesToleranceParam(MsoPeelerMode mode)
        {
            switch (mode)
            {
                case MsoPeelerMode.PeelToneHarmonics:
                case MsoPeelerMode.PeelAmLayer:
                case MsoPeelerMode.PeelAskLayer:
                case MsoPeelerMode.PeelFmLayer:
                case MsoPeelerMode.PeelBpskLayer:
                case MsoPeelerMode.DemodAmEnvelope:
                case MsoPeelerMode.DemodBpskCostas:
                case MsoPeelerMode.DemodAskOok:
                    return true;
                default:
                    return false;
            }
        }

        public static bool UsesHarmonicsParam(MsoPeelerMode mode)
        {
            return mode == MsoPeelerMode.PeelToneHarmonics || mode == MsoPeelerMode.PeelAmLayer;
        }

        public static bool SupportsOutputLayerToggle(MsoPeelerMode mode)
        {
            switch (mode)
            {
                case MsoPeelerMode.PeelToneHarmonics:
                case MsoPeelerMode.PeelAmLayer:
                case MsoPeelerMode.PeelAskLayer:
                case MsoPeelerMode.PeelFmLayer:
                case MsoPeelerMode.PeelBpskLayer:
                case MsoPeelerMode.CancelReferenceChannel:
                    return true;
                default:
                    return false;
            }
        }

        public static string PrimaryFrequencyLabel(MsoPeelerMode mode)
        {
            switch (mode)
            {
                case MsoPeelerMode.PeelToneHarmonics: return "Tone (Hz):";
                case MsoPeelerMode.ZeroPhaseLowPass:
                case MsoPeelerMode.ZeroPhaseHighPass: return "Cutoff (Hz):";
                case MsoPeelerMode.ZeroPhaseBandPass:
                case MsoPeelerMode.ZeroPhaseBandStop: return "Center (Hz):";
                default: return "Carrier (Hz):";
            }
        }

        public static string SecondaryBandwidthLabel(MsoPeelerMode mode)
        {
            switch (mode)
            {
                case MsoPeelerMode.PeelAmLayer:
                case MsoPeelerMode.DemodAmEnvelope: return "Mod/BW (Hz):";
                case MsoPeelerMode.PeelAskLayer:
                case MsoPeelerMode.DemodAskOok: return "Mod/Sym (Hz):";
                case MsoPeelerMode.PeelBpskLayer:
                case MsoPeelerMode.DemodBpskCostas: return "Sym Rate (Bd):";
                case MsoPeelerMode.PeelFmLayer:
                case MsoPeelerMode.DemodFmDiscriminator: return "Dev/BW (Hz):";
                default: return "Half-BW (Hz):";
            }
        }

        public static string HarmonicsParamLabel(MsoPeelerMode mode)
        {
            return mode == MsoPeelerMode.PeelAmLayer ? "SB:" : "Harm:";
        }

        /// <summary>Estimate candidate carrier and modulation frequencies from a waveform.
        /// This is a heuristic, not evidence of a physical signal or guaranteed lock;
        /// callers must check the boolean result before using the output parameters.</summary>
        public static bool AutoEstimateCarrierAndMod(
            double[] input,
            double fs,
            MsoPeelerMode mode,
            out double carrierHz,
            out double bwOrModHz)
        {
            carrierHz = 3500.0;
            bwOrModHz = 250.0;
            if (mode < MsoPeelerMode.PeelToneHarmonics || mode > MsoPeelerMode.PeelBpskLayer
                || input == null || input.Length < 32 || !IsFinite(fs) || !(fs > 10.0)) return false;
            for (int i = 0; i < input.Length; i++)
                if (!IsFinite(input[i])) return false;

            int n = input.Length;
            double mean = ComputeMean(input);
            if (!IsFinite(mean)) return false;
            var xAc = new double[n];
            double energy = 0.0;
            for (int i = 0; i < n; i++)
            {
                double d = input[i] - mean;
                xAc[i] = d;
                energy += d * d;
            }
            if (!IsFinite(energy) || energy <= 1e-18) return false;

            double nyq = 0.48 * fs;
            double fMin = Math.Max(15.0, 2.5 * fs / n);
            double fMax = Math.Min(nyq, 0.45 * fs);
            if (fMax <= fMin) return false;

            // Full-band alias-free Hann Welch Radix-2 FFT power spectrum (zero blind spots across [0 .. fs/2]!)
            int fftLen;
            int segLen;
            double[] specP = ComputeHannWelchSpectrum(xAc, true, out fftLen, out segLen);
            double df = fs / fftLen;
            int bMin = Math.Max(2, (int)Math.Ceiling(fMin / df));
            int bMax = Math.Min(specP.Length - 2, (int)Math.Floor(fMax / df));
            if (bMax <= bMin) return false;

            double maxGridP = 0.0;
            for (int b = bMin; b <= bMax; b++)
            {
                if (specP[b] > maxGridP) maxGridP = specP[b];
            }
            if (maxGridP <= 1e-18) return false;

            // Collect up to 6 well-separated spectral peak candidates across ALL FFT bins
            var peaks = new List<KeyValuePair<double, double>>();
            double minSepHz = Math.Max(180.0, 4.0 * fs / Math.Max(16, segLen));
            for (int pass = 0; pass < 6; pass++)
            {
                int bestB = -1;
                double bestP = 0.02 * maxGridP; // at least -17 dB relative to strongest line
                for (int b = bMin; b <= bMax; b++)
                {
                    double p = specP[b];
                    if (p >= specP[b - 1] && p >= specP[b + 1] && p > bestP)
                    {
                        double candHz = b * df;
                        bool tooClose = false;
                        for (int q = 0; q < peaks.Count; q++)
                        {
                            if (Math.Abs(candHz - peaks[q].Key) < minSepHz) { tooClose = true; break; }
                        }
                        if (!tooClose)
                        {
                            bestP = p;
                            bestB = b;
                        }
                    }
                }
                if (bestB < 0) break;
                double refined = LockToneFrequencyHz(xAc, fs,
                    Math.Max(fMin, (bestB - 2.0) * df),
                    Math.Min(fMax, (bestB + 2.0) * df));
                peaks.Add(new KeyValuePair<double, double>(refined, bestP));
            }
            if (peaks.Count == 0) return false;

            if (mode == MsoPeelerMode.PeelToneHarmonics
                || mode == MsoPeelerMode.ZeroPhaseLowPass
                || mode == MsoPeelerMode.ZeroPhaseHighPass)
            {
                carrierHz = Math.Round(peaks[0].Key, 2);
                bwOrModHz = Math.Round(Math.Max(50.0, 0.10 * carrierHz), 1);
                return true;
            }

            // For modulated modes (AM / ASK / FM / BPSK), score each candidate peak by its
            // carrier-subtracted symmetric sideband power so a modulated 3.5 kHz / 5 kHz carrier
            // is automatically preferred over an unmodulated 1.0 kHz base sine even on short captures!
            double bestModScore = 0.0;
            double chosenFc = peaks[0].Key;
            double chosenFm = Math.Max(50.0, Math.Round(0.08 * chosenFc, 1));
            for (int q = 0; q < peaks.Count; q++)
            {
                double fcCand = peaks[q].Key;
                if (fcCand < 80.0) continue;
                double fmEst;
                double sbPower = ScanSymmetricSidebandPeakHz(xAc, fs, fcCand,
                    15.0, Math.Min(0.45 * fcCand, 8000.0), out fmEst);
                if (sbPower <= 0.0) continue;
                double score = sbPower * (1.0 + 0.15 * Math.Log10(Math.Max(1.0, fcCand / 100.0)));
                if (score > bestModScore)
                {
                    bestModScore = score;
                    chosenFc = fcCand;
                    chosenFm = fmEst;
                }
            }

            // If no peak exhibited distinct sidebands, pick the highest-frequency strong carrier
            if (bestModScore <= 0.0 && peaks.Count > 1)
            {
                double hiF = peaks[0].Key;
                for (int q = 1; q < peaks.Count; q++)
                {
                    if (peaks[q].Value >= 0.15 * maxGridP && peaks[q].Key > hiF)
                    {
                        hiF = peaks[q].Key;
                    }
                }
                chosenFc = hiF;
                chosenFm = Math.Max(50.0, 0.08 * chosenFc);
            }

            carrierHz = Math.Round(chosenFc, 2);
            bwOrModHz = Math.Round(Clamp(chosenFm, 5.0, 0.45 * carrierHz), 2);
            return true;
        }

        /// <summary>Process one contiguous, finite input on the stated sample
        /// grid. An unavailable result has null arrays, NaN telemetry and a
        /// reason; it must not be cascaded or graphed as measured samples.</summary>
        public static MsoPeelerResult Process(double[] input, double[] referenceB, MsoPeelerRequest req)
        {
            if (req == null) throw new ArgumentNullException("req");
            if (input == null || input.Length == 0) return Unavailable("Source A has no samples.");
            if (req.Mode < MsoPeelerMode.PeelToneHarmonics || req.Mode > MsoPeelerMode.PeelBpskLayer)
                return Unavailable("Unknown Peeler mode.");
            if (!IsFinite(req.SampleRateHz) || !(req.SampleRateHz > 1.0))
                return Unavailable("The Peeler sample rate must be finite and greater than 1 S/s.");
            if (UsesPrimaryFrequencyParam(req.Mode) && !IsFinite(req.ApproxFreqHz))
                return Unavailable("The Peeler frequency parameter is not finite.");
            if (UsesBandwidthParam(req.Mode) && !IsFinite(req.BandwidthOrModHz))
                return Unavailable("The Peeler bandwidth/modulation parameter is not finite.");
            if (UsesToleranceParam(req.Mode) && !IsFinite(req.SearchTolerancePct))
                return Unavailable("The Peeler search tolerance is not finite.");

            int n = input.Length;
            // Quadrature and Costas paths keep many n-sized intermediate
            // buffers alive together. Refuse an unsafe workload before
            // allocating/copying input, rather than risking process OOM.
            if (n > 1048576)
                return Unavailable("Peeler depth exceeds 1,048,576 samples; crop to a contiguous window before running this memory-intensive stage.");
            if (n > 262144 && (req.Mode == MsoPeelerMode.PeelFmLayer
                || req.Mode == MsoPeelerMode.PeelBpskLayer
                || req.Mode == MsoPeelerMode.DemodFmDiscriminator
                || req.Mode == MsoPeelerMode.DemodBpskCostas))
                return Unavailable("FM/BPSK Peeler depth exceeds 262,144 samples; crop to a contiguous window to avoid excessive intermediate-buffer memory.");
            var cleanIn = new double[n];
            for (int i = 0; i < n; i++)
            {
                double v = input[i];
                if (!IsFinite(v))
                    return Unavailable("Source A contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                cleanIn[i] = v;
            }
            double[] cleanRef = null;
            if (UsesReferenceChannel(req.Mode))
            {
                if (referenceB == null || referenceB.Length != n)
                    return Unavailable("Reference B is missing or has a different sample count; alignment is unknown.");
                cleanRef = new double[n];
                for (int i = 0; i < n; i++)
                {
                    double v = referenceB[i];
                    if (!IsFinite(v))
                        return Unavailable("Reference B contains a non-finite sample at index " + i.ToString(CultureInfo.InvariantCulture) + ".");
                    cleanRef[i] = v;
                }
            }

            // R648 (MS-07): below eight samples LockToneFrequencyHz
            // returns the MIDPOINT OF THE SEARCH BAND - the caller's own
            // parameter, handed back as a measurement. A record that
            // short cannot locate a tone, so the mode that needs one
            // refuses here instead of inventing an answer downstream.
            if (UsesPrimaryFrequencyParam(req.Mode) && n < 8)
                return Unavailable("Source A has " + n.ToString(CultureInfo.InvariantCulture)
                    + " samples; at least 8 are needed before a tone can be located, "
                    + "and a shorter record would only return the middle of the search band.");

            double fs = req.SampleRateHz;
            double inRms = ComputeRmsAc(cleanIn);
            if (!IsFinite(inRms)) return Unavailable("Input RMS is outside the finite numerical range.");
            MsoPeelerResult result;
            try
            {
                switch (req.Mode)
                {
                    case MsoPeelerMode.PeelToneHarmonics:
                        result = RunPeelToneHarmonics(cleanIn, fs, req, inRms); break;
                    case MsoPeelerMode.PeelAmLayer:
                        result = RunPeelAmLayer(cleanIn, fs, req, inRms); break;
                    case MsoPeelerMode.PeelAskLayer:
                        result = RunPeelAskLayer(cleanIn, fs, req, inRms); break;
                    case MsoPeelerMode.PeelFmLayer:
                        result = RunPeelFmLayer(cleanIn, fs, req, inRms); break;
                    case MsoPeelerMode.PeelBpskLayer:
                        result = RunPeelBpskLayer(cleanIn, fs, req, inRms); break;
                    case MsoPeelerMode.CancelReferenceChannel:
                        result = RunCancelReference(cleanIn, cleanRef, fs, req, inRms); break;
                    case MsoPeelerMode.ZeroPhaseLowPass:
                    case MsoPeelerMode.ZeroPhaseHighPass:
                    case MsoPeelerMode.ZeroPhaseBandPass:
                    case MsoPeelerMode.ZeroPhaseBandStop:
                        result = RunZeroPhaseFilter(cleanIn, fs, req, inRms); break;
                    case MsoPeelerMode.DemodAmEnvelope:
                        result = RunDemodAm(cleanIn, fs, req, inRms); break;
                    case MsoPeelerMode.DemodFmDiscriminator:
                        result = RunDemodFm(cleanIn, fs, req, inRms); break;
                    case MsoPeelerMode.DemodBpskCostas:
                        result = RunDemodBpsk(cleanIn, fs, req, inRms); break;
                    case MsoPeelerMode.DemodAskOok:
                        result = RunDemodAsk(cleanIn, fs, req, inRms); break;
                    default:
                        return Unavailable("Unknown Peeler mode.");
                }
            }
            catch (InvalidOperationException ex)
            {
                return Unavailable("Numerical fit failed: " + ex.Message);
            }
            if (result == null || result.OutputSamples == null || result.OutputSamples.Length != n
                || result.ExtractedComponent == null || result.ExtractedComponent.Length != n
                || !IsFinite(result.LockedFrequencyHz) || !IsFinite(result.LockedPhaseDeg)
                || !IsFinite(result.LockedAmplitudeVolts) || !IsFinite(result.InputRmsVolts)
                || !IsFinite(result.OutputRmsVolts) || !IsFinite(result.SuppressionDb))
                return Unavailable("Peeler output or telemetry is outside the finite numerical range.");
            for (int i = 0; i < n; i++)
                if (!IsFinite(result.OutputSamples[i]) || !IsFinite(result.ExtractedComponent[i]))
                    return Unavailable("Peeler output is non-finite at sample " + i.ToString(CultureInfo.InvariantCulture) + ".");
            if (n > 65536 && result.TelemetrySummary != null)
                result.TelemetrySummary += " · Welch search (when used): FFT 65,536, segment 65,536; bin spacing "
                    + (fs / 65536.0).ToString("0.###", CultureInfo.InvariantCulture)
                    + " Hz; longer input does not improve Welch bin spacing (tone fit may refine).";
            return result;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static MsoPeelerResult Unavailable(string reason)
        {
            return new MsoPeelerResult
            {
                OutputSamples = null, ExtractedComponent = null,
                LockedFrequencyHz = double.NaN, LockedPhaseDeg = double.NaN,
                LockedAmplitudeVolts = double.NaN, InputRmsVolts = double.NaN,
                OutputRmsVolts = double.NaN, SuppressionDb = double.NaN,
                LockQualityDb = double.NaN,
                DecodedBitsPreview = "", TelemetrySummary = "Unavailable: " + reason
            };
        }

        // ---- 1. Tone + Harmonics Exact VARPRO + Joint Gram Peeler ---------

        private static MsoPeelerResult RunPeelToneHarmonics(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.495 * fs;
            double fApprox = Clamp(req.ApproxFreqHz, 0.1, nyq);
            double tol = Clamp(req.SearchTolerancePct, 0.05, 45.0) * 0.01;
            double fLo = Math.Max(0.05, fApprox * (1.0 - tol));
            double fHi = Math.Min(nyq, fApprox * (1.0 + tol));
            LockQuality lockQ;
            double fCoarse = LockToneFrequencyHz(x, fs, fLo, fHi, out lockQ);

            int maxH = Math.Max(1, Math.Min(9, req.Harmonics));
            int activeH = 0;
            for (int h = 1; h <= maxH; h++)
            {
                if (h * fCoarse < nyq) activeH = h;
                else break;
            }
            if (activeH < 1) activeH = 1;

            // R186 VARPRO: refine fundamental fLock by maximizing exact joint multi-harmonic
            // projection energy over [fCoarse - 1.5*fs/N, fCoarse + 1.5*fs/N].
            double fLock = RefineVarproFundamentalHz(x, fs, fCoarse, fLo, fHi, activeH, nyq);

            activeH = 0;
            for (int h = 1; h <= maxH; h++)
            {
                if (h * fLock < nyq) activeH = h;
                else break;
            }
            if (activeH < 1) activeH = 1;

            double[] coeffs = SolveHarmonicGramSystem(x, fs, fLock, activeH);
            // coeffs layout: [0]=DC, [2*(h-1)+1]=cos(h*w*n), [2*(h-1)+2]=sin(h*w*n)
            double a1 = coeffs[1];
            double b1 = coeffs[2];
            double fundAmp = Math.Sqrt(a1 * a1 + b1 * b1);
            double fundPhaseDeg = Math.Atan2(-b1, a1) * (180.0 / Math.PI);

            var extracted = new double[n];
            var cleaned = new double[n];
            double w0 = 2.0 * Math.PI * fLock / fs;
            for (int i = 0; i < n; i++)
            {
                double baseAng = w0 * i;
                double sumH = 0.0;
                for (int h = 1; h <= activeH; h++)
                {
                    double ang = h * baseAng;
                    sumH += coeffs[2 * h - 1] * Math.Cos(ang) + coeffs[2 * h] * Math.Sin(ang);
                }
                extracted[i] = sumH;
                cleaned[i] = x[i] - sumH;
            }

            return BuildPeelResult(req, cleaned, extracted, fLock, fundPhaseDeg, fundAmp, inRms,
                "VARPRO Tone Lock " + FormatHz(fLock) + " (H=" + activeH.ToString(CultureInfo.InvariantCulture) + ")",
                lockQ);
        }

        // ---- 2. Joint Symmetric-Sideband VARPRO + Interferer-Guarded AM Peeler

        private static MsoPeelerResult RunPeelAmLayer(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.49 * fs;
            double fApprox = Clamp(req.ApproxFreqHz, 1.0, nyq);
            double tol = Clamp(req.SearchTolerancePct, 0.1, 40.0) * 0.01;
            double fLo = Math.Max(0.5, fApprox * (1.0 - tol));
            double fHi = Math.Min(nyq, fApprox * (1.0 + tol));
            LockQuality lockQ;
            double fCoarse = LockToneFrequencyHz(x, fs, fLo, fHi, out lockQ);
            double fLock = RefineVarproFundamentalHz(x, fs, fCoarse, fLo, fHi, 1, nyq);

            double meanX = ComputeMean(x);
            var xAc = new double[n];
            for (int i = 0; i < n; i++) xAc[i] = x[i] - meanX;

            double userBw = Math.Max(2.0, req.BandwidthOrModHz);
            double bwSafe = DetectInterfererSafeAmBw(xAc, fs, fLock, userBw);
            int maxSbOrder = Math.Max(1, Math.Min(5, req.Harmonics));

            // Attempt exact periodic sideband (Fc +- k*Fm) Joint Oblique VARPRO lock first:
            // carrier-subtracted LSB*USB geometric-mean detection + oblique out-of-band interferer
            // nulling eliminates carrier mainlobe self-locking and finite-window base-tone leakage!
            double fmMin = Math.Max(1.85 * fs / Math.Max(16, n), 2.0);
            double fmMax = Clamp(userBw * 1.45, Math.Max(fmMin + 1.0, 3.0 * fs / Math.Max(16, n)),
                Math.Min(0.44 * fs, 0.85 * fLock));

            if (fmMax > fmMin + 0.5)
            {
                double fmCoarse;
                double symPeak = ScanSymmetricSidebandPeakHz(xAc, fs, fLock, fmMin, fmMax, out fmCoarse);
                if (symPeak > 0.0)
                {
                    List<double[]> intCols = ExtractOutOfBandToneCols(
                        xAc, fs, fLock, Math.Max(bwSafe * 1.15, 120.0), 4);
                    int lockOrder = Math.Max(1, Math.Min(2, maxSbOrder));
                    double dfBin = fs / Math.Max(16, n);
                    double fmSpan = Math.Max(1.8 * dfBin, 0.04 * fmCoarse);
                    double fmLock = GoldenSectionMax(
                        delegate(double fm) { return EvalAmSidebandEnergy(xAc, fs, fLock, fm, lockOrder, nyq, intCols); },
                        Math.Max(fmMin, fmCoarse - fmSpan),
                        Math.Min(fmMax, fmCoarse + fmSpan),
                        24);
                    double fcLock2 = GoldenSectionMax(
                        delegate(double fc) { return EvalAmSidebandEnergy(xAc, fs, fc, fmLock, lockOrder, nyq, intCols); },
                        Math.Max(fLo, fLock - 1.2 * dfBin),
                        Math.Min(fHi, fLock + 1.2 * dfBin),
                        20);

                    double[] paramExtracted;
                    double paramCarrierAmp, paramCarrierPhaseDeg;
                    SolveAmSidebandProjection(xAc, fs, fcLock2, fmLock, maxSbOrder, nyq, intCols,
                        out paramExtracted, out paramCarrierAmp, out paramCarrierPhaseDeg);

                    // Verify whether parametric sidebands captured the envelope inside bwSafe
                    // (for periodic Sine/Multi-tone AM this captures >98% with 0.000 dB filter droop
                    // and zero boundary distortion; broadband speech/PRBS falls through to filtfilt!).
                    var residualCheck = new double[n];
                    for (int i = 0; i < n; i++) residualCheck[i] = xAc[i] - paramExtracted[i];

                    double checkBw = Math.Min(bwSafe, Math.Max(1.35 * fmLock * maxSbOrder, 2.5 * dfBin));
                    double envBefore = NarrowbandEnvelopeAcEnergy(xAc, fs, fcLock2, checkBw);
                    double envAfter = NarrowbandEnvelopeAcEnergy(residualCheck, fs, fcLock2, checkBw);
                    if (maxSbOrder == 1 && envBefore > 1e-16 && envAfter > 0.12 * envBefore)
                    {
                        int autoOrder = Math.Min(3, (int)Math.Floor(0.95 * bwSafe / Math.Max(1.0, fmLock)));
                        if (autoOrder >= 2)
                        {
                            SolveAmSidebandProjection(xAc, fs, fcLock2, fmLock, autoOrder, nyq, intCols,
                                out paramExtracted, out paramCarrierAmp, out paramCarrierPhaseDeg);
                            for (int i = 0; i < n; i++) residualCheck[i] = xAc[i] - paramExtracted[i];
                            checkBw = Math.Min(bwSafe, Math.Max(1.35 * fmLock * autoOrder, 2.5 * dfBin));
                            envBefore = NarrowbandEnvelopeAcEnergy(xAc, fs, fcLock2, checkBw);
                            envAfter = NarrowbandEnvelopeAcEnergy(residualCheck, fs, fcLock2, checkBw);
                        }
                    }
                    if (envBefore <= 1e-16 || envAfter <= 0.12 * envBefore)
                    {
                        var cleanedParam = new double[n];
                        for (int i = 0; i < n; i++) cleanedParam[i] = x[i] - paramExtracted[i];
                        return BuildPeelResult(req, cleanedParam, paramExtracted, fcLock2, paramCarrierPhaseDeg, paramCarrierAmp, inRms,
                            "AM Sideband VARPRO Fc=" + FormatHz(fcLock2) + ", Fm=" + FormatHz(fmLock),
                            lockQ);
                    }
                }
            }

            // Broadband / Aperiodic AM Envelope Peeler with Interferer-Guarded 8th-Order Zero-Phase Butterworth
            double w = 2.0 * Math.PI * fLock / fs;
            var iRaw = new double[n];
            var qRaw = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w * i;
                iRaw[i] = 2.0 * xAc[i] * Math.Cos(ang);
                qRaw[i] = -2.0 * xAc[i] * Math.Sin(ang);
            }

            double[] iLp = FiltFiltButterworth4(iRaw, fs, bwSafe, false);
            double[] qLp = FiltFiltButterworth4(qRaw, fs, bwSafe, false);

            var uAm = new double[n];
            var vAm = new double[n];
            double meanI = 0.0, meanQ = 0.0;
            for (int i = 0; i < n; i++)
            {
                meanI += iLp[i];
                meanQ += qLp[i];
                double ang = w * i;
                double c = Math.Cos(ang);
                double s = Math.Sin(ang);
                uAm[i] = iLp[i] * c - qLp[i] * s;
                vAm[i] = iLp[i] * s + qLp[i] * c;
            }
            double gI, gQ;
            SolveTwoBasisLeastSquares(xAc, uAm, vAm, out gI, out gQ);
            if (Math.Abs(gI - 1.0) > 0.25 || Math.Abs(gQ) > 0.25)
            {
                gI = 1.0;
                gQ = 0.0;
            }

            var extracted = new double[n];
            var cleaned = new double[n];
            for (int i = 0; i < n; i++)
            {
                double sAm = gI * uAm[i] + gQ * vAm[i];
                extracted[i] = sAm;
                cleaned[i] = x[i] - sAm;
            }
            meanI /= n;
            meanQ /= n;
            double scaleMag = Math.Sqrt(gI * gI + gQ * gQ);
            double carrierAmp = Math.Sqrt(meanI * meanI + meanQ * meanQ) * scaleMag;
            double carrierPhaseDeg = (Math.Atan2(meanQ, meanI) - Math.Atan2(gQ, gI)) * (180.0 / Math.PI);

            return BuildPeelResult(req, cleaned, extracted, fLock, carrierPhaseDeg, carrierAmp, inRms,
                "AM 8th-Ord Lock Fc=" + FormatHz(fLock) + ", EnvBW=" + FormatHz(bwSafe),
                lockQ);
        }

        // ---- 2B. Exact Gate-Viterbi + Joint Oblique Subspace ASK/OOK Peeler

        private static MsoPeelerResult RunPeelAskLayer(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.49 * fs;
            double fApprox = Clamp(req.ApproxFreqHz, 2.0, nyq);
            double tol = Clamp(req.SearchTolerancePct, 0.1, 40.0) * 0.01;
            double fLo = Math.Max(1.0, fApprox * (1.0 - tol));
            double fHi = Math.Min(nyq, fApprox * (1.0 + tol));
            LockQuality lockQ;
            double fCoarse = LockToneFrequencyHz(x, fs, fLo, fHi, out lockQ);
            double fLock = RefineVarproFundamentalHz(x, fs, fCoarse, fLo, fHi, 1, nyq);

            double meanX = ComputeMean(x);
            var xAc = new double[n];
            for (int i = 0; i < n; i++) xAc[i] = x[i] - meanX;

            double modOrSymHz = Clamp(req.BandwidthOrModHz, Math.Max(1.0, fs / Math.Max(16, n)), 0.40 * fLock);
            double lpfHz = Clamp(2.35 * modOrSymHz, Math.Max(4.0, 2.0 * fs / Math.Max(16, n)),
                Math.Min(0.42 * fs, 0.50 * fLock));

            double w0 = 2.0 * Math.PI * fLock / fs;
            var iRaw = new double[n];
            var qRaw = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w0 * i;
                iRaw[i] = 2.0 * xAc[i] * Math.Cos(ang);
                qRaw[i] = -2.0 * xAc[i] * Math.Sin(ang);
            }
            double[] iLp = FiltFiltButterworth4(iRaw, fs, lpfHz, false);
            double[] qLp = FiltFiltButterworth4(qRaw, fs, lpfHz, false);

            // Coherent carrier axis projection for maximum envelope SNR
            double sumIQ = 0.0, sumI2Q2 = 0.0;
            for (int i = 0; i < n; i++)
            {
                sumIQ += 2.0 * iLp[i] * qLp[i];
                sumI2Q2 += iLp[i] * iLp[i] - qLp[i] * qLp[i];
            }
            double psi = 0.5 * Math.Atan2(sumIQ, sumI2Q2);
            double cosPsi = Math.Cos(psi), sinPsi = Math.Sin(psi);
            var cohEnv = new double[n];
            for (int i = 0; i < n; i++)
            {
                cohEnv[i] = iLp[i] * cosPsi + qLp[i] * sinPsi;
            }
            double p20 = PercentileCopy(cohEnv, 0.20);
            double p80 = PercentileCopy(cohEnv, 0.80);
            if (p20 + p80 < 0.0)
            {
                for (int i = 0; i < n; i++) cohEnv[i] = -cohEnv[i];
                double tmp = -p80;
                p80 = -p20;
                p20 = tmp;
            }
            double thr = 0.5 * (p20 + p80);
            var gate = new double[n];
            for (int i = 0; i < n; i++) gate[i] = cohEnv[i] >= thr ? 1.0 : 0.0;

            // Initial 4-basis ASK projection: [g*cos, g*sin, (1-g)*cos, (1-g)*sin]
            double[] th0 = SolveAskFourBasis(xAc, fs, fLock, gate);
            var r0 = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w0 * i;
                double c = Math.Cos(ang), s = Math.Sin(ang);
                double g = gate[i];
                double est = g * (th0[0] * c + th0[1] * s) + (1.0 - g) * (th0[2] * c + th0[3] * s);
                r0[i] = xAc[i] - est;
            }

            // Mask switching edges + endpoints so out-of-band interferers (e.g. an adjacent 3.5 kHz AM signal
            // whose sidebands collide with ASK harmonics!) can be estimated cleanly without ASK step leakage.
            var mask = new bool[n];
            for (int i = 0; i < n; i++) mask[i] = true;
            // R653 (MS-11): THE TWO CONSTANTS R647 LEFT UNMEASURED, NOW
            // MEASURED. The row stayed open on exactly this sentence --
            // "bndPad and edgePad are still unmeasured" -- so here are
            // the numbers, from a transliterated sweep of this masking
            // step on its own declared scenario (ASK-gated 24 kHz
            // carrier, adjacent interferer at 27.5 kHz, the two-regime
            // carrier estimate subtracted first so the residual carries
            // the switching spikes this mask exists to hide):
            //
            //   edgePad coefficient   interferer rejection error
            //     0.00 (no mask)            -57.6 dB
            //     0.20                      -66.8 dB
            //     0.28 (shipped)            -71.2 dB
            //     0.50                      -82.7 dB
            //     1.00                      -76.1 dB
            //
            // So the edge mask is LOAD-BEARING: it buys 13.6 dB over not
            // masking at all, and over-masking costs again past ~0.5.
            //
            // AND THE SHIPPED VALUE IS DELIBERATELY NOT CHANGED. A
            // coefficient of 0.50 beats 0.28 by 3-13 dB in six of eight
            // conditions -- and LOSES 11 dB at a narrow low-pass
            // (lpfHz = 1 kHz), where the pad already spans a large part
            // of every symbol. Capping the pad at a quarter of a symbol
            // period recovers some of that and still loses 7 dB there.
            // No single coefficient dominates: raising it would trade a
            // regime the product supports for one it supports better,
            // which is a swap, not a cure. 0.28/0.30 are the SAFE
            // choices and that is now a measured statement.
            //
            // bndPad is the weaker of the two by measurement: sweeping it
            // from 0.00 to 1.00 moves the same answer by under 1 dB,
            // because a record has two ends and dozens of switching
            // edges. It is kept for the ends' own transient, not because
            // the number is critical.
            int bndPad = Math.Min(n / 8, Math.Max(8, (int)Math.Round(0.35 * fs / Math.Max(10.0, lpfHz))));
            for (int i = 0; i < bndPad; i++) { mask[i] = false; mask[n - 1 - i] = false; }
            int edgePad = Math.Min(n / 10, Math.Max(6, (int)Math.Round(0.28 * fs / Math.Max(10.0, lpfHz))));
            for (int i = 1; i < n; i++)
            {
                if (gate[i] != gate[i - 1])
                {
                    int lo = Math.Max(0, i - edgePad);
                    int hi = Math.Min(n - 1, i + edgePad);
                    for (int k = lo; k <= hi; k++) mask[k] = false;
                }
            }

            List<double[]> intCols = ExtractMaskedOutOfBandInterferers(
                r0, mask, fs, fLock, Math.Max(120.0, 0.45 * modOrSymHz), 4);
            double[] xPureAsk = SubtractMaskedBasis(xAc, r0, mask, intCols);

            // Re-estimate unbiased 4-basis ASK levels on interferer-cancelled interior samples
            double[] thPure = SolveAskFourBasisMasked(xPureAsk, mask, fs, fLock, gate, th0);

            // Exact O(N) 2-state Viterbi sample-level gate segmentation + Boundary-Aware Symbol-Slot ML Clock Polish
            double ampDiffSq = (thPure[0] - thPure[2]) * (thPure[0] - thPure[2]) + (thPure[1] - thPure[3]) * (thPure[1] - thPure[3]);
            if (ampDiffSq > 1e-12)
            {
                double minHoldSamples = Clamp(0.08 * fs / Math.Max(5.0, modOrSymHz), 4.0, Math.Max(8.0, 0.20 * n));
                double swPen = minHoldSamples * 0.5 * ampDiffSq;
                var c0Arr = new double[n];
                var c1Arr = new double[n];
                var ptr0 = new byte[n];
                var ptr1 = new byte[n];
                double dp0 = 0.0, dp1 = 0.0;
                for (int i = 0; i < n; i++)
                {
                    double ang = w0 * i;
                    double c = Math.Cos(ang), s = Math.Sin(ang);
                    double offW = thPure[2] * c + thPure[3] * s;
                    double onW = thPure[0] * c + thPure[1] * s;
                    double e0 = xPureAsk[i] - offW;
                    double e1 = xPureAsk[i] - onW;
                    double c0 = e0 * e0;
                    double c1 = e1 * e1;
                    c0Arr[i] = c0;
                    c1Arr[i] = c1;
                    if (i == 0)
                    {
                        dp0 = c0;
                        dp1 = c1;
                    }
                    else
                    {
                        double ndp0, ndp1;
                        if (dp0 <= dp1 + swPen) { ndp0 = dp0 + c0; ptr0[i] = 0; }
                        else { ndp0 = dp1 + swPen + c0; ptr0[i] = 1; }
                        if (dp1 <= dp0 + swPen) { ndp1 = dp1 + c1; ptr1[i] = 1; }
                        else { ndp1 = dp0 + swPen + c1; ptr1[i] = 0; }
                        dp0 = ndp0;
                        dp1 = ndp1;
                    }
                }
                int st = dp0 <= dp1 ? 0 : 1;
                for (int i = n - 1; i >= 0; i--)
                {
                    gate[i] = st;
                    st = (st == 0) ? ptr0[i] : ptr1[i];
                }
                gate = RefineClockedGateSlots(gate, c0Arr, c1Arr);
            }

            // Joint Oblique Carrier Polish & Projection: solve [ASK_4Basis | OutOfBandInterferers] together
            // so colliding spectral lines (e.g. 5000 - 5*250 = 3750 Hz == 3500 + 250 Hz!) do not bias ASK amplitude!
            double dfBin = fs / Math.Max(16, n);
            fLock = GoldenSectionMax(
                delegate(double fc) { return EvalJointAskObliqueEnergy(xAc, fs, fc, gate, intCols); },
                Math.Max(fLo, fLock - dfBin),
                Math.Min(fHi, fLock + dfBin),
                20);

            double[] thFinal = SolveJointAskOblique(xAc, fs, fLock, gate, intCols);
            double wf = 2.0 * Math.PI * fLock / fs;
            var extracted = new double[n];
            var cleaned = new double[n];
            int edgeCount = 0;
            for (int i = 0; i < n; i++)
            {
                if (i > 0 && gate[i] != gate[i - 1]) edgeCount++;
                double ang = wf * i;
                double c = Math.Cos(ang), s = Math.Sin(ang);
                double g = gate[i];
                double sAsk = g * (thFinal[0] * c + thFinal[1] * s)
                            + (1.0 - g) * (thFinal[2] * c + thFinal[3] * s);
                extracted[i] = sAsk;
                cleaned[i] = x[i] - sAsk;
            }

            double hiAmp = Math.Sqrt(thFinal[0] * thFinal[0] + thFinal[1] * thFinal[1]);
            double loAmp = Math.Sqrt(thFinal[2] * thFinal[2] + thFinal[3] * thFinal[3]);
            double domAmp = Math.Max(hiAmp, loAmp);
            double phaseDeg = Math.Atan2(-thFinal[1], thFinal[0]) * (180.0 / Math.PI);
            double estDepth = domAmp > 1e-9 ? (1.0 - Math.Min(hiAmp, loAmp) / domAmp) : 1.0;

            return BuildPeelResult(req, cleaned, extracted, fLock, phaseDeg, domAmp, inRms,
                "ASK Viterbi-Lock Fc=" + FormatHz(fLock)
                + ", Depth=" + (estDepth * 100.0).ToString("0", CultureInfo.InvariantCulture)
                + "%, Edges=" + edgeCount.ToString(CultureInfo.InvariantCulture),
                lockQ);
        }

        // ---- 2C. Costas + Viterbi Symbol-Locked BPSK Layer Peeler ---------

        private static MsoPeelerResult RunPeelBpskLayer(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.49 * fs;
            double fApprox = Clamp(req.ApproxFreqHz, 2.0, nyq);
            double symRate = Clamp(req.BandwidthOrModHz, Math.Max(1.0, fs / Math.Max(16, n)), 0.40 * fApprox);
            double lpfHz = Clamp(1.65 * symRate, Math.Max(2.0, fs / Math.Max(16, n)), Math.Min(0.44 * fs, 0.75 * fApprox));

            double meanX = ComputeMean(x);
            var xAc = new double[n];
            for (int i = 0; i < n; i++) xAc[i] = x[i] - meanX;

            double w0 = 2.0 * Math.PI * fApprox / fs;
            var iRaw = new double[n];
            var qRaw = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w0 * i;
                iRaw[i] = 2.0 * xAc[i] * Math.Cos(ang);
                qRaw[i] = -2.0 * xAc[i] * Math.Sin(ang);
            }
            double[] iCh = FiltFiltButterworth4(iRaw, fs, lpfHz, false);
            double[] qCh = FiltFiltButterworth4(qRaw, fs, lpfHz, false);

            var sqRe = new double[n];
            var sqIm = new double[n];
            for (int i = 0; i < n; i++)
            {
                sqRe[i] = iCh[i] * iCh[i] - qCh[i] * qCh[i];
                sqIm[i] = 2.0 * iCh[i] * qCh[i];
            }
            double maxDf2 = 2.0 * fApprox * Clamp(req.SearchTolerancePct, 0.1, 25.0) * 0.01;
            double locked2DfHz, locked2PhiRad;
            LockQuality lockQ;
            LockComplexToneHz(sqRe, sqIm, fs, -maxDf2, +maxDf2, out locked2DfHz,
                out locked2PhiRad, out lockQ);

            double fLock = Clamp(fApprox + 0.5 * locked2DfHz, 2.0, nyq);
            double phi0 = 0.5 * locked2PhiRad;
            double dw = 2.0 * Math.PI * (0.5 * locked2DfHz) / fs;

            var baseband = new double[n];
            for (int i = 0; i < n; i++)
            {
                double rot = dw * i + phi0;
                baseband[i] = iCh[i] * Math.Cos(rot) + qCh[i] * Math.Sin(rot);
            }
            double matchHz = Clamp(0.95 * symRate, Math.Max(2.0, fs / Math.Max(16, n)), 0.42 * fs);
            double[] matched = FiltFiltButterworth4(baseband, fs, matchHz, false);

            var symSign = new double[n];
            for (int i = 0; i < n; i++) symSign[i] = matched[i] >= 0.0 ? 1.0 : -1.0;

            double wc = 2.0 * Math.PI * fLock / fs;
            var uBp = new double[n];
            var vBp = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = wc * i;
                uBp[i] = symSign[i] * Math.Cos(ang);
                vBp[i] = symSign[i] * Math.Sin(ang);
            }
            double aBp, bBp;
            SolveTwoBasisLeastSquares(xAc, uBp, vBp, out aBp, out bBp);

            // Refine +/-1 symbol flips via 2-state Viterbi against interferer-cleaned signal
            var r0 = new double[n];
            var mask = new bool[n];
            for (int i = 0; i < n; i++)
            {
                r0[i] = xAc[i] - (aBp * uBp[i] + bBp * vBp[i]);
                mask[i] = true;
            }
            int edgePad = Math.Min(n / 10, Math.Max(6, (int)Math.Round(0.30 * fs / Math.Max(10.0, lpfHz))));
            for (int i = 1; i < n; i++)
            {
                if (symSign[i] != symSign[i - 1])
                {
                    int lo = Math.Max(0, i - edgePad);
                    int hi = Math.Min(n - 1, i + edgePad);
                    for (int k = lo; k <= hi; k++) mask[k] = false;
                }
            }
            List<double[]> intCols = ExtractMaskedOutOfBandInterferers(
                r0, mask, fs, fLock, Math.Max(120.0, 0.65 * symRate), 4);
            double[] xPureBp = SubtractMaskedBasis(xAc, r0, mask, intCols);

            double ampSq = aBp * aBp + bBp * bBp;
            if (ampSq > 1e-12)
            {
                double minHold = Clamp(0.15 * fs / Math.Max(5.0, symRate), 4.0, Math.Max(8.0, 0.20 * n));
                double swPen = minHold * 2.0 * ampSq;
                var ptr0 = new byte[n];
                var ptr1 = new byte[n];
                double dpNeg = 0.0, dpPos = 0.0;
                for (int i = 0; i < n; i++)
                {
                    double ang = wc * i;
                    double cw = aBp * Math.Cos(ang) + bBp * Math.Sin(ang);
                    double eNeg = xPureBp[i] + cw;
                    double ePos = xPureBp[i] - cw;
                    double cNeg = eNeg * eNeg;
                    double cPos = ePos * ePos;
                    if (i == 0) { dpNeg = cNeg; dpPos = cPos; }
                    else
                    {
                        double nNeg, nPos;
                        if (dpNeg <= dpPos + swPen) { nNeg = dpNeg + cNeg; ptr0[i] = 0; }
                        else { nNeg = dpPos + swPen + cNeg; ptr0[i] = 1; }
                        if (dpPos <= dpNeg + swPen) { nPos = dpPos + cPos; ptr1[i] = 1; }
                        else { nPos = dpNeg + swPen + cPos; ptr1[i] = 0; }
                        dpNeg = nNeg; dpPos = nPos;
                    }
                }
                int st = dpNeg <= dpPos ? 0 : 1;
                for (int i = n - 1; i >= 0; i--)
                {
                    symSign[i] = st == 1 ? 1.0 : -1.0;
                    st = (st == 0) ? ptr0[i] : ptr1[i];
                }
                for (int i = 0; i < n; i++)
                {
                    double ang = wc * i;
                    uBp[i] = symSign[i] * Math.Cos(ang);
                    vBp[i] = symSign[i] * Math.Sin(ang);
                }
                SolveTwoBasisLeastSquares(xPureBp, uBp, vBp, out aBp, out bBp);
            }

            var extracted = new double[n];
            var cleaned = new double[n];
            for (int i = 0; i < n; i++)
            {
                double sBp = aBp * uBp[i] + bBp * vBp[i];
                extracted[i] = sBp;
                cleaned[i] = x[i] - sBp;
            }
            double bpAmp = Math.Sqrt(aBp * aBp + bBp * bBp);
            double bpPhaseDeg = Math.Atan2(-bBp, aBp) * (180.0 / Math.PI);
            return BuildPeelResult(req, cleaned, extracted, fLock, bpPhaseDeg, bpAmp, inRms,
                "BPSK Costas-Viterbi Fc=" + FormatHz(fLock) + ", Sym=" + FormatHz(symRate),
                lockQ);
        }

        // ---- 3. Centroid-Locked 2-Pass Iterative Constant-Envelope FM Peeler

        private static MsoPeelerResult RunPeelFmLayer(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.49 * fs;
            double fApprox = Clamp(req.ApproxFreqHz, 2.0, nyq);
            double tolFrac = Clamp(req.SearchTolerancePct, 0.1, 35.0) * 0.01;
            double halfBw = Clamp(req.BandwidthOrModHz * 1.35, Math.Max(5.0, 2.0 * fs / n), Math.Min(0.42 * fs, 0.85 * fApprox));

            // Step A: Estimate energy-weighted FM carrier centroid inside search window
            double searchHalf = Clamp(halfBw + fApprox * tolFrac, halfBw, Math.Min(0.44 * fs, 0.90 * fApprox));
            double w0 = 2.0 * Math.PI * fApprox / fs;
            var iWide = new double[n];
            var qWide = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w0 * i;
                iWide[i] = 2.0 * x[i] * Math.Cos(ang);
                qWide[i] = -2.0 * x[i] * Math.Sin(ang);
            }
            iWide = FiltFiltButterworth4(iWide, fs, searchHalf, false);
            qWide = FiltFiltButterworth4(qWide, fs, searchHalf, false);
            double numDf = 0.0, denDf = 0.0;
            double scaleHz = fs / (2.0 * Math.PI);
            for (int i = 1; i < n; i++)
            {
                double re = iWide[i] * iWide[i - 1] + qWide[i] * qWide[i - 1];
                double im = qWide[i] * iWide[i - 1] - iWide[i] * qWide[i - 1];
                double pwr = iWide[i] * iWide[i] + qWide[i] * qWide[i];
                numDf += pwr * Math.Atan2(im, re) * scaleHz;
                denDf += pwr;
            }
            double dfCentroid = denDf > 1e-18
                ? Clamp(numDf / denDf, -fApprox * tolFrac, +fApprox * tolFrac)
                : 0.0;
            double fCenter = Clamp(fApprox + dfCentroid, 2.0, nyq);

            // Step B (Pass 1): Re-center at fCenter and filter with 8th-order zero-phase Butterworth
            double w = 2.0 * Math.PI * fCenter / fs;
            var iRaw = new double[n];
            var qRaw = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w * i;
                iRaw[i] = 2.0 * x[i] * Math.Cos(ang);
                qRaw[i] = -2.0 * x[i] * Math.Sin(ang);
            }
            double[] iBand = FiltFiltButterworth4(iRaw, fs, halfBw, false);
            double[] qBand = FiltFiltButterworth4(qRaw, fs, halfBw, false);

            var totPhase = new double[n];
            var uBasis = new double[n];
            // R650 (MS-07): same evidence, same floor, on the peel path.
            LockQuality lockQ = LockQuality.From(
                EnvelopeConstancyDb(iBand, qBand), LockQuality.EnvelopeFloorDb);

            var vBasis = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ph = w * i + Math.Atan2(qBand[i], iBand[i]);
                totPhase[i] = ph;
                uBasis[i] = Math.Cos(ph);
                vBasis[i] = Math.Sin(ph);
            }
            double alpha, beta;
            SolveTwoBasisLeastSquares(x, uBasis, vBasis, out alpha, out beta);
            double fmAmp = Math.Sqrt(alpha * alpha + beta * beta);

            // Step C (Pass 2): Quadrature residual phase refinement (cancels phase bias from adjacent carriers)
            if (fmAmp > 1e-9)
            {
                double carrierPsi = Math.Atan2(beta, alpha); // alpha*cos(ph)+beta*sin(ph) = fmAmp*cos(ph - carrierPsi)
                var qErrRaw = new double[n];
                double invAmp = 2.0 / fmAmp;
                for (int i = 0; i < n; i++)
                {
                    double est = alpha * uBasis[i] + beta * vBasis[i];
                    double res = x[i] - est;
                    // For s(t) = A cos(Phi), d s / d Phi = -A sin(Phi) -> quadrature error drives delta_Phi
                    double phiTrue = totPhase[i] - carrierPsi;
                    qErrRaw[i] = -res * Math.Sin(phiTrue) * invAmp;
                }
                double[] dPhi = FiltFiltButterworth4(qErrRaw, fs, halfBw, false);
                for (int i = 0; i < n; i++)
                {
                    double adj = Clamp(dPhi[i], -0.35, 0.35);
                    double ph2 = totPhase[i] + adj;
                    totPhase[i] = ph2;
                    uBasis[i] = Math.Cos(ph2);
                    vBasis[i] = Math.Sin(ph2);
                }
                SolveTwoBasisLeastSquares(x, uBasis, vBasis, out alpha, out beta);
                fmAmp = Math.Sqrt(alpha * alpha + beta * beta);
            }

            double initPhaseDeg = (totPhase[0] - Math.Atan2(beta, alpha)) * (180.0 / Math.PI);
            var extracted = new double[n];
            var cleaned = new double[n];
            for (int i = 0; i < n; i++)
            {
                double sFm = alpha * uBasis[i] + beta * vBasis[i];
                extracted[i] = sFm;
                cleaned[i] = x[i] - sFm;
            }
            return BuildPeelResult(req, cleaned, extracted, fCenter, initPhaseDeg, fmAmp, inRms,
                // R650: the verdict is appended by BuildPeelResult itself
                // (R648's path) - do not concatenate it here as well.
                "FM 2-Pass Lock Fc=" + FormatHz(fCenter) + ", \u00b1BW=" + FormatHz(halfBw), lockQ);
        }

        // ---- 4. Cross-Channel 41-Tap Symmetric Wiener Reference Canceler --

        private static MsoPeelerResult RunCancelReference(double[] x, double[] refB, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            if (refB == null || refB.Length != n)
                return Unavailable("Reference B is missing or has a different sample count; alignment is unknown.");
            double[] b = refB;
            const int halfTaps = 20; // 41 symmetric FIR taps (+-20 samples group-delay span) + 1 DC bias = 42 parameters
            const int dim = 2 * halfTaps + 2;

            var ata = new double[dim, dim];
            var atx = new double[dim];
            var row = new double[dim];

            // R666 (MS-04): THE FIT IS BUILT ONLY WHERE THE FILTER IS REAL.
            //
            // Both loops below used to run over every i in [0, n) with the
            // reference index CLAMPED at the ends (idx<0 -> 0, idx>=n ->
            // n-1). For the prediction that is a defensible edge policy.
            // For the NORMAL EQUATIONS it is not: the first 20 and last 20
            // rows then contain a reference that was never acquired -- the
            // same sample repeated up to 20 times -- and those fabricated
            // rows carry exactly the same weight in the least squares as
            // every measured one. On a short record (n = 200) that is 40 of
            // 200 rows, 20 % of the evidence, invented by the edge rule.
            //
            // The fit now runs over the VALID span only, where all 41 taps
            // land inside the record. The prediction still covers the whole
            // record (so the output has the caller's length) and the edge
            // policy there is unchanged and now declared.
            int fitFirst = Math.Min(halfTaps, Math.Max(0, n - 1));
            int fitLast = Math.Max(fitFirst, n - 1 - halfTaps);
            int fitRows = fitLast - fitFirst + 1;
            if (fitRows < dim)
            {
                return Unavailable("The reference canceller needs at least "
                    + (dim + 2 * halfTaps).ToString(CultureInfo.InvariantCulture)
                    + " samples to fit 41 taps plus a DC term without inventing"
                    + " reference samples beyond the record; this window has "
                    + n.ToString(CultureInfo.InvariantCulture) + ".");
            }
            for (int i = fitFirst; i <= fitLast; i++)
            {
                for (int k = -halfTaps; k <= halfTaps; k++)
                {
                    int idx = i + k;
                    row[k + halfTaps] = b[idx];
                }
                row[dim - 1] = 1.0;

                double xi = x[i];
                for (int r = 0; r < dim; r++)
                {
                    double vr = row[r];
                    atx[r] += vr * xi;
                    for (int c = r; c < dim; c++)
                    {
                        ata[r, c] += vr * row[c];
                    }
                }
            }
            // R666 (MS-04): THE RIDGE WAS DECORATION, AND THE DC COLUMN
            // WAS ON A DIFFERENT SCALE FROM THE OTHER 41.
            //
            // The old term was  ridge = 1e-8 * max(1, ata[c,c] / rows)  --
            // that is 1e-8 times the MEAN reference power, added to a
            // diagonal whose entries are rows times the mean power. The
            // relative regularisation was therefore 1e-8 / rows: at
            // 500,000 rows it is 2e-14, below the rounding of the double
            // it was added to. A ridge that exists to stabilise a normal-
            // equations solve -- which squares the condition number of the
            // design matrix -- cannot be smaller than the arithmetic noise
            // of the matrix it stabilises.
            //
            // And the DC column is a column of ones: its diagonal entry is
            // `rows`, while a reference column's is rows*Pb. For a 1 mV
            // reference (Pb = 1e-6) the DC diagonal is a MILLION times the
            // others, so one scalar ridge cannot mean the same thing in
            // both places. Each diagonal is now regularised RELATIVE TO
            // ITSELF, with the mean diagonal as the floor so an all-zero
            // column still gets a finite, documented nudge.
            double diagSum = 0.0;
            for (int r = 0; r < dim; r++) diagSum += ata[r, r];
            double diagMean = diagSum / dim;
            const double RidgeRelative = 1e-10;
            for (int r = 0; r < dim; r++)
            {
                double own = ata[r, r];
                ata[r, r] = own + RidgeRelative * Math.Max(own, diagMean);
                for (int c = 0; c < r; c++) ata[r, c] = ata[c, r];
            }

            double[] weights = SolveLinearSystem(ata, atx, dim);
            var extracted = new double[n];
            var cleaned = new double[n];
            for (int i = 0; i < n; i++)
            {
                double pred = weights[dim - 1];
                for (int k = -halfTaps; k <= halfTaps; k++)
                {
                    int idx = i + k;
                    if (idx < 0) idx = 0;
                    else if (idx >= n) idx = n - 1;
                    pred += weights[k + halfTaps] * b[idx];
                }
                extracted[i] = pred;
                cleaned[i] = x[i] - pred;
            }
            // R666 (MS-04): WHICH TAP WON, AND WHETHER THE SPAN WAS BIG
            // ENOUGH TO HOLD THE ANSWER.
            //
            // The label printed w0 -- the CENTRE tap -- and nothing else.
            // w0 is the right number only when the reference arrives in
            // step with the signal. A reference delayed by 7 samples puts
            // the energy on tap +7 and leaves w0 near zero, so a perfectly
            // good cancellation read as a failed one. Worse: the 41 taps
            // span +-20 samples and NOTHING said so, which at 1 MS/s is
            // +-20 us -- a reference outside that window cannot be
            // cancelled at all, and the old label could not tell that case
            // apart from "there was nothing to cancel".
            double centerGain = weights[halfTaps];
            int peakTap = 0;
            double peakMag = -1.0;
            for (int k = -halfTaps; k <= halfTaps; k++)
            {
                double mag = Math.Abs(weights[k + halfTaps]);
                if (mag > peakMag) { peakMag = mag; peakTap = k; }
            }
            bool peakAtEdge = peakTap <= -halfTaps || peakTap >= halfTaps;
            double spanUs = fs > 0.0 ? (halfTaps / fs) * 1e6 : double.NaN;
            string label = "41-Tap Wiener Ref Lock (w0="
                + centerGain.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture)
                + ", peak tap " + peakTap.ToString("+0;-0;0", CultureInfo.InvariantCulture)
                + " w=" + weights[peakTap + halfTaps].ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture)
                + ", span \u00b1" + halfTaps.ToString(CultureInfo.InvariantCulture) + " samples"
                + (fs > 0.0 ? " = \u00b1" + spanUs.ToString("0.###", CultureInfo.InvariantCulture) + " \u00b5s" : "")
                + ", fit on samples [" + fitFirst.ToString(CultureInfo.InvariantCulture) + " .. "
                + fitLast.ToString(CultureInfo.InvariantCulture) + "], edges predicted with a held reference)"
                + (peakAtEdge
                    ? " \u2014 THE PEAK TAP IS AT THE EDGE OF THE SPAN: the reference delay may be"
                      + " larger than \u00b1" + halfTaps.ToString(CultureInfo.InvariantCulture)
                      + " samples, and what is left is not proof that the reference was absent."
                    : "");
            return BuildPeelResult(req, cleaned, extracted, 0.0, 0.0, Math.Abs(centerGain), inRms, label);
        }

        // ---- 5. Zero-Phase 8th-Order Surgical Filters (filtfilt 0 deg) ----

        private static MsoPeelerResult RunZeroPhaseFilter(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.485 * fs;
            double f1 = Clamp(req.ApproxFreqHz, 0.5, nyq);
            double bw = Clamp(req.BandwidthOrModHz, 1.0, nyq);
            double[] y;
            string label;

            if (req.Mode == MsoPeelerMode.ZeroPhaseLowPass)
            {
                y = FiltFiltButterworth4(x, fs, f1, false);
                label = "Zero-Phase 8th-Ord LPF Fc=" + FormatHz(f1);
            }
            else if (req.Mode == MsoPeelerMode.ZeroPhaseHighPass)
            {
                y = FiltFiltButterworth4(x, fs, f1, true);
                label = "Zero-Phase 8th-Ord HPF Fc=" + FormatHz(f1);
            }
            else
            {
                double fLo = Clamp(f1 - 0.5 * bw, 0.5, nyq * 0.96);
                double fHi = Clamp(f1 + 0.5 * bw, fLo + Math.Max(1.0, 0.002 * fs), nyq);
                double[] hp = FiltFiltButterworth4(x, fs, fLo, true);
                double[] bp = FiltFiltButterworth4(hp, fs, fHi, false);
                if (req.Mode == MsoPeelerMode.ZeroPhaseBandPass)
                {
                    y = bp;
                    label = "Zero-Phase 8th-Ord BPF [" + FormatHz(fLo) + " .. " + FormatHz(fHi) + "]";
                }
                else
                {
                    y = new double[n];
                    for (int i = 0; i < n; i++) y[i] = x[i] - bp[i];
                    label = "Zero-Phase 8th-Ord Notch [" + FormatHz(fLo) + " .. " + FormatHz(fHi) + "]";
                }
            }

            var removed = new double[n];
            for (int i = 0; i < n; i++) removed[i] = x[i] - y[i];
            return BuildPeelResult(req, y, removed, f1, 0.0, ComputeRmsAc(y), inRms, label);
        }

        // ---- 6. Baseband Signal Decoders (AM / FM / BPSK Costas / ASK) ----

        private static MsoPeelerResult RunDemodAm(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.49 * fs;
            double tol = Clamp(req.SearchTolerancePct, 0.1, 40.0) * 0.01;
            double fApprox = Clamp(req.ApproxFreqHz, 1.0, nyq);
            double fLo = Math.Max(0.5, fApprox * (1.0 - tol));
            double fHi = Math.Min(nyq, fApprox * (1.0 + tol));
            LockQuality lockQ;
            double fCoarse = LockToneFrequencyHz(x, fs, fLo, fHi, out lockQ);
            double fLock = RefineVarproFundamentalHz(x, fs, fCoarse, fLo, fHi, 1, nyq);

            double meanX = ComputeMean(x);
            var xAc = new double[n];
            for (int i = 0; i < n; i++) xAc[i] = x[i] - meanX;
            double bwHz = DetectInterfererSafeAmBw(xAc, fs, fLock, Math.Max(2.0, req.BandwidthOrModHz));

            double w = 2.0 * Math.PI * fLock / fs;
            var iRaw = new double[n];
            var qRaw = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w * i;
                iRaw[i] = 2.0 * xAc[i] * Math.Cos(ang);
                qRaw[i] = -2.0 * xAc[i] * Math.Sin(ang);
            }
            double[] iLp = FiltFiltButterworth4(iRaw, fs, bwHz, false);
            double[] qLp = FiltFiltButterworth4(qRaw, fs, bwHz, false);

            var env = new double[n];
            double meanEnv = 0.0;
            for (int i = 0; i < n; i++)
            {
                env[i] = Math.Sqrt(iLp[i] * iLp[i] + qLp[i] * qLp[i]);
                meanEnv += env[i];
            }
            meanEnv /= n;
            for (int i = 0; i < n; i++) env[i] -= meanEnv;
            double outRms = ComputeRmsAc(env);
            return new MsoPeelerResult
            {
                OutputSamples = env,
                ExtractedComponent = env,
                LockedFrequencyHz = fLock,
                LockedAmplitudeVolts = meanEnv,
                InputRmsVolts = inRms,
                OutputRmsVolts = outRms,
                LockQualityDb = lockQ.Measured ? lockQ.ProminenceDb : double.NaN,
                DecodedBitsPreview = "",
                TelemetrySummary = "AM Envelope Demod · Fc=" + FormatHz(fLock)
                    + " · " + lockQ.Describe()
                    + " · Carrier=" + meanEnv.ToString("0.000", CultureInfo.InvariantCulture)
                    + " V · Baseband Vrms=" + outRms.ToString("0.000", CultureInfo.InvariantCulture) + " V"
            };
        }

        private static MsoPeelerResult RunDemodFm(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.49 * fs;
            double fCenter = Clamp(req.ApproxFreqHz, 2.0, nyq);
            double halfBw = Clamp(req.BandwidthOrModHz * 1.4, Math.Max(5.0, 2.0 * fs / n), Math.Min(0.42 * fs, 0.85 * fCenter));
            double w = 2.0 * Math.PI * fCenter / fs;

            var iRaw = new double[n];
            var qRaw = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w * i;
                iRaw[i] = 2.0 * x[i] * Math.Cos(ang);
                qRaw[i] = -2.0 * x[i] * Math.Sin(ang);
            }
            double[] iBand = FiltFiltButterworth4(iRaw, fs, halfBw, false);
            double[] qBand = FiltFiltButterworth4(qRaw, fs, halfBw, false);

            var instHz = new double[n];
            double scaleHz = fs / (2.0 * Math.PI);
            for (int i = 1; i < n; i++)
            {
                // Conjugate product z[i] * conj(z[i-1]) avoids 2*pi phase unwrap glitches
                double re = iBand[i] * iBand[i - 1] + qBand[i] * qBand[i - 1];
                double im = qBand[i] * iBand[i - 1] - iBand[i] * qBand[i - 1];
                instHz[i] = Math.Atan2(im, re) * scaleHz;
            }
            if (n > 1) instHz[0] = instHz[1];

            // R650 (MS-07): the evidence, from the baseband already in
            // hand. Without it a pure-noise record printed Fc clustered
            // within a couple of kHz of the operator's own fCenter -
            // which reads as confirmation of their guess.
            LockQuality lockQ = LockQuality.From(
                EnvelopeConstancyDb(iBand, qBand), LockQuality.EnvelopeFloorDb);

            double smoothCut = Clamp(0.45 * halfBw, Math.Max(2.0, fs / n), 0.42 * fs);
            double[] smoothHz = FiltFiltButterworth4(instHz, fs, smoothCut, false);
            double meanHz = ComputeMean(smoothHz);
            double normHz = Math.Max(1.0, req.BandwidthOrModHz);
            var outVolts = new double[n];
            for (int i = 0; i < n; i++)
            {
                outVolts[i] = (smoothHz[i] - meanHz) / normHz;
            }
            double outRms = ComputeRmsAc(outVolts);
            return new MsoPeelerResult
            {
                OutputSamples = outVolts,
                ExtractedComponent = outVolts,
                LockedFrequencyHz = fCenter + meanHz,
                InputRmsVolts = inRms,
                OutputRmsVolts = outRms,
                LockQualityDb = lockQ.Measured ? lockQ.ProminenceDb : double.NaN,
                DecodedBitsPreview = "",
                TelemetrySummary = "FM Discriminator · Fc=" + FormatHz(fCenter + meanHz)
                    + " · " + lockQ.Describe()
                    + " · Scale 1V=" + FormatHz(normHz)
                    + " · Out Vrms=" + outRms.ToString("0.000", CultureInfo.InvariantCulture) + " V"
            };
        }

        private static MsoPeelerResult RunDemodBpsk(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.49 * fs;
            double fApprox = Clamp(req.ApproxFreqHz, 2.0, nyq);
            double symRate = Clamp(req.BandwidthOrModHz, Math.Max(1.0, fs / n), 0.40 * fApprox);
            double lpfHz = Clamp(1.65 * symRate, Math.Max(2.0, fs / n), Math.Min(0.44 * fs, 0.85 * fApprox));

            // Mix down at fApprox and apply 8th-order zero-phase channel filter
            double w0 = 2.0 * Math.PI * fApprox / fs;
            var iRaw = new double[n];
            var qRaw = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w0 * i;
                iRaw[i] = 2.0 * x[i] * Math.Cos(ang);
                qRaw[i] = -2.0 * x[i] * Math.Sin(ang);
            }
            double[] iCh = FiltFiltButterworth4(iRaw, fs, lpfHz, false);
            double[] qCh = FiltFiltButterworth4(qRaw, fs, lpfHz, false);

            // Squaring-loop (Costas 2*theta): z^2[n] wipes +-1 BPSK modulation so 2*df and 2*phi0 stand as a pure complex tone!
            var sqRe = new double[n];
            var sqIm = new double[n];
            for (int i = 0; i < n; i++)
            {
                sqRe[i] = iCh[i] * iCh[i] - qCh[i] * qCh[i];
                sqIm[i] = 2.0 * iCh[i] * qCh[i];
            }
            double maxDf2 = 2.0 * fApprox * Clamp(req.SearchTolerancePct, 0.1, 25.0) * 0.01;
            double locked2DfHz, locked2PhiRad;
            LockQuality lockQ;
            LockComplexToneHz(sqRe, sqIm, fs, -maxDf2, +maxDf2, out locked2DfHz,
                out locked2PhiRad, out lockQ);

            double dfHz = 0.5 * locked2DfHz;
            double phi0 = 0.5 * locked2PhiRad;
            double dw = 2.0 * Math.PI * dfHz / fs;

            var baseband = new double[n];
            for (int i = 0; i < n; i++)
            {
                double rot = dw * i + phi0;
                double c = Math.Cos(rot);
                double s = Math.Sin(rot);
                baseband[i] = iCh[i] * c + qCh[i] * s;
            }
            double matchHz = Clamp(0.95 * symRate, Math.Max(2.0, fs / n), 0.42 * fs);
            double[] matched = FiltFiltButterworth4(baseband, fs, matchHz, false);
            string bits = SliceSymbolsToBits(matched, fs, symRate, 0.0);
            double outRms = ComputeRmsAc(matched);

            // R654 (MS-05): the three things this readout never did.
            // SliceSymbolsToBits above samples at a FIXED instant with
            // offset 0.0 and believes whatever polarity the squaring loop
            // happened to land on — a stream already sliced at the right
            // instant with the right polarity is a stream whose hard
            // problems were solved by whoever built the fixture. The link
            // layer recovers the symbol clock from the data (Gardner),
            // resolves the 180° ambiguity against a reference vector or
            // by decoding transitions, and reports a REAL BER — or NaN,
            // which is the honest answer when nobody supplied a pattern.
            double sps = symRate > 0 ? fs / symRate : 0.0;
            BpskLinkResult link = null;
            if (sps >= 2.0 && n >= 4 * (int)Math.Round(sps))
            {
                link = BpskLink.Recover(matched, sps, req.ReferenceBits,
                    req.DifferentialDecode);
            }
            string linkNote = link == null
                ? " · link: the record is shorter than four symbols"
                : " · clock " + (link.TimingLocked ? "locked" : "NOT locked")
                    + " (eye " + link.EyeQ.ToString("0.0", CultureInfo.InvariantCulture)
                    + ", " + (link.Bits != null ? link.Bits.Length : 0)
                        .ToString(CultureInfo.InvariantCulture)
                    + " symbols) · "
                    + (double.IsNaN(link.Ber)
                        ? "BER needs a reference vector (it is not zero)"
                        : "BER " + link.Ber.ToString("0.0000", CultureInfo.InvariantCulture)
                          + " over " + link.BitsCompared.ToString(CultureInfo.InvariantCulture)
                          + " bits by " + link.AmbiguityMethod
                          + (link.PhaseInverted ? " (the stream was INVERTED — the 180° flip, caught)" : ""));

            return new MsoPeelerResult
            {
                OutputSamples = matched,
                ExtractedComponent = matched,
                LockedFrequencyHz = fApprox + dfHz,
                LockedPhaseDeg = phi0 * (180.0 / Math.PI),
                LockedAmplitudeVolts = outRms,
                InputRmsVolts = inRms,
                OutputRmsVolts = outRms,
                LockQualityDb = lockQ.Measured ? lockQ.ProminenceDb : double.NaN,
                DecodedBitsPreview = bits,
                BitErrorRate = link != null ? link.Ber : double.NaN,
                BitsCompared = link != null ? (int)link.BitsCompared : 0,
                PhaseInverted = link != null && link.PhaseInverted,
                EyeOpening = link != null ? link.EyeQ : double.NaN,
                SymbolClockLocked = link != null && link.TimingLocked,
                TelemetrySummary = "BPSK Costas Lock Fc=" + FormatHz(fApprox + dfHz)
                    + " · " + lockQ.Describe()
                    + " (\u03c6=" + (phi0 * 180.0 / Math.PI).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture)
                    + "\u00b0) · Sym=" + FormatHz(symRate)
                    + linkNote
                    + (bits.Length > 0 ? (" · Bits: " + bits) : "")
            };
        }

        private static MsoPeelerResult RunDemodAsk(double[] x, double fs, MsoPeelerRequest req, double inRms)
        {
            int n = x.Length;
            double nyq = 0.49 * fs;
            double tol = Clamp(req.SearchTolerancePct, 0.1, 40.0) * 0.01;
            double fApprox = Clamp(req.ApproxFreqHz, 2.0, nyq);
            double fLo = Math.Max(1.0, fApprox * (1.0 - tol));
            double fHi = Math.Min(nyq, fApprox * (1.0 + tol));
            LockQuality lockQ;
            double fCoarse = LockToneFrequencyHz(x, fs, fLo, fHi, out lockQ);
            double fLock = RefineVarproFundamentalHz(x, fs, fCoarse, fLo, fHi, 1, nyq);

            double symRate = Clamp(req.BandwidthOrModHz, Math.Max(1.0, fs / Math.Max(16, n)), 0.40 * fLock);
            double lpfHz = Clamp(2.1 * symRate, Math.Max(4.0, 2.0 * fs / Math.Max(16, n)), Math.Min(0.42 * fs, 0.50 * fLock));
            double w = 2.0 * Math.PI * fLock / fs;

            double meanX = ComputeMean(x);
            var iRaw = new double[n];
            var qRaw = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w * i;
                double xa = x[i] - meanX;
                iRaw[i] = 2.0 * xa * Math.Cos(ang);
                qRaw[i] = -2.0 * xa * Math.Sin(ang);
            }
            double[] iLp = FiltFiltButterworth4(iRaw, fs, lpfHz, false);
            double[] qLp = FiltFiltButterworth4(qRaw, fs, lpfHz, false);

            var env = new double[n];
            for (int i = 0; i < n; i++)
            {
                env[i] = Math.Sqrt(iLp[i] * iLp[i] + qLp[i] * qLp[i]);
            }
            double loE = PercentileCopy(env, 0.15);
            double hiE = PercentileCopy(env, 0.85);
            double mid = 0.5 * (loE + hiE);
            string bits = SliceSymbolsToBits(env, fs, symRate, mid);
            return new MsoPeelerResult
            {
                OutputSamples = env,
                ExtractedComponent = env,
                LockedFrequencyHz = fLock,
                LockedAmplitudeVolts = Math.Max(0.0, hiE - loE),
                InputRmsVolts = inRms,
                OutputRmsVolts = ComputeRmsAc(env),
                LockQualityDb = lockQ.Measured ? lockQ.ProminenceDb : double.NaN,
                DecodedBitsPreview = bits,
                TelemetrySummary = "ASK/OOK Envelope · Fc=" + FormatHz(fLock)
                    + " · " + lockQ.Describe()
                    + " · Thr=" + mid.ToString("0.000", CultureInfo.InvariantCulture) + " V"
                    + (bits.Length > 0 ? (" · Bits: " + bits) : "")
            };
        }

        // ---- Showcase Composite Synthesizer (AM + FM + BPSK) --------------

        /// <summary>Synthesizes a realistic 3-layer composite waveform mixing an AM carrier
        /// (unknown phase +41 deg), an FM carrier (unknown phase -63 deg), and a BPSK data
        /// carrier (unknown phase +28 deg) so the operator can verify chained MSO peeling
        /// and Costas BPSK recovery in a single click.</summary>
        public static double[] SynthesizeCompositeAmFmBpsk(
            int sampleCount,
            double sampleRateHz,
            out int[] trueBpskBits,
            out double[] pureBpskLayer)
        {
            if (sampleCount < 64) sampleCount = 64;
            if (!(sampleRateHz > 1000.0)) sampleRateHz = 200000.0;
            trueBpskBits = new int[] { 1, 0, 1, 1, 0, 0, 1, 0, 1, 1, 1, 0, 0, 1, 0, 1 };
            var composite = new double[sampleCount];
            pureBpskLayer = new double[sampleCount];

            // Layer 1: AM @ Fc = 28,350 Hz (slightly off nominal 28 kHz!), Fm = 700 Hz, phi_c = +41 deg
            const double fcAm = 28350.0;
            const double fmAm = 700.0;
            double phiAm = 41.0 * Math.PI / 180.0;

            // Layer 2: FM @ Fc = 52,000 Hz, fm = 500 Hz, dev = 2,500 Hz, phi_fm = -63 deg
            const double fcFm = 52000.0;
            const double fmFm = 500.0;
            const double devFm = 2500.0;
            double phiFm0 = -63.0 * Math.PI / 180.0;

            // Layer 3: BPSK @ Fc = 12,120 Hz (slightly off nominal 12 kHz!), SymRate = 1,000 Bd, phi_bpsk = +28 deg
            const double fcBpsk = 12120.0;
            const double symBpsk = 1000.0;
            double phiBpsk = 28.0 * Math.PI / 180.0;

            // Smooth raised-cosine baseband pulse edges on BPSK
            var bBase = new double[sampleCount];
            double spb = sampleRateHz / symBpsk;
            for (int i = 0; i < sampleCount; i++)
            {
                int bitIdx = ((int)(i / spb)) % trueBpskBits.Length;
                bBase[i] = trueBpskBits[bitIdx] != 0 ? 0.55 : -0.55;
            }
            bBase = FiltFiltButterworth2(bBase, sampleRateHz, 1.8 * symBpsk, false);

            for (int i = 0; i < sampleCount; i++)
            {
                double t = i / sampleRateHz;
                double sAm = 0.75 * (1.0 + 0.60 * Math.Cos(2.0 * Math.PI * fmAm * t + 0.7))
                           * Math.Cos(2.0 * Math.PI * fcAm * t + phiAm);
                double sFm = 0.65 * Math.Cos(2.0 * Math.PI * fcFm * t
                           + (devFm / fmFm) * Math.Sin(2.0 * Math.PI * fmFm * t + 0.3) + phiFm0);
                double sBpsk = bBase[i] * Math.Cos(2.0 * Math.PI * fcBpsk * t + phiBpsk);
                pureBpskLayer[i] = sBpsk;
                composite[i] = sAm + sFm + sBpsk;
            }
            return composite;
        }

        // ---- Numerical Primitives -----------------------------------------

        private static MsoPeelerResult BuildPeelResult(
            MsoPeelerRequest req,
            double[] cleaned,
            double[] extracted,
            double lockedHz,
            double lockedPhaseDeg,
            double lockedAmpV,
            double inRms,
            string head,
            LockQuality quality = default(LockQuality))
        {
            double[] chosen = req.OutputExtractedLayer ? extracted : cleaned;
            double cleanRms = ComputeRmsAc(cleaned);
            double outRms = ComputeRmsAc(chosen);
            double suppDb = (inRms > 1e-12)
                ? (20.0 * Math.Log10(inRms / Math.Max(cleanRms, inRms * 1e-7)))
                : 0.0;
            return new MsoPeelerResult
            {
                OutputSamples = chosen,
                ExtractedComponent = extracted,
                LockedFrequencyHz = lockedHz,
                LockedPhaseDeg = lockedPhaseDeg,
                LockedAmplitudeVolts = lockedAmpV,
                InputRmsVolts = inRms,
                OutputRmsVolts = outRms,
                SuppressionDb = suppDb,
                LockQualityDb = quality.Measured ? quality.ProminenceDb : double.NaN,
                DecodedBitsPreview = "",
                // R648 (MS-07): every locked frequency now travels with
                // the evidence for it, in the same sentence that states
                // it. A weak lock is printed, not hidden and not dropped.
                TelemetrySummary = head
                    + (quality.Measured || quality.Reason != null
                        ? (" · " + quality.Describe()) : "")
                    + (Math.Abs(lockedPhaseDeg) > 1e-6
                        ? (" · \u03c6=" + lockedPhaseDeg.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "\u00b0")
                        : "")
                    + " · Amp=" + lockedAmpV.ToString("0.000", CultureInfo.InvariantCulture) + " V"
                    + " · Supp=" + suppDb.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " dB"
                    + (req.OutputExtractedLayer ? " [Extracted Layer]" : " [Cleaned Residual]")
            };
        }

        private static double SampleCatmullRom(double[] y, double pos)
        {
            int n = y.Length;
            if (pos <= 0.0) return y[0];
            if (pos >= n - 1) return y[n - 1];
            int i1 = (int)Math.Floor(pos);
            double t = pos - i1;
            int i0 = i1 > 0 ? i1 - 1 : 0;
            int i2 = i1 + 1 < n ? i1 + 1 : n - 1;
            int i3 = i1 + 2 < n ? i1 + 2 : n - 1;
            double y0 = y[i0], y1 = y[i1], y2 = y[i2], y3 = y[i3];
            double t2 = t * t;
            double t3 = t2 * t;
            return 0.5 * ((2.0 * y1)
                + (-y0 + y2) * t
                + (2.0 * y0 - 5.0 * y1 + 4.0 * y2 - y3) * t2
                + (-y0 + 3.0 * y1 - 3.0 * y2 + y3) * t3);
        }

        private static string SliceSymbolsToBits(double[] wave, double fs, double symRate, double threshold)
        {
            if (wave == null || wave.Length < 8 || !(symRate > 0.0)) return "";
            double spb = fs / symRate;
            if (spb < 3.0) return "";

            // Fine 16-phase sub-sample Catmull-Rom eye-opening search + central 50%-eye integrate-and-dump
            const int phaseCandidates = 16;
            int bestSub = 0;
            double bestScore = -1.0;
            for (int p = 0; p < phaseCandidates; p++)
            {
                double offset = (p + 0.5) * spb / phaseCandidates;
                double score = 0.0;
                int cnt = 0;
                for (double pos = offset; pos < wave.Length - 1 && cnt < 64; pos += spb)
                {
                    double acc = 0.50 * (SampleCatmullRom(wave, pos) - threshold)
                               + 0.25 * (SampleCatmullRom(wave, pos - 0.18 * spb) - threshold)
                               + 0.25 * (SampleCatmullRom(wave, pos + 0.18 * spb) - threshold);
                    score += Math.Abs(acc);
                    cnt++;
                }
                if (cnt > 0 && (score / cnt) > bestScore)
                {
                    bestScore = score / cnt;
                    bestSub = p;
                }
            }

            double startPos = (bestSub + 0.5) * spb / phaseCandidates;
            var sb = new StringBuilder();
            const int maxBits = 24;
            for (double pos = startPos; pos < wave.Length - 1 && sb.Length < maxBits; pos += spb)
            {
                double acc = 0.50 * (SampleCatmullRom(wave, pos) - threshold)
                           + 0.25 * (SampleCatmullRom(wave, pos - 0.18 * spb) - threshold)
                           + 0.25 * (SampleCatmullRom(wave, pos + 0.18 * spb) - threshold);
                sb.Append(acc >= 0.0 ? '1' : '0');
            }
            return sb.ToString();
        }

        /// <summary>Internal, not private, for the same reason
        /// DetectInterfererSafeAmBw is: the battery measures this directly
        /// (R647/MS-03) instead of inferring it through the whole
        /// pipeline.</summary>
        /// <summary>R648 (MS-07): the lock, unchanged, for the callers
        /// that do not ask how good it was. Every number it returns is
        /// bit-identical to the pre-R648 one.</summary>
        internal static double LockToneFrequencyHz(double[] x, double fs, double fLo, double fHi)
        {
            LockQuality ignored;
            return LockToneFrequencyHz(x, fs, fLo, fHi, out ignored);
        }

        /// <summary>R648 (MS-07): the same lock, plus the evidence. The
        /// frequency is computed exactly as before - this overload only
        /// reports the prominence of the peak it chose over the median
        /// of the band it searched, and says plainly when there was no
        /// measurement at all.</summary>
        internal static double LockToneFrequencyHz(double[] x, double fs, double fLo, double fHi,
            out LockQuality quality)
        {
            int n = x.Length;
            if (fHi <= fLo || n < 8)
            {
                quality = LockQuality.NotMeasured(fHi <= fLo
                    ? "the search band is empty"
                    : "the record is shorter than 8 samples");
                return 0.5 * (fLo + fHi);
            }
            double mean = ComputeMean(x);
            // A stride-only scan aliases out-of-band energy into this search
            // range, even when its upper bound is below the reduced Nyquist.
            // Full-rate overlapping Hann segments keep the coarse search
            // bounded in memory without throwing away the capture tail.
            var xFullWin = new double[n];
            for (int i = 0; i < n; i++) xFullWin[i] = x[i] - mean;
            int fftLen, segLen;
            double[] spectrum = ComputeHannWelchSpectrum(xFullWin, true, out fftLen, out segLen);
            double df = fs / fftLen;
            int first = Math.Max(0, (int)Math.Floor(fLo / df));
            int last = Math.Min(spectrum.Length - 1, (int)Math.Ceiling(fHi / df));
            int bestBin = first;
            double bestPower = double.NegativeInfinity;
            for (int bin = first; bin <= last; bin++)
            {
                if (spectrum[bin] > bestPower) { bestPower = spectrum[bin]; bestBin = bin; }
            }
            double bestF = Clamp(bestBin * df, fLo, fHi);

            // R648 (MS-07): the evidence behind that choice, from the
            // spectrum already in hand. The MEDIAN of the band is the
            // reference, not the mean: a real carrier drags a mean
            // upwards and flatters itself, while the median of a band
            // that is mostly noise stays where the noise is.
            quality = LockQuality.From(ProminenceDb(spectrum, first, last));
            // R667 (MS-03): the runner-up, from the SAME spectrum, at no
            // extra transform cost. Leakage is why this needs a lobe
            // exclusion: a Hann-windowed tone puts real energy in the
            // bins either side of its own peak, and calling that energy
            // a "competing peak" would make every clean tone ambiguous.
            quality.CompetitorDb = CompetitorMarginDb(spectrum, first, last, bestBin);

            // Refine with a full-record Hann projection. A narrow search band
            // is entirely covered; a wider band gets at least two FFT bins on
            // each side, including an off-grid spectral peak.
            int nFull = Math.Max(1, n - 1);
            for (int i = 0; i < n; i++)
                xFullWin[i] *= 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / nFull));
            // R647 (MS-03/MS-11): the +-2*df span is MEASURED to be a
            // four-fold margin on the coarse stage - over the mirror's
            // sweep the Welch argmax is never more than 0.490 of a bin
            // out - so the span itself is left exactly as it was.
            double span = Math.Max(2.0 * df, fs / Math.Max(16, n));
            double a = Math.Max(fLo, bestF - span);
            double b = Math.Min(fHi, bestF + span);
            if (b <= a + 1e-9) return bestF;
            double refined = RefineTonePeakHz(xFullWin, fs, a, b);

            // R667 (MS-03): the fine stage is CONFINED to [a, b]. When it
            // comes back sitting on a boundary that is not also a band
            // edge, the maximum it was looking for is on the other side of
            // that boundary - the coarse argmax chose the wrong lobe and
            // the "refinement" is a clamp. R647 measured the span to be a
            // four-fold margin on the coarse stage and left the span
            // alone; this round does not widen it either. It reports when
            // the margin was not enough, instead of returning a boundary
            // with the same confidence as a peak.
            double edgeTol = 1e-6 * Math.Max(1.0, Math.Abs(bestF));
            bool atLow = refined <= a + edgeTol && a > fLo + edgeTol;
            bool atHigh = refined >= b - edgeTol && b < fHi - edgeTol;
            quality.PinnedToSpanEdge = atLow || atHigh;
            return refined;
        }

        /// <summary>R650 (MS-07): how constant the envelope of a
        /// complex baseband is, in dB - 20*log10(mean/std) of |z|. An
        /// FM carrier is flat here by definition; Gaussian noise sits
        /// at the Rayleigh value of 5.64 dB or below. NaN when there is
        /// nothing to measure.</summary>
        private static double EnvelopeConstancyDb(double[] re, double[] im)
        {
            if (re == null || im == null) return double.NaN;
            int n = Math.Min(re.Length, im.Length);
            if (n < 4) return double.NaN;
            double sum = 0.0;
            var env = new double[n];
            for (int i = 0; i < n; i++)
            {
                double a = re[i], b = im[i];
                if (!IsFinite(a) || !IsFinite(b)) return double.NaN;
                double v = Math.Sqrt(a * a + b * b);
                env[i] = v;
                sum += v;
            }
            double mean = sum / n;
            if (!(mean > 0.0)) return double.NaN;
            double acc = 0.0;
            for (int i = 0; i < n; i++)
            {
                double d = env[i] - mean;
                acc += d * d;
            }
            double sd = Math.Sqrt(acc / n);
            if (!(sd > 0.0)) return double.NaN;
            return 20.0 * Math.Log10(mean / sd);
        }

        /// <summary>R648 (MS-07): peak over band-median in dB, or NaN
        /// when there is nothing to compare - a dead band has no
        /// prominence, and saying NaN is the honest answer.</summary>
        private static double ProminenceDb(double[] spectrum, int first, int last)
        {
            int count = last - first + 1;
            if (spectrum == null || count < 3) return double.NaN;
            var band = new double[count];
            double peak = 0.0;
            for (int i = 0; i < count; i++)
            {
                double v = spectrum[first + i];
                if (!IsFinite(v) || v < 0.0) return double.NaN;
                band[i] = v;
                if (v > peak) peak = v;
            }
            Array.Sort(band);
            double median = (count & 1) == 1
                ? band[count >> 1]
                : 0.5 * (band[(count >> 1) - 1] + band[count >> 1]);
            if (!(peak > 0.0) || !(median > 0.0)) return double.NaN;
            return 10.0 * Math.Log10(peak / median);
        }

        /// <summary>R667 (MS-03): how far the chosen peak stands above
        /// the strongest peak that is NOT part of its own main lobe,
        /// in dB. Positive-infinity when the band holds nothing else;
        /// NaN when there was not enough band left to look at.
        ///
        /// THE HOLE THIS FILLS. The lock reported prominence over the
        /// band MEDIAN, which answers whether the band contains a
        /// signal. Put two tones in the band and the median is still
        /// noise, so the report stays enthusiastic while the argmax is
        /// deciding between two nearly equal peaks on the strength of
        /// whichever one noise happened to favour. The frequency can
        /// then jump between two values from record to record with no
        /// change in the reported quality at all.
        ///
        /// LEAKAGE IS THE REASON FOR THE EXCLUSION. A Hann window's
        /// main lobe is four bins wide, so the two bins either side of
        /// a peak carry that peak's OWN energy - about 6 dB down on the
        /// nearest neighbour. Counting them as competitors would mark
        /// every clean tone ambiguous. Welch's overlapped segments
        /// smear slightly wider, so three bins each side are excluded:
        /// still narrower than the gap at which two tones are
        /// separately resolvable, and it is the resolvable ones this
        /// statistic is about.</summary>
        private const int CompetitorLobeHalfBins = 3;

        private static double CompetitorMarginDb(double[] spectrum, int first, int last, int bestBin)
        {
            if (spectrum == null) return double.NaN;
            int count = last - first + 1;
            if (count < 3) return double.NaN;
            double peak = spectrum[bestBin];
            if (!IsFinite(peak) || !(peak > 0.0)) return double.NaN;

            int lo = bestBin - CompetitorLobeHalfBins;
            int hi = bestBin + CompetitorLobeHalfBins;
            double runnerUp = 0.0;
            int considered = 0;
            for (int bin = first; bin <= last; bin++)
            {
                if (bin >= lo && bin <= hi) continue;       // the peak's own lobe
                double v = spectrum[bin];
                if (!IsFinite(v) || v < 0.0) return double.NaN;
                considered++;
                if (v > runnerUp) runnerUp = v;
            }
            // Too narrow a band to hold a second peak at all: there is no
            // competitor measurement to report, and reporting "clear by
            // infinity" would be a claim the data cannot support.
            if (considered < 3) return double.NaN;
            if (!(runnerUp > 0.0)) return double.PositiveInfinity;
            return 10.0 * Math.Log10(peak / runnerUp);
        }

        /// <summary>The largest number of probes the lobe scan will
        /// spend. It binds only past about eight million samples, where
        /// the step grows beyond one record bin and the guarantee below
        /// weakens with it.</summary>
        private const int MaxLobeScanPoints = 512;

        /// <summary>R647 (MS-03, the long-record fallback): find the peak
        /// of the full-record projection inside [a, b].
        ///
        /// THE DEFECT THIS REPLACES. The span handed in is set by the
        /// WELCH transform (+-2 * fs/fftLen). The function being searched
        /// is the full-record Hann projection, whose main lobe is set by
        /// the RECORD (+-2 * fs/n). Those are the same size only while the
        /// record is no longer than the transform. A 524,288-sample record
        /// searched over a 65,536-point transform's span covers EIGHT
        /// lobes, and a golden section on a multi-lobe span is not a
        /// search - its first two probes compare one sidelobe against
        /// another, and that comparison carries no direction.
        ///
        /// A clean tone survives it (the lobe sits mid-span and the walk
        /// falls into it from either side), which is why this went
        /// unnoticed. Put a competing peak or ordinary noise in the span
        /// and the measured error on a 524,288-sample record is 4.8, 5.7
        /// and 11.1 record bins on the mirror's three witnesses - while
        /// the SAME signals at 262,144 samples are right to a hundredth of
        /// a bin. Doubling the data made the answer worse.
        ///
        /// THE REPAIR. A Hann main lobe is four record-bins wide, so
        /// sampling the span every record-bin cannot step over it. Take
        /// the best sample, then golden-section the one lobe around it.
        /// When the span is already no wider than one lobe - every record
        /// the transform covers, which is every record the product has
        /// ever been measured on - the scan does not run at all and the
        /// answer is bit-identical to the old one.</summary>
        internal static double RefineTonePeakHz(double[] xFullWin, double fs, double a, double b)
        {
            int n = xFullWin.Length;
            double binHz = fs / n;
            int points = (int)Math.Ceiling((b - a) / binHz);
            if (points <= 4)
            {
                // the span is inside one main lobe: unimodal, and the
                // golden section is exactly the right instrument.
                return GoldenSectionMax(
                    delegate(double f) { return WindowedPowerAt(xFullWin, fs, f); }, a, b, 28);
            }
            if (points > MaxLobeScanPoints) points = MaxLobeScanPoints;
            double step = (b - a) / points;
            double bestF = a;
            double bestPower = -1.0;
            for (int j = 0; j <= points; j++)
            {
                double f = a + j * step;
                double p = WindowedPowerAt(xFullWin, fs, f);
                if (p > bestPower) { bestPower = p; bestF = f; }
            }
            double lobe = 2.0 * binHz;
            double lo = Math.Max(a, bestF - lobe);
            double hi = Math.Min(b, bestF + lobe);
            if (hi <= lo + 1e-12) return bestF;
            return GoldenSectionMax(
                delegate(double f) { return WindowedPowerAt(xFullWin, fs, f); }, lo, hi, 28);
        }

        private static double WindowedPowerAt(double[] xw, double fs, double freqHz)
        {
            int n = xw.Length;
            double w = 2.0 * Math.PI * freqHz / fs;
            double cosW = Math.Cos(w);
            double sinW = Math.Sin(w);
            double c = 1.0, s = 0.0;
            double re = 0.0, im = 0.0;
            for (int i = 0; i < n; i++)
            {
                double v = xw[i];
                re += v * c;
                im -= v * s;
                double nextC = c * cosW - s * sinW;
                s = s * cosW + c * sinW;
                c = nextC;
            }
            return re * re + im * im;
        }

        /// <summary>R649 (MS-07): the squaring-loop lock, unchanged,
        /// for callers that do not ask how much its answer is worth.</summary>
        internal static void LockComplexToneHz(
            double[] zRe,
            double[] zIm,
            double fs,
            double fLo,
            double fHi,
            out double lockedHz,
            out double lockedPhaseRad)
        {
            LockQuality ignored;
            LockComplexToneHz(zRe, zIm, fs, fLo, fHi, out lockedHz,
                out lockedPhaseRad, out ignored);
        }

        /// <summary>R649 (MS-07): the same lock, plus the evidence.
        /// Without it a record with no BPSK in it at all still produced
        /// an offset - over 200 noise-only trials those offsets spread
        /// across 15961 Hz of a 16000 Hz band - and the window printed
        /// fApprox plus that offset as a measured carrier. The statistic
        /// is the prominence of the chosen peak over the MEDIAN of the
        /// 97 points this scan already computes, judged against
        /// LockQuality.ScanFloorDb, which was measured for it.</summary>
        internal static void LockComplexToneHz(
            double[] zRe,
            double[] zIm,
            double fs,
            double fLo,
            double fHi,
            out double lockedHz,
            out double lockedPhaseRad,
            out LockQuality quality)
        {
            int n = zRe.Length;
            if (n < 4 || fHi <= fLo)
            {
                lockedHz = 0.0;
                lockedPhaseRad = 0.0;
                quality = LockQuality.NotMeasured(n < 4
                    ? "the record is shorter than 4 samples"
                    : "the offset search band is empty");
                return;
            }
            int steps = 96;
            double bestF = 0.0;
            double bestMag = -1.0;
            var scan = new double[steps + 1];
            for (int s = 0; s <= steps; s++)
            {
                double f = fLo + (fHi - fLo) * s / steps;
                double re, im;
                ComplexCorr(zRe, zIm, fs, f, out re, out im);
                double mag = re * re + im * im;
                scan[s] = mag;
                if (mag > bestMag) { bestMag = mag; bestF = f; }
            }
            // R649 (MS-07): the SAME peak-over-band-median used for the
            // real-tone lock, over the scan this function already ran.
            quality = LockQuality.From(ProminenceDb(scan, 0, steps),
                LockQuality.ScanFloorDb);
            double span = Math.Max(2.0 * (fHi - fLo) / steps, fs / n);
            double a = Math.Max(fLo, bestF - span);
            double b = Math.Min(fHi, bestF + span);
            const double invPhi = 0.6180339887498948;
            double cPt = b - invPhi * (b - a);
            double dPt = a + invPhi * (b - a);
            double r1, i1, r2, i2;
            ComplexCorr(zRe, zIm, fs, cPt, out r1, out i1);
            ComplexCorr(zRe, zIm, fs, dPt, out r2, out i2);
            double ec = r1 * r1 + i1 * i1;
            double ed = r2 * r2 + i2 * i2;
            for (int it = 0; it < 24; it++)
            {
                if (ec >= ed)
                {
                    b = dPt; dPt = cPt; ed = ec;
                    cPt = b - invPhi * (b - a);
                    ComplexCorr(zRe, zIm, fs, cPt, out r1, out i1);
                    ec = r1 * r1 + i1 * i1;
                }
                else
                {
                    a = cPt; cPt = dPt; ec = ed;
                    dPt = a + invPhi * (b - a);
                    ComplexCorr(zRe, zIm, fs, dPt, out r2, out i2);
                    ed = r2 * r2 + i2 * i2;
                }
            }
            lockedHz = 0.5 * (a + b);
            double fRe, fIm;
            ComplexCorr(zRe, zIm, fs, lockedHz, out fRe, out fIm);
            lockedPhaseRad = Math.Atan2(fIm, fRe);
        }

        private static void ComplexCorr(double[] zRe, double[] zIm, double fs, double fHz, out double sumRe, out double sumIm)
        {
            int n = zRe.Length;
            double w = 2.0 * Math.PI * fHz / fs;
            double cosW = Math.Cos(w), sinW = Math.Sin(w);
            double c = 1.0, s = 0.0;
            sumRe = 0.0;
            sumIm = 0.0;
            for (int i = 0; i < n; i++)
            {
                // z[i] * exp(-j w i) = (zRe + j zIm)(c - j s)
                sumRe += zRe[i] * c + zIm[i] * s;
                sumIm += zIm[i] * c - zRe[i] * s;
                double nextC = c * cosW - s * sinW;
                s = s * cosW + c * sinW;
                c = nextC;
            }
        }

        private static void SolveTwoBasisLeastSquares(double[] x, double[] u, double[] v, out double alpha, out double beta)
        {
            int n = x.Length;
            double sUU = 0.0, sVV = 0.0, sUV = 0.0, sXU = 0.0, sXV = 0.0;
            for (int i = 0; i < n; i++)
            {
                double ui = u[i];
                double vi = v[i];
                double xi = x[i];
                sUU += ui * ui;
                sVV += vi * vi;
                sUV += ui * vi;
                sXU += xi * ui;
                sXV += xi * vi;
            }
            double det = sUU * sVV - sUV * sUV;
            // Compare geometry, not signal amplitude: the old absolute
            // determinant cutoff treated identical columns differently when
            // their units were scaled. Never return plausible coefficients
            // from a singular two-column fit.
            if (!IsFinite(det) || !(sUU > 0.0) || !(sVV > 0.0)
                || Math.Abs(det) / Math.Max(sUU * sVV, double.Epsilon) <= 1e-12)
                throw new InvalidOperationException("singular two-basis least-squares fit");
            alpha = (sVV * sXU - sUV * sXV) / det;
            beta = (sUU * sXV - sUV * sXU) / det;
        }

        private static double[] SolveHarmonicGramSystem(double[] x, double fs, double f0Hz, int harmonics)
        {
            int n = x.Length;
            int dim = 2 * harmonics + 1;
            var ata = new double[dim, dim];
            var atx = new double[dim];
            var row = new double[dim];
            double w0 = 2.0 * Math.PI * f0Hz / fs;
            double cosW0 = Math.Cos(w0);
            double sinW0 = Math.Sin(w0);
            double c1 = 1.0, s1 = 0.0;

            for (int i = 0; i < n; i++)
            {
                row[0] = 1.0;
                // Chebyshev recurrence across harmonics h = 1..harmonics
                double ch = c1, sh = s1;
                row[1] = ch;
                row[2] = sh;
                for (int h = 2; h <= harmonics; h++)
                {
                    double nextCh = ch * c1 - sh * s1;
                    sh = sh * c1 + ch * s1;
                    ch = nextCh;
                    row[2 * h - 1] = ch;
                    row[2 * h] = sh;
                }

                double xi = x[i];
                for (int r = 0; r < dim; r++)
                {
                    double vr = row[r];
                    atx[r] += vr * xi;
                    for (int c = r; c < dim; c++)
                    {
                        ata[r, c] += vr * row[c];
                    }
                }

                double nextC1 = c1 * cosW0 - s1 * sinW0;
                s1 = s1 * cosW0 + c1 * sinW0;
                c1 = nextC1;
                if ((i & 511) == 511)
                {
                    double ang = w0 * (i + 1);
                    c1 = Math.Cos(ang);
                    s1 = Math.Sin(ang);
                }
            }

            double ridge = 1e-12 * Math.Max(1.0, n);
            for (int r = 0; r < dim; r++)
            {
                ata[r, r] += ridge;
                for (int c = 0; c < r; c++) ata[r, c] = ata[c, r];
            }
            return SolveLinearSystem(ata, atx, dim);
        }

        private static double EvalVarproEnergy(double[] xAc, double fs, double f0Hz, int maxH, double nyq)
        {
            int activeH = 0;
            for (int h = 1; h <= maxH; h++)
            {
                if (h * f0Hz < nyq) activeH = h;
                else break;
            }
            if (activeH < 1) return 0.0;
            int n = xAc.Length;
            int dim = 2 * activeH;
            var ata = new double[dim, dim];
            var atx = new double[dim];
            var row = new double[dim];
            double w0 = 2.0 * Math.PI * f0Hz / fs;
            double cosW0 = Math.Cos(w0), sinW0 = Math.Sin(w0);
            double c1 = 1.0, s1 = 0.0;

            for (int i = 0; i < n; i++)
            {
                double ch = c1, sh = s1;
                row[0] = ch;
                row[1] = sh;
                for (int h = 2; h <= activeH; h++)
                {
                    double nextCh = ch * c1 - sh * s1;
                    sh = sh * c1 + ch * s1;
                    ch = nextCh;
                    row[2 * h - 2] = ch;
                    row[2 * h - 1] = sh;
                }
                double xi = xAc[i];
                for (int r = 0; r < dim; r++)
                {
                    double vr = row[r];
                    atx[r] += vr * xi;
                    for (int c = r; c < dim; c++) ata[r, c] += vr * row[c];
                }
                double nextC1 = c1 * cosW0 - s1 * sinW0;
                s1 = s1 * cosW0 + c1 * sinW0;
                c1 = nextC1;
                if ((i & 511) == 511)
                {
                    double ang = w0 * (i + 1);
                    c1 = Math.Cos(ang);
                    s1 = Math.Sin(ang);
                }
            }
            double ridge = 1e-12 * Math.Max(1.0, n);
            for (int r = 0; r < dim; r++)
            {
                ata[r, r] += ridge;
                for (int c = 0; c < r; c++) ata[r, c] = ata[c, r];
            }
            double[] cVec = SolveLinearSystem(ata, atx, dim);
            double projEnergy = 0.0;
            for (int r = 0; r < dim; r++) projEnergy += cVec[r] * atx[r];
            return projEnergy;
        }

        private static double RefineVarproFundamentalHz(
            double[] x, double fs, double fInit, double fLo, double fHi, int maxH, double nyq)
        {
            int n = x.Length;
            if (n < 8) return fInit;
            double mean = ComputeMean(x);
            var xAc = new double[n];
            for (int i = 0; i < n; i++) xAc[i] = x[i] - mean;

            double halfSpan = Math.Max(1.5 * fs / n, 1e-4 * fInit);
            double a = Math.Max(fLo, fInit - halfSpan);
            double b = Math.Min(fHi, fInit + halfSpan);
            if (b <= a) return fInit;

            const double invPhi = 0.6180339887498948;
            double cPt = b - invPhi * (b - a);
            double dPt = a + invPhi * (b - a);
            double ec = EvalVarproEnergy(xAc, fs, cPt, maxH, nyq);
            double ed = EvalVarproEnergy(xAc, fs, dPt, maxH, nyq);
            for (int it = 0; it < 22; it++)
            {
                if (ec >= ed)
                {
                    b = dPt; dPt = cPt; ed = ec;
                    cPt = b - invPhi * (b - a);
                    ec = EvalVarproEnergy(xAc, fs, cPt, maxH, nyq);
                }
                else
                {
                    a = cPt; cPt = dPt; ec = ed;
                    dPt = a + invPhi * (b - a);
                    ed = EvalVarproEnergy(xAc, fs, dPt, maxH, nyq);
                }
            }
            return 0.5 * (a + b);
        }

        /// <summary>R186 Capture-Grade Zero-Phase 8th-Order Butterworth Filter:
        /// cascades two 2nd-order Butterworth sections (angles pi/8 and 3*pi/8) forward
        /// and backward (filtfilt) with pre-warped -3.0103 dB composite cutoff compensation
        /// and up to 4,096-sample odd-symmetric endpoint reflection (-48 dB/octave, 0.000 deg phase).</summary>
        public static double[] FiltFiltButterworth4(double[] x, double fs, double cutoffHz, bool highPass)
        {
            int n = x.Length;
            if (n < 4) return (double[])x.Clone();

            // Pre-scale prototype corner so |H_4(j*wc)|^2 = 1/sqrt(2) (-3.0103 dB after forward+backward!)
            const double filtfiltCornerScale = 1.1164830352627392; // (sqrt(2) - 1)^(-1/8)
            double fcReq = Clamp(cutoffHz, 0.0002 * fs, 0.485 * fs);
            double fcSec = !highPass
                ? Clamp(fcReq * filtfiltCornerScale, 0.0002 * fs, 0.488 * fs)
                : Clamp(fcReq / filtfiltCornerScale, 0.0002 * fs, 0.488 * fs);

            double ita = 1.0 / Math.Tan(Math.PI * fcSec / fs);
            const double d1 = 1.8477590650225735; // 2 * cos(pi / 8)
            const double d2 = 0.7653668647301795; // 2 * cos(3 * pi / 8)

            double b10, b11, b12, a11, a12;
            double b20, b21, b22, a21, a22;
            ComputeButterworthSection(ita, d1, highPass, out b10, out b11, out b12, out a11, out a12);
            ComputeButterworthSection(ita, d2, highPass, out b20, out b21, out b22, out a21, out a22);

            int pad = Math.Min(n - 1, Math.Max(24, (int)Math.Ceiling(4.0 * fs / fcReq)));
            if (pad > 4096) pad = Math.Min(n - 1, 4096);
            int total = n + 2 * pad;
            var work = new double[total];
            double left0 = x[0];
            double rightN = x[n - 1];
            for (int i = 0; i < pad; i++)
            {
                work[i] = 2.0 * left0 - x[pad - i];
            }
            Array.Copy(x, 0, work, pad, n);
            for (int i = 0; i < pad; i++)
            {
                work[pad + n + i] = 2.0 * rightN - x[n - 2 - i];
            }

            // Forward cascade (Section 1 -> Section 2), then Backward cascade (Section 2 -> Section 1)
            RunBiquadInPlace(work, b10, b11, b12, a11, a12, false);
            RunBiquadInPlace(work, b20, b21, b22, a21, a22, false);
            RunBiquadInPlace(work, b20, b21, b22, a21, a22, true);
            RunBiquadInPlace(work, b10, b11, b12, a11, a12, true);

            var res = new double[n];
            Array.Copy(work, pad, res, 0, n);
            return res;
        }

        private static void ComputeButterworthSection(
            double ita, double damp, bool highPass,
            out double b0, out double b1, out double b2, out double a1, out double a2)
        {
            double ita2 = ita * ita;
            double norm = 1.0 / (1.0 + damp * ita + ita2);
            if (!highPass)
            {
                b0 = norm;
                b1 = 2.0 * b0;
                b2 = b0;
            }
            else
            {
                b0 = ita2 * norm;
                b1 = -2.0 * b0;
                b2 = b0;
            }
            a1 = 2.0 * (1.0 - ita2) * norm;
            a2 = (1.0 - damp * ita + ita2) * norm;
        }

        /// <summary>Zero-phase forward-backward (filtfilt) 2nd-order Butterworth filter
        /// (effective 4th-order magnitude response, exact 0.0 deg phase shift) with
        /// odd-symmetric endpoint reflection to suppress edge transients.</summary>
        public static double[] FiltFiltButterworth2(double[] x, double fs, double cutoffHz, bool highPass)
        {
            int n = x.Length;
            if (n < 4) return (double[])x.Clone();
            double fc = Clamp(cutoffHz, 0.0002 * fs, 0.485 * fs);
            double ita = 1.0 / Math.Tan(Math.PI * fc / fs);
            const double sqrt2 = 1.4142135623730951;
            double b0, b1, b2, a1, a2;
            double norm = 1.0 / (1.0 + sqrt2 * ita + ita * ita);
            if (!highPass)
            {
                b0 = norm;
                b1 = 2.0 * b0;
                b2 = b0;
            }
            else
            {
                b0 = ita * ita * norm;
                b1 = -2.0 * b0;
                b2 = b0;
            }
            a1 = 2.0 * (1.0 - ita * ita) * norm;
            a2 = (1.0 - sqrt2 * ita + ita * ita) * norm;

            int pad = Math.Min(n - 1, Math.Max(12, (int)Math.Ceiling(2.5 * fs / fc)));
            if (pad > 1024) pad = Math.Min(n - 1, 1024);
            int total = n + 2 * pad;
            var work = new double[total];
            double left0 = x[0];
            double rightN = x[n - 1];
            for (int i = 0; i < pad; i++)
            {
                work[i] = 2.0 * left0 - x[pad - i];
            }
            Array.Copy(x, 0, work, pad, n);
            for (int i = 0; i < pad; i++)
            {
                work[pad + n + i] = 2.0 * rightN - x[n - 2 - i];
            }

            RunBiquadInPlace(work, b0, b1, b2, a1, a2, false);
            RunBiquadInPlace(work, b0, b1, b2, a1, a2, true);

            var res = new double[n];
            Array.Copy(work, pad, res, 0, n);
            return res;
        }

        private static void RunBiquadInPlace(double[] buf, double b0, double b1, double b2, double a1, double a2, bool reverse)
        {
            int n = buf.Length;
            double dcGain = (b0 + b1 + b2) / Math.Max(1e-12, 1.0 + a1 + a2);
            double x0 = reverse ? buf[n - 1] : buf[0];
            // Direct-Form II Transposed steady-state initialization
            double z1 = (b1 + b2 - (a1 + a2) * dcGain) * x0;
            double z2 = (b2 - a2 * dcGain) * x0;

            if (!reverse)
            {
                for (int i = 0; i < n; i++)
                {
                    double xi = buf[i];
                    double yi = b0 * xi + z1;
                    z1 = b1 * xi - a1 * yi + z2;
                    z2 = b2 * xi - a2 * yi;
                    buf[i] = yi;
                }
            }
            else
            {
                for (int i = n - 1; i >= 0; i--)
                {
                    double xi = buf[i];
                    double yi = b0 * xi + z1;
                    z1 = b1 * xi - a1 * yi + z2;
                    z2 = b2 * xi - a2 * yi;
                    buf[i] = yi;
                }
            }
        }

        private static double[] SolveLinearSystem(double[,] a, double[] b, int dim)
        {
            // Scaled partial pivoting: an absolute 1e-18 cutoff silently
            // accepted singular fits at some amplitudes and rejected the
            // same geometry at others. A failed fit is NEVER a coefficient.
            var m = new double[dim, dim + 1];
            var rowScale = new double[dim];
            for (int r = 0; r < dim; r++)
            {
                for (int c = 0; c < dim; c++)
                {
                    m[r, c] = a[r, c];
                    rowScale[r] = Math.Max(rowScale[r], Math.Abs(a[r, c]));
                }
                m[r, dim] = b[r];
                if (!(rowScale[r] > 0.0) || !IsFinite(rowScale[r]))
                    throw new InvalidOperationException("singular or non-finite Gram matrix");
            }
            for (int p = 0; p < dim; p++)
            {
                int maxRow = p;
                double best = -1.0;
                for (int r = p; r < dim; r++)
                {
                    double score = Math.Abs(m[r, p]) / rowScale[r];
                    if (score > best) { best = score; maxRow = r; }
                }
                if (!(best > 1e-12) || !IsFinite(best))
                    throw new InvalidOperationException("singular or ill-conditioned Gram matrix");
                if (maxRow != p)
                {
                    for (int c = 0; c <= dim; c++)
                    {
                        double tmp = m[p, c]; m[p, c] = m[maxRow, c]; m[maxRow, c] = tmp;
                    }
                    double scale = rowScale[p]; rowScale[p] = rowScale[maxRow]; rowScale[maxRow] = scale;
                }
                double pivot = m[p, p];
                for (int c = p; c <= dim; c++) m[p, c] /= pivot;
                for (int r = 0; r < dim; r++)
                {
                    if (r == p) continue;
                    double factor = m[r, p];
                    for (int c = p; c <= dim; c++) m[r, c] -= factor * m[p, c];
                }
            }
            var sol = new double[dim];
            for (int r = 0; r < dim; r++)
            {
                sol[r] = m[r, dim];
                if (!IsFinite(sol[r])) throw new InvalidOperationException("non-finite Gram solution");
            }
            return sol;
        }

        private static double GoldenSectionMax(Func<double, double> fn, double a, double b, int iterations)
        {
            if (b <= a) return a;
            const double invPhi = 0.6180339887498948;
            double cPt = b - invPhi * (b - a);
            double dPt = a + invPhi * (b - a);
            double ec = fn(cPt);
            double ed = fn(dPt);
            for (int it = 0; it < iterations; it++)
            {
                if (ec >= ed)
                {
                    b = dPt;
                    dPt = cPt;
                    ed = ec;
                    cPt = b - invPhi * (b - a);
                    ec = fn(cPt);
                }
                else
                {
                    a = cPt;
                    cPt = dPt;
                    ec = ed;
                    dPt = a + invPhi * (b - a);
                    ed = fn(dPt);
                }
            }
            return 0.5 * (a + b);
        }

        // Interpolate only within the existing full-rate spectrum. This is a
        // coarse search score, not a new time-domain sample or measurement.
        private static double SpectrumPowerAt(double[] spectrum, double binHz, double frequency)
        {
            if (spectrum == null || !(binHz > 0.0) || frequency < 0.0) return 0.0;
            double bin = frequency / binHz;
            if (bin >= spectrum.Length - 1) return bin == spectrum.Length - 1 ? spectrum[spectrum.Length - 1] : 0.0;
            int i = (int)bin;
            double t = bin - i;
            return (1.0 - t) * spectrum[i] + t * spectrum[i + 1];
        }

        // Bound this optional high-resolution workspace independently of the
        // caller's capture size. Longer captures use the coherent full-rate
        // direct search below instead of truncating or decimating samples.
        private const int NearSpectrumMaximumSamples = 1 << 22;

        private static void ComputeFullHannSpectrum(double[] x, out double[] re, out double[] im)
        {
            int n = x.Length, fftLen = 1;
            while (fftLen < n) fftLen <<= 1;
            re = new double[fftLen]; im = new double[fftLen];
            int denom = Math.Max(1, n - 1);
            for (int k = 0; k < n; k++)
                re[k] = x[k] * (0.5 * (1.0 - Math.Cos(2.0 * Math.PI * k / denom)));
            Radix2FftInPlace(re, im);
        }

        private static double FullSpectrumPowerAt(double[] re, double[] im, double binHz, double frequency)
        {
            if (!(binHz > 0.0) || frequency < 0.0) return 0.0;
            double bin = frequency / binHz;
            int last = re.Length >> 1;
            if (bin > last) return 0.0;
            int i = (int)bin;
            double p0 = re[i] * re[i] + im[i] * im[i];
            if (i == last) return p0;
            double p1 = re[i + 1] * re[i + 1] + im[i + 1] * im[i + 1];
            double t = bin - i;
            return (1.0 - t) * p0 + t * p1;
        }

        internal static double DetectInterfererSafeAmBw(double[] xAc, double fs, double fLock, double userBwHz)
        {
            int n = xAc.Length;
            double bwNom = Clamp(userBwHz * 1.40, Math.Max(2.0, fs / Math.Max(16, n)), Math.Min(0.42 * fs, 0.80 * fLock));
            if (n < 32) return bwNom;

            // A strided point-sample is not an anti-alias filter. Use every
            // sample in bounded, overlapping full-rate Hann FFT segments, then
            // search their mean power. Resolution is limited by segment length.
            int fftLen, segLen;
            double[] spectrum = ComputeHannWelchSpectrum(xAc, true, out fftLen, out segLen);
            double binHz = fs / fftLen;
            double dfStart = Math.Max(3.0 * fs / Math.Max(16, segLen), 40.0);
            double nearestInterfererDf = double.PositiveInfinity;
            double nearStart = Math.Max(3.0 * fs / n, 40.0);
            double nearEnd = Math.Min(bwNom, dfStart);
            if (nearEnd > nearStart)
            {
                // A long record can resolve a nearby interferer that a
                // bounded Welch segment cannot. Inspect that narrow band on
                // the original grid before using the coarser wide scan.
                Func<double, double> nearPower;
                double searchBin;
                if (n <= NearSpectrumMaximumSamples)
                {
                    double[] fullRe, fullIm;
                    ComputeFullHannSpectrum(xAc, out fullRe, out fullIm);
                    searchBin = fs / fullRe.Length;
                    nearPower = delegate(double f) { return FullSpectrumPowerAt(fullRe, fullIm, searchBin, f); };
                }
                else
                {
                    var windowed = new double[n];
                    int denom = n - 1;
                    for (int k = 0; k < n; k++)
                        windowed[k] = xAc[k] * (0.5 * (1.0 - Math.Cos(2.0 * Math.PI * k / denom)));
                    searchBin = fs / n;
                    nearPower = delegate(double f) { return WindowedPowerAt(windowed, fs, f); };
                }
                double fullCarrier = Math.Max(1e-18, nearPower(fLock));
                int nearSteps = Math.Max(8, (int)Math.Ceiling((nearEnd - nearStart) / (0.5 * searchBin)));
                if (n > NearSpectrumMaximumSamples) nearSteps = Math.Min(128, nearSteps);
                for (int s = 1; s <= nearSteps; s++)
                {
                    double df = nearStart + (nearEnd - nearStart) * s / nearSteps;
                    double pLo = fLock - df > 2.0 ? nearPower(fLock - df) : 0.0;
                    double pHi = fLock + df < 0.48 * fs ? nearPower(fLock + df) : 0.0;
                    double hiSide = Math.Max(pLo, pHi);
                    double loSide = Math.Min(pLo, pHi);
                    if (hiSide > 0.08 * fullCarrier && hiSide > 16.0 * Math.Max(loSide, 1e-18 * fullCarrier))
                    { nearestInterfererDf = df; break; }
                }
            }
            if (double.IsInfinity(nearestInterfererDf) && bwNom > dfStart * 1.25)
            {
                double carrierP = Math.Max(1e-18, SpectrumPowerAt(spectrum, binHz, fLock));
                int steps = Math.Max(96, (int)Math.Ceiling((bwNom - dfStart) / Math.Max(0.5, 0.5 * binHz)));
                steps = Math.Min(65536, steps);
                for (int s = 1; s <= steps; s++)
                {
                    double df = dfStart + (bwNom - dfStart) * s / steps;
                    double pLo = fLock - df > 2.0 ? SpectrumPowerAt(spectrum, binHz, fLock - df) : 0.0;
                    double pHi = fLock + df < 0.48 * fs ? SpectrumPowerAt(spectrum, binHz, fLock + df) : 0.0;
                    double hiSide = Math.Max(pLo, pHi);
                    double loSide = Math.Min(pLo, pHi);
                    if (hiSide > 0.08 * carrierP && hiSide > 16.0 * Math.Max(loSide, 1e-18 * carrierP))
                    { nearestInterfererDf = df; break; }
                }
            }
            if (!double.IsInfinity(nearestInterfererDf))
            {
                double guarded = Math.Max(Math.Max(2.0, 2.0 * fs / n), 0.58 * nearestInterfererDf);
                if (guarded < bwNom) bwNom = guarded;
            }
            return bwNom;
        }

        internal static double ScanSymmetricSidebandPeakHz(
            double[] xAc, double fs, double fcHz, double fmMin, double fmMax, out double bestFmHz)
        {
            bestFmHz = 0.5 * (fmMin + fmMax);
            int n = xAc.Length;
            if (n < 32 || fmMax <= fmMin) return 0.0;

            // Fit the carrier on the original grid. Its global Hann-weighted
            // projection establishes a comparable, normalized threshold.
            double wc = 2.0 * Math.PI * fcHz / fs;
            double cosWc = Math.Cos(wc), sinWc = Math.Sin(wc);
            double cCur = 1.0, sCur = 0.0;
            double a00 = 1e-12, a01 = 0.0, a11 = 1e-12, b0 = 0.0, b1 = 0.0;
            double rawRe = 0.0, rawIm = 0.0;
            int denom = Math.Max(1, n - 1);
            for (int k = 0; k < n; k++)
            {
                double v = xAc[k];
                double hann = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * k / denom));
                a00 += cCur * cCur; a01 += cCur * sCur; a11 += sCur * sCur;
                b0 += cCur * v; b1 += sCur * v;
                rawRe += hann * v * cCur; rawIm += hann * v * sCur;
                double nc = cCur * cosWc - sCur * sinWc;
                sCur = sCur * cosWc + cCur * sinWc; cCur = nc;
                if ((k & 511) == 511)
                {
                    double ang = wc * (k + 1); cCur = Math.Cos(ang); sCur = Math.Sin(ang);
                }
            }
            double carrierPower = (rawRe * rawRe + rawIm * rawIm) * (16.0 / ((double)n * n));
            double det = a00 * a11 - a01 * a01;
            double ac = 0.0, bs = 0.0;
            if (Math.Abs(det) > 1e-18)
            {
                ac = (a11 * b0 - a01 * b1) / det;
                bs = (-a01 * b0 + a00 * b1) / det;
            }
            var residual = new double[n];
            cCur = 1.0; sCur = 0.0;
            for (int k = 0; k < n; k++)
            {
                residual[k] = xAc[k] - (ac * cCur + bs * sCur);
                double nc = cCur * cosWc - sCur * sinWc;
                sCur = sCur * cosWc + cCur * sinWc; cCur = nc;
                if ((k & 511) == 511)
                {
                    double ang = wc * (k + 1); cCur = Math.Cos(ang); sCur = Math.Sin(ang);
                }
            }
            int fftLen, segLen;
            double[] spectrum = ComputeHannWelchSpectrum(residual, true, out fftLen, out segLen);
            double binHz = fs / fftLen;
            double fmLo = Math.Max(fmMin, 1.85 * fs / Math.Max(16, segLen));
            double normalized = 0.0;
            if (fmMax > fmLo)
            {
                int steps = Math.Max(240, (int)Math.Ceiling((fmMax - fmLo) / Math.Max(0.5, 0.5 * binHz)));
                steps = Math.Min(65536, steps);
                for (int s = 0; s <= steps; s++)
                {
                    double fm = fmLo + (fmMax - fmLo) * s / steps;
                    if (fcHz - fm <= 2.0 || fcHz + fm >= 0.48 * fs) continue;
                    double pL = SpectrumPowerAt(spectrum, binHz, fcHz - fm);
                    double pU = SpectrumPowerAt(spectrum, binHz, fcHz + fm);
                    double sym = Math.Sqrt(pL) * Math.Sqrt(pU) * (16.0 / ((double)segLen * segLen));
                    if (sym > normalized) { normalized = sym; bestFmHz = fm; }
                }
            }

            // Welch segments cap coarse resolution. Close sidebands that the
            // whole record can resolve need a separate coherent full-rate
            // search; never replace them with a strided/aliased estimate.
            double nearLo = Math.Max(fmMin, 1.85 * fs / n);
            double nearHi = Math.Min(fmMax, fmLo);
            if (nearHi > nearLo)
            {
                Func<double, double> nearPower;
                double searchBin;
                if (n <= NearSpectrumMaximumSamples)
                {
                    double[] fullRe, fullIm;
                    ComputeFullHannSpectrum(residual, out fullRe, out fullIm);
                    searchBin = fs / fullRe.Length;
                    nearPower = delegate(double f) { return FullSpectrumPowerAt(fullRe, fullIm, searchBin, f); };
                }
                else
                {
                    for (int k = 0; k < n; k++)
                        residual[k] *= 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * k / denom));
                    searchBin = fs / n;
                    nearPower = delegate(double f) { return WindowedPowerAt(residual, fs, f); };
                }
                int nearSteps = Math.Max(8, (int)Math.Ceiling((nearHi - nearLo) / (0.5 * searchBin)));
                if (n > NearSpectrumMaximumSamples) nearSteps = Math.Min(128, nearSteps);
                double scale = 16.0 / ((double)n * n);
                for (int s = 0; s <= nearSteps; s++)
                {
                    double fm = nearLo + (nearHi - nearLo) * s / nearSteps;
                    if (fcHz - fm <= 2.0 || fcHz + fm >= 0.48 * fs) continue;
                    double pL = nearPower(fcHz - fm);
                    double pU = nearPower(fcHz + fm);
                    double sym = Math.Sqrt(pL) * Math.Sqrt(pU) * scale;
                    if (sym > normalized) { normalized = sym; bestFmHz = fm; }
                }
            }
            if (normalized < 2.5e-5 * Math.Max(1e-18, carrierPower)) return 0.0;
            return normalized;
        }

        private static List<double[]> ExtractOutOfBandToneCols(
            double[] xAc, double fs, double fcHz, double guardBwHz, int maxTones)
        {
            var cols = new List<double[]>();
            int n = xAc.Length;
            if (n < 32 || maxTones <= 0) return cols;

            int fftLen;
            int segLen;
            double[] specP = ComputeHannWelchSpectrum(xAc, true, out fftLen, out segLen);
            double df = fs / fftLen;
            double nyq = 0.49 * fs;
            double maxP = 0.0;
            for (int b = 2; b < specP.Length - 2; b++)
            {
                if (specP[b] > maxP) maxP = specP[b];
            }
            if (maxP <= 1e-18) return cols;

            int exclBins = Math.Max(3, (int)Math.Ceiling(2.5 * fftLen / Math.Max(16, segLen)));
            double exclGuard = Math.Max(guardBwHz, 3.5 * fs / Math.Max(16, segLen));
            var pickedBins = new List<int>();
            for (int pass = 0; pass < maxTones; pass++)
            {
                double bestP = 1e-4 * maxP;
                int bestB = -1;
                for (int b = 2; b < specP.Length - 2; b++)
                {
                    double fBin = b * df;
                    if (fBin < 10.0 || fBin > nyq) continue;
                    if (Math.Abs(fBin - fcHz) <= exclGuard) continue;
                    double p = specP[b];
                    if (p < specP[b - 1] || p < specP[b + 1] || p <= bestP) continue;
                    bool nearPrev = false;
                    for (int q = 0; q < pickedBins.Count; q++)
                    {
                        if (Math.Abs(b - pickedBins[q]) <= exclBins) { nearPrev = true; break; }
                    }
                    if (!nearPrev)
                    {
                        bestP = p;
                        bestB = b;
                    }
                }
                if (bestB < 0) break;
                pickedBins.Add(bestB);
                double fRef = LockToneFrequencyHz(xAc, fs,
                    Math.Max(5.0, (bestB - 2.0) * df),
                    Math.Min(nyq, (bestB + 2.0) * df));
                if (Math.Abs(fRef - fcHz) <= guardBwHz) continue;

                var cVec = new double[n];
                var sVec = new double[n];
                double w = 2.0 * Math.PI * fRef / fs;
                double cw = Math.Cos(w), sw = Math.Sin(w);
                double cc = 1.0, ss = 0.0;
                for (int i = 0; i < n; i++)
                {
                    cVec[i] = cc;
                    sVec[i] = ss;
                    double nc = cc * cw - ss * sw;
                    ss = ss * cw + cc * sw;
                    cc = nc;
                    if ((i & 511) == 511)
                    {
                        double ang = w * (i + 1);
                        cc = Math.Cos(ang);
                        ss = Math.Sin(ang);
                    }
                }
                cols.Add(cVec);
                cols.Add(sVec);
            }
            return cols;
        }

        private static List<double> BuildAmSidebandFreqList(double fcHz, double fmHz, int maxOrder, double nyq)
        {
            var freqs = new List<double>();
            freqs.Add(fcHz);
            if (fmHz <= 0.0) return freqs;
            for (int h = 1; h <= maxOrder; h++)
            {
                double fL = fcHz - h * fmHz;
                double fU = fcHz + h * fmHz;
                if (fL > 1.0 && Math.Abs(fL - fcHz) > 0.25) freqs.Add(fL);
                if (fU < nyq && Math.Abs(fU - fcHz) > 0.25) freqs.Add(fU);
            }
            return freqs;
        }

        private static double EvalAmSidebandEnergy(
            double[] xAc, double fs, double fcHz, double fmHz, int maxOrder, double nyq, List<double[]> intCols)
        {
            List<double> freqs = BuildAmSidebandFreqList(fcHz, fmHz, maxOrder, nyq);
            int kCount = freqs.Count;
            int amDim = 2 * kCount;
            int extra = intCols != null ? intCols.Count : 0;
            int dim = amDim + extra;
            int n = xAc.Length;
            var cosStep = new double[kCount];
            var sinStep = new double[kCount];
            var cCur = new double[kCount];
            var sCur = new double[kCount];
            var wArr = new double[kCount];
            for (int k = 0; k < kCount; k++)
            {
                double w = 2.0 * Math.PI * freqs[k] / fs;
                wArr[k] = w;
                cosStep[k] = Math.Cos(w);
                sinStep[k] = Math.Sin(w);
                cCur[k] = 1.0;
                sCur[k] = 0.0;
            }

            var ata = new double[dim, dim];
            var atx = new double[dim];
            var row = new double[dim];
            for (int i = 0; i < n; i++)
            {
                for (int k = 0; k < kCount; k++)
                {
                    row[2 * k] = cCur[k];
                    row[2 * k + 1] = sCur[k];
                }
                for (int e = 0; e < extra; e++)
                {
                    row[amDim + e] = intCols[e][i];
                }
                double xi = xAc[i];
                for (int r = 0; r < dim; r++)
                {
                    double vr = row[r];
                    atx[r] += vr * xi;
                    for (int c = r; c < dim; c++) ata[r, c] += vr * row[c];
                }
                for (int k = 0; k < kCount; k++)
                {
                    double nc = cCur[k] * cosStep[k] - sCur[k] * sinStep[k];
                    sCur[k] = sCur[k] * cosStep[k] + cCur[k] * sinStep[k];
                    cCur[k] = nc;
                }
                if ((i & 511) == 511)
                {
                    int ip1 = i + 1;
                    for (int k = 0; k < kCount; k++)
                    {
                        double ang = wArr[k] * ip1;
                        cCur[k] = Math.Cos(ang);
                        sCur[k] = Math.Sin(ang);
                    }
                }
            }
            double ridge = 1e-12 * Math.Max(1.0, n);
            for (int r = 0; r < dim; r++)
            {
                ata[r, r] += ridge;
                for (int c = 0; c < r; c++) ata[r, c] = ata[c, r];
            }
            double[] sol;
            try { sol = SolveLinearSystem(ata, atx, dim); }
            catch (InvalidOperationException) { return 0.0; } // reject this trial, not the entire frequency search
            double energy = 0.0;
            for (int r = 0; r < dim; r++) energy += sol[r] * atx[r];
            return energy;
        }

        private static void SolveAmSidebandProjection(
            double[] xAc,
            double fs,
            double fcHz,
            double fmHz,
            int maxOrder,
            double nyq,
            List<double[]> intCols,
            out double[] extracted,
            out double carrierAmp,
            out double carrierPhaseDeg)
        {
            List<double> freqs = BuildAmSidebandFreqList(fcHz, fmHz, maxOrder, nyq);
            int kCount = freqs.Count;
            int amDim = 2 * kCount;
            int extra = intCols != null ? intCols.Count : 0;
            int dim = amDim + extra;
            int n = xAc.Length;
            var cosStep = new double[kCount];
            var sinStep = new double[kCount];
            var cCur = new double[kCount];
            var sCur = new double[kCount];
            var wArr = new double[kCount];
            for (int k = 0; k < kCount; k++)
            {
                double w = 2.0 * Math.PI * freqs[k] / fs;
                wArr[k] = w;
                cosStep[k] = Math.Cos(w);
                sinStep[k] = Math.Sin(w);
                cCur[k] = 1.0;
                sCur[k] = 0.0;
            }

            var ata = new double[dim, dim];
            var atx = new double[dim];
            var row = new double[dim];
            for (int i = 0; i < n; i++)
            {
                for (int k = 0; k < kCount; k++)
                {
                    row[2 * k] = cCur[k];
                    row[2 * k + 1] = sCur[k];
                }
                for (int e = 0; e < extra; e++)
                {
                    row[amDim + e] = intCols[e][i];
                }
                double xi = xAc[i];
                for (int r = 0; r < dim; r++)
                {
                    double vr = row[r];
                    atx[r] += vr * xi;
                    for (int c = r; c < dim; c++) ata[r, c] += vr * row[c];
                }
                for (int k = 0; k < kCount; k++)
                {
                    double nc = cCur[k] * cosStep[k] - sCur[k] * sinStep[k];
                    sCur[k] = sCur[k] * cosStep[k] + cCur[k] * sinStep[k];
                    cCur[k] = nc;
                }
                if ((i & 511) == 511)
                {
                    int ip1 = i + 1;
                    for (int k = 0; k < kCount; k++)
                    {
                        double ang = wArr[k] * ip1;
                        cCur[k] = Math.Cos(ang);
                        sCur[k] = Math.Sin(ang);
                    }
                }
            }
            double ridge = 1e-12 * Math.Max(1.0, n);
            for (int r = 0; r < dim; r++)
            {
                ata[r, r] += ridge;
                for (int c = 0; c < r; c++) ata[r, c] = ata[c, r];
            }
            double[] sol = SolveLinearSystem(ata, atx, dim);
            carrierAmp = Math.Sqrt(sol[0] * sol[0] + sol[1] * sol[1]);
            carrierPhaseDeg = Math.Atan2(-sol[1], sol[0]) * (180.0 / Math.PI);

            extracted = new double[n];
            for (int k = 0; k < kCount; k++) { cCur[k] = 1.0; sCur[k] = 0.0; }
            for (int i = 0; i < n; i++)
            {
                double sum = 0.0;
                for (int k = 0; k < kCount; k++)
                {
                    sum += sol[2 * k] * cCur[k] + sol[2 * k + 1] * sCur[k];
                    double nc = cCur[k] * cosStep[k] - sCur[k] * sinStep[k];
                    sCur[k] = sCur[k] * cosStep[k] + cCur[k] * sinStep[k];
                    cCur[k] = nc;
                }
                extracted[i] = sum;
                if ((i & 511) == 511)
                {
                    int ip1 = i + 1;
                    for (int k = 0; k < kCount; k++)
                    {
                        double ang = wArr[k] * ip1;
                        cCur[k] = Math.Cos(ang);
                        sCur[k] = Math.Sin(ang);
                    }
                }
            }
        }

        private static double NarrowbandEnvelopeAcEnergy(double[] sig, double fs, double fcHz, double bwHz)
        {
            int n = sig.Length;
            double w = 2.0 * Math.PI * fcHz / fs;
            var iRaw = new double[n];
            var qRaw = new double[n];
            for (int i = 0; i < n; i++)
            {
                double ang = w * i;
                iRaw[i] = 2.0 * sig[i] * Math.Cos(ang);
                qRaw[i] = -2.0 * sig[i] * Math.Sin(ang);
            }
            double[] iLp = FiltFiltButterworth4(iRaw, fs, bwHz, false);
            double[] qLp = FiltFiltButterworth4(qRaw, fs, bwHz, false);
            double mI = ComputeMean(iLp);
            double mQ = ComputeMean(qLp);
            double e = 0.0;
            for (int i = 0; i < n; i++)
            {
                double di = iLp[i] - mI;
                double dq = qLp[i] - mQ;
                e += di * di + dq * dq;
            }
            return e;
        }

        private static double PercentileCopy(double[] arr, double q)
        {
            if (arr == null || arr.Length == 0) return 0.0;
            var copy = (double[])arr.Clone();
            Array.Sort(copy);
            double pos = Clamp(q, 0.0, 1.0) * (copy.Length - 1);
            int lo = (int)Math.Floor(pos);
            int hi = Math.Min(copy.Length - 1, lo + 1);
            double frac = pos - lo;
            return copy[lo] * (1.0 - frac) + copy[hi] * frac;
        }

        private static double[] SolveAskFourBasis(double[] xAc, double fs, double fcHz, double[] gate)
        {
            var empty = new List<double[]>();
            return SolveJointAskOblique(xAc, fs, fcHz, gate, empty);
        }

        private static List<double[]> ExtractMaskedOutOfBandInterferers(
            double[] r0, bool[] mask, double fs, double fcProtectedHz, double minGuardHz, int maxTones)
        {
            var cols = new List<double[]>();
            int n = r0.Length;
            if (n < 64) return cols;

            var maskedWork = new double[n];
            double initEnergy = 0.0;
            for (int i = 0; i < n; i++)
            {
                if (mask[i])
                {
                    maskedWork[i] = r0[i];
                    initEnergy += r0[i] * r0[i];
                }
            }
            if (initEnergy <= 1e-18) return cols;

            double fMin = Math.Max(5.0, 1.5 * fs / n);
            double fMax = Math.Min(0.47 * fs, Math.Max(fcProtectedHz * 2.5, 25000.0));
            if (fMax <= fMin + 10.0) fMax = 0.47 * fs;

            for (int t = 0; t < maxTones; t++)
            {
                int fftLen;
                int segLen;
                double[] specP = ComputeHannWelchSpectrum(maskedWork, false, out fftLen, out segLen);
                double df = fs / fftLen;
                int bMin = Math.Max(1, (int)Math.Ceiling(fMin / df));
                int bMax = Math.Min(specP.Length - 2, (int)Math.Floor(fMax / df));
                if (bMax <= bMin) break;

                int bestB = -1;
                double bestP = 0.0;
                for (int b = bMin; b <= bMax; b++)
                {
                    double f = b * df;
                    if (Math.Abs(f - fcProtectedHz) < minGuardHz) continue;
                    double p = specP[b];
                    if (p > bestP)
                    {
                        bestP = p;
                        bestB = b;
                    }
                }
                if (bestB < 0 || bestP <= 1e-18) break;

                double bestF = bestB * df;
                double fRef = GoldenSectionMax(
                    delegate(double f) { return WindowedPowerAt(maskedWork, fs, f); },
                    Math.Max(fMin, bestF - 2.0 * df),
                    Math.Min(fMax, bestF + 2.0 * df),
                    24);
                if (Math.Abs(fRef - fcProtectedHz) < minGuardHz) break;

                var cVec = new double[n];
                var sVec = new double[n];
                double w = 2.0 * Math.PI * fRef / fs;
                for (int i = 0; i < n; i++)
                {
                    double ang = w * i;
                    cVec[i] = Math.Cos(ang);
                    sVec[i] = Math.Sin(ang);
                }
                cols.Add(cVec);
                cols.Add(sVec);

                double[] coeff = SolveMaskedColumns(r0, mask, cols);
                double remEnergy = 0.0;
                for (int i = 0; i < n; i++)
                {
                    if (!mask[i]) { maskedWork[i] = 0.0; continue; }
                    double fit = 0.0;
                    for (int c = 0; c < cols.Count; c++) fit += coeff[c] * cols[c][i];
                    double rem = r0[i] - fit;
                    maskedWork[i] = rem;
                    remEnergy += rem * rem;
                }
                if (remEnergy < 0.01 * initEnergy) break;
            }
            return cols;
        }

        private static double[] SolveMaskedColumns(double[] y, bool[] mask, List<double[]> cols)
        {
            int dim = cols.Count;
            if (dim == 0) return new double[0];
            int n = y.Length;
            var ata = new double[dim, dim];
            var aty = new double[dim];
            for (int i = 0; i < n; i++)
            {
                if (!mask[i]) continue;
                double yi = y[i];
                for (int r = 0; r < dim; r++)
                {
                    double vr = cols[r][i];
                    aty[r] += vr * yi;
                    for (int c = r; c < dim; c++) ata[r, c] += vr * cols[c][i];
                }
            }
            double ridge = 1e-12 * Math.Max(1.0, n);
            for (int r = 0; r < dim; r++)
            {
                ata[r, r] += ridge;
                for (int c = 0; c < r; c++) ata[r, c] = ata[c, r];
            }
            return SolveLinearSystem(ata, aty, dim);
        }

        private static double[] SubtractMaskedBasis(double[] xAc, double[] r0, bool[] mask, List<double[]> cols)
        {
            int n = xAc.Length;
            var res = (double[])xAc.Clone();
            if (cols == null || cols.Count == 0) return res;
            double[] coeff = SolveMaskedColumns(r0, mask, cols);
            for (int i = 0; i < n; i++)
            {
                double sum = 0.0;
                for (int c = 0; c < cols.Count; c++) sum += coeff[c] * cols[c][i];
                res[i] -= sum;
            }
            return res;
        }

        private static double EvalJointAskObliqueEnergy(
            double[] xAc, double fs, double fcHz, double[] gate, List<double[]> intCols)
        {
            int extra = intCols != null ? intCols.Count : 0;
            int dim = 4 + extra;
            int n = xAc.Length;
            var ata = new double[dim, dim];
            var atx = new double[dim];
            var row = new double[dim];
            double w = 2.0 * Math.PI * fcHz / fs;
            double cosW = Math.Cos(w), sinW = Math.Sin(w);
            double cCur = 1.0, sCur = 0.0;

            for (int i = 0; i < n; i++)
            {
                double g = gate[i];
                double om = 1.0 - g;
                row[0] = g * cCur;
                row[1] = g * sCur;
                row[2] = om * cCur;
                row[3] = om * sCur;
                for (int e = 0; e < extra; e++) row[4 + e] = intCols[e][i];

                double xi = xAc[i];
                for (int r = 0; r < dim; r++)
                {
                    double vr = row[r];
                    atx[r] += vr * xi;
                    for (int c = r; c < dim; c++) ata[r, c] += vr * row[c];
                }
                double nc = cCur * cosW - sCur * sinW;
                sCur = sCur * cosW + cCur * sinW;
                cCur = nc;
                if ((i & 511) == 511)
                {
                    double ang = w * (i + 1);
                    cCur = Math.Cos(ang);
                    sCur = Math.Sin(ang);
                }
            }
            double ridge = 1e-12 * Math.Max(1.0, n);
            for (int r = 0; r < dim; r++)
            {
                ata[r, r] += ridge;
                for (int c = 0; c < r; c++) ata[r, c] = ata[c, r];
            }
            double[] sol;
            try { sol = SolveLinearSystem(ata, atx, dim); }
            catch (InvalidOperationException) { return 0.0; } // reject this trial, not the entire frequency search
            double energy = 0.0;
            for (int r = 0; r < dim; r++) energy += sol[r] * atx[r];
            return energy;
        }

        private static double[] SolveJointAskOblique(
            double[] xAc, double fs, double fcHz, double[] gate, List<double[]> intCols)
        {
            int extra = intCols != null ? intCols.Count : 0;
            int dim = 4 + extra;
            int n = xAc.Length;
            var ata = new double[dim, dim];
            var atx = new double[dim];
            var row = new double[dim];
            double w = 2.0 * Math.PI * fcHz / fs;
            double cosW = Math.Cos(w), sinW = Math.Sin(w);
            double cCur = 1.0, sCur = 0.0;

            for (int i = 0; i < n; i++)
            {
                double g = gate[i];
                double om = 1.0 - g;
                row[0] = g * cCur;
                row[1] = g * sCur;
                row[2] = om * cCur;
                row[3] = om * sCur;
                for (int e = 0; e < extra; e++) row[4 + e] = intCols[e][i];

                double xi = xAc[i];
                for (int r = 0; r < dim; r++)
                {
                    double vr = row[r];
                    atx[r] += vr * xi;
                    for (int c = r; c < dim; c++) ata[r, c] += vr * row[c];
                }
                double nc = cCur * cosW - sCur * sinW;
                sCur = sCur * cosW + cCur * sinW;
                cCur = nc;
                if ((i & 511) == 511)
                {
                    double ang = w * (i + 1);
                    cCur = Math.Cos(ang);
                    sCur = Math.Sin(ang);
                }
            }
            double ridge = 1e-12 * Math.Max(1.0, n);
            for (int r = 0; r < dim; r++)
            {
                ata[r, r] += ridge;
                for (int c = 0; c < r; c++) ata[r, c] = ata[c, r];
            }
            return SolveLinearSystem(ata, atx, dim);
        }

        private static double[] SolveAskFourBasisMasked(
            double[] x, bool[] mask, double fs, double fcHz, double[] gate, double[] fallback)
        {
            int n = x.Length;
            int valid = 0;
            for (int i = 0; i < n; i++) if (mask[i]) valid++;
            if (valid < 16) return fallback;

            var ata = new double[4, 4];
            var atx = new double[4];
            var row = new double[4];
            double w = 2.0 * Math.PI * fcHz / fs;
            double cosS = Math.Cos(w), sinS = Math.Sin(w);
            double cCur = 1.0, sCur = 0.0;
            for (int i = 0; i < n; i++)
            {
                if (mask[i])
                {
                    double g = gate[i];
                    double om = 1.0 - g;
                    row[0] = g * cCur;
                    row[1] = g * sCur;
                    row[2] = om * cCur;
                    row[3] = om * sCur;
                    double xi = x[i];
                    for (int r = 0; r < 4; r++)
                    {
                        double rr = row[r];
                        atx[r] += rr * xi;
                        for (int c = r; c < 4; c++) ata[r, c] += rr * row[c];
                    }
                }
                double nc = cCur * cosS - sCur * sinS;
                sCur = sCur * cosS + cCur * sinS;
                cCur = nc;
            }
            double ridge = 1e-12 * Math.Max(1.0, valid);
            for (int r = 0; r < 4; r++)
            {
                ata[r, r] += ridge;
                for (int c = 0; c < r; c++) ata[r, c] = ata[c, r];
            }
            return SolveLinearSystem(ata, atx, 4);
        }

        private static double[] RefineClockedGateSlots(double[] rawGate, double[] c0Arr, double[] c1Arr)
        {
            int n = rawGate.Length;
            var edges = new List<int>();
            for (int i = 1; i < n; i++)
            {
                if (rawGate[i] != rawGate[i - 1]) edges.Add(i);
            }
            if (edges.Count < 4) return rawGate;

            int dCount = edges.Count - 1;
            var diffs = new double[dCount];
            for (int k = 0; k < dCount; k++) diffs[k] = edges[k + 1] - edges[k];
            double q20 = PercentileCopy(diffs, 0.20);
            if (q20 < 6.0) return rawGate;

            var unitList = new List<double>();
            for (int k = 0; k < dCount; k++)
            {
                if (diffs[k] <= 1.45 * q20) unitList.Add(diffs[k]);
            }
            if (unitList.Count == 0) return rawGate;
            double tBit = PercentileCopy(unitList.ToArray(), 0.50);
            if (tBit < 6.0) return rawGate;

            int eCount = edges.Count;
            var ks = new double[eCount];
            double e0Hat = edges[0];
            for (int iter = 0; iter < 3; iter++)
            {
                ks[0] = 0.0;
                for (int k = 0; k < dCount; k++)
                {
                    double step = Math.Max(1.0, Math.Round(diffs[k] / tBit));
                    ks[k + 1] = ks[k] + step;
                }
                double s1 = eCount, sK = 0.0, sKK = 0.0, sE = 0.0, sKE = 0.0;
                for (int k = 0; k < eCount; k++)
                {
                    double kv = ks[k];
                    double ev = edges[k];
                    sK += kv;
                    sKK += kv * kv;
                    sE += ev;
                    sKE += kv * ev;
                }
                double det = s1 * sKK - sK * sK;
                if (Math.Abs(det) <= 1e-12) return rawGate;
                e0Hat = (sKK * sE - sK * sKE) / det;
                tBit = (s1 * sKE - sK * sE) / det;
                if (tBit < 6.0) return rawGate;
            }

            var absErrs = new double[eCount];
            for (int k = 0; k < eCount; k++)
            {
                absErrs[k] = Math.Abs(edges[k] - (e0Hat + ks[k] * tBit));
            }
            if (PercentileCopy(absErrs, 0.50) >= 0.08 * tBit) return rawGate;

            // Prefix sums evaluate exact per-symbol-slot ML decisions across [0, n) including truncated boundary slots!
            var ps0 = new double[n + 1];
            var ps1 = new double[n + 1];
            double bestCost = 0.0;
            for (int i = 0; i < n; i++)
            {
                ps0[i + 1] = ps0[i] + c0Arr[i];
                ps1[i + 1] = ps1[i] + c1Arr[i];
                bestCost += rawGate[i] >= 0.5 ? c1Arr[i] : c0Arr[i];
            }

            double maxK = Math.Max(1.0, ks[eCount - 1]);
            int mMin = (int)Math.Floor(-e0Hat / tBit) - 1;
            int mMax = (int)Math.Ceiling((n - e0Hat) / tBit) + 1;
            double bestDe0 = 0.0;
            double bestTb = tBit;
            bool improved = false;

            var cuts = new List<int>(mMax - mMin + 4);
            for (int si = -10; si <= 10; si++)
            {
                double tb = tBit + (si * 0.10) / maxK;
                if (tb < 6.0) continue;
                for (int di = -15; di <= 15; di++)
                {
                    double de0 = di * 0.10;
                    cuts.Clear();
                    cuts.Add(0);
                    int prevCut = 0;
                    for (int m = mMin; m <= mMax; m++)
                    {
                        int idx = (int)Math.Ceiling((e0Hat + de0 + m * tb) - 0.5);
                        if (idx > prevCut && idx < n)
                        {
                            cuts.Add(idx);
                            prevCut = idx;
                        }
                    }
                    cuts.Add(n);
                    double cost = 0.0;
                    for (int s = 0; s < cuts.Count - 1; s++)
                    {
                        int a = cuts[s];
                        int b = cuts[s + 1];
                        double eOff = ps0[b] - ps0[a];
                        double eOn = ps1[b] - ps1[a];
                        cost += eOn < eOff ? eOn : eOff;
                    }
                    if (cost < bestCost - 1e-12)
                    {
                        bestCost = cost;
                        bestDe0 = de0;
                        bestTb = tb;
                        improved = true;
                    }
                }
            }
            if (!improved) return rawGate;

            cuts.Clear();
            cuts.Add(0);
            int lastCut = 0;
            for (int m = mMin; m <= mMax; m++)
            {
                int idx = (int)Math.Ceiling((e0Hat + bestDe0 + m * bestTb) - 0.5);
                if (idx > lastCut && idx < n)
                {
                    cuts.Add(idx);
                    lastCut = idx;
                }
            }
            cuts.Add(n);
            var refined = new double[n];
            for (int s = 0; s < cuts.Count - 1; s++)
            {
                int a = cuts[s];
                int b = cuts[s + 1];
                double val = (ps1[b] - ps1[a]) < (ps0[b] - ps0[a]) ? 1.0 : 0.0;
                for (int i = a; i < b; i++) refined[i] = val;
            }
            return refined;
        }

        private static double[] ComputeHannWelchSpectrum(
            double[] xAc, bool applyHann, out int fftLen, out int segLen)
        {
            int n = xAc.Length;
            fftLen = 4096;
            // Avoid integer overflow for exceptionally large arrays.
            int target = n >= 32768 ? 65536 : Math.Max(4096, n * 2);
            while (fftLen < target) fftLen <<= 1;

            int half = fftLen >> 1;
            var acc = new double[half + 1];
            segLen = Math.Min(n, n <= 32768 ? (fftLen >> 1) : fftLen);
            int hop = Math.Max(1, segLen >> 1);

            var win = new double[segLen];
            if (applyHann)
            {
                int denom = Math.Max(1, segLen - 1);
                for (int i = 0; i < segLen; i++)
                {
                    win[i] = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / denom));
                }
            }
            else
            {
                for (int i = 0; i < segLen; i++) win[i] = 1.0;
            }

            var re = new double[fftLen];
            var im = new double[fftLen];
            int segCount = 0;
            int maxStart = Math.Max(0, n - segLen);
            int st = 0;
            while (true)
            {
                Array.Clear(re, 0, fftLen);
                Array.Clear(im, 0, fftLen);
                int take = Math.Min(segLen, n - st);
                for (int i = 0; i < take; i++) re[i] = xAc[st + i] * win[i];
                Radix2FftInPlace(re, im);
                for (int b = 0; b <= half; b++)
                {
                    acc[b] += re[b] * re[b] + im[b] * im[b];
                }
                segCount++;
                if (st >= maxStart) break;
                // Include a final tail-aligned window even when the remaining
                // tail is shorter than hop; no array element is silently
                // excluded from all segments (Hann endpoints have zero weight).
                st = hop < maxStart - st ? st + hop : maxStart;
            }
            if (segCount > 1)
            {
                double inv = 1.0 / segCount;
                for (int b = 0; b <= half; b++) acc[b] *= inv;
            }
            return acc;
        }

        private static void Radix2FftInPlace(double[] re, double[] im)
        {
            int n = re.Length;
            int j = 0;
            for (int i = 1; i < n; i++)
            {
                int bit = n >> 1;
                while ((j & bit) != 0)
                {
                    j ^= bit;
                    bit >>= 1;
                }
                j ^= bit;
                if (i < j)
                {
                    double tr = re[i]; re[i] = re[j]; re[j] = tr;
                    double ti = im[i]; im[i] = im[j]; im[j] = ti;
                }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                int half = len >> 1;
                double ang = -2.0 * Math.PI / len;
                double wLenRe = Math.Cos(ang);
                double wLenIm = Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double wRe = 1.0, wIm = 0.0;
                    for (int k = 0; k < half; k++)
                    {
                        int u = i + k;
                        int v = u + half;
                        double vr = re[v] * wRe - im[v] * wIm;
                        double vi = re[v] * wIm + im[v] * wRe;
                        re[v] = re[u] - vr;
                        im[v] = im[u] - vi;
                        re[u] += vr;
                        im[u] += vi;
                        double nwRe = wRe * wLenRe - wIm * wLenIm;
                        wIm = wRe * wLenIm + wIm * wLenRe;
                        wRe = nwRe;
                    }
                }
            }
        }

        private static double ComputeMean(double[] x)
        {
            if (x == null || x.Length == 0) return 0.0;
            double s = 0.0;
            for (int i = 0; i < x.Length; i++) s += x[i];
            return s / x.Length;
        }

        private static double ComputeRmsAc(double[] x)
        {
            if (x == null || x.Length == 0) return 0.0;
            double m = ComputeMean(x);
            double s = 0.0;
            for (int i = 0; i < x.Length; i++)
            {
                double d = x[i] - m;
                s += d * d;
            }
            return Math.Sqrt(s / x.Length);
        }

        private static double Clamp(double v, double lo, double hi)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return lo;
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }

        private static string FormatHz(double hz)
        {
            double a = Math.Abs(hz);
            if (a >= 1e6) return (hz / 1e6).ToString("0.000", CultureInfo.InvariantCulture) + " MHz";
            if (a >= 1e3) return (hz / 1e3).ToString("0.000", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("0.00", CultureInfo.InvariantCulture) + " Hz";
        }
    }
}
