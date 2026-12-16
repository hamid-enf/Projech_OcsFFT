using System;
using System.Collections.Generic;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class BoardMotionFixture
    {
        internal static readonly BoardId Main=BreadboardWorkspace.MainBoardId;
        internal static readonly ComponentInstanceId Owner=CarrierBoundaryFixture.Owner;
        internal static readonly ComponentInstanceId Other=CarrierBoundaryFixture.Other;
        internal static void Check(bool value,string detail)=>SelfTestHost.Check(value,"board motion: "+detail);
        internal static void Near(double value,double expected,string detail)=>Check(double.IsFinite(value)&&Math.Abs(value-expected)<1e-9,detail);
        internal static void Bad(Action action,string detail)=>SelfTestHost.CheckThrows<ArgumentException>(action,"board motion: "+detail);
        internal static void Closed(Action action,string detail)=>SelfTestHost.CheckThrows<InvalidOperationException>(action,"board motion: "+detail);
        internal static LabProject Empty()=>ProjectPhysicalEdits.Copy(new LabProject());
        internal static LabProject Native()=>DropFixture.Seated();
        internal static LabProject Retained()=>MountMotionFixture.SeatedPrimitive();
        internal static LabProject Legacy()
        {
            var template=PartLibrary.Find(new ComponentDefinitionId("resistor.metal-film"));
            var source=MixedBodyFixture.AddNative(Empty(),Owner,new Placement(-.025,.01,.003,0),template);
            source=MixedBodyFixture.AddNative(source,Other,new Placement(.025,.01,.003,0),template);
            source.Breadboards.Mount(Owner,Main);
            source.Breadboards.Mount(Other,Main);
            return ProjectPhysicalEdits.Copy(source);
        }
        internal static BreadboardInstance Board(LabProject source,BoardId? id=null)
        {
            Check(source.Breadboards.TryGet(id??Main,out var board),"fixture explicit board exists");
            return board;
        }
        internal static Placement Pose(LabProject source,ComponentInstanceId? id=null)
        {
            Check(source.Placements.TryGet(id??Owner,out var pose),"fixture explicit owner pose exists");
            return pose;
        }
        internal static Placement Target(LabProject source,double dx=.10,double dy=.08,double turn=0)
        {
            var old=Board(source).Placement;
            return new Placement(old.X+dx,old.Y+dy,old.Z,old.RotationRadians+turn);
        }
        internal static BoardMotionDraft Draft(LabProject source,double dx=.10,double dy=.08,double turn=0)
            =>BoardMotionDraft.Prepare(source,Main,Target(source,dx,dy,turn));
        internal static WorkbenchProjectionFrame Frame(double height=1)
        {
            Check(WorkbenchProjectionFrame.TryCreate(new ExteriorPoint(0,0,height),new ExteriorPoint(0,0,-1),
                new ExteriorPoint(0,1,0),90,800,600,out var frame),"fixture projection frame exists");
            return frame;
        }
        internal static BoardDragSession Drag(LabProject source,BoardId? id=null)
            =>new BoardDragSession(source,id??Main,Frame(),400,300);
        internal static bool Move(BoardDragSession drag,double dx=.10,double dy=.08)
        {
            double height=1-drag.Original.Z;
            return drag.Propose(Frame(),400+dx*400/height,300-dy*400/height);
        }
        internal static void Same(LabProject actual,LabProject expected,string detail)
            =>Check(ProjectPublicationPlan.Encode(actual)==ProjectPublicationPlan.Encode(expected),detail);
        internal static void SamePose(Placement actual,Placement expected,string detail)
        {
            Near(actual.X,expected.X,detail+" X");
            Near(actual.Y,expected.Y,detail+" Y");
            Near(actual.Z,expected.Z,detail+" Z");
            Near(PhysicalMountGeometry.AngleDifference(actual.RotationRadians,expected.RotationRadians),0,detail+" heading");
        }
        internal static void SameSection(LabProject before,LabProject after,string name)
        {
            using(var a=JsonDocument.Parse(before.ToJson()))
            using(var b=JsonDocument.Parse(after.ToJson()))
                Check(a.RootElement.GetProperty(name).GetRawText()==b.RootElement.GetProperty(name).GetRawText(),"preserved canonical "+name);
        }
        internal static void Contacts(LabProject before,LabProject after)
        {
            Check(before.BreadboardSeats.Count==after.BreadboardSeats.Count,"complete actual seat inventory count preserved");
            foreach(var seat in before.BreadboardSeats.Seats)
            {
                Check(after.BreadboardSeats.TryGet(seat.Pin,out var actual)&&actual.Equals(seat.Location),"named actual aperture identity preserved: "+seat.Pin);
            }
            SameSection(before,after,"boardMounts");
            SameSection(before,after,"nets");
            SameSection(before,after,"components");
        }
        internal static ProjectPublicationReceipt Apply(ProjectPublicationJournal journal,PublicationFixture.Workspace workspace,double dx=.10,double dy=.08,double turn=0)
        {
            return journal.Apply("Board assembly transform",workspace.Read(),p=>Draft(p,dx,dy,turn).Candidate(),workspace.Read,workspace.Publish);
        }
        internal static LabProject WithRoute(LabProject source,bool internalRoute=true)
        {
            var next=ProjectPhysicalEdits.Copy(source);
            if(!internalRoute) next.Breadboards.Unmount(Other);
            var a=next.Graph.Component(Owner).Pins[0].Name;
            var b=next.Graph.Component(Other).Pins[0].Name;
            next.WireRoutes.Add(new WireRoute(new WireRouteId("board.route"),PinId.Of(Owner,a),PinId.Of(Other,b),
                new[] {new WireRoutePoint(0,.02,.01),new WireRoutePoint(.01,.02,.01)},
                WireRoutingMode.SmoothCurve,0xFFDB4D4Du,.0004));
            return ProjectPhysicalEdits.Copy(next);
        }
    }
}
