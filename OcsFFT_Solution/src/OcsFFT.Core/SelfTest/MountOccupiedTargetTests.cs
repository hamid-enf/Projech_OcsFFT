using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountOccupiedTargetTests
    {
        public static void Run()
        {
            SourceHolesNotObstacles();
            OtherOwnerHoleBlocks();
            OtherOwnerBodyBlocks();
            FailedTargetKeepsOriginalContacts();
            FailedTargetKeepsOriginalNets();
            FailedRotationKeepsMount();
            WrongBoardTargetRefused();
            IndependentDestinations();
            SourceOtherOwnerRetained();
            ClearingObstacleAllowsStep();
            CandidateClearanceBeforeCap();
            ManualReseatClearance();
            CarrierResizeClearance();
            NoCollisionRelabeling();
        }
        private static LabProject Blocked(bool occupyHole)
        {
            var source=SeatedPrimitive();
            var proposed=Current(source);
            proposed.X+=Board(source).Definition.PitchM;
            source=ProjectPhysicalEdits.Add(source,Other,Primitive().WithCarrier(),
                proposed,"R2");
            if(occupyHole)
            {
                var target=PhysicalMountGeometry.ExactTargets(source,Owner,Board(source).Id,proposed)["P"];
                var pin=PinId.Of(Other,"P");
                var net=new NetId("blocked.other.pin");
                source.Graph.AddNet(net,false);
                source.Graph.Connect(pin,net);
                source.BreadboardSeats.Seat(pin,target);
                source.Breadboards.Mount(Other,Board(source).Id);
            }
            return source;
        }
        private static void SourceHolesNotObstacles()
        {
            var source=SeatedPrimitive();
            var next=PhysicalRetainedMotion.ReseatAt(source,Owner,Board(source).Id,Current(source));
            SameSeatCount(source,next);
            SamePose(Current(next),Current(source),"self-owned holes can be retained by exact reseat");
        }
        private static void OtherOwnerHoleBlocks()
        {
            var source=Blocked(true);
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0),"actual other-owner aperture cannot be stolen by retained step");
        }
        private static void OtherOwnerBodyBlocks()
        {
            var source=Blocked(false);
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0),"free destination holes do not override body collision");
        }
        private static void FailedTargetKeepsOriginalContacts()
        {
            var source=Blocked(false);
            var locations=source.BreadboardSeats.Seats.Where(s=>s.Pin.Owner==Owner).Select(s=>s.Location).ToArray();
            Reject(()=>PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0),"blocked step");
            Check(source.BreadboardSeats.Seats.Where(s=>s.Pin.Owner==Owner).Select(s=>s.Location).SequenceEqual(locations),"collision refusal retains every previous actual contact");
        }
        private static void FailedTargetKeepsOriginalNets()
        {
            var source=Blocked(false);
            var first=source.Graph.NetOf(PinId.Of(Owner,"P"));
            var second=source.Graph.NetOf(PinId.Of(Owner,"N"));
            Reject(()=>PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0),"blocked net-preservation witness");
            Check(source.Graph.NetOf(PinId.Of(Owner,"P"))==first,"failed target keeps first named net");
            Check(source.Graph.NetOf(PinId.Of(Owner,"N"))==second,"failed target keeps second named net");
        }
        private static void FailedRotationKeepsMount()
        {
            var source=SeatedPrimitive();
            var board=PhysicalRetainedMotion.SeatedBoard(source,Owner);
            Reject(()=>PhysicalRetainedMotion.Rotate(source,Owner,.2),"invalid seated angle");
            Check(PhysicalRetainedMotion.SeatedBoard(source,Owner)==board,"failed rotation preserves actual board association");
        }
        private static void WrongBoardTargetRefused()
        {
            var source=SeatedPrimitive();
            var second=AddBoard(source,"separate",new Placement(.25,.15,0,0));
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.ReseatAt(source,Owner,second.Id,Current(source)),"exact source pose cannot borrow hole coordinates from another board");
        }
        private static void IndependentDestinations()
        {
            var source=SeatedPrimitive();
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0);
            var contacts=next.BreadboardSeats.Seats.Where(s=>s.Pin.Owner==Owner).ToArray();
            Check(contacts.Select(s=>s.Location).Distinct().Count()==contacts.Length,"successful step occupies one distinct actual aperture per terminal");
            Check(contacts.Select(s=>s.Location.StripId).Distinct().Count()==contacts.Length,"successful step cannot short independent pins through shared copper");
        }
        private static void SourceOtherOwnerRetained()
        {
            var source=Blocked(false);
            var other=source.PhysicalParts.Require(Other);
            Reject(()=>PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0),"other-owner retention witness");
            Check(Bytes(source.PhysicalParts.Require(Other))==Bytes(other),"collision policy does not move, resize or remove obstacle part");
        }
        private static void ClearingObstacleAllowsStep()
        {
            var source=Blocked(false);
            source=ProjectPhysicalEdits.Move(source,Other,new Placement(.3,.2,.04,0));
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0);
            SameSeatCount(source,next);
            Near(Current(next).X-Current(source).X,Board(source).Definition.PitchM,"explicitly moving obstacle permits exact original intended step");
        }
        private static void CandidateClearanceBeforeCap()
        {
            var source=Blocked(false);
            var search=PhysicalSeatCandidateSearch.Find(source,Owner,Board(source).Id,
                maximumCandidates:1,independentStrips:true,limits:PhysicalMountSearchLimits.Pointer(Board(source)));
            foreach(var candidate in search.Candidates)
                Check(PhysicalRetainedClearance.Inspect(source,Owner,candidate.Pose).Clear,"bounded candidate inventory excludes retained-body collision before result cap");
        }
        private static void ManualReseatClearance()
        {
            var source=Blocked(false);
            var proposed=Current(source);
            proposed.X+=Board(source).Definition.PitchM;
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.ReseatAt(source,Owner,Board(source).Id,proposed),"manual exact-pose reseat cannot bypass same body obstacle check");
        }
        private static void CarrierResizeClearance()
        {
            var source=Free();
            source=ProjectPhysicalEdits.Add(source,Other,Primitive().WithCarrier(),Current(source),"R2");
            RefuseUnchanged(source,()=>ProjectPhysicalGeometryEdits.PrimitiveBody(source,Owner,.02,.005,.005,
                "Body","Leads","Explicit authored dimensions"),"carrier-preserving package resize cannot bypass retained collision policy");
        }
        private static void NoCollisionRelabeling()
        {
            var source=Blocked(false);
            var definition=source.Graph.Component(Other).Definition;
            Reject(()=>PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0),"blocked source identity witness");
            Check(source.Graph.Component(Other).Definition==definition,"failed movement cannot replace obstacle with generic nonphysical placeholder");
        }
    }
}
