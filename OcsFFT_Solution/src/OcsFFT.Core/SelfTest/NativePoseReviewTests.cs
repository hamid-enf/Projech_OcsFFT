using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.NativeReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativePoseReviewTests
    {
        public static void Run()
        {
            FixtureKindsRemainDistinct();
            CurrentPose();
            NextPose();
            WrongHeight();
            OffHole();
            HalfPitch();
            WrongHeading();
            MissingSelection();
            MissingBoard();
            RetainedSelection();
            MarkerSelection();
            SourceIsolation();
            FrozenEvidence();
            NullSource();
            NonfinitePose();
        }
        private static void FixtureKindsRemainDistinct()
        {
            var native=NativeReviewFixture.Seated();
            Check(!native.PhysicalParts.TryGet(Owner,out _),"native default fixture must not resolve the parameterless retained fixture overload");
            Check(PartLibrary.Resolve(native.Graph.Component(Owner),native.Values)?.Footprint!=null,"native default fixture owns a library footprint");
            Check(native.BreadboardSeats.Count==2,"native default resistor fixture has exactly two actual leads");
            var retained=CarrierBoundaryFixture.Seated();
            Check(retained.PhysicalParts.TryGet(Owner,out _),"explicit retained fixture remains available and is not converted to native");
        }
        private static void CurrentPose()
        {
            var source = NativeReviewFixture.Seated();
            var review = Review(source);
            Check(review.Owner == Owner && review.Board == Board(source).Id, "review identifies exact owner and board");
            Check(review.PlannerReviewed && review.PlannerReady, "existing pose is reviewed by original insertion preparation");
            Check(review.ExactPose && review.ReadyForPreparation, "existing compatible pose remains exact");
            Check(!review.HasBlockingFindings, "own actual seats do not obstruct a no-motion review");
            Check(review.Terminals.Count == 2, "two-terminal review contains both names");
            Check(review.Terminals.All(t => t.Hole.HasValue && !t.Occupied), "own actual holes are valid and available to same owner");
        }
        private static void NextPose()
        {
            var source = NativeReviewFixture.Seated();
            var pose = Next(source);
            var review = Review(source, pose);
            Check(review.ReadyForPreparation, "known one-column compatible destination passes explanatory review");
            Check(review.PlannerPose.HasValue && NativePoseGeometry.Same(pose, review.PlannerPose.Value), "review retains planner exact destination for comparison");
            Check(review.PackageId == Footprint(source).PackageId, "review uses resolved native package not a generic visual cube");
            Near(review.PinSpan, Footprint(source).PinPitchM, "review reports physical terminal span");
            Near(review.BoardPitch, Board(source).Definition.PitchM, "review reports selected board pitch");
        }
        private static void WrongHeight()
        {
            var source = NativeReviewFixture.Seated();
            var pose = Pose(source);
            pose.Z += .003;
            var review = Review(source, pose);
            Has(review, NativePoseProblem.WrongHeight, "visual lift is not accepted insertion height");
            Has(review, NativePoseProblem.DifferentPose, "planner replacement height is diagnosed explicitly");
            Check(!review.ReadyForPreparation, "wrong height cannot become exact pose acceptance");
            Near(review.ExpectedHeight, Pose(source).Z, "height remedy retains exact supported board-relative value");
        }
        private static void OffHole()
        {
            var source = NativeReviewFixture.Seated();
            var pose = Pose(source);
            pose.X += .0002;
            var review = Review(source, pose);
            Has(review, NativePoseProblem.OffAperture, "sub-pitch movement cannot claim nearest hole as exact");
            Check(review.Terminals.All(t => !t.Hole.HasValue), "off-hole terminal evidence contains no substituted aperture");
            Check(!review.ReadyForPreparation, "nearby snapped planner success cannot override exact terminal diagnostic");
        }
        private static void HalfPitch()
        {
            var source = NativeReviewFixture.Seated();
            var pose = Pose(source);
            pose.X += Board(source).Definition.PitchM / 2;
            var review = Review(source, pose);
            Has(review, NativePoseProblem.OffAperture, "half-pitch midpoint mismatch is not ignored");
            Check(review.Findings.Any(f => f.Problem == NativePoseProblem.OffAperture && f.Detail.Contains("pivot")), "half-pitch explanation suggests explicit pivot rather than silent body shift");
        }
        private static void WrongHeading()
        {
            var source = NativeReviewFixture.Seated();
            var pose = Pose(source);
            pose.RotationRadians += .03;
            var review = Review(source, pose);
            Check(!review.ReadyForPreparation, "nonlattice heading cannot silently become nearest cardinal orientation");
            Check(review.Has(NativePoseProblem.OffAperture) || review.Has(NativePoseProblem.DifferentPose), "heading refusal names terminal or pose mismatch");
        }
        private static void MissingSelection()
        {
            var source = NativeReviewFixture.Seated();
            var review = NativePoseReview.Inspect(source, Other, Board(source).Id, Pose(source));
            Has(review, NativePoseProblem.MissingOwner, "review refuses missing selected owner");
            Check(!review.PlannerReviewed && review.Terminals.Count == 0, "missing owner does not fall through to another native body");
            Check(!review.ReadyForPreparation, "missing owner cannot report mechanical readiness");
        }
        private static void MissingBoard()
        {
            var source = NativeReviewFixture.Seated();
            var review = NativePoseReview.Inspect(source, Owner, new BoardId("absent.board"), Pose(source));
            Has(review, NativePoseProblem.MissingBoard, "review keeps explicit missing board identity");
            Check(!review.PlannerReviewed, "missing board never substitutes overlapping main board");
        }
        private static void RetainedSelection()
        {
            var source = Project();
            var review = Review(source);
            Has(review, NativePoseProblem.RetainedOwner, "retained package cannot be diagnosed using substituted native terminal inventory");
            Check(review.Terminals.Count == 0 && !review.PlannerReviewed, "retained diagnostic stops before native seat planning");
        }
        private static void MarkerSelection()
        {
            var source = Reference(Native()).After();
            var owner = new ComponentInstanceId("reference.one");
            source.Placements.TryGet(owner, out var pose);
            var review = NativePoseReview.Inspect(source, owner, Board(source).Id, pose);
            Has(review, NativePoseProblem.UnsupportedPackage, "datum screen glyph is not an inline native package");
            Check(!review.ReadyForPreparation, "datum marker uses its own one-contact motion path");
        }
        private static void SourceIsolation()
        {
            var source = NativeReviewFixture.Seated();
            Stable(source, () => Review(source, Next(source)), "inspection cannot edit document contacts or configured values");
            Stable(source, () => Review(source, new Placement(.4, .4, .03, 0)), "failed distant review cannot edit source");
        }
        private static void FrozenEvidence()
        {
            var source = NativeReviewFixture.Seated();
            var review = Review(source);
            string text = review.Describe();
            source.BreadboardSeats.RemoveComponent(Owner);
            source.Placements.Set(Owner, new Placement(.3, .2, .05, .4));
            Check(review.Describe() == text, "review text is detached from later authoritative document edits");
            Check(review.Terminals.All(t => t.Hole.HasValue), "review terminal inventory remains frozen after source unseating");
            Check(!(review.Terminals is NativeTerminalReview[]), "review terminal collection does not expose mutable array");
            Check(!(review.Findings is NativePoseFinding[]), "review findings collection does not expose mutable array");
        }
        private static void NullSource()
        {
            Reject(() => NativePoseReview.Inspect(null, Owner, default(BoardId), default(Placement)), "null pose review source");
        }
        private static void NonfinitePose()
        {
            var source = NativeReviewFixture.Seated();
            var pose = Pose(source);
            pose.X = double.PositiveInfinity;
            Reject(() => Review(source, pose), "nonfinite review x");
            pose = Pose(source);
            pose.RotationRadians = double.NaN;
            Reject(() => Review(source, pose), "nonfinite review heading");
        }
    }
}
