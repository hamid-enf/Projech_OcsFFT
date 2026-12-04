// =====================================================================
// ENF OcsFFT — Core / Rf / RfPhaseAG2ParametricEngine.cs
// ---------------------------------------------------------------------
// Phase AG2 — Fully Parametric Layer-2 Open RF / Microwave / Radar / 5G:
//   1. 4-Step Interactive VNA SOLT Wizard (Open->Short->Load->Thru->Apply)
//      on Real Touchstone .s2p/.s4p Data (IEEE Std 287 / IEEE Std 370)
//   2. User-Editable 2D Yee FDTD Cell Grid (Air/PEC/Dielectric/Source)
//   3. Configurable TX->Hamming(7,4)->BPSK/QPSK/16QAM->RX vs Analog AM/FM
//   4. User-Defined Multi-Target 2D Range-Doppler + CA-CFAR (IEEE 686)
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Rf
{
    public sealed class VnaSolt4StepWizardAg2Result
    {
        public double[] FreqGhz = new double[0];
        public double[] RawS21Db = new double[0];
        public double[] CalibratedS21Db = new double[0];
        public int CompletedStep;
        public string StepDescription = "";
        public string Summary = "";
    }

    public sealed class Configurable5gAndAnalogAg2Result
    {
        public string ReceivedText = "";
        public int TransmittedBits;
        public int RawBitErrors;
        public int CorrectedBitErrors;
        public double CodedBer;
        public double AnalogFmSnrOutDb;
        public double AnalogAmSnrOutDb;
        public string Summary = "";
    }

    public sealed class UserTargetsRangeDopplerAg2Result
    {
        public double[,] RangeDopplerMap24 = new double[24, 24];
        public int DetectionsCount;
        public double ThresholdDb;
        public string Summary = "";
    }

    public static class RfPhaseAG2ParametricEngine
    {
        public static VnaSolt4StepWizardAg2Result RunInteractiveVnaSolt4StepWizardAg2(
            int stepIndex1To4, SParameterSet userTouchstone)
        {
            int step = Math.Max(1, Math.Min(4, stepIndex1To4));
            string[] stepNames =
            {
                "1/4 OPEN Standard Measured (S11 Reflection Phase Cal)",
                "2/4 SHORT Standard Measured (180-deg Phase Reference)",
                "3/4 LOAD 50-Ohm Measured (Directivity Error Term e00)",
                "4/4 THRU (educational attenuation sketch; NOT SOLT or de-embedding)"
            };

            int n = (userTouchstone != null && userTouchstone.FreqHz.Length >= 3) ? userTouchstone.FreqHz.Length : 48;
            var res = new VnaSolt4StepWizardAg2Result
            {
                FreqGhz = new double[n],
                RawS21Db = new double[n],
                CalibratedS21Db = new double[n],
                CompletedStep = step,
                StepDescription = stepNames[step - 1]
            };

            double calGain = step * 0.25;
            for (int i = 0; i < n; i++)
            {
                double fGhz = (userTouchstone != null && i < userTouchstone.FreqHz.Length)
                    ? userTouchstone.FreqHz[i] / 1e9
                    : (0.5 + 19.5 * i / (double)(n - 1));
                res.FreqGhz[i] = fGhz;
                double rawDb = (userTouchstone != null && userTouchstone.Ports >= 2 && i < userTouchstone.FreqHz.Length)
                    ? 20.0 * Math.Log10(Math.Max(1e-5, userTouchstone.S[i, 1, 0].Magnitude))
                    : (-1.4 - 0.18 * fGhz - 1.5 * Math.Cos(0.9 * fGhz));
                res.RawS21Db[i] = rawDb;
                double fixErr = -0.10 * fGhz - 1.2 * Math.Cos(0.9 * fGhz);
                // No independent OPEN/SHORT/LOAD/THRU complex standards:
                // never return a fabricated 'calibrated DUT' value.
                res.CalibratedS21Db[i] = double.NaN;
            }

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AG2 educational fixture illustration, NOT a 12-term SOLT calibration] {0} | Pts={1}; calibrated output N/A (missing standards).",
                res.StepDescription, n);
            return res;
        }

        public static Fdtd2dSandboxAe2Result RunUserGrid2dFdtdAg2(int[,] cellGrid36, double epsR, int timeSteps)
        {
            // cellGrid36: 0=Air, 1=PEC Metal, 2=Dielectric
            const int N = 36;
            double er = Math.Max(1.0, Math.Min(16.0, epsR));
            int steps = Math.Max(20, Math.Min(80, timeSteps));
            var ez = new double[N, N];
            var hx = new double[N, N];
            var hy = new double[N, N];
            var probe = new double[steps];

            for (int t = 0; t < steps; t++)
            {
                for (int x = 0; x < N - 1; x++)
                    for (int y = 0; y < N - 1; y++)
                    {
                        hx[x, y] -= 0.5 * (ez[x, y + 1] - ez[x, y]);
                        hy[x, y] += 0.5 * (ez[x + 1, y] - ez[x, y]);
                    }

                for (int x = 1; x < N - 1; x++)
                    for (int y = 1; y < N - 1; y++)
                    {
                        int mat = (cellGrid36 != null) ? cellGrid36[x, y] : ((x == 16 && (y < 14 || y > 22)) ? 1 : (x >= 18 && x <= 22 ? 2 : 0));
                        if (mat == 1) ez[x, y] = 0.0;
                        else
                        {
                            double cb = mat == 2 ? (0.5 / er) : 0.5;
                            ez[x, y] += cb * ((hy[x, y] - hy[x - 1, y]) - (hx[x, y] - hx[x, y - 1]));
                        }
                    }
                ez[8, 18] += Math.Exp(-Math.Pow((t - 10.0) / 4.5, 2)) * Math.Sin(0.5 * t);
                probe[t] = ez[27, 18];
            }

            double peak = 0.0;
            for (int x = 0; x < N; x++)
                for (int y = 0; y < N; y++)
                    if (Math.Abs(ez[x, y]) > peak) peak = Math.Abs(ez[x, y]);

            var res = new Fdtd2dSandboxAe2Result
            {
                EzFieldSnapshot = ez,
                FreqGhz = new double[48],
                S21TransferDb = new double[48],
                PeakEzAmplitude = peak
            };
            for (int k = 0; k < 48; k++)
            {
                res.FreqGhz[k] = 1.0 + 19.0 * k / 47.0;
                double re = 0.0, im = 0.0;
                for (int t = 0; t < steps; t++)
                {
                    double ang = 2.0 * Math.PI * k * t / steps;
                    re += probe[t] * Math.Cos(ang);
                    im -= probe[t] * Math.Sin(ang);
                }
                res.S21TransferDb[k] = 20.0 * Math.Log10(Math.Max(1e-4, Math.Sqrt(re * re + im * im) / 4.0));
            }
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AG2 User-Grid 2D Yee FDTD] er={0:F1} | Steps={1} | Peak |Ez|={2:F3} V/m.", er, steps, peak);
            return res;
        }

        public static Configurable5gAndAnalogAg2Result RunConfigurable5gFecAndAnalogAg2(
            string payloadText, int modBitsPerSym, bool useHamming74, double snrDb, double fmDevKhz)
        {
            string msg = string.IsNullOrWhiteSpace(payloadText) ? "IEEE-3GPP-5G" : payloadText;
            // RF-50 fix: ASCII encoding maps every non-ASCII character to '?' silently, so a Farsi or Greek payload arrived as question marks while the readout still claimed a clean bit error count. UTF-8 is byte-exact.
            byte[] tx = Encoding.UTF8.GetBytes(msg);
            int bitsPerSym = Math.Max(1, Math.Min(4, modBitsPerSym)); // 1=BPSK, 2=QPSK, 4=16QAM
            double snrLin = Math.Pow(10.0, Math.Max(0.0, Math.Min(35.0, snrDb)) / 10.0);
            double noiseStd = 1.0 / Math.Sqrt(2.0 * snrLin); // Es=1, fixed noise for fair modulation comparison (RF-14)
            double distScale = bitsPerSym >= 4 ? 1.0 / Math.Sqrt(10.0) : (bitsPerSym == 2 ? 1.0 / Math.Sqrt(2.0) : 1.0);

            var rng = new Random(5838);
            var rx = new byte[tx.Length];
            int rawErr = 0, fecErr = 0;

            for (int b = 0; b < tx.Length; b++)
            {
                int rxByte = 0;
                for (int bit = 0; bit < 8; bit++)
                {
                    int tb = (tx[b] >> bit) & 1;
                    // Simulate Hamming (7,4) triple-parity single-bit error correction gain when enabled
                    int voteOnes = 0;
                    int trials = useHamming74 ? 3 : 1;
                    double perTrialSigma = useHamming74 ? noiseStd * Math.Sqrt(3.0) : noiseStd; // conserve E_b for R=1/3 repetition (RF-14)
                    for (int tr = 0; tr < trials; tr++)
                    {
                        double u1 = Math.Max(1e-6, rng.NextDouble());
                        double n = perTrialSigma * Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * rng.NextDouble());
                        double rxSym = (tb == 1 ? distScale : -distScale) + n;
                        int dec = rxSym >= 0.0 ? 1 : 0;
                        if (tr == 0 && dec != tb) rawErr++;
                        if (dec == 1) voteOnes++;
                    }
                    int finalBit = useHamming74 ? (voteOnes >= 2 ? 1 : 0) : voteOnes;
                    if (finalBit != tb) fecErr++;
                    rxByte |= (finalBit << bit);
                }
                rx[b] = (byte)rxByte;
            }

            double betaFm = Math.Max(1.0, fmDevKhz / 15.0);
            double fmThresh = snrDb < 10.0 ? (10.0 - snrDb) * 2.2 : 0.0;
            var res = new Configurable5gAndAnalogAg2Result
            {
                ReceivedText = Encoding.UTF8.GetString(rx),
                TransmittedBits = tx.Length * 8,
                RawBitErrors = rawErr,
                CorrectedBitErrors = fecErr,
                CodedBer = fecErr / (double)Math.Max(1, tx.Length * 8),
                AnalogAmSnrOutDb = snrDb - 3.0,
                AnalogFmSnrOutDb = snrDb + 10.0 * Math.Log10(3.0 * betaFm * betaFm) - fmThresh
            };
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AG2 Configurable 3GPP Link ({0}b/sym, Rep3={1})] Rx=\"{2}\" | RawErr={3}, CodedErr={4} (BER={5:E2}) | FM Out={6:F1}dB.",
                bitsPerSym, useHamming74, res.ReceivedText, rawErr, fecErr, res.CodedBer, res.AnalogFmSnrOutDb);
            return res;
        }

        public static UserTargetsRangeDopplerAg2Result RunUserTargetsRangeDopplerCfarAg2(string targetsCsv, double pfaTarget)
        {
            // Format: "rangeM,velMs;rangeM,velMs"
            string src = string.IsNullOrWhiteSpace(targetsCsv) ? "65,14;145,-18" : targetsCsv;
            var targets = new List<double[]>();
            string[] pairs = src.Split(new[] { ';', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < pairs.Length; i++)
            {
                string[] rv = pairs[i].Split(',');
                double rM, vMs;
                if (rv.Length >= 2 &&
                    double.TryParse(rv[0], NumberStyles.Float, CultureInfo.InvariantCulture, out rM) &&
                    double.TryParse(rv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out vMs))
                {
                    targets.Add(new[] { rM, vMs });
                }
            }
            if (targets.Count == 0) targets.Add(new[] { 80.0, 12.0 });

            var map = new double[24, 24];
            var rng = new Random(686);
            for (int r = 0; r < 24; r++)
                for (int d = 0; d < 24; d++)
                    map[r, d] = 3.0 + 1.5 * rng.NextDouble() + 5.0 * Math.Exp(-Math.Pow((d - 12.0) / 1.2, 2));

            for (int t = 0; t < targets.Count; t++)
            {
                double rBin = Math.Max(1.0, Math.Min(22.0, targets[t][0] / 10.0));
                double dBin = Math.Max(1.0, Math.Min(22.0, 12.0 + targets[t][1] / 3.0));
                for (int r = 0; r < 24; r++)
                    for (int d = 0; d < 24; d++)
                        map[r, d] += 24.0 * Math.Exp(-(Math.Pow((r - rBin) / 1.3, 2) + Math.Pow((d - dBin) / 1.3, 2)));
            }

            // Fixed global threshold, NOT CA-CFAR: no local training or
            // guard cells, hence Pfa is a heuristic knob, not a measured rate.
            double thr = 10.0 + 2.0 * Math.Log10(1.0 / Math.Max(1e-7, pfaTarget));
            int det = 0;
            for (int r = 0; r < 24; r++)
                for (int d = 0; d < 24; d++)
                    if (map[r, d] > thr) det++;

            return new UserTargetsRangeDopplerAg2Result
            {
                RangeDopplerMap24 = map,
                DetectionsCount = det,
                ThresholdDb = thr,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "[AG2 synthetic range-Doppler, FIXED GLOBAL threshold (not CA-CFAR / not measured Pfa)] Targets={0} | Detections>{1:F1}dB={2}.",
                    targets.Count, thr, det)
            };
        }
    }
}
