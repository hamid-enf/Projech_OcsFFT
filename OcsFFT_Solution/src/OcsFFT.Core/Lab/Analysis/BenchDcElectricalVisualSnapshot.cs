using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>Detached observations from an already accepted DC solution.
    /// Reading these values never assembles or runs another operating point.</summary>
    public sealed partial class BenchDcElectricalVisualSnapshot
    {
        private readonly BenchElectricalVisualItem[] _items;
        public int MissingItems { get; }
        public int OmittedByLimit { get; }
        public double? SolverResidual { get; }
        public int SolverIterations { get; }
        public string OriginalPointDiagnostics { get; }
        private BenchDcElectricalVisualSnapshot(List<BenchElectricalVisualItem> items,int missing,int omitted,OperatingPointResult op,string diagnostics)
        {
            _items=items.ToArray();
            OriginalPointDiagnostics=diagnostics;
            MissingItems=missing;
            OmittedByLimit=omitted;
            SolverResidual=double.IsFinite(op.Residual)?op.Residual:(double?)null;
            SolverIterations=op.Iterations;
        }
        public BenchElectricalVisualFrame Frame(double voltageReference,double currentReference)
        {
            if(!double.IsFinite(voltageReference)||voltageReference<=0||!double.IsFinite(currentReference)||currentReference<=0)
                throw new ArgumentException("DC visual magnitude references must be finite and positive.");
            var remapped=new List<BenchElectricalVisualItem>(_items.Length);
            foreach(var item in _items)
                remapped.Add(new BenchElectricalVisualItem(item.Id,item.TargetKind,item.Orientation,item.VoltageVolts,item.CurrentAmps,
                    voltageReference,currentReference,item.Qualification));
            return BenchElectricalVisualFrame.StaticOperatingPoint(remapped,MissingItems,OmittedByLimit,voltageReference,currentReference);
        }
        public static BenchDcElectricalVisualSnapshot Capture(OperatingPointResult op,IList<LabElement> elements,IList<DiodeElement> diodes,
            CircuitGraph graph,ValueMap values,BreadboardWorkspace boards,IReadOnlyList<PassiveTerminalBinding> bindings,
            DcPowerSupply supply,SignalGenerator generator,BenchOscilloscope scope)
        {
            if(op==null||!op.Ok||op.System==null||op.X==null) throw new ArgumentException("DC graphics require a successful original operating-point result.");
            if(elements==null||diodes==null||graph==null||values==null||boards==null) throw new ArgumentNullException();
            if(op.System.A==null||op.System.A.GetLength(0)!=op.System.A.GetLength(1))
                throw new ArgumentException("Original DC system matrix is unavailable or nonsquare.");
            if(op.X.Length!=op.System.Order||op.System.NodeRows<0||op.System.BranchRows<0
                ||op.System.NodeRows+op.System.BranchRows!=op.System.Order)
                throw new ArgumentException("Original DC solution dimensions do not match the accepted system.");
            if(op.System.RowNet==null||op.System.RowNet.Length<op.System.NodeRows
                ||op.System.RowLabels==null||op.System.RowLabels.Length!=op.X.Length)
                throw new ArgumentException("Original DC row identity metadata is incomplete; current rows must not be guessed.");
            for(int row=op.System.NodeRows;row<op.X.Length;row++)
            {
                string identity=op.System.RowLabels[row];
                if(string.IsNullOrEmpty(identity)||!identity.StartsWith("branch:",StringComparison.Ordinal)||identity.Length==7)
                    throw new ArgumentException("Original DC branch row has no explicit owner identity.");
            }
            foreach(double accepted in op.X)
                if(!double.IsFinite(accepted)) throw new ArgumentException("Original DC solution contains a nonfinite unknown.");
            var currents=new Dictionary<ComponentInstanceId,double?>();
            var voltages=new Dictionary<ComponentInstanceId,double?>();
            var rules=new Dictionary<ComponentInstanceId,string>();
            var terminals=new Dictionary<ComponentInstanceId,Tuple<NetId,NetId>>();
            var branchCurrents=BranchCurrents(op);
            foreach(var element in elements)
            {
                if(element==null) continue;
                double v=op.VoltageBetween(element.NetA,element.NetB);
                double? voltage=Finite(v),current=null;
                if(voltage.HasValue)
                {
                    switch(element.Kind)
                    {
                        case ElementKind.Resistor: current=Finite(v*element.Conductance); break;
                        case ElementKind.Capacitor: current=0; break;
                        case ElementKind.CurrentSource: current=Finite(element.Source.Typ); break;
                        case ElementKind.VoltageSource:
                            if(branchCurrents.TryGetValue(element.Owner,out var sourceCurrent)) current=sourceCurrent;
                            break;
                        case ElementKind.Inductor:
                            current=branchCurrents.TryGetValue(element.Owner,out var magneticCurrent)?magneticCurrent:Finite(v*IdealShort.Conductance);
                            break;
                    }
                }
                if(!currents.TryAdd(element.Owner,current)) throw new ArgumentException("Duplicated DC graphics primitive: "+element.Owner);
                rules.Add(element.Owner,DcPrimitiveRule(element.Kind,branchCurrents.ContainsKey(element.Owner)));
                voltages.Add(element.Owner,voltage);
                terminals.Add(element.Owner,Tuple.Create(element.NetA,element.NetB));
            }
            foreach(var diode in diodes)
            {
                double voltage=op.VoltageBetween(diode.Anode,diode.Cathode),conductance;
                double? v=Finite(voltage);
                double? current=v.HasValue?Finite(diode.Pin!=null?diode.Pin.Law.Accepted(voltage,diode.Pin.Charge(op.System,op.X)).TerminalAmps:diode.Model.Current(voltage,out conductance)):null;
                if(!currents.TryAdd(diode.Owner,current)) throw new ArgumentException("Duplicated DC graphics diode identity.");
                rules.Add(diode.Owner,"Original diode terminal-law current evaluated at accepted anode-minus-cathode voltage; no new bias solve or thermal equilibrium.");
                voltages.Add(diode.Owner,v);
                terminals.Add(diode.Owner,Tuple.Create(diode.Anode,diode.Cathode));
            }
            var passive=new Dictionary<ComponentInstanceId,PassiveTerminalBinding>();
            if(bindings!=null) foreach(var binding in bindings)
                if(binding==null||!passive.TryAdd(binding.Owner,binding)) throw new ArgumentException("Invalid DC passive terminal binding.");
            var items=new List<BenchElectricalVisualItem>();
            int missing=0,omitted=0;
            void Add(string id,BenchVisualTargetKind kind,string orientation,ComponentInstanceId owner,string qualification,double? overriddenCurrent=null,bool overrideCurrent=false)
            {
                if(items.Count>=BenchElectricalVisualFrame.MaximumItems) { omitted++; return; }
                if(!voltages.TryGetValue(owner,out var v)) { missing++; return; }
                currents.TryGetValue(owner,out var i);
                items.Add(new BenchElectricalVisualItem(id,kind,orientation,v,overrideCurrent?overriddenCurrent:i,5,.02,
                    "Static accepted DC operating point; no physical acquisition timestamp or animated phase. "
                    +(rules.TryGetValue(owner,out var rule)?rule+" ":"")+qualification));
            }
            var parts=new List<ComponentInstance>(graph.Components);
            parts.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Id.Value,b.Id.Value));
            foreach(var part in parts)
            {
                if(part.Pins.Count!=2||PartLibrary.Find(part.Definition)==null) continue;
                string orientation=part.Pins[0].Name+" → "+part.Pins[1].Name;
                NetId a=graph.NetOf(PinId.Of(part.Id,part.Pins[0].Name)),b=graph.NetOf(PinId.Of(part.Id,part.Pins[1].Name));
                if(!terminals.TryGetValue(part.Id,out var pair)||pair.Item1!=a||pair.Item2!=b) { missing++; continue; }
                if(passive.TryGetValue(part.Id,out var binding))
                    Add(part.Id.Value,BenchVisualTargetKind.Component,orientation,part.Id,"Input current sums compiler-owned physical paths; zero-current voltage readout excluded.",
                        binding.TerminalA==a&&binding.TerminalB==b?SumDcTerminal(binding,binding.TerminalA,currents,terminals):null,true);
                else
                {
                    bool nonideal=values.TryGet(part.Id,out var value)&&value.Passive!=null&&!value.Passive.Ideal;
                    Add(part.Id.Value,BenchVisualTargetKind.Component,orientation,part.Id,
                        "DC capacitors are open, inductors use the actual branch or declared finite-short convention; no charging transient or thermal equilibrium is inferred.",null,nonideal);
                }
            }
            foreach(var jumper in boards.Jumpers)
            {
                var owner=new ComponentInstanceId("$pbb.jumper."+jumper.Id);
                Add(jumper.Id,BenchVisualTargetKind.Jumper,"start → end",owner,"Conductor resistance drop; endpoint contacts excluded. DC series-inductor finite-short drop, when present, is added below.");
                if(jumper.Conductor!=null&&jumper.Conductor.Inductance.Typ>0&&items.Count>0)
                {
                    int index=items.Count-1;
                    var prior=items[index];
                    if(prior.Id!=jumper.Id||prior.TargetKind!=BenchVisualTargetKind.Jumper) continue;
                    voltages.TryGetValue(new ComponentInstanceId(owner.Value+".L"),out var l);
                    double? total=prior.VoltageVolts.HasValue&&l.HasValue?Finite(prior.VoltageVolts.Value+l.Value):null;
                    items[index]=new BenchElectricalVisualItem(prior.Id,prior.TargetKind,prior.Orientation,total,prior.CurrentAmps,5,.02,prior.Qualification);
                }
            }
            void Lead(string id,NetId terminal,bool connected)
            {
                if(connected) Add(id,BenchVisualTargetKind.InstrumentLead,"instrument → breadboard endpoint",
                    BreadboardPhysicalNetworkBuilder.InstrumentLeadOwner(terminal),"Actual finite lead-resistance drop, not tip voltage to earth; solved current remains meaningful with display/output OFF.");
            }
            if(supply!=null) foreach(var c in supply.Channels)
            {
                Lead("$supply:"+c.Number+":p",DcSupplyNetwork.Terminal(c.Number,true),c.Positive.HasValue);
                Lead("$supply:"+c.Number+":n",DcSupplyNetwork.Terminal(c.Number,false),c.Negative.HasValue);
            }
            if(generator!=null) foreach(var c in generator.Channels)
            {
                Lead("$generator:"+c.Number+":p",GeneratorNetwork.Terminal(c.Number,true),c.Positive.HasValue);
                Lead("$generator:"+c.Number+":n",GeneratorNetwork.Terminal(c.Number,false),c.Negative.HasValue);
            }
            if(scope!=null) foreach(var c in scope.Channels)
            {
                Lead("$scope:"+c.Number+":p",BenchScopeNetwork.Terminal(c.Number,true),c.Tip.HasValue);
                Lead("$scope:"+c.Number+":g",BenchScopeNetwork.Terminal(c.Number,false),c.Ground.HasValue);
            }
            return new BenchDcElectricalVisualSnapshot(items,missing,omitted,op,
                DescribeOriginalDcPoint(op,items,passive,currents,terminals));
        }
        private static string DcPrimitiveRule(ElementKind kind,bool originalBranch)
        {
            switch(kind)
            {
                case ElementKind.Resistor:
                    return "Current is accepted terminal voltage times original declared conductance, including explicit finite ideal-short substitution when declared.";
                case ElementKind.Capacitor:
                    return "Capacitor is open in this DC model: current is exactly zero, not an inferred charging sample.";
                case ElementKind.Inductor:
                    return originalBranch?"Inductor current is read from its original exact DC branch row."
                        :"Inductor current follows the original finite-short DC conductance convention, not a stored magnetic history.";
                case ElementKind.VoltageSource:
                    return originalBranch?"Voltage-source current is read from its original accepted A-to-B branch row."
                        :"Original voltage-source branch current row unavailable; current remains undetermined.";
                case ElementKind.CurrentSource:
                    return "Independent source current uses its original declared A-to-B DC source parameter.";
                default:
                    return "No supported original DC current rule; current remains undetermined rather than guessed.";
            }
        }
        private static Dictionary<ComponentInstanceId,double?> BranchCurrents(OperatingPointResult op)
        {
            var result=new Dictionary<ComponentInstanceId,double?>();
            var system=op.System;
            if(system.RowLabels==null||system.NodeRows<0||system.NodeRows>op.X.Length) return result;
            for(int row=system.NodeRows;row<op.X.Length&&row<system.RowLabels.Length;row++)
            {
                string label=system.RowLabels[row];
                if(label==null||!label.StartsWith("branch:",StringComparison.Ordinal)) continue;
                var owner=new ComponentInstanceId(label.Substring(7));
                if(!result.TryAdd(owner,Finite(op.X[row]))) throw new ArgumentException("Duplicate DC current row.");
            }
            return result;
        }
        private static double? Finite(double value) { return double.IsFinite(value)?value:(double?)null; }
    }
}
