// =====================================================================
// ENF OcsFFT — App / Views / PowerLabWindow.xaml.cs
// ---------------------------------------------------------------------
// The Power Lab window: palette → sheet → properties/analysis, the
// phase-1 base from the requirements doc (§6). The window OWNS the
// document, the tool state, undo/redo (JSON snapshots — simple, and
// correct because the document is small and explicit) and the analysis
// panel; the canvas owns gesture recognition and rendering; the Core
// sheet owns every mutation's consequences (wire rebind, counters).
//
// Honesty notes that live here:
//   * "Build netlist" computes and SHOWS the deck — the simulation
//     engine is the next phase and the status line says so, instead of
//     a Run button that pretends;
//   * parse failures in the analysis fields are messages, never silent
//     zeros (a wrong stop time must not look like a solved problem);
//   * every destructive gesture goes through PushUndo FIRST.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.Core.PowerLab;

namespace Enf.OcsFFT.App.Views
{
    public partial class PowerLabWindow : Window
    {
        private PowerLabDocument _doc;
        private string _filePath;
        private bool _dirty;
        private bool _syncingPanel;

        private string _pendingPartId;
        private string _wireStartComponentId;
        /// <summary>The SelectionHint text as XAML wrote it — restored
        /// whenever the hint comes back (multi-select overwrites it).</summary>
        private string _selectionHintDefault;
        private string _wireStartPinId;
        private string _selectedComponentId;
        private string _selectedWireId;

        private readonly Stack<string> _undo = new Stack<string>();
        private readonly Stack<string> _redo = new Stack<string>();
        private const int UndoLimit = 60;

        private sealed class LibraryEntry
        {
            public LibraryPart Part;
            public Button PartButton;
            public string Category;
        }

        private sealed class CategoryEntry
        {
            public string Name;
            public TextBlock Header;
            public List<LibraryEntry> Entries = new List<LibraryEntry>();
        }

        private readonly List<CategoryEntry> _categories = new List<CategoryEntry>();
        private readonly List<LibraryEntry> _library = new List<LibraryEntry>();

        public PowerLabWindow()
        {
            InitializeComponent();
            _selectionHintDefault = SelectionHint.Text;

            _doc = PowerLabDocument.CreateNew("Untitled");

            BuildLibraryPanel();
            BuildAnalysisKindBox();
            WireCanvasEvents();

            SheetCanvas.Sheet = _doc.Sheet;
            SheetCanvas.Tool = SchematicTool.Select;

            LoadProfileToUi();
            LoadAmbientToUi();
            UpdateTitle();
            UpdateCounts();
            UpdateUndoRedoButtons();
            UpdateToolButtons();
            SetStatus("Ready — pick a part from the library, then click the sheet to place it.");
        }

        // ======================================================= library

        private void BuildLibraryPanel()
        {
            LibraryPanel.Children.Clear();
            _categories.Clear();
            _library.Clear();

            for (int c = 0; c < PowerLabLibrary.Categories.Length; c++)
            {
                string category = PowerLabLibrary.Categories[c];
                var entry = new CategoryEntry { Name = category };

                entry.Header = new TextBlock
                {
                    Text = category.ToUpperInvariant(),
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = TryFindResource("Brush.Accent") as System.Windows.Media.Brush
                        ?? System.Windows.Media.Brushes.SteelBlue,
                    Margin = new Thickness(2, 10, 0, 4)
                };
                LibraryPanel.Children.Add(entry.Header);

                var row = new WrapPanel();
                LibraryPart[] parts = PowerLabLibrary.InCategory(category);
                for (int i = 0; i < parts.Length; i++)
                {
                    LibraryPart part = parts[i];
                    var button = new Button
                    {
                        Content = part.Name,
                        Tag = part.Id,
                        ToolTip = part.Description,
                        Padding = new Thickness(8, 4, 8, 4),
                        Margin = new Thickness(0, 0, 6, 6),
                        FontSize = 11,
                        HorizontalAlignment = HorizontalAlignment.Left
                    };
                    button.Click += OnLibraryPartClicked;
                    row.Children.Add(button);

                    var libEntry = new LibraryEntry { Part = part, PartButton = button, Category = category };
                    _library.Add(libEntry);
                    entry.Entries.Add(libEntry);
                }
                LibraryPanel.Children.Add(row);
                _categories.Add(entry);
            }
        }

        private void OnLibraryPartClicked(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            if (button == null) return;
            string partId = button.Tag as string;
            LibraryPart part = PowerLabLibrary.Find(partId);
            if (part == null) return;

            _pendingPartId = partId;
            SheetCanvas.PendingPartId = partId;
            SetTool(SchematicTool.Place);
            SetStatus("Click the sheet to place " + part.Name
                + " — click again for another, Esc to finish.");
        }

