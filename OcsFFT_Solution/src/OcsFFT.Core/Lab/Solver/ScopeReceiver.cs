using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Immutable accepted receiver state. A new state is prepared
    /// before circuit commit, so cancellation/rejection cannot advance receiver
    /// time. Dropping old display samples never reinitializes the filter.</summary>
    public sealed class ScopeReceiverState
    {
        public ScopeChannelSettings Settings { get; }
        public bool Initialized { get; }
        public double TimeSeconds { get; }
        public double InputVolts { get; }
        public double FilteredVolts { get; }
        public double OutputVolts { get; }
        public ScopeReceiverState(ScopeChannelSettings settings)
        { Settings=settings??throw new ArgumentNullException(nameof(settings)); }
        private ScopeReceiverState(ScopeChannelSettings settings,double time,double input,double filtered,double output)
        { Settings=settings; Initialized=true; TimeSeconds=time; InputVolts=input; FilteredVolts=filtered; OutputVolts=output; }
        public ScopeReceiverState Accept(double physicalSeconds,double inputVolts)
        {
            if(!double.IsFinite(physicalSeconds)||!double.IsFinite(inputVolts)||(Initialized&&physicalSeconds<=TimeSeconds))
                throw new ArgumentException("Receiver needs finite voltages and strictly increasing finite physical seconds.");
            double state=inputVolts;
            if(Initialized&&Settings.ReceiverBandwidthHz>0)
            {
                double dt=physicalSeconds-TimeSeconds,x=2*Math.PI*Settings.ReceiverBandwidthHz*dt;
                if(dt>(1+1e-9)/(20*Settings.ReceiverBandwidthHz)) throw new ArgumentException("Receiver bandwidth needs timestep <= 1/(20 * bandwidth Hz).");
                double decayWeight,rampWeight;
                if(x<1e-4)
                {
                    decayWeight=x*(1-x/2+x*x/6-x*x*x/24);
                    rampWeight=x/2-x*x/6+x*x*x/24-x*x*x*x/120;
                }
                else { decayWeight=1-Math.Exp(-x); rampWeight=1-decayWeight/x; }
                state=FilteredVolts+((InputVolts-FilteredVolts)*decayWeight+(inputVolts-InputVolts)*rampWeight);
            }
            if(!double.IsFinite(state)) throw new ArgumentException("Receiver filter produced nonfinite voltage.");
            return new ScopeReceiverState(Settings,physicalSeconds,inputVolts,state,Settings.AcquireVolts(state,physicalSeconds));
        }
    }
    /// <summary>Record-local replay of the same receiver law used by a live
    /// session. First input initializes equilibrium, not an invented prehistory.</summary>
    public static class ScopeReceiver
    {
        public static bool SameFrontEnd(ScopeChannelSettings a,ScopeChannelSettings b)
        {
            if(a==null||b==null) return false;
            return a.Enabled==b.Enabled&&a.Coupling==b.Coupling&&a.ProbeFactor==b.ProbeFactor
                &&a.InputResistanceOhms==b.InputResistanceOhms&&a.InputCapacitanceFarads==b.InputCapacitanceFarads
                &&a.ReceiverBandwidthHz==b.ReceiverBandwidthHz&&a.ReceiverNoiseRmsVolts==b.ReceiverNoiseRmsVolts
                &&a.NoiseKnotRateHz==b.NoiseKnotRateHz&&a.NoiseSeed==b.NoiseSeed&&a.AdcBits==b.AdcBits&&a.AdcFullScaleVolts==b.AdcFullScaleVolts;
        }
        public static double[] Process(ScopeChannelSettings settings,double[] time,double[] input)
        {
            if(settings==null||time==null||input==null) throw new ArgumentNullException();
            if(time.Length!=input.Length) throw new ArgumentException("Receiver time and signal lengths differ.");
            var output=new double[input.Length]; var state=new ScopeReceiverState(settings);
            for(int i=0;i<input.Length;i++) { state=state.Accept(time[i],input[i]); output[i]=state.OutputVolts; }
            return output;
        }
    }
}
