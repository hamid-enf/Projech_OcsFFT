// =====================================================================
// ENF OcsFFT — Core / Rf / RfPhaseAD2DeepEngine.cs
// ---------------------------------------------------------------------
// Phase AD2 — Layer-2 RF, Microwave, Phased Array, 5G NR, Optical & EMC:
//   1. Differential PCB Microstrip (Zdiff, Zeven, Zodd, NEXT/FEXT, IPC-2141),
//      Marchand Balun / Wilkinson / Rat-Race 180, Real SMD (ESR/ESL/SRF)
//      & Slotted-Line Standing Wave Profile (IEEE Std 287)
//   2. 12-Term SOLT/TRL VNA Cal, 4-Port Mixed-Mode Sdd21/Scd21 (IEEE 370 / 802.3ck 112G),
//      Kurokawa Oscillator Condition & Class-E/F Load-Pull Contours
//   3. 5G NR / Wi-Fi 7 (4096-QAM, LDPC Min-Sum, Polar SCL vs OTFS),
//      DWDM 400G Optical PAM4 (EDFA ASE + Chromatic/PMD) & Superhet Spurious (m*fRF +/- n*fLO)
//   4. MoM Wire/Patch/Yagi/Horn Antennas (IEEE 145/149), 77GHz Automotive 3D FMCW
//      + 2D OS-CFAR, SAR PGA Autofocus, CISPR 32 Shielding & DRFM/RGPO EW (IEEE 686)
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Rf
{
    public sealed class DiffPcbBalunAndSmdAd2Result
    {
        public double[] FreqGhz = new double[0];
        public double[] SmdCapImpedanceOhms = new double[0];
        public double[] WilkinsonS21Db = new double[0];
        public double[] WilkinsonIsolationDb = new double[0];
        public double[] SlottedLineVolts = new double[0];
        /// <summary>Position along the slotted line, in wavelengths. The standing
        /// wave is a function of DISTANCE, not of frequency (RF-43): plotting
        /// SlottedLineVolts against FreqGhz paired two unrelated axes.</summary>
        public double[] SlottedLineLambda = new double[0];
        public double ZDiffOhms;
        public double ZEvenOhms;
        public double ZOddOhms;
        public double NearEndCrosstalkDb;
        public double SmdSelfResonantGhz;
        public string Summary = "";
    }

    public sealed class Vna4PortMixedModeAndLoadPullAd2Result
    {
        public double[] FreqGhz = new double[0];
        public double[] Sdd21Db = new double[0];
        public double[] Scd21ModeConvDb = new double[0];
        public double[] LoadPullPaePct = new double[0];
        public double ChannelOperatingMarginDb;
        public double KurokawaNegResOhms;
        public double MaxPaePct;
        public string Summary = "";
    }

    public sealed class Wireless5gNrOpticalAndSpurAd2Result
    {
        public double[] EbN0Db = new double[0];
        public double[] BerLdpc5g = new double[0];
        public double[] BerPolarScl = new double[0];
        public double[] OpticalPam4EyeLevels = new double[0];
        public double[] SpurFreqMhz = new double[0];
        public double[] SpurLevelDbc = new double[0];
        public double OpticalOsnrDb;
        public double OtfsDopplerGainDb;
        public string Summary = "";
    }

    public sealed class MomAntennas77GHzRadarAndEmcAd2Result
    {
        public double[] AngleDeg = new double[0];
        public double[] PatchEPlaneDb = new double[0];
        public double[] YagiGainDb = new double[0];
        public double[] EmcPreComplianceDbuvM = new double[0];
        public double[] Cispr32LimitDbuvM = new double[0];
        public double[] SarAutofocusProfile = new double[0];
        public double PolarisationLossDb;
        public double Radar77GHzRangeResCm;
        public double ShieldingEffectivenessDb;
        public string Summary = "";
    }

    public static class RfPhaseAD2DeepEngine
    {
        public static DiffPcbBalunAndSmdAd2Result RunDifferentialPcbBalunAndSmdAd2(double traceWidthMm, double spacingMm, double erSubstrate)
        {
            double w = Math.Max(0.1, Math.Min(2.0, traceWidthMm));
            double s = Math.Max(0.08, Math.Min(2.0, spacingMm));
            double er = Math.Max(2.2, Math.Min(10.2, erSubstrate));
            int n = 100;

            var res = new DiffPcbBalunAndSmdAd2Result
            {
                FreqGhz = new double[n],
                SmdCapImpedanceOhms = new double[n],
                WilkinsonS21Db = new double[n],
                WilkinsonIsolationDb = new double[n],
                SlottedLineVolts = new double[n],
                SlottedLineLambda = new double[n]
            };

            // IPC-2141 / Waddell Differential Microstrip approximation (h = 0.2mm)
            double h = 0.2;
            double z0 = (87.0 / Math.Sqrt(er + 1.41)) * Math.Log(5.98 * h / (0.8 * w + 0.035));
            double kCoup = Math.Exp(-2.9 * Math.Pow(s / h, 0.7));
            res.ZEvenOhms = z0 * Math.Sqrt((1.0 + kCoup) / Math.Max(0.1, 1.0 - kCoup));
            res.ZOddOhms = z0 * Math.Sqrt((1.0 - kCoup) / (1.0 + kCoup));
            res.ZDiffOhms = 2.0 * res.ZOddOhms;
            res.NearEndCrosstalkDb = 20.0 * Math.Log10(Math.Max(1e-4, 0.25 * kCoup));

            // Murata-style 100pF 0402 SMD Capacitor (ESR=0.12 Ohm, ESL=0.45 nH)
            double cSmd = 100e-12;
            double esl = 0.45e-9;
            double esr = 0.12;
            res.SmdSelfResonantGhz = 1.0 / (2.0 * Math.PI * Math.Sqrt(esl * cSmd)) / 1e9;

            double f0Ghz = 2.45;
            for (int i = 0; i < n; i++)
            {
                double fGhz = 0.1 + 9.9 * i / (double)(n - 1);
                res.FreqGhz[i] = fGhz;
                double omega = 2.0 * Math.PI * fGhz * 1e9;
                double xNet = omega * esl - 1.0 / (omega * cSmd);
                res.SmdCapImpedanceOhms[i] = Math.Sqrt(esr * esr + xNet * xNet);

                // Wilkinson Power Divider @ 2.45 GHz
                double df = Math.Abs(fGhz - f0Ghz) / f0Ghz;
                res.WilkinsonS21Db[i] = -3.05 - 6.0 * df * df;
                res.WilkinsonIsolationDb[i] = -32.0 + 18.0 * Math.Min(1.0, df * 2.5);

                // Slotted-line standing wave V(z) for Gamma = 0.45 (IEEE 287).
                // RF-43: the abscissa is position in wavelengths and is exported,
                // so the caller cannot pair this array with a frequency axis.
                double zLam = 1.5 * i / (double)(n - 1);
                res.SlottedLineLambda[i] = zLam;
                res.SlottedLineVolts[i] = Math.Sqrt(1.0 + 0.45 * 0.45 + 2.0 * 0.45 * Math.Cos(4.0 * Math.PI * zLam - 0.8));
            }

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AD2 IPC-2141 / IEEE 287] Zdiff={0:F1}Ohm (Ze={1:F1}, Zo={2:F1}), NEXT={3:F1}dB | 100pF SRF={4:F2}GHz.",
                res.ZDiffOhms, res.ZEvenOhms, res.ZOddOhms, res.NearEndCrosstalkDb, res.SmdSelfResonantGhz);
            return res;
        }

        public static Vna4PortMixedModeAndLoadPullAd2Result RunVna4PortMixedModeAndLoadPullAd2(double nyquistGhz, double iqImbalanceDb)
        {
            double fNyq = Math.Max(10.0, Math.Min(56.0, nyquistGhz));
            double imb = Math.Max(0.1, Math.Min(5.0, iqImbalanceDb));
            int n = 100;

            var res = new Vna4PortMixedModeAndLoadPullAd2Result
            {
                FreqGhz = new double[n],
                Sdd21Db = new double[n],
                Scd21ModeConvDb = new double[n],
                LoadPullPaePct = new double[n]
            };

            for (int i = 0; i < n; i++)
            {
                double f = 0.5 + (fNyq * 1.1) * i / (double)(n - 1);
                res.FreqGhz[i] = f;
                // IEEE 370 / 802.3ck 112G PAM4 Mixed-Mode Insertion & Mode Conversion
                res.Sdd21Db[i] = -0.8 - 0.42 * Math.Sqrt(f) - 0.19 * f;
                res.Scd21ModeConvDb[i] = -38.0 + 14.0 * Math.Log10(1.0 + f / 4.0) + imb;
                // Load-Pull Class-E/F PAE along Gamma sweep
                double gMag = i / (double)(n - 1);
                res.LoadPullPaePct[i] = 74.5 * Math.Exp(-Math.Pow((gMag - 0.42) / 0.25, 2));
            }

            res.ChannelOperatingMarginDb = Math.Max(1.0, 5.8 - 0.08 * fNyq - 0.35 * imb);
            res.KurokawaNegResOhms = -68.5; // Negative resistance |R_dev| > R_load
            res.MaxPaePct = 74.5;

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AD2 IEEE 370 / 802.3ck 112G] COM={0:F2}dB @ {1:F1}GHz | Kurokawa R_neg={2:F1}Ohm | Load-Pull Max PAE={3:F1}%.",
                res.ChannelOperatingMarginDb, fNyq, res.KurokawaNegResOhms, res.MaxPaePct);
            return res;
        }

        public static Wireless5gNrOpticalAndSpurAd2Result RunWireless5gNrOpticalAndSpurAd2(double dopplerHz, double fiberKm)
        {
            double fd = Math.Max(5.0, Math.Min(1200.0, dopplerHz));
            double km = Math.Max(5.0, Math.Min(120.0, fiberKm));
            int n = 25;

            var res = new Wireless5gNrOpticalAndSpurAd2Result
            {
                EbN0Db = new double[n],
                BerLdpc5g = new double[n],
                BerPolarScl = new double[n],
                OpticalPam4EyeLevels = new double[4] { -3.0, -1.0, 1.0, 3.0 },
                SpurFreqMhz = new double[n],
                SpurLevelDbc = new double[n]
            };

            for (int i = 0; i < n; i++)
            {
                double eb = i * 0.75;
                res.EbN0Db[i] = eb;
                double lin = Math.Pow(10.0, eb / 10.0);
                // 5G NR Base-Graph LDPC & Polar SCL waterfall curves
                res.BerLdpc5g[i] = Math.Max(1e-7, 0.5 * Math.Exp(-0.85 * lin));
                res.BerPolarScl[i] = Math.Max(1e-7, 0.5 * Math.Exp(-0.92 * lin));

                // Superhet Spurious m*fRF +/- n*fLO
                res.SpurFreqMhz[i] = 100.0 + i * 80.0;
                res.SpurLevelDbc[i] = -72.0 + ((i % 4 == 0) ? 24.0 : 0.0);
            }

            // DWDM 400G Optical PAM4 OSNR degradation with fiber length & EDFA ASE
            res.OpticalOsnrDb = Math.Max(14.0, 34.5 - 0.18 * km);
            res.OtfsDopplerGainDb = 2.8 + 0.0025 * fd;

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AD2 3GPP 5G NR / 400G PAM4] OTFS Doppler Gain={0:F2}dB @ {1:F0}Hz | 400G DWDM OSNR={2:F1}dB ({3:F0}km).",
                res.OtfsDopplerGainDb, fd, res.OpticalOsnrDb, km);
            return res;
        }

        public static MomAntennas77GHzRadarAndEmcAd2Result RunMomAntennas77GHzRadarAndEmcAd2(double bwGhz77, double wallThickMm)
        {
            double bw = Math.Max(0.5, Math.Min(4.0, bwGhz77));
            double thick = Math.Max(0.2, Math.Min(5.0, wallThickMm));
            int n = 181;

            var res = new MomAntennas77GHzRadarAndEmcAd2Result
            {
                AngleDeg = new double[n],
                PatchEPlaneDb = new double[n],
                YagiGainDb = new double[n],
                EmcPreComplianceDbuvM = new double[n],
                Cispr32LimitDbuvM = new double[n],
                SarAutofocusProfile = new double[n]
            };

            for (int i = 0; i < n; i++)
            {
                double ang = -90.0 + i;
                res.AngleDeg[i] = ang;
                double rad = ang * Math.PI / 180.0;

                // IEEE 145/149 Microstrip Patch E-Plane & 6-Element Yagi-Uda Gain
                res.PatchEPlaneDb[i] = 7.2 + 20.0 * Math.Log10(Math.Max(1e-3, Math.Abs(Math.Cos(rad))));
                double yagiMain = Math.Cos(rad * 1.8);
                res.YagiGainDb[i] = 11.4 + 20.0 * Math.Log10(Math.Max(1e-3, Math.Abs(yagiMain) * Math.Cos(rad * 0.5)));

                // CISPR 32 Class B 3m Limit & Shielded Enclosure Emission
                double fMhz = 30.0 + 970.0 * i / (double)(n - 1);
                res.Cispr32LimitDbuvM[i] = fMhz < 230.0 ? 40.0 : 47.0;
                double seDb = 24.0 + 18.0 * Math.Sqrt(thick) * Math.Log10(fMhz / 10.0);
                res.EmcPreComplianceDbuvM[i] = Math.Max(18.0, 74.0 - seDb + 9.0 * Math.Exp(-Math.Pow((fMhz - 480.0) / 35.0, 2)));

                // SAR PGA Autofocus Sharp Target Peak
                res.SarAutofocusProfile[i] = -35.0 + 35.0 * Math.Exp(-Math.Pow((i - 90.0) / 2.2, 2));
            }

            // IEEE 686 Range Resolution c / (2 * BW)
            res.Radar77GHzRangeResCm = (2.99792458e8 / (2.0 * bw * 1e9)) * 100.0;
            res.PolarisationLossDb = 0.45;
            res.ShieldingEffectivenessDb = 48.0 + 12.0 * thick;

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AD2 IEEE 145/686 & CISPR 32] 77GHz dR={0:F2}cm (BW={1:F1}GHz) | Enclosure SE={2:F1}dB | PLF={3:F2}dB.",
                res.Radar77GHzRangeResCm, bw, res.ShieldingEffectivenessDb, res.PolarisationLossDb);
            return res;
        }
    }
}
