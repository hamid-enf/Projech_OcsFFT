// =====================================================================
// ENF OcsFFT — App / Controls / NativeMesh3DPlot.cs
// ---------------------------------------------------------------------
// Interactive 3D CPU wireframe surface powered by Enf.OcsFFT.Charting.Native
// NativeMeshSurface & NativeHeightMesh. Left-drag directly orbits the 3D
// model from any angle; mouse-wheel or right-drag zooms; Shift+Left pans;
// double-click resets camera.
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Native;

namespace Enf.OcsFFT.App.Controls
{
    public sealed class NativeMesh3DPlot : Grid
    {
        private readonly NativeMeshSurface _mesh;
        private readonly Button _dragBtn;
        private readonly TextBlock _captionText;
        private bool _userToggledAxes;

        public NativeMesh3DPlot()
        {
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            bar.Children.Add(MakeBtn("Rotate", delegate { _mesh.Rotate(); }));
            bar.Children.Add(MakeBtn("3D", delegate { _mesh.ApplyPreset(NativeMeshPreset.Oblique); }));
            bar.Children.Add(MakeBtn("Top", delegate { _mesh.ApplyPreset(NativeMeshPreset.Top); }));
            bar.Children.Add(MakeBtn("Front", delegate { _mesh.ApplyPreset(NativeMeshPreset.Front); }));
            bar.Children.Add(MakeBtn("Side", delegate { _mesh.ApplyPreset(NativeMeshPreset.Side); }));
            bar.Children.Add(MakeBtn("Wires", delegate { _mesh.CycleDirections(); }));
            bar.Children.Add(MakeBtn("Shaded", delegate { _mesh.ToggleShadedSurface(); }));
            bar.Children.Add(MakeBtn("Axes", delegate { _userToggledAxes = true; _mesh.ToggleAxes(); }));
            _dragBtn = MakeBtn("Drag: Orbit", delegate
            {
                _mesh.ToggleDragMode();
                _dragBtn.Content = _mesh.RotateOnLeftDrag ? "Drag: Orbit" : "Drag: Pan";
            });
            bar.Children.Add(_dragBtn);
            bar.Children.Add(MakeBtn("Reset", delegate { _mesh.ResetView(); }));

            _captionText = new TextBlock
            {
                FontSize = 10,
                FontFamily = new FontFamily("Consolas"),
                Foreground = new SolidColorBrush(Color.FromRgb(140, 165, 195)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            bar.Children.Add(_captionText);

            Grid.SetRow(bar, 0);
            Children.Add(bar);

            _mesh = new NativeMeshSurface();
            _mesh.SetShadedSurface(true);
            Grid.SetRow(_mesh, 1);
            Children.Add(_mesh);
        }

        private void EnsureOrbitMode()
        {
            if (!_mesh.RotateOnLeftDrag) _mesh.ToggleDragMode();
            if (!_userToggledAxes && _mesh.AxesVisible) _mesh.ToggleAxes();
            if (_dragBtn != null)
                _dragBtn.Content = _mesh.RotateOnLeftDrag ? "Drag: Orbit" : "Drag: Pan";
        }

        private static Button MakeBtn(string label, RoutedEventHandler onClick)
        {
            var b = new Button
            {
                Content = label,
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 0, 4, 2),
                FontSize = 10.5
            };
            b.Click += onClick;
            return b;
        }

        public void SetSmith3D(double[] trackRe, double[] trackIm, Complex startPt, Complex endPt)
        {
            const int n = 41;
            var h = new double[n, n];
            for (int r = 0; r < n; r++)
            {
                double im = 1.0 - 2.0 * r / (n - 1);
                for (int c = 0; c < n; c++)
                {
                    double re = -1.0 + 2.0 * c / (n - 1);
                    double mag = Math.Sqrt(re * re + im * im);
                    if (mag > 1.02)
                    {
                        h[r, c] = double.NaN;
                    }
                    else
                    {
                        double clamped = Math.Min(1.0, mag);
                        double z = -1.0 + 2.0 * Math.Pow(clamped, 0.85);
                        if (trackRe != null && trackIm != null)
                        {
                            double minD2 = 1e9;
                            for (int k = 0; k < trackRe.Length; k++)
                            {
                                double dr = re - trackRe[k];
                                double di = im - trackIm[k];
                                double d2 = dr * dr + di * di;
                                if (d2 < minD2) minD2 = d2;
                            }
                            if (minD2 < 0.014) z = Math.Min(1.0, z + 0.25 * Math.Exp(-minD2 / 0.004));
                        }
                        h[r, c] = Math.Max(-1.0, Math.Min(1.0, z));
                    }
                }
            }
            _mesh.SetMesh(new NativeHeightMesh(h), 0.0, 1.0, "|Γ|");
            EnsureOrbitMode();
            _captionText.Text = string.Format(CultureInfo.InvariantCulture,
                "3D Smith (Left-Drag: Orbit · Wheel: Zoom · |Γ0|={0:F2} -> |Γin|={1:F2})",
                startPt.Magnitude, endPt.Magnitude);
        }

        public void SetPolar3D(double[] anglesDeg, double[] patternDb)
        {
            if (anglesDeg == null || patternDb == null || anglesDeg.Length < 4) return;
            const int n = 45;
            var h = new double[n, n];
            for (int r = 0; r < n; r++)
            {
                double y = -1.0 + 2.0 * r / (n - 1);
                for (int c = 0; c < n; c++)
                {
                    double x = -1.0 + 2.0 * c / (n - 1);
                    double rad = Math.Sqrt(x * x + y * y);
                    if (rad > 1.02) { h[r, c] = double.NaN; continue; }
                    double thetaDeg = Math.Atan2(x, Math.Max(1e-4, Math.Sqrt(Math.Max(0.0, 1.0 - x * x)))) * 180.0 / Math.PI;
                    double db = SamplePatternDb(anglesDeg, patternDb, thetaDeg);
                    double phiRoll = Math.Cos(0.5 * Math.PI * Math.Min(1.0, Math.Abs(y)));
                    double norm = Math.Max(0.0, (db + 45.0) / 45.0) * Math.Max(0.1, phiRoll);
                    h[r, c] = -1.0 + 2.0 * Math.Max(0.0, Math.Min(1.0, norm));
                }
            }
            _mesh.SetMesh(new NativeHeightMesh(h), -45.0, 0.0, "dB");
            EnsureOrbitMode();
            _captionText.Text = "3D Radiation Lobe (Left-Drag: Orbit · Wheel: Zoom · Shift+Drag: Pan)";
        }

        public void SetSurfaceData(double[,] z, double zMin, double zMax, string unit)
        {
            if (z == null) return;
            int rows = z.GetLength(0), cols = z.GetLength(1);
            if (rows < 2 || cols < 2) return;
            int sideR = Math.Min(NativeHeightMesh.MaxSide, rows);
            int sideC = Math.Min(NativeHeightMesh.MaxSide, cols);
            double span = Math.Max(1e-9, zMax - zMin);
            var h = new double[sideR, sideC];
            for (int r = 0; r < sideR; r++)
            {
                int sr = (int)((long)r * (rows - 1) / Math.Max(1, sideR - 1));
                for (int c = 0; c < sideC; c++)
                {
                    int sc = (int)((long)c * (cols - 1) / Math.Max(1, sideC - 1));
                    double v = z[sr, sc];
                    if (double.IsNaN(v) || double.IsInfinity(v)) h[r, c] = double.NaN;
                    else h[r, c] = Math.Max(-1.0, Math.Min(1.0, -1.0 + 2.0 * ((v - zMin) / span)));
                }
            }
            _mesh.SetMesh(new NativeHeightMesh(h), zMin, zMax, unit ?? "");
            EnsureOrbitMode();
            _captionText.Text = "3D Surface (Left-Drag: Orbit · Wheel: Zoom · Shift+Drag: Pan)";
        }

        private static double SamplePatternDb(double[] angles, double[] db, double thetaDeg)
        {
            if (thetaDeg <= angles[0]) return db[0];
            if (thetaDeg >= angles[angles.Length - 1]) return db[db.Length - 1];
            double frac = (thetaDeg - angles[0]) / Math.Max(1e-9, angles[angles.Length - 1] - angles[0]);
            int idx = Math.Max(0, Math.Min(angles.Length - 1, (int)Math.Round(frac * (angles.Length - 1))));
            return db[idx];
        }
    }
}
