using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountWireEndpointTests
    {
        private static readonly WireRouteId RouteId=new WireRouteId("motion.fixture.route");
        private static readonly NetId Signal=new NetId("motion.fixture.signal");
        public static void Run()
        {
            HeaderEndpoint();
            HeaderAfterTranslation();
            HeaderAfterRotation();
            EndpointAfterDetach();
            EndpointAfterReopen();
            MoveClearsControls();
            MoveKeepsRouteIdentity();
            MoveKeepsStyle();
            MoveKeepsLogicalNet();
            SourceRouteUntouched();
            RotationClearsControls();
            ZeroRotationKeepsControls();
            AttachClearsControls();
            RemoveClearsControls();
            UnknownPin();
            UnknownOwner();
            RouteEndpointNotBody();
            SeatedMoveRemovesStaleRoute();
        }
        private static LabProject Routed(bool adapted=true)
        {
            var source=Project(adapted?Primitive().WithCarrier():Primitive());
            source=ProjectPhysicalEdits.Add(source,Other,Primitive(),new Placement(.32,.2,.04,0),"R2");
            source.Graph.AddNet(Signal,false);
            source.Graph.Connect(PinId.Of(Owner,"P"),Signal);
            source.Graph.Connect(PinId.Of(Other,"P"),Signal);
            source.WireRoutes.Add(new WireRoute(RouteId,PinId.Of(Owner,"P"),PinId.Of(Other,"P"),
                new[] {new WireRoutePoint(.25,.15,.07)},WireRoutingMode.Polyline,0xFF4488DD,.00045));
            return source;
        }
        private static WireRoute Route(LabProject project)
        {
            if(!project.WireRoutes.TryGet(RouteId,out var route))
                throw new ArgumentException("Authored route missing.");
            return route;
        }
        private static IsolatedPackagePoint Tip(LabProject project)
        {
            return ProjectPhysicalHarness.Endpoint(project,PinId.Of(Owner,"P"));
        }
        private static void HeaderEndpoint()
        {
            var source=Free();
            var part=source.PhysicalParts.Require(Owner);
            var expected=PhysicalMountGeometry.ToWorld(Current(source),part.Carrier.Terminal("P").HeaderEnd);
            Near(Tip(source).X,expected.X,"wire endpoint uses actual carrier header x");
            Near(Tip(source).Y,expected.Y,"wire endpoint uses actual carrier header y");
            Near(Tip(source).Z,expected.Z,"wire endpoint uses separate inserted header z");
        }
        private static void HeaderAfterTranslation()
        {
            var source=Free();
            var next=PhysicalRetainedMotion.Translate(source,Owner,.01,-.02,.005);
            Near(Tip(next).X-Tip(source).X,.01,"header x follows world translation");
            Near(Tip(next).Y-Tip(source).Y,-.02,"header y follows world translation");
            Near(Tip(next).Z-Tip(source).Z,.005,"header z follows world translation");
        }
        private static void HeaderAfterRotation()
        {
            var source=Free();
            var next=PhysicalRetainedMotion.Rotate(source,Owner,Math.PI*.5);
            var local=next.PhysicalParts.Require(Owner).LocalEndpoint("P");
            Near(Tip(next).X,Current(next).X-local.Y,"rotated route tip uses rigid header x");
            Near(Tip(next).Y,Current(next).Y+local.X,"rotated route tip uses rigid header y");
        }
        private static void EndpointAfterDetach()
        {
            var source=SeatedPrimitive();
            var next=PhysicalRetainedMotion.DetachTo(source,Owner,new Placement(.3,.2,.04,.2));
            var expected=PhysicalMountGeometry.ToWorld(Current(next),next.PhysicalParts.Require(Owner).LocalEndpoint("P"));
            Near(Tip(next).X,expected.X,"detached wire endpoint retains carrier x rather than original package lead");
            Near(Tip(next).Z,expected.Z,"detached wire endpoint retains header z");
        }
        private static void EndpointAfterReopen()
        {
            var source=PhysicalRetainedMotion.Rotate(Free(),Owner,.3);
            var next=ProjectPhysicalEdits.Copy(source);
            Near(Tip(next).X,Tip(source).X,"wire endpoint x deterministic after reopen");
            Near(Tip(next).Y,Tip(source).Y,"wire endpoint y deterministic after reopen");
            Near(Tip(next).Z,Tip(source).Z,"wire endpoint z deterministic after reopen");
        }
        private static void MoveClearsControls()
        {
            var source=Routed();
            var next=PhysicalRetainedMotion.Translate(source,Owner,.01,0);
            Check(Route(next).ControlPoints.Count==0,"moved route clears stale intermediate control geometry");
        }
        private static void MoveKeepsRouteIdentity()
        {
            var source=Routed();
            var next=PhysicalRetainedMotion.Translate(source,Owner,.01,0);
            Check(Route(next).Id==Route(source).Id,"free motion retains actual route identity");
            Check(Route(next).StartPin==Route(source).StartPin&&Route(next).EndPin==Route(source).EndPin,"route endpoint pin identities not reattached to nearby terminals");
        }
        private static void MoveKeepsStyle()
        {
            var source=Routed();
            var next=PhysicalRetainedMotion.Translate(source,Owner,.01,0);
            Check(Route(next).ColorArgb==Route(source).ColorArgb,"motion retains route colour");
            Check(Route(next).RadiusMetres==Route(source).RadiusMetres,"motion retains insulation radius");
            Check(Route(next).Mode==Route(source).Mode,"motion retains routing mode");
        }
        private static void MoveKeepsLogicalNet()
        {
            var source=Routed();
            var next=PhysicalRetainedMotion.Translate(source,Owner,.01,0);
            Check(next.Graph.NetOf(PinId.Of(Owner,"P"))==Signal,"movement cannot rewire named device pin");
            Check(next.Graph.NetOf(PinId.Of(Other,"P"))==Signal,"other route endpoint remains on original net");
        }
        private static void SourceRouteUntouched()
        {
            var source=Routed();
            string before=source.ToJson();
            PhysicalRetainedMotion.Translate(source,Owner,.01,0);
            Check(Route(source).ControlPoints.Count==1,"source route retains old control point until returned edit adopted");
            CheckNoSourceMutation(source,before,"routed free motion");
        }
        private static void RotationClearsControls()
        {
            var source=Routed();
            var next=PhysicalRetainedMotion.Rotate(source,Owner,.2);
            Check(Route(next).ControlPoints.Count==0,"rotating actual header invalidates stale routed control geometry");
        }
        private static void ZeroRotationKeepsControls()
        {
            var source=Routed();
            var next=PhysicalRetainedMotion.Rotate(source,Owner,0);
            Check(Route(next).ControlPoints.Count==1,"no-op rotation does not destroy valid wire routing");
        }
        private static void AttachClearsControls()
        {
            var source=Routed(false);
            var next=PhysicalCarrierPlacement.Attach(source,Owner);
            Check(Route(next).ControlPoints.Count==0,"changing endpoint authority to carrier clears old package-lead route geometry");
        }
        private static void RemoveClearsControls()
        {
            var source=Routed();
            var next=PhysicalCarrierPlacement.Remove(source,Owner);
            Check(Route(next).ControlPoints.Count==0,"removing carrier clears old header endpoint routing");
        }
        private static void UnknownPin()
        {
            var source=Free();
            Reject(()=>ProjectPhysicalHarness.Endpoint(source,PinId.Of(Owner,"absent")),"route endpoint cannot fall back to first carrier pin");
        }
        private static void UnknownOwner()
        {
            var source=Free();
            Reject(()=>ProjectPhysicalHarness.Endpoint(source,PinId.Of(Other,"P")),"route endpoint cannot synthesize unplaced owner");
        }
        private static void RouteEndpointNotBody()
        {
            var source=Free();
            var pose=Current(source);
            Check(Math.Abs(Tip(source).Y-pose.Y)>0,"header endpoint is not replaced with body centre");
            Check(Tip(source).Z<pose.Z,"header endpoint below local carrier reference plane");
        }
        private static void SeatedMoveRemovesStaleRoute()
        {
            var source=SeatedPrimitive();
            source=ProjectPhysicalEdits.Add(source,Other,Primitive(),new Placement(.3,.2,.04,0),"R2");
            source.Graph.Connect(PinId.Of(Other,"P"),source.Graph.NetOf(PinId.Of(Owner,"P")));
            source.WireRoutes.Add(new WireRoute(RouteId,PinId.Of(Owner,"P"),PinId.Of(Other,"P"),
                new[] {new WireRoutePoint(.15,.1,.06)},WireRoutingMode.Polyline,0xFF4488DD,.00045));
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0);
            Check(!next.WireRoutes.TryGet(RouteId,out _),"actual reseating removes obsolete owner route receipt");
            CheckFit(next);
            SameNets(source,next);
        }
    }
}
