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
        Wire = 2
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

        public bool IsSelected(string id)
        {
            return id != null && SelectedIds.Contains(id);
        }

        private double _zoom = 1.0;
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

        private bool _isWireDragging;
        private bool _wireDragRaised;
        private string _wireDragId;
        private Point _wireDragStartScreen;
        private List<GridPoint> _wireDragPoints;

        private bool _marqueeArmed;
        private bool _marqueeActive;
        private Point _marqueeStart;
        private Point _marqueeCurrent;
        private bool _dragRaised;
        private string _dragComponentId;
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
        /// <summary>Raised BEFORE the first actual move of a drag — the
        /// window pushes its undo snapshot here.</summary>
        public event Action<SchematicComponent> ComponentDragStarted;
        public event Action<SchematicComponent> ComponentDragEnded;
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
        /// <summary>Wire drag finished; int = how many attached ends had
        /// to be detached because the wire left its pins.</summary>
        public event Action<int> WireDragEnded;
        /// <summary>Marquee released: two opposite corner cells (raw,
        /// not yet normalized).</summary>
        public event Action<GridPoint, GridPoint> MarqueeCompleted;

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
            DrawSheetFrame(dc);

            if (Sheet == null) return;

            DrawWires(dc);
            DrawJunctions(dc);

            for (int i = 0; i < Sheet.Components.Count; i++)
                DrawComponent(dc, Sheet.Components[i], false, false, 1.0);

            DrawLabels(dc);
            DrawCaptions(dc);

            // Selection highlight sits above the plain drawing — EVERY
            // selected id, so a marquee group reads as a group.
            for (int i = 0; i < SelectedIds.Count; i++)
            {
                SchematicComponent selected = Sheet.FindComponent(SelectedIds[i]);
                if (selected != null)
                    DrawComponent(dc, selected, true, false, 1.0);
            }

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

        // The sheet is one fixed page for now (multi-sheet comes later);
        // the frame gives the zoomed-out view an edge, Altium style:
        // outer border, inner margin line, corner ticks. Render-only —
        // no model, no hit-testing, purely the page's edge.
        private const double SheetMinX = -56.0;
        private const double SheetMaxX = 56.0;
        private const double SheetMinY = -40.0;
        private const double SheetMaxY = 40.0;

        private void DrawSheetFrame(DrawingContext dc)
        {
            Point outerA = CellToScreen(SheetMinX, SheetMinY);
            Point outerB = CellToScreen(SheetMaxX, SheetMaxY);
            var outer = new Rect(outerA, outerB);

            Brush frame = TryFindResource("Brush.Border") as Brush;
            if (frame == null) frame = new SolidColorBrush(Color.FromRgb(90, 100, 115));
            if (frame.CanFreeze) frame.Freeze();

            var heavy = new Pen(frame, 2.0);
            heavy.Freeze();
            dc.DrawRectangle(null, heavy, outer);

            // Inner margin line, two cells in — the classic double border.
            Point innerA = CellToScreen(SheetMinX + 2, SheetMinY + 2);
            Point innerB = CellToScreen(SheetMaxX - 2, SheetMaxY - 2);
            var thin = new Pen(frame, 1.0);
            thin.Freeze();
            dc.DrawRectangle(null, thin, new Rect(innerA, innerB));

            // Corner ticks outside the border so the page reads at any
            // zoom level, even when the border sits off-screen.
            const double tick = 8.0;
            Point[] corners = new Point[]
            {
                outer.TopLeft, outer.TopRight, outer.BottomLeft, outer.BottomRight
            };
            for (int i = 0; i < corners.Length; i++)
            {
                Point c = corners[i];
                double sxDir = c.X <= outer.X ? -1.0 : 1.0;
                double syDir = c.Y <= outer.Y ? -1.0 : 1.0;
                dc.DrawLine(heavy, c, new Point(c.X + sxDir * tick, c.Y));
                dc.DrawLine(heavy, c, new Point(c.X, c.Y + syDir * tick));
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
            var pen = new Pen(accent, 1.7);
            pen.Freeze();

            for (int i = 0; i < Sheet.Wires.Count; i++)
            {
                SchematicWire wire = Sheet.Wires[i];
                if (wire.Points == null || wire.Points.Count < 2) continue;
                bool selected = wire.Id == SelectedWireId;
                Pen use = pen;
                if (selected)
                {
                    var hot = new Pen(accent, 2.6);
                    hot.Freeze();
                    use = hot;
                }
                for (int j = 0; j + 1 < wire.Points.Count; j++)
                {
                    GridPoint a = wire.Points[j];
                    GridPoint b = wire.Points[j + 1];
                    dc.DrawLine(use, CellToScreen(a.X, a.Y), CellToScreen(b.X, b.Y));
                }

                // Free ends get a small open dot so an unattached stub is
                // visible as unattached.
                DrawFreeEnd(dc, wire.Start, accent);
                DrawFreeEnd(dc, wire.End, accent);
            }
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
            Brush accent = AccentBrush();
            foreach (KeyValuePair<GridPoint, int> pair in counts)
            {
                if (pair.Value < 2) continue;
                Point s = CellToScreen(pair.Key.X, pair.Key.Y);
                dc.DrawEllipse(accent, null, s, 3.2, 3.2);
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
            }
            finally
            {
                if (opacity < 1.0) dc.Pop();
            }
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

        private Point LocalToScreen(SchematicComponent comp, double lx, double ly)
        {
            double wx, wy;
            PowerLabGeometry.TransformLocal(lx, ly, comp.Rotation, comp.Mirrored,
                out wx, out wy);
            return WorldToScreen(comp.X + wx, comp.Y + wy);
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
                dc.DrawText(text, new Point(s.X - text.Width / 2, s.Y - text.Height - 3));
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

                FormattedText designator = MakeText(comp.Designator, 11, TextBrush());
                double dx = (topLeft.X + bottomRight.X) / 2 - designator.Width / 2;
                dc.DrawText(designator, new Point(dx, topLeft.Y - designator.Height - 4));

                if (!string.IsNullOrEmpty(comp.Value))
                {
                    FormattedText value = MakeText(comp.Value, 10, dim);
                    double vx = (topLeft.X + bottomRight.X) / 2 - value.Width / 2;
                    dc.DrawText(value, new Point(vx, bottomRight.Y + 3));
                }
            }
        }

        private void DrawWirePreview(DrawingContext dc)
        {
            if (Tool != SchematicTool.Wire || WireStartComponentId == null
                || !_hoverKnown || Sheet == null)
                return;

            SchematicComponent startComp = Sheet.FindComponent(WireStartComponentId);
            if (startComp == null) return;
            LibraryPart part = PowerLabLibrary.Find(startComp.PartId);
            if (part == null) return;
            double wx, wy;
            if (!startComp.TryPinWorld(part, WireStartPinId, out wx, out wy)) return;

            // The preview IS the future wire: start -> user corners ->
            // cursor, every leg angle-legal (Route45Chain — the same
            // flatten the committed wire stores in Points).
            var anchors = new List<GridPoint>();
            anchors.Add(PowerLabGeometry.Snap(wx, wy));
            for (int i = 0; i < WireCorners.Count; i++)
                anchors.Add(WireCorners[i]);
            anchors.Add(_hoverCell);
            List<GridPoint> path = PowerLabGeometry.Route45Chain(anchors);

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

            double wx, wy;
            ScreenToWorld(p, out wx, out wy);

            SchematicComponent pinComp;
            PartPin pin;
            if (Sheet.TryFindPin(wx, wy, ToleranceCells, out pinComp, out pin))
            {
                if (Tool == SchematicTool.Wire)
                {
                    if (PinActivated != null) PinActivated(pinComp.Id, pin.Id);
                }
                else
                {
                    // Clicking a member of the current group keeps the
                    // group (it is about to be dragged as one); clicking
                    // a stranger starts a fresh single selection.
                    if (!IsSelected(pinComp.Id)) SelectOnly(pinComp.Id);
                    SelectedWireId = null;
                    BeginDragCandidate(pinComp, wx, wy);
                    if (ComponentSelected != null) ComponentSelected(pinComp);
                    Refresh();
                }
                e.Handled = true;
                return;
            }

            if (Tool == SchematicTool.Wire)
            {
                if (EmptyActivated != null) EmptyActivated(ScreenToCell(p));
                e.Handled = true;
                return;
            }

            SchematicComponent comp = Sheet.FindComponentAt(wx, wy, ToleranceCells);
            if (comp != null)
            {
                if (!IsSelected(comp.Id)) SelectOnly(comp.Id);
                SelectedWireId = null;
                BeginDragCandidate(comp, wx, wy);
                if (ComponentSelected != null) ComponentSelected(comp);
                Refresh();
                e.Handled = true;
                return;
            }

            SchematicWire wire = Sheet.FindWireAt(wx, wy, WireToleranceCells);
            if (wire != null)
            {
                SelectedWireId = wire.Id;
                SelectOnly(null);
                BeginWireDrag(wire, p);
                if (WireSelected != null) WireSelected(wire.Id);
                Refresh();
                e.Handled = true;
                return;
            }

            SelectOnly(null);
            SelectedWireId = null;
            // An empty press in Select mode arms the marquee: a plain
            // click (no drag) still just clears the selection, while a
            // drag rubber-band-selects the group inside the box.
            _marqueeArmed = true;
            _marqueeStart = p;
            _marqueeCurrent = p;
            CaptureMouse();
            if (EmptyActivated != null) EmptyActivated(ScreenToCell(p));
            Refresh();
            e.Handled = true;
        }

        private void BeginDragCandidate(SchematicComponent comp, double wx, double wy)
        {
            _isDragging = true;
            _dragRaised = false;
            _dragComponentId = comp.Id;
            // Snapshot the whole selected group: every member moves by the
            // same cell delta, computed FROM THE SNAPSHOT each frame —
            // never incrementally, so a long drag cannot drift.
            _dragIds = new List<string>();
            if (SelectedIds.Count > 0 && IsSelected(comp.Id))
            {
                for (int i = 0; i < SelectedIds.Count; i++)
                    _dragIds.Add(SelectedIds[i]);
            }
            else
            {
                _dragIds.Add(comp.Id);
            }
            _dragOrigins = new Dictionary<string, GridPoint>(StringComparer.Ordinal);
            for (int i = 0; i < _dragIds.Count; i++)
            {
                SchematicComponent member = Sheet.FindComponent(_dragIds[i]);
                if (member != null)
                    _dragOrigins[_dragIds[i]] = new GridPoint(member.X, member.Y);
            }
            CaptureMouse();
        }

        private void BeginWireDrag(SchematicWire wire, Point screen)
        {
            _isWireDragging = true;
            _wireDragRaised = false;
            _wireDragId = wire.Id;
            _wireDragStartScreen = screen;
            _wireDragPoints = new List<GridPoint>();
            if (wire.Points != null)
            {
                for (int i = 0; i < wire.Points.Count; i++)
                    _wireDragPoints.Add(wire.Points[i]);
            }
            CaptureMouse();
        }

        /// <summary>Translate the whole polyline by whole cells so the
        /// angle-legal shape survives intact; free ends follow, attached
        /// ends are formalized as detached when the drag lands.</summary>
        private void ApplyWireDrag(int dx, int dy)
        {
            SchematicWire wire = Sheet.FindWire(_wireDragId);
            if (wire == null || wire.Points == null || _wireDragPoints == null) return;
            wire.Points.Clear();
            for (int i = 0; i < _wireDragPoints.Count; i++)
            {
                wire.Points.Add(new GridPoint(
                    _wireDragPoints[i].X + dx, _wireDragPoints[i].Y + dy));
            }
            if (wire.Points.Count < 2) return;
            if (wire.Start != null && !wire.Start.Attached)
            {
                wire.Start.X = wire.Points[0].X;
                wire.Start.Y = wire.Points[0].Y;
            }
            if (wire.End != null && !wire.End.Attached)
            {
                wire.End.X = wire.Points[wire.Points.Count - 1].X;
                wire.End.Y = wire.Points[wire.Points.Count - 1].Y;
            }
        }

        /// <summary>A wire that left its pins on a drag ends honestly:
        /// the attached ends become FREE ends at their new cells (the
        /// open-dot rendering says so, and the netlist agrees). Returns
        /// how many ends were detached.</summary>
        private int DetachMovedWireEnds()
        {
            SchematicWire wire = Sheet != null ? Sheet.FindWire(_wireDragId) : null;
            if (wire == null || wire.Points == null || wire.Points.Count < 2) return 0;
            int detached = 0;
            if (wire.Start != null && wire.Start.Attached)
            {
                wire.Start.ComponentId = null;
                wire.Start.PinId = null;
                wire.Start.X = wire.Points[0].X;
                wire.Start.Y = wire.Points[0].Y;
                detached++;
            }
            if (wire.End != null && wire.End.Attached)
            {
                wire.End.ComponentId = null;
                wire.End.PinId = null;
                wire.End.X = wire.Points[wire.Points.Count - 1].X;
                wire.End.Y = wire.Points[wire.Points.Count - 1].Y;
                detached++;
            }
            return detached;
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

            // Wire drag: translate the whole polyline by WHOLE cells so
            // the angle-legal shape survives; the started event fires on
            // the first cell actually crossed (undo lands pre-change).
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
                        _wireDragRaised = true;
                        if (WireDragStarted != null) WireDragStarted();
                    }
                    ApplyWireDrag(wdx, wdy);
                    Refresh();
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
                if (Tool == SchematicTool.Place || Tool == SchematicTool.Wire)
                    Refresh();
            }

            if (_isDragging && _isLeftDown && _dragComponentId != null)
            {
                double dx = Math.Abs(p.X - _dragStartScreen.X);
                double dy = Math.Abs(p.Y - _dragStartScreen.Y);
                if (!_dragRaised && (dx > 3 || dy > 3))
                {
                    _dragRaised = true;
                    SchematicComponent comp = Sheet.FindComponent(_dragComponentId);
                    if (comp != null && ComponentDragStarted != null)
                        ComponentDragStarted(comp);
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
                    if (any) Refresh();
                }
            }
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            _isLeftDown = false;
            // The Space+left pan gesture ends with the left button; the
            // middle-button gesture has its own up handler. Without this
            // _isPanning stayed true forever and the sheet froze in pan
            // mode after the first pan.
            _isPanning = false;
            if (IsMouseCaptured) ReleaseMouseCapture();

            if (_isDragging)
            {
                bool moved = _dragRaised;
                _isDragging = false;
                _dragRaised = false;
                string id = _dragComponentId;
                _dragComponentId = null;
                _dragIds = null;
                _dragOrigins = null;
                if (moved && id != null && Sheet != null && ComponentDragEnded != null)
                {
                    SchematicComponent comp = Sheet.FindComponent(id);
                    if (comp != null) ComponentDragEnded(comp);
                }
            }

            if (_marqueeActive)
            {
                _marqueeActive = false;
                _marqueeArmed = false;
                GridPoint c1 = ScreenToCell(_marqueeStart);
                GridPoint c2 = ScreenToCell(_marqueeCurrent);
                if (MarqueeCompleted != null) MarqueeCompleted(c1, c2);
                Refresh();
            }
            else
            {
                _marqueeArmed = false;
            }

            if (_isWireDragging)
            {
                _isWireDragging = false;
                bool raised = _wireDragRaised;
                _wireDragRaised = false;
                // Detach BEFORE clearing the id — the helper reads it.
                int detached = raised ? DetachMovedWireEnds() : 0;
                _wireDragId = null;
                _wireDragPoints = null;
                if (raised && WireDragEnded != null) WireDragEnded(detached);
            }
            e.Handled = true;
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonUp(e);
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
