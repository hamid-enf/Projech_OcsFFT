using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class ProjectPhysicalLinearPassive
    {
        public static AssemblyComponent Compile(LabProject project,ComponentInstance component,PartTemplate template,PartValue value,string solver,Placement pose,Func<string,string> node,Dictionary<string,PinId> owners)
        {
            var model=value.Passive??throw new ArgumentException("A complete retained linear passive equivalent is required.");
            if(component.Pins.Count!=2||value.Primary?.IsExact!=true||value.SourceDefinition!=null||value.Junction!=null||value.Magnetic!=null||value.Potentiometer!=null)
                throw new ArgumentException("A retained linear two-terminal equivalent requires exact attributed primary values and no competing junction/magnetic/source network.");
            ProjectPhysicalPassiveInputs.RequireExact(value);
            var graph=new CircuitGraph();
            var a=new NetId("a");
            var b=new NetId("b");
            graph.AddNet(a,false);
            graph.AddNet(b,false);
            var values=new ValueMap();
            values.Set(component.Id,value);
            var source=new LabElement(component.Id,model.Kind,a,b,value.Primary);
            var expanded=PassiveNetwork.Compile(graph,new[] {source},values,project.AmbientCelsius);
            var storage=expanded.StorageBindings.ToDictionary(binding=>binding.Primitive,binding=>InfrastructureStorageLaw.From(binding.Model));
            var thermal=expanded.ThermalBindings.ToDictionary(binding=>binding.Primitive,binding=>InfrastructureThermalLaw.From(binding));

            var aliases=new Dictionary<NetId,string> {{a,"a"},{b,"b"}};
            var nodes=new List<InfrastructureNode> {
                new InfrastructureNode("a",component.Id+":"+component.Pins[0].Name,"P",project.PhysicalSettings.Initial(project.Graph.NetOf(PinId.Of(component.Id,component.Pins[0].Name)))),
                new InfrastructureNode("b",component.Id+":"+component.Pins[1].Name,"N",project.PhysicalSettings.Initial(project.Graph.NetOf(PinId.Of(component.Id,component.Pins[1].Name))))
            };
            string Alias(NetId net)
            {
                if(aliases.TryGetValue(net,out var existing)) return existing;
                string next="internal"+aliases.Count.ToString(CultureInfo.InvariantCulture);
                aliases.Add(net,next);
                nodes.Add(new InfrastructureNode(next,net.Value,null,0));
                return next;
            }
            var branches=new List<InfrastructureBranch>();
            foreach(var element in expanded.Elements)
            {
                if(element.Kind==ElementKind.CurrentSource&&element.Source?.IsExact==true&&element.Source.Typ==0&&element.Owner==component.Id) continue;
                if(element.RequiredStorageLaw!=null||element.Magnetic!=null||element.PinCarrier!=null||element.SeriesResistance!=null||element.Source!=null) throw new ArgumentException("Expanded passive contains an unsupported state/source binding.");
                var parameter=element.Primary??throw new ArgumentException("Missing retained equivalent coefficient.");
                if(!parameter.IsExact||!double.IsFinite(parameter.Typ)||parameter.Typ<=0) throw new ArgumentException("Exact positive linear-equivalent coefficient required.");
                var kind=element.Kind switch {
                    ElementKind.Resistor=>InfrastructureBranchKind.Resistance,
                    ElementKind.Capacitor=>InfrastructureBranchKind.Capacitance,
                    ElementKind.Inductor=>InfrastructureBranchKind.Inductance,
                    _=>throw new ArgumentException("Only retained R/C/L equivalent branches are supported in this adapter.")
                };
                if(parameter.FrequencyValidity!=null) throw new ArgumentException("Frequency-qualified legacy equivalent needs a declared supported campaign; it cannot silently claim unrestricted transient validity.");
                branches.Add(new InfrastructureBranch("e"+branches.Count.ToString(CultureInfo.InvariantCulture),element.Owner.Value,kind,Alias(element.NetA),Alias(element.NetB),parameter.Typ,
                    parameter.Provenance.Reference+" | "+parameter.Provenance.PageOrFigure+" | "+parameter.Provenance.Revision,parameter.Provenance.Source,
                    storageLaw:storage.TryGetValue(element.Owner,out var nonlinear)?nonlinear:null,
                    thermalLaw:thermal.TryGetValue(element.Owner,out var heated)?heated:null,
                    evidenceUncertaintyPercent:parameter.Provenance.UncertaintyPct));
            }
            var footprint=template.Footprint;
            var construction=new AssemblyInfrastructure(nodes,branches,"Retained actual legacy passive network: "+component.Id+" | "+model.Technology+". All ESR/ESL, terminal shunts, primary-side leakage and absorption topology are preserved through the existing equivalent compiler. Internal capacitor potentials and ideal series-inductor currents initialize at zero; external node initials remain explicit. All accepted nonlinear charge/flux curves and resistor thermal/TCR laws are independent retained branch laws. Static construction/ambient adjustments are evaluated by the original compiler. No hidden series resistance, gmin or typical-value substitution.",new[] {
                new InfrastructurePhysicalLead("P",-footprint.PinPitchM*.5,0,0,footprint.LeadDiameterM*.5,"Retained independent legacy footprint pitch and lead diameter; not manufacturer CAD"),
                new InfrastructurePhysicalLead("N",footprint.PinPitchM*.5,0,0,footprint.LeadDiameterM*.5,"Retained independent legacy footprint pitch and lead diameter; not manufacturer CAD")
            });
            owners.Add(solver+":P",PinId.Of(component.Id,component.Pins[0].Name));
            owners.Add(solver+":N",PinId.Of(component.Id,component.Pins[1].Name));
            return new AssemblyComponent(solver,null,null,.1,footprint.BodyLengthM,footprint.BodyWidthM,footprint.BodyHeightM,null,null,AssemblyDrive.Constant(0),AssemblyDrive.Constant(project.AmbientCelsius+273.15),
                new AssemblyPose(pose.X,pose.Y,pose.Z,pose.RotationRadians*180/Math.PI),new[] {new KeyValuePair<string,string>("P",node(component.Pins[0].Name)),new KeyValuePair<string,string>("N",node(component.Pins[1].Name))},infrastructure:construction);
        }
    }
}
