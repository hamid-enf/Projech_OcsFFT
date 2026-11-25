// =====================================================================
// ENF OcsFFT — App / Views / PartsVaultWindow.xaml.cs
// ---------------------------------------------------------------------
// Professional Electronics Component Warehouse & Inventory Instrument.
// Integrates CRUD, live engineering SI filtering, quick +/- bench stock
// adjustments, IEC 60062 resistor band / SMD preview, BOM checker &
// atomic deduction, CSV import/export, and JSON auto-persistence.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Inventory;

namespace Enf.OcsFFT.App.Views
{
    public partial class PartsVaultWindow : Window
    {
        private sealed class PartRowVm
        {
            public string Id { get; set; }
            public string Sku { get; set; }
            public string CategoryBadge { get; set; }
            public Brush CategoryBg { get; set; }
            public Brush CategoryFg { get; set; }
            public string DisplayTitle { get; set; }
            public string ValueText { get; set; }
            public string CompactSpecs { get; set; }
            public string Package { get; set; }
            public string Location { get; set; }
            public int Quantity { get; set; }
            public int MinStock { get; set; }
            public Brush HealthBg { get; set; }
            public Brush HealthFg { get; set; }
            public InventoryPartItem Source { get; set; }
        }

        private sealed class BomRowVm
        {
            public string RequestedQuery { get; set; }
            public int RequestedQty { get; set; }
            public string MatchedLabel { get; set; }
            public int AvailableQty { get; set; }
            public string StatusText { get; set; }
            public Brush StatusFg { get; set; }
        }

        private sealed class LedgerRowVm
        {
            public string TimestampShort { get; set; }
            public string Sku { get; set; }
            public string Kind { get; set; }
            public string DeltaText { get; set; }
            public Brush DeltaFg { get; set; }
            public int NewQuantity { get; set; }
            public string Reason { get; set; }
        }

        private readonly PartsVaultStore _store = new PartsVaultStore();
        private readonly string _vaultPath;
        private PartCategory? _activeCategoryFilter;
        private string _editingPartId;
        private bool _suppressEditorEvents;
        private string _lastCheckedBom;

        public PartsVaultWindow()
        {
            InitializeComponent();
            _vaultPath = AppPaths.PartsVaultFile();
            VaultFileLabel.Text = _vaultPath;

            PopulateCategoryCombo();
            LoadOrInitializeVault();
            BeginNewDraft(PartCategory.Resistor);
            RefreshAllViews();
        }

        private void PopulateCategoryCombo()
        {
            _suppressEditorEvents = true;
            CategoryCombo.Items.Clear();
            IReadOnlyList<CategorySpecProfile> profiles = EngineeringValueParser.AllProfiles;
            for (int i = 0; i < profiles.Count; i++)
            {
                var item = new ComboBoxItem
                {
                    Content = profiles[i].DisplayName,
                    Tag = profiles[i].Category,
                };
                CategoryCombo.Items.Add(item);
            }
            CategoryCombo.SelectedIndex = 0;
            _suppressEditorEvents = false;
        }

        private void LoadOrInitializeVault()
        {
            try
            {
                if (_store.LoadFromFile(_vaultPath))
                {
                    StatusText.Text = "Loaded " + _store.PartCount + " SKUs from local Parts Vault.";
                    return;
                }
            }
            catch (Exception ex)
            {
                StatusText.Text = "Could not load vault file (" + ex.Message + "); starting fresh.";
            }

            // First launch: seed realistic starter electronics lab kit so user immediately has useful inventory
            int added = _store.SeedStarterLabKit(true);
            if (added > 0)
            {
                PersistQuietly();
                StatusText.Text = "Initialized new Parts Vault with " + added + " starter electronics SKUs.";
            }
        }

        private void PersistQuietly()
        {
            try
            {
                _store.SaveToFile(_vaultPath);
            }
            catch (Exception ex)
            {
                StatusText.Text = "Auto-save failed: " + ex.Message;
            }
        }

        private void RefreshAllViews()
        {
            RefreshGrid();
            RefreshSummaryAndChart();
            RefreshLedger();
            UndoDeleteBtn.IsEnabled = _store.CanUndoDelete;
        }

