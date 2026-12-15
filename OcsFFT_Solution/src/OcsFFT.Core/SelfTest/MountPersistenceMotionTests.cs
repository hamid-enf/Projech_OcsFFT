using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using Enf.OcsFFT.Core.Lab.Analysis;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountPersistenceMotionTests
    {
        public static void Run()
        {
            MovedFreeRoundTrip();
            SeatedStepRoundTrip();
            HalfTurnRoundTrip();
            DetachRoundTrip();
            BoardPoseRoundTrip();
            CompletePinMap();
            OriginalBytes();
            StableReopen();
            IndependentCopies();
            OriginalFingerprint();
            MovedFingerprint();
            RotatedFingerprint();
            DetachedFingerprint();
            SettingsRetention();
            NetRetention();
            MountIdentityRetention();
            HeaderPositionRetention();
            InputDocumentImmutable();
            FailedMotionFingerprint();
            NullFingerprint();
        }
        private static LabProject Reopen(LabProject source)
        {
            var read=LabProject.FromJson(source.ToJson());
            if(!read.Ok) throw new ArgumentException("Authored moved project cannot reopen: "+read.Detail);
            return read.Project;
        }
        private static void MovedFreeRoundTrip()
        {
            var source=PhysicalRetainedMotion.Translate(Free(),Owner,.02,-.01,.005);
            SamePose(Current(Reopen(source)),Current(source),"free motion persisted rigid pose");
        }
        private static void SeatedStepRoundTrip()
        {
            var source=PhysicalRetainedMotion.StepOnBoard(SeatedIc(),Owner,2,0);
            var next=Reopen(source);
            SamePose(Current(next),Current(source),"seated step persisted pose");
            SameSeatCount(source,next);
        }
        private static void HalfTurnRoundTrip()
        {
            var source=PhysicalRetainedMotion.Rotate(SeatedIc(),Owner,Math.PI);
            var next=Reopen(source);
            SameSeatCount(source,next);
            SameNets(source,next);
        }
        private static void DetachRoundTrip()
        {
            var source=PhysicalRetainedMotion.DetachTo(SeatedPrimitive(),Owner,new Placement(.3,.2,.04,0));
            var next=Reopen(source);
            Check(!next.BreadboardSeats.ContainsOwner(Owner),"bench detach persists absence of actual physical contacts");
            Check(next.PhysicalParts.Require(Owner).Carrier!=null,"bench detach persists visible adapter");
        }
        private static void BoardPoseRoundTrip()
        {
            var source=PhysicalRetainedMotion.StepOnBoard(RotatedBoard(),Owner,1,0);
            var next=Reopen(source);
            SamePose(Board(next).Placement,Board(source).Placement,"independent rotated-board pose persisted");
            CheckFit(next);
        }
        private static void CompletePinMap()
        {
            var source=PhysicalRetainedMotion.Rotate(SeatedIc(),Owner,Math.PI);
            var next=Reopen(source);
            Check(source.PhysicalParts.Require(Owner).Carrier.PinMap()==next.PhysicalParts.Require(Owner).Carrier.PinMap(),"moved document reconstructs complete numbered carrier map");
        }
        private static void OriginalBytes()
        {
            var bare=Part();
            var source=PhysicalRetainedMotion.StepOnBoard(SeatedIc(),Owner,1,0);
            Check(Bytes(Reopen(source).PhysicalParts.Require(Owner))==Bytes(bare),"moved persisted part preserves original body and law construction bytes");
        }
        private static void StableReopen()
        {
            var source=PhysicalRetainedMotion.StepOnBoard(SeatedPrimitive(),Owner,-1,0);
            string first=Reopen(source).ToJson();
            string second=Reopen(Reopen(source)).ToJson();
            Check(first==second,"repeated moved-project reconstruction canonical");
        }
        private static void IndependentCopies()
        {
            var source=SeatedPrimitive();
            var first=Reopen(source);
            var second=Reopen(source);
            Check(!ReferenceEquals(first.PhysicalParts.Require(Owner).Carrier,second.PhysicalParts.Require(Owner).Carrier),"separate moved-project imports own carrier geometry objects");
            first.BreadboardSeats.RemoveComponent(Owner);
            Check(second.BreadboardSeats.ContainsOwner(Owner),"independent import retains contacts after another document's edit");
        }
        private static void OriginalFingerprint()
        {
            var source=SeatedPrimitive();
            Check(ProjectPhysicalRun.Fingerprint(source)==ProjectPhysicalRun.Fingerprint(Reopen(source)),"canonical reopen retains full main-document fingerprint");
        }
        private static void MovedFingerprint()
        {
            var source=SeatedPrimitive();
            var next=PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0);
            Check(ProjectPhysicalRun.Fingerprint(source)!=ProjectPhysicalRun.Fingerprint(next),"changed pose/contact snapshot invalidates old publication fingerprint");
        }
        private static void RotatedFingerprint()
        {
            var source=SeatedIc();
            var next=PhysicalRetainedMotion.Rotate(source,Owner,Math.PI);
            Check(ProjectPhysicalRun.Fingerprint(source)!=ProjectPhysicalRun.Fingerprint(next),"changed actual pin-to-hole assignment invalidates old publication fingerprint");
        }
        private static void DetachedFingerprint()
        {
            var source=SeatedPrimitive();
            var next=PhysicalRetainedMotion.DetachTo(source,Owner,new Placement(.3,.2,.04,0));
            Check(ProjectPhysicalRun.Fingerprint(source)!=ProjectPhysicalRun.Fingerprint(next),"detached board copper paths cannot reuse seated publication identity");
        }
        private static void SettingsRetention()
        {
            var source=ProjectPhysicalEdits.SetSettings(SeatedPrimitive(),new ProjectPhysicalSettings(.00002,.002));
            var next=Reopen(PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0));
            Check(next.PhysicalSettings.Step==source.PhysicalSettings.Step,"movement/reopen preserves requested analysis step");
            Check(next.PhysicalSettings.Duration==source.PhysicalSettings.Duration,"movement/reopen preserves requested horizon");
            Check(next.PhysicalSettings.UseNominalInfrastructure==source.PhysicalSettings.UseNominalInfrastructure,"movement/reopen cannot change infrastructure opt-in");
        }
        private static void NetRetention()
        {
            var source=SeatedIc();
            var next=Reopen(PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0));
            SameNets(source,next);
            Check(source.Graph.Nets.Count==next.Graph.Nets.Count,"reopened moved part does not duplicate terminal nets");
        }
        private static void MountIdentityRetention()
        {
            var source=RotatedBoard();
            var next=Reopen(PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0));
            Check(PhysicalRetainedMotion.SeatedBoard(next,Owner)==Board(source).Id,"actual seated-board identity survives movement/reopen");
        }
        private static void HeaderPositionRetention()
        {
            var source=PhysicalRetainedMotion.Rotate(SeatedIc(),Owner,Math.PI);
            var next=Reopen(source);
            foreach(var name in source.PhysicalParts.Require(Owner).Pins)
            {
                var before=ProjectPhysicalHarness.Endpoint(source,PinId.Of(Owner,name));
                var after=ProjectPhysicalHarness.Endpoint(next,PinId.Of(Owner,name));
                Near(after.X,before.X,"reopened header x");
                Near(after.Y,before.Y,"reopened header y");
                Near(after.Z,before.Z,"reopened header z");
            }
        }
        private static void InputDocumentImmutable()
        {
            var source=SeatedIc();
            string before=source.ToJson();
            Reopen(PhysicalRetainedMotion.StepOnBoard(source,Owner,1,0));
            CheckNoSourceMutation(source,before,"moved document persistence");
        }
        private static void FailedMotionFingerprint()
        {
            var source=SeatedPrimitive();
            string fingerprint=ProjectPhysicalRun.Fingerprint(source);
            Reject(()=>PhysicalRetainedMotion.Rotate(source,Owner,.1),"failed motion fingerprint witness");
            Check(ProjectPhysicalRun.Fingerprint(source)==fingerprint,"failed edit cannot invalidate source publication identity by partial mutation");
        }
        private static void NullFingerprint()
        {
            Reject(()=>ProjectPhysicalRun.Fingerprint(null),"null publication fingerprint source");
        }
    }
}
