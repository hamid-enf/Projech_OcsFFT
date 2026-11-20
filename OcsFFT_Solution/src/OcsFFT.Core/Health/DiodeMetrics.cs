// =====================================================================
// ENF OcsFFT — Core / Health / DiodeMetrics.cs
// ---------------------------------------------------------------------
// LX-11.2: Diode / LED / Zener I-V curve metrics:
//   * ExtractIV from DAC ramp + series resistor R_series
//   * ForwardVoltage(I_test) via linear interpolation
//   * Shockley ideality factor n via ln(I) vs V linear regression
//   * Dynamic resistance r_d = dV/dI at operating point
//   * Reverse leakage mean & Zener breakdown knee detection
// Hardware honesty: DAC sources <= ~5 mA without an external op-amp buffer.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Health
{
    public sealed class DiodeIVCurve
    {
        public double[] V;
        public double[] I;
        public bool RequiresExternalBuffer;
        public string HardwareNote;
    }

    public sealed class ShockleyFitResult
    {
        public double IdealityFactor = double.NaN;
        public double SaturationCurrentAmps = double.NaN;
        public double RSquared = double.NaN;
        public int SampleCount;
        public bool IsValid;
    }

    public static class DiodeMetrics
    {
        public const double ThermalVoltageAt25C = 0.02569258; // kT/q at 25 C (298.15 K)
        public const double DirectDacMaxSafeCurrentAmps = 0.005;

        public static DiodeIVCurve ExtractIV(double[] vDac, double[] vCh1, double rSeries, double dacScale = 1.0, double[] vCh2Opt = null)
        {
            if (vDac == null) throw new ArgumentNullException("vDac");
            if (vCh1 == null) throw new ArgumentNullException("vCh1");
            if (vDac.Length != vCh1.Length) throw new ArgumentException("Array lengths must match.");
            if (vCh2Opt != null && vCh2Opt.Length != vDac.Length) throw new ArgumentException("vCh2Opt length mismatch.");
            if (!(rSeries > 0.0)) throw new ArgumentOutOfRangeException("rSeries");

            int n = vDac.Length;
            var vDut = new double[n];
            var iDut = new double[n];
            double maxAbsI = 0.0;

            for (int k = 0; k < n; k++)
            {
                double vd = vDac[k] * dacScale;
                double iVal = (vd - vCh1[k]) / rSeries;
                double vVal = vCh2Opt != null ? (vCh1[k] - vCh2Opt[k]) : vCh1[k];
                iDut[k] = iVal;
                vDut[k] = vVal;
                if (Math.Abs(iVal) > maxAbsI) maxAbsI = Math.Abs(iVal);
            }

            bool needsBuf = maxAbsI > DirectDacMaxSafeCurrentAmps;
            return new DiodeIVCurve
            {
                V = vDut,
                I = iDut,
                RequiresExternalBuffer = needsBuf,
                HardwareNote = needsBuf
                    ? "Peak current exceeds 5 mA DAC direct limit; an external op-amp voltage follower is required."
                    : "Within 5 mA direct DAC limit."
            };
        }

        public static double ForwardVoltage(double[] v, double[] i, double iTest = 1e-3)
        {
            Validate(v, i);
            for (int k = 0; k < v.Length - 1; k++)
            {
                double i0 = i[k];
                double i1 = i[k + 1];
                if ((i0 <= iTest && i1 >= iTest) || (i0 >= iTest && i1 <= iTest))
                {
                    double di = i1 - i0;
                    if (Math.Abs(di) < 1e-18) return v[k];
                    double frac = (iTest - i0) / di;
                    return v[k] + frac * (v[k + 1] - v[k]);
                }
            }
            return double.NaN;
        }

        public static double IdealityFactor(double[] v, double[] i, double thermalVolts = ThermalVoltageAt25C)
        {
            ShockleyFitResult fit = FitShockley(v, i, thermalVolts);
            return fit.IsValid ? fit.IdealityFactor : double.NaN;
        }

        public static ShockleyFitResult FitShockley(double[] v, double[] i, double thermalVolts = ThermalVoltageAt25C, double minR2 = 0.85)
        {
            Validate(v, i);
            if (!(thermalVolts > 0.0) || double.IsNaN(thermalVolts) || double.IsInfinity(thermalVolts))
                throw new ArgumentOutOfRangeException("thermalVolts");

            double maxI = 0.0;
            for (int k = 0; k < i.Length; k++)
            {
                if (!double.IsNaN(i[k]) && !double.IsInfinity(i[k]) && i[k] > maxI) maxI = i[k];
            }
            if (maxI <= 1e-7) return new ShockleyFitResult();

            double loI = Math.Max(1e-7, maxI * 1e-4);
            double hiI = Math.Max(loI * 10.0, maxI * 0.4);

            var xs = new List<double>();
            var ys = new List<double>();
            for (int k = 0; k < v.Length; k++)
            {
                if (!double.IsNaN(v[k]) && !double.IsInfinity(v[k])
                    && !double.IsNaN(i[k]) && !double.IsInfinity(i[k])
                    && v[k] > 0.1 && i[k] >= loI && i[k] <= hiI)
                {
                    xs.Add(v[k]);
                    ys.Add(Math.Log(i[k]));
                }
            }
            if (xs.Count < 3) return new ShockleyFitResult { SampleCount = xs.Count };

            double sx = 0.0, sy = 0.0;
            for (int k = 0; k < xs.Count; k++) { sx += xs[k]; sy += ys[k]; }
            double mx = sx / xs.Count;
            double my = sy / ys.Count;
            double sxx = 0.0, sxy = 0.0, syy = 0.0;
            for (int k = 0; k < xs.Count; k++)
            {
                double dx = xs[k] - mx;
                double dy = ys[k] - my;
                sxx += dx * dx;
                sxy += dx * dy;
                syy += dy * dy;
            }
            if (sxx <= 1e-18 || sxy <= 0.0 || syy <= 1e-18)
                return new ShockleyFitResult { SampleCount = xs.Count };

            double slope = sxy / sxx;
            double intercept = my - slope * mx;
            double nEst = 1.0 / (slope * thermalVolts);
            double r2 = ComputeFitR2(xs, ys, slope, intercept);
            bool valid = !double.IsNaN(r2) && r2 >= minR2 && nEst > 0.2 && nEst < 20.0;

            return new ShockleyFitResult
            {
                IdealityFactor = valid ? nEst : double.NaN,
                SaturationCurrentAmps = valid ? Math.Exp(Math.Max(-700.0, Math.Min(50.0, intercept))) : double.NaN,
                RSquared = r2,
                SampleCount = xs.Count,
                IsValid = valid
            };
        }

        public static double ComputeFitR2(IList<double> x, IList<double> y, double slope, double intercept)
        {
            if (x == null || y == null || x.Count != y.Count || x.Count < 2) return double.NaN;
            double sy = 0.0;
            for (int k = 0; k < y.Count; k++) sy += y[k];
            double my = sy / y.Count;
            double ssTot = 0.0, ssRes = 0.0;
            for (int k = 0; k < y.Count; k++)
            {
                double pred = slope * x[k] + intercept;
                double r = y[k] - pred;
                double t = y[k] - my;
                ssRes += r * r;
                ssTot += t * t;
            }
            return ssTot > 1e-30 ? (1.0 - ssRes / ssTot) : double.NaN;
        }

        public static double DynamicResistance(double[] v, double[] i, double vOp)
        {
            Validate(v, i);
            if (v.Length < 2) return double.NaN;

            int bestIdx = 0;
            double bestDist = double.PositiveInfinity;
            for (int k = 0; k < v.Length - 1; k++)
            {
                double midV = 0.5 * (v[k] + v[k + 1]);
                double d = Math.Abs(midV - vOp);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestIdx = k;
                }
            }
            double di = i[bestIdx + 1] - i[bestIdx];
            double dv = v[bestIdx + 1] - v[bestIdx];
            if (Math.Abs(di) < 1e-18) return double.PositiveInfinity;
            return dv / di;
        }

        public static double ReverseLeakageMean(double[] v, double[] i)
        {
            Validate(v, i);
            double sum = 0.0;
            int count = 0;
            // Only integrate genuine reverse-bias pre-breakdown points (v < -0.05 V and non-forward current <= 1e-3 A)
            for (int k = 0; k < v.Length; k++)
            {
                if (v[k] < -0.05 && !double.IsNaN(i[k]) && i[k] <= 1e-3)
                {
                    if (Math.Abs(i[k]) < 5e-4) // exclude deep avalanche/Zener breakdown tail
                    {
                        sum += i[k];
                        count++;
                    }
                }
            }
            return count > 0 ? sum / count : double.NaN;
        }

        /// <summary>Detect reverse-breakdown (Zener) knee |V| walking outward from 0 V toward negative voltage
        /// where |dI/dV| first exceeds dIdVThreshold.</summary>
        public static double? ZenerVoltage(double[] v, double[] i, double dIdVThreshold = 0.1)
        {
            Validate(v, i);
            // Collect reverse-bias indices and sort by |V| ascending (0 V -> most negative) so we find the knee, not the far tail
            var rev = new List<int>();
            for (int k = 0; k < v.Length; k++)
            {
                if (v[k] < -0.2 && !double.IsNaN(i[k])) rev.Add(k);
            }
            if (rev.Count < 2) return null;
            rev.Sort((a, b) => Math.Abs(v[a]).CompareTo(Math.Abs(v[b])));
            for (int j = 0; j < rev.Count - 1; j++)
            {
                int k0 = rev[j];
                int k1 = rev[j + 1];
                if (v[k0] < -0.5 && v[k1] < -0.5)
                {
                    double dv = v[k1] - v[k0];
                    double di = i[k1] - i[k0];
                    if (Math.Abs(dv) > 0.005 && Math.Abs(di / dv) >= dIdVThreshold)
                    {
                        return Math.Abs(0.5 * (v[k0] + v[k1]));
                    }
                }
            }
            return null;
        }

        private static void Validate(double[] v, double[] i)
        {
            if (v == null) throw new ArgumentNullException("v");
            if (i == null) throw new ArgumentNullException("i");
            if (v.Length != i.Length) throw new ArgumentException("V and I arrays must match.");
            if (v.Length < 2) throw new ArgumentException("Need at least 2 I-V points.");
        }
    }
}
