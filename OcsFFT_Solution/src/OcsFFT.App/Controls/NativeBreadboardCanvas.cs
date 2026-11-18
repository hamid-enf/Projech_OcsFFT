// =====================================================================
// ENF OcsFFT — App / Controls / NativeBreadboardCanvas.cs
// ---------------------------------------------------------------------
// Phase V2+W2 — Interactive Free-Form Breadboard with SPICE MNA Probe:
//   - Draws +V / GND rails and 5-hole vertical tie strips
//   - Supports adding Resistors (R), Capacitors (C), Diodes (D) & LEDs
//   - Evaluates real node voltages via DspPhaseW2Engine.SolveCustomSchematicMna
//     including 10 MΩ DMM loading error and Open/Short/LED faults
//   - Theme-aware (Dark.xaml / Light.xaml)
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Controls
{
    public sealed class BreadboardPart
    {
        public string Kind = "R"; // R, LED, CAP, D
        public int ColA;
        public int ColB;
        public double ValueOhms = 220.0;
    }

    public sealed class NativeBreadboardCanvas : Canvas
    {
        private readonly List<BreadboardPart> _parts = new List<BreadboardPart>
        {
            new BreadboardPart { Kind = "R", ColA = 2, ColB = 6, ValueOhms = 330.0 },
            new BreadboardPart { Kind = "LED", ColA = 6, ColB = 10, ValueOhms = 1.85 }
        };

        private int _probeColumn = 6;
        private double _supplyV = 5.0;
        private int _faultInjectMode;
        private CustomSchematicMnaResult _lastMna = new CustomSchematicMnaResult();
        public event EventHandler BreadboardChanged;

        public NativeBreadboardCanvas()
        {
            ClipToBounds = true;
            Background = Brushes.Transparent;
            SizeChanged += delegate { Redraw(); };
            MouseLeftButtonDown += OnBoardClick;
        }

        public double SupplyVoltage { get { return _supplyV; } set { _supplyV = value; Redraw(); } }
        public int ProbeColumn { get { return _probeColumn; } }
        public int FaultInjectMode { get { return _faultInjectMode; } set { _faultInjectMode = value; Redraw(); } }
        public CustomSchematicMnaResult LastMnaResult { get { return _lastMna; } }

        public void AddSeriesResistor(double ohms)
        {
            int colA = _parts.Count > 0 ? Math.Min(10, _parts[_parts.Count - 1].ColB) : 2;
            int colB = Math.Min(12, colA + 2);
            _parts.Add(new BreadboardPart { Kind = "R", ColA = colA, ColB = colB, ValueOhms = Math.Max(10.0, ohms) });
            Redraw();
            if (BreadboardChanged != null) BreadboardChanged(this, EventArgs.Empty);
        }

        public void AddSeriesCapacitor(double uF)
        {
            int colA = _parts.Count > 0 ? Math.Min(10, _parts[_parts.Count - 1].ColA) : 6;
            _parts.Add(new BreadboardPart { Kind = "CAP", ColA = colA, ColB = 10, ValueOhms = Math.Max(0.1, uF) });
            Redraw();
            if (BreadboardChanged != null) BreadboardChanged(this, EventArgs.Empty);
        }

        public void AddDiode()
        {
            int colA = _parts.Count > 0 ? Math.Min(10, _parts[_parts.Count - 1].ColA) : 6;
            _parts.Add(new BreadboardPart { Kind = "D", ColA = colA, ColB = 10, ValueOhms = 0.7 });
            Redraw();
            if (BreadboardChanged != null) BreadboardChanged(this, EventArgs.Empty);
        }

        public void ResetParts()
        {
            _parts.Clear();
            _parts.Add(new BreadboardPart { Kind = "R", ColA = 2, ColB = 6, ValueOhms = 330.0 });
            _parts.Add(new BreadboardPart { Kind = "LED", ColA = 6, ColB = 10, ValueOhms = 1.85 });
            _probeColumn = 6;
            _faultInjectMode = 0;
            Redraw();
            if (BreadboardChanged != null) BreadboardChanged(this, EventArgs.Empty);
        }

        public string ExportNetSpec()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < _parts.Count; i++)
            {
                if (i > 0) sb.Append(';');
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0}:{1}:{2}:{3:G6}",
                    _parts[i].Kind, _parts[i].ColA, _parts[i].ColB, _parts[i].ValueOhms);
            }
            return sb.ToString();
        }

        private int MapColumnToMnaNode(int col)
        {
            if (col <= 2) return 1;      // +V rail
            if (col >= 10) return 0;     // GND rail
            return Math.Max(2, Math.Min(9, (col - 2) / 2 + 1));
        }

        public double MeasureProbeVoltage(out double currentMa, out bool ledWarning)
        {
            var mnaNodes = new List<BreadboardComponentNode>();
            for (int i = 0; i < _parts.Count; i++)
            {
                BreadboardPart p = _parts[i];
                string k = p.Kind == "CAP" ? "C" : p.Kind;
                mnaNodes.Add(new BreadboardComponentNode
                {
                    Kind = k,
                    NodeA = MapColumnToMnaNode(p.ColA),
                    NodeB = MapColumnToMnaNode(p.ColB),
                    Value = p.ValueOhms
                });
            }
            int pNode = MapColumnToMnaNode(_probeColumn);
            if (pNode == 0)
            {
                _lastMna = DspPhaseW2Engine.SolveCustomSchematicMna(mnaNodes.ToArray(), _supplyV, 2, 1e7, _faultInjectMode);
                currentMa = _lastMna.TotalSupplyCurrentMa;
                ledWarning = _lastMna.LedOvercurrentWarning || _lastMna.ShortCircuitFault;
                return 0.0;
            }
            _lastMna = DspPhaseW2Engine.SolveCustomSchematicMna(mnaNodes.ToArray(), _supplyV, pNode, 1e7, _faultInjectMode);
            currentMa = _lastMna.TotalSupplyCurrentMa;
            ledWarning = _lastMna.LedOvercurrentWarning || _lastMna.ShortCircuitFault;
            return _lastMna.ProbeMeasuredV;
        }

        private void OnBoardClick(object sender, MouseButtonEventArgs e)
        {
            double w = ActualWidth;
            if (w < 60) return;
            Point p = e.GetPosition(this);
            int col = Math.Max(1, Math.Min(14, (int)Math.Round((p.X - 30.0) / Math.Max(12.0, (w - 60.0) / 14.0)) + 1));
            _probeColumn = col;
            Redraw();
            if (BreadboardChanged != null) BreadboardChanged(this, EventArgs.Empty);
        }

        public void Redraw()
        {
            Children.Clear();
            double w = ActualWidth, h = ActualHeight;
            if (w < 60 || h < 60) return;

            Brush fg = (Application.Current != null ? Application.Current.TryFindResource("Brush.Text") as Brush : null) ?? Brushes.SlateGray;
            Brush surface = (Application.Current != null ? Application.Current.TryFindResource("Brush.SurfaceAlt") as Brush : null) ?? Brushes.Black;
            Brush border = (Application.Current != null ? Application.Current.TryFindResource("Brush.Border") as Brush : null) ?? Brushes.Gray;

            Children.Add(new Rectangle { Width = w, Height = h, Fill = surface, Stroke = border, StrokeThickness = 1, RadiusX = 6, RadiusY = 6 });

            double padX = 28.0;
            double stepX = (w - 2 * padX) / 14.0;
            double railTop = 34.0, railBot = h - 32.0;
            Children.Add(new Line { X1 = padX, Y1 = railTop, X2 = w - padX, Y2 = railTop, Stroke = Brushes.IndianRed, StrokeThickness = 2.0 });
            Children.Add(new Line { X1 = padX, Y1 = railBot, X2 = w - padX, Y2 = railBot, Stroke = Brushes.CornflowerBlue, StrokeThickness = 2.0 });

            for (int c = 1; c <= 14; c++)
            {
                double x = padX + (c - 1) * stepX;
                for (int r = 0; r < 5; r++)
                {
                    double y = railTop + 26.0 + r * ((railBot - railTop - 52.0) / 4.0);
                    var hole = new Ellipse { Width = 5, Height = 5, Fill = c == _probeColumn ? Brushes.Gold : border };
                    Canvas.SetLeft(hole, x - 2.5); Canvas.SetTop(hole, y - 2.5);
                    Children.Add(hole);
                }
            }

            double yMid = 0.5 * (railTop + railBot);
            for (int i = 0; i < _parts.Count; i++)
            {
                BreadboardPart pt = _parts[i];
                double x1 = padX + (pt.ColA - 1) * stepX;
                double x2 = padX + (pt.ColB - 1) * stepX;
                double yp = yMid + (i - 0.5 * (_parts.Count - 1)) * 22.0;
                Children.Add(new Line { X1 = x1, Y1 = yp, X2 = x2, Y2 = yp, Stroke = Brushes.Silver, StrokeThickness = 2.0 });
                if (pt.Kind == "LED")
                {
                    var led = new Ellipse { Width = 14, Height = 14, Fill = Brushes.LimeGreen, Stroke = Brushes.White, StrokeThickness = 1.2 };
                    Canvas.SetLeft(led, 0.5 * (x1 + x2) - 7); Canvas.SetTop(led, yp - 7);
                    Children.Add(led);
                }
                else if (pt.Kind == "CAP")
                {
                    var cap = new Ellipse { Width = 14, Height = 14, Fill = Brushes.SteelBlue, Stroke = Brushes.LightSkyBlue, StrokeThickness = 1.2 };
                    Canvas.SetLeft(cap, 0.5 * (x1 + x2) - 7); Canvas.SetTop(cap, yp - 7);
                    Children.Add(cap);
                }
                else if (pt.Kind == "D")
                {
                    var dio = new Rectangle { Width = 20, Height = 9, Fill = Brushes.DimGray, Stroke = Brushes.LightGray, RadiusX = 1, RadiusY = 1 };
                    Canvas.SetLeft(dio, 0.5 * (x1 + x2) - 10); Canvas.SetTop(dio, yp - 4.5);
                    Children.Add(dio);
                }
                else
                {
                    var body = new Rectangle { Width = 28, Height = 10, Fill = Brushes.Peru, Stroke = Brushes.SaddleBrown, RadiusX = 2, RadiusY = 2 };
                    Canvas.SetLeft(body, 0.5 * (x1 + x2) - 14); Canvas.SetTop(body, yp - 5);
                    Children.Add(body);
                }
            }

            double iMa;
            bool warn;
            double vNode = MeasureProbeVoltage(out iMa, out warn);
            double px = padX + (_probeColumn - 1) * stepX;
            Children.Add(new Line { X1 = px, Y1 = railTop + 8, X2 = px, Y2 = railBot - 8, Stroke = Brushes.Gold, StrokeThickness = 1.6, StrokeDashArray = new DoubleCollection { 3, 2 } });

            var lbl = new TextBlock
            {
                Text = string.Format(CultureInfo.InvariantCulture,
                    "SPICE Breadboard (Click hole -> 10MΩ Probe): Col={0} | V={1:F3}V | I={2:F2}mA | Err={3:F2}% | {4}",
                    _probeColumn, vNode, iMa, _lastMna.DmmLoadingErrorPct,
                    warn ? "FAULT/OVERCURRENT!" : "SAFE"),
                Foreground = warn ? Brushes.OrangeRed : fg,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10.5
            };
            Canvas.SetLeft(lbl, 10); Canvas.SetTop(lbl, 8);
            Children.Add(lbl);
        }
    }
}
