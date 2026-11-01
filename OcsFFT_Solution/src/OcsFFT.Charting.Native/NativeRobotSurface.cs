// Offline robot schematic with its own scene and orthographic camera.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Enf.OcsFFT.Charting.Native
{
    public sealed class NativeRobotSurface : FrameworkElement
    {
        private NativeRobotScene _scene = new NativeRobotScene(NativeRobotPose.DemoA);
        private NativeMeshView _view = NativeMeshView.Initial, _pressView;
        private readonly List<NativeRobotPoint> _history = new List<NativeRobotPoint>();
        private long _historyDropped;
        private bool _showHistory, _rotateDrag, _pressed, _zoomDrag, _dragging;
        private bool _showGrid = true, _showLabels = true;
        private Rect _pressPlot;
        private double _pressX, _pressY;
        private string _poseMessage = "";
        public const int MaximumHistory = 16;
        private static readonly Brush Back = BrushOf(0x12, 0x19, 0x24);
        private static readonly Brush PlotBack = BrushOf(0x0D, 0x12, 0x1A);
        private static readonly Brush Joint = BrushOf(0xD9, 0xE5, 0xE9);
        private static readonly Brush HistoryBrush = BrushOf(0xF0, 0xB8, 0x65);
        private static readonly Brush LabelBrush = BrushOf(0xB6, 0xC4, 0xD4);
        private static readonly Pen Border = PenOf(0x54, 0x68, 0x7C, 1);
        private static readonly Pen GridPen = PenOf(0x2A, 0x3A, 0x49, 1);
        private static readonly Pen Pedestal = PenOf(0x7A, 0x8B, 0x9A, 16);
        private static readonly Pen Upper = PenOf(0x57, 0xD5, 0xEC, 14);
        private static readonly Pen Forearm = PenOf(0x4F, 0xA7, 0xDC, 12);
        private static readonly Pen Tool = PenOf(0xEC, 0xB0, 0x5D, 7);
        private static readonly Pen JointBorder = PenOf(0x24, 0x3B, 0x4E, 2);
        private static readonly Pen[] Axes = { PenOf(0xFF, 0x89, 0x65, 1.5), PenOf(0x67, 0xE7, 0xDB, 1.5), PenOf(0xD9, 0x9B, 0xFF, 1.5) };
        private static readonly Typeface Typeface = new Typeface("Segoe UI");

        public event EventHandler ViewChanged;
        public NativeRobotScene Scene { get { return _scene; } }
        public NativeMeshView View { get { return _view; } }
        public bool RotateOnLeftDrag { get { return _rotateDrag; } }
        public bool HistoryVisible { get { return _showHistory; } }
        public bool GridVisible { get { return _showGrid; } }
        public bool LabelsVisible { get { return _showLabels; } }
        public int HistoryCount { get { return _history.Count; } }
        public long HistoryDropped { get { return _historyDropped; } }
        public string PoseMessage { get { return _poseMessage; } }
        public NativeRobotPoint HistoryAt(int index) { return _history[index]; }

        public NativeRobotSurface()
        {
            MinHeight = 220; ClipToBounds = true; Focusable = true; Cursor = Cursors.Cross;
            ToolTip = "OFFLINE ONLY. Left drag pans (or rotates in ROTATE mode); right drag right/up zooms in. Double-click resets camera only.";
            _history.Add(_scene.Tcp);
        }
        /// <summary>Change only the local synthetic pose; retain this camera.</summary>
        public void SetPose(NativeRobotPose pose)
        {
            var next = new NativeRobotScene(pose);
            bool changed = pose.Yaw != _scene.Pose.Yaw || pose.Shoulder != _scene.Pose.Shoulder
                || pose.Elbow != _scene.Pose.Elbow || pose.Wrist != _scene.Pose.Wrist;
            CancelGesture(); _scene = next; _poseMessage = "";
            if (changed)
            {
                if (_history.Count == MaximumHistory)
                { _history.RemoveAt(0); if (_historyDropped < long.MaxValue) _historyDropped++; }
                _history.Add(next.Tcp);
            }
            Publish();
        }
        /// <summary>Only a local mathematical pose is changed. Rejection does
        /// not represent a physical joint limit or a safety decision.</summary>
        public bool StepJoint(int joint, int direction)
        {
            NativeRobotPose next;
            if (!_scene.Pose.TryStep(joint, direction, out next))
            {
                CancelGesture(); _poseMessage = "Demo step refused; pose unchanged. Numeric bound, not a real joint limit.";
                Publish(); return false;
            }
            SetPose(next); return true;
        }
        public void ToggleHistory() { CancelGesture(); _showHistory = !_showHistory; Publish(); }
        /// <summary>Display-only reference, not a work envelope or floor measurement.</summary>
        public void ToggleGrid() { CancelGesture(); _showGrid = !_showGrid; Publish(); }
        /// <summary>Show projected base directions and the simulated TCP point.</summary>
        public void ToggleLabels() { CancelGesture(); _showLabels = !_showLabels; Publish(); }
        public void ClearHistory() { CancelGesture(); _history.Clear(); _historyDropped = 0; Publish(); }
        public void ToggleDragMode() { CancelGesture(); _rotateDrag = !_rotateDrag; Publish(); }
        public bool ApplyPreset(NativeMeshPreset preset)
        {
            NativeMeshView next;
            if (!NativeMeshView.TryPreset(_view, preset, out next)) return false;
            CancelGesture(); _view = next; Publish(); return true;
        }
        public void RotateView()
        {
            double yaw = _view.Yaw + 25; if (yaw > 180) yaw -= 360;
            NativeMeshView next;
            if (!NativeMeshView.TryCreate(yaw, _view.Pitch, _view.Zoom, _view.PanX, _view.PanY, out next)) return;
            CancelGesture(); _view = next; Publish();
        }
        public void ResetView() { CancelGesture(); _view = NativeMeshView.Initial; Publish(); }
        private void Publish() { InvalidateVisual(); EventHandler handler = ViewChanged; if (handler != null) handler(this, EventArgs.Empty); }

        private Rect Plot()
        {
            if (ActualWidth < 50 || ActualHeight < 50) return Rect.Empty;
            return new Rect(12, 12, ActualWidth - 24, ActualHeight - 24);
        }
        private Point Project(NativeRobotPoint p, Rect plot)
        {
            NativeMeshAxes axes; NativeMeshAxes.TryCreate(_view.Yaw, _view.Pitch, out axes);
            double scale = Math.Min(plot.Width, plot.Height) * .48 * _view.Zoom;
            double x = p.X * axes.Xx + p.Y * axes.Yx + (p.Z - .55) * axes.Zx;
            double y = p.X * axes.Xy + p.Y * axes.Yy + (p.Z - .55) * axes.Zy;
            return new Point(plot.Left + plot.Width * (.5 + _view.PanX) + scale * x,
                plot.Top + plot.Height * (.52 + _view.PanY) + scale * y);
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(Back, null, new Rect(0, 0, ActualWidth, ActualHeight));
            Rect plot = Plot(); if (plot.IsEmpty) return;
            dc.DrawRectangle(PlotBack, Border, plot);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            dc.PushClip(new RectangleGeometry(plot));
            // A fixed visual reference only: it is not a measured floor,
            // collision geometry, reachable space or a work envelope.
            if (_showGrid)
            {
                for (int i = -4; i <= 4; i++)
                {
                    double t = i * .3;
                    dc.DrawLine(GridPen, Project(new NativeRobotPoint(-1.2, t, 0), plot),
                        Project(new NativeRobotPoint(1.2, t, 0), plot));
                    dc.DrawLine(GridPen, Project(new NativeRobotPoint(t, -1.2, 0), plot),
                        Project(new NativeRobotPoint(t, 1.2, 0), plot));
                }
            }
            if (_showHistory)
                for (int i = 0; i < _history.Count; i++)
                    dc.DrawEllipse(HistoryBrush, null, Project(HistoryAt(i), plot), 2.5, 2.5);
            Point origin = Project(new NativeRobotPoint(0, 0, 0), plot);
            NativeRobotPoint[] axes = { new NativeRobotPoint(.35, 0, 0), new NativeRobotPoint(0, .35, 0), new NativeRobotPoint(0, 0, .35) };
            for (int i = 0; i < axes.Length; i++) dc.DrawLine(Axes[i], origin, Project(axes[i], plot));
            Pen[] links = { Pedestal, Upper, Forearm, Tool };
            for (int i = 0; i < links.Length; i++)
                dc.DrawLine(links[i], Project(_scene.PointAt(i), plot), Project(_scene.PointAt(i + 1), plot));
            for (int i = 1; i < _scene.PointCount; i++)
                dc.DrawEllipse(Joint, JointBorder, Project(_scene.PointAt(i), plot), i == 4 ? 4 : 7, i == 4 ? 4 : 7);
            if (_showLabels)
            {
                string[] names = { "BASE X", "BASE Y", "BASE Z" };
                for (int i = 0; i < axes.Length; i++) DrawTag(dc, names[i], Project(axes[i], plot), Axes[i].Brush, dpi, plot);
                DrawTag(dc, "TCP (sim)", Project(_scene.Tcp, plot), LabelBrush, dpi, plot);
            }
            dc.Pop();
            var text = new FormattedText("OFFLINE SCHEMATIC · NO DEPTH / OCCLUSION", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Typeface, 10, LabelBrush, dpi);
            if (text.Width < plot.Width) dc.DrawText(text, new Point(plot.Left + 8, plot.Top + 6));
        }
        private static void DrawTag(DrawingContext dc, string value, Point anchor, Brush brush, double dpi, Rect plot)
        {
            if (!plot.Contains(anchor)) return;
            var label = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Typeface, 10, brush, dpi);
            dc.DrawText(label, new Point(anchor.X + 4, anchor.Y + 2));
        }
        private void StartGesture(MouseButtonEventArgs e, bool zoom)
        {
            Rect plot = Plot(); Point p = e.GetPosition(this);
            if (plot.IsEmpty || !plot.Contains(p)) return;
            if (!zoom && e.ClickCount == 2) { ResetView(); e.Handled = true; return; }
            CancelGesture();
            if (!CaptureMouse()) return;
            _pressed = true; _zoomDrag = zoom; _dragging = false;
            _pressView = _view; _pressPlot = plot; _pressX = p.X; _pressY = p.Y; e.Handled = true;
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { base.OnMouseLeftButtonDown(e); StartGesture(e, false); }
        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e) { base.OnMouseRightButtonDown(e); StartGesture(e, true); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); if (!_pressed) return;
            if ((_zoomDrag ? e.RightButton : e.LeftButton) != MouseButtonState.Pressed) { CancelGesture(); return; }
            Point p = e.GetPosition(this); double dx = p.X - _pressX, dy = p.Y - _pressY;
            if (!NativeTrace.IsFinite(dx) || !NativeTrace.IsFinite(dy)) return;
            if (Math.Abs(dx) > 3 || Math.Abs(dy) > 3) _dragging = true;
            if (!_dragging) return;
            NativeMeshView next; bool ok;
            if (_zoomDrag)
                ok = NativeMeshView.TryZoom(_pressView, (_pressX - _pressPlot.Left) / _pressPlot.Width,
                    (_pressY - _pressPlot.Top) / _pressPlot.Height, dx, dy, out next);
            else if (_rotateDrag) ok = NativeMeshView.TryRotate(_pressView, dx, dy, out next);
            else ok = NativeMeshView.TryPan(_pressView, dx / _pressPlot.Width, dy / _pressPlot.Height, out next);
            if (ok) { _view = next; Publish(); }
            e.Handled = true;
        }
        private void FinishGesture(MouseButtonEventArgs e, bool zoom)
        {
            if (!_pressed || _zoomDrag != zoom) return;
            CancelGesture(); e.Handled = true;
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { base.OnMouseLeftButtonUp(e); FinishGesture(e, false); }
        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { base.OnMouseRightButtonUp(e); FinishGesture(e, true); }
        protected override void OnLostMouseCapture(MouseEventArgs e) { _pressed = _dragging = false; base.OnLostMouseCapture(e); }
        protected override void OnRenderSizeChanged(SizeChangedInfo e) { base.OnRenderSizeChanged(e); CancelGesture(); }
        private void CancelGesture()
        {
            _pressed = _dragging = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
        }
        private static Brush BrushOf(byte r, byte g, byte b)
        { var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush; }
        private static Pen PenOf(byte r, byte g, byte b, double thickness)
        { var pen = new Pen(BrushOf(r, g, b), thickness); pen.Freeze(); return pen; }
    }
}
