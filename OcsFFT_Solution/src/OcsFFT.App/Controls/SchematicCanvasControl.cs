// =====================================================================
// ENF OcsFFT — App / Controls / SchematicCanvasControl.cs
// ---------------------------------------------------------------------
// The Power Lab's schematic surface: a code-drawn (OnRender) 2D canvas
// over the Core sheet — grid, symbols, wires, pins, labels, selection,
// placement ghost and wire preview. Altium's interaction model, at the
// scale phase 1 needs:
//
//   * Select tool: click to select, drag to move (grid-snapped, attached
//     wire ends follow through the sheet's rebind law), wheel to zoom
//     around the cursor, middle-drag or Space+drag to pan;
//   * Place tool: a ghost of the pending library part follows the cursor
//     and drops on click (multiple placements until Escape);
//   * Wire tool: click a pin to start, click a pin to finish; the preview
//     line follows the cursor and Escape cancels;
//   * keys: W toggles wire, R rotates, M mirrors, Del deletes, Ctrl+Z/Y
//     undo/redo — all surfaced to the window as ShortcutInvoked.
//
// The control OWNS no document logic: it mutates the sheet only for the
// live drag (the window is told first, so undo snapshots the pre-drag
// state) and raises semantic events for everything else. Rendering is
// deliberately independent from the Circuit Lab 3D scene — no seats, no
// carriers, no metres: cells on a sheet.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.Core.PowerLab;

namespace Enf.OcsFFT.App.Controls
{
    /// <summary>Which gesture the canvas currently speaks.</summary>
    public enum SchematicTool
    {
        Select = 0,
        Place = 1,
        Wire = 2,
        Line = 3,
        Rectangle = 4,
        Text = 5,

        /// <summary>Round-17: place a net label (probe). Two probes
        /// with the same text are one node — the link plays the
        /// wire.</summary>
        Probe = 6
    }

    public sealed class SchematicCanvasControl : FrameworkElement
    {
        /// <summary>Base pixels per grid cell at zoom 1.</summary>
        private const double CellPixels = 14.0;
        // One sheet must hold a whole supply design: zoom way out to see
        // the page, way in to place dense control circuitry.
        private const double MinZoom = 0.08;
        private const double MaxZoom = 32.0;

        // ------------------------------------------------------- state

        public SchematicSheet Sheet { get; set; }
        public SchematicTool Tool { get; set; }

        /// <summary>Catalog id being placed (Place tool), null otherwise.</summary>
        public string PendingPartId { get; set; }
        /// <summary>Rotation (0/90/180/270) the NEXT placed part gets —
        /// Space turns the ghost before it lands, Altium-style.</summary>
        public int PendingRotation { get; set; }

        /// <summary>Wire-tool origin (first pin), null when no wire is open.</summary>
        public string WireStartComponentId { get; set; }
        /// <summary>Corner cells the user clicked while routing the
        /// current wire. The window mutates this list; the preview
        /// flattens it through Route45Chain — exactly what the committed
        /// wire will store. Cleared together with the start.</summary>
        public List<GridPoint> WireCorners { get; private set; } = new List<GridPoint>();
        public string WireStartPinId { get; set; }

        /// <summary>A wire may also start from a JUNCTION CELL (a
        /// free end or a wire body — the pad-like start, round-9).
        /// Null when the start is a pin.</summary>
        public GridPoint? WireStartCell { get; set; }

        /// <summary>Screen radius (px) for grabbing a vertex / a
        /// terminal free end — the Altium vertex-grab feel.</summary>
        private const double VertexGrabPx = 7.0;

        public string SelectedComponentId { get; set; }
        public string SelectedWireId { get; set; }

        /// <summary>The full component selection (primary id first).
        /// A plain click replaces it with one id; the marquee fills it
        /// with a group. Rendering, group drags and group deletes all
        /// read THIS — SelectedComponentId stays as the primary mirror.</summary>
        public List<string> SelectedIds { get; } = new List<string>();

        public void SelectOnly(string id)
        {
            SelectedIds.Clear();
            if (id != null) SelectedIds.Add(id);
            SelectedComponentId = id;
        }

        public void SelectMany(List<string> ids)
        {
            SelectedIds.Clear();
            if (ids != null)
            {
                for (int i = 0; i < ids.Count; i++)
                {
                    if (!string.IsNullOrEmpty(ids[i]) && !SelectedIds.Contains(ids[i]))
                        SelectedIds.Add(ids[i]);
                }
            }
            SelectedComponentId = SelectedIds.Count > 0 ? SelectedIds[0] : null;
        }

        /// <summary>The marquee's probe selection: the whole list
        /// becomes the selection (one label also feeds the single
        /// SelectedProbe panel path).</summary>
        public void SelectLabelMany(List<string> ids)
        {
            SelectedLabelIds.Clear();
            SelectedLabelId = null;
            if (ids != null)
            {
                for (int i = 0; i < ids.Count; i++)
                {
                    if (!string.IsNullOrEmpty(ids[i])
                        && !SelectedLabelIds.Contains(ids[i]))
                    {
                        SelectedLabelIds.Add(ids[i]);
                    }
                }
            }
            if (SelectedLabelIds.Count == 1)
                SelectedLabelId = SelectedLabelIds[0];
        }

        public bool IsSelected(string id)
        {
            return id != null && SelectedIds.Contains(id);
        }

        public bool IsWireSelected(string id)
        {
            return id != null && SelectedWireIds.Contains(id);
        }

        public bool IsMarkupSelected(string id)
        {
            return id != null && SelectedMarkupIds.Contains(id);
        }

        /// <summary>Click on a stranger: that one thing becomes the
        /// whole selection (every other kind is cleared). Clicking a
        /// member of an existing selection keeps the whole selection —
        /// that is what makes "select the circuit, drag one piece of
        /// it" move everything at once.</summary>
        public void FreshComponentSelection(string id)
        {
            SelectOnly(id);
            SelectWireOnly(null);
            SelectedMarkupIds.Clear();
            SelectedMarkupId = null;
            SelectedLabelId = null;
            SelectedLabelIds.Clear();
            _selectedWireLeg = -1;
        }

        public void SelectWireOnly(string id)
        {
            SelectedWireIds.Clear();
            if (!string.IsNullOrEmpty(id)) SelectedWireIds.Add(id);
            SelectedWireId = id;
            _selectedWireLeg = -1;
        }

        public void FreshWireSelection(string id)
        {
            SelectOnly(null);
            SelectWireOnly(id);
            SelectedMarkupIds.Clear();
            SelectedMarkupId = null;
            SelectedLabelId = null;
            SelectedLabelIds.Clear();
        }

        public void FreshMarkupSelection(string id)
        {
            SelectOnly(null);
            SelectWireOnly(null);
            SelectedMarkupIds.Clear();
            if (!string.IsNullOrEmpty(id)) SelectedMarkupIds.Add(id);
            SelectedMarkupId = id;
            SelectedLabelId = null;
            SelectedLabelIds.Clear();
            _selectedWireLeg = -1;
        }

        /// <summary>Esc / empty click: drop every selection kind.</summary>
        public void ClearAllSelections()
        {
            SelectOnly(null);
            SelectWireOnly(null);
            SelectedMarkupIds.Clear();
            SelectedMarkupId = null;
            SelectedLabelId = null;
            SelectedLabelIds.Clear();
            _selectedWireLeg = -1;
        }

        /// <summary>Click a stranger label: it alone becomes the
        /// selection and every other kind is cleared.</summary>
        public void FreshLabelSelection(string id)
        {
            SelectOnly(null);
            SelectWireOnly(null);
            SelectedMarkupIds.Clear();
            SelectedMarkupId = null;
            SelectedLabelId = id;
            SelectedLabelIds.Clear();
            _selectedWireLeg = -1;
        }

        /// <summary>Leaving the Line/Rectangle tools cancels a
        /// half-drawn shape (same law as the wire corners).</summary>
        public void ClearMarkupPending()
        {
            _markupPendingStart = false;
            _markupVertices = null;
        }

        /// <summary>True while a Line/Rectangle waits for its second
        /// click (Esc must cancel it — the window reads this).</summary>
        public bool MarkupPending
        {
            get { return _markupPendingStart || _markupVertices != null; }
        }

        /// <summary>Complete a half-drawn polyline (Altium's line):
        /// called by double-click and by the escape/right-click
        /// gesture. Returns true when the line was placed — the caller
        /// must NOT treat that as a cancel. Fewer than two vertices =
        /// nothing to place (still consumed, returns false).</summary>
        public bool FinishPendingLine()
        {
            if (_markupVertices == null) return false;
            List<GridPoint> pts = _markupVertices;
            _markupVertices = null;
            _markupPendingStart = false;
            if (pts.Count >= 2 && MarkupAddRequested != null)
            {
                MarkupAddRequested(SheetMarkupKind.Line,
                    pts[0].X, pts[0].Y,
                    pts[pts.Count - 1].X, pts[pts.Count - 1].Y,
                    MarkupDashed, pts);
            }
            Refresh();
            return pts.Count >= 2;
        }

        public void SelectWireMany(List<string> ids)
        {
            SelectedWireIds.Clear();
            if (ids != null)
            {
                for (int i = 0; i < ids.Count; i++)
                {
                    if (!string.IsNullOrEmpty(ids[i]) && !SelectedWireIds.Contains(ids[i]))
                        SelectedWireIds.Add(ids[i]);
                }
            }
            SelectedWireId = SelectedWireIds.Count > 0 ? SelectedWireIds[0] : null;
            _selectedWireLeg = -1;
        }

        public void SelectMarkupMany(List<string> ids)
        {
            SelectedMarkupIds.Clear();
            if (ids != null)
            {
                for (int i = 0; i < ids.Count; i++)
                {
                    if (!string.IsNullOrEmpty(ids[i]) && !SelectedMarkupIds.Contains(ids[i]))
                        SelectedMarkupIds.Add(ids[i]);
                }
            }
            SelectedMarkupId = SelectedMarkupIds.Count > 0 ? SelectedMarkupIds[0] : null;
        }

        // Round-25: start noticeably more zoomed-out — the owner
        // opens a page and immediately reaches for the wheel (a full
        // supply design must read at a glance). 0.6 ≈ 8.4 px/cell;
        // wheel zoom range is unchanged.
        private double _zoom = 0.6;
        private double _panX = 16.0;
        private double _panY = 10.0;

        private bool _isPanning;
        private Point _panAnchorScreen;
        private double _panAnchorX;
        private double _panAnchorY;

        private bool _isLeftDown;
        private bool _isDragging;
        private List<string> _dragIds;
        private Dictionary<string, GridPoint> _dragOrigins;
        // Round-19: labels that sat ON a wire when a group drag
        // started, keyed label -> wire. Every frame of the drag they
        // are carried back onto that wire's live path — the pad never
        // detaches from its wire while the circuit moves (the owner's
        // «چفت بمونه توی سیم»).
        private Dictionary<string, string> _labelWireAtStart;

        private bool _isWireDragging;
        private bool _wireDragRaised;
        private string _wireDragId;
        private Point _wireDragStartScreen;

        private bool _marqueeArmed;
        private bool _marqueeActive;
        private Point _marqueeStart;
        private Point _marqueeCurrent;

        // --- wire LEG drag (reshape the grabbed piece, never detach) ---
        private int _wireDragLeg = -1;
        private int _wireDragVertex = -1;
        private int _wireDragLastDX;
        private int _wireDragLastDY;
        private int _selectedWireLeg = -1;

        // --- group shape travel (wires + graphics follow the group) ---
        private List<string> _dragWireIds;
        private List<string> _dragMarkupIds;
        private int _dragShapeDX;
        private int _dragShapeDY;

        // --- sheet graphics (lines, hollow rectangles, free text) ---
        /// <summary>Stroke style applied to newly drawn lines and
        /// rectangles (the toolbar's Dashed toggle).</summary>
        public bool MarkupDashed { get; set; }

        /// <summary>New rectangles are filled (the Altium Fill
        /// property); with a rectangle selected the toggle flips it.</summary>
        public bool MarkupFill { get; set; }
        private bool _markupPendingStart;
        private GridPoint _markupStartCell;
        private List<GridPoint> _markupVertices;
        public string SelectedMarkupId { get; set; }

        /// <summary>The net label under the select tool (round-17).</summary>
        public string SelectedLabelId { get; set; }
        // Round-19: the marquee box selects probes too — a list so
        // several pads can be deleted (or rotated) in one action.
        public readonly List<string> SelectedLabelIds =
            new List<string>();
        public List<string> SelectedMarkupIds { get; } = new List<string>();
        /// <summary>Every wire the selection covers (click or marquee).
        /// A group move carries these with the components.</summary>
        public List<string> SelectedWireIds { get; } = new List<string>();
        private bool _dragRaised;
        private string _dragComponentId;
        // --- designator TEXT drag (round-13: per-part hide/show +
        // free, unsnapped placement so R1/C1 never sits in the way) ---
        private string _dragDesignatorId;
        private bool _dragDesignatorRaised;
        private double _dragDesignatorOx;
        private double _dragDesignatorOy;
        private double _dragDesignatorStartWorldX;
        private double _dragDesignatorStartWorldY;
        // --- reading-pill drag (round-16: the meter's live text
        // moves like a designator — free, unsnapped) ---
        private string _dragMeterId;
        private bool _dragMeterRaised;
        private double _dragMeterOx;
        private double _dragMeterOy;
        private double _dragMeterStartWorldX;
        private double _dragMeterStartWorldY;
        // --- label drag (round-17: cell-snapped probe moves) ---
        private string _dragLabelId;
        private bool _dragLabelRaised;
        // --- floating source slider drag (round-18) ---
        private string _dragSliderId;
        private bool _dragSliderFreq;   // which track is grabbed
        private Point _dragStartScreen;

        private bool _spaceDown;
        private bool _spaceRotatePending;
        private GridPoint _hoverCell;
        private bool _hoverKnown;

        private Typeface _typeface;

        // ------------------------------------------------------- events

        /// <summary>A component was clicked (selection). Null component =
        /// the click landed on empty sheet (the window deselects).</summary>
        public event Action<SchematicComponent> ComponentSelected;
        // Round-30: press/release for switch contact feedback —
        // fired only when the hit part IS a switch, so wiring,
        // meters, sliders and drag semantics never change.
        public event Action<SchematicComponent> ComponentPressed;
        public event Action<SchematicComponent> ComponentReleased;
        private SchematicComponent _pressedSwitch;
        /// <summary>Raised BEFORE the first actual move of a drag — the
        /// window pushes its undo snapshot here.</summary>
        public event Action<SchematicComponent> ComponentDragStarted;
        public event Action<SchematicComponent> ComponentDragEnded;
        /// <summary>The designator TEXT was grabbed to move it —
        /// the window pushes its undo snapshot here (round-13).</summary>
        public event Action<SchematicComponent> DesignatorDragStarted;
        /// <summary>The designator text drop finished — the window
        /// marks the document dirty (round-13).</summary>
        public event Action<SchematicComponent> DesignatorDragEnded;
        /// <summary>The meter reading pill was grabbed to move it —
        /// the window pushes its undo snapshot here (round-16).</summary>
        public event Action<SchematicComponent> MeterDragStarted;
        /// <summary>The reading pill drop finished — the window
        /// marks the document dirty (round-16).</summary>
        public event Action<SchematicComponent> MeterDragEnded;
        public event Action<string> WireSelected;
        /// <summary>A pin was clicked (wire tool start/finish, or inspection).</summary>
        public event Action<string, string> PinActivated;
        /// <summary>An empty cell was clicked (placement / deselect / cancel).</summary>
        public event Action<GridPoint> EmptyActivated;
        /// <summary>Cursor cell for the status bar.</summary>
        public event Action<GridPoint> CursorCellChanged;
        /// <summary>Keyboard gesture: "delete", "rotate", "mirror", "escape",
        /// "undo", "redo", "toggle-wire".</summary>
        public event Action<string> ShortcutInvoked;
        /// <summary>The wire drag crossed a cell boundary — the window
        /// pushes undo BEFORE the first real change lands.</summary>
        public event Action WireDragStarted;
        /// <summary>Wire LEG drag finished. Nothing was ever detached:
        /// pins are main nodes and stay put.</summary>
        public event Action WireDragEnded;
        /// <summary>Marquee released: two opposite corner cells (raw,
        /// not yet normalized).</summary>
        public event Action<GridPoint, GridPoint> MarqueeCompleted;
        /// <summary>A graphic (line/rectangle/text) was picked — the
        /// window shows its properties (and focuses the text box).</summary>
        public event Action<string> MarkupSelected;

