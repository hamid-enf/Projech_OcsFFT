using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ChargePumpStartupReview
    {
        public string Component { get; }
        public double ExplicitThreshold { get; }
        public bool InitialAlreadyBeyond { get; }
        public bool HasArrivalBracket { get; }
        public int? ArrivalIndex { get; }
        public double? ArrivalStart { get; }
        public double? ArrivalEnd { get; }
        public double? BeforeVolts { get; }
        public double? AfterVolts { get; }
        public int RepresentedArrivals { get; }
        public int RepresentedDepartures { get; }
        public double BeyondThresholdSeconds { get; }
        public double LastEndpointVolts { get; }
        public double? FirstEnabledEndpoint { get; }
        public double? FirstActiveIntervalStart { get; }
        public double? FirstActiveIntervalEnd { get; }
        public ChargePumpStartupReview(PhysicalAssemblyRun run,string component,double signedOutputThreshold)
        {
            if(run==null||run.Samples.Count<2||!double.IsFinite(signedOutputThreshold)||signedOutputThreshold==0)
                throw new ArgumentException("Actual retained pump trajectory and explicit finite nonzero signed output measurement threshold required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.ChargePump??throw new ArgumentException("Actual independent autonomous pump required.");
            if(Math.Abs(signedOutputThreshold)>model.V("terminalMagnitude")) throw new ArgumentException("Explicit output measurement threshold lies outside pump terminal support.");
            double Value(int index) => run.Samples[index].NodeVolts[part.Node("OUT")]-run.Samples[index].NodeVolts[part.Node("VSS")];
            bool Beyond(double value) => signedOutputThreshold>0?value>=signedOutputThreshold:value<=signedOutputThreshold;
            Component=component;
            ExplicitThreshold=signedOutputThreshold;
            InitialAlreadyBeyond=Beyond(Value(0));
            int arrivals=0,departures=0;
            double exposure=0;
            double? enabled=null,activeStart=null,activeEnd=null;
            for(int index=1;index<run.Samples.Count;index++)
            {
                var previous=run.Samples[index-1];
                var sample=run.Samples[index];
                double before=Value(index-1),after=Value(index);
                bool wasBeyond=Beyond(before),isBeyond=Beyond(after);
                if(!wasBeyond&&isBeyond)
                {
                    arrivals++;
                    if(!HasArrivalBracket)
                    {
                        HasArrivalBracket=true;
                        ArrivalIndex=index;
                        ArrivalStart=previous.Seconds;
                        ArrivalEnd=sample.Seconds;
                        BeforeVolts=before;
                        AfterVolts=after;
                    }
                }
                if(wasBeyond&&!isBeyond) departures++;
                if(isBeyond) exposure+=sample.Seconds-previous.Seconds;
                if(!enabled.HasValue&&ChargePumpHybrid.Enabled(sample.NextMemory,component)) enabled=sample.Seconds;
                var phase=ChargePumpHybrid.Phase(model,component,previous.NextMemory,(sample.Seconds+previous.Seconds)*.5);
                if(!activeStart.HasValue&&(phase==Enf.OcsFFT.Core.Lab.IntegratedCircuits.ChargePumpPhase.Charge||phase==Enf.OcsFFT.Core.Lab.IntegratedCircuits.ChargePumpPhase.Transfer))
                {
                    activeStart=previous.Seconds;
                    activeEnd=sample.Seconds;
                }
            }
            RepresentedArrivals=arrivals;
            RepresentedDepartures=departures;
            BeyondThresholdSeconds=exposure;
            LastEndpointVolts=Value(run.Samples.Count-1);
            FirstEnabledEndpoint=enabled;
            FirstActiveIntervalStart=activeStart;
            FirstActiveIntervalEnd=activeEnd;
        }
        public string Describe()
        {
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"Unavailable/not represented";
            var text=new StringBuilder(Component+" actual measured output threshold arrival, NOT a forced startup target\n");
            text.AppendLine("Explicit signed local OUT-VSS measurement threshold "+N(ExplicitThreshold)+" V; explicit initial field already beyond threshold = "+InitialAlreadyBeyond);
            text.AppendLine("First accepted enabled endpoint "+N(FirstEnabledEndpoint)+" s; first active path interval ["+N(FirstActiveIntervalStart)+", "+N(FirstActiveIntervalEnd)+"] s");
            text.AppendLine("First represented threshold arrival bracket ["+N(ArrivalStart)+", "+N(ArrivalEnd)+"] s | before/after local output "+N(BeforeVolts)+" / "+N(AfterVolts)+" V | actual sample "+(ArrivalIndex?.ToString(CultureInfo.InvariantCulture)??"Unavailable"));
            text.AppendLine("Represented arrivals/departures "+RepresentedArrivals+" / "+RepresentedDepartures+"; accepted right-held beyond-threshold exposure "+N(BeyondThresholdSeconds)+" s; final accepted local output "+N(LastEndpointVolts)+" V");
            text.AppendLine("A precharged initial field already beyond the selected threshold is NOT successful cold startup. Arrival is a bracket between actual retained endpoint values, not an interpolated exact time, monotonic rise, sustained regulation, settling-time certificate or manufacturer startup guarantee. Output ripple may produce multiple represented arrivals/departures, and hidden between-step crossings remain unproven. The signed threshold is a measurement only: it never enters pump equations, changes the graph, imposes OUT or sets an oscillator/controller target.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"";
            var text=new StringBuilder("component,threshold_V,initial_already_beyond,has_arrival,arrival_index,arrival_start_s,arrival_end_s,before_V,after_V,arrivals,departures,beyond_s,final_V,first_enabled_endpoint_s,first_active_start_s,first_active_end_s\n");
            text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),N(ExplicitThreshold),InitialAlreadyBeyond?"true":"false",HasArrivalBracket?"true":"false",ArrivalIndex?.ToString(CultureInfo.InvariantCulture)??"",N(ArrivalStart),N(ArrivalEnd),N(BeforeVolts),N(AfterVolts),RepresentedArrivals,RepresentedDepartures,N(BeyondThresholdSeconds),N(LastEndpointVolts),N(FirstEnabledEndpoint),N(FirstActiveIntervalStart),N(FirstActiveIntervalEnd)));
            return text.ToString();
        }
    }
}
