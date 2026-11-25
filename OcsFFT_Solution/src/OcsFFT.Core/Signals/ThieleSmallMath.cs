using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The free-air Thiele/Small identification result.</summary>
    public struct ThieleSmallResult
    {
        /// <summary>The resonance frequency, Hz (argmax |Z|).</summary>
        public double FsHz;
        /// <summary>The impedance magnitude at fs, ohms.</summary>
        public double RmaxOhms;
        /// <summary>The lower sqrt(Re*Rmax) crossing, Hz.</summary>
        public double F1Hz;
        /// <summary>The upper sqrt(Re*Rmax) crossing, Hz.</summary>
        public double F2Hz;
        /// <summary>The mechanical Q: sqrt(r0)*fs/(f2-f1).</summary>
        public double Qms;
        /// <summary>The electrical Q: Qms/(r0-1).</summary>
        public double Qes;
        /// <summary>The total Q: Qms*Qes/(Qms+Qes).</summary>
        public double Qts;
    }

    /// <summary>The B6 tail, part 2 (R203): the classical free-air
    /// Thiele/Small identification off an impedance magnitude curve
    /// (Small's formulation). fs = argmax |Z|; Rmax = |Z(fs)|; the
    /// sqrt(Re*Rmax) crossings f1 &lt; fs &lt; f2 interpolated in log-f
    /// between the bracketing samples; r0 = Rmax/Re; Qms =
    /// sqrt(r0)*fs/(f2-f1); Qes = Qms/(r0-1); Qts = Qms*Qes/(Qms+Qes).
    /// HONEST SCOPE: Re is a MEASUREMENT input (a DC reading -- the
    /// curve's low-frequency asymptote is Re only when the sweep starts
    /// far below fs with no voice-coil inductance); Le = 0 (the
    /// classical method's domain -- an Le-aware fit is a stated later
    /// epoch); Vas needs a SECOND measurement (added mass / test box) --
    /// a stated later epoch, never a faked constant.</summary>
    public static class ThieleSmallMath
    {
        /// <summary>|Z| of the demo driver, ohms -- the pure closed form
        /// (Le = 0): Re + the motional branch Rem*(j*nu/Qms) /
        /// (1-nu^2+j*nu/Qms) with Rem = Re*Qms/Qes and nu = f/fs. A
        /// formula, not a measurement: garbage in, garbage out (the
        /// identification half carries the refusals). WRITTEN SO THE
        /// RESONANCE IS EXACT: at nu = 1 the x term IS the D
        /// denominator term, so |Z(fs)| = Re + Re*Qms/Qes
        /// bit-for-bit.</summary>
        public static double DriverMagnitudeOhms(double reOhms, double fsHz,
            double qms, double qes, double frequencyHz)
        {
            double rem = reOhms * qms / qes;
            double nu = frequencyHz / fsHz;
            double x = (nu * nu) / (qms * qms);
            double d = (1.0 - nu * nu) * (1.0 - nu * nu) + x;
            double zr = reOhms + rem * x / d;
            double zi = rem * (nu / qms) * (1.0 - nu * nu) / d;
            return Math.Sqrt(zr * zr + zi * zi);
        }

        /// <summary>The free-air Thiele/Small identification off a
        /// measured |Z| curve. The curve is (freq, |Z|) samples; Re is
        /// the DC resistance reading. The demo drivers are COMPUTED
        /// models (the R196 honest-calibration convention: a real curve
        /// needs the real reference-resistor measurement).</summary>
        public static ThieleSmallResult Identify(double[] freqHz,
            double[] zOhms, double reOhms)
        {
            if (freqHz == null || zOhms == null)
            {
                throw new ArgumentException(
                    "The impedance curve must not be null.");
            }
            if (freqHz.Length != zOhms.Length)
            {
                throw new ArgumentException(
                    "The frequency and impedance arrays must have the same length.");
            }
            for (int i = 0; i < freqHz.Length; i++)
            {
                if (!(freqHz[i] > 0.0)
                    || (i > 0 && !(freqHz[i] > freqHz[i - 1])))
                {
                    throw new ArgumentException(
                        "The frequencies must be strictly ascending and positive.");
                }
            }
            for (int i = 0; i < zOhms.Length; i++)
            {
                if (!(zOhms[i] > 0.0))
                {
                    throw new ArgumentException(
                        "The impedance magnitudes must be positive.");
                }
            }
            if (!(reOhms > 0.0))
            {
                throw new ArgumentException(
                    "The DC resistance must be positive.");
            }
            int n = zOhms.Length;
            int ip = 0;
            for (int i = 1; i < n; i++)
            {
                if (zOhms[i] > zOhms[ip])
                {
                    ip = i;
                }
            }
            double fs = freqHz[ip];
            double rmax = zOhms[ip];
            if (!(rmax > reOhms))
            {
                throw new ArgumentException(
                    "The curve shows no resonance peak above the DC resistance.");
            }
            if (ip == 0 || ip == n - 1)
            {
                throw new ArgumentException(
                    "The resonance peak must sit inside the sweep, not at an endpoint.");
            }
            double zt = Math.Sqrt(reOhms * rmax);

            // The lower shoulder: the first sample at or below zt
            // walking down from the peak; log-f interpolated.
            int j = -1;
            for (int i = ip - 1; i >= 0; i--)
            {
                if (zOhms[i] <= zt)
                {
                    j = i;
                    break;
                }
            }
            if (j < 0)
            {
                throw new ArgumentException(
                    "The sweep must cover both resonance shoulders down to sqrt(Re*Rmax).");
            }
            double tLow = (zt - zOhms[j]) / (zOhms[j + 1] - zOhms[j]);
            double f1 = freqHz[j]
                * Math.Pow(freqHz[j + 1] / freqHz[j], tLow);

            // The upper shoulder: the first sample at or below zt
            // walking up from the peak; log-f interpolated.
            int m = -1;
            for (int i = ip + 1; i < n; i++)
            {
                if (zOhms[i] <= zt)
                {
                    m = i;
                    break;
                }
            }
            if (m < 0)
            {
                throw new ArgumentException(
                    "The sweep must cover both resonance shoulders down to sqrt(Re*Rmax).");
            }
            double tHigh = (zt - zOhms[m - 1]) / (zOhms[m] - zOhms[m - 1]);
            double f2 = freqHz[m - 1]
                * Math.Pow(freqHz[m] / freqHz[m - 1], tHigh);

            double r0 = rmax / reOhms;
            var result = new ThieleSmallResult();
            result.FsHz = fs;
            result.RmaxOhms = rmax;
            result.F1Hz = f1;
            result.F2Hz = f2;
            result.Qms = Math.Sqrt(r0) * fs / (f2 - f1);
            result.Qes = result.Qms / (r0 - 1.0);
            result.Qts = result.Qms * result.Qes / (result.Qms + result.Qes);
            return result;
        }
    }
}
