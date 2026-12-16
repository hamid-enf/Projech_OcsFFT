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
    internal static class BreadboardPlacementSearchTests
    {
        public static void Run()
        {
            OrdinarySearch();
            RepeatableSearch();
            PlanIsDetached();
            PreparationIsReadOnly();
            ContinueAfterBodyRefusal();
            ContinueAfterSeveralRefusals();
            ReviewBudget();
            AttemptBudget();
            CancellationBeforePlanning();
            CancellationDuringReview();
            TraceBound();
            TraceDisabled();
            LastRefusalBound();
            CallbackFault();
            MissingBoard();
            MissingOwner();
            UnsupportedOwner();
            NullArguments();
            OptionBounds();
            OptionDefaults();
            LegacyFacade();
            SupplyTip();
            GeneratorTip();
            ScopeTip();
            JumperEndpoint();
            ComponentSeat();
            RotatedBoard();
            RaisedBoard();
            ReportsDoNotClaimNoFit();
        }

        private static void OrdinarySearch()
        {
            var source = Native();
            var report = Search(source);
            Fits(source, report, "ordinary free search");
            Check(report.Attempts > 0, "search counts attempted actual aperture poses");
            Check(report.CompatiblePoses == 1, "ordinary search stops at first compatible unshunted pose");
            Check(report.BodyReviews == 0 && report.BodyRefusals == 0, "no callback means no claimed body review");
            Check(!report.Exhaustive, "successful early search is not an exhaustive no-fit proof");
        }

        private static void RepeatableSearch()
        {
            var source = Native();
            var first = Search(source);
            var second = Search(source);
            SamePlan(first.Plan(), second.Plan(), "deterministic free search");
            Check(first.Attempts == second.Attempts, "repeat search has stable attempted candidate accounting");
            Check(first.Describe() == second.Describe(), "repeat search diagnostics are deterministic");
        }

        private static void PlanIsDetached()
        {
            var report = Search();
            var first = report.Plan();
            var expected = report.Plan();
            first.Placement = new Placement(.3, .2, .1, .4);
            first.First = default(BreadboardContactLocation);
            first.Second = default(BreadboardContactLocation);
            first.ShuntsComponent = true;
            if(first.LeadContacts != null) Array.Clear(first.LeadContacts, 0, first.LeadContacts.Length);
            SamePlan(report.Plan(), expected, "search result accessor freezes complete accepted plan");
        }

        private static void PreparationIsReadOnly()
        {
            var source = Native();
            string saved = source.ToJson();
            var poses = Poses(source);
            var original = poses[Owner];
            var report = BreadboardPlacementSearch.Find(source.Graph, poses, source.Breadboards,
                source.BreadboardSeats, Owner, BreadboardWorkspace.MainBoardId, source.Values);
            Check(report.Found, "read-only fixture produces accepted search");
            Check(source.ToJson() == saved, "search does not change any original document section");
            Check(poses.Count == 1 && poses[Owner].Equals(original), "search never adopts trial poses into caller dictionary");
            Check(!source.BreadboardSeats.ContainsOwner(Owner), "search alone creates no live physical contacts");
        }

        private static void ContinueAfterBodyRefusal()
        {
            var source = Native();
            var first = Search(source).Plan();
            int calls = 0;
            var report = Search(source, pose => ++calls == 1 ? "known retained body occupies first pose" : null);
            Fits(source, report, "continued body search");
            Check(report.BodyReviews == 2 && report.BodyRefusals == 1, "body refusal continues to next distinct compatible pose");
            Check(!report.Plan().Placement.Equals(first.Placement), "body-refused first pose is not returned as accepted");
            Check(report.LastBodyRefusal == "known retained body occupies first pose", "successful continuation retains useful last body refusal");
        }

        private static void ContinueAfterSeveralRefusals()
        {
            var source = Native();
            var reviewed = new HashSet<Placement>();
            int calls = 0;
            var report = Search(source, pose =>
            {
                Check(reviewed.Add(pose), "duplicate snapped poses do not consume body-review budget");
                return ++calls <= 4 ? "reserved body " + calls : null;
            });
            Fits(source, report, "multiple rejected bodies");
            Check(calls == 5 && report.BodyRefusals == 4, "several body refusals do not terminate free-hole discovery");
            Check(report.CompatiblePoses == 5, "compatible pose inventory includes rejected body candidates");
        }

        private static void ReviewBudget()
        {
            var source = Native();
            var report = Search(source, p => "occupied known body", new PlacementSearchOptions(8192, 1));
            Check(report.Outcome == PlacementSearchOutcome.ReviewBudgetExhausted, "body review budget has distinct incomplete outcome");
            Check(report.BodyReviews == 1 && report.BodyRefusals == 1, "body callback cannot overrun exact review budget");
            Check(!report.Found && !report.Exhaustive, "bounded body review does not claim exhaustive no-fit");
            SelfTestHost.CheckThrows<InvalidOperationException>(() => report.Plan(), "budget-refused search exposes no partially accepted plan");
        }

        private static void AttemptBudget()
        {
            var report = Search(review: p => "refused", options: new PlacementSearchOptions(1, 1));
            Check(report.Outcome == PlacementSearchOutcome.AttemptBudgetExhausted, "attempt budget stops candidate enumeration explicitly");
            Check(report.Attempts == 1, "attempt count cannot overrun exact budget");
            Check(!report.Exhaustive, "one attempted aperture is not a no-fit proof");
        }

        private static void CancellationBeforePlanning()
        {
            int reviews = 0;
            var report = Search(review: p => { reviews++; return null; }, cancelled: () => true);
            Check(report.Outcome == PlacementSearchOutcome.Cancelled, "pre-cancelled discovery returns explicit cancellation");
            Check(report.Attempts == 0 && reviews == 0, "pre-cancelled discovery does not plan or review any pose");
            Check(!report.Found && !report.Exhaustive, "cancellation is neither acceptance nor no-fit proof");
        }

        private static void CancellationDuringReview()
        {
            bool stop = false;
            var report = Search(review: p => { stop = true; return "first body refused"; }, cancelled: () => stop);
            Check(report.Outcome == PlacementSearchOutcome.Cancelled, "callback-triggered cancellation stops next candidate");
            Check(report.BodyReviews == 1 && report.BodyRefusals == 1, "mid-search cancellation retains prior review diagnostics");
            Check(report.LastBodyRefusal == "first body refused", "mid-search cancellation preserves reason before stop");
        }

        private static void TraceBound()
        {
            var report = Search(review: p => "known body", options: new PlacementSearchOptions(8192, 3, 2));
            Check(report.Refusals.Count <= 2, "refusal trace cannot grow with candidate count");
            Check(report.Refusals.All(s => s.Length <= 512), "trace text has bounded entry size");
            var list = (IList<string>)report.Refusals;
            SelfTestHost.CheckThrows<NotSupportedException>(() => list.Clear(), "report refusal trace is immutable");
        }

        private static void TraceDisabled()
        {
            var report = Search(review: p => "known body", options: new PlacementSearchOptions(8192, 2, 0));
            Check(report.Refusals.Count == 0, "disabled trace retains no refusal strings");
            Check(report.BodyRefusals == 2, "disabling trace does not disable refusal counters");
            Check(report.LastBodyRefusal == "known body", "disabled trace still retains final actionable body diagnostic");
        }

        private static void LastRefusalBound()
        {
            var report = Search(review: p => new string('x', 2000), options: new PlacementSearchOptions(8192, 1, 64));
            Check(report.LastBodyRefusal.Length == 512, "last body refusal is bounded independently of trace");
            Check(report.Refusals.All(s => s.Length <= 512), "prefixing a body refusal cannot break trace entry budget");
        }

        private static void CallbackFault()
        {
            var source = Native();
            string saved = source.ToJson();
            SelfTestHost.CheckThrows<InvalidOperationException>(() => Search(source, p => throw new InvalidOperationException("review programming fault")), "programming fault is not silently labeled as physical collision");
            Check(source.ToJson() == saved, "callback failure cannot partially move or seat source owner");
        }

        private static void MissingBoard()
        {
            var report = Search(board: new BoardId("absent.board"));
            Check(report.Outcome == PlacementSearchOutcome.MissingBoard, "selected board absence has explicit diagnostic");
            Check(report.Attempts == 0, "missing board is not searched by substituting main board");
        }

        private static void MissingOwner()
        {
            var report = Search(new LabProject());
            Check(report.Outcome == PlacementSearchOutcome.UnsupportedPackage, "missing owner cannot acquire invented native package");
            Check(report.Attempts == 0, "missing owner has no actual package candidate enumeration");
        }

        private static void UnsupportedOwner()
        {
            var source = new LabProject();
            source.Graph.AddComponent(Owner, new ComponentDefinitionId("unknown.custom"), "X1");
            var report = Search(source);
            Check(report.Outcome == PlacementSearchOutcome.UnsupportedPackage, "unsupported native definition gets no generic seating cube");
            Check(!report.Found && !report.Exhaustive, "unsupported body is not accepted and does not prove no physical fit");
        }

        private static void NullArguments()
        {
            var source = Native();
            SelfTestHost.CheckThrows<ArgumentNullException>(() => BreadboardPlacementSearch.Find(null, Poses(source), source.Breadboards, source.BreadboardSeats, Owner, BreadboardWorkspace.MainBoardId), "search requires graph");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => BreadboardPlacementSearch.Find(source.Graph, null, source.Breadboards, source.BreadboardSeats, Owner, BreadboardWorkspace.MainBoardId), "search requires placement inventory");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => BreadboardPlacementSearch.Find(source.Graph, Poses(source), null, source.BreadboardSeats, Owner, BreadboardWorkspace.MainBoardId), "search requires board workspace");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => BreadboardPlacementSearch.Find(source.Graph, Poses(source), source.Breadboards, null, Owner, BreadboardWorkspace.MainBoardId), "search requires actual contact inventory");
        }

        private static void OptionBounds()
        {
            foreach(int bad in new[] {-1, 0, 100001, int.MaxValue})
                Reject(() => new PlacementSearchOptions(bad, 1), "candidate attempt budget must be explicit and bounded");
            foreach(int bad in new[] {-1, 0, 8193, int.MaxValue})
                Reject(() => new PlacementSearchOptions(8192, bad), "body review budget cannot exceed attempt budget");
            foreach(int bad in new[] {-1, 65, int.MaxValue})
                Reject(() => new PlacementSearchOptions(8192, 1, bad), "trace inventory cannot be unbounded");
        }

        private static void OptionDefaults()
        {
            var options = new PlacementSearchOptions();
            Check(options.MaximumAttempts == 8192, "default discovery attempt budget is explicit");
            Check(options.MaximumReviews == 4096, "default complete body-review budget is explicit");
            Check(options.MaximumTraceEntries == 16, "default refusal trace has bounded memory cost");
            Check(new PlacementSearchOptions(1, 1, 0).MaximumReviews == 1, "smallest explicit useful review budget supported");
            Check(new PlacementSearchOptions(100000, 100000, 64).MaximumTraceEntries == 64, "maximum allowed trace size supported");
        }

        private static void LegacyFacade()
        {
            var source = Native();
            var expected = Search(source);
            bool found = BreadboardInsertion.FindFreePlacement(source.Graph, Poses(source), source.Breadboards,
                source.BreadboardSeats, Owner, BreadboardWorkspace.MainBoardId, out var actual,
                source.DcSupply, source.Generator, source.Scope, source.Values);
            Check(found, "legacy free-placement facade still discovers complete candidate");
            SamePlan(expected.Plan(), actual, "legacy facade delegates to same deterministic bounded discovery");
        }

        private static void Avoid(LabProject source, Action<LabProject, BreadboardContactLocation> occupy, string detail)
        {
            var first = Search(source).Plan();
            occupy(source, first.First);
            string saved = source.ToJson();
            var report = Search(source);
            Fits(source, report, detail);
            Check(!report.Plan().Contacts.Contains(first.First), detail + " cannot consume occupied aperture");
            Check(source.ToJson() == saved, detail + " discovery retains original occupation");
        }

        private static void SupplyTip()
        {
            Avoid(Native(), (p, hole) => p.DcSupply.Channel(1).Attach(true, hole), "supply contact search");
        }
        private static void GeneratorTip()
        {
            Avoid(Native(), (p, hole) => p.Generator.Channel(1).Attach(true, hole), "generator contact search");
        }
        private static void ScopeTip()
        {
            Avoid(Native(), (p, hole) => p.Scope.Channel(1).Attach(true, hole), "scope contact search");
        }
        private static void JumperEndpoint()
        {
            Avoid(Native(), (p, hole) =>
            {
                var end = Hole(p, 4, 3);
                if(end.Equals(hole)) end = Hole(p, 5, 3);
                p.Breadboards.AddJumper(new BreadboardJumper("search.guard", hole, end, JumperRole.Signal,
                    "#AABBCC", ParameterSpec.Exact("R", "ohm", .01, Evidence)));
            }, "jumper endpoint search");
        }
        private static void ComponentSeat()
        {
            Avoid(Native(), (p, hole) =>
            {
                var plan = WorkbenchTopologyCommands.PlaceReference(p, Other, "REF1", hole);
                var next = plan.After();
                p.Graph = next.Graph;
                p.Placements = next.Placements;
                p.BreadboardSeats = next.BreadboardSeats;
            }, "datum contact search");
        }

        private static void RotatedBoard()
        {
            foreach(double angle in new[] {-.4, .3, Math.PI / 2, 2.1})
            {
                var source = Native();
                Board(source).SetPlacement(new Placement(.01, -.01, 0, angle));
                var report = Search(source);
                Fits(source, report, "rotated-board discovery");
                double relative = report.Plan().Placement.RotationRadians - angle;
                Near(relative / (Math.PI * .5), Math.Round(relative / (Math.PI * .5)), "candidate orientation uses selected actual board lattice");
            }
        }

        private static void RaisedBoard()
        {
            var source = Native();
            Board(source).SetPlacement(new Placement(0, 0, .02, 0));
            var report = Search(source);
            Fits(source, report, "raised-board discovery");
            Check(report.Plan().Placement.Z > .02, "accepted body sits above raised board rather than world floor");
        }

        private static void ReportsDoNotClaimNoFit()
        {
            var cancelled = Search(cancelled: () => true);
            Check(cancelled.Describe().Contains("not a proof"), "cancellation report disclaims exhaustive no-fit");
            var bounded = Search(review: p => "occupied", options: new PlacementSearchOptions(8192, 1));
            Check(bounded.Describe().Contains("ReviewBudgetExhausted"), "bounded report names exact stopping condition");
            Check(bounded.Describe().Contains("not a proof"), "review budget exhaustion disclaims exhaustive no-fit");
        }
    }
}
