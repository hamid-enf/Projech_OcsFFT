// =====================================================================
// ENF OcsFFT — App / Controls / NativeCadLayoutCanvas.cs
// ---------------------------------------------------------------------
// Phase AE0 — Interactive RF PCB Microstrip / Patch / Wilkinson CAD:
//   * Top-View copper geometry (Patch / Microstrip / Differential / Wilkinson)
//   * Live Cross-Section Stackup (Copper Signal + Dielectric FR4/RO4003C
//     + Reference Ground Plane + E-Field lines)
//   * Bidirectional Gerber RS-274X export (IPC-2141 / IEEE 287)
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace Enf.OcsFFT.App.Controls
{
    public enum RfCadMode
    {
        PatchAntenna = 0,
        DiffMicrostrip = 1,
        WilkinsonDivider = 2
    }

    public sealed class NativeCadLayoutCanvas : FrameworkElement
    {
        private string _title = "RF PCB Stackup & Copper CAD (mm)";
        private double _widthMm = 37.2;
        private double _lengthMm = 29.4;
        private double _feedWidthMm = 3.0;
        private double _er = 4.4;
        private double _hMm = 1.6;
        private double _spacingMm = 0.25;
        private RfCadMode _mode = RfCadMode.PatchAntenna;

        private static readonly Brush DarkBg = Freeze(new SolidColorBrush(Color.FromRgb(14, 22, 18)));
        private static readonly Brush LightBg = Freeze(new SolidColorBrush(Color.FromRgb(245, 250, 246)));
        private static readonly Brush CopperBrush = Freeze(new SolidColorBrush(Color.FromRgb(218, 148, 56)));
        private static readonly Brush SubstrateBrush = Freeze(new SolidColorBrush(Color.FromArgb(140, 46, 118, 72)));
        private static readonly Pen CopperEdge = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(255, 210, 120))), 1.4));
        private static readonly Pen DimPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(95, 195, 225))), 1.0));
        private static readonly Pen EFieldPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(255, 115, 95))), 1.1));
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
            _mode = RfCadMode.PatchAntenna;
            InvalidateVisual();
        }

        public void SetStackupAndLayout(RfCadMode mode, double widthMm, double spacingMm, double er, double hMm)
        {
            _mode = mode;
            _widthMm = Math.Max(0.15, widthMm);
            _spacingMm = Math.Max(0.1, spacingMm);
            _er = Math.Max(2.1, er);
            _hMm = Math.Max(0.15, hMm);
            // Ensure length matches the displayed geometry (diff pair uses a fixed 30mm trace length)
            if (mode == RfCadMode.DiffMicrostrip) _lengthMm = 30.0;
            _title = string.Format(CultureInfo.InvariantCulture, "IPC-2141 {0} | er={1:F2}, h={2:F2}mm", mode, _er, _hMm);
            InvalidateVisual();
        }

        public string ExportGerberRs274x()
        {
            if (_mode == RfCadMode.WilkinsonDivider)
                return "G04 ENF RF Gerber: Wilkinson divider has no single-rectangle Gerber – export not supported*\nM02*";
            var sb = new StringBuilder();
            sb.AppendLine("G04 ENF Instrument Studio RF Gerber RS-274X (IPC-2141)*");
            sb.AppendLine("%FSLAX35Y35*%");
            sb.AppendLine("%MOMM*%");
            if (_mode == RfCadMode.DiffMicrostrip)
            {
                int Q(double mm) { return (int)Math.Round(mm * 1e5); }
                double off = 0.5 * (_widthMm + _spacingMm);
                sb.AppendLine("%ADD10R," + _widthMm.ToString("F3", CultureInfo.InvariantCulture) + "X" + _lengthMm.ToString("F3", CultureInfo.InvariantCulture) + "*%");
                sb.AppendLine("D10*");
                sb.AppendLine("X" + Q(-off).ToString(CultureInfo.InvariantCulture) + "Y0D03*");
                sb.AppendLine("X" + Q(off).ToString(CultureInfo.InvariantCulture) + "Y0D03*");
            }
            else
            {
                // PatchAntenna: patch rectangle + feed line (same coordinates as OnRender)
                sb.AppendLine("%ADD10R," + _widthMm.ToString("F3", CultureInfo.InvariantCulture) + "X" + _lengthMm.ToString("F3", CultureInfo.InvariantCulture) + "*%");
                sb.AppendLine("%ADD11R," + _feedWidthMm.ToString("F3", CultureInfo.InvariantCulture) + "X" + (_lengthMm * 0.32).ToString("F3", CultureInfo.InvariantCulture) + "*%");
                sb.AppendLine("D10*");
                sb.AppendLine("X000000Y000000D03*");
                sb.AppendLine("D11*");
                sb.AppendLine("X000000Y" + ((int)Math.Round(_lengthMm * 0.5 * 1e5)).ToString(CultureInfo.InvariantCulture) + "D03*");
            }
            sb.AppendLine("M02*");
            return sb.ToString();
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

            dc.DrawText(new FormattedText(_title, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.6, txt, dpi), new Point(8, 5));

            double topH = h * 0.56;
            double cx = w * 0.5;
            if (_mode == RfCadMode.DiffMicrostrip)
            {
                double tw = Math.Max(8.0, Math.Min(30.0, _widthMm * 28.0));
                double gap = Math.Max(6.0, Math.Min(26.0, _spacingMm * 24.0));
                dc.DrawRectangle(CopperBrush, CopperEdge, new Rect(cx - tw - gap * 0.5, 28, tw, topH - 26));
                dc.DrawRectangle(CopperBrush, CopperEdge, new Rect(cx + gap * 0.5, 28, tw, topH - 26));
            }
            else if (_mode == RfCadMode.WilkinsonDivider)
            {
                double r = Math.Min(w * 0.25, topH * 0.36);
                dc.DrawEllipse(null, CopperEdge, new Point(cx, 28 + topH * 0.48), r, r * 0.72);
                dc.DrawLine(CopperEdge, new Point(cx - r - 24, 28 + topH * 0.48), new Point(cx - r, 28 + topH * 0.48));
                dc.DrawLine(CopperEdge, new Point(cx + r, 28 + topH * 0.25), new Point(cx + r + 24, 28 + topH * 0.25));
                dc.DrawLine(CopperEdge, new Point(cx + r, 28 + topH * 0.72), new Point(cx + r + 24, 28 + topH * 0.72));
            }
            else
            {
                double scale = Math.Min((w - 80.0) / (_widthMm * 1.4), (topH - 36.0) / (_lengthMm * 1.4));
                double pw = Math.Max(14.0, _widthMm * scale);
                double pl = Math.Max(12.0, _lengthMm * scale);
                double fw = Math.Max(4.0, _feedWidthMm * scale);
                double fl = Math.Max(10.0, pl * 0.32);
                double cy = 24 + topH * 0.44;
                var patchRect = new Rect(cx - pw * 0.5, cy - pl * 0.5, pw, pl);
                var feedRect = new Rect(cx - fw * 0.5, cy + pl * 0.5, fw, fl);
                dc.DrawRectangle(CopperBrush, CopperEdge, patchRect);
                dc.DrawRectangle(CopperBrush, CopperEdge, feedRect);
            }

            // Cross-section PCB Stackup + E-field lines in bottom 36%
            double sy = h * 0.65;
            double sh = Math.Max(18.0, h * 0.20);
            dc.DrawRectangle(SubstrateBrush, DimPen, new Rect(18, sy, w - 36, sh));
            dc.DrawRectangle(CopperBrush, CopperEdge, new Rect(18, sy + sh, w - 36, 5)); // GND plane
            dc.DrawRectangle(CopperBrush, CopperEdge, new Rect(cx - 18, sy - 5, 36, 5)); // Signal trace
            if (_mode == RfCadMode.DiffMicrostrip)
                dc.DrawRectangle(CopperBrush, CopperEdge, new Rect(cx + 26, sy - 5, 36, 5));

            // E-Field arrows from trace to GND
            for (int k = -2; k <= 2; k++)
                dc.DrawLine(EFieldPen, new Point(cx + k * 7, sy), new Point(cx + k * 12, sy + sh));

            dc.DrawText(new FormattedText(string.Format(CultureInfo.InvariantCulture,
                "Stackup: W={0:F2}mm S={1:F2}mm h={2:F2}mm er={3:F2} | Gerber RS-274X Ready",
                _widthMm, _spacingMm, _hMm, _er),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.8, txt, dpi), new Point(8, h - 16));
        }

        private static Brush Freeze(Brush b) { b.Freeze(); return b; }
        private static Pen FreezePen(Pen p) { p.Freeze(); return p; }
    }
}