        /// <summary>Probe tool: click a cell → a net label is born
        /// there (round-17). The window adds it to the sheet.</summary>
        public event Action<int, int> LabelAddRequested;

        /// <summary>A net label was clicked with the select tool.</summary>
        public event Action<string> LabelSelected;

        /// <summary>Label drag began/ended — undo and dirty (round-17).</summary>
        public event Action<string> LabelDragStarted;
        public event Action<string> LabelDragEnded;

        /// <summary>The floating source slider was grabbed / dropped
        /// (round-18) — the window pushes undo and syncs Properties.</summary>
        public event Action<SchematicComponent> SliderDragStarted;
        public event Action<SchematicComponent> SliderDragEnded;
        /// <summary>Commit a drawing-tool gesture. The WINDOW performs
        /// the mutation so PushUndo captures the pre-state (the canvas
        /// never mutates the document behind undo's back).</summary>
        /// <summary>A graphic was placed. `points` carries a Line's
        /// polyline vertices (null for Rectangle/Text).</summary>
        public event Action<SheetMarkupKind, int, int, int, int, bool,
            List<GridPoint>> MarkupAddRequested;
        /// <summary>Double-click straighten: the window runs it with
        /// proper undo (and discards the push when nothing straightens).</summary>
        public event Action<string, int> WireStraightenRequested;

        /// <summary>Double-click in the Wire tool: end the wire at this
        /// free cell (a tap onto whatever wire runs through it).</summary>
        public event Action<GridPoint> WireFinishRequested;

        /// <summary>Click on a terminal FREE end (the pad-like hot
        /// spot): start there when idle, finish there when routing —
        /// the window decides; both ways share the same cell key, so
        /// the nets join either way.</summary>
        public event Action<GridPoint> WireEndActivated;
        /// <summary>Group drag moved graphics/wires while no component
        /// was in the selection — the window pushes undo / marks dirty.</summary>
        public event Action ShapeDragStarted;
        public event Action ShapeDragEnded;

        public SchematicCanvasControl()
        {
            Focusable = true;
            ClipToBounds = true;
            Tool = SchematicTool.Select;

            // WPF has neither OnMouseMiddleButtonDown virtuals (CS0115)
            // nor MouseMiddleButtonDown events (CS0103): the middle button
            // only rides the generic MouseDown/MouseUp pair, filtered by
            // ChangedButton. Left/right keep their own overrides below.
            MouseDown += OnCanvasMouseDown;
            MouseUp += OnCanvasMouseUp;
        }

        /// <summary>Redraw after the window mutated the sheet.</summary>
        public void Refresh()
        {
            InvalidateVisual();
        }

        // ------------------------------------------------- transforms

        private Point CellToScreen(double cx, double cy)
        {
            double scale = CellPixels * _zoom;
            return new Point((cx - _panX) * scale, (cy - _panY) * scale);
        }

        private Point WorldToScreen(double wx, double wy)
        {
            return CellToScreen(wx, wy);
        }

        private void ScreenToWorld(Point screen, out double wx, out double wy)
        {
            double scale = CellPixels * _zoom;
            wx = screen.X / scale + _panX;
            wy = screen.Y / scale + _panY;
        }

        private GridPoint ScreenToCell(Point screen)
        {
            double wx, wy;
            ScreenToWorld(screen, out wx, out wy);
            return PowerLabGeometry.Snap(wx, wy);
        }

        private double ToleranceCells
        {
            get { return 9.0 / (CellPixels * _zoom); }
        }

        private double WireToleranceCells
        {
            get { return 4.5 / (CellPixels * _zoom); }
        }

        // ---------------------------------------------------- brushes

        private static Brush ResolveBrush(object resource, Color fallback)
        {
            Brush brush = resource as Brush;
            if (brush != null) return brush;
            return new SolidColorBrush(fallback);
        }

        private Brush SurfaceBrush()
        {
            return ResolveBrush(TryFindResource("Brush.Surface"),
                Color.FromRgb(0x26, 0x27, 0x2E));
        }

        private Brush AccentBrush()
        {
            return ResolveBrush(TryFindResource("Brush.Accent"),
                Color.FromRgb(0x4F, 0x8C, 0xF7));
        }

        private Brush TextBrush()
        {
            return ResolveBrush(TryFindResource("Brush.Text"),
                Color.FromRgb(0xE6, 0xE6, 0xEA));
        }

        private Brush TextDimBrush()
        {
            return ResolveBrush(TryFindResource("Brush.TextDim"),
                Color.FromRgb(0x8A, 0x8B, 0x96));
        }

        private Brush BorderBrushResource()
        {
            return ResolveBrush(TryFindResource("Brush.Border"),
                Color.FromRgb(0x3A, 0x3B, 0x45));
        }

        private Typeface TypeFace()
        {
            if (_typeface == null)
            {
                _typeface = new Typeface(new FontFamily("Segoe UI"),
                    FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            }
            return _typeface;
        }

        private double PixelsPerDip
        {
            get { return VisualTreeHelper.GetDpi(this).PixelsPerDip; }
        }

        private FormattedText MakeText(string text, double size, Brush brush)
        {
            return new FormattedText(text, CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, TypeFace(), size, brush, PixelsPerDip);
        }

        // ---------------------------------------------------- rendering

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(SurfaceBrush(), null,
                new Rect(0, 0, ActualWidth, ActualHeight));

            DrawGrid(dc);

            if (Sheet == null) return;

            DrawWires(dc);
            DrawJunctions(dc);

            for (int i = 0; i < Sheet.Components.Count; i++)
                DrawComponent(dc, Sheet.Components[i], false, false, 1.0);

            DrawLabels(dc);
            DrawCaptions(dc);
            DrawSourceSliders(dc);

            // Selection highlight sits above the plain drawing — EVERY
            // selected id, so a marquee group reads as a group.
            for (int i = 0; i < SelectedIds.Count; i++)
            {
                SchematicComponent selected = Sheet.FindComponent(SelectedIds[i]);
                if (selected != null)
                    DrawComponent(dc, selected, true, false, 1.0);
            }

            DrawMarkups(dc);
            DrawMarkupPreview(dc);
            DrawWirePreview(dc);
            DrawMarquee(dc);
            DrawPlacementGhost(dc);
        }

