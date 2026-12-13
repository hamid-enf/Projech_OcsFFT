using System;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Single-pole constant-input integration kernels. Series switches
    /// are numerical cancellation guards, not empirical thermal coefficients.</summary>
    internal static class ThermalRelaxationMath
    {
        internal static double OneMinusDecay(double x)
        {
            if(double.IsNaN(x)||x<0) throw new ArgumentException("Thermal relaxation ratio must be nonnegative.");
            if(x<1e-4) return x*(1-x*(.5-x*(1.0/6-x*(1.0/24-x/120))));
            return 1-Math.Exp(-x);
        }

        internal static double MeanDecay(double x)
        {
            if(x==0) return 1;
            if(double.IsPositiveInfinity(x)) return 0;
            return OneMinusDecay(x)/x;
        }

        internal static double MeanRise(double x)
        {
            if(double.IsNaN(x)||x<0) throw new ArgumentException("Thermal relaxation ratio must be nonnegative.");
            if(x<1e-4) return x*(.5-x*(1.0/6-x*(1.0/24-x*(1.0/120-x/720))));
            return 1-MeanDecay(x);
        }

        /// <summary>a*b*c/d using binary exponent scaling. Valid finite inputs
        /// may still yield a nonfinite final result, which callers must refuse.</summary>
        internal static double ProductQuotient(double a,double b,double c,double d)
        {
            if(!double.IsFinite(a)||!double.IsFinite(b)||!double.IsFinite(c)||!double.IsFinite(d)||d<=0)
                throw new ArgumentException("Thermal scaled arithmetic needs finite factors and a positive divisor.");
            if(a==0||b==0||c==0) return 0;
            int ea=Math.ILogB(Math.Abs(a)),eb=Math.ILogB(Math.Abs(b)),ec=Math.ILogB(Math.Abs(c)),ed=Math.ILogB(d);
            double mantissa=Math.ScaleB(a,-ea)*Math.ScaleB(b,-eb)*Math.ScaleB(c,-ec)/Math.ScaleB(d,-ed);
            return Math.ScaleB(mantissa,ea+eb+ec-ed);
        }

        internal static double HeatingRise(double watts,double seconds,double resistance,double capacity,double x)
        {
            // For a finite large x the direct P*R*(1-exp(-x)) path avoids
            // underflowing mean decay before multiplication. For small x use
            // P*h/C to avoid first overflowing a hypothetical P*R equilibrium.
            return x<=1?ProductQuotient(watts,seconds,MeanDecay(x),capacity)
                :ProductQuotient(watts,resistance,OneMinusDecay(x),1);
        }
    }
}
