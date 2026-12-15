using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using static Enf.OcsFFT.Core.FunctionalEditFixture;

namespace Enf.OcsFFT.Core
{
    internal static class FunctionalGraphGeometryTests
    {
        public static void Run()
        {
            GeneralLeadEdit();
            AmplifierLeadEdit();
            PassLeadEdit();
            UnknownLead();
            RemoteAnchor();
            InvalidRadius();
            DegenerateLead();
            AttributionBoundary();
            RejectedLeadKeepsRedo();
            PersistenceAfterLeadEdit();
        }
        private static void GeneralLeadEdit()
        {
            var initial=GeneralIcRecipes.Wired(GeneralIcFunction.OpenDrainComparator);
            var before=initial.Components.Single(part=>part.Analog?.GeneralIc!=null);
            var old=before.Analog.Package.Pins[0];
            var end=new IsolatedPackagePoint(old.End.X,old.End.Y,old.End.Z-.0002);
            var session=new FunctionalGraphSession(initial);
            session.PinGeometry(before.Id,old.Id,old.Anchor,end,old.Radius,Attribution);
            var after=Part(session.Current,before.Id);
            var lead=after.Analog.Package.Pins.Single(pin=>pin.Id==old.Id);
            Near(lead.End.Z,end.Z,0,"general IC actual lead end changes independently of model");
            Near(lead.End.X,old.End.X,0,"lead edit preserves unselected endpoint X");
            Near(lead.End.Y,old.End.Y,0,"lead edit preserves unselected endpoint Y");
            Check(lead.Anchor.Equals(old.Anchor),"lead edit retains explicit selected anchor");
            Check(after.Terminals.SequenceEqual(before.Terminals),"general lead geometry cannot rewire electrical terminals");
            Check(ReferenceEquals(after.Analog.GeneralIc,before.Analog.GeneralIc),"lead geometry preserves complete finite-pin electrical model");
            Check(ReferenceEquals(after.Pose,before.Pose),"local lead edit does not change package world pose");
            Check(after.Analog.Package.Id==before.Analog.Package.Id,"lead geometry preserves stable package identity");
            Check(after.Analog.Package.Pins.Select(pin=>pin.Id).SequenceEqual(before.Analog.Package.Pins.Select(pin=>pin.Id)),
                "lead edit cannot add, drop or rename package pins");
            foreach(var other in before.Analog.Package.Pins.Where(pin=>pin.Id!=old.Id))
                Check(ReferenceEquals(other,after.Analog.Package.Pins.Single(pin=>pin.Id==other.Id)),"lead edit preserves other independent pin "+other.Id);
            Check(before.Analog.Package.Pins[0].End.Equals(old.End),"original package remains unchanged");
            session.Undo();
            Check(ReferenceEquals(session.Current,initial),"lead geometry edit is atomically undoable");
        }
        private static void AmplifierLeadEdit()
        {
            var initial=AssemblyAnalogRecipes.Amplifier();
            var before=initial.Components.Single(part=>part.Analog?.Amplifier!=null);
            var old=before.Analog.Package.Pins[0];
            var end=new IsolatedPackagePoint(old.End.X,old.End.Y,old.End.Z-.0002);
            var session=new FunctionalGraphSession(initial);
            session.PinGeometry(before.Id,old.Id,old.Anchor,end,old.Radius,Attribution);
            var after=Part(session.Current,before.Id);
            Check(ReferenceEquals(after.Analog.Amplifier,before.Analog.Amplifier),"opamp lead edit preserves actual amplifier model");
            Check(after.Terminals.SequenceEqual(before.Terminals),"opamp lead edit cannot interchange differential inputs");
            Check(after.Analog.Family==before.Analog.Family,"opamp lead edit preserves assembly family");
            Near(after.Analog.Package.Length,before.Analog.Package.Length,0,"lead edit does not scale body length");
            Near(after.Analog.Package.Width,before.Analog.Package.Width,0,"lead edit does not scale body width");
            Near(after.Analog.Package.Height,before.Analog.Package.Height,0,"lead edit does not scale body height");
            Check(after.Analog.Package.BodyMaterial==before.Analog.Package.BodyMaterial,"lead edit preserves body material");
            Check(after.Analog.Package.LeadMaterial==before.Analog.Package.LeadMaterial,"lead edit preserves lead material");
        }
        private static void PassLeadEdit()
        {
            var initial=LinearPassRecipes.Wired(LinearPassPolarity.Negative,true);
            var before=initial.Components.Single(part=>part.Analog?.LinearPass!=null);
            var old=before.Analog.Package.Pins[0];
            var end=new IsolatedPackagePoint(old.End.X,old.End.Y,old.End.Z-.0002);
            var session=new FunctionalGraphSession(initial);
            session.PinGeometry(before.Id,old.Id,old.Anchor,end,old.Radius,Attribution);
            var after=Part(session.Current,before.Id);
            Check(ReferenceEquals(after.Analog.LinearPass,before.Analog.LinearPass),"negative pass lead edit preserves exact signed electrical model");
            Check(after.Analog.LinearPass.Adjustable,"lead edit does not remove external adjustable feedback model");
            Check(after.Terminals.SequenceEqual(before.Terminals),"negative pass lead edit does not reverse polarity connections");
            Check(after.Analog.Package.Evidence.Reference==Attribution,"lead geometry has explicit independent owner evidence");
            Check(ReferenceEquals(after.Environment,before.Environment),"lead geometry cannot retune prescribed ambient");
        }
        private static void UnknownLead()
        {
            var graph=GeneralIcRecipes.Wired(GeneralIcFunction.OpenDrainComparator);
            var before=graph.Components.Single(part=>part.Analog?.GeneralIc!=null);
            var lead=before.Analog.Package.Pins[0];
            var session=new FunctionalGraphSession(graph);
            Refuse(session,()=>session.PinGeometry(before.Id,"missing",lead.Anchor,lead.End,lead.Radius,Attribution),"unknown physical lead identity");
            Refuse(session,()=>session.PinGeometry("missing",lead.Id,lead.Anchor,lead.End,lead.Radius,Attribution),"unknown component in lead edit");
            var primitive=new FunctionalGraphSession(Passive());
            Refuse(primitive,()=>primitive.PinGeometry("resistor","P",lead.Anchor,lead.End,lead.Radius,Attribution),"primitive cannot acquire unrelated analog package law");
        }
        private static void RemoteAnchor()
        {
            var graph=GeneralIcRecipes.Wired(GeneralIcFunction.OpenDrainComparator);
            var before=graph.Components.Single(part=>part.Analog?.GeneralIc!=null);
            var lead=before.Analog.Package.Pins[0];
            var session=new FunctionalGraphSession(graph);
            Refuse(session,()=>session.PinGeometry(before.Id,lead.Id,new IsolatedPackagePoint(.1,0,0),lead.End,lead.Radius,Attribution),
                "remote X anchor cannot conceal unsupported package body extent");
            Refuse(session,()=>session.PinGeometry(before.Id,lead.Id,new IsolatedPackagePoint(0,.1,0),lead.End,lead.Radius,Attribution),
                "remote Y anchor cannot conceal unsupported package body extent");
            Refuse(session,()=>session.PinGeometry(before.Id,lead.Id,new IsolatedPackagePoint(0,0,.1),lead.End,lead.Radius,Attribution),
                "remote Z anchor cannot conceal unsupported package body extent");
        }
        private static void InvalidRadius()
        {
            var graph=GeneralIcRecipes.Wired(GeneralIcFunction.OpenDrainComparator);
            var before=graph.Components.Single(part=>part.Analog?.GeneralIc!=null);
            var lead=before.Analog.Package.Pins[0];
            var session=new FunctionalGraphSession(graph);
            Refuse(session,()=>session.PinGeometry(before.Id,lead.Id,lead.Anchor,lead.End,double.NaN,Attribution),"NaN physical lead radius");
            Refuse(session,()=>session.PinGeometry(before.Id,lead.Id,lead.Anchor,lead.End,0,Attribution),"zero physical lead radius");
            Refuse(session,()=>session.PinGeometry(before.Id,lead.Id,lead.Anchor,lead.End,.006,Attribution),"lead radius outside physical support");
            Refuse(session,()=>session.PinGeometry(before.Id,lead.Id,lead.Anchor,lead.End,1e-6,Attribution),"lead radius below physical support");
        }
        private static void DegenerateLead()
        {
            var graph=GeneralIcRecipes.Wired(GeneralIcFunction.OpenDrainComparator);
            var before=graph.Components.Single(part=>part.Analog?.GeneralIc!=null);
            var lead=before.Analog.Package.Pins[0];
            var session=new FunctionalGraphSession(graph);
            Refuse(session,()=>session.PinGeometry(before.Id,lead.Id,lead.Anchor,lead.Anchor,lead.Radius,Attribution),
                "lead must retain a represented exposed terminal segment");
            var near=new IsolatedPackagePoint(lead.Anchor.X+lead.Radius*.25,lead.Anchor.Y,lead.Anchor.Z);
            Refuse(session,()=>session.PinGeometry(before.Id,lead.Id,lead.Anchor,near,lead.Radius,Attribution),
                "subradius terminal segment cannot silently pass as an exposed lead");
        }
        private static void AttributionBoundary()
        {
            var graph=GeneralIcRecipes.Wired(GeneralIcFunction.OpenDrainComparator);
            var before=graph.Components.Single(part=>part.Analog?.GeneralIc!=null);
            var lead=before.Analog.Package.Pins[0];
            var end=new IsolatedPackagePoint(lead.End.X,lead.End.Y,lead.End.Z-.0002);
            var session=new FunctionalGraphSession(graph);
            Refuse(session,()=>session.PinGeometry(before.Id,lead.Id,lead.Anchor,end,lead.Radius,null),"lead edit must identify actual construction attribution");
            Refuse(session,()=>session.PinGeometry(before.Id,lead.Id,lead.Anchor,end,lead.Radius," "),"lead evidence cannot be whitespace");
            Refuse(session,()=>session.PinGeometry(before.Id,lead.Id,lead.Anchor,end,lead.Radius,new string('a',3001)),"lead evidence must remain bounded");
            session.PinGeometry(before.Id,lead.Id,lead.Anchor,end,lead.Radius,new string('a',3000));
            Check(Part(session.Current,before.Id).Analog.Package.Evidence.Reference.Length==3000,"maximum bounded lead attribution remains untruncated");
        }
        private static void RejectedLeadKeepsRedo()
        {
            var graph=GeneralIcRecipes.Wired(GeneralIcFunction.OpenDrainComparator);
            var before=graph.Components.Single(part=>part.Analog?.GeneralIc!=null);
            var lead=before.Analog.Package.Pins[0];
            var end=new IsolatedPackagePoint(lead.End.X,lead.End.Y,lead.End.Z-.0002);
            var session=new FunctionalGraphSession(graph);
            session.PinGeometry(before.Id,lead.Id,lead.Anchor,end,lead.Radius,Attribution);
            var accepted=session.Current;
            session.Undo();
            Refuse(session,()=>session.PinGeometry(before.Id,lead.Id,lead.Anchor,lead.Anchor,lead.Radius,Attribution),
                "degenerate lead edit with accepted pending redo");
            session.Redo();
            Check(ReferenceEquals(session.Current,accepted),"failed lead geometry cannot destroy exact accepted redo snapshot");
        }
        private static void PersistenceAfterLeadEdit()
        {
            var graph=GeneralIcRecipes.Wired(GeneralIcFunction.OpenDrainComparator);
            var before=graph.Components.Single(part=>part.Analog?.GeneralIc!=null);
            var lead=before.Analog.Package.Pins[0];
            var end=new IsolatedPackagePoint(lead.End.X,lead.End.Y,lead.End.Z-.0002);
            var session=new FunctionalGraphSession(graph);
            session.PinGeometry(before.Id,lead.Id,lead.Anchor,end,lead.Radius,Attribution);
            string encoded=Bytes(session.Current);
            var restored=PhysicalAssemblyJson.Read(encoded);
            Check(Bytes(restored)==encoded,"modified lead geometry persists deterministically in full retained graph");
            var restoredPart=Part(restored,before.Id);
            var restoredLead=restoredPart.Analog.Package.Pins.Single(pin=>pin.Id==lead.Id);
            Check(restoredLead.End.Equals(end),"roundtrip retains selected actual lead endpoint");
            Check(restoredLead.Anchor.Equals(lead.Anchor),"roundtrip retains selected actual anchor");
            Near(restoredLead.Radius,lead.Radius,0,"roundtrip retains actual lead radius");
            Check(GeneralIcJson.Write(restoredPart.Analog.GeneralIc)==GeneralIcJson.Write(before.Analog.GeneralIc),
                "geometry roundtrip does not alter independent IC model record");
        }
    }
}
