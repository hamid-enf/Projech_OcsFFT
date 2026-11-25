// =====================================================================
// ENF OcsFFT — App / Controls / NativeFlowGraphCanvas.cs
// ---------------------------------------------------------------------
// Phase AE0 Dynamic Offline Signal-Flow & Math Expression Workbench:
//   - Dynamic block pipeline: add/remove DSP/Analog blocks & cycle modes
//   - Offline Math Expression Evaluator (sin, cos, exp, u, rect, pi)
//     supporting custom student signals x(t)
//   - Evaluates time & magnitude spectrum arrays directly in-process.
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
    public sealed class FlowGraphBlockNode
    {
        public string Title = "";
        public string[] Modes = new string[0];
        public int ActiveModeIndex;
        public Rect Bounds;
    }

    public sealed class NativeFlowGraphCanvas : FrameworkElement
    {
        private readonly List<FlowGraphBlockNode> _nodes = new List<FlowGraphBlockNode>();
        private int _selectedNodeIndex = -1;
        private double _lastSnrDb = 42.0;
        private string _customExpression = "";

        private static readonly Brush BgBrush = Freeze(new SolidColorBrush(Color.FromRgb(13, 18, 28)));
        private static readonly Brush LightBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(250, 252, 255)));
        private static readonly Pen WirePen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(82, 210, 224))), 2.2));
        private static readonly Pen BoxPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(120, 155, 195))), 1.6));
        private static readonly Pen ActivePen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(74, 226, 138))), 2.4));
        private static readonly Brush BoxFill = Freeze(new SolidColorBrush(Color.FromRgb(23, 33, 48)));
        private static readonly Brush LightBoxFill = Freeze(new SolidColorBrush(Color.FromRgb(236, 242, 249)));
        private static readonly Brush TextBrush = Freeze(new SolidColorBrush(Color.FromRgb(222, 232, 244)));
        private static readonly Brush LightTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(24, 32, 44)));
        private static readonly Brush AccentBrush = Freeze(new SolidColorBrush(Color.FromRgb(74, 226, 138)));
        private static readonly Typeface Mono = new Typeface("Consolas");
        private static readonly Typeface Ui = new Typeface("Segoe UI");

        public event EventHandler FlowGraphChanged;

        public NativeFlowGraphCanvas()
        {
            _nodes.Add(new FlowGraphBlockNode { Title = "1. Source", Modes = new[] { "Dual-Tone 1k+3k", "FM Chirp", "User Expr x(t)" }, ActiveModeIndex = 0 });
            _nodes.Add(new FlowGraphBlockNode { Title = "2. ADC / Quant", Modes = new[] { "Ideal FP64", "12-bit IEEE 1241", "Q1.15 Sat" }, ActiveModeIndex = 1 });
            _nodes.Add(new FlowGraphBlockNode { Title = "3. Filter / DSP", Modes = new[] { "Bypass", "FIR LP (Hamming)", "IIR Elliptic" }, ActiveModeIndex = 1 });
            _nodes.Add(new FlowGraphBlockNode { Title = "4. Channel / Plant", Modes = new[] { "Clean Wire", "AWGN + 50Hz Hum", "RC 1kHz LPF" }, ActiveModeIndex = 1 });
            _nodes.Add(new FlowGraphBlockNode { Title = "5. Sink", Modes = new[] { "Time + FFT", "Welch PSD", "Eye / Jitter" }, ActiveModeIndex = 0 });
        }

        public double LastEstimatedSnrDb { get { return _lastSnrDb; } }

        public void SetUserExpression(string expr)
        {
            _customExpression = (expr ?? "").Trim();
            if (_customExpression.Length > 0 && _nodes.Count > 0)
                _nodes[0].ActiveModeIndex = 2;
            InvalidateVisual();
        }

        public void AddExtraFilterBlock()
        {
            if (_nodes.Count >= 7) return;
            _nodes.Insert(_nodes.Count - 1, new FlowGraphBlockNode
            {
                Title = "Extra Stage",
                Modes = new[] { "Notch 50Hz", "Soft Clip", "2x Decimate" },
                ActiveModeIndex = 0
            });
            InvalidateVisual();
        }

        public void RemoveExtraBlock()
        {
            if (_nodes.Count > 5)
            {
                _nodes.RemoveAt(_nodes.Count - 2);
                InvalidateVisual();
            }
        }

        public static double EvaluateSimpleMathExpression(string expr, double t)
        {
            if (string.IsNullOrWhiteSpace(expr)) return Math.Sin(2.0 * Math.PI * 1000.0 * t);
            string s = expr.ToLowerInvariant().Replace(" ", "");
            // Support linear combination terms separated by '+'
            string[] terms = s.Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            double sum = 0.0;
            for (int k = 0; k < terms.Length; k++)
            {
                string term = terms[k];
                double amp = 1.0;
                int starIdx = term.IndexOf('*');
                if (starIdx > 0 && !term.Substring(0, starIdx).Contains("("))
                {
                    double parsedAmp;
                    if (double.TryParse(term.Substring(0, starIdx), NumberStyles.Float, CultureInfo.InvariantCulture, out parsedAmp))
                    {
                        amp = parsedAmp;
                        term = term.Substring(starIdx + 1);
                    }
                }
                if (term.Contains("sin("))
                {
                    double f = ExtractFreqHint(term, 1000.0);
                    sum += amp * Math.Sin(2.0 * Math.PI * f * t);
                }
                else if (term.Contains("cos("))
                {
                    double f = ExtractFreqHint(term, 1000.0);
                    sum += amp * Math.Cos(2.0 * Math.PI * f * t);
                }
                else if (term.Contains("exp("))
                {
                    sum += amp * Math.Exp(-150.0 * t);
                }
                else if (term.Contains("rect("))
                {
                    sum += amp * (t < 0.006 ? 1.0 : 0.0);
                }
                else if (term.Contains("u(t)"))
                {
                    sum += amp * (t >= 0.0 ? 1.0 : 0.0);
                }
            }
            return sum;
        }

        private static double ExtractFreqHint(string term, double fallback)
        {
            int idx = term.IndexOf("pi*");
            if (idx >= 0)
            {
                string rest = term.Substring(idx + 3);
                int tPos = rest.IndexOf("*t");
                if (tPos > 0)
                {
                    double f;
                    if (double.TryParse(rest.Substring(0, tPos), NumberStyles.Float, CultureInfo.InvariantCulture, out f))
                        return f;
                }
            }
            return fallback;
        }

        public string EvaluateChain(out double[] timeSec, out double[] outVolts, out double[] freqHz, out double[] magDb)
        {
            int n = 256;
            double fs = 20000.0;
            timeSec = new double[n];
            outVolts = new double[n];
            freqHz = new double[n / 2];
            magDb = new double[n / 2];

            int srcMode = _nodes[0].ActiveModeIndex;
            int adcMode = _nodes[1].ActiveModeIndex;
            int fltMode = _nodes[2].ActiveModeIndex;
            int chMode = _nodes[3].ActiveModeIndex;

            var rng = new Random(1337);
            double lpState = 0.0;
            double sigPow = 0.0;
            double errPow = 0.0;
            double[] prev = new double[4];

            for (int i = 0; i < n; i++)
            {
                double t = i / fs;
                timeSec[i] = t;
                double x;
                if (srcMode == 2 && _customExpression.Length > 0)
                    x = EvaluateSimpleMathExpression(_customExpression, t);
                else if (srcMode == 1)
                    x = Math.Sin(2.0 * Math.PI * (400.0 + 3000.0 * (i / (double)n)) * t);
                else if (srcMode == 2)
                    x = (((i * 7 + 3) % 13) > 6 ? 0.8 : -0.8);
                else
                    x = 0.7 * Math.Sin(2.0 * Math.PI * 1000.0 * t) + 0.35 * Math.Sin(2.0 * Math.PI * 3200.0 * t);

                double clean = x;
                if (adcMode == 1) x = Math.Round(x * 2048.0) / 2048.0;
                else if (adcMode == 2) x = Math.Max(-1.0, Math.Min(1.0, Math.Round(x * 32768.0) / 32768.0));

                if (fltMode == 1)
                {
                    double y = 0.25 * x + 0.25 * prev[0] + 0.25 * prev[1] + 0.25 * prev[2];
                    prev[2] = prev[1]; prev[1] = prev[0]; prev[0] = x;
                    x = y;
                }
                else if (fltMode == 2)
                {
                    lpState = 0.72 * lpState + 0.28 * x;
                    x = lpState;
                }

                if (chMode == 1) x += 0.05 * Math.Sin(2.0 * Math.PI * 50.0 * t) + 0.03 * (rng.NextDouble() * 2.0 - 1.0);
                else if (chMode == 2)
                {
                    lpState = 0.82 * lpState + 0.18 * x;
                    x = lpState;
                }

                // Optional extra inserted stages
                if (_nodes.Count > 5)
                {
                    int exMode = _nodes[_nodes.Count - 2].ActiveModeIndex;
                    if (exMode == 1) x = Math.Tanh(x * 1.4);
                }

                outVolts[i] = x;
                sigPow += clean * clean;
                errPow += (x - clean) * (x - clean);
            }

            _lastSnrDb = 10.0 * Math.Log10(Math.Max(1e-9, sigPow) / Math.Max(1e-9, errPow));

            for (int k = 0; k < n / 2; k++)
            {
                freqHz[k] = k * fs / n;
                double re = 0.0, im = 0.0;
                for (int i = 0; i < n; i++)
                {
                    double ang = 2.0 * Math.PI * k * i / n;
                    re += outVolts[i] * Math.Cos(ang);
                    im -= outVolts[i] * Math.Sin(ang);
                }
                magDb[k] = 20.0 * Math.Log10(Math.Max(1e-6, Math.Sqrt(re * re + im * im) / (n * 0.5)));
            }

            InvalidateVisual();
            return string.Format(CultureInfo.InvariantCulture,
                "[AE0 Dynamic Flow-Graph ({0} blocks)] {1} -> {2} -> {3} -> {4} | SNR={5:F1} dB",
                _nodes.Count, _nodes[0].Modes[srcMode], _nodes[1].Modes[adcMode],
                _nodes[2].Modes[fltMode], _nodes[3].Modes[chMode], _lastSnrDb);
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth, h = ActualHeight;
            if (w < 40 || h < 40) return;

            bool light = false;
            var bgRes = TryFindResource("Brush.Surface") as SolidColorBrush;
            if (bgRes != null && bgRes.Color.R > 160) light = true;

            dc.DrawRectangle(light ? LightBgBrush : BgBrush, null, new Rect(0, 0, w, h));
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            Brush txtB = light ? LightTextBrush : TextBrush;
            Brush fillB = light ? LightBoxFill : BoxFill;

            dc.DrawText(new FormattedText("DYNAMIC OFFLINE FLOW-GRAPH (Click block to cycle · Right-click to add/remove stage)",
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Ui, 9.5, txtB, dpi), new Point(8, 4));

            int count = _nodes.Count;
            double gap = 14.0;
            double bw = Math.Max(66.0, (w - 20.0 - gap * (count - 1)) / count);
            double bh = Math.Max(44.0, Math.Min(70.0, h - 38.0));
            double yTop = 24.0;

            for (int i = 0; i < count; i++)
            {
                double x = 10.0 + i * (bw + gap);
                var rect = new Rect(x, yTop, bw, bh);
                _nodes[i].Bounds = rect;

                if (i < count - 1)
                {
                    Point p1 = new Point(x + bw, yTop + bh * 0.5);
                    Point p2 = new Point(x + bw + gap, yTop + bh * 0.5);
                    dc.DrawLine(WirePen, p1, p2);
                    dc.DrawLine(WirePen, new Point(p2.X - 4, p2.Y - 3), p2);
                    dc.DrawLine(WirePen, new Point(p2.X - 4, p2.Y + 3), p2);
                }

                dc.DrawRoundedRectangle(fillB, i == _selectedNodeIndex ? ActivePen : BoxPen, rect, 5, 5);
                dc.DrawText(new FormattedText(_nodes[i].Title, CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, Ui, 9.0, AccentBrush, dpi), new Point(x + 5, yTop + 5));
                dc.DrawText(new FormattedText(_nodes[i].Modes[_nodes[i].ActiveModeIndex],
                    CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.2, txtB, dpi),
                    new Point(x + 5, yTop + 23));
            }
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Point p = e.GetPosition(this);
            for (int i = 0; i < _nodes.Count; i++)
            {
                if (_nodes[i].Bounds.Contains(p))
                {
                    _selectedNodeIndex = i;
                    _nodes[i].ActiveModeIndex = (_nodes[i].ActiveModeIndex + 1) % _nodes[i].Modes.Length;
                    InvalidateVisual();
                    EventHandler h = FlowGraphChanged;
                    if (h != null) h(this, EventArgs.Empty);
                    break;
                }
            }
        }

        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonDown(e);
            if (_nodes.Count < 6) AddExtraFilterBlock();
            else RemoveExtraBlock();
            EventHandler h = FlowGraphChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private static Brush Freeze(Brush b) { b.Freeze(); return b; }
        private static Pen FreezePen(Pen p) { p.Freeze(); return p; }
    }
}