        private void RefreshGrid()
        {
            VaultSortField sortBy = VaultSortField.Sku;
            var selSort = SortCombo.SelectedItem as ComboBoxItem;
            if (selSort != null && selSort.Tag != null)
            {
                Enum.TryParse(selSort.Tag.ToString(), true, out sortBy);
            }
            bool desc = sortBy == VaultSortField.UpdatedUtc;

            List<InventoryPartItem> items = _store.Query(
                SearchBox.Text,
                _activeCategoryFilter,
                LowStockOnlyCheck.IsChecked == true,
                sortBy,
                desc);

            var rows = new List<PartRowVm>(items.Count);
            Brush okBg = MakeTintBrush(Color.FromRgb(95, 191, 135), 34);
            Brush okFg = MakeSolidBrush(Color.FromRgb(95, 191, 135));
            Brush lowBg = MakeTintBrush(Color.FromRgb(240, 180, 88), 40);
            Brush lowFg = MakeSolidBrush(Color.FromRgb(240, 180, 88));
            Brush outBg = MakeTintBrush(Color.FromRgb(224, 108, 108), 42);
            Brush outFg = MakeSolidBrush(Color.FromRgb(224, 108, 108));

            for (int i = 0; i < items.Count; i++)
            {
                InventoryPartItem p = items[i];
                CategorySpecProfile prof = EngineeringValueParser.GetProfile(p.Category);
                string title = string.IsNullOrWhiteSpace(p.PartNumber) || string.Equals(p.Name, p.PartNumber, StringComparison.OrdinalIgnoreCase)
                    ? p.Name
                    : p.Name + " (" + p.PartNumber + ")";

                var specs = new List<string>(3);
                if (!string.IsNullOrWhiteSpace(p.Tolerance)) specs.Add(p.Tolerance);
                if (!string.IsNullOrWhiteSpace(p.PowerOrVoltageRating)) specs.Add(p.PowerOrVoltageRating);
                if (!string.IsNullOrWhiteSpace(p.SecondarySpec)) specs.Add(p.SecondarySpec);

                Brush hBg = okBg;
                Brush hFg = okFg;
                if (p.Health == StockHealth.OutOfStock) { hBg = outBg; hFg = outFg; }
                else if (p.Health == StockHealth.LowStock) { hBg = lowBg; hFg = lowFg; }

                Color catColor = ParseHexColor(prof.AccentHex, Color.FromRgb(63, 140, 255));
                rows.Add(new PartRowVm
                {
                    Id = p.Id,
                    Sku = p.Sku,
                    CategoryBadge = prof.ShortBadge,
                    CategoryBg = MakeTintBrush(catColor, 34),
                    CategoryFg = MakeSolidBrush(catColor),
                    DisplayTitle = title,
                    ValueText = p.ValueText,
                    CompactSpecs = string.Join(" · ", specs),
                    Package = p.Package,
                    Location = p.Location,
                    Quantity = p.Quantity,
                    MinStock = p.MinStock,
                    HealthBg = hBg,
                    HealthFg = hFg,
                    Source = p,
                });
            }

            PartsGrid.ItemsSource = rows;
            if (!string.IsNullOrEmpty(_editingPartId))
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    if (string.Equals(rows[i].Id, _editingPartId, StringComparison.OrdinalIgnoreCase))
                    {
                        PartsGrid.SelectedIndex = i;
                        break;
                    }
                }
            }
        }

        private void RefreshSummaryAndChart()
        {
            VaultSummary s = _store.GetSummary();
            KpiSkusText.Text = s.TotalSkus.ToString(CultureInfo.InvariantCulture);
            KpiUnitsText.Text = s.TotalUnits.ToString("N0", CultureInfo.InvariantCulture);
            KpiLowText.Text = s.LowStockCount.ToString(CultureInfo.InvariantCulture);
            KpiOutText.Text = s.OutOfStockCount.ToString(CultureInfo.InvariantCulture);
            KpiValueText.Text = "$" + s.TotalEstimatedValue.ToString("N2", CultureInfo.InvariantCulture);
            CategoryChart.SetSummary(s);

            ChipAll.Content = "All (" + s.TotalSkus + ")";
            ChipRes.Content = "Resistors (" + CountCat(s, PartCategory.Resistor) + ")";
            ChipCap.Content = "Capacitors (" + CountCat(s, PartCategory.Capacitor) + ")";
            ChipInd.Content = "Inductors (" + CountCat(s, PartCategory.Inductor) + ")";
            ChipSemi.Content = "Diodes & FETs (" + CountCat(s, PartCategory.Semiconductor) + ")";
            ChipIc.Content = "ICs & MCUs (" + CountCat(s, PartCategory.IcAndMcu) + ")";
            ChipConn.Content = "Conn & XTAL (" + CountCat(s, PartCategory.ConnectorAndMech) + ")";
            ChipMod.Content = "Modules (" + CountCat(s, PartCategory.ModuleAndSensor) + ")";
            ChipOther.Content = "Other (" + CountCat(s, PartCategory.Other) + ")";
        }

        private static int CountCat(VaultSummary s, PartCategory cat)
        {
            int c;
            return s.SkuCountByCategory.TryGetValue(cat, out c) ? c : 0;
        }

        private void RefreshLedger()
        {
            List<InventoryMovement> list = _store.GetRecentMovements(180);
            var rows = new List<LedgerRowVm>(list.Count);
            Brush posFg = MakeSolidBrush(Color.FromRgb(95, 191, 135));
            Brush negFg = MakeSolidBrush(Color.FromRgb(224, 108, 108));
            Brush neutFg = MakeSolidBrush(Color.FromRgb(154, 157, 168));
            for (int i = 0; i < list.Count; i++)
            {
                InventoryMovement m = list[i];
                string ts = m.TimestampUtc ?? string.Empty;
                if (ts.Length >= 19) ts = ts.Substring(0, 10) + " " + ts.Substring(11, 8);
                string delta = m.Delta > 0 ? ("+" + m.Delta.ToString(CultureInfo.InvariantCulture)) : m.Delta.ToString(CultureInfo.InvariantCulture);
                rows.Add(new LedgerRowVm
                {
                    TimestampShort = ts,
                    Sku = m.Sku,
                    Kind = m.Kind.ToString(),
                    DeltaText = delta,
                    DeltaFg = m.Delta > 0 ? posFg : (m.Delta < 0 ? negFg : neutFg),
                    NewQuantity = m.NewQuantity,
                    Reason = m.Reason,
                });
            }
            LedgerGrid.ItemsSource = rows;
        }

        private void OnFilterChanged(object sender, EventArgs e)
        {
            if (!IsLoaded) return;
            RefreshGrid();
        }

        private void OnCategoryChipChecked(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded) return;
            var rb = sender as RadioButton;
            if (rb == null || rb.Tag == null) return;
            string tag = rb.Tag.ToString();
            if (tag == "ALL")
            {
                _activeCategoryFilter = null;
            }
            else
            {
                PartCategory cat;
                if (Enum.TryParse(tag, true, out cat)) _activeCategoryFilter = cat;
            }
            RefreshGrid();
        }

        private void OnGridSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var row = PartsGrid.SelectedItem as PartRowVm;
            if (row == null || row.Source == null) return;
            LoadPartIntoEditor(row.Source);
        }

        private void LoadPartIntoEditor(InventoryPartItem p)
        {
            _suppressEditorEvents = true;
            _editingPartId = p.Id;
            SelectedIdLabel.Text = p.Id + " · " + p.Sku;
            SavePartBtn.Content = "Save Changes";
            DeletePartBtn.IsEnabled = true;

            SelectEditorCategory(p.Category);
            ApplyCategoryProfileToLabels(p.Category);

            SkuBox.Text = p.Sku;
            NameBox.Text = p.Name;
            MpnBox.Text = p.PartNumber;
            MfgBox.Text = p.Manufacturer;
            ValueBox.Text = p.ValueText;
            ToleranceBox.Text = p.Tolerance;
            RatingBox.Text = p.PowerOrVoltageRating;
            SecondaryBox.Text = p.SecondarySpec;
            PackageCombo.Text = p.Package;
            LocationBox.Text = p.Location;
            QtyBox.Text = p.Quantity.ToString(CultureInfo.InvariantCulture);
            MinStockBox.Text = p.MinStock.ToString(CultureInfo.InvariantCulture);
            PriceBox.Text = p.UnitPrice.ToString("0.###", CultureInfo.InvariantCulture);
            NotesBox.Text = p.Notes;

            _suppressEditorEvents = false;
            UpdatePreviewFromEditor();
        }

        private void BeginNewDraft(PartCategory defaultCategory)
        {
            _suppressEditorEvents = true;
            _editingPartId = null;
            SelectedIdLabel.Text = "New Draft";
            SavePartBtn.Content = "Create Part";
            DeletePartBtn.IsEnabled = false;
            PartsGrid.SelectedItem = null;

            SelectEditorCategory(defaultCategory);
            ApplyCategoryProfileToLabels(defaultCategory);

            SkuBox.Text = string.Empty;
            NameBox.Text = string.Empty;
            MpnBox.Text = string.Empty;
            MfgBox.Text = string.Empty;
            ValueBox.Text = string.Empty;
            ToleranceBox.Text = defaultCategory == PartCategory.Resistor ? "±1%" : string.Empty;
            RatingBox.Text = string.Empty;
            SecondaryBox.Text = string.Empty;
            PackageCombo.Text = string.Empty;
            LocationBox.Text = string.Empty;
            QtyBox.Text = "10";
            MinStockBox.Text = "5";
            PriceBox.Text = "0.00";
            NotesBox.Text = string.Empty;

            _suppressEditorEvents = false;
            UpdatePreviewFromEditor();
        }

        private void SelectEditorCategory(PartCategory category)
        {
            for (int i = 0; i < CategoryCombo.Items.Count; i++)
            {
                var item = CategoryCombo.Items[i] as ComboBoxItem;
                if (item != null && item.Tag is PartCategory && (PartCategory)item.Tag == category)
                {
                    CategoryCombo.SelectedIndex = i;
                    return;
                }
            }
        }

        private PartCategory GetEditorCategory()
        {
            var item = CategoryCombo.SelectedItem as ComboBoxItem;
            if (item != null && item.Tag is PartCategory) return (PartCategory)item.Tag;
            return PartCategory.Other;
        }

        private void ApplyCategoryProfileToLabels(PartCategory category)
        {
            CategorySpecProfile prof = EngineeringValueParser.GetProfile(category);
            ValueFieldLabel.Text = prof.ValueLabel;
            ToleranceFieldLabel.Text = prof.ToleranceLabel;
            RatingFieldLabel.Text = prof.RatingLabel;
            SecondaryFieldLabel.Text = prof.SecondaryLabel;

            string currentPkg = PackageCombo.Text;
            PackageCombo.Items.Clear();
            if (prof.SuggestedPackages != null)
            {
                for (int i = 0; i < prof.SuggestedPackages.Length; i++)
                {
                    PackageCombo.Items.Add(prof.SuggestedPackages[i]);
                }
            }
            PackageCombo.Text = currentPkg;
            FiveBandCheck.IsEnabled = category == PartCategory.Resistor;
        }

        private InventoryPartItem BuildItemFromEditor()
        {
            int qty = 0;
            int.TryParse(QtyBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out qty);
            int minStock = 0;
            int.TryParse(MinStockBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out minStock);
            double price = 0;
            double.TryParse(PriceBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out price);

            string valText = ValueBox.Text.Trim();
            return new InventoryPartItem
            {
                Id = _editingPartId,
                Sku = SkuBox.Text.Trim(),
                Name = NameBox.Text.Trim(),
                Category = GetEditorCategory(),
                PartNumber = MpnBox.Text.Trim(),
                Manufacturer = MfgBox.Text.Trim(),
                ValueText = valText,
                NormalizedValue = EngineeringValueParser.TryParseEngineeringValue(valText),
                Tolerance = ToleranceBox.Text.Trim(),
                PowerOrVoltageRating = RatingBox.Text.Trim(),
                SecondarySpec = SecondaryBox.Text.Trim(),
                Package = PackageCombo.Text.Trim(),
                Location = LocationBox.Text.Trim(),
                Quantity = Math.Max(0, qty),
                MinStock = Math.Max(0, minStock),
                UnitPrice = Math.Max(0, price),
                Notes = NotesBox.Text.Trim(),
            };
        }

        private void OnEditorCategoryChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressEditorEvents) return;
            PartCategory cat = GetEditorCategory();
            ApplyCategoryProfileToLabels(cat);
            UpdatePreviewFromEditor();
        }

        private void OnEditorFieldChanged(object sender, EventArgs e)
        {
            if (_suppressEditorEvents) return;
            UpdatePreviewFromEditor();
        }

        private void UpdatePreviewFromEditor()
        {
            InventoryPartItem draft = BuildItemFromEditor();
            PartPreview.SetPart(draft, FiveBandCheck.IsChecked == true);
        }

        private void OnNewPart(object sender, RoutedEventArgs e)
        {
            BeginNewDraft(_activeCategoryFilter ?? GetEditorCategory());
            NameBox.Focus();
            StatusText.Text = "Ready to add a new component SKU.";
        }

        private void OnSavePart(object sender, RoutedEventArgs e)
        {
            InventoryPartItem draft = BuildItemFromEditor();
            if (string.IsNullOrWhiteSpace(draft.Name) && string.IsNullOrWhiteSpace(draft.PartNumber) && string.IsNullOrWhiteSpace(draft.ValueText))
            {
                MessageBox.Show(this, "Enter at least a Part Name, MPN, or Value.", "Parts Vault", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (string.IsNullOrWhiteSpace(draft.Name))
            {
                draft.Name = string.IsNullOrWhiteSpace(draft.ValueText) ? draft.PartNumber : (draft.ValueText + " " + EngineeringValueParser.GetProfile(draft.Category).ShortBadge);
            }

            if (string.IsNullOrEmpty(_editingPartId))
            {
                InventoryPartItem created = _store.AddPart(draft, "Added via Parts Vault");
                PersistQuietly();
                RefreshAllViews();
                LoadPartIntoEditor(created);
                StatusText.Text = "Created SKU " + created.Sku + " (" + created.Name + ").";
            }
            else
            {
                if (_store.UpdatePart(draft, "Updated specs in editor"))
                {
                    PersistQuietly();
                    RefreshAllViews();
                    InventoryPartItem latest = _store.GetById(_editingPartId);
                    if (latest != null) LoadPartIntoEditor(latest);
                    StatusText.Text = "Updated " + draft.Sku + ".";
                }
            }
        }

        private void OnAddAsNewPart(object sender, RoutedEventArgs e)
        {
            _editingPartId = null;
            SkuBox.Text = string.Empty;
            OnSavePart(sender, e);
        }

        private void OnDuplicatePart(object sender, RoutedEventArgs e)
        {
            _editingPartId = null;
            SkuBox.Text = string.Empty;
            SelectedIdLabel.Text = "Duplicated Draft (unsaved)";
            SavePartBtn.Content = "Create Part";
            DeletePartBtn.IsEnabled = false;
            StatusText.Text = "Duplicated fields into a new draft — edit and click Create Part.";
        }

        private void OnDeletePart(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_editingPartId)) return;
            InventoryPartItem cur = _store.GetById(_editingPartId);
            if (cur == null) return;

            MessageBoxResult res = MessageBox.Show(
                this,
                "Delete '" + cur.Name + "' (" + cur.Sku + ") from Parts Vault?\nYou can restore it immediately with Undo Delete.",
                "Confirm Delete",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (res != MessageBoxResult.Yes) return;

            if (_store.DeletePart(cur.Id, "Deleted by user"))
            {
                PersistQuietly();
                BeginNewDraft(cur.Category);
                RefreshAllViews();
                StatusText.Text = "Deleted " + cur.Sku + ". Click 'Undo Delete' to restore.";
            }
        }

        private void OnUndoDelete(object sender, RoutedEventArgs e)
        {
            InventoryPartItem restored = _store.UndoLastDelete();
            if (restored != null)
            {
                PersistQuietly();
                RefreshAllViews();
                LoadPartIntoEditor(restored);
                StatusText.Text = "Restored " + restored.Sku + " (" + restored.Name + ").";
            }
        }

        private void OnQuickAdjustClick(object sender, RoutedEventArgs e)
        {
            var btn = sender as Button;
            if (btn == null || btn.Tag == null) return;
            int delta;
            if (!int.TryParse(btn.Tag.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out delta)) return;

            if (string.IsNullOrEmpty(_editingPartId))
            {
                int cur = 0;
                int.TryParse(QtyBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out cur);
                QtyBox.Text = Math.Max(0, cur + delta).ToString(CultureInfo.InvariantCulture);
                return;
            }

            if (_store.AdjustStock(_editingPartId, delta, AdjustReasonBox.Text))
            {
                PersistQuietly();
                InventoryPartItem latest = _store.GetById(_editingPartId);
                RefreshAllViews();
                if (latest != null) LoadPartIntoEditor(latest);
                StatusText.Text = "Adjusted " + (latest != null ? latest.Sku : "") + " by " + (delta > 0 ? "+" + delta : delta.ToString(CultureInfo.InvariantCulture)) + ".";
            }
        }

        private void OnRowQuickDecrement(object sender, RoutedEventArgs e)
        {
            QuickAdjustFromRow(sender as Button, -1);
        }

        private void OnRowQuickIncrement(object sender, RoutedEventArgs e)
        {
            QuickAdjustFromRow(sender as Button, 1);
        }

        private void QuickAdjustFromRow(Button btn, int delta)
        {
            if (btn == null || btn.Tag == null) return;
            string id = btn.Tag.ToString();
            if (_store.AdjustStock(id, delta, delta > 0 ? "Quick +1 restock" : "Quick -1 bench consume"))
            {
                PersistQuietly();
                RefreshAllViews();
                if (string.Equals(_editingPartId, id, StringComparison.OrdinalIgnoreCase))
                {
                    InventoryPartItem latest = _store.GetById(id);
                    if (latest != null) LoadPartIntoEditor(latest);
                }
            }
        }

        private void OnCheckBom(object sender, RoutedEventArgs e)
        {
            _lastCheckedBom = BomInputBox.Text;
            BomCheckReport report = _store.CheckBom(_lastCheckedBom);
            var rows = new List<BomRowVm>(report.Lines.Count);
            Brush okFg = MakeSolidBrush(Color.FromRgb(95, 191, 135));
            Brush shortFg = MakeSolidBrush(Color.FromRgb(240, 180, 88));
            Brush missFg = MakeSolidBrush(Color.FromRgb(224, 108, 108));
            for (int i = 0; i < report.Lines.Count; i++)
            {
                BomLineStatus line = report.Lines[i];
                Brush sFg = line.MatchedPart == null ? missFg : (line.IsAvailable ? okFg : shortFg);
                rows.Add(new BomRowVm
                {
                    RequestedQuery = line.RequestedQuery,
                    RequestedQty = line.RequestedQty,
                    MatchedLabel = line.MatchedPart != null ? (line.MatchedPart.Sku + " · " + line.MatchedPart.Name) : "—",
                    AvailableQty = line.AvailableQty,
                    StatusText = line.StatusText,
                    StatusFg = sFg,
                });
            }
            BomGrid.ItemsSource = rows;
            DeductBomBtn.IsEnabled = report.AllSatisfied;
            BomSummaryLabel.Text = report.AllSatisfied
                ? ("All " + report.MatchedCount + " BOM lines ready in stock!")
                : ("Matched: " + report.MatchedCount + " · Short: " + report.ShortCount + " · Missing: " + report.MissingCount);
        }

        private void OnDeductBom(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_lastCheckedBom)) return;
            int deducted = _store.DeductBom(_lastCheckedBom, "BOM board build");
            if (deducted > 0)
            {
                PersistQuietly();
                RefreshAllViews();
                OnCheckBom(sender, e);
                StatusText.Text = "Deducted " + deducted + " BOM line(s) from Parts Vault.";
            }
        }

        private void OnSeedStarterKit(object sender, RoutedEventArgs e)
        {
            int added = _store.SeedStarterLabKit(false);
            PersistQuietly();
            RefreshAllViews();
            StatusText.Text = added > 0
                ? ("Added " + added + " missing starter electronics lab SKUs.")
                : "All starter lab kit SKUs are already present in your vault.";
        }

        private void OnImportCsv(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Import Electronics Inventory CSV",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                string csv = File.ReadAllText(dlg.FileName, Encoding.UTF8);
                int count = _store.ImportCsv(csv, true);
                PersistQuietly();
                RefreshAllViews();
                StatusText.Text = "Imported/merged " + count + " row(s) from CSV.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "CSV import failed:\n" + ex.Message, "Parts Vault", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnExportCsv(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Title = "Export Parts Vault to CSV",
                Filter = "CSV files (*.csv)|*.csv",
                FileName = "enf-parts-vault-" + DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".csv",
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                File.WriteAllText(dlg.FileName, _store.ExportCsv(), Encoding.UTF8);
                StatusText.Text = "Exported " + _store.PartCount + " SKUs to " + dlg.FileName;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "CSV export failed:\n" + ex.Message, "Parts Vault", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnSaveNow(object sender, RoutedEventArgs e)
        {
            PersistQuietly();
            StatusText.Text = "Saved " + _store.PartCount + " SKUs to " + _vaultPath;
        }

        private static Color ParseHexColor(string hex, Color fallback)
        {
            try
            {
                object obj = ColorConverter.ConvertFromString(hex);
                if (obj is Color) return (Color)obj;
            }
            catch (Exception) { }
            return fallback;
        }

        private static Brush MakeSolidBrush(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private static Brush MakeTintBrush(Color c, byte alpha)
        {
            var b = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
            b.Freeze();
            return b;
        }
    }
}
