// =====================================================================
// ENF OcsFFT — App / Controls / NativeBreadboardCanvas.cs
// ---------------------------------------------------------------------
// Phase V2 — Interactive K-12/TVET Breadboard with Clickable Probe:
//   - Draws +5V / GND rails and 5-hole vertical tie strips
//   - Supports adding Resistors, Capacitors, LEDs and moving a DMM probe
//   - Computes real node voltages & detects short/overload conditions
//   - Theme-aware (Dark.xaml / Light.xaml)
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Enf.OcsFFT.App.Controls
{
    public sealed class BreadboardPart
    {
        public string Kind = "R"; // R, LED, CAP
        public int ColA;
        public int ColB;
        public double ValueOhms = 220.0;
    }

    public sealed class NativeBreadboardCanvas : Canvas
    {
        private readonly List<BreadboardPart> _parts = new List<BreadboardPart>
        {
            new BreadboardPart { Kind = "R", ColA = 2, ColB = 6, ValueOhms = 330.0 },
            new BreadboardPart { Kind = "LED", ColA = 6, ColB = 10, ValueOhms = 1.8 }
        };

        private int _probeColumn = 6;
        private double _supplyV = 5.0;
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

        public void AddSeriesResistor(double ohms)
        {
            int nextCol = _parts.Count > 0 ? Math.Min(12, _parts[_parts.Count - 1].ColB + 2) : 4;
            _parts.Add(new BreadboardPart { Kind = "R", ColA = 2, ColB = nextCol, ValueOhms = ohms });
            Redraw();
            if (BreadboardChanged != null) BreadboardChanged(this, EventArgs.Empty);
        }

        public void ResetParts()
        {
            _parts.Clear();
            _parts.Add(new BreadboardPart { Kind = "R", ColA = 2, ColB = 6, ValueOhms = 330.0 });
            _parts.Add(new BreadboardPart { Kind = "LED", ColA = 6, ColB = 10, ValueOhms = 1.8 });
            _probeColumn = 6;
            Redraw();
            if (BreadboardChanged != null) BreadboardChanged(this, EventArgs.Empty);
        }

        public double MeasureProbeVoltage(out double currentMa, out bool ledWarning)
        {
            double totalR = 0.0;
            double vDropLed = 0.0;
            bool hasLed = false;
            for (int i = 0; i < _parts.Count; i++)
            {
                if (_parts[i].Kind == "R") totalR += _parts[i].ValueOhms;
                else if (_parts[i].Kind == "LED") { hasLed = true; vDropLed = 1.85; }
            }
            ledWarning = hasLed && totalR < 100.0;
            double effR = Math.Max(20.0, totalR);
            double iAmp = Math.Max(0.0, (_supplyV - (hasLed ? vDropLed : 0.0)) / effR);
            currentMa = iAmp * 1000.0;
            if (_probeColumn <= 2) return _supplyV;
            if (_probeColumn >= 10) return 0.0;
            return Math.Max(0.0, _supplyV - iAmp * totalR);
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
                double yp = yMid + (i - 0.5) * 22.0;
                Children.Add(new Line { X1 = x1, Y1 = yp, X2 = x2, Y2 = yp, Stroke = Brushes.Silver, StrokeThickness = 2.0 });
                if (pt.Kind == "LED")
                {
                    var led = new Ellipse { Width = 14, Height = 14, Fill = Brushes.LimeGreen, Stroke = Brushes.White, StrokeThickness = 1.2 };
                    Canvas.SetLeft(led, 0.5 * (x1 + x2) - 7); Canvas.SetTop(led, yp - 7);
                    Children.Add(led);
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
                    "Interactive Breadboard (Click hole to move DMM Probe): Col={0} | V_node={1:F2}V | I={2:F1}mA {3}",
                    _probeColumn, vNode, iMa, warn ? "[LED OVERCURRENT!]" : "[OK]"),
                Foreground = warn ? Brushes.OrangeRed : fg,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11
            };
            Canvas.SetLeft(lbl, 10); Canvas.SetTop(lbl, 8);
            Children.Add(lbl);
        }
    }
}
