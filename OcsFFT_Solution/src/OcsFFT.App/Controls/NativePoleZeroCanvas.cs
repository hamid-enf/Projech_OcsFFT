// =====================================================================
// ENF OcsFFT — App / Controls / NativePoleZeroCanvas.cs
// ---------------------------------------------------------------------
// Phase V2 — Interactive s-Plane / z-Plane Pole-Zero Drag Canvas:
//   - Drag conjugate poles (x) and zeros (o) directly with the mouse
//   - Draws Unit Circle (z-domain) or jw-axis (s-domain) + ROC shading
//   - Theme-aware (Dark.xaml / Light.xaml) and fires PolesZerosChanged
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
    public sealed class PoleZeroMarker
    {
        public bool IsPole;
        public double Re;
        public double Im;
    }

    public sealed class NativePoleZeroCanvas : Canvas
    {
        private readonly List<PoleZeroMarker> _markers = new List<PoleZeroMarker>
        {
            new PoleZeroMarker { IsPole = true, Re = 0.65, Im = 0.45 },
            new PoleZeroMarker { IsPole = false, Re = -0.75, Im = 0.25 }
        };

        private int _dragIdx = -1;
        public bool IsZDomain { get; set; } = true;
        public event EventHandler PolesZerosChanged;

        public NativePoleZeroCanvas()
        {
            ClipToBounds = true;
            Background = Brushes.Transparent;
            SizeChanged += delegate { Redraw(); };
            MouseLeftButtonDown += OnMouseDownHandler;
            MouseMove += OnMouseMoveHandler;
            MouseLeftButtonUp += OnMouseUpHandler;
        }

        public PoleZeroMarker[] GetMarkersSnapshot()
        {
            return _markers.ToArray();
        }

        public void SetPresetZDomain(double poleR, double poleAngleDeg)
        {
            double rad = poleAngleDeg * Math.PI / 180.0;
            _markers.Clear();
            _markers.Add(new PoleZeroMarker { IsPole = true, Re = poleR * Math.Cos(rad), Im = poleR * Math.Sin(rad) });
            _markers.Add(new PoleZeroMarker { IsPole = false, Re = -0.8, Im = 0.0 });
            Redraw();
        }

        public void ComputeFrequencyResponse(out double[] normFreq, out double[] magDb)
        {
            const int n = 128;
            normFreq = new double[n];
            magDb = new double[n];
            for (int k = 0; k < n; k++)
            {
                double w = Math.PI * k / (n - 1);
                normFreq[k] = w / Math.PI;
                double zr = Math.Cos(w), zi = Math.Sin(w);
                double num = 1.0, den = 1.0;
                for (int m = 0; m < _markers.Count; m++)
                {
                    PoleZeroMarker pz = _markers[m];
                    double d1 = Math.Sqrt((zr - pz.Re) * (zr - pz.Re) + (zi - pz.Im) * (zi - pz.Im));
                    double d2 = Math.Abs(pz.Im) > 1e-4
                        ? Math.Sqrt((zr - pz.Re) * (zr - pz.Re) + (zi + pz.Im) * (zi + pz.Im))
                        : 1.0;
                    double contrib = Math.Max(0.02, d1 * d2);
                    if (pz.IsPole) den *= contrib;
                    else num *= contrib;
                }
                magDb[k] = 20.0 * Math.Log10(Math.Max(1e-4, num / Math.Max(1e-4, den)));
            }
        }

        private void OnMouseDownHandler(object sender, MouseButtonEventArgs e)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 30 || h < 30) return;
            Point p = e.GetPosition(this);
            double scale = Math.Min(w, h) * 0.36;
            double cx = w * 0.5, cy = h * 0.5;
            double bestD = 22.0;
            _dragIdx = -1;
            for (int i = 0; i < _markers.Count; i++)
            {
                double mx = cx + _markers[i].Re * scale;
                double my = cy - _markers[i].Im * scale;
                double d = Math.Sqrt((p.X - mx) * (p.X - mx) + (p.Y - my) * (p.Y - my));
                if (d < bestD) { bestD = d; _dragIdx = i; }
            }
            if (_dragIdx >= 0) CaptureMouse();
        }

        private void OnMouseMoveHandler(object sender, MouseEventArgs e)
        {
            if (_dragIdx < 0) return;
            double w = ActualWidth, h = ActualHeight;
            double scale = Math.Min(w, h) * 0.36;
            double cx = w * 0.5, cy = h * 0.5;
            Point p = e.GetPosition(this);
            _markers[_dragIdx].Re = Math.Max(-1.35, Math.Min(1.35, (p.X - cx) / scale));
            _markers[_dragIdx].Im = Math.Max(0.0, Math.Min(1.35, (cy - p.Y) / scale));
            Redraw();
            if (PolesZerosChanged != null) PolesZerosChanged(this, EventArgs.Empty);
        }

        private void OnMouseUpHandler(object sender, MouseButtonEventArgs e)
        {
            _dragIdx = -1;
            if (IsMouseCaptured) ReleaseMouseCapture();
        }

        public void Redraw()
        {
            Children.Clear();
            double w = ActualWidth, h = ActualHeight;
            if (w < 40 || h < 40) return;

            Brush fg = (Application.Current != null ? Application.Current.TryFindResource("Brush.Text") as Brush : null) ?? Brushes.SlateGray;
            Brush gridBrush = (Application.Current != null ? Application.Current.TryFindResource("Brush.Border") as Brush : null) ?? Brushes.Gray;
            Brush surface = (Application.Current != null ? Application.Current.TryFindResource("Brush.SurfaceAlt") as Brush : null) ?? Brushes.Black;

            Children.Add(new Rectangle { Width = w, Height = h, Fill = surface, RadiusX = 4, RadiusY = 4 });
            double cx = w * 0.5, cy = h * 0.5;
            double scale = Math.Min(w, h) * 0.36;

            bool stable = true;
            for (int i = 0; i < _markers.Count; i++)
            {
                if (_markers[i].IsPole)
                {
                    double r = Math.Sqrt(_markers[i].Re * _markers[i].Re + _markers[i].Im * _markers[i].Im);
                    if (IsZDomain && r >= 1.0) stable = false;
                    if (!IsZDomain && _markers[i].Re >= 0.0) stable = false;
                }
            }

            // ROC & Unit Circle
            if (IsZDomain)
            {
                var uc = new Ellipse
                {
                    Width = 2 * scale, Height = 2 * scale,
                    Stroke = Brushes.DeepSkyBlue, StrokeThickness = 1.6,
                    Fill = new SolidColorBrush(stable ? Color.FromArgb(26, 34, 197, 94) : Color.FromArgb(26, 239, 68, 68))
                };
                Canvas.SetLeft(uc, cx - scale); Canvas.SetTop(uc, cy - scale);
                Children.Add(uc);
            }

            // Axes
            Children.Add(new Line { X1 = 10, Y1 = cy, X2 = w - 10, Y2 = cy, Stroke = gridBrush, StrokeThickness = 1 });
            Children.Add(new Line { X1 = cx, Y1 = 10, X2 = cx, Y2 = h - 10, Stroke = gridBrush, StrokeThickness = 1 });

            // Poles & Zeros (with conjugate)
            for (int i = 0; i < _markers.Count; i++)
            {
                PoleZeroMarker m = _markers[i];
                DrawMarker(cx + m.Re * scale, cy - m.Im * scale, m.IsPole);
                if (Math.Abs(m.Im) > 1e-3)
                    DrawMarker(cx + m.Re * scale, cy + m.Im * scale, m.IsPole);
            }

            var hdr = new TextBlock
            {
                Text = string.Format(CultureInfo.InvariantCulture,
                    "Interactive {0} Pole-Zero Drag | BIBO: {1}",
                    IsZDomain ? "z-Plane" : "s-Plane", stable ? "STABLE" : "UNSTABLE!"),
                Foreground = stable ? Brushes.LimeGreen : Brushes.OrangeRed,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold
            };
            Canvas.SetLeft(hdr, 8); Canvas.SetTop(hdr, 6);
            Children.Add(hdr);

            var hint = new TextBlock
            {
                Text = "Drag × (Pole) or ○ (Zero) with mouse",
                Foreground = fg,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10
            };
            Canvas.SetLeft(hint, 8); Canvas.SetTop(hint, h - 18);
            Children.Add(hint);
        }

        private void DrawMarker(double px, double py, bool isPole)
        {
            if (isPole)
            {
                Children.Add(new Line { X1 = px - 6, Y1 = py - 6, X2 = px + 6, Y2 = py + 6, Stroke = Brushes.OrangeRed, StrokeThickness = 2.4 });
                Children.Add(new Line { X1 = px - 6, Y1 = py + 6, X2 = px + 6, Y2 = py - 6, Stroke = Brushes.OrangeRed, StrokeThickness = 2.4 });
            }
            else
            {
                var el = new Ellipse { Width = 12, Height = 12, Stroke = Brushes.LimeGreen, StrokeThickness = 2.2 };
                Canvas.SetLeft(el, px - 6); Canvas.SetTop(el, py - 6);
                Children.Add(el);
            }
        }
    }
}
