using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class CircuitReviewWorkspaceTests
    {
        public static void Run()
        {
            InitialState();
            Selection();
            FilteredSelection();
            InvalidFilter();
            RelatedFilter();
            NavigationRevealsTarget();
            BackAndForward();
            BranchHistory();
            BoundedHistory();
            Reload();
            ReloadRemovedSelection();
            FailedReload();
            Reports();
            Isolation();
            SelectionClear();
            InvalidTargets();
        }

        private static CircuitReviewWorkspace Workspace()
        {
            return new CircuitReviewWorkspace(CircuitReviewFixture.Create(route: true));
        }

        private static void InitialState()
        {
            var workspace = Workspace();
            SelfTestHost.Check(workspace.Selected == null, "new inspection does not silently select a component for editing");
            SelfTestHost.Check(workspace.Visible.Count == workspace.Snapshot.Rows.Count, "new inspection shows full document inventory");
            SelfTestHost.Check(workspace.Query.TermCount == 0, "new inspection has blank literal query");
            SelfTestHost.Check(workspace.Sort == CircuitReviewSort.DocumentOrder && !workspace.Descending, "new inspection uses stable document order");
            SelfTestHost.Check(!workspace.HasRelatedFilter && workspace.RelatedLabel == "", "new inspection has no hidden object relationship filter");
            SelfTestHost.Check(!workspace.CanBack && !workspace.CanForward && workspace.HistoryCount == 0,
                "new inspection navigation starts without invented history");
            SelfTestHost.Check(workspace.SelectionReport().Contains("Choose a review row", StringComparison.Ordinal),
                "empty selection has explicit instruction rather than stale detail");
            SelfTestHost.CheckThrows<InvalidOperationException>(() => workspace.Back(), "empty navigation history refuses Back");
            SelfTestHost.CheckThrows<InvalidOperationException>(() => workspace.Forward(), "empty navigation history refuses Forward");
        }

        private static void Selection()
        {
            var workspace = Workspace();
            var row = workspace.Snapshot.Component(CircuitReviewFixture.First);
            workspace.Select(row.Key);
            SelfTestHost.Check(ReferenceEquals(workspace.Selected, row), "selection uses actual immutable snapshot row");
            SelfTestHost.Check(workspace.HistoryCount == 1, "first explicit selection creates one inspection history item");
            workspace.Select(row.Key);
            SelfTestHost.Check(workspace.HistoryCount == 1, "reselecting same row does not inflate history");
            SelfTestHost.Check(workspace.SelectionReport().Contains(row.Detail, StringComparison.Ordinal), "selected report contains corresponding retained detail");
            SelfTestHost.CheckThrows<ArgumentException>(() => workspace.Select("unknown"), "unknown key cannot select guessed inventory");
            SelfTestHost.Check(workspace.Selected == row, "refused selection retains actual prior selection");
        }

        private static void FilteredSelection()
        {
            var workspace = Workspace();
            var component = workspace.Snapshot.Component(CircuitReviewFixture.First);
            workspace.Select(component.Key);
            workspace.Filter(new CircuitReviewQuery(kind: CircuitReviewKind.Component));
            SelfTestHost.Check(workspace.Selected == component, "visible selection survives compatible filter");
            workspace.Filter(new CircuitReviewQuery(kind: CircuitReviewKind.Terminal));
            SelfTestHost.Check(workspace.Selected == null, "hidden selection is cleared instead of leaving stale unrelated detail");
            SelfTestHost.Check(workspace.Visible.All(row => row.Kind == CircuitReviewKind.Terminal), "typed category filter applies to visible inventory");
            SelfTestHost.CheckThrows<ArgumentException>(() => workspace.Select(component.Key), "hidden row cannot be selected without explicit reveal navigation");
            SelfTestHost.Check(workspace.Selected == null, "hidden selection refusal does not silently reset filter");
            workspace.Filter(new CircuitReviewQuery());
            workspace.Select(component.Key);
            SelfTestHost.Check(workspace.Selected == component, "clearing filter allows original row selection");
        }

        private static void InvalidFilter()
        {
            var workspace = Workspace();
            workspace.Filter(new CircuitReviewQuery("kind:Terminal"), CircuitReviewSort.Name, true);
            var visible = workspace.Visible;
            var query = workspace.Query;
            SelfTestHost.CheckThrows<ArgumentNullException>(() => workspace.Filter(null), "null query cannot replace applied view state");
            SelfTestHost.CheckThrows<ArgumentException>(() => workspace.Filter(new CircuitReviewQuery(), (CircuitReviewSort)1000),
                "unknown sort cannot partially replace query state");
            SelfTestHost.Check(ReferenceEquals(workspace.Visible, visible) && ReferenceEquals(workspace.Query, query),
                "failed filtering leaves previous successful literal selection intact");
            SelfTestHost.Check(workspace.Sort == CircuitReviewSort.Name && workspace.Descending,
                "failed filtering leaves previous order controls intact");
        }

        private static void RelatedFilter()
        {
            var workspace = Workspace();
            var target = workspace.Snapshot.Net(CircuitReviewFixture.Signal).Target;
            workspace.ShowRelated(target);
            SelfTestHost.Check(workspace.HasRelatedFilter, "explicit related-object action sets relationship filter");
            SelfTestHost.Check(workspace.RelatedLabel == target.Label, "view discloses current related-object identity label");
            var expected = workspace.Snapshot.RelatedTo(target);
            SelfTestHost.Check(workspace.Visible.Select(row => row.Key).SequenceEqual(expected.Select(row => row.Key)),
                "related view contains exactly typed related inventory");
            workspace.Filter(new CircuitReviewQuery(kind: CircuitReviewKind.Terminal));
            SelfTestHost.Check(workspace.Visible.Count == 2, "query combines with actual signal membership relationships");
            workspace.ClearRelated();
            SelfTestHost.Check(!workspace.HasRelatedFilter && workspace.RelatedLabel == "", "clear-related removes only relationship restriction");
            SelfTestHost.Check(workspace.Visible.Count == 4, "clear-related retains active terminal-category query");
        }

        private static void NavigationRevealsTarget()
        {
            var workspace = Workspace();
            workspace.Filter(new CircuitReviewQuery("no-such-word", findingsOnly: true));
            SelfTestHost.Check(workspace.Visible.Count == 0, "authored unmatched filter starts empty");
            var target = workspace.Snapshot.Component(CircuitReviewFixture.First).Target;
            var actual = workspace.Navigate(target);
            SelfTestHost.Check(actual.Target.Component == CircuitReviewFixture.First, "explicit navigation resolves actual typed target");
            SelfTestHost.Check(workspace.Selected == actual && workspace.Visible.Contains(actual), "explicit navigation reveals and selects intended row");
            SelfTestHost.Check(workspace.Query.TermCount == 0 && !workspace.Query.FindingsOnly,
                "navigation clears old excluding query instead of selecting a different visible object");
            SelfTestHost.Check(!workspace.HasRelatedFilter, "navigation clears old relationship filter explicitly");
            SelfTestHost.Check(workspace.Visible.Count == workspace.Snapshot.Rows.Count, "reveal restores full review inventory");
        }

        private static void BackAndForward()
        {
            var workspace = Workspace();
            var first = workspace.Snapshot.Component(CircuitReviewFixture.First);
            var second = workspace.Snapshot.Net(CircuitReviewFixture.Signal);
            var third = workspace.Snapshot.Route(CircuitReviewFixture.Route);
            workspace.Select(first.Key);
            workspace.Select(second.Key);
            workspace.Select(third.Key);
            SelfTestHost.Check(workspace.HistoryCount == 3 && workspace.CanBack && !workspace.CanForward,
                "three explicit selections create ordered navigation history");
            SelfTestHost.Check(workspace.Back() == second, "Back restores immediately prior actual object");
            SelfTestHost.Check(workspace.Back() == first, "second Back restores initial actual object");
            SelfTestHost.Check(!workspace.CanBack && workspace.CanForward, "history boundaries are explicit");
            SelfTestHost.Check(workspace.Forward() == second && workspace.Forward() == third,
                "Forward restores later actual objects in sequence");
            SelfTestHost.Check(workspace.HistoryCount == 3, "history traversal does not append duplicate selection receipts");
            SelfTestHost.CheckThrows<InvalidOperationException>(() => workspace.Forward(), "Forward refuses end of history");
        }

        private static void BranchHistory()
        {
            var workspace = Workspace();
            var a = workspace.Snapshot.Component(CircuitReviewFixture.First);
            var b = workspace.Snapshot.Component(CircuitReviewFixture.Second);
            var c = workspace.Snapshot.Net(CircuitReviewFixture.Signal);
            workspace.Select(a.Key);
            workspace.Select(b.Key);
            workspace.Back();
            workspace.Select(c.Key);
            SelfTestHost.Check(!workspace.CanForward, "new explicit selection after Back discards abandoned forward branch");
            SelfTestHost.Check(workspace.HistoryCount == 2, "branched navigation retains only reachable inspection history");
            SelfTestHost.Check(workspace.Back() == a && workspace.Forward() == c, "new inspection branch has correct predecessor and successor");
        }

        private static void BoundedHistory()
        {
            var workspace = Workspace();
            var rows = workspace.Snapshot.Rows.Take(3).ToArray();
            for (int i = 0; i < CircuitReviewWorkspace.MaximumHistory + 20; i++)
                workspace.Select(rows[i % rows.Length].Key);
            SelfTestHost.Check(workspace.HistoryCount == CircuitReviewWorkspace.MaximumHistory,
                "navigation memory stays bounded independently of number of clicks");
            int count = 0;
            while (workspace.CanBack)
            {
                workspace.Back();
                count++;
            }
            SelfTestHost.Check(count == CircuitReviewWorkspace.MaximumHistory - 1, "oldest bounded navigation item remains reachable exactly once");
            SelfTestHost.Check(workspace.CanForward, "bounded history retains forward traversal after full rewind");
        }

        private static void Reload()
        {
            var project = CircuitReviewFixture.Create(route: true);
            var workspace = new CircuitReviewWorkspace(project);
            var selected = workspace.Snapshot.Component(CircuitReviewFixture.First);
            workspace.Select(selected.Key);
            workspace.Filter(new CircuitReviewQuery(kind: CircuitReviewKind.Component), CircuitReviewSort.Reference, true);
            project.Graph.Component(CircuitReviewFixture.First).Reference = "R9";
            workspace.Reload(project);
            SelfTestHost.Check(workspace.Selected != null && workspace.Selected.Key == selected.Key,
                "reload retains visible stable identity rather than matching old label text");
            SelfTestHost.Check(workspace.Selected.Reference == "R9", "reload selection carries updated human label");
            SelfTestHost.Check(!ReferenceEquals(workspace.Selected, selected), "reload never reuses stale row object");
            SelfTestHost.Check(workspace.Query.Kind == CircuitReviewKind.Component && workspace.Sort == CircuitReviewSort.Reference && workspace.Descending,
                "reload retains applied category and order controls");
            SelfTestHost.Check(workspace.HistoryCount == 1 && !workspace.CanBack, "reload clears old-document navigation history");
            SelfTestHost.Check(workspace.Snapshot.Matches(project), "reloaded inspection fingerprint corresponds to current document");
        }

        private static void ReloadRemovedSelection()
        {
            var project = CircuitReviewFixture.Create();
            var workspace = new CircuitReviewWorkspace(project);
            workspace.Select(workspace.Snapshot.Net(CircuitReviewFixture.Empty).Key);
            project.Graph.RemoveEmptyNet(CircuitReviewFixture.Empty);
            workspace.Reload(project);
            SelfTestHost.Check(workspace.Selected == null && workspace.HistoryCount == 0,
                "reload clears removed object instead of selecting a neighboring row");
            SelfTestHost.Check(!workspace.Visible.Any(row => row.Target.Net == CircuitReviewFixture.Empty),
                "removed empty net does not persist as stale review inventory");
        }

        private static void FailedReload()
        {
            var workspace = Workspace();
            var row = workspace.Snapshot.Component(CircuitReviewFixture.First);
            workspace.Select(row.Key);
            var snapshot = workspace.Snapshot;
            var visible = workspace.Visible;
            SelfTestHost.CheckThrows<ArgumentNullException>(() => workspace.Reload(null), "missing new project cannot overwrite existing review");
            SelfTestHost.Check(ReferenceEquals(workspace.Snapshot, snapshot) && ReferenceEquals(workspace.Visible, visible),
                "failed snapshot preparation retains complete previous inspection");
            SelfTestHost.Check(workspace.Selected == row && workspace.HistoryCount == 1,
                "failed reload preserves current selection and navigation state");
        }

        private static void Reports()
        {
            var workspace = Workspace();
            workspace.Filter(new CircuitReviewQuery(kind: CircuitReviewKind.Terminal), CircuitReviewSort.Reference);
            string text = workspace.VisibleReport();
            string csv = workspace.VisibleCsv();
            SelfTestHost.Check(text.Contains("Rows exported: 4 of " + workspace.Snapshot.Rows.Count, StringComparison.Ordinal),
                "workspace report exports visible selection with honest scope count");
            SelfTestHost.Check(csv.Contains("\"Terminal\"", StringComparison.Ordinal), "workspace CSV exports applied terminal filter");
            SelfTestHost.Check(workspace.FilterDescription().Contains("kind: Terminal", StringComparison.Ordinal), "export selection description records typed category filter");
            SelfTestHost.Check(workspace.FilterDescription().Contains("order: Reference", StringComparison.Ordinal), "export selection description records applied ordering");
            workspace.ShowRelated(workspace.Snapshot.Net(CircuitReviewFixture.Signal).Target);
            SelfTestHost.Check(workspace.FilterDescription().Contains("Signal", StringComparison.Ordinal), "export selection description records related object label");
            SelfTestHost.Check(workspace.VisibleReport().Contains("Rows exported: 2 of", StringComparison.Ordinal), "related-and-filtered report excludes other terminal inventory explicitly");
        }

        private static void Isolation()
        {
            var project = CircuitReviewFixture.Create(route: true);
            string before = project.ToJson();
            var workspace = new CircuitReviewWorkspace(project);
            workspace.Select(workspace.Snapshot.Component(CircuitReviewFixture.First).Key);
            workspace.Navigate(workspace.Snapshot.Net(CircuitReviewFixture.Signal).Target);
            workspace.Back();
            workspace.Forward();
            workspace.Filter(new CircuitReviewQuery("kind:Finding"));
            workspace.VisibleCsv();
            workspace.VisibleReport();
            CircuitReviewFixture.CheckSourceUnchanged(project, before, "inspection navigation, history, filters and report export");
        }

        private static void SelectionClear()
        {
            var workspace = Workspace();
            var row = workspace.Snapshot.Component(CircuitReviewFixture.First);
            workspace.Select(row.Key);
            workspace.ClearSelection();
            SelfTestHost.Check(workspace.Selected == null, "explicit selection clear removes detail target");
            SelfTestHost.Check(workspace.HistoryCount == 1, "clearing selection does not silently discard navigation receipt");
            SelfTestHost.Check(workspace.SelectionReport().Contains(CircuitReviewSnapshot.Disclaimer, StringComparison.Ordinal),
                "empty selection instruction still disclaims simulation acceptance");
            SelfTestHost.Check(workspace.Visible.Count == workspace.Snapshot.Rows.Count, "selection clear leaves current inventory unchanged");
        }

        private static void InvalidTargets()
        {
            var workspace = Workspace();
            SelfTestHost.CheckThrows<ArgumentNullException>(() => workspace.ShowRelated(null), "related navigation needs real target");
            SelfTestHost.CheckThrows<ArgumentNullException>(() => workspace.Navigate(null), "direct navigation needs real target");
            var unknown = new CircuitReviewTarget("missing", component: new ComponentInstanceId("missing.part"));
            SelfTestHost.CheckThrows<ArgumentException>(() => workspace.ShowRelated(unknown), "unknown relationship cannot silently hide every object");
            SelfTestHost.CheckThrows<ArgumentException>(() => workspace.Navigate(unknown), "unknown target cannot clear filters before failing lookup");
            SelfTestHost.Check(workspace.HistoryCount == 0 && workspace.Selected == null,
                "refused navigation leaves empty initial selection state intact");
            SelfTestHost.Check(workspace.Visible.Count == workspace.Snapshot.Rows.Count, "refused navigation leaves original visible inventory intact");
        }
    }
}
