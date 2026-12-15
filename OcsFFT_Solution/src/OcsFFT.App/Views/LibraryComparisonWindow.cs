using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class LibraryComparisonWindow : Window
    {
        private readonly SupportedLibraryComparison _comparison;
        private readonly DataGrid _rows = new DataGrid
        {
            IsReadOnly = true,
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            EnableColumnVirtualization = true,
            EnableRowVirtualization = true,
            ClipboardCopyMode = DataGridClipboardCopyMode.IncludeHeader,
            SelectionMode = DataGridSelectionMode.Extended,
            SelectionUnit = DataGridSelectionUnit.CellOrRowHeader
        };
        private readonly CheckBox _differences = new CheckBox { Content = "Different or missing declarations only", Margin = new Thickness(4) };
        private readonly TextBox _filter = new TextBox { Width = 260, MaxLength = 200, Margin = new Thickness(4) };
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) };

        public LibraryComparisonWindow(SupportedLibraryComparison comparison)
        {
            _comparison = comparison ?? throw new ArgumentNullException(nameof(comparison));
            Title = "Independent model comparison · not interchangeability";
            Width = 1240;
            Height = 780;
            MinWidth = 850;
            MinHeight = 500;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SetResourceReference(StyleProperty, "WindowStyle");
            var root = new DockPanel { Margin = new Thickness(12) };
            var heading = new StackPanel();
            heading.Children.Add(new TextBlock { Text = "Left: " + comparison.Left.Name, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) });
            heading.Children.Add(new TextBlock { Text = "Right: " + comparison.Right.Name, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) });
            heading.Children.Add(new TextBlock { Text = comparison.Boundary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) });
            var filters = new WrapPanel();
            filters.Children.Add(_differences);
            filters.Children.Add(new Label { Content = "Find comparison field", Target = _filter });
            filters.Children.Add(_filter);
            heading.Children.Add(filters);
            DockPanel.SetDock(heading, Dock.Top);
            root.Children.Add(heading);
            var footer = new StackPanel();
            footer.Children.Add(_status);
            var actions = new WrapPanel();
            var csv = new Button { Content = "Export complete comparison CSV…", Margin = new Thickness(4) };
            var text = new Button { Content = "Export complete comparison report…", Margin = new Thickness(4) };
            var close = new Button { Content = "Close", IsCancel = true, Margin = new Thickness(4) };
            actions.Children.Add(csv);
            actions.Children.Add(text);
            actions.Children.Add(close);
            footer.Children.Add(actions);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);
            Column("Field", nameof(LibraryComparisonRow.Name), 190);
            Column("Left declaration", nameof(LibraryComparisonRow.Left), 270);
            Column("Right declaration", nameof(LibraryComparisonRow.Right), 270);
            Column("Unit", nameof(LibraryComparisonRow.Unit), 80);
            Column("Relation", nameof(LibraryComparisonRow.Relation), 180);
            Column("Right minus left", nameof(LibraryComparisonRow.RightMinusLeft), 160);
            Column("Stable field key", nameof(LibraryComparisonRow.Key), 200);
            root.Children.Add(_rows);
            Content = root;
            AutomationProperties.SetName(_rows, "Independent declaration comparison fields");
            AutomationProperties.SetName(_filter, "Filter comparison fields");
            _differences.Checked += (s, e) => Refresh();
            _differences.Unchecked += (s, e) => Refresh();
            _filter.TextChanged += (s, e) => Refresh();
            csv.Click += (s, e) => SupportedLibraryWindow.SaveReport(this, "Export complete comparison",
                "supported-model-comparison.csv", SupportedLibraryReport.ComparisonCsv(comparison), true);
            text.Click += (s, e) => SupportedLibraryWindow.SaveReport(this, "Export complete comparison",
                "supported-model-comparison.txt", SupportedLibraryReport.ComparisonText(comparison), false);
            close.Click += (s, e) => Close();
            Refresh();
        }

        private void Column(string title, string path, double width)
        {
            _rows.Columns.Add(new DataGridTextColumn
            {
                Header = title,
                Binding = new Binding(path),
                Width = width,
                MinWidth = 70
            });
        }

        private void Refresh()
        {
            string query = (_filter.Text ?? "").Trim();
            var rows = _comparison.Rows.Where(row => (_differences.IsChecked != true || row.Relation != "Equal declaration")
                && (query.Length == 0 || Contains(row.Name, query) || Contains(row.Key, query)
                    || Contains(row.Left, query) || Contains(row.Right, query) || Contains(row.Relation, query))).ToList();
            _rows.ItemsSource = rows;
            _status.Text = rows.Count + " visible fields / " + _comparison.Rows.Count + " total; "
                + _comparison.DifferenceCount + " different or missing declarations. "
                + "Exports contain the complete comparison, not just this filtered view. Delta is right minus left; no unit conversion is inferred.";
        }

        private static bool Contains(string text, string query)
        {
            return text != null && text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
