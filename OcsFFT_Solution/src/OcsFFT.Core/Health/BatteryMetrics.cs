// =====================================================================
// ENF OcsFFT — Core / Health / BatteryMetrics.cs
// ---------------------------------------------------------------------
// LX-11.4: Passive battery measurement metrics (OCV, DCIR, SoH proxy).
// Safety invariants:
//   * Passive measurement only — board has zero charge/discharge control
//   * Li-Ion cells > 3.3 V require external resistive divider + fuse
//   * SoC without a calibrated cell lookup/coulomb counter stays LOCKED
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Health
{
    public sealed class OpenCircuitResult
    {
        public double OcvVolts;
        public double StdMillivolts;
        public double DurationSeconds;
        public bool IsRested;
        public string Note;
    }

    public static class BatteryMetrics
    {
        /// <summary>DC internal resistance: R = (V_before - V_after) / I_pulse.</summary>
        public static double DcirOhm(double[] vBefore, double[] vAfter, double iPulseAmps)
        {
            if (vBefore == null || vBefore.Length == 0) throw new ArgumentException("vBefore cannot be empty.", "vBefore");
            if (vAfter == null || vAfter.Length == 0) throw new ArgumentException("vAfter cannot be empty.", "vAfter");
            if (Math.Abs(iPulseAmps) < 1e-12) throw new ArgumentOutOfRangeException("iPulseAmps", "Pulse current cannot be zero.");

            double mBefore = Mean(vBefore);
            double mAfter = Mean(vAfter);
            return (mBefore - mAfter) / iPulseAmps;
        }

        /// <summary>State-of-Health capacity proxy: (measured_mAh / nominal_mAh) * 100%.
        /// Must always be paired with documented test current and temperature.</summary>
        public static double SohProxyPct(double measuredMah, double nominalMah)
        {
            if (measuredMah < 0.0) throw new ArgumentOutOfRangeException("measuredMah");
            if (!(nominalMah > 0.0)) throw new ArgumentOutOfRangeException("nominalMah");
            return (measuredMah / nominalMah) * 100.0;
        }

        /// <summary>Evaluate open-circuit voltage and check whether rest duration and
        /// voltage stability satisfy rest requirements.</summary>
        public static OpenCircuitResult OpenCircuitVoltage(
            double[] v,
            double dt,
            double minRestTimeSeconds = 1800.0,
            double maxStdMillivolts = 1.0)
        {
            if (v == null || v.Length < 2) throw new ArgumentException("Need at least 2 voltage samples.", "v");
            if (!(dt > 0.0)) throw new ArgumentOutOfRangeException("dt");

            double mean = Mean(v);
            double variance = 0.0;
            for (int i = 0; i < v.Length; i++)
            {
                double d = v[i] - mean;
                variance += d * d;
            }
            double stdMv = Math.Sqrt(variance / v.Length) * 1000.0;
            double duration = (v.Length - 1) * dt;
            bool rested = duration >= minRestTimeSeconds && stdMv <= maxStdMillivolts;

            string note = rested
                ? "Cell rested and stable."
                : (duration < minRestTimeSeconds
                    ? "Rest duration shorter than required minimum; OCV may include polarization decay."
                    : "Voltage standard deviation exceeds stability threshold.");

            return new OpenCircuitResult
            {
                OcvVolts = mean,
                StdMillivolts = stdMv,
                DurationSeconds = duration,
                IsRested = rested,
                Note = note
            };
        }

        private static double Mean(double[] x)
        {
            double s = 0.0;
            for (int i = 0; i < x.Length; i++) s += x[i];
            return s / x.Length;
        }
    }
}
