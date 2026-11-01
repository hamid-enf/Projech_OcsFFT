// Offline robot schematic with its own scene and orthographic camera.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Enf.OcsFFT.Charting.Native
{
    public sealed class NativeRobotSurface : FrameworkElement
    {
        private NativeRobotScene _scene = new NativeRobotScene(NativeRobotPose.DemoA);
        private NativeMeshView _view = NativeMeshView.Initial;
        private static readonly Brush Back = BrushOf(0x12, 0x19, 0x24);
        private static readonly Brush PlotBack = BrushOf(0x0D, 0x12, 0x1A);
        private static readonly Brush Joint = BrushOf(0xD9, 0xE5, 0xE9);
        private static readonly Brush LabelBrush = BrushOf(0xB6, 0xC4, 0xD4);
        private static readonly Pen Border = PenOf(0x54, 0x68, 0x7C, 1);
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

        public NativeRobotSurface() { MinHeight = 220; ClipToBounds = true; }
        /// <summary>Change only the local synthetic pose; retain this camera.</summary>
        public void SetPose(NativeRobotPose pose)
        {
            var next = new NativeRobotScene(pose); _scene = next; Publish();
        }
        public void RotateView()
        {
            double yaw = _view.Yaw + 25; if (yaw > 180) yaw -= 360;
            NativeMeshView next;
            if (!NativeMeshView.TryCreate(yaw, _view.Pitch, _view.Zoom, _view.PanX, _view.PanY, out next)) return;
            _view = next; Publish();
        }
        public void ResetView() { _view = NativeMeshView.Initial; Publish(); }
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
            dc.PushClip(new RectangleGeometry(plot));
            Point origin = Project(new NativeRobotPoint(0, 0, 0), plot);
            NativeRobotPoint[] axes = { new NativeRobotPoint(.35, 0, 0), new NativeRobotPoint(0, .35, 0), new NativeRobotPoint(0, 0, .35) };
            for (int i = 0; i < axes.Length; i++) dc.DrawLine(Axes[i], origin, Project(axes[i], plot));
            Pen[] links = { Pedestal, Upper, Forearm, Tool };
            for (int i = 0; i < links.Length; i++)
                dc.DrawLine(links[i], Project(_scene.PointAt(i), plot), Project(_scene.PointAt(i + 1), plot));
            for (int i = 1; i < _scene.PointCount; i++)
                dc.DrawEllipse(Joint, JointBorder, Project(_scene.PointAt(i), plot), i == 4 ? 4 : 7, i == 4 ? 4 : 7);
            dc.Pop();
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var text = new FormattedText("OFFLINE SCHEMATIC · NO DEPTH / OCCLUSION", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Typeface, 10, LabelBrush, dpi);
            if (text.Width < plot.Width) dc.DrawText(text, new Point(plot.Left + 8, plot.Top + 6));
        }
        private static Brush BrushOf(byte r, byte g, byte b)
        { var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush; }
        private static Pen PenOf(byte r, byte g, byte b, double thickness)
        { var pen = new Pen(BrushOf(r, g, b), thickness); pen.Freeze(); return pen; }
    }
}
