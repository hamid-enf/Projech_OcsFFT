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
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Enf.OcsFFT.Core.Lab.Solver;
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

        /// <summary>A wire may start from a JUNCTION CELL (a free end
        /// or a wire body — the pad-like start, round-9). Null when
        /// the start is a component pin.</summary>
        private GridPoint? _wireStartFreeCell;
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

        /// <summary>Round-40: the tree's middle level — category →
        /// family → the part-number leaf.</summary>
        private sealed class FamilyEntry
        {
            public string Name;
            public Expander Node;
            public WrapPanel Row;
            public List<LibraryEntry> Entries = new List<LibraryEntry>();
        }

        private sealed class CategoryEntry
        {
            public string Name;
            public TextBlock Header;
            public Expander Node;
            public List<LibraryEntry> Entries = new List<LibraryEntry>();
            public List<FamilyEntry> Families = new List<FamilyEntry>();
        }

        private readonly List<CategoryEntry> _categories = new List<CategoryEntry>();
        private readonly List<LibraryEntry> _library = new List<LibraryEntry>();
        // Round-27: the EXAMPLES branch of the library tree — one
        // button per built-in bench (RC / RL / RCL), filtered by the
        // search box like every other entry.
        private readonly List<Button> _exampleButtons = new List<Button>();
        private Expander _exampleNode;

        public PowerLabWindow()
        {
            InitializeComponent();
            _selectionHintDefault = SelectionHint.Text;
            SheetCanvas.MarkupDashed = DashedBox.IsChecked == true;
            SheetCanvas.MarkupFill = FillBox.IsChecked == true;

            _doc = PowerLabDocument.CreateNew("Untitled");

            BuildLibraryPanel();
            BuildAnalysisKindBox();
            WireCanvasEvents();
            // Round-39: app-wide shortcut hook (tap = one step, hold
            // = smooth ramp). PreProcessInput fires before ANY window
            // handles the key - so parts stay controllable while the
            // SCOPE window has focus (the owner's ask). It steps
            // back when a TextBox/ComboBox owns the keystroke.
            InputManager.Current.PreProcessInput += OnAppPreProcessInput;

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
            _exampleButtons.Clear();   // round-27: rebuilt below
            _exampleNode = null;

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
                    Margin = new Thickness(2, 2, 0, 2)
                };

                // Round-18: each category is a TREE NODE — an
                // expander the owner folds away as the shelf grows
                // (the ScrollViewer around this panel is the
                // scroll the growing list needs).
                var node = new Expander
                {
                    IsExpanded = true,
                    Margin = new Thickness(0, 3, 0, 0),
                    Header = entry.Header
                };
                entry.Node = node;

                // Round-40: a proper TREE — category → family → the
                // part-number leaf («تا زمانی که درخت به پارت نامبر
                // برسه»). Families keep catalog order; a part whose
                // Family is empty sits directly under the category.
                var content = new StackPanel();
                var famMap = new Dictionary<string, FamilyEntry>();
                LibraryPart[] parts = PowerLabLibrary.InCategory(category);
                var direct = new WrapPanel();
                for (int i = 0; i < parts.Length; i++)
                {
                    LibraryPart part = parts[i];
                    FamilyEntry fe = null;
                    string fam = part.Family ?? "";
                    if (fam.Length > 0)
                    {
                        if (!famMap.TryGetValue(fam, out fe))
                        {
                            fe = new FamilyEntry { Name = fam };
                            var fh = new TextBlock
                            {
                                Text = fam,
                                FontSize = 10,
                                FontWeight = FontWeights.Normal,
                                Foreground = TryFindResource("Brush.Text")
                                    as System.Windows.Media.Brush
                                    ?? System.Windows.Media.Brushes.Gainsboro,
                                Margin = new Thickness(14, 2, 0, 2)
                            };
                            fe.Row = new WrapPanel();
                            fe.Node = new Expander
                            {
                                IsExpanded = false,
                                Margin = new Thickness(10, 1, 0, 0),
                                Header = fh,
                                Content = fe.Row
                            };
                            famMap[fam] = fe;
                            content.Children.Add(fe.Node);
                            entry.Families.Add(fe);
                        }
                    }
                    var button = new Button
                    {
                        Content = part.Name,
                        Tag = part.Id,
                        ToolTip = part.PartNumber + "\u2014"
                            + (part.Description ?? ""),
                        Padding = new Thickness(8, 4, 8, 4),
                        Margin = new Thickness(0, 0, 6, 6),
                        FontSize = 11,
                        HorizontalAlignment = HorizontalAlignment.Left
                    };
                    button.Click += OnLibraryPartClicked;
                    (fe != null ? fe.Row : direct).Children.Add(button);

                    var libEntry = new LibraryEntry { Part = part, PartButton = button, Category = category };
                    _library.Add(libEntry);
                    entry.Entries.Add(libEntry);
                    if (fe != null) fe.Entries.Add(libEntry);
                }
                if (direct.Children.Count > 0)
                    content.Children.Add(direct);
                node.Content = content;
                LibraryPanel.Children.Add(node);
                _categories.Add(entry);
            }

            // Round-27: the EXAMPLES branch — the owner's RC / RL /
            // RCL benches pre-wired with source, meters and ground,
            // one click to load ("کجای صفحه" — he left placement to
            // me: the library tree's own branch, next to the parts).
            var exHeader = new TextBlock
            {
                Text = "EXAMPLES",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = TryFindResource("Brush.Accent") as System.Windows.Media.Brush
                    ?? System.Windows.Media.Brushes.SteelBlue,
                Margin = new Thickness(2, 2, 0, 2)
            };
            _exampleNode = new Expander
            {
                IsExpanded = true,
                Margin = new Thickness(0, 3, 0, 0),
                Header = exHeader
            };
            var exRow = new WrapPanel();
            for (int exi = 0; exi < PowerLabExamples.Ids.Length; exi++)
            {
                string exId = PowerLabExamples.Ids[exi];
                var exButton = new Button
                {
                    Content = PowerLabExamples.LabelOf(exId),
                    Tag = exId,
                    ToolTip = PowerLabExamples.DescriptionOf(exId),
                    Padding = new Thickness(8, 4, 8, 4),
                    Margin = new Thickness(0, 0, 6, 6),
                    FontSize = 11,
                    HorizontalAlignment = HorizontalAlignment.Left
                };
                exButton.Click += OnExampleClicked;
                exRow.Children.Add(exButton);
                _exampleButtons.Add(exButton);
            }
            _exampleNode.Content = exRow;
            LibraryPanel.Children.Add(_exampleNode);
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
            // Round-44 (the owner's always-on rule): clicking ANY part
            // — palette pick or canvas select — shows Properties.
            if (RightTabs != null && RightTabs.Items.Count > 0)
                RightTabs.SelectedIndex = 0;
            // Round-44: Space must rotate the FLOATING ghost too. The
            // path existed (RotateSelection turns PendingRotation),
            // but keyboard focus stayed on the palette BUTTON after
            // the click — Space pressed the button (the "shock") and
            // never reached the sheet until the first canvas click.
            SheetCanvas.Focus();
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
                    || entry.Part.Designator.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                    // Round-40: search by FAMILY and by PART NUMBER
                    // (and the description — real MPNs live there).
                    || (!string.IsNullOrEmpty(entry.Part.Family)
                        && entry.Part.Family.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    || (!string.IsNullOrEmpty(entry.Part.PartNumber)
                        && entry.Part.PartNumber.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    || (!string.IsNullOrEmpty(entry.Part.Description)
                        && entry.Part.Description.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                entry.PartButton.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
            }
            // Round-40: the family level follows its leaves — a hit
            // opens the family branch at once.
            for (int c = 0; c < _categories.Count; c++)
            {
                CategoryEntry cat0 = _categories[c];
                if (cat0.Families == null) continue;
                for (int f = 0; f < cat0.Families.Count; f++)
                {
                    FamilyEntry fe = cat0.Families[f];
                    bool famAny = false;
                    for (int i = 0; i < fe.Entries.Count; i++)
                    {
                        if (fe.Entries[i].PartButton.Visibility
                            == Visibility.Visible)
                        {
                            famAny = true;
                            break;
                        }
                    }
                    if (fe.Node == null) continue;
                    fe.Node.Visibility = famAny
                        ? Visibility.Visible : Visibility.Collapsed;
                    if (famAny && query.Length > 0)
                        fe.Node.IsExpanded = true;
                }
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
                if (category.Node == null) continue;
                category.Node.Visibility = any
                    ? Visibility.Visible : Visibility.Collapsed;
                // A hit while searching opens its branch at once.
                if (any && query.Length > 0)
                    category.Node.IsExpanded = true;
            }

            // Round-27: the EXAMPLES branch filters on its own labels
            // (its buttons carry no LibraryEntry).
            bool exAny = false;
            for (int i = 0; i < _exampleButtons.Count; i++)
            {
                string text = (_exampleButtons[i].Content ?? "")
                    .ToString() ?? "";
                string exId = i < PowerLabExamples.Ids.Length
                    ? PowerLabExamples.Ids[i] : "";
                bool exMatch = query.Length == 0
                    || text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                    || exId.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                _exampleButtons[i].Visibility = exMatch
                    ? Visibility.Visible : Visibility.Collapsed;
                if (exMatch) exAny = true;
            }
            if (_exampleNode != null)
            {
                _exampleNode.Visibility = exAny
                    ? Visibility.Visible : Visibility.Collapsed;
                if (exAny && query.Length > 0)
                    _exampleNode.IsExpanded = true;
            }
        }

        // ======================================================= canvas

        private void WireCanvasEvents()
        {
            SheetCanvas.ComponentSelected += OnCanvasComponentSelected;
            // Round-30: switch contact events — press toggles/holds
            // the contact, release opens a momentary button.
            SheetCanvas.ComponentPressed += OnCanvasComponentPressed;
            SheetCanvas.ComponentReleased += OnCanvasComponentReleased;
            SheetCanvas.EmptyActivated += OnCanvasEmptyActivated;
            SheetCanvas.PinActivated += OnCanvasPinActivated;
            SheetCanvas.WireSelected += OnCanvasWireSelected;
            SheetCanvas.ComponentDragStarted += OnCanvasDragStarted;
            SheetCanvas.ComponentDragEnded += OnCanvasDragEnded;
            SheetCanvas.DesignatorDragStarted += OnCanvasDesignatorDragStarted;
            SheetCanvas.DesignatorDragEnded += OnCanvasDesignatorDragEnded;
            SheetCanvas.MeterDragStarted += OnCanvasMeterDragStarted;
            SheetCanvas.MeterDragEnded += OnCanvasMeterDragEnded;
            SheetCanvas.CursorCellChanged += OnCanvasCursorCell;
            SheetCanvas.ShortcutInvoked += OnCanvasShortcut;
            SheetCanvas.WireDragStarted += OnCanvasWireDragStarted;
            SheetCanvas.WireDragEnded += OnCanvasWireDragEnded;
            SheetCanvas.MarqueeCompleted += OnCanvasMarqueeCompleted;
            SheetCanvas.MarkupSelected += OnCanvasMarkupSelected;
            SheetCanvas.ShapeDragStarted += OnCanvasShapeDragStarted;
            SheetCanvas.ShapeDragEnded += OnCanvasShapeDragEnded;
            SheetCanvas.MarkupAddRequested += OnCanvasMarkupAddRequested;
            SheetCanvas.WireStraightenRequested += OnCanvasWireStraightenRequested;
            SheetCanvas.WireFinishRequested += OnCanvasWireTapped;
            SheetCanvas.WireEndActivated += OnCanvasWireTapped;
            SheetCanvas.LabelAddRequested += OnCanvasLabelAddRequested;
            SheetCanvas.LabelSelected += OnCanvasLabelSelected;
            SheetCanvas.LabelDragStarted += OnCanvasLabelDragStarted;
            SheetCanvas.LabelDragEnded += OnCanvasLabelDragEnded;
            SheetCanvas.SliderDragStarted += OnCanvasSliderDragStarted;
            SheetCanvas.SliderDragEnded += OnCanvasSliderDragEnded;
        }

        // Round-30: the switch contact from the canvas side. A
        // momentary follows the button (down = closed, up = open);
        // a latching switch toggles on every press and ignores the
        // release. The engine owns chatter/arc/weld from here on.
        private void OnCanvasComponentPressed(SchematicComponent component)
        {
            if (!component.IsSwitch) return;
            if (component.SwitchPositions > 1)
            {
                // Multi-throw (round-30e): every press advances the
                // handle — A → OFF → B → A … (2-position: A → B → A).
                int n = component.SwitchPositions;
                int cur = component.SwitchPositionDesired;
                if (cur < 0 || cur >= n) cur = 0;
                component.SwitchPositionDesired = (cur + 1) % n;
            }
            else if (component.SwitchMomentary)
                component.SwitchDesired = true;
            else
                component.SwitchDesired = !component.SwitchDesired;
            // With the solve stopped there is no engine clock to
            // run the chatter — the mechanical action applies
            // instantly (bounce/arc/weld belong to a running solve).
            bool simRunning = _simTimer != null && _simTimer.IsEnabled;
            if (!simRunning)
                ApplySwitchInstantly(component);
            SheetCanvas.InvalidateVisual();
        }

        private void OnCanvasComponentReleased(SchematicComponent component)
        {
            if (!component.IsSwitch || !component.SwitchMomentary)
                return;
            if (component.SwitchPositions > 1)
            {
                // Spring-return: release snaps the handle back to
                // the center position (OFF on a 3-position).
                component.SwitchPositionDesired =
                    component.SwitchPositions / 2;
            }
            else
                component.SwitchDesired = false;
            bool simRunning = _simTimer != null && _simTimer.IsEnabled;
            if (!simRunning)
                ApplySwitchInstantly(component);
            SheetCanvas.InvalidateVisual();
        }

        /// <summary>Stopped-sim apply: with no engine clock there
        /// is no chatter — the handle and both contact slots take
        /// the request immediately (a weld still overrides).</summary>
        private static void ApplySwitchInstantly(SchematicComponent c)
        {
            if (c.SwitchPositions > 1)
            {
                int n = c.SwitchPositions;
                int want = c.SwitchPositionDesired;
                if (want < 0 || want >= n)
                    want = c.SwitchPositionDesired = 0;
                c.SwitchPosition = want;
                bool s0 = want == 0;
                bool s1 = n == 2 ? want == 1 : want == n - 1;
                if (c.SwitchWelded && c.SwitchWeldedSlot == 0) s0 = true;
                if (c.SwitchWelded && c.SwitchWeldedSlot == 1) s1 = true;
                c.SwitchClosed = s0;
                c.SwitchClosedB = s1;
                c.SwitchBounceEndS = -1.0;
                c.SwitchNextFlipS = -1.0;
            }
            else
            {
                c.SwitchClosed = c.SwitchWelded || c.SwitchDesired;
                c.SwitchBounceEndS = -1.0;
                c.SwitchNextFlipS = -1.0;
            }
        }

        // ------------------------------------------------------ diode

        private SchematicComponent DiodeComp()
        {
            if (_selectedComponentId == null || _doc == null)
                return null;
            SchematicComponent c =
                _doc.Sheet.FindComponent(_selectedComponentId);
            return c != null && c.IsDiode ? c : null;
        }

        /// <summary>The LED family's emission hue (round-4) — the
        /// panel dot wears it; empty reads green.</summary>
        private static Color LedColorOf(string color)
        {
            switch ((color ?? "").ToLowerInvariant())
            {
                case "red": return Color.FromRgb(0xE0, 0x30, 0x30);
                case "yellow": return Color.FromRgb(0xE0, 0xC0, 0x20);
                case "amber": return Color.FromRgb(0xE0, 0x90, 0x20);
                case "blue": return Color.FromRgb(0x40, 0x70, 0xE8);
                case "white": return Color.FromRgb(0xE8, 0xE8, 0xE8);
                default: return Color.FromRgb(0x30, 0xD0, 0x60);
            }
        }

        private void OnDiodeVrChanged(object sender,
            TextChangedEventArgs e)
        {
            SchematicComponent comp = DiodeComp();
            if (comp == null) return;
            double d;
            if (!double.TryParse(DiodeVrBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out d)) return;
            if (d < 0.0) d = 0.0;
            if (Math.Abs(d - comp.DiodeMaxReverseV) < 1e-12) return;
            comp.DiodeMaxReverseV = d;
            MarkDirty();
            SetStatus("max reverse voltage = "
                + d.ToString("0.###", CultureInfo.InvariantCulture)
                + " V — beyond it a non-clamp family punctures.");
        }

        private void OnDiodeIfChanged(object sender,
            TextChangedEventArgs e)
        {
            SchematicComponent comp = DiodeComp();
            if (comp == null) return;
            double d;
            if (!double.TryParse(DiodeIfBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out d)) return;
            if (d < 0.0) d = 0.0;
            if (Math.Abs(d - comp.DiodeMaxCurrentA) < 1e-12) return;
            comp.DiodeMaxCurrentA = d;
            MarkDirty();
            SetStatus("forward current rating = "
                + d.ToString("0.###", CultureInfo.InvariantCulture)
                + " A — the LED's light normalizes on it.");
        }

        private void OnDiodePowerChanged(object sender,
            TextChangedEventArgs e)
        {
            SchematicComponent comp = DiodeComp();
            if (comp == null) return;
            double d;
            if (!double.TryParse(DiodePowerBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out d)) return;
            if (d < 0.0) d = 0.0;
            if (Math.Abs(d - comp.DiodePowerW) < 1e-12) return;
            comp.DiodePowerW = d;
            MarkDirty();
            SetStatus("junction power rating = "
                + d.ToString("0.##", CultureInfo.InvariantCulture)
                + " W — the fuse-style burn limit.");
        }

        /// <summary>The panel's live junction line — the terminal
        /// voltage, the pin-1 current and the LED emission — read
        /// from the solve every tick (dark when no engine is run).</summary>
        private void SyncDiodeStateText(SchematicComponent comp)
        {
            if (comp == null || DiodeStateText == null) return;
            string s;
            if (comp.Burned)
            {
                s = "junction: BURNED — open circuit (Repair fits a"
                    + " fresh part)";
            }
            else if (_simEngine != null)
            {
                double vd = _simEngine.ComponentVoltageV(comp.Id);
                double id = _simEngine.ComponentCurrentA(comp.Id);
                s = "Vd " + vd.ToString("0.000",
                        CultureInfo.InvariantCulture) + " V · I "
                    + (id * 1000.0).ToString("0.0",
                        CultureInfo.InvariantCulture) + " mA";
                if (string.Equals(comp.DiodeKind, "led",
                        StringComparison.Ordinal))
                    s += " · light "
                        + ((int)(comp.DiodeLightSmooth * 100.0)).ToString(
                            CultureInfo.InvariantCulture) + "%";
                if (comp.DiodeBreakdownV > 0.0
                    && vd < -comp.DiodeBreakdownV)
                    s += " · in breakdown";
            }
            else
            {
                s = "junction idle — press ▶ to solve";
            }
            if (!string.Equals(DiodeStateText.Text, s,
                    StringComparison.Ordinal))
                DiodeStateText.Text = s;
        }

        private void OnCanvasComponentSelected(SchematicComponent component)
        {
            _selectedComponentId = component.Id;
            _selectedWireId = null;
            // Round-44: selecting a placed part switches the right
            // dock to Properties — the always-on rule for parts.
            if (RightTabs != null && RightTabs.Items.Count > 0)
                RightTabs.SelectedIndex = 0;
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
            SchematicWire wire = _doc.Sheet.FindWire(wireId);
            if (wire == null)
            {
                SetStatus("Wire " + wireId + " selected.");
                return;
            }
            ShowWireProperties(wire);
            SetStatus("Wire " + wireId
                + " selected — drag to reshape; double-click shows these "
                + "properties; Tools > Straighten piece bends it straight.");
        }

        /// <summary>The wire's full physics card in the Properties
        /// tab: real length, width (editable), IPC current capacity,
        /// voltage estimate, impedance, capacitance, resistance and
        /// thermal state — everything the round-6 contract computes.
        /// Double-clicking a wire lands here; it never mutates.</summary>
        private void ShowWireProperties(SchematicWire wire)
        {
            SelectionHint.Visibility = Visibility.Collapsed;
            SelectionPanel.Visibility = Visibility.Collapsed;
            MarkupPanel.Visibility = Visibility.Collapsed;
            WirePanel.Visibility = Visibility.Visible;
            ProbePanel.Visibility = Visibility.Collapsed;
            if (RightTabs != null && RightTabs.Items.Count > 0)
                RightTabs.SelectedIndex = 0;

            double len = _doc.Sheet.WireLengthMm(wire);
            double dia = _doc.Sheet.WireDiameterMils(wire);
            double temp = _doc.Ambient.TemperatureC;
            double rh = _doc.Ambient.HumidityPercent;
            double ohm = PowerLabWirePhysics.ResistanceOhm(len, dia, temp, rh);
            double amps = PowerLabWirePhysics.CurrentRatingA(dia,
                PowerLabWirePhysics.DefaultTemperatureRiseC, temp);
            double z = PowerLabWirePhysics.ImpedanceOhm(len, dia, 1.0e6,
                temp, rh);
            double cap = PowerLabWirePhysics.CapacitanceF(len, dia);
            WirePropLengthBox.Text = len.ToString("F1",
                CultureInfo.InvariantCulture);
            UpdateWireLengthMilHint();
            double routed = PowerLabWirePhysics.LengthMm(wire.Points);
            WireEditHintText.Text = wire.LengthMmOverride > 0.0
                ? "Copper override " + wire.LengthMmOverride.ToString("F1",
                    CultureInfo.InvariantCulture)
                + " mm (routed geometry is " + routed.ToString("F1",
                    CultureInfo.InvariantCulture) + " mm). Width edits apply to THIS wire; colour lives in the dock swatch."
                : "Routed geometry " + routed.ToString("F1",
                    CultureInfo.InvariantCulture)
                + " mm — typing a length here sets the copper override. Width edits apply to THIS wire; colour lives in the dock swatch.";
            WireWidthText.Text = dia.ToString("0.#",
                CultureInfo.InvariantCulture) + " mil ("
                + PowerLabWirePhysics.MilToMm(dia).ToString("0.##",
                    CultureInfo.InvariantCulture) + " mm)";
            WireCurrentText.Text = amps.ToString("0.00",
                CultureInfo.InvariantCulture)
                + " A @ 10 C rise (IPC-2221)";
            WireVoltageText.Text = PowerLabWirePhysics.WorkingVoltageV
                .ToString("0", CultureInfo.InvariantCulture)
                + " V (est., clearance-limited)";
            WireZText.Text = z.ToString("0.000", CultureInfo.InvariantCulture)
                + " ohm @ 1 MHz";
            WireCapText.Text = (cap * 1.0e12).ToString("0.###",
                CultureInfo.InvariantCulture) + " pF";
            WireResText.Text = (ohm * 1000.0).ToString("0.###",
                CultureInfo.InvariantCulture) + " mOhm";
            WireThermalState state = PowerLabWirePhysics.StateFrom(
                wire.ThermalStress);
            WireStateText.Text = wire.Broken
                ? "CUT OPEN (overload)"
                : state.ToString();
            WirePropWidthBox.Text = dia.ToString("0.#",
                CultureInfo.InvariantCulture);
            WirePropUnitBox.SelectedIndex = 0;
            UpdateLivePanels();
        }

        /// <summary>R83: the compact copper-length edit — the typed
        /// value becomes the wire's authoritative length (the routed
        /// geometry stays as the fallback when the field is cleared).
        /// One undo step; the physics card and the sheet refresh.</summary>
        private void OnWireLengthApply(object sender, RoutedEventArgs e)
        {
            ApplyWireLengthEdit();
        }

        private void OnWireLengthTextChanged(object sender,
            System.Windows.Controls.TextChangedEventArgs e)
        {
            UpdateWireLengthMilHint();
        }

        /// <summary>Round-86: the length box speaks mm; the faint
        /// suffix shows the same length in mils (live while typing).</summary>
        private void UpdateWireLengthMilHint()
        {
            if (WirePropLengthBox == null || WirePropLengthMilHint == null)
                return;
            double mm;
            WirePropLengthMilHint.Text =
                double.TryParse(WirePropLengthBox.Text,
                    System.Globalization.NumberStyles.Float,
                    CultureInfo.InvariantCulture, out mm) && mm > 0.0
                    ? "\u2248 " + PowerLabWirePhysics.MmToMil(mm)
                        .ToString("F0", CultureInfo.InvariantCulture)
                        + " mil"
                    : "";
        }

        private void OnWireLengthKey(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Enter)
                ApplyWireLengthEdit();
        }

        private void ApplyWireLengthEdit()
        {
            SchematicWire wire = _selectedWireId != null
                ? _doc.Sheet.FindWire(_selectedWireId) : null;
            if (wire == null)
            {
                SetStatus("Select a wire first.");
                return;
            }
            string text = WirePropLengthBox.Text;
            if (string.IsNullOrWhiteSpace(text))
            {
                // clearing the field returns the wire to its routed
                // geometry (the honest fallback)
                PushUndo();
                wire.LengthMmOverride = 0.0;
                MarkDirty(true);
                RefreshSheet();
                ShowWireProperties(wire);
                SetStatus("Wire " + wire.Id
                    + " length back to the routed geometry.");
                return;
            }
            double value;
            if (!double.TryParse(text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value)
                || !FinitePositive(value))
            {
                SetStatus("Enter a finite positive length in mm.");
                return;
            }
            PushUndo();
            wire.LengthMmOverride = value;
            MarkDirty(true);
            RefreshSheet();
            ShowWireProperties(wire);
            SetStatus("Wire " + wire.Id + " copper length set to "
                + value.ToString("F1", CultureInfo.InvariantCulture)
                + " mm.");
        }

        /// <summary>Properties-tab width edit: applies to THIS wire
        /// (one undo step), then refreshes the card and the sheet.</summary>
        private void OnWirePropApply(object sender, RoutedEventArgs e)
        {
            SchematicWire wire = _selectedWireId != null
                ? _doc.Sheet.FindWire(_selectedWireId) : null;
            if (wire == null)
            {
                SetStatus("Select a wire first.");
                return;
            }
            double value;
            if (!double.TryParse(WirePropWidthBox.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value)
                || !FinitePositive(value))
            {
                SetStatus("Enter a finite positive width.");
                return;
            }
            double mils = WirePropUnitBox.SelectedIndex == 1
                ? PowerLabWirePhysics.MmToMil(value) : value;
            if (!FinitePositive(mils))
            {
                SetStatus("Wire width is outside the finite numeric range.");
                return;
            }
            PushUndo();
            var ids = new List<string> { wire.Id };
            _doc.Sheet.SetWireStyle(ids, mils, false, null);
            MarkDirty(true);
            RefreshSheet();
            ShowWireProperties(wire);
            SetStatus("Wire " + wire.Id + " width set to "
                + _doc.Sheet.WireDiameterMils(wire).ToString("0.#",
                    CultureInfo.InvariantCulture) + " mil.");
        }

        /// <summary>One handler for both gestures the canvas raises:
        /// a click on a terminal free end (pad-like hot spot) and a
        /// click that ends a wire on a body. Idle -> START there (free
        /// cell); routing -> FINISH here. Both directions build the
        /// wire with the SAME cell keys, so the netlist joins them
        /// either way — that is the junction interlock.</summary>
        private void OnCanvasWireTapped(GridPoint cell)
        {
            if (SheetCanvas.Tool != SchematicTool.Wire) return;

            if (!HasWireStart)
            {
                _wireStartFreeCell = cell;
                SheetCanvas.WireStartCell = cell;
                SheetCanvas.WireCorners.Clear();
                SheetCanvas.Refresh();
                SetStatus("Wire started at ("
                    + cell.X.ToString(CultureInfo.InvariantCulture) + ", "
                    + cell.Y.ToString(CultureInfo.InvariantCulture)
                    + ") — click a pad or another wire end to join it, "
                    + "or click away to lay corners (Esc cancels).");
                return;
            }

            // Starting at a cell and finishing right back on it, with
            // no corners: a cancel, not a zero-length wire.
            if (_wireStartComponentId == null && _wireStartFreeCell.HasValue
                && _wireStartFreeCell.Value == cell
                && SheetCanvas.WireCorners.Count == 0)
            {
                ClearWireStart();
                SetStatus("Wire cancelled.");
                return;
            }

            PushUndo();
            SchematicWire wire = _doc.Sheet.AddWire(
                WireStartEndpoint(),
                WireEndpoint.OnCell(cell.X, cell.Y),
                SheetCanvas.WireCorners);
            ClearWireStart();
            if (wire == null)
            {
                DiscardTopUndo();
                SetStatus("The wire could not be drawn — the start is gone.");
            }
            else
            {
                MarkDirty(true);
                SetStatus("Wire " + wire.Id + " ended at ("
                    + cell.X.ToString(CultureInfo.InvariantCulture) + ", "
                    + cell.Y.ToString(CultureInfo.InvariantCulture)
                    + ") — it joins any wire it touches. "
                    + "Right-click leaves the Wire tool.");
            }
            RefreshSheet();
        }

        private void OnStraightenPiece(object sender, RoutedEventArgs e)
        {
            SheetCanvas.StraightenSelectedPiece();
        }

        // ---------------------------------------------------- wire drag

        private void OnCanvasWireDragStarted()
        {
            PushUndo();
        }

        private void OnCanvasWireDragEnded()
        {
            MarkDirty(true);
            UpdateCounts();
            SetStatus("Wire piece moved — pins untouched, angles still legal.");
            RefreshSheet();
        }

        // -------------------------------------------------- graphics ops

        private void OnCanvasMarkupSelected(string markupId)
        {
            _selectedComponentId = null;
            _selectedWireId = null;
            SheetMarkup markup = _doc.Sheet.FindMarkup(markupId);
            if (markup == null)
            {
                HideSelection();
                return;
            }
            ShowMarkup(markup);
        }

        private void OnCanvasShapeDragStarted()
        {
            PushUndo();
        }

        private void OnCanvasMarkupAddRequested(SheetMarkupKind kind,
            int x, int y, int x2, int y2, bool dashed,
            List<GridPoint> points)
        {
            PushUndo();
            SheetMarkup markup = _doc.Sheet.AddMarkup(kind, x, y, x2, y2,
                dashed, kind == SheetMarkupKind.Text ? "note" : string.Empty,
                points);
            if (kind == SheetMarkupKind.Rectangle)
                markup.Fill = SheetCanvas.MarkupFill;
            _selectedComponentId = null;
            _selectedWireId = null;
            SheetCanvas.FreshMarkupSelection(markup.Id);
            if (kind == SheetMarkupKind.Text)
            {
                ShowMarkup(markup);
                SetStatus("Text note added — type it in Properties "
                    + "(Size S/M/L/XL sets its height).");
            }
            else if (kind == SheetMarkupKind.Line)
            {
                HideSelection();
                int vertices = markup.Points != null ? markup.Points.Count : 2;
                SetStatus("Line placed with " + vertices.ToString(
                    CultureInfo.InvariantCulture) + " vertices — click to "
                    + "start the next, Esc leaves the tool.");
            }
            else
            {
                HideSelection();
                SetStatus("Added rectangle (Dashed sets the stroke, "
                    + "Fill toggles the fill).");
            }
            MarkDirty();
            UpdateCounts();
            RefreshSheet();
        }

        private void OnCanvasWireStraightenRequested(string wireId, int leg)
        {
            PushUndo();
            if (!_doc.Sheet.StraightenWireLeg(wireId, leg))
            {
                DiscardTopUndo();
                SetStatus("That piece is pinned at both ends — nothing to "
                    + "straighten (drag a component instead).");
                return;
            }
            MarkDirty(true);
            UpdateCounts();
            SetStatus("Wire piece straightened — pins untouched.");
            RefreshSheet();
        }

        private void OnCanvasShapeDragEnded()
        {
            // This event also covers dragged wire pieces; their
            // geometric length is captured by the engine snapshot.
            MarkDirty(true);
            UpdateCounts();
            SetStatus("Moved the selection — wires and graphics followed.");
            RefreshSheet();
        }

        private void ShowMarkup(SheetMarkup markup)
        {
            SelectionHint.Visibility = Visibility.Collapsed;
            SelectionPanel.Visibility = Visibility.Collapsed;
            WirePanel.Visibility = Visibility.Collapsed;
            MarkupPanel.Visibility = Visibility.Visible;
            ProbePanel.Visibility = Visibility.Collapsed;

            _syncingPanel = true;
            MarkupKindText.Text = markup.Kind.ToString();
            MarkupPositionText.Text = markup.X.ToString(CultureInfo.InvariantCulture)
                + ", " + markup.Y.ToString(CultureInfo.InvariantCulture);
            bool isText = markup.Kind == SheetMarkupKind.Text;
            MarkupContentBox.Visibility = isText
                ? Visibility.Visible : Visibility.Collapsed;
            MarkupContentBox.Text = markup.Text ?? "";
            if (isText)
            {
                int h = markup.TextHeight > 0 ? markup.TextHeight : 11;
                MarkupSizeBox.SelectedIndex = h <= 9 ? 0
                    : h <= 11 ? 1 : h <= 16 ? 2 : 3;
            }
            _syncingPanel = false;

            if (isText) MarkupContentBox.Focus();
        }

        private void OnMarkupTextChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncingPanel) return;
            string id = SheetCanvas.SelectedMarkupId;
            if (string.IsNullOrEmpty(id)) return;
            if (_doc.Sheet.SetMarkupText(id, MarkupContentBox.Text))
            {
                MarkDirty();
                RefreshSheet();
            }
        }

        /// <summary>The graphic panel's Delete button: one click
        /// removes the selected text/line/rectangle. The keyboard
        /// Delete needs sheet focus, which the text editor takes —
        /// this is the always-visible path (his round-12 ask:
        /// deleting a text must be easy).</summary>
        private void OnMarkupDelete(object sender, RoutedEventArgs e)
        {
            DeleteSelection();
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

            // The box also takes the WIRES it crosses and the GRAPHICS
            // it touches — "select the circuit" must mean all of it, or
            // a group move leaves the wiring behind.
            var wireIds = new List<string>();
            for (int i = 0; i < _doc.Sheet.Wires.Count; i++)
            {
                SchematicWire w = _doc.Sheet.Wires[i];
                if (w.Points == null) continue;
                for (int j = 0; j < w.Points.Count; j++)
                {
                    GridPoint pt = w.Points[j];
                    if (pt.X >= minX && pt.X <= maxX
                        && pt.Y >= minY && pt.Y <= maxY)
                    {
                        wireIds.Add(w.Id);
                        break;
                    }
                }
            }
            var markupIds = new List<string>();
            for (int i = 0; i < _doc.Sheet.Markups.Count; i++)
            {
                SheetMarkup m = _doc.Sheet.Markups[i];
                bool hit = m.X >= minX && m.X <= maxX
                    && m.Y >= minY && m.Y <= maxY;
                if (!hit && m.Kind != SheetMarkupKind.Text)
                {
                    hit = m.X2 >= minX && m.X2 <= maxX
                        && m.Y2 >= minY && m.Y2 <= maxY;
                }
                if (hit) markupIds.Add(m.Id);
            }

            // Round-19: the box takes PROBES too — several pads can
            // be selected and deleted in one action (the owner's
            // «پراپا سلکت نمیشن... دلیتشون کنم»).
            var labelIds = new List<string>();
            for (int i = 0; i < _doc.Sheet.Labels.Count; i++)
            {
                NetLabel lab = _doc.Sheet.Labels[i];
                if (lab.X >= minX && lab.X <= maxX
                    && lab.Y >= minY && lab.Y <= maxY)
                {
                    labelIds.Add(lab.Id);
                }
            }

            SheetCanvas.SelectMany(ids);
            SheetCanvas.SelectWireMany(wireIds);
            SheetCanvas.SelectMarkupMany(markupIds);
            SheetCanvas.SelectLabelMany(labelIds);
            _selectedComponentId = ids.Count > 0 ? ids[0] : null;
            _selectedWireId = wireIds.Count > 0 ? wireIds[0] : null;

            string summary = ids.Count.ToString(CultureInfo.InvariantCulture)
                + " component(s), "
                + wireIds.Count.ToString(CultureInfo.InvariantCulture)
                + " wire(s), "
                + markupIds.Count.ToString(CultureInfo.InvariantCulture)
                + " graphic(s), "
                + labelIds.Count.ToString(CultureInfo.InvariantCulture)
                + " probe(s)";
            if (ids.Count + wireIds.Count + markupIds.Count
                + labelIds.Count == 0)
            {
                HideSelection();
                SetStatus("Selection box empty — nothing to move.");
            }
            else if (ids.Count == 1 && wireIds.Count == 0
                && markupIds.Count == 0 && labelIds.Count == 0)
            {
                SchematicComponent only = _doc.Sheet.FindComponent(ids[0]);
                if (only != null) ShowSelection(only);
                SetStatus("1 component selected — drag it to move.");
            }
            else if (ids.Count == 0 && wireIds.Count == 0
                && markupIds.Count == 0 && labelIds.Count == 1)
            {
                NetLabel onlyLab = _doc.Sheet.FindLabel(labelIds[0]);
                if (onlyLab != null) ShowProbe(onlyLab);
                SetStatus("1 probe selected — R rotates its head, "
                    + "Delete removes it.");
            }
            else if (ids.Count >= 1)
            {
                ShowMultiSelection(ids.Count);
                SetStatus(summary + " selected — drag any of them to move "
                    + "the whole group.");
            }
            else
            {
                HideSelection();
                SetStatus(summary + " selected — drag one of them to move "
                    + "the whole group.");
            }
            RefreshSheet();
        }

        private void ShowMultiSelection(int count)
        {
            SelectionPanel.Visibility = Visibility.Collapsed;
            WirePanel.Visibility = Visibility.Collapsed;
            ProbePanel.Visibility = Visibility.Collapsed;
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
                if (HasWireStart)
                {
                    // A mid-route click is a CORNER, not a cancellation:
                    // the wire keeps going until a pin ends it (Esc is
                    // the cancel). The electrical grid pulls the corner
                    // to its hot spot first (Altium snaps while
                    // placing). The 45° algorithm turns any clicked
                    // cell into an angle-legal shape point — this used
                    // to be the "first click kills the wire" bug.
                    cell = _doc.Sheet.SnapCellToElectrical(cell, null);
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
            SheetCanvas.ClearAllSelections();
            HideSelection();
            SheetCanvas.Refresh();
        }

        private void OnCanvasPinActivated(string componentId, string pinId)
        {
            if (SheetCanvas.Tool != SchematicTool.Wire) return;

            if (!HasWireStart)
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
                WireStartEndpoint(),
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
                MarkDirty(true);
                // Round-7: the switch to Select is CONDITIONAL — the
                // owner wants right-click (or Esc) to carry the Select
                // ruling, while finishing a wire keeps the Wire tool so
                // the next wire can start immediately.
                SetStatus("Wire " + wire.Id
                    + " drawn — right-click leaves the Wire tool (acts as Select).");
            }
            RefreshSheet();
        }

        private void OnCanvasDragStarted(SchematicComponent component)
        {
            PushUndo();
        }

        private void OnCanvasDragEnded(SchematicComponent component)
        {
            MarkDirty(true);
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
                    if (_pendingPartId != null || HasWireStart
                        || SheetCanvas.MarkupPending)
                    {
                        // Altium's gesture law: escape/right-click
                        // COMPLETES a polyline that has vertices, then
                        // a second one leaves the tool.
                        if (SheetCanvas.FinishPendingLine())
                        {
                            SetStatus("Line placed — click for the next "
                                + "one, Esc leaves the tool.");
                            break;
                        }
                        _pendingPartId = null;
                        ClearWireStart();
                        SheetCanvas.ClearMarkupPending();
                        SetTool(SchematicTool.Select);
                        SetStatus("Cancelled.");
                    }
                    else
                    {
                        _selectedComponentId = null;
                        _selectedWireId = null;
                        SheetCanvas.ClearAllSelections();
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
            // Round-32 (the owner's probe rule): each scope channel
            // takes at most ONE probe — a second CH1 would silently
            // overwrite the first tap (last-wins in the engine) and
            // the readings stop meaning what they say. Refused by
            // NAME at placement: "نباید بتونه بی‌خود بی‌جهت پراپ
            // وارد کنه" (summing same-channel points would also have
            // been fine — first-wins plus this refusal is simpler).
            if (_pendingPartId == "ch1" || _pendingPartId == "ch2"
                || _pendingPartId == "ch3")
            {
                if (_doc != null)
                {
                    for (int i = 0; i < _doc.Sheet.Components.Count; i++)
                    {
                        if (_doc.Sheet.Components[i].PartId
                            == _pendingPartId)
                        {
                            string ch = _pendingPartId.Substring(2);
                            SetStatus("CH" + ch + " already has its probe"
                                + " — each channel takes ONE probe."
                                + " Delete the existing probe first"
                                + " (or place it on another channel).");
                            return;
                        }
                    }
                }
            }
            PushUndo();
            SchematicComponent placed = _doc.Sheet.AddComponent(
                _pendingPartId, cell.X, cell.Y);
            // Round-86: a freshly placed source ships current-
            // limited at the 5 A preset (real supplies limit) --
            // the checkbox in Properties still owns the toggle.
            if (placed != null
                && (placed.PartId == "vsource"
                    || placed.PartId == "isource"
                    || placed.PartId == "pulse"))
            {
                placed.SourceCurrentLimited = true;
                placed.SourceCurrentLimitA = 5.0;
            }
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

            MarkDirty(true);
            _selectedComponentId = placed.Id;
            _selectedWireId = null;
            SheetCanvas.SelectOnly(placed.Id);
            SheetCanvas.SelectedWireId = null;
            ShowSelection(placed);
            RefreshSheet();
            SetStatus("Placed " + placed.Designator + " — click to place another, Esc to finish.");
        }

        /// <summary>A wire is under way from a pin OR from a junction
        /// cell (round-9: free ends count as start points).</summary>
        private bool HasWireStart
        {
            get
            {
                return _wireStartComponentId != null
                    || _wireStartFreeCell.HasValue;
            }
        }

        /// <summary>The start as an endpoint: the pin when one is
        /// held, otherwise the junction cell (OnCell).</summary>
        private WireEndpoint WireStartEndpoint()
        {
            if (_wireStartComponentId != null)
            {
                return WireEndpoint.OnPin(_wireStartComponentId,
                    _wireStartPinId);
            }
            GridPoint c = _wireStartFreeCell.Value;
            return WireEndpoint.OnCell(c.X, c.Y);
        }

        private void ClearWireStart()
        {
            _wireStartComponentId = null;
            _wireStartPinId = null;
            _wireStartFreeCell = null;
            SheetCanvas.WireStartComponentId = null;
            SheetCanvas.WireStartPinId = null;
            SheetCanvas.WireStartCell = null;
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
            if (tool != SchematicTool.Line && tool != SchematicTool.Rectangle)
                SheetCanvas.ClearMarkupPending();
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
                case SchematicTool.Line:
                    ModeText.Text = "LINE";
                    SetStatus("Line — click the start, then the end (Esc cancels). The Dashed toggle sets the stroke.");
                    break;
                case SchematicTool.Rectangle:
                    ModeText.Text = "RECT";
                    SetStatus("Rectangle — click one corner, then the opposite corner (Esc cancels).");
                    break;
                case SchematicTool.Text:
                    ModeText.Text = "TEXT";
                    SetStatus("Text — click the sheet to drop a note, then type it in Properties (double-click the note to re-edit).");
                    break;
                case SchematicTool.Probe:
                    ModeText.Text = "PROBE";
                    SetStatus("Probe — click a cell to drop a net label. Two probes with the SAME name are ONE node (no long wire); rename and set the lead in Properties.");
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
            LineToolButton.IsEnabled = SheetCanvas.Tool != SchematicTool.Line;
            RectToolButton.IsEnabled = SheetCanvas.Tool != SchematicTool.Rectangle;
            TextToolButton.IsEnabled = SheetCanvas.Tool != SchematicTool.Text;
            ProbeToolButton.IsEnabled = SheetCanvas.Tool != SchematicTool.Probe;
        }

        private void OnSelectTool(object sender, RoutedEventArgs e)
        {
            SetTool(SchematicTool.Select);
        }

        private void OnWireTool(object sender, RoutedEventArgs e)
        {
            SetTool(SchematicTool.Wire);
        }

        private void OnLineTool(object sender, RoutedEventArgs e)
        {
            SetTool(SchematicTool.Line);
        }

        private void OnRectTool(object sender, RoutedEventArgs e)
        {
            SetTool(SchematicTool.Rectangle);
        }

        private void OnTextTool(object sender, RoutedEventArgs e)
        {
            SetTool(SchematicTool.Text);
        }

        private void OnDashedChanged(object sender, RoutedEventArgs e)
        {
            if (SheetCanvas != null)
                SheetCanvas.MarkupDashed = DashedBox.IsChecked == true;
        }

        // ================================================== selection ops

        private void ShowSelection(SchematicComponent component)
        {
            LibraryPart part = PowerLabLibrary.Find(component.PartId);

            SelectionHint.Visibility = Visibility.Collapsed;
            SelectionPanel.Visibility = Visibility.Visible;
            WirePanel.Visibility = Visibility.Collapsed;
            ProbePanel.Visibility = Visibility.Collapsed;

            _syncingPanel = true;
            DesignatorText.Text = component.Designator;
            DesignatorVisibleBox.IsChecked = component.DesignatorVisible;
            PartNameText.Text = part != null
                ? part.Name + "  (" + part.Category + ")"
                : "unknown part: " + component.PartId;
            ValueBox.Text = component.Value ?? "";
            bool isBjt = component.IsBjt;
            BetaLabel.Visibility = isBjt
                ? Visibility.Visible : Visibility.Collapsed;
            BetaBox.Visibility = isBjt
                ? Visibility.Visible : Visibility.Collapsed;
            if (isBjt)
                BetaBox.Text = component.BetaHfe.ToString("0.#",
                    CultureInfo.InvariantCulture);
            // Round-67: the ground symbol's net name — the text
            // property that wires isolated references (PGND/SGND).
            bool isGnd = component.IsGround;
            GroundNameLabel.Visibility = isGnd
                ? Visibility.Visible : Visibility.Collapsed;
            GroundNameBox.Visibility = isGnd
                ? Visibility.Visible : Visibility.Collapsed;
            if (isGnd)
                GroundNameBox.Text = component.GroundName ?? "";
            bool isMos = component.IsMosfet || component.IsIgbt;
            MosVthLabel.Visibility = isMos
                ? Visibility.Visible : Visibility.Collapsed;
            MosVthBox.Visibility = isMos
                ? Visibility.Visible : Visibility.Collapsed;
            MosKpLabel.Visibility = isMos
                ? Visibility.Visible : Visibility.Collapsed;
            MosKpBox.Visibility = isMos
                ? Visibility.Visible : Visibility.Collapsed;
            if (isMos)
            {
                MosVthBox.Text = (component.IsIgbt
                    ? component.IgVthV : component.MosVth).ToString("0.00",
                    CultureInfo.InvariantCulture);
                MosKpBox.Text = (component.IsIgbt
                    ? component.IgKp : component.MosKp).ToString("0.000",
                    CultureInfo.InvariantCulture);
            }
            bool isCap = component.PartId == "cap"
                || component.PartId == "cap-pol"
                || component.PartId == "cap-var";
            CapRow.Visibility = isCap
                ? Visibility.Visible : Visibility.Collapsed;
            // Round-39: the generic "value shortcut" capture box -
            // sources bind value/frequency in the variable panel;
            // caps/resistors/pots bind right here.
            bool isShortcutPart = IsSourcePart(component)
                || isCap || component.PartId == "resistor"
                || component.PartId == "potentiometer";
            ValueShortcutBox.Visibility = isShortcutPart
                ? Visibility.Visible : Visibility.Collapsed;
            ValueShortcutBox.Text = IsSourcePart(component)
                ? (component.SourceShortcutValue ?? "")
                : (isCap ? (component.CapShortcutValue ?? "")
                         : (component.ResShortcutValue ?? ""));
            ValueShortcutBBox.Visibility = IsSourcePart(component)
                ? Visibility.Collapsed
                : ValueShortcutBox.Visibility;
            ValueShortcutBBox.Text = IsSourcePart(component) ? ""
                : (isCap ? (component.CapShortcutDown ?? "")
                         : (component.ResShortcutDown ?? ""));
            // Round-40: the range panels (min/max/step + slider).
            bool showCapVar = isCap
                && string.Equals(component.PartId, "cap-var",
                    StringComparison.Ordinal);
            CapVarRow.Visibility = showCapVar
                ? Visibility.Visible : Visibility.Collapsed;
            if (showCapVar)
            {
                _syncingPanel = true;
                CapVarMinBox.Text = component.CapVarMin.ToString(
                    "0.###", CultureInfo.InvariantCulture);
                CapVarMaxBox.Text = component.CapVarMax.ToString(
                    "0.###", CultureInfo.InvariantCulture);
                CapVarStepBox.Text = component.CapVarStep.ToString(
                    "0.###", CultureInfo.InvariantCulture);
                CapVarSlider.Value = CapLogToSlider(component);
                _syncingPanel = false;
            }
            bool showResVar = string.Equals(component.PartId,
                "potentiometer", StringComparison.Ordinal)
                || (component.ResVariable
                    && string.Equals(component.PartId, "resistor",
                        StringComparison.Ordinal));
            ResVarRow.Visibility = showResVar
                ? Visibility.Visible : Visibility.Collapsed;
            if (showResVar)
            {
                _syncingPanel = true;
                ResVarMinBox.Text = component.ResVarMin.ToString(
                    "0.###", CultureInfo.InvariantCulture);
                ResVarMaxBox.Text = component.ResVarMax.ToString(
                    "0.###", CultureInfo.InvariantCulture);
                ResVarStepBox.Text = component.ResVarStep.ToString(
                    "0.###", CultureInfo.InvariantCulture);
                ResVarSlider.Value = ResLogToSlider(component);
                _syncingPanel = false;
            }
            bool isIndW = component.PartId == "ind";
            IndRow.Visibility = isIndW
                ? Visibility.Visible : Visibility.Collapsed;
            if (isIndW)
            {
                // Round-64: the panel shows the EFFECTIVE values
                // the solve uses (shelf x turn factor at the
                // chosen L) -- display and physics never disagree.
                double xTurn = PowerLabInductorModels.TurnFactor(
                    PowerLabSimulationEngine.ParseSpiceValue(
                        component.Value), component.IndRefH);
                IndDcrBox.Text = (component.IndDcrOhm * xTurn)
                    .ToString("0.####", CultureInfo.InvariantCulture);
                IndIsatBox.Text = (xTurn > 0.0
                    ? component.IndIsatA / xTurn
                    : component.IndIsatA).ToString("0.###",
                    CultureInfo.InvariantCulture);
                IndIsatBox.ToolTip = component.IndIsatA <= 0.0
                    ? "Soft saturation is disabled (0 A); the continuous heating rating is independent."
                    : "Saturation current (A) — past it the core saturates and the inductance collapses";
                IndIratedBox.Text = component.IndIratedA.ToString("0.###",
                    CultureInfo.InvariantCulture);
                IndMaxTBox.Text = component.IndMaxTempC.ToString("0.#",
                    CultureInfo.InvariantCulture);
            }
            bool isRelay = component.IsRelay;
            RelayRow.Visibility = isRelay
                ? Visibility.Visible : Visibility.Collapsed;
            if (isRelay)
            {
                RelayCoilRBox.Text = component.RelayCoilROhm
                    .ToString("0.###", CultureInfo.InvariantCulture);
                RelayCoilHBox.Text = component.RelayCoilH
                    .ToString("0.###", CultureInfo.InvariantCulture);
                RelayContactRBox.Text = component.RelayContactROhm
                    .ToString("0.####", CultureInfo.InvariantCulture);
                RelayPullInBox.Text = component.RelayPullInA
                    .ToString("0.####", CultureInfo.InvariantCulture);
                RelayDropOutBox.Text = component.RelayDropOutA
                    .ToString("0.####", CultureInfo.InvariantCulture);
                RelayBounceBox.Text = (component.RelayBounceS * 1000.0)
                    .ToString("0.#", CultureInfo.InvariantCulture);
                RelayStateText.Text = "coil " + component.RelayCoilROhm
                    .ToString("0.#", CultureInfo.InvariantCulture)
                    + " Ω · pull-in " + component.RelayPullInA
                    .ToString("0.###", CultureInfo.InvariantCulture)
                    + " A · drop-out " + component.RelayDropOutA
                    .ToString("0.###", CultureInfo.InvariantCulture) + " A";
            }
            bool isPot3 = component.IsPot3;
            PotRow.Visibility = isPot3
                ? Visibility.Visible : Visibility.Collapsed;
            if (isPot3)
            {
                _syncingPanel = true;
                PotPosSlider.Value = component.PotPosition * 100.0;
                _syncingPanel = false;
                PotPosText.Text = "wiper at "
                    + (component.PotPosition * 100.0).ToString("0.#",
                        CultureInfo.InvariantCulture) + " %";
            }
            bool isSwitch = component.IsSwitch;
            SwitchRow.Visibility = isSwitch
                ? Visibility.Visible : Visibility.Collapsed;
            if (isSwitch)
            {
                SwitchMomentaryBox.IsChecked = component.SwitchMomentary;
                SwitchVoltsBox.Text = component.SwitchRatedVoltageV
                    .ToString("0.###", CultureInfo.InvariantCulture);
                SwitchAmpsBox.Text = component.SwitchRatedCurrentA
                    .ToString("0.###", CultureInfo.InvariantCulture);
                SwitchOhmBox.Text = component.SwitchContactROhm
                    .ToString("0.####", CultureInfo.InvariantCulture);
                SwitchBounceBox.Text = component.SwitchBounceMs
                    .ToString("0.#", CultureInfo.InvariantCulture);
                // Round-40: shortcut keys + the Not flag.
                SwitchShortcutBox.Text =
                    component.SwitchShortcutValue ?? "";
                SwitchShortcutBBox.Text =
                    component.SwitchShortcutBValue ?? "";
                _syncingPanel = true;
                ShortcutNotCheck.IsChecked =
                    component.SwitchShortcutNot;
                _syncingPanel = false;
                // Multi-throw: the handle selector (A / OFF / B).
                int npos = component.SwitchPositions;
                SwitchPosRow.Visibility = npos > 1
                    ? Visibility.Visible : Visibility.Collapsed;
                if (npos > 1)
                {
                    SwitchPosBox.Items.Clear();
                    SwitchPosBox.Items.Add("A");
                    if (npos > 2) SwitchPosBox.Items.Add("OFF");
                    SwitchPosBox.Items.Add("B");
                    int pi = component.SwitchPositionDesired;
                    if (pi < 0 || pi >= npos) pi = 0;
                    SwitchPosBox.SelectedIndex = pi;
                }
                SyncSwitchStateText(component);
            }
            // Round-71: the regulator datasheet row.
            bool isReg = component.IsReg;
            RegRow.Visibility = isReg
                ? Visibility.Visible : Visibility.Collapsed;
            if (isReg)
            {
                RegKindText.Text = part != null
                    ? part.Name : component.PartId;
                RegVoutBox.Text = component.RegVoutV.ToString("0.###",
                    CultureInfo.InvariantCulture);
                RegRthBox.Text = component.RegRthJA.ToString("0.#",
                    CultureInfo.InvariantCulture);
                RegIlimBox.Text = component.RegIlimitA.ToString("0.###",
                    CultureInfo.InvariantCulture);
                RegVdropBox.Text = component.RegVdrop0V.ToString("0.##",
                    CultureInfo.InvariantCulture);
                // Round-75: the deep fields row.
                RegIqBox.Text = (component.RegIqA * 1000.0).ToString("0.###",
                    CultureInfo.InvariantCulture);
                RegIscBox.Text = component.RegIscFloorA.ToString("0.###",
                    CultureInfo.InvariantCulture);
                RegTcBox.Text = (component.RegVoutTcV * 1000.0).ToString("0.##",
                    CultureInfo.InvariantCulture);
                RegTauBox.Text = component.RegTauS.ToString("0.#",
                    CultureInfo.InvariantCulture);
                RegFoldBox.IsChecked = component.RegFoldback;
                // Round-76: soft-start / UVLO / sync.
                RegSoftBox.Text = component.RegSoftMs.ToString("0.#",
                    CultureInfo.InvariantCulture);
                RegUvloBox.Text = component.RegVuvloV.ToString("0.##",
                    CultureInfo.InvariantCulture);
                RegSyncBox.IsChecked = component.RegSync;
                SyncRegStateText(component);
            }
            // Round-67: the op-amp datasheet row (live fields).
            bool isOpamp = component.IsOpamp;
            OpampRow.Visibility = isOpamp
                ? Visibility.Visible : Visibility.Collapsed;
            if (isOpamp)
            {
                OpampKindText.Text = part != null
                    ? part.Name : component.PartId;
                OpGainBox.Text = component.OpGainAol.ToString("0.###",
                    CultureInfo.InvariantCulture);
                OpGbxBox.Text = (component.OpGbxHz / 1e6).ToString(
                    "0.###", CultureInfo.InvariantCulture);
                OpSlewBox.Text = component.OpSlewVUs.ToString("0.###",
                    CultureInfo.InvariantCulture);
                OpRoBox.Text = component.OpRoOhm.ToString("0.#",
                    CultureInfo.InvariantCulture);
                OpSatHiBox.Text = component.OpSatHiDropV.ToString(
                    "0.##", CultureInfo.InvariantCulture);
                OpSatLoBox.Text = component.OpSatLoDropV.ToString(
                    "0.##", CultureInfo.InvariantCulture);
                OpRinBox.Text = (component.OpRinOhm / 1e6).ToString(
                    "0.###", CultureInfo.InvariantCulture);
                SyncOpampStateText(component);
            }
            // Round-69: the transformer/choke datasheet row.
            bool isXfmr = component.IsXfmr;
            XfmrRow.Visibility = isXfmr
                ? Visibility.Visible : Visibility.Collapsed;
            if (isXfmr)
            {
                XfmrKindText.Text = part != null
                    ? part.Name : component.PartId;
                XfRatioBox.Text = component.XfRatioN.ToString(
                    "0.####", CultureInfo.InvariantCulture);
                XfLmBox.Text = (component.XfLmH * 1e3).ToString(
                    "0.###", CultureInfo.InvariantCulture);
                XfIsatBox.Text = component.XfIsatA.ToString(
                    "0.###", CultureInfo.InvariantCulture);
                XfR1Box.Text = component.XfR1Ohm.ToString(
                    "0.##", CultureInfo.InvariantCulture);
                XfR2Box.Text = component.XfR2Ohm.ToString(
                    "0.##", CultureInfo.InvariantCulture);
                XfLlkBox.Text = (component.XfLlk1H * 1e6).ToString(
                    "0.#", CultureInfo.InvariantCulture);
                XfRcBox.Text = (component.XfRcOhm / 1e3).ToString(
                    "0.#", CultureInfo.InvariantCulture);
                XfCp1Box.Text = (component.XfCp1F * 1e12).ToString(
                    "0.#", CultureInfo.InvariantCulture);
                XfCp2Box.Text = (component.XfCp2F * 1e12).ToString(
                    "0.#", CultureInfo.InvariantCulture);
                XfVratedBox.Text = component.XfVratedV.ToString(
                    "0.#", CultureInfo.InvariantCulture);
                SyncXfmrStateText(component);
            }
            // Round-69: the fuse datasheet row.
            bool isFuse = component.IsFuse;
            FuseRow.Visibility = isFuse
                ? Visibility.Visible : Visibility.Collapsed;
            if (isFuse)
            {
                FuseKindText.Text = part != null
                    ? part.Name : component.PartId;
                FuseInBox.Text = component.FuseInA.ToString(
                    "0.###", CultureInfo.InvariantCulture);
                FuseVratedBox.Text = component.FuseVratedV.ToString(
                    "0.#", CultureInfo.InvariantCulture);
                FuseRcoldBox.Text = component.FuseRcoldOhm.ToString(
                    "0.####", CultureInfo.InvariantCulture);
                FuseSlowCheck.IsChecked = component.FuseSlowBlow;
                SyncFuseStateText(component);
            }
            bool isDiode = component.IsDiode;
            DiodeRow.Visibility = isDiode
                ? Visibility.Visible : Visibility.Collapsed;
            if (isDiode)
            {
                // Round-4: family identity + colour dot + the three
                // editable ratings + the live junction line.
                DiodeKindText.Text = (part != null
                    ? part.Name : component.PartId)
                    + (string.IsNullOrEmpty(component.DiodeColor)
                        ? "" : " · " + component.DiodeColor);
                DiodeDot.Fill = new SolidColorBrush(
                    LedColorOf(component.DiodeColor));
                DiodeVrBox.Text = component.DiodeMaxReverseV
                    .ToString("0.###", CultureInfo.InvariantCulture);
                DiodeIfBox.Text = component.DiodeMaxCurrentA
                    .ToString("0.###", CultureInfo.InvariantCulture);
                DiodePowerBox.Text = component.DiodePowerW
                    .ToString("0.##", CultureInfo.InvariantCulture);
                SyncDiodeStateText(component);
            }
            if (isCap)
            {
                // Round-25: five families — find the stored type by
                // content (index ternaries went stale the moment the
                // list grew).
                int ti = 0;
                for (int k = 0; k < CapTypeBox.Items.Count; k++)
                {
                    ComboBoxItem cbi =
                        CapTypeBox.Items[k] as ComboBoxItem;
                    string ct = cbi != null
                        ? cbi.Content as string : null;
                    if (ct != null && ct == component.CapType)
                    {
                        ti = k;
                        break;
                    }
                }
                CapTypeBox.SelectedIndex = ti;
                CapEsrBox.Text = component.CapEsrOhm.ToString("0.####",
                    CultureInfo.InvariantCulture);
                CapRatedBox.Text = component.RatedVoltageV.ToString("0.#",
                    CultureInfo.InvariantCulture);
                CapLeakBox.Text = component.CapLeakOhm.ToString("0.###E+0",
                    CultureInfo.InvariantCulture);
                CapMaxTBox.Text = component.CapMaxTempC.ToString("0.#",
                    CultureInfo.InvariantCulture);
            }
            ConfigureSourcePanel(component);
            ConfigureMeterPanel(component);
            SyncPhysicalPanel(component);
            _syncingPanel = false;
            BuildCube(component);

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

        // ============================ physical part (round-19/21)

        private static readonly double[] TolValues =
            { 0.1, 0.25, 0.5, 1.0, 2.0, 5.0, 10.0, 20.0 };

        // Round-21: STANDARD packages only — the user cannot type
        // nonsense. Every model carries its own graphic AND its own
        // capacity (ChilaBoard-style naming: chip codes for SMD,
        // DIN axial bodies for through-hole).
        private static readonly string[] SmdModels =
            { "0201", "0402", "0603", "0805", "1206", "1210", "2010", "2512" };
        private static readonly double[] SmdWatts =
            { 0.05, 0.0625, 0.1, 0.125, 0.25, 0.5, 0.75, 1.0 };
        private static readonly string[] ThtModels =
            { "0204", "0207", "0207/10", "0207/13", "0411", "0515" };
        private static readonly double[] ThtWatts =
            { 0.125, 0.25, 0.5, 1.0, 2.0, 3.0 };
        private static readonly double[] WattValues =
            { 0.05, 0.0625, 0.1, 0.125, 0.25, 0.5, 0.75, 1.0, 2.0, 3.0,
              5.0, 10.0, 20.0 };
        private static readonly string[] NoModels = new string[0];
        // Round-24: capacitor families (ChilaBoard STEP names).
        private static readonly string[] CapThtModels =
            { "D5", "D6", "D8", "FILM-BOX", "TANT-DROP",
              "EL5x7", "EL6x7", "EL10x16", "EL10x25" };
        private static readonly string[] CapSmdModels =
            { "0402", "0603", "0805", "1206" };
        // Round-28: the inductor shelf lives in Core — every
        // ChilaBoard inductor STEP with its own parameter family
        // (PowerLabInductorModels). The window and the self-test
        // read the SAME lists.
        private static readonly string[] IndThtModels =
            PowerLabInductorModels.ThtKeys;
        private static readonly string[] IndSmdModels =
            PowerLabInductorModels.SmdKeys;
        // Round-65: transistor packages (TO-92 baked STEP, the
        // rest procedural in BuildCube until baked).
        private static readonly string[] TransistorModels =
            { "TO92", "TO220", "TO126", "SOT23" };
        private string _modelListMount;

        private static double StandardWatt(string model)
        {
            if (string.IsNullOrEmpty(model)) return 0.0;
            for (int i = 0; i < SmdModels.Length; i++)
                if (SmdModels[i] == model) return SmdWatts[i];
            for (int i = 0; i < ThtModels.Length; i++)
                if (ThtModels[i] == model) return ThtWatts[i];
            return 0.0;
        }

        private void SyncPhysicalPanel(SchematicComponent comp)
        {
            bool isResistor = comp != null && comp.PartId == "resistor";
            bool isCap = comp != null
                && (comp.PartId == "cap" || comp.PartId == "cap-pol"
                    || comp.PartId == "cap-var");
            bool isInd = comp != null && comp.PartId == "ind";
            bool isTrn = comp != null && (comp.IsTransistor
                || comp.IsIgbt || comp.IsTriac);
            Visibility rv = isResistor
                ? Visibility.Visible : Visibility.Collapsed;
            BandsLabel.Visibility = rv;
            BandBox.Visibility = rv;
            TolLabel.Visibility = rv;
            TolBox.Visibility = rv;
            WattLabel.Visibility = rv;
            WattBox.Visibility = rv;
            Visibility mv = isResistor || isCap || isInd || isTrn
                ? Visibility.Visible : Visibility.Collapsed;
            ModelLabel.Visibility = mv;
            ModelBox.Visibility = mv;
            if (comp == null) return;
            string mount = comp.Mount ?? "";
            MountBox.SelectedIndex =
                mount == "DIP" ? 1 : mount == "SMD" ? 2 : 0;

            // Model list follows the mount (rebuilt only on change so
            // the selection is not clobbered every sync).
            string listMount = (mount == "SMD" ? "SMD"
                : mount == "DIP" ? "DIP" : "")
                + (isCap ? "-cap" : isInd ? "-ind"
                    : isTrn ? "-trn" : "");
            if (_modelListMount != listMount)
            {
                ModelBox.Items.Clear();
                bool smd = mount == "SMD";
                string[] models = isCap
                    ? (smd ? CapSmdModels : CapThtModels)
                    : isInd
                        ? (smd ? IndSmdModels : IndThtModels)
                    : isTrn
                        ? TransistorModels
                    : smd ? SmdModels
                        : mount == "DIP" ? ThtModels : NoModels;
                for (int i = 0; i < models.Length; i++)
                    ModelBox.Items.Add(models[i]);
                _modelListMount = listMount;
            }
            if (ModelBox.Items.Count > 0)
            {
                string[] cur;
                if (isCap)
                    cur = mount == "SMD" ? CapSmdModels : CapThtModels;
                else if (isInd)
                    cur = mount == "SMD" ? IndSmdModels : IndThtModels;
                else if (isTrn)
                    cur = TransistorModels;
                else
                    cur = mount == "SMD" ? SmdModels : ThtModels;
                int mi = Array.IndexOf(cur, comp.Model3D ?? "");
                if (isInd && mi < 0)
                {
                    // A fresh inductor carries the shared "0207"
                    // default — adopt the shelf's first key so the
                    // graphic and the parameter family agree.
                    comp.Model3D = cur.Length > 0 ? cur[0] : "";
                    PowerLabInductorModels.Apply(comp);
                    mi = Array.IndexOf(cur, comp.Model3D ?? "");
                }
                if (isTrn && mi < 0)
                {
                    // Legacy sheet: the shared "0207" default is
                    // not a package — adopt the polarity default.
                    comp.Model3D = (comp.IsMosfet || comp.IsIgbt
                        || comp.IsTriac) ? "TO220" : "TO92";
                    mi = Array.IndexOf(cur, comp.Model3D ?? "");
                }
                ModelBox.SelectedIndex = mi >= 0 ? mi : 0;
            }

            if (isResistor)
            {
                BandBox.SelectedIndex = comp.BandCount == 5 ? 1 : 0;
                int ti = 5;   // 5 % default
                for (int i = 0; i < TolValues.Length; i++)
                {
                    if (Math.Abs(TolValues[i] - comp.TolerancePercent)
                        < 1e-9)
                    {
                        ti = i;
                        break;
                    }
                }
                TolBox.SelectedIndex = ti;

                int wi = -1;
                for (int i = 0; i < WattValues.Length; i++)
                {
                    if (Math.Abs(WattValues[i] - comp.RatedPowerW)
                        < 1e-9)
                    {
                        wi = i;
                        break;
                    }
                }
                if (wi >= 0) WattBox.SelectedIndex = wi;
                RatingText.Text = PowerLabGeometry.FormatEngineering(
                    comp.RatedPowerW, "W") + " · "
                    + (string.IsNullOrEmpty(comp.Model3D)
                        ? "no model" : comp.Model3D);
            }
            else if (isCap)
            {
                RatingText.Text = comp.RatedVoltageV.ToString("0.#",
                    CultureInfo.InvariantCulture) + " V · ESR "
                    + PowerLabGeometry.FormatEngineering(
                        comp.CapEsrOhm, "Ω") + " · ESL "
                    + PowerLabGeometry.FormatEngineering(
                        comp.CapEslH, "H") + " · "
                    + (string.IsNullOrEmpty(comp.Model3D)
                        ? "no model" : comp.Model3D);
            }
            else if (isInd)
            {
                // Round-62: the winding Cp and the value's SRF
                // ride along -- the two numbers that say where
                // this package stops being an inductor.
                string srfText = "";
                double lVal = PowerLabSimulationEngine
                    .ParseSpiceValue(comp.Value);
                if (lVal > 0.0 && comp.IndCpF > 0.0)
                    srfText = " · SRF " + PowerLabGeometry
                        .FormatEngineering(
                            1.0 / (2.0 * Math.PI
                                * Math.Sqrt(lVal * comp.IndCpF)),
                            "Hz");
                // Round-64: effective (turn-scaled) numbers --
                // the same ones the solve and the boxes use.
                double xEff = PowerLabInductorModels.TurnFactor(
                    lVal, comp.IndRefH);
                double isatEff = xEff > 0.0
                    ? comp.IndIsatA / xEff : comp.IndIsatA;
                RatingText.Text = PowerLabGeometry.FormatEngineering(
                    comp.IndDcrOhm * xEff, "Ω") + " DCR · "
                    + (isatEff > 0.0
                        ? "Isat " + PowerLabGeometry.FormatEngineering(
                            isatEff, "A")
                        : (string.Equals(comp.Model3D, "AIR-DIL-5",
                            StringComparison.Ordinal)
                            ? "saturation off (air core)" : "saturation off"))
                    + " · Irated "
                    + PowerLabGeometry.FormatEngineering(
                        comp.IndIratedA, "A") + " · Cp "
                    + (comp.IndCpF * 1e12).ToString("0.#",
                        CultureInfo.InvariantCulture) + " pF"
                    + srfText
                    + (string.IsNullOrEmpty(comp.Model3D)
                        ? "" : " · " + comp.Model3D);
            }
            else if (comp.IsSwitch)
            {
                RatingText.Text = PowerLabGeometry.FormatEngineering(
                        comp.SwitchRatedVoltageV, "V")
                    + " · " + PowerLabGeometry.FormatEngineering(
                        comp.SwitchRatedCurrentA, "A")
                    + " · " + PowerLabGeometry.FormatEngineering(
                        comp.SwitchContactROhm, "Ω")
                    + (comp.SwitchMomentary ? " · momentary" : " · latching")
                    + (string.IsNullOrEmpty(comp.Model3D)
                        ? "" : " · " + comp.Model3D);
            }
        }

        private SchematicComponent PhysicalComp()
        {
            if (_doc == null || _selectedComponentId == null)
                return null;
            return _doc.Sheet.FindComponent(_selectedComponentId);
        }

        private void OnMountChanged(object sender,
            SelectionChangedEventArgs e)
        {
            if (_syncingPanel) return;
            SchematicComponent comp = PhysicalComp();
            if (comp == null) return;
            int idx = MountBox.SelectedIndex;
            string mount = idx == 1 ? "DIP" : idx == 2 ? "SMD" : "";
            if ((comp.Mount ?? "") == mount) return;
            PushUndo();
            comp.Mount = mount;
            // A family pick lands on its STANDARD default model, and
            // the model sets the standard capacity (round-21).
            bool capPart = comp.PartId == "cap"
                || comp.PartId == "cap-pol"
                || comp.PartId == "cap-var";
            bool indPart = comp.PartId == "ind";
            string defModel = capPart
                ? (mount == "SMD" ? "0603"
                    : mount == "DIP" ? "D5" : "")
                : indPart
                ? (mount == "SMD" ? "IND0603"
                    : mount == "DIP" ? "L6-8-3" : "")
                : mount == "SMD" ? "0805"
                    : mount == "DIP" ? "0207" : "";
            comp.Model3D = defModel;
            if (!capPart && !indPart)
                comp.RatedPowerW = StandardWatt(defModel);
            if (indPart) PowerLabInductorModels.Apply(comp);
            // Round-62: the package pick owns the capacitor's
            // ESL (PowerLabCapacitorModels) -- mount change lands
            // on the mount's standard package, ESL follows it.
            if (capPart) PowerLabCapacitorModels.Apply(comp);
            MarkDirty(true);
            SyncPhysicalPanel(comp);
            BuildCube(comp);
            if (capPart)
            {
                SetStatus(mount.Length == 0
                    ? "Mount cleared — no cap model."
                    : comp.Designator + ": " + mount + ", cap model "
                        + defModel + " (ChilaBoard STEP).");
                return;
            }
            if (indPart)
            {
                SetStatus(mount.Length == 0
                    ? "Mount cleared — no inductor model."
                    : comp.Designator + ": " + mount + ", inductor model "
                        + defModel + " (ChilaBoard STEP).");
                return;
            }
            SetStatus(mount.Length == 0
                ? "Mount cleared — no model, no rating, no burn."
                : comp.Designator + ": " + mount + ", model "
                    + defModel + " ("
                    + PowerLabGeometry.FormatEngineering(
                        comp.RatedPowerW, "W")
                    + " standard rating).");
        }

        private void OnModelChanged(object sender,
            SelectionChangedEventArgs e)
        {
            if (_syncingPanel) return;
            SchematicComponent comp = PhysicalComp();
            if (comp == null) return;
            bool capPart = comp.PartId == "cap"
                || comp.PartId == "cap-pol"
                || comp.PartId == "cap-var";
            bool indPart = comp.PartId == "ind";
            if (!capPart && !indPart
                && comp.PartId != "resistor") return;
            string model = ModelBox.SelectedItem as string;
            if (model == comp.Model3D) return;
            // An empty capacitor model is a real "no package" choice;
            // other part families retain their existing no-op behavior.
            if (string.IsNullOrEmpty(model) && !capPart) return;
            if (capPart && !string.IsNullOrEmpty(model)
                && !PowerLabCapacitorModels.IsCapacitorModel(model))
            {
                SetStatus("Unknown capacitor package '" + model
                    + "' — previous model and ESL retained.");
                return;
            }
            PushUndo();
            comp.Model3D = model;
            if (!capPart && !indPart)
                comp.RatedPowerW = StandardWatt(model);
            // Round-28: the model picker IS the parameter picker —
            // DCR / Isat / Irated / MaxT / winding CpF all follow
            // the package you see.
            bool indApplied = indPart && PowerLabInductorModels.Apply(comp);
            // Round-62: the package pick owns the capacitor's
            // ESL -- model change lands the package inductance.
            bool capApplied = capPart
                && PowerLabCapacitorModels.Apply(comp);
            MarkDirty(true);
            SyncPhysicalPanel(comp);
            BuildCube(comp);
            if (capPart)
            {
                if (string.IsNullOrEmpty(model))
                {
                    SetStatus(comp.Designator
                        + ": capacitor package cleared; ESL cleared.");
                    return;
                }
                SetStatus(comp.Designator + ": cap model " + model
                    + " — ChilaBoard STEP graphic"
                    + (capApplied
                        ? "; ESL follows the package ("
                            + PowerLabGeometry.FormatEngineering(
                                comp.CapEslH, "H") + ")."
                        : "; package is not in the ESL table."));
                return;
            }
            if (indPart)
            {
                SetStatus(comp.Designator + ": inductor model "
                    + model + (indApplied
                        ? " — parameters applied (DCR · Isat · Irated"
                            + " · MaxT · winding C)"
                        : " — ChilaBoard STEP graphic."));
                return;
            }
            SetStatus(comp.Designator + ": model " + model
                + " — its own graphic, its standard "
                + PowerLabGeometry.FormatEngineering(
                    comp.RatedPowerW, "W")
                + " capacity sets the burn threshold.");
        }

        private void OnWattChanged(object sender,
            SelectionChangedEventArgs e)
        {
            if (_syncingPanel) return;
            SchematicComponent comp = PhysicalComp();
            if (comp == null || comp.PartId != "resistor") return;
            int idx = WattBox.SelectedIndex;
            if (idx < 0 || idx >= WattValues.Length) return;
            double w = WattValues[idx];
            if (Math.Abs(comp.RatedPowerW - w) < 1e-12) return;
            PushUndo();
            comp.RatedPowerW = w;
            MarkDirty();
            RatingText.Text = PowerLabGeometry.FormatEngineering(
                comp.RatedPowerW, "W") + " · "
                + (string.IsNullOrEmpty(comp.Model3D)
                    ? "no model" : comp.Model3D);
            SetStatus(comp.Designator + ": "
                + PowerLabGeometry.FormatEngineering(w, "W")
                + " standard rating — burns above "
                + PowerLabGeometry.FormatEngineering(
                    w * (1.0 - comp.TolerancePercent / 100.0), "W")
                + ".");
        }

        private void OnBandChanged(object sender,
            SelectionChangedEventArgs e)
        {
            if (_syncingPanel) return;
            SchematicComponent comp = PhysicalComp();
            if (comp == null || comp.PartId != "resistor") return;
            int bands = BandBox.SelectedIndex == 1 ? 5 : 4;
            if (comp.BandCount == bands) return;
            PushUndo();
            comp.BandCount = bands;
            MarkDirty();
            BuildCube(comp);
            SetStatus(comp.Designator + ": "
                + bands.ToString(CultureInfo.InvariantCulture)
                + "-band color code.");
        }

        private void OnTolChanged(object sender,
            SelectionChangedEventArgs e)
        {
            if (_syncingPanel) return;
            SchematicComponent comp = PhysicalComp();
            if (comp == null || comp.PartId != "resistor") return;
            int idx = TolBox.SelectedIndex;
            if (idx < 0 || idx >= TolValues.Length) return;
            double tol = TolValues[idx];
            if (Math.Abs(comp.TolerancePercent - tol) < 1e-12) return;
            PushUndo();
            comp.TolerancePercent = tol;
            MarkDirty();
            BuildCube(comp);
            SetStatus(comp.Designator + ": tolerance "
                + tol.ToString("0.##", CultureInfo.InvariantCulture)
                + " % — burn at rating x (1 - "
                + tol.ToString("0.##", CultureInfo.InvariantCulture)
                + " %).");
        }

        // ---------------------------------------------------- the cube
        private bool _cubeDrag;
        private int _cubeMode;    // 1 = rotate (right), 2 = zoom (left)
        private Point _cubeLast;
        private double _cubeDist = 11.0;
        // Round-24: auto-fit distance of the CURRENT model — zoom
        // range is relative to it so big packages (0515) always fit
        // and fine zoom has room at both ends.
        private double _cubeFit = 11.0;
        private PerspectiveCamera _cubeCam;
        private readonly AxisAngleRotation3D _cubeRotY =
            new AxisAngleRotation3D(new Vector3D(0, 1, 0), 45);
        private readonly AxisAngleRotation3D _cubeRotX =
            new AxisAngleRotation3D(new Vector3D(1, 0, 0), -22);

        private void OnCubeMouseDown(object sender,
            MouseButtonEventArgs e)
        {
            _cubeDrag = true;
            // Owner's split: LEFT drag = zoom, RIGHT drag = rotate.
            _cubeMode = e.ChangedButton == MouseButton.Left ? 2 : 1;
            _cubeLast = e.GetPosition(CubeBorder);
            CubeBorder.CaptureMouse();
            e.Handled = true;
        }

        private void OnCubeMouseUp(object sender,
            MouseButtonEventArgs e)
        {
            _cubeDrag = false;
            _cubeMode = 0;
            if (CubeBorder.IsMouseCaptured)
                CubeBorder.ReleaseMouseCapture();
            e.Handled = true;
        }

        private void OnCubeMouseMove(object sender, MouseEventArgs e)
        {
            if (!_cubeDrag) return;
            Point p = e.GetPosition(CubeBorder);
            double dx = p.X - _cubeLast.X;
            double dy = p.Y - _cubeLast.Y;
            _cubeLast = p;
            if (_cubeMode == 2)
            {
                _cubeDist = Math.Max(_cubeFit * 0.35,
                    Math.Min(_cubeFit * 3.2,
                        _cubeDist + dy * 0.05));
                UpdateCubeCamera();
            }
            else
            {
                _cubeRotY.Angle += dx * 0.6;
                _cubeRotX.Angle = Math.Max(-80.0,
                    Math.Min(80.0, _cubeRotX.Angle + dy * 0.6));
            }
            e.Handled = true;
        }

        private void OnCubeWheel(object sender,
            MouseWheelEventArgs e)
        {
            _cubeDist = Math.Max(_cubeFit * 0.35,
                Math.Min(_cubeFit * 3.2,
                    _cubeDist - e.Delta * 0.006));
            UpdateCubeCamera();
            e.Handled = true;
        }

        /// <summary>Pull the camera back along a slight top angle —
        /// the part sits smaller in the frame (the owner: «زومش
        /// زیاده») and the elevation makes the depth read as a solid,
        /// not a flat rectangle.</summary>
        private void UpdateCubeCamera()
        {
            if (_cubeCam == null) return;
            // Round-69 follow-up: the clip planes follow the fit
            // distance, so a huge frame (EI86) never clips and a
            // 0402 keeps depth precision (the owner: big parts
            // overflowed the zoom-out, small ones smeared).
            _cubeCam.NearPlaneDistance = Math.Max(0.05, _cubeDist * 0.01);
            _cubeCam.FarPlaneDistance = _cubeDist * 50.0 + 1000.0;
            _cubeCam.Position = new Point3D(0,
                _cubeDist * 0.16, -_cubeDist);
            _cubeCam.LookDirection = new Vector3D(0,
                -_cubeDist * 0.16, _cubeDist);
            _cubeCam.UpDirection = new Vector3D(0, 1, 0);
        }

        private static readonly Brush[] BandColors =
        {
            Brushes.Black,    // 0
            Brushes.Brown,    // 1
            Brushes.Red,      // 2
            Brushes.Orange,   // 3
            Brushes.Yellow,   // 4
            Brushes.Green,    // 5
            Brushes.Blue,     // 6
            Brushes.Violet,   // 7
            Brushes.Gray,     // 8
            Brushes.White,    // 9
            Brushes.Gold,     // 10 multiplier x0.1 / tol 5 %
            Brushes.Silver    // 11 multiplier x0.01 / tol 10 %
        };

        // Standard package dimensions (mm) — the graphic follows the
        // CHOSEN model, so a 1206 never pretends to be a 0402.
        private static void SmdDims(string m,
            out double l, out double w, out double h)
        {
            switch (m)
            {
                case "0201": l = 0.6; w = 0.3; h = 0.3; break;
                case "0402": l = 1.0; w = 0.5; h = 0.5; break;
                case "0603": l = 1.6; w = 0.8; h = 0.8; break;
                case "1206": l = 3.2; w = 1.6; h = 0.55; break;
                case "1210": l = 3.2; w = 2.5; h = 0.55; break;
                case "2010": l = 5.0; w = 2.5; h = 0.55; break;
                case "2512": l = 6.3; w = 3.2; h = 0.55; break;
                default: l = 2.0; w = 1.25; h = 0.6; break;  // 0805
            }
        }

        private static void ThtDims(string m, out double l, out double d)
        {
            switch (m)
            {
                case "0204": l = 4.0; d = 1.8; break;
                case "0207/10": l = 10.0; d = 3.5; break;
                case "0207/13": l = 13.0; d = 5.0; break;
                case "0411": l = 11.0; d = 4.0; break;
                case "0515": l = 15.0; d = 5.0; break;
                default: l = 6.3; d = 2.5; break;        // 0207
            }
        }

        /// <summary>Value + band count + tolerance → the color-code
        /// band brushes (digits, multiplier, tolerance band).</summary>
        private static List<Brush> ResistorBandBrushes(SchematicComponent comp)
        {
            var bands = new List<Brush>();
            double ohm = PowerLabSimulationEngine.ParseSpiceValue(
                comp.Value);
            if (double.IsNaN(ohm) || ohm <= 0.0) ohm = 1000.0;
            int digits = comp.BandCount == 5 ? 3 : 2;
            int e = (int)Math.Floor(Math.Log10(ohm)) - (digits - 1);
            double scaled = Math.Round(ohm / Math.Pow(10, e));
            if (scaled >= Math.Pow(10, digits))
            {
                scaled /= 10.0;
                e++;
            }
            int s = (int)scaled;
            var digs = new int[digits];
            for (int i = digits - 1; i >= 0; i--)
            {
                digs[i] = s % 10;
                s /= 10;
            }
            for (int i = 0; i < digits; i++)
                bands.Add(BandColors[digs[i]]);
            // multiplier: 0..9 direct, -1 gold, -2 silver, clamp rest
            int mi = e >= 0 && e <= 9 ? e : e == -1 ? 10 : e == -2 ? 11 : 9;
            bands.Add(BandColors[mi]);
            // tolerance band (20 % = no band on a 4-band code)
            double tol = comp.TolerancePercent;
            int ti = tol <= 0.1 ? 7 : tol <= 0.25 ? 6 : tol <= 0.5 ? 5
                : tol <= 1.0 ? 1 : tol <= 2.0 ? 2 : tol <= 5.0 ? 10
                : tol <= 10.0 ? 11 : -1;
            if (ti >= 0) bands.Add(BandColors[ti]);
            return bands;
        }

        private static void AddBox(MeshGeometry3D m,
            double cx, double cy, double cz,
            double sx, double sy, double sz)
        {
            double x0 = cx - sx / 2, x1 = cx + sx / 2;
            double y0 = cy - sy / 2, y1 = cy + sy / 2;
            double z0 = cz - sz / 2, z1 = cz + sz / 2;
            var v = new[]
            {
                new Point3D(x0, y0, z0), new Point3D(x1, y0, z0),
                new Point3D(x1, y1, z0), new Point3D(x0, y1, z0),
                new Point3D(x0, y0, z1), new Point3D(x1, y0, z1),
                new Point3D(x1, y1, z1), new Point3D(x0, y1, z1)
            };
            int[][] quads =
            {
                new[] { 0, 1, 2, 3 }, new[] { 5, 4, 7, 6 },
                new[] { 4, 0, 3, 7 }, new[] { 1, 5, 6, 2 },
                new[] { 3, 2, 6, 7 }, new[] { 4, 5, 1, 0 }
            };
            for (int q = 0; q < quads.Length; q++)
            {
                int[] c = quads[q];
                int i0 = m.Positions.Count;
                m.Positions.Add(v[c[0]]);
                m.Positions.Add(v[c[1]]);
                m.Positions.Add(v[c[2]]);
                m.Positions.Add(v[c[0]]);
                m.Positions.Add(v[c[2]]);
                m.Positions.Add(v[c[3]]);
                for (int k = 0; k < 6; k++) m.TriangleIndices.Add(i0 + k);
                Vector3D u = v[c[1]] - v[c[0]];
                Vector3D w = v[c[2]] - v[c[0]];
                Vector3D n = Vector3D.CrossProduct(u, w);
                if (n.LengthSquared < 1e-12) n = new Vector3D(0, 0, 1);
                n.Normalize();
                for (int k = 0; k < 6; k++) m.Normals.Add(n);
            }
        }

        /// <summary>Round-65: procedural transistor packages for
        /// the keys ChilaBoard has not baked (TO-220/TO-126/
        /// SOT-23; TO-92 is a real STEP and only reaches here if
        /// the bake ever misses). Proportions from the packages'
        /// headline dimensions — black epoxy body, tinned-silver
        /// tab/legs — honest stand-ins, never the placeholder.</summary>
        private static void AddTransistorProcedural(
            Model3DGroup body, string pkg)
        {
            Brush epoxy = Brushes.Black;
            Brush tin = Brushes.Silver;
            if (pkg == "SOT23")
            {
                // SOT-23: flat 2.9 x 2.4 mm body, gull-wing legs.
                body.Children.Add(BoxModel(0, 0.55, 0,
                    2.9, 1.1, 2.4, epoxy));
                double[] lx = { -0.95, 0.0, 0.95 };
                for (int i = 0; i < lx.Length; i++)
                {
                    body.Children.Add(BoxModel(lx[i], 0.35, 1.55,
                        0.45, 0.16, 0.9, tin));
                    body.Children.Add(BoxModel(lx[i], 0.12, 1.95,
                        0.45, 0.5, 0.16, tin));
                }
                return;
            }
            if (pkg == "TO126")
            {
                body.Children.Add(BoxModel(0, 1.5, 0,
                    3.4, 4.4, 1.8, epoxy));
                body.Children.Add(BoxModel(0, 3.9, 0,
                    3.4, 0.5, 1.8, epoxy));
                double[] lx2 = { -1.05, 0.0, 1.05 };
                for (int i = 0; i < lx2.Length; i++)
                    body.Children.Add(BoxModel(lx2[i], -1.6, 0,
                        0.62, 3.4, 0.24, tin));
                return;
            }
            if (pkg == "TO220")
            {
                // Body + shoulder + mounting tab + three legs.
                body.Children.Add(BoxModel(0, 1.1, 0,
                    4.4, 5.0, 1.9, epoxy));
                body.Children.Add(BoxModel(0, -1.7, 0,
                    4.4, 1.2, 2.2, epoxy));
                body.Children.Add(BoxModel(0, 4.1, -0.55,
                    4.4, 1.5, 0.55, tin));
                double[] lx3 = { -1.45, 0.0, 1.45 };
                for (int i = 0; i < lx3.Length; i++)
                    body.Children.Add(BoxModel(lx3[i], -3.6, 0,
                        0.68, 3.2, 0.26, tin));
                return;
            }
            // TO92 fallback: epoxy body, three wire legs.
            body.Children.Add(BoxModel(0, 1.5, 0,
                3.1, 3.6, 1.9, epoxy));
            double[] lx4 = { -0.95, 0.0, 0.95 };
            for (int i = 0; i < lx4.Length; i++)
                body.Children.Add(BoxModel(lx4[i], -1.7, 0,
                    0.4, 3.2, 0.4, tin));
        }

        /// <summary>Round-67: the DIP-8 package every discrete
        /// op-amp ships in (real proportions: 9.5 x 6.35 mm body,
        /// 2.54 mm pitch, pin-1 notch + dot). Procedural until its
        /// ChilaBoard STEP bakes — same fallback law as TO-220.</summary>

        /// <summary>Round-69: SOT-23-5 procedural package (the
        /// MCP6001's real body): 2.9 × 1.1 × 2.8 mm epoxy, three
        /// leads one side, two the other (mm, the DIP precedent).</summary>
        private static void AddSot235Procedural(Model3DGroup body)
        {
            Brush epoxy = Brushes.Black;
            Brush tin = Brushes.Silver;
            body.Children.Add(BoxModel(0, 1.7, 0, 2.9, 1.1, 2.8, epoxy));
            double[] xs3 = { -0.95, 0.0, 0.95 };
            for (int i = 0; i < 3; i++)
                body.Children.Add(BoxModel(xs3[i], 0.75, 1.8,
                    0.5, 1.3, 0.9, tin));
            for (int i = 0; i < 2; i++)
                body.Children.Add(BoxModel(xs3[i] + 0.48, 0.75, -1.8,
                    0.5, 1.3, 0.9, tin));
        }

        /// <summary>Round-69: a torus segment around the X axis
        /// (ring radius rr, tube radius tube, arc a0..a0+len in
        /// the YZ plane) — the CMC/shared-choke builder.</summary>
        private static GeometryModel3D TorusModel(double cx, double cy,
            double cz, double rr, double tube, double a0, double len,
            Brush color)
        {
            const int segU = 40, segV = 14;
            var mesh = new MeshGeometry3D();
            for (int i = 0; i <= segU; i++)
            {
                double a = a0 + len * i / segU;
                double ca = Math.Cos(a), sa = Math.Sin(a);
                for (int j = 0; j <= segV; j++)
                {
                    double b = 2.0 * Math.PI * j / segV;
                    double rad = rr + tube * Math.Cos(b);
                    mesh.Positions.Add(new Point3D(
                        cx + tube * Math.Sin(b),
                        cy + rad * ca, cz + rad * sa));
                    mesh.Normals.Add(new Vector3D(
                        Math.Sin(b), Math.Cos(b) * ca, Math.Cos(b) * sa));
                }
            }
            for (int i = 0; i < segU; i++)
            {
                for (int j = 0; j < segV; j++)
                {
                    int p00 = i * (segV + 1) + j;
                    int p10 = (i + 1) * (segV + 1) + j;
                    mesh.TriangleIndices.Add(p00);
                    mesh.TriangleIndices.Add(p10);
                    mesh.TriangleIndices.Add(p00 + 1);
                    mesh.TriangleIndices.Add(p10);
                    mesh.TriangleIndices.Add(p10 + 1);
                    mesh.TriangleIndices.Add(p00 + 1);
                }
            }
            var mat = new MaterialGroup();
            mat.Children.Add(new DiffuseMaterial(color));
            return new GeometryModel3D(mesh, mat);
        }

        /// <summary>Round-69: transformer/choke bodies in real
        /// frame proportions (mm): EI laminate stack with the
        /// copper window bulging fore and aft, top label plate
        /// and a 2+2 pin row; EE ferrite E-halves around a black
        /// bobbin with the gap tape strap; the CMC ferrite
        /// toroid standing on four pins with copper winding
        /// bands. The envelope is each frame's datasheet size.</summary>
        private static void AddXfmrProcedural(Model3DGroup body,
            SchematicComponent comp)
        {
            string kind = comp.XfmrBodyKind ?? "";
            Brush tin = Brushes.Silver;
            Brush copper = new SolidColorBrush(
                Color.FromRgb(0x8A, 0x52, 0x20));
            if (kind == "CMC")
            {
                Brush ferrite = new SolidColorBrush(
                    Color.FromRgb(0x3B, 0x3B, 0x40));
                double rr = 9.0 * 0.42, tube = 3.4 * 0.42;
                double torCy = rr + tube + 1.4 * 0.42;
                body.Children.Add(TorusModel(0, torCy, 0,
                    rr, tube, 0.0, 2.0 * Math.PI, ferrite));
                for (int k = 0; k < 4; k++)
                {
                    double a0 = k * Math.PI / 2.0 + 0.35;
                    body.Children.Add(TorusModel(0, torCy, 0,
                        rr, tube + 0.28, a0, 0.85, copper));
                }
                double[] pxs = { -(tube + 1.2), tube + 1.2 };
                double[] pzs = { -rr * 0.55, rr * 0.55 };
                for (int i = 0; i < pxs.Length; i++)
                    for (int j = 0; j < pzs.Length; j++)
                        body.Children.Add(BoxModel(pxs[i], 0.46, pzs[j],
                            0.38, 1.0, 0.59, tin));
                return;
            }
            double w, h, d;
            bool ee = kind.StartsWith("EE", StringComparison.Ordinal);
            if (kind == "EI30") { w = 30; h = 20; d = 17; }
            else if (kind == "EI38") { w = 38; h = 24; d = 20; }
            else if (kind == "EI66") { w = 66; h = 42; d = 30; }
            else if (kind == "EI86") { w = 86; h = 52; d = 38; }
            else if (kind == "EE16") { w = 16; h = 12; d = 13; }
            else if (kind == "EE25") { w = 25; h = 21; d = 13; }
            else if (kind == "EE42") { w = 42; h = 34; d = 20; }
            else { w = 48; h = 30; d = 24; } // EI48 + generic
            // Round-69 follow-up: the shared 0.42 visual scale
            // (the STEP manifest's law) — at true mm an EI86
            // dwarfed the cube; at 0.42 every body sits in the
            // same visual family as the baked STEPs.
            w *= 0.42; h *= 0.42; d *= 0.42;
            double baseY = 2.2 * 0.42;
            double cy = baseY + h / 2.0;
            if (ee)
            {
                Brush ferrite = new SolidColorBrush(
                    Color.FromRgb(0x3B, 0x3B, 0x40));
                Brush tape = new SolidColorBrush(
                    Color.FromRgb(0x9A, 0x8F, 0x7A));
                body.Children.Add(BoxModel(0, cy, 0,
                    w * 0.54, h * 0.82, d * 0.88, Brushes.Black));
                body.Children.Add(BoxModel(0, cy + h * 0.42, 0,
                    w, h * 0.17, d, ferrite));
                body.Children.Add(BoxModel(0, cy - h * 0.42, 0,
                    w, h * 0.17, d, ferrite));
                body.Children.Add(BoxModel(-(w / 2.0 - w * 0.09), cy, 0,
                    w * 0.18, h * 0.7, d, ferrite));
                body.Children.Add(BoxModel(w / 2.0 - w * 0.09, cy, 0,
                    w * 0.18, h * 0.7, d, ferrite));
                body.Children.Add(BoxModel(0, cy, 0,
                    w * 0.13, h * 0.99, d * 1.01, tape));
            }
            else
            {
                Brush lam = new SolidColorBrush(
                    Color.FromRgb(0x8E, 0x97, 0xA0));
                body.Children.Add(BoxModel(0, cy, 0, w, h, d, lam));
                body.Children.Add(BoxModel(0, cy, d / 2.0 + 0.38,
                    w * 0.6, h * 0.74, 0.76, copper));
                body.Children.Add(BoxModel(0, cy, -d / 2.0 - 0.38,
                    w * 0.6, h * 0.74, 0.76, copper));
                body.Children.Add(BoxModel(0, baseY + h + 0.15, 0,
                    w * 0.68, 0.29, d * 0.68, Brushes.Bisque));
            }
            double[] pinXs = { -w * 0.34, -w * 0.19, w * 0.19, w * 0.34 };
            for (int i = 0; i < pinXs.Length; i++)
                body.Children.Add(BoxModel(pinXs[i], 0.46, 0,
                    0.42, 0.92, d * 0.42, tin));
        }

        /// <summary>Round-69: fuse bodies — the 5×20 glass
        /// cartridge (pale tube, nickel end caps, through-leads;
        /// a blown element scorches the tube middle and darkens
        /// the caps) and the 1206 chip fuse (ceramic block,
        /// silver terminations, black witness scar when open).</summary>
        private static void AddFuseProcedural(Model3DGroup body,
            SchematicComponent comp)
        {
            string kind = comp.FuseBodyKind ?? "GLASS52";
            Brush tin = Brushes.Silver;
            if (kind == "SMD1206")
            {
                Brush ceramic = new SolidColorBrush(
                    Color.FromRgb(0xE8, 0xE6, 0xDF));
                body.Children.Add(BoxModel(0, 0.4, 0,
                    1.34, 0.8, 0.67, ceramic));
                body.Children.Add(BoxModel(-0.61, 0.4, 0,
                    0.21, 0.82, 0.69, tin));
                body.Children.Add(BoxModel(0.61, 0.4, 0,
                    0.21, 0.82, 0.69, tin));
                if (comp.Burned)
                    body.Children.Add(BoxModel(0, 0.43, 0,
                        0.63, 0.84, 0.5, Brushes.Black));
                return;
            }
            Brush glass = new SolidColorBrush(
                Color.FromRgb(0xC7, 0xDE, 0xE4));
            Brush capMetal = comp.Burned ? Brushes.DimGray : tin;
            // 0.42 visual scale (the STEP manifest's law).
            body.Children.Add(BandCylinder(-3.0, 3.0, 1.05, glass));
            body.Children.Add(BandCylinder(-4.0, -3.0, 1.07, capMetal));
            body.Children.Add(BandCylinder(3.0, 4.0, 1.07, capMetal));
            body.Children.Add(BoxModel(-4.7, 0, 0, 1.34, 0.21, 0.38, tin));
            body.Children.Add(BoxModel(4.7, 0, 0, 1.34, 0.21, 0.38, tin));
            if (comp.Burned)
                body.Children.Add(BandCylinder(-0.46, 0.46, 1.06,
                    Brushes.Black));
        }

        // ======================================= R83 family bodies

        /// <summary>R83: a torus arc — the toroid's core ring and
        /// its winding wraps. flat=true rings in the XZ plane (a
        /// toroid lying on the board); flat=false rings in YZ
        /// (a solenoid stacked along +X). Partial arcs are allowed
        /// (theta0..theta1) so the copper wraps sit ON the core.</summary>
        private static GeometryModel3D TorusArc(double cx, double cy,
            double cz, double r, double tube, double theta0,
            double theta1, Brush brush, bool flat)
        {
            // flat=true: the ring lies in the XZ plane (a toroid
            // sitting on the board). flat=false: the ring stands in
            // the YZ plane (a solenoid turn stacked along +X).
            const int seg = 24, side = 8;
            var mesh = new MeshGeometry3D();
            int stride = side + 1;
            for (int s = 0; s <= seg; s++)
            {
                double th = theta0 + (theta1 - theta0) * s / seg;
                for (int t = 0; t <= side; t++)
                {
                    double ph = 2.0 * Math.PI * t / side;
                    double ring = r + Math.Cos(ph) * tube;
                    mesh.Positions.Add(flat
                        ? new Point3D(
                            cx + ring * Math.Cos(th),
                            cy + Math.Sin(ph) * tube,
                            cz + ring * Math.Sin(th))
                        : new Point3D(
                            cx + Math.Cos(ph) * tube,
                            cy + ring * Math.Cos(th),
                            cz + ring * Math.Sin(th)));
                }
            }
            for (int s = 0; s < seg; s++)
            {
                for (int t = 0; t < side; t++)
                {
                    int i0 = s * stride + t, i1 = i0 + 1;
                    int i2 = (s + 1) * stride + t, i3 = i2 + 1;
                    mesh.TriangleIndices.Add(i0);
                    mesh.TriangleIndices.Add(i2);
                    mesh.TriangleIndices.Add(i1);
                    mesh.TriangleIndices.Add(i1);
                    mesh.TriangleIndices.Add(i2);
                    mesh.TriangleIndices.Add(i3);
                }
            }
            mesh.Freeze();
            var m = new GeometryModel3D(mesh,
                new DiffuseMaterial(brush));
            m.Freeze();
            return m;
        }

        /// <summary>R83: the cap silhouettes the ChilaBoard bake does
        /// not carry — the film BOX (flat epoxy slab, the family's
        /// real shape) and the solid-tantalum teardrop with its
        /// polarity band. The graphic follows the dielectric.</summary>
        private static void AddCapProcedural(Model3DGroup body,
            string key)
        {
            const double k = 0.42;
            Brush tin = Brushes.Silver;
            if (key == "TANT-DROP")
            {
                // solid tantalum: the purple epoxy teardrop —
                // box body + rounded nose + the polarity band.
                Brush purple = new SolidColorBrush(
                    Color.FromRgb(0xB0, 0x6A, 0xC4));
                double l = 6.4 * k, h = 3.4 * k, w = 4.0 * k;
                body.Children.Add(BoxModel(0, h / 2 + 0.2, 0,
                    l, h, w, purple));
                body.Children.Add(BoxModel(l * 0.40, h / 2 + 0.2, 0,
                    l * 0.26, h * 0.82, w * 0.82, purple));
                body.Children.Add(BoxModel(-l * 0.30, h / 2 + 0.2, 0,
                    l * 0.12, h * 1.02, w * 1.02, Brushes.Wheat));
                body.Children.Add(BoxModel(-l / 2 - 1.2, 0.16, 0,
                    2.2, 0.32, 0.7, tin));
                body.Children.Add(BoxModel(l / 2 + 1.2, 0.16, 0,
                    2.2, 0.32, 0.7, tin));
                return;
            }
            if (key == "FILM-BOX")
            {
                // polyester film: the flat rectangular epoxy box,
                // wider than tall, with the light top face.
                Brush shell = new SolidColorBrush(
                    Color.FromRgb(0x2C, 0x3A, 0x52));
                Brush face = new SolidColorBrush(
                    Color.FromRgb(0xD8, 0xDC, 0xE4));
                double l = 10.0 * k, h = 5.0 * k, w = 6.4 * k;
                body.Children.Add(BoxModel(0, h / 2 + 0.2, 0,
                    l, h, w, shell));
                body.Children.Add(BoxModel(0, h + 0.24, 0,
                    l * 0.96, 0.12, w * 0.92, face));
                body.Children.Add(BoxModel(-l / 2 - 1.2, 0.16, 0,
                    2.2, 0.32, 0.6, tin));
                body.Children.Add(BoxModel(l / 2 + 1.2, 0.16, 0,
                    2.2, 0.32, 0.6, tin));
                return;
            }
            // generic ceramic disc (the D5 silhouette, procedural)
            Brush disc = new SolidColorBrush(
                Color.FromRgb(0xC8, 0xA8, 0x60));
            if (key == "CAPVAR")
            {
                // variable ceramic: the disc with the adjusting
                // screw through its face centre (brass slotted
                // head) -- the part you actually turn.
                Brush brass = new SolidColorBrush(
                    Color.FromRgb(0xB8, 0x9A, 0x40));
                body.Children.Add(CappedCylinder(0, 0, 0, 0,
                    -2.0, 2.0, 1.9, disc));
                body.Children.Add(CappedCylinder(0, 0, 0, 0,
                    2.0, 2.55, 0.55, brass));
                body.Children.Add(BoxModel(2.56, 0, 0,
                    0.1, 0.18, 0.85, Brushes.DimGray));
                body.Children.Add(BoxModel(-3.3, -1.1, 0,
                    1.8, 0.3, 0.5, tin));
                body.Children.Add(BoxModel(3.3, -1.1, 0,
                    1.8, 0.3, 0.5, tin));
                return;
            }
            body.Children.Add(BandCylinder(-2.2, 2.2, 2.0, disc));
            body.Children.Add(BoxModel(-3.6, 0.16, 0, 1.6, 0.3, 0.5, tin));
            body.Children.Add(BoxModel(3.6, 0.16, 0, 1.6, 0.3, 0.5, tin));
        }

        /// <summary>R83: the inductor family gaps — iron-powder and
        /// ferrite toroids (real rings with copper wraps), the
        /// air-core solenoid (rings and NOTHING inside), the
        /// shielded drum.</summary>
        private static void AddInductorProcedural(Model3DGroup body,
            string key)
        {
            const double k = 0.42;
            Brush tin = Brushes.Silver;
            Brush copper = new SolidColorBrush(
                Color.FromRgb(0xC4, 0x7A, 0x3A));
            if (key == "AIR-DIL-5")
            {
                // air-core solenoid: copper rings along +X, hollow.
                double l = 12.0 * k, r = 5.0 * k, lead = 1.2;
                for (int i = 0; i < 6; i++)
                {
                    double x = -l / 2 + l * i / 5.0;
                    body.Children.Add(TorusArc(0, 0, x, r, 0.9 * k,
                        0, 2.0 * Math.PI, copper, false));
                }
                body.Children.Add(BoxModel(-l / 2 - lead, 0, 0,
                    lead * 2, 0.3, 0.5, tin));
                body.Children.Add(BoxModel(l / 2 + lead, 0, 0,
                    lead * 2, 0.3, 0.5, tin));
                return;
            }
            if (key == "TOR-IRON-13" || key == "TOR-FE-14")
            {
                // toroid lying flat: the core ring + five copper
                // wraps riding on it; iron-powder is red-brown,
                // ferrite is dark gray.
                bool iron = key == "TOR-IRON-13";
                Brush core = iron
                    ? new SolidColorBrush(Color.FromRgb(0xB0, 0x5A, 0x30))
                    : new SolidColorBrush(Color.FromRgb(0x4A, 0x4A, 0x50));
                double r = 6.0 * k, tube = 2.6 * k;
                body.Children.Add(TorusArc(0, tube + 0.2, 0, r, tube,
                    0, 2.0 * Math.PI, core, true));
                for (int i = 0; i < 5; i++)
                {
                    double a = 2.0 * Math.PI * i / 5.0 + 0.15;
                    body.Children.Add(TorusArc(0, tube + 0.2, 0, r,
                        tube * 1.14, a, a + 0.62, copper, true));
                }
                body.Children.Add(BoxModel(r + tube + 1.0, 0.16, 0,
                    1.8, 0.3, 0.5, tin));
                body.Children.Add(BoxModel(-r - tube - 1.0, 0.16, 0,
                    1.8, 0.3, 0.5, tin));
                return;
            }
            if (key == "DRUM-SHLD-8")
            {
                // shielded ferrite drum: gray drum + copper winding
                // band + the ferrite cup top.
                double l = 8.0 * k, r = 4.0 * k;
                body.Children.Add(BandCylinder(-l / 2, l / 2, r,
                    Brushes.DarkGray));
                body.Children.Add(BandCylinder(-l * 0.22, l * 0.22,
                    r * 1.08, copper));
                body.Children.Add(BandCylinder(l / 2, l / 2 + 1.2,
                    r * 1.18, Brushes.Gray));
                body.Children.Add(BandCylinder(-l / 2 - 1.2, -l / 2,
                    r * 1.18, Brushes.Gray));
                body.Children.Add(BoxModel(-l / 2 - 2.0, 0, 0,
                    1.8, 0.3, 0.5, tin));
                body.Children.Add(BoxModel(l / 2 + 2.0, 0, 0,
                    1.8, 0.3, 0.5, tin));
                return;
            }
            // default: the bare ferrite drum silhouette
            double dl = 8.0 * k, dr = 4.0 * k;
            body.Children.Add(BandCylinder(-dl / 2, dl / 2, dr,
                Brushes.DarkGray));
            body.Children.Add(BandCylinder(-dl * 0.25, dl * 0.25,
                dr * 1.06, copper));
            body.Children.Add(BoxModel(-dl / 2 - 1.6, 0, 0,
                1.8, 0.3, 0.5, tin));
            body.Children.Add(BoxModel(dl / 2 + 1.6, 0, 0,
                1.8, 0.3, 0.5, tin));
        }

        /// <summary>R83: the relay body — the real cube in the
        /// family's colors (SRD blue, G5LE pale gray), the clear
        /// armature window on top, and the real pin row beneath.</summary>
        private static void AddRelayProcedural(Model3DGroup body,
            string key)
        {
            const double k = 0.42;
            Brush shell = key == "RELAY-G5L"
                ? new SolidColorBrush(Color.FromRgb(0xD8, 0xD6, 0xCC))
                : new SolidColorBrush(Color.FromRgb(0x2A, 0x54, 0xA0));
            Brush window = new SolidColorBrush(
                Color.FromRgb(0xE8, 0xE8, 0xE0));
            Brush tin = Brushes.Silver;
            double l = 12.4 * k, h = 9.8 * k, w = 10.0 * k;
            body.Children.Add(BoxModel(0, h / 2 + 0.5, 0, l, h, w, shell));
            body.Children.Add(BoxModel(0, h + 0.55, 0,
                l * 0.5, 0.14, w * 0.42, window));
            // five pins: coil pair on one edge, contact trio opposite
            double[] px = { -l * 0.30, -l * 0.18, l * 0.18, l * 0.30, 0.0 };
            double[] pz = { -w * 0.36, -w * 0.36, w * 0.36, w * 0.36, w * 0.36 };
            for (int i = 0; i < 5; i++)
                body.Children.Add(BoxModel(px[i], 0.25, pz[i],
                    0.34, 0.5, 0.9, tin));
        }

        /// <summary>R83: the header block — black plastic with the
        /// gold pin row (1x04) or two rows (2x08).</summary>
        private static void AddHeaderProcedural(Model3DGroup body,
            string key)
        {
            const double k = 0.42;
            if (key == "HDR-TERM3")
            {
                // R84: the screw-terminal block -- green housing,
                // three flat-head screws on top, wire entries on
                // the front face (the real 5.08 mm pitch row).
                Brush housing = new SolidColorBrush(
                    Color.FromRgb(0x1F, 0x7A, 0x3D));
                Brush sxtin = Brushes.Silver;
                double tp = 5.08 * k;
                body.Children.Add(BoxModel(0, 1.5, 0,
                    4.2, 3.0, 7.4, housing));
                for (int i = 0; i < 3; i++)
                {
                    double z = (i - 1) * tp;
                    body.Children.Add(CappedCylinder(0, 3.0, z, 1,
                        0.0, 0.55, 0.62, sxtin));
                    body.Children.Add(BoxModel(0, 3.58, z,
                        0.95, 0.08, 0.2, Brushes.DimGray));
                    body.Children.Add(BoxModel(0, 1.5, 3.72,
                        1.1, 1.3, 0.06, Brushes.Black));
                }
                body.Children.Add(BoxModel(0, 0.18, -tp,
                    0.5, 0.36, 0.9, sxtin));
                body.Children.Add(BoxModel(0, 0.18, tp,
                    0.5, 0.36, 0.9, sxtin));
                return;
            }
            Brush plastic = new SolidColorBrush(
                Color.FromRgb(0x1C, 0x1C, 0x20));
            Brush gold = new SolidColorBrush(
                Color.FromRgb(0xC8, 0xA2, 0x30));
            double pitch = 2.54 * k;
            bool dbl = key == "HDR-2X08";
            int cols = dbl ? 2 : 1;
            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    double x = (c - (cols - 1) / 2.0) * pitch * 2.0;
                    double z = (r - 1.5) * pitch;
                    body.Children.Add(BoxModel(x, 0.5, z,
                        0.5, pitch * 1.6, 0.5, gold));
                }
            }
            body.Children.Add(BoxModel(0, pitch * 1.6 + 0.6, 0,
                (cols - 1) * pitch * 2.0 + 1.2, 1.4, 4 * pitch + 0.8,
                plastic));
        }

        /// <summary>R83: the multiturn trimmer — the blue 3296 block,
        /// the brass trim screw on top, three real terminals.</summary>
        private static void AddTrimProcedural(Model3DGroup body)
        {
            const double k = 0.42;
            Brush shell = new SolidColorBrush(
                Color.FromRgb(0x2A, 0x5A, 0xC8));
            Brush brass = new SolidColorBrush(
                Color.FromRgb(0xB8, 0x9A, 0x40));
            Brush tin = Brushes.Silver;
            double l = 10.0 * k, h = 5.0 * k, w = 5.0 * k;
            body.Children.Add(BoxModel(0, h / 2 + 0.2, 0, l, h, w, shell));
            body.Children.Add(BandCylinder(-0.5, 0.5, 1.3, brass));
            body.Children.Add(BoxModel(0, h + 1.75, 0,
                0.24, 0.5, 2.2, brass));
            double[] px = { -l * 0.36, l * 0.36, 0.0 };
            double[] pz = { -w * 0.30, -w * 0.30, w * 0.30 };
            for (int i = 0; i < 3; i++)
                body.Children.Add(BoxModel(px[i], 0.2, pz[i],
                    0.3, 0.4, 0.8, tin));
        }

        /// <summary>R83: the DIP-6 optocoupler — black epoxy body,
        /// four leads, the emitter dot on the face.</summary>
        private static void AddOptoProcedural(Model3DGroup body)
        {
            const double k0 = 0.42;
            Brush epoxy = Brushes.Black;
            Brush tin = Brushes.Silver;
            double l = 9.6 * k0, h = 5.6 * k0, w = 7.0 * k0;
            body.Children.Add(BoxModel(0, h / 2 + 0.3, 0, l, h, w, epoxy));
            body.Children.Add(BoxModel(0, h + 0.34, 0,
                l * 0.28, 0.1, w * 0.30, Brushes.White));
            double[] px = { -l * 0.30, -l * 0.10, l * 0.10, l * 0.30 };
            for (int i = 0; i < 4; i++)
                body.Children.Add(BoxModel(px[i], 0.15,
                    i < 2 ? -w * 0.34 : w * 0.34,
                    0.3, 0.3, 1.0, tin));
        }

        private static void AddDipProcedural(Model3DGroup body)
        {
            Brush epoxy = Brushes.Black;
            Brush tin = Brushes.Silver;
            body.Children.Add(BoxModel(0, 2.2, 0,
                9.5, 3.3, 6.35, epoxy));
            // pin-1 end bevel + dot
            body.Children.Add(BoxModel(-4.76, 2.2, 0,
                0.3, 3.3, 5.0, epoxy));
            body.Children.Add(BoxModel(-3.4, 3.9, -1.8,
                1.1, 0.2, 1.1, tin));
            for (int i = 0; i < 4; i++)
            {
                double px = -3.81 + i * 2.54;
                body.Children.Add(BoxModel(px, 0.75, 3.9,
                    0.55, 2.6, 1.7, tin));
                body.Children.Add(BoxModel(px, 0.75, -3.9,
                    0.55, 2.6, 1.7, tin));
                body.Children.Add(BoxModel(px, 2.0, 3.35,
                    0.55, 0.5, 0.8, tin));
                body.Children.Add(BoxModel(px, 2.0, -3.35,
                    0.55, 0.5, 0.8, tin));
            }
        }


        // ======================================= R84 family bodies
        //
        // The exhaustive 3D audit (R84): every library part gets
        // its own real body. The baked STEP manifest and the
        // earlier procedural builders cover most of the shelf;
        // the families below were still falling into the
        // SteelBlue placeholder (regulators, MOVs, lamps,
        // meters, sources, ground, the rotary potentiometer,
        // PTC/NTC/DIAC) or wearing a sibling's body (lm339/393
        // in DIP-8, cap-var as a plain disc, hdr-term3 as a pin
        // header, the exact inductors behind the "ind" gate).
        // House law holds: graphics follow the real package in
        // real proportions, procedural in the manifest's own
        // idiom (BoxModel / BandCylinder / TorusArc) until a
        // ChilaBoard STEP bakes over them.

        private static Point3D CylPoint(double cx, double cy,
            double cz, int axis, double along, double co,
            double si, double r)
        {
            if (axis == 0)
                return new Point3D(cx + along, cy + co * r,
                    cz + si * r);
            if (axis == 1)
                return new Point3D(cx + co * r, cy + along,
                    cz + si * r);
            return new Point3D(cx + co * r, cy + si * r,
                cz + along);
        }

        private static Vector3D CylNormal(int axis, double co,
            double si)
        {
            if (axis == 0) return new Vector3D(0, co, si);
            if (axis == 1) return new Vector3D(co, 0, si);
            return new Vector3D(co, si, 0);
        }

        /// <summary>R84: a capped cylinder along one axis
        /// (0 = X, 1 = Y, 2 = Z) — the workhorse the MOV disc,
        /// lamp bases, pot shaft, meter terminals and source
        /// knobs are built from. Side wall + both end-cap fans,
        /// outward normals, both windings visible.</summary>
        private static GeometryModel3D CappedCylinder(double cx,
            double cy, double cz, int axis, double a0, double a1,
            double r, Brush brush)
        {
            const int seg = 24;
            var mesh = new MeshGeometry3D();
            for (int s = 0; s <= seg; s++)
            {
                double a = s * (2.0 * Math.PI) / seg;
                double co = Math.Cos(a), si = Math.Sin(a);
                mesh.Positions.Add(CylPoint(cx, cy, cz, axis,
                    a0, co, si, r));
                mesh.Positions.Add(CylPoint(cx, cy, cz, axis,
                    a1, co, si, r));
                mesh.Normals.Add(CylNormal(axis, co, si));
                mesh.Normals.Add(CylNormal(axis, co, si));
            }
            for (int s = 0; s < seg; s++)
            {
                int i0 = s * 2, i1 = i0 + 1;
                int i2 = (s + 1) * 2, i3 = i2 + 1;
                mesh.TriangleIndices.Add(i0);
                mesh.TriangleIndices.Add(i2);
                mesh.TriangleIndices.Add(i1);
                mesh.TriangleIndices.Add(i1);
                mesh.TriangleIndices.Add(i2);
                mesh.TriangleIndices.Add(i3);
                mesh.TriangleIndices.Add(i0);
                mesh.TriangleIndices.Add(i1);
                mesh.TriangleIndices.Add(i2);
                mesh.TriangleIndices.Add(i1);
                mesh.TriangleIndices.Add(i3);
                mesh.TriangleIndices.Add(i2);
            }
            Vector3D ax = axis == 0 ? new Vector3D(1, 0, 0)
                : axis == 1 ? new Vector3D(0, 1, 0)
                : new Vector3D(0, 0, 1);
            for (int e = 0; e < 2; e++)
            {
                double along = e == 0 ? a0 : a1;
                Vector3D n = e == 0 ? -ax : ax;
                int cIdx = mesh.Positions.Count;
                mesh.Positions.Add(CylPoint(cx, cy, cz, axis,
                    along, 0, 0, 0));
                mesh.Normals.Add(n);
                int r0 = mesh.Positions.Count;
                for (int s = 0; s <= seg; s++)
                {
                    double a = s * (2.0 * Math.PI) / seg;
                    double co = Math.Cos(a), si = Math.Sin(a);
                    mesh.Positions.Add(CylPoint(cx, cy, cz,
                        axis, along, co, si, r));
                    mesh.Normals.Add(n);
                }
                for (int s = 0; s < seg; s++)
                {
                    int i1 = r0 + s, i2 = r0 + s + 1;
                    mesh.TriangleIndices.Add(cIdx);
                    mesh.TriangleIndices.Add(i1);
                    mesh.TriangleIndices.Add(i2);
                    mesh.TriangleIndices.Add(cIdx);
                    mesh.TriangleIndices.Add(i2);
                    mesh.TriangleIndices.Add(i1);
                }
            }
            mesh.Freeze();
            var m = new GeometryModel3D(mesh,
                new DiffuseMaterial(brush));
            m.Freeze();
            return m;
        }

        /// <summary>R84: a UV sphere — the lamp envelope (and any
        /// future round glass). Radial normals, both windings.</summary>
        private static GeometryModel3D SphereModel(double cx,
            double cy, double cz, double r, Brush brush)
        {
            const int seg = 20, rings = 14;
            var mesh = new MeshGeometry3D();
            int stride = seg + 1;
            for (int j = 0; j <= rings; j++)
            {
                double ph = Math.PI * j / rings;
                double y = Math.Cos(ph) * r;
                double rr = Math.Sin(ph) * r;
                for (int i = 0; i <= seg; i++)
                {
                    double th = 2.0 * Math.PI * i / seg;
                    double x = rr * Math.Cos(th);
                    double z = rr * Math.Sin(th);
                    mesh.Positions.Add(new Point3D(
                        cx + x, cy + y, cz + z));
                    mesh.Normals.Add(new Vector3D(
                        x / r, y / r, z / r));
                }
            }
            for (int j = 0; j < rings; j++)
            {
                for (int i = 0; i < seg; i++)
                {
                    int i0 = j * stride + i, i1 = i0 + 1;
                    int i2 = (j + 1) * stride + i, i3 = i2 + 1;
                    mesh.TriangleIndices.Add(i0);
                    mesh.TriangleIndices.Add(i2);
                    mesh.TriangleIndices.Add(i1);
                    mesh.TriangleIndices.Add(i1);
                    mesh.TriangleIndices.Add(i2);
                    mesh.TriangleIndices.Add(i3);
                    mesh.TriangleIndices.Add(i0);
                    mesh.TriangleIndices.Add(i1);
                    mesh.TriangleIndices.Add(i2);
                    mesh.TriangleIndices.Add(i1);
                    mesh.TriangleIndices.Add(i3);
                    mesh.TriangleIndices.Add(i2);
                }
            }
            mesh.Freeze();
            var m = new GeometryModel3D(mesh,
                new DiffuseMaterial(brush));
            m.Freeze();
            return m;
        }

        /// <summary>R84: the DIP-14 package the LM339/LM393
        /// comparators actually ship in — the DIP-8 builder's
        /// proportions stretched to seven pins a side.</summary>
        private static void AddDip14Procedural(Model3DGroup body)
        {
            Brush epoxy = Brushes.Black;
            Brush tin = Brushes.Silver;
            body.Children.Add(BoxModel(0, 2.2, 0,
                19.1, 3.3, 6.35, epoxy));
            body.Children.Add(BoxModel(-9.56, 2.2, 0,
                0.3, 3.3, 5.0, epoxy));
            body.Children.Add(BoxModel(-7.2, 3.9, -1.8,
                1.1, 0.2, 1.1, tin));
            for (int i = 0; i < 7; i++)
            {
                double px = -7.62 + i * 2.54;
                body.Children.Add(BoxModel(px, 0.75, 3.9,
                    0.55, 2.6, 1.7, tin));
                body.Children.Add(BoxModel(px, 0.75, -3.9,
                    0.55, 2.6, 1.7, tin));
                body.Children.Add(BoxModel(px, 2.0, 3.35,
                    0.55, 0.5, 0.8, tin));
                body.Children.Add(BoxModel(px, 2.0, -3.35,
                    0.55, 0.5, 0.8, tin));
            }
        }

        /// <summary>R84: the package a legacy sheet's regulator
        /// takes when its Model3D was never planted (the
        /// placement law in ApplyRegDefaults covers new parts).</summary>
        private static string RegKindDefault(SchematicComponent comp)
        {
            string id = comp.PartId ?? "";
            if (id.StartsWith("lm1117", StringComparison.Ordinal)
                || id.StartsWith("ams1117", StringComparison.Ordinal))
                return "SOT223";
            if (id.StartsWith("mcp1700", StringComparison.Ordinal))
                return "SOT23";
            if (id.StartsWith("lp2985", StringComparison.Ordinal)
                || id == "mt3608")
                return "SOT235";
            if (id == "tps5430" || id == "mp1584")
                return "SOIC8";
            if (id == "xl6009")
                return "SOIC16";
            if (id == "mc34063" || id == "icl7660"
                || id == "uc3843-fly")
                return "DIP8";
            if (id == "tl431")
                return "TO92";
            if (id == "b0505s-1w" || id == "acdc-flyback-12")
                return "MODULE";
            return "TO220";
        }

        /// <summary>R84: the regulator shelf — every exact part in
        /// its real package. TO-220/TO-92/SOT-23 ride the
        /// transistor builder, SOT-235 and DIP-8 their own;
        /// SOT-223, SOIC-8/16 and the encapsulated power
        /// modules are built here in real proportions.</summary>
        private static void AddRegProcedural(Model3DGroup body,
            SchematicComponent comp, string kind)
        {
            Brush epoxy = Brushes.Black;
            Brush tin = Brushes.Silver;
            if (kind == "TO220" || kind == "TO92" || kind == "SOT23"
                || kind == "TO126")
            {
                AddTransistorProcedural(body, kind);
                return;
            }
            if (kind == "SOT235")
            {
                AddSot235Procedural(body);
                return;
            }
            if (kind == "DIP8")
            {
                AddDipProcedural(body);
                return;
            }
            if (kind == "SOT223")
            {
                // SOT-223: flat epoxy slab, three gull-wing feet
                // on one side, the wide tab foot opposite.
                body.Children.Add(BoxModel(0, 0.95, 0,
                    2.7, 0.7, 2.9, epoxy));
                body.Children.Add(BoxModel(0, 1.32, -1.15,
                    2.2, 0.12, 1.4, tin));
                double[] fx = { -0.95, 0.0, 0.95 };
                for (int i = 0; i < fx.Length; i++)
                {
                    body.Children.Add(BoxModel(fx[i], 0.55, -1.75,
                        0.5, 0.85, 0.35, tin));
                    body.Children.Add(BoxModel(fx[i], 0.14, -2.15,
                        0.5, 0.16, 1.1, tin));
                }
                body.Children.Add(BoxModel(0, 0.55, 1.75,
                    1.7, 0.85, 0.35, tin));
                body.Children.Add(BoxModel(0, 0.14, 2.15,
                    1.7, 0.16, 1.1, tin));
                return;
            }
            if (kind == "SOIC8" || kind == "SOIC16")
            {
                // SOIC: slim epoxy slab, gull-wing feet both sides.
                int n = kind == "SOIC8" ? 4 : 8;
                double len = n == 4 ? 2.1 : 4.2;
                body.Children.Add(BoxModel(0, 1.05, 0,
                    1.65, 0.65, len, epoxy));
                body.Children.Add(BoxModel(0, 1.4, len / 2 - 0.45,
                    1.2, 0.1, 0.7, Brushes.DimGray));
                double pitch = 0.53;
                double z0 = -(n - 1) * pitch / 2.0;
                for (int i = 0; i < n; i++)
                {
                    double pz = z0 + i * pitch;
                    body.Children.Add(BoxModel(-1.15, 0.62, pz,
                        0.55, 0.7, 0.2, tin));
                    body.Children.Add(BoxModel(-1.35, 0.16, pz,
                        0.95, 0.14, 0.2, tin));
                    body.Children.Add(BoxModel(1.15, 0.62, pz,
                        0.55, 0.7, 0.2, tin));
                    body.Children.Add(BoxModel(1.35, 0.16, pz,
                        0.95, 0.14, 0.2, tin));
                }
                return;
            }
            if (kind == "MODULE")
            {
                // encapsulated power module: sealed epoxy brick,
                // white label plate, four pins beneath; the
                // flyback brick adds its mounting flange ears.
                bool big = comp != null
                    && comp.PartId == "acdc-flyback-12";
                double l = big ? 8.4 : 5.6;
                double h = big ? 4.2 : 2.9;
                double w = big ? 6.4 : 4.2;
                body.Children.Add(BoxModel(0, h / 2 + 0.5, 0,
                    l, h, w, epoxy));
                body.Children.Add(BoxModel(0, h + 0.55, 0,
                    l * 0.62, 0.12, w * 0.55, Brushes.White));
                if (big)
                {
                    body.Children.Add(BoxModel(-l / 2 - 0.5, 0.75,
                        0, 1.0, 0.35, w * 0.5, epoxy));
                    body.Children.Add(BoxModel(l / 2 + 0.5, 0.75,
                        0, 1.0, 0.35, w * 0.5, epoxy));
                }
                double[] mx = { -l * 0.30, l * 0.30 };
                double[] mz = { -w * 0.28, w * 0.28 };
                for (int i = 0; i < 2; i++)
                    for (int j = 0; j < 2; j++)
                        body.Children.Add(BoxModel(mx[i], 0.22,
                            mz[j], 0.45, 0.5, 0.45, tin));
                return;
            }
            // default: the TO-220 power package
            AddTransistorProcedural(body, "TO220");
        }

        /// <summary>R84: the varistor — a zinc-oxide disc in its
        /// blue epoxy coat (the lighter band on one face) on two
        /// radial leads. MOV-DISC7 is the 7 mm can, DISC14 the
        /// 14 mm power disc.</summary>
        private static void AddMovProcedural(Model3DGroup body,
            string kind)
        {
            Brush tin = Brushes.Silver;
            bool small = kind == "MOV-DISC7";
            double r = small ? 1.55 : 2.95;
            double th = small ? 0.85 : 1.35;
            Brush discBlue = new SolidColorBrush(
                Color.FromRgb(0x24, 0x3A, 0x7A));
            Brush band = new SolidColorBrush(
                Color.FromRgb(0x48, 0x6A, 0xB8));
            double cy = r + 1.3;
            body.Children.Add(CappedCylinder(0, cy, 0, 0,
                -th / 2, th / 2, r, discBlue));
            body.Children.Add(CappedCylinder(0, cy, 0, 0,
                -th / 2 - 0.06, -th / 2 + 0.24, r * 1.015, band));
            double lp = r * 0.38;
            body.Children.Add(BoxModel(-lp, 0.7, 0,
                0.3, 1.5, 0.5, tin));
            body.Children.Add(BoxModel(lp, 0.7, 0,
                0.3, 1.5, 0.5, tin));
            body.Children.Add(BoxModel(-lp - 0.5, 0.16, 0,
                1.3, 0.3, 0.5, tin));
            body.Children.Add(BoxModel(lp + 0.5, 0.16, 0,
                1.3, 0.3, 0.5, tin));
        }

        /// <summary>R84: the axial glass/resin can — DO-41
        /// orange epoxy, the fat DO-201 resin can, the slim
        /// DO-35 glass bead — with the cathode band and both
        /// axial leads. PTC/NTC/DIAC bodies and the diode
        /// safety net.</summary>
        private static void AddAxialProcedural(Model3DGroup body,
            string kind)
        {
            Brush tin = Brushes.Silver;
            Brush bodyBrush = new SolidColorBrush(
                Color.FromRgb(0xC8, 0x5A, 0x20));
            double r = 1.05, len = 4.4;
            if (kind == "DIODE-DO201")
            {
                r = 1.5; len = 3.6;
                bodyBrush = new SolidColorBrush(
                    Color.FromRgb(0x2A, 0x3A, 0x66));
            }
            else if (kind == "DIODE-DO35")
            {
                r = 0.8; len = 3.6;
            }
            else if (kind != null
                && kind.StartsWith("LED", StringComparison.Ordinal))
            {
                bodyBrush = new SolidColorBrush(
                    Color.FromRgb(0xB0, 0x20, 0x20));
            }
            double cy = r + 0.45;
            body.Children.Add(CappedCylinder(0, cy, 0, 0,
                -len / 2, len / 2, r, bodyBrush));
            body.Children.Add(CappedCylinder(0, cy, 0, 0,
                len / 2 - 0.55, len / 2 - 0.1, r * 1.02,
                Brushes.Silver));
            double lead = 1.7;
            body.Children.Add(BoxModel(-len / 2 - lead / 2, cy, 0,
                lead, 0.2, 0.2, tin));
            body.Children.Add(BoxModel(len / 2 + lead / 2, cy, 0,
                lead, 0.2, 0.2, tin));
        }

        /// <summary>R84: the lamp — warm glass envelope, the hot
        /// filament on its support wires, and the threaded
        /// screw shell (E27 the big Edison, BA15 the bayonet
        /// needletip, GEN the generic festoon-round bulb).</summary>
        private static void AddLampProcedural(Model3DGroup body,
            string kind)
        {
            Brush glass = new SolidColorBrush(
                Color.FromArgb(115, 0xFF, 0xD9, 0x9A));
            Brush filament = new SolidColorBrush(
                Color.FromArgb(255, 0xFF, 0xB0, 0x40));
            Brush tin = Brushes.Silver;
            double br = kind == "LAMP-E27" ? 2.45 : 1.75;
            double baseR = kind == "LAMP-E27" ? 1.0 : 0.85;
            double baseH = kind == "LAMP-E27" ? 1.5 : 1.15;
            double cy = baseH + br * 0.92;
            body.Children.Add(SphereModel(0, cy, 0, br, glass));
            body.Children.Add(BoxModel(0, cy - br * 0.25, 0,
                br * 0.55, 0.16, 0.16, filament));
            body.Children.Add(BoxModel(-br * 0.3, cy - br * 0.45,
                0, 0.14, br * 0.5, 0.14, tin));
            body.Children.Add(BoxModel(br * 0.3, cy - br * 0.45,
                0, 0.14, br * 0.5, 0.14, tin));
            body.Children.Add(CappedCylinder(0, baseH + 0.35, 0, 1,
                -0.4, 0.75, baseR * 0.92, glass));
            body.Children.Add(CappedCylinder(0, baseH / 2 + 0.35,
                0, 1, -baseH / 2, baseH / 2, baseR, tin));
            for (int i = 0; i < 3; i++)
            {
                double ty = 0.55 + i * (baseH - 0.5) / 2.0;
                body.Children.Add(CappedCylinder(0, ty + 0.35, 0,
                    1, -0.09, 0.09, baseR * 1.04,
                    Brushes.DimGray));
            }
            if (kind == "LAMP-BA15")
            {
                body.Children.Add(BoxModel(baseR + 0.28,
                    baseH * 0.55 + 0.35, 0, 0.55, 0.3, 0.3, tin));
            }
            body.Children.Add(CappedCylinder(0, 0.22, 0, 1,
                -0.22, 0.3, baseR * 0.45, Brushes.DimGray));
        }

        /// <summary>R84: the panel meter — black case, cream
        /// dial, arc of scale ticks, the needle on its pivot
        /// (red band for volts, blue for amps), terminal posts
        /// beneath the case.</summary>
        private static void AddMeterProcedural(Model3DGroup body,
            bool volt)
        {
            Brush caseBlack = new SolidColorBrush(
                Color.FromRgb(0x18, 0x18, 0x1C));
            Brush cream = new SolidColorBrush(
                Color.FromRgb(0xF2, 0xEC, 0xDC));
            Brush accent = volt
                ? new SolidColorBrush(Color.FromRgb(0xB0, 0x28, 0x28))
                : new SolidColorBrush(Color.FromRgb(0x28, 0x4A, 0xB0));
            body.Children.Add(BoxModel(0, 2.3, 0,
                5.4, 4.6, 1.5, caseBlack));
            body.Children.Add(BoxModel(0, 2.3, 0.78,
                4.7, 3.9, 0.12, cream));
            body.Children.Add(BoxModel(0, 3.85, 0.86,
                4.3, 0.35, 0.06, accent));
            double px = 0.0, py = 1.55;
            for (int i = 0; i < 9; i++)
            {
                double a = Math.PI * (0.15 + 0.7 * i / 8.0);
                double tx = px + Math.Cos(a) * 1.65;
                double ty = py + Math.Sin(a) * 1.65;
                body.Children.Add(BoxModel(tx, ty, 0.87,
                    0.09, 0.34, 0.05, Brushes.Black));
            }
            for (int i = 0; i < 5; i++)
            {
                double f = i / 4.0;
                body.Children.Add(BoxModel(
                    px + 0.25 + f * 1.15, py + 0.25 + f * 1.3,
                    0.9, 0.42, 0.3, 0.05, accent));
            }
            body.Children.Add(BoxModel(px, py, 0.92,
                0.5, 0.5, 0.1, Brushes.DimGray));
            body.Children.Add(CappedCylinder(-1.3, 0.3, -0.3, 1,
                -0.3, 0.45, 0.3, Brushes.Red));
            body.Children.Add(CappedCylinder(1.3, 0.3, -0.3, 1,
                -0.3, 0.45, 0.3, Brushes.Black));
        }

        /// <summary>R84: the bench instruments — a PSU/current
        /// source chassis (display window, knob, red/black
        /// output pair) and the function/noise generator (BNC
        /// outlet, knobs, display strip), on rubber feet.</summary>
        private static void AddSourceProcedural(Model3DGroup body,
            string partId)
        {
            Brush chassis = new SolidColorBrush(
                Color.FromRgb(0x3A, 0x40, 0x48));
            Brush panel = new SolidColorBrush(
                Color.FromRgb(0xC8, 0xCC, 0xD2));
            Brush tin = Brushes.Silver;
            Brush display = new SolidColorBrush(
                Color.FromRgb(0x0A, 0x2E, 0x2A));
            bool gen = partId == "pulse" || partId == "noise";
            double w = gen ? 6.4 : 7.6;
            double h = gen ? 3.0 : 3.8;
            double d = 5.4;
            double cy = h / 2 + 0.45;
            body.Children.Add(BoxModel(0, cy, 0, w, h, d, chassis));
            body.Children.Add(BoxModel(0, cy, d / 2 + 0.06,
                w * 0.94, h * 0.84, 0.14, panel));
            double fz = d / 2 + 0.13;
            if (!gen)
            {
                body.Children.Add(BoxModel(-w * 0.18,
                    h * 0.72 + 0.45, fz, w * 0.42, h * 0.34, 0.1,
                    display));
                body.Children.Add(CappedCylinder(w * 0.27,
                    h * 0.68 + 0.45, fz, 2, 0.0, 0.55, 0.62,
                    Brushes.Black));
                body.Children.Add(CappedCylinder(w * 0.27,
                    h * 0.68 + 0.45, fz + 0.55, 2, 0.0, 0.12,
                    0.2, Brushes.White));
                body.Children.Add(CappedCylinder(w * 0.18,
                    h * 0.28 + 0.45, fz, 2, 0.0, 0.5, 0.34,
                    Brushes.Red));
                body.Children.Add(CappedCylinder(w * 0.34,
                    h * 0.28 + 0.45, fz, 2, 0.0, 0.5, 0.34,
                    Brushes.Black));
            }
            else
            {
                body.Children.Add(CappedCylinder(-w * 0.2,
                    h * 0.5 + 0.45, fz, 2, 0.0, 0.8, 0.5, tin));
                body.Children.Add(CappedCylinder(-w * 0.2,
                    h * 0.5 + 0.45, fz + 0.8, 2, 0.0, 0.18, 0.34,
                    Brushes.Black));
                body.Children.Add(CappedCylinder(w * 0.05,
                    h * 0.5 + 0.45, fz, 2, 0.0, 0.5, 0.55,
                    Brushes.Black));
                body.Children.Add(CappedCylinder(w * 0.3,
                    h * 0.5 + 0.45, fz, 2, 0.0, 0.5, 0.55,
                    Brushes.Black));
                body.Children.Add(BoxModel(0, h * 0.82 + 0.45, fz,
                    w * 0.5, h * 0.22, 0.1, display));
            }
            body.Children.Add(BoxModel(-w * 0.38, 0.18, d * 0.32,
                0.8, 0.36, 0.8, Brushes.Black));
            body.Children.Add(BoxModel(w * 0.38, 0.18, d * 0.32,
                0.8, 0.36, 0.8, Brushes.Black));
            body.Children.Add(BoxModel(-w * 0.38, 0.18, -d * 0.32,
                0.8, 0.36, 0.8, Brushes.Black));
            body.Children.Add(BoxModel(w * 0.38, 0.18, -d * 0.32,
                0.8, 0.36, 0.8, Brushes.Black));
        }

        /// <summary>R84: the earth point — a brass plate, its
        /// steel bolt and hex nut, and the green/yellow earth
        /// lug leaving the side (the bench ground, in 3D).</summary>
        private static void AddGroundProcedural(Model3DGroup body)
        {
            Brush brass = new SolidColorBrush(
                Color.FromRgb(0xB8, 0x9A, 0x40));
            Brush steel = Brushes.Silver;
            Brush green = new SolidColorBrush(
                Color.FromRgb(0x1F, 0x7A, 0x3D));
            body.Children.Add(BoxModel(0, 0.3, 0,
                4.8, 0.45, 3.4, brass));
            body.Children.Add(CappedCylinder(0, 0.52, 0, 1,
                0.0, 1.1, 0.34, steel));
            body.Children.Add(CappedCylinder(0, 0.95, 0, 1,
                0.0, 0.45, 0.62, steel));
            body.Children.Add(BoxModel(0, 1.68, 0,
                0.85, 0.16, 0.18, Brushes.DimGray));
            body.Children.Add(BoxModel(2.9, 0.32, 0,
                1.4, 0.3, 0.55, green));
        }

        /// <summary>R84: the rotary potentiometer — metal can,
        /// black rear cover, mounting nut and knurled shaft
        /// toward the viewer, three solder lugs beneath (the
        /// 16 mm panel pot the sheet's rheostat part stands for).</summary>
        private static void AddPotProcedural(Model3DGroup body)
        {
            Brush can = new SolidColorBrush(
                Color.FromRgb(0x8A, 0x8F, 0x96));
            Brush rear = new SolidColorBrush(
                Color.FromRgb(0x2A, 0x2A, 0x2E));
            Brush tin = Brushes.Silver;
            body.Children.Add(CappedCylinder(0, 2.1, -0.55, 2,
                -0.85, 0.85, 2.0, can));
            body.Children.Add(CappedCylinder(0, 2.1, -1.55, 2,
                -0.35, 0.35, 1.75, rear));
            body.Children.Add(CappedCylinder(0, 2.1, 0.3, 2,
                0.0, 0.5, 0.95, tin));
            body.Children.Add(CappedCylinder(0, 2.1, 0.8, 2,
                0.0, 1.5, 0.42, tin));
            body.Children.Add(BoxModel(0, 2.44, 2.32,
                0.16, 0.2, 0.06, Brushes.Black));
            double[] lx = { -1.15, 0.0, 1.15 };
            for (int i = 0; i < lx.Length; i++)
            {
                body.Children.Add(BoxModel(lx[i], 0.45, -0.55,
                    0.32, 0.9, 0.6, tin));
                body.Children.Add(BoxModel(lx[i], 0.12, -0.55,
                    0.32, 0.18, 1.1, tin));
            }
        }

        private static GeometryModel3D BoxModel(double cx, double cy,
            double cz, double sx, double sy, double sz, Brush color)
        {
            var mesh = new MeshGeometry3D();
            AddBox(mesh, cx, cy, cz, sx, sy, sz);
            var mat = new MaterialGroup();
            // WPF has no AmbientMaterial — the scene's AmbientLight
            // already gives the diffuse color its base illumination.
            mat.Children.Add(new DiffuseMaterial(color));
            return new GeometryModel3D(mesh, mat);
        }

        /// <summary>Round-24: a smooth double-sided tube (axis +X)
        /// for value bands on STEP bodies that ship without band
        /// meshes — flush with the body, never a protruding box.</summary>
        private static GeometryModel3D BandCylinder(double x0, double x1,
            double radius, Brush brush)
        {
            const int seg = 24;
            var mesh = new MeshGeometry3D();
            for (int s = 0; s <= seg; s++)
            {
                double a = s * (2.0 * Math.PI) / seg;
                double y = Math.Cos(a) * radius;
                double z = Math.Sin(a) * radius;
                mesh.Positions.Add(new Point3D(x0, y, z));
                mesh.Positions.Add(new Point3D(x1, y, z));
                var n = new Vector3D(0, Math.Cos(a), Math.Sin(a));
                mesh.Normals.Add(n);
                mesh.Normals.Add(n);
            }
            for (int s = 0; s < seg; s++)
            {
                int i0 = s * 2, i1 = i0 + 1, i2 = i0 + 2, i3 = i0 + 3;
                // both windings: visible from either side
                mesh.TriangleIndices.Add(i0);
                mesh.TriangleIndices.Add(i2);
                mesh.TriangleIndices.Add(i1);
                mesh.TriangleIndices.Add(i1);
                mesh.TriangleIndices.Add(i2);
                mesh.TriangleIndices.Add(i3);
                mesh.TriangleIndices.Add(i0);
                mesh.TriangleIndices.Add(i1);
                mesh.TriangleIndices.Add(i2);
                mesh.TriangleIndices.Add(i1);
                mesh.TriangleIndices.Add(i3);
                mesh.TriangleIndices.Add(i2);
            }
            mesh.Freeze();
            var m = new GeometryModel3D(mesh,
                new DiffuseMaterial(brush));
            m.Freeze();
            return m;
        }

        /// <summary>Round-25: the body's axial span (world X) and
        /// radius from the model's own band-less triangles — silver
        /// lead groups are skipped, so the rings land ON the body
        /// whatever frame the mesh was baked in.</summary>
        private static bool TryBodySpan(PowerLabCubeMeshes.Model step,
            out double minX, out double maxX, out double radius)
        {
            minX = maxX = radius = 0.0;
            if (step == null || step.Groups == null
                || step.Groups.Count == 0) return false;
            bool found = false;
            for (int gi = 0; gi < step.Groups.Count; gi++)
            {
                PowerLabCubeMeshes.Group g = step.Groups[gi];
                Color gc = g.Color;
                bool lead = Math.Abs(gc.R - gc.G) < 14
                    && Math.Abs(gc.G - gc.B) < 14
                    && gc.R > 130;                 // silver / tinned
                if (lead && step.Groups.Count > 1) continue;
                MeshGeometry3D m = g.Mesh;
                if (m == null || m.Positions.Count == 0) continue;
                Int32Collection idx = m.TriangleIndices;
                int n = idx.Count;
                if (n == 0) continue;
                double gMin = double.MaxValue, gMax = double.MinValue;
                double gRad = 0.0;
                for (int t = 0; t < n; t++)
                {
                    Point3D p = m.Positions[idx[t]];
                    if (p.X < gMin) gMin = p.X;
                    if (p.X > gMax) gMax = p.X;
                    double rr = Math.Sqrt(p.Y * p.Y + p.Z * p.Z);
                    if (rr > gRad) gRad = rr;
                }
                if (gMax <= gMin) continue;
                if (!found || (gMax - gMin) > (maxX - minX))
                {
                    minX = gMin; maxX = gMax; radius = gRad;
                }
                found = true;
            }
            return found;
        }

        /// <summary>Rebuild the 3D preview for the selected part —
        /// a real color-coded DIP resistor, an SMD chip, or a
        /// placeholder block for parts whose ChilaBoard STEP model
        /// has not been imported yet (library phase, step by step).</summary>
        private void BuildCube(SchematicComponent comp)
        {
            PartCube.Children.Clear();
            if (comp == null)
            {
                CubeHint.Text = "3D preview — choose a mount";
                CubeHint.Visibility = Visibility.Visible;
                return;
            }
            if (_cubeCam == null)
            {
                _cubeCam = new PerspectiveCamera();
                _cubeCam.FieldOfView = 32;
            }
            PartCube.Camera = _cubeCam;
            UpdateCubeCamera();

            var lights = new Model3DGroup();
            lights.Children.Add(new AmbientLight(Colors.White));
            lights.Children.Add(new DirectionalLight(Colors.White,
                new Vector3D(-1, -2, -1)));
            PartCube.Children.Add(new ModelVisual3D { Content = lights });

            var body = new Model3DGroup();
            bool isResistor = comp.PartId == "resistor";
            string mount = comp.Mount ?? "";
            string meshKey = null;
            if (isResistor)
            {
                // The CHOSEN model drives the graphic — 0204 gets the
                // 0204 STEP, 1206 gets the 1206 STEP (round-23).
                meshKey = string.IsNullOrEmpty(comp.Model3D)
                    ? (mount == "SMD" ? "0805" : "0207")
                    : comp.Model3D;
            }
            else if (comp.IsTransistor || comp.IsIgbt || comp.IsTriac)
            {
                // Round-65: the exact part's package (Model3D at
                // placement); only a transistor package key counts
                // (legacy sheets carry the shared "0207" default).
                // TO-92 is a baked ChilaBoard STEP; the rest fall
                // to the procedural builder below.
                string tm = comp.Model3D ?? "";
                bool trnModel = tm == "TO92" || tm == "TO220"
                    || tm == "TO126" || tm == "SOT23";
                meshKey = trnModel ? tm
                    : ((comp.IsMosfet || comp.IsIgbt || comp.IsTriac) ? "TO220" : "TO92");
            }
            else if (comp.PartId == "cap" || comp.PartId == "cap-pol"
                    || comp.PartId == "cap-var")
            {
                // Round-24/25: ChilaBoard capacitor STEP (THT disc/
                // can); SMD chips share the chip bodies with
                // resistors — a chip cap and a chip resistor look
                // identical. Round-25: Model3D DEFAULTS to "0207"
                // (a RESISTOR) for every new part, so a cap must
                // only honour a model from the CAP lists — otherwise
                // the preview showed a resistor (owner report).
                string cm = comp.Model3D ?? "";
                bool capModel = false;
                for (int ci = 0; ci < CapThtModels.Length; ci++)
                    if (CapThtModels[ci] == cm) { capModel = true; break; }
                if (!capModel)
                    for (int ci = 0; ci < CapSmdModels.Length; ci++)
                        if (CapSmdModels[ci] == cm) { capModel = true; break; }
                meshKey = comp.PartId == "cap-var" ? "CAPVAR"
                    : (capModel ? cm
                        : (mount == "SMD" ? "0603" : "D5"));
            }
            else if (comp.IsInductor)
            {
                // Round-25: real ChilaBoard inductor STEP — drum
                // core / power can for THT, chip or shielded slug
                // for SMD; only a model from the INDUCTOR lists
                // counts (Model3D defaults elsewhere to "0207").
                string im = comp.Model3D ?? "";
                bool indModel = false;
                for (int ci = 0; ci < IndThtModels.Length; ci++)
                    if (IndThtModels[ci] == im) { indModel = true; break; }
                if (!indModel)
                    for (int ci = 0; ci < IndSmdModels.Length; ci++)
                        if (IndSmdModels[ci] == im) { indModel = true; break; }
                if (!indModel && (im == "AIR-DIL-5"
                    || im == "TOR-IRON-13" || im == "TOR-FE-14"
                    || im == "DRUM-SHLD-8"))
                    indModel = true;
                meshKey = indModel
                    ? im
                    : (mount == "SMD" ? "0603" : "L6-8-3");
            }
            else if (comp.IsSwitch)
            {
                // Round-30: ChilaBoard switch bodies — the family's
                // baked model (Model3D set at placement by
                // ApplySwitchDefaults); the base SPST shares the
                // toggle body.
                meshKey = string.IsNullOrEmpty(comp.Model3D)
                    ? "SW-TOGGLE"
                    : comp.Model3D;
            }
            else if (comp.IsRelay)
            {
                // R83: the relay family — the Model3D set at
                // placement picks the body (SRD blue cube, G5LE
                // pale cube); the key drives the procedural body.
                meshKey = string.IsNullOrEmpty(comp.Model3D)
                    ? "RELAY-SRD" : comp.Model3D;
            }
            else if (comp.IsHeader)
            {
                meshKey = comp.PartId == "hdr-term3"
                    ? "HDR-TERM3" : "HDR-BLK";
            }
            else if (comp.IsPot3)
            {
                meshKey = string.IsNullOrEmpty(comp.Model3D)
                    ? "TRIM-MT" : comp.Model3D;
            }
            else if (comp.IsOpto)
            {
                meshKey = string.IsNullOrEmpty(comp.Model3D)
                    ? "DIP6-OPTO" : comp.Model3D;
            }
            else if (comp.IsReg)
            {
                // R84: the regulator package law (Model3D set per
                // exact part at placement). Only a real package
                // key counts -- a legacy sheet still carries the
                // construction default "0207", which must never
                // reach the STEP lookup (it would draw a
                // resistor); the builder's per-part default
                // takes those.
                string rm = comp.Model3D ?? "";
                meshKey = (rm == "TO220" || rm == "TO92"
                    || rm == "TO126" || rm == "SOT23"
                    || rm == "SOT223" || rm == "SOT235"
                    || rm == "SOIC8" || rm == "SOIC16"
                    || rm == "DIP8" || rm == "MODULE") ? rm : null;
            }
            else if (comp.IsVaristor)
            {
                // R84: MOV discs -- the oxide disc on radial
                // leads (the placement Model3D picks the can
                // size; procedural, no STEP carries it).
                meshKey = comp.Model3D == "MOV-DISC7"
                    ? "MOV-DISC7" : "MOV-DISC14";
            }
            else if (comp.PartId != null
                && (comp.PartId.StartsWith("ptc-", StringComparison.Ordinal)
                    || comp.PartId.StartsWith("ntc-", StringComparison.Ordinal)
                    || comp.PartId == "diac"
                    || comp.PartId == "diac-db3"))
            {
                // R84: axial glass/resin bodies (PTC/NTC/DIAC) --
                // the placement Model3D (DO-201/DO-35) picks the
                // can; baked when present, axial procedural else.
                string am = comp.Model3D ?? "";
                meshKey = am.StartsWith("DIODE-", StringComparison.Ordinal)
                    ? am
                    : (comp.PartId.StartsWith("ptc-", StringComparison.Ordinal)
                        ? "DIODE-DO201" : "DIODE-DO35");
            }
            else if (comp.IsLamp)
            {
                meshKey = (comp.Model3D == "LAMP-E27"
                    || comp.Model3D == "LAMP-BA15")
                    ? comp.Model3D : "LAMP-GEN";
            }
            else if (comp.IsDiode)
            {
                // Round-5: the baked diode/LED bodies (Model3D set
                // at placement by ApplyDiodeDefaults — DO-41 for the
                // base rectifier, the coloured lens per LED family).
                meshKey = string.IsNullOrEmpty(comp.Model3D)
                    ? "DIODE-DO41"
                    : comp.Model3D;
            }
            PowerLabCubeMeshes.Model step = meshKey != null
                ? PowerLabCubeMeshes.Find(meshKey) : null;
            if (step != null)
            {
                // Round-24: REAL ChilaBoard STEP geometry in the model's
                // own colors. THT value bands are the model's OWN band
                // surfaces (bake v4 keeps them) recolored to the live
                // value — flush with the body, in their real places,
                // never protruding boxes (owner rejection, round-24).
                List<Brush> valueBands = null;
                Dictionary<int, int> bandRank = null;
                if (isResistor && mount != "SMD")
                {
                    valueBands = ResistorBandBrushes(comp);
                    if (step.Bands != null && step.Bands.Count > 0)
                    {
                        bandRank = new Dictionary<int, int>();
                        for (int r = 0; r < step.Bands.Count; r++)
                            if (r < valueBands.Count)
                                bandRank[step.Bands[r]] = r;
                    }
                }
                for (int gi = 0; gi < step.Groups.Count; gi++)
                {
                    PowerLabCubeMeshes.Group g = step.Groups[gi];
                    Color c = g.Color;
                    int rank;
                    if (bandRank != null
                        && bandRank.TryGetValue(gi, out rank))
                        c = ((SolidColorBrush)valueBands[rank]).Color;
                    var gm = new GeometryModel3D(g.Mesh,
                        new DiffuseMaterial(new SolidColorBrush(c)));
                    gm.Freeze();
                    body.Children.Add(gm);
                }
                if (isResistor && mount != "SMD"
                    && (bandRank == null || bandRank.Count == 0)
                    && valueBands != null)
                {
                    // STEP ships without separate bands (0204,
                    // 0207/10): smooth cylinder rings hugging the
                    // body — in place, flush, never cubes.
                    // Round-25: derive the span from the model's OWN
                    // triangles (skip the silver leads) — the Bodies
                    // manifest spans are stale round-21 frames and
                    // put the colours off the body (owner report:
                    // "0204 colours not on the resistor").
                    double bMin, bMax, bRad;
                    if (TryBodySpan(step, out bMin, out bMax, out bRad))
                    {
                        double len = bMax - bMin;
                        double bw = Math.Max(0.08, len * 0.06);
                        double x = bMin + len * 0.14;
                        double rad = bRad * 1.02;
                        for (int i = 0;
                             i < valueBands.Count
                                 && x + bw <= bMin + len * 0.60;
                             i++)
                        {
                            body.Children.Add(
                                BandCylinder(x, x + bw, rad,
                                    valueBands[i]));
                            x += bw * 2.2;
                        }
                    }
                }
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (isResistor && mount == "SMD")
            {
                // Procedural fallback (no baked mesh for this key).
                string smdModel = string.IsNullOrEmpty(comp.Model3D)
                    ? "0805" : comp.Model3D;
                double sl, sw, sh;
                SmdDims(smdModel, out sl, out sw, out sh);
                const double sk = 0.42;
                double bl = sl * sk, bw = sw * sk, bh = sh * sk;
                body.Children.Add(BoxModel(0, 0, 0, bl, bh, bw,
                    Brushes.Black));
                double capL = Math.Min(bl * 0.26, 0.5);
                body.Children.Add(BoxModel(-(bl - capL) / 2, 0, 0,
                    capL, bh * 1.05, bw * 1.05, Brushes.Silver));
                body.Children.Add(BoxModel((bl - capL) / 2, 0, 0,
                    capL, bh * 1.05, bw * 1.05, Brushes.Silver));
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (isResistor)
            {
                // Procedural fallback (no baked mesh for this key).
                string thtModel = string.IsNullOrEmpty(comp.Model3D)
                    ? "0207" : comp.Model3D;
                double tl, td;
                ThtDims(thtModel, out tl, out td);
                const double tk = 0.42;
                double bodyL = tl * tk, bodyD = td * tk;
                body.Children.Add(BoxModel(0, 0, 0,
                    bodyL, bodyD, bodyD, Brushes.Bisque));
                List<Brush> bands = ResistorBandBrushes(comp);
                int n = bands.Count;
                double bandW = Math.Max(0.16, bodyL * 0.1);
                double spanW = bodyL * 0.72;
                for (int i = 0; i < n; i++)
                {
                    double bx = n == 1 ? 0.0
                        : -spanW / 2 + i * (spanW / (n - 1));
                    body.Children.Add(BoxModel(bx, 0, 0,
                        bandW, bodyD * 1.06, bodyD * 1.06, bands[i]));
                }
                double leadLen = Math.Max(0.5, (3.6 - bodyL) / 2);
                body.Children.Add(BoxModel(
                    -(bodyL + leadLen) / 2, 0, 0,
                    leadLen, 0.16, 0.16, Brushes.Silver));
                body.Children.Add(BoxModel(
                    (bodyL + leadLen) / 2, 0, 0,
                    leadLen, 0.16, 0.16, Brushes.Silver));
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.IsTransistor || comp.IsIgbt || comp.IsTriac)
            {
                // Round-65: every placed transistor gets its
                // package — the baked TO-92 STEP when present,
                // else the procedural package in real proportions
                // (TO-220/TO-126/SOT-23 until their STEPs bake).
                AddTransistorProcedural(body,
                    meshKey ?? ((comp.IsMosfet || comp.IsIgbt || comp.IsTriac) ? "TO220" : "TO92"));
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.IsOpamp)
            {
                // Round-67: DIP-8 procedural package (the baked
                // STEP joins the manifest when ChilaBoard ships it).
                // Round-69: the MCP6001 is a SOT-23-5 in silicon —
                // it gets that body, not the DIP.
                if (comp.PartId == "mcp6001")
                    AddSot235Procedural(body);
                else if (comp.PartId == "lm339"
                    || comp.PartId == "lm393")
                    AddDip14Procedural(body);
                else
                    AddDipProcedural(body);
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.IsXfmr)
            {
                // Round-69: procedural EI/EE/CMC bodies in real
                // package proportions (KiCad STEPs — Transformer_THT
                // CHK_EI30/38/42 — bake into the manifest with the
                // offline pipeline; until then the envelopes are
                // the datasheet frames' own).
                AddXfmrProcedural(body, comp);
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.IsFuse)
            {
                // Round-69: glass 5x20 cartridge / 1206 chip fuse
                // bodies (a blown element darkens its end caps).
                AddFuseProcedural(body, comp);
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.IsRelay)
            {
                // R83: the relay body — cube + clear armature window
                // + the real pin row, in the family's own colors.
                AddRelayProcedural(body, meshKey ?? "RELAY-SRD");
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.IsHeader)
            {
                // R83: the header block — black plastic + the gold
                // pin row(s).
                AddHeaderProcedural(body, meshKey ?? "HDR-BLK");
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.IsPot3)
            {
                // R83: the multiturn trimmer — blue block + the
                // brass trim screw + three real terminals.
                AddTrimProcedural(body);
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.IsOpto)
            {
                // R83: the DIP-6 optocoupler — black epoxy body,
                // four leads, the emitter dot on the face.
                AddOptoProcedural(body);
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.PartId == "cap" || comp.PartId == "cap-pol"
                || comp.PartId == "cap-var")
            {
                // R83: cap silhouettes the STEP bake does not carry —
                // the film BOX and the tantalum teardrop (the family
                // law: the graphic follows the dielectric).
                AddCapProcedural(body, meshKey ?? "D5");
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.IsInductor)
            {
                // R83: the inductor family gaps — iron-powder and
                // ferrite toroids, the air-core solenoid, the
                // shielded drum (real silhouettes, real colors).
                AddInductorProcedural(body, meshKey ?? "L6-8-3");
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.IsReg)
            {
                // R84: every regulator gets its real package --
                // TO-220/TO-92/SOT-23 via the transistor builder,
                // SOT-223/SOT-235, SOIC-8/16, DIP-8 and the
                // encapsulated modules procedural.
                AddRegProcedural(body, comp,
                    meshKey ?? RegKindDefault(comp));
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.IsVaristor)
            {
                // R84: the MOV disc on its radial leads.
                AddMovProcedural(body, meshKey ?? "MOV-DISC14");
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.IsLamp)
            {
                // R84: glass envelope + filament + screw shell.
                AddLampProcedural(body, meshKey ?? "LAMP-GEN");
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.PartId == "voltmeter"
                || comp.PartId == "ammeter")
            {
                AddMeterProcedural(body, comp.PartId == "voltmeter");
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.PartId == "vsource"
                || comp.PartId == "isource"
                || comp.PartId == "pulse"
                || comp.PartId == "noise")
            {
                AddSourceProcedural(body, comp.PartId);
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.PartId == "gnd")
            {
                AddGroundProcedural(body);
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.PartId == "potentiometer")
            {
                AddPotProcedural(body);
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else if (comp.IsDiode
                || (comp.PartId != null
                    && (comp.PartId.StartsWith("ptc-", StringComparison.Ordinal)
                        || comp.PartId.StartsWith("ntc-", StringComparison.Ordinal)
                        || comp.PartId == "diac"
                        || comp.PartId == "diac-db3")))
            {
                // R84: axial glass/resin body -- the safety net
                // for any diode-family key the STEP bake has not
                // carried yet (PTC/NTC/DIAC land here too).
                AddAxialProcedural(body, meshKey ?? "DIODE-DO41");
                CubeHint.Visibility = Visibility.Collapsed;
            }
            else
            {
                // Placeholder block for parts with no baked STEP yet.
                body.Children.Add(BoxModel(0, 0, 0, 3.0, 1.6, 1.2,
                    Brushes.SteelBlue));
                CubeHint.Text = "3D model: ChilaBoard import pending";
                CubeHint.Visibility = Visibility.Visible;
            }
            // Round-69 follow-up: the standard per-part fit — a
            // bounding-sphere/FOV law replaces the old
            // largest*1.7+1 (capped at 60, which cropped every
            // big body: EI86 overflowed the frame). The sphere
            // radius comes from the body's own Bounds diagonal;
            // the distance seats the whole sphere inside the
            // tighter of the vertical/horizontal FOV (aspect-
            // aware), so 0402 and EI86 alike start fully framed
            // and the zoom wheel steps around that standard.
            Rect3D ext = body.Bounds;
            double largest = Math.Max(ext.SizeX,
                Math.Max(ext.SizeY, ext.SizeZ));
            if (largest > 0.01)
            {
                double diag = Math.Sqrt(ext.SizeX * ext.SizeX
                    + ext.SizeY * ext.SizeY + ext.SizeZ * ext.SizeZ);
                double rad = Math.Max(0.5 * diag, 0.01);
                double fovV = (_cubeCam != null
                    ? _cubeCam.FieldOfView : 32.0) * Math.PI / 180.0;
                double aspect = 1.6;
                if (PartCube != null && PartCube.ActualHeight > 1.0
                    && PartCube.ActualWidth > 1.0)
                    aspect = PartCube.ActualWidth
                        / PartCube.ActualHeight;
                double fovH = 2.0 * Math.Atan(
                    Math.Tan(fovV / 2.0) * aspect);
                double fov = Math.Min(fovV, fovH);
                double fitD = rad / Math.Sin(fov / 2.0) * 0.95;
                _cubeFit = Math.Max(4.0, Math.Min(800.0, fitD));
            }
            _cubeDist = _cubeFit;
            UpdateCubeCamera();

            var visual = new ModelVisual3D { Content = body };
            var xform = new Transform3DGroup();
            xform.Children.Add(new RotateTransform3D(_cubeRotX));
            xform.Children.Add(new RotateTransform3D(_cubeRotY));
            visual.Transform = xform;
            PartCube.Children.Add(visual);
        }

        // ============================ variable + limit (round-17)

        private SchematicComponent VariableComp()
        {
            if (_doc == null || _selectedComponentId == null)
                return null;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            return IsSourcePart(comp) ? comp : null;
        }

        private void OnSourceVarChanged(object sender,
            RoutedEventArgs e)
        {
            if (_syncingPanel) return;
            SchematicComponent comp = VariableComp();
            if (comp == null) return;
            bool on = SourceVarBox.IsChecked == true;
            PushUndo();
            comp.SourceVariable = on;
            if (on)
            {
                double num;
                if (!double.TryParse(SourceValueBox.Text,
                        NumberStyles.Float, CultureInfo.InvariantCulture,
                        out num))
                    num = 0.0;
                double canonical = num
                    * ComboFactor(SourceValueUnitBox);
                comp.SourceVarValue = canonical;
                comp.SourceVarMin = 0.0;
                comp.SourceVarMax = canonical > 0 ? canonical
                    : (comp.PartId == "isource" ? 0.1 : 12.0);
                comp.SourceVarStep = comp.SourceVarMax / 24.0;
                if (comp.SourceVarStep <= 0) comp.SourceVarStep = 0.5;
                if (comp.SourceVarIntervalS <= 0)
                    comp.SourceVarIntervalS = 0.5;
                comp.SourceVarAuto = false;
                double freq = 50.0;
                double fnum;
                if (double.TryParse(SourceFreqBox.Text,
                        NumberStyles.Float, CultureInfo.InvariantCulture,
                        out fnum))
                {
                    freq = fnum * ComboFactor(SourceFreqUnitBox);
                }
                if (freq > 0) comp.SourceVarFreqHz = freq;
            }
            SyncVariablePanel(comp);
            MarkDirty();
            RefreshSheet();
            SetStatus(on
                ? "Variable mode ON — the slider now drives this "
                    + "source live while the simulation runs."
                : "Variable mode OFF — the source follows its Value "
                    + "box again.");
        }

        private void OnSourceVarSlider(object sender,
            RoutedPropertyChangedEventArgs<double> e)
        {
            if (_syncingPanel) return;
            SchematicComponent comp = VariableComp();
            if (comp == null || !comp.SourceVariable) return;
            comp.SourceVarValue = SourceVarSlider.Value;
            SourceVarReadout.Text = PowerLabGeometry.FormatEngineering(
                comp.SourceVarValue, SourceFamilyUnit(comp));
            // No undo snapshot: the slider is continuous (the
            // checkbox toggle above is the undoable step).
            MarkDirty();
        }

        private void OnSourceVarAutoChanged(object sender,
            RoutedEventArgs e)
        {
            if (_syncingPanel) return;
            SchematicComponent comp = VariableComp();
            if (comp == null) return;
            PushUndo();
            comp.SourceVarAuto = SourceVarAutoBox.IsChecked == true;
            SourceVarSlider.IsEnabled = !comp.SourceVarAuto;
            MarkDirty();
            RefreshSheet();
            SetStatus(comp.SourceVarAuto
                ? "Auto sweep ON — the source steps through "
                    + "Min..Max every Interval."
                : "Auto sweep OFF — the slider is manual again.");
        }

        private void OnSourceVarSweepChanged(object sender,
            TextChangedEventArgs e)
        {
            ApplySweepFields();
        }

        private void OnSourceVarSweepUnitChanged(object sender,
            SelectionChangedEventArgs e)
        {
            ApplySweepFields();
        }

        private void ApplySweepFields()
        {
            if (_syncingPanel) return;
            SchematicComponent comp = VariableComp();
            if (comp == null) return;
            double uf = ComboFactor(SourceVarSweepUnitBox);
            if (uf <= 0) uf = 1.0;
            double min, max, step, iv;
            bool ok = true;
            ok &= double.TryParse(SourceVarMinBox.Text,
                NumberStyles.Float, CultureInfo.InvariantCulture,
                out min);
            ok &= double.TryParse(SourceVarMaxBox.Text,
                NumberStyles.Float, CultureInfo.InvariantCulture,
                out max);
            ok &= double.TryParse(SourceVarStepBox.Text,
                NumberStyles.Float, CultureInfo.InvariantCulture,
                out step);
            if (!ok) return;
            min *= uf;
            max *= uf;
            step *= uf;
            if (max < min) max = min;
            if (step <= 0) step = (max - min) / 24.0;
            if (step <= 0) step = 0.5;
            comp.SourceVarMin = min;
            comp.SourceVarMax = max;
            comp.SourceVarStep = step;
            if (double.TryParse(SourceVarIntervalBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out iv) && iv > 0)
            {
                comp.SourceVarIntervalS = iv;
            }
            bool prev = _syncingPanel;
            _syncingPanel = true;
            SourceVarSlider.Minimum = min;
            SourceVarSlider.Maximum = max > min ? max : min + 1.0;
            _syncingPanel = prev;
            MarkDirty();
        }

        private void OnSourceFreqSlider(object sender,
            RoutedPropertyChangedEventArgs<double> e)
        {
            if (_syncingPanel) return;
            SchematicComponent comp = VariableComp();
            if (comp == null || !comp.SourceVariable) return;
            comp.SourceVarFreqHz = SourceFreqSlider.Value;
            SourceFreqReadout.Text = PowerLabGeometry.FormatEngineering(
                comp.SourceVarFreqHz, "Hz");
            MarkDirty();
        }

        /// <summary>The frequency slider's min/max/step (round-32 —
        /// the owner's "استپا رو نداره که براش تعیین کنم مین مکس
        /// استپش" ask): typed values land on the component
        /// immediately and the slider re-ranges around the current
        /// frequency.</summary>
        private void OnSourceFreqRangeChanged(object sender,
            TextChangedEventArgs e)
        {
            if (_syncingPanel || _selectedComponentId == null
                || _doc == null) return;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null || !comp.SourceVariable) return;
            double flo, fhi, fstep;
            if (!double.TryParse(SourceFreqMinBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out flo)) flo = comp.SourceFreqMin;
            if (!double.TryParse(SourceFreqMaxBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out fhi)) fhi = comp.SourceFreqMax;
            if (!double.TryParse(SourceFreqStepBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out fstep)) fstep = comp.SourceFreqStep;
            if (!(flo >= 0.0)) flo = 0.0;
            if (!(fhi > flo)) fhi = flo + 1.0;
            if (!(fstep > 0.0)) fstep = 1.0;
            comp.SourceFreqMin = flo;
            comp.SourceFreqMax = fhi;
            comp.SourceFreqStep = fstep;
            bool prev = _syncingPanel;
            _syncingPanel = true;
            SourceFreqSlider.Minimum = flo;
            SourceFreqSlider.Maximum = fhi;
            SourceFreqSlider.TickFrequency = fstep;
            double fv = comp.SourceVarFreqHz;
            if (fv < flo) fv = flo;
            if (fv > fhi) fv = fhi;
            SourceFreqSlider.Value = fv;
            SourceFreqReadout.Text = PowerLabGeometry.FormatEngineering(
                comp.SourceVarFreqHz, "Hz");
            _syncingPanel = prev;
            MarkDirty();
        }

        /// <summary>While an auto sweep runs, the selected source's
        /// slider rides along (round-17).</summary>
        private void FollowAutoSweep()
        {
            SchematicComponent comp = VariableComp();
            if (comp == null || !comp.SourceVariable
                || !comp.SourceVarAuto) return;
            _syncingPanel = true;
            double lo = SourceVarSlider.Minimum;
            double hi = SourceVarSlider.Maximum;
            double v = comp.SourceVarValue;
            if (v < lo) v = lo;
            if (v > hi) v = hi;
            SourceVarSlider.Value = v;
            SourceVarReadout.Text = PowerLabGeometry.FormatEngineering(
                comp.SourceVarValue, SourceFamilyUnit(comp));
            _syncingPanel = false;
        }

        private void OnSourceLimitChanged(object sender,
            RoutedEventArgs e)
        {
            if (_syncingPanel) return;
            SchematicComponent comp = VariableComp();
            if (comp == null) return;
            PushUndo();
            comp.SourceCurrentLimited =
                SourceLimitBox.IsChecked == true;
            ApplyLimitValue(comp);
            MarkDirty();
            RefreshSheet();
            SetStatus(comp.SourceCurrentLimited
                ? "Current limit ON — the source clamps to the "
                    + "setpoint (CC mode)."
                : "Current limit OFF — the source gives everything.");
        }

        private void OnSourceLimitValueChanged(object sender,
            TextChangedEventArgs e)
        {
            if (_syncingPanel) return;
            SchematicComponent comp = VariableComp();
            if (comp == null) return;
            ApplyLimitValue(comp);
            MarkDirty();
        }

        private void OnSourceLimitUnitChanged(object sender,
            SelectionChangedEventArgs e)
        {
            if (_syncingPanel) return;
            SchematicComponent comp = VariableComp();
            if (comp == null) return;
            ApplyLimitValue(comp);
            MarkDirty();
        }

        private void ApplyLimitValue(SchematicComponent comp)
        {
            double num;
            if (!double.TryParse(SourceLimitBoxVal.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out num))
                return;
            double amps = num * ComboFactor(SourceLimitUnitBox);
            if (amps > 0) comp.SourceCurrentLimitA = amps;
        }

        // ======================================= probe (round-17)

        private void OnProbeTool(object sender, RoutedEventArgs e)
        {
            SetTool(SchematicTool.Probe);
        }

        private void OnCanvasSliderDragStarted(SchematicComponent comp)
        {
            PushUndo();
        }

        private void OnCanvasSliderDragEnded(SchematicComponent comp)
        {
            SyncVariablePanel(comp);
            MarkDirty();
            RefreshSheet();
            SetStatus("Variable source = "
                + PowerLabGeometry.FormatEngineering(
                    comp.SourceVarValue, SourceFamilyUnit(comp))
                + (comp.SourceVarAuto
                    ? " — auto sweep taken over manually." : "."));
        }

        private void OnProbeRotChanged(object sender,
            SelectionChangedEventArgs e)
        {
            if (_syncingPanel) return;
            NetLabel label = SelectedProbe();
            if (label == null) return;
            int rot = ProbeRotBox.SelectedIndex * 90;
            if (((label.Rotation % 360) + 360) % 360 == rot) return;
            PushUndo();
            label.Rotation = rot;
            MarkDirty();
            RefreshSheet();
        }

        private NetLabel SelectedProbe()
        {
            if (_doc == null || SheetCanvas == null) return null;
            return _doc.Sheet.FindLabel(SheetCanvas.SelectedLabelId);
        }

        private void OnCanvasLabelAddRequested(int x, int y)
        {
            if (_doc == null) return;
            PushUndo();
            NetLabel label = _doc.Sheet.AddLabel(
                NextProbeName(), x, y);
            if (label == null)
            {
                DiscardTopUndo();
                return;
            }
            SheetCanvas.FreshLabelSelection(label.Id);
            _selectedComponentId = null;
            _selectedWireId = null;
            ShowProbe(label);
            MarkDirty(true);
            UpdateCounts();
            RefreshSheet();
            SetStatus("Probe " + label.Text + " placed — place another "
                + "with the SAME name to bridge the nets, or rename "
                + "it here in Properties.");
        }

        /// <summary>A, B, … Z, AA, AB … — the first name no label
        /// on the sheet is using.</summary>
        private string NextProbeName()
        {
            for (int n = 1; n < 1000; n++)
            {
                string candidate = ProbeNameFor(n);
                bool taken = false;
                for (int i = 0; i < _doc.Sheet.Labels.Count; i++)
                {
                    if (_doc.Sheet.Labels[i].Text == candidate)
                    {
                        taken = true;
                        break;
                    }
                }
                if (!taken) return candidate;
            }
            return "P" + _doc.Sheet.Labels.Count.ToString(
                CultureInfo.InvariantCulture);
        }

        private static string ProbeNameFor(int n)
        {
            string s = "";
            while (n > 0)
            {
                n--;
                s = (char)('A' + (n % 26)) + s;
                n /= 26;
            }
            return s;
        }

        private void OnCanvasLabelSelected(string id)
        {
            NetLabel label = _doc != null
                ? _doc.Sheet.FindLabel(id) : null;
            if (label == null)
            {
                HideSelection();
                return;
            }
            _selectedComponentId = null;
            _selectedWireId = null;
            ShowProbe(label);
        }

        private void OnCanvasLabelDragStarted(string id)
        {
            PushUndo();
        }

        private void OnCanvasLabelDragEnded(string id)
        {
            MarkDirty(true);
            UpdateCounts();
            RefreshSheet();
            SetStatus("Probe moved.");
        }

        private void ShowProbe(NetLabel label)
        {
            SelectionHint.Visibility = Visibility.Collapsed;
            SelectionPanel.Visibility = Visibility.Collapsed;
            SourcePanel.Visibility = Visibility.Collapsed;
            MarkupPanel.Visibility = Visibility.Collapsed;
            WirePanel.Visibility = Visibility.Collapsed;
            ProbePanel.Visibility = Visibility.Visible;
            _selectedComponentId = null;
            _selectedWireId = null;

            _syncingPanel = true;
            ProbeIdBox.Text = label.Text;
            ProbeLenBox.Text = PowerLabGeometry.FormatSpice(
                label.LengthMm);
            ProbeLenUnitBox.SelectedIndex = 0;
            ProbeDiaBox.Text = label.DiameterMils.ToString("0.##",
                CultureInfo.InvariantCulture);
            ProbeDiaUnitBox.SelectedIndex = 0;
            int rot = ((label.Rotation % 360) + 360) % 360;
            ProbeRotBox.SelectedIndex = rot / 90;
            UpdateProbeResistance(label);
            _syncingPanel = false;
        }

        private void UpdateProbeResistance(NetLabel label)
        {
            double temp = _doc != null ? _doc.Ambient.TemperatureC : 25.0;
            double rh = _doc != null ? _doc.Ambient.HumidityPercent : 50.0;
            double ohm = PowerLabWirePhysics.ResistanceOhm(
                label.LengthMm, label.DiameterMils, temp, rh);
            ProbeResText.Text = PowerLabGeometry.FormatEngineering(
                ohm, "\u03a9");
        }

        private void OnProbeIdChanged(object sender,
            TextChangedEventArgs e)
        {
            if (_syncingPanel) return;
            NetLabel label = SelectedProbe();
            if (label == null) return;
            string text = ProbeIdBox.Text;
            if (string.IsNullOrWhiteSpace(text)) return;
            if (label.Text == text) return;
            label.Text = text;
            MarkDirty(true);
            RefreshSheet();
        }

        private void OnProbeLeadChanged(object sender,
            TextChangedEventArgs e)
        {
            ApplyProbeLead();
        }

        private void OnProbeLeadUnitChanged(object sender,
            SelectionChangedEventArgs e)
        {
            ApplyProbeLead();
        }

        private void ApplyProbeLead()
        {
            if (_syncingPanel) return;
            NetLabel label = SelectedProbe();
            if (label == null) return;
            double len, dia;
            bool lenOk = double.TryParse(ProbeLenBox.Text,
                NumberStyles.Float, CultureInfo.InvariantCulture, out len)
                && FiniteNumber(len) && len >= 0.0;
            bool diaOk = double.TryParse(ProbeDiaBox.Text,
                NumberStyles.Float, CultureInfo.InvariantCulture, out dia)
                && FinitePositive(dia);
            if (!lenOk || !diaOk)
            {
                SetStatus("Probe lead requires a finite non-negative length "
                    + "and a finite positive diameter.");
                return;
            }
            len *= ComboFactor(ProbeLenUnitBox);
            dia *= ComboFactor(ProbeDiaUnitBox);
            if (!FiniteNumber(len) || len < 0.0 || !FinitePositive(dia))
            {
                SetStatus("Probe lead is outside the finite numeric range.");
                return;
            }
            label.LengthMm = len;
            label.DiameterMils = dia;
            UpdateProbeResistance(label);
            MarkDirty(true);
            RefreshSheet();
        }

        private void OnProbeDelete(object sender, RoutedEventArgs e)
        {
            NetLabel label = SelectedProbe();
            if (label == null || _doc == null) return;
            string id = label.Id;
            PushUndo();
            if (!_doc.Sheet.RemoveLabel(id))
            {
                DiscardTopUndo();
                return;
            }
            SheetCanvas.ClearAllSelections();
            HideSelection();
            MarkDirty(true);
            UpdateCounts();
            RefreshSheet();
            SetStatus("Probe deleted.");
        }

        private void UpdateLivePanels()
        {
            if (_simEngine == null)
            {
                WireLiveCurrentText.Text = "\u2014";
                WireLiveDropText.Text = "\u2014";
                WireLiveTempText.Text = "\u2014";
                WireLiveResText.Text = "\u2014";
                WireLiveStressText.Text = "\u2014";
                CompLiveVText.Text = "\u2014";
                CompLiveIText.Text = "\u2014";
                CompLivePText.Text = "\u2014";
                CompLiveTempText.Text = "\u2014";
                return;
            }

            if (WirePanel.Visibility == Visibility.Visible
                && _selectedWireId != null)
            {
                double i = _simEngine.WireCurrentA(_selectedWireId);
                double r = _simEngine.WireResistanceOhm(_selectedWireId);
                double t = _simEngine.WireTemperatureC(_selectedWireId);
                double s = _simEngine.WireStress(_selectedWireId);
                WireLiveCurrentText.Text = PowerLabGeometry
                    .FormatEngineering(i, "A");
                WireLiveDropText.Text = PowerLabGeometry
                    .FormatEngineering(i * r, "V");
                WireLiveTempText.Text = PowerLabGeometry
                    .FormatEngineering(t, "\u00b0C");
                WireLiveResText.Text = PowerLabGeometry
                    .FormatEngineering(r, "\u03a9");
                WireLiveStressText.Text =
                    (s * 100.0).ToString("0",
                        CultureInfo.InvariantCulture) + " %";
            }

            if (CompLivePanel.Visibility == Visibility.Visible
                && _selectedComponentId != null)
            {
                double v = _simEngine.ComponentVoltageV(
                    _selectedComponentId);
                double i = _simEngine.ComponentCurrentA(
                    _selectedComponentId);
                CompLiveVText.Text = double.IsNaN(v) ? "\u2014"
                    : PowerLabGeometry.FormatEngineering(v, "V");
                CompLiveIText.Text = double.IsNaN(i) ? "\u2014"
                    : PowerLabGeometry.FormatEngineering(i, "A");
                // Round-25: DISSIPATED watts (capacitors: ESR +
                // leakage + tan delta heat — not reactive V*I).
                double pw = _simEngine.ComponentPowerW(
                    _selectedComponentId);
                CompLivePText.Text = double.IsNaN(pw) ? "\u2014"
                    : PowerLabGeometry.FormatEngineering(pw, "W");

                // Round-22: the part's own LIVE block carries its body
                // temperature — the owner wants heat next to V/I/P in
                // Properties, never on a top-bar line.
                SchematicComponent live = null;
                for (int k = 0; k < _doc.Sheet.Components.Count; k++)
                {
                    if (_doc.Sheet.Components[k].Id
                        == _selectedComponentId)
                    {
                        live = _doc.Sheet.Components[k];
                        break;
                    }
                }
                // Round-67: a lamp's ThermalTempC is the filament
                // KELVIN temperature (2700 K at rating) — showing it
                // raw as \u00b0C read "2700 \u00b0C". Convert honestly.
                double shownTempC = (live != null && live.IsLamp)
                    ? live.ThermalTempC - 273.15
                    : (live != null ? live.ThermalTempC : 0.0);
                CompLiveTempText.Text = live == null ? "\u2014"
                    : PowerLabGeometry.FormatEngineering(
                        shownTempC, "\u00b0C");
            }
        }

        private void HideSelection()
        {
            SelectionPanel.Visibility = Visibility.Collapsed;
            SourcePanel.Visibility = Visibility.Collapsed;
            MarkupPanel.Visibility = Visibility.Collapsed;
            WirePanel.Visibility = Visibility.Collapsed;
            ProbePanel.Visibility = Visibility.Collapsed;
            CompLivePanel.Visibility = Visibility.Collapsed;
            SelectionHint.Visibility = Visibility.Visible;
            if (_selectionHintDefault != null) SelectionHint.Text = _selectionHintDefault;
        }

        // ============================================ docks (round-15)

        // Remembered dock widths: the user's drag survives a
        // collapse / expand cycle (the defaults mirror the XAML —
        // the right dock ships wider than round-14's 316 px).
        private double _leftDockWidth = 248.0;
        private double _rightDockWidth = 360.0;

        private void OnToggleLeftDock(object sender, RoutedEventArgs e)
        {
            if (LeftDockColumn == null || LeftDockBorder == null) return;
            bool show = LeftDockToggle.IsChecked == true;
            if (show)
            {
                LeftDockColumn.MinWidth = 200;
                LeftDockColumn.Width = new GridLength(_leftDockWidth);
                LeftDockBorder.Visibility = Visibility.Visible;
            }
            else
            {
                if (LeftDockColumn.Width.Value > 0.0)
                    _leftDockWidth = LeftDockColumn.Width.Value;
                LeftDockColumn.MinWidth = 0;
                LeftDockColumn.Width = new GridLength(0);
                LeftDockBorder.Visibility = Visibility.Collapsed;
            }
            if (SheetCanvas != null) SheetCanvas.Refresh();
        }

        private void OnToggleRightDock(object sender, RoutedEventArgs e)
        {
            if (RightDockColumn == null || RightDockBorder == null) return;
            bool show = RightDockToggle.IsChecked == true;
            if (show)
            {
                RightDockColumn.MinWidth = 260;
                RightDockColumn.Width = new GridLength(_rightDockWidth);
                RightDockBorder.Visibility = Visibility.Visible;
                SplitterColumn.Width = GridLength.Auto;
                if (RightDockSplitter != null)
                    RightDockSplitter.Visibility = Visibility.Visible;
            }
            else
            {
                if (RightDockColumn.Width.Value > 0.0)
                    _rightDockWidth = RightDockColumn.Width.Value;
                RightDockColumn.MinWidth = 0;
                RightDockColumn.Width = new GridLength(0);
                RightDockBorder.Visibility = Visibility.Collapsed;
                SplitterColumn.Width = new GridLength(0);
                if (RightDockSplitter != null)
                    RightDockSplitter.Visibility = Visibility.Collapsed;
            }
            if (SheetCanvas != null) SheetCanvas.Refresh();
        }

        // ============================================ meters (round-15)

        private void ConfigureMeterPanel(SchematicComponent component)
        {
            bool isVolt = component.PartId == "voltmeter";
            bool isAmp = component.PartId == "ammeter";
            bool isMeter = isVolt || isAmp;
            MeterPanel.Visibility = isMeter
                ? Visibility.Visible : Visibility.Collapsed;
            CompLivePanel.Visibility = isMeter
                ? Visibility.Collapsed : Visibility.Visible;
            if (!isMeter) return;
            // A meter's own Value is the1 mΩ shunt — not something
            // the operator edits; the readout is the property here.
            ValueLabel.Visibility = Visibility.Collapsed;
            ValueBox.Visibility = Visibility.Collapsed;
            MeterHintText.Text = isVolt
                ? "Voltmeter — wired in PARALLEL across the two nodes. "
                    + "Ideal input: it draws no current and loads "
                    + "nothing. The pill on the sheet shows the live "
                    + "reading with auto-scaled units."
                : "Ammeter — wired in SERIES through the branch. "
                    + "Ideal: its 1 mΩ shunt drops no meaningful "
                    + "voltage. The pill on the sheet shows the live "
                    + "reading with auto-scaled units.";
            UpdateMeterReadout();
        }

        // P0 instruments: the panel is a DMM — publish at 5 Hz
        // (200 ms wall), not per sim tick. The engine value is
        // already a 200 ms-sim windowed mean; the throttle kills
        // text churn/autorange flicker on the UI thread. A
        // component switch always paints immediately.
        private long _meterPanelTs;
        private string _meterPanelCompId;

        private void UpdateMeterReadout()
        {
            if (MeterPanel == null
                || MeterPanel.Visibility != Visibility.Visible) return;
            if (_selectedComponentId == null || _doc == null) return;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null || (comp.PartId != "voltmeter"
                && comp.PartId != "ammeter")) return;
            long nowTs = System.Diagnostics.Stopwatch.GetTimestamp();
            bool sameComp = _meterPanelCompId == comp.Id;
            if (sameComp && _meterPanelTs != 0
                && nowTs - _meterPanelTs
                    < System.Diagnostics.Stopwatch.Frequency / 5)
                return;
            _meterPanelTs = nowTs;
            _meterPanelCompId = comp.Id;
            string text = PowerLabGeometry.FormatEngineering(
                comp.MeterReading,
                comp.PartId == "voltmeter" ? "V" : "A");
            if (comp.PartId == "ammeter")
            {
                text += "  rms " + PowerLabGeometry.FormatEngineering(
                    comp.MeterRms, "A");
            }
            MeterReadoutText.Text = text;
        }

        // ============================================ repair (round-14)

        /// <summary>The Repair button: wipe EVERY burn effect —
        /// melted (Broken) wires and thermal stress alike — and
        /// restart the simulation from t = 0 so the sheet is clean
        /// before the next move.</summary>
        private void OnRepairBurn(object sender, RoutedEventArgs e)
        {
            if (_doc == null) return;
            int burned = 0;
            for (int i = 0; i < _doc.Sheet.Wires.Count; i++)
            {
                SchematicWire w = _doc.Sheet.Wires[i];
                if (w == null) continue;
                if (w.Broken || w.ThermalStress > 0.0) burned++;
                w.Broken = false;
                w.ThermalStress = 0.0;
            }
            for (int i = 0; i < _doc.Sheet.Components.Count; i++)
            {
                SchematicComponent c = _doc.Sheet.Components[i];
                if (c == null) continue;
                bool wasBurned = c.Burned;
                bool wasWelded = c.IsSwitch && c.SwitchWelded;
                bool wasFailedShort = c.FailedShort;
                if (!wasBurned && !wasWelded && !wasFailedShort) continue;
                c.Burned = false;
                c.FailedShort = false;   // round-24: Repair reseals
                if (wasWelded)
                {
                    // round-30: fresh contacts — the weld and its
                    // arc residue clear; the state machine settles
                    // the contact on the user's request next step.
                    c.SwitchWelded = false;
                    c.SwitchArcFactor = 1.0;
                }
                burned++;
            }
            bool wasRunning = _simTimer != null && _simTimer.IsEnabled;
            if (burned > 0) PushUndo();
            MarkDirty();
            UpdateCounts();
            if (wasRunning) StopSimulation();
            if (wasRunning) StartSimulation();
            if (SheetCanvas != null) SheetCanvas.Refresh();
            string tail = wasRunning
                ? " — simulation restarted from t = 0."
                : ".";
            SetStatus(burned > 0
                ? "Repair: " + burned.ToString(CultureInfo.InvariantCulture)
                    + " burn/weld effect(s) cleared" + tail
                : "Repair: nothing was burned or welded" + tail);
        }

        // ============================================ sources (round-14)

        private static bool IsSourcePart(SchematicComponent comp)
        {
            // Round-15: the source family now includes the noise
            // and pulse-train generators — same panel, same Value
            // grammar (they are voltage sources underneath).
            return comp != null
                && (comp.PartId == "vsource" || comp.PartId == "isource"
                    || comp.PartId == "noise" || comp.PartId == "pulse");
        }

        private static double ComboFactor(ComboBox box)
        {
            var item = box != null ? box.SelectedItem as ComboBoxItem : null;
            double f;
            if (item != null && item.Tag != null
                && double.TryParse(item.Tag.ToString(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out f))
                return f;
            return 1.0;
        }

        private static double FactorAt(ComboBox box, int index)
        {
            var item = index >= 0 && index < box.Items.Count
                ? box.Items[index] as ComboBoxItem : null;
            double f;
            if (item != null && item.Tag != null
                && double.TryParse(item.Tag.ToString(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out f))
                return f;
            return 1.0;
        }

        /// <summary>The unit whose factor reads the value in the
        /// [1, 1000) engineering window (12 -> V, 0.012 -> mV …).</summary>
        private static int BestUnitIndex(double v, ComboBox box)
        {
            v = Math.Abs(v);
            if (v == 0.0) return box.Items.Count / 2;
            for (int i = 0; i < box.Items.Count; i++)
            {
                double f = FactorAt(box, i);
                if (f <= 0) continue;
                double n = v / f;
                if (n >= 1.0 && n < 1000.0) return i;
            }
            int best = 0;
            for (int i = 0; i < box.Items.Count; i++)
            {
                double f = FactorAt(box, i);
                if (f > 0 && v / f >= 1.0) best = i;
            }
            return best;
        }

        private static void SetParamBox(TextBox box, ComboBox unit,
            double canonical)
        {
            int i = BestUnitIndex(canonical, unit);
            unit.SelectedIndex = i;
            box.Text = PowerLabGeometry.FormatSpice(
                canonical / FactorAt(unit, i));
        }

        /// <summary>Show/hide the source block for the selection and
        /// fill every box from the component (called under
        /// _syncingPanel so no handler mutates the document).</summary>
        private void ConfigureSourcePanel(SchematicComponent component)
        {
            bool isSource = IsSourcePart(component);
            SourcePanel.Visibility = isSource
                ? Visibility.Visible : Visibility.Collapsed;
            ValueLabel.Visibility = isSource
                ? Visibility.Collapsed : Visibility.Visible;
            ValueBox.Visibility = isSource
                ? Visibility.Collapsed : Visibility.Visible;
            if (!isSource) return;

            bool isCurrent = component.PartId == "isource";
            string[] vCaps = isCurrent
                ? new string[] { "nA", "\u00b5A", "mA", "A", "kA" }
                : new string[] { "nV", "\u00b5V", "mV", "V", "kV" };
            for (int i = 0; i < SourceValueUnitBox.Items.Count
                && i < vCaps.Length; i++)
            {
                var item = SourceValueUnitBox.Items[i] as ComboBoxItem;
                if (item != null) item.Content = vCaps[i];
            }
            string[] aCaps = isCurrent
                ? new string[] { "nA", "\u00b5A", "mA", "A" }
                : new string[] { "nV", "\u00b5V", "mV", "V" };
            for (int i = 0; i < SourceNoiseUnitBox.Items.Count
                && i < aCaps.Length; i++)
            {
                var item = SourceNoiseUnitBox.Items[i] as ComboBoxItem;
                if (item != null) item.Content = aCaps[i];
            }
            for (int i = 0; i < SourceRippleUnitBox.Items.Count
                && i < aCaps.Length; i++)
            {
                var item = SourceRippleUnitBox.Items[i] as ComboBoxItem;
                if (item != null) item.Content = aCaps[i];
            }
            for (int i = 0; i < SourceVarSweepUnitBox.Items.Count
                && i < vCaps.Length; i++)
            {
                var item = SourceVarSweepUnitBox.Items[i]
                    as ComboBoxItem;
                if (item != null) item.Content = vCaps[i];
            }

            string value = component.Value ?? "";
            // Round-15: ONE parser fills the panel — the engine's
            // ParseSourceInfo reads any kind (DC…spikes), so the
            // boxes and ParseWaveValue can never drift apart.
            PowerLabSimulationEngine.SourceValueInfo info =
                PowerLabSimulationEngine.ParseSourceInfo(value);
            int wave = info.Wave;
            double amp = wave == 0 ? info.Dc : info.Amp;
            double offset = wave == 0 ? 0.0 : info.Offset;
            double freq = wave == 0 ? 50.0 : info.FreqHz;
            if (double.IsNaN(amp)) amp = 0.0;
            if (double.IsNaN(offset)) offset = 0.0;
            // Round-42: WHITE's corner and SPIKES' arrival rate
            // live in their OWN fields (ParseWaveValue hard-codes
            // FreqHz = 50 for both) — reading FreqHz here snapped
            // the box back to 50 on every reconfigure, and the
            // next compose rewrote the Value with 50 too (the
            // owner's «فرکانسش روی 50 وای میسه»).
            if (wave == 7 && info.FcHz > 0.0) freq = info.FcHz;
            if (wave == 8 && info.SpikeRateHz > 0.0)
                freq = info.SpikeRateHz;
            if (double.IsNaN(freq) || freq <= 0) freq = 50.0;

            SourceWaveBox.SelectedIndex = wave;
            int vi = BestUnitIndex(amp, SourceValueUnitBox);
            SourceValueUnitBox.SelectedIndex = vi;
            SourceValueBox.Text = PowerLabGeometry.FormatSpice(
                amp / FactorAt(SourceValueUnitBox, vi));
            SourceOffsetBox.Text = PowerLabGeometry.FormatSpice(
                offset / FactorAt(SourceValueUnitBox, vi));
            int fi = BestUnitIndex(freq, SourceFreqUnitBox);
            SourceFreqUnitBox.SelectedIndex = fi;
            SourceFreqBox.Text = PowerLabGeometry.FormatSpice(
                freq / FactorAt(SourceFreqUnitBox, fi));

            // The kind-specific boxes (round-15): duty, burst
            // count/gap, poisson width / spike decay.
            double duty = info.DutyPct;
            if (double.IsNaN(duty) || duty <= 0) duty = 50.0;
            SourceDutyBox.Text = PowerLabGeometry.FormatSpice(duty);
            double count = info.BurstN;
            if (double.IsNaN(count) || count <= 0) count = 4.0;
            SourceCountBox.Text = PowerLabGeometry.FormatSpice(count);
            double gap = info.BurstGapS;
            if (double.IsNaN(gap) || gap < 0)
                gap = freq > 0 ? 1.0 / freq : 0.002;
            int gi = BestUnitIndex(gap, SourceGapUnitBox);
            if (gi < 0) gi = 1;
            SourceGapUnitBox.SelectedIndex = gi;
            SourceGapBox.Text = PowerLabGeometry.FormatSpice(
                gap / FactorAt(SourceGapUnitBox, gi));
            double wd = wave == 8
                ? info.SpikeDecayS : info.WidthS;
            if (double.IsNaN(wd) || wd <= 0) wd = 1e-4;
            int wi = BestUnitIndex(wd, SourceWidthUnitBox);
            if (wi < 0) wi = 2;
            SourceWidthUnitBox.SelectedIndex = wi;
            SourceWidthBox.Text = PowerLabGeometry.FormatSpice(
                wd / FactorAt(SourceWidthUnitBox, wi));

            ApplyWaveRowVisibility(wave);

            // Round-15: noise/pulse are voltage sources too — the
            // Rn row follows the family, not the literal PartId.
            bool isV = !isCurrent;
            SourceRnBox.Visibility = isV
                ? Visibility.Visible : Visibility.Collapsed;
            SourceRnUnitBox.Visibility = isV
                ? Visibility.Visible : Visibility.Collapsed;
            SourceRpLabel.Text = isV
                ? "Output Z (+ / \u2212)" : "Output Z (shunt)";

            SetParamBox(SourceRpBox, SourceRpUnitBox,
                isCurrent ? component.SourceShuntOhm
                    : component.SourceRpOhm);
            SetParamBox(SourceRnBox, SourceRnUnitBox,
                component.SourceRnOhm);
            SetParamBox(SourceCapBox, SourceCapUnitBox,
                component.SourceCapF);
            SetParamBox(SourceNoiseBox, SourceNoiseUnitBox,
                component.SourceNoise);
            SetParamBox(SourceRippleBox, SourceRippleUnitBox,
                component.SourceRipple);
            SetParamBox(SourceRippleHzBox, SourceRippleHzUnitBox,
                component.SourceRippleHz);
            SourceTempcoBox.Text = PowerLabGeometry.FormatSpice(
                component.SourceTempcoPpm);
            SetParamBox(SourceLeakBox, SourceLeakUnitBox,
                component.SourceLeakOhm);
            // Round-15: the generator edge class loads too.
            SetParamBox(SourceRiseTimeBox, SourceRiseTimeUnitBox,
                component.SourceRiseTimeS);

            // Round-17: the current-limit field loads with the card…
            SourceLimitBox.IsChecked = component.SourceCurrentLimited;
            double limA = component.SourceCurrentLimitA;
            if (limA <= 0) limA = 1.0;
            int limUi = BestUnitIndex(limA, SourceLimitUnitBox);
            if (limUi < 0) limUi = 1;
            SourceLimitUnitBox.SelectedIndex = limUi;
            SourceLimitBoxVal.Text = PowerLabGeometry.FormatSpice(
                limA / FactorAt(SourceLimitUnitBox, limUi));
            // …and the variable-mode group follows the component.
            SyncVariablePanel(component);
        }

        private static string SourceFamilyUnit(SchematicComponent c)
        {
            return c != null && c.PartId == "isource" ? "A" : "V";
        }

        /// <summary>Push the component's variable-mode fields into
        /// the slider, the sweep fields and the readouts (round-17).
        /// Safe to call any time — it re-enters the sync guard.</summary>
        private void SyncVariablePanel(SchematicComponent comp)
        {
            if (comp == null || SourceVarPanel == null) return;
            bool prev = _syncingPanel;
            _syncingPanel = true;
            SourceVarBox.IsChecked = comp.SourceVariable;
            SourceVarAutoBox.IsChecked = comp.SourceVarAuto;
            double lo = comp.SourceVarMin;
            double hi = comp.SourceVarMax > lo
                ? comp.SourceVarMax : lo + 1.0;
            SourceVarSlider.Minimum = lo;
            SourceVarSlider.Maximum = hi;
            double v = comp.SourceVarValue;
            if (v < lo) v = lo;
            if (v > hi) v = hi;
            SourceVarSlider.Value = v;
            SourceVarSlider.IsEnabled = !comp.SourceVarAuto;
            double uf = ComboFactor(SourceVarSweepUnitBox);
            if (uf <= 0) uf = 1.0;
            SourceVarMinBox.Text = PowerLabGeometry.FormatSpice(
                comp.SourceVarMin / uf);
            SourceVarMaxBox.Text = PowerLabGeometry.FormatSpice(
                comp.SourceVarMax / uf);
            SourceVarStepBox.Text = PowerLabGeometry.FormatSpice(
                comp.SourceVarStep / uf);
            SourceVarIntervalBox.Text = PowerLabGeometry.FormatSpice(
                comp.SourceVarIntervalS);
            SourceVarReadout.Text = PowerLabGeometry.FormatEngineering(
                comp.SourceVarValue, SourceFamilyUnit(comp));
            SourceFreqReadout.Text = PowerLabGeometry.FormatEngineering(
                comp.SourceVarFreqHz, "Hz");
            SourceVarKeyBox.Text = comp.SourceShortcutValue ?? "";
            SourceVarFreqKeyBox.Text = comp.SourceShortcutFreq ?? "";
            // Round-32: the frequency slider rides the component's
            // OWN min/max/step window (the old hard-coded 0.1…1000
            // Hz clamped a 1592 Hz RC bench back to 1000 — "the
            // frequency didn't apply until I re-selected the
            // option"). Plain invariant numbers round-trip exactly.
            double flo = comp.SourceFreqMin;
            double fhi = comp.SourceFreqMax > flo
                ? comp.SourceFreqMax : flo + 1.0;
            double fstep = comp.SourceFreqStep > 0.0
                ? comp.SourceFreqStep : 1.0;
            SourceFreqSlider.Minimum = flo;
            SourceFreqSlider.Maximum = fhi;
            SourceFreqSlider.TickFrequency = fstep;
            double fv = comp.SourceVarFreqHz;
            if (fv < flo) fv = flo;
            if (fv > fhi) fv = fhi;
            SourceFreqSlider.Value = fv;
            if (SourceFreqMinBox != null)
            {
                SourceFreqMinBox.Text = flo.ToString(
                    CultureInfo.InvariantCulture);
                SourceFreqMaxBox.Text = fhi.ToString(
                    CultureInfo.InvariantCulture);
                SourceFreqStepBox.Text = fstep.ToString(
                    CultureInfo.InvariantCulture);
            }
            SourceVarPanel.Visibility = comp.SourceVariable
                ? Visibility.Visible : Visibility.Collapsed;
            UpdateVariableRowVisibility(comp);
            _syncingPanel = prev;
        }

        /// <summary>The frequency slider exists only for a variable
        /// AC source (round-17: AC gets TWO sliders).</summary>
        private void UpdateVariableRowVisibility(SchematicComponent comp)
        {
            // Round-15: the frequency slider applies to any AC
            // kind (the variable override is generic).
            bool sine = PowerLabSimulationEngine.ParseSourceInfo(
                comp.Value ?? "").Wave != 0;
            bool show = comp.SourceVariable && sine;
            SourceVarFreqLabel.Visibility = show
                ? Visibility.Visible : Visibility.Collapsed;
            SourceFreqSlider.Visibility = show
                ? Visibility.Visible : Visibility.Collapsed;
            SourceFreqReadout.Visibility = show
                ? Visibility.Visible : Visibility.Collapsed;
            // Round-32: the slider's min/max/step trio rides with
            // the slider itself.
            if (SourceFreqMinBox != null)
            {
                Visibility vis = show
                    ? Visibility.Visible : Visibility.Collapsed;
                SourceFreqMinBox.Visibility = vis;
                SourceFreqMaxBox.Visibility = vis;
                SourceFreqStepBox.Visibility = vis;
            }
        }

        /// <summary>Rebuild the component's Value string from the
        /// number + unit boxes (DC: a plain number; Sine: the full
        /// SINE(offset amp freq) group).</summary>
        private void RecomposeSourceValue()
        {
            if (_syncingPanel || _selectedComponentId == null
                || _doc == null)
                return;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (!IsSourcePart(comp)) return;
            double num;
            if (!double.TryParse(SourceValueBox.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out num))
                return;
            double canonical = num * ComboFactor(SourceValueUnitBox);
            // Round-15: every kind composes its own group — the
            // exact grammar ParseWaveValue reads (DC stays the
            // plain number it always was).
            int wave = SourceWaveBox.SelectedIndex;
            if (wave < 0) wave = 0;
            double off = wave >= 1 && wave <= 6
                ? BoxNum(SourceOffsetBox, 0.0)
                    * ComboFactor(SourceValueUnitBox) : 0.0;
            double freq = wave >= 1 && wave <= 8
                ? BoxNum(SourceFreqBox, 50.0)
                    * ComboFactor(SourceFreqUnitBox) : 50.0;
            if (!(freq > 0.0)) freq = 50.0;
            double duty = (wave == 2 || wave == 5)
                ? BoxNum(SourceDutyBox, 50.0) : 50.0;
            if (duty <= 0.0 || duty > 100.0) duty = 50.0;
            double count = wave == 5
                ? BoxNum(SourceCountBox, 4.0) : 4.0;
            if (count < 1.0) count = 1.0;
            double gap = wave == 5
                ? BoxNum(SourceGapBox, 2.0)
                    * ComboFactor(SourceGapUnitBox) : 0.0;
            double width = (wave == 6 || wave == 8)
                ? BoxNum(SourceWidthBox, 0.1)
                    * ComboFactor(SourceWidthUnitBox) : 0.0;
            string text;
            switch (wave)
            {
                case 1:
                    text = "SINE(" + FSp(off) + " "
                        + FSp(canonical) + " " + FSp(freq) + ")";
                    break;
                case 2:
                    text = "SQUARE(" + FSp(off) + " "
                        + FSp(canonical) + " " + FSp(freq) + " "
                        + FSp(duty) + ")";
                    break;
                case 3:
                    text = "TRIANGLE(" + FSp(off) + " "
                        + FSp(canonical) + " " + FSp(freq) + ")";
                    break;
                case 4:
                    text = "SAWTOOTH(" + FSp(off) + " "
                        + FSp(canonical) + " " + FSp(freq) + ")";
                    break;
                case 5:
                    text = "BURST(" + FSp(off) + " "
                        + FSp(canonical) + " " + FSp(freq) + " "
                        + FSp(duty) + " " + FSp(count) + " "
                        + FSp(gap) + ")";
                    break;
                case 6:
                    text = "POISSON(" + FSp(off) + " "
                        + FSp(canonical) + " " + FSp(freq) + " "
                        + FSp(width) + ")";
                    break;
                case 7:
                    text = "WHITE(" + FSp(canonical) + " "
                        + FSp(freq) + ")";
                    break;
                case 8:
                    text = "SPIKES(" + FSp(canonical) + " "
                        + FSp(freq) + " " + FSp(width) + ")";
                    break;
                default:
                    text = PowerLabGeometry.FormatSpice(canonical);
                    break;
            }
            comp.Value = text;
            MarkDirty();
            SheetCanvas.Refresh();
        }

        private static string FSp(double v)
        {
            return PowerLabGeometry.FormatSpice(v);
        }

        private static double BoxNum(TextBox box, double fallback)
        {
            double v;
            if (box == null
                || !double.TryParse(box.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out v))
                return fallback;
            return v;
        }

        private void OnSourceValueChanged(object sender,
            TextChangedEventArgs e)
        {
            RecomposeSourceValue();
        }

        private void OnSourceUnitChanged(object sender,
            SelectionChangedEventArgs e)
        {
            RecomposeSourceValue();
        }

        /// <summary>Show only the rows the selected kind uses
        /// (round-15) — shared by the panel load and the combo
        /// change so they can never disagree. Also swaps the
        /// rate/bandwidth and width/decay labels per kind.</summary>
        private void ApplyWaveRowVisibility(int wave)
        {
            bool offsetRow = wave >= 1 && wave <= 6;
            bool freqRow = wave >= 1 && wave <= 8;
            bool dutyRow = wave == 2 || wave == 5;
            bool countRow = wave == 5;
            bool gapRow = wave == 5;
            bool widthRow = wave == 6 || wave == 8;
            SourceOffsetLabel.Visibility = offsetRow
                ? Visibility.Visible : Visibility.Collapsed;
            SourceOffsetRow.Visibility = offsetRow
                ? Visibility.Visible : Visibility.Collapsed;
            SourceFreqLabel.Visibility = freqRow
                ? Visibility.Visible : Visibility.Collapsed;
            SourceFreqRow.Visibility = freqRow
                ? Visibility.Visible : Visibility.Collapsed;
            SourceDutyLabel.Visibility = dutyRow
                ? Visibility.Visible : Visibility.Collapsed;
            SourceDutyRow.Visibility = dutyRow
                ? Visibility.Visible : Visibility.Collapsed;
            SourceCountLabel.Visibility = countRow
                ? Visibility.Visible : Visibility.Collapsed;
            SourceCountRow.Visibility = countRow
                ? Visibility.Visible : Visibility.Collapsed;
            SourceGapLabel.Visibility = gapRow
                ? Visibility.Visible : Visibility.Collapsed;
            SourceGapRow.Visibility = gapRow
                ? Visibility.Visible : Visibility.Collapsed;
            SourceWidthLabel.Visibility = widthRow
                ? Visibility.Visible : Visibility.Collapsed;
            SourceWidthRow.Visibility = widthRow
                ? Visibility.Visible : Visibility.Collapsed;
            if (wave == 6 || wave == 8)
                SourceFreqLabel.Text = "Rate";
            else if (wave == 7)
                SourceFreqLabel.Text = "Bandwidth";
            else
                SourceFreqLabel.Text = "Frequency";
            if (wave == 8)
            {
                SourceWidthLabel.Text = "Decay";
                SourceWidthHint.Text = "spike tail";
            }
            else
            {
                SourceWidthLabel.Text = "Width";
                SourceWidthHint.Text = "pulse width";
            }
        }

        private void OnSourceWaveChanged(object sender,
            SelectionChangedEventArgs e)
        {
            if (_syncingPanel) return;
            int wave = SourceWaveBox.SelectedIndex;
            if (wave < 0) wave = 0;
            ApplyWaveRowVisibility(wave);
            if (wave >= 1)
            {
                if (string.IsNullOrEmpty(SourceOffsetBox.Text))
                    SourceOffsetBox.Text = "0";
                if (string.IsNullOrEmpty(SourceFreqBox.Text))
                    SourceFreqBox.Text = "50";
            }
            if ((wave == 2 || wave == 5)
                && string.IsNullOrEmpty(SourceDutyBox.Text))
                SourceDutyBox.Text = "50";
            if (wave == 5)
            {
                if (string.IsNullOrEmpty(SourceCountBox.Text))
                    SourceCountBox.Text = "4";
                if (string.IsNullOrEmpty(SourceGapBox.Text))
                {
                    SourceGapBox.Text = "2";
                    SourceGapUnitBox.SelectedIndex = 1;   // ms
                }
            }
            if ((wave == 6 || wave == 8)
                && string.IsNullOrEmpty(SourceWidthBox.Text))
            {
                SourceWidthBox.Text = "0.1";
                SourceWidthUnitBox.SelectedIndex = 1;     // ms
            }
            RecomposeSourceValue();
            SchematicComponent wcomp = _selectedComponentId != null
                && _doc != null
                ? _doc.Sheet.FindComponent(_selectedComponentId)
                : null;
            if (wcomp != null) UpdateVariableRowVisibility(wcomp);
        }

        private TextBox ParamBoxFor(ComboBox unit)
        {
            if (unit == SourceRpUnitBox) return SourceRpBox;
            if (unit == SourceRnUnitBox) return SourceRnBox;
            if (unit == SourceCapUnitBox) return SourceCapBox;
            if (unit == SourceNoiseUnitBox) return SourceNoiseBox;
            if (unit == SourceRippleUnitBox) return SourceRippleBox;
            if (unit == SourceRippleHzUnitBox) return SourceRippleHzBox;
            if (unit == SourceLeakUnitBox) return SourceLeakBox;
            if (unit == SourceRiseTimeUnitBox) return SourceRiseTimeBox;
            return null;
        }

        private ComboBox ParamUnitFor(TextBox box)
        {
            if (box == SourceRpBox) return SourceRpUnitBox;
            if (box == SourceRnBox) return SourceRnUnitBox;
            if (box == SourceCapBox) return SourceCapUnitBox;
            if (box == SourceNoiseBox) return SourceNoiseUnitBox;
            if (box == SourceRippleBox) return SourceRippleUnitBox;
            if (box == SourceRippleHzBox) return SourceRippleHzUnitBox;
            if (box == SourceLeakBox) return SourceLeakUnitBox;
            if (box == SourceRiseTimeBox) return SourceRiseTimeUnitBox;
            return null;
        }

        private void ApplySourceParam(TextBox box, ComboBox unit)
        {
            if (_syncingPanel || _selectedComponentId == null
                || _doc == null || box == null)
                return;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (!IsSourcePart(comp)) return;
            double num;
            if (!double.TryParse(box.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out num))
                return;
            bool allowNegative = box.Name == "SourceTempcoBox";
            if (num < 0.0 && !allowNegative) return;
            double canonical = unit != null
                ? num * ComboFactor(unit) : num;
            switch (box.Name)
            {
                case "SourceRpBox":
                    if (comp.PartId == "isource")
                        comp.SourceShuntOhm = canonical;
                    else
                        comp.SourceRpOhm = canonical;
                    break;
                case "SourceRnBox": comp.SourceRnOhm = canonical; break;
                case "SourceCapBox": comp.SourceCapF = canonical; break;
                case "SourceNoiseBox": comp.SourceNoise = canonical; break;
                case "SourceRippleBox": comp.SourceRipple = canonical; break;
                case "SourceRippleHzBox": comp.SourceRippleHz = canonical; break;
                case "SourceLeakBox": comp.SourceLeakOhm = canonical; break;
                case "SourceTempcoBox": comp.SourceTempcoPpm = num; break;
                case "SourceRiseTimeBox":
                    comp.SourceRiseTimeS = canonical;
                    break;
                default: return;
            }
            // Advanced source parameters are parsed into the source
            // element at Create; rebuild the running snapshot so the
            // edit reaches the solver.
            MarkDirty(true);
            SheetCanvas.Refresh();
        }

        private void OnSourceParamChanged(object sender,
            TextChangedEventArgs e)
        {
            var box = sender as TextBox;
            if (box == null) return;
            ApplySourceParam(box, ParamUnitFor(box));
        }

        private void OnSourceParamUnitChanged(object sender,
            SelectionChangedEventArgs e)
        {
            var unit = sender as ComboBox;
            if (unit == null) return;
            TextBox box = ParamBoxFor(unit);
            if (box == null) return;
            ApplySourceParam(box, unit);
        }

        private void OnSourceAdvancedReset(object sender,
            RoutedEventArgs e)
        {
            if (_selectedComponentId == null || _doc == null) return;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (!IsSourcePart(comp)) return;
            PushUndo();
            comp.SourceRpOhm = 0.002;
            comp.SourceRnOhm = 0.002;
            comp.SourceShuntOhm = 1e6;
            comp.SourceCapF = 0.0;
            comp.SourceNoise = 0.0001;
            comp.SourceTempcoPpm = 50.0;
            comp.SourceRipple = 0.0005;
            comp.SourceRippleHz = 100.0;
            comp.SourceLeakOhm = 1e9;
            comp.SourceRiseTimeS = 30e-9;
            _syncingPanel = true;
            ConfigureSourcePanel(comp);
            _syncingPanel = false;
            MarkDirty(true);
            SheetCanvas.Refresh();
            SetStatus("Source advanced values reset to the standard defaults.");
        }

        private void OnDesignatorVisibleChanged(object sender, RoutedEventArgs e)
        {
            if (_syncingPanel || _selectedComponentId == null) return;
            SchematicComponent comp = _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null) return;
            bool show = DesignatorVisibleBox.IsChecked == true;
            if (comp.DesignatorVisible == show) return;
            comp.DesignatorVisible = show;
            MarkDirty();
            SheetCanvas.Refresh();
        }

        private void OnDesignatorReset(object sender, RoutedEventArgs e)
        {
            if (_selectedComponentId == null) return;
            SchematicComponent comp = _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null) return;
            if (comp.DesignatorDx == 0.0 && comp.DesignatorDy == 0.0) return;
            PushUndo();
            comp.DesignatorDx = 0.0;
            comp.DesignatorDy = 0.0;
            MarkDirty();
            SheetCanvas.Refresh();
            SetStatus("Designator " + comp.Designator + " reset above the part.");
        }

        private void OnCanvasDesignatorDragStarted(SchematicComponent component)
        {
            PushUndo();
        }

        private void OnCanvasDesignatorDragEnded(SchematicComponent component)
        {
            MarkDirty();
            UpdateCounts();
            if (_selectedComponentId == component.Id) ShowSelection(component);
            SetStatus("Designator " + component.Designator + " repositioned.");
        }

        private void OnCanvasMeterDragStarted(SchematicComponent component)
        {
            PushUndo();
        }

        private void OnCanvasMeterDragEnded(SchematicComponent component)
        {
            MarkDirty();
            UpdateCounts();
            if (_selectedComponentId == component.Id) ShowSelection(component);
            SetStatus("Reading pill for " + component.Designator
                + " repositioned.");
        }

        private void OnMeterReset(object sender, RoutedEventArgs e)
        {
            if (_selectedComponentId == null || _doc == null) return;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null) return;
            if (comp.MeterDx == 0.0 && comp.MeterDy == 0.0) return;
            PushUndo();
            comp.MeterDx = 0.0;
            comp.MeterDy = 0.0;
            MarkDirty();
            SheetCanvas.Refresh();
            SetStatus("Reading pill for " + comp.Designator
                + " reset below the part.");
        }

        private static bool FiniteNumber(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool FinitePositive(double value)
        {
            return FiniteNumber(value) && value > 0.0;
        }

        private void OnValueChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncingPanel || _selectedComponentId == null) return;
            SchematicComponent comp = _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null) return;
            ApplyComponentValue(comp, ValueBox.Text);
        }

        /// <summary>Single mutation path for the Properties editor and
        /// the calculator.  In particular, both paths re-seed a live
        /// variable channel and invalidate a running snapshot; assigning
        /// comp.Value here alone would leave the running solver stale.</summary>
        private bool ApplyComponentValue(SchematicComponent comp, string value)
        {
            if (comp == null) return true;
            bool resLive = comp.ResVariable
                && (comp.PartId == "resistor"
                    || comp.PartId == "potentiometer");
            bool capLive = comp.CapVariable
                && (comp.PartId == "cap" || comp.PartId == "cap-pol"
                    || comp.PartId == "cap-var");
            // A variable part's live channel can differ from its Value
            // text after a slider/shortcut edit.  Sending the same text
            // must re-seed that channel, not return before the update.
            bool valueChanged = comp.Value != value;
            if (!valueChanged && !resLive && !capLive) return true;
            double parsed = 0.0;
            if (resLive || capLive)
            {
                parsed = PowerLabSimulationEngine.ParseSpiceValue(value);
                if (!FinitePositive(parsed))
                {
                    SetStatus("Variable value must be a finite positive number.");
                    return false;
                }
            }
            bool clamped = false;
            bool channelChanged = false;
            // A typed Value re-seeds the live channel of a variable
            // part.  The channel is clamped to the same range used by
            // the slider and shortcut controls.
            if (resLive)
            {
                double lo = FinitePositive(comp.ResVarMin)
                    ? comp.ResVarMin : 0.001;
                double hi = FinitePositive(comp.ResVarMax)
                    && comp.ResVarMax > lo ? comp.ResVarMax : 1e9;
                double bounded = Math.Max(lo, Math.Min(hi, parsed));
                clamped |= bounded != parsed;
                if (bounded != comp.ResVarValue)
                {
                    comp.ResVarValue = bounded;
                    channelChanged = true;
                }
            }
            if (capLive)
            {
                double lo = FinitePositive(comp.CapVarMin)
                    ? comp.CapVarMin : 1e-15;
                double hi = FinitePositive(comp.CapVarMax)
                    && comp.CapVarMax > lo ? comp.CapVarMax : 10.0;
                double bounded = Math.Max(lo, Math.Min(hi, parsed));
                clamped |= bounded != parsed;
                if (bounded != comp.CapVarValue)
                {
                    comp.CapVarValue = bounded;
                    channelChanged = true;
                }
            }
            if (!valueChanged && !channelChanged) return true;
            comp.Value = value;
            MarkDirty(true);
            SheetCanvas.Refresh();
            if (clamped)
                SetStatus(comp.Designator
                    + ": typed value clamped to the variable range.");
            return true;
        }

        private void OnBetaChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncingPanel || _selectedComponentId == null) return;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null) return;
            if (!comp.IsBjt) return;
            double d;
            if (!double.TryParse(BetaBox.Text,
                    System.Globalization.NumberStyles.Float,
                    CultureInfo.InvariantCulture, out d)) return;
            if (d < 1.0) d = 1.0;
            if (d > 1000.0) d = 1000.0;
            if (Math.Abs(d - comp.BetaHfe) < 1e-9) return;
            comp.BetaHfe = d;
            MarkDirty();
            SetStatus("hFE = "
                + d.ToString("0.#", CultureInfo.InvariantCulture)
                + " — live in the solver (Ic follows it this instant).");
        }

        /// <summary>Round-65: live MOSFET Vth/Kp fields — the
        /// level-1 companion reads them every stamp, so a tweak
        /// lands this instant (the hFE pattern).</summary>
        /// <summary>Round-67: the ground net name, live in the
        /// solver — renaming a ground symbol re-ties the reference
        /// nets on the next engine build (Stop/Play rebuilds).</summary>
        private void OnGroundNameChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncingPanel || _selectedComponentId == null) return;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null || !comp.IsGround) return;
            string name = (GroundNameBox.Text ?? "").Trim();
            string normalized = name.Length == 0 ? null : name;
            if (string.Equals(comp.GroundName ?? "", normalized ?? "",
                    StringComparison.Ordinal)) return;
            comp.GroundName = normalized;
            MarkDirty(true);
            SetStatus("Ground net = '" + comp.GroundNameNormalized
                + "' — same-named grounds are one reference net.");
        }

        /// <summary>Round-67: op-amp datasheet fields, live in the
        /// stamp (the hFE pattern). Sender identifies the box.</summary>
        private void OnOpampFieldChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncingPanel || _selectedComponentId == null) return;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null || !comp.IsOpamp) return;
            var box = sender as System.Windows.Controls.TextBox;
            if (box == null) return;
            double d;
            if (!double.TryParse(box.Text,
                    System.Globalization.NumberStyles.Float,
                    CultureInfo.InvariantCulture, out d)) return;
            if (box == OpGainBox && d > 0.0) comp.OpGainAol = d;
            else if (box == OpGbxBox && d > 0.0) comp.OpGbxHz = d * 1e6;
            else if (box == OpSlewBox && d > 0.0) comp.OpSlewVUs = d;
            else if (box == OpRoBox && d > 0.0) comp.OpRoOhm = d;
            else if (box == OpSatHiBox && d >= 0.0) comp.OpSatHiDropV = d;
            else if (box == OpSatLoBox && d >= 0.0) comp.OpSatLoDropV = d;
            else if (box == OpRinBox && d > 0.0) comp.OpRinOhm = d * 1e6;
            else return;
            MarkDirty();
        }

        /// <summary>Round-67: rails + output + supply verdict for the
        /// selected op-amp, read from the last solve (DeviceDebug
        /// carries the full state).</summary>
        private void SyncOpampStateText(SchematicComponent comp)
        {
            if (comp == null || OpampStateText == null) return;
            if (_simEngine == null)
            {
                OpampStateText.Text = "rails: run the sim — the supply pins must be powered";
                return;
            }
            string dbg = _simEngine.DeviceDebug(comp.Id);
            string rails = "—";
            int k = dbg.IndexOf("|ElOp ", StringComparison.Ordinal);
            if (k >= 0)
            {
                string tail = dbg.Substring(k);
                int a = tail.IndexOf("vp=", StringComparison.Ordinal);
                int b2 = tail.IndexOf(" vn=", StringComparison.Ordinal);
                int cc = tail.IndexOf(" state=", StringComparison.Ordinal);
                int dd = tail.IndexOf(" powered=", StringComparison.Ordinal);
                if (a >= 0 && b2 > a && cc > b2 && dd > cc)
                {
                    rails = "vp " + tail.Substring(a + 3, b2 - a - 3)
                        + " vn " + tail.Substring(b2 + 4, cc - b2 - 4)
                        + " drive " + tail.Substring(cc + 7, dd - cc - 7)
                        + " powered " + tail.Substring(dd + 9,
                            Math.Min(5, tail.Length - dd - 9));
                }
            }
            OpampStateText.Text = "rails: " + rails
                + (comp.Burned ? " · BURNED (supply over abs-max)" : "");
        }

        /// <summary>Round-69: transformer/choke field edits —
        /// the box's unit (mH/uH/kohm/pF) converts to the field's
        /// SI value live, exactly like the op-amp row.</summary>
        private void OnXfmrFieldChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncingPanel || _selectedComponentId == null) return;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null || !comp.IsXfmr) return;
            var box = sender as System.Windows.Controls.TextBox;
            if (box == null) return;
            double d;
            if (!double.TryParse(box.Text,
                    System.Globalization.NumberStyles.Float,
                    CultureInfo.InvariantCulture, out d)) return;
            if (box == XfRatioBox && d > 0.0) comp.XfRatioN = d;
            else if (box == XfLmBox && d > 0.0) comp.XfLmH = d * 1e-3;
            else if (box == XfIsatBox && d > 0.0) comp.XfIsatA = d;
            else if (box == XfR1Box && d >= 0.0) comp.XfR1Ohm = d;
            else if (box == XfR2Box && d >= 0.0) comp.XfR2Ohm = d;
            else if (box == XfLlkBox && d >= 0.0) comp.XfLlk1H = d * 1e-6;
            else if (box == XfRcBox && d > 0.0) comp.XfRcOhm = d * 1e3;
            else if (box == XfCp1Box && d >= 0.0) comp.XfCp1F = d * 1e-12;
            else if (box == XfCp2Box && d >= 0.0) comp.XfCp2F = d * 1e-12;
            else if (box == XfVratedBox && d > 0.0) comp.XfVratedV = d;
            else return;
            MarkDirty();
        }

        /// <summary>Round-69: the selected transformer's live
        /// core line (flux saturation %, winding currents,
        /// body temperature) from the last solve.</summary>
        private void SyncXfmrStateText(SchematicComponent comp)
        {
            if (comp == null || XfmrStateText == null) return;
            if (_simEngine == null)
            {
                XfmrStateText.Text = "core: run the sim — flux, saturation and winding heat appear here";
                return;
            }
            string dbg = _simEngine.DeviceDebug(comp.Id);
            string s = "—";
            int k = dbg.IndexOf("|ElXf ", StringComparison.Ordinal);
            if (k >= 0)
            {
                s = dbg.Substring(k);
                int m = s.IndexOf(" march=", StringComparison.Ordinal);
                if (m > 0) s = s.Substring(0, m);
                s = s.Trim();
            }
            XfmrStateText.Text = "core: " + s
                + (comp.Burned ? " · BURNED (winding open)" : "");
        }

        /// <summary>Round-69: fuse field edits (In / voltage /
        /// cold resistance override; 0 = catalog formula).</summary>
        private void OnFuseFieldChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncingPanel || _selectedComponentId == null) return;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null || !comp.IsFuse) return;
            var box = sender as System.Windows.Controls.TextBox;
            if (box == null) return;
            double d;
            if (!double.TryParse(box.Text,
                    System.Globalization.NumberStyles.Float,
                    CultureInfo.InvariantCulture, out d)) return;
            if (box == FuseInBox && d > 0.0) comp.FuseInA = d;
            else if (box == FuseVratedBox && d > 0.0) comp.FuseVratedV = d;
            else if (box == FuseRcoldBox && d >= 0.0) comp.FuseRcoldOhm = d;
            else return;
            MarkDirty();
        }

        /// <summary>Round-69: F (fast) vs T (slow-blow) band.</summary>
        private void OnFuseSlowChanged(object sender, RoutedEventArgs e)
        {
            if (_syncingPanel || _selectedComponentId == null) return;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null || !comp.IsFuse) return;
            comp.FuseSlowBlow = FuseSlowCheck.IsChecked == true;
            MarkDirty();
        }

        /// <summary>Round-69: the selected fuse's live element
        /// line (current xIn, element temperature, blown).</summary>
        private void SyncFuseStateText(SchematicComponent comp)
        {
            if (comp == null || FuseStateText == null) return;
            if (_simEngine == null)
            {
                FuseStateText.Text = "element: run the sim — current and element temperature appear here";
                return;
            }
            string dbg = _simEngine.DeviceDebug(comp.Id);
            string s = "—";
            int k = dbg.IndexOf("|ElFuse ", StringComparison.Ordinal);
            if (k >= 0)
            {
                s = dbg.Substring(k);
                int m = s.IndexOf(" march=", StringComparison.Ordinal);
                if (m > 0) s = s.Substring(0, m);
                s = s.Trim();
            }
            FuseStateText.Text = "element: " + s
                + (comp.Burned ? " · BLOWN (element open)" : "");
        }

        private void OnRegFieldChanged(object sender, TextChangedEventArgs e)
        {
            if (_syncingPanel || _selectedComponentId == null) return;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null || !comp.IsReg) return;
            var box = sender as System.Windows.Controls.TextBox;
            if (box == null) return;
            double d;
            if (!double.TryParse(box.Text,
                    System.Globalization.NumberStyles.Float,
                    CultureInfo.InvariantCulture, out d)) return;
            if (box == RegVoutBox && d > 0.0) comp.RegVoutV = d;
            else if (box == RegRthBox && d > 0.0) comp.RegRthJA = d;
            else if (box == RegIlimBox && d > 0.0) comp.RegIlimitA = d;
            else if (box == RegVdropBox && d >= 0.0) comp.RegVdrop0V = d;
            else if (box == RegIqBox && d >= 0.0) comp.RegIqA = d * 1e-3;
            else if (box == RegIscBox && d >= 0.0) comp.RegIscFloorA = d;
            else if (box == RegTcBox) comp.RegVoutTcV = d * 1e-3;
            else if (box == RegTauBox && d > 0.0) comp.RegTauS = d;
            else if (box == RegSoftBox && d >= 0.0) comp.RegSoftMs = d;
            else if (box == RegUvloBox && d >= 0.0) comp.RegVuvloV = d;
            else return;
            MarkDirty();
        }

        /// <summary>Round-75: the foldback toggle of the deep
        /// regulator row.</summary>
        private void OnRegFoldChanged(object sender,
            System.Windows.RoutedEventArgs e)
        {
            if (_syncingPanel || _selectedComponentId == null) return;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null || !comp.IsReg) return;
            comp.RegFoldback = RegFoldBox.IsChecked == true;
            MarkDirty();
        }

        /// <summary>Round-76: the synchronous-rectifier toggle
        /// of the deep regulator row.</summary>
        private void OnRegSyncChanged(object sender,
            System.Windows.RoutedEventArgs e)
        {
            if (_syncingPanel || _selectedComponentId == null) return;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null || !comp.IsReg) return;
            comp.RegSync = RegSyncBox.IsChecked == true;
            MarkDirty();
        }

        /// <summary>Round-71: the selected regulator's live
        /// junction line (Vin/Vout/Iout, dissipation, thermal
        /// shutdown latch).</summary>
        private void SyncRegStateText(SchematicComponent comp)
        {
            if (comp == null || RegStateText == null) return;
            if (_simEngine == null)
            {
                RegStateText.Text = "junction: run the sim — Vin/Vout/Iout and dissipation appear here";
                return;
            }
            string dbg = _simEngine.DeviceDebug(comp.Id);
            string s = "—";
            int k = dbg.IndexOf("|ElReg ", StringComparison.Ordinal);
            if (k >= 0)
            {
                s = dbg.Substring(k);
                int m = s.IndexOf(" march=", StringComparison.Ordinal);
                if (m > 0) s = s.Substring(0, m);
                s = s.Trim();
            }
            // Round-78: the hot-but-alive warning — the
            // junction marching toward shutdown reads here long
            // before the trip/burn suffixes take over.
            string suffix = comp.Burned ? " · BURNED (pass open)"
                : (comp.ThermalTempC > 125.0
                    ? " · HOT — near thermal shutdown, "
                        + "heatsink it or drop the dissipation"
                    : "");
            RegStateText.Text = "junction: " + s + suffix;
        }

        private void OnMosChanged(object sender,
            System.Windows.Controls.TextChangedEventArgs e)
        {
            if (_syncingPanel || _selectedComponentId == null) return;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null || (!comp.IsMosfet && !comp.IsIgbt)) return;
            double vth, kp;
            if (double.TryParse(MosVthBox.Text,
                    System.Globalization.NumberStyles.Float,
                    CultureInfo.InvariantCulture, out vth))
            {
                if (vth < 0.0) vth = 0.0;
                if (vth > 20.0) vth = 20.0;
                if (Math.Abs(vth - (comp.IsIgbt
                        ? comp.IgVthV : comp.MosVth)) > 1e-12)
                {
                    if (comp.IsIgbt) comp.IgVthV = vth;
                    else comp.MosVth = vth;
                    MarkDirty();
                }
            }
            if (double.TryParse(MosKpBox.Text,
                    System.Globalization.NumberStyles.Float,
                    CultureInfo.InvariantCulture, out kp))
            {
                if (kp < 1e-6) kp = 1e-6;
                if (kp > 1000.0) kp = 1000.0;
                if (Math.Abs(kp - (comp.IsIgbt
                        ? comp.IgKp : comp.MosKp)) > 1e-12)
                {
                    if (comp.IsIgbt) comp.IgKp = kp;
                    else comp.MosKp = kp;
                    MarkDirty();
                }
            }
            SetStatus((comp.IsIgbt ? "IGBT" : "MOSFET") + " Vth = "
                + (comp.IsIgbt ? comp.IgVthV : comp.MosVth).ToString("0.00",
                    System.Globalization.CultureInfo.InvariantCulture)
                + " V, Kp = "
                + (comp.IsIgbt ? comp.IgKp : comp.MosKp).ToString("0.000",
                    System.Globalization.CultureInfo.InvariantCulture)
                + " A/V2 — live in the solver.");
        }

        // ==================== round-24: capacitor reality ===========

        private SchematicComponent CapComp()
        {
            if (_syncingPanel || _selectedComponentId == null)
                return null;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null) return null;
            return (comp.PartId == "cap" || comp.PartId == "cap-pol"
                || comp.PartId == "cap-var") ? comp : null;
        }

        /// <summary>Type presets — the parasitic numbers a real
        /// Ceramic / Electrolytic / Tantalum part ships with.</summary>
        private void OnCapTypeChanged(object sender,
            SelectionChangedEventArgs e)
        {
            // R83: the panel sync drives this box too (the sync sets
            // SelectedIndex to the component's own family) — a user
            // pick applies the family, a sync pick must NOT stomp
            // the component's live fields or its 3D model.
            if (_syncingPanel) return;
            SchematicComponent comp = CapComp();
            if (comp == null) return;
            ComboBoxItem item = CapTypeBox.SelectedItem as ComboBoxItem;
            string type = item != null ? item.Content as string : null;
            if (type == null) type = "Ceramic";
            // Round-25: FIVE real families (owner list) — ceramic
            // disc, polyester film, conductive-polymer aluminum,
            // aluminum electrolytic, solid tantalum. Each preset is
            // the family's typical datasheet behaviour: the solver
            // reads these fields live (ESR heat, leakage self-heating
            // and DC current, tempco drift, puncture voltage, max
            // body temperature). User-set capacitance (Value) and
            // Vmax are never overwritten — only the family defaults.
            // Round-62: ESL is PACKAGE geometry now
            // (PowerLabCapacitorModels) -- the family presets
            // below no longer set it; picking a 3D model does.
            if (type == "Film")
            {
                // Polyester film: non-polar, self-healing, excellent
                // insulation (GΩ), modest ESR, negative tempco.
                comp.CapEsrOhm = 0.20;

                comp.CapLeakOhm = 5e9;
                comp.RatedVoltageV = 63.0;
                comp.CapTempcoPpm = -200.0;
                comp.CapMaxTempC = 85.0;
                comp.CapTanDelta = 0.005;
            }
            else if (type == "Polymer")
            {
                // Conductive-polymer aluminum: the lowest ESR of the
                // lot (mΩ-class → almost no ripple heating), higher
                // leakage than film, low voltage ratings, 105 °C.
                comp.CapEsrOhm = 0.01;

                comp.CapLeakOhm = 2e7;
                comp.RatedVoltageV = 16.0;
                comp.CapTempcoPpm = -400.0;
                comp.CapMaxTempC = 105.0;
                comp.CapTanDelta = 0.02;
            }
            else if (type == "Electrolytic")
            {
                // Aluminum electrolytic: cheapest big capacitance —
                // but the leakiest, biggest ESL, strongest negative
                // tempco (−2000 ppm/°C) and it dries out at 105 °C.
                comp.CapEsrOhm = 0.15;

                comp.CapLeakOhm = 1e6;
                comp.RatedVoltageV = 25.0;
                comp.CapTempcoPpm = -2000.0;
                comp.CapMaxTempC = 105.0;
                comp.CapTanDelta = 0.10;
            }
            else if (type == "Tantalum")
            {
                // Solid tantalum: stable and compact, low ESR for a
                // polarized part — but surge-sensitive (derate 50 %)
                // and it fails SHORT when stressed.
                comp.CapEsrOhm = 0.10;

                comp.CapLeakOhm = 1e7;
                comp.RatedVoltageV = 16.0;
                comp.CapTempcoPpm = -100.0;
                comp.CapMaxTempC = 125.0;
                comp.CapTanDelta = 0.05;
            }
            else
            {
                // Ceramic disc (عدسی): very low ESR/ESL, GΩ leakage,
                // +150 ppm/°C — but capacitance drifts with bias and
                // temperature (X7R class).
                type = "Ceramic";
                comp.CapEsrOhm = 0.05;

                comp.CapLeakOhm = 1e9;
                comp.RatedVoltageV = 50.0;
                comp.CapTempcoPpm = 150.0;
                comp.CapMaxTempC = 125.0;
                comp.CapTanDelta = 0.025;
            }
            comp.CapType = type;
            // R83: the 3D graphic follows the dielectric family —
            // film shows the film BOX, tantalum the teardrop blob,
            // electrolytic/polymer their aluminum cans, ceramic the
            // disc (the owner's family-consistency law).
            comp.Model3D = type == "Film" ? "FILM-BOX"
                : type == "Tantalum" ? "TANT-DROP"
                : type == "Electrolytic" ? "EL6x7"
                : type == "Polymer" ? "EL5x7"
                : "D5";
            // Dielectric family and package are separate facts: the
            // selected package must also refresh the ESL used by Stamp.
            PowerLabCapacitorModels.Apply(comp);
            BuildCube(comp);
            CapEsrBox.Text = comp.CapEsrOhm.ToString("0.####",
                CultureInfo.InvariantCulture);
            CapRatedBox.Text = comp.RatedVoltageV.ToString("0.#",
                CultureInfo.InvariantCulture);
            CapLeakBox.Text = comp.CapLeakOhm.ToString("0.###E+0",
                CultureInfo.InvariantCulture);
            CapMaxTBox.Text = comp.CapMaxTempC.ToString("0.#",
                CultureInfo.InvariantCulture);
            MarkDirty(true);
            SetStatus("cap family " + type + CapFamilyHint(type)
                + " — applied live.");
        }

        /// <summary>Round-25: the family's honest trade-off, in the
        /// status line — typical capacitance range, what it is good
        /// at, what it costs (real datasheet character).</summary>
        private static string CapFamilyHint(string type)
        {
            switch (type)
            {
                case "Film":
                    return ": typical 1 nF–4.7 µF / 63–630 V —"
                        + " non-polar, self-healing, GΩ insulation;"
                        + " larger and pricier per µF";
                case "Polymer":
                    return ": typical 1–1000 µF / 2.5–63 V —"
                        + " lowest ESR (mΩ) so almost no ripple heat;"
                        + " expensive, low voltage, leakier than film";
                case "Electrolytic":
                    return ": typical 1–10000 µF / 6.3–450 V —"
                        + " cheapest big C; leakiest, dries out,"
                        + " strong −2000 ppm/°C drift";
                case "Tantalum":
                    return ": typical 0.1–100 µF / 2.5–50 V —"
                        + " stable, compact, low ESR; surge-sensitive,"
                        + " fails SHORT under stress";
                default:
                    return ": typical 1 pF–100 µF / 12.5–1000 V —"
                        + " cheap, fast, GΩ leakage; C drifts with"
                        + " bias and temperature (X7R)";
            }
        }

        private void OnCapEsrChanged(object sender, TextChangedEventArgs e)
        {
            SchematicComponent comp = CapComp();
            if (comp == null) return;
            double d;
            if (!double.TryParse(CapEsrBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out d)) return;
            if (!FiniteNumber(d))
            {
                SetStatus("ESR must be a finite number.");
                return;
            }
            if (d < 0.0) d = 0.0;
            if (Math.Abs(d - comp.CapEsrOhm) < 1e-12) return;
            comp.CapEsrOhm = d;
            MarkDirty();
            SetStatus("ESR = "
                + d.ToString("0.####", CultureInfo.InvariantCulture)
                + " Ω — live (inrush and heating follow it).");
        }

        private void OnCapRatedChanged(object sender,
            TextChangedEventArgs e)
        {
            SchematicComponent comp = CapComp();
            if (comp == null) return;
            double d;
            if (!double.TryParse(CapRatedBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out d)) return;
            if (!FinitePositive(d))
            {
                SetStatus("Rated voltage must be finite and positive.");
                return;
            }
            if (Math.Abs(d - comp.RatedVoltageV) < 1e-9) return;
            comp.RatedVoltageV = d;
            MarkDirty();
            SetStatus("rated "
                + d.ToString("0.#", CultureInfo.InvariantCulture)
                + " V — over it the dielectric punctures (short).");
        }

        private void OnCapLeakChanged(object sender, TextChangedEventArgs e)
        {
            SchematicComponent comp = CapComp();
            if (comp == null) return;
            double d;
            if (!double.TryParse(CapLeakBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out d)) return;
            if (!FinitePositive(d))
            {
                SetStatus("Capacitor leakage must be finite and positive.");
                return;
            }
            if (Math.Abs(d - comp.CapLeakOhm) / comp.CapLeakOhm < 1e-9)
                return;
            comp.CapLeakOhm = d;
            MarkDirty();
            SetStatus("leakage "
                + d.ToString("0.###E+0", CultureInfo.InvariantCulture)
                + " Ω — live DC bleed.");
        }

        private void OnCapMaxTChanged(object sender, TextChangedEventArgs e)
        {
            SchematicComponent comp = CapComp();
            if (comp == null) return;
            double d;
            if (!double.TryParse(CapMaxTBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out d)) return;
            if (!FiniteNumber(d))
            {
                SetStatus("Maximum capacitor temperature must be finite.");
                return;
            }
            if (d < 25.0) d = 25.0;
            if (Math.Abs(d - comp.CapMaxTempC) < 1e-9) return;
            comp.CapMaxTempC = d;
            MarkDirty();
            SetStatus("max body temp "
                + d.ToString("0.#", CultureInfo.InvariantCulture)
                + " °C — over it the part fails open.");
        }

        // ------------------------------------------------- inductor
        // Round-25: the coil's datasheet fields, live — DCR heats,
        // Isat collapses L, the thermal law burns the winding.

        // ------------------------------------- switch contact (round-30)
        private SchematicComponent SwitchComp()
        {
            if (_syncingPanel || _selectedComponentId == null)
                return null;
            if (_doc == null) return null;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null) return null;
            return comp.IsSwitch ? comp : null;
        }

        private void OnSwitchMomentaryChanged(object sender,
            RoutedEventArgs e)
        {
            SchematicComponent comp = SwitchComp();
            if (comp == null) return;
            bool on = SwitchMomentaryBox.IsChecked == true;
            if (comp.SwitchMomentary == on) return;
            comp.SwitchMomentary = on;
            MarkDirty();
            SetStatus(on
                ? "momentary: the contact follows the button (closed"
                    + " while held)."
                : "latching: the contact keeps its toggled state.");
        }

        private void OnSwitchVoltsChanged(object sender,
            TextChangedEventArgs e)
        {
            SchematicComponent comp = SwitchComp();
            if (comp == null) return;
            double d;
            if (!double.TryParse(SwitchVoltsBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out d)) return;
            if (d < 0.0) d = 0.0;
            if (Math.Abs(d - comp.SwitchRatedVoltageV) < 1e-12) return;
            comp.SwitchRatedVoltageV = d;
            MarkDirty();
            SetStatus("rated switching voltage = "
                + d.ToString("0.###", CultureInfo.InvariantCulture)
                + " V — breaking across more than this arcs.");
        }

        private static double ParseRelayField(string text, double fallback)
        {
            double v;
            if (!double.TryParse(text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out v) || v < 0.0)
                return fallback;
            return v;
        }

        /// <summary>R83: the relay datasheet fields apply live —
        /// the solver reads them straight from the component on
        /// every step (coil law, hysteresis, bounce window).</summary>
        private void OnRelayFieldChanged(object sender,
            TextChangedEventArgs e)
        {
            if (_syncingPanel) return;
            SchematicComponent comp = PhysicalComp();
            if (comp == null || !comp.IsRelay) return;
            comp.RelayCoilROhm = Math.Max(0.1, ParseRelayField(
                RelayCoilRBox.Text, comp.RelayCoilROhm));
            comp.RelayCoilH = Math.Max(1e-9, ParseRelayField(
                RelayCoilHBox.Text, comp.RelayCoilH));
            comp.RelayContactROhm = Math.Max(1e-4, ParseRelayField(
                RelayContactRBox.Text, comp.RelayContactROhm));
            comp.RelayPullInA = Math.Max(1e-6, ParseRelayField(
                RelayPullInBox.Text, comp.RelayPullInA));
            comp.RelayDropOutA = Math.Max(0.0, ParseRelayField(
                RelayDropOutBox.Text, comp.RelayDropOutA));
            comp.RelayBounceS = Math.Max(0.0, ParseRelayField(
                RelayBounceBox.Text, comp.RelayBounceS)) / 1000.0;
            MarkDirty();
        }

        /// <summary>R83: the trimmer wiper slider — PotPosition is
        /// read by the solve's PotSplit law on every sub-step, so
        /// dragging retunes the divider live.</summary>
        private void OnPotPosChanged(object sender,
            RoutedPropertyChangedEventArgs<double> e)
        {
            if (_syncingPanel) return;
            SchematicComponent comp = PhysicalComp();
            if (comp == null || !comp.IsPot3) return;
            comp.PotPosition = Math.Max(0.0, Math.Min(1.0,
                e.NewValue / 100.0));
            PotPosText.Text = "wiper at "
                + (comp.PotPosition * 100.0).ToString("0.#",
                    CultureInfo.InvariantCulture) + " %";
            MarkDirty();
        }

        private void OnSwitchAmpsChanged(object sender,
            TextChangedEventArgs e)
        {
            SchematicComponent comp = SwitchComp();
            if (comp == null) return;
            double d;
            if (!double.TryParse(SwitchAmpsBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out d)) return;
            if (d < 0.0) d = 0.0;
            if (Math.Abs(d - comp.SwitchRatedCurrentA) < 1e-12) return;
            comp.SwitchRatedCurrentA = d;
            MarkDirty();
            SetStatus("rated switching current = "
                + d.ToString("0.###", CultureInfo.InvariantCulture)
                + " A — breaking more than this welds the contacts shut.");
        }

        private void OnSwitchOhmChanged(object sender,
            TextChangedEventArgs e)
        {
            SchematicComponent comp = SwitchComp();
            if (comp == null) return;
            double d;
            if (!double.TryParse(SwitchOhmBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out d)) return;
            if (d < 0.0) d = 0.0;
            if (Math.Abs(d - comp.SwitchContactROhm) < 1e-15) return;
            comp.SwitchContactROhm = d;
            MarkDirty();
            SetStatus("contact resistance = "
                + d.ToString("0.####", CultureInfo.InvariantCulture)
                + " Ω — stamped by the solve while closed.");
        }

        private void OnSwitchBounceChanged(object sender,
            TextChangedEventArgs e)
        {
            SchematicComponent comp = SwitchComp();
            if (comp == null) return;
            double d;
            if (!double.TryParse(SwitchBounceBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out d)) return;
            if (d < 0.0) d = 0.0;
            if (Math.Abs(d - comp.SwitchBounceMs) < 1e-12) return;
            comp.SwitchBounceMs = d;
            MarkDirty();
            SetStatus("bounce window = "
                + d.ToString("0.#", CultureInfo.InvariantCulture)
                + " ms — random chatter inside it after every make/break.");
        }

        private void OnSwitchPosChanged(object sender,
            SelectionChangedEventArgs e)
        {
            SchematicComponent comp = SwitchComp();
            if (comp == null || comp.SwitchPositions < 2) return;
            int idx = SwitchPosBox.SelectedIndex;
            if (idx < 0 || idx >= comp.SwitchPositions) return;
            if (comp.SwitchPositionDesired == idx) return;
            comp.SwitchPositionDesired = idx;
            bool simRunning = _simTimer != null && _simTimer.IsEnabled;
            if (!simRunning) ApplySwitchInstantly(comp);
            MarkDirty();
            SetStatus("switch handle → "
                + (idx == 0 ? "throw A"
                    : idx == comp.SwitchPositions - 1 ? "throw B"
                        : "OFF")
                + " — each throw is its own contact in the solve.");
            if (SheetCanvas != null) SheetCanvas.InvalidateVisual();
        }

        /// <summary>The panel's live contact line — the handle
        /// position (multi-throw), closed/open per throw, the
        /// chatter inside a bounce window, the arc residue and the
        /// weld, refreshed from the solve on every sim tick.</summary>
        private void SyncSwitchStateText(SchematicComponent comp)
        {
            if (comp == null || SwitchStateText == null) return;
            string s;
            if (comp.SwitchWelded)
            {
                s = "contact: WELDED SHUT";
                if (comp.SwitchPositions > 1)
                    s += " on throw "
                        + (comp.SwitchWeldedSlot == 0 ? "A" : "B");
                s += " — Repair fits fresh contacts";
            }
            else if (comp.SwitchPositions > 1)
            {
                s = "pos "
                    + (comp.SwitchPosition == 0 ? "A"
                        : comp.SwitchPosition
                            == comp.SwitchPositions - 1 ? "B" : "OFF")
                    + " · C–A "
                    + (comp.SwitchClosed ? "closed" : "open")
                    + " · C–B "
                    + (comp.SwitchClosedB ? "closed" : "open");
                if (comp.SwitchBounceEndS >= 0.0)
                    s += " · bouncing (chatter "
                        + comp.SwitchChatterCount.ToString(
                            CultureInfo.InvariantCulture) + ")";
                if (comp.SwitchArcFactor > 1.0)
                    s += " · arc ×" + comp.SwitchArcFactor.ToString(
                        "0.00", CultureInfo.InvariantCulture);
            }
            else
            {
                s = "contact: "
                    + (comp.SwitchClosed ? "closed" : "open");
                if (comp.SwitchBounceEndS >= 0.0)
                    s += " · bouncing (chatter "
                        + comp.SwitchChatterCount.ToString(
                            CultureInfo.InvariantCulture) + ")";
                if (comp.SwitchArcFactor > 1.0)
                    s += " · arc ×" + comp.SwitchArcFactor.ToString(
                        "0.00", CultureInfo.InvariantCulture);
                s += " · requested "
                    + (comp.SwitchDesired ? "closed" : "open");
            }
            if (!string.Equals(SwitchStateText.Text, s,
                    StringComparison.Ordinal))
                SwitchStateText.Text = s;
        }

        private SchematicComponent IndComp()
        {
            if (_syncingPanel || _selectedComponentId == null)
                return null;
            SchematicComponent comp =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp == null) return null;
            return comp.PartId == "ind" ? comp : null;
        }

        private void OnIndDcrChanged(object sender, TextChangedEventArgs e)
        {
            SchematicComponent comp = IndComp();
            if (comp == null) return;
            double d;
            if (!double.TryParse(IndDcrBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out d)) return;
            if (d < 0.0) d = 0.0;
            // Round-64: the box edits the EFFECTIVE DCR; store
            // the shelf value (divide the turn factor back out).
            double xDcr = PowerLabInductorModels.TurnFactor(
                PowerLabSimulationEngine.ParseSpiceValue(comp.Value),
                comp.IndRefH);
            double shelf = xDcr > 0.0 ? d / xDcr : d;
            if (Math.Abs(shelf - comp.IndDcrOhm) < 1e-12) return;
            comp.IndDcrOhm = shelf;
            MarkDirty();
            SetStatus("winding DCR = "
                + d.ToString("0.####", CultureInfo.InvariantCulture)
                + " Ω — live (i²·DCR heat and DC current follow it).");
        }

        private void OnIndIsatChanged(object sender,
            TextChangedEventArgs e)
        {
            SchematicComponent comp = IndComp();
            if (comp == null) return;
            double d;
            if (!double.TryParse(IndIsatBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out d)) return;
            if (d < 0.0) d = 0.0;
            // Round-64: the box edits the EFFECTIVE Isat; store
            // the shelf value (multiply the turn factor back in).
            double xIsat = PowerLabInductorModels.TurnFactor(
                PowerLabSimulationEngine.ParseSpiceValue(comp.Value),
                comp.IndRefH);
            double shelfI = d * xIsat;
            if (Math.Abs(shelfI - comp.IndIsatA) < 1e-12) return;
            comp.IndIsatA = shelfI;
            MarkDirty(true);
            SetStatus(d <= 0.0
                ? "soft saturation disabled — the winding heating rating is unchanged."
                : "saturation current = "
                    + d.ToString("0.###", CultureInfo.InvariantCulture)
                    + " A — past it the core saturates and L collapses.");
        }

        private void OnIndIratedChanged(object sender,
            TextChangedEventArgs e)
        {
            SchematicComponent comp = IndComp();
            if (comp == null) return;
            double d;
            if (!double.TryParse(IndIratedBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out d)) return;
            if (d < 0.0) d = 0.0;
            if (Math.Abs(d - comp.IndIratedA) < 1e-12) return;
            comp.IndIratedA = d;
            MarkDirty();
            SetStatus("rated current = "
                + d.ToString("0.###", CultureInfo.InvariantCulture)
                + " A — the continuous datasheet number.");
        }

        private void OnIndMaxTChanged(object sender,
            TextChangedEventArgs e)
        {
            SchematicComponent comp = IndComp();
            if (comp == null) return;
            double d;
            if (!double.TryParse(IndMaxTBox.Text,
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out d)) return;
            if (d < 25.0) d = 25.0;
            if (Math.Abs(d - comp.IndMaxTempC) < 1e-9) return;
            comp.IndMaxTempC = d;
            MarkDirty();
            SetStatus("max winding temp "
                + d.ToString("0.#", CultureInfo.InvariantCulture)
                + " °C — over it the enamel fails and the part opens.");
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
            // Round-18: R turns the selected PROBE head (0/90/180/270)
            // before it touches any component.
            if (SheetCanvas.SelectedLabelId != null)
            {
                NetLabel rl = _doc.Sheet.FindLabel(
                    SheetCanvas.SelectedLabelId);
                if (rl != null)
                {
                    PushUndo();
                    rl.Rotation = (((rl.Rotation % 360) + 360) / 90 + 1)
                        % 4 * 90;
                    MarkDirty(true);
                    RefreshSheet();
                    ShowProbe(rl);
                    SetStatus("Probe head rotated to "
                        + rl.Rotation.ToString(CultureInfo.InvariantCulture)
                        + "°.");
                    return;
                }
            }
            // Multi-probe selection (the marquee): turn every head.
            if (SheetCanvas.SelectedLabelIds.Count > 1)
            {
                PushUndo();
                for (int i = 0; i < SheetCanvas.SelectedLabelIds.Count; i++)
                {
                    NetLabel ml = _doc.Sheet.FindLabel(
                        SheetCanvas.SelectedLabelIds[i]);
                    if (ml != null)
                    {
                        ml.Rotation = (((ml.Rotation % 360) + 360) / 90 + 1)
                            % 4 * 90;
                    }
                }
                MarkDirty(true);
                RefreshSheet();
                SetStatus("Probe heads rotated.");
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
                MarkDirty(true);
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
            MarkDirty(true);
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
                MarkDirty(true);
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
            MarkDirty(true);
            RefreshSheet();
            SchematicComponent comp = _doc.Sheet.FindComponent(_selectedComponentId);
            if (comp != null) ShowSelection(comp);
            SetStatus("Mirror toggled.");
        }

        private void DeleteSelection()
        {
            // Group delete: EVERY selected kind goes — components (their
            // attached wires follow by RemoveComponent's own law), loose
            // wires, and graphics. One undo step for the whole box.
            var compIds = new List<string>();
            for (int i = 0; i < SheetCanvas.SelectedIds.Count; i++)
                compIds.Add(SheetCanvas.SelectedIds[i]);
            var wireIds = new List<string>();
            for (int i = 0; i < SheetCanvas.SelectedWireIds.Count; i++)
                wireIds.Add(SheetCanvas.SelectedWireIds[i]);
            var markupIds = new List<string>();
            for (int i = 0; i < SheetCanvas.SelectedMarkupIds.Count; i++)
                markupIds.Add(SheetCanvas.SelectedMarkupIds[i]);
            var labelIds = new List<string>();
            if (SheetCanvas.SelectedLabelId != null)
                labelIds.Add(SheetCanvas.SelectedLabelId);
            for (int i = 0; i < SheetCanvas.SelectedLabelIds.Count; i++)
            {
                string lid = SheetCanvas.SelectedLabelIds[i];
                if (!labelIds.Contains(lid)) labelIds.Add(lid);
            }

            if (compIds.Count > 0 || wireIds.Count > 0
                || markupIds.Count > 0 || labelIds.Count > 0)
            {
                PushUndo();
                int removed = 0;
                for (int i = 0; i < markupIds.Count; i++)
                {
                    if (_doc.Sheet.RemoveMarkup(markupIds[i])) removed++;
                }
                for (int i = 0; i < labelIds.Count; i++)
                {
                    if (_doc.Sheet.RemoveLabel(labelIds[i])) removed++;
                }
                for (int i = 0; i < wireIds.Count; i++)
                {
                    if (_doc.Sheet.RemoveWire(wireIds[i])) removed++;
                }
                for (int i = 0; i < compIds.Count; i++)
                {
                    if (_doc.Sheet.RemoveComponent(compIds[i])) removed++;
                }
                if (removed == 0)
                {
                    DiscardTopUndo();
                    return;
                }
                _selectedComponentId = null;
                _selectedWireId = null;
                SheetCanvas.ClearAllSelections();
                HideSelection();
                MarkDirty(true);
                RefreshSheet();
                SetStatus("Deleted "
                    + removed.ToString(CultureInfo.InvariantCulture)
                    + " item(s) — components, wires, probes and graphics.");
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
                MarkDirty(true);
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

        /// <summary>File &#8250; Settings — the app-wide settings
        /// dialog the main window opens; AppConfig travels on App.</summary>
        private void OnOpenSettings(object sender, RoutedEventArgs e)
        {
            var app = Application.Current as App;
            if (app == null) return;
            var dialog = new Dialogs.SettingsDialog(app.Config)
            {
                Owner = this
            };
            dialog.ShowDialog();
        }

        // ------------------------------------------------- wire style

        private void OnWireStyleClick(object sender, RoutedEventArgs e)
        {
            WireStylePopup.IsOpen = !WireStylePopup.IsOpen;
            if (!WireStylePopup.IsOpen) return;
            // Apply starts from the first selected wire, else the
            // sheet defaults — what you see is what Apply will write.
            double mils = _doc.Sheet.WireDefaults != null
                ? _doc.Sheet.WireDefaults.DiameterMils
                : PowerLabWirePhysics.DefaultDiameterMils;
            SchematicWire seed = FirstSelectedWire();
            if (seed != null) mils = _doc.Sheet.WireDiameterMils(seed);
            WireWidthBox.Text =
                mils.ToString(CultureInfo.InvariantCulture);
            WireUnitBox.SelectedIndex = 0;
            UpdateWireStyleSwatch();
        }

        private void UpdateWireStyleSwatch()
        {
            int? argb = null;
            SchematicWire seed = FirstSelectedWire();
            if (seed != null) argb = seed.ColorArgb;
            if (argb == null && _doc.Sheet.WireDefaults != null)
                argb = _doc.Sheet.WireDefaults.ColorArgb;
            if (argb == null)
            {
                WireStyleSwatch.Fill = TryFindResource("Brush.Accent")
                    as System.Windows.Media.Brush
                    ?? System.Windows.Media.Brushes.SteelBlue;
                return;
            }
            int v = argb.Value;
            byte a = (byte)((v >> 24) & 0xFF);
            if (a == 0) a = 255;
            var brush = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromArgb(a,
                    (byte)((v >> 16) & 0xFF),
                    (byte)((v >> 8) & 0xFF),
                    (byte)(v & 0xFF)));
            brush.Freeze();
            WireStyleSwatch.Fill = brush;
        }

        private void OnWireColorPick(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            string tag = button != null ? button.Tag as string : "default";
            int? argb = null;
            if (tag != null && tag != "default")
            {
                argb = int.Parse(tag, NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture);
            }
            ApplyWireStyle(-1.0, true, argb);
            UpdateWireStyleSwatch();
        }

        private void OnWireWidthPreset(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            if (button == null || button.Tag == null) return;
            WireWidthBox.Text = (string)button.Tag;
            WireUnitBox.SelectedIndex = 0;
            // Live default: a preset click updates what the NEXT wire
            // inherits immediately; Apply still styles the selection.
            double w;
            if (double.TryParse((string)button.Tag, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out w) && FinitePositive(w))
            {
                _doc.Sheet.SetWireDefaults(w, false, null);
                MarkDirty();
                SetStatus("Default width "
                    + w.ToString("0.#", CultureInfo.InvariantCulture)
                    + " mil — new wires use it.");
            }
        }

        private void OnWireStyleApply(object sender, RoutedEventArgs e)
        {
            double value;
            if (!double.TryParse(WireWidthBox.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value)
                || !FinitePositive(value))
            {
                SetStatus("Enter a finite positive width (mil or mm).");
                return;
            }
            double mils = WireUnitBox.SelectedIndex == 1
                ? PowerLabWirePhysics.MmToMil(value) : value;
            if (!FinitePositive(mils))
            {
                SetStatus("Wire width is outside the finite numeric range.");
                return;
            }
            ApplyWireStyle(mils, false, null);
        }

        /// <summary>The first WIRE in the selection (the wire list is
        /// SelectedWireIds; SelectedIds is the component list — round-6
        /// read the wrong one and the swatch showed defaults).</summary>
        private SchematicWire FirstSelectedWire()
        {
            if (!string.IsNullOrEmpty(SheetCanvas.SelectedWireId))
            {
                SchematicWire direct =
                    _doc.Sheet.FindWire(SheetCanvas.SelectedWireId);
                if (direct != null) return direct;
            }
            for (int i = 0; i < SheetCanvas.SelectedWireIds.Count; i++)
            {
                SchematicWire wire =
                    _doc.Sheet.FindWire(SheetCanvas.SelectedWireIds[i]);
                if (wire != null) return wire;
            }
            return null;
        }

        /// <summary>One undoable style step: selected wires first, the
        /// sheet defaults for new wires when nothing is selected.</summary>
        private void ApplyWireStyle(double diameterMils, bool applyColor,
            int? colorArgb)
        {
            PushUndo();
            // The WIRE selection lives in SelectedWireIds (SelectedIds
            // is the component list) — applying to the wrong one is why
            // round-6 styling looked like it did nothing.
            var ids = new List<string>(SheetCanvas.SelectedWireIds);
            if (ids.Count == 0
                && !string.IsNullOrEmpty(SheetCanvas.SelectedWireId))
            {
                ids.Add(SheetCanvas.SelectedWireId);
            }
            if (ids.Count > 0)
            {
                _doc.Sheet.SetWireStyle(ids, diameterMils, applyColor,
                    colorArgb);
                SetStatus("Styled "
                    + ids.Count.ToString(CultureInfo.InvariantCulture)
                    + " wire(s) — new wires inherit this style too.");
            }
            // Round-8: the popup is the SINGLE source of truth (the
            // owner's rule) — every apply also syncs the defaults the
            // NEXT wire inherits, selected or not. diameter < 0 keeps
            // the stored width; applyColor=false keeps the colour.
            _doc.Sheet.SetWireDefaults(diameterMils, applyColor, colorArgb);
            if (ids.Count == 0)
            {
                double shown = _doc.Sheet.WireDefaults != null
                    ? _doc.Sheet.WireDefaults.DiameterMils
                    : PowerLabWirePhysics.DefaultDiameterMils;
                SetStatus("Wire defaults updated — new wires use "
                    + PowerLabWirePhysics.ClampDiameterMils(shown)
                        .ToString("0.#", CultureInfo.InvariantCulture)
                    + " mil.");
            }
            // A selected wire's diameter is captured in its RLC
            // snapshot.  Colour-only changes and defaults for future
            // wires do not require restarting the current run.
            MarkDirty(ids.Count > 0 && diameterMils > 0.0);
            RefreshSheet();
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
            // Loading, undo/redo and New replace the sheet itself.  A
            // running engine must not survive on the previous document.
            bool restartSimulation = _simTimer != null
                && _simTimer.IsEnabled;
            if (restartSimulation) StopSimulation();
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
            if (restartSimulation) StartSimulation();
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

        /// <summary>Round-27: load a built-in example circuit (the
        /// owner's RC / RL / RCL benches) — same dirty-document guard
        /// as New, then the example sheet is adopted as a fresh
        /// untitled document ready for Play.</summary>
        private void OnExampleClicked(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            if (button == null) return;
            string id = button.Tag as string;
            if (string.IsNullOrEmpty(id)) return;

            if (_dirty
                && MessageBox.Show(this,
                    "Load the " + id + " example and replace the current sheet?",
                    "Power Lab — examples",
                    MessageBoxButton.YesNo, MessageBoxImage.Question)
                    != MessageBoxResult.Yes)
                return;

            _doc = PowerLabDocument.CreateNew(PowerLabExamples.TitleOf(id));
            PowerLabExamples.Populate(id, _doc.Sheet);
            _filePath = null;
            _dirty = true;   // an example is unsaved content — New must
                            // confirm before dropping it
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
            SetStatus("Loaded example " + id
                + " — press Play to run its test series");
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
            MarkDirty(false);
        }

        private void MarkDirty(bool simulationAffected)
        {
            _dirty = true;
            UpdateTitle();
            if (simulationAffected) InvalidateRunningSimulation();
        }

        private void InvalidateRunningSimulation()
        {
            if (_simEngine == null) return;
            // The engine now owns a structural snapshot, so the edit
            // may already be on the live sheet.  Drain the old worker
            // before tearing it down, then build a fresh topology.
            StopSimulation();
            StartSimulation();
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

        // -------------------------------------------------- graphics

        /// <summary>Fill toggle: sets the default for NEW rectangles;
        /// with a rectangle selected it flips THAT rectangle (the
        /// Altium Fill property).</summary>
        private void OnFillChanged(object sender, RoutedEventArgs e)
        {
            SheetCanvas.MarkupFill = FillBox.IsChecked == true;
            string id = SheetCanvas.SelectedMarkupId;
            if (string.IsNullOrEmpty(id)) return;
            SheetMarkup m = _doc.Sheet.FindMarkup(id);
            if (m == null || m.Kind != SheetMarkupKind.Rectangle) return;
            PushUndo();
            _doc.Sheet.SetMarkupFill(id, FillBox.IsChecked == true);
            MarkDirty();
            RefreshSheet();
        }

        /// <summary>Text height (Altium's Height property): S/M/L/XL.</summary>
        private void OnMarkupSizeChanged(object sender,
            SelectionChangedEventArgs e)
        {
            if (_syncingPanel) return;
            var item = MarkupSizeBox.SelectedItem as ComboBoxItem;
            if (item == null || item.Tag == null) return;
            int height;
            if (!int.TryParse(item.Tag.ToString(), out height)) return;
            if (_doc.Sheet.SetMarkupTextHeight(
                    SheetCanvas.SelectedMarkupId, height))
            {
                MarkDirty();
                RefreshSheet();
            }
        }

        // ------------------------------------------------ simulation

        // The engine round's controls, in the top dock: one Play/Stop
        // toggle, one Pause, one speed cycle (x1/x10/x100/x1000), one
        // display time-unit field (default seconds — its value is what
        // the speed multiplies into the simulation clock).
        private DispatcherTimer _simTimer;
        private PowerLabSimulationEngine _simEngine;
        // Log context is captured once per fresh run.  The worker and UI
        // can then correlate every event without reading mutable document
        // state from the solver thread.
        private long _simRunSerial;
        private long _simActiveRun;
        private string _simSheetName = "Untitled";
        private bool _simFaultLogged;
        private int _simSpeed = 1;
        private double _simUnitSeconds = 1.0;
        private string _simUnitLabel = "s";
        private bool _simPaused;
        // Wall-clock anchor for honest playback: every tick advances
        // by the REAL seconds since the previous tick (a fixed
        // per-tick step ran fast whenever the dispatcher lagged).
        private long _simLastTickTimestamp;
        private static readonly int[] SimSpeeds = { 1, 10, 100, 1000 };
        // Round-28 scope feed: per-tick probe trace buffers, plus the
        // hub-run ownership flag (we start/stop the plain hub run only
        // when no hardware scope run owns it).
        private bool _scopeRunStarted;
        private readonly System.Collections.Generic.List<double> _probeT
            = new System.Collections.Generic.List<double>();
        private readonly System.Collections.Generic.List<double> _probeV1
            = new System.Collections.Generic.List<double>();
        private readonly System.Collections.Generic.List<double> _probeV2
            = new System.Collections.Generic.List<double>();
        private readonly System.Collections.Generic.List<double> _probeV3
            = new System.Collections.Generic.List<double>();
        // Round-36/37: pooled feed-chunk buffers — three fresh
        // 52k-double chunks per tick at a 1 MS/s bench were ~1.25 MB
        // of gen0 garbage per tick. Every reader (hub ring, bench
        // ring, popup append) copies before FeedProbeChannel returns,
        // so the next channel/chunk may reuse the buffers. The arrays
        // are passed Length-exact (65536 full / exact remainder):
        // consumers count on chunk.Length, so a padded buffer would
        // feed stale tail samples (round-36's first cut got this
        // wrong — the log's phantom drop deltas).
        private double[] _feedChunkBuf;    // exact-65536 fast path
        private double[] _feedChunkTail;   // exact remainder (realloc on change)
        // One shared front-end snapshot source for FeedChunk — it
        // only reads the default configuration (never processed).
        private static readonly Enf.OcsFFT.Core.Signals.ScopeChannel _feedFrontEnd
            = new Enf.OcsFFT.Core.Signals.ScopeChannel();
        // Round-37: the solve+feed worker's single-flight flag (0/1).
        // UI ticks skip while the previous solve is still running —
        // the elapsed time accrues into the next tick (wall-honest).
        private int _simWorkerBusy;
        // UI-thread continuations for Stop/Start transitions.  A
        // running Step is never abandoned: the worker queues this
        // drain after clearing _simWorkerBusy, so engine teardown and
        // replacement happen only after the last engine access.
        private readonly Queue<Action> _simWorkerContinuations
            = new Queue<Action>();
        // Round-40: wall-time bookkeeping owned by the WINDOW (the
        // engine stays clock-free): EMA of one substep's wall cost,
        // used to size the next Step's substep cap; and the LED
        // smoothing clock (τ = 30 ms per UI tick, wall-honest).
        private double _substepCostS;
        private long _ledStampTicks;
        // Popup visibility as a plain bool: the feed runs off the UI
        // thread now and WPF DependencyObjects must not be touched
        // from there (the toggle sets this on the UI thread).
        private volatile bool _popupVisible;
        // Probe samples this tick's feed saw (the lists are cleared
        // before LogSimTick runs — this carries the count to the log).
        private int _lastFeedProbeN;
        // R82.14: the probe grid sampler — the engine pushes its
        // solved substep states; the sampler emits the exact k/fs grid
        // into a lock-free SPSC ring; this tick drains ABSOLUTE-TIME
        // samples (no per-tick rounding, no phase splices). The
        // scratch lists below are now tick-scoped drain staging only.
        private PowerLabProbeSampler _probeSampler;
        private double[] _drainT, _drainA, _drainB, _drainC;
        private bool _feedPend;
        private double _feedPendT, _feedPendA, _feedPendB, _feedPendC;
        // Round-38: wall-vs-sim rate since the previous SIMTICK line —
        // wr=1.000 is true real-time; his 2.7 s-per-8.8 s measured
        // ≈0.30 directly as wr=0.300.
        private bool _simWrHasPrev;
        private double _simWrPrevWall;
        private double _simWrPrevSimT;
        // Round-63 compensation servo (the law lives in
        // PowerLabSimServo -- pure + self-tested in Core): the
        // window integrates COMMANDED sim time into a target
        // clock; lag = target - engine time is repaid into the
        // next request (integral arm) and scales the step
        // budget (proportional arm, derivative-damped), so the
        // x10/x100/x1000 buttons move the achieved rate even
        // when the honest march falls behind the wall -- and
        // the SIMTICK lag=/boost= fields prove it live.
        private double _simTargetT;
        private double _simLagS;
        private double _simBoost = 1.0;
        private double _simPrevLagTicks;
        // Round-63.1: the dt the worker actually requested
        // (commanded + repayment) -- LogSimTick's dt=/ratio=
        // read the plain command before, so a repaying clock
        // logged impossible ratios above 1.0 (up to 1209).
        private double _simLastDtReq;


        private void OnSimPlayStop(object sender, RoutedEventArgs e)
        {
            if (_simTimer != null && _simTimer.IsEnabled)
            {
                StopSimulation();
                return;
            }
            StartSimulation();
        }

        private void StartSimulation()
        {
            // Queue behind the old worker instead of blocking the UI.
            // StartSimulationCore runs only after any requested Stop
            // has completed, preserving Stop -> Start ordering.
            RunAfterSimWorker(StartSimulationCore);
        }

        private void StartSimulationCore()
        {
            long run = ++_simRunSerial;
            _simActiveRun = run;
            _simFaultLogged = false;
            _simSheetName = _doc != null && !string.IsNullOrWhiteSpace(_doc.Title)
                ? _doc.Title : "Untitled";
            _simSheetName = _simSheetName.Replace('\r', ' ').Replace('\n', ' ');
            try
            {
                NetlistResult deck = NetlistBuilder.Build(_doc.Sheet,
                    null, "simulation");
                _simEngine = PowerLabSimulationEngine.Create(
                    _doc.Sheet, _doc.Ambient, deck);
                _simEngine.Reset();
            }
            catch (Exception ex)
            {
                _simEngine = null;
                Enf.OcsFFT.Core.Log.Error("SIM start failed run=" + run
                    + " sheet=" + _simSheetName + ": " + ex.Message, ex);
                SetStatus("Simulation could not start: " + ex.Message);
                return;
            }
            if (_simEngine.Faulted)
            {
                Enf.OcsFFT.Core.Log.Error("SIM start failed run=" + run
                    + " sheet=" + _simSheetName + ": " + _simEngine.FailureDetail);
                SetStatus(_simEngine.FailureDetail);
                _simEngine = null;
                return;
            }
            _simPaused = false;
            SimPauseButton.Content = "\u23f8";
            SimPlayButton.Content = "\u25a0";
            if (_simTimer == null)
            {
                _simTimer = new DispatcherTimer(
                    DispatcherPriority.Background);
                // Round-55: 33 -> 10 ms. The cadence only
                // quantizes the phase after a worker finishes
                // (avg 16.5 -> 5 ms); a skipped tick is a CAS and
                // a return, and Round-38 accrual keeps the clock
                // wall-honest either way.
                _simTimer.Interval = TimeSpan.FromMilliseconds(10);
                _simTimer.Tick += OnSimTick;
            }
            _simTimer.Start();
            _simLastTickTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
            _simWrHasPrev = false;   // wr= restarts with each run
            // Round-63: the servo restarts with the run (fresh
            // engine, TimeSeconds back at 0).
            _simTargetT = 0.0;
            _simLagS = 0.0;
            _simBoost = 1.0;
            _simPrevLagTicks = 0.0;
            ScopeFeedStart();
            // Round-39: in an OPEN session the main scope follows the
            // bench Run/Stop (pause stays independent on each side;
            // a closed session never touches the scope — the board
            // path is untouchable by default now).
            Enf.OcsFFT.App.Services.PowerLabScopeSource.RequestRunSync(true);
            SetStatus("Simulation running \u2014 Play stops it, Pause "
                + "freezes the clock, Speed multiplies the unit field "
                + "into each real second.");
            RefreshSheet();
        }

        // ------------- round-28: probe feed into ScopeTapHub --------
        // The probes' sub-step trace is resampled to a uniform 20 kHz
        // grid per tick and fed to the SAME hub the ethernet data
        // enters — the scope, the spectrum analyzer and every analyzer
        // section read it. We own the plain hub run only while no
        // hardware scope run does (ScopeTapHub.CanMutate's law).
        private void ScopeFeedStart()
        {
            _probeT.Clear(); _probeV1.Clear();
            _probeV2.Clear(); _probeV3.Clear();
            _scopeRunStarted = false;
            Enf.OcsFFT.App.Services.PowerLabScopeSource.SetSimRunning(true);
            EnsureScopeHubRun();
            if (_simEngine != null)
            {
                // R82.14: the honest sampler replaces the raw substep
                // trace feed — the engine's own thread pushes solved
                // states into the SPSC ring; the tick drains exact
                // k/fs samples (values interpolated engine-side).
                _probeSampler = new PowerLabProbeSampler(
                    Enf.OcsFFT.App.Services.PowerLabScopeSource.RateHz,
                    20);
                _simEngine.ProbeSampler = _probeSampler;
                _probeSampler.Reset();
                _feedPend = false;
            }
            // Round-34: config line for the bug-hunt log (the
            // owner's "expand the logging" ask). The engine itself
            // has NO scope coupling any more — it posts at its own
            // pace; the feed samples it like a board's ADC.
            Enf.OcsFFT.Core.Log.Info("SIM start run=" + _simActiveRun
                + " sheet=" + _simSheetName
                + " components=" + (_simEngine == null || _doc == null ? 0 : _doc.Sheet.Components.Count)
                + " wires=" + (_simEngine == null || _doc == null ? 0 : _doc.Sheet.Wires.Count)
                + " unit="
                + _simUnitSeconds.ToString(CultureInfo.InvariantCulture)
                + " s speed="
                + _simSpeed.ToString(CultureInfo.InvariantCulture)
                + " rate="
                + Enf.OcsFFT.App.Services.PowerLabScopeSource.RateHz
                    .ToString(CultureInfo.InvariantCulture)
                + " session="
                + (Enf.OcsFFT.App.Services.PowerLabScopeSource.SessionOpen
                    ? "open" : "closed")
                + " cap="
                + PowerLabSimulationEngine.MaxSubstepsPerStep
                    .ToString(CultureInfo.InvariantCulture)
                + " rows=" + (_simEngine == null ? 0 : _simEngine.MatrixRows)
                + " probeFs=" + (_probeSampler == null ? 0.0 : _probeSampler.Fs).ToString(
                    CultureInfo.InvariantCulture)
                + " cpus=" + System.Environment.ProcessorCount
                + " trace=" + (Enf.OcsFFT.Core.Log.PowerLabTraceFull ? "full" : "auto"));
            _simStartTs = System.Diagnostics.Stopwatch.GetTimestamp();
            _simMaxStepMs = 0.0;
            _tracePrevRetry = _simEngine == null ? 0 : _simEngine.RetryTotalN;
            _tracePrevFactor = _simEngine == null ? 0 : _simEngine.FactorCalls;
        }

        /// <summary>Keep an unguarded hub run alive while the bench
        /// feeds: if no run is live (first tick, or the scope just
        /// stopped its own), the analyzers must not go dark. A
        /// scope-owned run (producer lease) is left alone — its drain
        /// feeds the same rings from our chart source.</summary>
        private void EnsureScopeHubRun()
        {
            var now = Enf.OcsFFT.App.Services.ScopeTapHub.Current;
            if (now != null && now.Running) return;
            double rate = Enf.OcsFFT.App.Services.PowerLabScopeSource.RateHz;
            int bits = Enf.OcsFFT.App.Services.PowerLabScopeSource.SessionBits;
            // The session's own facts (the Environment dock): the
            // header's rate and ADC width are what the analyzers'
            // quantization/ENOB math reads — 0 would mean unknown.
            var prov = new Enf.OcsFFT.Core.Signals.AcquisitionProvenance(
                0, rate, rate, Enf.OcsFFT.Core.Signals.WireFamily.None,
                1, Enf.OcsFFT.Core.Signals.AcquireMode.Sample, bits, 1, 0);
            Enf.OcsFFT.App.Services.ScopeTapHub.RunStarted(3, rate,
                "rolling", bits, prov, new[] { "V", "V", "V" });
            _scopeRunStarted = true;
        }

        private void ScopeFeedTick()
        {
            if (_simEngine == null)
            {
                _probeT.Clear(); _probeV1.Clear();
                _probeV2.Clear(); _probeV3.Clear();
                return;
            }
            PowerLabProbeSampler s = _probeSampler;
            if (s == null)
                return;   // no sampler: nothing this bench owns to feed
            if (_drainT == null)
            {
                _drainT = new double[65536];
                _drainA = new double[65536];
                _drainB = new double[65536];
                _drainC = new double[65536];
            }
            long feedInnerA = System.Diagnostics.Stopwatch
                .GetTimestamp();
            int drained = 0;
            // R82.14: drain the SPSC ring — the samples are the
            // engine's own EXACT k/fs grid points (values interpolated
            // between the bracketing solved states), so the per-tick
            // re-derivation of the grid (the rounding that admitted a
            // "silently compressed time" phase splice at every tick
            // boundary, round-63.4's carry) is gone structurally.
            // Batch → PublishProbeSpan; the one-sample law (round-33)
            // keeps a lone sample as the next batch's head.
            for (;;)
            {
                int n = s.Drain(_drainT, _drainA, _drainB, _drainC,
                    65536);
                if (n <= 0 && !_feedPend) break;
                _probeT.Clear(); _probeV1.Clear();
                _probeV2.Clear(); _probeV3.Clear();
                int m = 0;
                if (_feedPend && n > 0)
                {
                    _probeT.Add(_feedPendT);
                    _probeV1.Add(_feedPendA);
                    _probeV2.Add(_feedPendB);
                    _probeV3.Add(_feedPendC);
                    _feedPend = false;
                    m = 1;
                }
                for (int i = 0; i < n; i++)
                {
                    _probeT.Add(_drainT[i]);
                    _probeV1.Add(_drainA[i]);
                    _probeV2.Add(_drainB[i]);
                    _probeV3.Add(_drainC[i]);
                    m++;
                }
                if (m < 2)
                {
                    if (m == 1)
                    {
                        _feedPendT = _probeT[0];
                        _feedPendA = _probeV1[0];
                        _feedPendB = _probeV2[0];
                        _feedPendC = _probeV3[0];
                        _feedPend = true;
                    }
                    _probeT.Clear(); _probeV1.Clear();
                    _probeV2.Clear(); _probeV3.Clear();
                    if (n <= 0) break;
                    continue;
                }
                drained += m;
                PublishProbeSpan();
                if (n <= 0) break;
            }
            _lastFeedProbeN = drained;
            _feedMs = (System.Diagnostics.Stopwatch.GetTimestamp()
                - feedInnerA)
                / (double)System.Diagnostics.Stopwatch.Frequency
                * 1000.0;
        }

        /// <summary>R82.14: publish ONE drained batch. The samples sit
        /// on the sampler's absolute k/fs grid, so each batch is split
        /// into maximal consecutive-grid runs (a ring-overflow drop is
        /// a k jump) and each run is published with its own honest
        /// span — FeedProbeChannel's interpolation degenerates to a
        /// pass-through on its own grid, and the hub / bench ring /
        /// popup laws are untouched. A run longer than the session
        /// ring keeps its TAIL (the round-37 law); skip-gap tiling is
        /// OFF (skipSpanS 0) — a skipped span is an honest gap, not a
        /// fabricated chord.</summary>
        private void PublishProbeSpan()
        {
            double sessionRate =
                Enf.OcsFFT.App.Services.PowerLabScopeSource.RateHz;
            double tStep = 1.0 / sessionRate;
            EnsureScopeHubRun();
            bool[] hasProbe = new bool[3];
            for (int ch = 0; ch < 3; ch++)
                hasProbe[ch] = _simEngine == null
                    || _simEngine.ChannelHasProbe(ch);
            int maxFeed = Enf.OcsFFT.App.Services.PowerLabScopeSource
                .RingCapacity;
            int total = _probeT.Count;
            int start = 0;
            while (start < total)
            {
                int end = start + 1;
                while (end < total && _probeT[end] - _probeT[end - 1]
                    <= tStep * 1.5)
                    end++;
                // [start, end) is one consecutive-grid run
                int len = end - start;
                if (len > 1)
                {
                    int offset = start;
                    if (len > maxFeed)
                    {
                        // keep the TAIL — the ring holds only its
                        // newest capacity anyway (round-37).
                        offset = end - maxFeed;
                        len = maxFeed;
                    }
                    double t0 = _probeT[offset];
                    double t1 = _probeT[offset + len - 1];
                    double step = len > 1
                        ? (t1 - t0) / (len - 1) : tStep;
                    int[] cursors = new int[3];
                    int pieceOffset = 0;
                    while (pieceOffset < len)
                    {
                        int take = len - pieceOffset;
                        if (take > 65536) take = 65536;
                        for (int ch = 0; ch < 3; ch++)
                        {
                            if (!hasProbe[ch])
                            {
                                // Lockstep: a probe-less channel
                                // stages zeros.
                                Enf.OcsFFT.App.Services
                                    .PowerLabPlanarFeed.StageChannel(
                                        ch, null, take, sessionRate);
                                continue;
                            }
                            System.Collections.Generic.List<double> vals =
                                ch == 0 ? _probeV1 : ch == 1
                                    ? _probeV2 : _probeV3;
                            int cur = cursors[ch];
                            // The returned chunk is pooled storage
                            // reused by the next channel call — stage
                            // (copy) it NOW, inside this piece.
                            double[] chunk = FeedProbeChannel(ch, vals,
                                t0 + pieceOffset * step, step, take,
                                ref cur, 0.0);
                            cursors[ch] = cur;
                            Enf.OcsFFT.App.Services
                                .PowerLabPlanarFeed.StageChannel(
                                    ch, chunk, take, sessionRate);
                        }
                        Enf.OcsFFT.App.Services
                            .PowerLabPlanarFeed.PublishStaged(
                                take, sessionRate);
                        pieceOffset += take;
                    }
                }
                start = end;
            }
            _probeT.Clear(); _probeV1.Clear();
            _probeV2.Clear(); _probeV3.Clear();
        }

        // Round-63.2: the value at time t inside a skip gap
        // (ta, tb) -- the probe pattern in (ta-spanS, ta] tiled
        // with period spanS. The pattern is the span the engine
        // itself verified (two marched boundaries, drift below
        // tolerance), so the tiling is the same physics as the
        // engine's probe replay, completed across the part of
        // the jump the replay budget did not cover. Falls back
        // to the plain segment interpolation when the pattern
        // window holds fewer than two samples.
        private double TileGapValue(
            System.Collections.Generic.List<double> vals,
            int segJ, double ta, double tb, double t, double spanS,
            ref int patJ, ref double patPhasePrev,
            ref int patSeg, ref int patLo)
        {
            double va = vals[segJ];
            if (t <= ta) return va;
            double pStart = ta - spanS;
            if (segJ != patSeg)
            {
                patSeg = segJ;
                patJ = -1;
                patPhasePrev = -1.0;
                patLo = _probeT.BinarySearch(pStart);
                if (patLo < 0) patLo = ~patLo;
            }
            int lo = patLo;
            if (segJ - lo < 1)
            {
                double vb2 = vals[segJ + 1];
                return tb > ta
                    ? va + (vb2 - va) * ((t - ta) / (tb - ta)) : va;
            }
            double phase = t - pStart;
            phase -= Math.Floor(phase / spanS) * spanS;
            if (phase < 0.0) phase = 0.0;
            double tt = pStart + phase;
            if (patJ < lo || patJ > segJ
                || phase < patPhasePrev - 1e-12)
            {
                // List.BinarySearch is (index, count, item,
                // comparer) -- Round-63.2 first cut passed the
                // item first (CS7036 on the owner's build).
                int idx = _probeT.BinarySearch(lo,
                    segJ - lo + 1, tt,
                    System.Collections.Generic
                        .Comparer<double>.Default);
                if (idx < 0) idx = ~idx - 1;
                if (idx < lo) idx = lo;
                else if (idx > segJ) idx = segJ;
                patJ = idx;
            }
            patPhasePrev = phase;
            int pj = patJ;
            while (pj + 1 <= segJ && _probeT[pj + 1] < tt) pj++;
            patJ = pj;
            if (pj >= segJ) return va;
            double pa = _probeT[pj], pb = _probeT[pj + 1];
            double pva = vals[pj], pvb = vals[pj + 1];
            return pb > pa
                ? pva + (pvb - pva) * ((tt - pa) / (pb - pa)) : pva;
        }

        // Returns the populated chunk (pooled storage -- valid until
        // the next FeedProbeChannel call; the planar publish copies
        // it immediately, inside the same piece).
        private double[] FeedProbeChannel(int ch,
            System.Collections.Generic.List<double> vals,
            double t0, double step, int len, ref int cursor,
            double skipSpanS)
        {
            // Length-exact pooling (round-37): every consumer counts
            // on chunk.Length — a padded buffer would feed stale tail
            // samples. The 65536 fast path is pooled; the remainder
            // reallocates only when its length changes.
            double[] chunk;
            if (len == 65536)
            {
                if (_feedChunkBuf == null)
                    _feedChunkBuf = new double[65536];
                chunk = _feedChunkBuf;
            }
            else
            {
                if (_feedChunkTail == null || _feedChunkTail.Length != len)
                    _feedChunkTail = new double[len];
                chunk = _feedChunkTail;
            }
            int j = cursor;
            // Round-63.2 gap-tiling state (pattern cursor +
            // last phase) -- only engaged inside skip gaps.
            int patJ = -1;
            double patPhasePrev = -1.0;
            int patSeg = -1;
            int patLo = -1;
            for (int i = 0; i < len; i++)
            {
                double t = t0 + i * step;
                while (j + 1 < _probeT.Count && _probeT[j + 1] < t) j++;
                double v;
                if (j + 1 >= _probeT.Count) v = vals[vals.Count - 1];
                else
                {
                    double ta = _probeT[j], tb = _probeT[j + 1];
                    double va = vals[j], vb = vals[j + 1];
                    if (skipSpanS > 0.0
                        && tb - ta > skipSpanS * 0.9
                        && tb - ta > step * 16.0)
                    {
                        // A cycle-skip gap: the engine verified
                        // this waveform repeats every skipSpanS,
                        // so tile the pattern ending at ta across
                        // the jump instead of interpolating a
                        // flat line between its endpoints (the
                        // owner's 2026-12-8 "data sits on a fixed
                        // line" artifact).
                        v = TileGapValue(vals, j, ta, tb, t,
                            skipSpanS, ref patJ, ref patPhasePrev,
                            ref patSeg, ref patLo);
                    }
                    else
                    {
                        v = tb > ta
                            ? va + (vb - va) * ((t - ta) / (tb - ta))
                            : va;
                    }
                }
                chunk[i] = v;
            }
            cursor = j;
            Enf.OcsFFT.App.Services.ScopeTapHub.FeedChunk(ch, chunk, _feedFrontEnd);
            // Slice 4: in rolling citizen mode the main scope drains
            // the planar store directly and nothing consumes the ring
            // (AUTO's peek reads the store; the popup below clones the
            // hub chunk) -- skip the write so SIMTICK drop= stays a
            // truthful "ring consumer fell behind" number instead of
            // counting unconsumed-by-design overwrites.
            if (!Enf.OcsFFT.App.Services.PowerLabPlanarFeed.ScopeCitizenActive)
                Enf.OcsFFT.App.Services.PowerLabScopeSource.Write(ch, chunk);
            // Round-29: the floating scope popup mirrors the SAME
            // chunk the ring just took — one writer, two readers, no
            // coupling to the scope window. Round-37: the feed runs
            // on the worker now — the visibility bool and a CLONE of
            // the chunk cross the dispatcher (the pooled buffer is
            // reused by the next channel; WPF is never touched off
            // the UI thread).
            if (_popupVisible)
            {
                double[] popupChunk = (double[])chunk.Clone();
                int popupCh = ch;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (ScopePopupLayer.Visibility == Visibility.Visible)
                        ScopePopupChart.Append(popupCh, popupChunk,
                            Enf.OcsFFT.App.Services.PowerLabScopeSource.RateHz,
                            Enf.OcsFFT.App.Services.PowerLabScopeSource.ChannelCouplingOf(popupCh));
                }));
            }
            return chunk;
        }

        // ============ round-29: the floating scope popup ============
        // The icon next to the meters toggles a draggable, resizable
        // mirror of CH1..CH3 over the sheet. The chart owns its
        // buffers and draws itself; this block is only chrome —
        // open/close, title-bar drag, corner-grip resize.
        private bool _scopeDrag;
        private Point _scopeDragOffset;
        private bool _scopeResize;
        private Point _scopeResizeOrigin;
        private double _scopeResizeW, _scopeResizeH;

        private void SetScopePopupOpen(bool open)
        {
            ScopePopupLayer.Visibility = open
                ? Visibility.Visible : Visibility.Collapsed;
            _popupVisible = open;   // the feed worker reads THIS, never the layer
        }

        // Round-42: the engineer's calculator — one window at a
        // time, re-activated if already open.
        private PowerLabCalculatorWindow _calcWindow;

        private void OnCalculatorClicked(object sender, RoutedEventArgs e)
        {
            if (_calcWindow != null)
            {
                try { _calcWindow.Activate(); return; }
                catch { _calcWindow = null; }
            }
            _calcWindow = new PowerLabCalculatorWindow
            {
                Owner = this
            };
            _calcWindow.SendToPartHandler = ApplyCalculatorValue;
            _calcWindow.Closed += (s, a) => _calcWindow = null;
            _calcWindow.Show();
        }

        // Round-62: the calculator's "send to part" hook -- the
        // computed value becomes the selected part's Value text
        // (the solve reads it live, like every Properties edit).
        private string ApplyCalculatorValue(double v)
        {
            SchematicComponent comp = PhysicalComp();
            if (comp == null)
                return "select a part on the sheet first";
            string pid = comp.PartId;
            bool numeric = pid == "resistor"
                || pid == "potentiometer"
                || pid == "cap" || pid == "cap-pol"
                || pid == "cap-var" || pid == "ind"
                || pid == "vsource" || pid == "isource";
            if (!numeric)
                return comp.Designator + " (" + pid
                    + ") takes no plain numeric value -- pick an "
                    + "R / C / L / source part";
            if (comp.Value != null
                && comp.Value.IndexOf('(') >= 0)
                return comp.Designator + " runs a waveform "
                    + "expression (" + comp.Value + ") -- edit it "
                    + "in Properties instead";
            bool resVariable = comp.ResVariable
                && (pid == "resistor" || pid == "potentiometer");
            bool capVariable = comp.CapVariable
                && (pid == "cap" || pid == "cap-pol" || pid == "cap-var");
            if (!FiniteNumber(v))
                return comp.Designator
                    + " requires a finite numeric value";
            if ((resVariable || capVariable) && !FinitePositive(v))
                return comp.Designator
                    + " requires a finite positive variable value";
            // Preserve tiny magnitudes in scientific notation rather
            // than allowing a display format to turn them into zero.
            string text = Math.Abs(v) < 1e-9
                ? PowerLabGeometry.FormatSpice(v)
                : PowerLabGeometry.FormatEngineering(v, "")
                    .Replace(" ", "");
            if (comp.Value == text && !resVariable && !capVariable)
            {
                ShowSelection(comp);
                return comp.Designator + " := " + text;
            }
            string previousValue = comp.Value;
            double previousResVar = comp.ResVarValue;
            double previousCapVar = comp.CapVarValue;
            PushUndo();
            if (!ApplyComponentValue(comp, text))
            {
                DiscardTopUndo();
                return comp.Designator + " rejected the value";
            }
            if (comp.Value == previousValue
                && previousResVar.Equals(comp.ResVarValue)
                && previousCapVar.Equals(comp.CapVarValue))
                DiscardTopUndo();   // same text and same live channel
            ShowSelection(comp);
            return comp.Designator + " := " + text
                + " (live -- the solve reads it now)";
        }

        private void OnScopePopupToggle(object sender, RoutedEventArgs e)
        {
            SetScopePopupOpen(ScopePopupToggle.IsChecked == true);
        }

        private void OnScopePopupClose(object sender, RoutedEventArgs e)
        {
            ScopePopupToggle.IsChecked = false;
            SetScopePopupOpen(false);
        }

        private void OnScopePopupTitleDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState != MouseButtonState.Pressed) return;
            Point p = e.GetPosition(ScopePopupCanvas);
            _scopeDragOffset = new Point(
                p.X - Canvas.GetLeft(ScopePopupPanel),
                p.Y - Canvas.GetTop(ScopePopupPanel));
            _scopeDrag = true;
            ScopePopupTitleBar.CaptureMouse();
            e.Handled = true;
        }

        private void OnScopePopupTitleMove(object sender, MouseEventArgs e)
        {
            if (!_scopeDrag || !ScopePopupTitleBar.IsMouseCaptured) return;
            Point p = e.GetPosition(ScopePopupCanvas);
            double x = p.X - _scopeDragOffset.X;
            double y = p.Y - _scopeDragOffset.Y;
            double maxX = Math.Max(0,
                ScopePopupCanvas.ActualWidth - ScopePopupPanel.ActualWidth);
            double maxY = Math.Max(0, ScopePopupCanvas.ActualHeight - 28);
            if (x < 0) x = 0; else if (x > maxX) x = maxX;
            if (y < 0) y = 0; else if (y > maxY) y = maxY;
            Canvas.SetLeft(ScopePopupPanel, x);
            Canvas.SetTop(ScopePopupPanel, y);
        }

        private void OnScopePopupTitleUp(object sender, MouseButtonEventArgs e)
        {
            _scopeDrag = false;
            ScopePopupTitleBar.ReleaseMouseCapture();
            e.Handled = true;
        }

        private void OnScopePopupGripDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState != MouseButtonState.Pressed) return;
            _scopeResizeOrigin = e.GetPosition(ScopePopupLayer);
            _scopeResizeW = ScopePopupPanel.ActualWidth;
            _scopeResizeH = ScopePopupPanel.ActualHeight;
            _scopeResize = true;
            ScopePopupGrip.CaptureMouse();
            e.Handled = true;
        }

        private void OnScopePopupGripMove(object sender, MouseEventArgs e)
        {
            if (!_scopeResize || !ScopePopupGrip.IsMouseCaptured) return;
            Point p = e.GetPosition(ScopePopupLayer);
            double w = _scopeResizeW + (p.X - _scopeResizeOrigin.X);
            double h = _scopeResizeH + (p.Y - _scopeResizeOrigin.Y);
            if (w < 260) w = 260;
            if (h < 160) h = 160;
            double left = Canvas.GetLeft(ScopePopupPanel);
            double top = Canvas.GetTop(ScopePopupPanel);
            double maxW = ScopePopupLayer.ActualWidth - left;
            double maxH = ScopePopupLayer.ActualHeight - top;
            if (maxW >= 260 && w > maxW) w = maxW;
            if (maxH >= 160 && h > maxH) h = maxH;
            ScopePopupPanel.Width = w;
            ScopePopupPanel.Height = h;
        }

        private void OnScopePopupGripUp(object sender, MouseButtonEventArgs e)
        {
            _scopeResize = false;
            ScopePopupGrip.ReleaseMouseCapture();
            e.Handled = true;
        }

        private void ScopeFeedStop()
        {
            if (_simEngine != null)
            {
                _simEngine.ProbeTrace = null;
                _simEngine.ProbeSampler = null;
            }
            _probeSampler = null;
            _feedPend = false;
            Enf.OcsFFT.App.Services.PowerLabScopeSource.SetSimRunning(false);
            if (_scopeRunStarted)
            {
                _scopeRunStarted = false;
                try { Enf.OcsFFT.App.Services.ScopeTapHub.RunStopped(); }
                catch (System.Exception) { }
            }
            _probeT.Clear(); _probeV1.Clear();
            _probeV2.Clear(); _probeV3.Clear();
        }

        private void StopSimulation()
        {
            if (_simTimer != null) _simTimer.Stop();
            // Teardown is deferred when a Step is in flight.  The UI
            // stays responsive and the old engine remains untouched
            // until its worker has completely finished.
            RunAfterSimWorker(CompleteStopSimulation);
        }

        private void CompleteStopSimulation()
        {
            if (_simEngine != null)
            {
                // RUN_END truth line: wall-honest ratio and the
                // lifetime counters, whatever ended the run.
                double runWall = _simStartTs == 0 ? 0.0
                    : (System.Diagnostics.Stopwatch.GetTimestamp()
                        - _simStartTs)
                    / (double)System.Diagnostics.Stopwatch.Frequency;
                Enf.OcsFFT.Core.Log.Info("SIM stop run=" + _simActiveRun
                    + " sheet=" + _simSheetName + " t="
                    + _simEngine.TimeSeconds.ToString("0.######",
                        CultureInfo.InvariantCulture)
                    + " wall_s=" + runWall.ToString("F2",
                        CultureInfo.InvariantCulture)
                    + " ratio_rt=" + (runWall > 0
                        ? (_simEngine.TimeSeconds / runWall).ToString("F4",
                            CultureInfo.InvariantCulture) : "-")
                    + " maxStepMs=" + _simMaxStepMs.ToString("F1",
                        CultureInfo.InvariantCulture)
                    + " retry=" + _simEngine.RetryTotalN
                    + " factor=" + _simEngine.FactorCalls
                    + " cSkipN=" + _simEngine.CommitSkipN
                    + " gaps=" + (_probeSampler == null ? 0L : _probeSampler.Gaps)
                    + " gapSamples=" + (_probeSampler == null ? 0L : _probeSampler.GapSamples)
                    + " dropped=" + (_probeSampler == null ? 0L : _probeSampler.Dropped)
                    + " skippedPeriodsLastStep=" + _simEngine.LastStepSkippedPeriods);
                // Example-sweep verdict (2027-01-05): one RUN_EVAL
                // line per regulator so a single all-examples log
                // carries each bench's regulation state at stop.
                try
                {
                    string[] verdicts = _simEngine
                        .RegulationVerdictLines();
                    for (int i = 0; i < verdicts.Length; i++)
                        Enf.OcsFFT.Core.Log.Info("RUN_EVAL run="
                            + _simActiveRun + " reg=" + i + " "
                            + verdicts[i]);
                }
                catch (System.Exception) { }
            }
            ScopeFeedStop();
            // Round-39: stop the scope too — but only when the session
            // is open AND that run belongs to the bench (the scope
            // side checks its session latch; a board run is never
            // stopped from here).
            Enf.OcsFFT.App.Services.PowerLabScopeSource.RequestRunSync(false);
            _simEngine = null;
            _simPaused = false;
            SimPlayButton.Content = "\u25b6";
            SimPauseButton.Content = "\u23f8";
            SimClockText.Text = "t = 0 " + _simUnitLabel;
            SetStatus("Simulation stopped \u2014 Play starts a fresh run "
                + "(heat and state memory reset).");
            RefreshSheet();
        }

        private void OnSimPause(object sender, RoutedEventArgs e)
        {
            if (_simEngine == null)
            {
                SetStatus("Nothing to pause \u2014 press Play first.");
                return;
            }
            _simPaused = !_simPaused;
            SimPauseButton.Content = _simPaused ? "\u25b6" : "\u23f8";
            SetStatus(_simPaused
                ? "Paused at t = " + BenchPlaybackClock.FormatTime(
                    _simEngine.TimeSeconds, _simUnitSeconds, _simUnitLabel)
                    + " \u2014 memory KEPT (heat, caps, inductors "
                    + "persist; only a full Stop resets)."
                : "Resumed.");
        }

        // Round-63: rate changes are LOGGED (the 2026-12-6 run
        // changed speed mid-run with no log trace -- the SIMTICK
        // dt jumps were unauditable), and half the accumulated
        // wall debt is forgiven so stepping back toward x1 does
        // not force ages of catch-up marching.
        private void NoteSimRateChanged()
        {
            double forgiven = 0.0;
            if (_simEngine != null && _simLagS > 0.0)
            {
                forgiven = _simLagS * 0.5;
                _simTargetT -= forgiven;
                if (_simTargetT < _simEngine.TimeSeconds)
                    _simTargetT = _simEngine.TimeSeconds;
                _simLagS -= forgiven;
            }
            Enf.OcsFFT.Core.Log.Info("SIM rate speed=x"
                + _simSpeed.ToString(CultureInfo.InvariantCulture)
                + " unit="
                + _simUnitSeconds.ToString(
                    CultureInfo.InvariantCulture)
                + _simUnitLabel + " lagForgiven="
                + forgiven.ToString("0.###",
                    CultureInfo.InvariantCulture));
        }

        private void OnSimSpeed(object sender, RoutedEventArgs e)
        {
            int index = 0;
            for (int i = 0; i < SimSpeeds.Length; i++)
            {
                if (SimSpeeds[i] == _simSpeed) { index = (i + 1) % SimSpeeds.Length; break; }
            }
            _simSpeed = SimSpeeds[index];
            SimSpeedButton.Content = "\u00d7" + _simSpeed.ToString(
                CultureInfo.InvariantCulture);
            SetStatus("Simulation speed \u00d7" + _simSpeed.ToString(
                CultureInfo.InvariantCulture)
                + " \u2014 simulated time advances "
                + _simSpeed.ToString(CultureInfo.InvariantCulture)
                + " \u00d7 the time-unit field per real second.");
            NoteSimRateChanged();
        }

        // Round-39 (the owner's control law): left click steps the
        // speed UP the ladder, right click steps it BACK DOWN.
        private void OnSimSpeedDown(object sender,
            MouseButtonEventArgs e)
        {
            int index = 0;
            for (int i = 0; i < SimSpeeds.Length; i++)
            {
                if (SimSpeeds[i] == _simSpeed) { index = i; break; }
            }
            index = (index - 1 + SimSpeeds.Length) % SimSpeeds.Length;
            _simSpeed = SimSpeeds[index];
            SimSpeedButton.Content = "×" + _simSpeed.ToString(
                CultureInfo.InvariantCulture);
            SetStatus("Simulation speed ×" + _simSpeed.ToString(
                CultureInfo.InvariantCulture)
                + " — simulated time advances "
                + _simSpeed.ToString(CultureInfo.InvariantCulture)
                + " × the time-unit field per real second.");
            NoteSimRateChanged();
            e.Handled = true;
        }

        private void OnSimUnitChanged(object sender,
            SelectionChangedEventArgs e)
        {
            var item = SimUnitBox.SelectedItem as ComboBoxItem;
            if (item == null || item.Tag == null) return;
            string tag = item.Tag.ToString();
            if (tag == "s") { _simUnitSeconds = 1.0; _simUnitLabel = "s"; }
            else if (tag == "ms") { _simUnitSeconds = 1e-3; _simUnitLabel = "ms"; }
            else if (tag == "us") { _simUnitSeconds = 1e-6; _simUnitLabel = "\u00b5s"; }
            else if (tag == "ns") { _simUnitSeconds = 1e-9; _simUnitLabel = "ns"; }
            else if (tag == "ps") { _simUnitSeconds = 1e-12; _simUnitLabel = "ps"; }
            // The unit combo raises SelectionChanged while the XAML is
            // still being built — the clock may not exist yet.
            if (SimClockText == null) return;
            NoteSimRateChanged();
            if (_simEngine != null)
            {
                SimClockText.Text = "t = " + BenchPlaybackClock.FormatTime(
                    _simEngine.TimeSeconds, _simUnitSeconds, _simUnitLabel);
            }
            else
            {
                SimClockText.Text = "t = 0 " + _simUnitLabel;
            }
        }

        /// <summary>The Validate button: check every connection at
        /// its node (netlist honesty + open nodes + an engine
        /// dry-run) and write the report into the Validate tab.</summary>
        private void OnRunValidation(object sender, RoutedEventArgs e)
        {
            PowerLabValidationResult result;
            try
            {
                result = PowerLabValidator.Validate(_doc.Sheet, _doc.Ambient);
            }
            catch (Exception ex)
            {
                SetStatus("Validation crashed: " + ex.Message);
                return;
            }
            if (ValidateLog != null) ValidateLog.Text = result.ComposeText();
            // Properties, Analysis, Environment, Validate — the report
            // lands on the last tab, the one named for it.
            RightTabs.SelectedIndex = 3;
            if (result.Passed)
            {
                SetStatus("Validation passed — PLAN SUCCESSFUL ("
                    + result.Warnings.Count.ToString(CultureInfo.InvariantCulture)
                    + " warning(s)).");
            }
            else
            {
                SetStatus("Validation FAILED — "
                    + result.Errors.Count.ToString(CultureInfo.InvariantCulture)
                    + " error(s) — see the Validate tab.");
            }
        }

        private void OnSimTick(object sender, EventArgs e)
        {
            // Wall-clock honesty: advance by the REAL seconds since
            // the last tick. The old fixed per-tick step advanced a
            // whole unit every ~33 ms tick — whenever the dispatcher
            // fell behind (Background priority under load) the clock
            // ran many times faster than real time. Speed multiplies
            // the unit field into a PER-REAL-SECOND rate: at ×1 with
            // the unit on seconds, one real second = one simulated
            // second, exactly. The 2 s ceiling keeps a long system
            // sleep from freezing the UI on catch-up.
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            double elapsed = (now - _simLastTickTimestamp)
                / (double)System.Diagnostics.Stopwatch.Frequency;
            if (_simEngine == null || _simPaused)
            {
                _simLastTickTimestamp = now;
                return;
            }
            if (!(elapsed > 0.0))
            {
                _simLastTickTimestamp = now;
                return;
            }
            if (elapsed > 2.0) elapsed = 2.0;
            // Round-37 (the architecture split he asked for): the
            // solve + feed run on a WORKER; this UI tick only measures
            // time and enqueues. Single-flight: while a solve is
            // running the tick skips.
            // Round-38 (the 1/3-speed bug): the timestamp must NOT
            // advance on a skipped tick — it did, so every skip threw
            // that interval away and the winner only carried one tick
            // cadence: the log showed simT 0.485 s per 1.209 s of
            // wall (his 2.7 s vs 8.8 s ≈ 1/3). Only an ENQUEUED tick
            // consumes time, so skipped intervals accrue into the
            // next enqueue (wall-honest, no queue build-up).
            if (System.Threading.Interlocked.CompareExchange(
                ref _simWorkerBusy, 1, 0) != 0)
                return;
            _simLastTickTimestamp = now;
            // Round-55: idle window since the previous worker
            // finished (first tick: _workerDoneTs == 0 -> 0 ms).
            if (_workerDoneTs != 0)
                _waitMs = (now - _workerDoneTs)
                    / (double)System.Diagnostics.Stopwatch.Frequency
                    * 1000.0;
            PowerLabSimulationEngine eng = _simEngine;
            double unit = _simUnitSeconds;
            double speed = _simSpeed;
            // Round-63 servo, UI side (the previous worker is
            // DONE -- the CAS above passed -- so eng.TimeSeconds
            // is stable here): integrate the command into the
            // target clock, forgive runaway debt, derive the
            // repayment + boost for this tick.
            double commanded = elapsed * unit * speed;
            _simTargetT += commanded;
            double ahead = _simTargetT - eng.TimeSeconds;
            double maxAhead =
                Enf.OcsFFT.Core.PowerLab.PowerLabSimServo
                    .MaxAheadS(commanded);
            if (ahead > maxAhead)
            {
                _simTargetT -= ahead - maxAhead;
                ahead = maxAhead;
            }
            if (ahead < 0.0)
            {
                _simTargetT = eng.TimeSeconds;
                ahead = 0.0;
            }
            double lagTicks =
                Enf.OcsFFT.Core.PowerLab.PowerLabSimServo
                    .LagTicks(ahead, commanded);
            double closing = lagTicks < _simPrevLagTicks
                ? _simPrevLagTicks - lagTicks : 0.0;
            _simPrevLagTicks = lagTicks;
            _simBoost =
                Enf.OcsFFT.Core.PowerLab.PowerLabSimServo
                    .Boost(_simBoost, lagTicks, closing);
            double dtReq = commanded
                + Enf.OcsFFT.Core.PowerLab.PowerLabSimServo
                    .RepayS(ahead, commanded);
            double targetSnap = _simTargetT;
            double boostSnap = _simBoost;
            // P0 honest live clock (2027-01-01 consolidated
            // plan): cycle-skip time-warp is an ACCELERATION, not
            // a pacing tool. Arming it merely because the engine
            // lags (ahead > 0) turned every MC34063 tick after
            // settling into a 100-200 ms jump. At x1 the live
            // view marches honestly (slow is shown as slow);
            // skip arms only on an explicit speed-up request,
            // and the sampler now declares the gap instead of
            // interpolating across it.
            bool skipOk = speed > 1.0;
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    double simT0 = eng.TimeSeconds;
                    // Round-40: wall-honest substep budget — if the
                    // last Step cost more than this tick's wall
                    // slot, shrink the substep cap so stiff
                    // circuits keep real-time (the owner's SPARK
                    // report: «1 ثانیه هر 2 ثانیه»). The engine
                    // itself stays deterministic: cap is an input.
                    int subCap = PowerLabSimulationEngine
                        .MaxSubstepsPerStep;
                    int wallFit = 0;
                    // Round-86 (owner 2026-12-30 log): seed the
                    // cost EMA before the first measured tick --
                    // with no history the first Step free-ran
                    // 65536 substeps for 6.5 s (the LM2576 first-
                    // press freeze). 20 us is a conservative
                    // mid-range bench cost; the EMA (0.25/tick)
                    // replaces it within a few ticks.
                    if (_substepCostS <= 0.0)
                        _substepCostS = 20e-6;
                    if (_substepCostS > 0.0)
                    {
                        // Round-44e: 0.5 -> 0.75 — the effective
                        // sample rate IS budget/cost (his log: 0.5 /
                        // 11.9us ~= 42 kS/s, observed 37k), so the
                        // budget dial raises data quality directly;
                        // wall stays <= 0.75 of the tick, FPS
                        // impact bounded by construction.
                        int fit = (int)(elapsed * 0.75 / _substepCostS);
                        if (fit < 256) fit = 256;
                        wallFit = fit;
                        if (fit < subCap) subCap = fit;
                    }
                    var stepWatch = System.Diagnostics.Stopwatch
                        .StartNew();
                    // Round-44d: the LIVE sim keeps the round-34
                    // law — the tick lands the FULL dt (h refits to
                    // dt/cap). The round-43 partial-advance path
                    // starved the clock on a stiff bench (SIMTICK:
                    // h=5 ps from a closed-switch mΩ·µs cap tau →
                    // 12 ns advanced per tick, simT stuck at 0,
                    // feed=0): with a ps physics bound no budget can
                    // buy dt/h_p sub-steps, so the clock must fill
                    // by refit — exactly the contract Step(dt)
                    // restored for the self-tests in 44c. Sampling
                    // shape lives in the chart envelopes (43).
                    // Round-63: the servo's step ceiling --
                    // the legacy fit scaled by the lag boost,
                    // hard-capped at 0.4 s of measured step
                    // wall (the 2026-12-6 log's 620 ms ticks and
                    // 665 ms UI freezes came from fits sized by
                    // post-freeze elapsed times; the cap binds
                    // those, the boost spends the headroom only
                    // while the clock is actually behind).
                    int stepCeiling = 0;
                    if (wallFit > 0)
                    {
                        double c0 = (double)wallFit * boostSnap;
                        if (_substepCostS > 0.0)
                        {
                            // Round-86: the wall slot scales with
                            // the speed coefficient (x1 keeps the
                            // 0.4 s law bit-identical; x10 buys a
                            // 4 s transient slot). In steady state
                            // the engine's cycle skip spends the
                            // debt as jumps, so speed finally
                            // changes the pace everywhere.
                            double wallSlotS = 0.4
                                * System.Math.Min(
                                    System.Math.Max(speed, 1.0),
                                    10.0);
                            int wallCap = (int)(wallSlotS
                                / _substepCostS);
                            if (wallCap < 256) wallCap = 256;
                            if (c0 > wallCap) c0 = wallCap;
                        }
                        if (c0 < 256.0) c0 = 256.0;
                        else if (c0 > 4000000.0) c0 = 4000000.0;
                        stepCeiling = (int)c0;
                    }
                    eng.Step(dtReq, subCap,
                        wallFitSteps: wallFit,
                        stepCeiling: stepCeiling,
                        allowCycleSkip: skipOk);
                    stepWatch.Stop();
                    // Round-63.1: only marched-heavy ticks may
                    // refresh the cost EMA -- a cycle-skip tick
                    // (tens of marched steps + replay callbacks)
                    // otherwise reads ~19 us/step against a true
                    // ~0.65 us and strangles every budget (the
                    // owner's 2026-12-7 log: lag pinned at x1).
                    if (eng.LastStepDone >= 1000)
                    {
                        double cost = stepWatch.Elapsed.TotalSeconds
                            / eng.LastStepDone;
                        _substepCostS = _substepCostS <= 0.0 ? cost
                            : _substepCostS * 0.75 + cost * 0.25;
                    }
                    _simLastDtReq = dtReq;
                    // Round-63: measured lag for the next tick's
                    // servo + the SIMTICK lag= field.
                    _simLagS = targetSnap - eng.TimeSeconds;
                    if (_simLagS < 0.0) _simLagS = 0.0;
                    if (ReferenceEquals(_simEngine, eng))
                    {
                        long feedA = System.Diagnostics.Stopwatch
                            .GetTimestamp();
                        ScopeFeedTick();
                        _feedMs = (System.Diagnostics.Stopwatch
                            .GetTimestamp() - feedA)
                            / (double)System.Diagnostics.Stopwatch
                                .Frequency * 1000.0;
                        LogSimTick(elapsed, simT0, eng);
                        LogSimTickTrace(elapsed, simT0, eng);
                    }
                    // Queues are worker-owned during the run (the UI
                    // never pops them): drain here, apply side effects
                    // on the dispatcher below.
                    bool faulted = eng.Faulted;
                    string faultDetail = eng.FailureDetail;
                    List<string> melted = eng.TakeBrokenWires();
                    List<string> burnt = eng.TakeBurnedParts();
                    Dispatcher.BeginInvoke(new Action(() =>
                        SimTickUi(eng, faulted, faultDetail, melted, burnt)));
                }
                catch (Exception ex)
                {
                    Enf.OcsFFT.Core.Log.Error("SIM worker error run="
                        + _simActiveRun + " sheet=" + _simSheetName
                        + ": " + ex.Message, ex);
                    Dispatcher.BeginInvoke(new Action(() =>
                        SimTickUi(eng, false, null, null, null)));
                }
                finally
                {
                    _workerDoneTs = System.Diagnostics.Stopwatch
                        .GetTimestamp();
                    System.Threading.Interlocked.Exchange(
                        ref _simWorkerBusy, 0);
                    // No engine access follows this point.  Marshal
                    // only the continuation drain back to the UI;
                    // Stop/Restart never spins or blocks that thread.
                    try
                    {
                        Dispatcher.BeginInvoke(new Action(
                            DrainSimWorkerContinuations));
                    }
                    catch (Exception drainEx)
                    {
                        Enf.OcsFFT.Core.Log.Info(
                            "SIM worker drain queue error: "
                            + drainEx.Message);
                    }
                }
            });
        }

        /// <summary>Run a Stop/Start continuation on the UI thread,
        /// after the current solve has completely finished.  Calls
        /// are queued even when the worker has just cleared its busy
        /// flag but its drain callback is still pending, so rapid
        /// Play/Stop/edit actions cannot overtake one another.</summary>
        private void RunAfterSimWorker(Action continuation)
        {
            _simWorkerContinuations.Enqueue(continuation);
            if (System.Threading.Volatile.Read(ref _simWorkerBusy) != 0)
            {
                if (_simTimer != null) _simTimer.Stop();
                SetStatus("Simulation transition queued — waiting for "
                    + "the current solver step to finish.");
                return;
            }
            DrainSimWorkerContinuations();
        }

        /// <summary>Drain in request order.  StartSimulationCore only
        /// arms the timer; it does not launch another worker inline,
        /// so the next queued transition still observes a quiescent
        /// engine before it runs.</summary>
        private void DrainSimWorkerContinuations()
        {
            if (System.Threading.Volatile.Read(ref _simWorkerBusy) != 0)
                return;
            while (_simWorkerContinuations.Count > 0
                && System.Threading.Volatile.Read(ref _simWorkerBusy) == 0)
            {
                Action continuation = _simWorkerContinuations.Dequeue();
                continuation();
            }
        }

        /// <summary>Round-37: the UI half of a tick — runs on the
        /// dispatcher after the worker solved (or on worker error).</summary>
        private void SimTickUi(PowerLabSimulationEngine eng,
            bool faulted, string faultDetail,
            List<string> melted, List<string> burnt)
        {
            // Stale-queue guard: Stop/Play may have swapped the
            // engine between this update being queued and running.
            if (!ReferenceEquals(_simEngine, eng)) return;
            long uiA = System.Diagnostics.Stopwatch.GetTimestamp();
            // Round-40: the LED's display smoothing runs HERE —
            // once per UI tick with REAL elapsed time (τ = 30 ms) —
            // not per repaint. The old per-repaint EMA made the glow
            // depend on how often the canvas happened to redraw
            // (mouse activity sped it up — the owner's «کلیک که
            // میکنم اوکیه» report). Blink stays visible to ~30 Hz
            // (the eye's limit); above that the duty average reads
            // as a steady glow.
            long ledNow = System.Diagnostics.Stopwatch.GetTimestamp();
            double ledDt = _ledStampTicks == 0L ? 0.0
                : (ledNow - _ledStampTicks)
                    / (double)System.Diagnostics.Stopwatch.Frequency;
            _ledStampTicks = ledNow;
            if (ledDt > 0.5) ledDt = 0.5;
            double ledA = ledDt <= 0.0 ? 1.0
                : 1.0 - Math.Exp(-ledDt / 0.030);
            if (_doc != null && _doc.Sheet != null)
            {
                List<SchematicComponent> lcomps = _doc.Sheet.Components;
                for (int ci = 0; ci < lcomps.Count; ci++)
                {
                    SchematicComponent lcomp = lcomps[ci];
                    bool ledLike = lcomp.IsDiode && string.Equals(
                        lcomp.DiodeKind, "led",
                        StringComparison.Ordinal);
                    if (!ledLike && !lcomp.IsLamp) continue;
                    double lin = lcomp.DiodeLight > 1.0
                        ? 1.0 : lcomp.DiodeLight;
                    double lsm = lcomp.DiodeLightSmooth
                        + (lin - lcomp.DiodeLightSmooth) * ledA;
                    if (lsm < 0.0) lsm = 0.0;
                    lcomp.DiodeLightSmooth = lsm;
                }
            }
            // Round-40: the variable parts' LIVE value on the
            // panel — it changes instantly while the slider or a
            // shortcut key moves it (his «لحظه تغییر بکنه»).
            if (_selectedComponentId != null && _doc != null)
            {
                SchematicComponent vc = _doc.Sheet.FindComponent(
                    _selectedComponentId);
                if (vc != null && vc.PartId == "cap-var"
                    && CapVarLiveText != null)
                    CapVarLiveText.Text = PowerLabGeometry
                        .FormatEngineering(vc.CapVarValue, "F");
                else if (vc != null
                    && (vc.PartId == "potentiometer"
                        || vc.PartId == "resistor")
                    && vc.ResVariable && ResVarLiveText != null)
                    ResVarLiveText.Text = PowerLabGeometry
                        .FormatEngineering(vc.ResVarValue, "\u03a9");
            }
            SimClockText.Text = "t = " + BenchPlaybackClock.FormatTime(
                eng.TimeSeconds, _simUnitSeconds, _simUnitLabel);
            // round-30: the selected switch's contact line follows
            // the solve — chatter, arc and weld live in the panel.
            if (_selectedComponentId != null && _doc != null)
            {
                SchematicComponent sel = _doc.Sheet.FindComponent(
                    _selectedComponentId);
                if (sel != null && sel.IsSwitch)
                    SyncSwitchStateText(sel);
                // Round-4: the diode's live junction line follows
                // the solve too (Vd / I / light / breakdown).
                if (sel != null && sel.IsDiode)
                    SyncDiodeStateText(sel);
                // Round-67: the op-amp rail line follows the solve.
                if (sel != null && sel.IsOpamp)
                    SyncOpampStateText(sel);
                // Round-69: the transformer core line and the
                // fuse element line follow the solve too.
                if (sel != null && sel.IsXfmr)
                    SyncXfmrStateText(sel);
                if (sel != null && sel.IsFuse)
                    SyncFuseStateText(sel);
            }
            if (faulted)
            {
                if (!_simFaultLogged)
                {
                    _simFaultLogged = true;
                    Enf.OcsFFT.Core.Log.Error("SIM fault run=" + _simActiveRun
                        + " sheet=" + _simSheetName + " t="
                        + eng.TimeSeconds.ToString("0.######",
                            CultureInfo.InvariantCulture) + ": " + faultDetail);
                }
                if (_simTimer != null) _simTimer.Stop();
                SimPlayButton.Content = "\u25b6";
                SetStatus("Simulation faulted \u2014 " + faultDetail);
                return;
            }
            // A melted wire is a physical open: the sheet's thermal
            // authority already set Broken, the canvas draws the cut,
            // and the run KEEPS GOING (the owner's melt rule).
            if (melted != null && melted.Count > 0)
            {
                Enf.OcsFFT.Core.Log.Warn("SIM wire melt run=" + _simActiveRun
                    + " sheet=" + _simSheetName + " t="
                    + eng.TimeSeconds.ToString("0.######",
                        CultureInfo.InvariantCulture) + " wires="
                    + string.Join(",", melted.ToArray()));
                MarkDirty();
                UpdateCounts();
                SetStatus("Wire " + melted[0] + " melted and opened "
                    + "\u2014 the simulation keeps running.");
            }
            if (burnt != null && burnt.Count > 0)
            {
                Enf.OcsFFT.Core.Log.Warn("SIM part burn run=" + _simActiveRun
                    + " sheet=" + _simSheetName + " t="
                    + eng.TimeSeconds.ToString("0.######",
                        CultureInfo.InvariantCulture) + " parts="
                    + string.Join(",", burnt.ToArray()));
                MarkDirty();
                UpdateCounts();
                SetStatus("Part " + burnt[0] + " burned open (P over "
                    + "rating x (1 - tolerance)) \u2014 Repair clears it.");
            }
            UpdateLivePanels();
            FollowAutoSweep();
            UpdateMeterReadout();
            RefreshSheet();
            _uiMs = (System.Diagnostics.Stopwatch.GetTimestamp()
                - uiA)
                / (double)System.Diagnostics.Stopwatch.Frequency
                * 1000.0;
        }

        // Round-34: the once-per-second SIMTICK census is a Deep
        // diagnostic, not normal-use noise.  Standard logs keep the
        // run lifecycle and one-shot fault/melt/burn events; Deep adds
        // solver cost, march grid, wall pacing and scope-feed details.
        // P0 (2027-01-01): PROMOTED to Info — at one line per
        // second (~150 B/s) this census is the only evidence that
        // can separate march cost (ph=), pacing (wr=, lag=) and
        // skip/gap dishonesty (skipCyc=, gaps=) in a user log;
        // at Debug the owner's log contained start/stop only and
        // every diagnosis above was blind. wr= is the TRUE
        // wall-honest ratio (dSim/dWall); ratio= stays the
        // requested-dt health index.
        private long _simTickLogAt;
        private int _simTickGc0;
        // Runtime trace (2027-01-01, owner's demand: realtime
        // stage logging, not one census line). SIMTRACE publishes
        // per worker tick (rate-limited; full when Settings >
        // Logging > PowerLab trace is on); RUN_END feeds below.
        private long _traceLastTs;
        private long _tracePrevRetry;
        private long _tracePrevFactor;
        private long _simStartTs;
        private double _simMaxStepMs;
        // The full-trace switch lives in Settings > Logging >
        // PowerLab trace (Log.PowerLabTraceFull, config.json) —
        // deliberately no environment-variable dependency.
        // Round-54e (P6): gap decomposition — feed = ScopeFeedTick
        // on the worker, ui = the SimTickUi half (previous tick, it
        // runs after the log line is written).
        // Round-55 (P6): the residual is now MEASURED instead of
        // subtracted — waitMs = worker-done -> next enqueue, which
        // contains SimTickUi + chart/composition pump + the timer
        // phase. The windows pair exactly:
        //   frameMs(N) = stepMs(N-1) + feedMs(N-1) + waitMs(N),
        // so a session median satisfies frame ≈ step+feed+wait.
        private double _feedMs;
        private double _uiMs;
        private double _waitMs;
        private long _workerDoneTs;

        private void LogSimTick(double elapsed, double simT0,
            PowerLabSimulationEngine eng)
        {
            _simMaxStepMs = Math.Max(_simMaxStepMs, eng.LastStepMs);
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_simTickLogAt != 0
                && now - _simTickLogAt
                    < System.Diagnostics.Stopwatch.Frequency)
                return;
            _simTickLogAt = now;
            double dt = _simLastDtReq;
            double adv = eng.TimeSeconds - simT0;
            double rate = Enf.OcsFFT.App.Services.PowerLabScopeSource.RateHz;
            long feedLen = (long)Math.Round(eng.TimeSeconds * rate)
                - (long)Math.Round(simT0 * rate);
            // Round-36: frameMs = the real tick interval (his FPS
            // question), gc0 = gen-0 collections since the last log
            // (the GC-pressure signal), drop = ring samples the
            // reader never saw (the dropout signal). One line per
            // second answers stepMs vs frameMs vs GC directly.
            int gc0 = System.GC.CollectionCount(0);
            int gc0Delta = gc0 - _simTickGc0;
            _simTickGc0 = gc0;
            long probeDropped = _probeSampler == null
                ? 0L : _probeSampler.Dropped;
            long totalDropped =
                Enf.OcsFFT.App.Services.PowerLabScopeSource.TotalDropped()
                + probeDropped
                + Enf.OcsFFT.App.Services.PowerLabPlanarFeed.TotalDroppedSamples();
            // Round-38: wr = sim-seconds per wall-second since the
            // previous line (1.000 = real-time); skip = sub-step
            // factorizations the round-37 reuse skipped this step.
            double wallNow = now / (double)System.Diagnostics.Stopwatch.Frequency;
            double wr = 0.0;
            if (_simWrHasPrev)
            {
                double dWall = wallNow - _simWrPrevWall;
                double dSim = eng.TimeSeconds - _simWrPrevSimT;
                wr = dWall > 0 ? dSim / dWall : 0.0;
            }
            _simWrHasPrev = true;
            _simWrPrevWall = wallNow;
            _simWrPrevSimT = eng.TimeSeconds;
            Enf.OcsFFT.Core.Log.Info("SIMTICK run=" + _simActiveRun
                + " sheet=" + _simSheetName + " "
                + string.Format(
                CultureInfo.InvariantCulture,
                "stepMs={0:F1} h={1:E2} sub={2}/{3} dt={4:E3} adv={5:E3} ratio={6:F3} simT={7:F4} feed={8} probe={9} frameMs={10:F1} gc0={11} drop={12} wr={13:F3} skip={14} ph={15:F1}/{16:F1}/{17:F1}/{18:F1}/{19:F1} feedMs={20:F1} uiMs={21:F1} waitMs={22:F1} rows={23} planar={24} planarFail={25} lag={26:F3} boost={27:F2} skipCyc={28} skipWhy={29} gaps={30} gapSamples={31} passes={32} retry={33} factor={34} cSkipN={35} fscale={36} trip={37} duty={38} residR={39} phSub={40}/{41}/{42}",
                eng.LastStepMs, eng.LastStepH,
                eng.LastStepDone, eng.LastStepSubsteps,
                dt, adv, dt > 0 ? adv / dt : 0.0,
                eng.TimeSeconds, feedLen, _lastFeedProbeN,
                elapsed * 1000.0, gc0Delta,
                totalDropped,
                wr, eng.LastStepFactorSkips,
                eng.PhMainUs, eng.PhMarchUs, eng.PhStateUs,
                eng.PhBurnUs, eng.PhProbeUs,
                _feedMs, _uiMs, _waitMs, eng.MatrixRows,
                Enf.OcsFFT.App.Services.PowerLabPlanarFeed.PublishedSamplesPerChannel,
                Enf.OcsFFT.App.Services.PowerLabPlanarFeed.Failures,
                _simLagS, _simBoost, eng.LastStepSkippedPeriods,
                eng.LastSkipDenyReason,
                _probeSampler == null ? 0L : _probeSampler.Gaps,
                _probeSampler == null ? 0L : _probeSampler.GapSamples,
                eng.LastPassHist, eng.RetryTotalN, eng.FactorCalls,
                eng.CommitSkipN, eng.RegFreqScale, eng.RegTripFrac,
                eng.RegDuty, eng.LastResidR, eng.PhStampUs,
                eng.PhFactorUs, eng.PhSolveUs));
        }

        // Runtime trace (2027-01-01): per-tick stage evidence from
        // the worker, rate-limited so logging itself never becomes
        // the bottleneck: every tick when the Settings >
        // Logging > PowerLab trace switch is on,
        // otherwise at most 10/s — and slow ticks (>=50 ms, the
        // ones that freeze/jump) always pass at up to 50/s.
        // Skipped ticks accumulate into the retry/factor deltas.
        private void LogSimTickTrace(double elapsed, double simT0,
            PowerLabSimulationEngine eng)
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            double sinceMs = _traceLastTs == 0 ? 1e9
                : (now - _traceLastTs) * 1000.0
                    / System.Diagnostics.Stopwatch.Frequency;
            bool slow = eng.LastStepMs >= 50.0;
            bool traceFull = Enf.OcsFFT.Core.Log.PowerLabTraceFull;
            if (!traceFull && !slow && sinceMs < 100.0) return;
            if (!traceFull && slow && sinceMs < 20.0) return;
            _traceLastTs = now;
            _simMaxStepMs = Math.Max(_simMaxStepMs, eng.LastStepMs);
            var ic = CultureInfo.InvariantCulture;
            double adv = eng.TimeSeconds - simT0;
            long retryD = eng.RetryTotalN - _tracePrevRetry;
            long factorD = eng.FactorCalls - _tracePrevFactor;
            _tracePrevRetry = eng.RetryTotalN;
            _tracePrevFactor = eng.FactorCalls;
            string meterTxt = "-";
            string vinTxt = "-";
            if (_doc != null && _doc.Sheet != null)
            {
                for (int ci = 0; ci < _doc.Sheet.Components.Count; ci++)
                {
                    SchematicComponent mc = _doc.Sheet.Components[ci];
                    if (mc == null) continue;
                    // 2027-01-09: every ammeter joins meter=
                    // (boost bench AM2 = delivered output current,
                    // the energy-arbitration witness); the loop no
                    // longer breaks on the first pair.
                    if (mc.PartId == "ammeter")
                    {
                        string one = mc.Id + ":"
                            + mc.MeterMean.ToString("0.000", ic) + "/"
                            + mc.MeterRms.ToString("0.000", ic);
                        meterTxt = meterTxt == "-" ? one
                            : meterTxt + "," + one;
                    }
                    else if (vinTxt == "-" && mc.PartId == "vsource")
                    {
                        double vv = eng.NodeVoltageV(mc.Id + ".pos")
                            - eng.NodeVoltageV(mc.Id + ".neg");
                        vinTxt = mc.Id + ":" + vv.ToString("0.00", ic);
                    }
                }
            }
            Enf.OcsFFT.Core.Log.Info("SIMTRACE run=" + _simActiveRun
                + " stepMs=" + eng.LastStepMs.ToString("F1", ic)
                + " dtReq=" + _simLastDtReq.ToString("E3", ic)
                + " adv=" + adv.ToString("E3", ic)
                + " wrTick=" + (elapsed > 0 ? adv / elapsed : 0.0).ToString("F3", ic)
                + " h=" + eng.LastStepH.ToString("E2", ic)
                + " clamp=" + (eng.LastStepClamp ?? "")
                + " sub=" + eng.LastStepDone + "/" + eng.LastStepSubsteps
                + " passes=" + (eng.LastPassHist ?? "")
                + " retryD=" + retryD
                + " factorD=" + factorD
                + " cSkipN=" + eng.CommitSkipN
                + " ph=" + eng.PhMainUs.ToString("F1", ic)
                + "/" + eng.PhMarchUs.ToString("F1", ic)
                + "/" + eng.PhStateUs.ToString("F1", ic)
                + "/" + eng.PhBurnUs.ToString("F1", ic)
                + "/" + eng.PhProbeUs.ToString("F1", ic)
                + " feedMs=" + _feedMs.ToString("F1", ic)
                + " lag=" + _simLagS.ToString("F3", ic)
                + " boost=" + _simBoost.ToString("F2", ic)
                + " skipCyc=" + eng.LastStepSkippedPeriods
                + " skipWhy=" + eng.LastSkipDenyReason
                + " gaps=" + (_probeSampler == null ? 0L : _probeSampler.Gaps)
                + " gapSamples=" + (_probeSampler == null ? 0L : _probeSampler.GapSamples)
                + " dropped=" + (_probeSampler == null ? 0L : _probeSampler.Dropped)
                + " meter=" + meterTxt
                + " vin=" + vinTxt
                + " fscale=" + eng.RegFreqScale.ToString("0.00", ic)
                + " trip=" + eng.RegTripFrac.ToString("0.000", ic)
                + " duty=" + eng.RegDuty.ToString("0.00", ic)
                + " iswpk=" + eng.RegIswPeak.ToString("0.00", ic)
                + " vfb=" + eng.RegVfb.ToString("0.000", ic)
                + " bdiag=" + (eng.RegBoostDiag ?? "")
                + " resid=" + eng.LastResid.ToString("E2", ic)
                + " residR=" + eng.LastResidR.ToString("E2", ic)
                + " phSub=" + eng.PhStampUs.ToString("F1", ic)
                + "/" + eng.PhFactorUs.ToString("F1", ic)
                + "/" + eng.PhSolveUs.ToString("F1", ic)
                + " simT=" + eng.TimeSeconds.ToString("F4", ic));
        }

        // ==== round-39: keyboard shortcuts (tap / hold-ramp) ====
        private DispatcherTimer _scDelay;
        private DispatcherTimer _scRamp;
        private SchematicComponent _scComp;
        private int _scKind;              // 0=V 1=Freq 2=Cap 3=Res
        private int _scRampDir = 1;
        private Key _scKey = Key.None;

        /// <summary>One key name per binding: A-Z and 0-9 (numpad
        /// digits map to the same names). Null = not a bindable key.</summary>
        private static string ShortcutKeyName(Key key)
        {
            if (key >= Key.A && key <= Key.Z)
                return ((char)('A' + (key - Key.A))).ToString();
            if (key >= Key.D0 && key <= Key.D9)
                return ((char)('0' + (key - Key.D0))).ToString();
            if (key >= Key.NumPad0 && key <= Key.NumPad9)
                return ((char)('0' + (key - Key.NumPad0))).ToString();
            return null;
        }

        private void EnsureShortcutTimers()
        {
            if (_scDelay != null) return;
            _scDelay = new DispatcherTimer();
            _scDelay.Interval = TimeSpan.FromMilliseconds(350);
            _scDelay.Tick += (s, e) =>
            {
                _scDelay.Stop();
                if (_scComp == null) return;
                _scRamp.Start();       // held long enough -> ramp
            };
            _scRamp = new DispatcherTimer();
            _scRamp.Interval = TimeSpan.FromMilliseconds(45);
            _scRamp.Tick += (s, e) =>
            {
                if (_scComp == null) { _scRamp.Stop(); return; }
                ShortcutApply(_scComp, _scKind, _scRampDir);
            };
        }

        private SchematicComponent ShortcutFind(string name, out int kind)
        {
            kind = -1;
            if (_doc == null || _doc.Sheet == null
                || string.IsNullOrEmpty(name)) return null;
            List<SchematicComponent> list = _doc.Sheet.Components;
            for (int i = 0; i < list.Count; i++)
            {
                SchematicComponent c = list[i];
                if (c.IsSwitch)
                {
                    if (string.Equals(c.SwitchShortcutValue, name,
                        StringComparison.OrdinalIgnoreCase))
                    { kind = 4; return c; }
                    if (string.Equals(c.SwitchShortcutBValue, name,
                        StringComparison.OrdinalIgnoreCase))
                    { kind = 5; return c; }
                }
                else if (IsSourcePart(c))
                {
                    if (string.Equals(c.SourceShortcutValue, name,
                        StringComparison.OrdinalIgnoreCase))
                    { kind = 0; return c; }
                    if (string.Equals(c.SourceShortcutFreq, name,
                        StringComparison.OrdinalIgnoreCase))
                    { kind = 1; return c; }
                }
                else if (c.PartId == "cap" || c.PartId == "cap-pol"
                    || c.PartId == "cap-var")
                {
                    if (string.Equals(c.CapShortcutValue, name,
                        StringComparison.OrdinalIgnoreCase))
                    { kind = 2; return c; }
                    if (string.Equals(c.CapShortcutDown, name,
                        StringComparison.OrdinalIgnoreCase))
                    { kind = 12; return c; }
                }
                else if (c.PartId == "resistor"
                    || c.PartId == "potentiometer")
                {
                    if (string.Equals(c.ResShortcutValue, name,
                        StringComparison.OrdinalIgnoreCase))
                    { kind = 3; return c; }
                    if (string.Equals(c.ResShortcutDown, name,
                        StringComparison.OrdinalIgnoreCase))
                    { kind = 13; return c; }
                }
            }
            return null;
        }

        /// <summary>Variable-mode seed for sources - mirrors what the
        /// variable checkbox does, callable from the shortcut path.</summary>
        private void EnsureSourceVariable(SchematicComponent comp)
        {
            if (comp.SourceVariable) return;
            comp.SourceVariable = true;
            double cv = PowerLabSimulationEngine.ParseSpiceValue(comp.Value);
            if (double.IsNaN(cv)) cv = 0.0;
            comp.SourceVarValue = cv;
            comp.SourceVarMin = 0.0;
            comp.SourceVarMax = cv > 0.0 ? cv
                : (comp.PartId == "isource" ? 0.1 : 12.0);
            comp.SourceVarStep = comp.SourceVarMax / 24.0;
            if (comp.SourceVarStep <= 0.0) comp.SourceVarStep = 0.5;
            if (comp.SourceVarIntervalS <= 0.0) comp.SourceVarIntervalS = 0.5;
            comp.SourceVarAuto = false;
            if (comp.SourceVarFreqHz <= 0.0) comp.SourceVarFreqHz = 50.0;
        }

        private void ShortcutStatus(SchematicComponent c, string live)
        {
            SetStatus(c.Id + " live " + live
                + "  (tap = up-step, Ctrl+tap = down, hold = ramp)");
        }

        private void ShortcutApply(SchematicComponent c, int kind, int dir)
        {
            if (c == null) return;
            if (kind == 12) { ShortcutApply(c, 2, -1); return; }
            if (kind == 13) { ShortcutApply(c, 3, -1); return; }
            if (kind == 4 || kind == 5)
            {
                // Round-41: the OWN key only drives the contact —
                // press/release exactly like the canvas (chatter/
                // arc/weld unchanged). Not lives in the INHERIT
                // path (PropagateSwitchState): a switch whose
                // second key matches the pressed key mirrors the
                // owner's state, inverted when Not is checked.
                if (dir > 0) OnCanvasComponentPressed(c);
                else OnCanvasComponentReleased(c);
                ShortcutStatus(c, c.SwitchDesired ? "closed" : "open");
                MarkDirty();
                SheetCanvas.InvalidateVisual();
                return;
            }
            bool selected = _selectedComponentId == c.Id;
            if (kind == 0)
            {
                EnsureSourceVariable(c);
                double step = c.SourceVarStep > 0.0 ? c.SourceVarStep : 0.5;
                double v = c.SourceVarValue + dir * step;
                if (v < c.SourceVarMin) v = c.SourceVarMin;
                if (v > c.SourceVarMax) v = c.SourceVarMax;
                c.SourceVarValue = v;
                if (selected)
                {
                    _syncingPanel = true;
                    SourceVarSlider.Value = v;
                    SourceVarReadout.Text = PowerLabGeometry.FormatEngineering(
                        v, SourceFamilyUnit(c));
                    _syncingPanel = false;
                }
                ShortcutStatus(c, PowerLabGeometry.FormatEngineering(
                    v, SourceFamilyUnit(c)));
            }
            else if (kind == 1)
            {
                EnsureSourceVariable(c);
                double step = c.SourceFreqStep > 0.0 ? c.SourceFreqStep
                    : Math.Max(0.1, c.SourceVarFreqHz * 0.02);
                double f = c.SourceVarFreqHz + dir * step;
                // Round-41: the shortcut honors the panel's
                // min/max like the slider does.
                double flo = c.SourceFreqMin > 0.0
                    ? c.SourceFreqMin : 0.1;
                double fhi = c.SourceFreqMax > flo
                    ? c.SourceFreqMax : 10e6;
                if (f < flo) f = flo;
                if (f > fhi) f = fhi;
                c.SourceVarFreqHz = f;
                if (selected)
                {
                    _syncingPanel = true;
                    SourceFreqSlider.Value = f;
                    SourceFreqReadout.Text = PowerLabGeometry.FormatEngineering(
                        f, "Hz");
                    _syncingPanel = false;
                }
                ShortcutStatus(c, PowerLabGeometry.FormatEngineering(f, "Hz"));
            }
            else if (kind == 2)
            {
                if (!c.CapVariable)
                {
                    c.CapVariable = true;
                    double seed = PowerLabSimulationEngine.ParseSpiceValue(c.Value);
                    c.CapVarValue = double.IsNaN(seed) || seed <= 0.0
                        ? 1e-7 : seed;
                }
                double step = c.CapVarStep > 0.0 ? c.CapVarStep
                    : Math.Abs(c.CapVarValue) * 0.02;
                if (step <= 0.0) step = 1e-12;
                double nv = c.CapVarValue + dir * step;
                if (nv < c.CapVarMin) nv = c.CapVarMin;
                if (nv > c.CapVarMax) nv = c.CapVarMax;
                c.CapVarValue = nv;
                ShortcutStatus(c, PowerLabGeometry.FormatEngineering(nv, "F"));
            }
            else if (kind == 3)
            {
                if (!c.ResVariable)
                {
                    c.ResVariable = true;
                    double seed = PowerLabSimulationEngine.ParseSpiceValue(c.Value);
                    c.ResVarValue = double.IsNaN(seed) || seed <= 0.0
                        ? 10000.0 : seed;
                }
                double step = c.ResVarStep > 0.0 ? c.ResVarStep
                    : Math.Abs(c.ResVarValue) * 0.02;
                if (step <= 0.0) step = 0.001;
                double nv = c.ResVarValue + dir * step;
                if (nv < c.ResVarMin) nv = c.ResVarMin;
                if (nv > c.ResVarMax) nv = c.ResVarMax;
                c.ResVarValue = nv;
                ShortcutStatus(c, PowerLabGeometry.FormatEngineering(nv, "\u03a9"));
            }
            MarkDirty();
            SheetCanvas.InvalidateVisual();
        }

        /// <summary>The app-wide hook: fires BEFORE either window
        /// sees the key - so it works while the scope has focus.
        /// Skips editable focus (capture boxes/fields) - those keep
        /// their keystrokes.</summary>
        /// <summary>Round-41: the INHERIT path — a switch whose
        /// second (inherit) key equals the pressed key mirrors the
        /// OWNER's state, inverted when its Not flag is set (the
        /// owner's «نگاه میکنه وضعیت اون سوییچی که با همون حرف
        /// تعریف شده، معکوسش اعمال میکنه»).</summary>
        private void PropagateSwitchState(SchematicComponent owner,
            string key)
        {
            if (owner == null || _doc == null || _doc.Sheet == null
                || string.IsNullOrEmpty(key)) return;
            List<SchematicComponent> list = _doc.Sheet.Components;
            bool any = false;
            for (int i = 0; i < list.Count; i++)
            {
                SchematicComponent f = list[i];
                if (f == null || !f.IsSwitch
                    || ReferenceEquals(f, owner)) continue;
                if (f.SwitchPositions > 1) continue;  // handles don't inherit
                if (!string.Equals(f.SwitchShortcutBValue, key,
                    StringComparison.OrdinalIgnoreCase)) continue;
                bool want = f.SwitchShortcutNot
                    ? !owner.SwitchDesired : owner.SwitchDesired;
                if (f.SwitchDesired == want) continue;
                f.SwitchDesired = want;
                any = true;
                bool runS = _simTimer != null && _simTimer.IsEnabled;
                if (!runS) ApplySwitchInstantly(f);
            }
            if (!any) return;
            MarkDirty();
            SheetCanvas.InvalidateVisual();
        }

        private void OnAppPreProcessInput(object sender,
            PreProcessInputEventArgs e)
        {
            KeyEventArgs ke = e.StagingItem != null
                ? e.StagingItem.Input as KeyEventArgs
                : null;
            if (ke == null) return;
            if (ke.RoutedEvent != Keyboard.KeyDownEvent
                && ke.RoutedEvent != Keyboard.KeyUpEvent) return;
            Key key = ke.Key;
            if (key == Key.None) return;
            // Alt arrives as Key.System (SystemKey = the real key).
            if (key == Key.System) key = ke.SystemKey;
            // Round-42: Space stays the canvas ROTATE gesture; the
            // keys move to Ctrl combinations — Ctrl+Space = pause
            // toggle (both ways), Ctrl+Alt = start/stop toggle.
            // Plain Alt is NO shortcut anywhere (the owner uses it
            // elsewhere); hold Ctrl first, then tap Alt.
            if (ke.RoutedEvent == Keyboard.KeyDownEvent)
            {
                if (key == Key.Space)
                {
                    if (Keyboard.Modifiers == ModifierKeys.Control)
                    {
                        OnSimPause(this, ke);
                        ke.Handled = true;
                        return;
                    }
                    return;   // plain Space falls through to the canvas
                }
                if (key == Key.LeftAlt || key == Key.RightAlt)
                {
                    if (Keyboard.Modifiers == (ModifierKeys.Control
                        | ModifierKeys.Alt))
                    {
                        OnSimPlayStop(this, ke);
                        ke.Handled = true;
                    }
                    return;   // Alt combos never fall through
                }
            }
            // Ctrl means "inverse" for the slider shortcuts
            // (Ctrl+key = one step DOWN); other Alt combos skip.
            if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) return;
            if (Keyboard.FocusedElement is System.Windows.Controls.TextBox)
                return;
            if (Keyboard.FocusedElement is System.Windows.Controls.ComboBox)
                return;
            string name = ShortcutKeyName(key);
            if (name == null) return;
            if (ke.RoutedEvent == Keyboard.KeyUpEvent)
            {
                if (key != _scKey) return;
                if (_scComp != null && (_scKind == 4 || _scKind == 5))
                {
                    ShortcutApply(_scComp, _scKind, -1);   // release
                    PropagateSwitchState(_scComp, name);
                }
                _scKey = Key.None;
                if (_scDelay != null) _scDelay.Stop();
                if (_scRamp != null) _scRamp.Stop();
                _scComp = null;
                ke.Handled = true;
                return;
            }
            if (key == _scKey) return;   // repeat - the ramp owns it
            int kind;
            SchematicComponent comp = ShortcutFind(name, out kind);
            if (comp == null) return;
            EnsureShortcutTimers();
            _scDelay.Stop();
            _scRamp.Stop();
            _scComp = comp;
            _scKind = kind;
            _scKey = key;
            // Round-41: Ctrl (or Shift) with the key = the DOWN
            // step — «کنترل به علاوه هر کلیدی معکوس اون حالت».
            _scRampDir = (Keyboard.Modifiers & (ModifierKeys.Shift
                | ModifierKeys.Control)) != 0 ? -1 : 1;
            if (kind == 4 || kind == 5)
            {
                // Round-40: a switch drives on press/release only —
                // the contact IS the state, no hold-ramp. Round-41:
                // after the owner moves, its inheritors follow.
                ShortcutApply(comp, kind, 1);
                PropagateSwitchState(comp, name);
                ke.Handled = true;
                return;
            }
            ShortcutApply(comp, kind, _scRampDir);   // the tap step
            _scDelay.Start();                       // hold -> ramp
            ke.Handled = true;
        }

        // ---- shortcut capture boxes (PreviewKeyDown) ----
        private void OnVarKeyCaptureV(object sender, KeyEventArgs e)
        {
            CaptureShortcutKey(sender, e, 0);
        }

        private void OnVarKeyCaptureF(object sender, KeyEventArgs e)
        {
            CaptureShortcutKey(sender, e, 1);
        }

        private void OnValueKeyCapture(object sender, KeyEventArgs e)
        {
            CaptureShortcutKey(sender, e, 2);
        }

        private void CaptureShortcutKey(object sender,
            KeyEventArgs e, int which)
        {
            e.Handled = true;
            System.Windows.Controls.TextBox tb =
                sender as System.Windows.Controls.TextBox;
            SchematicComponent comp = _selectedComponentId == null
                || _doc == null ? null
                : _doc.Sheet.FindComponent(_selectedComponentId);
            if (tb == null || comp == null) return;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape || key == Key.Delete
                || key == Key.Back)
            {
                if (which == 0) comp.SourceShortcutValue = "";
                else if (which == 1) comp.SourceShortcutFreq = "";
                else if (which == 3)
                {
                    if (comp.PartId == "cap" || comp.PartId == "cap-pol"
                        || comp.PartId == "cap-var")
                        comp.CapShortcutDown = "";
                    else comp.ResShortcutDown = "";
                }
                else if (IsSourcePart(comp)) comp.SourceShortcutValue = "";
                else if (comp.PartId == "cap" || comp.PartId == "cap-pol"
                    || comp.PartId == "cap-var") comp.CapShortcutValue = "";
                else comp.ResShortcutValue = "";
                tb.Text = "";
                SetStatus("Shortcut cleared on " + comp.Id);
                MarkDirty();
                return;
            }
            string name = ShortcutKeyName(key);
            if (name == null) return;   // modifiers etc - ignore
            if (which == 0) comp.SourceShortcutValue = name;
            else if (which == 1) comp.SourceShortcutFreq = name;
            else if (which == 3)
            {
                if (comp.PartId == "cap" || comp.PartId == "cap-pol"
                    || comp.PartId == "cap-var")
                    comp.CapShortcutDown = name;
                else comp.ResShortcutDown = name;
            }
            else if (IsSourcePart(comp)) comp.SourceShortcutValue = name;
            else if (comp.PartId == "cap" || comp.PartId == "cap-pol"
                || comp.PartId == "cap-var") comp.CapShortcutValue = name;
            else comp.ResShortcutValue = name;
            tb.Text = name;
            SetStatus("Shortcut " + name + " bound on " + comp.Id
                + (which == 3
                    ? "  (DOWN key: tap = one step lower, hold = ramp)"
                    : "  (tap = up-step, Ctrl+tap = down, hold = ramp)"));
            MarkDirty();
        }

        // ---- round-40: the second (down) key + switch keys ----
        private void OnValueKeyCaptureB(object sender, KeyEventArgs e)
        {
            CaptureShortcutKey(sender, e, 3);
        }

        private void OnSwitchKeyCaptureV(object sender, KeyEventArgs e)
        {
            CaptureSwitchKey(sender, e, false);
        }

        private void OnSwitchKeyCaptureB(object sender, KeyEventArgs e)
        {
            CaptureSwitchKey(sender, e, true);
        }

        private void CaptureSwitchKey(object sender, KeyEventArgs e,
            bool second)
        {
            e.Handled = true;
            System.Windows.Controls.TextBox tb =
                sender as System.Windows.Controls.TextBox;
            SchematicComponent comp = _selectedComponentId == null
                || _doc == null ? null
                : _doc.Sheet.FindComponent(_selectedComponentId);
            if (tb == null || comp == null || !comp.IsSwitch) return;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape || key == Key.Delete
                || key == Key.Back)
            {
                if (second) comp.SwitchShortcutBValue = "";
                else comp.SwitchShortcutValue = "";
                tb.Text = "";
                SetStatus("Switch shortcut cleared on " + comp.Id);
                MarkDirty();
                return;
            }
            string name = ShortcutKeyName(key);
            if (name == null) return;
            if (second) comp.SwitchShortcutBValue = name;
            else comp.SwitchShortcutValue = name;
            tb.Text = name;
            SetStatus("Switch key " + name + " bound on " + comp.Id
                + "  (press = drive, release = restore if Not)");
            MarkDirty();
        }

        private void OnSwitchShortcutNotChanged(object sender,
            RoutedEventArgs e)
        {
            if (_syncingPanel || _doc == null
                || _selectedComponentId == null) return;
            SchematicComponent c =
                _doc.Sheet.FindComponent(_selectedComponentId);
            if (c == null || !c.IsSwitch) return;
            c.SwitchShortcutNot = ShortcutNotCheck.IsChecked == true;
            MarkDirty();
        }

        // ---- round-40: passive range panels (log-mapped slider) ----
        private static double CapLogToSlider(SchematicComponent c)
        {
            double lo = c.CapVarMin > 0.0 ? c.CapVarMin : 1e-15;
            double hi = c.CapVarMax > lo ? c.CapVarMax : 10.0;
            double v = c.CapVarValue > lo ? c.CapVarValue : lo;
            double p = Math.Log(v / lo) / Math.Log(hi / lo);
            if (double.IsNaN(p)) p = 0.0;
            return Math.Max(0.0, Math.Min(1000.0, p * 1000.0));
        }

        private static double ResLogToSlider(SchematicComponent c)
        {
            double lo = c.ResVarMin > 0.0 ? c.ResVarMin : 0.001;
            double hi = c.ResVarMax > lo ? c.ResVarMax : 1e9;
            double v = c.ResVarValue > lo ? c.ResVarValue : lo;
            double p = Math.Log(v / lo) / Math.Log(hi / lo);
            if (double.IsNaN(p)) p = 0.0;
            return Math.Max(0.0, Math.Min(1000.0, p * 1000.0));
        }

        private SchematicComponent PanelComp()
        {
            return _selectedComponentId == null || _doc == null
                ? null
                : _doc.Sheet.FindComponent(_selectedComponentId);
        }

        private void OnCapVarSlider(object sender,
            RoutedPropertyChangedEventArgs<double> e)
        {
            if (_syncingPanel) return;
            SchematicComponent c = PanelComp();
            if (c == null || c.PartId != "cap-var") return;
            double lo = c.CapVarMin > 0.0 ? c.CapVarMin : 1e-15;
            double hi = c.CapVarMax > lo ? c.CapVarMax : 10.0;
            c.CapVariable = true;
            c.CapVarValue = lo * Math.Pow(hi / lo,
                CapVarSlider.Value / 1000.0);
            if (CapVarLiveText != null)
                CapVarLiveText.Text = PowerLabGeometry
                    .FormatEngineering(c.CapVarValue, "F");
            MarkDirty();
            SheetCanvas.InvalidateVisual();
        }

        private void OnResVarSlider(object sender,
            RoutedPropertyChangedEventArgs<double> e)
        {
            if (_syncingPanel) return;
            SchematicComponent c = PanelComp();
            if (c == null) return;
            if (c.PartId != "potentiometer"
                && c.PartId != "resistor") return;
            double lo = c.ResVarMin > 0.0 ? c.ResVarMin : 0.001;
            double hi = c.ResVarMax > lo ? c.ResVarMax : 1e9;
            c.ResVariable = true;
            c.ResVarValue = lo * Math.Pow(hi / lo,
                ResVarSlider.Value / 1000.0);
            if (ResVarLiveText != null)
                ResVarLiveText.Text = PowerLabGeometry
                    .FormatEngineering(c.ResVarValue, "\u03a9");
            MarkDirty();
            SheetCanvas.InvalidateVisual();
        }

        private void OnCapVarRangeChanged(object sender,
            TextChangedEventArgs e)
        {
            if (_syncingPanel) return;
            SchematicComponent c = PanelComp();
            if (c == null || c.PartId != "cap-var") return;
            double v;
            if (double.TryParse(CapVarMinBox.Text, NumberStyles.Float,
                CultureInfo.InvariantCulture, out v)
                && !double.IsNaN(v) && !double.IsInfinity(v) && v > 0.0)
            {
                if (v >= c.CapVarMax)
                {
                    SetStatus("Capacitor minimum must be smaller than maximum.");
                    return;
                }
                c.CapVarMin = v;
            }
            if (double.TryParse(CapVarMaxBox.Text, NumberStyles.Float,
                CultureInfo.InvariantCulture, out v)
                && !double.IsNaN(v) && !double.IsInfinity(v)
                && v > c.CapVarMin)
                c.CapVarMax = v;
            if (double.TryParse(CapVarStepBox.Text, NumberStyles.Float,
                CultureInfo.InvariantCulture, out v)
                && !double.IsNaN(v) && !double.IsInfinity(v) && v > 0.0)
                c.CapVarStep = v;
            MarkDirty();
        }

        private void OnResVarRangeChanged(object sender,
            TextChangedEventArgs e)
        {
            if (_syncingPanel) return;
            SchematicComponent c = PanelComp();
            if (c == null) return;
            double v;
            if (double.TryParse(ResVarMinBox.Text, NumberStyles.Float,
                CultureInfo.InvariantCulture, out v)
                && !double.IsNaN(v) && !double.IsInfinity(v) && v > 0.0)
            {
                if (v >= c.ResVarMax)
                {
                    SetStatus("Resistance minimum must be smaller than maximum.");
                    return;
                }
                c.ResVarMin = v;
            }
            if (double.TryParse(ResVarMaxBox.Text, NumberStyles.Float,
                CultureInfo.InvariantCulture, out v)
                && !double.IsNaN(v) && !double.IsInfinity(v)
                && v > c.ResVarMin)
                c.ResVarMax = v;
            if (double.TryParse(ResVarStepBox.Text, NumberStyles.Float,
                CultureInfo.InvariantCulture, out v)
                && !double.IsNaN(v) && !double.IsInfinity(v) && v > 0.0)
                c.ResVarStep = v;
            MarkDirty();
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

        /// <summary>Environment dock — the internal scope session's
        /// link / sample rate / ADC width (round-32: the "data
        /// length" row is GONE — seconds meant nothing to the owner
        /// and the ring keeps its own internal scrollback). Settings
        /// apply IMMEDIATELY; the next Play/Run picks them up (a
        /// live feed keeps its grid until it restarts — never a
        /// mid-run rate change).</summary>
        private void OnScopeSessionSettingChanged(object sender,
            RoutedEventArgs e)
        {
            // Fires during XAML parse (the combos set SelectedIndex
            // inline) — nothing to apply before the window exists.
            if (!IsLoaded || ScopeRateBox == null
                || ScopeBitsBox == null || ScopeLinkBox == null) return;
            double rate;
            switch (ScopeRateBox.SelectedIndex)
            {
                case 0: rate = 100e3; break;
                case 2: rate = 10e6; break;
                case 3: rate = 100e6; break;
                default: rate = 1e6; break;
            }
            int bits = ScopeBitsBox.SelectedIndex == 0 ? 8 : 16;
            string link = ScopeLinkBox.Text;
            if (string.IsNullOrWhiteSpace(link)) link = "bench://powerlab";
            string linkLabel = link.Trim();
            bool applied = Enf.OcsFFT.App.Services.PowerLabScopeSource.ApplySession(
                rate, bits, link);
            if (!applied)
            {
                SetStatus("Scope session rejected — "
                    + Enf.OcsFFT.App.Services.PowerLabScopeSource.LastSessionError);
                return;
            }
            string capacity = Enf.OcsFFT.App.Services.PowerLabScopeSource
                .SessionCapacityWarning;
            SetStatus("Scope session — " + linkLabel
                + " @ " + rate.ToString("0", CultureInfo.InvariantCulture)
                + " S/s · " + bits.ToString(CultureInfo.InvariantCulture)
                + "-bit"
                + (capacity.Length > 0 ? " · WARNING: " + capacity : "")
                + " (applied from the next Play/Run).");
        }

        /// <summary>Open/Close SESSION (round-32 — the owner's key
        /// requirement): Open = the bench feed drives the main
        /// scope; Close = the main scope falls back to the
        /// PHYSICAL board while the simulation keeps running.</summary>
        private void OnScopeSessionToggled(object sender,
            RoutedEventArgs e)
        {
            if (ScopeSessionToggle == null) return;
            bool open = ScopeSessionToggle.IsChecked == true;
            Enf.OcsFFT.App.Services.PowerLabScopeSource.SetSessionOpen(open);
            ScopeSessionToggle.Content = open
                ? "Close session" : "Open session";
            // Round-34: the toggle only latches the SCOPE — who the
            // main scope reads (bench feed vs the physical board).
            // The engine never hears about it: timing and phase are
            // identical whatever the open/close vs run order (his
            // run→open works, open→run breaks — gone by construction).
            Enf.OcsFFT.Core.Log.Info("SIM session "
                + (open ? "OPEN" : "CLOSED") + " rate="
                + Enf.OcsFFT.App.Services.PowerLabScopeSource.RateHz
                    .ToString(CultureInfo.InvariantCulture));
            SetStatus(open
                ? "Scope session OPEN — the bench feed drives the main scope."
                : "Scope session CLOSED — the main scope reads the physical board (the sim keeps running).");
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
            // The engine copies ambient conditions at Create; restart
            // so thermal laws use the new environment rather than a
            // stale snapshot.
            MarkDirty(true);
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
                // Round-15: the noise/pulse generators are sources
                // for the DC operating point too.
                if (comp.PartId == "vsource" || comp.PartId == "isource"
                    || comp.PartId == "noise" || comp.PartId == "pulse")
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
            // Round-32b: null-guard — a parse-time event (the session
            // toggle's Checked fires while InitializeComponent is
            // still reading the XAML, and StatusText lives BELOW the
            // session panel) used to NRE here: "Object reference not
            // set to an instance of an object" on window open.
            if (StatusText == null) return;
            StatusText.Text = message;
        }
    }
}
