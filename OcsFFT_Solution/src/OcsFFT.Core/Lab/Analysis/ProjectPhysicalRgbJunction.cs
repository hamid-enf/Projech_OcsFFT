using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class ProjectPhysicalRgbJunction
    {
        public static AssemblyComponent Compile(LabProject project,ComponentInstance component,PartTemplate template,PartValue value,string solver,Placement pose,Func<string,string> node,Dictionary<string,PinId> owners)
        {
            var rgb=value.Junction?.Rgb??throw new ArgumentException("Actual original independent RGB construction required.");
            if(!RgbLedModel.IsDefinition(component.Definition.Value)||template.Footprint.Style!=FootprintStyle.RgbLedRadial)
                throw new ArgumentException("RGB junctions need their independent four-pin package, not a two-pin body substitution.");
            string[] pins={"red","common","green","blue"};
            if(component.Pins.Count!=4||pins.Any(pin=>!component.HasPin(pin))) throw new ArgumentException("Four explicit RGB color/common pin identities required.");
            if(!component.Pins.Select(p=>p.Name).SequenceEqual(pins,StringComparer.Ordinal))
                throw new ArgumentException("Actual RGB inline lead order conflicts with its declared red/common/green/blue package; the board pin pattern cannot be silently reindexed.");
            rgb.ValidateAt(value,project.AmbientCelsius+273.15);
            var nodes=new List<InfrastructureNode>();
            var leads=new List<InfrastructurePhysicalLead>();
            var links=new List<KeyValuePair<string,string>>();
            for(int index=0;index<pins.Length;index++)
            {
                string pin=pins[index];
                var main=project.Graph.NetOf(PinId.Of(component.Id,pin));
                nodes.Add(new InfrastructureNode(pin,component.Id+":"+pin,pin,project.PhysicalSettings.Initial(main)));
                double x=(index/3.0-.5)*template.Footprint.PinPitchM;
                leads.Add(new InfrastructurePhysicalLead(pin,x,0,0,template.Footprint.LeadDiameterM*.5,"Original explicit RGB lead order red/common/green/blue; common polarity is independent electrical data"));
                links.Add(new KeyValuePair<string,string>(pin,node(pin)));
                owners.Add(solver+":"+pin,PinId.Of(component.Id,pin));
            }
            var branches=new List<InfrastructureBranch>();
            for(int channel=0;channel<3;channel++)
            {
                string color=RgbLedModel.ColorPin(channel);
                var original=rgb.Junction(value,channel,project.AmbientCelsius+273.15);
                var law=new InfrastructureJunctionLaw(RetainedPhysicalScalar.Exact(original.SaturationCurrent),RetainedPhysicalScalar.Exact(original.Emission),RetainedPhysicalScalar.Exact(original.SeriesResistance),
                    original.Extension?.ConductionParameters.Select(RetainedPhysicalScalar.Exact).ToArray(),false,original.Extension?.Basis??"Original independent RGB electrical channel",project.AmbientCelsius+273.15,300);
                branches.Add(new InfrastructureBranch(color,component.Id+":"+color,InfrastructureBranchKind.Junction,rgb.CommonAnode?"common":color,rgb.CommonAnode?color:"common",0,
                    "Independent "+color+" Is/n/Rs and explicit common "+(rgb.CommonAnode?"anode":"cathode")+" polarity",SourceKind.UserDefined,junctionLaw:law));
            }
            var network=new AssemblyInfrastructure(nodes,branches,"Actual four-terminal RGB body; three distinct original electrical channels share only the explicit common pin. No optical efficiency, wavelength, colorimetric mixing, thermal coupling or current equalization is inferred.",leads);
            var footprint=template.Footprint;
            return new AssemblyComponent(solver,null,null,.1,footprint.BodyLengthM,footprint.BodyWidthM,footprint.BodyHeightM,null,null,AssemblyDrive.Constant(0),AssemblyDrive.Constant(project.AmbientCelsius+273.15),
                new AssemblyPose(pose.X,pose.Y,pose.Z,pose.RotationRadians*180/Math.PI),links,infrastructure:network);
        }
    }
}
