// Independent CPU wireframe surface for a bounded synthetic Chart Lab mesh.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Enf.OcsFFT.Charting.Native
{
    public sealed class NativeMeshSurface : FrameworkElement
    {
        private const double InitialYaw = -35.0, InitialPitch = 42.0;
        private NativeHeightMesh _mesh;
        private NativeMeshProjection _geometry;
        private double _yaw = InitialYaw, _pitch = InitialPitch;
        private static readonly Brush Background = BrushOf(0x12, 0x19, 0x24);
        private static readonly Brush PlotBackground = BrushOf(0x0D, 0x12, 0x1A);
        private static readonly Brush Text = BrushOf(0xB6, 0xC4, 0xD4);
        private static readonly Pen Border = PenOf(0x54, 0x68, 0x7C);
        private static readonly Pen RowPen = PenOf(0x57, 0xD5, 0xEC);
        private static readonly Pen ColumnPen = PenOf(0x49, 0x8B, 0xC0);
        private static readonly Typeface Typeface = new Typeface("Segoe UI");

        public event EventHandler ViewChanged;
        public double YawDegrees { get { return _yaw; } }
        public double PitchDegrees { get { return _pitch; } }
        public int SegmentCount { get { return _geometry == null ? 0 : _geometry.Count; } }

        /// <summary>Validate and project before replacing the current mesh.</summary>
        public void SetMesh(NativeHeightMesh mesh)
        {
            NativeMeshProjection geometry = NativeMeshProjection.Build(mesh, InitialYaw, InitialPitch);
            _mesh = mesh; _geometry = geometry; _yaw = InitialYaw; _pitch = InitialPitch;
            Publish();
        }

        public void Rotate()
        {
            if (_mesh == null) return;
            double yaw = _yaw + 25.0;
            if (yaw > 180.0) yaw -= 360.0;
            NativeMeshProjection geometry = NativeMeshProjection.Build(_mesh, yaw, _pitch);
            _yaw = yaw; _geometry = geometry; Publish();
        }

        public void ResetView()
        {
            if (_mesh == null) return;
            NativeMeshProjection geometry = NativeMeshProjection.Build(_mesh, InitialYaw, InitialPitch);
            _yaw = InitialYaw; _pitch = InitialPitch; _geometry = geometry; Publish();
        }

        private void Publish()
        {
            InvalidateVisual();
            EventHandler handler = ViewChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(Background, null, new Rect(0, 0, ActualWidth, ActualHeight));
            if (_geometry == null || ActualWidth < 50 || ActualHeight < 50) return;
            var plot = new Rect(12, 12, ActualWidth - 24, ActualHeight - 24);
            dc.DrawRectangle(PlotBackground, Border, plot);
            double scale = Math.Min(plot.Width, plot.Height) * 0.28;
            double cx = plot.Left + plot.Width * 0.5, cy = plot.Top + plot.Height * 0.52;
            dc.PushClip(new RectangleGeometry(plot));
            for (int i = 0; i < _geometry.Count; i++)
            {
                NativeMeshLine line = _geometry.LineAt(i);
                dc.DrawLine(line.AlongRows ? RowPen : ColumnPen,
                    new Point(cx + scale * line.X0, cy + scale * line.Y0),
                    new Point(cx + scale * line.X1, cy + scale * line.Y1));
            }
            dc.Pop();
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var title = new FormattedText("ORTHOGRAPHIC WIREFRAME · X/Y/Z NORMALIZED", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Typeface, 10.0, Text, dpi);
            if (title.Width < plot.Width) dc.DrawText(title, new Point(plot.Left + 8, plot.Top + 6));
        }

        private static Brush BrushOf(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush;
        }
        private static Pen PenOf(byte r, byte g, byte b)
        {
            var pen = new Pen(BrushOf(r, g, b), 1.0); pen.Freeze(); return pen;
        }
    }
}
