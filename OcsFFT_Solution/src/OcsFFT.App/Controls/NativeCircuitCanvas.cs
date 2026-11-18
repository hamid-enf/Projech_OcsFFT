// =====================================================================
// ENF OcsFFT — App / Controls / NativeCircuitCanvas.cs
// ---------------------------------------------------------------------
// Interactive Visual Schematic & Guided Breadboard Probe Canvas:
//   * Multi-topology schematics (RC/RLC, OpAmp AFE, Wheatstone Bridge,
//     NE555 Astable Timer, MOSFET H-Bridge Motor Driver)
//   * Theme-synchronized Light/Dark palette
//   * Live node voltage badges and directional current flow arrows
//   * Clickable probe nodes (Node A / Node B) emitting ProbeNodeChanged
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Enf.OcsFFT.App.Controls
{
    public enum CircuitTopologyKind
    {
        RcSeries = 0,
        OpAmpInverting = 1,
        WheatstoneBridge = 2,
        Ne555Astable = 3,
        MosfetHBridge = 4,
        BreadboardPhysical = 5
    }

    public sealed class NativeCircuitCanvas : FrameworkElement
    {
        private string _title = "Circuit Topology & Live Probes";
        private string _componentLabel = "R1=1kΩ · C1=100nF";
        private double _vinVolts = 5.0;
        private double _nodeBVolts = 3.3;
        private double _currentMa = 1.7;
        private int _selectedProbe = 1; // 0=Vin, 1=Vout
        private CircuitTopologyKind _topology = CircuitTopologyKind.RcSeries;
        private double _flowPhase;
        private Rect _probeAHit = Rect.Empty;
        private Rect _probeBHit = Rect.Empty;

        private static readonly Brush BgBrush = Freeze(new SolidColorBrush(Color.FromRgb(14, 19, 28)));
        private static readonly Brush LightBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(250, 252, 255)));
        private static readonly Pen WirePen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(78, 201, 212))), 2.0));
        private static readonly Pen LightWirePen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(26, 118, 175))), 2.0));
        private static readonly Pen CompPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(242, 194, 78))), 2.0));
        private static readonly Pen LightCompPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(185, 115, 20))), 2.0));
        private static readonly Brush NodeBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 148, 48)));
        private static readonly Brush ActiveProbeBrush = Freeze(new SolidColorBrush(Color.FromRgb(64, 220, 134)));
        private static readonly Brush LightActiveProbeBrush = Freeze(new SolidColorBrush(Color.FromRgb(18, 145, 76)));
        private static readonly Brush TextBrush = Freeze(new SolidColorBrush(Color.FromRgb(220, 230, 242)));
        private static readonly Brush LightTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(24, 32, 44)));
        private static readonly Typeface Mono = new Typeface("Consolas");
        private static readonly Typeface Ui = new Typeface("Segoe UI");

        public event EventHandler ProbeNodeChanged;
        public int SelectedProbeIndex { get { return _selectedProbe; } }

        public NativeCircuitCanvas()
        {
            ClipToBounds = true;
            Focusable = true;
        }

        private static bool IsLightThemeActive()
        {
            try
            {
                if (Application.Current != null && Application.Current.Resources["Brush.Window"] is SolidColorBrush b)
                {
                    Color c = b.Color;
                    return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) > 140.0;
                }
            }
            catch { }
            return false;
        }

        public void SetCircuitState(string title, string compLabel, double vinV, double voutV, double currentMa,
            CircuitTopologyKind topology = CircuitTopologyKind.RcSeries)
        {
            _title = title ?? "Circuit";
            _componentLabel = compLabel ?? "";
            _vinVolts = vinV;
            _nodeBVolts = voutV;
            _currentMa = currentMa;
            _topology = topology;
            _flowPhase = (_flowPhase + 0.22) % 1.0;
            InvalidateVisual();
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
        {
            return new PointHitTestResult(this, hitTestParameters.HitPoint);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 60 || h < 50) return;

            bool light = IsLightThemeActive();
            Brush bgB = light ? LightBgBrush : BgBrush;
            Brush txtB = light ? LightTextBrush : TextBrush;
            Brush actB = light ? LightActiveProbeBrush : ActiveProbeBrush;
            Pen wPen = light ? LightWirePen : WirePen;
            Pen cPen = light ? LightCompPen : CompPen;

            dc.DrawRectangle(bgB, null, new Rect(0, 0, w, h));
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            dc.DrawText(new FormattedText(_title + "  [" + _componentLabel + "]", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Ui, 10.5, txtB, dpi), new Point(8, 6));

            double yTop = h * 0.44;
            double yGnd = h * 0.78;
            double xSrc = w * 0.14;
            double xNodeA = w * 0.30;
            double xNodeB = w * 0.68;
            double xLoad = w * 0.85;

            dc.DrawLine(wPen, new Point(xSrc, yGnd), new Point(xLoad, yGnd));
            dc.DrawLine(wPen, new Point(xSrc, yTop), new Point(xSrc, yGnd));
            dc.DrawEllipse(bgB, cPen, new Point(xSrc, (yTop + yGnd) * 0.5), 14, 14);
            dc.DrawText(new FormattedText("Vs", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5, txtB, dpi),
                new Point(xSrc - 7, (yTop + yGnd) * 0.5 - 6));

            if (_topology == CircuitTopologyKind.OpAmpInverting)
            {
                dc.DrawLine(wPen, new Point(xSrc, yTop), new Point(xNodeA + 15, yTop));
                dc.DrawRectangle(bgB, cPen, new Rect(xNodeA + 15, yTop - 8, 46, 16));
                dc.DrawText(new FormattedText("Rin", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.5, txtB, dpi),
                    new Point(xNodeA + 28, yTop - 6));
                double xAmp = (xNodeA + xNodeB) * 0.5 + 15;
                var tri = new StreamGeometry();
                using (StreamGeometryContext g = tri.Open())
                {
                    g.BeginFigure(new Point(xAmp, yTop - 18), true, true);
                    g.LineTo(new Point(xAmp + 42, yTop + 4), true, false);
                    g.LineTo(new Point(xAmp, yTop + 26), true, false);
                }
                tri.Freeze();
                dc.DrawGeometry(bgB, cPen, tri);
                dc.DrawLine(wPen, new Point(xAmp + 42, yTop + 4), new Point(xLoad, yTop + 4));
                dc.DrawLine(wPen, new Point(xNodeA + 61, yTop), new Point(xAmp, yTop));
                dc.DrawLine(wPen, new Point(xAmp - 12, yTop - 28), new Point(xNodeB, yTop - 28));
                dc.DrawRectangle(bgB, cPen, new Rect(xAmp - 4, yTop - 36, 40, 14));
                dc.DrawText(new FormattedText("Rf", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.5, txtB, dpi),
                    new Point(xAmp + 10, yTop - 35));
            }
            else if (_topology == CircuitTopologyKind.WheatstoneBridge)
            {
                double xMid = (xNodeA + xNodeB) * 0.5;
                double yMid = (yTop + yGnd) * 0.5;
                dc.DrawLine(wPen, new Point(xSrc, yTop), new Point(xMid, yTop - 16));
                dc.DrawLine(wPen, new Point(xMid, yTop - 16), new Point(xNodeB, yMid));
                dc.DrawLine(wPen, new Point(xMid, yTop - 16), new Point(xNodeA, yMid));
                dc.DrawLine(wPen, new Point(xNodeA, yMid), new Point(xMid, yGnd));
                dc.DrawLine(wPen, new Point(xNodeB, yMid), new Point(xMid, yGnd));
                dc.DrawLine(wPen, new Point(xNodeA, yMid), new Point(xNodeB, yMid));
                dc.DrawText(new FormattedText("R1/R2/R3/Rx", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.5, txtB, dpi),
                    new Point(xMid - 32, yMid - 14));
            }
            else if (_topology == CircuitTopologyKind.Ne555Astable || _topology == CircuitTopologyKind.MosfetHBridge)
            {
                string icTag = _topology == CircuitTopologyKind.Ne555Astable ? "NE555 IC" : "H-BRIDGE";
                dc.DrawLine(wPen, new Point(xSrc, yTop), new Point(xNodeA + 18, yTop));
                dc.DrawRectangle(bgB, cPen, new Rect(xNodeA + 22, yTop - 18, xNodeB - xNodeA - 52, 46));
                dc.DrawText(new FormattedText(icTag, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5, txtB, dpi),
                    new Point((xNodeA + xNodeB) * 0.5 - 26, yTop - 2));
                dc.DrawLine(wPen, new Point(xNodeB - 30, yTop + 4), new Point(xLoad, yTop + 4));
            }
            else if (_topology == CircuitTopologyKind.BreadboardPhysical)
            {
                // Physical Breadboard: +/- power rails, central DIP channel, hole grid, 4-band resistor & LED
                double bx = w * 0.08, by = 26, bw = w * 0.84, bh = h - 50;
                Brush boardFill = light ? Freeze(new SolidColorBrush(Color.FromRgb(236, 238, 232)))
                                        : Freeze(new SolidColorBrush(Color.FromRgb(32, 40, 52)));
                dc.DrawRectangle(boardFill, cPen, new Rect(bx, by, bw, bh));
                var railRed = FreezePen(new Pen(Brushes.IndianRed, 2.0));
                var railBlue = FreezePen(new Pen(Brushes.DodgerBlue, 2.0));
                dc.DrawLine(railRed, new Point(bx + 10, by + 12), new Point(bx + bw - 10, by + 12));
                dc.DrawLine(railBlue, new Point(bx + 10, by + bh - 12), new Point(bx + bw - 10, by + bh - 12));
                dc.DrawRectangle(bgB, null, new Rect(bx + 8, by + bh * 0.46, bw - 16, 10));

                Brush holeB = light ? Brushes.SlateGray : Brushes.DimGray;
                int cols = 16;
                for (int c = 0; c < cols; c++)
                {
                    double hx = bx + 18 + c * ((bw - 36) / Math.Max(1, cols - 1));
                    for (int r = 0; r < 4; r++)
                    {
                        double hy = by + 22 + r * 11 + (r >= 2 ? bh * 0.25 : 0);
                        dc.DrawEllipse(holeB, null, new Point(hx, hy), 2.1, 2.1);
                    }
                }
                // 4-band Resistor between A and B
                double rx = xNodeA + 16, ry = yTop - 6, rw = Math.Max(46, xNodeB - xNodeA - 48);
                dc.DrawLine(wPen, new Point(xNodeA, yTop), new Point(rx, yTop));
                dc.DrawRectangle(Freeze(new SolidColorBrush(Color.FromRgb(212, 182, 130))), cPen, new Rect(rx, ry, rw, 12));
                dc.DrawRectangle(Brushes.Brown, null, new Rect(rx + 8, ry, 4, 12));
                dc.DrawRectangle(Brushes.Black, null, new Rect(rx + 16, ry, 4, 12));
                dc.DrawRectangle(Brushes.Red, null, new Rect(rx + 24, ry, 4, 12));
                dc.DrawLine(wPen, new Point(rx + rw, yTop), new Point(xNodeB, yTop));
                // LED at Node B
                bool ledOn = _nodeBVolts >= 1.8 && _currentMa > 0.1;
                Brush ledBrush = ledOn ? actB : Brushes.Gray;
                dc.DrawEllipse(ledBrush, cPen, new Point(xNodeB + 22, yTop + 16), 9, 9);
                dc.DrawText(new FormattedText(ledOn ? "LED ON" : "LED OFF", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.5, txtB, dpi),
                    new Point(xNodeB + 4, yTop + 28));
            }
            else
            {
                dc.DrawLine(wPen, new Point(xSrc, yTop), new Point(xNodeA + 20, yTop));
                dc.DrawRectangle(bgB, cPen, new Rect(xNodeA + 20, yTop - 10, xNodeB - xNodeA - 55, 20));
                dc.DrawText(new FormattedText("Z1 / R1", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.0, txtB, dpi),
                    new Point((xNodeA + xNodeB) * 0.5 - 24, yTop - 6));
                dc.DrawLine(wPen, new Point(xNodeB - 35, yTop), new Point(xLoad, yTop));
                dc.DrawLine(wPen, new Point(xNodeB, yTop), new Point(xNodeB, yGnd));
                dc.DrawRectangle(bgB, cPen, new Rect(xNodeB - 14, (yTop + yGnd) * 0.5 - 12, 28, 24));
                dc.DrawText(new FormattedText("Z2/C", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.5, txtB, dpi),
                    new Point(xNodeB - 12, (yTop + yGnd) * 0.5 - 6));
            }

            // Animated current-flow pulse dot along top rail
            double flowX = xSrc + _flowPhase * (xNodeB - xSrc);
            dc.DrawEllipse(actB, null, new Point(flowX, yTop), 3.0, 3.0);

            _probeAHit = new Rect(xNodeA - 16, yTop - 26, 70, 36);
            _probeBHit = new Rect(xNodeB - 16, yTop - 26, 76, 36);

            dc.DrawEllipse(_selectedProbe == 0 ? actB : NodeBrush, null, new Point(xNodeA, yTop), 5.5, 5.5);
            dc.DrawText(new FormattedText(string.Format(CultureInfo.InvariantCulture, "A: {0:F2}V", _vinVolts),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5,
                _selectedProbe == 0 ? actB : txtB, dpi), new Point(xNodeA - 12, yTop - 24));

            dc.DrawEllipse(_selectedProbe == 1 ? actB : NodeBrush, null, new Point(xNodeB, yTop), 5.5, 5.5);
            dc.DrawText(new FormattedText(string.Format(CultureInfo.InvariantCulture, "B: {0:F2}V", _nodeBVolts),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5,
                _selectedProbe == 1 ? actB : txtB, dpi), new Point(xNodeB - 12, yTop - 24));

            dc.DrawText(new FormattedText(string.Format(CultureInfo.InvariantCulture, "I = {0:F2} mA  (Click Node A or B to Probe)", _currentMa),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.0, actB, dpi),
                new Point(8, h - 18));
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Point p = e.GetPosition(this);
            if (_probeAHit.Contains(p)) _selectedProbe = 0;
            else if (_probeBHit.Contains(p)) _selectedProbe = 1;
            else _selectedProbe = _selectedProbe == 0 ? 1 : 0;
            InvalidateVisual();
            EventHandler h = ProbeNodeChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private static Brush Freeze(Brush b) { b.Freeze(); return b; }
        private static Pen FreezePen(Pen p) { p.Freeze(); return p; }
    }
}
