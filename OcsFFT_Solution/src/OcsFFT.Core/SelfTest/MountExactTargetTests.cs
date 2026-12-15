using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountExactTargetTests
    {
        public static void Run()
        {
            CompleteMap();
            SameActualHoles();
            IndependentStrips();
            NoSourceMutation();
            UnknownBoard();
            UnknownOwner();
            NullProject();
            OffLatticeX();
            OffLatticeY();
            HalfTurnTargets();
            QuarterTurnMissesTrench();
            BoardFrame();
            ElevatedBoard();
            HeaderWorldLedger();
            WorkspaceRefusal();
            ReadOnlyMapping();
            PreserveOrder();
            ExactReseat();
            BadDepth();
            NoFitSubstitution();
        }
        private static void CompleteMap()
        {
            var source=SeatedIc();
            var targets=PhysicalMountGeometry.ExactTargets(source,Owner,Board(source).Id,Current(source));
            Check(targets.Count==source.PhysicalParts.Require(Owner).Pins.Count,"exact map contains every supply/control/device terminal");
            Check(source.PhysicalParts.Require(Owner).Pins.All(targets.ContainsKey),"exact map uses original named pins, not generic first-two-pin labels");
        }
        private static void SameActualHoles()
        {
            var source=SeatedPrimitive();
            var targets=PhysicalMountGeometry.ExactTargets(source,Owner,Board(source).Id,Current(source));
            foreach(var seat in source.BreadboardSeats.Seats.Where(s=>s.Pin.Owner==Owner))
                Check(targets[seat.Pin.PinName].Equals(seat.Location),"exact reconstruction returns saved actual header hole");
        }
        private static void IndependentStrips()
        {
            var source=SeatedIc();
            var targets=PhysicalMountGeometry.ExactTargets(source,Owner,Board(source).Id,Current(source));
            Check(targets.Values.Select(t=>t.StripId).Distinct().Count()==targets.Count,"exact default mapping cannot share conductive strip");
        }
        private static void NoSourceMutation()
        {
            var source=SeatedIc();
            string before=source.ToJson();
            PhysicalMountGeometry.ExactTargets(source,Owner,Board(source).Id,Current(source));
            CheckNoSourceMutation(source,before,"exact target reconstruction");
        }
        private static void UnknownBoard()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalMountGeometry.ExactTargets(source,Owner,new BoardId("absent"),Current(source)),"exact mapping cannot use absent board");
        }
        private static void UnknownOwner()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalMountGeometry.ExactTargets(source,Other,Board(source).Id,Current(source)),"exact mapping cannot invent physical owner");
        }
        private static void NullProject()
        {
            Reject(()=>PhysicalMountGeometry.ExactTargets(null,Owner,default(BoardId),new Placement()),"null exact map source");
        }
        private static void OffLatticeX()
        {
            var source=SeatedPrimitive();
            var pose=Current(source);
            pose.X+=.001;
            RefuseUnchanged(source,()=>PhysicalMountGeometry.ExactTargets(source,Owner,Board(source).Id,pose),"off-lattice x cannot snap to old contact");
        }
        private static void OffLatticeY()
        {
            var source=SeatedPrimitive();
            var pose=Current(source);
            pose.Y+=.001;
            RefuseUnchanged(source,()=>PhysicalMountGeometry.ExactTargets(source,Owner,Board(source).Id,pose),"off-lattice y cannot infer bent headers");
        }
        private static void HalfTurnTargets()
        {
            var source=SeatedPrimitive();
            var pose=Current(source);
            pose.RotationRadians+=Math.PI;
            var targets=PhysicalMountGeometry.ExactTargets(source,Owner,Board(source).Id,pose);
            var first=source.PhysicalParts.Require(Owner).Pins[0];
            var old=source.BreadboardSeats.Seats.Single(s=>s.Pin==PinId.Of(Owner,first));
            Check(!targets[first].Equals(old.Location),"half-turn keeps pin name while moving its actual contact");
        }
        private static void QuarterTurnMissesTrench()
        {
            var source=SeatedPrimitive();
            var pose=Current(source);
            pose.RotationRadians+=Math.PI*.5;
            Reject(()=>PhysicalMountGeometry.ExactTargets(source,Owner,Board(source).Id,pose),"trench has no virtual centre-row apertures");
        }
        private static void BoardFrame()
        {
            var source=RotatedBoard();
            var targets=PhysicalMountGeometry.ExactTargets(source,Owner,Board(source).Id,Current(source));
            Check(targets.Values.All(t=>t.BoardId==Board(source).Id),"rotated board identity retained per actual target");
            Check(targets.Values.Distinct().Count()==targets.Count,"rotated frame retains distinct physical apertures");
        }
        private static void ElevatedBoard()
        {
            var source=RotatedBoard();
            double depth=PhysicalMountGeometry.Insertion(source,Owner,Board(source).Id,Current(source));
            Near(depth,.001,"board elevation not mistaken for lead withdrawal");
        }
        private static void HeaderWorldLedger()
        {
            var source=SeatedIc();
            var board=Board(source);
            var targets=PhysicalMountGeometry.ExactTargets(source,Owner,board.Id,Current(source));
            foreach(var pair in targets)
            {
                Check(board.Definition.TryGetHolePosition(pair.Value,out double x,out double y),"mapped target exists in actual board strip definition");
                board.LocalToWorld(x,y,0,out double wx,out double wy,out _);
                var tip=ProjectPhysicalHarness.Endpoint(source,PinId.Of(Owner,pair.Key));
                Near(tip.X,wx,"wire endpoint x equals inserted header hole");
                Near(tip.Y,wy,"wire endpoint y equals inserted header hole");
            }
        }
        private static void WorkspaceRefusal()
        {
            var source=Free();
            Reject(()=>PhysicalMountGeometry.ExactTargets(source,Owner,Board(source).Id,new Placement(.6,0,.02,0)),"out-of-workspace endpoint map refused");
        }
        private static void ReadOnlyMapping()
        {
            var source=SeatedPrimitive();
            var targets=PhysicalMountGeometry.ExactTargets(source,Owner,Board(source).Id,Current(source));
            Check(targets is System.Collections.ObjectModel.ReadOnlyDictionary<string,BreadboardContactLocation>,"exact target result not exposed as mutable backing dictionary");
        }
        private static void PreserveOrder()
        {
            var source=SeatedIc();
            var part=source.PhysicalParts.Require(Owner);
            var targets=PhysicalMountGeometry.ExactTargets(source,Owner,Board(source).Id,Current(source));
            Check(targets.Keys.SequenceEqual(part.Pins),"target enumeration follows complete original device pin inventory");
        }
        private static void ExactReseat()
        {
            var source=SeatedPrimitive();
            var next=PhysicalRetainedMotion.ReseatAt(source,Owner,Board(source).Id,Current(source));
            SamePose(Current(next),Current(source),"exact reseat cannot relocate centre");
            SameSeatCount(source,next);
        }
        private static void BadDepth()
        {
            var source=SeatedPrimitive();
            var pose=Current(source);
            pose.Z+=.02;
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.ReseatAt(source,Owner,Board(source).Id,pose),"XY alignment alone cannot prove actual insertion");
        }
        private static void NoFitSubstitution()
        {
            var source=SeatedIc();
            var pose=Current(source);
            pose.X+=Board(source).Definition.PitchM*.5;
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.ReseatAt(source,Owner,Board(source).Id,pose),"exact reseat cannot choose a nearby valid column instead");
        }
    }
}
