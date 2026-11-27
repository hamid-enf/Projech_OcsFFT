// =====================================================================
// ENF OcsFFT — App / Controls / NativeSmithChartControl.cs
// ---------------------------------------------------------------------
// Interactive Smith Chart control (IEEE Std 287):
//   * Constant resistance (r) circles and constant reactance (x) arcs
//   * Optional VSWR circle and Gonzalez LNA Gain / NF circle overlay
//   * Click & drag directly on the unit disk to set normalized z = r + jx
//   * Live readout of Gamma, VSWR, Return Loss (dB), and Z (Ohms)
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Numerics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Enf.OcsFFT.App.Controls
{
    public sealed class NativeSmithChartControl : FrameworkElement
    {
        private Complex _gamma = new Complex(0.35, -0.25);
        private double _z0 = 50.0;
        private double[] _overlayRe = new double[0];
        private double[] _overlayIm = new double[0];
        private double[] _circle2Re = new double[0];
        private double[] _circle2Im = new double[0];
        private bool _dragging;
        private bool _showAdmittanceCircles = true;
        private readonly System.Collections.Generic.List<Complex> _gammaHistory = new System.Collections.Generic.List<Complex>();

        private static readonly Brush BgBrush = Freeze(new SolidColorBrush(Color.FromRgb(13, 18, 26)));
        private static readonly Brush LightBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(250, 252, 255)));
        private static readonly Pen OuterRimPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(95, 195, 225))), 1.4));
        private static readonly Pen LightOuterRimPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(30, 110, 180))), 1.4));
        private static readonly Pen GridPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(65, 130, 170, 210))), 0.9));
        private static readonly Pen LightGridPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(65, 70, 100, 140))), 0.9));
        private static readonly Pen AdmittancePen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(72, 84, 214, 168))), 0.8) { DashStyle = DashStyles.Dot });
        private static readonly Pen TrajectoryPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(255, 152, 56))), 1.8));
        private static readonly Pen Circle2Pen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(88, 224, 148))), 1.5) { DashStyle = DashStyles.Dash });
        private static readonly Brush MarkerBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 214, 102)));
        private static readonly Brush TextBrush = Freeze(new SolidColorBrush(Color.FromRgb(210, 222, 238)));
        private static readonly Brush LightTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(24, 32, 44)));
        private static readonly Typeface Mono = new Typeface("Consolas");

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

        public event EventHandler ImpedanceChanged;

        public Complex Gamma { get { return _gamma; } }
        public double Z0Ohms { get { return _z0; } set { _z0 = Math.Max(1.0, value); InvalidateVisual(); } }
        public bool ShowAdmittanceCircles { get { return _showAdmittanceCircles; } set { _showAdmittanceCircles = value; InvalidateVisual(); } }
        public void ToggleAdmittanceCircles() { _showAdmittanceCircles = !_showAdmittanceCircles; InvalidateVisual(); }

        public NativeSmithChartControl()
        {
            ClipToBounds = true;
            Focusable = true;
        }

        public void SetImpedancePoint(Complex gamma)
        {
            if (gamma.Magnitude > 0.995) gamma = Complex.FromPolarCoordinates(0.995, gamma.Phase);
            _gamma = gamma;
            InvalidateVisual();
        }

        public void SetOverlayTrajectories(double[] re1, double[] im1, double[] re2 = null, double[] im2 = null)
        {
            _overlayRe = re1 ?? new double[0];
            _overlayIm = im1 ?? new double[0];
            _circle2Re = re2 ?? new double[0];
            _circle2Im = im2 ?? new double[0];
            InvalidateVisual();
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
        {
            return new PointHitTestResult(this, hitTestParameters.HitPoint);
        }

        private void GetDisk(out Point center, out double radius)
        {
            double w = ActualWidth, h = ActualHeight;
            radius = Math.Max(20.0, Math.Min(w - 28.0, h - 42.0) * 0.5);
            center = new Point(w * 0.5, (h - 18.0) * 0.5);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 40 || h < 40) return;
            bool light = IsLightThemeActive();
            Pen gPen = light ? LightGridPen : GridPen;
            Pen rimPen = light ? LightOuterRimPen : OuterRimPen;
            dc.DrawRectangle(light ? LightBgBrush : BgBrush, null, new Rect(0, 0, w, h));

            Point c;
            double r;
            GetDisk(out c, out r);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            dc.PushClip(new EllipseGeometry(c, r + 1.0, r + 1.0));
            dc.DrawLine(gPen, new Point(c.X - r, c.Y), new Point(c.X + r, c.Y));

            double[] rVals = { 0.2, 0.5, 1.0, 2.0, 5.0 };
            for (int i = 0; i < rVals.Length; i++)
            {
                double rv = rVals[i];
                double rad = r / (1.0 + rv);
                double cx = c.X + r * (rv / (1.0 + rv));
                dc.DrawEllipse(null, gPen, new Point(cx, c.Y), rad, rad);
            }
            double[] xVals = { 0.5, 1.0, 2.0, -0.5, -1.0, -2.0 };
            for (int i = 0; i < xVals.Length; i++)
            {
                double xv = xVals[i];
                double rad = r / Math.Abs(xv);
                double cx = c.X + r;
                double cy = c.Y - r / xv;
                dc.DrawEllipse(null, gPen, new Point(cx, cy), rad, rad);
            }

            if (_showAdmittanceCircles)
            {
                double[] gVals = { 0.5, 1.0, 2.0 };
                for (int i = 0; i < gVals.Length; i++)
                {
                    double gv = gVals[i];
                    double rad = r / (1.0 + gv);
                    double cx = c.X - r * (gv / (1.0 + gv));
                    dc.DrawEllipse(null, AdmittancePen, new Point(cx, c.Y), rad, rad);
                }
                double[] bVals = { 0.5, 1.0, -0.5, -1.0 };
                for (int i = 0; i < bVals.Length; i++)
                {
                    double bv = bVals[i];
                    double rad = r / Math.Abs(bv);
                    double cx = c.X - r;
                    double cy = c.Y + r / bv;
                    dc.DrawEllipse(null, AdmittancePen, new Point(cx, cy), rad, rad);
                }
            }

            DrawPoly(dc, _overlayRe, _overlayIm, c, r, TrajectoryPen);
            DrawPoly(dc, _circle2Re, _circle2Im, c, r, Circle2Pen);
            dc.Pop();

            dc.DrawEllipse(null, rimPen, c, r, r);

            Point pt = new Point(c.X + _gamma.Real * r, c.Y - _gamma.Imaginary * r);
            dc.DrawEllipse(MarkerBrush, rimPen, pt, 5.5, 5.5);

            // Safe complex division (1+G)/(1-G) and Y = 1/Z
            Complex denom = new Complex(1.0 - _gamma.Real, -_gamma.Imaginary);
            Complex zNorm = denom.Magnitude > 1e-6 ? (1.0 + _gamma) / denom : new Complex(100, 0);
            Complex yMs = zNorm.Magnitude > 1e-6 ? (1000.0 / (_z0 * zNorm)) : new Complex(0, 0);
            double mag = _gamma.Magnitude;
            double vswr = (1.0 + mag) / Math.Max(1e-4, 1.0 - mag);
            double rlDb = mag > 1e-6 ? -20.0 * Math.Log10(mag) : 60.0;
            string info = string.Format(CultureInfo.InvariantCulture,
                "Z=({0:F1}{1:+0.0;-0.0}j)Ω | Y=({2:F1}{3:+0.1;-0.1}j)mS | |Γ|={4:F3}∠{5:F0}° | VSWR={6:F2}:1 | RL={7:F1}dB",
                zNorm.Real * _z0, zNorm.Imaginary * _z0, yMs.Real, yMs.Imaginary, mag, _gamma.Phase * 180.0 / Math.PI, vswr, rlDb);
            var ft = new FormattedText(info, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5, light ? LightTextBrush : TextBrush, dpi);
            dc.DrawText(ft, new Point(Math.Max(4.0, (w - ft.Width) * 0.5), h - ft.Height - 4.0));
        }

        private static void DrawPoly(DrawingContext dc, double[] re, double[] im, Point c, double r, Pen pen)
        {
            if (re == null || im == null || re.Length < 2 || im.Length < 2) return;
            int n = Math.Min(re.Length, im.Length);
            var geo = new StreamGeometry();
            using (StreamGeometryContext sgc = geo.Open())
            {
                sgc.BeginFigure(new Point(c.X + re[0] * r, c.Y - im[0] * r), false, false);
                for (int i = 1; i < n; i++)
                    sgc.LineTo(new Point(c.X + re[i] * r, c.Y - im[i] * r), true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);
            if (n <= 12)
            {
                for (int i = 0; i < n; i++)
                {
                    Point np = new Point(c.X + re[i] * r, c.Y - im[i] * r);
                    dc.DrawEllipse(i == n - 1 ? Brushes.LimeGreen : MarkerBrush, pen, np, 3.8, 3.8);
                }
            }
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            _dragging = true;
            CaptureMouse();
            UpdateFromMouse(e.GetPosition(this));
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging) UpdateFromMouse(e.GetPosition(this));
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            _dragging = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
        }

        private void UpdateFromMouse(Point p)
        {
            Point c; double r;
            GetDisk(out c, out r);
            double gr = (p.X - c.X) / r;
            double gi = -(p.Y - c.Y) / r;
            Complex g = new Complex(gr, gi);
            if (g.Magnitude > 0.98) g = Complex.FromPolarCoordinates(0.98, g.Phase);
            _gamma = g;
            InvalidateVisual();
            EventHandler h = ImpedanceChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private static Complex SafeNonZero(Complex z)
        {
            return z.Magnitude < 1e-6 ? Complex.FromPolarCoordinates(1e-6, z.Phase) : z;
        }

        public string AddMatchingStep(string elemKind, double valueVal, double freqHz)
        {
            // IEEE Std 287 interactive Smith Chart Ladder Matching (Lumped + Open/Short Stubs + TxLine)
            _gammaHistory.Add(_gamma);
            Complex zNorm = (Complex.One + _gamma) / SafeNonZero(Complex.One - _gamma);
            Complex zOhms = zNorm * _z0;
            double w = 2.0 * Math.PI * Math.Max(1e6, freqHz);
            string kind = (elemKind ?? "SeriesL").ToUpperInvariant();
            Complex gNew = _gamma;
            if (kind == "SERIESTXLINE")
            {
                // Rotate on constant |Gamma| circle by electrical length valueVal (wavelengths)
                double theta = 2.0 * Math.PI * valueVal;
                gNew = _gamma * Complex.FromPolarCoordinates(1.0, -2.0 * theta);
                zOhms = _z0 * (Complex.One + gNew) / SafeNonZero(Complex.One - gNew);
            }
            else if (kind == "OPENSTUB" || kind == "SHORTSTUB")
            {
                // Shunt admittance stub: B_open = Y0 * tan(2*pi*len), B_short = -Y0 * cot(2*pi*len)
                double betaL = 2.0 * Math.PI * Math.Max(0.01, Math.Min(0.49, valueVal));
                double bNorm = (kind == "OPENSTUB") ? Math.Tan(betaL) : (-1.0 / Math.Tan(betaL));
                Complex yNorm = Complex.One / SafeNonZero(zNorm);
                yNorm += new Complex(0.0, bNorm);
                zOhms = _z0 / SafeNonZero(yNorm);
                gNew = (zOhms - _z0) / (zOhms + _z0);
            }
            else
            {
                if (kind == "SERIESL") zOhms += new Complex(0.0, w * valueVal * 1e-9);
                else if (kind == "SERIESC") zOhms += new Complex(0.0, -1.0 / (w * Math.Max(0.01, valueVal) * 1e-12));
                else if (kind == "SHUNTC")
                {
                    Complex y = Complex.One / SafeNonZero(zOhms);
                    y += new Complex(0.0, w * valueVal * 1e-12);
                    zOhms = Complex.One / SafeNonZero(y);
                }
                else if (kind == "SHUNTL")
                {
                    Complex y = Complex.One / SafeNonZero(zOhms);
                    y += new Complex(0.0, -1.0 / (w * Math.Max(0.01, valueVal) * 1e-9));
                    zOhms = Complex.One / SafeNonZero(y);
                }
                gNew = (zOhms - _z0) / (zOhms + _z0);
            }

            var reList = new double[_overlayRe.Length + 2];
            var imList = new double[_overlayIm.Length + 2];
            for (int i = 0; i < _overlayRe.Length; i++) { reList[i] = _overlayRe[i]; imList[i] = _overlayIm[i]; }
            reList[reList.Length - 2] = _gamma.Real; imList[imList.Length - 2] = _gamma.Imaginary;
            reList[reList.Length - 1] = gNew.Real; imList[imList.Length - 1] = gNew.Imaginary;
            _overlayRe = reList;
            _overlayIm = imList;
            _gamma = gNew;
            InvalidateVisual();

            double vswr = (1.0 + gNew.Magnitude) / Math.Max(1e-4, 1.0 - gNew.Magnitude);
            return string.Format(CultureInfo.InvariantCulture,
                "[AH0 IEEE 287 Smith] +{0}({1:F3}) -> Z={2:F1}{3:+0.00;-0.00} // FIX RF-24: susceptance F2 not F1 stray digitj Ohm | |Gamma|={4:F3} | VSWR={5:F2}:1 | B={6:F3} mS",
                elemKind, valueVal, zOhms.Real, zOhms.Imaginary, gNew.Magnitude, vswr);
        }

        public void UndoLastMatchingStep()
        {
            if (_gammaHistory.Count > 0)
            {
                _gamma = _gammaHistory[_gammaHistory.Count - 1];
                _gammaHistory.RemoveAt(_gammaHistory.Count - 1);
            }
            if (_overlayRe.Length >= 2)
            {
                var r = new double[_overlayRe.Length - 2];
                var im = new double[_overlayIm.Length - 2];
                Array.Copy(_overlayRe, r, r.Length);
                Array.Copy(_overlayIm, im, im.Length);
                _overlayRe = r;
                _overlayIm = im;
            }
            InvalidateVisual();
        }

        public void ClearMatchingLadder()
        {
            _gammaHistory.Clear();
            _overlayRe = new double[0];
            _overlayIm = new double[0];
            InvalidateVisual();
        }

        public string SolveSlottedLineUnknownZl(double vswr, double dMinOverLambda)
        {
            double s = Math.Max(1.0, vswr);
            double gammaMag = (s - 1.0) / (s + 1.0);
            double phi = 4.0 * Math.PI * dMinOverLambda - Math.PI;
            Complex g = Complex.FromPolarCoordinates(gammaMag, phi);
            Complex z = _z0 * (Complex.One + g) / (Complex.One - g);
            _gamma = g;
            InvalidateVisual();
            return string.Format(CultureInfo.InvariantCulture,
                "[AF0 Slotted-Line IEEE 287] VSWR={0:F2}, d_min/lam={1:F3} -> Z_L = {2:F2}{3:+0.00;-0.00}j Ohm",
                s, dMinOverLambda, z.Real, z.Imaginary);
        }

        private static Brush Freeze(Brush b) { b.Freeze(); return b; }
        private static Pen FreezePen(Pen p) { p.Freeze(); return p; }
    }
}
