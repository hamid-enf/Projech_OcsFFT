using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class AssemblyVariable
    {
        public string Key { get; }
        public string Unit { get; }
        public double Initial { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public double ProbeScale { get; }
        public double ResidualScale { get; }
        public AssemblyVariable(string key,string unit,double initial,double minimum,double maximum,double probe,double residual)
        {
            if(!double.IsFinite(initial)||initial<minimum||initial>maximum||!double.IsFinite(probe)||probe<=0||!double.IsFinite(residual)||residual<=0) throw new ArgumentException("Bounded dimensional nonlinear unknown contract required.");
            Key=key;
            Unit=unit;
            Initial=initial;
            Minimum=minimum;
            Maximum=maximum;
            ProbeScale=probe;
            ResidualScale=residual;
        }
    }
    public sealed class AssemblyUnknownLayout
    {
        private readonly Dictionary<string,int> _index=new Dictionary<string,int>(StringComparer.Ordinal);
        private readonly List<AssemblyVariable> _variables=new List<AssemblyVariable>();
        public PhysicalAssemblyDocument Document { get; }
        private readonly IReadOnlyList<AssemblyVariable> _variableView;
        public IReadOnlyList<AssemblyVariable> Variables => _variableView;
        public int Count => _variables.Count;
        public AssemblyUnknownLayout(PhysicalAssemblyDocument document)
        {
            _variableView=_variables.AsReadOnly();
            Document=document??throw new ArgumentNullException(nameof(document));
            AssemblyAnalogStates.RequireDocument(document);
            AssemblyInfrastructureInitialization.Inspect(document);
            foreach(var node in document.Nodes.Where(n=>n.Id!="0")) Add("node."+node.Id,"V",node.InitialVolts,-1000,1000,1,1e-9);
            foreach(var part in document.Components) Register(part);
            if(Count>160) throw new ArgumentException("Coupled nodal/state system exceeds 160 unknown support budget.");
        }
        private void Add(string key,string unit,double initial,double lo,double hi,double probe,double residual)
        {
            if(!_index.TryAdd(key,_variables.Count)) throw new ArgumentException("Duplicate nodal/state unknown identity: "+key);
            _variables.Add(new AssemblyVariable(key,unit,initial,lo,hi,probe,residual));
        }
        private void State(AssemblyComponent part,string key,string unit,double initial,double lo,double hi,double probe,double residual)
        {
            Add(part.Id+"."+key,unit,initial,lo,hi,probe,residual);
        }
        private void Register(AssemblyComponent part)
        {
            if(part.Infrastructure!=null)
                foreach(var node in part.Infrastructure.Nodes.Where(n=>n.Pin!=null))
                    if(node.Initial!=InitialVoltage(part,node.Pin)) throw new ArgumentException("Infrastructure interface initial potential conflicts with its authoritative main node: "+part.Id+"/"+node.Pin);
            AssemblyInfrastructureStamp.Register(part,(key,unit,initial,lo,hi,probe,residual)=>State(part,key,unit,initial,lo,hi,probe,residual));
            AssemblyGeneralIcStamp.Register(part,(key,unit,initial,lo,hi,probe,residual)=>State(part,key,unit,initial,lo,hi,probe,residual),pin=>InitialVoltage(part,pin));
            AssemblyLinearPassStamp.Register(part,(key,unit,initial,lo,hi,probe,residual)=>State(part,key,unit,initial,lo,hi,probe,residual),pin=>InitialVoltage(part,pin));
            AssemblyRelayContactStamp.Register(part,(key,unit,initial,lo,hi,probe,residual)=>State(part,key,unit,initial,lo,hi,probe,residual));
            AssemblyDielectricStamp.Register(part,(key,unit,initial,lo,hi,probe,residual)=>State(part,key,unit,initial,lo,hi,probe,residual),pin=>InitialVoltage(part,pin));
            AssemblyAnalogStates.Register(part,(key,unit,initial,lo,hi,probe,residual)=>State(part,key,unit,initial,lo,hi,probe,residual),pin=>InitialVoltage(part,pin));
            var e=part.Instrumented;
            var c=part.Coupled;
            if(e?.Temperature!=null) State(part,"temperature","K",part.Environment.Before,e.Model["minimumKelvin"],e.Model["maximumKelvin"],300,1e-8);
            if(e?.Photodiode!=null) State(part,"photocurrent","A",e.Photodiode.PhotoTarget(part.Drive.Before),0,e.Model["responsivity"]*e.Model["maximumIncidentW"],1e-5,1e-10);
            if(e?.Hall!=null)
            {
                double supply=InitialVoltage(part,"VCC")-InitialVoltage(part,"GND");
                double initial=e.Hall.Target(part.Drive.Before,supply);
                State(part,"internal-source","V",initial,0,e.Model["maximumSupply"],1,1e-7);
            }
            if(e?.Connector!=null)
                foreach(var path in e.Connector.Paths) State(part,path.Id+".temperature","K",part.Environment.Before,e.Model["minimumKelvin"],e.Model["maximumKelvin"],300,1e-8);
            if(e?.Regulator!=null) State(part,"junction","K",part.Environment.Before,e.Model["minimumKelvin"],e.Model["maximumKelvin"],300,1e-8);
            if(e?.Buck!=null)
            {
                State(part,"inductor-current","A",0,-e.Model["maximumAmps"],e.Model["maximumAmps"],1,1e-7);
                State(part,"construction-temperature","K",part.Environment.Before,e.Model["minimumKelvin"],e.Model["maximumKelvin"],300,1e-8);
            }
            if(e?.Amplifier!=null)
            {
                if(e.Family==InstrumentedFamily.InstrumentationAmplifier)
                {
                    State(part,"rg1-current","A",0,-100,100,.001,1e-7);
                    State(part,"rg2-current","A",0,-100,100,.001,1e-7);
                }
                double initialNegative=InitialVoltage(part,"V-"),initialPositive=InitialVoltage(part,"V+");
                e.Amplifier.RequireSupply(initialNegative,initialPositive);
                double initialSource=InitialVoltage(part,"OUT")-initialNegative;
                InstrumentedInputs.Range(initialSource,0,initialPositive-initialNegative,"Explicit initial amplifier output source");
                State(part,"first-state","V",initialSource,-e.Model["maximumSupplySpan"],e.Model["maximumSupplySpan"],1,1e-7);
                State(part,"second-state","V",initialSource,-e.Model["maximumSupplySpan"],e.Model["maximumSupplySpan"],1,1e-7);
            }
            if(c?.Relay!=null)
            {
                var r=c.Relay;
                double lambdaLimit=r.Value("maximumTesla")*r.Value("turns")*r.Value("coreArea");
                State(part,"linkage","V.s",c.RelayContacts?.InitialLinkage(r)??0,-lambdaLimit,lambdaLimit,lambdaLimit,1e-7);
                State(part,"position","m",c.RelayContacts?.InitialPosition(r)??0,0,r.Value("travel"),r.Value("travel"),1e-10);
                State(part,"velocity","m/s",c.RelayContacts?.Value("initialVelocity")??0,-100,100,.1,1e-7);
            }
            if(c?.Optocoupler!=null)
            {
                var o=c.Optocoupler;
                double maximum=o.ChargeInjectionAmps(o.Value("maximumLedAmps"))*o.Value("saturatedLifetime");
                State(part,"base-charge","C",0,0,Math.Max(maximum,1e-15),Math.Max(maximum,1e-12),1e-10);
            }
            if(c?.Fuse!=null) State(part,"enthalpy","J",0,0,c.Fuse.MaximumEnthalpy,Math.Max(c.Fuse.FinishMeltingJoules,.001),1e-8);
        }
        private double InitialVoltage(AssemblyComponent part,string pin)
        {
            string node=part.Node(pin);
            return Document.Nodes.Single(n=>n.Id==node).InitialVolts;
        }
        public int Index(string key) => _index.TryGetValue(key,out var index)?index:throw new ArgumentException("Unknown assembly variable: "+key);
        public double[] Initial() => _variables.Select(v=>v.Initial).ToArray();
        public double Node(double[] vector,string node) => node=="0"?0:vector[Index("node."+node)];
        public double Pin(double[] vector,AssemblyComponent part,string pin) => Node(vector,part.Node(pin));
        public double State(double[] vector,AssemblyComponent part,string key) => vector[Index(part.Id+"."+key)];
        public double MaximumFeasibleFraction(double[] x,double[] direction)
        {
            double fraction=1;
            for(int i=0;i<Count;i++)
            {
                if(direction[i]>0) fraction=Math.Min(fraction,(_variables[i].Maximum-x[i])/direction[i]);
                if(direction[i]<0) fraction=Math.Min(fraction,(_variables[i].Minimum-x[i])/direction[i]);
            }
            return Math.Max(0,Math.Min(1,fraction));
        }
    }
    public sealed class AssemblyMemory
    {
        private readonly IReadOnlyDictionary<string,double> _values;
        private readonly Dictionary<string,DigitalPotentiometerIc> _digital;
        public AssemblyMemory(IEnumerable<KeyValuePair<string,double>> values=null,IEnumerable<KeyValuePair<string,DigitalPotentiometerIc>> digital=null)
        {
            _digital=(digital??Array.Empty<KeyValuePair<string,DigitalPotentiometerIc>>()).ToDictionary(p=>p.Key,p=>p.Value.Clone(),StringComparer.Ordinal);
            _values=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>((values??Array.Empty<KeyValuePair<string,double>>()).ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal));
        }
        public Dictionary<string,DigitalPotentiometerIc> CopyDigital() => _digital.ToDictionary(p=>p.Key,p=>p.Value.Clone(),StringComparer.Ordinal);
        public DigitalPotentiometerIc Digital(string id) => _digital.TryGetValue(id,out var ic)?ic.Clone():null;
        public double Get(string key,double fallback=0) => _values.TryGetValue(key,out var value)?value:fallback;
        public Dictionary<string,double> Copy() => _values.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
    }
    internal sealed class AssemblyInterval
    {
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public double Midpoint => Start+(End-Start)*.5;
        public double[] Previous { get; }
        public AssemblyMemory Memory { get; }
        public AssemblyInterval(double start,double end,double[] previous,AssemblyMemory memory)
        {
            Start=start;
            End=end;
            Previous=(double[])previous.Clone();
            Memory=memory;
        }
    }
}
