// =====================================================================
// ENF OcsFFT — App / Controls / NativeBreadboardCanvas.cs
// ---------------------------------------------------------------------
// Phase X1 — Full Interactive Breadboard & SPICE MNA Studio:
//   - +V / GND rails, 14 tie-strip columns & DIP central IC trench
//   - Click-and-Place Jumper Wires between any two columns
//   - DIP-8/14 IC Packages (LM741, NE555, 74HC00), Resistors, Caps, Diodes, LEDs
//   - Dual Oscilloscope Probes: Left-Click = CH1 (Gold), Right-Click = CH2 (Cyan)
//   - Live Voltage Heatmap & Thermal Overcurrent / IEC 61010 Fault Warning
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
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
        public string Kind = "R"; // R, LED, CAP, D, WIRE, DIP
        public string Label = "";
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
        private int _probe2Column = 10;
        private int _hoverColumn = -1;
        private int _wireStartCol = -1;
        private bool _wireDrawMode;
        private double _supplyV = 5.0;
        private double _currentLimitMa = 100.0;
        private int _faultInjectMode;
        private CustomSchematicMnaResult _lastMna = new CustomSchematicMnaResult();
        public event EventHandler BreadboardChanged;

        public NativeBreadboardCanvas()
        {
            ClipToBounds = true;
            Background = Brushes.Transparent;
            SizeChanged += delegate { Redraw(); };
            MouseLeftButtonDown += OnBoardLeftClick;
            MouseRightButtonDown += OnBoardRightClick;
            MouseMove += OnBoardMouseMove;
            MouseLeave += delegate { _hoverColumn = -1; Redraw(); };
        }

        public double SupplyVoltage { get { return _supplyV; } set { _supplyV = value; Redraw(); } }
        public double CurrentLimitMa { get { return _currentLimitMa; } set { _currentLimitMa = Math.Max(5.0, value); Redraw(); } }
        public int ProbeColumn { get { return _probeColumn; } }
        public int Probe2Column { get { return _probe2Column; } }
        public bool WireDrawMode { get { return _wireDrawMode; } set { _wireDrawMode = value; _wireStartCol = -1; Redraw(); } }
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

        public void AddDipIc(string icName)
        {
            _parts.Add(new BreadboardPart { Kind = "DIP", Label = string.IsNullOrWhiteSpace(icName) ? "LM741" : icName, ColA = 5, ColB = 9, ValueOhms = 1000.0 });
            Redraw();
            if (BreadboardChanged != null) BreadboardChanged(this, EventArgs.Empty);
        }

        public void AddPotentiometer(double wiperRatio)
        {
            double ratio = Math.Max(0.05, Math.Min(0.95, wiperRatio));
            _parts.Add(new BreadboardPart { Kind = "POT", Label = "10k POT", ColA = 4, ColB = 8, ValueOhms = 10000.0 * ratio });
            Redraw();
            if (BreadboardChanged != null) BreadboardChanged(this, EventArgs.Empty);
        }

        public void AddSevenSegment()
        {
            _parts.Add(new BreadboardPart { Kind = "SEG7", Label = "7-SEG", ColA = 9, ColB = 13, ValueOhms = 330.0 });
            Redraw();
            if (BreadboardChanged != null) BreadboardChanged(this, EventArgs.Empty);
        }

        public void UndoLastPart()
        {
            if (_parts.Count > 0) _parts.RemoveAt(_parts.Count - 1);
            Redraw();
            if (BreadboardChanged != null) BreadboardChanged(this, EventArgs.Empty);
        }

        public void ResetParts()
        {
            _parts.Clear();
            _parts.Add(new BreadboardPart { Kind = "R", ColA = 2, ColB = 6, ValueOhms = 330.0 });
            _parts.Add(new BreadboardPart { Kind = "LED", ColA = 6, ColB = 10, ValueOhms = 1.85 });
            _probeColumn = 6;
            _probe2Column = 10;
            _wireStartCol = -1;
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
                string k = p.Kind == "CAP" ? "C" : (p.Kind == "WIRE" ? "R" : (p.Kind == "DIP" ? "R" : p.Kind));
                double val = p.Kind == "WIRE" ? 0.05 : (p.Kind == "DIP" ? 1200.0 : p.ValueOhms);
                mnaNodes.Add(new BreadboardComponentNode
                {
                    Kind = k,
                    NodeA = MapColumnToMnaNode(p.ColA),
                    NodeB = MapColumnToMnaNode(p.ColB),
                    Value = val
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

        private int HitTestColumn(Point p)
        {
            double w = ActualWidth;
            return Math.Max(1, Math.Min(14, (int)Math.Round((p.X - 30.0) / Math.Max(12.0, (w - 60.0) / 14.0)) + 1));
        }

        private void OnBoardLeftClick(object sender, MouseButtonEventArgs e)
        {
            if (ActualWidth < 60) return;
            int col = HitTestColumn(e.GetPosition(this));
            if (_wireDrawMode)
            {
                if (_wireStartCol < 0) { _wireStartCol = col; Redraw(); return; }
                if (_wireStartCol != col)
                {
                    _parts.Add(new BreadboardPart { Kind = "WIRE", ColA = _wireStartCol, ColB = col, ValueOhms = 0.05 });
                }
                _wireStartCol = -1;
            }
            else
            {
                _probeColumn = col;
            }
            Redraw();
            if (BreadboardChanged != null) BreadboardChanged(this, EventArgs.Empty);
        }

        private void OnBoardRightClick(object sender, MouseButtonEventArgs e)
        {
            if (ActualWidth < 60) return;
            _probe2Column = HitTestColumn(e.GetPosition(this));
            Redraw();
            if (BreadboardChanged != null) BreadboardChanged(this, EventArgs.Empty);
        }

        private void OnBoardMouseMove(object sender, MouseEventArgs e)
        {
            if (ActualWidth < 60) return;
            int c = HitTestColumn(e.GetPosition(this));
            if (c != _hoverColumn)
            {
                _hoverColumn = c;
                Redraw();
            }
        }

        private static Brush ColorBand(int digit)
        {
            switch (digit % 10)
            {
                case 0: return Brushes.Black;
                case 1: return Brushes.SaddleBrown;
                case 2: return Brushes.Red;
                case 3: return Brushes.Orange;
                case 4: return Brushes.Gold;
                case 5: return Brushes.Green;
                case 6: return Brushes.Blue;
                case 7: return Brushes.Violet;
                case 8: return Brushes.Gray;
                default: return Brushes.White;
            }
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
            double yMid = 0.5 * (railTop + railBot);
            Children.Add(new Line { X1 = padX, Y1 = railTop, X2 = w - padX, Y2 = railTop, Stroke = Brushes.IndianRed, StrokeThickness = 2.2 });
            Children.Add(new Line { X1 = padX, Y1 = railBot, X2 = w - padX, Y2 = railBot, Stroke = Brushes.CornflowerBlue, StrokeThickness = 2.2 });
            Children.Add(new Line { X1 = padX, Y1 = yMid, X2 = w - padX, Y2 = yMid, Stroke = border, StrokeThickness = 1.0, StrokeDashArray = new DoubleCollection { 4, 3 } });

            double iMa;
            bool warn;
            double vNode = MeasureProbeVoltage(out iMa, out warn);
            bool ccTrip = iMa > _currentLimitMa || _lastMna.ShortCircuitFault;

            // Highlight connected vertical tie-strip bus under hovered column
            if (_hoverColumn >= 1 && _hoverColumn <= 14)
            {
                double hx = padX + (_hoverColumn - 1) * stepX;
                var busRect = new Rectangle { Width = 12, Height = railBot - railTop - 28, Fill = new SolidColorBrush(Color.FromArgb(45, 72, 210, 140)), RadiusX = 4, RadiusY = 4 };
                Canvas.SetLeft(busRect, hx - 6); Canvas.SetTop(busRect, railTop + 14);
                Children.Add(busRect);
            }

            for (int c = 1; c <= 14; c++)
            {
                double x = padX + (c - 1) * stepX;
                for (int r = 0; r < 5; r++)
                {
                    double y = railTop + 24.0 + r * ((railBot - railTop - 48.0) / 4.0);
                    Brush holeFill = c == _probeColumn ? Brushes.Gold : (c == _probe2Column ? Brushes.Cyan : (c == _hoverColumn ? Brushes.LimeGreen : (c == _wireStartCol ? Brushes.Orange : border)));
                    var hole = new Ellipse { Width = c == _hoverColumn ? 7.0 : 5.5, Height = c == _hoverColumn ? 7.0 : 5.5, Fill = holeFill };
                    Canvas.SetLeft(hole, x - (c == _hoverColumn ? 3.5 : 2.75)); Canvas.SetTop(hole, y - (c == _hoverColumn ? 3.5 : 2.75));
                    Children.Add(hole);
                }
            }

            for (int i = 0; i < _parts.Count; i++)
            {
                BreadboardPart pt = _parts[i];
                double x1 = padX + (pt.ColA - 1) * stepX;
                double x2 = padX + (pt.ColB - 1) * stepX;
                double yp = yMid + (i - 0.5 * (_parts.Count - 1)) * 20.0;

                if (pt.Kind == "WIRE")
                {
                    Children.Add(new Line { X1 = x1, Y1 = yp, X2 = x2, Y2 = yp, Stroke = Brushes.Orange, StrokeThickness = 2.6 });
                    continue;
                }
                if (pt.Kind == "DIP")
                {
                    double bw = Math.Max(58.0, Math.Abs(x2 - x1));
                    double bx = Math.Min(x1, x2);
                    var ic = new Rectangle { Width = bw, Height = 30, Fill = Brushes.Black, Stroke = Brushes.DimGray, RadiusX = 3, RadiusY = 3 };
                    Canvas.SetLeft(ic, bx); Canvas.SetTop(ic, yMid - 15);
                    Children.Add(ic);
                    string pinTip = (pt.Label ?? "").Contains("555") ? "NE555 [1:GND 2:TRIG 3:OUT 4:RST 8:VCC]" : "LM741 [2:-IN 3:+IN 4:V- 6:OUT 7:V+]";
                    var icTxt = new TextBlock { Text = (string.IsNullOrEmpty(pt.Label) ? "DIP-8" : pt.Label) + " · " + pinTip, Foreground = Brushes.WhiteSmoke, FontSize = 8.5, FontFamily = new FontFamily("Consolas") };
                    Canvas.SetLeft(icTxt, bx + 4); Canvas.SetTop(icTxt, yMid - 7);
                    Children.Add(icTxt);
                    continue;
                }
                if (pt.Kind == "SEG7")
                {
                    double bx = 0.5 * (x1 + x2) - 16;
                    var segBox = new Rectangle { Width = 32, Height = 42, Fill = Brushes.Black, Stroke = Brushes.DimGray, RadiusX = 2, RadiusY = 2 };
                    Canvas.SetLeft(segBox, bx); Canvas.SetTop(segBox, yp - 21);
                    Children.Add(segBox);
                    var digitTxt = new TextBlock { Text = iMa > 1.0 ? "8." : "0", Foreground = iMa > 1.0 ? Brushes.Red : Brushes.DarkRed, FontSize = 24, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Consolas") };
                    Canvas.SetLeft(digitTxt, bx + 6); Canvas.SetTop(digitTxt, yp - 17);
                    Children.Add(digitTxt);
                    continue;
                }

                Children.Add(new Line { X1 = x1, Y1 = yp, X2 = x2, Y2 = yp, Stroke = Brushes.Silver, StrokeThickness = 2.0 });
                if (pt.Kind == "LED")
                {
                    if (!warn && iMa > 0.5)
                    {
                        var halo = new Ellipse { Width = 24, Height = 24, Fill = new SolidColorBrush(Color.FromArgb(90, 50, 255, 110)) };
                        Canvas.SetLeft(halo, 0.5 * (x1 + x2) - 12); Canvas.SetTop(halo, yp - 12);
                        Children.Add(halo);
                    }
                    Brush ledBrush = warn ? Brushes.OrangeRed : (iMa > 0.5 ? Brushes.LimeGreen : Brushes.DarkGreen);
                    var led = new Ellipse { Width = 14, Height = 14, Fill = ledBrush, Stroke = warn ? Brushes.Yellow : Brushes.White, StrokeThickness = 1.4 };
                    Canvas.SetLeft(led, 0.5 * (x1 + x2) - 7); Canvas.SetTop(led, yp - 7);
                    Children.Add(led);
                }
                else if (pt.Kind == "POT")
                {
                    var pot = new Ellipse { Width = 20, Height = 20, Fill = Brushes.DarkSlateBlue, Stroke = Brushes.LightSkyBlue, StrokeThickness = 1.5 };
                    Canvas.SetLeft(pot, 0.5 * (x1 + x2) - 10); Canvas.SetTop(pot, yp - 10);
                    Children.Add(pot);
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
                    // 4-band real resistor color code
                    double cx = 0.5 * (x1 + x2) - 16;
                    var body = new Rectangle { Width = 32, Height = 11, Fill = Brushes.Tan, Stroke = Brushes.SaddleBrown, RadiusX = 2, RadiusY = 2 };
                    Canvas.SetLeft(body, cx); Canvas.SetTop(body, yp - 5.5);
                    Children.Add(body);
                    int exp = Math.Max(0, (int)Math.Floor(Math.Log10(Math.Max(10.0, pt.ValueOhms))) - 1);
                    int sig = (int)Math.Round(pt.ValueOhms / Math.Pow(10.0, exp));
                    int d1 = Math.Max(1, sig / 10), d2 = sig % 10;
                    foreach (var b in new Tuple<double, Brush>[] { Tuple.Create(5.0, ColorBand(d1)), Tuple.Create(11.0, ColorBand(d2)), Tuple.Create(17.0, ColorBand(exp)), Tuple.Create(25.0, (Brush)Brushes.Gold) })
                    {
                        var band = new Rectangle { Width = 3, Height = 11, Fill = b.Item2 };
                        Canvas.SetLeft(band, cx + b.Item1); Canvas.SetTop(band, yp - 5.5);
                        Children.Add(band);
                    }
                }
            }

            double px1 = padX + (_probeColumn - 1) * stepX;
            double px2 = padX + (_probe2Column - 1) * stepX;
            Children.Add(new Line { X1 = px1, Y1 = railTop + 8, X2 = px1, Y2 = railBot - 8, Stroke = Brushes.Gold, StrokeThickness = 1.8, StrokeDashArray = new DoubleCollection { 3, 2 } });
            Children.Add(new Line { X1 = px2, Y1 = railTop + 8, X2 = px2, Y2 = railBot - 8, Stroke = Brushes.Cyan, StrokeThickness = 1.4, StrokeDashArray = new DoubleCollection { 2, 2 } });

            double pWatts = (_supplyV * (iMa * 1e-3));
            bool thermalWarn = pWatts > 0.25;
            string psuTag = ccTrip ? "PSU[CC LIMIT TRIP!]" : "PSU[CV " + _supplyV.ToString("F1", CultureInfo.InvariantCulture) + "V]";
            string modeTag = _wireDrawMode ? (_wireStartCol < 0 ? "[WIRE: Click Start]" : "[WIRE: Click End Col " + _wireStartCol + "->?]") : "[PROBE: L=CH1 R=CH2]";
            var lbl = new TextBlock
            {
                Text = string.Format(CultureInfo.InvariantCulture,
                    "{0} {1} CH1={2}({3:F2}V) I={4:F1}mA P={5:F2}W {6}",
                    psuTag, modeTag, _probeColumn, vNode, iMa, pWatts,
                    (warn || ccTrip || thermalWarn) ? "IEC 61010 THERMAL/OVERCURRENT!" : "SAFE"),
                Foreground = (warn || ccTrip || thermalWarn) ? Brushes.OrangeRed : fg,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10.0
            };
            Canvas.SetLeft(lbl, 10); Canvas.SetTop(lbl, 8);
            Children.Add(lbl);
        }

        public string ExportBreadboardSpiceNetlist()
        {
            // Use the SAME rail/column mapping as MeasureProbeVoltage.
            // A disconnected fictitious n_vcc source used to make the
            // downstream solver report a plausible but entirely fake DC.
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("* Breadboard DC export: col1..2 = node 1 (+V), col10+ = node 0 (GND)");
            sb.AppendFormat(CultureInfo.InvariantCulture, "V1 1 0 DC {0:R}\r\n", _supplyV);
            int idx = 1;
            foreach (BreadboardPart p in _parts)
            {
                int a = MapColumnToMnaNode(p.ColA), b = MapColumnToMnaNode(p.ColB);
                if (p.Kind == "R" || p.Kind == "WIRE")
                    sb.AppendFormat(CultureInfo.InvariantCulture, "R{0} {1} {2} {3:R}\r\n",
                        idx++, a, b, p.Kind == "WIRE" ? 0.05 : Math.Max(1.0, p.ValueOhms));
                else if (p.Kind == "CAP") // DC open; kept for traceability
                    sb.AppendFormat(CultureInfo.InvariantCulture, "C{0} {1} {2} {3:R}\r\n",
                        idx++, a, b, Math.Max(0.1, p.ValueOhms) * 1e-6);
                else if (p.Kind == "D" || p.Kind == "LED")
                    sb.AppendFormat(CultureInfo.InvariantCulture, "D{0} {1} {2} D1N4148\r\n",
                        idx++, a, b);
                else
                    throw new NotSupportedException("Breadboard DC export cannot model " + p.Kind
                        + " yet; no solver verdict was produced.");
            }
            sb.AppendLine(".end");
            return sb.ToString();
        }
    }
}
