using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.WorkbenchCommandFixture;
using static Enf.OcsFFT.Core.PlacementSearchFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PlacementSearchBoundaryTests
    {
        public static void Run()
        {
            ExhaustiveRejectedBodies();
            BoundaryBudget();
            ExactReviewBudget();
            EmptyReasonIsRefusal();
            AcceptedCallbackCount();
            FailureTraceDoesNotLeakPlan();
            CancellationBeforeCallback();
            LegacyPredicateContinuation();
            LegacyPredicateRefusal();
            SelectedMissingBoardDoesNotReview();
            UnsupportedOwnerDoesNotReview();
            ImmutablePlanAfterLaterSearch();
            TraceEntryLength();
            OptionsDoNotChangeFirstAnswer();
            FarBenchPoseDoesNotBiasDiscovery();
        }

        private static void ExhaustiveRejectedBodies()
        {
            var source = Native();
            var report = Search(source, p => "all reviewed bodies deliberately refused", new PlacementSearchOptions(100000, 100000, 4));
            Check(report.Outcome == PlacementSearchOutcome.NoCompatiblePlacement, "finite complete enumeration has explicit exhaustive refusal outcome");
            Check(report.Exhaustive && !report.Found, "exhaustive no-candidate distinction is independent of cancelled/budget-limited search");
            int holes = Board(source).Definition.EnumerateHolePoints(0).Count();
            Check(report.Attempts == holes * 4, "exhaustive search enumerates all four actual aperture orientations");
            Check(report.BodyReviews > 1 && report.BodyRefusals == report.BodyReviews, "exhaustive body-refused board records every distinct reviewed pose");
            Check(report.Refusals.Count <= 4, "exhaustive enumeration does not retain unbounded rejection strings");
            Check(report.Describe().Contains("All enumerated"), "only exhaustive result claims full enumeration");
        }

        private static void BoundaryBudget()
        {
            var source = Native();
            int attempts = Board(source).Definition.EnumerateHolePoints(0).Count() * 4;
            var exact = Search(source, p => "all rejected", new PlacementSearchOptions(attempts, attempts, 0));
            Check(exact.Exhaustive, "budget exactly equal to enumeration length is not prematurely labeled exhausted");
            var shortByOne = Search(source, p => "all rejected", new PlacementSearchOptions(attempts - 1, attempts - 1, 0));
            Check(shortByOne.Outcome == PlacementSearchOutcome.AttemptBudgetExhausted, "budget one shorter than enumeration reports incomplete search");
            Check(shortByOne.Attempts == attempts - 1, "exact attempt boundary is enforced without overshoot");
        }

        private static void ExactReviewBudget()
        {
            int reviews = 0;
            var accepted = Search(review: p => ++reviews == 3 ? null : "refuse earlier pose", options: new PlacementSearchOptions(8192, 3));
            Check(accepted.Found && accepted.BodyReviews == 3, "last permitted body review may accept candidate");
            reviews = 0;
            var refused = Search(review: p => { reviews++; return "still blocked"; }, options: new PlacementSearchOptions(8192, 3));
            Check(refused.Outcome == PlacementSearchOutcome.ReviewBudgetExhausted, "another required review after exact limit reports budget exhaustion");
            Check(reviews == 3, "over-budget callback is never invoked");
        }

        private static void EmptyReasonIsRefusal()
        {
            int reviews = 0;
            var report = Search(review: p => ++reviews == 1 ? "" : null);
            Check(report.Found && report.BodyRefusals == 1, "empty explicit refusal is not mistaken for acceptance; only null accepts");
            Check(report.LastBodyRefusal == "", "empty refusal remains faithfully represented");
        }

        private static void AcceptedCallbackCount()
        {
            int reviews = 0;
            var report = Search(review: p => { reviews++; return null; });
            Check(report.Found, "ordinary reviewing search accepts compatible candidate");
            Check(reviews == 1 && report.BodyReviews == 1, "search stops immediately after callback acceptance");
            Check(report.BodyRefusals == 0 && report.LastBodyRefusal == null, "accepted first review does not invent body collision diagnostics");
        }

        private static void FailureTraceDoesNotLeakPlan()
        {
            var report = Search(review: p => "blocked", options: new PlacementSearchOptions(8192, 1));
            SelfTestHost.CheckThrows<InvalidOperationException>(() => report.Plan(), "refused search cannot leak last reviewed unaccepted plan");
            Check(report.Refusals.Count > 0, "refused search still carries bounded actionable diagnostics");
            Check(report.LastBodyRefusal == "blocked", "refused search retains exact final physical refusal text");
        }

        private static void CancellationBeforeCallback()
        {
            int checks = 0;
            int reviews = 0;
            var report = Search(review: p => { reviews++; return null; }, cancelled: () => ++checks > 1);
            Check(report.Outcome == PlacementSearchOutcome.Cancelled, "cancellation can interrupt candidate enumeration before any body callback");
            Check(reviews == 0, "cancelled discovery never invokes later body review");
        }

        private static void LegacyPredicateContinuation()
        {
            var source = Native();
            int reviewed = 0;
            bool ok = BreadboardInsertion.FindFreePlacement(source.Graph, Poses(source), source.Breadboards,
                source.BreadboardSeats, Owner, BreadboardWorkspace.MainBoardId, out var plan,
                source.DcSupply, source.Generator, source.Scope, source.Values, p => ++reviewed >= 3);
            Check(ok && plan != null, "legacy Boolean acceptance callback still supports continuation");
            Check(reviewed == 3, "legacy callback rejects two candidates before accepting third distinct pose");
            Check(!plan.ShuntsComponent, "legacy predicate cannot bypass actual copper shunt refusal");
        }

        private static void LegacyPredicateRefusal()
        {
            var source = Native();
            string saved = source.ToJson();
            bool ok = BreadboardInsertion.FindFreePlacement(source.Graph, Poses(source), source.Breadboards,
                source.BreadboardSeats, Owner, BreadboardWorkspace.MainBoardId, out var plan,
                source.DcSupply, source.Generator, source.Scope, source.Values, p => false);
            Check(!ok && plan == null, "legacy always-refused callback never exposes last unaccepted pose");
            Check(source.ToJson() == saved, "legacy all-refused discovery never changes document");
        }

        private static void SelectedMissingBoardDoesNotReview()
        {
            int calls = 0;
            var report = Search(review: p => { calls++; return null; }, board: new BoardId("missing.board"));
            Check(report.Outcome == PlacementSearchOutcome.MissingBoard, "missing explicit board is diagnosed before discovery");
            Check(calls == 0 && report.Attempts == 0, "missing explicit board never triggers fallback body review");
        }

        private static void UnsupportedOwnerDoesNotReview()
        {
            int calls = 0;
            var report = Search(new LabProject(), p => { calls++; return null; });
            Check(report.Outcome == PlacementSearchOutcome.UnsupportedPackage, "missing native owner gets unsupported-package outcome");
            Check(calls == 0 && report.Attempts == 0, "unsupported package does not acquire invented review candidates");
        }

        private static void ImmutablePlanAfterLaterSearch()
        {
            var source = Native();
            var first = Search(source);
            var expected = first.Plan();
            int calls = 0;
            var later = Search(source, p => ++calls < 5 ? "blocked" : null);
            Check(later.Found, "independent later search obtains its own candidate");
            SamePlan(first.Plan(), expected, "later discovery cannot mutate earlier immutable plan");
            Check(!later.Plan().Placement.Equals(first.Plan().Placement), "independent searches keep distinct reviewed poses");
        }

        private static void TraceEntryLength()
        {
            var report = Search(review: p => new string('r', 513), options: new PlacementSearchOptions(8192, 2, 64));
            Check(report.LastBodyRefusal.Length == 512, "body diagnostic respects exact maximum retained length");
            Check(report.Refusals.All(s => s.Length <= 512), "trace prefix cannot exceed maximum diagnostic length");
            Check(report.BodyRefusals == 2, "truncated trace does not lose authoritative body refusal accounting");
        }

        private static void OptionsDoNotChangeFirstAnswer()
        {
            var source = Native();
            var defaultReport = Search(source);
            var explicitReport = Search(source, options: new PlacementSearchOptions(100000, 100000, 0));
            SamePlan(defaultReport.Plan(), explicitReport.Plan(), "larger budgets do not perturb deterministic first accepted native pose");
            Check(defaultReport.Attempts == explicitReport.Attempts, "trace storage option cannot change placement enumeration order");
        }

        private static void FarBenchPoseDoesNotBiasDiscovery()
        {
            var source = Native();
            var first = Search(source);
            source.Placements.Set(Owner, new Placement(.35, -.35, .1, 1.2));
            var second = Search(source);
            SamePlan(first.Plan(), second.Plan(), "free library search does not depend on stale unseated display pose");
            Check(!source.BreadboardSeats.ContainsOwner(Owner), "free search cannot adopt contacts just by examining a bench body");
        }
    }
}
