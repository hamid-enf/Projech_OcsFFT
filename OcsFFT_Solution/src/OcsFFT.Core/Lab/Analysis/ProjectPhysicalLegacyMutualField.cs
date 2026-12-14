using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class ProjectPhysicalLegacyMutualField
    {
        public static AssemblyComponent Compile(LabProject project,ComponentInstance component,PartTemplate template,PartValue value,string solver,Placement pose,Func<string,string> node,Dictionary<string,PinId> owners)
        {
            var magnetic=value.Magnetic??throw new ArgumentException("Independent original coupled-winding construction required.");
            if(magnetic.Transformer!=null) throw new ArgumentException("Full retained transformer must use its independent construction adapter, not be reduced to an L/k summary.");
            magnetic.ValidatePrimary(value.Primary);
            var primary=RetainedPhysicalScalar.Exact(value.Primary);
            var coupling=RetainedPhysicalScalar.Exact(magnetic.Coupling);
            var windingIds=Enumerable.Range(0,magnetic.WindingCount).Select(i=>"winding-"+i).ToArray();
            var field=new InfrastructureMutualField("shared-core",windingIds,Enumerable.Range(0,magnetic.WindingCount).Select(magnetic.Ratio).ToArray(),Enumerable.Range(0,magnetic.WindingCount).Select(magnetic.DotSign).ToArray(),primary,coupling,
                "Original independent linear shared-core model. Positive leakage plus rank-one magnetizing field; no hysteresis/saturation/core-loss/temperature/insulation law is inferred.",RetainedPhysicalScalar.Exact(magnetic.TurnsRatio),Enumerable.Range(0,magnetic.WindingCount).Select(i=>RetainedPhysicalScalar.Exact(magnetic.Resistance(i))).ToArray());
            var nodes=new List<InfrastructureNode>();
            var branches=new List<InfrastructureBranch>();
            var leads=new List<InfrastructurePhysicalLead>();
            var links=new List<KeyValuePair<string,string>>();
            int pinIndex=0;
            for(int winding=0;winding<magnetic.WindingCount;winding++)
            {
                string dot=MagneticCircuitCompiler.Pin(winding,true),end=MagneticCircuitCompiler.Pin(winding,false);
                foreach(string pin in new[] {dot,end})
                {
                    if(!component.HasPin(pin)) throw new ArgumentException("Actual magnetic winding pin is absent: "+pin);
                    var main=project.Graph.NetOf(PinId.Of(component.Id,pin));
                    nodes.Add(new InfrastructureNode(pin,component.Id+":"+pin,pin,project.PhysicalSettings.Initial(main)));
                    links.Add(new KeyValuePair<string,string>(pin,node(pin)));
                    owners.Add(solver+":"+pin,PinId.Of(component.Id,pin));
                    double x=(pinIndex/(2.0*magnetic.WindingCount-1)-.5)*template.Footprint.PinPitchM;
                    leads.Add(new InfrastructurePhysicalLead(pin,x,0,0,template.Footprint.LeadDiameterM*.5,"Original explicit winding dot/end order; physical envelope remains independent of the mutual matrix"));
                    pinIndex++;
                }
                string internalNode="copper-"+winding;
                var net=project.Graph.NetOf(PinId.Of(component.Id,dot));
                nodes.Add(new InfrastructureNode(internalNode,component.Id+":winding-internal-"+winding,null,project.PhysicalSettings.Initial(net)));
                var resistance=RetainedPhysicalScalar.Exact(magnetic.Resistance(winding));
                branches.Add(new InfrastructureBranch("copper-"+winding,component.Id+":winding-copper-"+winding,InfrastructureBranchKind.Resistance,dot,internalNode,resistance.Selected,resistance.Reference,resistance.Source,
                    originalMinimum:resistance.Minimum,originalMaximum:resistance.Maximum,evidenceUncertaintyPercent:resistance.UncertaintyPercent));
                branches.Add(new InfrastructureBranch(windingIds[winding],component.Id+":winding-field-"+winding,InfrastructureBranchKind.Inductance,internalNode,end,field.Inductance(winding,winding),field.Basis,SourceKind.UserDefined));
            }
            if(component.Pins.Count!=links.Count) throw new ArgumentException("No extra original magnetic terminal may be discarded.");
            var network=new AssemblyInfrastructure(nodes,branches,magnetic.Describe(),leads,new[] {field});
            var f=template.Footprint;
            return new AssemblyComponent(solver,null,null,.1,f.BodyLengthM,f.BodyWidthM,f.BodyHeightM,null,null,AssemblyDrive.Constant(0),AssemblyDrive.Constant(project.AmbientCelsius+273.15),
                new AssemblyPose(pose.X,pose.Y,pose.Z,pose.RotationRadians*180/Math.PI),links,infrastructure:network);
        }
    }
}
