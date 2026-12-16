using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardMotionPrecisionTests
    {
        public static void Run()
        {
            TinyNoOp();
            MeaningfulSmallMotion();
            ElevationIsExact();
            WholeTurnNoRounding();
            BoundedTurn();
            NearBoundaryIsNotClamped();
            MutablePoseExports();
            RepeatedDraftsDeterministic();
        }
        private static void TinyNoOp()
        {
            var source=WithRoute(Legacy());
            var draft=Draft(source,1e-10,-1e-10,1e-10);
            Check(!draft.ChangesDocument,"sub-tolerance board gesture remains explicit no-op");
            Same(draft.Candidate(),source,"tiny no-op does not perturb local route anchors or native headings");
            Check(draft.Publication().BeforeFingerprint==draft.Publication().AfterFingerprint,"tiny no-op keeps exact canonical fingerprint");
        }
        private static void MeaningfulSmallMotion()
        {
            var source=Native();
            var draft=Draft(source,2e-8,0);
            Check(draft.ChangesDocument,"represented board movement above pose tolerance creates real edit");
            Near(Board(draft.Candidate()).Placement.X,2e-8,"small board movement is not snapped to a hole pitch");
            Near(Pose(draft.Candidate()).X-Pose(source).X,2e-8,"small mounted-owner displacement matches board");
            Contacts(source,draft.Candidate());
        }
        private static void ElevationIsExact()
        {
            var source=Empty();
            foreach(double height in new[] {-1e-12,1e-12,-.001,.001})
            {
                Bad(()=>BoardMotionDraft.Prepare(source,Main,new Placement(.1,.08,height,0)),"planar edit never persists even tiny support-plane drift");
                Near(Board(source).Placement.Z,0,"support-plane drift refusal preserves exact original elevation");
            }
            var next=Draft(source).Candidate();
            Check(Board(next).Placement.Z==Board(source).Placement.Z,"accepted board translation retains exact support Z bits");
        }
        private static void WholeTurnNoRounding()
        {
            var source=Draft(WithRoute(Legacy()),.08,-.04,.63).Candidate();
            var positive=BoardMotionDraft.Rotate(source,Main,2*Math.PI);
            var negative=BoardMotionDraft.Rotate(source,Main,-2*Math.PI);
            Check(!positive.ChangesDocument&&!negative.ChangesDocument,"whole turns from noncardinal source are no-ops");
            Same(positive.Candidate(),source,"positive whole turn preserves exact source representation");
            Same(negative.Candidate(),source,"negative whole turn preserves exact source representation");
        }
        private static void BoundedTurn()
        {
            var source=Empty();
            Bad(()=>Draft(source,0,0,2*Math.PI+.001),"absolute positive turn beyond supported single operation refused");
            Bad(()=>Draft(source,0,0,-2*Math.PI-.001),"absolute negative turn beyond supported single operation refused");
            Bad(()=>BoardMotionDraft.Rotate(source,Main,double.MaxValue),"huge finite turn is not normalized into accidental no-op");
            SamePose(Board(source).Placement,new Placement(),"bounded-turn refusal never normalizes source in place");
        }
        private static void NearBoundaryIsNotClamped()
        {
            var source=Empty();
            double x=.5-Board(source).Definition.WidthM*.5-1e-7;
            var next=BoardMotionDraft.Prepare(source,Main,new Placement(x,0,0,0)).Candidate();
            Check(Board(next).Placement.X==x,"accepted near-boundary destination retains exact requested X, not a safety snap");
            Bad(()=>BoardMotionDraft.Prepare(source,Main,new Placement(x+1e-5,0,0,0)),"outside boundary is refused, not clamped to last valid centre");
            Near(Board(source).Placement.X,0,"near-boundary preparation remains source read-only");
        }
        private static void MutablePoseExports()
        {
            var source=Native();
            var draft=Draft(source);
            var original=draft.Original;
            original.X=.3;
            var requested=draft.Requested;
            requested.Y=.3;
            Near(draft.Original.X,0,"mutable Placement copy cannot rewrite original draft property");
            Near(draft.Requested.Y,.08,"mutable Placement copy cannot rewrite requested draft property");
            Near(Board(draft.Candidate()).Placement.Y,.08,"mutable requested copy cannot rewrite accepted candidate");
        }
        private static void RepeatedDraftsDeterministic()
        {
            var source=WithRoute(Legacy());
            var first=Draft(source,.08,-.04,.63).Publication();
            for(int n=0;n<16;n++)
            {
                var next=Draft(source,.08,-.04,.63).Publication();
                Check(next.BeforeFingerprint==first.BeforeFingerprint,"repeated board preparation freezes same canonical original");
                Check(next.AfterFingerprint==first.AfterFingerprint,"repeated board preparation is deterministic for complete assembly");
            }
            Near(Board(source).Placement.X,0,"repeated private preparation never integrates source drift");
        }
    }
}
