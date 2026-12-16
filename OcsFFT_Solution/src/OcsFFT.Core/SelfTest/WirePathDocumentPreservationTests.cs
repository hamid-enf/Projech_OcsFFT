using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.WirePathFixture;

namespace Enf.OcsFFT.Core
{
    internal static class WirePathDocumentPreservationTests
    {
        public static void Run()
        {
            EveryInstruction();
            MountedAssembly();
            NativeSeats();
            RetainedConstruction();
            InstrumentState();
            UnselectedRoutes();
            ModeDoesNotBake();
            RadiusIsNotElectricalGauge();
        }
        private static WirePathEdit[] Edits()=>new[] {WirePathEdit.Append(P()),WirePathEdit.Insert(0,P(-.02)),
            WirePathEdit.Replace(0,P(-.03)),WirePathEdit.Remove(0),WirePathEdit.Clear(),WirePathEdit.Translate(.02,.03,.04),
            WirePathEdit.ReverseControls(),WirePathEdit.Appearance(0xFFAABBCCu,.0008),WirePathEdit.Mode(WireRoutingMode.Polyline)};
        private static void EveryInstruction()
        {
            var source=Source();
            foreach(var edit in Edits())
            {
                var next=Draft(source,edit).Candidate();
                Sections(source,next);
                Identity(Route(source),Route(next));
                Check(next.Graph.Components.Count==source.Graph.Components.Count,"route instruction never inserts synthetic electrical parts");
                Check(next.BreadboardSeats.Count==source.BreadboardSeats.Count,"route instruction never changes actual aperture inventory");
                Check(LabProject.FromJson(next.ToJson()).Ok,"each route-only candidate strictly reopens");
            }
        }
        private static void MountedAssembly()
        {
            var source=Source();
            var before=BoardMotionFixture.Pose(source);
            var next=Draft(source,WirePathEdit.Translate(.10,.08,.03)).Candidate();
            BoardMotionFixture.SamePose(BoardMotionFixture.Pose(next),before,"route translation never moves parented component");
            BoardMotionFixture.SamePose(BoardMotionFixture.Board(next).Placement,BoardMotionFixture.Board(source).Placement,"route translation never moves support board");
            BoardMotionFixture.Contacts(source,next);
            Check(next.Breadboards.Mounts.Count==source.Breadboards.Mounts.Count,"route translation retains explicit mount inventory");
        }
        private static void NativeSeats()
        {
            var source=BoardMotionFixture.Native();
            var component=source.Graph.Component(BoardMotionFixture.Owner);
            var start=PinId.Of(component.Id,component.Pins[0].Name);
            var end=PinId.Of(component.Id,component.Pins[1].Name);
            source.WireRoutes.Add(new WireRoute(Id,start,end,new[] {P(),P(.02)},WireRoutingMode.Polyline,0xFF445566u,.0004));
            var next=Draft(source,WirePathEdit.Clear()).Candidate();
            BoardMotionFixture.Contacts(source,next);
            Check(next.BreadboardSeats.ContainsOwner(component.Id),"native seat fit survives visual route clearing");
            Check(Route(next).StartPin==start&&Route(next).EndPin==end,"route on same package retains two distinct named pins");
            Sections(source,next);
        }
        private static void RetainedConstruction()
        {
            var source=BoardMotionFixture.Retained();
            var component=source.Graph.Component(BoardMotionFixture.Owner);
            source.WireRoutes.Add(new WireRoute(Id,PinId.Of(component.Id,component.Pins[0].Name),PinId.Of(component.Id,component.Pins[1].Name),
                new[] {P(),P(.03)},WireRoutingMode.SmoothCurve,0xFF112233u,.0004));
            var bytes=CarrierBoundaryFixture.Bytes(source.PhysicalParts.Require(component.Id));
            var next=Draft(source,WirePathEdit.Appearance(0xFFCC8833u,.0007)).Candidate();
            Check(CarrierBoundaryFixture.Bytes(next.PhysicalParts.Require(component.Id))==bytes,"route appearance never replaces retained original law or external construction");
            Check(next.PhysicalParts.Require(component.Id).Carrier!=null,"retained native-incompatible part keeps its separate DIP carrier");
            BoardMotionFixture.Contacts(source,next);
            Sections(source,next);
        }
        private static void InstrumentState()
        {
            var source=Source();
            Check(source.InstrumentLayout.TryPlace("$scope",-.145,.4),"fixture moves scope to isolated exterior row");
            Check(source.InstrumentLayout.TryPlace("$generator",-.405,-.3),"fixture moves generator to isolated exterior row");
            Check(source.InstrumentLayout.TryPlace("$supply",.25,-.3),"fixture moves supply to isolated exterior row");
            var next=Draft(source,WirePathEdit.Clear()).Candidate();
            Near(next.InstrumentLayout.X("$scope"),-.145,"route edit retains scope exterior X");
            Near(next.InstrumentLayout.Y("$generator"),-.3,"route edit retains generator exterior Y");
            Near(next.InstrumentLayout.X("$supply"),.25,"route edit retains supply exterior X");
            Sections(source,next);
        }
        private static void UnselectedRoutes()
        {
            var source=WirePathSelectionTests.Multi();
            var next=Draft(source,WirePathEdit.Clear()).Candidate();
            foreach(var id in new[] {WirePathSelectionTests.Second,WirePathSelectionTests.Third})
            {
                var before=Route(source,id);
                var after=Route(next,id);
                Identity(before,after);
                Check(before.Mode==after.Mode&&before.ColorArgb==after.ColorArgb,"single-route edit retains unselected appearance and policy");
                Near(after.RadiusMetres,before.RadiusMetres,"single-route edit retains unselected insulation radius");
                Check(after.ControlPoints.Count==before.ControlPoints.Count,"single-route edit retains unselected control count");
                for(int i=0;i<before.ControlPoints.Count;i++) Point(after.ControlPoints[i],before.ControlPoints[i],"single-route edit preserves every unselected control");
            }
        }
        private static void ModeDoesNotBake()
        {
            var source=Source();
            foreach(WireRoutingMode mode in Enum.GetValues(typeof(WireRoutingMode)))
            {
                var next=Draft(source,WirePathEdit.Mode(mode)).Candidate();
                Check(Route(next).ControlPoints.Count==Route(source).ControlPoints.Count,"routing mode change never bakes or decimates renderer controls");
                for(int i=0;i<2;i++) Point(Route(next).ControlPoints[i],Route(source).ControlPoints[i],"routing policy retains original authored world point");
                Sections(source,next);
            }
        }
        private static void RadiusIsNotElectricalGauge()
        {
            var source=Source();
            foreach(double radius in new[] {WireRoute.MinimumRadiusMetres,.0004,WireRoute.MaximumRadiusMetres})
            {
                var next=Draft(source,WirePathEdit.Appearance(Route(source).ColorArgb,radius)).Candidate();
                Sections(source,next);
                Near(Route(next).RadiusMetres,radius,"insulation display radius changes exactly as requested");
                Check(Route(next).ControlPoints.Count==2,"insulation radius edit does not resample authored geometry");
            }
        }
    }
}
