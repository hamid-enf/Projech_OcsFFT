using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class SupportedLibraryWindow
    {
        private void InstallKeyboardCommands()
        {
            var search = new RoutedCommand();
            search.InputGestures.Add(new KeyGesture(Key.F, ModifierKeys.Control));
            CommandBindings.Add(new CommandBinding(search, (s, e) =>
            {
                _search.Focus();
                _search.SelectAll();
                e.Handled = true;
            }));
            var help = new RoutedCommand();
            help.InputGestures.Add(new KeyGesture(Key.F1));
            CommandBindings.Add(new CommandBinding(help, (s, e) =>
            {
                ShowSearchHelp();
                e.Handled = true;
            }));
            // No global Enter shortcut: pressing Enter while searching or reading
            // a table must never unexpectedly place a component.
        }

        private void ExportSelectedReport()
        {
            var selected = _grid.SelectedItem as SupportedLibraryRecord;
            if (selected == null) return;
            SaveReport(this, "Export supported model discovery report", "supported-model-report.txt",
                SupportedLibraryReport.Describe(selected) + Environment.NewLine + new SupportedLibraryReview(selected).Describe()
                    + Environment.NewLine + new LibraryPlacementGuide(selected).Describe()
                    + Environment.NewLine + LibraryModelNarrative.Describe(selected), false);
        }

        private void ExportVisible()
        {
            if (_visible.Count == 0)
            {
                _comparisonState.Text = "No matching entries to export. Clear or correct the search first.";
                return;
            }
            SaveReport(this, "Export currently matching entries", "supported-library-matches.csv",
                SupportedLibraryReport.CatalogCsv(_visible), true);
        }

        private void ExportCurrentTable()
        {
            var selected = _grid.SelectedItem as SupportedLibraryRecord;
            if (selected == null) return;
            string csv;
            string name;
            switch (_inspectionTabs.SelectedIndex)
            {
                case 1:
                    csv = SupportedLibraryReport.QuantitiesCsv(selected);
                    name = "supported-model-quantities.csv";
                    break;
                case 2:
                    csv = SupportedLibraryReport.PinsCsv(selected);
                    name = "supported-model-terminals.csv";
                    break;
                case 3:
                    csv = SupportedLibraryReport.GeometryCsv(selected);
                    name = "supported-model-geometry.csv";
                    break;
                case 4:
                    csv = SupportedLibraryReport.EvidenceCsv(selected);
                    name = "supported-model-evidence.csv";
                    break;
                case 5:
                    csv = SupportedLibraryReport.ReviewCsv(new SupportedLibraryReview(selected));
                    name = "supported-model-review-findings.csv";
                    break;
                default:
                    ExportSelectedReport();
                    return;
            }
            SaveReport(this, "Export selected inspection table", name, csv, true);
        }

        private void ExportSearchReceipt()
        {
            if (_snapshot == null) return;
            // Never export the last valid query as if it were the currently typed invalid query.
            if (_structured.IsChecked == true && !LibrarySearchQuery.TryParse(_search.Text, out _, out string error))
            {
                _comparisonState.Text = "Search receipt refused: " + error;
                return;
            }
            var scope = _scope.SelectedIndex < 0 ? LibraryDiscoveryScope.All : (LibraryDiscoveryScope)_scope.SelectedIndex;
            var sort = _sort.SelectedItem is LibraryDiscoverySort selected ? selected : LibraryDiscoverySort.Name;
            string report = SupportedLibraryReport.SearchReceipt(_snapshot, _appliedQuery, scope, sort, _descending.IsChecked == true);
            SaveReport(this, "Export applied search receipt", "supported-library-search.txt", report, false);
        }

        private void CopyIdentity()
        {
            var selected = _grid.SelectedItem as SupportedLibraryRecord;
            if (selected == null) return;
            try
            {
                Clipboard.SetText(selected.Key);
                _comparisonState.Text = "Copied stable discovery key. No circuit or clipboard model data was imported.";
            }
            catch (System.Runtime.InteropServices.COMException ex)
            {
                _comparisonState.Text = "Clipboard is unavailable: " + ex.Message;
            }
        }

        internal static void SaveReport(Window owner, string title, string fileName, string content, bool csv)
        {
            var dialog = new SaveFileDialog
            {
                Title = title,
                FileName = fileName,
                Filter = csv ? "CSV table (*.csv)|*.csv" : "Text report (*.txt)|*.txt",
                AddExtension = true,
                OverwritePrompt = true
            };
            if (dialog.ShowDialog(owner) != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, content, new UTF8Encoding(true));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                MessageBox.Show(owner, "Report could not be saved: " + ex.Message,
                    "Discovery report export", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ShowSearchHelp()
        {
            ShowReport("Supported component discovery · search and keyboard help", string.Join(Environment.NewLine,
                "PLAIN SEARCH (default)",
                "The entire search box is one literal case-insensitive substring. Colons and minus signs have no special meaning.",
                "Searches model name, supported definition, category, package, terminal names and exact imported identity.",
                "",
                "FIELD SEARCH (optional checkbox)",
                "Whitespace separates terms. Every term must match (AND). Prefix a term with minus to exclude it.",
                "Quotes retain spaces. Inside quotes, a backslash escapes a quote or another backslash.",
                "Known fields: name, id, package, category, manufacturer, number, evidence, pins, any.",
                "Examples:",
                "id:diode -name:led",
                "package:axial category:passives",
                "name:\"metal film\"",
                "manufacturer:\"Example Manufacturer\" number:EXACT-CODE",
                "pins:anode",
                "An invalid query clears the matching table instead of leaving stale entries presented as current matches.",
                "",
                "IDENTITY AND PLACEMENT",
                "A search match is not an electrical-equivalence decision. Exact source identities still require explicit review.",
                "Missing part numbers are not synthesized. Generic model names never become manufacturer codes.",
                "Reference-only catalogs remain under Advanced workbenches, references and evidence in the main library panel.",
                "Selecting a model does not change the graph. Configure/Place continues through existing transactional insertion checks.",
                "Cancel closes discovery without placing a part. Explicit imports into the session source shelf can remain available after canceling review.",
                "",
                "COMPARISON",
                "Remember one entry, select another, then Compare. Each side retains its own units, source and geometry.",
                "Missing fields are not treated as zeros. No coefficients or packages are copied by comparison.",
                "Equal declarations do not establish interchangeability, toleranced fit or manufacturer qualification.",
                "",
                "KEYBOARD",
                "Ctrl+F focuses and selects the search text. F1 opens this help. Tab traverses normal controls.",
                "Use arrow keys to select a grid entry and Ctrl+C to copy selected inspection cells with headers.",
                "Enter is not bound globally to placement. Activate the explicit configure/review button intentionally.",
                "",
                "EXPORTS",
                "Visible export contains only matching discovery rows, not a complete manufacturer catalog.",
                "Current-table export uses the selected quantities, terminals, geometry or evidence tab; other tabs export a text report.",
                "Numbers use invariant SI units in exports. CSV text is quoted and spreadsheet formula prefixes are neutralized.",
                "Exports do not authenticate source documents, run the solver or change the project."));
        }

        private void ShowReport(string title, string report)
        {
            var window = new Window
            {
                Owner = this,
                Title = title,
                Width = 960,
                Height = 720,
                MinWidth = 650,
                MinHeight = 450,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            window.SetResourceReference(StyleProperty, "WindowStyle");
            var panel = new DockPanel { Margin = new Thickness(12) };
            var actions = new WrapPanel();
            AddAction(actions, "Export report…", () => SaveReport(window, title, "supported-library-review.txt", report, false));
            var close = new Button { Content = "Close", IsCancel = true, Margin = new Thickness(4) };
            actions.Children.Add(close);
            close.Click += (s, e) => window.Close();
            DockPanel.SetDock(actions, Dock.Bottom);
            panel.Children.Add(actions);
            var text = ReportBox(title);
            text.Text = report;
            panel.Children.Add(text);
            window.Content = panel;
            window.ShowDialog();
        }
    }
}
