using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Separates the user's maximum integration interval from the
    /// internal source/receiver sampling interval. It never changes frequency,
    /// phase, source settings or wall-clock pacing. The strict launch validator
    /// still checks the resolved step before solving.</summary>
    public sealed class BenchClockSelection
    {
        public double RequestedStepSeconds { get; }
        public double InternalStepSeconds { get; }
        public bool Refined { get { return InternalStepSeconds<RequestedStepSeconds; } }
        public IReadOnlyList<string> Constraints { get; }
        public string Description { get; }
        private BenchClockSelection(double requested,double step,List<string> constraints)
        {
            RequestedStepSeconds=requested; InternalStepSeconds=step;
            Constraints=constraints.AsReadOnly();
            Description="maximum step "+requested.ToString("G6",CultureInfo.InvariantCulture)+" s; internal step "+step.ToString("G6",CultureInfo.InvariantCulture)
                +" s"+(constraints.Count==0?"":" · "+string.Join(" · ",constraints));
        }
        public static BenchClockSelection Resolve(double requested,SignalGenerator generator,DcPowerSupply supply,BenchOscilloscope scope,
            IReadOnlyList<ResistorThermalBinding> thermal=null,PinCarrierSamplingPolicy carrier=null)
        {
            if(!double.IsFinite(requested)||requested<=0) throw new ArgumentException("A finite positive maximum integration step is required.");
            double step=requested; var constraints=new List<string>();
            void Limit(double maximum,string name)
            {
                if(double.IsPositiveInfinity(maximum)) return;
                if(!double.IsFinite(maximum)||maximum<=0) throw new ArgumentException("Invalid clock constraint: "+name);
                if(maximum<requested) constraints.Add(name+" <= "+maximum.ToString("G6",CultureInfo.InvariantCulture)+" s");
                step=Math.Min(step,maximum);
            }
            if(generator!=null) foreach(var channel in generator.Channels) if(channel.Connected&&channel.Settings.Enabled)
                Limit(channel.Settings.MaximumStepSeconds(),"GEN CH"+channel.Number+" source sampling");
            if(supply!=null) foreach(var channel in supply.Channels)
                if(channel.Connected&&channel.Settings.Enabled&&channel.Settings.NoiseRmsVolts>0)
                    Limit(1/(20*channel.Settings.NoiseKnotRateHz),"PSU CH"+channel.Number+" noise");
            if(scope!=null) foreach(var channel in scope.Channels) if(channel.Tip.HasValue)
            {
                if(channel.Settings.ReceiverNoiseRmsVolts>0) Limit(1/(20*channel.Settings.NoiseKnotRateHz),"SCOPE CH"+channel.Number+" noise");
                if(channel.Settings.ReceiverBandwidthHz>0) Limit(1/(20*channel.Settings.ReceiverBandwidthHz),"SCOPE CH"+channel.Number+" bandwidth");
            }
            if(thermal!=null) foreach(var binding in thermal) if(binding!=null)
                Limit(binding.Model.TimeConstant/20,"thermal "+binding.Owner);
            if(carrier!=null&&carrier.CarrierStateCount>0)
                Limit(carrier.MaximumStepSeconds,"PIN "+carrier.LimitingOwner+" lifetime/20");
            return new BenchClockSelection(requested,step,constraints);
        }
    }
}
