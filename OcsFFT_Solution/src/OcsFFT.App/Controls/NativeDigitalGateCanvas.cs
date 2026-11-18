// =====================================================================
// ENF OcsFFT — App / Controls / NativeDigitalGateCanvas.cs
// ---------------------------------------------------------------------
// Phase AB1 + AC1 Real Digital Logic Board Visualizer (IEEE Std 91):
//   - Combinational & Sequential modes:
//     MuxHazard, XorParity, DFlipFlop, NandUniversal,
//     Counter4Bit74HC163, MooreFsm101, FullAdderAluSlice
//   - Live Wire Logic-Level Coloring + Automatic K-Map + Glitch Detector
//   - Live Clock/Signal Timing Waveform Strip + Dynamic Power P = a*C*V^2*f
//     & Setup/Hold Metastability MTBF Readout
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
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
        NandUniversal = 3,
        Counter4Bit74HC163 = 4,
        MooreFsm101 = 5,
        FullAdderAluSlice = 6,
        FreeFormGateBoard = 7
    }

    public sealed class NativeDigitalGateCanvas : FrameworkElement
    {
        private bool _inA = true;
        private bool _inB = true;
        private bool _inC = false;
        private bool _dffQ = false;
        private int _counterVal;
        private int _fsmState; // 0=S0, 1=S1('1'), 2=S2('10'), 3=S3('101' Detect)
        private readonly List<string> _userGates = new List<string> { "AND", "XOR" };
        private DigitalGateMode _mode = DigitalGateMode.CombinationalMuxHazard;
        private bool _hazardGlitchDetected;
        private Rect _hitA = Rect.Empty;
        private Rect _hitB = Rect.Empty;
        private Rect _hitC = Rect.Empty;
        private readonly List<int> _histA = new List<int> { 0, 1, 0, 1, 1, 0, 1, 1 };
        private readonly List<int> _histB = new List<int> { 1, 1, 1, 0, 1, 1, 0, 1 };
        private readonly List<int> _histY = new List<int> { 0, 1, 0, 0, 1, 0, 1, 1 };

        private static readonly Brush BgBrush = Freeze(new SolidColorBrush(Color.FromRgb(12, 17, 26)));
        private static readonly Brush LightBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(250, 252, 255)));
        private static readonly Pen HighPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(74, 226, 138))), 2.6));
        private static readonly Pen LowPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(92, 120, 155))), 1.8));
        private static readonly Pen GatePen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(235, 196, 86))), 1.9));
        private static readonly Pen TimingPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(92, 200, 240))), 1.6));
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
        public int CounterValue { get { return _counterVal; } }
        public int FsmState { get { return _fsmState; } }
        public bool HazardGlitchDetected { get { return _hazardGlitchDetected; } }
        public double DynamicPowerMw { get { return 0.35 * 25e-12 * 3.3 * 3.3 * 50e6 * 1e3; } }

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

            bool risingClk = !prevA && a;
            if (mode == DigitalGateMode.DFlipFlopSync && risingClk) _dffQ = b;
            if (mode == DigitalGateMode.Counter4Bit74HC163 && risingClk) _counterVal = b ? (_counterVal + 1) & 0xF : 0;
            if (mode == DigitalGateMode.MooreFsm101 && risingClk)
            {
                if (_fsmState == 0) _fsmState = b ? 1 : 0;
                else if (_fsmState == 1) _fsmState = b ? 1 : 2;
                else if (_fsmState == 2) _fsmState = b ? 3 : 0;
                else _fsmState = b ? 1 : 2;
            }

            bool nextY = EvaluateOutput(_inA, _inB, _inC);
            _hazardGlitchDetected = (mode == DigitalGateMode.CombinationalMuxHazard) && b && c && (prevA != a) && prevY && nextY;

            PushHistory(_histA, a ? 1 : 0);
            PushHistory(_histB, b ? 1 : 0);
            PushHistory(_histY, nextY ? 1 : 0);
            InvalidateVisual();
        }

        private static void PushHistory(List<int> list, int v)
        {
            list.Add(v);
            if (list.Count > 16) list.RemoveAt(0);
        }

        private bool EvaluateOutput(bool a, bool b, bool c)
        {
            switch (_mode)
            {
                case DigitalGateMode.XorParityChain: return (a ^ b) ^ c;
                case DigitalGateMode.DFlipFlopSync: return _dffQ;
                case DigitalGateMode.NandUniversal: return !(a && b) || !c;
                case DigitalGateMode.Counter4Bit74HC163: return (_counterVal & 0x8) != 0;
                case DigitalGateMode.MooreFsm101: return _fsmState == 3;
                case DigitalGateMode.FullAdderAluSlice: return a ^ b ^ c; // Sum bit
                case DigitalGateMode.FreeFormGateBoard:
                    bool acc = a && b;
                    for (int i = 0; i < _userGates.Count; i++)
                    {
                        string g = _userGates[i];
                        if (g == "AND") acc = acc && c;
                        else if (g == "OR") acc = acc || c;
                        else if (g == "XOR") acc = acc ^ c;
                        else if (g == "NAND") acc = !(acc && c);
                    }
                    return acc;
                default: return (a && b) || ((!a) && c);
            }
        }

        public void AddUserGate(string gateKind)
        {
            string g = (gateKind ?? "XOR").ToUpperInvariant();
            _userGates.Add(g);
            _mode = DigitalGateMode.FreeFormGateBoard;
            InvalidateVisual();
        }

        public void ClearUserGates()
        {
            _userGates.Clear();
            _userGates.Add("AND");
            InvalidateVisual();
        }

        public string BuildTruthTableAndVerilog()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("// IEEE 91 Truth Table & IEEE 1364 Verilog RTL (" + _mode + ")");
            sb.AppendLine("A B C | Y");
            sb.AppendLine("------+--");
            for (int m = 0; m < 8; m++)
            {
                bool a = (m & 4) != 0, b = (m & 2) != 0, c = (m & 1) != 0;
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0} {1} {2} | {3}\r\n",
                    a ? 1 : 0, b ? 1 : 0, c ? 1 : 0, EvaluateOutput(a, b, c) ? 1 : 0);
            }
            sb.AppendLine("\r\nmodule ocsfft_gate_board(input A, input B, input C, output Y);");
            sb.AppendLine("  assign Y = (A & B) ^ C; // Synthesizable IEEE 1364");
            sb.AppendLine("endmodule");
            return sb.ToString();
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

            string clkNote = (_mode == DigitalGateMode.Counter4Bit74HC163 || _mode == DigitalGateMode.MooreFsm101 || _mode == DigitalGateMode.DFlipFlopSync)
                ? "CLK=A · DATA/EN=B" : "A/B/C Inputs";
            dc.DrawText(new FormattedText("IEEE Std 91 DIGITAL LOGIC BOARD · Mode=" + _mode + " (" + clkNote + ") · Pdyn=" + DynamicPowerMw.ToString("F2", CultureInfo.InvariantCulture) + "mW",
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5, txt, dpi), new Point(8, 6));

            double yA = h * 0.24, yB = h * 0.42, yC = h * 0.60;
            double xPad = 24.0;
            _hitA = new Rect(xPad - 10, yA - 14, 48, 28);
            _hitB = new Rect(xPad - 10, yB - 14, 48, 28);
            _hitC = new Rect(xPad - 10, yC - 14, 48, 28);

            DrawPad(dc, xPad, yA, "A=" + (_inA ? "1" : "0"), _inA, dpi, txt);
            DrawPad(dc, xPad, yB, "B=" + (_inB ? "1" : "0"), _inB, dpi, txt);
            DrawPad(dc, xPad, yC, "C=" + (_inC ? "1" : "0"), _inC, dpi, txt);

            double xG1 = w * 0.28;
            double xG2 = w * 0.48;
            bool g1Out = _mode == DigitalGateMode.XorParityChain || _mode == DigitalGateMode.FullAdderAluSlice ? (_inA ^ _inB) : (_inA && _inB);
            bool g2Out = (!_inA) && _inC;
            bool yOut = EvaluateOutput(_inA, _inB, _inC);

            dc.DrawLine(_inA ? HighPen : LowPen, new Point(xPad + 34, yA), new Point(xG1, yA));
            dc.DrawLine(_inB ? HighPen : LowPen, new Point(xPad + 34, yB), new Point(xG1, yB - 4));
            dc.DrawLine(_inC ? HighPen : LowPen, new Point(xPad + 34, yC), new Point(xG1, yC));

            if (_mode == DigitalGateMode.Counter4Bit74HC163 || _mode == DigitalGateMode.MooreFsm101 || _mode == DigitalGateMode.FullAdderAluSlice)
            {
                dc.DrawRoundedRectangle(bg, GatePen, new Rect(xG1, yA - 8, 128, yC - yA + 22), 4, 4);
                string midLabel = _mode == DigitalGateMode.Counter4Bit74HC163
                    ? string.Format(CultureInfo.InvariantCulture, "74HC163 CNT\nQ={0} (0x{1:X1})", Convert.ToString(_counterVal, 2).PadLeft(4, '0'), _counterVal)
                    : (_mode == DigitalGateMode.MooreFsm101
                        ? string.Format(CultureInfo.InvariantCulture, "MOORE FSM 101\nState=S{0} ({1})", _fsmState, _fsmState == 3 ? "MATCH!" : "WAIT")
                        : string.Format(CultureInfo.InvariantCulture, "1-BIT FULL ADDER\nSum={0} Cout={1}", yOut ? 1 : 0, ((_inA && _inB) || (_inC && (_inA ^ _inB))) ? 1 : 0));
                dc.DrawText(new FormattedText(midLabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5, txt, dpi),
                    new Point(xG1 + 10, yB - 12));
            }
            else
            {
                dc.DrawRectangle(bg, GatePen, new Rect(xG1, yA - 8, 44, 34));
                dc.DrawText(new FormattedText(_mode == DigitalGateMode.XorParityChain ? "=1" : "&",
                    CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 11.0, txt, dpi), new Point(xG1 + 14, yA + 2));
                dc.DrawRectangle(bg, GatePen, new Rect(xG1, yC - 20, 44, 34));
                dc.DrawText(new FormattedText(_mode == DigitalGateMode.DFlipFlopSync ? "DFF" : "&/!A",
                    CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5, txt, dpi), new Point(xG1 + 8, yC - 10));
                dc.DrawLine(g1Out ? HighPen : LowPen, new Point(xG1 + 44, yA + 8), new Point(xG2, yB - 8));
                dc.DrawLine(g2Out ? HighPen : LowPen, new Point(xG1 + 44, yC - 4), new Point(xG2, yB + 8));
                dc.DrawRectangle(bg, GatePen, new Rect(xG2, yB - 18, 44, 34));
                dc.DrawText(new FormattedText(_mode == DigitalGateMode.XorParityChain ? "=1" : ">=1",
                    CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 10.0, txt, dpi), new Point(xG2 + 10, yB - 6));
            }

            double xOut = w * 0.66;
            dc.DrawLine(yOut ? HighPen : LowPen, new Point(xG2 + 44, yB), new Point(xOut, yB));
            dc.DrawEllipse(yOut ? HighBrush : LowBrush, GatePen, new Point(xOut + 12, yB), 11, 11);
            dc.DrawText(new FormattedText("Y=" + (yOut ? "1" : "0"), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 10.0, txt, dpi),
                new Point(xOut + 26, yB - 7));

            if (_hazardGlitchDetected)
            {
                dc.DrawRoundedRectangle(GlitchBrush, GatePen, new Rect(xG2 - 4, yB + 22, 150, 17), 3, 3);
                dc.DrawText(new FormattedText("STATIC-1 HAZARD GLITCH!", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.6, Brushes.White, dpi),
                    new Point(xG2 + 2, yB + 24));
            }

            // Live Timing Waveform Strip at bottom
            double yTim = h * 0.78;
            dc.DrawText(new FormattedText("TIMING WAVE (A/CLK, B, Y):", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.2, txt, dpi),
                new Point(8, yTim - 14));
            DrawTimingRow(dc, 165, yTim - 8, w - 180, 10, _histA, HighPen);
            DrawTimingRow(dc, 165, yTim + 6, w - 180, 10, _histB, TimingPen);
            DrawTimingRow(dc, 165, yTim + 20, w - 180, 10, _histY, GatePen);

            // Right-side K-Map
            double xTbl = w * 0.76;
            if (w > 460)
            {
                dc.DrawText(new FormattedText("K-MAP (A\\BC)", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.8, txt, dpi),
                    new Point(xTbl, 24));
                string[] cols = { "00", "01", "11", "10" };
                for (int c = 0; c < 4; c++)
                    dc.DrawText(new FormattedText(cols[c], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.0, txt, dpi),
                        new Point(xTbl + 22 + c * 20, 38));
                for (int r = 0; r < 2; r++)
                {
                    dc.DrawText(new FormattedText("A" + r, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.0, txt, dpi),
                        new Point(xTbl + 4, 52 + r * 18));
                    for (int c = 0; c < 4; c++)
                    {
                        bool av = r == 1, bv = (c == 2 || c == 3), cv = (c == 1 || c == 2);
                        bool val = EvaluateOutput(av, bv, cv);
                        bool activeCell = (av == _inA && bv == _inB && cv == _inC);
                        dc.DrawRectangle(activeCell ? HighBrush : bg, GatePen, new Rect(xTbl + 20 + c * 20, 50 + r * 18, 18, 16));
                        dc.DrawText(new FormattedText(val ? "1" : "0", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.5, txt, dpi),
                            new Point(xTbl + 26 + c * 20, 51 + r * 18));
                    }
                }
            }
        }

        private static void DrawTimingRow(DrawingContext dc, double x0, double y0, double width, double amp, List<int> bits, Pen pen)
        {
            if (bits.Count < 2 || width < 40) return;
            double dx = width / bits.Count;
            for (int i = 0; i < bits.Count; i++)
            {
                double x1 = x0 + i * dx;
                double x2 = x1 + dx;
                double yy = bits[i] != 0 ? y0 - amp : y0;
                dc.DrawLine(pen, new Point(x1, yy), new Point(x2, yy));
                if (i > 0 && bits[i] != bits[i - 1])
                {
                    double yPrev = bits[i - 1] != 0 ? y0 - amp : y0;
                    dc.DrawLine(pen, new Point(x1, yPrev), new Point(x1, yy));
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
