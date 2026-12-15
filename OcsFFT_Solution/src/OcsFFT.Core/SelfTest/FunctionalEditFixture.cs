using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class FunctionalEditFixture
    {
        internal const string Attribution="Owner-attributed source-only release regression construction";
        internal static PhysicalAssemblyDocument Passive()
        {
            var builder=new AssemblyRecipeBuilder("functional.edit.passive");
            builder.Node("input",2).Node("output",1);
            builder.Source("source","input",2,-.12,0,5);
            builder.Primitive("resistor",AssemblyPrimitive.Resistor,"input","output",1000,-.06,0);
            builder.Primitive("capacitor",AssemblyPrimitive.Capacitor,"output","0",1e-6,0,.05);
            builder.Primitive("inductor",AssemblyPrimitive.Inductor,"output","0",.01,.06,.05);
            builder.Primitive("load",AssemblyPrimitive.Resistor,"output","0",2000,.06,-.05);
            return builder.Build(1e-5,.001);
        }
        internal static PhysicalAssemblyDocument Infrastructure()
        {
            var network=new AssemblyInfrastructure(new[] {
                new InfrastructureNode("p","retained.interface.positive","P",0),
                new InfrastructureNode("internal","retained.internal.copper",null,0),
                new InfrastructureNode("n","retained.interface.negative","N",0)
            },new[] {
                new InfrastructureBranch("contact","retained.contact",InfrastructureBranchKind.Resistance,
                    "p","internal",10,Attribution,SourceKind.UserDefined),
                new InfrastructureBranch("storage","retained.storage",InfrastructureBranchKind.Capacitance,
                    "internal","n",1e-6,Attribution,SourceKind.UserDefined)
            },"Independent infrastructure edit fixture; no solver run or commercial qualification");
            var before=Passive();
            var part=new AssemblyComponent("infrastructure",null,null,.1,.01,.005,.005,
                null,null,AssemblyDrive.Constant(0),AssemblyDrive.Constant(298.15),
                new AssemblyPose(.15,0,0,0),AssemblyRecipeBuilder.Links("P","input","N","0"),
                bodyMaterial:"Independent retained fixture insulation",leadMaterial:"Independent retained fixture metal",
                bodyEvidence:new Provenance(SourceKind.UserDefined,Attribution),infrastructure:network);
            return PhysicalAssemblyEdits.Add(before,part,Array.Empty<AssemblyNode>());
        }
        internal static AssemblyComponent Part(PhysicalAssemblyDocument graph,string id)
        {
            return graph.Components.Single(part=>part.Id==id);
        }
        internal static string Bytes(PhysicalAssemblyDocument graph)
        {
            return PhysicalAssemblyJson.Write(graph);
        }
        internal static void Check(bool condition,string message)
        {
            SelfTestHost.Check(condition,"functional edit: "+message);
        }
        internal static void Near(double actual,double expected,double tolerance,string message)
        {
            Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<=tolerance,message);
        }
        internal static void Refuse(FunctionalGraphSession session,Action edit,string message)
        {
            var graph=session.Current;
            int revision=session.Revision;
            bool undo=session.CanUndo,redo=session.CanRedo;
            string json=Bytes(graph);
            SelfTestHost.CheckThrows<ArgumentException>(edit,"functional edit refusal: "+message);
            Check(ReferenceEquals(session.Current,graph),message+" preserves exact graph snapshot");
            Check(session.Revision==revision,message+" preserves revision");
            Check(session.CanUndo==undo,message+" preserves undo availability");
            Check(session.CanRedo==redo,message+" preserves redo availability");
            Check(Bytes(session.Current)==json,message+" preserves all serialized state");
        }
        internal static void Retained(AssemblyComponent before,AssemblyComponent after,string context)
        {
            Check(before.Id==after.Id,context+" stable identity");
            Check(before.Primitive==after.Primitive,context+" law choice");
            Check(ReferenceEquals(before.Infrastructure,after.Infrastructure),context+" infrastructure model identity");
            Check(ReferenceEquals(before.Analog,after.Analog),context+" analog model identity");
            Check(ReferenceEquals(before.Instrumented,after.Instrumented),context+" instrumented model identity");
            Check(ReferenceEquals(before.Coupled,after.Coupled),context+" coupled model identity");
            Check(ReferenceEquals(before.Drive,after.Drive),context+" source drive identity");
            Check(ReferenceEquals(before.Environment,after.Environment),context+" environment identity");
            Check(ReferenceEquals(before.BodyEvidence,after.BodyEvidence),context+" package provenance identity");
            Check(before.BodyMaterial==after.BodyMaterial,context+" body material");
            Check(before.LeadMaterial==after.LeadMaterial,context+" lead material");
            Check(before.Length==after.Length&&before.Width==after.Width&&before.Height==after.Height,context+" body dimensions");
            Check(before.SeriesOhms==after.SeriesOhms,context+" independent series resistance");
            Check(before.PinIds.SequenceEqual(after.PinIds),context+" complete pin inventory");
            if(before.Value!=null)
            {
                Check(after.Value!=null&&before.Value.Typ==after.Value.Typ,context+" primitive coefficient");
                Check(before.Value.Name==after.Value.Name&&before.Value.Unit==after.Value.Unit,context+" primitive dimensional identity");
                Check(ReferenceEquals(before.Value.Provenance,after.Value.Provenance),context+" primitive coefficient provenance");
            }
        }
    }
}
