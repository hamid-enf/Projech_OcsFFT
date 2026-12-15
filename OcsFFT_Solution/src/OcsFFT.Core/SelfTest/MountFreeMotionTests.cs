using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountFreeMotionTests
    {
        public static void Run()
        {
            ReadPose();
            NullPose();
            MissingOwner();
            MissingPlacement();
            FreeBoardIdentity();
            TranslateX();
            TranslateY();
            TranslateZ();
            TranslateCombined();
            ZeroTranslation();
            InvalidDx();
            InvalidDy();
            InvalidDz();
            OverflowDisplacement();
            WorkspaceEscape();
            MoveKeepsPackage();
            FreeNudge();
            ZeroNudge();
            NullTranslate();
            PlaceFreeDirect();
            FreeMotionUnmounts();
        }
        private static void ReadPose()
        {
            var source=Free();
            SamePose(Current(source),new Placement(.2,.1,.03,0),"main pose authoritative");
            Check(PhysicalRetainedMotion.SeatedBoard(source,Owner).IsEmpty,"free package does not invent a board mount");
        }
        private static void NullPose()
        {
            Reject(()=>PhysicalRetainedMotion.Pose(null,Owner),"null source pose");
        }
        private static void MissingOwner()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Pose(source,Other),"unknown owner pose");
        }
        private static void MissingPlacement()
        {
            var source=Free();
            source.Placements.Remove(Owner);
            Reject(()=>PhysicalRetainedMotion.Pose(source,Owner),"missing main placement is not silently defaulted to origin");
        }
        private static void FreeBoardIdentity()
        {
            var source=Free();
            Check(PhysicalRetainedMotion.SeatedBoard(source,Owner).IsEmpty,"free package has no physical seated-board identity");
            Check(!source.BreadboardSeats.ContainsOwner(Owner),"free fixture contains no hidden physical contacts");
        }
        private static void TranslateX()
        {
            var source=Free();
            string before=source.ToJson();
            var next=PhysicalRetainedMotion.Translate(source,Owner,.01,0);
            SamePose(Current(next),new Placement(.21,.1,.03,0),"free x translation");
            CheckNoSourceMutation(source,before,"free x translation");
        }
        private static void TranslateY()
        {
            var source=Free();
            var next=PhysicalRetainedMotion.Translate(source,Owner,0,-.02);
            SamePose(Current(next),new Placement(.2,.08,.03,0),"free y translation");
            Check(!next.BreadboardSeats.ContainsOwner(Owner),"free y translation does not auto-seat");
        }
        private static void TranslateZ()
        {
            var source=Free();
            var next=PhysicalRetainedMotion.Translate(source,Owner,0,0,.01);
            SamePose(Current(next),new Placement(.2,.1,.04,0),"free z translation");
            Check(next.PhysicalParts.Require(Owner).Carrier!=null,"vertical free movement retains carrier");
        }
        private static void TranslateCombined()
        {
            var source=Free();
            var next=PhysicalRetainedMotion.Translate(source,Owner,-.01,.02,.005);
            SamePose(Current(next),new Placement(.19,.12,.035,0),"combined translation");
            Check(!ReferenceEquals(source,next),"combined translation returns independent document");
        }
        private static void ZeroTranslation()
        {
            var source=Free();
            var next=PhysicalRetainedMotion.Translate(source,Owner,0,0,0);
            SamePose(Current(next),Current(source),"zero translation pose");
            CheckOriginalPackage(source.PhysicalParts.Require(Owner),next.PhysicalParts.Require(Owner));
        }
        private static void InvalidDx()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Translate(source,Owner,double.NaN,0),"NaN x displacement");
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Translate(source,Owner,double.PositiveInfinity,0),"infinite x displacement");
        }
        private static void InvalidDy()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Translate(source,Owner,0,double.NaN),"NaN y displacement");
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Translate(source,Owner,0,double.NegativeInfinity),"infinite y displacement");
        }
        private static void InvalidDz()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Translate(source,Owner,0,0,double.NaN),"NaN z displacement");
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Translate(source,Owner,0,0,double.PositiveInfinity),"infinite z displacement");
        }
        private static void OverflowDisplacement()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Translate(source,Owner,double.MaxValue,double.MaxValue),"unrepresented displacement");
        }
        private static void WorkspaceEscape()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Translate(source,Owner,.4,0),"body and headers cannot leave workspace");
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Translate(source,Owner,0,0,.5),"lifted carrier body cannot leave workspace ceiling");
        }
        private static void MoveKeepsPackage()
        {
            var source=Free();
            var next=PhysicalRetainedMotion.Translate(source,Owner,.01,.01,.01);
            CheckOriginalPackage(source.PhysicalParts.Require(Owner),next.PhysicalParts.Require(Owner));
            CheckPins(source.PhysicalParts.Require(Owner),next.PhysicalParts.Require(Owner));
            Check(source.PhysicalParts.Require(Owner).Carrier.PinMap()==next.PhysicalParts.Require(Owner).Carrier.PinMap(),"world movement retains exact local device-header routing");
        }
        private static void FreeNudge()
        {
            var source=Free();
            var next=PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,.001,-.002);
            SamePose(Current(next),new Placement(.201,.098,.03,0),"free keyboard movement uses actual requested displacement");
        }
        private static void ZeroNudge()
        {
            var source=Free();
            var next=PhysicalRetainedMotion.NudgeWorldDirection(source,Owner,0,0);
            SamePose(Current(next),Current(source),"zero free nudge");
            Check(!next.BreadboardSeats.ContainsOwner(Owner),"zero nudge does not create board contacts");
        }
        private static void NullTranslate()
        {
            Reject(()=>PhysicalRetainedMotion.Translate(null,Owner,.01,0),"null source translate");
            Reject(()=>PhysicalRetainedMotion.NudgeWorldDirection(null,Owner,.01,0),"null source keyboard nudge");
        }
        private static void FreeMotionUnmounts()
        {
            var source=Free();
            source.Breadboards.Mount(Owner,Board(source).Id);
            var next=PhysicalRetainedMotion.Translate(source,Owner,.01,0);
            Check(!next.Breadboards.TryGetMount(Owner,out _),"free-space movement removes stale board-motion association");
            Check(source.Breadboards.TryGetMount(Owner,out _),"source association unchanged until result adopted");
        }
        private static void PlaceFreeDirect()
        {
            var source=Free();
            string before=source.ToJson();
            var pose=new Placement(.25,.15,.045,.4);
            var next=PhysicalRetainedMotion.PlaceFree(source,Owner,pose);
            SamePose(Current(next),pose,"explicit free pose edit");
            CheckNoSourceMutation(source,before,"explicit free pose edit");
        }
    }
}
