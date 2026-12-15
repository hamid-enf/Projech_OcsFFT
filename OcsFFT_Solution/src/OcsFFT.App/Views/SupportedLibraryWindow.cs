using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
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
    internal sealed class SupportedLibraryWindow : Window
    {
        private readonly DiscreteSourceShelf _shelf;
        private readonly List<Entry> _all = new List<Entry>();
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
            foreach (string scope in new[] { "All supported entries", "Generic / educational models", "Exact source identities", "Sources", "Passives", "Semiconductors" })
                _scope.Items.Add(scope);
            _scope.SelectedIndex = 0;
            scopePanel.Children.Add(_scope);
            Grid.SetColumn(scopePanel, 1);
            filters.Children.Add(scopePanel);
            Grid.SetRow(filters, 1);
            root.Children.Add(filters);

            AddColumn("Model / exact number", nameof(Entry.Name), 2);
            AddColumn("Category", nameof(Entry.Category), 1);
            AddColumn("Identity / evidence", nameof(Entry.Evidence), 1.4);
            AddColumn("Definition / package", nameof(Entry.DefinitionAndPackage), 2);
            Grid.SetRow(_grid, 2);
            root.Children.Add(_grid);
            Grid.SetRow(_details, 3);
            root.Children.Add(_details);

            var footer = new StackPanel();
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
            Loaded += (s, e) => _search.Focus();
            Reload();
            if (initial != null)
                _grid.SelectedItem = _all.FirstOrDefault(row => row.Source == null && row.Template.Definition == initial.Definition);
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
            _all.Clear();
            foreach (PartTemplate template in PartLibrary.All)
                _all.Add(new Entry(template, null));
            foreach (DiscreteShelfEntry source in _shelf.Entries)
            {
                PartTemplate template = PartLibrary.Find(new ComponentDefinitionId(source.Definition.BaseDefinition));
                if (template != null) _all.Add(new Entry(template, source.Definition));
            }
            Refresh();
        }

        private void Refresh()
        {
            string keep = (_grid.SelectedItem as Entry)?.Key;
            string query = (_search.Text ?? "").Trim();
            int scope = _scope.SelectedIndex;
            var matches = _all.Where(row => row.Matches(query) && MatchesScope(row, scope)).ToList();
            _grid.ItemsSource = matches;
            _grid.SelectedItem = matches.FirstOrDefault(row => row.Key == keep);
            _count.Text = matches.Count.ToString(CultureInfo.InvariantCulture) + " matching entries · "
                + PartLibrary.All.Length.ToString(CultureInfo.InvariantCulture) + " supported templates · "
                + _shelf.Count.ToString(CultureInfo.InvariantCulture) + " session source identities. "
                + "Reference-only catalogs are separate and are not silently converted into models.";
            DescribeSelection();
        }

        private static bool MatchesScope(Entry entry, int scope)
        {
            switch (scope)
            {
                case 1: return entry.Source == null;
                case 2: return entry.Source != null;
                case 3: return entry.Template.IsSource;
                case 4: return entry.Template.Category == PartCategory.Passives;
                case 5: return entry.Template.Category == PartCategory.Semiconductors;
                default: return true;
            }
        }

        private void DescribeSelection()
        {
            var entry = _grid.SelectedItem as Entry;
            _continue.IsEnabled = entry != null;
            _continue.Content = entry?.Source == null ? "Configure selected model…" : "Review exact identity before placement…";
            if (entry == null)
            {
                _details.Text = "Select an entry. Search never picks a substitute automatically. "
                    + "If an ordering code is absent, import and review an explicit source definition; "
                    + "a part-number spelling or a similar package does not establish electrical equivalence.";
                return;
            }
            var text = new StringBuilder();
            text.AppendLine(entry.Name);
            text.AppendLine(entry.Evidence);
            text.AppendLine("Stable supported definition: " + entry.Template.Definition.Value);
            text.AppendLine("Declared package: " + entry.Template.Footprint.PackageId);
            if (entry.Source != null)
            {
                text.AppendLine("Exact source identity: " + entry.Source.Identity);
                text.AppendLine("Source revision digest: " + entry.Source.Sha256);
                text.AppendLine("The next dialog requires explicit document / physics acknowledgement. "
                    + "An owner assertion is not manufacturer authentication or qualification.");
            }
            else if (!entry.Template.IsSource)
            {
                text.AppendLine(DiscretePartSelection.Describe(entry.Template));
            }
            else
            {
                text.AppendLine("An existing source template. Configure its retained source controls after placement; "
                    + "this entry does not introduce an exact manufacturer ordering code.");
            }
            _details.Text = text.ToString();
            _details.ScrollToHome();
        }

        private void Accept()
        {
            var entry = _grid.SelectedItem as Entry;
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
            var current = _grid.SelectedItem as Entry;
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

        private sealed class Entry
        {
            public PartTemplate Template { get; }
            public DiscreteSourceDefinition Source { get; }
            public string Key { get; }
            public string Name { get; }
            public string Category { get; }
            public string Evidence { get; }
            public string DefinitionAndPackage { get; }
            private readonly string _searchable;

            public Entry(PartTemplate template, DiscreteSourceDefinition source)
            {
                Template = template;
                Source = source;
                Key = source == null ? "template:" + template.Definition.Value : "source:" + source.Identity;
                Name = source == null ? template.TechnologyName : source.Manufacturer + " / " + source.PartNumber;
                Category = template.Category.ToString();
                Evidence = source == null ? "Generic / educational supported model" : "Exact identity · owner source assertion";
                DefinitionAndPackage = template.Definition.Value + " / " + (source?.Footprint ?? template.Footprint).PackageId;
                _searchable = Name + " " + Category + " " + template.Label + " " + DefinitionAndPackage;
            }

            public bool Matches(string query)
            {
                return query.Length == 0 || _searchable.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }
    }
}
