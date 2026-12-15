using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class SupportedLibraryWindow
    {
        private readonly LibraryGeometryView _geometryView = new LibraryGeometryView();
        private readonly DataGrid _quantityGrid = InspectionGrid("Declared electrical quantities");
        private readonly DataGrid _pinGrid = InspectionGrid("Named template terminals");
        private readonly DataGrid _geometryGrid = InspectionGrid("Declared nominal geometry");
        private readonly DataGrid _evidenceGrid = InspectionGrid("Source evidence and limitations");
        private readonly DataGrid _findingGrid = InspectionGrid("Discovery consistency findings");
        private readonly TextBox _modelNarrative = ReportBox("Retained specialized model and validity narrative");
        private readonly TextBox _placementGuide = ReportBox("Retained placement path explanation");
        private readonly TextBox _matchExplanation = ReportBox("Explanation of applied search");
        private readonly TabControl _inspectionTabs = new TabControl();
        private readonly ComboBox _sort = new ComboBox { MinWidth = 125, Margin = new Thickness(4) };
        private readonly CheckBox _descending = new CheckBox { Content = "Descending", Margin = new Thickness(8, 4, 4, 4), VerticalAlignment = VerticalAlignment.Center };
        private readonly CheckBox _structured = new CheckBox { Content = "Field search", Margin = new Thickness(8, 4, 4, 4), VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _comparisonState = new TextBlock { Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap };
        private SupportedLibraryRecord _comparisonAnchor;
        private readonly List<Button> _selectionActions = new List<Button>();

        private FrameworkElement BuildInspection()
        {
            Column(_quantityGrid, "Parameter", nameof(LibraryQuantityRow.Name), 140);
            Column(_quantityGrid, "Key", nameof(LibraryQuantityRow.Key), 140);
            Column(_quantityGrid, "Unit", nameof(LibraryQuantityRow.Unit), 70);
            Column(_quantityGrid, "Minimum", nameof(LibraryQuantityRow.Minimum), 110);
            Column(_quantityGrid, "Nominal", nameof(LibraryQuantityRow.Nominal), 110);
            Column(_quantityGrid, "Maximum", nameof(LibraryQuantityRow.Maximum), 110);
            Column(_quantityGrid, "Value validity", nameof(LibraryQuantityRow.ValueValidity), 280);
            Column(_quantityGrid, "Frequency validity", nameof(LibraryQuantityRow.FrequencyValidity), 280);
            Column(_quantityGrid, "Origin", nameof(LibraryQuantityRow.Origin), 140);
            Column(_quantityGrid, "Reference", nameof(LibraryQuantityRow.Reference), 260);
            Column(_quantityGrid, "Locator", nameof(LibraryQuantityRow.Locator), 180);
            Column(_pinGrid, "Named terminal", nameof(LibraryPinRow.Name), 160);
            Column(_pinGrid, "Electrical type", nameof(LibraryPinRow.Type), 160);
            Column(_pinGrid, "Display order", nameof(LibraryPinRow.DisplayOrder), 120);
            Column(_pinGrid, "Identity boundary", nameof(LibraryPinRow.IdentityRule), 550);
            Column(_geometryGrid, "Dimension", nameof(LibraryDimensionRow.Name), 180);
            Column(_geometryGrid, "Metres", nameof(LibraryDimensionRow.Metres), 140);
            Column(_geometryGrid, "Millimetres", nameof(LibraryDimensionRow.Millimetres), 140);
            Column(_geometryGrid, "Boundary", nameof(LibraryDimensionRow.Declaration), 480);
            Column(_evidenceGrid, "Subject", nameof(LibraryEvidenceRow.Subject), 180);
            Column(_evidenceGrid, "Declared value", nameof(LibraryEvidenceRow.Value), 380);
            Column(_evidenceGrid, "Boundary", nameof(LibraryEvidenceRow.Boundary), 400);
            Column(_findingGrid, "Level", nameof(LibraryReviewFinding.Level), 90);
            Column(_findingGrid, "Key", nameof(LibraryReviewFinding.Key), 180);
            Column(_findingGrid, "Finding", nameof(LibraryReviewFinding.Message), 300);
            Column(_findingGrid, "Boundary", nameof(LibraryReviewFinding.Boundary), 420);
            AddTab("Overview", _details);
            AddTab("Quantities", WithNote(_quantityGrid, "SI values and declared min/nominal/max only. This table is not a simulated result or a complete stateful-model inventory."));
            AddTab("Terminals", WithNote(_pinGrid, "These are the supported template's named terminals. Display order is not a manufacturer package pin map."));
            AddTab("Geometry", WithNote(_geometryGrid, "Nominal geometry only. Actual board seating and collision checks remain in the placement transaction."));
            AddTab("Evidence", WithNote(_evidenceGrid, "Source assertions remain independent. This view never downloads documents or authenticates a manufacturer."));
            AddTab("Review", WithNote(_findingGrid, "Consistency findings are not a qualification or a placement authorization."));
            AddTab("Why matched", _matchExplanation);
            AddTab("Body diagram", _geometryView);
            AddTab("Placement path", _placementGuide);
            AddTab("Model narrative", _modelNarrative);
            AutomationProperties.SetName(_inspectionTabs, "Selected component inspection tabs");
            return _inspectionTabs;
        }

        private void AddTab(string title, object content)
        {
            _inspectionTabs.Items.Add(new TabItem { Header = title, Content = content });
        }

        private static FrameworkElement WithNote(FrameworkElement content, string note)
        {
            var panel = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var hint = new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6) };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextDim");
            DockPanel.SetDock(hint, Dock.Top);
            panel.Children.Add(hint);
            panel.Children.Add(content);
            return panel;
        }

        private FrameworkElement BuildDiscoveryTools()
        {
            var panel = new StackPanel();
            var options = new WrapPanel();
            options.Children.Add(_structured);
            options.Children.Add(new Label { Content = "Sort", Target = _sort });
            foreach (var sort in Enum.GetValues<LibraryDiscoverySort>()) _sort.Items.Add(sort);
            _sort.SelectedItem = LibraryDiscoverySort.Name;
            options.Children.Add(_sort);
            options.Children.Add(_descending);
            AddAction(options, "Clear search", () => { _search.Clear(); _search.Focus(); });
            AddAction(options, "Search help", ShowSearchHelp);
            AddAction(options, "Session source checks", ShowSourceChecks);
            AddAction(options, "Coverage", () => ShowReport("Supported discovery coverage", SupportedLibraryReport.Coverage(_snapshot)));
            AddAction(options, "Local text review", () => new LibraryVisualReadabilityWindow(this) { Owner = this }.ShowDialog());
            AddAction(options, "Contrast review", () => new LibraryContrastWindow { Owner = this }.ShowDialog());
            panel.Children.Add(options);
            panel.Children.Add(BuildNavigation());
            var reports = new WrapPanel();
            AddSelectionAction(reports, "Remember for comparison", RememberComparison);
            AddSelectionAction(reports, "Compare with remembered…", CompareSelection);
            AddSelectionAction(reports, "Export selected report…", ExportSelectedReport);
            AddAction(reports, "Export visible entries…", ExportVisible);
            AddAction(reports, "Export search receipt…", ExportSearchReceipt);
            AddSelectionAction(reports, "Export current table…", ExportCurrentTable);
            AddSelectionAction(reports, "Copy stable identity", CopyIdentity);
            panel.Children.Add(reports);
            panel.Children.Add(_comparisonState);
            _structured.Checked += (s, e) => Refresh();
            _structured.Unchecked += (s, e) => Refresh();
            _sort.SelectionChanged += (s, e) => Refresh();
            _descending.Checked += (s, e) => Refresh();
            _descending.Unchecked += (s, e) => Refresh();
            _structured.ToolTip = "Optional AND terms: id:diode package:axial -name:generic. Quotes retain spaces. Plain mode searches the entire text literally.";
            AutomationProperties.SetName(_search, "Search supported component library");
            AutomationProperties.SetHelpText(_search, "Plain literal search by default. Enable Field search for named filters and exclusions.");
            AutomationProperties.SetName(_scope, "Filter component evidence or category");
            AutomationProperties.SetName(_sort, "Sort matching components");
            AutomationProperties.SetName(_grid, "Matching supported component entries");
            AutomationProperties.SetName(_details, "Selected component overview");
            return new Expander
            {
                Header = "Search options, navigation, comparisons and reports",
                IsExpanded = false,
                Content = panel,
                Margin = new Thickness(0, 4, 0, 4)
            };
        }

        private void UpdateInspection(SupportedLibraryRecord record)
        {
            _geometryView.Show(record);
            _modelNarrative.Text = record == null ? "Select a model to inspect its retained assumptions and validity declarations." : LibraryModelNarrative.Describe(record);
            _placementGuide.Text = record == null ? "Select a model to inspect its retained placement path." : new LibraryPlacementGuide(record).Describe();
            _quantityGrid.ItemsSource = record?.Quantities;
            _pinGrid.ItemsSource = record?.Pins;
            _geometryGrid.ItemsSource = record?.Dimensions;
            _evidenceGrid.ItemsSource = record?.Sources;
            _findingGrid.ItemsSource = record == null ? null : new SupportedLibraryReview(record).Findings;
            _matchExplanation.Text = record == null ? "Select a matching entry to inspect the applied search terms."
                : string.Join(Environment.NewLine, _appliedQuery.Explain(record));
            foreach (var button in _selectionActions) button.IsEnabled = record != null;
        }

        private static DataGrid InspectionGrid(string name)
        {
            var grid = new DataGrid
            {
                IsReadOnly = true,
                AutoGenerateColumns = false,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                SelectionMode = DataGridSelectionMode.Extended,
                SelectionUnit = DataGridSelectionUnit.CellOrRowHeader,
                ClipboardCopyMode = DataGridClipboardCopyMode.IncludeHeader,
                EnableRowVirtualization = true,
                EnableColumnVirtualization = true,
                Margin = new Thickness(4)
            };
            AutomationProperties.SetName(grid, name);
            return grid;
        }

        private static void Column(DataGrid grid, string title, string path, double width)
        {
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = title,
                Binding = new Binding(path) { StringFormat = path == "Minimum" || path == "Nominal" || path == "Maximum" || path == "Metres" || path == "Millimetres" ? "{0:G17}" : null },
                Width = width,
                MinWidth = 65
            });
        }

        private static TextBox ReportBox(string name)
        {
            var box = new TextBox
            {
                IsReadOnly = true,
                IsReadOnlyCaretVisible = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Margin = new Thickness(4)
            };
            AutomationProperties.SetName(box, name);
            return box;
        }

        private static Button AddAction(Panel parent, string title, Action action)
        {
            var button = new Button { Content = title, Margin = new Thickness(4), MinHeight = 30 };
            button.Click += (s, e) => action();
            parent.Children.Add(button);
            return button;
        }

        private void AddSelectionAction(Panel parent, string title, Action action)
        {
            var button = AddAction(parent, title, action);
            button.IsEnabled = false;
            _selectionActions.Add(button);
        }

        private void ShowSourceChecks()
        {
            var window = new LibrarySourceChecksWindow(_shelf) { Owner = this };
            if (window.ShowDialog() == true && window.SelectedDefinition != null)
                ReviewSource(window.SelectedDefinition);
        }

        private void RememberComparison()
        {
            _comparisonAnchor = _grid.SelectedItem as SupportedLibraryRecord;
            _comparisonState.Text = _comparisonAnchor == null ? "No comparison entry remembered."
                : "Remembered: " + _comparisonAnchor.Name + " · " + _comparisonAnchor.Key + ". No values copied.";
        }

        private void CompareSelection()
        {
            var selected = _grid.SelectedItem as SupportedLibraryRecord;
            if (selected == null) return;
            if (_comparisonAnchor == null)
            {
                _comparisonState.Text = "Remember one entry, then select a second entry to compare independently.";
                return;
            }
            var comparison = new SupportedLibraryComparison(_comparisonAnchor, selected);
            var window = new LibraryComparisonWindow(comparison) { Owner = this };
            window.ShowDialog();
        }
    }
}
