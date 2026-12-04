// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / RfTouchstoneAuditTests.cs
// ---------------------------------------------------------------------
// Regressions for the RF audit fixes:
//   RF-T1  Touchstone 1.x port-count inference (no header, no hint)
//   RF-T2  TDR passivity / sparse-sweep behaviour
//   RF-T3  transmission-line readout distinguishes reflected vs absorbed
//   RF-T4  zero-IF image rejection is not advertised as 48 dB
// Each case pins a number that the audit measured before the fix, so a
// future refactor that silently restores the old behaviour fails here.
// =====================================================================
using System;
using System.Globalization;
using System.Numerics;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class RfTouchstoneAuditTests
    {
        private static bool Near(double actual, double expected, double tolerance)
        {
            return Math.Abs(actual - expected) <= tolerance;
        }

        private static SParameterSet OnePort(double gammaRe, double gammaIm, int points)
        {
            var set = new SParameterSet
            {
                Ports = 1,
                FreqHz = new double[points],
                S = new Complex[points, 1, 1]
            };
            for (int i = 0; i < points; i++)
            {
                set.FreqHz[i] = 1e9 + i * 1e7;
                set.S[i, 0, 0] = new Complex(gammaRe, gammaIm);
            }
            return set;
        }

        public static void Run()
        {
            SelfTestHost.Section("RF Touchstone/TDR/zero-IF audit regressions");

            // RF-T1: a header-less 9-token record is one 2-port frequency point.
            SParameterSet guessed = TouchstoneParser.Parse(
                "1.0 0.1 0.0 0.9 0.0 0.9 0.0 0.1 0.0\n");
            SelfTestHost.Check(guessed.Ports == 2 && guessed.FreqHz.Length == 1,
                "RF-T1: headerless 9-token record infers 2 ports",
                "ports=" + guessed.Ports + " points=" + guessed.FreqHz.Length);

            // RF-T1: a 5-token headerless record is a 1-port sweep (the .s1p shape).
            SParameterSet onePort = TouchstoneParser.Parse(
                "1000000000 0.5 -20\n2000000000 0.4 -30\n");
            SelfTestHost.Check(onePort.Ports == 1 && onePort.FreqHz.Length == 2,
                "RF-T1: headerless 5-token records infer a 1-port sweep",
                "ports=" + onePort.Ports + " points=" + onePort.FreqHz.Length);

            // RF-T1: an out-of-range hint is a programmer error, not a guess.
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(
                delegate { TouchstoneParser.Parse("# HZ S RI R 50\n1 0 0\n", 0); },
                "RF-T1: hint=0 throws ArgumentOutOfRangeException");

            // RF-T1: a hint that contradicts the file header must be reported.
            SelfTestHost.CheckThrows<TouchstoneParseException>(
                delegate
                {
                    TouchstoneParser.Parse(
                        "# HZ S RI R 50\n[Number of Ports] 2\n1 0 0 0 0 0 0 0 0\n", 3);
                },
                "RF-T1: hint conflicting with [Number of Ports] throws");

            // RF-T1: a sweep that steps backwards cannot be solved by guessing.
            SelfTestHost.CheckThrows<TouchstoneParseException>(
                delegate
                {
                    TouchstoneParser.Parse(
                        "1000000000 0.1 0 0.9 0 0.9 0 0.1 0\n500000000 0.1 0 0.9 0 0.9 0 0.1 0\n");
                },
                "RF-T1: non-increasing frequencies rejected without a hint");

            // RF-T2: 75-ohm load reads back as 75 ohm in the middle of the TDR trace.
            TdrResult load = RfMetrics.ComputeTdr(OnePort(0.2, 0.0, 201), 0.66, WindowKind.Kaiser, 6.0, 2);
            int mid = load.ImpedanceOhms.Length / 2;
            SelfTestHost.Check(Near(load.ImpedanceOhms[mid], 75.0, 1.0) && !load.HasNonPassiveStep,
                "RF-T2: passive 75-ohm load reads 75 ohm with no non-passive bin",
                "Z=" + load.ImpedanceOhms[mid].ToString("F2", CultureInfo.InvariantCulture));

            // RF-T2: a short rings through the Kaiser window (flagged), but settles to 0 ohm.
            TdrResult shorted = RfMetrics.ComputeTdr(OnePort(-1.0, 0.0, 201), 0.66, WindowKind.Kaiser, 6.0, 2);
            double minZ = double.MaxValue;
            for (int i = 5; i < Math.Min(30, shorted.ImpedanceOhms.Length); i++)
                minZ = Math.Min(minZ, shorted.ImpedanceOhms[i]);
            SelfTestHost.Check(Near(minZ, 0.0, 2.0) && shorted.HasNonPassiveStep,
                "RF-T2: short settles to 0 ohm and the ringing is flagged",
                "minZ=" + minZ.ToString("F3", CultureInfo.InvariantCulture));

            // RF-T2: a 2-point sweep is refused with ArgumentException (the UI catches it).
            var sparse = new SParameterSet
            {
                Ports = 1,
                FreqHz = new double[] { 1e9, 2e9 },
                S = new Complex[2, 1, 1]
            };
            SelfTestHost.CheckThrows<ArgumentException>(
                delegate { RfMetrics.ComputeTdr(sparse); },
                "RF-T2: TDR below 4 points throws ArgumentException");

            // RF-T3: the readout must name the absorbed share, not a "transmitted" power.
            TransmissionLineResult line = RfLabEngine.AnalyzeTransmissionLine(50.0, 75.0, 0.0, 1e9, 0.25, 0.66, 0.0);
            SelfTestHost.Check(line.Summary != null
                && line.Summary.IndexOf("Load-absorbed", StringComparison.Ordinal) >= 0
                && line.Summary.IndexOf("Transmitted", StringComparison.Ordinal) < 0
                && Near(line.ReflectedPowerPct + line.TransmittedPowerPct, 100.0, 1e-9),
                "RF-T3: readout separates reflected from load-absorbed power",
                "reflected=" + line.ReflectedPowerPct.ToString("F1", CultureInfo.InvariantCulture));

            // RF-T3: |I| = |1-Gamma|/Z0, i.e. 0.8/50 = 0.016 A per volt at the load.
            SelfTestHost.Check(line.CurrentWave.Length > 0 && Near(line.CurrentWave[0], 0.016, 1e-6),
                "RF-T3: current wave is |1-Gamma|/Z0 without a hidden 50-ohm factor",
                "I(0)=" + (line.CurrentWave.Length > 0
                    ? line.CurrentWave[0].ToString("F6", CultureInfo.InvariantCulture) : "n/a"));

            // RF-T4: zero IF means the image sits on the signal: no rejection to claim.
            MultiStageCascadeSpurResult zeroIf = RfPhaseW3Engine.AnalyzeMultiStageRfCascadeAndSpurs(2400.0, 2400.0, 12.0);
            MultiStageCascadeSpurResult offset = RfPhaseW3Engine.AnalyzeMultiStageRfCascadeAndSpurs(2400.0, 2300.0, 12.0);
            SelfTestHost.Check(Near(zeroIf.ImageRejectionDb, 0.0, 1e-9)
                && Near(offset.ImageRejectionDb, 49.5, 0.2),
                "RF-T4: zero-IF image rejection is 0 dB; 100 MHz offset gives 49.5 dB",
                "zeroIF=" + zeroIf.ImageRejectionDb.ToString("F2", CultureInfo.InvariantCulture)
                + " offset=" + offset.ImageRejectionDb.ToString("F2", CultureInfo.InvariantCulture));
        }
    }
}
