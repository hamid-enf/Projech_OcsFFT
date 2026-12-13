using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public enum BenchModelFidelity { ConservativeBreadboard, IdealLumpedNetwork }

    /// <summary>Source capability is not a statement of interconnect fidelity.
    /// Explicit ideal-network consent never overrides a parameter's validity.
    /// Square-wave harmonics are not bounded by the carrier-frequency ceiling.</summary>
    public static class BenchFrequencyPolicy
    {
        public const double MaximumSourceHz=1e9;
        public const double ConservativeBreadboardHz=100000;
        public static double HighestRequestedHz(GeneratorSettings settings)
        {
            if(settings==null) throw new ArgumentNullException(nameof(settings));
            return Math.Max(settings.MaximumFrequencyHz,settings.NoiseRmsVolts>0?settings.NoiseKnotRateHz:0);
        }
        public static void Validate(GeneratorSettings settings,BenchModelFidelity fidelity)
        {
            if(!Enum.IsDefined(typeof(BenchModelFidelity),fidelity)) throw new ArgumentException("Unknown circuit fidelity contract.");
            double frequency=HighestRequestedHz(settings);
            if(!double.IsFinite(frequency)||frequency>MaximumSourceHz)
                throw new ArgumentException("Source carrier/sweep/modulation frequency contract exceeds 1 GHz.");
            if(frequency>ConservativeBreadboardHz&&fidelity!=BenchModelFidelity.IdealLumpedNetwork)
                throw new ArgumentException("RF circuit run requires explicit ideal lumped-network mode above 100 kHz. This does not validate a breadboard, cable or component at RF; declared parameter ranges remain enforced.");
        }
        public static string Description(BenchModelFidelity fidelity)
        {
            return fidelity==BenchModelFidelity.IdealLumpedNetwork
                ?"IDEAL LUMPED NETWORK · source limit 1 GHz · no distributed interconnect / radiation model; explicit component validity still enforced"
                :"CONSERVATIVE BREADBOARD · source run limit 100 kHz; not a calibrated hardware instrument";
        }
    }
}
