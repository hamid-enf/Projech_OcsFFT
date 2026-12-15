using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>
    /// Inspection-only selection/filter state. No operation here can edit a
    /// project, accept a simulation state or mark a finding resolved by fiat.
    /// </summary>
    public sealed class CircuitReviewWorkspace
    {
        public const int MaximumHistory = 64;
        private readonly List<string> _history = new List<string>();
        private int _cursor = -1;
        private CircuitReviewTarget _relatedTarget;
        public CircuitReviewSnapshot Snapshot { get; private set; }
        public CircuitReviewQuery Query { get; private set; } = new CircuitReviewQuery();
        public CircuitReviewSort Sort { get; private set; } = CircuitReviewSort.DocumentOrder;
        public bool Descending { get; private set; }
        public IReadOnlyList<CircuitReviewRow> Visible { get; private set; } = Array.Empty<CircuitReviewRow>();
        public CircuitReviewRow Selected { get; private set; }
        public bool HasRelatedFilter => _relatedTarget != null;
        public string RelatedLabel => _relatedTarget?.Label ?? "";
        public bool CanBack => _cursor > 0;
        public bool CanForward => _cursor >= 0 && _cursor + 1 < _history.Count;
        public int HistoryCount => _history.Count;

        public CircuitReviewWorkspace(LabProject project)
        {
            Reload(project);
        }

        public void Reload(LabProject project)
        {
            // Prepare everything before replacing the displayed snapshot. A
            // failed strict copy must leave the existing inspection usable.
            var next = CircuitReviewSnapshot.Inspect(project);
            var visible = CircuitReviewOrdering.Sort(Query.Apply(next.Rows), Sort, Descending);
            string key = Selected?.Key;
            var selection = key == null ? null : visible.FirstOrDefault(row => row.Key == key);
            Snapshot = next;
            Visible = visible;
            Selected = selection;
            _relatedTarget = null;
            _history.Clear();
            _cursor = -1;
            if (selection != null)
                Remember(selection.Key);
        }

        public void Filter(CircuitReviewQuery query, CircuitReviewSort sort = CircuitReviewSort.DocumentOrder,
            bool descending = false)
        {
            if (query == null)
                throw new ArgumentNullException(nameof(query));
            var source = _relatedTarget == null ? Snapshot.Rows : Snapshot.RelatedTo(_relatedTarget);
            var visible = CircuitReviewOrdering.Sort(query.Apply(source), sort, descending);
            Query = query;
            Sort = sort;
            Descending = descending;
            Visible = visible;
            if (Selected != null && !Visible.Any(row => row.Key == Selected.Key))
                Selected = null;
        }

        public void Select(string key)
        {
            var row = Snapshot.Require(key);
            if (!Visible.Any(item => ReferenceEquals(item, row)))
                throw new ArgumentException("This row is hidden by the current filter; clear the filter before selecting it.");
            Selected = row;
            Remember(row.Key);
        }

        public void ClearSelection()
        {
            Selected = null;
        }

        public void ShowRelated(CircuitReviewTarget target)
        {
            if (target == null)
                throw new ArgumentNullException(nameof(target));
            var related = Snapshot.RelatedTo(target);
            if (related.Count == 0)
                throw new ArgumentException("No inventory rows relate to this target in the current document.");
            var visible = CircuitReviewOrdering.Sort(Query.Apply(related), Sort, Descending);
            _relatedTarget = target;
            Visible = visible;
            if (Selected != null && !Visible.Any(row => row.Key == Selected.Key))
                Selected = null;
        }

        public void ClearRelated()
        {
            var visible = CircuitReviewOrdering.Sort(Query.Apply(Snapshot.Rows), Sort, Descending);
            _relatedTarget = null;
            Visible = visible;
        }

        public CircuitReviewRow Navigate(CircuitReviewTarget target)
        {
            var row = Snapshot.Resolve(target);
            // Navigation is explicit: reveal the real object even if the old
            // query excluded it, instead of silently selecting another row.
            Query = new CircuitReviewQuery();
            _relatedTarget = null;
            Visible = CircuitReviewOrdering.Sort(Snapshot.Rows, Sort, Descending);
            Selected = row;
            Remember(row.Key);
            return row;
        }

        public CircuitReviewRow Back()
        {
            if (!CanBack)
                throw new InvalidOperationException("No previous review selection.");
            return RestoreHistory(_cursor - 1);
        }

        public CircuitReviewRow Forward()
        {
            if (!CanForward)
                throw new InvalidOperationException("No later review selection.");
            return RestoreHistory(_cursor + 1);
        }

        public string SelectionReport()
        {
            if (Selected == null)
                return "Choose a review row to inspect its retained details. " + CircuitReviewSnapshot.Disclaimer;
            return CircuitReviewExport.Detail(Snapshot, Selected);
        }

        public string VisibleReport()
        {
            return CircuitReviewExport.Report(Snapshot, Visible, FilterDescription());
        }

        public string VisibleCsv()
        {
            return CircuitReviewExport.Csv(Snapshot, Visible);
        }

        public string FilterDescription()
        {
            return "Query: " + Query.Text + "; kind: " + (Query.Kind?.ToString() ?? "all")
                + "; minimum severity: " + (Query.MinimumSeverity?.ToString() ?? "all")
                + "; findings only: " + Query.FindingsOnly + "; attention only: " + Query.AttentionOnly
                + "; related: " + (_relatedTarget?.Label ?? "all") + "; order: " + Sort
                + (Descending ? " descending" : " ascending");
        }

        private CircuitReviewRow RestoreHistory(int cursor)
        {
            var row = Snapshot.Require(_history[cursor]);
            Query = new CircuitReviewQuery();
            _relatedTarget = null;
            Visible = CircuitReviewOrdering.Sort(Snapshot.Rows, Sort, Descending);
            Selected = row;
            _cursor = cursor;
            return row;
        }

        private void Remember(string key)
        {
            if (_cursor >= 0 && _history[_cursor] == key)
                return;
            if (_cursor + 1 < _history.Count)
                _history.RemoveRange(_cursor + 1, _history.Count - _cursor - 1);
            _history.Add(key);
            if (_history.Count > MaximumHistory)
                _history.RemoveAt(0);
            _cursor = _history.Count - 1;
        }
    }
}
