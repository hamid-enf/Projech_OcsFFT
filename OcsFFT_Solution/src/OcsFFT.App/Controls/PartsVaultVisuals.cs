// =====================================================================
// ENF OcsFFT — App / Controls / PartsVaultVisuals.cs
// ---------------------------------------------------------------------
// 100% native WPF DrawingContext visuals for the Parts Vault instrument:
//   1. PartVisualPreviewControl — draws live IEC 60062 4/5-band axial
//      resistors + SMD chip markings, MLCC/electrolytic capacitors,
//      shielded inductors, SOT-23 / diode symbols, LQFP/SOIC IC packages,
//      and connector/module cards with specs & bin badge.
//   2. InventoryBarChartControl — crisp categorical SKU / stock bar chart
//      with healthy vs low/out-of-stock indicators.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Inventory;

namespace Enf.OcsFFT.App.Controls
{
    public sealed class PartVisualPreviewControl : FrameworkElement
    {
        private InventoryPartItem _part;
        private bool _fiveBandResistor;

        public PartVisualPreviewControl()
        {
            ClipToBounds = true;
            SnapsToDevicePixels = true;
        }

        public void SetPart(InventoryPartItem part, bool fiveBandResistor)
        {
            _part = part != null ? part.Clone() : null;
            _fiveBandResistor = fiveBandResistor;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 40 || h < 40) return;

            Brush bg = TryBrush("Brush.Input.Background", Color.FromRgb(27, 28, 33));
            Brush border = TryBrush("Brush.Border", Color.FromRgb(58, 61, 72));
            Brush text = TryBrush("Brush.Text", Color.FromRgb(230, 231, 235));
            Brush dim = TryBrush("Brush.TextDim", Color.FromRgb(154, 157, 168));

            dc.DrawRoundedRectangle(bg, new Pen(border, 1.0), new Rect(0.5, 0.5, w - 1, h - 1), 6, 6);

            if (_part == null)
            {
                DrawCenteredText(dc, "Select or type a component to preview package & markings",
                    new Rect(10, 0, w - 20, h), 11.5, dim, false);
                return;
            }

            CategorySpecProfile profile = EngineeringValueParser.GetProfile(_part.Category);
            Color catColor = ParseColor(profile.AccentHex, Color.FromRgb(63, 140, 255));
            var catBrush = new SolidColorBrush(catColor);
            catBrush.Freeze();

            // Header badge + SKU + health pill
            dc.DrawRoundedRectangle(catBrush, null, new Rect(10, 8, 44, 18), 4, 4);
            DrawCenteredText(dc, profile.ShortBadge, new Rect(10, 8, 44, 18), 10, Brushes.White, true);

            string title = string.IsNullOrWhiteSpace(_part.ValueText) ? _part.Name : _part.ValueText;
            if (string.IsNullOrWhiteSpace(title)) title = "New Part";
            DrawText(dc, title, new Point(62, 8), 13, text, true);

            string sub = string.IsNullOrWhiteSpace(_part.Package) ? _part.PartNumber : (_part.Package + "  ·  " + _part.Location);
            if (!string.IsNullOrWhiteSpace(sub))
            {
                DrawText(dc, sub.Trim(' ', '·'), new Point(62, 25), 10.5, dim, false);
            }

            // Stock health pill top-right
            Color healthColor = _part.Health == StockHealth.OutOfStock
                ? Color.FromRgb(224, 108, 108)
                : (_part.Health == StockHealth.LowStock ? Color.FromRgb(240, 180, 88) : Color.FromRgb(95, 191, 135));
            var healthBrush = new SolidColorBrush(Color.FromArgb(40, healthColor.R, healthColor.G, healthColor.B));
            var healthStroke = new SolidColorBrush(healthColor);
            healthBrush.Freeze();
            healthStroke.Freeze();
            string qtyText = _part.Quantity.ToString(CultureInfo.InvariantCulture) + " pcs";
            dc.DrawRoundedRectangle(healthBrush, new Pen(healthStroke, 1), new Rect(w - 76, 9, 66, 20), 9, 9);
            DrawCenteredText(dc, qtyText, new Rect(w - 76, 9, 66, 20), 10.5, healthStroke, true);

