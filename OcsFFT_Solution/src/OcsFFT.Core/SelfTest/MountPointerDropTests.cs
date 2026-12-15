using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountPointerDropTests
    {
        public static void Run()
        {
            ExactDrop();
            NearbyDrop();
            NoHiddenTurn();
            FailedDropKeepsSeats();
            BenchDrop();
            BenchHeight();
            BenchCollision();
            OtherBoard();
            BoardOverlap();
            SelectedOverlap();
            UnknownPreferredBench();
            UnknownOwner();
            NullDrop();
            OutOfWorkspace();
            SourceUnchanged();
            NoCarrierLoss();
            NoPackageRewrite();
            DirectOnly();
        }
        private static void ExactDrop()
        {
            var source=SeatedPrimitive();
            var result=PhysicalCarrierPlacement.Drop(source,Owner,Current(source),Board(source).Id);
            Check(result.Seated,"exact pointer drop can reseat same actual pattern");
            SamePose(Current(result.Project),Current(source),"exact drop retains centre and orientation");
            CheckFit(result.Project);
        }
        private static void NearbyDrop()
        {
            var source=SeatedPrimitive();
            var pose=Current(source);
            pose.X+=.0002;
            var result=PhysicalCarrierPlacement.Drop(source,Owner,pose,Board(source).Id);
            Check(result.Seated,"nearby pointer drift can snap within explicit actual-pitch bound");
            Check(PhysicalMountGeometry.PlanarDistance(Current(result.Project),pose)<=.8*Board(source).Definition.PitchM,"adopted pointer snap within bounded planar distance");
        }
        private static void NoHiddenTurn()
        {
            var source=SeatedPrimitive();
            var pose=Current(source);
            pose.RotationRadians+=.17;
            var result=PhysicalCarrierPlacement.Drop(source,Owner,pose,Board(source).Id);
            Check(!result.Seated,"pointer cannot rotate off-lattice package to an unrequested supported angle");
            Check(result.Project.ToJson()==source.ToJson(),"failed orientation drop returns original complete document");
        }
        private static void FailedDropKeepsSeats()
        {
            var source=SeatedPrimitive();
            var pose=Current(source);
            pose.Y=.001;
            pose.RotationRadians=.13;
            var result=PhysicalCarrierPlacement.Drop(source,Owner,pose,Board(source).Id);
            Check(!result.Seated,"unsupported exact angle has no forced mount");
            Check(result.Project.BreadboardSeats.ContainsOwner(Owner),"failed board drop preserves previous actual contacts");
            SameNets(source,result.Project);
        }
        private static void BenchDrop()
        {
            var source=SeatedPrimitive();
            var result=PhysicalCarrierPlacement.Drop(source,Owner,new Placement(.3,.2,.04,0),Board(source).Id);
            Check(!result.Seated,"bench destination is not pulled to active board");
            Check(!result.Project.BreadboardSeats.ContainsOwner(Owner),"successful bench drop explicitly detaches all actual headers");
            SameNets(source,result.Project);
            Check(!result.Project.Breadboards.TryGetMount(Owner,out _),"bench drop clears board-motion mount association too");
        }
        private static void BenchHeight()
        {
            var source=SeatedPrimitive();
            var result=PhysicalCarrierPlacement.Drop(source,Owner,new Placement(.3,.2,.08,.2),Board(source).Id);
            SamePose(Current(result.Project),new Placement(.3,.2,.08,.2),"bench drop keeps explicit requested height and angle");
        }
        private static void BenchCollision()
        {
            var source=SeatedPrimitive();
            source=ProjectPhysicalEdits.Add(source,Other,Primitive().WithCarrier(),new Placement(.3,.2,.04,0),"R2");
            RefuseUnchanged(source,()=>PhysicalCarrierPlacement.Drop(source,Owner,new Placement(.3,.2,.04,0),Board(source).Id),"bench drop collision cannot detach source contacts");
        }
        private static void OtherBoard()
        {
            var source=Free();
            var second=AddBoard(source,"destination.other",new Placement(.24,.14,.01,0));
            second.LocalToWorld(0,0,.005,out double x,out double y,out double z);
            var result=PhysicalCarrierPlacement.Drop(source,Owner,new Placement(x,y,z,0),Board(source).Id);
            Check(result.Seated,"pointer over a different existing board mounts to that board");
            Check(PhysicalRetainedMotion.SeatedBoard(result.Project,Owner)==second.Id,"drop uses actual under-pointer identity, not stale active-board hint");
        }
        private static void BoardOverlap()
        {
            var source=SeatedPrimitive();
            AddBoard(source,"overlap",new Placement());
            RefuseUnchanged(source,()=>PhysicalCarrierPlacement.Drop(source,Owner,Current(source),default(BoardId)),"ambiguous overlapping-board drop cannot guess physical copper identity");
        }
        private static void SelectedOverlap()
        {
            var source=Free();
            var second=AddBoard(source,"overlap",new Placement());
            var result=PhysicalCarrierPlacement.Drop(source,Owner,new Placement(0,0,.005,0),second.Id);
            Check(result.Seated,"explicit selected board resolves overlapping geometric destinations");
            Check(PhysicalRetainedMotion.SeatedBoard(result.Project,Owner)==second.Id,"selected overlapping-board identity retained by every header");
        }
        private static void UnknownPreferredBench()
        {
            var source=Free();
            var result=PhysicalCarrierPlacement.Drop(source,Owner,new Placement(.3,.2,.04,0),new BoardId("stale"));
            Check(!result.Seated&&!result.Project.BreadboardSeats.ContainsOwner(Owner),"stale preferred board does not create invisible bench contacts");
        }
        private static void UnknownOwner()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalCarrierPlacement.Drop(source,Other,new Placement(.3,.2,.04,0),Board(source).Id),"unknown drop owner");
        }
        private static void NullDrop()
        {
            Reject(()=>PhysicalCarrierPlacement.Drop(null,Owner,new Placement(),default(BoardId)),"null drop source");
        }
        private static void OutOfWorkspace()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalCarrierPlacement.Drop(source,Owner,new Placement(.6,0,.04,0),Board(source).Id),"out-of-workspace drop cannot be published");
        }
        private static void SourceUnchanged()
        {
            var source=SeatedPrimitive();
            string before=source.ToJson();
            PhysicalCarrierPlacement.Drop(source,Owner,new Placement(.3,.2,.04,0),Board(source).Id);
            CheckNoSourceMutation(source,before,"successful pointer plan");
        }
        private static void NoCarrierLoss()
        {
            var source=SeatedPrimitive();
            var result=PhysicalCarrierPlacement.Drop(source,Owner,new Placement(.3,.2,.04,0),Board(source).Id);
            Check(result.UsesCarrier,"drop result reports retained adapter");
            Check(result.Project.PhysicalParts.Require(Owner).Carrier.PinMap()==source.PhysicalParts.Require(Owner).Carrier.PinMap(),"drop cannot silently remove or renumber attached carrier");
        }
        private static void NoPackageRewrite()
        {
            var source=SeatedIc();
            var result=PhysicalCarrierPlacement.Drop(source,Owner,new Placement(.3,.2,.04,0),Board(source).Id);
            CheckOriginalPackage(source.PhysicalParts.Require(Owner),result.Project.PhysicalParts.Require(Owner));
        }
        private static void DirectOnly()
        {
            var source=SeatedPrimitive();
            var result=PhysicalCarrierPlacement.Drop(source,Owner,Current(source),Board(source).Id,false);
            Check(result.Seated&&result.UsesCarrier,"disabling new carrier creation does not discard already retained explicit adapter");
        }
    }
}
