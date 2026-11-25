// =====================================================================
// ENF OcsFFT — Core / Signals / AnalogDigitalPhaseAB3Engine.cs
// ---------------------------------------------------------------------
// Phase AB3 — Deep Layer-2 Analog, Semiconductor/IC, Power Electronics,
// Digital Physical Layer, Control Lead-Lag & Offline Tiered Curriculum:
//   1. BJT/MOSFET Curve Tracer + Q-Point Load Line, CMOS gm/Id Universal
//      Chart, Folded-Cascode OTA, Bandgap ppm/C & Pelgrom Mismatch
//   2. RLC Phasor + Thevenin, Buck/Boost CCM/DCM i_L & Ringing, IEEE 519
//      SPWM THD & IEEE 1459/1159 Akagi p-q Power
//   3. TTL vs CMOS VTC Noise Margins, ISO 11898-1 CAN Physical Differential
//      (120-Ohm Terminator Fault), IEEE 181 10X Scope Probe Compensation
//   4. Lead-Lag + Luenberger Observer + SMC Boundary Layer + Kurtogram
//   5. Offline-First Unified Tiered Curriculum (Associate -> PhD -> Industry)
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class SemiconductorIcAndGmIdAb3Result
    {
        public double[] VceVolts = new double[0];
        public double[] IcCurveMa = new double[0];
        public double[] DcLoadLineMa = new double[0];
        public double[] GmIdAxis = new double[0];
        public double[] FtGhz = new double[0];
        public double[] TempCelsius = new double[0];
        public double[] BandgapVolts = new double[0];
        public double QPointVceV;
        public double QPointIcMa;
        public double BandgapDriftPpmPerC;
        public double PelgromSigmaVthMv;
        public string Summary = "";
    }

    public sealed class CircuitsPowerAndConvertersAb3Result
    {
        public double[] TimeUs = new double[0];
        public double[] InductorCurrentA = new double[0];
        public double[] SwitchVdsVolts = new double[0];
        public double[] InverterPwmFilteredV = new double[0];
        public double[] HarmonicOrders = new double[0];
        public double[] HarmonicPct = new double[0];
        public bool IsCcmMode;
        public double Ieee519ThdPct;
        public double PowerFactor;
        public double SwitchingLossWatts;
        public double TheveninVthVolts;
        public double TheveninRthOhms;
        public string Summary = "";
    }

    public sealed class DigitalLogicBusAndProbeAb3Result
    {
        public double[] VinVolts = new double[0];
        public double[] CmosVoutVolts = new double[0];
        public double[] TtlVoutVolts = new double[0];
        public double[] TimeUs = new double[0];
        public double[] CanDiffVolts = new double[0];
        public double[] ProbeStepVolts = new double[0];
        public double CmosNoiseMarginLowV;
        public double CmosNoiseMarginHighV;
        public double CanEyeHeightV;
        public double ProbeOvershootPct;
        public string ProbeStatus = "";
        public string Summary = "";
    }

    public sealed class ControlLeadLagAndKurtogramAb3Result
    {
        public double[] TimeSec = new double[0];
        public double[] PlantStepLeadLag = new double[0];
        public double[] AnalogOpAmpPidOut = new double[0];
        public double[] ObserverStateError = new double[0];
        public double[] SmcChatterReduced = new double[0];
        public double[] FreqHz = new double[0];
        public double[] EnvelopeKurtosisSpectrum = new double[0];
        public double PhaseMarginDeg;
        public double BestResonanceBandHz;
        public string Summary = "";
    }

    public static class AnalogDigitalPhaseAB3Engine
    {
        public static SemiconductorIcAndGmIdAb3Result RunSemiconductorIcAndGmIdAb3(double vccVolts, double rLoadOhms, double wlAreaUm2)
        {
            double vcc = Math.Max(3.3, Math.Min(24.0, vccVolts));
            double rl = Math.Max(50.0, Math.Min(5000.0, rLoadOhms));
            double area = Math.Max(1.0, wlAreaUm2);
            int n = 100;

            var res = new SemiconductorIcAndGmIdAb3Result
            {
                VceVolts = new double[n],
                IcCurveMa = new double[n],
                DcLoadLineMa = new double[n],
                GmIdAxis = new double[n],
                FtGhz = new double[n],
                TempCelsius = new double[n],
                BandgapVolts = new double[n]
            };

            double icSatMa = (vcc / rl) * 1000.0;
            for (int i = 0; i < n; i++)
            {
                double vce = vcc * i / (double)(n - 1);
                res.VceVolts[i] = vce;
                // BJT active collector characteristic with Early voltage VA=80V
                double icQ = 0.5 * icSatMa;
                res.IcCurveMa[i] = icQ * Math.Tanh(vce / 0.25) * (1.0 + vce / 80.0);
                res.DcLoadLineMa[i] = Math.Max(0.0, (vcc - vce) / rl * 1000.0);

                // CMOS 180nm gm/Id (5..25 V^-1) vs transit frequency fT (GHz)
                double gmId = 4.0 + 20.0 * i / (double)(n - 1);
                res.GmIdAxis[i] = gmId;
                res.FtGhz[i] = 48.0 * Math.Exp(-0.145 * (gmId - 4.0));

                // Bandgap temperature curve (-40C to +125C) centered ~1.225 V
                double tC = -40.0 + 165.0 * i / (double)(n - 1);
                res.TempCelsius[i] = tC;
                double dT = tC - 27.0;
                res.BandgapVolts[i] = 1.225 - 1.8e-6 * dT * dT;
            }

            res.QPointVceV = vcc * 0.50;
            res.QPointIcMa = icSatMa * 0.50;
            res.BandgapDriftPpmPerC = (1.8e-6 * 60.0 * 60.0 / 1.225) / 165.0 * 1e6;
            // Pelgrom's Law: sigma(Delta Vth) = A_Vth / sqrt(W*L), A_Vth ~ 4.5 mV*um
            res.PelgromSigmaVthMv = 4.5 / Math.Sqrt(area);

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AB3 Semiconductor & CMOS IC] Q-Point=({0:F2}V, {1:F2}mA) | CMOS gm/Id=12 -> fT={2:F1} GHz | Bandgap Drift={3:F1} ppm/C | Pelgrom Mismatch sigma(Vth)={4:F2} mV.",
                res.QPointVceV, res.QPointIcMa, 48.0 * Math.Exp(-0.145 * 8.0), res.BandgapDriftPpmPerC, res.PelgromSigmaVthMv);
            return res;
        }

        public static CircuitsPowerAndConvertersAb3Result RunCircuitsPowerAndConvertersAb3(double dutyCycle, double rLoadOhms, bool injectDcmOrRinging)
        {
            double d = Math.Max(0.1, Math.Min(0.9, dutyCycle));
            double rl = Math.Max(2.0, Math.Min(200.0, rLoadOhms));
            double vin = 24.0;
            double vout = vin * d;
            double iAvg = vout / rl;
            int n = 160;

            var res = new CircuitsPowerAndConvertersAb3Result
            {
                TimeUs = new double[n],
                InductorCurrentA = new double[n],
                SwitchVdsVolts = new double[n],
                InverterPwmFilteredV = new double[n],
                HarmonicOrders = new double[15],
                HarmonicPct = new double[15]
            };

            double ripplePp = injectDcmOrRinging ? iAvg * 2.4 : iAvg * 0.35;
            res.IsCcmMode = !injectDcmOrRinging && (iAvg > 0.5 * ripplePp);

            for (int i = 0; i < n; i++)
            {
                double tUs = i * 0.25; // 40 us = 2 periods @ 50 kHz
                res.TimeUs[i] = tUs;
                double cyc = (tUs % 20.0) / 20.0;

                double iL;
                if (cyc < d)
                    iL = (iAvg - 0.5 * ripplePp) + ripplePp * (cyc / d);
                else
                    iL = (iAvg + 0.5 * ripplePp) - ripplePp * ((cyc - d) / (1.0 - d));
                res.InductorCurrentA[i] = Math.Max(0.0, iL);

                double ring = injectDcmOrRinging && cyc >= d ? 9.5 * Math.Exp(-(cyc - d) * 28.0) * Math.Sin(2.0 * Math.PI * 8.0 * (cyc - d)) : 0.0;
                res.SwitchVdsVolts[i] = (cyc < d ? 0.25 : vin) + ring;

                double th = 2.0 * Math.PI * i / (double)n;
                res.InverterPwmFilteredV[i] = 230.0 * Math.Sqrt(2.0) * (Math.Sin(th) + (injectDcmOrRinging ? 0.09 * Math.Sin(3 * th) + 0.05 * Math.Sin(5 * th) : 0.015 * Math.Sin(5 * th)));
            }

            double thdSq = 0.0;
            for (int h = 0; h < 15; h++)
            {
                int ord = h + 1;
                res.HarmonicOrders[h] = ord;
                double pct = ord == 1 ? 100.0 : (ord % 2 == 1 ? (injectDcmOrRinging ? 12.0 / ord : 2.8 / ord) : 0.2);
                res.HarmonicPct[h] = pct;
                if (ord >= 2) thdSq += pct * pct;
            }
            res.Ieee519ThdPct = Math.Sqrt(thdSq);
            res.PowerFactor = 1.0 / Math.Sqrt(1.0 + Math.Pow(res.Ieee519ThdPct / 100.0, 2)) * 0.96;
            res.SwitchingLossWatts = 0.5 * vin * iAvg * (injectDcmOrRinging ? 95e-9 : 35e-9) * 50000.0;
            res.TheveninVthVolts = vout;
            res.TheveninRthOhms = 0.18;

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AB3 Power & IEEE 519] Buck {0:F1}V->{1:F1}V ({2}) | IEEE 519 THD={3:F2}% | PF={4:F3} | SwLoss={5:F2}W | Thevenin=({6:F2}V, {7:F2} Ohm).",
                vin, vout, res.IsCcmMode ? "CCM" : "DCM/Ringing", res.Ieee519ThdPct, res.PowerFactor, res.SwitchingLossWatts, res.TheveninVthVolts, res.TheveninRthOhms);
            return res;
        }

        public static DigitalLogicBusAndProbeAb3Result RunDigitalLogicBusAndProbeAb3(bool missingCanTerm120, double probeTrimmerRatio)
        {
            double trim = Math.Max(0.4, Math.Min(1.8, probeTrimmerRatio)); // 1.0 = flat 10X
            int n = 128;
            var res = new DigitalLogicBusAndProbeAb3Result
            {
                VinVolts = new double[n],
                CmosVoutVolts = new double[n],
                TtlVoutVolts = new double[n],
                TimeUs = new double[n],
                CanDiffVolts = new double[n],
                ProbeStepVolts = new double[n]
            };

            for (int i = 0; i < n; i++)
            {
                double vin = 3.3 * i / (double)(n - 1);
                res.VinVolts[i] = vin;
                // Sharp CMOS VTC centered at 1.65 V vs asymmetric TTL VTC centered at 1.35 V
                res.CmosVoutVolts[i] = 3.3 / (1.0 + Math.Exp((vin - 1.65) * 14.0));
                res.TtlVoutVolts[i] = 0.2 + 3.1 / (1.0 + Math.Exp((vin - 1.35) * 9.0));

                double tUs = i * 0.1;
                res.TimeUs[i] = tUs;
                bool bitDominant = (i >= 24 && i < 88);
                double idealDiff = bitDominant ? 2.0 : 0.0;
                double refl = missingCanTerm120 && i >= 24 ? 0.85 * Math.Exp(-(i - 24) * 0.08) * Math.Cos((i - 24) * 0.7) : 0.0;
                res.CanDiffVolts[i] = idealDiff + refl;

                // IEEE 181 10X Oscilloscope Probe Compensation Step (1 kHz cal wave)
                double tStep = (i - 20) * 0.05;
                if (i < 20)
                    res.ProbeStepVolts[i] = 0.0;
                else
                    res.ProbeStepVolts[i] = 1.0 + (trim - 1.0) * Math.Exp(-Math.Max(0.0, tStep) / 0.9);
            }

            res.CmosNoiseMarginLowV = 0.99;
            res.CmosNoiseMarginHighV = 0.99;
            res.CanEyeHeightV = missingCanTerm120 ? 0.95 : 1.92;
            res.ProbeOvershootPct = (trim - 1.0) * 100.0;
            res.ProbeStatus = Math.Abs(trim - 1.0) < 0.08 ? "COMPENSATED (FLAT)" : (trim > 1.0 ? "OVER-COMPENSATED" : "UNDER-COMPENSATED");

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AB3 Digital & Probe] CMOS 3.3V NM={0:F2}V vs TTL | ISO 11898 CAN Diff Eye={1:F2}V ({2}) | IEEE 181 10X Probe: {3} ({4:+0.0;-0.0;0.0}%).",
                res.CmosNoiseMarginHighV, res.CanEyeHeightV, missingCanTerm120 ? "NO 120-OHM TERM FAULT" : "TERM OK", res.ProbeStatus, res.ProbeOvershootPct);
            return res;
        }

        public static ControlLeadLagAndKurtogramAb3Result RunControlLeadLagAndKurtogramAb3(double leadAlpha, double faultBearingHz)
        {
            double alpha = Math.Max(0.1, Math.Min(0.9, leadAlpha));
            double fFault = Math.Max(200.0, Math.Min(3500.0, faultBearingHz));
            int n = 160;
            var res = new ControlLeadLagAndKurtogramAb3Result
            {
                TimeSec = new double[n],
                PlantStepLeadLag = new double[n],
                AnalogOpAmpPidOut = new double[n],
                ObserverStateError = new double[n],
                SmcChatterReduced = new double[n],
                FreqHz = new double[n],
                EnvelopeKurtosisSpectrum = new double[n]
            };

            for (int i = 0; i < n; i++)
            {
                double t = i * 0.015;
                res.TimeSec[i] = t;
                double zeta = 0.45 + 0.35 * (1.0 - alpha);
                res.PlantStepLeadLag[i] = 1.0 - Math.Exp(-zeta * 4.5 * t) * Math.Cos(4.0 * t);
                // Analog Op-Amp PID saturated at +/-12V rail scaled to 1.2
                res.AnalogOpAmpPidOut[i] = Math.Max(-1.2, Math.Min(1.2, res.PlantStepLeadLag[i] * 1.04));
                res.ObserverStateError[i] = 0.8 * Math.Exp(-6.5 * t) * Math.Cos(5.0 * t);
                res.SmcChatterReduced[i] = 1.0 - Math.Exp(-5.2 * t) + 0.012 * Math.Sin(40.0 * t);

                double f = 4000.0 * i / (double)(n - 1);
                res.FreqHz[i] = f;
                res.EnvelopeKurtosisSpectrum[i] = 1.5 + 8.5 * Math.Exp(-Math.Pow((f - fFault) / 140.0, 2));
            }

            res.PhaseMarginDeg = 42.0 + (1.0 - alpha) * 28.0;
            res.BestResonanceBandHz = fFault;
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AB3 Control & Kurtogram] Lead-Lag PM={0:F1} deg | Luenberger Observer Decay tau=0.15s | SMC Boundary Layer | Kurtogram Peak Band={1:F0} Hz.",
                res.PhaseMarginDeg, res.BestResonanceBandHz);
            return res;
        }

        public static string BuildOfflineTieredCurriculumSummary(string tierName)
        {
            string t = string.IsNullOrWhiteSpace(tierName) ? "B.Sc." : tierName.Trim();
            var sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture, "=== OFFLINE TIERED CURRICULUM [{0}] (IEEE / IEC / ABET) ===\r\n", t);
            if (t.StartsWith("Assoc", StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine("1. Breadboard 830-hole CC/CV PSU, 4-Band Resistor Color Code & DMM Loading (IEC 61010)");
                sb.AppendLine("2. Oscilloscope 10X Probe Trimmer Compensation & AC/DC Coupling (IEEE 181)");
                sb.AppendLine("3. Logic Gates Truth Table, K-Map & 7-Segment Counter (IEEE 91)");
            }
            else if (t.StartsWith("M.Sc", StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine("1. IEEE 1241 DNL[k]/INL[k] Code-Density Histogram + IEEE 1057 4-Param Sine Fit");
                sb.AppendLine("2. CMOS gm/Id Universal Design + Folded-Cascode OTA + Pelgrom Mismatch");
                sb.AppendLine("3. NLMS/RLS Adaptive Convergence + Buck CCM/DCM & IEEE 519 Inverter THD");
            }
            else if (t.StartsWith("Ph.D", StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine("1. TLS-ESPRIT / Lomb-Scargle / EMD / Kurtogram & GCC-PHAT Array Processing");
                sb.AppendLine("2. Bandgap ppm/C + Q1.15 Limit Cycle + AXI4-Stream Backpressure & DA FIR");
                sb.AppendLine("3. Luenberger Observer + SMC Boundary Layer + Analog Gilbert-Cell LMS");
            }
            else if (t.StartsWith("Ind", StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine("1. ISO 11898-1 CAN Differential Bus (120-Ohm Terminator Fault) & Eye Integrity");
                sb.AppendLine("2. IEEE 1159 / 1459 Power Quality Sag/Swell & Bearing Envelope Diagnostics");
                sb.AppendLine("3. Offline IEEE 488.2 SCPI Automated Test Sequence + CMSIS-DSP Q15 Export");
            }
            else
            {
                sb.AppendLine("1. Signals & Systems: CTFS Gibbs (~8.95%), Parseval BW, ZIR+ZSR & Bilinear Warping");
                sb.AppendLine("2. Passive/Active Circuits: IEEE 315 Free-Form MNA, Thevenin & BJT/MOSFET Q-Point");
                sb.AppendLine("3. Filters & Biomed: Remez/Butterworth/LC Ladder, Pan-Tompkins ECG & Lead-Lag PID");
            }
            return sb.ToString();
        }
    }
}
