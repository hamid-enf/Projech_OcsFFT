using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>
    /// A single discovery surface for the actual palette and the session's exact
    /// source identities. Discovery does not authorize placement: exact entries
    /// still pass through the existing document/physics acknowledgement dialog.
    /// </summary>
    internal sealed partial class SupportedLibraryWindow : Window
    {
        private readonly DiscreteSourceShelf _shelf;
        private SupportedLibrarySnapshot _snapshot;
        private LibrarySearchQuery _appliedQuery = LibrarySearchQuery.Literal("");
        private IReadOnlyList<SupportedLibraryRecord> _visible = Array.Empty<SupportedLibraryRecord>();
        private readonly TextBox _search = new TextBox { MaxLength = 200, Margin = new Thickness(0, 4, 0, 8) };
        private readonly ComboBox _scope = new ComboBox { Margin = new Thickness(0, 4, 0, 8) };
        private readonly DataGrid _grid = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow,
            EnableRowVirtualization = true,
            EnableColumnVirtualization = true
        };
        private readonly TextBox _details = new TextBox
        {
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 8, 0, 8)
        };
        private readonly TextBlock _count = new TextBlock { TextWrapping = TextWrapping.Wrap };
        private readonly Button _continue = new Button
        {
            Content = "Configure selected model…",
            IsEnabled = false,
            MinHeight = 34,
            Margin = new Thickness(0, 4, 8, 4)
        };

        public PartTemplate SelectedTemplate { get; private set; }
        public DiscreteSourceDefinition SelectedSourceDefinition { get; private set; }

        public SupportedLibraryWindow(DiscreteSourceShelf shelf, PartTemplate initial)
        {
            _shelf = shelf ?? throw new ArgumentNullException(nameof(shelf));
            Title = "Component library · supported models and source identities";
            Width = 1120;
            Height = 800;
            MinWidth = 820;
            MinHeight = 600;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SetResourceReference(StyleProperty, "WindowStyle");

            var root = new Grid { Margin = new Thickness(16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var heading = new TextBlock
            {
                Text = "Choose a supported model or review an exact source identity. No circuit changes occur until normal placement succeeds.",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 16,
                Margin = new Thickness(0, 0, 0, 10)
            };
            root.Children.Add(heading);

            var filters = new Grid();
            filters.ColumnDefinitions.Add(new ColumnDefinition());
            filters.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
            var searchPanel = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            var searchLabel = new Label { Content = "_Search models, definition IDs, packages or exact numbers", Target = _search };
            searchPanel.Children.Add(searchLabel);
            searchPanel.Children.Add(_search);
            filters.Children.Add(searchPanel);
            var scopePanel = new StackPanel();
            scopePanel.Children.Add(new Label { Content = "_Show", Target = _scope });
            foreach (string scope in new[] { "All analog entries", "Generic / educational models", "Exact source identities", "Passives", "Semiconductors" })
                _scope.Items.Add(scope);
            _scope.SelectedIndex = 0;
            scopePanel.Children.Add(_scope);
            Grid.SetColumn(scopePanel, 1);
            filters.Children.Add(scopePanel);
            Grid.SetRow(filters, 1);
            root.Children.Add(filters);

            AddColumn("Model / exact number", nameof(SupportedLibraryRecord.Name), 2);
            AddColumn("Category", nameof(SupportedLibraryRecord.Category), 1);
            AddColumn("Identity / evidence", nameof(SupportedLibraryRecord.Evidence), 1.4);
            AddColumn("Definition / package", nameof(SupportedLibraryRecord.DefinitionAndPackage), 2);
            var catalogBody=BuildCategoryBrowser();
            Grid.SetRow(catalogBody, 2);
            root.Children.Add(catalogBody);
            var inspection = BuildInspection();
            Grid.SetRow(inspection, 3);
            root.Children.Add(inspection);

            var footer = new StackPanel();
            footer.Children.Add(BuildDiscoveryTools());
            footer.Children.Add(_count);
            var actions = new WrapPanel();
            actions.Children.Add(_continue);
            var exact = new Button { Content = "Import / review exact-number source…", Margin = new Thickness(0, 4, 8, 4) };
            actions.Children.Add(exact);
            var cancel = new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 4, 0, 4) };
            actions.Children.Add(cancel);
            footer.Children.Add(actions);
            Grid.SetRow(footer, 4);
            root.Children.Add(footer);
            Content = root;

            _search.TextChanged += (s, e) => Refresh();
            _scope.SelectionChanged += (s, e) => Refresh();
            _grid.SelectionChanged += (s, e) => DescribeSelection();
            _continue.Click += (s, e) => Accept();
            exact.Click += (s, e) => ReviewSource(null);
            InstallKeyboardCommands();
            Loaded += (s, e) => _search.Focus();
            Reload();
            if (initial != null)
                _grid.SelectedItem = _visible.FirstOrDefault(row => row.Source == null && row.Template.Definition == initial.Definition);
        }

        private void AddColumn(string heading, string property, double weight)
        {
            _grid.Columns.Add(new DataGridTextColumn
            {
                Header = heading,
                Binding = new Binding(property),
                Width = new DataGridLength(weight, DataGridLengthUnitType.Star),
                MinWidth = 120
            });
        }

        private void Reload()
        {
            _snapshot = new SupportedLibrarySnapshot(PartLibrary.All.Where(part=>!part.IsSource), _shelf);
            RebuildCategories();
            Refresh();
        }

        private void Refresh()
        {
            if (_snapshot == null) return;
            string keep = (_grid.SelectedItem as SupportedLibraryRecord)?.Key;
            LibrarySearchQuery query;
            if (_structured.IsChecked == true)
            {
                if (!LibrarySearchQuery.TryParse(_search.Text, out query, out string error))
                {
                    _visible = Array.Empty<SupportedLibraryRecord>();
                    _grid.ItemsSource = _visible;
                    _count.Text = "Search not applied: " + error;
                    _details.Text = "No stale results are presented as matching an invalid query.";
                    UpdateInspection(null);
                    _continue.IsEnabled = false;
                    return;
                }
            }
            else query = LibrarySearchQuery.Literal(_search.Text);
            _appliedQuery = query;
            var scope = SelectedDiscoveryScope;
            var sort = _sort.SelectedItem is LibraryDiscoverySort selected ? selected : LibraryDiscoverySort.Name;
            _visible = _snapshot.Search(query, scope, sort, _descending.IsChecked == true)
                .Where(row=>CategoryMatches(row)).ToList().AsReadOnly();
            _grid.ItemsSource = _visible;
            _grid.SelectedItem = _visible.FirstOrDefault(row => row.Key == keep);
            _count.Text = _visible.Count.ToString(CultureInfo.InvariantCulture) + " matching entries · "
                + _snapshot.GenericCount + " supported templates · " + _snapshot.ExactCount + " source identities. "
                + (_snapshot.Findings.Count == 0 ? "" : _snapshot.Findings.Count + " snapshot findings; see coverage. ")
                + "Reference-only records are not solver models.";
            DescribeSelection();
        }

        private void DescribeSelection()
        {
            var entry = _grid.SelectedItem as SupportedLibraryRecord;
            _continue.IsEnabled = entry != null;
            _continue.Content = entry?.Source == null ? "Configure selected model…" : "Review exact identity before placement…";
            if (entry == null)
            {
                UpdateInspection(null);
                _details.Text = "Select an entry. Search never picks a substitute automatically. "
                    + "If an ordering code is absent, import and review an explicit source definition; "
                    + "a part-number spelling or a similar package does not establish electrical equivalence.";
                return;
            }
            RecordSelection(entry);
            _details.Text = SupportedLibraryReport.Describe(entry);
            _details.ScrollToHome();
            UpdateInspection(entry);
        }

        private void Accept()
        {
            var entry = _grid.SelectedItem as SupportedLibraryRecord;
            if (entry == null) return;
            if (entry.Source != null)
            {
                ReviewSource(entry.Source);
                return;
            }
            SelectedTemplate = entry.Template;
            SelectedSourceDefinition = null;
            DialogResult = true;
        }

        private void ReviewSource(DiscreteSourceDefinition requested)
        {
            var current = _grid.SelectedItem as SupportedLibraryRecord;
            var template = current?.Template;
            DiscreteFamily family = requested?.Family ?? (template != null && !template.IsSource
                ? DiscretePartSelection.FamilyOf(template) : DiscreteFamily.Resistor);
            var picker = new DiscreteSourceShelfWindow(_shelf, family) { Owner = this };
            picker.SetResourceReference(StyleProperty, "WindowStyle");
            if (requested != null) picker.SelectIdentity(requested.Identity);
            if (picker.ShowDialog() != true || picker.SelectedDefinition == null)
            {
                // Imports may have succeeded even when placement was canceled.
                // Refresh the discovery view without adopting a circuit value.
                Reload();
                return;
            }
            var selected = picker.SelectedDefinition;
            var supported = PartLibrary.Find(new ComponentDefinitionId(selected.BaseDefinition));
            if (supported == null)
            {
                _details.Text = "The reviewed source no longer resolves to a supported template. Nothing was placed.";
                return;
            }
            SelectedTemplate = supported;
            SelectedSourceDefinition = selected;
            DialogResult = true;
        }

    }
}
