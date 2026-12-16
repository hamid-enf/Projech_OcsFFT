using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.BoardMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class BoardTranslationTests
    {
        public static void Run()
        {
            EmptyBoard();
            NativeAssembly();
            RetainedAssembly();
            LegacyAssembly();
            NegativeDirections();
            AbsolutePreparation();
            ZeroMovement();
            NudgeSemantics();
            SupportElevation();
            CanonicalCandidate();
        }
        private static void EmptyBoard()
        {
            var source=Empty();
            var saved=ProjectPhysicalEdits.Copy(source);
            var draft=Draft(source);
            Check(draft.Board==Main,"empty board draft binds explicit identity");
            Check(draft.ChangesDocument,"empty board translation is a document change");
            Check(draft.MovingOwners.Count==0,"empty board creates no invented component owners");
            Check(draft.BodyCoverageComplete,"empty moving assembly has no unresolved moving bodies");
            SamePose(Board(draft.Candidate()).Placement,Target(source),"empty board exact requested destination");
            Same(source,saved,"empty board preparation never mutates source");
            Check(draft.Matches(source),"empty board draft preserves exact publication precondition");
            draft.Changes.RequireOnlySections(new[] {"breadboards"});
        }
        private static void NativeAssembly()
        {
            var source=Native();
            var original=Pose(source);
            var draft=Draft(source);
            var next=draft.Candidate();
            Check(draft.MovingOwners.Contains(Owner),"native actual seats include owner in moving assembly");
            Near(Pose(next).X,original.X+.10,"native body follows exact board X displacement");
            Near(Pose(next).Y,original.Y+.08,"native body follows exact board Y displacement");
            Near(Pose(next).Z,original.Z,"native body support Z retained");
            Near(Pose(next).RotationRadians,original.RotationRadians,"translation preserves native heading representation");
            Contacts(source,next);
            SamePose(Pose(source),original,"native source pose remains authoritative during preparation");
        }
        private static void RetainedAssembly()
        {
            var source=Retained();
            var partBytes=CarrierBoundaryFixture.Bytes(source.PhysicalParts.Require(Owner));
            var original=Pose(source);
            var draft=Draft(source);
            var next=draft.Candidate();
            Check(draft.MovingOwners.Count==1,"retained carrier assembly moves one original owner, not separate fake adapter owners");
            Near(Pose(next).X,original.X+.10,"retained body and carrier follow board X");
            Near(Pose(next).Y,original.Y+.08,"retained body and carrier follow board Y");
            Near(Pose(next).Z,original.Z,"retained header insertion depth does not change");
            Check(CarrierBoundaryFixture.Bytes(next.PhysicalParts.Require(Owner))==partBytes,"board translation does not reconstruct retained construction");
            Contacts(source,next);
            SameSection(source,next,"physicalNetwork");
        }
        private static void LegacyAssembly()
        {
            var source=Legacy();
            Check(source.BreadboardSeats.Count==0,"legacy fixture has mechanical parents but no actual seats");
            var draft=Draft(source);
            var next=draft.Candidate();
            Check(draft.MovingOwners.Count==2,"legacy board includes both explicitly mounted owners");
            Check(next.BreadboardSeats.Count==0,"legacy board movement does not invent electrical contacts");
            foreach(var id in new[] {Owner,Other})
            {
                Near(Pose(next,id).X,Pose(source,id).X+.10,"legacy mounted owner X follows board");
                Near(Pose(next,id).Y,Pose(source,id).Y+.08,"legacy mounted owner Y follows board");
                Near(Pose(next,id).Z,Pose(source,id).Z,"legacy mounted owner height retained");
            }
            Contacts(source,next);
        }
        private static void NegativeDirections()
        {
            foreach(var offset in new[] {(-.1,0d),(0d,-.1),(-.1,-.08),(.1,-.08),(-.1,.08)})
            {
                var source=Native();
                var next=Draft(source,offset.Item1,offset.Item2).Candidate();
                Near(Board(next).Placement.X,Board(source).Placement.X+offset.Item1,"board displacement keeps signed X");
                Near(Board(next).Placement.Y,Board(source).Placement.Y+offset.Item2,"board displacement keeps signed Y");
                Near(Pose(next).X,Pose(source).X+offset.Item1,"mounted body signed X agrees with board");
                Near(Pose(next).Y,Pose(source).Y+offset.Item2,"mounted body signed Y agrees with board");
                Contacts(source,next);
            }
        }
        private static void AbsolutePreparation()
        {
            var source=Native();
            var first=Draft(source,.1,.08);
            var second=Draft(source,.12,.09);
            Near(Board(first.Candidate()).Placement.X,.1,"first private draft remains at first absolute destination");
            Near(Board(second.Candidate()).Placement.X,.12,"second draft is relative to original, not first preview");
            Near(Board(source).Placement.X,0,"independent drafts never integrate into original board");
            Near(Pose(second.Candidate()).X-Pose(source).X,.12,"second owner movement is absolute original displacement");
        }
        private static void ZeroMovement()
        {
            foreach(var source in new[] {Empty(),Native(),Retained(),Legacy()})
            {
                var draft=Draft(source,0,0);
                Check(!draft.ChangesDocument,"zero assembly translation is canonical no-op");
                Same(draft.Candidate(),source,"zero translation leaves whole document bitwise canonical");
                Check(draft.Changes.Sections.Count==0,"zero translation creates no unrelated document inventory");
                Check(draft.Publication().BeforeFingerprint==draft.Publication().AfterFingerprint,"zero translation preserves exact fingerprint");
            }
        }
        private static void NudgeSemantics()
        {
            var source=Native();
            var first=BoardMotionDraft.Nudge(source,Main,.01,.02).Candidate();
            var second=BoardMotionDraft.Nudge(first,Main,.03,-.01).Candidate();
            Near(Board(second).Placement.X,.04,"successive document nudges compose X");
            Near(Board(second).Placement.Y,.01,"successive document nudges compose Y");
            Near(Board(first).Placement.X,.01,"later nudge does not mutate earlier candidate");
            Near(Board(source).Placement.X,0,"later nudge does not mutate initial source");
            Contacts(source,second);
        }
        private static void SupportElevation()
        {
            var source=Empty();
            Board(source).SetPlacement(new Placement(.02,-.03,.012,.4));
            var next=Draft(source,.1,.05).Candidate();
            Near(Board(next).Placement.Z,.012,"translation preserves authored raised support plane");
            Near(Board(next).Placement.RotationRadians,.4,"translation preserves authored noncardinal board heading");
            SamePose(Board(source).Placement,new Placement(.02,-.03,.012,.4),"raised source frame unchanged");
        }
        private static void CanonicalCandidate()
        {
            var source=Native();
            var next=Draft(source).Candidate();
            var read=LabProject.FromJson(next.ToJson());
            Check(read.Ok,"translated assembly candidate strictly reopens");
            Same(read.Project,next,"translated assembly survives strict canonical round trip");
            Contacts(source,read.Project);
            Check(read.Project.Breadboards.TryGetMount(Owner,out var mounted)&&mounted==Main,"saved board parent preserved");
        }
    }
}
