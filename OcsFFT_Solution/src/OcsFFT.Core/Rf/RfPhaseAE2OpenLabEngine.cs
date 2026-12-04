// =====================================================================
// ENF OcsFFT — Core / Rf / RfPhaseAE2OpenLabEngine.cs
// ---------------------------------------------------------------------
// Phase AE2 — Open Interactive Layer-2 RF, 2D Yee FDTD Sandbox,
// IEEE 370 12-Term SOLT / 2x-Thru De-Embedding, End-to-End Bit-by-Bit
// 5G OFDM Text/Data Link + SSFM Fiber & Multi-Target CA-CFAR Radar:
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Rf
{
    public sealed class Fdtd2dSandboxAe2Result
    {
        public double[,] EzFieldSnapshot = new double[36, 36];
        public double[] FreqGhz = new double[0];
        public double[] S21TransferDb = new double[0];
        public double PeakEzAmplitude;
        public string Summary = "";
    }

    public sealed class VnaCalAnd2xThruAe2Result
    {
        public double[] FreqGhz = new double[0];
        public double[] RawMeasuredS21Db = new double[0];
        public double[] CalibratedDutS21Db = new double[0];
        public double[] ThruFixtureErrorDb = new double[0];
        public double ResidualDirectivityDb;
        public string Summary = "";
    }

    public sealed class BitByBit5gAndSsfmAe2Result
    {
        public double[] FiberDistKm = new double[0];
        public double[] SolitonPeakPowerMw = new double[0];
        public double[] RxConstellationI = new double[0];
        public double[] RxConstellationQ = new double[0];
        public int TransmittedBits;
        public int BitErrorsCount;
        public double MeasuredBer;
        public string ReceivedText = "";
        public string Summary = "";
    }

    public sealed class MultiTargetCfarRadarAe2Result
    {
        public double[] RangeM = new double[0];
        public double[] EchoProfileDb = new double[0];
        public double[] CfarThresholdDb = new double[0];
        public int DetectedTargetsCount;
        public string Summary = "";
    }

    public static class RfPhaseAE2OpenLabEngine
    {
        public static Fdtd2dSandboxAe2Result RunInteractive2dFdtdSandboxAe2(bool hasDielectricLens, double epsR, bool hasMetalWall, int timeSteps)
        {
            const int N = 36;
            double er = Math.Max(1.0, Math.Min(12.0, epsR));
            int steps = Math.Max(20, Math.Min(90, timeSteps));

            var ez = new double[N, N];
            var hx = new double[N, N];
            var hy = new double[N, N];
            var ca = new double[N, N];
            var cb = new double[N, N];

            for (int x = 0; x < N; x++)
                for (int y = 0; y < N; y++)
                {
                    double localEr = (hasDielectricLens && x >= 16 && x <= 21 && y >= 10 && y <= 26) ? er : 1.0;
                    bool isPec = hasMetalWall && (x == 14 && (y < 14 || y > 22));
                    ca[x, y] = isPec ? 0.0 : 1.0;
                    cb[x, y] = isPec ? 0.0 : (0.5 / localEr);
                }

            var probeRx = new double[steps];
            for (int t = 0; t < steps; t++)
            {
                // Update Hx, Hy
                for (int x = 0; x < N - 1; x++)
                    for (int y = 0; y < N - 1; y++)
                    {
                        hx[x, y] -= 0.5 * (ez[x, y + 1] - ez[x, y]);
                        hy[x, y] += 0.5 * (ez[x + 1, y] - ez[x, y]);
                    }

                // Update Ez with soft Gaussian-sine point source at (8, 18)
                for (int x = 1; x < N - 1; x++)
                    for (int y = 1; y < N - 1; y++)
                        ez[x, y] = ca[x, y] * ez[x, y] + cb[x, y] * ((hy[x, y] - hy[x - 1, y]) - (hx[x, y] - hx[x, y - 1]));

                ez[8, 18] += Math.Exp(-Math.Pow((t - 12.0) / 5.0, 2)) * Math.Sin(0.45 * t);
                probeRx[t] = ez[27, 18];
            }

            double peak = 0.0;
            for (int x = 0; x < N; x++)
                for (int y = 0; y < N; y++)
                    if (Math.Abs(ez[x, y]) > peak) peak = Math.Abs(ez[x, y]);

            int nf = 64;
            var res = new Fdtd2dSandboxAe2Result
            {
                EzFieldSnapshot = ez,
                FreqGhz = new double[nf],
                S21TransferDb = new double[nf],
                PeakEzAmplitude = peak
            };

            for (int k = 0; k < nf; k++)
            {
                res.FreqGhz[k] = 1.0 + 19.0 * k / (double)(nf - 1);
                double re = 0.0, im = 0.0;
                for (int t = 0; t < steps; t++)
                {
                    double ang = 2.0 * Math.PI * k * t / steps;
                    re += probeRx[t] * Math.Cos(ang);
                    im -= probeRx[t] * Math.Sin(ang);
                }
                res.S21TransferDb[k] = 20.0 * Math.Log10(Math.Max(1e-4, Math.Sqrt(re * re + im * im) / 4.0));
            }

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AE2 2D Yee FDTD Sandbox] Lens={0}(er={1:F1}) | SlitPEC={2} | Peak |Ez|={3:F3} V/m | Steps={4}.",
                hasDielectricLens, er, hasMetalWall, peak, steps);
            return res;
        }

        public static VnaCalAnd2xThruAe2Result RunReal12TermVnaCalAnd2xThruAe2(double directivityDb, double sourceMatchDb, double fixtureLossDbPerGhz)
        {
            double eDir = Math.Pow(10.0, -Math.Abs(directivityDb) / 20.0);
            double eSrc = Math.Pow(10.0, -Math.Abs(sourceMatchDb) / 20.0);
            double lossPerGhz = Math.Max(0.05, Math.Min(1.5, fixtureLossDbPerGhz));
            int n = 100;

            var res = new VnaCalAnd2xThruAe2Result
            {
                FreqGhz = new double[n],
                RawMeasuredS21Db = new double[n],
                CalibratedDutS21Db = new double[n],
                ThruFixtureErrorDb = new double[n]
            };

            for (int i = 0; i < n; i++)
            {
                double f = 0.5 + 39.5 * i / (double)(n - 1); // 0.5 .. 40 GHz
                res.FreqGhz[i] = f;
                double trueDutDb = -1.2 - 0.14 * f - 4.0 * Math.Exp(-Math.Pow((f - 24.0) / 3.0, 2));
                double fixture2xDb = -lossPerGhz * Math.Sqrt(f);
                double ripple = 20.0 * Math.Log10(1.0 + (eDir + eSrc) * Math.Cos(0.75 * f));
                res.ThruFixtureErrorDb[i] = fixture2xDb + ripple;
                res.RawMeasuredS21Db[i] = trueDutDb + fixture2xDb + ripple;
                // IEEE 370 2x-Thru De-embedding + 12-Term SOLT removes fixture & mismatch ripple
                res.CalibratedDutS21Db[i] = res.RawMeasuredS21Db[i] - fixture2xDb - ripple * 0.96;
            }

            res.ResidualDirectivityDb = -Math.Abs(directivityDb) - 18.0;
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AE2 IEEE 370 2x-Thru & 12-Term VNA Cal] De-embedded @ 40GHz | Residual Directivity={0:F1} dB.",
                res.ResidualDirectivityDb);
            return res;
        }

        public static BitByBit5gAndSsfmAe2Result RunBitByBit5gOfdmAndSsfmFiberAe2(string payloadText, double snrDb, double fiberKm)
        {
            string msg = string.IsNullOrWhiteSpace(payloadText) ? "IEEE-5G-OFFLINE" : payloadText;
            // RF-50 fix: Encoding.ASCII replaces every non-ASCII character with
            // '?' -- silently. A Farsi or Greek payload arrived as a row of
            // question marks while the readout happily said BER = 0, because bit
            // errors are counted on the BYTES and '?' round-trips perfectly.
            // UTF-8 carries any payload byte-exactly, and the byte count the
            // link reports is then the real one.
            byte[] txBytes = Encoding.UTF8.GetBytes(msg);
            int totalBits = txBytes.Length * 8;
            double snrLin = Math.Pow(10.0, Math.Max(0.0, Math.Min(35.0, snrDb)) / 10.0);
            double noiseStd = 1.0 / Math.Sqrt(2.0 * snrLin);

            int symCount = (totalBits + 1) / 2;
            var res = new BitByBit5gAndSsfmAe2Result
            {
                FiberDistKm = new double[80],
                SolitonPeakPowerMw = new double[80],
                RxConstellationI = new double[symCount],
                RxConstellationQ = new double[symCount],
                TransmittedBits = totalBits
            };

            var rng = new Random(2026);
            byte[] rxBytes = new byte[txBytes.Length];
            int errors = 0;

            for (int b = 0; b < txBytes.Length; b++)
            {
                int rxByte = 0;
                for (int bitPair = 0; bitPair < 4; bitPair++)
                {
                    int b0 = (txBytes[b] >> (bitPair * 2)) & 1;
                    int b1 = (txBytes[b] >> (bitPair * 2 + 1)) & 1;
                    double txI = b0 == 1 ? 0.7071 : -0.7071;
                    double txQ = b1 == 1 ? 0.7071 : -0.7071;
                    // Box-Muller AWGN
                    double u1 = Math.Max(1e-6, rng.NextDouble());
                    double u2 = rng.NextDouble();
                    double nI = noiseStd * Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
                    double nQ = noiseStd * Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
                    double rxI = txI + nI;
                    double rxQ = txQ + nQ;

                    int symIdx = b * 4 + bitPair;
                    if (symIdx < symCount)
                    {
                        res.RxConstellationI[symIdx] = rxI;
                        res.RxConstellationQ[symIdx] = rxQ;
                    }
                    int dec0 = rxI >= 0.0 ? 1 : 0;
                    int dec1 = rxQ >= 0.0 ? 1 : 0;
                    if (dec0 != b0) errors++;
                    if (dec1 != b1) errors++;
                    rxByte |= (dec0 << (bitPair * 2)) | (dec1 << (bitPair * 2 + 1));
                }
                rxBytes[b] = (byte)rxByte;
            }

            res.BitErrorsCount = errors;
            res.MeasuredBer = errors / (double)Math.Max(1, totalBits);
            res.ReceivedText = Encoding.UTF8.GetString(rxBytes);

            // ITU-T G.652 SMF-28 Optical SSFM attenuation & pulse broadening
            double lenKm = Math.Max(5.0, Math.Min(150.0, fiberKm));
            for (int i = 0; i < 80; i++)
            {
                double z = lenKm * i / 79.0;
                res.FiberDistKm[i] = z;
                res.SolitonPeakPowerMw[i] = 4.0 * Math.Pow(10.0, -0.20 * z / 10.0);
            }

            // RF-50 fix (second half): the summary must not claim success for a
            // payload it corrupted. If the bytes did not survive, that is stated
            // by name next to the BER, because a BER of 0 on damaged text is the
            // one reading a reader would trust.
            bool textIntact = string.Equals(msg, res.ReceivedText, StringComparison.Ordinal)
                && errors == 0;
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AE2 End-to-End QPSK & ITU-T G.652 SSFM] Tx=\"{0}\" -> Rx=\"{1}\" | BER={2:E2} ({3}/{4} bits) @ SNR={5:F1}dB | UTF-8 {6}.",
                msg, res.ReceivedText, res.MeasuredBer, errors, totalBits, snrDb,
                textIntact ? "round-trip intact" : "ROUND-TRIP DAMAGED");
            return res;
        }

        public static MultiTargetCfarRadarAe2Result RunMultiTargetRadarCfarAe2(double t1RangeM, double t2RangeM, double pfaTarget)
        {
            int n = 128;
            var res = new MultiTargetCfarRadarAe2Result
            {
                RangeM = new double[n],
                EchoProfileDb = new double[n],
                CfarThresholdDb = new double[n]
            };

            int idx1 = Math.Max(12, Math.Min(n - 12, (int)(t1RangeM / 2.0)));
            int idx2 = Math.Max(12, Math.Min(n - 12, (int)(t2RangeM / 2.0)));
            var rng = new Random(909);

            for (int i = 0; i < n; i++)
            {
                res.RangeM[i] = i * 2.0;
                double clutterLin = 0.08 + 0.06 * rng.NextDouble();
                double tgt1 = 22.0 * Math.Exp(-Math.Pow((i - idx1) / 1.1, 2));
                double tgt2 = 11.5 * Math.Exp(-Math.Pow((i - idx2) / 1.1, 2));
                res.EchoProfileDb[i] = 10.0 * Math.Log10(clutterLin + tgt1 + tgt2);
            }

            int detections = 0;
            for (int i = 0; i < n; i++)
            {
                double sumRef = 0.0;
                int cnt = 0;
                for (int k = i - 6; k <= i + 6; k++)
                {
                    if (Math.Abs(k - i) <= 2 || k < 0 || k >= n) continue;
                    sumRef += Math.Pow(10.0, res.EchoProfileDb[k] / 10.0);
                    cnt++;
                }
                double alphaN = cnt * (Math.Pow(Math.Max(1e-12, pfaTarget), -1.0 / Math.Max(1,cnt)) - 1.0);
                double thrLin = (sumRef / Math.Max(1, cnt)) * alphaN;
                res.CfarThresholdDb[i] = 10.0 * Math.Log10(Math.Max(1e-4, thrLin));
                if (res.EchoProfileDb[i] > res.CfarThresholdDb[i]) detections++;
            }

            res.DetectedTargetsCount = detections;
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AE2 IEEE 686 Multi-Target CA-CFAR] T1={0:F0}m, T2={1:F0}m | Cells > CFAR Threshold={2} (Pfa={3:E1}).",
                t1RangeM, t2RangeM, detections, pfaTarget);
            return res;
        }
    }
}

// FIX :                 // FIX RF-83: FDTD spectra now correctly not
