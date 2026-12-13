using System;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Random-access phase math only. No accumulator, display clock,
    /// hidden phase wrapping of inaccurate large arguments or mutable epoch.</summary>
    internal static class GeneratorPhaseMath
    {
        internal const double MaximumCycleSpacing=1e-4;

        internal static double ReducedCycles(double cycles,string law)
        {
            double magnitude=Math.Abs(cycles);
            if(!double.IsFinite(cycles)||Math.BitIncrement(magnitude)-magnitude>MaximumCycleSpacing)
                throw new ArgumentOutOfRangeException("timeSeconds","Physical source time exceeds "+law
                    +" phase resolution (1e-4 cycle). Start an explicit new source epoch; reducing an inaccurate large phase would hide lost timing information.");
            return cycles-Math.Floor(cycles);
        }

        internal static double ModulationCycles(double frequencyHz,double timeSeconds,string law)
        {
            return ReducedCycles(frequencyHz*timeSeconds,law);
        }

        internal static double Sine(double reducedCycles)
        { return Math.Sin(2*Math.PI*reducedCycles); }

        internal static double IntegratedLogSweepCycles(double startHz,double endHz,double elapsedSeconds,double sweepSeconds)
        {
            double relative=(endHz-startHz)/startHz;
            double logRatio;
            if(Math.Abs(relative)<1e-4)
            {
                // log(1+r) without first rounding 1+r back toward one.
                // The dimensionless threshold is unrelated to sweep duration.
                double r=relative;
                logRatio=r*(1+r*(-.5+r*(1.0/3+r*(-.25+r/5))));
            }
            else logRatio=Math.Log(endHz/startHz);
            double exponent=logRatio*(elapsedSeconds/sweepSeconds);
            return startHz*elapsedSeconds*Expm1OverArgument(exponent);
        }

        private static double Expm1OverArgument(double value)
        {
            if(Math.Abs(value)>.125) return (Math.Exp(value)-1)/value;
            // expm1(x)/x = 1+x/2!+x^2/3!+... . Unlike (exp(x)-1)/x,
            // this has its correct limit at zero and keeps tiny sweep changes.
            double term=1;
            double sum=1;
            for(int n=1;n<=32;n++)
            {
                term*=value/(n+1);
                double next=sum+term;
                if(next==sum) break;
                sum=next;
            }
            return sum;
        }

        internal static double FmIntegratedCycles(double carrierHz,double deviationHz,double modulationHz,double timeSeconds)
        {
            if(deviationHz==0) return carrierHz*timeSeconds;
            double phase=ModulationCycles(modulationHz,timeSeconds,"FM modulation");
            // 1-cos(theta) loses nearly all relative precision close to an
            // integer cycle. The equivalent squared half-angle is stable,
            // while reducing before trig avoids large-argument reduction loss.
            double halfSine=Math.Sin(Math.PI*phase);
            double modulation=deviationHz/modulationHz/Math.PI*halfSine*halfSine;
            return carrierHz*timeSeconds+modulation;
        }
    }
}
