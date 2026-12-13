using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    internal static class ScopeDecayLogMath
    {
        internal static double LogRatio(double before,double after)
        {
            if(!double.IsFinite(before)||!double.IsFinite(after)||before<=0||after<=0)
                throw new ArgumentException("Log error ratio requires positive finite magnitudes.");
            double scale=Math.Max(before,after);
            double a=before/scale,b=after/scale;
            // For close values subtraction occurs before normalization. With
            // same-sign close doubles Sterbenz subtraction preserves the
            // representable difference better than subtracting rounded logs.
            double z=((after-before)/scale)/(b+a);
            if(Math.Abs(z)>.125) return Math.Log(after)-Math.Log(before);
            double z2=z*z,term=z,sum=z;
            for(int denominator=3;denominator<=31;denominator+=2)
            {
                term*=z2;
                double next=sum+term/denominator;
                if(next==sum) break;
                sum=next;
            }
            return 2*sum;
        }

        internal static double MagnitudeFromRelativeLog(double anchorMagnitude,double relativeLog)
        {
            double factor=Math.Exp(relativeLog);
            double magnitude=anchorMagnitude*factor;
            // The relative product preserves tiny changes around a large
            // common log baseline. Fall back when its intermediate factor
            // under/overflows even though the final magnitude may be finite.
            if(double.IsFinite(magnitude)&&magnitude>0) return magnitude;
            return Math.Exp(Math.Log(anchorMagnitude)+relativeLog);
        }
    }
}
