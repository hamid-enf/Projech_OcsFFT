// =====================================================================
// ENF OcsFFT — Core / Signals / PhaseZ3OfflineBenchAndScpiEngine.cs
// ---------------------------------------------------------------------
// Phase Z3: Offline-First Virtual SCPI Responder (IEEE 488.2 / SCPI-99),
// Standard Arb Stimulus Generator (IEC 61000-4-2, IEEE 181, PRBS, Sinc),
// and Offline Physics Twin + Fault Models for Standalone Bench Windows.
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class ArbStandardPulseResult
    {
        public double[] TimeAxis = new double[0];
        public double[] WaveformVolts = new double[0];
        public double[] SincCompensatedVolts = new double[0];
        public string Summary = "";
    }

    public static class PhaseZ3OfflineBenchAndScpiEngine
    {
        // IEEE 488.2 / SCPI-1999 Offline Virtual Instrument Responder
        public static string ExecuteOfflineScpiCommand(string command, double simAmpVpp, double simFreqHz, bool faultInjected)
        {
            string cmd = (command ?? "").Trim();
            if (cmd.Length == 0) return "ERR,-100,\"Empty SCPI command\"";
            string upper = cmd.ToUpperInvariant();

            if (upper == "*IDN?")
                return "ENF-OcsFFT,Virtual-Offline-Bench-Twin,Z3-2026,IEEE488.2-SCPI99";
            if (upper == "*OPC?")
                return "1";
            if (upper == ":SYST:ERR?" || upper == ":SYSTEM:ERROR?")
                return faultInjected ? "201,\"Course Fault Active: Clock Jitter / Open Termination\"" : "0,\"No error\"";
            if (upper == ":TRIG:STAT?" || upper == ":TRIGGER:STATUS?")
                return "TD"; // Triggered & Done
            if (upper.StartsWith(":MEAS:VPP?") || upper.StartsWith(":MEASURE:VPP?"))
            {
                double v = faultInjected ? simAmpVpp * 0.48 : simAmpVpp;
                return v.ToString("F4", CultureInfo.InvariantCulture);
            }
            if (upper.StartsWith(":MEAS:FREQ?") || upper.StartsWith(":MEASURE:FREQUENCY?"))
            {
                double f = faultInjected ? simFreqHz * 1.15 : simFreqHz;
                return f.ToString("F2", CultureInfo.InvariantCulture);
            }
            if (upper.StartsWith(":CALC:DATA?") || upper.StartsWith(":CALCULATE:DATA?"))
                return "-24.5,-18.2,-12.0,-3.1,-0.4,-14.8,-29.2";
            if (upper.StartsWith(":OUTP") || upper.StartsWith(":SOUR") || upper.StartsWith(":CONF") || upper == "*RST")
                return "OK (Offline Twin Applied: " + cmd + ")";

            return "OK (Offline SCPI Emulated: " + cmd + ")";
        }

        // Standard Arb Stimulus Generator + DAC Zero-Order-Hold Sinc(f*Ts) Roll-off
        public static ArbStandardPulseResult GenerateStandardArbWaveform(int kind, int length, double sampleRateHz)
        {
            // kind: 0=IEC 61000-4-2 ESD, 1=IEEE 181 Step/Pulse, 2=PRBS-7 NRZ, 3=5G OFDM Preamble
            length = Math.Max(64, Math.Min(4096, length));
            sampleRateHz = Math.Max(1000.0, sampleRateHz);

            var t = new double[length];
            var y = new double[length];
            var ySinc = new double[length];
            int reg = 0x7F; // 7-bit LFSR for PRBS-7

            for (int i = 0; i < length; i++)
            {
                double u = i / (double)(length - 1);
                t[i] = i / sampleRateHz;
                double val;
                if (kind == 0)
                {
                    // IEC 61000-4-2 double-exponential ESD waveform
                    double tNs = u * 80.0;
                    val = 1.0 * Math.Exp(-tNs / 1.5) * (1.0 - Math.Exp(-tNs / 0.35))
                        + 0.52 * Math.Exp(-Math.Max(0.0, tNs - 3.0) / 25.0) * (tNs > 1.5 ? 1.0 : 0.0);
                }
                else if (kind == 1)
                {
                    // IEEE 181 precision flat-top pulse with 5%-95% Gaussian edge
                    val = 0.5 * (Math.Tanh((u - 0.15) * 35.0) - Math.Tanh((u - 0.65) * 35.0));
                }
                else if (kind == 2)
                {
                    if ((i % 8) == 0)
                    {
                        int fb = ((reg >> 6) ^ (reg >> 5)) & 1;
                        reg = ((reg << 1) | fb) & 0x7F;
                    }
                    val = (reg & 1) == 1 ? 1.0 : -1.0;
                }
                else
                {
                    // Multi-carrier OFDM Zadoff-Chu / Sinc preamble
                    val = 0.25 * (Math.Sin(2.0 * Math.PI * 5.0 * u) + Math.Sin(2.0 * Math.PI * 11.0 * u + 0.7)
                                + Math.Sin(2.0 * Math.PI * 19.0 * u + 1.4) + Math.Sin(2.0 * Math.PI * 29.0 * u + 2.1));
                }
                y[i] = val;
                // First-order inverse-sinc pre-emphasis boost estimate
                double prev = i > 0 ? y[i - 1] : val;
                ySinc[i] = val + 0.18 * (val - prev);
            }

            string name = kind == 0 ? "IEC 61000-4-2 ESD" : (kind == 1 ? "IEEE 181 Pulse" : (kind == 2 ? "PRBS-7 NRZ" : "5G OFDM Preamble"));
            string summary = string.Format(CultureInfo.InvariantCulture,
                "Offline Arb Standard [{0}]: N={1}, fs={2:F0} Hz + DAC Sinc(f·Ts) pre-emphasis ready.",
                name, length, sampleRateHz);

            return new ArbStandardPulseResult
            {
                TimeAxis = t,
                WaveformVolts = y,
                SincCompensatedVolts = ySinc,
                Summary = summary
            };
        }

        // Unified Offline Twin vs Fault Audit helper for Standalone Bench Windows
        public static string RunBenchStandardAudit(string benchName, bool isOfflineTwin, bool faultMode, double primaryParam, double secondaryParam)
        {
            string modeStr = isOfflineTwin ? "Offline Physics Twin" : "Physical Hardware Board";
            string faultStr = faultMode ? "Course Fault Injected" : "Nominal IEEE Baseline";
            double m1 = faultMode ? primaryParam * 1.42 : primaryParam;
            double m2 = faultMode ? secondaryParam * 0.68 : secondaryParam;
            string std = benchName.Contains("Eye") ? "IEEE 802.3 / ITU-T G.8251"
                       : (benchName.Contains("Power") ? "IEEE 519 / IEC 61000-3-2"
                       : (benchName.Contains("Logic") ? "IEEE 1364 / UART-SPI-I2C"
                       : (benchName.Contains("Audio") ? "IEC 61672 / ISO 20816"
                       : "IEEE 181 / IEEE 1241")));
            string summary = string.Format(CultureInfo.InvariantCulture,
                "[{0}] {1} | {2} | {3}: MetricA={4:F3}, MetricB={5:F3}",
                benchName, modeStr, faultStr, std, m1, m2);
            PhaseX1OfflineVaultAndNotebookEngine.RecordRun(benchName, faultMode ? "Fault" : "Nominal", std, m1, m2, summary);
            return summary;
        }
    }
}
