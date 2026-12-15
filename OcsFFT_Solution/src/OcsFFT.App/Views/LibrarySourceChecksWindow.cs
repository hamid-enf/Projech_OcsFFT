using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class LibrarySourceChecksWindow : Window
    {
        private readonly DiscreteSourceShelf _shelf;
        private readonly DataGrid _rows = new DataGrid
        {
            IsReadOnly = true,
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow,
            EnableRowVirtualization = true,
            ClipboardCopyMode = DataGridClipboardCopyMode.IncludeHeader
        };
        private readonly TextBox _query = new TextBox { MaxLength = 200, MinWidth = 260, Margin = new Thickness(4) };
        private readonly CheckBox _attention = new CheckBox { Content = "Uninspected or rejected only", Margin = new Thickness(8, 4, 4, 4), VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _summary = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) };
        private readonly Button _review = new Button { Content = "Open selected identity for explicit review…", IsEnabled = false, Margin = new Thickness(4) };
        private LibrarySourceChecks _snapshot;
        public DiscreteSourceDefinition SelectedDefinition { get; private set; }

        public LibrarySourceChecksWindow(DiscreteSourceShelf shelf)
        {
            _shelf = shelf ?? throw new ArgumentNullException(nameof(shelf));
            Title = "Exact source identities · session document inspections";
            Width = 1240;
            Height = 760;
            MinWidth = 850;
            MinHeight = 500;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SetResourceReference(StyleProperty, "WindowStyle");
            var root = new DockPanel { Margin = new Thickness(12) };
            var top = new StackPanel();
            top.Children.Add(new TextBlock
            {
                Text = "Electrical and mechanical source bytes are reviewed independently. Matching SHA-256 does not authenticate a manufacturer, "
                    + "validate extraction or authorize simulation. No documents are downloaded or inspected by this view.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 0, 4, 8)
            });
            var filters = new WrapPanel();
            filters.Children.Add(new Label { Content = "Find identity, role or state", Target = _query });
            filters.Children.Add(_query);
            filters.Children.Add(_attention);
            top.Children.Add(filters);
            top.Children.Add(_summary);
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);
            var bottom = new WrapPanel();
            bottom.Children.Add(_review);
            AddAction(bottom, "Refresh snapshot", Reload);
            AddAction(bottom, "Export all source checks CSV…", () => SupportedLibraryWindow.SaveReport(this,
                "Export all session document checks", "library-source-checks.csv", _snapshot.Csv(), true));
            AddAction(bottom, "Export complete source-check report…", () => SupportedLibraryWindow.SaveReport(this,
                "Export session document report", "library-source-checks.txt", _snapshot.Describe(), false));
            var close = AddAction(bottom, "Close", Close);
            close.IsCancel = true;
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);
            Column("Exact identity", nameof(LibrarySourceCheckRow.Identity), 300);
            Column("Document role", nameof(LibrarySourceCheckRow.Role), 130);
            Column("Session check state", nameof(LibrarySourceCheckRow.State), 280);
            Column("Observed bytes", nameof(LibrarySourceCheckRow.ByteCountText), 140);
            Column("PDF heuristic", nameof(LibrarySourceCheckRow.PdfHeader), 280);
            Column("Expected SHA-256", nameof(LibrarySourceCheckRow.ExpectedDigest), 480);
            Column("Observed SHA-256", nameof(LibrarySourceCheckRow.ActualDigest), 480);
            Column("Document locator", nameof(LibrarySourceCheckRow.Locator), 280);
            Column("Source assertion", nameof(LibrarySourceCheckRow.SourceUrl), 380);
            root.Children.Add(_rows);
            Content = root;
            AutomationProperties.SetName(_rows, "Independent source document inspection states");
            AutomationProperties.SetName(_query, "Filter source identity checks");
            _query.TextChanged += (s, e) => Refresh();
            _attention.Checked += (s, e) => Refresh();
            _attention.Unchecked += (s, e) => Refresh();
            _rows.SelectionChanged += (s, e) => _review.IsEnabled = _rows.SelectedItem is LibrarySourceCheckRow;
            _review.Click += (s, e) =>
            {
                var selected = _rows.SelectedItem as LibrarySourceCheckRow;
                if (selected == null) return;
                SelectedDefinition = selected.Definition;
                DialogResult = true;
            };
            Reload();
        }

        private void Reload()
        {
            _snapshot = new LibrarySourceChecks(_shelf);
            Refresh();
        }

        private void Refresh()
        {
            if (_snapshot == null) return;
            var selected = _rows.SelectedItem as LibrarySourceCheckRow;
            string query = (_query.Text ?? "").Trim();
            var rows = _snapshot.Rows.Where(row => (_attention.IsChecked != true || row.State != "Digest matches supplied assertion")
                && (query.Length == 0 || Contains(row.Identity, query) || Contains(row.State, query)
                    || Contains(row.Role, query) || Contains(row.Locator, query))).ToList();
            _rows.ItemsSource = rows;
            if (selected != null)
                _rows.SelectedItem = rows.FirstOrDefault(row => row.Identity == selected.Identity && row.Role == selected.Role);
            _summary.Text = _snapshot.IdentityCount + " exact identities; " + _snapshot.MatchingDocumentCount + " matching document assertions; "
                + _snapshot.UninspectedCount + " not inspected; " + _snapshot.RejectedCount + " mismatches/pointers. "
                + rows.Count + " visible document rows. Export includes all rows, not only this filter. Checks are volatile and not restored as verified from projects.";
        }

        private static bool Contains(string value, string query)
        {
            return value != null && value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void Column(string title, string path, double width)
        {
            _rows.Columns.Add(new DataGridTextColumn { Header = title, Binding = new Binding(path), Width = width });
        }

        private static Button AddAction(Panel panel, string title, Action action)
        {
            var button = new Button { Content = title, Margin = new Thickness(4) };
            button.Click += (s, e) => action();
            panel.Children.Add(button);
            return button;
        }
    }
}
