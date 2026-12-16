using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class AnalogLibraryWindow
    {
        private void InstallEvents()
        {
            Loaded += async (sender, args) => await LoadCatalog();
            Closed += (sender, args) =>
            {
                _closed = true;
                _searchDelay.Stop();
                _previewDelay.Stop();
                _preview.Clear("");
                _previewCache.Clear();
                _previewOrder.Clear();
            };
            _search.TextChanged += (sender, args) =>
            {
                _searchDelay.Stop();
                _searchDelay.Start();
                // A pending filter must not place the previously visible row.
                _place.IsEnabled = false;
                _advanced.IsEnabled = false;
            };
            _searchDelay.Tick += (sender, args) =>
            {
                _searchDelay.Stop();
                RefreshRows();
            };
            _previewDelay.Tick += (sender, args) =>
            {
                _previewDelay.Stop();
                DrawSelection();
            };
            _exactOnly.Checked += (sender, args) => RefreshRows();
            _exactOnly.Unchecked += (sender, args) => RefreshRows();
            _families.SelectedItemChanged += (sender, args) =>
            {
                if (_buildingTree)
                    return;
                var category = (_families.SelectedItem as TreeViewItem)?.Tag as Category;
                _family = category?.Family;
                _subgroup = category?.Subgroup;
                RefreshRows();
            };
            _rows.SelectionChanged += (sender, args) =>
            {
                if (!_refreshing)
                    SelectionChanged();
            };
            _rows.MouseDoubleClick += (sender, args) =>
            {
                var origin = args.OriginalSource as DependencyObject;
                if (origin == null)
                    return;
                var row = ItemsControl.ContainerFromElement(_rows, origin) as DataGridRow;
                if (row?.Item is AnalogCatalogEntry)
                {
                    Place(false);
                    args.Handled = true;
                }
            };
            _rows.PreviewKeyDown += (sender, args) =>
            {
                if (args.Key != Key.Enter)
                    return;
                Place(false);
                args.Handled = true;
            };
            _search.PreviewKeyDown += (sender, args) =>
            {
                if (args.Key != Key.Down && args.Key != Key.Enter)
                    return;
                _searchDelay.Stop();
                RefreshRows();
                if (_rows.SelectedItem != null)
                {
                    _rows.Focus();
                    _rows.ScrollIntoView(_rows.SelectedItem);
                }
                args.Handled = true;
            };
            PreviewKeyDown += (sender, args) =>
            {
                if (args.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
                {
                    _search.Focus();
                    _search.SelectAll();
                    args.Handled = true;
                }
            };
            _place.Click += (sender, args) => Place(false);
            _advanced.Click += (sender, args) => Place(true);
        }

        private async Task LoadCatalog()
        {
            try
            {
                // Capture only domain source records on the UI thread. The
                // catalog worker never creates a WPF object or touches controls.
                var sources = _shelf.Entries.Select(entry => entry.Definition).ToArray();
                var catalog = await Task.Run(() => new AnalogCatalog(sources));
                if (_closed)
                    return;
                _catalog = catalog;
                BuildFamilies();
                _search.Text = _lastSearch;
                _searchDelay.Stop();
                RefreshRows();
                if (catalog.Warnings.Count > 0)
                {
                    _status.Text += " · " + catalog.Warnings.Count
                        + " invalid imported source row(s) skipped: "
                        + string.Join(" | ", catalog.Warnings);
                    _status.ToolTip = string.Join(Environment.NewLine, catalog.Warnings);
                }
                _search.Focus();
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                if (_closed)
                    return;
                _status.Text = "Library could not load: " + ex.Message;
                _place.IsEnabled = false;
                _advanced.IsEnabled = false;
            }
        }

        private sealed class Category
        {
            internal string Family;
            internal string Subgroup;
        }

        private void BuildFamilies()
        {
            _buildingTree = true;
            try
            {
                _families.Items.Clear();
                var all = FamilyNode("All analog components (" + _catalog.Entries.Count + ")", null, null);
                _families.Items.Add(all);
                all.IsSelected = true;
                foreach (var family in _catalog.Groups)
                {
                    var node = FamilyNode(family.Name + " (" + family.Count + ")", family.Name, null);
                    node.IsExpanded = false;
                    foreach (var subgroup in family.Subgroups)
                    {
                        node.Items.Add(FamilyNode(
                            subgroup.Name + " (" + subgroup.Count + ")",
                            family.Name,
                            subgroup.Name));
                    }
                    _families.Items.Add(node);
                }
            }
            finally
            {
                _buildingTree = false;
            }
        }

        private static TreeViewItem FamilyNode(string title, string family, string subgroup)
        {
            var node = new TreeViewItem
            {
                Header = title,
                Tag = new Category { Family = family, Subgroup = subgroup },
                Margin = new Thickness(0, 3, 0, 3)
            };
            node.SetResourceReference(Control.ForegroundProperty, "Brush.Text");
            return node;
        }

        private void RefreshRows()
        {
            if (_catalog == null || _closed)
                return;
            _searchDelay.Stop();
            var keep = (_rows.SelectedItem as AnalogCatalogEntry)?.Key ?? _lastKey;
            var matches = _catalog.Search(_search.Text, _family, _subgroup, _exactOnly.IsChecked == true);
            _refreshing = true;
            try
            {
                _rows.ItemsSource = matches;
                _rows.SelectedItem = matches.FirstOrDefault(entry => entry.Key == keep) ?? matches.FirstOrDefault();
            }
            finally
            {
                _refreshing = false;
            }
            _totals.Text = matches.Count + " matches · "
                + _catalog.NativeCount + " discrete models · "
                + _catalog.PhysicalCount + " retained analog constructions · "
                + _catalog.ExactCount + " exact source identities";
            _status.Text = matches.Count == 0
                ? "No match. Shorten the search or select All analog components. No substitute will be placed."
                : "Select a component, then double-click or choose Place component. Defaults are already loaded.";
            SelectionChanged();
        }

        private void SelectionChanged()
        {
            _previewDelay.Stop();
            var entry = _rows.SelectedItem as AnalogCatalogEntry;
            _place.IsEnabled = entry != null;
            _advanced.IsEnabled = entry != null;
            if (entry == null)
            {
                _title.Text = "No component selected";
                _summary.Text = "";
                _evidence.Text = "";
                _pins.Text = "";
                _placement.Text = "";
                _quantities.ItemsSource = null;
                _preview.Clear("Select a component to see its existing package model.");
                _previewKey = null;
                return;
            }
            _title.Text = entry.Name;
            _summary.Text = entry.Defaults + "\n" + entry.Package + "\n" + entry.DimensionsText;
            _evidence.Text = entry.Evidence;
            _pins.Text = "Pins: " + string.Join(" · ", entry.PinNames);
            var guide = AnalogCatalogGuide.For(entry);
            _placement.Text = guide.FirstConnection + "\n" + entry.PlacementHint;
            _placement.ToolTip = guide.Purpose + "\n\n" + guide.DefaultMeaning + "\n\n" + guide.Caution;
            _quantities.ItemsSource = entry.Quantities;
            if (_previewKey != entry.Key)
            {
                // Do not show an old component while the next mesh is pending.
                _preview.Clear("Loading selected package…");
                _previewDelay.Start();
            }
        }

        private void DrawSelection()
        {
            var entry = _rows.SelectedItem as AnalogCatalogEntry;
            if (entry == null || _closed)
                return;
            try
            {
                if (!_previewCache.TryGetValue(entry.Key, out var body))
                {
                    body = LabScene3D.LibraryPreview(entry);
                    if (body.CanFreeze)
                    {
                        body.Freeze();
                        if (_previewCache.Count >= 8)
                            _previewCache.Remove(_previewOrder.Dequeue());
                        _previewCache.Add(entry.Key, body);
                        _previewOrder.Enqueue(entry.Key);
                    }
                }
                Rect3D bounds = body.Bounds;
                if (bounds.IsEmpty)
                    throw new InvalidOperationException("The selected package builder returned no visible geometry.");
                double span = Math.Max(bounds.SizeX, Math.Max(bounds.SizeY, bounds.SizeZ));
                _preview.SetAssembly(body, Math.Max(.004, span), "Existing package model · initial state, not a running circuit");
                _previewKey = entry.Key;
            }
            catch (Exception ex)
            {
                // A single malformed package must not take down the whole library
                // dispatcher. Keep the error visible and leave every other family
                // searchable; the production-scene acceptance runner records the
                // corresponding package as a failed contract.
                _preview.Clear("Package preview unavailable: " + ex.GetType().Name + ": " + ex.Message);
                _previewKey = null;
                _status.Text = "Preview failed for " + entry.Name + " (" + ex.GetType().Name + "). "
                    + ex.Message + " No circuit or placement was changed.";
            }
        }

        private void Place(bool edit)
        {
            if (_searchDelay.IsEnabled)
            {
                _searchDelay.Stop();
                RefreshRows();
                return;
            }
            var entry = _rows.SelectedItem as AnalogCatalogEntry;
            if (entry == null)
                return;
            SelectedEntry = entry;
            EditBeforePlacement = edit;
            _lastKey = entry.Key;
            _lastSearch = _search.Text;
            DialogResult = true;
        }
    }
}
