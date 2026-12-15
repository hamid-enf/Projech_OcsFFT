using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalRouteEditTests
    {
        public static void Run()
        {
            TranslationResetsTouchedControls();
            RotationResetsTouchedControls();
            IdenticalMoveRetainsControls();
            UnrelatedMoveRetainsControls();
            ModelEditRetainsControls();
            LengthEditResetsControls();
            WidthEditRetainsControls();
            GroupTranslationTransformsControls();
            GroupRotationTransformsControls();
            PartialGroupResetsControls();
            ReassignmentRemovesOnlyTouchedRoutes();
            DisconnectRemovesTouchedRoutes();
            SameNetRetainsRoutes();
            RemovalDeletesOwnedRoutes();
            PlanePlacementResetsTouchedControls();
        }
        private static LabProject Project()
        {
            return CircuitReviewFixture.Create(route:true);
        }
        private static WireRoute Route(LabProject project)
        {
            if(!project.WireRoutes.TryGet(CircuitReviewFixture.Route,out var route))
                throw new InvalidOperationException("Authored route fixture lost its route.");
            return route;
        }
        private static Placement Pose(LabProject project,ComponentInstanceId owner)
        {
            if(!project.Placements.TryGet(owner,out var pose))
                throw new InvalidOperationException("Authored route fixture lost its placement.");
            return pose;
        }
        private static void Topology(LabProject before,LabProject after,string context)
        {
            foreach(var component in before.Graph.Components)
                foreach(var terminal in component.Pins)
                {
                    var pin=PinId.Of(component.Id,terminal.Name);
                    SelfTestHost.Check(after.Graph.NetOf(pin)==before.Graph.NetOf(pin),context+": geometry does not change terminal net "+pin);
                }
        }
        private static void Appearance(WireRoute before,WireRoute after,string context)
        {
            SelfTestHost.Check(after.Id==before.Id,context+": route identity preserved");
            SelfTestHost.Check(after.StartPin==before.StartPin&&after.EndPin==before.EndPin,context+": terminal identities preserved");
            SelfTestHost.Check(after.Mode==before.Mode,context+": routing mode preserved");
            SelfTestHost.Check(after.ColorArgb==before.ColorArgb,context+": declared colour preserved");
            SelfTestHost.Check(after.RadiusMetres==before.RadiusMetres,context+": insulation radius preserved");
        }
        private static void TranslationResetsTouchedControls()
        {
            var before=Project();
            string saved=before.ToJson();
            var pose=Pose(before,CircuitReviewFixture.First);
            pose.X+=.01;
            var after=ProjectPhysicalEdits.Move(before,CircuitReviewFixture.First,pose);
            SelfTestHost.Check(Route(after).ControlPoints.Count==0,"route move: translating endpoint clears old workspace bends");
            SelfTestHost.Check(Route(before).ControlPoints.Count==1,"route move: source retains authored bend");
            SelfTestHost.Check(before.ToJson()==saved,"route move: source document remains byte-stable");
            Appearance(Route(before),Route(after),"route move");
            Topology(before,after,"route move");
            SelfTestHost.Check(LabProject.FromJson(after.ToJson()).Ok,"route move: edited project remains loadable");
        }
        private static void RotationResetsTouchedControls()
        {
            var before=Project();
            var owner=CircuitReviewFixture.First;
            var pose=Pose(before,owner);
            pose.RotationRadians=Math.PI*.5;
            var after=ProjectPhysicalEdits.Move(before,owner,pose);
            SelfTestHost.Check(Route(after).ControlPoints.Count==0,"route rotation: moved actual terminal clears old bends");
            SelfTestHost.Check(Pose(after,owner).RotationRadians==Math.PI*.5,"route rotation: requested angle remains authoritative");
            Appearance(Route(before),Route(after),"route rotation");
            Topology(before,after,"route rotation");
            SelfTestHost.Check(Route(before).ControlPoints.Count==1,"route rotation: input route remains unchanged");
        }
        private static void IdenticalMoveRetainsControls()
        {
            var before=Project();
            var after=ProjectPhysicalEdits.Move(before,CircuitReviewFixture.First,Pose(before,CircuitReviewFixture.First));
            SelfTestHost.Check(Route(after).ControlPoints.SequenceEqual(Route(before).ControlPoints),"route identity move: unchanged endpoint retains all authored bends");
            Appearance(Route(before),Route(after),"route identity move");
            Topology(before,after,"route identity move");
            SelfTestHost.Check(after.ToJson()==before.ToJson(),"route identity move: unchanged geometry has stable serialization");
        }
        private static void UnrelatedMoveRetainsControls()
        {
            var before=Project();
            var third=new ComponentInstanceId("unrelated.third");
            before=ProjectPhysicalEdits.Add(before,third,CircuitReviewFixture.Part(),new Placement(.25,.12,.04,0),"R3");
            var after=ProjectPhysicalEdits.Move(before,third,new Placement(.27,.11,.05,.3));
            SelfTestHost.Check(Route(after).ControlPoints.SequenceEqual(Route(before).ControlPoints),"route unrelated move: untouched route keeps its workspace control points");
            Appearance(Route(before),Route(after),"route unrelated move");
            Topology(before,after,"route unrelated move");
            SelfTestHost.Check(Pose(before,third).X==.25&&Pose(after,third).X==.27,"route unrelated move: only returned selected pose changes");
        }
        private static void ModelEditRetainsControls()
        {
            var before=Project();
            var owner=CircuitReviewFixture.First;
            var part=before.PhysicalParts.Require(owner);
            var c=part.Construction();
            var value=ParameterSpec.Exact(c.Value.Name,c.Value.Unit,c.Value.Typ*2,new Provenance(SourceKind.UserDefined,"Authored unrun electrical-only route witness"));
            var replacement=new AssemblyComponent(c.Id,c.Primitive,value,c.SeriesOhms,c.Length,c.Width,c.Height,null,null,c.Drive,c.Environment,c.Pose,c.Terminals,c.BodyMaterial,c.LeadMaterial,c.BodyEvidence);
            var after=ProjectPhysicalEdits.Replace(before,owner,part.WithConstruction(replacement));
            SelfTestHost.Check(Route(after).ControlPoints.SequenceEqual(Route(before).ControlPoints),"route electrical edit: unchanged endpoints keep authored bends");
            SelfTestHost.Check(after.PhysicalParts.Require(owner).Construction().Value.Typ==value.Typ,"route electrical edit: requested law changes independently");
            SelfTestHost.Check(before.PhysicalParts.Require(owner).Construction().Value.Typ==c.Value.Typ,"route electrical edit: source law remains unchanged");
            Appearance(Route(before),Route(after),"route electrical edit");
            Topology(before,after,"route electrical edit");
        }
        private static ProjectPhysicalPart Resized(ProjectPhysicalPart part,double length,double width,double height)
        {
            var c=part.Construction();
            var replacement=new AssemblyComponent(c.Id,c.Primitive,c.Value,c.SeriesOhms,length,width,height,null,null,c.Drive,c.Environment,c.Pose,c.Terminals,c.BodyMaterial,c.LeadMaterial,new Provenance(SourceKind.UserDefined,"Authored unrun route geometry witness"));
            return part.WithConstruction(replacement);
        }
        private static void LengthEditResetsControls()
        {
            var before=Project();
            var owner=CircuitReviewFixture.First;
            var part=before.PhysicalParts.Require(owner);
            var c=part.Construction();
            var replacement=Resized(part,c.Length+.001,c.Width,c.Height);
            var after=ProjectPhysicalEdits.Replace(before,owner,replacement);
            SelfTestHost.Check(Route(after).ControlPoints.Count==0,"route length edit: changed physical lead endpoints clear stale bends");
            SelfTestHost.Check(Route(before).ControlPoints.Count==1,"route length edit: original authored route is not mutated");
            SelfTestHost.Check(after.PhysicalParts.Require(owner).Construction().Length==c.Length+.001,"route length edit: actual body changes");
            Appearance(Route(before),Route(after),"route length edit");
            Topology(before,after,"route length edit");
        }
        private static void WidthEditRetainsControls()
        {
            var before=Project();
            var owner=CircuitReviewFixture.First;
            var part=before.PhysicalParts.Require(owner);
            var c=part.Construction();
            var after=ProjectPhysicalEdits.Replace(before,owner,Resized(part,c.Length,c.Width+.001,c.Height));
            SelfTestHost.Check(Route(after).ControlPoints.SequenceEqual(Route(before).ControlPoints),"route width edit: unchanged primitive endpoints retain bends");
            SelfTestHost.Check(after.PhysicalParts.Require(owner).Construction().Width==c.Width+.001,"route width edit: width change is retained independently");
            Appearance(Route(before),Route(after),"route width edit");
            Topology(before,after,"route width edit");
        }
        private static void GroupTranslationTransformsControls()
        {
            var before=Project();
            var owners=new[] {CircuitReviewFixture.First,CircuitReviewFixture.Second};
            var after=ProjectPhysicalHarness.TransformGroup(before,owners,.01,-.02,.005,0,0,0);
            var original=Route(before).ControlPoints.Single();
            var moved=Route(after).ControlPoints.Single();
            Close(moved.X,original.X+.01,"route group translation X");
            Close(moved.Y,original.Y-.02,"route group translation Y");
            Close(moved.Z,original.Z+.005,"route group translation Z");
            Appearance(Route(before),Route(after),"route group translation");
            Topology(before,after,"route group translation");
            SelfTestHost.Check(Route(before).ControlPoints.Single().Equals(original),"route group translation: original controls remain unchanged");
        }
        private static void GroupRotationTransformsControls()
        {
            var before=Project();
            var owners=new[] {CircuitReviewFixture.First,CircuitReviewFixture.Second};
            const double px=.15,py=.08;
            var after=ProjectPhysicalHarness.TransformGroup(before,owners,0,0,0,Math.PI*.5,px,py);
            var original=Route(before).ControlPoints.Single();
            var moved=Route(after).ControlPoints.Single();
            Close(moved.X,px-(original.Y-py),"route group rotation X");
            Close(moved.Y,py+(original.X-px),"route group rotation Y");
            Close(moved.Z,original.Z,"route group rotation Z");
            Appearance(Route(before),Route(after),"route group rotation");
            Topology(before,after,"route group rotation");
        }
        private static void PartialGroupResetsControls()
        {
            var before=Project();
            var after=ProjectPhysicalHarness.TransformGroup(before,new[] {CircuitReviewFixture.First},.01,0,0,0,0,0);
            SelfTestHost.Check(Route(after).ControlPoints.Count==0,"route partial group: only one moved endpoint clears controls instead of translating entire cable");
            SelfTestHost.Check(Pose(after,CircuitReviewFixture.Second).Equals(Pose(before,CircuitReviewFixture.Second)),"route partial group: unselected body does not move");
            Appearance(Route(before),Route(after),"route partial group");
            Topology(before,after,"route partial group");
        }
        private static void ReassignmentRemovesOnlyTouchedRoutes()
        {
            var before=Project();
            var third=new ComponentInstanceId("third");
            var fourth=new ComponentInstanceId("fourth");
            before=ProjectPhysicalEdits.Add(before,third,CircuitReviewFixture.Part(),new Placement(.25,0,.03,0),"R3");
            before=ProjectPhysicalEdits.Add(before,fourth,CircuitReviewFixture.Part(),new Placement(.3,0,.03,0),"R4");
            var a=PinId.Of(third,"P");
            var b=PinId.Of(fourth,"P");
            before.Graph.Connect(a,CircuitReviewFixture.Return);
            before.Graph.Connect(b,CircuitReviewFixture.Return);
            var unrelated=new WireRoute(new WireRouteId("unrelated"),a,b,new[] {new WireRoutePoint(.27,.01,.04)},WireRoutingMode.Orthogonal,0xFF123456,.0003);
            before.WireRoutes.Add(unrelated);
            string saved=before.ToJson();
            var after=ProjectPhysicalEdits.Connect(before,PinId.Of(CircuitReviewFixture.First,"P"),CircuitReviewFixture.Return);
            SelfTestHost.Check(!after.WireRoutes.TryGet(CircuitReviewFixture.Route,out _),"route reassign: affected old connection route is removed");
            SelfTestHost.Check(after.WireRoutes.TryGet(unrelated.Id,out var retained),"route reassign: unrelated route is retained");
            SelfTestHost.Check(retained.ControlPoints.SequenceEqual(unrelated.ControlPoints),"route reassign: unrelated controls remain exact");
            SelfTestHost.Check(before.ToJson()==saved,"route reassign: removing affected route does not mutate source");
            SelfTestHost.Check(after.Graph.NetOf(PinId.Of(CircuitReviewFixture.First,"P"))==CircuitReviewFixture.Return,"route reassign: requested logical connection is authoritative");
        }
        private static void DisconnectRemovesTouchedRoutes()
        {
            var before=Project();
            var pin=PinId.Of(CircuitReviewFixture.First,"P");
            var after=ProjectPhysicalEdits.Disconnect(before,pin);
            SelfTestHost.Check(after.WireRoutes.Count==0,"route disconnect: old visual connection is removed");
            SelfTestHost.Check(after.Graph.NetOf(pin).IsEmpty,"route disconnect: actual logical assignment is cleared");
            SelfTestHost.Check(before.WireRoutes.Count==1&&!before.Graph.NetOf(pin).IsEmpty,"route disconnect: source topology and route remain intact");
            SelfTestHost.Check(after.Graph.NetOf(PinId.Of(CircuitReviewFixture.Second,"P"))==CircuitReviewFixture.Signal,"route disconnect: peer terminal stays on original net");
        }
        private static void SameNetRetainsRoutes()
        {
            var before=Project();
            var pin=PinId.Of(CircuitReviewFixture.First,"P");
            var after=ProjectPhysicalEdits.Connect(before,pin,CircuitReviewFixture.Signal);
            SelfTestHost.Check(after.ToJson()==before.ToJson(),"route same net: idempotent wiring preserves exact document");
            SelfTestHost.Check(Route(after).ControlPoints.SequenceEqual(Route(before).ControlPoints),"route same net: authored controls are not discarded");
            Appearance(Route(before),Route(after),"route same net");
        }
        private static void RemovalDeletesOwnedRoutes()
        {
            var before=Project();
            var after=ProjectPhysicalEdits.Remove(before,CircuitReviewFixture.First);
            SelfTestHost.Check(after.WireRoutes.Count==0,"route remove owner: touching routes are removed");
            SelfTestHost.Check(after.Graph.Component(CircuitReviewFixture.First)==null,"route remove owner: graph owner is removed");
            SelfTestHost.Check(!after.PhysicalParts.TryGet(CircuitReviewFixture.First,out _),"route remove owner: retained construction is removed");
            SelfTestHost.Check(!after.Placements.TryGet(CircuitReviewFixture.First,out _),"route remove owner: placement is removed");
            SelfTestHost.Check(after.Graph.Component(CircuitReviewFixture.Second)!=null,"route remove owner: peer owner remains");
            SelfTestHost.Check(before.WireRoutes.Count==1,"route remove owner: source route remains unchanged");
            SelfTestHost.Check(LabProject.FromJson(after.ToJson()).Ok,"route remove owner: result remains loadable");
        }
        private static void PlanePlacementResetsTouchedControls()
        {
            var before=Project();
            var after=ProjectPhysicalGeometryEdits.PlaceOnPlane(before,new[] {CircuitReviewFixture.First},0,.001);
            SelfTestHost.Check(Route(after).ControlPoints.Count==0,"route plane placement: moved endpoint clears touched controls");
            SelfTestHost.Check(Route(before).ControlPoints.Count==1,"route plane placement: original route remains untouched");
            Appearance(Route(before),Route(after),"route plane placement");
            Topology(before,after,"route plane placement");
            SelfTestHost.Check(Pose(after,CircuitReviewFixture.Second).Equals(Pose(before,CircuitReviewFixture.Second)),"route plane placement: unselected peer retains pose");
        }
        private static void Close(double actual,double expected,string context)
        {
            SelfTestHost.Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<1e-12,context);
        }
    }
}
