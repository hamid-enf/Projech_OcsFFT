// =====================================================================
// ENF OcsFFT — Core / Signals / OnlineUnifiedWorkbenchEngine.cs
// ---------------------------------------------------------------------
// Package H — Cross-Layer End-to-End Mixed-Signal Twin, K-12/Diploma
//             Virtual Breadboard & Embedded Web Lab HTML5 Client:
//   1. End-to-End DSP Chain: Analog AFE (GBP/Noise) -> AAF -> IEEE 1241 ADC
//      -> FIR Filter -> ZOH DAC -> Analog Actuator
//   2. K-12 / Associate Guided Virtual Breadboard & Multimeter Lab
//   3. Standalone Responsive HTML5 + JS Web Lab Client (served by
//      Ieee1876HttpGateway over HTTP on loopback for any browser)
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public enum BreadboardCircuitPreset
    {
        LedCurrentLimiter = 0,
        VoltageDivider = 1,
        RcChargeTiming = 2,
        UnityGainBuffer = 3
    }

    public sealed class EndToEndDspChainResult
    {
        public double[] TimeSec = new double[0];
        public double[] AfeNoisySignalV = new double[0];
        public double[] AdcQuantizedV = new double[0];
        public double[] DspFilteredV = new double[0];
        public double[] ActuatorResponseV = new double[0];
        public double AfeSnrDb;
        public double AdcEffectiveEnob;
        public double PostDspSnrDb;
        public string Summary = "";
    }

    public sealed class BreadboardWorkshopResult
    {
        public BreadboardCircuitPreset Preset;
        public double SupplyVolts;
        public double NodeVoltageV;
        public double BranchCurrentMa;
        public double PowerDissipatedMw;
        public double[] ProbeTimeSec = new double[0];
        public double[] ProbeScopeV = new double[0];
        public string WiringGuide = "";
        public string Summary = "";
    }

    public static class OnlineUnifiedWorkbenchEngine
    {
        // ==============================================================
        // 1. END-TO-END MIXED-SIGNAL CHAIN (AFE -> ADC -> DSP -> DAC -> ACTUATOR)
        // ==============================================================
        public static EndToEndDspChainResult RunEndToEndDspChain(
            double signalFreqHz = 250.0,
            int adcBits = 10,
            double afeNoiseRmsV = 0.045)
        {
            const double fs = 10000.0;
            const int n = 256;
            int bits = Math.Max(4, Math.Min(16, adcBits));
            double lsb = 3.3 / ((1 << bits) - 1);
            var rng = new Random(1876);

            var tVec = new double[n];
            var clean = new double[n];
            var afe = new double[n];
            var adc = new double[n];
            var dsp = new double[n];
            var act = new double[n];

            // 25-tap Hamming lowpass FIR at fc = 1000 Hz (fs = 10 kHz), linear-phase group delay = 12 samples
            const int nTaps = 25;
            const int grpDelay = (nTaps - 1) / 2;
            double[] fir = new double[nTaps];
            double fSum = 0.0;
            for (int m = 0; m < nTaps; m++)
            {
                double x = m - (double)grpDelay;
                double w = 0.54 - 0.46 * Math.Cos(2.0 * Math.PI * m / (nTaps - 1));
                fir[m] = w * (Math.Abs(x) < 1e-9 ? 0.2 : Math.Sin(0.2 * Math.PI * x) / (Math.PI * x));
                fSum += fir[m];
            }
            for (int m = 0; m < nTaps; m++) fir[m] /= fSum;

            double actState = 0.0;
            for (int k = 0; k < n; k++)
            {
                double t = k / fs;
                tVec[k] = t;
                double s = 1.65 + 1.1 * Math.Sin(2.0 * Math.PI * signalFreqHz * t);
                clean[k] = s;
                // AFE adds thermal noise + 2.4 kHz interferer before AAF
                double vAfe = s + afeNoiseRmsV * NextGaussian(rng) + 0.22 * Math.Sin(2.0 * Math.PI * 2400.0 * t);
                afe[k] = vAfe;

                // IEEE 1241 Quantizer + aperture jitter
                double clamped = Math.Max(0.0, Math.Min(3.3, vAfe));
                adc[k] = Math.Round(clamped / lsb) * lsb;

                // Digital FIR filter
                double yDsp = 0.0;
                for (int m = 0; m < nTaps; m++)
                {
                    int idx = Math.Max(0, k - m);
                    yDsp += fir[m] * adc[idx];
                }
                dsp[k] = yDsp;

                // ZOH DAC -> Analog Actuator 1st-order RC/Motor lag (tau = 0.35 ms)
                actState += (yDsp - actState) * (1.0 / (fs * 0.00035 + 1.0));
                act[k] = actState;
            }

            double snrAfe = ComputeSnr(clean, afe, 0, 0);
            double snrDsp = ComputeSnr(clean, dsp, grpDelay, nTaps);
            double effEnob = (snrDsp - 1.76) / 6.02;

            return new EndToEndDspChainResult
            {
                TimeSec = tVec,
                AfeNoisySignalV = afe,
                AdcQuantizedV = adc,
                DspFilteredV = dsp,
                ActuatorResponseV = act,
                AfeSnrDb = snrAfe,
                AdcEffectiveEnob = effEnob,
                PostDspSnrDb = snrDsp,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "End-to-End Chain (AFE->{0}b ADC->FIR->DAC->Actuator): AFE SNR={1:F1} dB -> Post-DSP SNR={2:F1} dB (Eff ENOB={3:F1} bits)",
                    bits, snrAfe, snrDsp, effEnob)
            };
        }

        // ==============================================================
        // 2. K-12 / DIPLOMA GUIDED VIRTUAL BREADBOARD & MULTIMETER
        // ==============================================================
        public static BreadboardWorkshopResult RunBreadboardWorkshop(
            BreadboardCircuitPreset preset, double supplyV = 5.0, double r1Ohms = 330.0, double r2OrCap = 1000.0)
        {
            double vs = Math.Max(1.0, Math.Min(24.0, supplyV));
            double r1 = Math.Max(10.0, r1Ohms);
            const int n = 80;
            var tVec = new double[n];
            var vScope = new double[n];
            double vNode = vs, iMa = 0.0, pMw = 0.0;
            string wiring;

            if (preset == BreadboardCircuitPreset.LedCurrentLimiter)
            {
                const double vfLed = 2.05;
                vNode = Math.Min(vs, vfLed);
                iMa = Math.Max(0.0, (vs - vfLed) / r1) * 1000.0;
                pMw = (vs - vfLed) * (iMa / 1000.0) * 1000.0;
                for (int i = 0; i < n; i++) { tVec[i] = i * 0.001; vScope[i] = i < 10 ? 0.0 : vNode; }
                wiring = "Row A(+Vs) -> R1(" + r1.ToString("F0", CultureInfo.InvariantCulture) + "Ω) -> Node B(Anode) -> LED -> GND";
            }
            else if (preset == BreadboardCircuitPreset.VoltageDivider)
            {
                double r2 = Math.Max(10.0, r2OrCap);
                vNode = vs * r2 / (r1 + r2);
                iMa = (vs / (r1 + r2)) * 1000.0;
                pMw = vs * (iMa / 1000.0) * 1000.0;
                for (int i = 0; i < n; i++) { tVec[i] = i * 0.001; vScope[i] = vNode; }
                wiring = "Row A(+Vs) -> R1 -> Node B(Vout) -> R2(" + r2.ToString("F0", CultureInfo.InvariantCulture) + "Ω) -> GND";
            }
            else if (preset == BreadboardCircuitPreset.RcChargeTiming)
            {
                double cF = Math.Max(1e-9, Math.Min(1e-2, r2OrCap > 1.0 ? r2OrCap * 1e-6 : r2OrCap));
                double tau = r1 * cF;
                for (int i = 0; i < n; i++)
                {
                    double t = i * (5.0 * tau / n);
                    tVec[i] = t;
                    vScope[i] = vs * (1.0 - Math.Exp(-t / Math.Max(1e-9, tau)));
                }
                vNode = vScope[n - 1];
                iMa = (vs / r1) * 1000.0;
                pMw = 0.5 * cF * vs * vs * 1000.0;
                wiring = "Row A(Square 0..Vs) -> R1 -> Node B(Probe) -> Cap -> GND (tau=" + (tau * 1000.0).ToString("F2", CultureInfo.InvariantCulture) + " ms)";
            }
            else
            {
                vNode = vs;
                iMa = 0.001; // Op-Amp input bias ~ uA
                pMw = vs * 0.002;
                for (int i = 0; i < n; i++) { tVec[i] = i * 0.001; vScope[i] = vs * Math.Sin(2.0 * Math.PI * 50.0 * tVec[i]); }
                wiring = "Pin3(+In) <- Vin | Pin2(-In) <-> Pin6(Out) Unity Buffer";
            }

            return new BreadboardWorkshopResult
            {
                Preset = preset,
                SupplyVolts = vs,
                NodeVoltageV = vNode,
                BranchCurrentMa = iMa,
                PowerDissipatedMw = pMw,
                ProbeTimeSec = tVec,
                ProbeScopeV = vScope,
                WiringGuide = wiring,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Breadboard [{0}] DMM: Vnode={1:F2}V, I={2:F2}mA, P={3:F1}mW | {4}",
                    preset, vNode, iMa, pMw, wiring)
            };
        }

        // ==============================================================
        // 3. EMBEDDED HTML5 + JS WEB LAB CLIENT FOR IEEE 1876 GATEWAY
        // ==============================================================
        public static string BuildEmbeddedWebLabHtml(int port)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html>");
            sb.AppendLine("<html lang=\"en\"><head><meta charset=\"utf-8\"/>");
            sb.AppendLine("<title>ENF Instrument Studio — IEEE 1876 Online Engineering Lab</title>");
            sb.AppendLine("<style>body{font-family:Segoe UI,Arial,sans-serif;background:#0e1520;color:#e6edf5;margin:24px;}");
            sb.AppendLine(".card{background:#162032;border:1px solid #2b3d57;border-radius:8px;padding:16px;margin-bottom:14px;}");
            sb.AppendLine("button{background:#2d8cff;color:#fff;border:none;padding:8px 14px;border-radius:4px;cursor:pointer;margin-right:6px;}");
            sb.AppendLine("input,select{background:#0e1520;color:#fff;border:1px solid #3c5476;padding:6px;border-radius:4px;}</style></head>");
            sb.AppendLine("<body><h2>ENF Instrument Studio — IEEE Std 1876-2019 Online Digital &amp; Analog Lab</h2>");
            sb.AppendLine("<div class=\"card\">Student ID: <input id=\"sid\" value=\"student_01\"/> ");
            sb.AppendLine("<button onclick=\"callRpc('lab.ping')\">Ping Lab</button>");
            sb.AppendLine("<button onclick=\"callRpc('exp.run_seeded')\">Seeded Experiment</button>");
            sb.AppendLine("<button onclick=\"callRpc('end2end.run')\">Run End-to-End DSP/RF/Robotics</button>");
            sb.AppendLine("<button onclick=\"callRpc('hw.reserve')\">Reserve STM32 HIL</button></div>");
            sb.AppendLine("<pre id=\"out\" class=\"card\">Ready on loopback port " + port.ToString(CultureInfo.InvariantCulture) + "</pre>");
            sb.AppendLine("<script>async function callRpc(m){const r=await fetch('/rpc',{method:'POST',headers:{'Content-Type':'application/json'},");
            sb.AppendLine("body:JSON.stringify({jsonrpc:'2.0',method:m,studentId:document.getElementById('sid').value})});");
            sb.AppendLine("document.getElementById('out').textContent=JSON.stringify(await r.json(),null,2);}</script></body></html>");
            return sb.ToString();
        }

        private static double ComputeSnr(double[] clean, double[] test, int delaySamples, int startOffset)
        {
            double s = 0.0, e = 0.0;
            int iEnd = clean.Length - delaySamples;
            for (int i = startOffset; i < iEnd; i++)
            {
                double ac = clean[i] - 1.65;
                double d = clean[i] - test[i + delaySamples];
                s += ac * ac; e += d * d;
            }
            return 10.0 * Math.Log10(Math.Max(1e-12, s) / Math.Max(1e-12, e));
        }

        private static double NextGaussian(Random rng)
        {
            double u1 = Math.Max(1e-12, rng.NextDouble());
            double u2 = rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }
    }
}
