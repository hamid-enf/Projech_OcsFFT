using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class CarrierSeatingBoundaryTests
    {
        public static void Run()
        {
            RigidFit();
            SeatCopy();
            AllPinsSeated();
            NoStripShunts();
            AboveBoard();
            NoBodyScale();
            DetachCopy();
            DetachKeepsDevice();
            SeatedRemoveRefused();
            SeatedAttachRefused();
            SeatedFreeMoveRefused();
            MissingAssignment();
            ExtraAssignment();
            DuplicateAssignment();
            WrongOwner();
            InsertionLow();
            InsertionHigh();
            NonfiniteInsertion();
            Remount();
            BenchDetachDrop();
        }
        private static void RigidFit()
        {
            var source=Project(Adapted());
            string before=source.ToJson();
            var pose=ProjectPhysicalSeating.Fit(source,Owner,Targets(source));
            CheckNoSourceMutation(source,before,"rigid carrier fit");
            Check(double.IsFinite(pose.X)&&double.IsFinite(pose.Y)&&double.IsFinite(pose.Z),"carrier exact fit returns finite rigid pose");
            Check(double.IsFinite(pose.RotationRadians),"carrier exact fit has explicit planar orientation");
        }
        private static void SeatCopy()
        {
            var source=Project(Adapted());
            string before=source.ToJson();
            var next=ProjectPhysicalSeating.Seat(source,Owner,Targets(source));
            CheckNoSourceMutation(source,before,"seating actual carrier headers");
            Check(!ReferenceEquals(source,next),"seating returns independent main document");
            CheckFit(next);
        }
        private static void AllPinsSeated()
        {
            var next=Seated();
            var part=next.PhysicalParts.Require(Owner);
            Check(next.BreadboardSeats.Seats.Count(s=>s.Pin.Owner==Owner)==part.Pins.Count,"every device pin has a physical header contact");
            foreach(var pin in part.Pins)
            {
                Check(next.BreadboardSeats.Contains(PinId.Of(Owner,pin)),"actual named device pin participates in seating");
                Check(!next.Graph.NetOf(PinId.Of(Owner,pin)).IsEmpty,"unconnected header receives explicit logical terminal identity");
            }
        }
        private static void NoStripShunts()
        {
            var next=Seated();
            var seats=next.BreadboardSeats.Seats.Where(s=>s.Pin.Owner==Owner).ToArray();
            Check(seats.Select(s=>s.Location).Distinct().Count()==seats.Length,"headers occupy distinct holes");
            Check(seats.Select(s=>(s.Location.BoardId,s.Location.StripId)).Distinct().Count()==seats.Length,"default carrier mount does not short unrelated device terminals on one copper strip");
        }
        private static void AboveBoard()
        {
            var next=Seated();
            Check(next.Placements.TryGet(Owner,out var pose),"seated carrier retains rigid pose");
            var envelope=ProjectPhysicalEnvelope.Create(next.PhysicalParts.Require(Owner),pose);
            var board=Board(next);
            board.LocalToWorld(0,0,0,out _,out _,out double top);
            Check(envelope.MinZ>=top-ProjectPhysicalSeating.PositionTolerance,"carrier board and original body stay above physical breadboard top");
        }
        private static void NoBodyScale()
        {
            var bare=Part();
            var next=Seated();
            CheckOriginalPackage(bare,next.PhysicalParts.Require(Owner));
            CheckPins(bare,next.PhysicalParts.Require(Owner));
        }
        private static void DetachCopy()
        {
            var source=Seated();
            string before=source.ToJson();
            var next=ProjectPhysicalSeating.Detach(source,Owner);
            CheckNoSourceMutation(source,before,"carrier detachment");
            Check(!next.BreadboardSeats.ContainsOwner(Owner),"detachment removes every physical contact of selected owner");
            Check(next.PhysicalParts.Require(Owner).Carrier!=null,"detachment retains visible carrier assembly");
        }
        private static void DetachKeepsDevice()
        {
            var source=Seated();
            var next=ProjectPhysicalSeating.Detach(source,Owner);
            foreach(var pin in source.PhysicalParts.Require(Owner).Pins)
                Check(next.Graph.NetOf(PinId.Of(Owner,pin))==source.Graph.NetOf(PinId.Of(Owner,pin)),"detachment retains named graph nets rather than pretending copper contacts still exist");
            CheckOriginalPackage(source.PhysicalParts.Require(Owner),next.PhysicalParts.Require(Owner));
        }
        private static void SeatedRemoveRefused()
        {
            var source=Seated();
            string before=source.ToJson();
            Reject(()=>PhysicalCarrierPlacement.Remove(source,Owner),"cannot remove occupied header geometry under saved physical contacts");
            CheckNoSourceMutation(source,before,"seated carrier removal refusal");
        }
        private static void SeatedAttachRefused()
        {
            var source=Seated();
            string before=source.ToJson();
            Reject(()=>PhysicalCarrierPlacement.Attach(source,Owner,.002,.008),"cannot change occupied carrier lattice under saved seats");
            CheckNoSourceMutation(source,before,"seated carrier replacement refusal");
        }
        private static void SeatedFreeMoveRefused()
        {
            var source=Seated();
            string before=source.ToJson();
            Reject(()=>ProjectPhysicalEdits.Move(source,Owner,new Placement(.3,.2,.04,0)),"free-space edit cannot leave stale header contacts");
            CheckNoSourceMutation(source,before,"seated free-move refusal");
        }
        private static void MissingAssignment()
        {
            var source=Project(Adapted());
            var targets=new Dictionary<string,BreadboardContactLocation>(Targets(source));
            targets.Remove(targets.Keys.First());
            string before=source.ToJson();
            Reject(()=>ProjectPhysicalSeating.Seat(source,Owner,targets),"partial carrier insertion cannot omit last supply/control pin");
            CheckNoSourceMutation(source,before,"partial header assignment refusal");
        }
        private static void ExtraAssignment()
        {
            var source=Project(Adapted());
            var targets=new Dictionary<string,BreadboardContactLocation>(Targets(source));
            targets.Add("fabricated.pin",targets.Values.First());
            Reject(()=>ProjectPhysicalSeating.Seat(source,Owner,targets),"foreign carrier terminal cannot acquire a graph contact");
        }
        private static void DuplicateAssignment()
        {
            var source=Project(Adapted());
            var targets=new Dictionary<string,BreadboardContactLocation>(Targets(source));
            targets[targets.Keys.Last()]=targets.Values.First();
            Reject(()=>ProjectPhysicalSeating.Seat(source,Owner,targets),"two headers cannot share one physical aperture");
        }
        private static void WrongOwner()
        {
            var source=Project(Adapted());
            var targets=Targets(source);
            Reject(()=>ProjectPhysicalSeating.Seat(source,Other,targets),"seating target map cannot fabricate selected owner");
        }
        private static void InsertionLow()
        {
            var source=Project(Adapted());
            var targets=Targets(source);
            Reject(()=>ProjectPhysicalSeating.Seat(source,Owner,targets,0),"zero-depth carrier contact not inferred");
            Reject(()=>ProjectPhysicalSeating.Seat(source,Owner,targets,-.001),"header withdrawn above board is not a seated contact");
        }
        private static void InsertionHigh()
        {
            var source=Project(Adapted());
            var targets=Targets(source);
            Reject(()=>ProjectPhysicalSeating.Seat(source,Owner,targets,.0041),"excessive header insertion cannot sink device into board");
        }
        private static void NonfiniteInsertion()
        {
            var source=Project(Adapted());
            var targets=Targets(source);
            Reject(()=>ProjectPhysicalSeating.Seat(source,Owner,targets,double.NaN),"NaN header insertion refused");
            Reject(()=>ProjectPhysicalSeating.Seat(source,Owner,targets,double.PositiveInfinity),"infinite header insertion refused");
        }
        private static void Remount()
        {
            var seated=Seated();
            var detached=ProjectPhysicalSeating.Detach(seated,Owner);
            var next=ProjectPhysicalSeating.Seat(detached,Owner,Targets(detached));
            CheckFit(next);
            foreach(var pin in seated.PhysicalParts.Require(Owner).Pins)
                Check(next.Graph.NetOf(PinId.Of(Owner,pin))==seated.Graph.NetOf(PinId.Of(Owner,pin)),"remount does not synthesize a second logical terminal net");
        }
        private static void BenchDetachDrop()
        {
            var seated=Seated();
            string before=seated.ToJson();
            var result=PhysicalCarrierPlacement.Drop(seated,Owner,new Placement(.3,.2,.04,0),Board(seated).Id);
            CheckNoSourceMutation(seated,before,"drag from seated carrier to bench");
            Check(!result.Seated&&!result.Project.BreadboardSeats.ContainsOwner(Owner),"bench drag explicitly detaches all actual headers");
            Check(result.UsesCarrier,"bench drag does not strip attached carrier");
            CheckOriginalPackage(seated.PhysicalParts.Require(Owner),result.Project.PhysicalParts.Require(Owner));
        }
    }
}
