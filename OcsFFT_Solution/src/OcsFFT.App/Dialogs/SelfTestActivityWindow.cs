using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using Enf.OcsFFT.App.Views;

namespace Enf.OcsFFT.App.Dialogs
{
    internal sealed class SelfTestActivityWindow : Window
    {
        private readonly SelfTestActivityJournal _journal;
        private readonly DispatcherTimer _timer;
        private readonly TextBlock _summary = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) };
        private readonly TextBlock _last = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) };
        private readonly CheckBox _failures = new CheckBox { Content = "Failure / crash boundaries only", Margin = new Thickness(4) };
        private readonly DataGrid _rows = new DataGrid
        {
            IsReadOnly = true,
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            EnableRowVirtualization = true,
            ClipboardCopyMode = DataGridClipboardCopyMode.IncludeHeader,
            SelectionUnit = DataGridSelectionUnit.CellOrRowHeader,
            SelectionMode = DataGridSelectionMode.Extended
        };
        private SelfTestActivitySnapshot _snapshot;
        private long _lastSequence = -1;
        private long _lastRun = -1;
        private bool _lastFailureFilter;

        public SelfTestActivityWindow(SelfTestActivityJournal journal)
        {
            _journal = journal ?? throw new ArgumentNullException(nameof(journal));
            Title = "Self-test activity · observed boundaries, not solver progress";
            Width = 1140;
            Height = 760;
            MinWidth = 760;
            MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SetResourceReference(StyleProperty, "WindowStyle");
            var root = new DockPanel { Margin = new Thickness(12) };
            var top = new StackPanel();
            top.Children.Add(_summary);
            top.Children.Add(_last);
            top.Children.Add(new TextBlock
            {
                Text = "A silent interval is not a deadlock diagnosis. These rows observe existing log boundaries only. "
                    + "No test, retry, timeout, cancellation or solver operation is initiated by this window.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 4, 4, 10)
            });
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);
            var bottom = new WrapPanel();
            var export = new Button { Content = "Export current observer snapshot…", Margin = new Thickness(4) };
            var refresh = new Button { Content = "Refresh now", Margin = new Thickness(4) };
            var close = new Button { Content = "Close observer", IsCancel = true, Margin = new Thickness(4) };
            bottom.Children.Add(_failures);
            bottom.Children.Add(refresh);
            bottom.Children.Add(export);
            bottom.Children.Add(close);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);
            Column("Sequence", nameof(SelfTestActivityRow.Sequence), 90);
            Column("Elapsed seconds", nameof(SelfTestActivityRow.ElapsedSeconds), 140);
            Column("Boundary", nameof(SelfTestActivityRow.Kind), 100);
            Column("Observed message", nameof(SelfTestActivityRow.Message), 950);
            AutomationProperties.SetName(_rows, "Recent self-test operation and failure boundaries");
            root.Children.Add(_rows);
            Content = root;
            refresh.Click += (s, e) => Refresh();
            export.Click += (s, e) =>
            {
                // Capture at the explicit export action, not at the previous timer tick.
                var current = _journal.Capture();
                SupportedLibraryWindow.SaveReport(this, "Export observed self-test activity",
                    "self-test-activity.txt", current.Describe(), false);
            };
            close.Click += (s, e) => Close();
            _failures.Checked += (s, e) => Refresh();
            _failures.Unchecked += (s, e) => Refresh();
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += (s, e) => Refresh();
            Loaded += (s, e) => { Refresh(); _timer.Start(); };
            Closed += (s, e) => _timer.Stop();
        }

        private void Refresh()
        {
            _snapshot = _journal.Capture();
            _summary.Text = _snapshot.Summary;
            _last.Text = "Messages: " + _snapshot.MessageCount + " · omitted earlier boundaries: " + _snapshot.OmittedBoundaries
                + " · last message: " + _snapshot.LastMessage;
            long sequence = _snapshot.Rows.Count == 0 ? 0 : _snapshot.Rows[_snapshot.Rows.Count - 1].Sequence;
            bool failuresOnly = _failures.IsChecked == true;
            if (_lastRun == _snapshot.RunNumber && _lastSequence == sequence && _lastFailureFilter == failuresOnly) return;
            bool sameRun = _lastRun == _snapshot.RunNumber;
            _lastRun = _snapshot.RunNumber;
            _lastSequence = sequence;
            _lastFailureFilter = failuresOnly;
            long? selected = sameRun ? (_rows.SelectedItem as SelfTestActivityRow)?.Sequence : null;
            var rows = _snapshot.Rows.Where(row => !failuresOnly || row.Kind == "FAIL" || row.Kind == "CRASH").ToList();
            _rows.ItemsSource = rows;
            if (selected.HasValue) _rows.SelectedItem = rows.FirstOrDefault(row => row.Sequence == selected.Value);
        }

        private void Column(string title, string path, double width)
        {
            _rows.Columns.Add(new DataGridTextColumn
            {
                Header = title,
                Binding = new Binding(path) { StringFormat = path == nameof(SelfTestActivityRow.ElapsedSeconds) ? "{0:F3}" : null },
                Width = width
            });
        }
    }
}
