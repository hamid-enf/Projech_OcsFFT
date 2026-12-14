using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ChargePumpCascadeDesign
    {
        public IReadOnlyList<ChargePumpDesign> Stages { get; }
        public double EnableTieOhms { get; }
        public Provenance EnableEvidence { get; }
        public ChargePumpCascadeDesign(IEnumerable<ChargePumpDesign> stages,double enableTieOhms,Provenance enableEvidence)
        {
            var values=stages?.ToArray()??throw new ArgumentNullException(nameof(stages));
            if(values.Length<2||values.Length>3||values.Any(p=>p==null)) throw new ArgumentException("Two or three independently attributed actual pump stages required.");
            if(!double.IsFinite(enableTieOhms)||enableTieOhms<1||enableTieOhms>1e8) throw new ArgumentException("Explicit finite per-stage EN-to-VDD resistor required.");
            ChargePumpModel.RequireUser(enableEvidence);
            var mode=values[0].Model.Mode;
            if(values.Any(p=>p.Model.Mode!=mode)) throw new ArgumentException("This explicit ladder supports all-inverting floating-return or all-doubling common-return stages; mixed topology is not guessed.");
            if(values.Any(p=>p.Experiment!=ChargePumpExperiment.ColdStart)) throw new ArgumentException("Cascade uses independently enabled cold-start stages, not silently discarded supply/enable/load programs.");
            if(values.Any(p=>p.Duration!=values[0].Duration||p.Step!=values[0].Step)) throw new ArgumentException("Explicit common retained step/duration required across actual cascade stages.");
            foreach(var stage in values.Skip(1))
                if(stage.V("initialInputVolts")!=0||stage.V("initialFlyingVolts")!=0||stage.V("initialOutputVolts")!=0)
                    throw new ArgumentException("Downstream cascade initial fields must be explicitly zero before node merging; nonzero series precharge needs an arbitrary graph edit instead.");
            Stages=Array.AsReadOnly(values);
            EnableTieOhms=enableTieOhms;
            EnableEvidence=enableEvidence;
        }
        public static ChargePumpCascadeDesign Educational(ChargePumpMode mode,int count=2)
        {
            if(count<2||count>3) throw new ArgumentException("Two or three explicit independently modeled stages required.");
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit independent educational shared-energy pump cascade; nominal support expanded deliberately, not manufacturer ratings or hidden output regulation");
            var stages=new List<ChargePumpDesign>();
            for(int index=0;index<count;index++)
            {
                var stage=ChargePumpDesign.Educational(mode);
                var model=stage.Model.With("maximumSupply",48,evidence).With("terminalMagnitude",100,evidence).With("maximumPathVolts",100,evidence);
                stage=stage.WithModel(model);
                if(index>0) stage=stage.With("initialInputVolts",0,evidence);
                stages.Add(stage);
            }
            return new ChargePumpCascadeDesign(stages,1000,evidence);
        }
    }
    public static class ChargePumpCascade
    {
        public static PhysicalAssemblyDocument Create(ChargePumpCascadeDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            var nodes=new Dictionary<string,AssemblyNode>(StringComparer.Ordinal) {{"0",new AssemblyNode("0",0)}};
            var parts=new List<AssemblyComponent>();
            var mode=design.Stages[0].Model.Mode;
            for(int index=0;index<design.Stages.Count;index++)
            {
                var stage=design.Stages[index];
                var graph=ChargePumpRecipes.Create(stage);
                string prefix="stage-"+(index+1)+".";
                string previous="stage-"+index+".output";
                string Map(string node)
                {
                    if(index==0) return node=="0"?"0":prefix+node;
                    if(mode==ChargePumpMode.Doubling)
                    {
                        if(node=="0") return "0";
                        if(node=="input") return previous;
                    }
                    else
                    {
                        if(node=="0") return previous;
                        if(node=="input") return "0";
                    }
                    return prefix+node;
                }
                foreach(var node in graph.Nodes)
                {
                    string id=Map(node.Id);
                    if(nodes.TryGetValue(id,out var retained))
                    {
                        if(retained.InitialVolts!=node.InitialVolts) throw new ArgumentException("Cascade node merger refuses inconsistent explicit initial voltage assumptions.");
                    }
                    else nodes.Add(id,new AssemblyNode(id,node.InitialVolts));
                }
                foreach(var p in graph.Components)
                {
                    if(p.Id=="enable-source"||index>0&&p.Id=="supply") continue;
                    var links=p.Terminals.Select(link=>new KeyValuePair<string,string>(link.Key,Map(link.Value))).ToArray();
                    double offset=(index-(design.Stages.Count-1)*.5)*.27;
                    var pose=new AssemblyPose(p.Pose.X+offset,p.Pose.Y,p.Pose.Z,p.Pose.Degrees);
                    parts.Add(new AssemblyComponent(prefix+p.Id,p.Primitive,p.Value,p.SeriesOhms,p.Length,p.Width,p.Height,p.Instrumented,p.Coupled,
                        p.Drive,p.Environment,pose,links,p.BodyMaterial,p.LeadMaterial,p.BodyEvidence,p.Analog,p.Infrastructure));
                }
                var resistor=ParameterSpec.Exact("value","ohm",design.EnableTieOhms,design.EnableEvidence);
                parts.Add(new AssemblyComponent(prefix+"enable-tie",AssemblyPrimitive.Resistor,resistor,.1,.012,.005,.005,null,null,
                    AssemblyDrive.Constant(0),AssemblyDrive.Constant(stage.V("ambientKelvin")),new AssemblyPose((index-(design.Stages.Count-1)*.5)*.27-.07,-.06,0,0),
                    AssemblyRecipeBuilder.Links("P",Map("input"),"N",Map("enable"))));
            }
            return new PhysicalAssemblyDocument("actual-autonomous-pump-cascade."+mode+"."+design.Stages.Count,design.Stages[0].Step,design.Stages[0].Duration,nodes.Values,parts);
        }
    }
}
