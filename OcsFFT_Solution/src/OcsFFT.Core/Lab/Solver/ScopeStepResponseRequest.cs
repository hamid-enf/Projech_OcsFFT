using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>User-supplied step references; no final value is guessed from
    /// the last RC/RL sample. A finite record can demonstrate only its observed
    /// in-band tail, never that the circuit will remain settled forever.</summary>
    public sealed class ScopeStepResponseRequest
    {
        public double InitialVolts { get; }
        public double TargetVolts { get; }
        public double ReferenceSeconds { get; }
        public double ToleranceFraction { get; }
        public double MinimumTailSeconds { get; }
        public bool IsRising { get { return TargetVolts>InitialVolts; } }
        public double LowerBandVolts { get; }
        public double UpperBandVolts { get; }

        public ScopeStepResponseRequest(double initialVolts,double targetVolts,double referenceSeconds,
            double toleranceFraction=.02,double minimumTailSeconds=0)
        {
            if(!double.IsFinite(initialVolts)||!double.IsFinite(targetVolts)||initialVolts==targetVolts)
                throw new ArgumentException("Step analysis needs distinct finite initial and target receiver voltages.");
            if(!double.IsFinite(referenceSeconds)||!double.IsFinite(minimumTailSeconds)||minimumTailSeconds<0)
                throw new ArgumentException("Step reference time and nonnegative minimum observed tail must be finite.");
            if(!double.IsFinite(toleranceFraction)||toleranceFraction<=0||toleranceFraction>=.5)
                throw new ArgumentException("Step band tolerance must be a fraction in (0,0.5).");
            InitialVolts=initialVolts;
            TargetVolts=targetVolts;
            ReferenceSeconds=referenceSeconds;
            ToleranceFraction=toleranceFraction;
            MinimumTailSeconds=minimumTailSeconds;
            double magnitude=Math.Abs(targetVolts/2-initialVolts/2);
            double halfBand=magnitude*(2*toleranceFraction);
            double lower=targetVolts-halfBand;
            double upper=targetVolts+halfBand;
            if(!double.IsFinite(lower)||!double.IsFinite(upper)||lower>=upper)
                throw new ArgumentException("Step tolerance band is not representable at these voltage references.");
            LowerBandVolts=lower;
            UpperBandVolts=upper;
        }

        public double Level(double fraction)
        {
            if(!double.IsFinite(fraction)||fraction<0||fraction>1)
                throw new ArgumentException("Step level fraction must be between zero and one.");
            return InitialVolts*(1-fraction)+TargetVolts*fraction;
        }
    }
}