            Rect canvasRect = new Rect(10, 44, w - 20, Math.Max(30, h - 54));

            if (_part.Category == PartCategory.Resistor)
            {
                DrawResistorVisual(dc, canvasRect, text, dim);
            }
            else if (_part.Category == PartCategory.Capacitor)
            {
                DrawCapacitorVisual(dc, canvasRect, catColor, text, dim);
            }
            else if (_part.Category == PartCategory.Inductor)
            {
                DrawInductorVisual(dc, canvasRect, catColor, text, dim);
            }
            else if (_part.Category == PartCategory.Semiconductor)
            {
                DrawSemiconductorVisual(dc, canvasRect, catColor, text, dim);
            }
            else if (_part.Category == PartCategory.IcAndMcu)
            {
                DrawIcVisual(dc, canvasRect, catColor, text, dim);
            }
            else
            {
                DrawGenericPartVisual(dc, canvasRect, catColor, text, dim);
            }
        }

        private void DrawResistorVisual(DrawingContext dc, Rect r, Brush text, Brush dim)
        {
            double ohms = double.IsNaN(_part.NormalizedValue) || _part.NormalizedValue <= 0
                ? EngineeringValueParser.TryParseEngineeringValue(_part.ValueText)
                : _part.NormalizedValue;
            ResistorColorSpec spec = EngineeringValueParser.ComputeResistorColorBands(ohms, _part.Tolerance, _fiveBandResistor);

            // Left 62%: Axial resistor with IEC 60062 colour bands
            double axW = Math.Min(r.Width * 0.62, 230);
            double cy = r.Top + r.Height * 0.42;
            double leadLeft = r.Left + 8;
            double bodyLeft = leadLeft + 26;
            double bodyW = Math.Max(90, axW - 56);
            double bodyH = 26;

            var leadPen = new Pen(new SolidColorBrush(Color.FromRgb(185, 192, 204)), 3.0);
            leadPen.Freeze();
            dc.DrawLine(leadPen, new Point(leadLeft, cy), new Point(bodyLeft + bodyW + 26, cy));

            Color bodyColor = _fiveBandResistor ? Color.FromRgb(74, 144, 196) : Color.FromRgb(217, 188, 138);
            var bodyBrush = new LinearGradientBrush(
                Color.FromArgb(255, (byte)Math.Min(255, bodyColor.R + 22), (byte)Math.Min(255, bodyColor.G + 22), (byte)Math.Min(255, bodyColor.B + 22)),
                Color.FromArgb(255, (byte)Math.Max(0, bodyColor.R - 30), (byte)Math.Max(0, bodyColor.G - 30), (byte)Math.Max(0, bodyColor.B - 30)),
                90);
            bodyBrush.Freeze();
            dc.DrawRoundedRectangle(bodyBrush, new Pen(new SolidColorBrush(Color.FromArgb(140, 20, 20, 25)), 1),
                new Rect(bodyLeft, cy - bodyH * 0.5, bodyW, bodyH), 7, 7);

            if (spec.Valid && spec.Bands.Length >= 4)
            {
                int n = spec.Bands.Length;
                double bandW = Math.Max(6, bodyW / (n * 2.1));
                double firstX = bodyLeft + bodyW * 0.14;
                double step = (bodyW * 0.58) / Math.Max(1, n - 2);
                for (int i = 0; i < n; i++)
                {
                    double bx = (i == n - 1) ? (bodyLeft + bodyW * 0.82) : (firstX + i * step);
                    Color bc = ParseColor(EngineeringValueParser.ColorHex(spec.Bands[i]), Colors.Gray);
                    var bBrush = new SolidColorBrush(bc);
                    bBrush.Freeze();
                    dc.DrawRectangle(bBrush, null, new Rect(bx, cy - bodyH * 0.5 + 1, bandW, bodyH - 2));
                }

                DrawText(dc, spec.Summary, new Point(r.Left + 4, r.Bottom - 16), 10, dim, false);
            }
            else
            {
                DrawCenteredText(dc, "Enter Ohm value (e.g. 4k7, 10k, 49.9)",
                    new Rect(bodyLeft, cy - bodyH * 0.5, bodyW, bodyH), 9.5, Brushes.Black, true);
            }

            // Right 35%: SMD chip preview
            double smdLeft = r.Left + axW + 14;
            double smdW = Math.Max(64, r.Right - smdLeft - 6);
            double chipW = Math.Min(68, smdW - 8);
            double chipH = 28;
            double chipX = smdLeft + (smdW - chipW) * 0.5;
            double chipY = cy - chipH * 0.5;

            var padBrush = new SolidColorBrush(Color.FromRgb(204, 210, 220));
            padBrush.Freeze();
            dc.DrawRoundedRectangle(padBrush, null, new Rect(chipX, chipY, chipW, chipH), 3, 3);

            var chipBody = new SolidColorBrush(Color.FromRgb(30, 32, 38));
            chipBody.Freeze();
            dc.DrawRectangle(chipBody, null, new Rect(chipX + 9, chipY + 1, chipW - 18, chipH - 2));

            DrawCenteredText(dc, spec.Valid ? spec.SmdCode : "---",
                new Rect(chipX + 9, chipY + 1, chipW - 18, chipH - 2), 11, Brushes.White, true);
            DrawCenteredText(dc, "SMD Code", new Rect(smdLeft, chipY + chipH + 2, smdW, 14), 9.5, dim, false);
        }

