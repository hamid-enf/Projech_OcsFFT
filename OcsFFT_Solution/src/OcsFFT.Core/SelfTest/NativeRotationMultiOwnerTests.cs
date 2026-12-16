using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.PublicationFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.NativeReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativeRotationMultiOwnerTests
    {
        public static void Run()
        {
            UnrelatedNativePose();
            UnrelatedNativeValue();
            UnrelatedSeatedContacts();
            PreviewContainsOtherOwners();
            PreviewDetachesOnlyOwner();
            OtherOwnerEditInvalidatesSession();
            BodyConflictRefused();
            UnrelatedBoardPreserved();
            UnrelatedJumperPreserved();
            SelectionOwnerNeverChanges();
        }
        private static LabProject Pair()
        {
            return MixedBodyFixture.AddNative(Native(), Other, new Placement(.35, .2, .04, -.2),
                PartLibrary.Find(new ComponentDefinitionId("resistor.carbon-film")));
        }
        private static void UnrelatedNativePose()
        {
            var source = Pair();
            var draft = FreeTurn(source);
            source.Placements.TryGet(Other, out var before);
            draft.Candidate().Placements.TryGet(Other, out var after);
            Check(NativePoseGeometry.Same(before, after), "rotating selected native owner never moves unrelated free package");
            Check(draft.Candidate().Graph.Component(Other).Definition == source.Graph.Component(Other).Definition, "rotation does not replace unrelated part definition");
        }
        private static void UnrelatedNativeValue()
        {
            var source = Pair();
            var next = FreeTurn(source).Candidate();
            Near(Value(next, Other).Primary.Typ, Value(source, Other).Primary.Typ, "native turn retains unrelated configured primary value");
            Check(Value(next, Other).Primary.Name == Value(source, Other).Primary.Name, "native turn retains unrelated parameter identity");
            SameNets(source, next, Other);
        }
        private static LabProject WithOtherSelected()
        {
            var source = NativeReviewFixture.Seated();
            return MixedBodyFixture.AddNative(source, Other, new Placement(.35, .2, .04, -.2),
                PartLibrary.Find(new ComponentDefinitionId("resistor.carbon-film")));
        }
        private static void UnrelatedSeatedContacts()
        {
            var source = WithOtherSelected();
            var draft = NativeRotationDraft.Prepare(source, Other, .3);
            SameSeats(source, draft.Candidate(), Owner);
            SameNets(source, draft.Candidate(), Owner);
            Check(draft.Candidate().Breadboards.TryGetMount(Owner, out var board) && board == Board(source).Id, "turning free neighbor retains seated owner mount");
            Check(draft.Candidate().BreadboardSeats.ContainsOwner(Owner), "turning free neighbor cannot detach unrelated native actual contacts");
        }
        private static void PreviewContainsOtherOwners()
        {
            var source = Pair();
            var session = new NativeRotationSession(source, Owner);
            session.Propose(.7);
            var map = session.PreviewPlacements();
            source.Placements.TryGet(Other, out var original);
            Check(map.ContainsKey(Other), "preview map includes unrelated package inventory");
            Check(NativePoseGeometry.Same(map[Other], original), "preview lift applies only to selected owner");
            Check(map.Keys.Count == source.Placements.Ids.Count(), "preview preserves complete placement map including overlays");
        }
        private static void PreviewDetachesOnlyOwner()
        {
            var source = WithOtherSelected();
            var session = new NativeRotationSession(source, Other);
            var preview = session.PreviewSeats();
            Check(preview.ContainsOwner(Owner), "preview does not detach unrelated seated package");
            Check(!preview.ContainsOwner(Other), "preview selected free package remains unseated");
            foreach(var seat in source.BreadboardSeats.Seats)
                Check(preview.TryGet(seat.Pin, out var actual) && actual.Equals(seat.Location), "preview retains exact unrelated pin-to-aperture identity");
        }
        private static void OtherOwnerEditInvalidatesSession()
        {
            var source = Pair();
            var session = new NativeRotationSession(source, Owner);
            source.Placements.TryGet(Other, out var pose);
            pose.X += .01;
            source.Placements.Set(Other, pose);
            Check(!session.Matches(source), "moving obstacle owner invalidates prior rotation preview baseline");
            Reject(() => session.Prepare(source), "stale obstacle geometry cannot be overwritten by selected-owner turn");
            source.Placements.TryGet(Other, out var retained);
            Near(retained.X, pose.X, "stale refusal keeps newer other-owner pose");
        }
        private static void BodyConflictRefused()
        {
            var source = Pair();
            source.Placements.Set(Other, Pose(source));
            string saved = source.ToJson();
            Reject(() => FreeTurn(source), "known overlapping package prevents free rotation publication draft");
            Check(source.ToJson() == saved, "body conflict refusal retains complete authoritative obstacle inventory");
            Check(source.Graph.Components.Count == 2, "body conflict does not delete obstacle to obtain clearance");
        }
        private static void UnrelatedBoardPreserved()
        {
            var source = Pair();
            var extra = new BreadboardInstance(new BoardId("far.rotation.board"), "Far board", Board(source).Definition,
                new Placement(-.3, -.2, .02, .4), BreadboardElectricalProfile.CreateGenericEstimate());
            source.Breadboards.Add(extra);
            var next = FreeTurn(source).Candidate();
            Check(next.Breadboards.TryGet(extra.Id, out var retained), "native turn retains unrelated board inventory");
            Check(NativePoseGeometry.Same(retained.Placement, extra.Placement), "native turn cannot rotate or fit unrelated board");
            Check(retained.DefinitionId == extra.DefinitionId, "native turn retains unrelated board definition");
        }
        private static void UnrelatedJumperPreserved()
        {
            var source = Pair();
            source.Breadboards.AddJumper(BreadboardJumper.Estimated("unrelated.rotation.wire", Hole(source, 40), Hole(source, 41), JumperRole.Signal, "#4466AA"));
            var next = FreeTurn(source).Candidate();
            Check(next.Breadboards.Jumpers.Count == 1, "native turn preserves unrelated jumper inventory");
            var wire = next.Breadboards.Jumpers.Single();
            Check(wire.Id == "unrelated.rotation.wire", "native turn retains stable jumper identity");
            Check(wire.Start.Equals(Hole(source, 40)) && wire.End.Equals(Hole(source, 41)), "native turn retains unrelated physical jumper endpoints");
        }
        private static void SelectionOwnerNeverChanges()
        {
            var source = Pair();
            var session = new NativeRotationSession(source, Other);
            session.Propose(.3);
            var draft = session.Prepare(source);
            Check(draft.Owner == Other && session.Owner == Other, "session cannot silently fall back to first component in graph");
            Check(NativePoseGeometry.Same(Pose(draft.Candidate()), Pose(source)), "nonfirst selected-owner turn leaves first native owner untouched");
            Check(draft.Candidate().Placements.TryGet(Other, out var moved) && !NativePoseGeometry.Same(moved, session.Original), "explicit nonfirst owner receives requested heading");
        }
    }
}
