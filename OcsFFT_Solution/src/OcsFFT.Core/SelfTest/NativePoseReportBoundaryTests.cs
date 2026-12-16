using System;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.NativeReviewFixture;

namespace Enf.OcsFFT.Core
{
    internal static class NativePoseReportBoundaryTests
    {
        public static void Run()
        {
            TypedTerminalOrder();
            LegacyWiring();
            UnsupportedInventory();
            FiniteReportBudget();
            OmittedFindingNotice();
            DeterministicText();
            CultureIndependentNumbers();
            ReportLimitArguments();
            UnknownProblem();
            NoAcceptanceClaim();
            InvalidSourceEvidence();
            CopperIdentity();
        }
        private static void TypedTerminalOrder()
        {
            var source = Seated("potentiometer.rotary.educational");
            var review = Review(source);
            var component = source.Graph.Component(Owner);
            for(int index = 0; index < component.Pins.Count; index++)
            {
                var terminal = review.Terminals[index];
                Check(terminal.Index == index, "diagnostic order uses explicit original terminal index");
                Check(terminal.Pin == PinId.Of(Owner, component.Pins[index].Name), "diagnostic order retains wiper and end-terminal names");
                Check(terminal.Hole.HasValue, "every compatible pot terminal has actual hole evidence");
                Check(terminal.Hole.Value.Equals(Contact(source, index)), "pot diagnostic never reverses terminal identities to obtain fit");
            }
        }
        private static void LegacyWiring()
        {
            var source = NativeReviewFixture.Seated();
            var net = new NetId("bb.review.legacy");
            source.Graph.AddNet(net, false);
            source.Graph.Disconnect(Pin(source));
            source.Graph.Connect(Pin(source), net);
            var review = Review(source);
            Has(review, NativePoseProblem.LegacyIdealNet, "legacy logical topology receives explicit migration diagnostic");
            Check(!review.ReadyForPreparation, "legacy ideal topology cannot silently gain physical contacts");
            Check(source.Graph.NetOf(Pin(source)) == net, "diagnosis does not disconnect legacy wiring without user action");
            Check(review.Findings.Any(f => f.Problem == NativePoseProblem.LegacyIdealNet && f.Pin == Pin(source)), "legacy finding identifies exact affected terminal");
        }
        private static void UnsupportedInventory()
        {
            var source = Native();
            source.Graph.SetPins(Owner, new[] {new PinDefinition("only", PinElectricalType.Passive, 1)});
            var review = Review(source);
            Has(review, NativePoseProblem.UnsupportedTerminalInventory, "single terminal native substitution is refused");
            Check(review.Terminals.Count == 0, "unsupported inventory is not rendered as an invented pair");
            Check(!review.PlannerReviewed, "unsupported inline topology is stopped before insertion planning");
        }
        private static LabProject Crowded()
        {
            var source = NativeReviewFixture.Seated();
            var hole = Contact(source);
            for(int index = 0; index < NativePoseReview.MaximumFindings + 10; index++)
                source.BreadboardSeats.Seat(PinId.Of(new ComponentInstanceId("diagnostic.obstacle." + index), "1"), hole);
            return source;
        }
        private static void FiniteReportBudget()
        {
            var source = Crowded();
            var review = Review(source);
            Check(review.Findings.Count == NativePoseReview.MaximumFindings, "malformed crowded contact map cannot create unbounded findings");
            Check(review.FindingsTruncated, "bounded finding inventory explicitly reports truncation");
            Check(review.HasBlockingFindings && !review.ReadyForPreparation, "truncation cannot hide all blocking status");
            Check(review.Terminals.Count == 2, "bounded diagnostic still records complete selected terminal inventory");
            Check(review.Findings.All(f => f.Detail.Length <= 512), "each retained finding is length-bounded");
            Check(review.Describe(64).Length < 40000, "maximum textual diagnostic has bounded size");
        }
        private static void OmittedFindingNotice()
        {
            var source = NativeReviewFixture.Seated();
            var pose = Pose(source);
            pose.X += .0002;
            pose.Z += .003;
            var review = Review(source, pose);
            Check(review.Findings.Count > 1, "authored invalid pose has multiple distinct findings");
            string text = review.Describe(1);
            Check(text.Contains("Additional findings omitted"), "short UI report never implies exhaustive diagnosis");
            Check(text.Contains("no partial contact map"), "truncated report states that no partial insertion occurred");
            Check(review.Findings.Count > 1, "formatting limit does not truncate retained evidence");
        }
        private static void DeterministicText()
        {
            var source = NativeReviewFixture.Seated();
            var pose = Pose(source);
            pose.X += .0002;
            var first = Review(source, pose);
            var second = Review(source, pose);
            Check(first.Describe() == second.Describe(), "unchanged review is deterministic without rendering state");
            Check(first.Findings.Select(f => f.Problem).SequenceEqual(second.Findings.Select(f => f.Problem)), "typed finding ordering is stable");
            Check(first.Terminals.Select(t => t.Pin).SequenceEqual(second.Terminals.Select(t => t.Pin)), "terminal identity ordering is stable");
        }
        private static void CultureIndependentNumbers()
        {
            var source = NativeReviewFixture.Seated();
            var review = Review(source);
            var original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                string invariant = review.Describe();
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("sv-SE");
                Check(review.Describe() == invariant, "metric span and pitch diagnostics do not depend on locale decimal separators");
                Check(invariant.Contains(" mm"), "dimensional diagnostics state millimetre units");
            }
            finally { CultureInfo.CurrentCulture = original; }
        }
        private static void ReportLimitArguments()
        {
            var review = Review(NativeReviewFixture.Seated());
            Reject(() => review.Describe(0), "empty textual finding budget");
            Reject(() => review.Describe(-1), "negative textual finding budget");
            Reject(() => review.Describe(NativePoseReview.MaximumFindings + 1), "unbounded textual finding budget");
            Check(review.Describe(1).Length > 0, "minimum positive report budget remains supported");
        }
        private static void UnknownProblem()
        {
            var review = Review(NativeReviewFixture.Seated());
            Check(!review.Has((NativePoseProblem)999), "unknown query kind does not fabricate a finding");
            Check(review.ReadyForPreparation, "read-only finding query cannot alter review readiness");
        }
        private static void NoAcceptanceClaim()
        {
            var review = Review(NativeReviewFixture.Seated());
            string text = review.Describe();
            Check(text.Contains("Explanation only"), "report explicitly separates diagnostics from publication acceptance");
            Check(text.Contains("verified publication"), "report does not imply that preparation publishes the document");
            Check(review.PlannerReviewed, "report's readiness is backed by existing native planner");
        }
        private static void InvalidSourceEvidence()
        {
            var source = NativeReviewFixture.Seated();
            source.Placements.Remove(Owner);
            var review = Review(source, new Placement(0, 0, .003, 0));
            Has(review, NativePoseProblem.PlannerRefusal, "strict source copy refusal is represented as diagnostic rather than discarded");
            Check(!review.ReadyForPreparation, "malformed source cannot produce ready result");
            Check(!source.Placements.TryGet(Owner, out _), "diagnosis never repairs source by guessing missing pose");
        }
        private static void CopperIdentity()
        {
            var source = NativeReviewFixture.Seated();
            var review = Review(source);
            foreach(var terminal in review.Terminals)
            {
                var expected = Board(source).ElectricalProfile.EffectiveStripId(terminal.Hole.Value);
                Check(terminal.EffectiveCopper == expected, "diagnostic uses effective physical copper profile not display pin colour");
                Check(!terminal.EffectiveCopper.IsEmpty, "actual hole has explicit effective copper identity");
            }
        }
    }
}
