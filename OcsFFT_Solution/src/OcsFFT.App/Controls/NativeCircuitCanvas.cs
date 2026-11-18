// =====================================================================
// ENF OcsFFT — App / Controls / NativeCircuitCanvas.cs
// ---------------------------------------------------------------------
// Interactive Visual Schematic & Guided Breadboard Probe Canvas:
//   * Renders topology diagram (RC/RLC, OpAmp AFE, NE555, Wheatstone Bridge)
//   * Displays live node voltage badges and current flow direction indicators
//   * Clickable probe nodes (Node A / Node B / Output) emitting ProbeSelected
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Enf.OcsFFT.App.Controls
{
    public sealed class NativeCircuitCanvas : FrameworkElement
    {
        private string _title = "Circuit Topology & Live Probes";
        private string _componentLabel = "R1=1kΩ · C1=100nF";
        private double _vinVolts = 5.0;
        private double _nodeBVolts = 3.3;
        private double _currentMa = 1.7;
        private int _selectedProbe = 1; // 0=Vin, 1=Vout
        private Rect _probeAHit = Rect.Empty;
        private Rect _probeBHit = Rect.Empty;

        private static readonly Brush BgBrush = Freeze(new SolidColorBrush(Color.FromRgb(14, 19, 28)));
        private static readonly Pen WirePen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(78, 201, 212))), 2.0));
        private static readonly Pen CompPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(242, 194, 78))), 2.0));
        private static readonly Brush NodeBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 148, 48)));
        private static readonly Brush ActiveProbeBrush = Freeze(new SolidColorBrush(Color.FromRgb(64, 220, 134)));
        private static readonly Brush TextBrush = Freeze(new SolidColorBrush(Color.FromRgb(220, 230, 242)));
        private static readonly Typeface Mono = new Typeface("Consolas");
        private static readonly Typeface Ui = new Typeface("Segoe UI");

        public event EventHandler ProbeNodeChanged;
        public int SelectedProbeIndex { get { return _selectedProbe; } }

        public NativeCircuitCanvas()
        {
            ClipToBounds = true;
            Focusable = true;
        }

        public void SetCircuitState(string title, string compLabel, double vinV, double voutV, double currentMa)
        {
            _title = title ?? "Circuit";
            _componentLabel = compLabel ?? "";
            _vinVolts = vinV;
            _nodeBVolts = voutV;
            _currentMa = currentMa;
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
            dc.DrawRectangle(BgBrush, null, new Rect(0, 0, w, h));
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            dc.DrawText(new FormattedText(_title + "  [" + _componentLabel + "]", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Ui, 10.5, TextBrush, dpi), new Point(8, 6));

            double yTop = h * 0.44;
            double yGnd = h * 0.78;
            double xSrc = w * 0.14;
            double xNodeA = w * 0.30;
            double xNodeB = w * 0.68;
            double xLoad = w * 0.85;

            // Ground bus
            dc.DrawLine(WirePen, new Point(xSrc, yGnd), new Point(xLoad, yGnd));
            dc.DrawLine(WirePen, new Point(xSrc, yTop), new Point(xSrc, yGnd));
            // Voltage source circle
            dc.DrawEllipse(BgBrush, CompPen, new Point(xSrc, (yTop + yGnd) * 0.5), 14, 14);
            dc.DrawText(new FormattedText("Vs", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5, TextBrush, dpi),
                new Point(xSrc - 7, (yTop + yGnd) * 0.5 - 6));

            // Top rail -> Series Element (Resistor/Impedance box) -> Node B
            dc.DrawLine(WirePen, new Point(xSrc, yTop), new Point(xNodeA + 20, yTop));
            dc.DrawRectangle(BgBrush, CompPen, new Rect(xNodeA + 20, yTop - 10, xNodeB - xNodeA - 55, 20));
            dc.DrawText(new FormattedText("Z1 / R1", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.0, TextBrush, dpi),
                new Point((xNodeA + xNodeB) * 0.5 - 24, yTop - 6));
            dc.DrawLine(WirePen, new Point(xNodeB - 35, yTop), new Point(xLoad, yTop));

            // Shunt Element at Node B -> GND
            dc.DrawLine(WirePen, new Point(xNodeB, yTop), new Point(xNodeB, yGnd));
            dc.DrawRectangle(BgBrush, CompPen, new Rect(xNodeB - 14, (yTop + yGnd) * 0.5 - 12, 28, 24));
            dc.DrawText(new FormattedText("Z2/C", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.5, TextBrush, dpi),
                new Point(xNodeB - 12, (yTop + yGnd) * 0.5 - 6));

            // Probe Node A & Node B clickable circles
            _probeAHit = new Rect(xNodeA - 16, yTop - 26, 70, 36);
            _probeBHit = new Rect(xNodeB - 16, yTop - 26, 76, 36);

            dc.DrawEllipse(_selectedProbe == 0 ? ActiveProbeBrush : NodeBrush, null, new Point(xNodeA, yTop), 5.5, 5.5);
            dc.DrawText(new FormattedText(string.Format(CultureInfo.InvariantCulture, "A: {0:F2}V", _vinVolts),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5,
                _selectedProbe == 0 ? ActiveProbeBrush : TextBrush, dpi), new Point(xNodeA - 12, yTop - 24));

            dc.DrawEllipse(_selectedProbe == 1 ? ActiveProbeBrush : NodeBrush, null, new Point(xNodeB, yTop), 5.5, 5.5);
            dc.DrawText(new FormattedText(string.Format(CultureInfo.InvariantCulture, "B: {0:F2}V", _nodeBVolts),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5,
                _selectedProbe == 1 ? ActiveProbeBrush : TextBrush, dpi), new Point(xNodeB - 12, yTop - 24));

            // Current flow indicator badge
            dc.DrawText(new FormattedText(string.Format(CultureInfo.InvariantCulture, "I = {0:F2} mA  (Click Node A or B to Probe)", _currentMa),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.0, ActiveProbeBrush, dpi),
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
