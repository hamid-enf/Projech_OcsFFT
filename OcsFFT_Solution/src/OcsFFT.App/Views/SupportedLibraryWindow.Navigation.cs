using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class SupportedLibraryWindow
    {
        private const int MaximumSelectionHistory = 32;
        private readonly List<SelectionVisit> _selectionHistory = new List<SelectionVisit>();
        private int _historyPosition = -1;
        private bool _restoringHistory;
        private Button _backButton;
        private Button _forwardButton;

        private FrameworkElement BuildNavigation()
        {
            var panel = new WrapPanel();
            _backButton = AddAction(panel, "← Previous selection (clear filters)", () => Navigate(-1));
            _forwardButton = AddAction(panel, "Next selection (clear filters) →", () => Navigate(1));
            AddAction(panel, "Forget selection history", ClearSelectionHistory);
            _backButton.ToolTip = "Return to the previous inspected identity. This explicitly clears search and scope filters; it does not configure or place a model.";
            _forwardButton.ToolTip = "Return to a later inspected identity after going back. Revision changes are not silently substituted.";
            UpdateNavigation();
            return panel;
        }

        private void RecordSelection(SupportedLibraryRecord record)
        {
            if (_restoringHistory || record == null) return;
            if (_historyPosition >= 0 && _historyPosition < _selectionHistory.Count
                && _selectionHistory[_historyPosition].Matches(record)) return;
            if (_historyPosition + 1 < _selectionHistory.Count)
                _selectionHistory.RemoveRange(_historyPosition + 1, _selectionHistory.Count - _historyPosition - 1);
            _selectionHistory.Add(new SelectionVisit(record));
            if (_selectionHistory.Count > MaximumSelectionHistory) _selectionHistory.RemoveAt(0);
            _historyPosition = _selectionHistory.Count - 1;
            UpdateNavigation();
        }

        private void Navigate(int direction)
        {
            int target = _historyPosition + direction;
            if (target < 0 || target >= _selectionHistory.Count || _snapshot == null) return;
            SelectionVisit visit = _selectionHistory[target];
            SupportedLibraryRecord record = _snapshot.Find(visit.Key);
            if (record == null)
            {
                _comparisonState.Text = "The historical identity is no longer in this discovery snapshot: " + visit.Name
                    + ". No substitute selected. Forget history or inspect the current shelf explicitly.";
                return;
            }
            if (!visit.Matches(record))
            {
                _comparisonState.Text = "The exact source revision changed since inspection: " + visit.Name
                    + ". Re-select and review the current identity explicitly; historical navigation does not approve a replacement.";
                return;
            }
            _restoringHistory = true;
            try
            {
                _search.Clear();
                ClearCategoryFilter();
                _scope.SelectedIndex = 0;
                Refresh();
                _grid.SelectedItem = record;
                _grid.ScrollIntoView(record);
                _historyPosition = target;
                _comparisonState.Text = "Returned to inspected identity: " + record.Name
                    + ". Filters cleared as requested; no configuration or placement performed.";
            }
            finally
            {
                _restoringHistory = false;
                UpdateNavigation();
            }
        }

        private void ClearSelectionHistory()
        {
            _selectionHistory.Clear();
            _historyPosition = -1;
            _comparisonState.Text = "Selection history cleared. Session source assertions, graph and comparison anchor were not changed.";
            UpdateNavigation();
        }

        private void UpdateNavigation()
        {
            if (_backButton != null) _backButton.IsEnabled = _historyPosition > 0;
            if (_forwardButton != null) _forwardButton.IsEnabled = _historyPosition >= 0 && _historyPosition + 1 < _selectionHistory.Count;
        }

        private sealed class SelectionVisit
        {
            public string Key { get; }
            public string Digest { get; }
            public string Name { get; }

            public SelectionVisit(SupportedLibraryRecord record)
            {
                Key = record.Key;
                Digest = record.Digest;
                Name = record.Name;
            }

            public bool Matches(SupportedLibraryRecord record)
            {
                return string.Equals(Key, record.Key, StringComparison.Ordinal)
                    && string.Equals(Digest, record.Digest, StringComparison.Ordinal);
            }
        }
    }
}