        private void DrawCapacitorVisual(DrawingContext dc, Rect r, Color accent, Brush text, Brush dim)
        {
            double cx = r.Left + r.Width * 0.28;
            double cy = r.Top + r.Height * 0.45;
            var pen = new Pen(new SolidColorBrush(accent), 2.4);
            pen.Freeze();

            // Schematic capacitor symbol
            dc.DrawLine(pen, new Point(cx - 34, cy), new Point(cx - 7, cy));
            dc.DrawLine(pen, new Point(cx - 7, cy - 16), new Point(cx - 7, cy + 16));
            dc.DrawLine(pen, new Point(cx + 7, cy - 16), new Point(cx + 7, cy + 16));
            dc.DrawLine(pen, new Point(cx + 7, cy), new Point(cx + 34, cy));

            // MLCC ceramic chip rendering
            double chipX = r.Left + r.Width * 0.56;
            double chipY = cy - 13;
            var term = new SolidColorBrush(Color.FromRgb(200, 206, 218));
            var cer = new SolidColorBrush(Color.FromRgb(186, 128, 72));
            term.Freeze(); cer.Freeze();
            dc.DrawRoundedRectangle(term, null, new Rect(chipX, chipY, 64, 26), 3, 3);
            dc.DrawRectangle(cer, null, new Rect(chipX + 9, chipY + 1, 46, 24));
            DrawCenteredText(dc, string.IsNullOrWhiteSpace(_part.Tolerance) ? "MLCC" : _part.Tolerance,
                new Rect(chipX + 9, chipY + 1, 46, 24), 10, Brushes.White, true);

            string info = (_part.PowerOrVoltageRating ?? "") + "  ·  " + (_part.SecondarySpec ?? "");
            DrawText(dc, info.Trim(' ', '·'), new Point(r.Left + 8, r.Bottom - 16), 10, dim, false);
        }

        private void DrawInductorVisual(DrawingContext dc, Rect r, Color accent, Brush text, Brush dim)
        {
            double x0 = r.Left + 24;
            double cy = r.Top + r.Height * 0.46;
            var pen = new Pen(new SolidColorBrush(accent), 2.3);
            pen.Freeze();

            dc.DrawLine(pen, new Point(x0, cy), new Point(x0 + 18, cy));
            var geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                ctx.BeginFigure(new Point(x0 + 18, cy), false, false);
                for (int i = 0; i < 4; i++)
                {
                    double sx = x0 + 18 + i * 18;
                    ctx.ArcTo(new Point(sx + 18, cy), new Size(9, 12), 0, false, SweepDirection.Clockwise, true, false);
                }
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);
            dc.DrawLine(pen, new Point(x0 + 90, cy), new Point(x0 + 110, cy));

