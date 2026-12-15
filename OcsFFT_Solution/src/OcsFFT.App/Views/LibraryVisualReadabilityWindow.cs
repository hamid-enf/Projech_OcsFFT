using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class LibraryVisualReadabilityWindow : Window
    {
        private readonly Window _target;
        private readonly DataGrid _rows = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            EnableRowVirtualization = true,
            EnableColumnVirtualization = true,
            ClipboardCopyMode = DataGridClipboardCopyMode.IncludeHeader,
            SelectionUnit = DataGridSelectionUnit.CellOrRowHeader,
            SelectionMode = DataGridSelectionMode.Extended
        };
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) };
        private readonly TextBox _search = new TextBox { MinWidth = 220, MaxLength = 200, Margin = new Thickness(4) };
        private readonly CheckBox _attention = new CheckBox { Content = "Below threshold or unmeasured only", Margin = new Thickness(8, 4, 4, 4), VerticalAlignment = VerticalAlignment.Center };
        private LibraryVisualReadability _snapshot;

        public LibraryVisualReadabilityWindow(Window target)
        {
            _target = target ?? throw new ArgumentNullException(nameof(target));
            Title = "Realized library text · local color review";
            Width = 1250;
            Height = 780;
            MinWidth = 850;
            MinHeight = 500;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SetResourceReference(StyleProperty, "WindowStyle");
            var root = new DockPanel { Margin = new Thickness(12) };
            var top = new StackPanel();
            top.Children.Add(new TextBlock
            {
                Text = "Inspect already-realized visible text in: " + target.Title + ". "
                    + "Hidden tabs, virtualized rows, popups, custom drawing and sibling overlays are outside this snapshot. "
                    + "No scroll, selection change or template expansion is performed.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 0, 4, 8)
            });
            var filters = new WrapPanel();
            filters.Children.Add(new Label { Content = "Find text / visual", Target = _search });
            filters.Children.Add(_search);
            filters.Children.Add(_attention);
            top.Children.Add(filters);
            top.Children.Add(_status);
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);
            var actions = new WrapPanel();
            AddAction(actions, "Capture current realized visuals", Capture);
            AddAction(actions, "Export full captured review…", Export);
            var close = AddAction(actions, "Close", Close);
            close.IsCancel = true;
            DockPanel.SetDock(actions, Dock.Bottom);
            root.Children.Add(actions);
            Column("Text visual", nameof(LibraryVisualTextRow.Visual), 200);
            Column("Visible text (bounded)", nameof(LibraryVisualTextRow.Text), 380);
            Column("Status", nameof(LibraryVisualTextRow.Status), 150);
            Column("Ratio", nameof(LibraryVisualTextRow.RatioText), 100);
            Column("Text class", nameof(LibraryVisualTextRow.TextClass), 160);
            Column("Font DIP", nameof(LibraryVisualTextRow.FontSize), 90);
            Column("Foreground", nameof(LibraryVisualTextRow.Foreground), 130);
            Column("Background", nameof(LibraryVisualTextRow.Background), 130);
            Column("Measurement boundary", nameof(LibraryVisualTextRow.Boundary), 400);
            AutomationProperties.SetName(_rows, "Realized text contrast review");
            AutomationProperties.SetName(_search, "Find text in realized visual review");
            root.Children.Add(_rows);
            Content = root;
            _search.TextChanged += (s, e) => Refresh();
            _attention.Checked += (s, e) => Refresh();
            _attention.Unchecked += (s, e) => Refresh();
            Loaded += (s, e) => Capture();
        }

        private void Capture()
        {
            _snapshot = LibraryVisualReadability.Capture(_target);
            Refresh();
        }

        private void Refresh()
        {
            if (_snapshot == null) return;
            string query = (_search.Text ?? "").Trim();
            var rows = _snapshot.Rows.Where(row => (_attention.IsChecked != true || row.Status != "Threshold met")
                && (query.Length == 0 || Contains(row.Text, query) || Contains(row.Visual, query) || Contains(row.Boundary, query))).ToList();
            _rows.ItemsSource = rows;
            int below = _snapshot.Rows.Count(row => row.Status == "Below threshold");
            int unknown = _snapshot.Rows.Count(row => !row.Ratio.HasValue);
            _status.Text = rows.Count + " visible text rows / " + _snapshot.Rows.Count + " captured; " + below
                + " below threshold; " + unknown + " unmeasured. Visited nodes: " + _snapshot.VisitedNodes
                + (_snapshot.Truncated ? " · node limit reached; incomplete" : "")
                + ". Ancestor-solid-brush arithmetic only; not rendered accessibility certification. Export includes every captured row.";
        }

        private void Export()
        {
            if (_snapshot == null) return;
            SupportedLibraryWindow.SaveReport(this, "Export captured local text review", "library-local-text-review.txt", _snapshot.Describe(), false);
        }

        private static bool Contains(string value, string query)
        {
            return value != null && value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void Column(string title, string path, double width)
        {
            _rows.Columns.Add(new DataGridTextColumn { Header = title, Binding = new Binding(path), Width = width });
        }

        private static Button AddAction(Panel parent, string title, Action action)
        {
            var button = new Button { Content = title, Margin = new Thickness(4) };
            button.Click += (s, e) => action();
            parent.Children.Add(button);
            return button;
        }
    }
}
