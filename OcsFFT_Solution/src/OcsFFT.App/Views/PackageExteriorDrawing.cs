using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.App.Lab;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>Editor preview of the closed outside, not a physical cross section.</summary>
    internal static class PackageExteriorDrawing
    {
        public static void Draw(FrameworkElement owner, DrawingContext dc, PartFootprint footprint)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(18, 26, 37)), null,
                new Rect(0, 0, Math.Max(0, owner.ActualWidth), Math.Max(0, owner.ActualHeight)));
            Text(owner, dc, "Closed exterior package", 20, 16, Brushes.White);
            if(footprint == null)
            {
                Text(owner, dc, "Review the physical inputs to display the independent package.", 20, 50, Brushes.LightGray);
                return;
            }
            if(owner.ActualWidth < 100 || owner.ActualHeight < 120) return;
            var exterior = PackageExterior.For(footprint);
            double availableWidth = Math.Max(20, owner.ActualWidth - 100);
            double availableHeight = Math.Max(20, owner.ActualHeight - 210);
            double horizontal = Math.Max(footprint.PinPitchM, footprint.BodyLengthM);
            double scale = Math.Min(availableWidth / horizontal, availableHeight / footprint.BodyHeightM);
            double cx = owner.ActualWidth * .5;
            double cy = 75 + availableHeight * .5;
            double width = exterior.Length * scale;
            double height = exterior.Height * scale;
            var body = new Rect(cx - width * .5, cy - height * .5, width, height);
            var rim = new Pen(new SolidColorBrush(Color.FromRgb(141, 157, 174)), 1);
            var paint = new LinearGradientBrush(Color.FromRgb(112, 142, 177), Color.FromRgb(40, 60, 88), 25);
            var lead = new Pen(Brushes.Silver, Math.Max(1, footprint.LeadDiameterM * scale));
            foreach(int sign in new[] {-1, 1})
            {
                double terminalX = cx + sign * footprint.PinPitchM * scale * .5;
                if(footprint.AxialLeads)
                    dc.DrawLine(lead, new Point(cx + sign * width * .45, cy), new Point(terminalX, cy));
                else
                {
                    double exit = cx + sign * Math.Min(width * .3, footprint.PinPitchM * scale * .5);
                    var path = new StreamGeometry();
                    using(var context = path.Open())
                    {
                        context.BeginFigure(new Point(exit, body.Bottom - 2), false, false);
                        context.LineTo(new Point(exit, body.Bottom + 14), true, false);
                        context.LineTo(new Point(terminalX, body.Bottom + 22), true, false);
                        context.LineTo(new Point(terminalX, body.Bottom + 43), true, false);
                    }
                    dc.DrawGeometry(null, lead, path);
                }
            }
            if(exterior.HasCarrier)
            {
                var board = new Rect(cx - width * .5, body.Bottom - height * .12, width, height * .12 + 4);
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(31, 99, 73)), rim, board, 2, 2);
                body = new Rect(cx - width * .41, body.Top + height * .06, width * .82, height * .82);
            }
            if(exterior.Shape == PackageExteriorShape.CoatedDisc)
                dc.DrawEllipse(paint, rim, new Point(cx, cy), width * .5, height * .5);
            else
            {
                double radius = Math.Min(body.Width, body.Height) * .12;
                dc.DrawRoundedRectangle(paint, rim, body, radius, radius);
                if(exterior.Shape == PackageExteriorShape.UprightCan || exterior.Shape == PackageExteriorShape.CarrierCan)
                {
                    double cap = Math.Min(body.Width * .18, body.Height * .1);
                    dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(161, 170, 180)), rim,
                        new Point(cx, body.Top + cap), body.Width * .48, cap);
                }
            }
            var ink = new Pen(Brushes.LightGray, 1.3);
            dc.DrawLine(ink, new Point(cx - width * .16, cy - height * .05), new Point(cx + width * .16, cy - height * .05));
            dc.DrawLine(ink, new Point(cx - width * .16, cy + height * .07), new Point(cx + width * .05, cy + height * .07));
            double footer = Math.Max(115, owner.ActualHeight - 105);
            Text(owner, dc, footprint.PackageId + " · " + footprint.Style, 20, footer, Brushes.White);
            Text(owner, dc, string.Format(CultureInfo.InvariantCulture,
                "Declared outside: {0:G4} × {1:G4} × {2:G4} mm; terminal pitch {3:G4} mm",
                exterior.Length * 1000, exterior.Width * 1000, exterior.Height * 1000, footprint.PinPitchM * 1000),
                20, footer + 27, Brushes.LightGray);
            Text(owner, dc, "External view only. Material, charge and internal construction remain in the physical model and numerical reports.",
                20, footer + 54, Brushes.LightGray);
        }

        private static void Text(FrameworkElement owner, DrawingContext dc, string text, double x, double y, Brush brush)
        {
            var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 13, brush, VisualTreeHelper.GetDpi(owner).PixelsPerDip);
            formatted.MaxTextWidth = Math.Max(20, owner.ActualWidth - x - 20);
            dc.DrawText(formatted, new Point(x, y));
        }
    }
}
