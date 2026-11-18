// =====================================================================
// ENF OcsFFT — App / Controls / NativeCadLayoutCanvas.cs
// ---------------------------------------------------------------------
// Scaled 2D RF Microstrip / Patch Antenna CAD Layout Viewer (mm):
//   * Renders copper patch (W x L mm) + 50-Ohm microstrip feedline
//   * Dimension callouts, substrate outline, and Light/Dark theme support
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Enf.OcsFFT.App.Controls
{
    public sealed class NativeCadLayoutCanvas : FrameworkElement
    {
        private string _title = "Microstrip Patch CAD Layout (mm)";
        private double _widthMm = 37.2;
        private double _lengthMm = 29.4;
        private double _feedWidthMm = 3.0;

        private static readonly Brush DarkBg = Freeze(new SolidColorBrush(Color.FromRgb(14, 22, 18)));
        private static readonly Brush LightBg = Freeze(new SolidColorBrush(Color.FromRgb(245, 250, 246)));
        private static readonly Brush CopperBrush = Freeze(new SolidColorBrush(Color.FromRgb(218, 148, 56)));
        private static readonly Pen CopperEdge = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(255, 210, 120))), 1.4));
        private static readonly Pen DimPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(95, 195, 225))), 1.0));
        private static readonly Typeface Mono = new Typeface("Consolas");

        public NativeCadLayoutCanvas()
        {
            ClipToBounds = true;
        }

        public void SetPatchGeometry(string title, double widthMm, double lengthMm, double feedWidthMm = 3.0)
        {
            _title = title ?? "Microstrip Patch CAD";
            _widthMm = Math.Max(4.0, widthMm);
            _lengthMm = Math.Max(4.0, lengthMm);
            _feedWidthMm = Math.Max(0.5, feedWidthMm);
            InvalidateVisual();
        }

        private static bool IsLightTheme()
        {
            try
            {
                if (Application.Current != null && Application.Current.Resources["Brush.Window"] is SolidColorBrush b)
                    return (0.299 * b.Color.R + 0.587 * b.Color.G + 0.114 * b.Color.B) > 140.0;
            }
            catch { }
            return false;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 60 || h < 60) return;
            bool light = IsLightTheme();
            Brush txt = light ? Brushes.Black : Brushes.Gainsboro;
            dc.DrawRectangle(light ? LightBg : DarkBg, null, new Rect(0, 0, w, h));
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            dc.DrawText(new FormattedText(_title, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 10.0, txt, dpi), new Point(8, 5));

            double scale = Math.Min((w - 80.0) / (_widthMm * 1.4), (h - 70.0) / (_lengthMm * 1.6));
            double pw = _widthMm * scale;
            double pl = _lengthMm * scale;
            double fw = _feedWidthMm * scale;
            double fl = Math.Max(14.0, pl * 0.35);

            double cx = w * 0.5;
            double cy = h * 0.44;
            var patchRect = new Rect(cx - pw * 0.5, cy - pl * 0.5, pw, pl);
            var feedRect = new Rect(cx - fw * 0.5, cy + pl * 0.5, fw, fl);

            dc.DrawRectangle(CopperBrush, CopperEdge, patchRect);
            dc.DrawRectangle(CopperBrush, CopperEdge, feedRect);

            // Dimension annotations
            dc.DrawLine(DimPen, new Point(patchRect.Left, patchRect.Top - 8), new Point(patchRect.Right, patchRect.Top - 8));
            dc.DrawText(new FormattedText(string.Format(CultureInfo.InvariantCulture, "W = {0:F2} mm", _widthMm),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5, txt, dpi), new Point(cx - 32, patchRect.Top - 22));
            dc.DrawText(new FormattedText(string.Format(CultureInfo.InvariantCulture, "L = {0:F2} mm | 50Ω Feed Wf={1:F2} mm", _lengthMm, _feedWidthMm),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5, txt, dpi), new Point(8, h - 18));
        }

        private static Brush Freeze(Brush b) { b.Freeze(); return b; }
        private static Pen FreezePen(Pen p) { p.Freeze(); return p; }
    }
}