            // Ferrite core bars above coil
            var corePen = new Pen(dim, 1.5);
            corePen.Freeze();
            dc.DrawLine(corePen, new Point(x0 + 18, cy - 16), new Point(x0 + 90, cy - 16));
            dc.DrawLine(corePen, new Point(x0 + 18, cy - 20), new Point(x0 + 90, cy - 20));

            double bx = r.Left + r.Width * 0.58;
            var ferrite = new SolidColorBrush(Color.FromRgb(64, 68, 78));
            ferrite.Freeze();
            dc.DrawRoundedRectangle(ferrite, new Pen(new SolidColorBrush(accent), 1.2), new Rect(bx, cy - 17, 56, 34), 6, 6);
            DrawCenteredText(dc, string.IsNullOrWhiteSpace(_part.ValueText) ? "L" : _part.ValueText,
                new Rect(bx, cy - 17, 56, 34), 10.5, Brushes.White, true);

            string info = (_part.PowerOrVoltageRating ?? "") + "  ·  " + (_part.SecondarySpec ?? "");
            DrawText(dc, info.Trim(' ', '·'), new Point(r.Left + 8, r.Bottom - 16), 10, dim, false);
        }

        private void DrawSemiconductorVisual(DrawingContext dc, Rect r, Color accent, Brush text, Brush dim)
        {
            double cx = r.Left + r.Width * 0.27;
            double cy = r.Top + r.Height * 0.45;
            var pen = new Pen(new SolidColorBrush(accent), 2.2);
            pen.Freeze();

            // SOT-23 / Transistor circle + diode triangle
            dc.DrawEllipse(null, pen, new Point(cx, cy), 22, 22);
            dc.DrawLine(pen, new Point(cx - 32, cy), new Point(cx - 8, cy));
            dc.DrawLine(pen, new Point(cx - 8, cy - 11), new Point(cx - 8, cy + 11));
            dc.DrawLine(pen, new Point(cx - 8, cy - 5), new Point(cx + 12, cy - 14));
            dc.DrawLine(pen, new Point(cx - 8, cy + 5), new Point(cx + 12, cy + 14));

            double px = r.Left + r.Width * 0.54;
            var pkgBrush = new SolidColorBrush(Color.FromRgb(42, 46, 56));
            var pinBrush = new SolidColorBrush(Color.FromRgb(196, 202, 214));
            pkgBrush.Freeze(); pinBrush.Freeze();
            dc.DrawRectangle(pinBrush, null, new Rect(px + 6, cy - 18, 10, 6));
            dc.DrawRectangle(pinBrush, null, new Rect(px + 38, cy - 18, 10, 6));
            dc.DrawRectangle(pinBrush, null, new Rect(px + 22, cy + 12, 10, 6));
            dc.DrawRoundedRectangle(pkgBrush, new Pen(new SolidColorBrush(accent), 1), new Rect(px, cy - 12, 54, 24), 3, 3);
            DrawCenteredText(dc, string.IsNullOrWhiteSpace(_part.Package) ? "SOT-23" : _part.Package,
                new Rect(px, cy - 12, 54, 24), 9.5, Brushes.White, true);

            string info = (_part.PowerOrVoltageRating ?? "") + "  ·  " + (_part.SecondarySpec ?? "");
            DrawText(dc, info.Trim(' ', '·'), new Point(r.Left + 8, r.Bottom - 16), 10, dim, false);
        }

        private void DrawIcVisual(DrawingContext dc, Rect r, Color accent, Brush text, Brush dim)
        {
            double cx = r.Left + r.Width * 0.5;
            double cy = r.Top + r.Height * 0.44;
            double cw = Math.Min(150, r.Width - 60);
            double ch = 36;
            double left = cx - cw * 0.5;
            double top = cy - ch * 0.5;

            var pinBrush = new SolidColorBrush(Color.FromRgb(196, 204, 218));
            pinBrush.Freeze();
            int pins = 8;
            double spacing = (cw - 16) / (pins - 1);
            for (int i = 0; i < pins; i++)
            {
                double px = left + 8 + i * spacing;
                dc.DrawRectangle(pinBrush, null, new Rect(px - 2, top - 6, 4, 6));
                dc.DrawRectangle(pinBrush, null, new Rect(px - 2, top + ch, 4, 6));
            }

            var icBody = new SolidColorBrush(Color.FromRgb(36, 40, 50));
            icBody.Freeze();
            dc.DrawRoundedRectangle(icBody, new Pen(new SolidColorBrush(accent), 1.3), new Rect(left, top, cw, ch), 4, 4);
            dc.DrawEllipse(new SolidColorBrush(accent), null, new Point(left + 9, top + 9), 2.5, 2.5);

            string label = string.IsNullOrWhiteSpace(_part.PartNumber) ? _part.Name : _part.PartNumber;
            DrawCenteredText(dc, label, new Rect(left + 12, top + 2, cw - 16, ch - 4), 10.5, Brushes.White, true);

            string info = (_part.Tolerance ?? "") + "  ·  " + (_part.SecondarySpec ?? "");
            DrawText(dc, info.Trim(' ', '·'), new Point(r.Left + 8, r.Bottom - 16), 10, dim, false);
        }

        private void DrawGenericPartVisual(DrawingContext dc, Rect r, Color accent, Brush text, Brush dim)
        {
            double boxW = Math.Min(210, r.Width - 24);
            double boxH = 38;
            double left = r.Left + (r.Width - boxW) * 0.5;
            double top = r.Top + (r.Height - boxH) * 0.4;

            var cardBrush = new SolidColorBrush(Color.FromRgb(40, 44, 54));
            cardBrush.Freeze();
            dc.DrawRoundedRectangle(cardBrush, new Pen(new SolidColorBrush(accent), 1.3), new Rect(left, top, boxW, boxH), 6, 6);

            string label = string.IsNullOrWhiteSpace(_part.PartNumber) ? _part.Name : _part.PartNumber;
            DrawCenteredText(dc, label, new Rect(left + 6, top, boxW - 12, boxH), 11, Brushes.White, true);

            string info = (_part.PowerOrVoltageRating ?? "") + "  ·  " + (_part.SecondarySpec ?? "");
            DrawText(dc, info.Trim(' ', '·'), new Point(r.Left + 8, r.Bottom - 16), 10, dim, false);
        }

        private Brush TryBrush(string key, Color fallback)
        {
            object res = TryFindResource(key);
            var b = res as Brush;
            if (b != null) return b;
            var s = new SolidColorBrush(fallback);
            s.Freeze();
            return s;
        }

        private static Color ParseColor(string hex, Color fallback)
        {
            try
            {
                object obj = ColorConverter.ConvertFromString(hex);
                if (obj is Color) return (Color)obj;
            }
            catch (Exception) { }
            return fallback;
        }

        private void DrawText(DrawingContext dc, string text, Point pt, double size, Brush brush, bool bold)
        {
            if (string.IsNullOrEmpty(text)) return;
            var ft = new FormattedText(
                text,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
                size,
                brush,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(ft, pt);
        }

        private void DrawCenteredText(DrawingContext dc, string text, Rect box, double size, Brush brush, bool bold)
        {
            if (string.IsNullOrEmpty(text)) return;
            var ft = new FormattedText(
                text,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
                size,
                brush,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            ft.MaxTextWidth = Math.Max(10, box.Width - 4);
            ft.Trimming = TextTrimming.CharacterEllipsis;
            ft.MaxLineCount = 1;
            double x = box.Left + Math.Max(2, (box.Width - ft.Width) * 0.5);
            double y = box.Top + Math.Max(0, (box.Height - ft.Height) * 0.5);
            dc.DrawText(ft, new Point(x, y));
        }
    }

    public sealed class InventoryBarChartControl : FrameworkElement
    {
        private VaultSummary _summary;

        public InventoryBarChartControl()
        {
            ClipToBounds = true;
            SnapsToDevicePixels = true;
        }

        public void SetSummary(VaultSummary summary)
        {
            _summary = summary;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 60 || h < 36) return;

            Brush bg = TryBrush("Brush.Input.Background", Color.FromRgb(27, 28, 33));
            Brush border = TryBrush("Brush.Border", Color.FromRgb(58, 61, 72));
            Brush dim = TryBrush("Brush.TextDim", Color.FromRgb(154, 157, 168));
            Brush text = TryBrush("Brush.Text", Color.FromRgb(230, 231, 235));

            dc.DrawRoundedRectangle(bg, new Pen(border, 1), new Rect(0.5, 0.5, w - 1, h - 1), 6, 6);

            if (_summary == null || _summary.TotalSkus == 0)
            {
                DrawLabel(dc, "Category Distribution (empty)", new Point(10, h * 0.5 - 8), 11, dim, false);
                return;
            }

            IReadOnlyList<CategorySpecProfile> profiles = EngineeringValueParser.AllProfiles;
            int maxSkus = 1;
            for (int i = 0; i < profiles.Count; i++)
            {
                int c;
                if (_summary.SkuCountByCategory.TryGetValue(profiles[i].Category, out c) && c > maxSkus)
                {
                    maxSkus = c;
                }
            }

            double padL = 8;
            double padR = 8;
            double top = 8;
            double bottom = h - 18;
            double barAreaH = Math.Max(14, bottom - top - 12);
            double slotW = (w - padL - padR) / profiles.Count;
            double barW = Math.Max(10, Math.Min(28, slotW - 8));

            for (int i = 0; i < profiles.Count; i++)
            {
                CategorySpecProfile p = profiles[i];
                int skuCount = 0;
                _summary.SkuCountByCategory.TryGetValue(p.Category, out skuCount);
                double frac = (double)skuCount / maxSkus;
                double barH = Math.Max(skuCount > 0 ? 4 : 1, frac * barAreaH);
                double bx = padL + i * slotW + (slotW - barW) * 0.5;
                double by = bottom - barH;

                Color c = ParseColor(p.AccentHex, Colors.SteelBlue);
                var fill = new SolidColorBrush(skuCount > 0 ? c : Color.FromArgb(60, c.R, c.G, c.B));
                fill.Freeze();
                dc.DrawRoundedRectangle(fill, null, new Rect(bx, by, barW, barH), 3, 3);

                if (skuCount > 0)
                {
                    DrawCentered(dc, skuCount.ToString(CultureInfo.InvariantCulture),
                        new Rect(bx - 4, by - 13, barW + 8, 12), 9.5, text, true);
                }
                DrawCentered(dc, p.ShortBadge, new Rect(padL + i * slotW, bottom + 1, slotW, 14), 9, dim, false);
            }
        }

        private Brush TryBrush(string key, Color fallback)
        {
            object res = TryFindResource(key);
            var b = res as Brush;
            if (b != null) return b;
            var s = new SolidColorBrush(fallback);
            s.Freeze();
            return s;
        }

        private static Color ParseColor(string hex, Color fallback)
        {
            try
            {
                object obj = ColorConverter.ConvertFromString(hex);
                if (obj is Color) return (Color)obj;
            }
            catch (Exception) { }
            return fallback;
        }

        private void DrawLabel(DrawingContext dc, string text, Point pt, double size, Brush brush, bool bold)
        {
            var ft = new FormattedText(
                text,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
                size,
                brush,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(ft, pt);
        }

        private void DrawCentered(DrawingContext dc, string text, Rect box, double size, Brush brush, bool bold)
        {
            var ft = new FormattedText(
                text,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
                size,
                brush,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            double x = box.Left + (box.Width - ft.Width) * 0.5;
            double y = box.Top + (box.Height - ft.Height) * 0.5;
            dc.DrawText(ft, new Point(x, y));
        }
    }
}
