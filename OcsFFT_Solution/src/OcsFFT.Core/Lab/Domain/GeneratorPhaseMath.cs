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
