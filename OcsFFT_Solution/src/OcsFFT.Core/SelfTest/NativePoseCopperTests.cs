using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.NativeReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativePoseCopperTests
    {
        public static void Run()
        {
            ShuntIsExplicit();
            ApprovedStillReported();
            ApprovalDoesNotBypassOccupancy();
            ApprovalDoesNotBypassHeight();
            IndependentCopper();
            TerminalPivotNotRewired();
            InvalidPinInventory();
            MissingFootprint();
        }
        private static Placement ShuntPose(LabProject source)
        {
            var board = Board(source);
            var hole = Hole(source, 20, 0);
            var strip = board.Definition.FindStrip(hole.StripId.Value);
            double heading = Math.Atan2(strip.StepY, strip.StepX) + board.Placement.RotationRadians;
            var pose = NativeSeatGeometry.AtTerminal(board, Footprint(source), 2, 0, hole, heading);
            var preparation = NativeProjectInsertion.Prepare(source, Owner, pose, true);
            Check(preparation.Ready && preparation.Plan.ShuntsComponent, "authored shunt fixture fits two distinct holes on same continuous strip");
            Check(NativePoseGeometry.Same(preparation.Plan.Placement, pose), "authored shunt fixture has exact requested centre");
            return pose;
        }
        private static void ShuntIsExplicit()
        {
            var source = Native("capacitor.ceramic.x7r");
            var pose = ShuntPose(source);
            var review = Review(source, pose);
            Has(review, NativePoseProblem.SharedCopper, "unconfirmed same-strip lead pair has explicit copper diagnostic");
            Check(!review.ShuntApproved && !review.ReadyForPreparation, "unconfirmed short cannot become ready native destination");
            Check(review.Findings.Any(f => f.Problem == NativePoseProblem.SharedCopper && f.Blocks), "same-strip diagnostic is blocking until explicit confirmation");
            Check(review.Terminals[0].Hole.HasValue && review.Terminals[1].Hole.HasValue, "shunt is electrical strip sharing, not missing mechanical apertures");
            Check(!review.Terminals[0].Hole.Value.Equals(review.Terminals[1].Hole.Value), "same copper does not mean same physical hole");
        }
        private static void ApprovedStillReported()
        {
            var source = Native("capacitor.ceramic.x7r");
            var review = Review(source, ShuntPose(source), true);
            Check(review.ShuntApproved, "diagnostic retains explicit approval policy");
            Has(review, NativePoseProblem.SharedCopper, "approved short remains visible as copper-sharing finding");
            Check(review.Findings.Where(f => f.Problem == NativePoseProblem.SharedCopper).All(f => !f.Blocks), "approval changes only shared-copper severity");
            Check(review.ReadyForPreparation, "explicitly approved compatible short remains supported deliberate experiment");
            Check(!source.BreadboardSeats.ContainsOwner(Owner), "short diagnostic never applies physical seats itself");
        }
        private static void ApprovalDoesNotBypassOccupancy()
        {
            var source = Native("capacitor.ceramic.x7r");
            var pose = ShuntPose(source);
            source.Scope.Channel(1).Attach(true, Target(source, pose));
            var review = Review(source, pose, true);
            Has(review, NativePoseProblem.OccupiedByScope, "short approval never bypasses actual probe occupancy");
            Check(!review.ReadyForPreparation, "approved copper sharing cannot overwrite occupied aperture");
            Check(review.Findings.Any(f => f.Problem == NativePoseProblem.OccupiedByScope && f.Blocks), "occupancy remains blocking under shunt approval");
        }
        private static void ApprovalDoesNotBypassHeight()
        {
            var source = Native("capacitor.ceramic.x7r");
            var pose = ShuntPose(source);
            pose.Z += .003;
            var review = Review(source, pose, true);
            Has(review, NativePoseProblem.WrongHeight, "short approval never bypasses insertion height");
            Check(!review.ReadyForPreparation, "approved copper sharing cannot certify lifted body as inserted");
            Check(review.Has(NativePoseProblem.DifferentPose), "height substitution remains visible under approval");
        }
        private static void IndependentCopper()
        {
            var source = Seated("capacitor.ceramic.x7r");
            var review = Review(source);
            Check(review.Terminals.Select(t => t.EffectiveCopper).Distinct().Count() == 2, "ordinary compatible capacitor seat has independent copper terminals");
            Check(!review.Has(NativePoseProblem.SharedCopper), "ordinary capacitor native seating is not mislabeled shunt");
            Check(review.ReadyForPreparation, "independent copper native variant remains available without adapter");
        }
        private static void TerminalPivotNotRewired()
        {
            var source = TerminalFixture("led.red.generic", Math.PI);
            var draft = NativeRotationDraft.Prepare(source, Owner, Math.PI, NativeRotationPivot.SelectedTerminal, Pin(source));
            var next = draft.Candidate();
            SameNets(source, next, Owner);
            Check(next.BreadboardSeats.TryGet(Pin(source), out var pivot) && pivot.Equals(Contact(source)), "pivot turn preserves exact original selected copper interface");
            Check(next.Graph.Component(Owner).Pins.Select(p => p.Name).SequenceEqual(source.Graph.Component(Owner).Pins.Select(p => p.Name)), "pivot turn cannot rename anode and cathode to force a fit");
        }
        private static void InvalidPinInventory()
        {
            var source = Native();
            source.Graph.SetPins(Owner, Enumerable.Range(0, 65).Select(i => new PinDefinition("p" + i, PinElectricalType.Passive, i + 1)));
            var review = Review(source);
            Has(review, NativePoseProblem.UnsupportedTerminalInventory, "oversized terminal inventory is refused before per-pin review");
            Check(review.Terminals.Count == 0, "oversized inventory cannot expand bounded diagnostic geometry");
            Check(!review.ReadyForPreparation, "oversized terminal inventory cannot produce readiness");
        }
        private static void MissingFootprint()
        {
            var source = new LabProject();
            source.Graph.AddComponent(Owner, new ComponentDefinitionId("unknown.package"), "X1");
            source.Graph.SetPins(Owner, new[] {new PinDefinition("1", PinElectricalType.Passive, 1)});
            source.Placements.Set(Owner, new Placement(.2, .1, .03, 0));
            var review = Review(source);
            Has(review, NativePoseProblem.UnsupportedPackage, "unknown package receives explicit unsupported diagnostic");
            Check(review.PackageId == null, "unknown package cannot be replaced by generic native footprint");
            Check(!review.PlannerReviewed, "unknown package never enters native insertion path");
        }
    }
}
