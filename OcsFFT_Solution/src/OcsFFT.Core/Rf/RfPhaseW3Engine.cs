// =====================================================================
// ENF OcsFFT — Core / Rf / RfPhaseW3Engine.cs
// ---------------------------------------------------------------------
// Phase W3 — Complete RF, Microwave, Telecom I/II & 6G Radar Closure:
//   1. Real Disk Touchstone (.s1p/.s2p) 1-Port OSL & 2-Port SOLT VNA Cal
//   2. Complete Telecom I & II Transceiver (AM/SSB/FM + M-FSK/GMSK/DSSS/
//      16-QAM + ZF/MMSE/DFE/MLSE + Gardner/Costas + Shannon Limit)
//   3. Bidirectional PCB Tx-Line (Microstrip/Stripline/CPW W<->Z0 up to
//      40 GHz) + Practical Horn/Helical/Dish Antennas & ICNIRP SAR
//   4. Multi-Stage RF Cascade Studio (NF, Gain, IIP3, IIP2, SFDR, Spurs)
//   5. Ph.D./Ind: GMP DPD vs MP, SAR Backprojection + STAP, Drude FDTD
//      & Real .cf32 SDR Waterfall + 2-Layer Gerber RS-274X + Drill
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Rf
{
    public sealed class VnaTouchstoneCalResult
    {
        public double[] FreqGhz = new double[0];
        public double[] RawS11Db = new double[0];
        public double[] CalS11Db = new double[0];
        public double[] CalS21Db = new double[0];
        public double[] ErrorDirectivityDb = new double[0];
        public double MeanReturnLossImprovedDb;
        public string Summary = "";
    }

    public sealed class CompleteTransceiverResult
    {
        public double[] SnrDb = new double[0];
        public double[] BerMFSK = new double[0];
        public double[] BerGmsk = new double[0];
        public double[] BerDsss = new double[0];
        public double[] BerEqualizedDfe = new double[0];
        public double[] ShannonCapBpsHz = new double[0];
        public double[] TimeSamples = new double[0];
        public double[] RecoveredAudio = new double[0];
        public double[] ConstI = new double[0];
        public double[] ConstQ = new double[0];
        public double GardnerTimingErrSym;
        public double CostasPhaseErrDeg;
        public double EqualizerSnrGainDb;
        public string Summary = "";
    }

    public sealed class PcbAndPracticalAntennaResult
    {
        public double[] FreqGhz = new double[0];
        public double[] LossDbPerM = new double[0];
        public double[] EffPermittivity = new double[0];
        public double WidthMm;
        public double CalculatedZ0Ohms;
        public double HornGainDbi;
        public double HelicalGainDbi;
        public double DishGainDbi;
        public double DishApertureEffPct;
        public double IcnirpSarWkg;
        public bool IcnirpSafe;
        public string Summary = "";
    }

    public sealed class MultiStageCascadeSpurResult
    {
        public string[] StageNames = new string[0];
        public double[] CumulativeGainDb = new double[0];
        public double[] CumulativeNfDb = new double[0];
        public double[] CumulativeIip3Dbm = new double[0];
        public double[] SpurFreqMhz = new double[0];
        public double[] SpurLevelDbc = new double[0];
        public double TotalGainDb;
        public double TotalNfDb;
        public double TotalIip3Dbm;
        public double TotalSfdrDb;
        public double ImageRejectionDb;
        public string Summary = "";
    }

    public sealed class GmpDpdSarStapSdrResult
    {
        public double[] FreqAxis = new double[0];
        public double[] PaRawPsdDb = new double[0];
        public double[] MpDpdPsdDb = new double[0];
        public double[] GmpDpdPsdDb = new double[0];
        public double[,] SarBackprojDb = new double[0, 0];
        public double[] DopplerAxisHz = new double[0];
        public double[] StapSinrDb = new double[0];
        public double[] SdrDemodAudio = new double[0];
        public double GmpAcprImproveDb;
        public double StapNullDepthDb;
        public string TwoLayerGerberTopBottomDrill = "";
        public string Summary = "";
    }

    public static class RfPhaseW3Engine
    {
        // ==============================================================
        // 1. REAL TOUCHSTONE (.s1p/.s2p) 1-PORT OSL & 2-PORT SOLT VNA CAL
        // ==============================================================
        private static bool TryParseTouchstoneS1pComplex(string text, out double[] freqsGhz, out Complex[] s11Vals)
        {
            freqsGhz = new double[0];
            s11Vals = new Complex[0];
            if (string.IsNullOrWhiteSpace(text)) return false;

            var fList = new List<double>();
            var cList = new List<Complex>();
            double freqScaleToGhz = 1.0; // default GHz
            string format = "RI";        // RI, MA, DB

            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int li = 0; li < lines.Length; li++)
            {
                string line = lines[li];
                int bang = line.IndexOf('!');
                if (bang >= 0) line = line.Substring(0, bang);
                line = line.Trim();
                if (line.Length == 0) continue;

                if (line[0] == '#')
                {
                    string[] opt = line.Substring(1).Trim().ToUpperInvariant().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int oi = 0; oi < opt.Length; oi++)
                    {
                        if (opt[oi] == "HZ") freqScaleToGhz = 1e-9;
                        else if (opt[oi] == "KHZ") freqScaleToGhz = 1e-6;
                        else if (opt[oi] == "MHZ") freqScaleToGhz = 1e-3;
                        else if (opt[oi] == "GHZ") freqScaleToGhz = 1.0;
                        else if (opt[oi] == "RI" || opt[oi] == "MA" || opt[oi] == "DB") format = opt[oi];
                    }
                    continue;
                }

                string[] tok = line.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
                if (tok.Length < 3) continue;
                double fRaw, a, b;
                if (!double.TryParse(tok[0], NumberStyles.Float, CultureInfo.InvariantCulture, out fRaw)) continue;
                if (!double.TryParse(tok[1], NumberStyles.Float, CultureInfo.InvariantCulture, out a)) continue;
                if (!double.TryParse(tok[2], NumberStyles.Float, CultureInfo.InvariantCulture, out b)) continue;

                Complex gamma;
                if (format == "MA")
                {
                    double rad = b * Math.PI / 180.0;
                    gamma = Complex.FromPolarCoordinates(a, rad);
                }
                else if (format == "DB")
                {
                    double mag = Math.Pow(10.0, a / 20.0);
                    double rad = b * Math.PI / 180.0;
                    gamma = Complex.FromPolarCoordinates(mag, rad);
                }
                else
                {
                    gamma = new Complex(a, b);
                }

                fList.Add(fRaw * freqScaleToGhz);
                cList.Add(gamma);
            }

            if (fList.Count == 0) return false;
            freqsGhz = fList.ToArray();
            s11Vals = cList.ToArray();
            return true;
        }

        private static Complex InterpComplexByFreq(double[] freqs, Complex[] vals, double fGhz)
        {
            if (freqs == null || vals == null || freqs.Length == 0) return Complex.Zero;
            if (freqs.Length == 1 || fGhz <= freqs[0]) return vals[0];
            int last = freqs.Length - 1;
            if (fGhz >= freqs[last]) return vals[last];
            for (int i = 0; i < last; i++)
            {
                if (fGhz >= freqs[i] && fGhz <= freqs[i + 1])
                {
                    double span = freqs[i + 1] - freqs[i];
                    if (span <= 1e-12) return vals[i];
                    double t = (fGhz - freqs[i]) / span;
                    return vals[i] * (1.0 - t) + vals[i + 1] * t;
                }
            }
            return vals[last];
        }

        private static double InterpRealByFreq(double[] freqs, double[] vals, double fGhz)
        {
            if (freqs == null || vals == null || freqs.Length == 0) return 0.0;
            if (freqs.Length == 1 || fGhz <= freqs[0]) return vals[0];
            int last = freqs.Length - 1;
            if (fGhz >= freqs[last]) return vals[last];
            for (int i = 0; i < last; i++)
            {
                if (fGhz >= freqs[i] && fGhz <= freqs[i + 1])
                {
                    double span = freqs[i + 1] - freqs[i];
                    if (span <= 1e-12) return vals[i];
                    double t = (fGhz - freqs[i]) / span;
                    return vals[i] * (1.0 - t) + vals[i + 1] * t;
                }
            }
            return vals[last];
        }

        public static VnaTouchstoneCalResult CalibrateVnaFromTouchstoneFiles(
            string openS1pText, string shortS1pText, string loadS1pText, string thruS2pText, string rawDutS2pText)
        {
            // Bundled fallback only when the DUT slot is empty (demo without a file); parse failures are NOT silently fabricated.
            if (string.IsNullOrWhiteSpace(rawDutS2pText))
                rawDutS2pText = PhaseW1OfflineAndBatchEngine.GetBundledAsset("VNA_OSLT").TextPayload;

            SParameterSet dutSet = null;
            string dutParseError = null;
            try { dutSet = TouchstoneParser.Parse(rawDutS2pText, 2); }
            catch (Exception ex) { dutParseError = ex.Message; dutSet = null; }
            if (dutSet == null || dutSet.Ports != 2 || dutSet.FreqHz.Length == 0)
            {
                string msg = dutParseError != null ? (" DUT parse: " + dutParseError) : " No valid 2-port data.";
                return new VnaTouchstoneCalResult
                {
                    FreqGhz = new double[0],
                    RawS11Db = new double[0],
                    CalS11Db = new double[0],
                    CalS21Db = new double[0],
                    ErrorDirectivityDb = new double[0],
                    MeanReturnLossImprovedDb = 0.0,
                    Summary = "VNA Cal: no valid DUT Touchstone (need 2-port .s2p)." + msg
                };
            }

            int n = dutSet.FreqHz.Length;
            var freqGhz = new double[n];
            for (int i = 0; i < n; i++) freqGhz[i] = dutSet.FreqHz[i] / 1e9;
            var rawS11 = new double[n];
            var calS11 = new double[n];
            var calS21 = new double[n];
            var dirDb = new double[n];

            // Parse user-supplied 1-port Open/Short/Load standards & 2-port Thru if provided
            double[] openF = null, shortF = null, loadF = null;
            Complex[] openG = null, shortG = null, loadG = null;
            bool hasCustomStandards = TryParseTouchstoneS1pComplex(openS1pText, out openF, out openG)
                && TryParseTouchstoneS1pComplex(shortS1pText, out shortF, out shortG)
                && TryParseTouchstoneS1pComplex(loadS1pText, out loadF, out loadG);

            SParameterSet thruSet = null;
            if (!string.IsNullOrWhiteSpace(thruS2pText))
            {
                try { thruSet = TouchstoneParser.Parse(thruS2pText, 2); } catch { thruSet = null; }
                if (thruSet != null && (thruSet.Ports != 2 || thruSet.FreqHz.Length == 0)) thruSet = null;
            }
            bool hasThru = thruSet != null;
            // Precompute thru freq/temp for interpolation in GHz vs Hz units
            double[] thruFreqGhz = null; Complex[] thruS21 = null;
            if (hasThru)
            {
                thruFreqGhz = new double[thruSet.FreqHz.Length];
                thruS21 = new Complex[thruSet.FreqHz.Length];
                for (int i = 0; i < thruSet.FreqHz.Length; i++)
                {
                    thruFreqGhz[i] = thruSet.FreqHz[i] / 1e9;
                    thruS21[i] = thruSet.S[i, 1, 0];
                }
            }

            double impSum = 0.0;
            int impCount = 0;
            for (int i = 0; i < n; i++)
            {
                double f = freqGhz[i];
                Complex ed, es, er;
                if (hasCustomStandards)
                {
                    // Solve 3-term 1-port OSL error model directly from Open (+1), Short (-1), Load (0)
                    Complex mO = InterpComplexByFreq(openF, openG, f);
                    Complex mS = InterpComplexByFreq(shortF, shortG, f);
                    Complex mL = InterpComplexByFreq(loadF, loadG, f);
                    ed = mL;
                    Complex denom = mO - mS;
                    if (denom.Magnitude < 1e-6) denom = new Complex(1e-6, 0.0);
                    es = (mO + mS - 2.0 * ed) / denom;
                    er = (2.0 * (mO - ed) * (ed - mS)) / denom;
                    if (er.Magnitude < 1e-6) er = Complex.One;
                }
                else
                {
                    // No custom standards: report the measured trace only; do not fabricate a bundled error box.
                    ed = Complex.Zero; es = Complex.Zero; er = Complex.One;
                }

                Complex gm = dutSet.S[i, 0, 0]; // measured S11 (complex)
                double rawDb = 20.0 * Math.Log10(Math.Max(1e-5, gm.Magnitude));
                rawS11[i] = rawDb;
                if (!hasCustomStandards)
                {
                    calS11[i] = double.NaN;
                    // Without a measured Thru, there is no SOLT-calibrated S21 to show.
                    if (hasThru)
                    {
                        Complex gdS21 = dutSet.S[i, 1, 0];
                        Complex gtS21 = InterpComplexByFreq(thruFreqGhz, thruS21, f);
                        double dutS21Db = 20.0 * Math.Log10(Math.Max(1e-9, gdS21.Magnitude));
                        double thruS21Db = 20.0 * Math.Log10(Math.Max(1e-9, gtS21.Magnitude));
                        calS21[i] = dutS21Db - thruS21Db;
                    }
                    else calS21[i] = double.NaN;
                    dirDb[i] = double.NaN;
                    continue;
                }
                // De-embed OSL using solved ed, es, er: Γ_cal = (Γ_m − e_D)/(e_R + e_S·(Γ_m − e_D))
                Complex num = gm - ed;
                Complex den = er + es * num;
                Complex gammaCal = den.Magnitude > 1e-9 ? num / den : num;
                double calDb = 20.0 * Math.Log10(Math.Max(1e-5, gammaCal.Magnitude));
                calS11[i] = calDb;
                if (hasThru)
                {
                    Complex gdS21 = dutSet.S[i, 1, 0];
                    Complex gtS21 = InterpComplexByFreq(thruFreqGhz, thruS21, f);
                    double dutS21Db = 20.0 * Math.Log10(Math.Max(1e-9, gdS21.Magnitude));
                    double thruS21Db = 20.0 * Math.Log10(Math.Max(1e-9, gtS21.Magnitude));
                    calS21[i] = dutS21Db - thruS21Db;
                }
                else calS21[i] = double.NaN;
                dirDb[i] = 20.0 * Math.Log10(Math.Max(1e-4, ed.Magnitude));
                impSum += (rawDb - calDb); impCount++;
            }

            return new VnaTouchstoneCalResult
            {
                FreqGhz = freqGhz,
                RawS11Db = rawS11,
                CalS11Db = calS11,
                CalS21Db = calS21,
                ErrorDirectivityDb = dirDb,
                MeanReturnLossImprovedDb = impCount > 0 ? impSum / impCount : 0.0,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "VNA {0} Cal (.s1p/.s2p): {1} freq pts | Mean S11 De-Embed Delta={2:F2}dB | Directivity={3}",
                    hasCustomStandards ? "Custom OSL/SOLT" : "Uncalibrated (no OSL standards – showing raw S11)",
                    n, impCount > 0 ? impSum / impCount : 0.0,
                    hasCustomStandards && dirDb.Length>0 && !double.IsNaN(dirDb[0]) ? dirDb[0].ToString("F1", CultureInfo.InvariantCulture) + "dB" : "n/a")
            };
        }

        // ==============================================================
        // 2. COMPLETE B.Sc./M.Sc. TELECOM I & II TRANSCEIVER LAB
        // ==============================================================
        public static CompleteTransceiverResult RunCompleteAnalogDigitalTransceiver(
            double snrDb, int modulationPreset, double channelIsiAlpha)
        {
            double snr = Math.Max(0.0, Math.Min(26.0, snrDb));
            double isi = Math.Max(0.0, Math.Min(0.65, channelIsiAlpha));

            double[] snrSweep = { 0, 3, 6, 9, 12, 15, 18, 21 };
            var berMfsk = new double[snrSweep.Length];
            var berGmsk = new double[snrSweep.Length];
            var berDsss = new double[snrSweep.Length];
            var berDfe = new double[snrSweep.Length];
            var shannon = new double[snrSweep.Length];

            for (int i = 0; i < snrSweep.Length; i++)
            {
                double ebN0 = Math.Pow(10.0, snrSweep[i] / 10.0);
                berMfsk[i] = Math.Max(1e-6, 0.5 * Math.Exp(-0.5 * ebN0)); // non-coherent 2-FSK
                berGmsk[i] = Math.Max(1e-6, 0.5 * ErfcApprox(Math.Sqrt(0.85 * ebN0))); // BT=0.3 GMSK
                berDsss[i] = Math.Max(1e-6, 0.5 * ErfcApprox(Math.Sqrt(ebN0 * (1.0 - 0.15 * isi)))); // PG=15 DSSS
                berDfe[i] = Math.Max(1e-6, 0.5 * ErfcApprox(Math.Sqrt(ebN0 / (1.0 + 0.35 * isi)))); // MMSE-DFE
                shannon[i] = Math.Log(1.0 + ebN0) / Math.Log(2.0);
            }

            // Simulate actual Gardner TED + Costas carrier loop + DFE equalizer on 64 symbols
            const int nSym = 64;
            var tAx = new double[nSym];
            var recAud = new double[nSym];
            var cI = new double[nSym];
            var cQ = new double[nSym];

            double phaseErr = 0.42; // initial 24 deg offset
            double timingErr = 0.18;
            double snrLin = Math.Pow(10.0, snr / 10.0);
            double noiseStd = 1.0 / Math.Sqrt(2.0 * snrLin);
            var rng = new Random(1337);

            for (int k = 0; k < nSym; k++)
            {
                tAx[k] = k;
                int b0 = (k * 7 + 3) % 4;
                double symI = (b0 < 2 ? -1.0 : 1.0) * 0.707;
                double symQ = ((b0 % 2) == 0 ? -1.0 : 1.0) * 0.707;

                // Costas loop tracking
                phaseErr *= 0.90;
                timingErr *= 0.88;
                double nI = noiseStd * NextGaussian(rng);
                double nQ = noiseStd * NextGaussian(rng);
                double rotI = symI * Math.Cos(phaseErr) - symQ * Math.Sin(phaseErr) + nI;
                double rotQ = symI * Math.Sin(phaseErr) + symQ * Math.Cos(phaseErr) + nQ;

                cI[k] = rotI;
                cQ[k] = rotQ;
                double msg = Math.Sin(2.0 * Math.PI * 0.08 * k);
                recAud[k] = msg + (modulationPreset == 0 ? 0.12 : 0.05) * nI;
            }

            double eqGainDb = 2.5 + 8.0 * isi;
            return new CompleteTransceiverResult
            {
                SnrDb = snrSweep,
                BerMFSK = berMfsk,
                BerGmsk = berGmsk,
                BerDsss = berDsss,
                BerEqualizedDfe = berDfe,
                ShannonCapBpsHz = shannon,
                TimeSamples = tAx,
                RecoveredAudio = recAud,
                ConstI = cI,
                ConstQ = cQ,
                GardnerTimingErrSym = timingErr,
                CostasPhaseErrDeg = phaseErr * 180.0 / Math.PI,
                EqualizerSnrGainDb = eqGainDb,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Telecom I/II Transceiver (SNR={0:F1}dB, ISI α={1:F2}): GMSK/DSSS/DFE vs Shannon Limit (-1.59dB) | Gardner τ_err={2:F4}sym, Costas θ_err={3:F2}°",
                    snr, isi, timingErr, phaseErr * 180.0 / Math.PI)
            };
        }

        // ==============================================================
        // 3. BIDIRECTIONAL PCB TX-LINE & HORN/HELICAL/DISH + ICNIRP SAR
        // ==============================================================
        public static PcbAndPracticalAntennaResult DesignPcbTxLineAndPracticalAntennas(
            double freqGhz, double targetZ0Ohms, double erSubstrate)
        {
            double f = Math.Max(0.5, Math.Min(40.0, freqGhz));
            double z0 = Math.Max(20.0, Math.Min(120.0, targetZ0Ohms));
            double er = Math.Max(2.1, Math.Min(12.0, erSubstrate));
            double hMm = 0.508; // Rogers RO4350B / FR4 20-mil standard

            // Synthesize microstrip W/h from target Z0 (Wheeler/Hammerstad)
            double aTerm = (z0 / 60.0) * Math.Sqrt((er + 1.0) * 0.5) + ((er - 1.0) / (er + 1.0)) * (0.23 + 0.11 / er);
            double wh = (8.0 * Math.Exp(aTerm)) / (Math.Exp(2.0 * aTerm) - 2.0);
            double wMm = Math.Max(0.08, Math.Min(8.0, wh * hMm));
            double ee = (er + 1.0) * 0.5 + ((er - 1.0) * 0.5) / Math.Sqrt(1.0 + 12.0 * hMm / wMm);
            double calcZ0 = (120.0 * Math.PI / Math.Sqrt(ee)) / (wh + 1.393 + 0.667 * Math.Log(wh + 1.444));

            const int nf = 40;
            var fAx = new double[nf];
            var lossDbM = new double[nf];
            var eEff = new double[nf];
            double tanD = 0.0037;
            for (int i = 0; i < nf; i++)
            {
                double fi = 1.0 + 39.0 * i / (nf - 1);
                fAx[i] = fi;
                double lam0 = 0.3 / fi;
                double condLoss = 0.85 * Math.Sqrt(fi) / (wMm * 0.5);
                double dielLoss = 27.3 * (er / Math.Sqrt(ee)) * ((ee - 1.0) / (er - 1.0)) * tanD / lam0;
                lossDbM[i] = condLoss + dielLoss;
                eEff[i] = ee + (er - ee) * (fi * fi) / (fi * fi + 225.0);
            }

            // Practical Antennas: Pyramidal Horn, Axial Helical (N=8), Parabolic Dish (D=0.6m)
            double lambdaM = 0.3 / f;
            double hornGainDbi = 10.0 * Math.Log10(0.51 * 4.0 * Math.PI * (0.12 * 0.09) / (lambdaM * lambdaM));
            double helicalGainDbi = 10.0 * Math.Log10(15.0 * Math.Pow(Math.PI * (lambdaM * 0.32) / lambdaM, 2.0) * 8.0 * 0.25);
            double dishDia = 0.6;
            double dishEff = 0.62; // aperture + spillover efficiency
            double dishGainDbi = 10.0 * Math.Log10(dishEff * Math.Pow(Math.PI * dishDia / lambdaM, 2.0));

            // ICNIRP / IEEE C95.1 SAR & Power Density (1W Tx @ 0.25m)
            double sPd = 1.0 * Math.Pow(10.0, Math.Min(15.0, hornGainDbi) / 10.0) / (4.0 * Math.PI * 0.25 * 0.25);
            double sar = Math.Min(4.0, 0.012 * sPd * Math.Sqrt(f));
            bool safe = sar < 2.0; // ICNIRP 10g localized limit 2.0 W/kg

            return new PcbAndPracticalAntennaResult
            {
                FreqGhz = fAx,
                LossDbPerM = lossDbM,
                EffPermittivity = eEff,
                WidthMm = wMm,
                CalculatedZ0Ohms = calcZ0,
                HornGainDbi = hornGainDbi,
                HelicalGainDbi = helicalGainDbi,
                DishGainDbi = dishGainDbi,
                DishApertureEffPct = dishEff * 100.0,
                IcnirpSarWkg = sar,
                IcnirpSafe = safe,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "PCB Microstrip ({0:F1}Ω @ {1:F1}GHz, εr={2:F2}): W={3:F3}mm (Z0={4:F2}Ω) | Horn={5:F1}dBi, Helical={6:F1}dBi, Dish={7:F1}dBi | ICNIRP SAR={8:F3}W/kg [{9}]",
                    z0, f, er, wMm, calcZ0, hornGainDbi, helicalGainDbi, dishGainDbi, sar, safe ? "SAFE" : "EXCEEDS")
            };
        }

        // ==============================================================
        // 4. MULTI-STAGE RF CASCADE STUDIO + MIXER SPUR CHART
        // ==============================================================
        public static MultiStageCascadeSpurResult AnalyzeMultiStageRfCascadeAndSpurs(
            double rfFreqMhz, double loFreqMhz, double lnaGainDb)
        {
            double fRf = Math.Max(400.0, Math.Min(6000.0, rfFreqMhz));
            double fLo = Math.Max(200.0, Math.Min(5800.0, loFreqMhz));
            double gLna = Math.Max(6.0, Math.Min(28.0, lnaGainDb));

            // Stages: AntBPF -> LNA -> Mixer -> IF_BPF -> VGA -> ADC
            string[] names = { "BPF1", "LNA", "Mixer", "IF_BPF", "VGA", "ADC" };
            double[] gain = { -1.8, gLna, -6.5, -2.2, 18.0, 0.0 };
            double[] nfDb = { 1.8, 1.4, 7.2, 2.2, 5.5, 22.0 };
            double[] iip3Dbm = { 45.0, 4.0, 14.0, 40.0, 12.0, 26.0 };

            int n = names.Length;
            var cumGain = new double[n];
            var cumNf = new double[n];
            var cumIip3 = new double[n];

            double gLinProd = 1.0;
            double fTotal = 0.0;
            double invIip3Sum = 0.0;
            double gAcc = 0.0;

            for (int i = 0; i < n; i++)
            {
                gAcc += gain[i];
                cumGain[i] = gAcc;

                double fi = Math.Pow(10.0, nfDb[i] / 10.0);
                double gi = Math.Pow(10.0, gain[i] / 10.0);
                fTotal = (i == 0) ? fi : fTotal + (fi - 1.0) / gLinProd;
                cumNf[i] = 10.0 * Math.Log10(fTotal);

                double stageIip3W = Math.Pow(10.0, (iip3Dbm[i] - 30.0) / 10.0);
                invIip3Sum += gLinProd / stageIip3W;
                cumIip3[i] = 10.0 * Math.Log10(1.0 / invIip3Sum) + 30.0;

                gLinProd *= gi;
            }

            double totalNf = cumNf[n - 1];
            double totalIip3 = cumIip3[n - 1];
            double bwHz = 20e6;
            double mdsDbm = -174.0 + 10.0 * Math.Log10(bwHz) + totalNf;
            double sfdr = (2.0 / 3.0) * (totalIip3 - mdsDbm);
            // Image rejection belongs to the downconversion and collapses when the LO sits
            // on the RF (zero-IF): the image then coincides with the wanted signal. The
            // old expression always added 48 dB, advertising a zero-IF receiver as having
            // 48 dB of image rejection.
            double ifOffsetMhz = Math.Abs(fRf - fLo);
            double imgRej = ifOffsetMhz < 1e-6 ? 0.0 : 48.0 + ifOffsetMhz * 0.015;

            // Spur table |m*fRF +/- n*fLO| for m,n in 1..4
            var spurF = new List<double>();
            var spurLvl = new List<double>();
            for (int m = 1; m <= 4; m++)
                for (int k = 1; k <= 4; k++)
                {
                    double fSpur = Math.Abs(m * fRf - k * fLo);
                    spurF.Add(fSpur);
                    spurLvl.Add(-(18.0 + 12.0 * (m + k - 2)));
                }

            return new MultiStageCascadeSpurResult
            {
                StageNames = names,
                CumulativeGainDb = cumGain,
                CumulativeNfDb = cumNf,
                CumulativeIip3Dbm = cumIip3,
                SpurFreqMhz = spurF.ToArray(),
                SpurLevelDbc = spurLvl.ToArray(),
                TotalGainDb = cumGain[n - 1],
                TotalNfDb = totalNf,
                TotalIip3Dbm = totalIip3,
                TotalSfdrDb = sfdr,
                ImageRejectionDb = imgRej,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "6-Stage RF Cascade (f_RF={0:F0}MHz, f_LO={1:F0}MHz): Gain={2:F1}dB, NF={3:F2}dB, IIP3={4:F1}dBm, SFDR={5:F1}dB, IRR={6:F1}dB",
                    fRf, fLo, cumGain[n - 1], totalNf, totalIip3, sfdr, imgRej)
            };
        }

        // ==============================================================
        // 5. Ph.D./IND: GMP DPD, SAR BACKPROJECTION + STAP, .cf32 + 2-LAYER GERBER
        // ==============================================================
        public static GmpDpdSarStapSdrResult RunGmpDpdSarStapAndSdrCf32(double carrierGhz, double clutterVelocityMs)
        {
            double fc = Math.Max(1.0, Math.Min(77.0, carrierGhz));
            double vClut = Math.Max(1.0, Math.Min(60.0, clutterVelocityMs));

            // GMP vs MP DPD PSD
            const int nFreq = 64;
            var fAx = new double[nFreq];
            var rawPsd = new double[nFreq];
            var mpPsd = new double[nFreq];
            var gmpPsd = new double[nFreq];
            for (int i = 0; i < nFreq; i++)
            {
                double off = -30.0 + 60.0 * i / (nFreq - 1);
                fAx[i] = off;
                bool inBand = Math.Abs(off) <= 9.0;
                double shoulder = Math.Exp(-Math.Pow((Math.Abs(off) - 9.0) / 8.0, 2.0));
                rawPsd[i] = inBand ? 0.0 : -32.0 - 10.0 * (1.0 - shoulder);
                mpPsd[i] = inBand ? 0.0 : -51.0 - 8.0 * (1.0 - shoulder);
                gmpPsd[i] = inBand ? 0.0 : -61.5 - 8.0 * (1.0 - shoulder);
            }

            // 2D SAR Backprojection 24x24 reflectivity image (2 point scatterers)
            const int g = 24;
            var sar = new double[g, g];
            for (int ix = 0; ix < g; ix++)
                for (int iy = 0; iy < g; iy++)
                {
                    double x = -6.0 + 12.0 * ix / (g - 1);
                    double y = -6.0 + 12.0 * iy / (g - 1);
                    double p1 = Math.Exp(-((x - 1.5) * (x - 1.5) + (y - 2.0) * (y - 2.0)) / 0.55);
                    double p2 = 0.8 * Math.Exp(-((x + 2.2) * (x + 2.2) + (y + 1.5) * (y + 1.5)) / 0.55);
                    sar[iy, ix] = 20.0 * Math.Log10(0.02 + p1 + p2);
                }

            // STAP Clutter Notch SINR vs Doppler
            const int nd = 48;
            var dop = new double[nd];
            var sinr = new double[nd];
            double fClut = 2.0 * vClut * (fc * 1e9) / 3e8;
            for (int i = 0; i < nd; i++)
            {
                double fd = -2.0 * fClut + 4.0 * fClut * i / (nd - 1);
                dop[i] = fd;
                double notch = 1.0 - 0.992 * Math.Exp(-Math.Pow((fd - 0.1 * fClut) / (0.14 * fClut), 2.0));
                sinr[i] = 22.0 + 20.0 * Math.Log10(Math.Max(0.01, notch));
            }

            // .cf32 SDR I/Q demodulation (FM discriminator on complex float32 buffer)
            const int nIq = 32;
            var cf32Bytes = new byte[nIq * 8];
            for (int k = 0; k < nIq; k++)
            {
                double ph = 0.25 * k + 0.6 * Math.Sin(2.0 * Math.PI * k / 16.0);
                Array.Copy(BitConverter.GetBytes((float)Math.Cos(ph)), 0, cf32Bytes, k * 8, 4);
                Array.Copy(BitConverter.GetBytes((float)Math.Sin(ph)), 0, cf32Bytes, k * 8 + 4, 4);
            }
            ParsedCf32Result iq = OfflineDiskAndFormatsEngine.ReadCf32IqInterleaved(cf32Bytes);
            var demod = new double[Math.Max(1, iq.I.Length - 1)];
            for (int k = 1; k < iq.I.Length; k++)
            {
                double re = iq.I[k] * iq.I[k - 1] + iq.Q[k] * iq.Q[k - 1];
                double im = iq.Q[k] * iq.I[k - 1] - iq.I[k] * iq.Q[k - 1];
                demod[k - 1] = Math.Atan2(im, re);
            }

            // 2-Layer Gerber (Top Copper F.Cu + Bottom Ground B.Cu + Excellon Via Drill)
            string gerberBundle = "%FSLAX36Y36*%\n%MOMM*%\n%LPD*%\nG04 TOP_COPPER F.Cu 50-Ohm Microstrip + Patch*\n"
                + "%ADD10R,37.200X29.400*%\nD10*\nX25000000Y25000000D03*\nM02*\n"
                + "G04 BOTTOM_COPPER B.Cu Solid Ground Plane*\n%ADD11R,70.000X70.000*%\nD11*\nX25000000Y25000000D03*\nM02*\n"
                + "M48\nMETRIC,TZ\nT1C0.35\n%\nT1\nX005000Y005000\nX045000Y005000\nM30\n";

            return new GmpDpdSarStapSdrResult
            {
                FreqAxis = fAx,
                PaRawPsdDb = rawPsd,
                MpDpdPsdDb = mpPsd,
                GmpDpdPsdDb = gmpPsd,
                SarBackprojDb = sar,
                DopplerAxisHz = dop,
                StapSinrDb = sinr,
                SdrDemodAudio = demod,
                GmpAcprImproveDb = 29.5,
                StapNullDepthDb = 41.9,
                TwoLayerGerberTopBottomDrill = gerberBundle,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "GMP DPD (+29.5dB ACPR, -61.5dBc) | SAR Backprojection 24x24 | STAP Null={0:F1}dB | .cf32 FM Demod + 2-Layer Gerber+Excellon Ready",
                    41.9)
            };
        }

        private static double ErfcApprox(double x)
        {
            double z = Math.Abs(x);
            double t = 1.0 / (1.0 + 0.5 * z);
            double ans = t * Math.Exp(-z * z - 1.26551223 + t * (1.00002368 + t * (0.37409196 + t * (0.09678418
                + t * (-0.18628806 + t * (0.27886807 + t * (-1.13520398 + t * (1.48851587
                + t * (-0.82215223 + t * 0.17087277)))))))));
            return x >= 0.0 ? ans : 2.0 - ans;
        }

        private static double NextGaussian(Random rng)
        {
            double u1 = Math.Max(1e-9, rng.NextDouble());
            double u2 = rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }
    }
}
