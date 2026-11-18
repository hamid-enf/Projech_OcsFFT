// =====================================================================
// ENF OcsFFT — App / Controls / NativeVcdWaveCanvas.cs
// ---------------------------------------------------------------------
// IEEE Std 1364 Digital Timing & VCD Waveform Viewer:
//   * Renders square logic transitions for multiple signals (CLK, A, Y_haz, Y_safe)
//   * Highlights Static-1 / Setup-Hold hazard glitches in red/amber
//   * Theme-synchronized Light/Dark palette
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Enf.OcsFFT.App.Controls
{
    public sealed class NativeVcdWaveCanvas : FrameworkElement
    {
        private string _title = "IEEE 1364 VCD Digital Timing Viewer";
        private double[] _timeNs = new double[0];
        private double[] _sigA = new double[0];
        private double[] _sigHaz = new double[0];
        private double[] _sigSafe = new double[0];

        private static readonly Brush DarkBg = Freeze(new SolidColorBrush(Color.FromRgb(12, 17, 25)));
        private static readonly Brush LightBg = Freeze(new SolidColorBrush(Color.FromRgb(250, 252, 255)));
        private static readonly Pen GridPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(45, 130, 160, 190))), 0.8));
        private static readonly Pen SigPenA = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(78, 201, 212))), 1.8));
        private static readonly Pen SigPenHaz = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(245, 108, 108))), 2.0));
        private static readonly Pen SigPenSafe = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(74, 212, 132))), 1.8));
        private static readonly Brush GlitchFill = Freeze(new SolidColorBrush(Color.FromArgb(55, 255, 90, 60)));
        private static readonly Typeface Mono = new Typeface("Consolas");

        public NativeVcdWaveCanvas()
        {
            ClipToBounds = true;
        }

        public void SetDigitalTraces(string title, double[] timeNs, double[] inA, double[] yHaz, double[] ySafe)
        {
            _title = title ?? "IEEE 1364 VCD";
            _timeNs = timeNs ?? new double[0];
            _sigA = inA ?? new double[0];
            _sigHaz = yHaz ?? new double[0];
            _sigSafe = ySafe ?? new double[0];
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

            double left = 68.0, right = w - 12.0;
            double plotW = Math.Max(20.0, right - left);
            int n = Math.Min(_timeNs.Length, Math.Min(_sigA.Length, _sigHaz.Length));
            if (n < 2) return;

            for (int g = 0; g <= 6; g++)
            {
                double gx = left + plotW * g / 6.0;
                dc.DrawLine(GridPen, new Point(gx, 24), new Point(gx, h - 18));
                double tVal = _timeNs[Math.Min(n - 1, (int)((n - 1) * g / 6.0))];
                dc.DrawText(new FormattedText(tVal.ToString("F0", CultureInfo.InvariantCulture) + "ns", CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, Mono, 8.5, txt, dpi), new Point(gx - 10, h - 15));
            }

            double rowH = (h - 46.0) / 3.0;
            DrawLogicRow(dc, "IN A", _sigA, left, plotW, 28, rowH, SigPenA, txt, dpi, false);
            DrawLogicRow(dc, "Y_HAZ", _sigHaz, left, plotW, 28 + rowH, rowH, SigPenHaz, txt, dpi, true);
            DrawLogicRow(dc, "Y_SAFE", _sigSafe.Length == n ? _sigSafe : _sigA, left, plotW, 28 + 2 * rowH, rowH, SigPenSafe, txt, dpi, false);
        }

        private static void DrawLogicRow(DrawingContext dc, string name, double[] vals, double left, double plotW, double top, double rowH, Pen pen, Brush txt, double dpi, bool highlightLow)
        {
            int n = vals.Length;
            if (n < 2) return;
            dc.DrawText(new FormattedText(name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5, txt, dpi),
                new Point(8, top + rowH * 0.3));
            double yHi = top + 6.0, yLo = top + rowH - 8.0;

            var geo = new StreamGeometry();
            using (StreamGeometryContext g = geo.Open())
            {
                double prevY = vals[0] >= 0.5 ? yHi : yLo;
                g.BeginFigure(new Point(left, prevY), false, false);
                for (int i = 1; i < n; i++)
                {
                    double x = left + plotW * i / (n - 1);
                    double y = vals[i] >= 0.5 ? yHi : yLo;
                    if (Math.Abs(y - prevY) > 0.5) g.LineTo(new Point(x, prevY), true, false);
                    g.LineTo(new Point(x, y), true, false);
                    if (highlightLow && vals[i] < 0.5)
                        dc.DrawRectangle(GlitchFill, null, new Rect(x - 2, yHi, 4, yLo - yHi));
                    prevY = y;
                }
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }

        private static Brush Freeze(Brush b) { b.Freeze(); return b; }
        private static Pen FreezePen(Pen p) { p.Freeze(); return p; }
    }
}
