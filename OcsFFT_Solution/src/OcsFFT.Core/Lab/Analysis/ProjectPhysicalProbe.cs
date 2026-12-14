using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum ProjectPhysicalProbeKind
    {
        DifferentialVoltage,
        IntoPinCurrent,
        ComponentTerminalPower,
        InternalState,
        Observation
    }
    public sealed class ProjectPhysicalProbe
    {
        public string Name { get; }
        public ProjectPhysicalProbeKind Kind { get; }
        public NetId Positive { get; }
        public NetId Negative { get; }
        public PinId Pin { get; }
        public ComponentInstanceId Component { get; }
        public string StateOrObservation { get; }
        private ProjectPhysicalProbe(string name,ProjectPhysicalProbeKind kind,NetId positive,NetId negative,PinId pin,ComponentInstanceId component,string key)
        {
            if(string.IsNullOrWhiteSpace(name)||name.Length>300) throw new ArgumentException("Explicit bounded main-identity probe name required.");
            Name=name;
            Kind=kind;
            Positive=positive;
            Negative=negative;
            Pin=pin;
            Component=component;
            StateOrObservation=key;
        }
        public static ProjectPhysicalProbe Voltage(string name,NetId positive,NetId negative)
        {
            if(positive.IsEmpty||negative.IsEmpty) throw new ArgumentException("A voltage probe always names two explicit main nets.");
            return new ProjectPhysicalProbe(name,ProjectPhysicalProbeKind.DifferentialVoltage,positive,negative,default(PinId),default(ComponentInstanceId),null);
        }
        public static ProjectPhysicalProbe Current(string name,PinId pin)
        {
            if(pin.Owner.IsEmpty||string.IsNullOrWhiteSpace(pin.PinName)) throw new ArgumentException("Current probe requires an actual main pin identity.");
            return new ProjectPhysicalProbe(name,ProjectPhysicalProbeKind.IntoPinCurrent,default(NetId),default(NetId),pin,default(ComponentInstanceId),null);
        }
        public static ProjectPhysicalProbe Power(string name,ComponentInstanceId component)
        {
            if(component.IsEmpty) throw new ArgumentException("Power probe requires a real main component identity.");
            return new ProjectPhysicalProbe(name,ProjectPhysicalProbeKind.ComponentTerminalPower,default(NetId),default(NetId),default(PinId),component,null);
        }
        public static ProjectPhysicalProbe State(string name,ComponentInstanceId component,string key,bool observation=false)
        {
            if(component.IsEmpty||string.IsNullOrWhiteSpace(key)||key.Length>150) throw new ArgumentException("Internal probe requires a main component and an exact retained state/observation key.");
            return new ProjectPhysicalProbe(name,observation?ProjectPhysicalProbeKind.Observation:ProjectPhysicalProbeKind.InternalState,default(NetId),default(NetId),default(PinId),component,key);
        }
        public ProjectPhysicalTrace Extract(ProjectPhysicalRun run)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Complete matching accepted main-project history required.");
            if(Kind==ProjectPhysicalProbeKind.DifferentialVoltage) return ProjectPhysicalTrace.Voltage(run,Positive,Negative);
            if(Kind==ProjectPhysicalProbeKind.IntoPinCurrent) return ProjectPhysicalTrace.Current(run,Pin);
            string solver=run.ComponentKey(Component);
            var part=run.Run.Document.Components.Single(p=>p.Id==solver);
            if(Kind==ProjectPhysicalProbeKind.InternalState)
            {
                string full=solver+"."+StateOrObservation;
                var variable=run.Run.Layout.Variables.SingleOrDefault(v=>v.Key==full)??throw new ArgumentException("Main component has no such retained physical state: "+StateOrObservation);
                return new ProjectPhysicalTrace(Name,variable.Unit,PhysicalTraceRepresentation.EndpointLinear,
                    run.Run.Samples.Select(s=>(s.Seconds,s.State(run.Run.Layout,part,StateOrObservation))));
            }
            if(Kind==ProjectPhysicalProbeKind.Observation)
            {
                string key=solver+"."+StateOrObservation;
                if(!run.Run.Samples[1].Observations.TryGetValue(key,out var first)) throw new ArgumentException("Main component has no accepted observation: "+StateOrObservation);
                return Held(run,first.Unit,index=> {
                    if(!run.Run.Samples[index].Observations.TryGetValue(key,out var value)||value.Unit!=first.Unit) throw new InvalidOperationException("Observation inventory/unit changed within retained history.");
                    return value.Value;
                });
            }
            if(Kind==ProjectPhysicalProbeKind.ComponentTerminalPower)
            {
                var pinKeys=run.Compilation.TerminalOwners.Where(p=>p.Value.Owner==Component).ToArray();
                if(pinKeys.Length!=part.PinIds.Count) throw new ArgumentException("Complete physical terminal-current mapping required for main component power.");
                return Held(run,"W",index=> {
                    var sample=run.Run.Samples[index];
                    double sum=0,currentSum=0,currentNorm=0;
                    foreach(string pin in part.PinIds)
                    {
                        double current=sample.TerminalCurrents[solver+":"+pin];
                        sum+=sample.NodeVolts[part.Node(pin)]*current;
                        currentSum+=current;
                        currentNorm+=Math.Abs(current);
                    }
                    if(Math.Abs(currentSum)>1e-12+currentNorm*1e-12) throw new InvalidOperationException("Component current conservation is missing; reference-dependent power is refused.");
                    return sum;
                });
            }
            throw new ArgumentException("Unsupported main-project probe kind.");
        }
        private ProjectPhysicalTrace Held(ProjectPhysicalRun run,string unit,Func<int,double> read)
        {
            var data=new List<(double time,double value)> {(run.Samples[0].Seconds,read(1))};
            for(int i=1;i<run.Samples.Count;i++) data.Add((run.Samples[i].Seconds,read(i)));
            return new ProjectPhysicalTrace(Name,unit,PhysicalTraceRepresentation.AcceptedIntervalHold,data);
        }
        public string Describe(ProjectPhysicalRun run)
        {
            var text=new StringBuilder(ProjectPhysicalMeasurement.Describe(Extract(run)));
            text.Append("Probe kind: ").AppendLine(Kind.ToString());
            if(!Component.IsEmpty) text.Append("Actual MAIN component: ").AppendLine(Component.Value);
            if(Kind==ProjectPhysicalProbeKind.ComponentTerminalPower) text.AppendLine("Positive means net absorbed terminal work rate, not necessarily heat. Stored-energy increments and active signal-port work require the family-specific receipts.");
            if(Kind==ProjectPhysicalProbeKind.InternalState) text.AppendLine("The stated unit comes from the registered physical state inventory; no state is assumed to be energy merely because its value is finite.");
            if(Kind==ProjectPhysicalProbeKind.Observation) text.AppendLine("This observation is an accepted interval receipt. It is not an independently localized measurement or an initial operating-point value.");
            return text.ToString();
        }
        public static IReadOnlyList<string> AvailableInternalKeys(ProjectPhysicalRun run,ComponentInstanceId component,bool observations)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            string prefix=run.ComponentKey(component)+".";
            if(observations)
                return run.Run.Samples.Skip(1).SelectMany(s=>s.Observations.Keys).Where(k=>k.StartsWith(prefix,StringComparison.Ordinal)).Select(k=>k.Substring(prefix.Length)).Distinct(StringComparer.Ordinal).OrderBy(k=>k,StringComparer.Ordinal).ToArray();
            return run.Run.Layout.Variables.Where(v=>v.Key.StartsWith(prefix,StringComparison.Ordinal)).Select(v=>v.Key.Substring(prefix.Length)).OrderBy(k=>k,StringComparer.Ordinal).ToArray();
        }
    }
}
