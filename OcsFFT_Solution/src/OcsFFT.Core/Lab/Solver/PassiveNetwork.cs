using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Derived netlist with private internal nodes; authoritative user
    /// connectivity is never changed by passive equivalent-circuit expansion.</summary>
    public sealed partial class PassiveNetwork
    {
        public CircuitGraph Graph { get; }=new CircuitGraph();
        public List<LabElement> Elements { get; }=new List<LabElement>();
        public List<PassiveTerminalBinding> TerminalBindings { get; }=new List<PassiveTerminalBinding>();
        public List<NonlinearStorageBinding> StorageBindings { get; }=new List<NonlinearStorageBinding>();
        public List<ResistorThermalBinding> ThermalBindings { get; }=new List<ResistorThermalBinding>();
        private const string Prefix="$passive.";
        private readonly HashSet<ComponentInstanceId> _owners=new HashSet<ComponentInstanceId>();
        private NetId Node(ComponentInstanceId owner,string suffix)
        {
            var id=new NetId(Prefix+owner.Value+"."+suffix);
            if(Graph.Net(id)!=null) throw new ArgumentException("Private passive net collision: "+id);
            Graph.AddNet(id,false); return id;
        }
        private void Add(ComponentInstanceId owner,string suffix,ElementKind kind,NetId a,NetId b,ParameterSpec p)
        {
            var id=new ComponentInstanceId(Prefix+owner.Value+"."+suffix);
            if(!_owners.Add(id)) throw new ArgumentException("Private passive element collision: "+id);
            Elements.Add(new LabElement(id,kind,a,b,p));
        }
        public static PassiveNetwork Compile(CircuitGraph graph,IList<LabElement> elements,ValueMap values,double ambientCelsius)
        {
            if(graph==null||elements==null||values==null) throw new ArgumentNullException();
            if(double.IsNaN(ambientCelsius)||double.IsInfinity(ambientCelsius)||ambientCelsius<=-273.15) throw new ArgumentException("Invalid ambient temperature.");
            var network=new PassiveNetwork(); network.Graph.CopySolverReferencePolicy(graph);
            foreach(var net in graph.Nets) network.Graph.AddNet(net.Id,net.IsGround);
            foreach(var e in elements) if(e!=null&&!network._owners.Add(e.Owner)) throw new ArgumentException("Duplicate primitive owner: "+e.Owner);
            foreach(var e in elements)
            {
                if(e==null) continue;
                if(e.PinCarrier!=null)
                {
                    if(network.Graph.Net(e.PinCarrier.StateNet)!=null) throw new ArgumentException("Private PIN carrier net collision.");
                    network.Graph.AddNet(e.PinCarrier.StateNet,false);
                    network.Elements.Add(e); continue;
                }
                if(e.Magnetic!=null)
                {
                    var marker=e.Magnetic;
                    if(marker.ResistanceExpanded) throw new ArgumentException("Magnetic DCR was already expanded; compile from original primitives.");
                    var internalNode=network.Node(e.Owner,"dcr");
                    network.Add(e.Owner,"rw",ElementKind.Resistor,e.NetA,internalNode,marker.Model.Resistance(marker.Index));
                    network.Elements.Add(new LabElement(e.Owner,e.Kind,internalNode,e.NetB,e.Primary,magnetic:marker.Expanded()));
                    network.TerminalBindings.Add(new PassiveTerminalBinding(e.Owner,e.NetA,e.NetB,new[]{e.Owner,new ComponentInstanceId(Prefix+e.Owner.Value+".rw")}));
                    continue;
                }
                PartValue value; PassiveModel model=null;
                if(values.TryGet(e.Owner,out value)) model=value.Passive;
                if(value?.SourceDefinition?.Network!=null)
                {
                    network.AddLiteralSource(e,value);
                    continue;
                }
                if(model==null) { network.Elements.Add(e); continue; }
                if(model.Kind!=e.Kind||e.Primary==null||e.Source!=null||e.SeriesResistance!=null)
                    throw new ArgumentException("Passive model conflicts with primitive: "+e.Owner);
                if(model.Ideal) { network.Elements.Add(e); continue; }
                model.DoubleLayer?.ValidatePrimary(e.Primary);
                model.Oxide?.ValidatePrimary(e.Primary);
                model.Layered?.ValidatePrimary(e.Primary);
                model.Layered?.CheckAmbient(ambientCelsius);
                model.FilmRoll?.ValidatePrimary(e.Primary);
                model.Construction?.ValidatePrimary(e.Primary);
                model.Winding?.ValidatePrimary(e.Primary);
                model.Tuning?.ValidatePrimary(e.Primary);
                int firstPrimitive=network.Elements.Count;
                var a=e.NetA; var b=e.NetB; var start=a;
                if(model["seriesR"].Typ>0)
                {
                    var node=network.Node(e.Owner,"r"); network.Add(e.Owner,"rs",ElementKind.Resistor,start,node,model.Construction!=null?model.Construction.ResistanceAtAmbient(ambientCelsius):model.Winding==null?model["seriesR"]:model.Winding.ResistanceAtAmbient(ambientCelsius)); start=node;
                }
                if(model["seriesL"].Typ>0)
                {
                    var node=network.Node(e.Owner,"l"); network.Add(e.Owner,"ls",ElementKind.Inductor,start,node,model["seriesL"]); start=node;
                }
                var primary=model.Temperature==null?e.Primary:model.Temperature.AtAmbient(e.Primary,ambientCelsius);
                if(e.Kind==ElementKind.Resistor&&model["tcr"].Typ!=0)
                {
                    double factor=1+model["tcr"].Typ*(ambientCelsius-25);
                    if(factor<=0) throw new ArgumentException("Resistor TCR extrapolation produced nonpositive resistance: "+e.Owner);
                    var adjusted=new ParameterSpec(primary.Name,primary.Unit,primary.Min*factor,primary.Typ*factor,primary.Max*factor,primary.Provenance);
                    if(primary.FrequencyValidity!=null) adjusted.ValidWithinFrequency(primary.FrequencyValidity.Min??0,primary.FrequencyValidity.Max??double.MaxValue);
                    primary=adjusted;
                }
                network.Add(e.Owner,"main",e.Kind,start,b,primary);
                if(model.NonlinearStorage!=null) network.StorageBindings.Add(new NonlinearStorageBinding(e.Owner,
                    new ComponentInstanceId(Prefix+e.Owner.Value+".main"),primary,model.NonlinearStorage));
                if(model.Thermal!=null) network.ThermalBindings.Add(new ResistorThermalBinding(e.Owner,
                    new ComponentInstanceId(Prefix+e.Owner.Value+".main"),e.Primary,model["tcr"],model.Thermal,ambientCelsius));
                if(model["parallelC"].Typ>0) network.Add(e.Owner,"cp",ElementKind.Capacitor,a,b,model["parallelC"]);
                if(model["parallelR"].Typ>0) network.Add(e.Owner,"rp",ElementKind.Resistor,model.LeakageAcrossPrimary?start:a,b,model["parallelR"]);
                if(model["absorptionC"].Typ>0)
                {
                    var node=network.Node(e.Owner,"da");
                    network.Add(e.Owner,"daR",ElementKind.Resistor,start,node,model["absorptionR"]);
                    network.Add(e.Owner,"daC",ElementKind.Capacitor,node,b,model["absorptionC"]);
                }
                var owned=new List<ComponentInstanceId>();
                for(int index=firstPrimitive;index<network.Elements.Count;index++) owned.Add(network.Elements[index].Owner);
                network.TerminalBindings.Add(new PassiveTerminalBinding(e.Owner,a,b,owned));
                // Zero-ampere readout branch: records terminal voltage under
                // the user component ID with exactly zero electrical loading.
                var read=ParameterSpec.Exact("Iread","A",0,new Provenance(SourceKind.UserDefined,"Exact zero-current voltage readout; no physical parasitic"));
                network.Elements.Add(new LabElement(e.Owner,ElementKind.CurrentSource,a,b,null,read));
            }
            JunctionStorageNetwork.Bind(network,graph,values);
            return network;
        }
    }
}
