// =====================================================================
// ENF OcsFFT — App / Controls / NativeDigitalGateCanvas.cs
// ---------------------------------------------------------------------
// Phase AB1 Real Digital Logic Board Visualizer (IEEE Std 91 / 91a):
//   - Toggleable inputs A, B, C (Click on input pads)
//   - Combinational & Sequential modes:
//     AND / OR / NAND / NOR / XOR / MUX 2:1 / D-FF / Static-1 Hazard
//   - Live Wire Logic-Level Coloring (1 = Bright Green, 0 = Dim Slate)
//   - Automatic Truth Table + Karnaugh Map (K-Map) + Glitch Detector
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Enf.OcsFFT.App.Controls
{
    public enum DigitalGateMode
    {
        CombinationalMuxHazard = 0,
        XorParityChain = 1,
        DFlipFlopSync = 2,
        NandUniversal = 3
    }

    public sealed class NativeDigitalGateCanvas : FrameworkElement
    {
        private bool _inA = true;
        private bool _inB = true;
        private bool _inC = false;
        private bool _dffQ = false;
        private DigitalGateMode _mode = DigitalGateMode.CombinationalMuxHazard;
        private bool _hazardGlitchDetected;
        private Rect _hitA = Rect.Empty;
        private Rect _hitB = Rect.Empty;
        private Rect _hitC = Rect.Empty;

        private static readonly Brush BgBrush = Freeze(new SolidColorBrush(Color.FromRgb(12, 17, 26)));
        private static readonly Brush LightBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(250, 252, 255)));
        private static readonly Pen HighPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(74, 226, 138))), 2.6));
        private static readonly Pen LowPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(92, 120, 155))), 1.8));
        private static readonly Pen GatePen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(235, 196, 86))), 1.9));
        private static readonly Brush HighBrush = Freeze(new SolidColorBrush(Color.FromRgb(56, 210, 122)));
        private static readonly Brush LowBrush = Freeze(new SolidColorBrush(Color.FromRgb(58, 74, 96)));
        private static readonly Brush GlitchBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 108, 64)));
        private static readonly Brush TextBrush = Freeze(new SolidColorBrush(Color.FromRgb(220, 232, 244)));
        private static readonly Brush LightTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(24, 32, 44)));
        private static readonly Typeface Mono = new Typeface("Consolas");

        public event EventHandler LogicStateChanged;

        public DigitalGateMode Mode { get { return _mode; } set { _mode = value; InvalidateVisual(); } }
        public bool InputA { get { return _inA; } }
        public bool InputB { get { return _inB; } }
        public bool InputC { get { return _inC; } }
        public bool OutputY { get { return EvaluateOutput(_inA, _inB, _inC); } }
        public bool HazardGlitchDetected { get { return _hazardGlitchDetected; } }

        public NativeDigitalGateCanvas()
        {
            ClipToBounds = true;
            Focusable = true;
        }

        public void SetInputs(bool a, bool b, bool c, DigitalGateMode mode)
        {
            bool prevA = _inA;
            bool prevY = EvaluateOutput(_inA, _inB, _inC);
            _inA = a;
            _inB = b;
            _inC = c;
            _mode = mode;
            if (mode == DigitalGateMode.DFlipFlopSync && !prevA && a) _dffQ = b;
            bool nextY = EvaluateOutput(_inA, _inB, _inC);
            // Static-1 Hazard on A*B + (!A)*C when B=1, C=1 and A toggles due to inverter delay
            _hazardGlitchDetected = (mode == DigitalGateMode.CombinationalMuxHazard) && b && c && (prevA != a) && prevY && nextY;
            InvalidateVisual();
        }

        private bool EvaluateOutput(bool a, bool b, bool c)
        {
            switch (_mode)
            {
                case DigitalGateMode.XorParityChain: return (a ^ b) ^ c;
                case DigitalGateMode.DFlipFlopSync: return _dffQ;
                case DigitalGateMode.NandUniversal: return !(a && b) || !c;
                default: return (a && b) || ((!a) && c); // 2:1 MUX (Y = A?B:C)
            }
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

        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
        {
            return new PointHitTestResult(this, hitTestParameters.HitPoint);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 80 || h < 60) return;

            bool light = IsLightThemeActive();
            Brush bg = light ? LightBgBrush : BgBrush;
            Brush txt = light ? LightTextBrush : TextBrush;
            dc.DrawRectangle(bg, null, new Rect(0, 0, w, h));
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            dc.DrawText(new FormattedText("IEEE Std 91 DIGITAL LOGIC BOARD · Mode=" + _mode + " (Click A/B/C Pads)",
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.8, txt, dpi), new Point(8, 6));

            double yA = h * 0.28, yB = h * 0.50, yC = h * 0.72;
            double xPad = 24.0;
            _hitA = new Rect(xPad - 10, yA - 14, 48, 28);
            _hitB = new Rect(xPad - 10, yB - 14, 48, 28);
            _hitC = new Rect(xPad - 10, yC - 14, 48, 28);

            DrawPad(dc, xPad, yA, "A=" + (_inA ? "1" : "0"), _inA, dpi, txt);
            DrawPad(dc, xPad, yB, "B=" + (_inB ? "1" : "0"), _inB, dpi, txt);
            DrawPad(dc, xPad, yC, "C=" + (_inC ? "1" : "0"), _inC, dpi, txt);

            // Stage 1 wires + IEEE 91 rectangular/distinctive gates
            double xG1 = w * 0.30;
            double xG2 = w * 0.50;
            bool g1Out = _mode == DigitalGateMode.XorParityChain ? (_inA ^ _inB) : (_inA && _inB);
            bool notA = !_inA;
            bool g2Out = _mode == DigitalGateMode.XorParityChain ? (g1Out ^ _inC) : (notA && _inC);
            bool yOut = EvaluateOutput(_inA, _inB, _inC);

            dc.DrawLine(_inA ? HighPen : LowPen, new Point(xPad + 34, yA), new Point(xG1, yA));
            dc.DrawLine(_inB ? HighPen : LowPen, new Point(xPad + 34, yB), new Point(xG1, yB - 6));
            dc.DrawLine(_inC ? HighPen : LowPen, new Point(xPad + 34, yC), new Point(xG1, yC));

            // Gate 1
            dc.DrawRectangle(bg, GatePen, new Rect(xG1, yA - 8, 46, 36));
            dc.DrawText(new FormattedText(_mode == DigitalGateMode.XorParityChain ? "=1" : "&",
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 11.0, txt, dpi), new Point(xG1 + 15, yA + 3));

            // Gate 2
            dc.DrawRectangle(bg, GatePen, new Rect(xG1, yC - 22, 46, 36));
            dc.DrawText(new FormattedText(_mode == DigitalGateMode.DFlipFlopSync ? "DFF" : "&/!A",
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5, txt, dpi), new Point(xG1 + 8, yC - 11));

            // Inter-stage lines
            dc.DrawLine(g1Out ? HighPen : LowPen, new Point(xG1 + 46, yA + 10), new Point(xG2, yB - 8));
            dc.DrawLine(g2Out ? HighPen : LowPen, new Point(xG1 + 46, yC - 4), new Point(xG2, yB + 8));

            // Output Gate
            dc.DrawRectangle(bg, GatePen, new Rect(xG2, yB - 18, 46, 36));
            dc.DrawText(new FormattedText(_mode == DigitalGateMode.XorParityChain ? "=1" : ">=1",
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 10.5, txt, dpi), new Point(xG2 + 12, yB - 6));

            double xOut = w * 0.68;
            dc.DrawLine(yOut ? HighPen : LowPen, new Point(xG2 + 46, yB), new Point(xOut, yB));
            dc.DrawEllipse(yOut ? HighBrush : LowBrush, GatePen, new Point(xOut + 12, yB), 12, 12);
            dc.DrawText(new FormattedText("Y=" + (yOut ? "1" : "0"), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 10.0, txt, dpi),
                new Point(xOut + 28, yB - 7));

            if (_hazardGlitchDetected)
            {
                dc.DrawRoundedRectangle(GlitchBrush, GatePen, new Rect(xG2 - 4, yB + 24, 150, 18), 3, 3);
                dc.DrawText(new FormattedText("STATIC-1 HAZARD GLITCH!", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.8, Brushes.White, dpi),
                    new Point(xG2 + 2, yB + 26));
            }

            // Right-side Truth Table / K-Map summary
            double xTbl = w * 0.76;
            if (w > 460)
            {
                dc.DrawText(new FormattedText("K-MAP (A\\BC)", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.8, txt, dpi),
                    new Point(xTbl, 28));
                string[] cols = { "00", "01", "11", "10" };
                for (int c = 0; c < 4; c++)
                {
                    dc.DrawText(new FormattedText(cols[c], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.0, txt, dpi),
                        new Point(xTbl + 22 + c * 20, 44));
                }
                for (int r = 0; r < 2; r++)
                {
                    dc.DrawText(new FormattedText("A" + r, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.0, txt, dpi),
                        new Point(xTbl + 4, 58 + r * 18));
                    for (int c = 0; c < 4; c++)
                    {
                        bool av = r == 1;
                        bool bv = (c == 2 || c == 3);
                        bool cv = (c == 1 || c == 2);
                        bool val = EvaluateOutput(av, bv, cv);
                        bool activeCell = (av == _inA && bv == _inB && cv == _inC);
                        dc.DrawRectangle(activeCell ? HighBrush : bg, GatePen, new Rect(xTbl + 20 + c * 20, 56 + r * 18, 18, 16));
                        dc.DrawText(new FormattedText(val ? "1" : "0", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.5, txt, dpi),
                            new Point(xTbl + 26 + c * 20, 57 + r * 18));
                    }
                }
            }
        }

        private static void DrawPad(DrawingContext dc, double x, double y, string label, bool state, double dpi, Brush txt)
        {
            dc.DrawRoundedRectangle(state ? HighBrush : LowBrush, GatePen, new Rect(x, y - 11, 34, 22), 4, 4);
            dc.DrawText(new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.2,
                state ? Brushes.Black : txt, dpi), new Point(x + 4, y - 6));
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Point p = e.GetPosition(this);
            bool nextA = _inA, nextB = _inB, nextC = _inC;
            if (_hitA.Contains(p)) nextA = !_inA;
            else if (_hitB.Contains(p)) nextB = !_inB;
            else if (_hitC.Contains(p)) nextC = !_inC;
            else nextA = !_inA;

            SetInputs(nextA, nextB, nextC, _mode);
            EventHandler h = LogicStateChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private static Brush Freeze(Brush b) { b.Freeze(); return b; }
        private static Pen FreezePen(Pen p) { p.Freeze(); return p; }
    }
}