        private void OnLibrarySearchChanged(object sender, TextChangedEventArgs e)
        {
            string query = (LibrarySearchBox.Text ?? "").Trim();
            for (int i = 0; i < _library.Count; i++)
            {
                LibraryEntry entry = _library[i];
                bool match = query.Length == 0
                    || entry.Part.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                    || entry.Part.Id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                    || entry.Part.Designator.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                entry.PartButton.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
            }
            for (int c = 0; c < _categories.Count; c++)
            {
                CategoryEntry category = _categories[c];
                bool any = false;
                for (int i = 0; i < category.Entries.Count; i++)
                {
                    if (category.Entries[i].PartButton.Visibility == Visibility.Visible)
                    {
                        any = true;
                        break;
                    }
                }
                category.Header.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        // ======================================================= canvas

        private void WireCanvasEvents()
        {
            SheetCanvas.ComponentSelected += OnCanvasComponentSelected;
            SheetCanvas.EmptyActivated += OnCanvasEmptyActivated;
            SheetCanvas.PinActivated += OnCanvasPinActivated;
            SheetCanvas.WireSelected += OnCanvasWireSelected;
            SheetCanvas.ComponentDragStarted += OnCanvasDragStarted;
            SheetCanvas.ComponentDragEnded += OnCanvasDragEnded;
            SheetCanvas.CursorCellChanged += OnCanvasCursorCell;
            SheetCanvas.ShortcutInvoked += OnCanvasShortcut;
            SheetCanvas.WireDragStarted += OnCanvasWireDragStarted;
            SheetCanvas.WireDragEnded += OnCanvasWireDragEnded;
            SheetCanvas.MarqueeCompleted += OnCanvasMarqueeCompleted;
        }

        private void OnCanvasComponentSelected(SchematicComponent component)
        {
            _selectedComponentId = component.Id;
            _selectedWireId = null;
            if (SheetCanvas.SelectedIds.Count > 1)
            {
                ShowMultiSelection(SheetCanvas.SelectedIds.Count);
                SetStatus(SheetCanvas.SelectedIds.Count.ToString(
                    CultureInfo.InvariantCulture)
                    + " components selected — drag to move the group.");
            }
            else
            {
                ShowSelection(component);
            }
        }

        private void OnCanvasWireSelected(string wireId)
        {
            _selectedWireId = wireId;
            _selectedComponentId = null;
            HideSelection();
            SetStatus("Wire " + wireId + " selected — Del removes it.");
        }

        // ---------------------------------------------------- wire drag

        private void OnCanvasWireDragStarted()
        {
            PushUndo();
        }

        private void OnCanvasWireDragEnded(int detached)
        {
            MarkDirty();
            UpdateCounts();
            if (detached > 0)
            {
                SetStatus("Wire moved — "
                    + detached.ToString(CultureInfo.InvariantCulture)
                    + " end(s) left their pins (open dots). Draw over a "
                    + "pin to reconnect.");
            }
            else
            {
                SetStatus("Wire moved — shape and 45° angles preserved.");
            }
            RefreshSheet();
        }

        // ------------------------------------------------------ marquee

        private void OnCanvasMarqueeCompleted(GridPoint a, GridPoint b)
        {
            int minX = Math.Min(a.X, b.X);
            int maxX = Math.Max(a.X, b.X);
            int minY = Math.Min(a.Y, b.Y);
            int maxY = Math.Max(a.Y, b.Y);

            var ids = new List<string>();
            for (int i = 0; i < _doc.Sheet.Components.Count; i++)
            {
                SchematicComponent comp = _doc.Sheet.Components[i];
                if (comp.X >= minX && comp.X <= maxX
                    && comp.Y >= minY && comp.Y <= maxY)
                {
                    ids.Add(comp.Id);
                }
            }

            SheetCanvas.SelectMany(ids);
            _selectedWireId = null;
            SheetCanvas.SelectedWireId = null;

            if (ids.Count == 0)
            {
                _selectedComponentId = null;
                HideSelection();
                SetStatus("Selection box empty — nothing to move.");
            }
            else if (ids.Count == 1)
            {
                _selectedComponentId = ids[0];
                SchematicComponent only = _doc.Sheet.FindComponent(ids[0]);
                if (only != null) ShowSelection(only);
                SetStatus("1 component selected — drag it to move.");
            }
            else
            {
                _selectedComponentId = ids[0];
                ShowMultiSelection(ids.Count);
                SetStatus(ids.Count.ToString(CultureInfo.InvariantCulture)
                    + " components selected — drag any of them to move "
                    + "the group.");
            }
            RefreshSheet();
        }

        private void ShowMultiSelection(int count)
        {
            SelectionPanel.Visibility = Visibility.Collapsed;
            SelectionHint.Visibility = Visibility.Visible;
            SelectionHint.Text = count.ToString(CultureInfo.InvariantCulture)
                + " components selected — drag to move them together; "
                + "R rotates, Space rotates, Del deletes. Click one part "
                + "for its properties.";
        }

        private void OnCanvasEmptyActivated(GridPoint cell)
        {
            if (SheetCanvas.Tool == SchematicTool.Place && _pendingPartId != null)
            {
                PlacePendingPart(cell);
                return;
            }

            if (SheetCanvas.Tool == SchematicTool.Wire)
            {
                if (_wireStartComponentId != null)
                {
                    // A mid-route click is a CORNER, not a cancellation:
                    // the wire keeps going until a pin ends it (Esc is
                    // the cancel). The 45° algorithm turns any clicked
                    // cell into an angle-legal shape point — this used
                    // to be the "first click kills the wire" bug.
                    List<GridPoint> corners = SheetCanvas.WireCorners;
                    if (corners.Count == 0 || corners[corners.Count - 1] != cell)
                    {
                        corners.Add(cell);
                        SetStatus("Corner at ("
                            + cell.X.ToString(CultureInfo.InvariantCulture)
                            + ", "
                            + cell.Y.ToString(CultureInfo.InvariantCulture)
                            + ") — click the next point or the target pin "
                            + "(Esc cancels).");
                        SheetCanvas.Refresh();
                    }
                    return;
                }
                return;
            }

            _selectedComponentId = null;
            _selectedWireId = null;
            SheetCanvas.SelectOnly(null);
            SheetCanvas.SelectedWireId = null;
            HideSelection();
            SheetCanvas.Refresh();
        }

        private void OnCanvasPinActivated(string componentId, string pinId)
        {
            if (SheetCanvas.Tool != SchematicTool.Wire) return;

            if (_wireStartComponentId == null)
            {
                _wireStartComponentId = componentId;
                _wireStartPinId = pinId;
                SheetCanvas.WireStartComponentId = componentId;
                SheetCanvas.WireStartPinId = pinId;
                SchematicComponent comp = _doc.Sheet.FindComponent(componentId);
                SetStatus("Wire from " + (comp != null ? comp.Designator : componentId)
                    + "." + pinId + " — click the target pin, or click empty "
                    + "cells for corners (Esc cancels).");
                SheetCanvas.Refresh();
                return;
            }

            if (_wireStartComponentId == componentId && _wireStartPinId == pinId)
            {
                ClearWireStart();
                SetStatus("Wire cancelled.");
                return;
            }

            PushUndo();
            SchematicWire wire = _doc.Sheet.AddWire(
                WireEndpoint.OnPin(_wireStartComponentId, _wireStartPinId),
                WireEndpoint.OnPin(componentId, pinId),
                SheetCanvas.WireCorners);
            ClearWireStart();

            if (wire == null)
            {
                SetStatus("The wire could not be drawn — one of the pins is gone.");
                DiscardTopUndo();
            }
            else
            {
                MarkDirty();
                SetStatus("Wire " + wire.Id + " drawn.");
            }
            RefreshSheet();
        }

        private void OnCanvasDragStarted(SchematicComponent component)
        {
            PushUndo();
        }

        private void OnCanvasDragEnded(SchematicComponent component)
        {
            MarkDirty();
            UpdateCounts();
            if (SheetCanvas.SelectedIds.Count > 1
                && SheetCanvas.IsSelected(component.Id))
            {
                SetStatus("Moved "
                    + SheetCanvas.SelectedIds.Count.ToString(CultureInfo.InvariantCulture)
                    + " components together.");
            }
            else
            {
                if (_selectedComponentId == component.Id) ShowSelection(component);
                SetStatus("Moved " + component.Designator + " to ("
                    + component.X.ToString(CultureInfo.InvariantCulture) + ", "
                    + component.Y.ToString(CultureInfo.InvariantCulture) + ").");
            }
        }

        private void OnCanvasCursorCell(GridPoint cell)
        {
            CursorText.Text = "(" + cell.X.ToString(CultureInfo.InvariantCulture)
                + ", " + cell.Y.ToString(CultureInfo.InvariantCulture) + ")";
        }

        private void OnCanvasShortcut(string gesture)
        {
            switch (gesture)
            {
                case "delete":
                    DeleteSelection();
                    break;
                case "rotate":
                    RotateSelection();
                    break;
                case "mirror":
                    MirrorSelection();
                    break;
                case "escape":
                    if (_pendingPartId != null || _wireStartComponentId != null)
                    {
                        _pendingPartId = null;
                        ClearWireStart();
                        SetTool(SchematicTool.Select);
                        SetStatus("Cancelled.");
                    }
                    else
                    {
                        _selectedComponentId = null;
                        _selectedWireId = null;
                        SheetCanvas.SelectOnly(null);
                        SheetCanvas.SelectedWireId = null;
                        HideSelection();
                        SetTool(SchematicTool.Select);
                        SheetCanvas.Refresh();
                    }
                    break;
                case "toggle-wire":
                    SetTool(SheetCanvas.Tool == SchematicTool.Wire
                        ? SchematicTool.Select : SchematicTool.Wire);
                    break;
                case "undo":
                    PerformUndo();
                    break;
                case "redo":
                    PerformRedo();
                    break;
            }
        }

        // ================================================= placement/wiring

        private void PlacePendingPart(GridPoint cell)
        {
            if (_pendingPartId == null) return;
            PushUndo();
            SchematicComponent placed = _doc.Sheet.AddComponent(
                _pendingPartId, cell.X, cell.Y);
            if (placed == null)
            {
                DiscardTopUndo();
                SetStatus("That part is not in the catalog any more.");
                return;
            }

            // The ghost's rotation lands WITH the part, then resets —
            // the next part starts upright, like Altium's.
            placed.Rotation = PowerLabGeometry.NormalizeRotation(
                SheetCanvas.PendingRotation);
            SheetCanvas.PendingRotation = 0;

            MarkDirty();
            _selectedComponentId = placed.Id;
            _selectedWireId = null;
            SheetCanvas.SelectOnly(placed.Id);
            SheetCanvas.SelectedWireId = null;
            ShowSelection(placed);
            RefreshSheet();
            SetStatus("Placed " + placed.Designator + " — click to place another, Esc to finish.");
        }

        private void ClearWireStart()
        {
            _wireStartComponentId = null;
            _wireStartPinId = null;
            SheetCanvas.WireStartComponentId = null;
            SheetCanvas.WireStartPinId = null;
            SheetCanvas.WireCorners.Clear();
            SheetCanvas.Refresh();
        }

        // ======================================================= tools

        private void SetTool(SchematicTool tool)
        {
            SheetCanvas.Tool = tool;
            if (tool != SchematicTool.Place)
            {
                _pendingPartId = null;
                SheetCanvas.PendingPartId = null;
                SheetCanvas.PendingRotation = 0;
            }
            if (tool != SchematicTool.Wire) ClearWireStart();
            UpdateToolButtons();

            switch (tool)
            {
                case SchematicTool.Place:
                    ModeText.Text = "PLACE";
                    break;
                case SchematicTool.Wire:
                    ModeText.Text = "WIRE";
                    SetStatus("Wire tool — click a pin to start, empty cells add corners, click the target pin to finish (Esc cancels).");
                    break;
                default:
                    ModeText.Text = "SELECT";
                    break;
            }
            SheetCanvas.Refresh();
        }

        private void UpdateToolButtons()
        {
            SelectToolButton.IsEnabled = SheetCanvas.Tool != SchematicTool.Select;
            WireToolButton.IsEnabled = SheetCanvas.Tool != SchematicTool.Wire;
        }

        private void OnSelectTool(object sender, RoutedEventArgs e)
        {
            SetTool(SchematicTool.Select);
        }

        private void OnWireTool(object sender, RoutedEventArgs e)
        {
            SetTool(SchematicTool.Wire);
        }

        // ================================================== selection ops

        private void ShowSelection(SchematicComponent component)
        {
            LibraryPart part = PowerLabLibrary.Find(component.PartId);

            SelectionHint.Visibility = Visibility.Collapsed;
            SelectionPanel.Visibility = Visibility.Visible;

            _syncingPanel = true;
            DesignatorText.Text = component.Designator;
            PartNameText.Text = part != null
                ? part.Name + "  (" + part.Category + ")"
                : "unknown part: " + component.PartId;
            ValueBox.Text = component.Value ?? "";
            _syncingPanel = false;

            PositionText.Text = component.X.ToString(CultureInfo.InvariantCulture)
                + ", " + component.Y.ToString(CultureInfo.InvariantCulture);
            RotationText.Text = component.Rotation.ToString(CultureInfo.InvariantCulture)
                + "°" + (component.Mirrored ? "  mirrored" : "");

            if (part != null && part.Pins != null)
            {
                var sb = new StringBuilder();
                for (int i = 0; i < part.Pins.Length; i++)
                {
                    if (i > 0) sb.Append("   ");
                    sb.Append(part.Pins[i].Name);
                }
                PinsText.Text = sb.ToString();

                string note = !string.IsNullOrEmpty(part.ModelNote)
                    ? part.ModelNote
                    : part.Description;
                ModelNoteText.Text = note ?? " ";
            }
            else
            {
                PinsText.Text = "—";
                ModelNoteText.Text = "This instance points at a part that is not in the "
                    + "catalog — it cannot be netlisted until the catalog is repaired.";
            }
        }

        private void HideSelection()
        {
            SelectionPanel.Visibility = Visibility.Collapsed;
            SelectionHint.Visibility = Visibility.Visible;
            if (_selectionHintDefault != null) SelectionHint.Text = _selectionHintDefault;
        }

        private void OnValueChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncingPanel || _selectedComponentId == null) return;
            SchematicComponent comp = _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null) return;
            string value = ValueBox.Text;
            if (comp.Value == value) return;
            comp.Value = value;
            MarkDirty();
            SheetCanvas.Refresh();
        }

