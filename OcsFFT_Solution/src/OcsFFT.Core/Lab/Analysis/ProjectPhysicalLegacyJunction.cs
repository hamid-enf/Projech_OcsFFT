using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class ProjectPhysicalLegacyJunction
    {
        public static AssemblyComponent Compile(LabProject project,ComponentInstance component,PartTemplate template,PartValue value,string solver,Placement pose,Func<string,string> node,Dictionary<string,PinId> owners)
        {
            if(value.Junction?.Rgb!=null) return ProjectPhysicalRgbJunction.Compile(project,component,template,value,solver,pose,node,owners);
            string anode=component.HasPin("anode")?"anode":component.HasPin("A")?"A":null;
            string cathode=component.HasPin("cathode")?"cathode":component.HasPin("K")?"K":null;
            if(component.Pins.Count!=2||anode==null||cathode==null) throw new ArgumentException("Only explicitly named actual anode/cathode junctions may use the adapter; no index-inferred polarity or RGB/common-terminal flattening.");
            var law=InfrastructureJunctionLaw.From(value,project.AmbientCelsius);
            law.Optics?.Model.ValidatePackage(component.Definition.Value,template.Footprint);
            var a=project.Graph.NetOf(PinId.Of(component.Id,anode));
            var k=project.Graph.NetOf(PinId.Of(component.Id,cathode));
            var network=new AssemblyInfrastructure(new[] {
                new InfrastructureNode("anode",component.Id+":A","A",project.PhysicalSettings.Initial(a)),
                new InfrastructureNode("cathode",component.Id+":K","K",project.PhysicalSettings.Initial(k))
            },new[] {
                new InfrastructureBranch("junction",component.Id.Value,InfrastructureBranchKind.Junction,"anode","cathode",0,"Original retained independent junction conduction and declared charge/population/optical construction; not package-inferred",SourceKind.UserDefined,junctionLaw:law)
            },"Actual legacy junction conduction in the common nodal solve. Every Is/n/Rs and any explicitly declared voltage/breakdown parameters retain their original exact evidence. No avalanche breakdown or finite terminal-voltage window is inferred for a bare Shockley law. Only original explicitly declared charge, population and stationary optical collection are used; no self-heating, undeclared efficiency or manufacturer qualification is fabricated.",new[] {
                new InfrastructurePhysicalLead("A",-template.Footprint.PinPitchM*.5,0,0,template.Footprint.LeadDiameterM*.5,"Independent retained junction footprint and actual anode identity; not manufacturer CAD"),
                new InfrastructurePhysicalLead("K",template.Footprint.PinPitchM*.5,0,0,template.Footprint.LeadDiameterM*.5,"Independent retained junction footprint and actual cathode identity; not manufacturer CAD")
            });
            owners.Add(solver+":A",PinId.Of(component.Id,anode));
            owners.Add(solver+":K",PinId.Of(component.Id,cathode));
            return new AssemblyComponent(solver,null,null,.1,template.Footprint.BodyLengthM,template.Footprint.BodyWidthM,template.Footprint.BodyHeightM,null,null,AssemblyDrive.Constant(0),AssemblyDrive.Constant(project.AmbientCelsius+273.15),
                new AssemblyPose(pose.X,pose.Y,pose.Z,pose.RotationRadians*180/Math.PI),new[] {new KeyValuePair<string,string>("A",node(anode)),new KeyValuePair<string,string>("K",node(cathode))},infrastructure:network);
        }
    }
}
