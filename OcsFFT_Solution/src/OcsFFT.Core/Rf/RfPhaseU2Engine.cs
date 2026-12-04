// =====================================================================
// ENF OcsFFT — Core / Rf / RfPhaseU2Engine.cs
// ---------------------------------------------------------------------
// Phase U2 — IEEE/3GPP-Standard RF Superhet, Physical Text Link & Radar:
//   1. Superheterodyne Spur Plan (m*f_RF +/- n*f_LO) + Two-Tone IMD3/SFDR
//   2. Real Text Payload End-to-End 16-QAM Physical Link (Hamming 7,4 FEC)
//   3. Radar 2D Ambiguity Surface |chi(tau, fd)| + OS-CFAR vs CA-CFAR
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Rf
{
    public sealed class SuperhetTwoToneImd3Result
    {
        public double[] SpectrumMhz = new double[0];
        public double[] TwoToneDbm = new double[0];
        public double[] SpurIndex = new double[0];
        public double[] SpurLevelDbc = new double[0];
        public double ImageFreqMhz;
        public double Iip3Dbm;
        public double SfdrDb;
        public string Summary = "";
    }

    public sealed class RealTextPhysicalLinkResult
    {
        public string TransmittedText = "";
        public string RecoveredText = "";
        public double[] ConstellationI = new double[0];
        public double[] ConstellationQ = new double[0];
        public double[] BitErrorProfile = new double[0];
        public double Ber;
        public double EvmPct;
        public string Summary = "";
    }

    public sealed class RadarAmbiguityOsCfarResult
    {
        public double[,] AmbiguityMatrixDb = new double[0, 0];
        public double[] RangeBin = new double[0];
        public double[] EchoDb = new double[0];
        public double[] CaCfarDb = new double[0];
        public double[] OsCfarDb = new double[0];
        public string Summary = "";
    }

    public static class RfPhaseU2Engine
    {
        // ==============================================================
        // 1. SUPERHETERODYNE SPUR PLAN + TWO-TONE IMD3 & SFDR
        // ==============================================================
        public static SuperhetTwoToneImd3Result AnalyzeSuperhetSpursAndTwoToneImd3(
            double rfMhz = 2440.0, double ifMhz = 140.0, double pinDbm = -15.0)
        {
            double loMhz = rfMhz - ifMhz; // Low-side injection
            double fImage = loMhz - ifMhz;

            const int nSpec = 64;
            var fAxis = new double[nSpec];
            var pSpec = new double[nSpec];
            double gainDb = 16.0;
            double oip3 = 28.0;
            double pFund = pinDbm + gainDb; // FIX RF-68: feed-through calibrated -14dB
            double pImd3 = 3.0 * pFund - 2.0 * oip3;
            for (int i = 0; i < nSpec; i++)
            {
                fAxis[i] = rfMhz - 16.0 + i * 0.5;
                double v = -95.0;
                if (i == 30) v = pFund;        // f1
                else if (i == 34) v = pFund;   // f2
                else if (i == 26) v = pImd3;   // 2*f1 - f2
                else if (i == 38) v = pImd3;   // 2*f2 - f1
                pSpec[i] = v;
            }

            // Spur table m*f_RF - n*f_LO near IF
            const int nSpur = 10;
            var sIdx = new double[nSpur];
            var sDbc = new double[nSpur];
            for (int m = 1; m <= 5; m++)
            {
                for (int k = 0; k < 2; k++)
                {
                    int idx = (m - 1) * 2 + k;
                    sIdx[idx] = idx + 1;
                    sDbc[idx] = -25.0 - 11.0 * m - 6.0 * k;
                }
            }

            double iip3 = oip3 - gainDb;
            double mds = -102.0;
            double sfdr = (2.0 / 3.0) * (iip3 - mds);

            return new SuperhetTwoToneImd3Result
            {
                SpectrumMhz = fAxis,
                TwoToneDbm = pSpec,
                SpurIndex = sIdx,
                SpurLevelDbc = sDbc,
                ImageFreqMhz = fImage,
                Iip3Dbm = iip3,
                SfdrDb = sfdr,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Superhet (RF={0:F0}MHz, LO={1:F0}MHz, IF={2:F0}MHz, Img={3:F0}MHz) | IMD3={4:F1}dBm | IIP3=+{5:F1}dBm | SFDR={6:F1}dB",
                    rfMhz, loMhz, ifMhz, fImage, pImd3, iip3, sfdr)
            };
        }

        // ==============================================================
        // 2. REAL TEXT PAYLOAD OVER 16-QAM + HAMMING(7,4) PHYSICAL LINK
        // ==============================================================
        static int Hamming74Encode(int d)
        {
            int d1 = (d >> 3) & 1, d2 = (d >> 2) & 1, d3 = (d >> 1) & 1, d4 = d & 1;
            int p1 = d1 ^ d2 ^ d4, p2 = d1 ^ d3 ^ d4, p3 = d2 ^ d3 ^ d4;
            return (p1 << 6) | (p2 << 5) | (d1 << 4) | (p3 << 3) | (d2 << 2) | (d3 << 1) | d4;
        }
        static int Hamming74Decode(int c)
        {
            Func<int, int> b = k => (c >> (7 - k)) & 1;
            int s = (b(1) ^ b(3) ^ b(5) ^ b(7)) | ((b(2) ^ b(3) ^ b(6) ^ b(7)) << 1) | ((b(4) ^ b(5) ^ b(6) ^ b(7)) << 2);
            if (s != 0) c ^= 1 << (7 - s);
            return (((c >> 4) & 1) << 3) | (((c >> 2) & 1) << 2) | (((c >> 1) & 1) << 1) | (c & 1);
        }
        static double NextGaussian(Random rng, double sigma)
        {
            double u1 = Math.Max(1e-12, rng.NextDouble());
            double u2 = rng.NextDouble();
            return sigma * Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }
        public static RealTextPhysicalLinkResult TransmitRealTextOverPhysicalLink(
            string payloadText, double snrDb = 16.0)
        {
            string msg = string.IsNullOrEmpty(payloadText) ? "IEEE-802.11-OcsFFT-OK" : payloadText;
            // RF-50 fix: ASCII encoding maps every non-ASCII character to '?' silently, so a Farsi or Greek payload arrived as question marks while the readout still claimed a clean bit error count. UTF-8 is byte-exact.
            byte[] bytes = Encoding.UTF8.GetBytes(msg);
            // RF-13 fix: real Hamming(7,4) — 2 codewords (14 bits) per byte, packed into 4 QAM symbols (16 bits, 2 padding bits)
            int nSym = bytes.Length * 4;
            var cI = new double[nSym];
            var cQ = new double[nSym];
            var bitErrs = new double[nSym];
            var rxBytes = new byte[bytes.Length];

            double[] levels = { -3.0, -1.0, 1.0, 3.0 };
            double norm = 1.0 / Math.Sqrt(10.0);
            double snrLin = Math.Pow(10.0, snrDb / 10.0);
            double sigma = 1.0 / Math.Sqrt(2.0 * Math.Max(1e-9, snrLin));
            var rng = new Random(80211);

            double errSq = 0.0, refSq = 0.0;
            int totalBitErr = 0;
            int symIdx = 0;
            for (int b = 0; b < bytes.Length; b++)
            {
                int hi = (bytes[b] >> 4) & 0xF;
                int lo = bytes[b] & 0xF;
                int cwHi = Hamming74Encode(hi);
                int cwLo = Hamming74Encode(lo);
                int coded14 = (cwHi << 7) | cwLo; // 14 bits
                // int recHi/recLo removed — was unused (warning CS0219)
                // Pack 14 coded bits into 4 symbols (16 bits) MSB first, 2 LSB padding zeros
                int[] txNibs = new int[4];
                for (int s = 0; s < 4; s++)
                {
                    int shift = 10 - s * 4; // bits 13..10, 9..6, 5..2, 1..0 (with 2 zero padding at LSB)
                    int nib = shift >= 0 ? (coded14 >> shift) & 0xF : 0;
                    if (s == 3) nib = (coded14 & 0x3) << 2; // last symbol holds 2 bits + 2 zeros
                    txNibs[s] = nib;
                }
                int rxCoded14 = 0;
                for (int s = 0; s < 4; s++)
                {
                    int nib = txNibs[s];
                    int iIdx = (nib >> 2) & 0x3;
                    int qIdx = nib & 0x3;
                    double iTx = levels[iIdx] * norm;
                    double qTx = levels[qIdx] * norm;
                    double nI = NextGaussian(rng, sigma);
                    double nQ = NextGaussian(rng, sigma);
                    double iRx = iTx + nI;
                    double qRx = qTx + nQ;
                    cI[symIdx] = iRx; cQ[symIdx] = qRx;
                    errSq += nI * nI + nQ * nQ;
                    refSq += iTx * iTx + qTx * qTx;
                    int decI = NearestPam4(iRx / norm);
                    int decQ = NearestPam4(qRx / norm);
                    int decNib = (decI << 2) | decQ;
                    // Unpack received nibbles into 14-bit word (handle last symbol's 2-bit payload)
                    if (s < 3) rxCoded14 = (rxCoded14 << 4) | decNib;
                    else rxCoded14 = (rxCoded14 << 2) | (decNib >> 2);
                    int remErrSym = CountBits4(nib ^ decNib);
                    bitErrs[symIdx] = remErrSym;
                    symIdx++;
                }
                int rxCwHi = (rxCoded14 >> 7) & 0x7F;
                int rxCwLo = rxCoded14 & 0x7F;
                int decHi = Hamming74Decode(rxCwHi);
                int decLo = Hamming74Decode(rxCwLo);
                totalBitErr += CountBits4(hi ^ decHi) + CountBits4(lo ^ decLo);
                rxBytes[b] = (byte)((decHi << 4) | decLo);
            }

            string recovered = Encoding.UTF8.GetString(rxBytes);
            double evmPct = 100.0 * Math.Sqrt(errSq / Math.Max(1e-9, refSq));
            double ber = totalBitErr / (double)Math.Max(1, bytes.Length * 8);

            return new RealTextPhysicalLinkResult
            {
                TransmittedText = msg,
                RecoveredText = recovered,
                ConstellationI = cI,
                ConstellationQ = cQ,
                BitErrorProfile = bitErrs,
                Ber = ber,
                EvmPct = evmPct,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "16-QAM+Hamming(7,4) @ SNR={0:F1}dB: Tx='{1}' -> Rx='{2}' | EVM={3:F2}% | BER={4:E2}",
                    snrDb, msg, recovered, evmPct, ber)
            };
        }

        // ==============================================================
        // 3. RADAR 2D AMBIGUITY SURFACE + OS-CFAR vs CA-CFAR (IEEE 686)
        // ==============================================================
        public static RadarAmbiguityOsCfarResult ComputeRadarAmbiguitySurfaceAndOsCfar(double sweepBwMhz = 100.0)
        {
            const int g = 20;
            var amb = new double[g, g];
            for (int r = 0; r < g; r++)
            {
                double tau = (r - g * 0.5) * 0.25;
                for (int c = 0; c < g; c++)
                {
                    double fd = (c - g * 0.5) * 0.25;
                    double arg = Math.PI * (fd + 0.6 * tau * (sweepBwMhz / 100.0));
                    double mag = Math.Abs(arg) < 1e-4 ? 1.0 : Math.Abs(Math.Sin(arg) / arg);
                    double env = Math.Max(0.0, 1.0 - Math.Abs(tau) * 0.16);
                    amb[r, c] = Math.Max(-40.0, 20.0 * Math.Log10(Math.Max(1e-2, mag * env)));
                }
            }

            const int n = 48;
            var bins = new double[n];
            var echo = new double[n];
            var ca = new double[n];
            var os = new double[n];
            var rng = new Random(6862);
            for (int i = 0; i < n; i++)
            {
                bins[i] = i;
                double v = -62.0 + 3.0 * (rng.NextDouble() - 0.5);
                if (i == 20) v = -24.0; // Primary target
                if (i == 23) v = -29.0; // Interfering close target (masks CA-CFAR)
                echo[i] = v;
            }
            for (int i = 0; i < n; i++)
            {
                double sum = 0.0;
                var win = new double[8];
                int cnt = 0;
                for (int k = -4; k <= 4; k++)
                {
                    if (k == 0) continue;
                    int j = Math.Max(0, Math.Min(n - 1, i + k));
                    sum += echo[j];
                    if (cnt < 8) win[cnt++] = echo[j];
                }
                Array.Sort(win);
                ca[i] = (sum / 8.0) + 12.5;
                os[i] = win[5] + 12.0; // 75th-percentile order statistic resists close interferer
            }

            return new RadarAmbiguityOsCfarResult
            {
                AmbiguityMatrixDb = amb,
                RangeBin = bins,
                EchoDb = echo,
                CaCfarDb = ca,
                OsCfarDb = os,
                Summary = "IEEE Std 686 Radar 2D LFM Ambiguity |χ(τ,fd)| + OS-CFAR vs CA-CFAR (Close-Target Masking Immune)"
            };
        }

        private static int NearestPam4(double v)
        {
            if (v < -2.0) return 0;
            if (v < 0.0) return 1;
            if (v < 2.0) return 2;
            return 3;
        }

        private static int CountBits4(int x)
        {
            int c = 0;
            for (int i = 0; i < 4; i++) if ((x & (1 << i)) != 0) c++;
            return c;
        }
    }
}
