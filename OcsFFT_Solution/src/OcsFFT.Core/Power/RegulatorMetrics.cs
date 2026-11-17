// =====================================================================
// ENF OcsFFT — Core / Power / RegulatorMetrics.cs
// ---------------------------------------------------------------------
// LX-11.3: Linear (LDO) & switching (DC-DC) voltage regulator characterization:
//   * Line regulation (%)
//   * Load regulation (%)
//   * AC ripple peak-to-peak
//   * Startup overshoot (%) & 2%-band settling time
//   * PSRR (dB) at a given frequency
// Complements PowerAnalysis / EfficiencyAnalysis / PowerCompliance.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Power
{
    public sealed class RegulatorStartupResult
    {
        public double OvershootPct;
        public double UndershootPct;
        public double SettlingSeconds;
        public bool Settled;
        public double PeakVolts;
        public double TroughVolts;
        public double FinalSteadyVolts;
    }

    public static class RegulatorMetrics
    {
        /// <summary>Line regulation: (max(Vout) - min(Vout)) / (max(Vin) - min(Vin)) * 100%.</summary>
        public static double LineRegulationPct(double[] vIn, double[] vOut)
        {
            if (vIn == null) throw new ArgumentNullException("vIn");
            if (vOut == null) throw new ArgumentNullException("vOut");
            if (vIn.Length != vOut.Length || vIn.Length < 2)
                throw new ArgumentException("Need at least 2 matching Vin/Vout points.");

            double minIn = vIn[0], maxIn = vIn[0];
            double minOut = vOut[0], maxOut = vOut[0];
            for (int i = 1; i < vIn.Length; i++)
            {
                if (vIn[i] < minIn) minIn = vIn[i];
                if (vIn[i] > maxIn) maxIn = vIn[i];
                if (vOut[i] < minOut) minOut = vOut[i];
                if (vOut[i] > maxOut) maxOut = vOut[i];
            }
            double dIn = maxIn - minIn;
            if (Math.Abs(dIn) < 1e-12) return double.NaN;
            return ((maxOut - minOut) / dIn) * 100.0;
        }

        /// <summary>Load regulation: (V_no_load - V_full_load) / V_no_load * 100%.</summary>
        public static double LoadRegulationPct(double vNoLoad, double vFullLoad)
        {
            if (Math.Abs(vNoLoad) < 1e-12) return double.NaN;
            return ((vNoLoad - vFullLoad) / vNoLoad) * 100.0;
        }

        /// <summary>Peak-to-peak AC ripple amplitude.</summary>
        public static double RipplePp(double[] vOutAc)
        {
            if (vOutAc == null || vOutAc.Length == 0) throw new ArgumentException("Empty ripple array.", "vOutAc");
            double min = double.PositiveInfinity;
            double max = double.NegativeInfinity;
            for (int i = 0; i < vOutAc.Length; i++)
            {
                double v = vOutAc[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                if (v < min) min = v;
                if (v > max) max = v;
            }
            return max >= min ? (max - min) : double.NaN;
        }

        /// <summary>Power Supply Rejection Ratio in dB: 20*log10(dVin / dVout).</summary>
        public static double PsrrDb(double deltaVinPp, double deltaVoutPp)
        {
            if (!(deltaVinPp > 0.0) || !(deltaVoutPp > 0.0)) return double.NaN;
            return 20.0 * Math.Log10(deltaVinPp / deltaVoutPp);
        }

        /// <summary>Compute startup overshoot (%) and 2% settling time from Vout waveform.</summary>
        public static RegulatorStartupResult StartupMetrics(double[] vOut, double dt, double vNominal, double bandFraction = 0.02)
        {
            if (vOut == null || vOut.Length < 4) throw new ArgumentException("Need at least 4 samples.", "vOut");
            if (!(dt > 0.0)) throw new ArgumentOutOfRangeException("dt");
            if (!(vNominal > 0.0)) throw new ArgumentOutOfRangeException("vNominal");

            int n = vOut.Length;
            double peak = double.NegativeInfinity;
            double trough = double.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                if (vOut[i] > peak) peak = vOut[i];
                if (vOut[i] < trough) trough = vOut[i];
            }

            // Final steady-state mean over tail 10%
            int tailStart = Math.Max(0, (int)Math.Floor(n * 0.9));
            double tailSum = 0.0;
            for (int i = tailStart; i < n; i++) tailSum += vOut[i];
            double vSteady = tailSum / (n - tailStart);

            double refVolts = Math.Abs(vSteady) > 1e-6 ? vSteady : vNominal;
            double overshoot = Math.Max(0.0, (peak - refVolts) / refVolts * 100.0);
            // Measure post-rise undershoot in the second half of startup
            double postTrough = double.PositiveInfinity;
            for (int i = n / 4; i < n; i++)
            {
                if (vOut[i] < postTrough) postTrough = vOut[i];
            }
            double undershoot = Math.Max(0.0, (refVolts - postTrough) / refVolts * 100.0);
            double band = Math.Abs(refVolts) * bandFraction;

            // Last index outside the settling band
            int lastOutIdx = -1;
            for (int i = 0; i < n; i++)
            {
                if (Math.Abs(vOut[i] - refVolts) > band) lastOutIdx = i;
            }

            int dwell = Math.Max(2, n / 20);
            bool settled = lastOutIdx >= 0 ? (n - 1 - lastOutIdx >= dwell) : true;
            int settleIdx = settled ? (lastOutIdx + 1) : (n - 1);

            return new RegulatorStartupResult
            {
                OvershootPct = overshoot,
                UndershootPct = undershoot,
                SettlingSeconds = settleIdx * dt,
                Settled = settled,
                PeakVolts = peak,
                TroughVolts = trough,
                FinalSteadyVolts = vSteady
            };
        }
    }
}