        private void DrawGrid(DrawingContext dc)
        {
            double cell = CellPixels * _zoom;
            if (cell < 5.0) return;

            Brush dot = BorderBrushResource();

            double wx0, wy0, wx1, wy1;
            ScreenToWorld(new Point(0, 0), out wx0, out wy0);
            ScreenToWorld(new Point(ActualWidth, ActualHeight), out wx1, out wy1);
            int cx0 = (int)Math.Floor(wx0);
            int cy0 = (int)Math.Floor(wy0);
            int cx1 = (int)Math.Ceiling(wx1);
            int cy1 = (int)Math.Ceiling(wy1);

            // Beyond a fine zoom the per-cell pass is skipped for the
            // minor grid and only the 5-cell lattice is drawn.
            bool minor = cell >= 8.0;
            double minorSize = Math.Max(1.0, Math.Min(1.6, cell * 0.10));
            double majorSize = Math.Max(1.5, Math.Min(2.4, cell * 0.16));

            // One opacity scope around the whole lattice — never mutate a
            // theme brush (resource brushes may be frozen).
            Brush majorBrush = AccentBrush();
            dc.PushOpacity(0.75);
            try
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    for (int cy = cy0; cy <= cy1; cy++)
                    {
                        bool major = (cx % 5 == 0) && (cy % 5 == 0);
                        if (!major && !minor) continue;
                        double size = major ? majorSize : minorSize;
                        Point s = CellToScreen(cx, cy);
                        dc.DrawRectangle(major ? majorBrush : dot, null,
                            new Rect(s.X - size / 2, s.Y - size / 2, size, size));
                    }
                }
            }
            finally
            {
                dc.Pop();
            }
        }

        private void DrawMarkups(DrawingContext dc)
        {
            if (Sheet == null || Sheet.Markups == null) return;
            Brush accent = AccentBrush();
            Brush ink = TryFindResource("Brush.Text") as Brush;
            if (ink == null) ink = Brushes.LightGray;
            if (ink.CanFreeze) ink.Freeze();

            for (int i = 0; i < Sheet.Markups.Count; i++)
            {
                SheetMarkup m = Sheet.Markups[i];
                if (m == null) continue;
                bool selected = IsMarkupSelected(m.Id);

                if (m.Kind == SheetMarkupKind.Text)
                {
                    double baseSize = m.TextHeight > 0 ? m.TextHeight : 11.0;
                    double size = Math.Max(6.0, baseSize * _zoom);
                    FormattedText ft = MakeText(
                        string.IsNullOrEmpty(m.Text) ? " " : m.Text,
                        size, selected ? accent : ink);
                    Point at = CellToScreen(m.X, m.Y);
                    dc.DrawText(ft, at);
                    if (selected)
                    {
                        var box = new Pen(accent, 1.2);
                        box.DashStyle = new DashStyle(new double[] { 3, 2 }, 0);
                        box.Freeze();
                        dc.DrawRectangle(null, box,
                            new Rect(at,
                                new Point(at.X + ft.Width, at.Y + ft.Height)));
                    }
                    continue;
                }

                Point a = CellToScreen(
                    Math.Min(m.X, m.X2), Math.Min(m.Y, m.Y2));
                Point b = CellToScreen(
                    Math.Max(m.X, m.X2), Math.Max(m.Y, m.Y2));
                var pen = new Pen(selected ? accent : ink,
                    selected ? 3.0 : 1.6);
                if (m.Dashed)
                    pen.DashStyle = new DashStyle(new double[] { 5, 3 }, 0);
                pen.Freeze();
                if (m.Kind == SheetMarkupKind.Line)
                {
                    if (m.Points != null && m.Points.Count >= 2)
                    {
                        for (int k = 0; k + 1 < m.Points.Count; k++)
                        {
                            dc.DrawLine(pen,
                                CellToScreen(m.Points[k].X, m.Points[k].Y),
                                CellToScreen(m.Points[k + 1].X,
                                    m.Points[k + 1].Y));
                        }
                    }
                    else
                    {
                        dc.DrawLine(pen,
                            CellToScreen(m.X, m.Y),
                            CellToScreen(m.X2, m.Y2));
                    }
                }
                else
                {
                    // Rectangle: hollow, or the Altium Fill property —
                    // a soft wash of the accent so it reads over the
                    // grid without hiding what sits inside it.
                    Brush fillBrush = null;
                    if (m.Fill)
                    {
                        var ab = AccentBrush() as SolidColorBrush;
                        Color c = ab != null && ab.Color.A > 0
                            ? ab.Color
                            : Color.FromArgb(55, 66, 165, 245);
                        var fb = new SolidColorBrush(
                            Color.FromArgb(55, c.R, c.G, c.B));
                        if (fb.CanFreeze) fb.Freeze();
                        fillBrush = fb;
                    }
                    dc.DrawRectangle(fillBrush, pen, new Rect(a, b));
                }
            }
        }

        /// <summary>The rubber preview while a Line/Rectangle's second
        /// click is still pending (dashed, accent).</summary>
        private void DrawMarkupPreview(DrawingContext dc)
        {
            if (!_markupPendingStart) return;
            if (Tool != SchematicTool.Line && Tool != SchematicTool.Rectangle)
                return;
            Point a = CellToScreen(_markupStartCell.X, _markupStartCell.Y);
            Point b = CellToScreen(_hoverCell.X, _hoverCell.Y);
            var pen = new Pen(AccentBrush(), 1.4);
            pen.DashStyle = new DashStyle(new double[] { 4, 3 }, 0);
            pen.Freeze();
            if (Tool == SchematicTool.Line)
            {
                // Committed vertices plus the cursor: the polyline
                // about to be placed (Altium's look-ahead segment).
                if (_markupVertices != null && _markupVertices.Count > 0)
                {
                    for (int i = 0; i + 1 < _markupVertices.Count; i++)
                    {
                        Point v0 = CellToScreen(_markupVertices[i].X,
                            _markupVertices[i].Y);
                        Point v1 = CellToScreen(_markupVertices[i + 1].X,
                            _markupVertices[i + 1].Y);
                        dc.DrawLine(pen, v0, v1);
                    }
                    Point last = CellToScreen(
                        _markupVertices[_markupVertices.Count - 1].X,
                        _markupVertices[_markupVertices.Count - 1].Y);
                    dc.DrawLine(pen, last, b);
                }
                else
                {
                    dc.DrawLine(pen, a, b);
                }
            }
            else
            {
                var rect = new Rect(
                    new Point(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)),
                    new Point(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
                dc.DrawRectangle(null, pen, rect);
            }
        }

        private void DrawMarquee(DrawingContext dc)
        {
            if (!_marqueeActive) return;
            Point a = _marqueeStart;
            Point b = _marqueeCurrent;
            var rect = new Rect(
                new Point(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)),
                new Point(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
            var fill = new SolidColorBrush(Color.FromArgb(40, 100, 160, 255));
            fill.Freeze();
            dc.DrawRectangle(fill, null, rect);
            var pen = new Pen(AccentBrush(), 1.2);
            pen.Freeze();
            dc.DrawRectangle(null, pen, rect);
        }

        private void DrawWires(DrawingContext dc)
        {
            Brush accent = AccentBrush();

            for (int i = 0; i < Sheet.Wires.Count; i++)
            {
                SchematicWire wire = Sheet.Wires[i];
                if (wire.Points == null || wire.Points.Count < 2) continue;
                bool selected = IsWireSelected(wire.Id);

                // Physics-driven appearance (the round-6 contract):
                // width grows subtly with the REAL track width (a
                // detail, not a rope), the user's cosmetic colour
                // paints the line, heat swells + reddens it as the
                // thermal stress climbs, and a melted wire is drawn
                // CUT — a gap with red ticks — while the sheet keeps
                // running exactly as the contract says.
                double mils = Sheet.WireDiameterMils(wire);
                double width = 1.6 + Math.Min(mils, 200.0) * 0.035;
                WireThermalState state =
                    PowerLabWirePhysics.StateFrom(wire.ThermalStress);
                if (state == WireThermalState.Stressed) width += 0.4;
                if (state == WireThermalState.Overload) width += 0.7;
                if (selected) width += 1.4;

                Brush brush = WireBrush(wire, accent, state);
                var pen = new Pen(brush, width);
                pen.Freeze();

                if (wire.Broken)
                {
                    DrawBrokenWire(dc, wire, pen);
                }
                else
                {
                    // Round-8: a SELECTED wire wears an amber halo
                    // under its own colour — "slightly thicker blue"
                    // was impossible to read as selected over any
                    // palette colour (the owner's complaint).
                    if (selected)
                    {
                        var haloBrush = new SolidColorBrush(
                            Color.FromArgb(115, 255, 193, 7));
                        haloBrush.Freeze();
                        var halo = new Pen(haloBrush, width + 5.5);
                        halo.Freeze();
                        for (int j = 0; j + 1 < wire.Points.Count; j++)
                        {
                            GridPoint a = wire.Points[j];
                            GridPoint b = wire.Points[j + 1];
                            dc.DrawLine(halo,
                                CellToScreen(a.X, a.Y),
                                CellToScreen(b.X, b.Y));
                        }
                    }
                    for (int j = 0; j + 1 < wire.Points.Count; j++)
                    {
                        GridPoint a = wire.Points[j];
                        GridPoint b = wire.Points[j + 1];
                        dc.DrawLine(pen,
                            CellToScreen(a.X, a.Y),
                            CellToScreen(b.X, b.Y));
                    }
                }

                // Round-9: vertex handles on a SELECTED wire — free
                // ends get a pad-like white square (they are hot spots
                // now: click to start/finish, grab to move), corners a
                // smaller one. This is what makes "grab point B"
                // discoverable (the owner could not even select it).
                if (selected && !wire.Broken)
                {
                    List<GridPoint> handles = WireAnchorCells(wire);
                    if (handles != null)
                    {
                        var hFill = new SolidColorBrush(Colors.White);
                        hFill.Freeze();
                        var hEdge = new Pen(new SolidColorBrush(
                            Color.FromArgb(230, 255, 193, 7)), 1.6);
                        hEdge.Freeze();
                        for (int k = 0; k < handles.Count; k++)
                        {
                            bool freeEnd =
                                (k == 0 && wire.Start != null
                                    && !wire.Start.Attached)
                                || (k == handles.Count - 1
                                    && wire.End != null
                                    && !wire.End.Attached);
                            bool terminal = k == 0
                                || k == handles.Count - 1;
                            double r = freeEnd ? 4.5
                                : terminal ? 3.5 : 3.0;
                            Point hc = CellToScreen(handles[k].X,
                                handles[k].Y);
                            dc.DrawRectangle(hFill, hEdge,
                                new Rect(hc.X - r, hc.Y - r,
                                    r * 2, r * 2));
                        }
                    }
                }

                // The GRABBED PIECE reads brighter still — the segment
                // editing is leg-aware: you see exactly which bend run
                // your drag/straighten will touch. The edit highlight
                // stays on the accent so it reads over ANY wire colour.
                if (selected && wire.Id == SelectedWireId && _selectedWireLeg >= 0)
                {
                    int firstSeg, lastSeg;
                    Sheet.GetWireLegSegmentRange(wire, _selectedWireLeg,
                        out firstSeg, out lastSeg);
                    if (firstSeg >= 0)
                    {
                        var piece = new Pen(accent, 3.8);
                        piece.Freeze();
                        for (int j = firstSeg;
                            j <= lastSeg && j + 1 < wire.Points.Count; j++)
                        {
                            GridPoint a = wire.Points[j];
                            GridPoint b = wire.Points[j + 1];
                            dc.DrawLine(piece,
                                CellToScreen(a.X, a.Y),
                                CellToScreen(b.X, b.Y));
                        }
                    }
                }

                // Free ends get a small open dot so an unattached stub is
                // visible as unattached.
                DrawFreeEnd(dc, wire.Start, accent);
                DrawFreeEnd(dc, wire.End, accent);
            }
        }

        /// <summary>The wire's paint: the user's cosmetic colour (or
        /// the accent), shifted toward hot red under overload. Colour
        /// is display-only — the netlist never sees it.</summary>
        private Brush WireBrush(SchematicWire wire, Brush accent,
            WireThermalState state)
        {
            Color baseColor;
            if (wire.ColorArgb.HasValue)
            {
                int argb = wire.ColorArgb.Value;
                byte a = (byte)((argb >> 24) & 0xFF);
                if (a == 0) a = 255;
                baseColor = Color.FromArgb(a,
                    (byte)((argb >> 16) & 0xFF),
                    (byte)((argb >> 8) & 0xFF),
                    (byte)(argb & 0xFF));
            }
            else
            {
                var fromAccent = accent as SolidColorBrush;
                baseColor = fromAccent != null
                    ? fromAccent.Color : Colors.SteelBlue;
            }
            if (state == WireThermalState.Overload)
            {
                baseColor = Color.FromRgb(
                    (byte)(baseColor.R + (255 - baseColor.R) * 0.55),
                    (byte)(baseColor.G * 0.45),
                    (byte)(baseColor.B * 0.45));
            }
            var brush = new SolidColorBrush(baseColor);
            brush.Freeze();
            return brush;
        }

        /// <summary>A melted wire: the two halves stop short of the
        /// midpoint (a visible gap) and two red ticks mark the wound —
        /// the "cut in half" animation frame. The sheet keeps drawing;
        /// the open circuit lives in the netlist.</summary>
        private void DrawBrokenWire(DrawingContext dc, SchematicWire wire,
            Pen pen)
        {
            double total = 0.0;
            for (int j = 0; j + 1 < wire.Points.Count; j++)
            {
                double dx = wire.Points[j + 1].X - wire.Points[j].X;
                double dy = wire.Points[j + 1].Y - wire.Points[j].Y;
                total += Math.Sqrt(dx * dx + dy * dy);
            }
            double half = total / 2.0;
            const double gap = 0.7;
            double acc = 0.0;
            double woundX = 0.0, woundY = 0.0;
            bool woundSet = false;
            for (int j = 0; j + 1 < wire.Points.Count; j++)
            {
                GridPoint pa = wire.Points[j];
                GridPoint pb = wire.Points[j + 1];
                double dx = pb.X - pa.X;
                double dy = pb.Y - pa.Y;
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len > 0.0)
                {
                    double segStart = acc;
                    double segEnd = acc + len;
                    DrawBrokenPart(dc, pen, pa, dx, dy, len, segStart,
                        segEnd, segStart, Math.Min(segEnd, half - gap / 2.0));
                    DrawBrokenPart(dc, pen, pa, dx, dy, len, segStart,
                        segEnd, Math.Max(segStart, half + gap / 2.0), segEnd);
                    if (!woundSet && half >= segStart && half <= segEnd)
                    {
                        double f = (half - segStart) / len;
                        woundX = pa.X + dx * f;
                        woundY = pa.Y + dy * f;
                        woundSet = true;
                    }
                }
                acc += len;
            }
            if (woundSet)
            {
                Point c = CellToScreen(woundX, woundY);
                Point t1 = CellToScreen(woundX - 0.3, woundY - 0.3);
                Point t2 = CellToScreen(woundX + 0.3, woundY + 0.3);
                Point t3 = CellToScreen(woundX - 0.3, woundY + 0.3);
                Point t4 = CellToScreen(woundX + 0.3, woundY - 0.3);
                var tick = new Pen(Brushes.IndianRed, 1.4);
                tick.Freeze();
                dc.DrawLine(tick, t1, t2);
                dc.DrawLine(tick, t3, t4);
            }
        }

        private void DrawBrokenPart(DrawingContext dc, Pen pen,
            GridPoint pa, double dx, double dy, double len,
            double segStart, double segEnd, double from, double to)
        {
            if (len <= 0.0 || to <= from) return;
            if (from < segStart) from = segStart;
            if (to > segEnd) to = segEnd;
            if (to <= from) return;
            double f = (from - segStart) / len;
            double t = (to - segStart) / len;
            dc.DrawLine(pen,
                CellToScreen(pa.X + dx * f, pa.Y + dy * f),
                CellToScreen(pa.X + dx * t, pa.Y + dy * t));
        }

        private void DrawFreeEnd(DrawingContext dc, WireEndpoint end, Brush accent)
        {
            if (end == null || end.Attached) return;
            Point s = CellToScreen(end.X, end.Y);
            var pen = new Pen(accent, 1.4);
            pen.Freeze();
            dc.DrawEllipse(null, pen, s, 2.6, 2.6);
        }

        private void DrawJunctions(DrawingContext dc)
        {
            var counts = new Dictionary<GridPoint, int>();
            for (int i = 0; i < Sheet.Wires.Count; i++)
            {
                SchematicWire wire = Sheet.Wires[i];
                CountEnd(counts, wire.Start);
                CountEnd(counts, wire.End);
            }

            // T-taps force a dot: a PIN on a wire's body, or another
            // wire's FREE end on a wire's body, is a junction even
            // when that cell holds no endpoint (the netlist honours
            // the same law — the dot must not lie).
            var forced = new HashSet<GridPoint>();
            for (int i = 0; i < Sheet.Wires.Count; i++)
            {
                SchematicWire wire = Sheet.Wires[i];
                if (wire.Points == null || wire.Broken) continue;
                for (int j = 0; j + 1 < wire.Points.Count; j++)
                {
                    GridPoint a = wire.Points[j];
                    GridPoint b = wire.Points[j + 1];
                    for (int c = 0; c < Sheet.Components.Count; c++)
                    {
                        SchematicComponent comp = Sheet.Components[c];
                        LibraryPart part = PowerLabLibrary.Find(comp.PartId);
                        if (part == null || part.Pins == null) continue;
                        for (int q = 0; q < part.Pins.Length; q++)
                        {
                            double px, py;
                            if (comp.TryPinWorld(part, part.Pins[q].Id,
                                    out px, out py)
                                && PowerLabGeometry.PointOnSegment(px, py,
                                    a.X, a.Y, b.X, b.Y, 1e-9))
                            {
                                forced.Add(PowerLabGeometry.Snap(px, py));
                            }
                        }
                    }
                    for (int w = 0; w < Sheet.Wires.Count; w++)
                    {
                        if (w == i) continue;
                        SchematicWire other = Sheet.Wires[w];
                        CountFreeEndTap(forced, other.Start, a, b);
                        CountFreeEndTap(forced, other.End, a, b);
                    }
                }
            }

            Brush accent = AccentBrush();
            foreach (KeyValuePair<GridPoint, int> pair in counts)
            {
                if (pair.Value < 2 && !forced.Contains(pair.Key)) continue;
                Point s = CellToScreen(pair.Key.X, pair.Key.Y);
                dc.DrawEllipse(accent, null, s, 3.2, 3.2);
            }
            foreach (GridPoint cell in forced)
            {
                if (counts.ContainsKey(cell)) continue;
                Point s = CellToScreen(cell.X, cell.Y);
                dc.DrawEllipse(accent, null, s, 3.2, 3.2);
            }
        }

        private void CountFreeEndTap(HashSet<GridPoint> forced,
            WireEndpoint end, GridPoint a, GridPoint b)
        {
            if (end == null || end.Attached) return;
            double wx, wy;
            if (!Sheet.TryResolveEndpoint(end, out wx, out wy)) return;
            if (PowerLabGeometry.PointOnSegment(wx, wy,
                    a.X, a.Y, b.X, b.Y, 1e-9))
            {
                forced.Add(PowerLabGeometry.Snap(wx, wy));
            }
        }

        private void CountEnd(Dictionary<GridPoint, int> counts, WireEndpoint end)
        {
            if (end == null) return;
            double wx, wy;
            if (!Sheet.TryResolveEndpoint(end, out wx, out wy)) return;
            GridPoint cell = PowerLabGeometry.Snap(wx, wy);
            int current;
            counts.TryGetValue(cell, out current);
            counts[cell] = current + 1;
        }

        private void DrawComponent(DrawingContext dc, SchematicComponent comp,
            bool isSelected, bool isGhost, double opacity)
        {
            LibraryPart part = PowerLabLibrary.Find(comp.PartId);
            if (part == null)
            {
                // An unknown part is drawn as a crossed box, not skipped —
                // a missing catalog entry must be visible, not invisible.
                Point c = CellToScreen(comp.X, comp.Y);
                var bad = new Pen(Brushes.OrangeRed, 1.6);
                bad.Freeze();
                dc.DrawRectangle(null, bad, new Rect(c.X - 10, c.Y - 10, 20, 20));
                dc.DrawLine(bad, new Point(c.X - 10, c.Y - 10), new Point(c.X + 10, c.Y + 10));
                dc.DrawLine(bad, new Point(c.X + 10, c.Y - 10), new Point(c.X - 10, c.Y + 10));
                return;
            }

            Brush stroke = isSelected ? AccentBrush() : TextBrush();
            var pen = new Pen(stroke, isSelected ? 2.2 : 1.6);
            pen.Freeze();

            if (opacity < 1.0) dc.PushOpacity(opacity);
            try
            {
                if (part.Symbol != null)
                {
                    for (int i = 0; i < part.Symbol.Length; i++)
                        DrawPrimitive(dc, comp, part.Symbol[i], pen);
                }

                // Round-4: the LED's emission halo — the family's
                // colour breathing with DiodeLight (0 = dark, 1 =
                // rated current). The qualitative half of the LED
                // run: you can SEE which junction conducts.
                // Round-39F: enter while EITHER the live value or
                // the smoothed display value still glows, so the
                // halo decays to dark after the current stops.
                if (comp.IsDiode
                    && (comp.DiodeLight > 0.01
                        || comp.DiodeLightSmooth > 0.01)
                    && string.Equals(comp.DiodeKind, "led",
                        StringComparison.Ordinal))
                {
                    Point gc = CellToScreen(comp.X, comp.Y);
                    Color lc = LedColorOf(comp.DiodeColor);
                    // Round-40: the smoothing happens ONCE per UI
                    // tick in SimTickUi (τ = 30 ms, wall-honest) —
                    // the canvas only DRAWS the smoothed value, so
                    // the glow no longer depends on how often this
                    // control happens to repaint (mouse activity
                    // used to speed the EMA up — «کلیک که میکنم
                    // اوکیه»). Blink reads true to ~30 Hz; above
                    // that the duty average is a steady glow.
                    double lit = comp.DiodeLightSmooth;
                    if (lit > 1.0) lit = 1.0;
                    if (lit < 0.0) lit = 0.0;
                    comp.DiodeLightSmooth = lit;
                    var halo = new SolidColorBrush(Color.FromArgb(
                        (byte)((0.14 + 0.44 * lit) * 255.0),
                        lc.R, lc.G, lc.B));
                    var core = new SolidColorBrush(Color.FromArgb(
                        (byte)((0.30 + 0.62 * lit) * 255.0),
                        lc.R, lc.G, lc.B));
                    halo.Freeze();
                    core.Freeze();
                    dc.DrawEllipse(halo, null, gc, 17.0, 17.0);
                    dc.DrawEllipse(core, null, gc, 6.5, 6.5);
                }

                // Round-66: the lamp's filament glow — a warm
                // halo breathing with DiodeLightSmooth (the
                // engine writes DiodeLight =
                // (T^4-Tamb^4)/(Trated^4-Tamb^4); SimTickUi
                // smooths it for the canvas, the LED law).
                if (comp.IsLamp
                    && (comp.DiodeLight > 0.01
                        || comp.DiodeLightSmooth > 0.01))
                {
                    Point gc2 = CellToScreen(comp.X, comp.Y);
                    double lit2 = comp.DiodeLightSmooth;
                    if (lit2 > 1.0) lit2 = 1.0;
                    if (lit2 < 0.0) lit2 = 0.0;
                    var halo2 = new SolidColorBrush(Color.FromArgb(
                        (byte)((0.10 + 0.50 * lit2) * 255.0),
                        255, 176, 84));
                    var core2 = new SolidColorBrush(Color.FromArgb(
                        (byte)((0.25 + 0.70 * lit2) * 255.0),
                        255, 205, 120));
                    halo2.Freeze();
                    core2.Freeze();
                    dc.DrawEllipse(halo2, null, gc2, 16.0, 16.0);
                    dc.DrawEllipse(core2, null, gc2, 6.0, 6.0);
                }

                // Round-40: the variable part's LIVE value on the
                // sheet — it changes instantly while the slider or
                // a shortcut key moves it (the owner's «مقدارش هم
                // باید روی صفحه … لحظه تغییر بکنه»).
                if (isSelected && (comp.PartId == "potentiometer"
                    || comp.PartId == "cap-var"))
                {
                    string liveVal = comp.PartId == "cap-var"
                        ? PowerLabGeometry.FormatEngineering(
                            comp.CapVarValue, "F")
                        : PowerLabGeometry.FormatEngineering(
                            comp.ResVarValue, "\u03a9");
                    // MakeText wants a Brush (CS1503: LedColorOf
                    // hands back a Color) — use the canvas's own
                    // text brushes, accent while selected.
                    FormattedText vft = MakeText(liveVal, 11.0,
                        isSelected ? AccentBrush() : TextBrush());
                    Point vgc = CellToScreen(comp.X, comp.Y);
                    Point vat = new Point(
                        vgc.X - vft.Width * 0.5, vgc.Y + 17.0);
                    dc.DrawText(vft, vat);
                }

                // Pins: filled dots; the names appear once zoomed in or
                // while the part is selected (wiring needs the names).
                bool showNames = isSelected || _zoom >= 1.5;
                if (part.Pins != null)
                {
                    Brush accent = AccentBrush();
                    for (int i = 0; i < part.Pins.Length; i++)
                    {
                        PartPin pin = part.Pins[i];
                        double wx, wy;
                        if (!comp.TryPinWorld(part, pin.Id, out wx, out wy)) continue;
                        Point s = WorldToScreen(wx, wy);
                        dc.DrawEllipse(accent, null, s, 3.4, 3.4);
                        if (showNames && !string.IsNullOrEmpty(pin.Name))
                        {
                            FormattedText t = MakeText(pin.Name, 9.5, TextDimBrush());
                            dc.DrawText(t, new Point(s.X + 5, s.Y - t.Height - 1));
                        }
                    }
                }

                // Round-15 instruments: the V / A glyph inside the
                // dial plus the LIVE reading pill under the part —
                // upright at every rotation (same law as captions).
                if (comp.PartId == "voltmeter"
                    || comp.PartId == "ammeter")
                    DrawMeterReadout(dc, comp, isSelected);

                // Round-30: the switch wears its CONTACT on the
                // sheet — a live blade between the pins (green =
                // closed, lifted gray = open, red = welded), so
                // press, chatter and weld are visible right on
                // the symbol while the solve runs.
                if (comp.IsSwitch)
                    DrawSwitchContact(dc, comp, isSelected);

                // Round-22: a burned part must LOOK burned — a scorch
                // ring and an X over the body answer «چرا نسوخته» right
                // on the sheet, next to the LIVE temperature in its
                // Properties panel.
                if (comp.Burned)
                {
                    Pen scorch = new Pen(
                        FrozenBrush(0x2B, 0x0E, 0x0A), 2.4);
                    Pen xMark = new Pen(
                        FrozenBrush(0xD9, 0x30, 0x25), 2.0);
                    scorch.Freeze();
                    xMark.Freeze();
                    Point bc = CellToScreen(comp.X, comp.Y);
                    dc.DrawEllipse(null, scorch, bc, 17, 12);
                    dc.DrawLine(xMark,
                        new Point(bc.X - 7, bc.Y - 6),
                        new Point(bc.X + 7, bc.Y + 6));
                    dc.DrawLine(xMark,
                        new Point(bc.X + 7, bc.Y - 6),
                        new Point(bc.X - 7, bc.Y + 6));
                }
            }
            finally
            {
                if (opacity < 1.0) dc.Pop();
            }
        }

        /// <summary>The switch's live contact: a blade between the
        /// two pins — straight (closed), lifted off the far pin
        /// (open), red (welded shut). A bounce therefore reads as
        /// a flicker right on the symbol.</summary>
        private void DrawSwitchContact(DrawingContext dc,
            SchematicComponent comp, bool isSelected)
        {
            LibraryPart part = PowerLabLibrary.Find(comp.PartId);
            if (part == null || part.Pins == null || part.Pins.Length < 2)
                return;
            if (part.Pins.Length >= 3)
            {
                // Multi-throw (round-30e): the common's spokes to
                // both throws — the conducting one is green (red
                // when that throw is welded shut), the idle one is
                // faint gray; a transfer's chatter flickers live.
                double cx, cy, aax, aay, bbx, bby;
                if (!comp.TryPinWorld(part, part.Pins[0].Id,
                        out cx, out cy)
                    || !comp.TryPinWorld(part, part.Pins[1].Id,
                        out aax, out aay)
                    || !comp.TryPinWorld(part, part.Pins[2].Id,
                        out bbx, out bby))
                    return;
                Point cc = WorldToScreen(cx, cy);
                Point ta = WorldToScreen(aax, aay);
                Point tb = WorldToScreen(bbx, bby);
                var idle = new Pen(FrozenBrush(0x8A, 0x93, 0xA6),
                    isSelected ? 1.6 : 1.1);
                var live = new Pen(FrozenBrush(0x5F, 0xD3, 0x8D),
                    isSelected ? 3.0 : 2.2);
                var fused = new Pen(FrozenBrush(0xD9, 0x30, 0x25),
                    isSelected ? 3.0 : 2.2);
                idle.Freeze();
                live.Freeze();
                fused.Freeze();
                if (!comp.SwitchClosed) dc.DrawLine(idle, cc, ta);
                if (!comp.SwitchClosedB) dc.DrawLine(idle, cc, tb);
                if (comp.SwitchClosed)
                    dc.DrawLine(
                        comp.SwitchWelded && comp.SwitchWeldedSlot == 0
                            ? fused : live,
                        cc, ta);
                if (comp.SwitchClosedB)
                    dc.DrawLine(
                        comp.SwitchWelded && comp.SwitchWeldedSlot == 1
                            ? fused : live,
                        cc, tb);
                dc.DrawEllipse(FrozenBrush(0x5F, 0xD3, 0x8D), null,
                    cc, 2.6, 2.6);
                return;
            }
            double ax, ay, bx, by;
            if (!comp.TryPinWorld(part, part.Pins[0].Id, out ax, out ay))
                return;
            if (!comp.TryPinWorld(part, part.Pins[1].Id, out bx, out by))
                return;
            Point a = WorldToScreen(ax, ay);
            Point b = WorldToScreen(bx, by);
            SolidColorBrush state = comp.SwitchWelded
                ? FrozenBrush(0xD9, 0x30, 0x25)
                : comp.SwitchClosed
                    ? FrozenBrush(0x5F, 0xD3, 0x8D)
                    : FrozenBrush(0x8A, 0x93, 0xA6);
            var blade = new Pen(state, isSelected ? 3.0 : 2.2);
            blade.Freeze();
            if (comp.SwitchClosed)
            {
                dc.DrawLine(blade, a, b);
                return;
            }
            // Open: the blade pivots off A and lifts off B — the
            // classic gap, drawn perpendicular to the pin axis.
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1.0) return;
            double lift = Math.Min(9.0, len * 0.45);
            var tip = new Point(b.X - dy / len * lift,
                b.Y + dx / len * lift);
            dc.DrawLine(blade, a, tip);
            dc.DrawEllipse(state, null, a, 2.6, 2.6);
        }

        // The instrument palette (round-15): voltage reads green,
        // current reads amber, both sit on a near-black pill so the
        // number stays legible over grid and wires alike.
        private static readonly SolidColorBrush MeterVoltageBrush =
            FrozenBrush(0x5F, 0xD3, 0x8D);
        private static readonly SolidColorBrush MeterAmperBrush =
            FrozenBrush(0xFF, 0xB4, 0x54);
        private static readonly SolidColorBrush MeterPillBg =
            FrozenBrush(0x16, 0x18, 0x1D, 238);

        private static SolidColorBrush FrozenBrush(byte r, byte g, byte b,
            byte a = 255)
        {
            var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        /// <summary>The instrument face: dial letter + the live
        /// reading, auto-scaled by FormatEngineering (mV stays mV,
        /// µA stays µA — the smart unit law the owner asked for).</summary>
        private void DrawMeterReadout(DrawingContext dc,
            SchematicComponent comp, bool isSelected)
        {
            LibraryPart part = PowerLabLibrary.Find(comp.PartId);
            if (part == null) return;
            bool isVolt = comp.PartId == "voltmeter";
            Brush letter = isSelected ? AccentBrush() : TextBrush();

            Point center = CellToScreen(comp.X, comp.Y);
            double size = Math.Max(10.0, 1.8 * CellPixels * _zoom);
            FormattedText glyph = MakeText(isVolt ? "V" : "A", size, letter);
            dc.DrawText(glyph, new Point(center.X - glyph.Width / 2.0,
                center.Y - glyph.Height / 2.0));

            FormattedText text;
            Rect rect;
            if (!MeterPillLayout(comp,
                isVolt ? MeterVoltageBrush : MeterAmperBrush,
                out text, out rect)) return;
            var edge = new Pen(isVolt ? MeterVoltageBrush
                : MeterAmperBrush, 1.0);
            edge.Freeze();
            dc.DrawRoundedRectangle(MeterPillBg, edge, rect, 7.0, 7.0);
            dc.DrawText(text, new Point(rect.X + (rect.Width - text.Width) / 2.0,
                rect.Y + (rect.Height - text.Height) / 2.0));
        }

        private void DrawPrimitive(DrawingContext dc, SchematicComponent comp,
            SymbolPrimitive primitive, Pen pen)
        {
            switch (primitive.Kind)
            {
                case SymbolPrimitiveKind.Line:
                    dc.DrawLine(pen,
                        LocalToScreen(comp, primitive.X1, primitive.Y1),
                        LocalToScreen(comp, primitive.X2, primitive.Y2));
                    break;

                case SymbolPrimitiveKind.Rectangle:
                {
                    Point a = LocalToScreen(comp, primitive.X1, primitive.Y1);
                    Point b = LocalToScreen(comp, primitive.X2, primitive.Y2);
                    Rect rect = new Rect(new Point(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)),
                        new Point(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
                    dc.DrawRectangle(null, pen, rect);
                    break;
                }

                case SymbolPrimitiveKind.Circle:
                {
                    Point center = LocalToScreen(comp, primitive.X1, primitive.Y1);
                    double radius = primitive.X2 * CellPixels * _zoom;
                    dc.DrawEllipse(null, pen, center, radius, radius);
                    break;
                }

                case SymbolPrimitiveKind.Polyline:
                {
                    if (primitive.Points == null || primitive.Points.Length < 4) break;
                    Point previous = LocalToScreen(comp,
                        primitive.Points[0], primitive.Points[1]);
                    for (int j = 2; j + 1 < primitive.Points.Length; j += 2)
                    {
                        Point next = LocalToScreen(comp,
                            primitive.Points[j], primitive.Points[j + 1]);
                        dc.DrawLine(pen, previous, next);
                        previous = next;
                    }
                    break;
                }
            }
        }

        /// <summary>The LED family's emission hue (round-4) — the
        /// canvas halo and the panel's dot wear it; empty = green.</summary>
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

        private Point LocalToScreen(SchematicComponent comp, double lx, double ly)
        {
            double wx, wy;
            PowerLabGeometry.TransformLocal(lx, ly, comp.Rotation, comp.Mirrored,
                out wx, out wy);
            return WorldToScreen(comp.X + wx, comp.Y + wy);
        }

        /// <summary>The net label under the point — the same
        /// rectangle DrawLabels paints (round-17).</summary>
        public NetLabel LabelAt(Point p)
        {
            if (Sheet == null || Sheet.Labels == null) return null;
            for (int i = Sheet.Labels.Count - 1; i >= 0; i--)
            {
                NetLabel label = Sheet.Labels[i];
                FormattedText text = MakeText(label.Text, 11.5, AccentBrush());
                Point s = CellToScreen(label.X, label.Y);
                var rect = new Rect(s.X - text.Width / 2 - 3,
                    s.Y - text.Height - 6, text.Width + 6, text.Height + 8);
                double padR = ProbePadR(_zoom) + 4.0;
                var pad = new Rect(s.X - padR, s.Y - padR,
                    padR * 2.0, padR * 2.0);
                if (rect.Contains(p) || pad.Contains(p)) return label;
            }
            return null;
        }

        /// <summary>The label sitting exactly on a cell (round-18) —
        /// the wire tool's pad probe.</summary>
        public NetLabel LabelAtCell(GridPoint cell)
        {
            if (Sheet == null || Sheet.Labels == null) return null;
            for (int i = Sheet.Labels.Count - 1; i >= 0; i--)
            {
                NetLabel label = Sheet.Labels[i];
                if (label != null && label.X == cell.X
                    && label.Y == cell.Y)
                    return label;
            }
            return null;
        }

        /// <summary>The probe pad radius on screen (round-18) — the
        /// same number the hit test uses.</summary>
        private static double ProbePadR(double zoom)
        {
            return Math.Max(2.5, 2.5 * zoom);
        }

        // ---------------------------------------------------- round-19
        // Geometry helper: distance from P to segment AB, reporting
        // the closest point (qx,qy).
        private static double DistToSegment(double px, double py,
            double ax, double ay, double bx, double by,
            out double qx, out double qy)
        {
            double dx = bx - ax, dy = by - ay;
            double len2 = dx * dx + dy * dy;
            double s = 0.0;
            if (len2 > 1e-12)
            {
                s = ((px - ax) * dx + (py - ay) * dy) / len2;
                if (s < 0.0) s = 0.0;
                else if (s > 1.0) s = 1.0;
            }
            qx = ax + s * dx;
            qy = ay + s * dy;
            double ex = px - qx, ey = py - qy;
            return Math.Sqrt(ex * ex + ey * ey);
        }

        /// <summary>Magnetic stickiness for a dragged probe pad: if
        /// the pointer cell lies within 1.4 cells of any wire path,
        /// the pad snaps ONTO the path (nearest point). Otherwise the
        /// free cell stands — a probe placed in open space stays a
        /// free probe.</summary>
        private GridPoint SnapLabelToWire(GridPoint cell)
        {
            if (Sheet == null) return cell;
            double best = 1.4;
            double bx = cell.X, by = cell.Y;
            bool found = false;
            for (int w = 0; w < Sheet.Wires.Count; w++)
            {
                SchematicWire wire = Sheet.Wires[w];
                if (wire.Points == null) continue;
                for (int s = 0; s + 1 < wire.Points.Count; s++)
                {
                    double qx, qy;
                    double d = DistToSegment(cell.X, cell.Y,
                        wire.Points[s].X, wire.Points[s].Y,
                        wire.Points[s + 1].X, wire.Points[s + 1].Y,
                        out qx, out qy);
                    if (d < best)
                    {
                        best = d;
                        bx = qx;
                        by = qy;
                        found = true;
                    }
                }
            }
            if (!found) return cell;
            return new GridPoint((int)Math.Round(bx),
                (int)Math.Round(by));
        }

        /// <summary>At the first frame of a group drag: record every
        /// label that currently sits on a wire path, paired with that
        /// wire.</summary>
        private void SnapshotAttachedLabels()
        {
            _labelWireAtStart = null;
            if (Sheet == null) return;
            for (int i = 0; i < Sheet.Labels.Count; i++)
            {
                NetLabel lab = Sheet.Labels[i];
                for (int w = 0; w < Sheet.Wires.Count; w++)
                {
                    SchematicWire wire = Sheet.Wires[w];
                    if (wire.Points == null) continue;
                    bool on = false;
                    for (int s = 0; s + 1 < wire.Points.Count; s++)
                    {
                        double qx, qy;
                        double d = DistToSegment(lab.X, lab.Y,
                            wire.Points[s].X, wire.Points[s].Y,
                            wire.Points[s + 1].X, wire.Points[s + 1].Y,
                            out qx, out qy);
                        if (d <= 0.75) { on = true; break; }
                    }
                    if (on)
                    {
                        if (_labelWireAtStart == null)
                        {
                            _labelWireAtStart =
                                new Dictionary<string, string>(
                                    StringComparer.Ordinal);
                        }
                        _labelWireAtStart[lab.Id] = wire.Id;
                        break;
                    }
                }
            }
        }

        /// <summary>Every frame after the group moved: pull each
        /// recorded label back onto its wire's LIVE path — the pad
        /// rides the wire wherever the drag takes it.</summary>
        private void CarryAttachedLabels()
        {
            if (_labelWireAtStart == null || Sheet == null) return;
            foreach (KeyValuePair<string, string> pair
                in _labelWireAtStart)
            {
                NetLabel lab = null;
                for (int i = 0; i < Sheet.Labels.Count; i++)
                {
                    if (Sheet.Labels[i].Id == pair.Key)
                    {
                        lab = Sheet.Labels[i];
                        break;
                    }
                }
                if (lab == null) continue;
                SchematicWire wire = Sheet.FindWire(pair.Value);
                if (wire == null || wire.Points == null) continue;
                double bestD = double.MaxValue;
                int bx = lab.X, by = lab.Y;
                for (int s = 0; s + 1 < wire.Points.Count; s++)
                {
                    double qx, qy;
                    double d = DistToSegment(lab.X, lab.Y,
                        wire.Points[s].X, wire.Points[s].Y,
                        wire.Points[s + 1].X, wire.Points[s + 1].Y,
                        out qx, out qy);
                    if (d < bestD)
                    {
                        bestD = d;
                        bx = (int)Math.Round(qx);
                        by = (int)Math.Round(qy);
                    }
                }
                if (bx != lab.X || by != lab.Y)
                {
                    lab.X = bx;
                    lab.Y = by;
                }
            }
        }

        private void DrawLabels(DrawingContext dc)
        {
            if (Sheet.Labels == null) return;
            Brush accent = AccentBrush();
            for (int i = 0; i < Sheet.Labels.Count; i++)
            {
                NetLabel label = Sheet.Labels[i];
                FormattedText text = MakeText(label.Text, 11.5, accent);
                Point s = CellToScreen(label.X, label.Y);
                double padR = ProbePadR(_zoom);
                double stem = padR + Math.Max(4.0, 4.0 * _zoom);
                double rad = (label.Rotation % 360) * Math.PI / 180.0;
                double dx = Math.Cos(rad);
                double dy = Math.Sin(rad);
                if (label.Id == SelectedLabelId
                    || SelectedLabelIds.Contains(label.Id))
                {
                    dc.DrawEllipse(null, new Pen(accent, 1.5),
                        s, padR + 3.5, padR + 3.5);
                }
                // The probe IS a pad: a filled dot on its cell plus a
                // head stem pointing at Rotation (round-18).
                dc.DrawLine(new Pen(accent, Math.Max(1.0, _zoom)),
                    s, new Point(s.X + dx * stem, s.Y + dy * stem));
                dc.DrawEllipse(accent, null, s, padR, padR);
                Point textPos = label.Rotation == 270
                    ? new Point(s.X + stem + 3, s.Y - text.Height / 2)
                    : new Point(s.X - text.Width / 2,
                        s.Y - text.Height - 4);
                dc.DrawText(text, textPos);
            }
        }

        /// <summary>Designator above each part, value below — upright at
        /// every rotation (readability beats rotation purity; Altium does
        /// the same with its designator display mode).</summary>
        private void DrawCaptions(DrawingContext dc)
        {
            Brush dim = TextDimBrush();
            for (int i = 0; i < Sheet.Components.Count; i++)
            {
                SchematicComponent comp = Sheet.Components[i];
                LibraryPart part = PowerLabLibrary.Find(comp.PartId);
                if (part == null) continue;
                double minX, minY, maxX, maxY;
                SchematicSheet.GetWorldBounds(comp, part, out minX, out minY,
                    out maxX, out maxY);
                Point topLeft = WorldToScreen(minX, minY);
                Point bottomRight = WorldToScreen(maxX, maxY);

                // The designator is hideable per part (Properties) and
                // draggable on the sheet (round-13); accent while the
                // part is selected so the grab target reads clearly.
                FormattedText designator;
                Point designatorAt;
                if (comp.DesignatorVisible
                    && DesignatorLayout(comp,
                        IsSelected(comp.Id) ? AccentBrush() : TextBrush(),
                        out designator, out designatorAt))
                {
                    dc.DrawText(designator, designatorAt);
                }

                // Round-67: a named ground wears its net name under
                // the glyph (the glyph itself never changes) so
                // PGND/SGND isolation reads at a glance.
                string groundLabel = null;
                if (comp.IsGround)
                {
                    string gn = comp.GroundNameNormalized;
                    if (!string.Equals(gn, "GND",
                        StringComparison.OrdinalIgnoreCase))
                        groundLabel = gn;
                }
                if (groundLabel != null)
                {
                    FormattedText gt = MakeText(groundLabel, 10, dim);
                    double gx = (topLeft.X + bottomRight.X) / 2 - gt.Width / 2;
                    dc.DrawText(gt, new Point(gx, bottomRight.Y + 3));
                }
                else if (!string.IsNullOrEmpty(comp.Value)
                    && comp.PartId != "voltmeter"
                    && comp.PartId != "ammeter")
                {
                    FormattedText value = MakeText(comp.Value, 10, dim);
                    double vx = (topLeft.X + bottomRight.X) / 2 - value.Width / 2;
                    dc.DrawText(value, new Point(vx, bottomRight.Y + 3));
                }

                // R82.12: IC-class parts wear their PART NAME under the
                // value line (dim, smaller) — «U1» alone does not say
                // whether the chip is an LM317 or a UC3843. The short
                // name is the cleaned part id (family prefixes and
                // trailing bench suffixes stripped, upper-cased), so
                // "lm2596-5.0" reads "LM2596-5.0" and "uc3843-fly"
                // reads "UC3843".
                if (part != null && part.Pins != null
                    && part.Pins.Length >= 3 && !comp.IsGround
                    && comp.PartId != "voltmeter"
                    && comp.PartId != "ammeter")
                {
                    string shortName = IcShortName(part);
                    if (shortName.Length > 0)
                    {
                        FormattedText name = MakeText(shortName, 8.5, dim);
                        double nx = (topLeft.X + bottomRight.X) / 2
                            - name.Width / 2;
                        double ny = bottomRight.Y + 3 + 12;
                        if (!string.IsNullOrEmpty(comp.Value)
                            && comp.PartId != "voltmeter"
                            && comp.PartId != "ammeter") ny += 2;
                        dc.DrawText(name, new Point(nx, ny));
                    }
                }
            }
        }

        /// <summary>R82.12: the compact identity printed under IC-class
        /// parts — the library id with its family prefix and bench
        /// suffix cleaned, upper-cased, capped at 16 chars.</summary>
        private static string IcShortName(LibraryPart part)
        {
            string id = part.Id ?? "";
            for (;;)
            {
                int dash = id.IndexOf('-');
                if (dash < 0) break;
                string head = id.Substring(0, dash);
                if (head == "d" || head == "opamp" || head == "fuse"
                    || head == "tx" || head == "sw")
                {
                    id = id.Substring(dash + 1);
                    continue;
                }
                break;
            }
            if (id.Length > 16) id = id.Substring(0, 16);
            return id.ToUpperInvariant();
        }

        /// <summary>Where a part's designator text sits: centered above
        /// the part's bounds plus the part's dragged offset (cells).
        /// Drawing and hit-testing SHARE this so the grab target is
        /// exactly the painted glyphs. With the default offset (0,0)
        /// the position is byte-identical to the original layout.</summary>
        private bool DesignatorLayout(SchematicComponent comp, Brush brush,
            out FormattedText text, out Point topLeft)
        {
            text = null;
            topLeft = new Point(0, 0);
            if (comp == null || string.IsNullOrEmpty(comp.Designator))
                return false;
            LibraryPart part = PowerLabLibrary.Find(comp.PartId);
            if (part == null) return false;
            double minX, minY, maxX, maxY;
            SchematicSheet.GetWorldBounds(comp, part, out minX, out minY,
                out maxX, out maxY);
            text = MakeText(comp.Designator, 11, brush);
            if (text == null) return false;
            Point anchor = WorldToScreen(
                (minX + maxX) / 2.0 + comp.DesignatorDx,
                minY + comp.DesignatorDy);
            topLeft = new Point(anchor.X - text.Width / 2.0,
                anchor.Y - text.Height - 4.0);
            return true;
        }

        /// <summary>The part whose designator text contains the point
        /// (topmost paint order first), or null.</summary>
        private SchematicComponent DesignatorAt(Point p)
        {
            if (Sheet == null) return null;
            for (int i = Sheet.Components.Count - 1; i >= 0; i--)
            {
                SchematicComponent comp = Sheet.Components[i];
                if (comp == null || !comp.DesignatorVisible) continue;
                FormattedText text;
                Point at;
                if (!DesignatorLayout(comp, TextBrush(), out text, out at))
                    continue;
                var rect = new Rect(at, new Size(text.Width, text.Height));
                rect.Inflate(4.0, 4.0);
                if (rect.Contains(p)) return comp;
            }
            return null;
        }

        /// <summary>Where a meter's live reading pill sits: centred
        /// under the part plus the part's dragged offset (cells) —
        /// the SAME law as DesignatorLayout, so drawing and
        /// hit-testing agree to the pixel. Returns false for
        /// anything that is not a meter.</summary>
        private bool MeterPillLayout(SchematicComponent comp, Brush brush,
            out FormattedText text, out Rect rect)
        {
            text = null;
            rect = Rect.Empty;
            if (comp == null) return false;
            if (comp.PartId != "voltmeter" && comp.PartId != "ammeter")
                return false;
            LibraryPart part = PowerLabLibrary.Find(comp.PartId);
            if (part == null) return false;
            bool isVolt = comp.PartId == "voltmeter";
            string reading = PowerLabGeometry.FormatEngineering(
                comp.MeterReading, isVolt ? "V" : "A");
            text = MakeText(reading, 11.5, brush);
            if (text == null) return false;
            double minX, minY, maxX, maxY;
            SchematicSheet.GetWorldBounds(comp, part, out minX, out minY,
                out maxX, out maxY);
            Point anchor = WorldToScreen(
                (minX + maxX) / 2.0 + comp.MeterDx,
                maxY + comp.MeterDy);
            double pillW = text.Width + 18.0;
            double pillH = text.Height + 9.0;
            rect = new Rect(anchor.X - pillW / 2.0, anchor.Y + 4.0,
                pillW, pillH);
            return true;
        }

        /// <summary>The meter whose reading pill contains the point
        /// (topmost paint order first), or null.</summary>
        private SchematicComponent MeterAt(Point p)
        {
            if (Sheet == null) return null;
            for (int i = Sheet.Components.Count - 1; i >= 0; i--)
            {
                SchematicComponent comp = Sheet.Components[i];
                if (comp == null) continue;
                FormattedText text;
                Rect rect;
                if (!MeterPillLayout(comp, TextBrush(), out text, out rect))
                    continue;
                rect.Inflate(4.0, 4.0);
                if (rect.Contains(p)) return comp;
            }
            return null;
        }

        // ======================= floating source slider (round-18)

        /// <summary>The compact live slider drawn beside a variable
        /// source — horizontal under the part, vertical when the part
        /// is turned (the rotation the owner asked for).</summary>
        // Round-19: the value track grew (the owner: «زیر منبع
        // کوچیک نسبتا») and an AC (SINE) source gets a FREQUENCY
        // track right beside it — same grab, same live command.
        // Round-32 (the owner): the frequency track spans decades —
        // 0.1 Hz … 10 MHz on a LOG scale — so a 1592 Hz RC bench
        // sits INSIDE the range (the old linear 0.1…1000 Hz could
        // not reach it: the thumb pinned at max and the value
        // clamped back — "the frequency didn't apply until I
        // re-selected the option").
        private const double SliderFreqMin = 0.1;
        private const double SliderFreqMax = 10e6;

        private static double FreqToFrac(double f)
        {
            if (!(f > SliderFreqMin)) return 0.0;
            double frac = Math.Log10(f / SliderFreqMin)
                / Math.Log10(SliderFreqMax / SliderFreqMin);
            if (frac < 0.0) return 0.0;
            if (frac > 1.0) return 1.0;
            return frac;
        }

        private static double FracToFreq(double frac)
        {
            if (frac < 0.0) frac = 0.0;
            if (frac > 1.0) frac = 1.0;
            return SliderFreqMin
                * Math.Pow(SliderFreqMax / SliderFreqMin, frac);
        }

        private static bool SourceSliderHasFreq(SchematicComponent comp)
        {
            if (comp == null || !comp.SourceVariable) return false;
            // Round-32 (the owner): the frequency track exists for
            // EVERY waveform — square, triangle, pulse, saw… — not
            // just SINE ("اگه رو اسکوئر بذارم دیگه اون اسلایدری
            // که روی صفحه است نمیاد"). A plain DC value is a
            // number (optionally signed); every wave kind starts
            // with its name (SINE, SQUARE, TRIANGLE…).
            string v = (comp.Value ?? "").Trim();
            if (v.Length == 0) return false;
            char c = v[0];
            return !(char.IsDigit(c) || c == '-' || c == '+'
                || c == '.');
        }

        private bool SourceSliderLayout(SchematicComponent comp,
            out Rect track, out Rect freqTrack, out double frac,
            out double freqFrac)
        {
            track = Rect.Empty;
            freqTrack = Rect.Empty;
            frac = 0.0;
            freqFrac = 0.0;
            if (comp == null) return false;
            if (comp.PartId != "vsource" && comp.PartId != "isource")
                return false;
            if (!comp.SourceVariable) return false;
            LibraryPart part = PowerLabLibrary.Find(comp.PartId);
            if (part == null) return false;
            double minX, minY, maxX, maxY;
            SchematicSheet.GetWorldBounds(comp, part,
                out minX, out minY, out maxX, out maxY);
            Point a = CellToScreen(minX, minY);
            Point b = CellToScreen(maxX, maxY);
            double span = comp.SourceVarMax - comp.SourceVarMin;
            frac = span > 0
                ? (comp.SourceVarValue - comp.SourceVarMin) / span : 0.0;
            if (frac < 0.0) frac = 0.0;
            if (frac > 1.0) frac = 1.0;
            freqFrac = FreqToFrac(comp.SourceVarFreqHz);
            bool vertical = comp.Rotation == 90 || comp.Rotation == 270;
            double body = vertical ? Math.Abs(b.Y - a.Y) : Math.Abs(b.X - a.X);
            // Bigger grips: horizontal 84–150 px; vertical (beside the
            // source) 96–160 px TALL — the owner asked for the
            // beside-source slider to stand taller.
            double len = vertical
                ? Math.Max(96.0, Math.Min(160.0, body * 0.9 + 20.0))
                : Math.Max(84.0, Math.Min(150.0, body * 0.9 + 20.0));
            double thick = vertical ? 14.0 : 13.0;
            bool hasFreq = SourceSliderHasFreq(comp);
            if (!vertical)
            {
                double cx = (a.X + b.X) / 2.0;
                track = new Rect(cx - len / 2.0, b.Y + 8.0, len, thick);
                if (hasFreq)
                {
                    freqTrack = new Rect(cx - len / 2.0,
                        track.Bottom + 5.0, len, thick);
                }
            }
            else
            {
                double cy = (a.Y + b.Y) / 2.0;
                track = new Rect(b.X + 8.0, cy - len / 2.0, thick, len);
                if (hasFreq)
                {
                    freqTrack = new Rect(track.Right + 5.0,
                        cy - len / 2.0, thick, len);
                }
            }
            return true;
        }

        /// <summary>The variable source whose slider (value OR
        /// frequency) contains the point, topmost paint order first.
        /// onFreq reports WHICH track grabbed.</summary>
        private SchematicComponent SourceSliderAt(Point p, out bool onFreq)
        {
            onFreq = false;
            if (Sheet == null) return null;
            for (int i = Sheet.Components.Count - 1; i >= 0; i--)
            {
                SchematicComponent comp = Sheet.Components[i];
                Rect track, freqTrack;
                double frac, freqFrac;
                if (!SourceSliderLayout(comp, out track, out freqTrack,
                    out frac, out freqFrac))
                {
                    continue;
                }
                Rect hit = track;
                hit.Inflate(5.0, 5.0);
                if (hit.Contains(p)) return comp;
                if (!freqTrack.IsEmpty)
                {
                    Rect hitF = freqTrack;
                    hitF.Inflate(5.0, 5.0);
                    if (hitF.Contains(p))
                    {
                        onFreq = true;
                        return comp;
                    }
                }
            }
            return null;
        }

        /// <summary>Map the point onto the grabbed track's 0..1 range
        /// and command the source LIVE (a drag out of auto takes over
        /// as manual — the owner grabbed the wheel).</summary>
        private void ApplySourceSliderDrag(SchematicComponent comp,
            Point p, bool onFreq)
        {
            Rect track, freqTrack;
            double f0, f1;
            if (!SourceSliderLayout(comp, out track, out freqTrack,
                out f0, out f1)) return;
            Rect active = onFreq && !freqTrack.IsEmpty ? freqTrack : track;
            double frac;
            if (active.Height > active.Width)
            {
                frac = (p.Y - (active.Y + 4.0))
                    / Math.Max(1.0, active.Height - 8.0);
            }
            else
            {
                frac = (p.X - (active.X + 4.0))
                    / Math.Max(1.0, active.Width - 8.0);
            }
            if (frac < 0.0) frac = 0.0;
            if (frac > 1.0) frac = 1.0;
            if (onFreq && !freqTrack.IsEmpty)
            {
                comp.SourceVarFreqHz = FracToFreq(frac);
            }
            else
            {
                double span = comp.SourceVarMax - comp.SourceVarMin;
                comp.SourceVarValue = comp.SourceVarMin + frac * span;
                if (comp.SourceVarAuto) comp.SourceVarAuto = false;
            }
        }

        private void DrawSourceSliders(DrawingContext dc)
        {
            if (Sheet == null || Sheet.Components == null) return;
            Brush accent = AccentBrush();
            for (int i = 0; i < Sheet.Components.Count; i++)
            {
                SchematicComponent comp = Sheet.Components[i];
                Rect track, freqTrack;
                double frac, freqFrac;
                if (!SourceSliderLayout(comp, out track, out freqTrack,
                    out frac, out freqFrac))
                {
                    continue;
                }
                string unit = comp.PartId == "isource" ? "A" : "V";
                DrawSourceSliderTrack(dc, track, frac, accent,
                    PowerLabGeometry.FormatEngineering(
                        comp.SourceVarValue, unit));
                if (!freqTrack.IsEmpty)
                {
                    DrawSourceSliderTrack(dc, freqTrack, freqFrac, accent,
                        PowerLabGeometry.FormatEngineering(
                            comp.SourceVarFreqHz, "Hz"));
                }
            }
        }

        private void DrawSourceSliderTrack(DrawingContext dc,
            Rect track, double frac, Brush accent, string label)
        {
            bool vertical = track.Height > track.Width;
            Rect fill = vertical
                ? new Rect(track.X, track.Y,
                    track.Width, track.Height * frac)
                : new Rect(track.X, track.Y,
                    track.Width * frac, track.Height);
            dc.PushOpacity(0.35);
            dc.DrawRectangle(accent, null, fill);
            dc.Pop();
            dc.DrawRoundedRectangle(MeterPillBg,
                new Pen(accent, 1.0), track, 5.0, 5.0);
            Point knob = vertical
                ? new Point(track.X + track.Width / 2.0,
                    track.Y + 4.0 + (track.Height - 8.0) * frac)
                : new Point(track.X + 4.0 + (track.Width - 8.0) * frac,
                    track.Y + track.Height / 2.0);
            dc.DrawEllipse(accent, null, knob, 4.5, 4.5);
            FormattedText val = MakeText(label, 9.5, accent);
            Point tp = vertical
                ? new Point(track.X, track.Bottom + 2.0)
                : new Point(track.Right + 5.0, track.Y - 1.0);
            dc.DrawText(val, tp);
        }

        private void DrawWirePreview(DrawingContext dc)
        {
            if (Tool != SchematicTool.Wire || !_hoverKnown
                || Sheet == null)
                return;
            if (WireStartComponentId == null && !WireStartCell.HasValue)
                return;

            // The preview IS the future wire: start -> user corners ->
            // cursor, every leg angle-legal (Route45Chain — the same
            // flatten the committed wire stores in Points). The start
            // is a pin (component route) or a JUNCTION CELL (a free
            // end / wire body — the pad-like start, round-9).
            GridPoint startCell;
            if (WireStartComponentId != null)
            {
                SchematicComponent startComp =
                    Sheet.FindComponent(WireStartComponentId);
                if (startComp == null) return;
                LibraryPart part = PowerLabLibrary.Find(startComp.PartId);
                if (part == null) return;
                double wx, wy;
                if (!startComp.TryPinWorld(part, WireStartPinId,
                        out wx, out wy)) return;
                startCell = PowerLabGeometry.Snap(wx, wy);
            }
            else
            {
                startCell = WireStartCell.Value;
            }

            // The electrical grid pulls the cursor end to its hot spot
            // (Altium's red cross; ours is orange-red) before the click
            // lands — the same snap the corner click performs.
            GridPoint hoverCell = Sheet.SnapCellToElectrical(_hoverCell,
                null);
            var anchors = new List<GridPoint>();
            anchors.Add(startCell);
            for (int i = 0; i < WireCorners.Count; i++)
                anchors.Add(WireCorners[i]);
            anchors.Add(hoverCell);
            List<GridPoint> path = Sheet.RoutePreviewChain(anchors,
                WireStartComponentId, null);

            var pen = new Pen(AccentBrush(), 1.6);
            pen.DashStyle = DashStyles.Dash;
            pen.Freeze();
            for (int i = 0; i + 1 < path.Count; i++)
            {
                dc.DrawLine(pen,
                    CellToScreen(path[i].X, path[i].Y),
                    CellToScreen(path[i + 1].X, path[i + 1].Y));
            }

            // Each corner click leaves a hollow dot: the shape reads as
            // chosen, not guessed.
            var cornerPen = new Pen(AccentBrush(), 1.4);
            cornerPen.Freeze();
            for (int i = 0; i < WireCorners.Count; i++)
            {
                dc.DrawEllipse(null, cornerPen,
                    CellToScreen(WireCorners[i].X, WireCorners[i].Y),
                    3.5, 3.5);
            }

            Point from = CellToScreen(path[0].X, path[0].Y);
            dc.DrawEllipse(null, pen, from, 6, 6);

            // The hot-spot cross: where the next click will LAND.
            if (hoverCell.X != _hoverCell.X || hoverCell.Y != _hoverCell.Y)
            {
                Point hp = CellToScreen(hoverCell.X, hoverCell.Y);
                var hot = new Pen(Brushes.OrangeRed, 2.0);
                hot.Freeze();
                dc.DrawLine(hot, new Point(hp.X - 6, hp.Y),
                    new Point(hp.X + 6, hp.Y));
                dc.DrawLine(hot, new Point(hp.X, hp.Y - 6),
                    new Point(hp.X, hp.Y + 6));
            }
        }

        private void DrawPlacementGhost(DrawingContext dc)
        {
            if (Tool != SchematicTool.Place || PendingPartId == null
                || !_hoverKnown || Sheet == null)
                return;
            LibraryPart part = PowerLabLibrary.Find(PendingPartId);
            if (part == null) return;
            var ghost = new SchematicComponent
            {
                Id = "__ghost__",
                Designator = part.Designator,
                PartId = part.Id,
                Value = part.DefaultValue,
                X = _hoverCell.X,
                Y = _hoverCell.Y,
                Rotation = PendingRotation,
                Mirrored = false
            };
            DrawComponent(dc, ghost, false, true, 0.45);
        }

        // ---------------------------------------------------- mouse

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Focus();
            Point p = e.GetPosition(this);
            _isLeftDown = true;

            if (_spaceDown)
            {
                StartPan(p);
                CaptureMouse();
                e.Handled = true;
                return;
            }

            if (Sheet == null) return;
            _dragStartScreen = p;

            if (Tool == SchematicTool.Place)
            {
                // Placement never depends on hit-testing: the snapped cell
                // under the cursor is where the part goes.
                if (EmptyActivated != null) EmptyActivated(ScreenToCell(p));
                e.Handled = true;
                return;
            }

            if (Tool == SchematicTool.Probe)
            {
                // Probe placement never depends on hit-testing: the
                // snapped cell under the cursor is the label's spot
                // (on a pin or a wire it attaches to that net).
                GridPoint cell = ScreenToCell(p);
                if (LabelAddRequested != null)
                    LabelAddRequested(cell.X, cell.Y);
                e.Handled = true;
                return;
            }

            // Drawing tools take the whole sheet: a click never selects
            // a part hiding under the stroke.
            if (Tool == SchematicTool.Line || Tool == SchematicTool.Rectangle)
            {
                GridPoint cell = ScreenToCell(p);
                if (Tool == SchematicTool.Line)
                {
                    // Altium's line IS a polyline: every click adds a
                    // vertex, a double-click completes it, and the
                    // escape/right-click gesture finishes it too
                    // (FinishPendingLine). Two-point lines still work
                    // — double-click right away.
                    if (_markupVertices == null)
                    {
                        _markupVertices = new List<GridPoint> { cell };
                        _markupPendingStart = true;
                    }
                    else if (cell != _markupVertices[
                        _markupVertices.Count - 1])
                    {
                        _markupVertices.Add(cell);
                    }
                    if (e.ClickCount >= 2 && _markupVertices.Count >= 2)
                        FinishPendingLine();
                }
                else if (!_markupPendingStart)
                {
                    _markupPendingStart = true;
                    _markupStartCell = cell;
                }
                else if (cell != _markupStartCell)
                {
                    if (MarkupAddRequested != null)
                    {
                        MarkupAddRequested(SheetMarkupKind.Rectangle,
                            _markupStartCell.X, _markupStartCell.Y,
                            cell.X, cell.Y, MarkupDashed, null);
                    }
                    _markupPendingStart = false;
                }
                Refresh();
                e.Handled = true;
                return;
            }

            if (Tool == SchematicTool.Text)
            {
                GridPoint cell = ScreenToCell(p);
                if (MarkupAddRequested != null)
                {
                    MarkupAddRequested(SheetMarkupKind.Text,
                        cell.X, cell.Y, cell.X + 3, cell.Y + 1, false,
                        null);
                }
                Refresh();
                e.Handled = true;
                return;
            }

            double wx, wy;
            ScreenToWorld(p, out wx, out wy);

            SchematicComponent pinComp;
            PartPin pin;
            if (Sheet.TryFindPin(wx, wy, ToleranceCells, out pinComp, out pin))
            {
                if (Tool == SchematicTool.Wire)
                {
                    // The SECOND click of a double-click on a pin used
                    // to cancel the wire the first click started.
                    if (e.ClickCount >= 2)
                    {
                        e.Handled = true;
                        return;
                    }
                    if (PinActivated != null) PinActivated(pinComp.Id, pin.Id);
                }
                else
                {
                    // Clicking a member of the current group keeps the
                    // WHOLE group (components + wires + graphics travel
                    // together); a stranger starts a fresh selection.
                    if (!IsSelected(pinComp.Id)) FreshComponentSelection(pinComp.Id);
                    BeginGroupDrag();
                    if (ComponentSelected != null) ComponentSelected(pinComp);
                    Refresh();
                }
                e.Handled = true;
                return;
            }

            // Net labels win over the component underneath — their
            // text sits above the part (round-17).
            if (Tool == SchematicTool.Select)
            {
                NetLabel lab = LabelAt(p);
                if (lab != null)
                {
                    FreshLabelSelection(lab.Id);
                    if (LabelSelected != null) LabelSelected(lab.Id);
                    CaptureMouse();
                    _dragLabelId = lab.Id;
                    _dragLabelRaised = false;
                    Refresh();
                    e.Handled = true;
                    return;
                }
            }

            if (Tool == SchematicTool.Wire)
            {
                // Round-9 after the Altium research: a terminal FREE
                // END is a PAD-like hot spot — click it to START there
                // (idle) or to FINISH there (routing); the window
                // decides, and both ways share the same cell key so
                // the nets join. Any other spot on a wire body ends the
                // wire ON it (the round-8 T-tap); empty cells add
                // corners (double-click ends in free space). The second
                // click of a double-click never re-acts — click1 did.
                int tapLeg;
                SchematicWire tap = Sheet.FindWireSegmentAt(wx, wy,
                    WireToleranceCells, out tapLeg);
                if (tap != null)
                {
                    if (e.ClickCount >= 2)
                    {
                        e.Handled = true;
                        return;
                    }
                    GridPoint? endCell = NearFreeEndCell(tap, p);
                    if (endCell.HasValue)
                    {
                        if (WireEndActivated != null)
                            WireEndActivated(endCell.Value);
                    }
                    else if (WireFinishRequested != null)
                    {
                        WireFinishRequested(CellOnWireNear(tap, wx, wy));
                    }
                }
                else
                {
                    GridPoint pc = ScreenToCell(p);
                    NetLabel probe = LabelAtCell(pc);
                    if (probe != null)
                    {
                        // Round-18: a probe IS a pad for the wire
                        // tool — click to START here or FINISH here;
                        // the shared cell key joins the net.
                        if (WireEndActivated != null)
                            WireEndActivated(pc);
                    }
                    else if (e.ClickCount >= 2)
                    {
                        if (WireFinishRequested != null)
                            WireFinishRequested(pc);
                    }
                    else if (EmptyActivated != null)
                    {
                        EmptyActivated(pc);
                    }
                }
                e.Handled = true;
                return;
            }

            // The designator TEXT is its own grab target (round-13):
            // clicking it selects the part and drags just the text —
            // free and unsnapped, so R1/C1 can be tucked out of the
            // way. Electrical pins still win the pixel (pin hit ran
            // above); wires win over text (electrical first).
            if (Tool == SchematicTool.Select)
            {
                SchematicComponent desComp = DesignatorAt(p);
                if (desComp != null)
                {
                    if (!IsSelected(desComp.Id))
                        FreshComponentSelection(desComp.Id);
                    _dragDesignatorId = desComp.Id;
                    _dragDesignatorRaised = false;
                    _dragDesignatorOx = desComp.DesignatorDx;
                    _dragDesignatorOy = desComp.DesignatorDy;
                    _dragDesignatorStartWorldX = wx;
                    _dragDesignatorStartWorldY = wy;
                    if (ComponentSelected != null) ComponentSelected(desComp);
                    CaptureMouse();
                    Refresh();
                    e.Handled = true;
                    return;
                }
            }

            // The meter's LIVE READING pill is its own grab target
            // (round-16) — same law as the designator text: select
            // the part, then drag just the pill, free and unsnapped.
            if (Tool == SchematicTool.Select)
            {
                SchematicComponent metComp = MeterAt(p);
                if (metComp != null)
                {
                    if (!IsSelected(metComp.Id))
                        FreshComponentSelection(metComp.Id);
                    _dragMeterId = metComp.Id;
                    _dragMeterRaised = false;
                    _dragMeterOx = metComp.MeterDx;
                    _dragMeterOy = metComp.MeterDy;
                    _dragMeterStartWorldX = wx;
                    _dragMeterStartWorldY = wy;
                    if (ComponentSelected != null) ComponentSelected(metComp);
                    CaptureMouse();
                    Refresh();
                    e.Handled = true;
                    return;
                }
            }

            // The floating source slider is its own grab target
            // (round-18) — drag it to command the source live.
            if (Tool == SchematicTool.Select)
            {
                bool sldFreq;
                SchematicComponent sldComp = SourceSliderAt(p, out sldFreq);
                if (sldComp != null)
                {
                    if (!IsSelected(sldComp.Id))
                        FreshComponentSelection(sldComp.Id);
                    _dragSliderId = sldComp.Id;
                    _dragSliderFreq = sldFreq;
                    if (SliderDragStarted != null)
                        SliderDragStarted(sldComp);
                    ApplySourceSliderDrag(sldComp, p, sldFreq);
                    CaptureMouse();
                    Refresh();
                    e.Handled = true;
                    return;
                }
            }

            SchematicComponent comp = Sheet.FindComponentAt(wx, wy, ToleranceCells);
            if (comp != null)
            {
                if (!IsSelected(comp.Id)) FreshComponentSelection(comp.Id);
                BeginGroupDrag();
                if (ComponentSelected != null) ComponentSelected(comp);
                // Round-30: a switch press is an EVENT, not a
                // drag — the window toggles/holds the contact on
                // down, and the release closes a momentary. The
                // group drag above is untouched (moving a held
                // switch still works while the button is down).
                if (comp.IsSwitch)
                {
                    _pressedSwitch = comp;
                    if (ComponentPressed != null) ComponentPressed(comp);
                }
                Refresh();
                e.Handled = true;
                return;
            }

            int hitLeg;
            SchematicWire wire = Sheet.FindWireSegmentAt(wx, wy,
                WireToleranceCells, out hitLeg);
            if (wire != null)
            {
                if (!IsWireSelected(wire.Id)) FreshWireSelection(wire.Id);
                SelectedWireId = wire.Id;
                _selectedWireLeg = hitLeg;
                if (e.ClickCount == 2)
                {
                    // Double-click is READ-ONLY on a wire (the owner's
                    // round-7 rule): it must NEVER mutate the shape —
                    // the properties panel follows the selection that
                    // click1 already made. The straighten gesture now
                    // lives in Tools > Straighten piece. Any armed leg
                    // drag is dropped so a stale grab cannot apply to
                    // the newly shown state.
                    _isWireDragging = false;
                    _wireDragId = null;
                    _wireDragLeg = -1;
                    _selectedWireLeg = -1;
                    if (IsMouseCaptured) ReleaseMouseCapture();
                    if (WireSelected != null) WireSelected(wire.Id);
                    Refresh();
                    e.Handled = true;
                    return;
                }
                BeginWireDrag(wire, p, hitLeg);
                if (WireSelected != null) WireSelected(wire.Id);
                Refresh();
                e.Handled = true;
                return;
            }

            // Lines / rectangles / text notes sit above the wiring for
            // picking (electrical first, decoration second).
            SheetMarkup shape = Sheet.FindShapeAt(wx, wy, ToleranceCells);
            if (shape != null)
            {
                if (!IsMarkupSelected(shape.Id)) FreshMarkupSelection(shape.Id);
                BeginGroupDrag();
                if (MarkupSelected != null) MarkupSelected(shape.Id);
                Refresh();
                e.Handled = true;
                return;
            }

            // Left-drag on empty sheet = PAN the view (the owner's
            // gesture). A plain click — no movement — clears the
            // selection on button-up instead (see OnMouseLeftButtonUp);
            // the marquee lives on the RIGHT button now.
            StartPan(p);
            CaptureMouse();
            e.Handled = true;
        }

        private void BeginGroupDrag()
        {
            _isDragging = true;
            _dragRaised = false;
            // The group = every selected KIND: components, wires and
            // graphics travel together — a marquee selection is ONE
            // selection, not three.
            _dragComponentId = SelectedIds.Count > 0 ? SelectedIds[0] : null;
            _dragIds = new List<string>(SelectedIds);
            _dragWireIds = new List<string>(SelectedWireIds);
            _dragMarkupIds = new List<string>(SelectedMarkupIds);
            _dragOrigins = new Dictionary<string, GridPoint>(StringComparer.Ordinal);
            for (int i = 0; i < _dragIds.Count; i++)
            {
                SchematicComponent member = Sheet.FindComponent(_dragIds[i]);
                if (member != null)
                    _dragOrigins[_dragIds[i]] = new GridPoint(member.X, member.Y);
            }
            _dragShapeDX = 0;
            _dragShapeDY = 0;
            CaptureMouse();
        }

        /// <summary>The wire's anchor cells in order — start, corners,
        /// end — the vertices the Altium editing model moves.</summary>
        private List<GridPoint> WireAnchorCells(SchematicWire wire)
        {
            double sx, sy;
            if (wire.Start == null
                || !Sheet.TryResolveEndpoint(wire.Start, out sx, out sy))
                return null;
            var cells = new List<GridPoint>();
            cells.Add(PowerLabGeometry.Snap(sx, sy));
            if (wire.Corners != null)
            {
                for (int i = 0; i < wire.Corners.Count; i++)
                    cells.Add(wire.Corners[i]);
            }
            double ex, ey;
            if (wire.End == null
                || !Sheet.TryResolveEndpoint(wire.End, out ex, out ey))
                return null;
            cells.Add(PowerLabGeometry.Snap(ex, ey));
            return cells;
        }

        /// <summary>Within the grab radius of a terminal FREE end?
        /// Returns that end's cell — the pad-like hot spot (round-9).</summary>
        private GridPoint? NearFreeEndCell(SchematicWire wire, Point screen)
        {
            GridPoint? best = null;
            double bestD = VertexGrabPx * VertexGrabPx;
            if (wire.Start != null && !wire.Start.Attached)
            {
                double sx, sy;
                if (Sheet.TryResolveEndpoint(wire.Start, out sx, out sy))
                {
                    GridPoint c = PowerLabGeometry.Snap(sx, sy);
                    Point sp = CellToScreen(c.X, c.Y);
                    double dx = sp.X - screen.X;
                    double dy = sp.Y - screen.Y;
                    double d = dx * dx + dy * dy;
                    if (d <= bestD)
                    {
                        bestD = d;
                        best = c;
                    }
                }
            }
            if (wire.End != null && !wire.End.Attached)
            {
                double ex, ey;
                if (Sheet.TryResolveEndpoint(wire.End, out ex, out ey))
                {
                    GridPoint c = PowerLabGeometry.Snap(ex, ey);
                    Point sp = CellToScreen(c.X, c.Y);
                    double dx = sp.X - screen.X;
                    double dy = sp.Y - screen.Y;
                    double d = dx * dx + dy * dy;
                    if (d <= bestD)
                    {
                        bestD = d;
                        best = c;
                    }
                }
            }
            return best;
        }

        /// <summary>The on-path cell nearest the click: the finish
        /// cell for a tap onto a wire — always a cell the wire actually
        /// occupies (the rounded click cell can fall off a diagonal),
        /// so the netlist's T-tap union sees it exactly.</summary>
        private static GridPoint CellOnWireNear(SchematicWire wire,
            double wx, double wy)
        {
            GridPoint snapped = PowerLabGeometry.Snap(wx, wy);
            if (wire.Points != null && wire.Points.Count > 0)
            {
                for (int j = 0; j + 1 < wire.Points.Count; j++)
                {
                    GridPoint a = wire.Points[j];
                    GridPoint b = wire.Points[j + 1];
                    if (PowerLabGeometry.PointOnSegment(snapped.X,
                            snapped.Y, a.X, a.Y, b.X, b.Y, 1e-9))
                    {
                        return snapped;
                    }
                }
                GridPoint best = wire.Points[0];
                double bestD = double.MaxValue;
                for (int j = 0; j < wire.Points.Count; j++)
                {
                    double dx = wire.Points[j].X - wx;
                    double dy = wire.Points[j].Y - wy;
                    double d = dx * dx + dy * dy;
                    if (d < bestD)
                    {
                        bestD = d;
                        best = wire.Points[j];
                    }
                }
                return best;
            }
            return snapped;
        }

        /// <summary>Tools > Straighten piece: drop the corners that
        /// bound the grabbed leg (leg 0 when none is grabbed) — the
        /// straighten gesture lives here now, never on double-click.</summary>
        public void StraightenSelectedPiece()
        {
            if (string.IsNullOrEmpty(SelectedWireId)) return;
            int leg = _selectedWireLeg >= 0 ? _selectedWireLeg : 0;
            if (WireStraightenRequested != null)
                WireStraightenRequested(SelectedWireId, leg);
        }

        private void BeginWireDrag(SchematicWire wire, Point screen, int leg)
        {
            _isWireDragging = true;
            _wireDragRaised = false;
            _wireDragId = wire.Id;
            _wireDragLeg = leg;
            _wireDragStartScreen = screen;
            _wireDragLastDX = 0;
            _wireDragLastDY = 0;
            // Altium's vertex grab (round-9): a press within the grab
            // radius of an anchor of the hit leg moves ONLY that
            // vertex — its two segments re-angle, nothing else moves.
            // Anywhere else on the leg = segment slide (both bounding
            // anchors move, neighbours stretch) — the classic model.
            _wireDragVertex = -1;
            List<GridPoint> anchors = WireAnchorCells(wire);
            if (anchors != null && leg >= 0 && leg + 1 < anchors.Count)
            {
                double r2 = VertexGrabPx * VertexGrabPx;
                Point a0 = CellToScreen(anchors[leg].X, anchors[leg].Y);
                Point a1 = CellToScreen(anchors[leg + 1].X,
                    anchors[leg + 1].Y);
                double d0 = (a0.X - screen.X) * (a0.X - screen.X)
                    + (a0.Y - screen.Y) * (a0.Y - screen.Y);
                double d1 = (a1.X - screen.X) * (a1.X - screen.X)
                    + (a1.Y - screen.Y) * (a1.Y - screen.Y);
                if (d0 <= r2 || d1 <= r2)
                {
                    _wireDragVertex = d0 <= d1 ? leg : leg + 1;
                }
            }
            CaptureMouse();
        }


        private void StartPan(Point screen)
        {
            _isPanning = true;
            // A Space held long enough to drag is a pan, not a rotate.
            _spaceRotatePending = false;
            _panAnchorScreen = screen;
            _panAnchorX = _panX;
            _panAnchorY = _panY;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point p = e.GetPosition(this);

            if (_isPanning)
            {
                double scale = CellPixels * _zoom;
                _panX = _panAnchorX - (p.X - _panAnchorScreen.X) / scale;
                _panY = _panAnchorY - (p.Y - _panAnchorScreen.Y) / scale;
                Refresh();
                return;
            }

            if (Sheet == null) return;

            // Marquee: once the pointer crosses the threshold the box is
            // live; hover bookkeeping below is irrelevant while boxing.
            if (_marqueeArmed || _marqueeActive)
            {
                if (!_marqueeActive)
                {
                    double mdx = p.X - _marqueeStart.X;
                    double mdy = p.Y - _marqueeStart.Y;
                    if (mdx * mdx + mdy * mdy > 9.0) _marqueeActive = true;
                }
                if (_marqueeActive)
                {
                    _marqueeCurrent = p;
                    Refresh();
                    return;
                }
            }

            // Wire LEG drag: translate the grabbed PIECE by whole cells.
            // Attached ends never move (Core enforces it); a fully
            // pinned leg does nothing at all — no undo, no dirty, no
            // silent detachment.
            if (_isWireDragging && _isLeftDown && _wireDragId != null)
            {
                double wireScale = CellPixels * _zoom;
                int wdx = (int)Math.Floor(
                    (p.X - _wireDragStartScreen.X) / wireScale + 0.5);
                int wdy = (int)Math.Floor(
                    (p.Y - _wireDragStartScreen.Y) / wireScale + 0.5);
                if (wdx != 0 || wdy != 0)
                {
                    if (!_wireDragRaised)
                    {
                        bool movable = _wireDragVertex >= 0
                            ? Sheet.IsWireVertexMovable(_wireDragId,
                                _wireDragVertex)
                            : Sheet.IsWireLegMovable(_wireDragId,
                                _wireDragLeg);
                        if (!movable) return;
                        _wireDragRaised = true;
                        if (WireDragStarted != null) WireDragStarted();
                    }
                    int stepX = wdx - _wireDragLastDX;
                    int stepY = wdy - _wireDragLastDY;
                    if (stepX != 0 || stepY != 0)
                    {
                        bool moved = _wireDragVertex >= 0
                            ? Sheet.DragWireVertex(_wireDragId,
                                _wireDragVertex, stepX, stepY)
                            : Sheet.DragWireSegment(_wireDragId,
                                _wireDragLeg, stepX, stepY);
                        if (moved)
                        {
                            _wireDragLastDX = wdx;
                            _wireDragLastDY = wdy;
                            Refresh();
                        }
                    }
                }
                return;
            }

            GridPoint cell = ScreenToCell(p);
            bool cellChanged = !_hoverKnown || cell != _hoverCell;
            _hoverCell = cell;
            _hoverKnown = true;
            if (cellChanged)
            {
                if (CursorCellChanged != null) CursorCellChanged(cell);
                if (Tool == SchematicTool.Place || Tool == SchematicTool.Wire
                    || Tool == SchematicTool.Line
                    || Tool == SchematicTool.Rectangle)
                    Refresh();
            }

            // The designator-text drag: free placement (no cell
            // snap), ONE part's text — the body never moves from here.
            if (_dragDesignatorId != null)
            {
                SchematicComponent desComp =
                    _isLeftDown ? Sheet.FindComponent(_dragDesignatorId) : null;
                if (desComp == null)
                {
                    _dragDesignatorId = null;
                    _dragDesignatorRaised = false;
                }
                else
                {
                    double adx = p.X - _dragStartScreen.X;
                    double ady = p.Y - _dragStartScreen.Y;
                    if (!_dragDesignatorRaised
                        && (adx * adx + ady * ady) > 9.0)
                    {
                        _dragDesignatorRaised = true;
                        if (DesignatorDragStarted != null)
                            DesignatorDragStarted(desComp);
                    }
                    if (_dragDesignatorRaised)
                    {
                        double dwx, dwy;
                        ScreenToWorld(p, out dwx, out dwy);
                        double nx = _dragDesignatorOx
                            + (dwx - _dragDesignatorStartWorldX);
                        double ny = _dragDesignatorOy
                            + (dwy - _dragDesignatorStartWorldY);
                        if (nx != desComp.DesignatorDx
                            || ny != desComp.DesignatorDy)
                        {
                            desComp.DesignatorDx = nx;
                            desComp.DesignatorDy = ny;
                            Refresh();
                        }
                    }
                }
                if (_dragDesignatorId != null) return;
            }

            // The reading-pill drag: one meter's display text, free
            // placement, the body never moves from here.
            if (_dragMeterId != null)
            {
                SchematicComponent metComp =
                    _isLeftDown ? Sheet.FindComponent(_dragMeterId) : null;
                if (metComp == null)
                {
                    _dragMeterId = null;
                    _dragMeterRaised = false;
                }
                else
                {
                    double mdx = p.X - _dragStartScreen.X;
                    double mdy = p.Y - _dragStartScreen.Y;
                    if (!_dragMeterRaised
                        && (mdx * mdx + mdy * mdy) > 9.0)
                    {
                        _dragMeterRaised = true;
                        if (MeterDragStarted != null)
                            MeterDragStarted(metComp);
                    }
                    if (_dragMeterRaised)
                    {
                        double mwx, mwy;
                        ScreenToWorld(p, out mwx, out mwy);
                        double nx = _dragMeterOx
                            + (mwx - _dragMeterStartWorldX);
                        double ny = _dragMeterOy
                            + (mwy - _dragMeterStartWorldY);
                        if (nx != metComp.MeterDx
                            || ny != metComp.MeterDy)
                        {
                            metComp.MeterDx = nx;
                            metComp.MeterDy = ny;
                            Refresh();
                        }
                    }
                }
                if (_dragMeterId != null) return;
            }

            // The label drag: cell-snapped, ONE label (round-17).
            if (_dragLabelId != null)
            {
                NetLabel dragLab = null;
                for (int i = 0; i < Sheet.Labels.Count; i++)
                {
                    if (Sheet.Labels[i].Id == _dragLabelId)
                    {
                        dragLab = Sheet.Labels[i];
                        break;
                    }
                }
                if (dragLab == null)
                {
                    _dragLabelId = null;
                    _dragLabelRaised = false;
                }
                else
                {
                    if (!_dragLabelRaised)
                    {
                        double ldx = Math.Abs(p.X - _dragStartScreen.X);
                        double ldy = Math.Abs(p.Y - _dragStartScreen.Y);
                        if (ldx > 2 || ldy > 2)
                        {
                            _dragLabelRaised = true;
                            if (LabelDragStarted != null)
                                LabelDragStarted(dragLab.Id);
                        }
                    }
                    if (_dragLabelRaised)
                    {
                        double dlx, dly;
                        ScreenToWorld(p, out dlx, out dly);
                        GridPoint lcell = PowerLabGeometry.Snap(dlx, dly);
                        // Magnetic stickiness: near a wire the pad
                        // snaps ONTO the path (round-19).
                        lcell = SnapLabelToWire(lcell);
                        if (lcell.X != dragLab.X || lcell.Y != dragLab.Y)
                        {
                            // Round-20: the wire rides the probe — a
                            // free end, a corner, or a straight run at
                            // the old cell follows the pad (the
                            // owner's kinematic stickiness).
                            GridPoint prevCell =
                                new GridPoint(dragLab.X, dragLab.Y);
                            if (Sheet != null)
                                Sheet.MoveWireNode(prevCell, lcell);
                            dragLab.X = lcell.X;
                            dragLab.Y = lcell.Y;
                            Refresh();
                        }
                    }
                }
                return;
            }

            // The floating slider drag: value follows the pointer
            // (round-18).
            if (_dragSliderId != null)
            {
                SchematicComponent sldc = Sheet.FindComponent(_dragSliderId);
                if (sldc == null)
                {
                    _dragSliderId = null;
                }
                else
                {
                    ApplySourceSliderDrag(sldc, p, _dragSliderFreq);
                    Refresh();
                }
                return;
            }

            // The group-move runs for ANY selected kind — a selection
            // that is only graphics or only wires used to be dead
            // here because the gate demanded a component (round-11).
            if (_isDragging && _isLeftDown
                && (_dragComponentId != null
                    || (_dragMarkupIds != null && _dragMarkupIds.Count > 0)
                    || (_dragWireIds != null && _dragWireIds.Count > 0)))
            {
                double dx = Math.Abs(p.X - _dragStartScreen.X);
                double dy = Math.Abs(p.Y - _dragStartScreen.Y);
                if (!_dragRaised && (dx > 3 || dy > 3))
                {
                    _dragRaised = true;
                    if (_dragComponentId != null)
                    {
                        SchematicComponent comp = Sheet.FindComponent(_dragComponentId);
                        if (comp != null && ComponentDragStarted != null)
                            ComponentDragStarted(comp);
                    }
                    else if (ShapeDragStarted != null)
                    {
                        ShapeDragStarted();
                    }
                    // Remember which labels ride which wire BEFORE
                    // anything moves (round-19).
                    SnapshotAttachedLabels();
                }
                if (_dragRaised)
                {
                    // One cell delta for the WHOLE group, computed from
                    // the press-point snapshot every frame (no drift).
                    double gScale = CellPixels * _zoom;
                    int gdx = (int)Math.Floor(
                        (p.X - _dragStartScreen.X) / gScale + 0.5);
                    int gdy = (int)Math.Floor(
                        (p.Y - _dragStartScreen.Y) / gScale + 0.5);
                    bool any = false;
                    if (_dragIds != null && _dragOrigins != null)
                    {
                        for (int i = 0; i < _dragIds.Count; i++)
                        {
                            string gid = _dragIds[i];
                            GridPoint origin;
                            if (!_dragOrigins.TryGetValue(gid, out origin)) continue;
                            SchematicComponent member = Sheet.FindComponent(gid);
                            if (member == null) continue;
                            int targetX = origin.X + gdx;
                            int targetY = origin.Y + gdy;
                            if (member.X != targetX || member.Y != targetY)
                            {
                                Sheet.MoveComponent(gid, targetX, targetY);
                                any = true;
                            }
                        }
                    }

                    // Wires and graphics in the selection travel too —
                    // same cell delta, applied incrementally (components
                    // use the absolute-from-snapshot form above).
                    int sdx = gdx - _dragShapeDX;
                    int sdy = gdy - _dragShapeDY;
                    if (sdx != 0 || sdy != 0)
                    {
                        if (_dragWireIds != null)
                        {
                            for (int i = 0; i < _dragWireIds.Count; i++)
                                Sheet.TranslateWire(_dragWireIds[i], sdx, sdy);
                        }
                        if (_dragMarkupIds != null)
                        {
                            for (int i = 0; i < _dragMarkupIds.Count; i++)
                                Sheet.MoveMarkup(_dragMarkupIds[i], sdx, sdy);
                        }
                        _dragShapeDX = gdx;
                        _dragShapeDY = gdy;
                        if ((_dragWireIds != null && _dragWireIds.Count > 0)
                            || (_dragMarkupIds != null && _dragMarkupIds.Count > 0))
                        {
                            any = true;
                        }
                    }
                    if (any)
                    {
                        CarryAttachedLabels();
                        Refresh();
                    }
                }
            }
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            Point p = e.GetPosition(this);
            _isLeftDown = false;
            // Round-30: a momentary switch releases wherever the
            // button comes up (the press fired ComponentPressed on
            // the way down; latching switches ignore the release).
            if (_pressedSwitch != null)
            {
                SchematicComponent released = _pressedSwitch;
                _pressedSwitch = null;
                if (ComponentReleased != null) ComponentReleased(released);
            }
            // Was this press a PAN that never moved? Then it was a plain
            // click on empty sheet — the selection clears on release.
            double panDx = p.X - _panAnchorScreen.X;
            double panDy = p.Y - _panAnchorScreen.Y;
            bool panClick = _isPanning
                && (panDx * panDx + panDy * panDy) < 9.0;
            // The Space+left pan gesture ends with the left button; the
            // middle-button gesture has its own up handler. Without this
            // _isPanning stayed true forever and the sheet froze in pan
            // mode after the first pan.
            _isPanning = false;
            if (IsMouseCaptured) ReleaseMouseCapture();

            if (_dragDesignatorId != null)
            {
                bool desMoved = _dragDesignatorRaised;
                string desId = _dragDesignatorId;
                _dragDesignatorId = null;
                _dragDesignatorRaised = false;
                if (desMoved && Sheet != null
                    && DesignatorDragEnded != null)
                {
                    SchematicComponent desComp = Sheet.FindComponent(desId);
                    if (desComp != null) DesignatorDragEnded(desComp);
                }
            }

            if (_dragMeterId != null)
            {
                bool metMoved = _dragMeterRaised;
                string metId = _dragMeterId;
                _dragMeterId = null;
                _dragMeterRaised = false;
                if (metMoved && Sheet != null
                    && MeterDragEnded != null)
                {
                    SchematicComponent metComp = Sheet.FindComponent(metId);
                    if (metComp != null) MeterDragEnded(metComp);
                }
            }

            if (_dragLabelId != null)
            {
                bool labMoved = _dragLabelRaised;
                string labId = _dragLabelId;
                _dragLabelId = null;
                _dragLabelRaised = false;
                if (labMoved && LabelDragEnded != null)
                    LabelDragEnded(labId);
            }

            if (_dragSliderId != null)
            {
                string sldId = _dragSliderId;
                _dragSliderId = null;
                SchematicComponent sldc = Sheet.FindComponent(sldId);
                if (sldc != null && SliderDragEnded != null)
                    SliderDragEnded(sldc);
            }

            if (_isDragging)
            {
                bool moved = _dragRaised;
                _isDragging = false;
                _dragRaised = false;
                string id = _dragComponentId;
                _dragComponentId = null;
                _dragIds = null;
                _dragOrigins = null;
                _labelWireAtStart = null;
                List<string> shapeWires = _dragWireIds;
                List<string> shapeMarkups = _dragMarkupIds;
                _dragWireIds = null;
                _dragMarkupIds = null;
                if (moved && id != null && Sheet != null && ComponentDragEnded != null)
                {
                    SchematicComponent comp = Sheet.FindComponent(id);
                    if (comp != null) ComponentDragEnded(comp);
                }
                else if (moved
                    && ((shapeWires != null && shapeWires.Count > 0)
                        || (shapeMarkups != null && shapeMarkups.Count > 0))
                    && ShapeDragEnded != null)
                {
                    ShapeDragEnded();
                }
            }

            if (panClick && Tool == SchematicTool.Select)
            {
                ClearAllSelections();
                if (EmptyActivated != null) EmptyActivated(ScreenToCell(p));
                Refresh();
            }

            if (_isWireDragging)
            {
                _isWireDragging = false;
                bool raised = _wireDragRaised;
                _wireDragRaised = false;
                string dragId = _wireDragId;
                _wireDragId = null;
                _wireDragLeg = -1;
                _wireDragVertex = -1;
                if (raised)
                {
                    // Interlock: a free end released next to a pad or
                    // another wire SNAPS onto it (Altium's electrical
                    // grid) — same undo step as the drag itself.
                    if (dragId != null && Sheet.SnapWireEnds(dragId))
                        Refresh();
                    if (WireDragEnded != null) WireDragEnded();
                }
            }
            e.Handled = true;
        }

        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonDown(e);
            // RIGHT-drag in Select mode = the marquee (the owner's
            // gesture): press anywhere, box the region, release to
            // select everything inside — components, wires and
            // graphics as ONE selection.
            if (Tool == SchematicTool.Select && Sheet != null)
            {
                Point p = e.GetPosition(this);
                _marqueeArmed = true;
                _marqueeActive = false;
                _marqueeStart = p;
                _marqueeCurrent = p;
                CaptureMouse();
                e.Handled = true;
            }
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonUp(e);
            if (_marqueeArmed || _marqueeActive)
            {
                bool boxed = _marqueeActive;
                _marqueeActive = false;
                _marqueeArmed = false;
                if (IsMouseCaptured) ReleaseMouseCapture();
                if (boxed)
                {
                    GridPoint c1 = ScreenToCell(_marqueeStart);
                    GridPoint c2 = ScreenToCell(_marqueeCurrent);
                    if (MarqueeCompleted != null) MarqueeCompleted(c1, c2);
                    Refresh();
                    e.Handled = true;
                    return;
                }
                // A right CLICK without a drag keeps its old meaning:
                // fall through to the escape gesture below.
            }
            if (ShortcutInvoked != null) ShortcutInvoked("escape");
            e.Handled = true;
        }

        private void OnCanvasMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Middle) return;
            Focus();
            StartPan(e.GetPosition(this));
            CaptureMouse();
            e.Handled = true;
        }

        private void OnCanvasMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Middle) return;
            _isPanning = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            e.Handled = true;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            // Window deactivation releases capture under us: never leave
            // the sheet stuck in pan mode with no button held.
            _isPanning = false;
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverKnown = false;
            if (Tool == SchematicTool.Place || Tool == SchematicTool.Wire)
                Refresh();
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            Point p = e.GetPosition(this);

            double beforeScale = CellPixels * _zoom;
            double worldX = p.X / beforeScale + _panX;
            double worldY = p.Y / beforeScale + _panY;

            double factor = e.Delta > 0 ? 1.15 : (1.0 / 1.15);
            double next = _zoom * factor;
            if (next < MinZoom) next = MinZoom;
            if (next > MaxZoom) next = MaxZoom;
            _zoom = next;

            double afterScale = CellPixels * _zoom;
            _panX = worldX - p.X / afterScale;
            _panY = worldY - p.Y / afterScale;
            Refresh();
            e.Handled = true;
        }

        // ------------------------------------------------------ keys

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            // R181: the canvas must never steal typing from a text box —
            // the caret owns the keys while it has focus, even though key
            // routing would normally keep them away from us.
            if (Keyboard.FocusedElement is System.Windows.Controls.TextBox)
                return;
            if (e.Key == Key.Space)
            {
                // The FIRST press arms tap-to-rotate; auto-repeat while
                // held must not re-arm it once a drag has consumed it.
                if (!_spaceDown) _spaceRotatePending = true;
                _spaceDown = true;
                e.Handled = true;
                return;
            }

            string gesture = null;
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                if (e.Key == Key.Z) gesture = "undo";
                else if (e.Key == Key.Y) gesture = "redo";
            }
            else
            {
                switch (e.Key)
                {
                    case Key.Delete: gesture = "delete"; break;
                    case Key.R: gesture = "rotate"; break;
                    case Key.M: gesture = "mirror"; break;
                    case Key.Escape: gesture = "escape"; break;
                    case Key.W: gesture = "toggle-wire"; break;
                }
            }

            if (gesture != null)
            {
                if (ShortcutInvoked != null) ShortcutInvoked(gesture);
                e.Handled = true;
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            // R181, same law as OnKeyDown: no Space bookkeeping while a
            // text box holds the focus.
            if (Keyboard.FocusedElement is System.Windows.Controls.TextBox)
                return;
            if (e.Key == Key.Space)
            {
                // A Space TAP (held, never dragged) rotates — Altium's
                // gesture. Space+drag already panned; StartPan cleared
                // the pending flag, so this stays quiet.
                bool rotate = _spaceDown && _spaceRotatePending;
                _spaceDown = false;
                _spaceRotatePending = false;
                if (rotate && ShortcutInvoked != null)
                    ShortcutInvoked("rotate");
                e.Handled = true;
            }
        }
    }
}