        private void OnRotate(object sender, RoutedEventArgs e)
        {
            RotateSelection();
        }

        private void OnMirror(object sender, RoutedEventArgs e)
        {
            MirrorSelection();
        }

        private void OnDelete(object sender, RoutedEventArgs e)
        {
            DeleteSelection();
        }

        private void RotateSelection()
        {
            // While a part rides the cursor, Space (or R) turns the
            // GHOST — Altium's pre-placement rotation.
            if (_pendingPartId != null)
            {
                SheetCanvas.PendingRotation = PowerLabGeometry.NormalizeRotation(
                    SheetCanvas.PendingRotation + 90);
                SheetCanvas.Refresh();
                SetStatus("Placement rotation "
                    + SheetCanvas.PendingRotation.ToString(CultureInfo.InvariantCulture)
                    + "°.");
                return;
            }
            if (SheetCanvas.SelectedIds.Count > 1)
            {
                PushUndo();
                int turned = 0;
                for (int i = 0; i < SheetCanvas.SelectedIds.Count; i++)
                {
                    if (_doc.Sheet.RotateComponent(SheetCanvas.SelectedIds[i]))
                        turned++;
                }
                if (turned == 0)
                {
                    DiscardTopUndo();
                    return;
                }
                MarkDirty();
                RefreshSheet();
                ShowMultiSelection(turned);
                SetStatus("Rotated "
                    + turned.ToString(CultureInfo.InvariantCulture)
                    + " components by 90°.");
                return;
            }
            if (string.IsNullOrEmpty(_selectedComponentId)) return;
            PushUndo();
            if (!_doc.Sheet.RotateComponent(_selectedComponentId))
            {
                DiscardTopUndo();
                return;
            }
            MarkDirty();
            RefreshSheet();
            SchematicComponent comp = _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null) return;
            ShowSelection(comp);
            SetStatus("Rotated to " + comp.Rotation.ToString(CultureInfo.InvariantCulture) + "°.");
        }

        private void MirrorSelection()
        {
            if (SheetCanvas.SelectedIds.Count > 1)
            {
                PushUndo();
                int flipped = 0;
                for (int i = 0; i < SheetCanvas.SelectedIds.Count; i++)
                {
                    if (_doc.Sheet.MirrorComponent(SheetCanvas.SelectedIds[i]))
                        flipped++;
                }
                if (flipped == 0)
                {
                    DiscardTopUndo();
                    return;
                }
                MarkDirty();
                RefreshSheet();
                ShowMultiSelection(flipped);
                SetStatus("Mirrored "
                    + flipped.ToString(CultureInfo.InvariantCulture)
                    + " components.");
                return;
            }
            if (string.IsNullOrEmpty(_selectedComponentId)) return;
            PushUndo();
            if (!_doc.Sheet.MirrorComponent(_selectedComponentId))
            {
                DiscardTopUndo();
                return;
            }
            MarkDirty();
            RefreshSheet();
            SchematicComponent comp = _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp != null) ShowSelection(comp);
            SetStatus("Mirror toggled.");
        }

        private void DeleteSelection()
        {
            // Group delete: every selected component goes (its attached
            // wires go with it, by RemoveComponent's own law).
            if (SheetCanvas.SelectedIds.Count > 0)
            {
                var ids = new List<string>();
                for (int i = 0; i < SheetCanvas.SelectedIds.Count; i++)
                    ids.Add(SheetCanvas.SelectedIds[i]);
                PushUndo();
                int removed = 0;
                for (int i = 0; i < ids.Count; i++)
                {
                    if (_doc.Sheet.RemoveComponent(ids[i])) removed++;
                }
                if (removed == 0)
                {
                    DiscardTopUndo();
                    return;
                }
                _selectedComponentId = null;
                SheetCanvas.SelectOnly(null);
                HideSelection();
                MarkDirty();
                RefreshSheet();
                SetStatus("Deleted "
                    + removed.ToString(CultureInfo.InvariantCulture)
                    + " component(s) and every wire attached to them.");
                return;
            }

            if (!string.IsNullOrEmpty(_selectedWireId))
            {
                string id = _selectedWireId;
                PushUndo();
                if (!_doc.Sheet.RemoveWire(id))
                {
                    DiscardTopUndo();
                    return;
                }
                _selectedWireId = null;
                SheetCanvas.SelectedWireId = null;
                MarkDirty();
                RefreshSheet();
                SetStatus("Deleted wire " + id + ".");
            }
        }

        // ======================================================= undo/redo

        private void PushUndo()
        {
            _undo.Push(_doc.ToJson());
            if (_undo.Count > UndoLimit)
            {
                string[] keep = _undo.ToArray(); // top → bottom (newest → oldest)
                _undo.Clear();
                for (int i = keep.Length - 2; i >= 0; i--) _undo.Push(keep[i]);
            }
            _redo.Clear();
            UpdateUndoRedoButtons();
        }

        /// <summary>Drop the snapshot just pushed when the mutation it was
        /// taken for did not happen (the operation refused).</summary>
        private void DiscardTopUndo()
        {
            if (_undo.Count > 0) _undo.Pop();
            UpdateUndoRedoButtons();
        }

        private void PerformUndo()
        {
            if (_undo.Count == 0)
            {
                SetStatus("Nothing to undo.");
                return;
            }
            _redo.Push(_doc.ToJson());
            RestoreFrom(_undo.Pop());
            SetStatus("Undo.");
        }

        private void PerformRedo()
        {
            if (_redo.Count == 0)
            {
                SetStatus("Nothing to redo.");
                return;
            }
            _undo.Push(_doc.ToJson());
            RestoreFrom(_redo.Pop());
            SetStatus("Redo.");
        }

        private void RestoreFrom(string json)
        {
            PowerLabLoadResult result = PowerLabDocument.LoadFromJson(json);
            if (!result.Ok)
            {
                SetStatus("Undo snapshot refused: " + result.Detail);
                return;
            }
            _doc = result.Document;
            AdoptDocument();
            SetStatus("State restored.");
        }

        private void OnUndo(object sender, RoutedEventArgs e)
        {
            PerformUndo();
        }

        private void OnRedo(object sender, RoutedEventArgs e)
        {
            PerformRedo();
        }

        private void UpdateUndoRedoButtons()
        {
            UndoButton.IsEnabled = _undo.Count > 0;
            RedoButton.IsEnabled = _redo.Count > 0;
        }

        // ===================================================== document

        private void AdoptDocument()
        {
            SheetCanvas.Sheet = _doc.Sheet;
            var surviving = new List<string>();
            for (int i = 0; i < SheetCanvas.SelectedIds.Count; i++)
            {
                if (_doc.Sheet.FindComponent(SheetCanvas.SelectedIds[i]) != null)
                    surviving.Add(SheetCanvas.SelectedIds[i]);
            }
            SheetCanvas.SelectMany(surviving);
            if (surviving.Count == 0)
            {
                _selectedComponentId = null;
                HideSelection();
            }
            else if (!surviving.Contains(_selectedComponentId ?? string.Empty))
            {
                _selectedComponentId = surviving[0];
            }
            if (_selectedWireId != null && _doc.Sheet.FindWire(_selectedWireId) == null)
            {
                _selectedWireId = null;
                SheetCanvas.SelectedWireId = null;
            }
            ClearWireStart();
            LoadProfileToUi();
            LoadAmbientToUi();
            RefreshSheet();
            UpdateTitle();
            UpdateUndoRedoButtons();
        }

        private void OnNewDocument(object sender, RoutedEventArgs e)
        {
            if (_dirty
                && MessageBox.Show(this,
                    "Discard the current sheet and start a new one?",
                    "Power Lab", MessageBoxButton.YesNo, MessageBoxImage.Question)
                    != MessageBoxResult.Yes)
                return;

            _doc = PowerLabDocument.CreateNew("Untitled");
            _filePath = null;
            _dirty = false;
            _selectedComponentId = null;
            _selectedWireId = null;
            _pendingPartId = null;
            SheetCanvas.SelectOnly(null);
            SheetCanvas.SelectedWireId = null;
            SheetCanvas.PendingPartId = null;
            HideSelection();
            _undo.Clear();
            _redo.Clear();
            AdoptDocument();
            SetTool(SchematicTool.Select);
            SetStatus("New sheet.");
        }

        private void OnOpenDocument(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Power Lab project (*." + PowerLabDocument.FileExtension
                    + ")|*." + PowerLabDocument.FileExtension
                    + "|All files (*.*)|*.*",
                DefaultExt = PowerLabDocument.FileExtension
            };
            if (dialog.ShowDialog(this) != true) return;

            string json;
            try
            {
                json = System.IO.File.ReadAllText(dialog.FileName);
            }
            catch (Exception ex)
            {
                SetStatus("Cannot read the file: " + ex.Message);
                return;
            }

            PowerLabLoadResult result = PowerLabDocument.LoadFromJson(json);
            if (!result.Ok)
            {
                SetStatus("Refused: " + result.Detail);
                MessageBox.Show(this, result.Detail, "Power Lab — cannot open",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            PushUndo();
            _doc = result.Document;
            _filePath = dialog.FileName;
            _dirty = false;
            _selectedComponentId = null;
            _selectedWireId = null;
            _pendingPartId = null;
            SheetCanvas.SelectOnly(null);
            SheetCanvas.SelectedWireId = null;
            SheetCanvas.PendingPartId = null;
            HideSelection();
            AdoptDocument();
            SetTool(SchematicTool.Select);
            SetStatus("Opened " + System.IO.Path.GetFileName(dialog.FileName) + ".");
        }

        private void OnSaveDocument(object sender, RoutedEventArgs e)
        {
            if (_filePath == null)
            {
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = "Power Lab project (*." + PowerLabDocument.FileExtension
                        + ")|*." + PowerLabDocument.FileExtension
                        + "|All files (*.*)|*.*",
                    DefaultExt = PowerLabDocument.FileExtension,
                    FileName = _doc.Title + "." + PowerLabDocument.FileExtension
                };
                if (dialog.ShowDialog(this) != true) return;
                _filePath = dialog.FileName;
            }

            try
            {
                System.IO.File.WriteAllText(_filePath, _doc.ToJson());
                _dirty = false;
                UpdateTitle();
                SetStatus("Saved " + System.IO.Path.GetFileName(_filePath) + ".");
            }
            catch (Exception ex)
            {
                SetStatus("Save failed: " + ex.Message);
            }
        }

        private void MarkDirty()
        {
            _dirty = true;
            UpdateTitle();
        }

        private void UpdateTitle()
        {
            DocumentTitleText.Text = _doc.Title
                + (_dirty ? " •" : "")
                + "  ·  .pslab";
        }

        // ====================================================== analysis

        private void BuildAnalysisKindBox()
        {
            AnalysisKindBox.Items.Clear();
            for (int i = 0; i <= (int)PowerLabAnalysisKind.DcSweep; i++)
            {
                AnalysisKindBox.Items.Add(AnalysisProfile.KindDisplayName(
                    (PowerLabAnalysisKind)i));
            }
            AnalysisKindBox.SelectedIndex = (int)_doc.ActiveProfile.Kind;
        }

        private void OnAnalysisKindChanged(object sender, SelectionChangedEventArgs e)
        {
            // Guard only against the pre-_doc window of InitializeComponent:
            // IsLoaded is still false during the constructor, and the panel
            // visibility must be applied there (a guard on IsLoaded would
            // leave the WRONG analysis panel showing until the user retypes
            // the combo).
            if (_doc == null) return;
            int index = AnalysisKindBox.SelectedIndex;
            if (index < 0) return;
            _doc.ActiveProfile.Kind = (PowerLabAnalysisKind)index;

            OpPanel.Visibility = index == (int)PowerLabAnalysisKind.OperatingPoint
                ? Visibility.Visible : Visibility.Collapsed;
            TranPanel.Visibility = index == (int)PowerLabAnalysisKind.Transient
                ? Visibility.Visible : Visibility.Collapsed;
            AcPanel.Visibility = index == (int)PowerLabAnalysisKind.AcSweep
                ? Visibility.Visible : Visibility.Collapsed;
            DcPanel.Visibility = index == (int)PowerLabAnalysisKind.DcSweep
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private void LoadAmbientToUi()
        {
            _syncingPanel = true;
            TemperatureBox.Text = PowerLabGeometry.FormatSpice(
                _doc.Ambient.TemperatureC);
            HumidityBox.Text = PowerLabGeometry.FormatSpice(
                _doc.Ambient.HumidityPercent);
            _syncingPanel = false;
        }

        private void OnAmbientChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncingPanel || _doc == null) return;

            double temperature;
            if (!double.TryParse(TemperatureBox.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out temperature))
            {
                SetStatus("Temperature must be a number in °C.");
                return;
            }
            double humidity;
            if (!double.TryParse(HumidityBox.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out humidity))
            {
                SetStatus("Humidity must be a number in %RH (0..100).");
                return;
            }
            if (!AmbientConditions.IsValidTemperature(temperature))
            {
                SetStatus("Temperature "
                    + PowerLabGeometry.FormatSpice(temperature)
                    + " °C is outside the model-supported "
                    + PowerLabGeometry.FormatSpice(AmbientConditions.MinTemperatureC)
                    + ".."
                    + PowerLabGeometry.FormatSpice(AmbientConditions.MaxTemperatureC)
                    + " °C — not written.");
                return;
            }
            if (!AmbientConditions.IsValidHumidity(humidity))
            {
                SetStatus("Humidity must be 0..100 %RH — not written.");
                return;
            }

            _doc.Ambient.TemperatureC = temperature;
            _doc.Ambient.HumidityPercent = humidity;
            MarkDirty();
            SetStatus("Ambient: "
                + PowerLabGeometry.FormatSpice(temperature) + " °C, "
                + PowerLabGeometry.FormatSpice(humidity)
                + " %RH — every part and the engine follow it.");
        }

        private void LoadProfileToUi()
        {
            AnalysisProfile profile = _doc.ActiveProfile;
            _syncingPanel = true;
            AnalysisKindBox.SelectedIndex = (int)profile.Kind;
            TranStartBox.Text = PowerLabGeometry.FormatSpice(profile.TranStart);
            TranStopBox.Text = PowerLabGeometry.FormatSpice(profile.TranStop);
            TranStepBox.Text = PowerLabGeometry.FormatSpice(profile.TranStep);
            AcStartBox.Text = PowerLabGeometry.FormatSpice(profile.AcStartHz);
            AcStopBox.Text = PowerLabGeometry.FormatSpice(profile.AcStopHz);
            AcPointsBox.Text = profile.AcPointsPerDecade.ToString(CultureInfo.InvariantCulture);
            DcStartBox.Text = PowerLabGeometry.FormatSpice(profile.DcStart);
            DcStopBox.Text = PowerLabGeometry.FormatSpice(profile.DcStop);
            DcStepBox.Text = PowerLabGeometry.FormatSpice(profile.DcStep);
            _syncingPanel = false;

            RefreshDcSources();
            OnAnalysisKindChanged(null, null);
        }

        private void RefreshDcSources()
        {
            string previous = DcSourceBox.SelectedItem as string;
            DcSourceBox.Items.Clear();
            for (int i = 0; i < _doc.Sheet.Components.Count; i++)
            {
                SchematicComponent comp = _doc.Sheet.Components[i];
                if (comp.PartId == "vsource" || comp.PartId == "isource")
                    DcSourceBox.Items.Add(comp.Id);
            }
            if (previous != null && DcSourceBox.Items.Contains(previous))
                DcSourceBox.SelectedItem = previous;
            else if (DcSourceBox.Items.Count > 0)
                DcSourceBox.SelectedIndex = 0;
        }

        /// <summary>UI fields → profile. Returns false (with messages in
        /// WarningsText) when a field is not a number — a parse failure
        /// must never become a silent zero (§6 honesty rule).</summary>
        private bool ApplyProfileFromUi()
        {
            AnalysisProfile profile = _doc.ActiveProfile;
            var errors = new List<string>();

            profile.TranStart = ParseSpiceNumber(TranStartBox.Text, "transient start", errors);
            profile.TranStop = ParseSpiceNumber(TranStopBox.Text, "transient stop", errors);
            profile.TranStep = ParseSpiceNumber(TranStepBox.Text, "transient step", errors);
            profile.AcStartHz = ParseSpiceNumber(AcStartBox.Text, "AC start", errors);
            profile.AcStopHz = ParseSpiceNumber(AcStopBox.Text, "AC stop", errors);

            int points;
            if (int.TryParse((AcPointsBox.Text ?? "").Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out points))
                profile.AcPointsPerDecade = points;
            else
                errors.Add("AC points per decade must be a whole number");

            profile.DcStart = ParseSpiceNumber(DcStartBox.Text, "DC start", errors);
            profile.DcStop = ParseSpiceNumber(DcStopBox.Text, "DC stop", errors);
            profile.DcStep = ParseSpiceNumber(DcStepBox.Text, "DC step", errors);
            profile.DcSourceRef = DcSourceBox.SelectedItem as string ?? "";

            if (errors.Count > 0)
            {
                ShowWarnings(errors, "analysis fields need attention");
                return false;
            }

            List<string> validation = profile.Validate();
            if (validation.Count > 0)
            {
                ShowWarnings(validation, "analysis parameters refused");
                return false;
            }
            return true;
        }

        private static double ParseSpiceNumber(string text, string fieldName,
            List<string> errors)
        {
            string raw = (text ?? "").Trim();
            if (raw.Length == 0)
            {
                errors.Add(fieldName + " is empty");
                return 0;
            }

            string numeric = raw;
            double scale = 1.0;
            string lower = raw.ToLowerInvariant();
            if (lower.EndsWith("meg", StringComparison.Ordinal))
            {
                numeric = raw.Substring(0, raw.Length - 3);
                scale = 1e6;
            }
            else if (raw.Length > 1)
            {
                char suffix = raw[raw.Length - 1];
                double? known = null;
                switch (suffix)
                {
                    // SPICE convention: m and M are BOTH milli — mega is "meg".
                    case 'k': case 'K': known = 1e3; break;
                    case 'm': case 'M': known = 1e-3; break;
                    case 'u': case 'U': known = 1e-6; break;
                    case 'n': known = 1e-9; break;
                    case 'p': known = 1e-12; break;
                    case 'f': known = 1e-15; break;
                    case 'g': case 'G': known = 1e9; break;
                    case 't': case 'T': known = 1e12; break;
                }
                if (known.HasValue)
                {
                    numeric = raw.Substring(0, raw.Length - 1);
                    scale = known.Value;
                }
            }

            double value;
            if (!double.TryParse(numeric.Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value))
            {
                errors.Add(fieldName + " ('" + raw + "') is not a number");
                return 0;
            }
            return value * scale;
        }

        private void OnBuildNetlist(object sender, RoutedEventArgs e)
        {
            if (!ApplyProfileFromUi()) return;

            RefreshDcSources();
            NetlistResult result = NetlistBuilder.Build(
                _doc.Sheet, _doc.ActiveProfile, _doc.Title, _doc.Ambient);

            NetlistBox.Text = result.ComposeText();

            string warningText;
            if (result.Warnings.Count == 0)
            {
                warningText = "No warnings — every part netlisted cleanly.";
            }
            else
            {
                var sb = new StringBuilder();
                sb.Append(result.Warnings.Count).Append(" warning(s):");
                for (int i = 0; i < result.Warnings.Count; i++)
                    sb.Append("\n• ").Append(result.Warnings[i]);
                warningText = sb.ToString();
            }
            WarningsText.Text = warningText;

            SetStatus("Netlist built: " + result.ElementLines.Count.ToString(
                    CultureInfo.InvariantCulture) + " line(s), "
                + result.Nodes.Count.ToString(CultureInfo.InvariantCulture)
                + " net(s), " + result.Warnings.Count.ToString(CultureInfo.InvariantCulture)
                + " warning(s). The simulation engine runs this deck in the next phase.");
        }

        private void ShowWarnings(List<string> messages, string headline)
        {
            var sb = new StringBuilder();
            sb.Append(headline).Append(':');
            for (int i = 0; i < messages.Count; i++)
                sb.Append("\n• ").Append(messages[i]);
            WarningsText.Text = sb.ToString();
            NetlistBox.Text = "";
            SetStatus(headline + " — see the Analysis tab.");
        }

        // ======================================================== status

        private void RefreshSheet()
        {
            SheetCanvas.Refresh();
            UpdateCounts();
            RefreshDcSources();
        }

        private void UpdateCounts()
        {
            int parts = _doc.Sheet.Components.Count;
            int wires = _doc.Sheet.Wires.Count;
            CountsText.Text = parts.ToString(CultureInfo.InvariantCulture)
                + " part" + (parts == 1 ? "" : "s") + " · "
                + wires.ToString(CultureInfo.InvariantCulture)
                + " wire" + (wires == 1 ? "" : "s");
        }

        private void SetStatus(string message)
        {
            StatusText.Text = message;
        }
    }
}
