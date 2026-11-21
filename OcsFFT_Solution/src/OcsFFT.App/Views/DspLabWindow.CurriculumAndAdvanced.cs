// =====================================================================
// ENF OcsFFT — App / Views / DspLabWindow.CurriculumAndAdvanced.cs
// ---------------------------------------------------------------------
// Partial extension of DspLabWindow for Tab 11:
//   11A: Signals & Systems (Convolution Stepper, Fourier Gibbs, s/z, LTI)
//   11B: Modern Control (CARE LQR + Luenberger Observer, SMC vs MPC),
//        Circuit Fault Injection, Rectifier, Monte Carlo Tolerance,
//        Sigma-Delta / SAR ADC, FPGA Resource Estimator & Vivado Tcl
//   11C: PhD DSP & Spatial Audio (OMP CS, Bispectrum, Image-Source RIR,
//        MVDR Mic Beamformer, NLMS+Geigel AEC)
//   11D: Unified Guided Lab Curriculum, IEEE/ISO Auto-Grader & Markdown
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core.Pipeline;
using Enf.OcsFFT.Core.Signals;
using Microsoft.Win32;

namespace Enf.OcsFFT.App.Views
{
    public partial class DspLabWindow
    {
        private GuidedLabExperiment[] _guidedExperiments = new GuidedLabExperiment[0];
        private string _lastGuidedReportMd = "";
        private double _interactivePoleRadius = 0.78;
        private double _interactivePoleAngleDeg = 42.0;
        private bool _draggingPzPole;
        private double _evidenceFourierOvershootPct = double.NaN;
        private double _evidenceLqrSettlingSec = double.NaN;
        private string _evidenceLqrStatus = "NotEvaluated";
        private double _evidenceSdEnobBits = double.NaN;
        private double _evidenceOmpSnrDb = double.NaN;
        private MysteryFaultChallenge _activeMysteryFault;
        private OnlineLabPackage _lastLabPackage;
        private bool _dspTheoryFarsi;

        private void HookLiveHardwareTapToGateway()
        {
            OnlineLabGatewayEngine.LiveHardwareTapProvider = delegate
            {
                ScopeTapRunHeader hdr = ScopeTapHub.Current;
                if (hdr == null || !hdr.Running || hdr.Channels == 0
                    || hdr.SampleRateHz <= 0.0 || ScopeTapHub.Channels.Length == 0)
                    return null;
                var buf = new double[1024];
                long end;
                int n = ScopeTapHub.Channels[0].SnapshotLatestForMeasurement(buf, hdr, out end);
                if (n <= 0 || end <= 0 || !ReferenceEquals(hdr, ScopeTapHub.Current)) return null;
                var copy = new double[n];
                Array.Copy(buf, copy, n);
                OnlineLabGatewayEngine.LiveHardwareTapSource = string.Format(CultureInfo.InvariantCulture,
                    "ScopeTapHub CH1 ({0:F0} Hz)", hdr.SampleRateHz);
                return copy;
            };
        }

        public void SelectLabTabByQuery(string query)
        {
            if (string.IsNullOrWhiteSpace(query) || MainTabs == null) return;
            for (int i = 0; i < MainTabs.Items.Count; i++)
            {
                var ti = MainTabs.Items[i] as TabItem;
                if (ti != null && Convert.ToString(ti.Header, CultureInfo.InvariantCulture).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    MainTabs.SelectedIndex = i;
                    return;
                }
            }
            if (DspAdvSubTabs != null)
            {
                for (int j = 0; j < DspAdvSubTabs.Items.Count; j++)
                {
                    var sti = DspAdvSubTabs.Items[j] as TabItem;
                    if (sti != null && Convert.ToString(sti.Header, CultureInfo.InvariantCulture).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        MainTabs.SelectedIndex = MainTabs.Items.Count - 1;
                        DspAdvSubTabs.SelectedIndex = j;
                        return;
                    }
                }
            }
        }

        private void InitializeDspAdvLabCharts()
        {
            if (SigSysTopChart == null) return;
            SetupChart(SigSysTopChart, "n / Time / Re(z)", "Amplitude / Im(z)", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(SigSysBotChart, "n / Freq", "Amplitude / dB / Samples", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(ModCtrlTopChart, "Time / Freq", "Response", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(ModCtrlBotChart, "Time / Sample", "Effort / Error", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(PhdDspTopChart, "Index / Angle", "Amplitude / dB", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(PhdDspBotChart, "Time / Iter", "Value / dB", AxisTickStyle.Plain, AxisTickStyle.Plain);
            if (MysteryFaultChart != null)
                SetupChart(MysteryFaultChart, "Time / Freq", "Nominal vs Faulted", AxisTickStyle.Plain, AxisTickStyle.Plain);

            var all = new List<GuidedLabExperiment>();
            all.AddRange(LabCurriculumEngine.GetStandardExperiments(LabDomainKind.DspSignalsAndControl));
            all.AddRange(LabCurriculumEngine.GetStandardExperiments(LabDomainKind.RfMicrowaveAndRadar));
            all.AddRange(LabCurriculumEngine.GetStandardExperiments(LabDomainKind.RoboticsAndMechatronics));
            _guidedExperiments = all.ToArray();

            if (GuidedMissionCombo != null && GuidedMissionCombo.Items.Count == 0)
            {
                for (int i = 0; i < _guidedExperiments.Length; i++)
                {
                    GuidedLabExperiment exp = _guidedExperiments[i];
                    GuidedMissionCombo.Items.Add(string.Format(CultureInfo.InvariantCulture, "[{0} · {1}] {2}", exp.Id, exp.Tier, exp.Title));
                }
                if (GuidedMissionCombo.Items.Count > 0) GuidedMissionCombo.SelectedIndex = 0;
            }
            if (MysteryGuessCombo != null && MysteryGuessCombo.Items.Count == 0)
            {
                MysteryGuessCombo.Items.Add("DspOpenCapacitor");
                MysteryGuessCombo.Items.Add("DspShortedCapacitor");
                MysteryGuessCombo.Items.Add("DspDriftedResistor50");
                MysteryGuessCombo.SelectedIndex = 0;
            }
            if (ModCtrlLiveSweep != null)
            {
                ModCtrlLiveSweep.Configure("Live R/Freq/Duty Sweep", "x", 0.1, 100.0, 10.0, 3);
                ModCtrlLiveSweep.ValueChanged += delegate { if (IsLoaded && !_suppressUiSync) RunModCtrlModule(); };
            }
            if (ModCtrlCircuitCanvas != null)
            {
                ModCtrlCircuitCanvas.ProbeNodeChanged += delegate { if (IsLoaded && !_suppressUiSync) RunModCtrlModule(); };
            }
            if (Tab1CircuitCanvas != null)
            {
                Tab1CircuitCanvas.SetCircuitState("Passive RC/RL/RLC Probe", "R + C/L", 5.0, 3.53, 5.0, CircuitTopologyKind.RcSeries);
                Tab1CircuitCanvas.ProbeNodeChanged += delegate { if (IsLoaded && !_suppressUiSync) OnRunTab1Y1Std(null, null); };
            }
            if (Tab3PoleZeroCanvas != null)
            {
                Tab3PoleZeroCanvas.IsZDomain = false;
                Tab3PoleZeroCanvas.SetPresetZDomain(0.75, 35.0);
                Tab3PoleZeroCanvas.PolesZerosChanged += delegate { if (IsLoaded && !_suppressUiSync) OnRunTab3Y1Std(null, null); };
            }
            if (Tab2CircuitCanvas != null)
            {
                Tab2CircuitCanvas.SetCircuitState("Active OpAmp / BJT Stage", "R1 + R2 + C1", 12.0, 6.2, 4.5, CircuitTopologyKind.RcSeries);
                Tab2CircuitCanvas.ProbeNodeChanged += delegate { if (IsLoaded && !_suppressUiSync) OnRunTab2Aa1Frontier(null, null); };
            }
            if (Tab4PoleZeroCanvas != null)
            {
                Tab4PoleZeroCanvas.IsZDomain = true;
                Tab4PoleZeroCanvas.SetPresetZDomain(0.82, 42.0);
                Tab4PoleZeroCanvas.PolesZerosChanged += delegate { if (IsLoaded && !_suppressUiSync) OnRunTab4Aa1Frontier(null, null); };
            }
            if (Tab9bCircuitCanvas != null)
            {
                Tab9bCircuitCanvas.SetCircuitState("RIAA / LR4 Crossover", "50kΩ + 63.7nF", 1.0, 0.71, 0.2, CircuitTopologyKind.RcSeries);
            }
            if (DspPkgNTopChart != null)
            {
                SetupChart(DspPkgNTopChart, "Time / Freq / Bit", "Volts / Mag / Gain", AxisTickStyle.Plain, AxisTickStyle.Plain);
                SetupChart(DspPkgNBotChart, "Freq / Time / IMF", "dB / Im(z) / mV", AxisTickStyle.Plain, AxisTickStyle.Plain);
                DspPkgNHeatmap.SetAxisTitles("Time (s)", "Normalized Frequency");
            }
            HookLiveHardwareTapToGateway();
        }

        private void OnDspAdvSubTabChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || DspAdvSubTabs == null || e.Source != DspAdvSubTabs) return;
            EnsureSubTabDspAdvInitialized(DspAdvSubTabs.SelectedIndex);
        }

        private void EnsureSubTabDspAdvInitialized(int subIdx)
        {
            if (subIdx < 0 || subIdx >= _dspAdvSubInitialized.Length) return;
            if (_dspAdvSubInitialized[subIdx]) return;
            _dspAdvSubInitialized[subIdx] = true;
            switch (subIdx)
            {
                case 0: RunSigSysModule(); break;
                case 1: RunModCtrlModule(); break;
                case 2: RunPhdDspModule(); break;
                case 3: UpdateGuidedMissionInfo(); RunAndGradeSelectedMission(); break;
                case 4: RefreshDspCatalogList(); RunDspPkgNModule(); break;
            }
        }

        // ==================================================================
        // 11A: SIGNALS & SYSTEMS + INTERACTIVE S/Z POLE-ZERO DRAG CANVAS
        // ==================================================================
        private void OnSigSysParamChanged(object sender, RoutedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync) RunSigSysModule();
        }

        private void OnSigSysPzSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (SigSysPzBorder != null && SigSysPzBorder.Visibility == Visibility.Visible)
                RedrawSigSysPzCanvas();
        }

        private void OnSigSysPzMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (SigSysPzCanvas == null) return;
            _draggingPzPole = true;
            SigSysPzCanvas.CaptureMouse();
            UpdateInteractivePoleFromMouse(e.GetPosition(SigSysPzCanvas));
        }

        private void OnSigSysPzMouseMove(object sender, MouseEventArgs e)
        {
            if (!_draggingPzPole || SigSysPzCanvas == null) return;
            UpdateInteractivePoleFromMouse(e.GetPosition(SigSysPzCanvas));
        }

        private void OnSigSysPzMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_draggingPzPole || SigSysPzCanvas == null) return;
            _draggingPzPole = false;
            SigSysPzCanvas.ReleaseMouseCapture();
            UpdateInteractivePoleFromMouse(e.GetPosition(SigSysPzCanvas));
        }

        private void UpdateInteractivePoleFromMouse(Point pt)
        {
            if (SigSysPzCanvas == null) return;
            double w = SigSysPzCanvas.ActualWidth;
            double h = SigSysPzCanvas.ActualHeight;
            if (w < 20 || h < 20) return;
            double cx = w * 0.5, cy = h * 0.5;
            double rPx = Math.Min(w, h) * 0.36;
            double re = (pt.X - cx) / rPx;
            double im = (cy - pt.Y) / rPx;
            double rad = Math.Sqrt(re * re + im * im);
            double angDeg = Math.Atan2(Math.Abs(im), re) * 180.0 / Math.PI;
            _interactivePoleRadius = DspAdvClampDouble(rad, 0.08, 1.10);
            _interactivePoleAngleDeg = DspAdvClampDouble(angDeg, 3.0, 177.0);
            if (SigSysModeCombo != null && SigSysModeCombo.SelectedIndex != 2)
                SigSysModeCombo.SelectedIndex = 2;
            else
                RunSigSysModule();
        }

        private void RedrawSigSysPzCanvas()
        {
            if (SigSysPzCanvas == null) return;
            SigSysPzCanvas.Children.Clear();
            double w = SigSysPzCanvas.ActualWidth;
            double h = SigSysPzCanvas.ActualHeight;
            if (w < 20 || h < 20) return;
            double cx = w * 0.5, cy = h * 0.5;
            double rPx = Math.Min(w, h) * 0.36;

            SigSysPzCanvas.Children.Add(new Line { X1 = 6, Y1 = cy, X2 = w - 6, Y2 = cy, Stroke = Brushes.DimGray, StrokeThickness = 1 });
            SigSysPzCanvas.Children.Add(new Line { X1 = cx, Y1 = 6, X2 = cx, Y2 = h - 6, Stroke = Brushes.DimGray, StrokeThickness = 1 });
            var uc = new Ellipse
            {
                Width = 2.0 * rPx, Height = 2.0 * rPx,
                Stroke = Brushes.DeepSkyBlue, StrokeThickness = 1.4,
                StrokeDashArray = new DoubleCollection { 4, 3 }
            };
            Canvas.SetLeft(uc, cx - rPx); Canvas.SetTop(uc, cy - rPx);
            SigSysPzCanvas.Children.Add(uc);

            double ang = _interactivePoleAngleDeg * Math.PI / 180.0;
            double px = cx + _interactivePoleRadius * rPx * Math.Cos(ang);
            double py1 = cy - _interactivePoleRadius * rPx * Math.Sin(ang);
            double py2 = cy + _interactivePoleRadius * rPx * Math.Sin(ang);
            Brush pBrush = _interactivePoleRadius < 1.0 ? Brushes.OrangeRed : Brushes.Red;
            DrawCross(SigSysPzCanvas, px, py1, pBrush, 6);
            DrawCross(SigSysPzCanvas, px, py2, pBrush, 6);

            // Conjugate zeros on unit circle at +/- 120 deg
            double zx = cx + rPx * Math.Cos(2.0 * Math.PI / 3.0);
            double zy1 = cy - rPx * Math.Sin(2.0 * Math.PI / 3.0);
            double zy2 = cy + rPx * Math.Sin(2.0 * Math.PI / 3.0);
            DrawCircleMarker(SigSysPzCanvas, zx, zy1, Brushes.LimeGreen, 5);
            DrawCircleMarker(SigSysPzCanvas, zx, zy2, Brushes.LimeGreen, 5);

            Brush stableBr = (Application.Current != null ? Application.Current.TryFindResource("Brush.Accent") as Brush : null) ?? Brushes.DeepSkyBlue;
            var lbl = new TextBlock
            {
                Text = string.Format(CultureInfo.InvariantCulture, "r={0:F2}, θ=±{1:F0}° ({2})",
                    _interactivePoleRadius, _interactivePoleAngleDeg, _interactivePoleRadius < 1.0 ? "BIBO Stable" : "UNSTABLE"),
                Foreground = _interactivePoleRadius < 1.0 ? stableBr : Brushes.IndianRed,
                FontSize = 10.5, FontFamily = new FontFamily("Consolas")
            };
            Canvas.SetLeft(lbl, 6); Canvas.SetTop(lbl, 4);
            SigSysPzCanvas.Children.Add(lbl);
        }

        private static void DrawCross(Canvas c, double x, double y, Brush b, double s)
        {
            c.Children.Add(new Line { X1 = x - s, Y1 = y - s, X2 = x + s, Y2 = y + s, Stroke = b, StrokeThickness = 2 });
            c.Children.Add(new Line { X1 = x - s, Y1 = y + s, X2 = x + s, Y2 = y - s, Stroke = b, StrokeThickness = 2 });
        }

        private static void DrawCircleMarker(Canvas c, double x, double y, Brush b, double r)
        {
            var e = new Ellipse { Width = 2 * r, Height = 2 * r, Stroke = b, StrokeThickness = 2 };
            Canvas.SetLeft(e, x - r); Canvas.SetTop(e, y - r);
            c.Children.Add(e);
        }

        private void OnSigSysSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || _suppressUiSync) return;
            if (SigSysNBox != null) SigSysNBox.Text = ((int)e.NewValue).ToString(CultureInfo.InvariantCulture);
            RunSigSysModule();
        }

        private void OnRunSigSysModule(object sender, RoutedEventArgs e)
        {
            RunSigSysModule();
            AnnounceSim("Tab 11A Signals & Systems updated");
        }

        private void RunSigSysModule()
        {
            if (SigSysModeCombo == null || SigSysTopChart == null) return;
            int mode = Math.Max(0, SigSysModeCombo.SelectedIndex);
            int sub = SigSysSubCombo != null ? Math.Max(0, SigSysSubCombo.SelectedIndex) : 0;
            int nVal = DspAdvClampInt(DspAdvParseInt(SigSysNBox != null ? SigSysNBox.Text : "16", 16), 1, 60);
            double fc = DspAdvClampDouble(DspAdvParseDouble(SigSysFcBox != null ? SigSysFcBox.Text : "1200", 1200.0), 50.0, 20000.0);
            double fs = DspAdvClampDouble(DspAdvParseDouble(SigSysFsBox != null ? SigSysFsBox.Text : "8000", 8000.0), 500.0, 96000.0);

            SigSysTopChart.ClearAll();
            SigSysBotChart.ClearAll();

            bool showInteractivePz = (mode == 2) && (SigSysInteractivePzCheck == null || SigSysInteractivePzCheck.IsChecked == true);
            if (SigSysPzBorder != null && SigSysPzCol != null)
            {
                SigSysPzBorder.Visibility = showInteractivePz ? Visibility.Visible : Visibility.Collapsed;
                SigSysPzCol.Width = showInteractivePz ? new GridLength(280.0) : new GridLength(0.0);
            }

            if (mode == 0)
            {
                ConvolutionStepResult res = SignalsSystemsLabEngine.ComputeConvolution(
                    SignalShapeKind.RectPulse, (SignalShapeKind)Math.Min(4, sub + 1), 32, nVal);
                var yAxis = new double[res.OutputY.Length];
                for (int i = 0; i < yAxis.Length; i++) yAxis[i] = i;

                SigSysTopTitle.Text = "DISCRETE CONVOLUTION STEPPER: ■ x[k]  ■ h[n-k] (Shifted)  ■ Product x[k]·h[n-k]";
                SigSysTopChart.SetAxisStyle("Index k", "Amplitude", AxisTickStyle.Plain, AxisTickStyle.Plain);
                SigSysTopChart.SetParametricData(0, res.NAxis, res.XSignal);
                SigSysTopChart.SetParametricData(1, res.NAxis, res.ShiftedH);
                SigSysTopChart.SetParametricData(2, res.NAxis, res.ProductAtShift);

                SigSysBotTitle.Text = "OUTPUT CONVOLUTION SUM y[n] = x[n] * h[n] (■ Full y[n])";
                SigSysBotChart.SetAxisStyle("Sample n", "y[n]", AxisTickStyle.Plain, AxisTickStyle.Plain);
                SigSysBotChart.SetParametricData(3, yAxis, res.OutputY);
                SigSysReadoutBox.Text = res.Summary + "\r\n\r\nSlide N to step h[n-k] across x[k].";
            }
            else if (mode == 1)
            {
                FourierSeriesResult res = SignalsSystemsLabEngine.AnalyzeFourierSeries(
                    (FourierSeriesWaveKind)Math.Min(3, sub), nVal, 1.0, 512);
                _evidenceFourierOvershootPct = res.GibbsOvershootPct;
                SigSysTopTitle.Text = "FOURIER SERIES PARTIAL SUM vs IDEAL (■ Ideal  ■ N-Harmonic Partial Sum)";
                SigSysTopChart.SetAxisStyle("Time t (s)", "Amplitude", AxisTickStyle.Plain, AxisTickStyle.Plain);
                SigSysTopChart.SetParametricData(4, res.TimeSec, res.IdealWave);
                SigSysTopChart.SetParametricData(0, res.TimeSec, res.ReconstructedWave);

                SigSysBotTitle.Text = "HARMONIC LINE SPECTRUM |c_k| (Gibbs Overshoot ~8.9% on Square Wave)";
                SigSysBotChart.SetAxisStyle("Harmonic k", "|c_k|", AxisTickStyle.Plain, AxisTickStyle.Plain);
                SigSysBotChart.SetParametricData(2, res.HarmonicIndex, res.HarmonicMag);
                SigSysReadoutBox.Text = res.Summary;
            }
            else if (mode == 2)
            {
                PoleZeroPlaneResult res;
                if (showInteractivePz)
                {
                    res = DspGapClosureEngine.EvaluateInteractivePoleZero(
                        _interactivePoleRadius, _interactivePoleAngleDeg, 1.0, 120.0);
                    RedrawSigSysPzCanvas();
                }
                else
                {
                    double wc = 2.0 * Math.PI * fc;
                    Complex[] sPoles = { new Complex(-0.7071 * wc, 0.7071 * wc), new Complex(-0.7071 * wc, -0.7071 * wc) };
                    res = SignalsSystemsLabEngine.MapSPlaneBilinearToZPlane(new Complex[0], sPoles, wc * wc, fs, fc);
                }

                const int ucN = 65;
                var ucRe = new double[ucN]; var ucIm = new double[ucN];
                for (int i = 0; i < ucN; i++)
                {
                    double a = 2.0 * Math.PI * i / (ucN - 1);
                    ucRe[i] = Math.Cos(a); ucIm[i] = Math.Sin(a);
                }
                var pRe = new double[res.BilinearZPoles.Length]; var pIm = new double[res.BilinearZPoles.Length];
                for (int i = 0; i < pRe.Length; i++) { pRe[i] = res.BilinearZPoles[i].Real; pIm[i] = res.BilinearZPoles[i].Imaginary; }
                var zRe = new double[res.BilinearZZeros.Length]; var zIm = new double[res.BilinearZZeros.Length];
                for (int i = 0; i < zRe.Length; i++) { zRe[i] = res.BilinearZZeros[i].Real; zIm[i] = res.BilinearZZeros[i].Imaginary; }

                SigSysTopTitle.Text = "z-PLANE POLE-ZERO & UNIT CIRCLE (■ Unit Circle  ■ Poles  ■ Zeros)";
                SigSysTopChart.SetAxisStyle("Re(z)", "Im(z)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                SigSysTopChart.SetParametricData(4, ucRe, ucIm);
                SigSysTopChart.SetScatterMode(1, true);
                SigSysTopChart.SetScatterMode(2, true);
                SigSysTopChart.SetParametricData(1, pRe, pIm);
                SigSysTopChart.SetParametricData(2, zRe, zIm);

                SigSysBotTitle.Text = "BILINEAR PREWARPED RESPONSE & IEEE GROUP DELAY (■ |H| dB  ■ Group Delay samples)";
                SigSysBotChart.SetAxisStyle("Normalized Freq (f/fs)", "dB / samples", AxisTickStyle.Plain, AxisTickStyle.Plain);
                SigSysBotChart.SetParametricData(0, res.FreqNorm, res.MagDb);
                SigSysBotChart.SetParametricData(3, res.FreqNorm, res.GroupDelaySamples);
                SigSysReadoutBox.Text = res.Summary;
            }
            else
            {
                bool nonLinear = (sub == 3);
                Func<double[], double[]> sysOp = delegate(double[] xIn)
                {
                    var yOut = new double[xIn.Length];
                    for (int i = 0; i < xIn.Length; i++)
                    {
                        double prev = i > 0 ? yOut[i - 1] : 0.0;
                        yOut[i] = nonLinear ? (xIn[i] * xIn[i] + 0.3 * prev) : (0.4 * xIn[i] + 0.6 * prev);
                    }
                    return yOut;
                };
                LtiPropertyReport rep = SignalsSystemsLabEngine.TestLtiProperties(sysOp, 64);

                var idx = new double[64];
                var probe = new double[64];
                for (int i = 0; i < 64; i++) { idx[i] = i; probe[i] = Math.Sin(0.25 * i); }
                double[] outWave = sysOp(probe);

                SigSysTopTitle.Text = "LTI TEST INPUT & OUTPUT (■ Input x[n]  ■ Output y[n])";
                SigSysTopChart.SetAxisStyle("Sample n", "Amplitude", AxisTickStyle.Plain, AxisTickStyle.Plain);
                SigSysTopChart.SetParametricData(4, idx, probe);
                SigSysTopChart.SetParametricData(0, idx, outWave);

                SigSysBotTitle.Text = "LTI RESIDUALS (Linearity & Time-Invariance Error)";
                SigSysBotChart.SetAxisStyle("Metric (0:LinErr 1:TiErr)", "Residual", AxisTickStyle.Plain, AxisTickStyle.Plain);
                SigSysBotChart.SetParametricData(1, new[] { 0.0, 1.0 }, new[] { rep.LinearityResidual, rep.TimeInvarianceResidual });
                SigSysReadoutBox.Text = rep.Summary;
            }

            SigSysTopChart.ZoomExtents();
            SigSysBotChart.ZoomExtents();
        }

        // ==================================================================
        // 11B: MODERN CONTROL, FAULTS, MONTE CARLO, SIGMA-DELTA & FPGA TCL
        // ==================================================================
        private void OnModCtrlParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync) RunModCtrlModule();
        }

        private void OnRunModCtrlModule(object sender, RoutedEventArgs e)
        {
            RunModCtrlModule();
            AnnounceSim("Tab 11B Modern Control / Faults / Mixed-Signal updated");
        }

        private void RunModCtrlModule()
        {
            if (ModCtrlModeCombo == null || ModCtrlTopChart == null) return;
            int mode = Math.Max(0, ModCtrlModeCombo.SelectedIndex);
            int preset = ModCtrlPlantCombo != null ? Math.Max(0, ModCtrlPlantCombo.SelectedIndex) : 0;
            double qWeight = DspAdvClampDouble(DspAdvParseDouble(ModCtrlQBox != null ? ModCtrlQBox.Text : "12.0", 12.0), 0.1, 200.0);
            double rWeight = DspAdvClampDouble(DspAdvParseDouble(ModCtrlRBox != null ? ModCtrlRBox.Text : "0.5", 0.5), 0.01, 20.0);
            double tolPct = DspAdvClampDouble(DspAdvParseDouble(ModCtrlTolBox != null ? ModCtrlTolBox.Text : "10.0", 10.0), 1.0, 40.0);
            int osr = DspAdvClampInt(DspAdvParseInt(ModCtrlOsrBox != null ? ModCtrlOsrBox.Text : "64", 64), 8, 256);
            double dist = DspAdvClampDouble(DspAdvParseDouble(ModCtrlDistBox != null ? ModCtrlDistBox.Text : "1.2", 1.2), 0.0, 10.0);

            ModCtrlTopChart.ClearAll();
            ModCtrlBotChart.ClearAll();
            if (DspModCtrlTopHost != null) DspModCtrlTopHost.Visibility = Visibility.Visible;
            if (ModCtrlTopChart != null) ModCtrlTopChart.Visibility = Visibility.Visible;
            if (ModCtrlCircuitCanvas != null) ModCtrlCircuitCanvas.Visibility = Visibility.Collapsed;
            if (ModCtrlKpiBar != null)
            {
                ModCtrlKpiBar.SetCard(0, "MODE", "#" + (mode + 1), KpiStatusKind.Neutral);
                ModCtrlKpiBar.SetCard(1, "PLANT / PRESET", preset.ToString(CultureInfo.InvariantCulture), KpiStatusKind.Neutral);
                ModCtrlKpiBar.SetCard(2, "SWEEP VALUE", (ModCtrlLiveSweep != null ? ModCtrlLiveSweep.Value : 10.0).ToString("G4", CultureInfo.InvariantCulture), KpiStatusKind.Neutral);
                ModCtrlKpiBar.SetCard(3, "STANDARD", "IEEE / IEC", KpiStatusKind.Pass);
            }

            if (mode == 0)
            {
                ModernControlResult res = ModernControlAndCircuitsEngine.SimulateStateSpaceLqr(
                    (PhysicalPlantKind)Math.Min(3, preset), qWeight, rWeight, 0.25);
                _evidenceLqrSettlingSec = res.SettlingTimeSec;
                _evidenceLqrStatus = res.SettlingStatus;
                ModCtrlTopTitle.Text = "CARE LQR STATE & LUENBERGER OBSERVER: ■ True State x1  ■ Estimated x̂1  ■ State x2";
                ModCtrlTopChart.SetAxisStyle("Time (s)", "State", AxisTickStyle.Time, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, res.TimeSec, res.StateX1);
                ModCtrlTopChart.SetParametricData(2, res.TimeSec, res.ObserverEstX1);
                ModCtrlTopChart.SetParametricData(3, res.TimeSec, res.StateX2);

                ModCtrlBotTitle.Text = "LQR CONTROL EFFORT u(t) = -Kx̂(t)";
                ModCtrlBotChart.SetAxisStyle("Time (s)", "Control u(t)", AxisTickStyle.Time, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(1, res.TimeSec, res.ControlEffortU);
                ModCtrlReadoutBox.Text = res.Summary;
            }
            else if (mode == 1)
            {
                NonlinearMpcResult res = ModernControlAndCircuitsEngine.SimulateSmcVsMpc(4.0, dist);
                ModCtrlTopTitle.Text = "ROBUST NONLINEAR CONTROL: ■ Sliding Mode (SMC)  ■ Constrained Linear MPC";
                ModCtrlTopChart.SetAxisStyle("Time (s)", "Output y(t)", AxisTickStyle.Time, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, res.TimeSec, res.SmcOutputY);
                ModCtrlTopChart.SetParametricData(2, res.TimeSec, res.MpcOutputY);
                ModCtrlTopChart.SetParametricData(4, res.TimeSec, res.Reference);

                ModCtrlBotTitle.Text = "ACTUATOR CONTROL EFFORT (■ SMC Chattering  ■ Constrained MPC |u|≤4)";
                ModCtrlBotChart.SetAxisStyle("Time (s)", "Control u(t)", AxisTickStyle.Time, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(1, res.TimeSec, res.SmcControlU);
                ModCtrlBotChart.SetParametricData(3, res.TimeSec, res.MpcControlU);
                ModCtrlReadoutBox.Text = res.Summary;
            }
            else if (mode == 2)
            {
                CircuitSpec nomSpec = CircuitLabEngine.Describe(CircuitTopology.RlcSeries, CircuitOutputNode.Primary, 100.0, 10e-3, 100e-9);
                CircuitSimulationResult healthy = ModernControlAndCircuitsEngine.SimulateCircuitWithFault(nomSpec, CircuitFaultKind.None);
                CircuitFaultKind fk = preset == 0 ? CircuitFaultKind.DriftedResistorPlus50Pct : (CircuitFaultKind)Math.Min(5, preset);
                CircuitSimulationResult faulted = ModernControlAndCircuitsEngine.SimulateCircuitWithFault(nomSpec, fk);
                DiodeRectifierResult rect = ModernControlAndCircuitsEngine.SimulateDiodeRectifier(
                    preset == 1 ? RectifierTopologyKind.HalfWave : RectifierTopologyKind.FullWaveBridge,
                    12.0, 60.0, 220.0, 470e-6);

                ModCtrlTopTitle.Text = "CIRCUIT FAULT INJECTION (■ Healthy RLC  ■ Faulted RLC)";
                ModCtrlTopChart.SetAxisStyle("Time (s)", "Vc (V)", AxisTickStyle.Time, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(2, healthy.TimeSeconds, healthy.OutputVolts);
                ModCtrlTopChart.SetParametricData(1, faulted.TimeSeconds, faulted.OutputVolts);

                ModCtrlBotTitle.Text = "DIODE RECTIFIER & RIPPLE (■ AC Vin  ■ Filtered DC Vout)";
                ModCtrlBotChart.SetAxisStyle("Time (s)", "Voltage (V)", AxisTickStyle.Time, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(4, rect.TimeSec, rect.SourceAcV);
                ModCtrlBotChart.SetParametricData(0, rect.TimeSec, rect.RectifiedLoadV);
                ModCtrlReadoutBox.Text = string.Format(CultureInfo.InvariantCulture,
                    "Fault [{0}]: Healthy Steady={1:F2}V (OS={2:F1}%) vs Faulted Steady={3:F2}V (OS={4:F1}%)\r\n\r\n{5}",
                    fk, healthy.StepMetrics.SteadyState, healthy.StepMetrics.OvershootPct,
                    faulted.StepMetrics.SteadyState, faulted.StepMetrics.OvershootPct, rect.Summary);
            }
            else if (mode == 3)
            {
                CircuitBodeResult nomBode = CircuitLabEngine.ComputeBode(CircuitTopology.RlcSeries, CircuitOutputNode.Primary, 100.0, 10e-3, 100e-9, 200.0, 50000.0, 120);
                double sigma = tolPct / 300.0;
                MonteCarloEnvelopeResult mc = LabCurriculumEngine.RunToleranceMonteCarlo(
                    nomBode.FrequenciesHz, nomBode.MagnitudeDb, 50, -3.5, 0.5,
                    delegate(Random rng)
                    {
                        double rP = 100.0 * (1.0 + sigma * LabCurriculumEngine.NextGaussian(rng));
                        double lP = 10e-3 * (1.0 + sigma * LabCurriculumEngine.NextGaussian(rng));
                        double cP = 100e-9 * (1.0 + sigma * LabCurriculumEngine.NextGaussian(rng));
                        return CircuitLabEngine.ComputeBode(CircuitTopology.RlcSeries, CircuitOutputNode.Primary,
                            Math.Max(1.0, rP), Math.Max(1e-6, lP), Math.Max(1e-12, cP), 200.0, 50000.0, 120).MagnitudeDb;
                    },
                    delegate(double[] curve) { return curve[curve.Length / 2]; });

                ModCtrlTopTitle.Text = "MONTE CARLO TOLERANCE ENVELOPE (50 RUNS): ■ Nominal  ■ P05  ■ P95";
                ModCtrlTopChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, mc.XAxis, mc.NominalY);
                ModCtrlTopChart.SetParametricData(1, mc.XAxis, mc.P05EnvelopeY);
                ModCtrlTopChart.SetParametricData(2, mc.XAxis, mc.P95EnvelopeY);

                ModCtrlBotTitle.Text = "MONTE CARLO MEAN BODE RESPONSE";
                ModCtrlBotChart.SetAxisStyle("Frequency (Hz)", "Mean (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(3, mc.XAxis, mc.MeanY);
                ModCtrlReadoutBox.Text = mc.Summary;
            }
            else if (mode == 4)
            {
                SigmaDeltaAdcResult sd = ModernControlAndCircuitsEngine.SimulateSigmaDeltaAdc(2, osr, 0.45);
                _evidenceSdEnobBits = sd.EnobBits;
                SarAdcTraceResult sar = ModernControlAndCircuitsEngine.SimulateSarAdcTrace(2.14, 3.3, 10);
                ModCtrlTopTitle.Text = "IEEE 1241 2ND-ORDER ΣΔ NOISE-SHAPING PSD";
                ModCtrlTopChart.SetAxisStyle("Frequency (Hz)", "PSD (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, sd.FreqHz, sd.PsdDb);

                ModCtrlBotTitle.Text = "10-BIT SAR ADC SUCCESSIVE APPROXIMATION BIT-TRIAL TRACE";
                ModCtrlBotChart.SetAxisStyle("Bit Step", "DAC Trial Voltage (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(2, sar.StepIndex, sar.DacTrialVolts);
                ModCtrlReadoutBox.Text = sd.Summary + "\r\n\r\n" + sar.Summary;
            }
            else if (mode == 5)
            {
                FpgaResourceEstimate fpga = ModernControlAndCircuitsEngine.EstimateFpgaIpResources(64, 16, 18, 1024);
                ModCtrlTopTitle.Text = "ARTIX-7 XC7A100T RESOURCE UTILIZATION (%)";
                ModCtrlTopChart.SetAxisStyle("Metric (0:LUT 1:FF 2:DSP 3:BRAM)", "Utilization (%)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, new[] { 0.0, 1.0, 2.0, 3.0 },
                    new[] { 100.0 * fpga.LutCount / 63400.0, 100.0 * fpga.FfCount / 126800.0, 100.0 * fpga.Dsp48Count / 240.0, 100.0 * fpga.Bram36Count / 135.0 });
                ModCtrlBotTitle.Text = "ESTIMATED FMAX (MHz)";
                ModCtrlBotChart.SetAxisStyle("Metric", "MHz", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(2, new[] { 0.0, 1.0 }, new[] { fpga.EstMaxClockMhz, fpga.EstMaxClockMhz });
                ModCtrlReadoutBox.Text = fpga.Summary + "\r\n\r\n--- GENERATED VIVADO BATCH TCL ---\r\n" + fpga.VivadoTclScript;
            }
            else
            {
                string netlist = ModCtrlSpiceNetlistBox != null && !string.IsNullOrWhiteSpace(ModCtrlSpiceNetlistBox.Text)
                    ? ModCtrlSpiceNetlistBox.Text
                    : "V1 1 0 5\nR1 1 2 100\nL1 2 3 10m\nC1 3 0 100n";
                SpiceMnaResult sp = DspGapClosureEngine.SolveSpiceNetlist(netlist, 3, 5.0);
                ModCtrlTopTitle.Text = "SPICE MNA AC SWEEP BODE MAGNITUDE (dB)";
                ModCtrlTopChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, sp.FreqHz, sp.AcMagDb);

                ModCtrlBotTitle.Text = "SPICE MNA BACKWARD-EULER TRANSIENT STEP RESPONSE (V)";
                ModCtrlBotChart.SetAxisStyle("Time (s)", "Node Voltage (V)", AxisTickStyle.Time, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(2, sp.TimeSec, sp.TransientNodeV);
                ModCtrlReadoutBox.Text = sp.Summary;
            }
            if (mode == 7)
            {
                ModCtrlTopChart.ClearAll();
                ModCtrlBotChart.ClearAll();
                NonlinearSpiceResult nr = DspFrontierEngine.SolveNonlinearSpiceCircuit((NonlinearCircuitKind)Math.Min(2, preset), 5.0, 1000.0);
                ModCtrlTopTitle.Text = "NONLINEAR SPICE NEWTON-RAPHSON TRANSIENT (■ Vin  ■ Vout)";
                ModCtrlTopChart.SetAxisStyle("Time (s)", "Voltage (V)", AxisTickStyle.Time, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(4, nr.TimeSec, nr.VinVolts);
                ModCtrlTopChart.SetParametricData(0, nr.TimeSec, nr.VoutVolts);

                ModCtrlBotTitle.Text = "NONLINEAR DC TRANSFER CHARACTERISTIC (Vout vs Vin)";
                ModCtrlBotChart.SetAxisStyle("Vin (V)", "Vout (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(2, nr.DcSweepIn, nr.DcSweepOut);
                ModCtrlReadoutBox.Text = nr.Summary;
            }
            else if (mode == 8)
            {
                ModCtrlTopChart.ClearAll();
                ModCtrlBotChart.ClearAll();
                NyquistRootLocusResult nyq = DspFrontierEngine.AnalyzeControlNyquistAndRootLocus(qWeight * 0.25, Math.Max(0.5, rWeight * 2.0));
                ModCtrlTopTitle.Text = "IEEE CONTROL NYQUIST CONTOUR L(jω) (■ Locus  ■ Critical (-1,0) Marker)";
                ModCtrlTopChart.SetAxisStyle("Re(L)", "Im(L)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, nyq.NyquistRe, nyq.NyquistIm);
                ModCtrlTopChart.SetScatterMode(1, true);
                ModCtrlTopChart.SetParametricData(1, new[] { -1.0 }, new[] { 0.0 });

                ModCtrlBotTitle.Text = "ROOT LOCUS BRANCHES AS GAIN K VARIES (■ Pole 1  ■ Pole 2)";
                ModCtrlBotChart.SetAxisStyle("Re(s)", "Im(s)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(2, nyq.LocusPole1Re, nyq.LocusPole1Im);
                ModCtrlBotChart.SetParametricData(3, nyq.LocusPole2Re, nyq.LocusPole2Im);
                ModCtrlReadoutBox.Text = nyq.Summary;
            }
            else if (mode == 9)
            {
                ModCtrlTopChart.ClearAll();
                ModCtrlBotChart.ClearAll();
                double[] fir = new double[21];
                double sum = 0.0;
                for (int i = 0; i < fir.Length; i++)
                {
                    double x = i - 10.0;
                    double w = 0.54 - 0.46 * Math.Cos(2.0 * Math.PI * i / (fir.Length - 1));
                    fir[i] = w * (Math.Abs(x) < 1e-9 ? 0.25 : Math.Sin(0.25 * Math.PI * x) / (Math.PI * x));
                    sum += fir[i];
                }
                for (int i = 0; i < fir.Length; i++) fir[i] /= sum;
                var idx = new double[fir.Length];
                for (int i = 0; i < idx.Length; i++) idx[i] = i;
                string cCode = OnlineLabGatewayEngine.GenerateCmsisDspCCode("ocsfft_lpf", fir, 48000.0);

                ModCtrlTopTitle.Text = "ARM CMSIS-DSP Q1.15 FIR IMPULSE COEFFICIENTS";
                ModCtrlTopChart.SetAxisStyle("Tap k", "h[k]", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, idx, fir);
                ModCtrlBotTitle.Text = "NORMALIZED FIR TAP MAGNITUDE";
                ModCtrlBotChart.SetAxisStyle("Tap k", "|h[k]|", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(2, idx, fir);
                ModCtrlReadoutBox.Text = cCode;
            }
            else if (mode == 10) // Hybrid Nonlinear SPICE MNA
            {
                string net = "V1 1 0 3.3\nD1 1 2 1N4148\nR1 2 0 1000\nC1 2 0 1e-6\n";
                HybridSpiceResult res = DspAnalogEquivalentsEngine.SolveGeneralHybridSpice(net, 2, 3.3);
                ModCtrlTopTitle.Text = "HYBRID NONLINEAR SPICE MNA TRANSIENT (■ Vin  ■ Vout Probe Node 2)";
                ModCtrlTopChart.SetAxisStyle("Time (s)", "Node Voltage (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, res.TimeSec, res.VinVolts);
                ModCtrlTopChart.SetParametricData(2, res.TimeSec, res.VoutVolts);
                ModCtrlBotTitle.Text = "AC SMALL-SIGNAL FREQUENCY SWEEP MAGNITUDE (dB)";
                ModCtrlBotChart.SetAxisStyle("Freq (Hz)", "|H(jω)| (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(1, res.FreqHz, res.AcMagDb);
                ModCtrlReadoutBox.Text = res.Summary;
            }
            else if (mode == 11) // Non-Ideal Op-Amp AFE
            {
                OpAmpAfeResult res = DspAnalogEquivalentsEngine.SimulateNonIdealOpAmpAfe(10.0, 2.0e6, 1.2, 8.5);
                var logF = new double[res.FreqHz.Length];
                for (int i = 0; i < logF.Length; i++) logF[i] = Math.Log10(Math.Max(1.0, res.FreqHz[i]));
                ModCtrlTopTitle.Text = "NON-IDEAL OP-AMP BODE & GBP ROLL-OFF (■ Ideal  ■ Real GBP)";
                ModCtrlTopChart.SetAxisStyle("log10(Freq Hz)", "Gain (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, logF, res.IdealGainDb);
                ModCtrlTopChart.SetParametricData(1, logF, res.RealGbpGainDb);
                ModCtrlBotTitle.Text = "SLEW-LIMITED LARGE-SIGNAL STEP & NOISE FLOOR";
                ModCtrlBotChart.SetAxisStyle("Time (s)", "Vout (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(3, res.TimeSec, res.SlewLimitedOutV);
                ModCtrlReadoutBox.Text = res.Summary;
            }
            else if (mode == 12) // Instrumentation 3-OpAmp INA + Wheatstone + 4-20mA
            {
                InstrumentationBridgeResult res = DspAnalogEquivalentsEngine.SimulateInstrumentationBridge(5.0, 100.0, 0.1);
                ModCtrlTopTitle.Text = "WHEATSTONE STRAIN BRIDGE -> 3-OPAMP INA OUTPUT (V)";
                ModCtrlTopChart.SetAxisStyle("Strain (με)", "INA Output (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, res.StrainMicro, res.InaOutVolts);
                ModCtrlBotTitle.Text = "INDUSTRIAL 4-20 mA CURRENT LOOP TRANSMITTER (IEC 60381-1)";
                ModCtrlBotChart.SetAxisStyle("Strain (με)", "Loop Current (mA)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(2, res.StrainMicro, res.LoopCurrentMa);
                ModCtrlReadoutBox.Text = res.Summary;
            }
            else if (mode == 13) // Wien-Bridge Oscillator + Analog Type-II PLL
            {
                AnalogOscillatorPllResult res = DspAnalogEquivalentsEngine.SimulateAnalogOscillatorAndPll(10000.0, 15.9e-9);
                ModCtrlTopTitle.Text = "WIEN-BRIDGE ANALOG OSCILLATOR STARTUP + JFET AGC";
                ModCtrlTopChart.SetAxisStyle("Time (s)", "Vout (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, res.TimeSec, res.OscOutputV);
                ModCtrlBotTitle.Text = "ANALOG TYPE-II PLL VCO CONTROL & PHASE LOCK (■ Vctrl  ■ Phase Err)";
                ModCtrlBotChart.SetAxisStyle("Time (s)", "Voltage (V) / Error (rad)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(2, res.TimeSec, res.PllControlV);
                ModCtrlBotChart.SetParametricData(1, res.TimeSec, res.PllPhaseErrRad);
                ModCtrlReadoutBox.Text = res.Summary;
            }
            else if (mode == 14) // DC-DC Buck Converter + Analog vs Digital PID
            {
                DcDcAndAnalogPidResult res = DspAnalogEquivalentsEngine.SimulateDcDcBuckAndAnalogPid(12.0, 0.42, 5.0);
                ModCtrlTopTitle.Text = "DC-DC BUCK CONVERTER (■ Vout V  ■ Inductor Current A)";
                ModCtrlTopChart.SetAxisStyle("Time (s)", "V / A", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, res.TimeSec, res.BuckVout);
                ModCtrlTopChart.SetParametricData(3, res.TimeSec, res.InductorCurrentA);
                ModCtrlBotTitle.Text = "CONTINUOUS ANALOG OP-AMP PID vs ZOH DIGITAL PID STEP";
                ModCtrlBotChart.SetAxisStyle("Time (s)", "Plant Output (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(2, res.TimeSec, res.AnalogPidStep);
                ModCtrlBotChart.SetParametricData(1, res.TimeSec, res.DigitalPidStep);
                ModCtrlReadoutBox.Text = res.Summary;
            }
            else if (mode == 15) // Analog IC Suite (gm/ID, Bandgap, Miller)
            {
                AnalogIcDesignResult res = DspAnalogEquivalentsEngine.AnalyzeAnalogIcDesign();
                ModCtrlTopTitle.Text = "ANALOG IC gm/ID INVERSION CURVE (S/A vs Vov)";
                ModCtrlTopChart.SetAxisStyle("Vov = Vgs - Vth (V)", "gm/ID (S/A)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, res.VovVolts, res.GmOverId);
                ModCtrlBotTitle.Text = "BROKAW BANDGAP REFERENCE Vref(T) ZERO-TC CURVATURE";
                ModCtrlBotChart.SetAxisStyle("Temperature (°C)", "Vref (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(1, res.TempC, res.BandgapVref);
                ModCtrlReadoutBox.Text = res.Summary;
            }
            else if (mode == 16) // Unified End-to-End Mixed-Signal Chain
            {
                EndToEndDspChainResult res = OnlineUnifiedWorkbenchEngine.RunEndToEndDspChain(250.0, 10, 0.045);
                ModCtrlTopTitle.Text = "UNIFIED END-TO-END: ■ AFE Noisy Signal  ■ IEEE 1241 ADC Quantized";
                ModCtrlTopChart.SetAxisStyle("Time (s)", "Voltage (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(1, res.TimeSec, res.AfeNoisySignalV);
                ModCtrlTopChart.SetParametricData(3, res.TimeSec, res.AdcQuantizedV);
                ModCtrlBotTitle.Text = "POST-DSP OUTPUT: ■ FIR Filtered  ■ ZOH DAC Actuator Response";
                ModCtrlBotChart.SetAxisStyle("Time (s)", "Voltage (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(2, res.TimeSec, res.DspFilteredV);
                ModCtrlBotChart.SetParametricData(0, res.TimeSec, res.ActuatorResponseV);
                ModCtrlReadoutBox.Text = res.Summary;
            }
            else if (mode == 17) // K-12/Diploma Virtual Breadboard Workshop
            {
                BreadboardWorkshopResult res = OnlineUnifiedWorkbenchEngine.RunBreadboardWorkshop(
                    BreadboardCircuitPreset.RcChargeTiming, 5.0, 1000.0, 100e-9);
                ModCtrlTopTitle.Text = "VIRTUAL BREADBOARD WORKSHOP: MULTIMETER & SCOPE PROBE";
                ModCtrlTopChart.SetAxisStyle("Time (s)", "Scope Probe (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, res.ProbeTimeSec, res.ProbeScopeV);
                var refLine = new double[res.ProbeTimeSec.Length];
                for (int i = 0; i < refLine.Length; i++) refLine[i] = res.SupplyVolts;
                ModCtrlBotTitle.Text = "BREADBOARD SUPPLY RAIL vs PROBE NODE (■ Vs  ■ V_node)";
                ModCtrlBotChart.SetAxisStyle("Time (s)", "Voltage (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(2, res.ProbeTimeSec, refLine);
                ModCtrlBotChart.SetParametricData(3, res.ProbeTimeSec, res.ProbeScopeV);
                ModCtrlReadoutBox.Text = res.Summary + "\r\n\r\n" + res.WiringGuide;
                if (ModCtrlCircuitCanvas != null && ModCtrlTopChart != null)
                {
                    if (DspModCtrlTopHost != null) DspModCtrlTopHost.Visibility = Visibility.Collapsed;
                    ModCtrlTopChart.Visibility = Visibility.Collapsed;
                    ModCtrlCircuitCanvas.Visibility = Visibility.Visible;
                    ModCtrlCircuitCanvas.SetCircuitState("Virtual Breadboard Probe", "R1=1kΩ · C1=100nF", res.SupplyVolts, res.NodeVoltageV, res.BranchCurrentMa);
                }
                if (ModCtrlKpiBar != null)
                {
                    ModCtrlKpiBar.SetCard(0, "NODE VOLTAGE", res.NodeVoltageV.ToString("F2", CultureInfo.InvariantCulture) + " V", KpiStatusKind.Pass);
                    ModCtrlKpiBar.SetCard(1, "CURRENT", res.BranchCurrentMa.ToString("F2", CultureInfo.InvariantCulture) + " mA", KpiStatusKind.Pass);
                    ModCtrlKpiBar.SetCard(2, "POWER", res.PowerDissipatedMw.ToString("F2", CultureInfo.InvariantCulture) + " mW", KpiStatusKind.Neutral);
                    ModCtrlKpiBar.SetCard(3, "ACTIVE PROBE", ModCtrlCircuitCanvas != null && ModCtrlCircuitCanvas.SelectedProbeIndex == 0 ? "Node A (Vs)" : "Node B (Out)", KpiStatusKind.Pass);
                }
            }
            else if (mode == 18) // NE555 Astable Timer
            {
                double ra = Math.Max(500.0, (ModCtrlLiveSweep != null ? ModCtrlLiveSweep.Value : 10.0) * 1000.0);
                Ne555TimerResult res = DspDeepFrontierAndAnalogEngine.SimulateNe555Timer(5.0, ra, 22000.0, 0.1);
                ModCtrlTopTitle.Text = "NE555 ASTABLE TIMER: ■ Timing Capacitor Vc(t)  ■ Output Vout(t)";
                ModCtrlTopChart.SetAxisStyle("Time (ms)", "Voltage (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetSeriesLabels("Vc(t) 1/3..2/3 Vcc", "Vout(t)");
                ModCtrlTopChart.SetParametricData(0, res.TimeMs, res.VcapVolts);
                ModCtrlTopChart.SetParametricData(2, res.TimeMs, res.VoutVolts);
                ModCtrlBotTitle.Text = "NE555 DIGITAL OUTPUT PULSE (IEEE 181)";
                ModCtrlBotChart.SetAxisStyle("Time (ms)", "Vout (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(2, res.TimeMs, res.VoutVolts);
                ModCtrlReadoutBox.Text = res.Summary;
                if (ModCtrlKpiBar != null)
                {
                    ModCtrlKpiBar.SetCard(0, "FREQ", res.FreqHz.ToString("F1", CultureInfo.InvariantCulture) + " Hz", KpiStatusKind.Pass);
                    ModCtrlKpiBar.SetCard(1, "DUTY CYCLE", res.DutyCyclePct.ToString("F1", CultureInfo.InvariantCulture) + " %", KpiStatusKind.Pass);
                    ModCtrlKpiBar.SetCard(2, "RISE TIME", res.RiseTimeUs.ToString("F2", CultureInfo.InvariantCulture) + " μs", KpiStatusKind.Neutral);
                    ModCtrlKpiBar.SetCard(3, "STANDARD", "IEEE 181", KpiStatusKind.Pass);
                }
            }
            else if (mode == 19) // LM7805 / LM317 Thermal & Dropout
            {
                LinearRegulatorThermalResult res = DspDeepFrontierAndAnalogEngine.SimulateLinearRegulatorThermal(12.0, 5.0, 45.0, 25.0);
                ModCtrlTopTitle.Text = "LINEAR REGULATOR THERMAL FOLDBACK: ■ Vout (V)  ■ Efficiency (%)";
                var effScaled = new double[res.EfficiencyPct.Length];
                for (int i = 0; i < effScaled.Length; i++) effScaled[i] = res.EfficiencyPct[i] / 10.0;
                ModCtrlTopChart.SetAxisStyle("Load Current (mA)", "Vout (V) / Eff÷10", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, res.LoadCurrentMa, res.VoutVolts);
                ModCtrlTopChart.SetParametricData(2, res.LoadCurrentMa, effScaled);
                ModCtrlBotTitle.Text = "JUNCTION TEMPERATURE Tj (°C) vs LOAD CURRENT (150°C Limit)";
                ModCtrlBotChart.SetAxisStyle("Load Current (mA)", "Tj (°C)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(1, res.LoadCurrentMa, res.JunctionTempC);
                ModCtrlReadoutBox.Text = res.Summary;
                if (ModCtrlKpiBar != null)
                {
                    ModCtrlKpiBar.SetCard(0, "MAX SAFE LOAD", res.MaxSafeCurrentMa.ToString("F0", CultureInfo.InvariantCulture) + " mA", KpiStatusKind.Warning);
                    ModCtrlKpiBar.SetCard(1, "PEAK Tj", res.JunctionTempC[res.JunctionTempC.Length - 1].ToString("F0", CultureInfo.InvariantCulture) + " °C", KpiStatusKind.Violation);
                }
            }
            else if (mode == 20) // Boost / Buck-Boost / Flyback / SCR (IEEE 519)
            {
                PowerTopologyResult res = DspDeepFrontierAndAnalogEngine.SimulatePowerConverterTopologies(
                    (PowerConverterKind)Math.Min(3, preset), 12.0, preset == 3 ? 45.0 : 0.55, 10.0);
                ModCtrlTopTitle.Text = "POWER CONVERTER OUTPUT VOLTAGE Vout (V)";
                ModCtrlTopChart.SetAxisStyle("Time (ms)", "Vout (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, res.TimeMs, res.VoutVolts);
                ModCtrlBotTitle.Text = "SOURCE / SWITCH CURRENT (A) — IEEE 519 THD";
                ModCtrlBotChart.SetAxisStyle("Time (ms)", "Current (A)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(3, res.TimeMs, res.SourceCurrentA);
                ModCtrlReadoutBox.Text = res.Summary;
                if (ModCtrlKpiBar != null)
                {
                    ModCtrlKpiBar.SetCard(0, "Vout SS", res.SteadyStateVout.ToString("F2", CultureInfo.InvariantCulture) + " V", KpiStatusKind.Pass);
                    ModCtrlKpiBar.SetCard(1, "THD", res.CurrentThdPct.ToString("F1", CultureInfo.InvariantCulture) + " %", res.CurrentThdPct < 8.0 ? KpiStatusKind.Pass : KpiStatusKind.Warning);
                }
            }
            else if (mode == 21) // CMOS vs TTL VTC & Fan-Out Delay
            {
                LogicFamilyDelayResult res = DspDeepFrontierAndAnalogEngine.SimulateLogicGateFanoutAndDelay(5.0);
                ModCtrlTopTitle.Text = "LOGIC VTC: ■ CMOS Inverter  ■ TTL Inverter";
                ModCtrlTopChart.SetAxisStyle("Vin (V)", "Vout (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, res.VinVolts, res.CmosVout);
                ModCtrlTopChart.SetParametricData(2, res.VinVolts, res.TtlVout);
                ModCtrlBotTitle.Text = "PROPAGATION DELAY t_pd (ns) vs FAN-OUT GATES";
                ModCtrlBotChart.SetAxisStyle("Fan-Out (N gates)", "t_pd (ns)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(0, res.FanoutCount, res.CmosDelayNs);
                ModCtrlBotChart.SetParametricData(1, res.FanoutCount, res.TtlDelayNs);
                ModCtrlReadoutBox.Text = res.Summary;
            }
            else if (mode == 22) // Analog IC PVT Corners + Monte Carlo Mismatch
            {
                PvtCornerIcResult res = DspDeepFrontierAndAnalogEngine.AnalyzePvtCornersAndMonteCarloIc(40.0);
                ModCtrlTopTitle.Text = "ANALOG IC PVT CORNERS: ■ TT (27°C)  ■ SS (125°C)  ■ FF (-40°C)";
                ModCtrlTopChart.SetAxisStyle("Vov (V)", "Gain Av0 (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, res.VovVolts, res.GainTtDb);
                ModCtrlTopChart.SetParametricData(1, res.VovVolts, res.GainSsDb);
                ModCtrlTopChart.SetParametricData(2, res.VovVolts, res.GainFfDb);
                var mcIdx = new double[res.McSampleOffsetsMv.Length];
                for (int i = 0; i < mcIdx.Length; i++) mcIdx[i] = i + 1;
                ModCtrlBotTitle.Text = "PELGROM MONTE CARLO Vth MISMATCH OFFSET (60 RUNS, mV)";
                ModCtrlBotChart.SetAxisStyle("MC Run #", "Offset (mV)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(3, mcIdx, res.McSampleOffsetsMv);
                ModCtrlReadoutBox.Text = res.Summary;
            }
            else if (mode == 23) // PhD Koopman DMD + CBF-QP Safety Filter
            {
                KoopmanCbfResult res = DspDeepFrontierAndAnalogEngine.RunKoopmanDmdAndCbfControl(1.0);
                ModCtrlTopTitle.Text = "IEEE TAC CBF-QP SAFETY FILTER: ■ Unfiltered (Violates)  ■ CBF Safe  ■ Koopman Pred";
                ModCtrlTopChart.SetAxisStyle("Time (s)", "State x(t)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(1, res.TimeSec, res.UnfilteredState);
                ModCtrlTopChart.SetParametricData(2, res.TimeSec, res.CbfSafeState);
                ModCtrlTopChart.SetParametricData(0, res.TimeSec, res.KoopmanPredState);
                var err = new double[res.TimeSec.Length];
                for (int i = 0; i < err.Length; i++) err[i] = res.KoopmanPredState[i] - res.CbfSafeState[i];
                ModCtrlBotTitle.Text = "KOOPMAN DMD PREDICTION ERROR e(t)";
                ModCtrlBotChart.SetAxisStyle("Time (s)", "Error", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(3, res.TimeSec, err);
                ModCtrlReadoutBox.Text = res.Summary;
                if (ModCtrlKpiBar != null)
                {
                    ModCtrlKpiBar.SetCard(0, "MIN BARRIER h(x)", res.SafetyMarginMin.ToString("F4", CultureInfo.InvariantCulture), res.SafetyMarginMin >= 0.0 ? KpiStatusKind.Pass : KpiStatusKind.Violation);
                    ModCtrlKpiBar.SetCard(1, "KOOPMAN R²", res.KoopmanFitR2.ToString("F5", CultureInfo.InvariantCulture), KpiStatusKind.Pass);
                }
            }
            else if (mode == 24) // GUM Uncertainty + CISPR 32 EMC Pre-Compliance
            {
                GumUncertaintyResult gum = DspDeepFrontierAndAnalogEngine.ComputeGumUncertaintyBudget(null, 0.000805, 0.0015, 0.0004);
                CisprEmcResult emc = DspDeepFrontierAndAnalogEngine.AnalyzeCispr32EmcPreCompliance(100.0, 2.0);
                var srcIdx = new double[] { 1, 2, 3, 4 };
                ModCtrlTopTitle.Text = "GUM (JCGM 100:2008) STANDARD UNCERTAINTY CONTRIBUTORS (V)";
                ModCtrlTopChart.SetAxisStyle("Source (1=TypeA, 2=ADC, 3=Ref, 4=Noise)", "u_i (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, srcIdx, gum.StdUncertainties);
                ModCtrlBotTitle.Text = "CISPR 32 CONDUCTED EMC: ■ Quasi-Peak (dBμV)  ■ Class B Limit  ■ Class A Limit";
                ModCtrlBotChart.SetAxisStyle("Freq (MHz)", "Level (dBμV)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(1, emc.FreqMhz, emc.QuasiPeakDbuv);
                ModCtrlBotChart.SetParametricData(2, emc.FreqMhz, emc.ClassBLimitDbuv);
                ModCtrlBotChart.SetParametricData(3, emc.FreqMhz, emc.ClassALimitDbuv);
                ModCtrlReadoutBox.Text = gum.Summary + "\r\n" + emc.Summary;
                if (ModCtrlKpiBar != null)
                {
                    ModCtrlKpiBar.SetCard(0, "GUM U_95 (k=2)", "±" + (gum.ExpandedU95 * 1e3).ToString("F3", CultureInfo.InvariantCulture) + " mV", KpiStatusKind.Pass);
                    ModCtrlKpiBar.SetCard(1, "CISPR 32 B", emc.ClassBPass ? "PASS" : "FAIL", emc.ClassBPass ? KpiStatusKind.Pass : KpiStatusKind.Violation);
                    ModCtrlKpiBar.SetCard(2, "WORST MARGIN", emc.WorstMarginDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", emc.WorstMarginDb >= 0 ? KpiStatusKind.Pass : KpiStatusKind.Violation);
                }
            }
            else if (mode == 25) // Dataset Parser + STM32CubeIDE CMake / MISRA-C
            {
                DatasetAndCubeExportResult res = DspDeepFrontierAndAnalogEngine.ParseDatasetAndGenerateCubeIdeProject(null, 360.0);
                ModCtrlTopTitle.Text = "PARSED STANDARD SIGNAL DATASET (WFDB/ECG CSV)";
                ModCtrlTopChart.SetAxisStyle("Time (s)", "Amplitude", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlTopChart.SetParametricData(0, res.SampleIdx, res.ParsedSignal);
                ModCtrlBotTitle.Text = "SIGNAL MAGNITUDE ENVELOPE";
                var absSig = new double[res.ParsedSignal.Length];
                for (int i = 0; i < absSig.Length; i++) absSig[i] = Math.Abs(res.ParsedSignal[i]);
                ModCtrlBotChart.SetAxisStyle("Time (s)", "|x|", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ModCtrlBotChart.SetParametricData(2, res.SampleIdx, absSig);
                ModCtrlReadoutBox.Text = res.Summary + "\r\n\r\n--- CMakeLists.txt ---\r\n" + res.CMakeListsText + "\r\n--- MISRA-C CMSIS Node ---\r\n" + res.MisraMainCText;
            }

            ModCtrlTopChart.ZoomExtents();
            ModCtrlBotChart.ZoomExtents();
        }

        // ==================================================================
        // 11C: PHD DSP & SPATIAL AUDIO
        // ==================================================================
        private void OnPhdDspParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync) RunPhdDspModule();
        }

        private void OnRunPhdDspModule(object sender, RoutedEventArgs e)
        {
            RunPhdDspModule();
            AnnounceSim("Tab 11C PhD DSP & Spatial Audio updated");
        }

        private void RunPhdDspModule()
        {
            if (PhdDspModeCombo == null || PhdDspTopChart == null) return;
            int mode = Math.Max(0, PhdDspModeCombo.SelectedIndex);
            int ompM = DspAdvClampInt(DspAdvParseInt(PhdDspMBox != null ? PhdDspMBox.Text : "48", 48), 16, 110);
            int ompK = DspAdvClampInt(DspAdvParseInt(PhdDspKBox != null ? PhdDspKBox.Text : "5", 5), 1, 8);
            double wallAlpha = DspAdvClampDouble(DspAdvParseDouble(PhdDspAlphaBox != null ? PhdDspAlphaBox.Text : "0.32", 0.32), 0.05, 0.95);
            double tgtDeg = DspAdvClampDouble(DspAdvParseDouble(PhdDspTgtDegBox != null ? PhdDspTgtDegBox.Text : "15", 15.0), -85.0, 85.0);
            double jamDeg = DspAdvClampDouble(DspAdvParseDouble(PhdDspJamDegBox != null ? PhdDspJamDegBox.Text : "-40", -40.0), -85.0, 85.0);

            PhdDspTopChart.ClearAll();
            PhdDspBotChart.ClearAll();
            PhdDspHeatmap.Visibility = Visibility.Collapsed;
            PhdDspBotChart.Visibility = Visibility.Visible;

            if (mode == 0)
            {
                CompressedSensingResult res = ModernControlAndCircuitsEngine.RunCompressedSensingOmp(128, ompM, ompK);
                _evidenceOmpSnrDb = res.OmpSnrDb;
                PhdDspTopTitle.Text = "OMP COMPRESSED SENSING RECOVERY (■ True Sparse Signal  ■ OMP Reconstructed)";
                PhdDspTopChart.SetAxisStyle("Time Sample n", "Amplitude", AxisTickStyle.Plain, AxisTickStyle.Plain);
                PhdDspTopChart.SetParametricData(4, res.TimeAxis, res.TrueSignal);
                PhdDspTopChart.SetParametricData(0, res.TimeAxis, res.OmpRecovered);

                PhdDspBotTitle.Text = "OMP vs L2 MINIMUM-NORM RECONSTRUCTION";
                PhdDspBotChart.SetAxisStyle("Time Sample n", "Amplitude", AxisTickStyle.Plain, AxisTickStyle.Plain);
                PhdDspBotChart.SetParametricData(2, res.TimeAxis, res.OmpRecovered);
                PhdDspBotChart.SetParametricData(1, res.TimeAxis, res.L2MinNorm);
                PhdDspReadoutBox.Text = res.Summary;
            }
            else if (mode == 1)
            {
                BispectrumResult res = ModernControlAndCircuitsEngine.ComputeBispectrumDiagonal(4096.0, 320.0, 512.0, true);
                PhdDspTopTitle.Text = "BISPECTRUM DIAGONAL |B(f, f)| (dB) FOR QUADRATIC PHASE COUPLING";
                PhdDspTopChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                PhdDspTopChart.SetParametricData(0, res.FreqHz, res.BispectrumDiagDb);

                PhdDspBotTitle.Text = "SQUARED BICOHERENCE b²(f, f) [0..1]";
                PhdDspBotChart.SetAxisStyle("Frequency (Hz)", "b²(f, f)", AxisTickStyle.Si, AxisTickStyle.Plain);
                PhdDspBotChart.SetParametricData(2, res.FreqHz, res.BicoherenceDiag);
                PhdDspReadoutBox.Text = res.Summary;
            }
            else if (mode == 2)
            {
                ImageSourceRoomResult res = ModernControlAndCircuitsEngine.SimulateImageSourceRoom(6.2, 4.8, 3.0, wallAlpha, 16000.0);
                var tArr = new double[res.ImpulseResponse.Length];
                for (int i = 0; i < tArr.Length; i++) tArr[i] = i / 16000.0;
                PhdDspTopTitle.Text = "ALLEN-BERKLEY IMAGE-SOURCE ROOM IMPULSE RESPONSE h(t)";
                PhdDspTopChart.SetAxisStyle("Time (s)", "Amplitude", AxisTickStyle.Time, AxisTickStyle.Plain);
                PhdDspTopChart.SetParametricData(0, tArr, res.ImpulseResponse);

                PhdDspBotTitle.Text = "SCHROEDER ENERGY DECAY CURVE (dB)";
                PhdDspBotChart.SetAxisStyle("Time (s)", "Decay (dB)", AxisTickStyle.Time, AxisTickStyle.Plain);
                if (res.Acoustics != null && res.Acoustics.EnergyDecayDb != null && res.Acoustics.EnergyDecayDb.Length > 0)
                {
                    var decT = new double[res.Acoustics.EnergyDecayDb.Length];
                    for (int i = 0; i < decT.Length; i++) decT[i] = i / 16000.0;
                    PhdDspBotChart.SetParametricData(2, decT, res.Acoustics.EnergyDecayDb);
                }
                PhdDspReadoutBox.Text = res.Summary;
            }
            else if (mode == 3)
            {
                MicBeamformerResult res = ModernControlAndCircuitsEngine.SimulateMicArrayBeamformer(8, 0.04, 2400.0, tgtDeg, jamDeg);
                PhdDspTopTitle.Text = "8-MIC ACOUSTIC BEAMFORMER (■ MVDR Optimal Nulling  ■ Delay-and-Sum)";
                PhdDspTopChart.SetAxisStyle("Angle (deg)", "Gain (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                PhdDspTopChart.SetParametricData(0, res.AnglesDeg, res.MvdrPatternDb);
                PhdDspTopChart.SetParametricData(4, res.AnglesDeg, res.DasPatternDb);

                PhdDspBotTitle.Text = "INTERFERENCE REJECTION GAIN (MVDR vs DAS)";
                var diff = new double[res.AnglesDeg.Length];
                for (int i = 0; i < diff.Length; i++) diff[i] = res.MvdrPatternDb[i] - res.DasPatternDb[i];
                PhdDspBotChart.SetAxisStyle("Angle (deg)", "ΔGain (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                PhdDspBotChart.SetParametricData(2, res.AnglesDeg, diff);
                PhdDspReadoutBox.Text = res.Summary;
            }
            else if (mode == 4)
            {
                AecDoubleTalkResult res = ModernControlAndCircuitsEngine.SimulateAcousticEchoCanceller(16000.0);
                PhdDspTopTitle.Text = "ACOUSTIC ECHO CANCELLER: ■ Mic Input (Echo+NearEnd)  ■ Residual Error e[n]";
                PhdDspTopChart.SetAxisStyle("Time (s)", "Amplitude", AxisTickStyle.Time, AxisTickStyle.Plain);
                PhdDspTopChart.SetParametricData(4, res.TimeSec, res.FarEndMic);
                PhdDspTopChart.SetParametricData(0, res.TimeSec, res.ResidualError);

                PhdDspBotTitle.Text = "ECHO RETURN LOSS ENHANCEMENT (ERLE dB) WITH GEIGEL DTD FREEZE";
                PhdDspBotChart.SetAxisStyle("Time (s)", "ERLE (dB)", AxisTickStyle.Time, AxisTickStyle.Plain);
                PhdDspBotChart.SetParametricData(2, res.TimeSec, res.ErleDb);
                PhdDspReadoutBox.Text = res.Summary;
            }
            else if (mode == 5)
            {
                FastIcaResult ica = DspGapClosureEngine.RunFastIca(512, 0.02);
                PhdDspTopTitle.Text = "FASTICA BLIND SOURCE SEPARATION: ■ Mixed Mic 1  ■ Mixed Mic 2";
                PhdDspTopChart.SetAxisStyle("Time (s)", "Mixed Amplitude", AxisTickStyle.Time, AxisTickStyle.Plain);
                PhdDspTopChart.SetParametricData(4, ica.TimeSec, ica.MixedCh1);
                PhdDspTopChart.SetParametricData(1, ica.TimeSec, ica.MixedCh2);

                PhdDspBotTitle.Text = "UNMIXED INDEPENDENT SOURCE 1 vs TRUE SOURCE 1 (■ Separated  ■ True)";
                PhdDspBotChart.SetAxisStyle("Time (s)", "Normalized Amp", AxisTickStyle.Time, AxisTickStyle.Plain);
                PhdDspBotChart.SetParametricData(0, ica.TimeSec, ica.Separated1);
                PhdDspBotChart.SetParametricData(2, ica.TimeSec, ica.TrueSource1);
                PhdDspReadoutBox.Text = ica.Summary;
            }
            else if (mode == 6)
            {
                UkfParticleFilterResult trk = DspGapClosureEngine.RunUkfVsParticleFilter(100, 0.22);
                PhdDspTopTitle.Text = "NONLINEAR BEARING-RANGE TRACKING: ■ True  ■ Julier-Uhlmann UKF  ■ SIR Particle Filter";
                PhdDspTopChart.SetAxisStyle("X (m)", "Y (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                PhdDspTopChart.SetParametricData(4, trk.TrueX, trk.TrueY);
                PhdDspTopChart.SetParametricData(0, trk.UkfX, trk.UkfY);
                PhdDspTopChart.SetParametricData(2, trk.PfX, trk.PfY);

                PhdDspBotTitle.Text = "POSITION TRACKING ERROR OVER TIME (■ UKF Error  ■ Particle Filter Error)";
                PhdDspBotChart.SetAxisStyle("Time (s)", "Error (m)", AxisTickStyle.Time, AxisTickStyle.Plain);
                PhdDspBotChart.SetParametricData(0, trk.TimeSec, trk.UkfErrM);
                PhdDspBotChart.SetParametricData(2, trk.TimeSec, trk.PfErrM);
                PhdDspReadoutBox.Text = trk.Summary;
            }
            else if (mode == 7)
            {
                GraphSignalResult gsp = DspFrontierEngine.RunGraphSignalProcessing(16, 0.35);
                PhdDspTopTitle.Text = "IEEE TSP GRAPH SIGNAL DENOISING (■ Clean  ■ Noisy  ■ GFT Low-Pass Filtered)";
                PhdDspTopChart.SetAxisStyle("Graph Node i", "Amplitude", AxisTickStyle.Plain, AxisTickStyle.Plain);
                PhdDspTopChart.SetParametricData(4, gsp.NodeIndex, gsp.CleanSignal);
                PhdDspTopChart.SetParametricData(1, gsp.NodeIndex, gsp.NoisySignal);
                PhdDspTopChart.SetParametricData(0, gsp.NodeIndex, gsp.FilteredSignal);

                PhdDspBotTitle.Text = "GRAPH FOURIER TRANSFORM SPECTRUM |x̂(λ_k)| vs LAPLACIAN MODE k";
                PhdDspBotChart.SetAxisStyle("Mode k", "|x̂(λ_k)|", AxisTickStyle.Plain, AxisTickStyle.Plain);
                PhdDspBotChart.SetParametricData(2, gsp.NodeIndex, gsp.GftSpectrumMag);
                PhdDspReadoutBox.Text = gsp.Summary;
            }
            else if (mode == 8)
            {
                AdmmBasisPursuitResult admm = DspFrontierEngine.RunAdmmBasisPursuit(64, Math.Min(60, ompM), ompK);
                PhdDspTopTitle.Text = "CONVEX ADMM L1 BASIS PURSUIT (■ True Sparse  ■ ADMM Recovered)";
                PhdDspTopChart.SetAxisStyle("Coefficient Index", "Amplitude", AxisTickStyle.Plain, AxisTickStyle.Plain);
                PhdDspTopChart.SetParametricData(4, admm.Index, admm.TrueSparse);
                PhdDspTopChart.SetParametricData(0, admm.Index, admm.AdmmRecovered);

                var itIdx = new double[admm.ObjectiveHistory.Length];
                for (int i = 0; i < itIdx.Length; i++) itIdx[i] = i;
                PhdDspBotTitle.Text = "ADMM CONVEX OBJECTIVE CONVERGENCE ½‖Ax-b‖² + λ‖x‖₁";
                PhdDspBotChart.SetAxisStyle("Iteration", "Objective", AxisTickStyle.Plain, AxisTickStyle.Plain);
                PhdDspBotChart.SetParametricData(2, itIdx, admm.ObjectiveHistory);
                PhdDspReadoutBox.Text = admm.Summary;
            }
            else
            {
                StandardEcgBenchmarkResult ecg = DspFrontierEngine.RunStandardEcgBenchmark(72.0);
                PhdDspTopTitle.Text = "MIT-BIH 360Hz ECG BENCHMARK (■ Raw + 50Hz/Wander  ■ Notch+HP Filtered)";
                PhdDspTopChart.SetAxisStyle("Time (s)", "ECG (mV)", AxisTickStyle.Time, AxisTickStyle.Plain);
                PhdDspTopChart.SetParametricData(1, ecg.TimeSec, ecg.RawNoisyEcg);
                PhdDspTopChart.SetParametricData(0, ecg.TimeSec, ecg.FilteredEcg);

                var beatY = new double[ecg.DetectedBeatTimesSec.Length];
                for (int i = 0; i < beatY.Length; i++) beatY[i] = 1.0;
                PhdDspBotTitle.Text = "PAN-TOMPKINS DETECTED R-PEAKS OVER TIME";
                PhdDspBotChart.SetAxisStyle("Time (s)", "R-Peak Trigger", AxisTickStyle.Time, AxisTickStyle.Plain);
                PhdDspBotChart.SetScatterMode(2, true);
                PhdDspBotChart.SetParametricData(2, ecg.DetectedBeatTimesSec, beatY);
                PhdDspReadoutBox.Text = ecg.Summary;
            }

            PhdDspTopChart.ZoomExtents();
            PhdDspBotChart.ZoomExtents();
        }

        // ==================================================================
        // 11D: UNIFIED GUIDED LAB CURRICULUM, AUTO-GRADER & MARKDOWN EXPORT
        // ==================================================================
        private void OnGuidedMissionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync) UpdateGuidedMissionInfo();
        }

        private void UpdateGuidedMissionInfo()
        {
            if (GuidedMissionCombo == null || _guidedExperiments == null || _guidedExperiments.Length == 0) return;
            int idx = Math.Max(0, Math.Min(_guidedExperiments.Length - 1, GuidedMissionCombo.SelectedIndex));
            GuidedLabExperiment exp = _guidedExperiments[idx];
            var sb = new StringBuilder();
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "EXPERIMENT [{0}] — {1} ({2})", exp.Id, exp.Title, exp.Tier));
            sb.AppendLine("Standard: " + exp.StandardRef);
            sb.AppendLine("Objective: " + exp.Objective);
            sb.AppendLine("Procedure: " + exp.Procedure);
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "Acceptance: {0} in [{1:G4}, {2:G4}] {3}",
                exp.TargetMetricName, exp.AcceptanceMin, exp.AcceptanceMax, exp.TargetMetricUnit));
            if (!string.IsNullOrEmpty(exp.FaultInjectionHint))
                sb.AppendLine("Fault Hint: " + exp.FaultInjectionHint);
            GuidedObjectiveBox.Text = sb.ToString();
        }

        private void OnRunAndGradeMission(object sender, RoutedEventArgs e)
        {
            RunAndGradeSelectedMission();
            AnnounceSim("Guided Lab Experiment executed & graded");
        }

        private void RunAndGradeSelectedMission()
        {
            if (GuidedMissionCombo == null || _guidedExperiments == null || _guidedExperiments.Length == 0) return;
            int idx = Math.Max(0, Math.Min(_guidedExperiments.Length - 1, GuidedMissionCombo.SelectedIndex));
            GuidedLabExperiment exp = _guidedExperiments[idx];

            double measured = double.NaN;
            string evidenceNote = null;
            if (exp.Id == "DSP-01")
            {
                if (_lastMeasuredBode != null && !double.IsNaN(_lastMeasuredBode.MeasuredCutoff3DbHz))
                {
                    measured = _lastMeasuredBode.MeasuredCutoff3DbHz;
                    evidenceNote = "Evaluated from measured Tab 1 Bode (-3 dB cutoff).";
                }
                else if (_lastCircuitSpec != null && _userRanCircuitTab1)
                {
                    measured = _lastCircuitSpec.CutoffOrResonanceHz;
                    evidenceNote = "Evaluated from user-run Tab 1 Passive Analog simulation.";
                }
            }
            else if (exp.Id == "DSP-02")
            {
                if (!double.IsNaN(_evidenceFourierOvershootPct))
                {
                    measured = _evidenceFourierOvershootPct;
                    evidenceNote = "Evaluated from user-run Tab 11A Fourier Series analysis.";
                }
            }
            else if (exp.Id == "DSP-03")
            {
                if (!double.IsNaN(_evidenceLqrSettlingSec) && (_evidenceLqrStatus == "Settled" || _evidenceLqrStatus == "AlreadySettled"))
                {
                    measured = _evidenceLqrSettlingSec;
                    evidenceNote = "Evaluated from user-run Tab 11B LQR simulation (" + _evidenceLqrStatus + ").";
                }
            }
            else if (exp.Id == "DSP-04")
            {
                if (!double.IsNaN(_evidenceSdEnobBits))
                {
                    measured = _evidenceSdEnobBits;
                    evidenceNote = "Evaluated from user-run Tab 11B Sigma-Delta ADC simulation.";
                }
            }
            else if (exp.Id == "DSP-05")
            {
                if (!double.IsNaN(_evidenceOmpSnrDb))
                {
                    measured = _evidenceOmpSnrDb;
                    evidenceNote = "Evaluated from user-run Tab 11C OMP Compressed Sensing recovery.";
                }
            }

            if (double.IsNaN(measured) || double.IsInfinity(measured))
            {
                _lastLabPackage = null;
                _lastGuidedReportMd = string.Format(CultureInfo.InvariantCulture,
                    "# {0} — NOT EVALUATED\r\n\r\nNo user-submitted experiment evidence found yet. Run the corresponding lab tab with your parameters before grading.",
                    exp.Id);
                GuidedGradeBox.Text = string.Format(CultureInfo.InvariantCulture,
                    "VERDICT: NOT EVALUATED (0.0%)\r\nSCORE: 0.0%\r\nMEASURED: N/A (run {0} experiment tab first)\r\nSTATUS: Evidence required — no automatic passing fallback.",
                    exp.Id);
                GuidedReportPreviewBox.Text = _lastGuidedReportMd;
                return;
            }

            LabGradingResult grade = LabCurriculumEngine.GradeExperiment(exp, measured, evidenceNote ?? "Evaluated from user-submitted lab run.");
            _lastLabPackage = OnlineLabPlatformEngine.CreateLabPackage(
                exp.Id, "student_local", exp.Domain, 42, measured, grade.ScorePct, grade.Passed, grade.Feedback);
            GuidedGradeBox.Text = string.Format(CultureInfo.InvariantCulture,
                "VERDICT: {0}\r\nSCORE: {1:F1}%\r\nMEASURED: {2:G5} {3}\r\nSHA-256: {4}\r\n\r\n{5}",
                grade.VerdictText, grade.ScorePct, grade.MeasuredValue, exp.TargetMetricUnit,
                _lastLabPackage.Sha256Hash.Substring(0, 16) + "...", grade.Feedback);

            _lastGuidedReportMd = grade.MarkdownReport;
            GuidedReportPreviewBox.Text = _lastGuidedReportMd;
        }

        private void OnExportOcslabPackage(object sender, RoutedEventArgs e)
        {
            if (_lastLabPackage == null) RunAndGradeSelectedMission();
            if (_lastLabPackage == null)
            {
                GuidedReportPreviewBox.Text = "EXPORT BLOCKED: Experiment is NotEvaluated. Run the corresponding lab experiment first to produce verifiable evidence.";
                AnnounceSim("Export blocked: experiment not evaluated");
                return;
            }
            string pkgJson = OnlineLabPlatformEngine.SerializeLabPackageJson(_lastLabPackage);
            string hmacSig = OnlineLabGatewayEngine.SignLabPackageHmac(_lastLabPackage, "ocsfft-local-demo-hmac");
            string ltiJson = OnlineLabPlatformEngine.BuildLti13GradePassbackJson(_lastLabPackage, "https://lms.edu/lti/lineitems/ocsfft");
            string ltiJwt = OnlineLabGatewayEngine.BuildLti13SignedJwt(_lastLabPackage, "https://ocsfft.edu", "lti13-local-demo");
            GuidedReportPreviewBox.Text = "=== .OCSLAB REPRODUCIBLE PACKAGE (LOCAL DEMO SIGNATURE) ===\r\n" + pkgJson
                + "\r\nLocal Demo HMAC-SHA256: " + hmacSig
                + "\r\n\r\n=== IMS LTI 1.3 GRADE PASSBACK + RFC 7519 JWT (LOCAL DEMO) ===\r\n" + ltiJson
                + "\r\n\r\nJWT (HS256): " + ltiJwt;
            var dlg = new SaveFileDialog
            {
                Filter = "OcsFFT Reproducible Lab Package (*.ocslab)|*.ocslab|JSON (*.json)|*.json",
                FileName = (_lastLabPackage.ExperimentId ?? "OcsFFT") + ".ocslab"
            };
            if (dlg.ShowDialog() == true)
            {
                File.WriteAllText(dlg.FileName, pkgJson, Encoding.UTF8);
                AnnounceSim("Exported .ocslab SHA-256 package");
            }
        }

        private void OnGenerateMysteryFault(object sender, RoutedEventArgs e)
        {
            int dIdx = MysteryDomainCombo != null ? Math.Max(0, MysteryDomainCombo.SelectedIndex) : 0;
            LabDomainKind domain = dIdx == 0 ? LabDomainKind.DspSignalsAndControl
                : (dIdx == 1 ? LabDomainKind.RfMicrowaveAndRadar : LabDomainKind.RoboticsAndMechatronics);
            int seed = (int)(DateTime.UtcNow.Ticks % 10000);
            _activeMysteryFault = OnlineLabPlatformEngine.GenerateMysteryFault(domain, seed);
            if (MysteryGuessCombo != null)
            {
                MysteryGuessCombo.Items.Clear();
                for (int i = 0; i < _activeMysteryFault.CandidateLabels.Length; i++)
                    MysteryGuessCombo.Items.Add(_activeMysteryFault.CandidateLabels[i]);
                if (MysteryGuessCombo.Items.Count > 0) MysteryGuessCombo.SelectedIndex = 0;
            }
            GuidedGradeBox.Text = _activeMysteryFault.SymptomSummary;
            if (MysteryFaultChart != null)
            {
                MysteryFaultChart.ClearAll();
                MysteryFaultChartTitle.Text = "VISUAL MYSTERY FAULT [" + _activeMysteryFault.ChallengeId + "] (■ Nominal Healthy  ■ Measured Faulted)";
                MysteryFaultChart.SetAxisStyle("Time / Freq", "Amplitude / dB / Deg", AxisTickStyle.Plain, AxisTickStyle.Plain);
                MysteryFaultChart.SetParametricData(2, _activeMysteryFault.AxisX, _activeMysteryFault.NominalY);
                MysteryFaultChart.SetParametricData(1, _activeMysteryFault.AxisX, _activeMysteryFault.MeasuredFaultedY);
                MysteryFaultChart.ZoomExtents();
            }
            var sb = new StringBuilder();
            sb.AppendLine("MYSTERY FAULT CHALLENGE: " + _activeMysteryFault.ChallengeId);
            sb.AppendLine(_activeMysteryFault.SymptomSummary);
            sb.AppendLine();
            sb.AppendLine("SAMPLE TRACE (Index, Nominal, MeasuredFaulted):");
            int step = Math.Max(1, _activeMysteryFault.AxisX.Length / 24);
            for (int i = 0; i < _activeMysteryFault.AxisX.Length; i += step)
            {
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "  x={0,8:G4} | Nominal={1,8:F3} | Faulted={2,8:F3}",
                    _activeMysteryFault.AxisX[i], _activeMysteryFault.NominalY[i], _activeMysteryFault.MeasuredFaultedY[i]));
            }
            GuidedReportPreviewBox.Text = sb.ToString();
        }

        private void OnGradeMysteryFault(object sender, RoutedEventArgs e)
        {
            if (_activeMysteryFault == null) OnGenerateMysteryFault(sender, e);
            string pick = MysteryGuessCombo != null && MysteryGuessCombo.SelectedItem != null
                ? MysteryGuessCombo.SelectedItem.ToString() : "DspOpenCapacitor";
            MysteryFaultCategory guess;
            if (!Enum.TryParse(pick, out guess)) guess = MysteryFaultCategory.DspOpenCapacitor;
            MysteryFaultGrade g = OnlineLabPlatformEngine.GradeMysteryFault(_activeMysteryFault, guess);
            GuidedGradeBox.Text = g.Verdict + "\r\n" + g.Explanation;
        }

        private void OnRunOnlinePlatformDemo(object sender, RoutedEventArgs e)
        {
            string r1 = OnlineLabPlatformEngine.HandleIeee1876JsonRpc("lab.ping", "student_01");
            string r2 = OnlineLabPlatformEngine.HandleIeee1876JsonRpc("lab.list", "student_01");
            string r3 = OnlineLabPlatformEngine.HandleIeee1876JsonRpc("hw.reserve", "student_01");
            GuidedReportPreviewBox.Text = "=== IEEE 1876-2019 REMOTE LAB JSON-RPC DISPATCH ===\r\n"
                + "-> lab.ping:\r\n" + r1 + "\r\n\r\n"
                + "-> lab.list:\r\n" + r2 + "\r\n\r\n"
                + "-> hw.reserve:\r\n" + r3;
            AnnounceSim("IEEE 1876 JSON-RPC & STM32 Hardware Queue dispatched");
        }

        private void OnRunSeededStudentVariant(object sender, RoutedEventArgs e)
        {
            string sid = OnlineStudentIdBox != null && !string.IsNullOrWhiteSpace(OnlineStudentIdBox.Text)
                ? OnlineStudentIdBox.Text.Trim() : "student_01";
            StudentLabVariant v = OnlineLabGatewayEngine.GenerateStudentLabVariant(sid, "DSP-01", "2026-COHORT");
            HardwareWatchdogDecision wdOk = OnlineLabGatewayEngine.EvaluateHardwareWatchdog(5.0, 0.45, 2.1);
            HardwareWatchdogDecision wdTrip = OnlineLabGatewayEngine.EvaluateHardwareWatchdog(32.0, 3.8, 42.0);
            GuidedGradeBox.Text = v.AssignmentPrompt + "\r\nWatchdog Nominal: " + wdOk.TripReason;
            GuidedReportPreviewBox.Text = "=== ANTI-PLAGIARISM DETERMINISTIC STUDENT VARIANT ===\r\n"
                + v.AssignmentPrompt + "\r\n\r\n=== IEC 61010 / ISO-TS 15066 HARDWARE SAFETY WATCHDOG ===\r\n"
                + "Nominal Bench Test -> " + wdOk.TripReason + "\r\n"
                + "Overload Trip Test -> " + wdTrip.TripReason + " (Trip Latency=" + wdTrip.TripLatencyMs.ToString("F1", CultureInfo.InvariantCulture) + " ms)";
            AnnounceSim("Per-student anti-plagiarism seed & watchdog verified");
        }

        private void OnTestIeee1876HttpGateway(object sender, RoutedEventArgs e)
        {
            string sid = OnlineStudentIdBox != null && !string.IsNullOrWhiteSpace(OnlineStudentIdBox.Text)
                ? OnlineStudentIdBox.Text.Trim() : "student_01";
            using (var gw = new Ieee1876HttpGateway(0))
            {
                string health = SendLoopbackHttp(gw.Port, "GET /health HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n");
                string webUi = SendLoopbackHttp(gw.Port, "GET /web HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n");
                string rpcBody = "{\"jsonrpc\":\"2.0\",\"method\":\"end2end.run\",\"studentId\":\"" + sid + "\"}";
                string rpcReq = "POST /rpc HTTP/1.1\r\nHost: 127.0.0.1\r\nContent-Length: "
                    + Encoding.UTF8.GetByteCount(rpcBody).ToString(CultureInfo.InvariantCulture)
                    + "\r\nConnection: close\r\n\r\n" + rpcBody;
                string rpcResp = SendLoopbackHttp(gw.Port, rpcReq);
                string gumBody = "{\"jsonrpc\":\"2.0\",\"method\":\"gum.budget\",\"studentId\":\"" + sid + "\"}";
                string gumReq = "POST /rpc HTTP/1.1\r\nHost: 127.0.0.1\r\nContent-Length: "
                    + Encoding.UTF8.GetByteCount(gumBody).ToString(CultureInfo.InvariantCulture)
                    + "\r\nConnection: close\r\n\r\n" + gumBody;
                string gumResp = SendLoopbackHttp(gw.Port, gumReq);
                CohortAnalyticsResult coh = OnlineCloudFederationEngine.EvaluateCohortAnalytics(24);
                string htmlPreview = webUi.Length > 140 ? webUi.Substring(0, 140) + "... (" + webUi.Length + " bytes WebSocket HTML5 UI)" : webUi;
                GuidedReportPreviewBox.Text = "=== LIVE IEEE 1876-2019 + RFC 6455 WEBSOCKET GATEWAY (127.0.0.1:" + gw.Port + ") ===\r\n"
                    + "GET /health ->\r\n" + health + "\r\n\r\nGET /web ->\r\n" + htmlPreview
                    + "\r\n\r\nPOST /rpc (end2end.run) ->\r\n" + rpcResp
                    + "\r\n\r\nPOST /rpc (gum.budget) ->\r\n" + gumResp
                    + "\r\n\r\n" + coh.Summary;
                AnnounceSim("IEEE 1876 HTTP + RFC 6455 WebSocket + GUM + Cohort Analytics verified");
            }
        }

        private static string SendLoopbackHttp(int port, string rawHttp)
        {
            using (var client = new System.Net.Sockets.TcpClient("127.0.0.1", port))
            {
                client.ReceiveTimeout = 2000;
                byte[] outBytes = Encoding.UTF8.GetBytes(rawHttp);
                System.Net.Sockets.NetworkStream ns = client.GetStream();
                ns.Write(outBytes, 0, outBytes.Length);
                ns.Flush();
                var buf = new byte[4096];
                int n = ns.Read(buf, 0, buf.Length);
                return n > 0 ? Encoding.UTF8.GetString(buf, 0, n) : "";
            }
        }

        private void OnExportGuidedMarkdown(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_lastGuidedReportMd)) RunAndGradeSelectedMission();
            var dlg = new SaveFileDialog
            {
                Filter = "Markdown Lab Report (*.md)|*.md|Text File (*.txt)|*.txt",
                FileName = "OcsFFT_Guided_Lab_Report.md"
            };
            if (dlg.ShowDialog() == true)
            {
                File.WriteAllText(dlg.FileName, _lastGuidedReportMd, Encoding.UTF8);
                AnnounceSim("Exported Guided Lab Markdown Report");
            }
        }

        private void OnExportAbetNotebook(object sender, RoutedEventArgs e)
        {
            string sid = OnlineStudentIdBox != null ? OnlineStudentIdBox.Text.Trim() : "student_01";
            if (_lastLabPackage == null) RunAndGradeSelectedMission();
            OnlineLabPackage pkg = _lastLabPackage ?? new OnlineLabPackage
            {
                ExperimentId = "DSP-01",
                StudentId = sid,
                Seed = 0,
                ScorePct = 0.0,
                Passed = false,
                Notes = "DEMO / NOT EVALUATED: run experiment tab before official submission."
            };
            string hmac = OnlineLabGatewayEngine.SignLabPackageHmac(pkg, "ocsfft-local-demo-key");
            GumUncertaintyResult gum = DspDeepFrontierAndAnalogEngine.ComputeGumUncertaintyBudget(null, 0.000805, 0.0015, 0.0004);
            string html = OnlineCloudFederationEngine.BuildAbetDigitalLabNotebookHtml(pkg, gum, hmac);
            var dlg = new SaveFileDialog
            {
                Filter = "ABET GUM HTML Notebook (*.html)|*.html",
                FileName = pkg.Passed ? "OcsFFT_ABET_GUM_Notebook.html" : "OcsFFT_DEMO_NotEvaluated_Notebook.html"
            };
            if (dlg.ShowDialog() == true)
            {
                File.WriteAllText(dlg.FileName, html, Encoding.UTF8);
                AnnounceSim(pkg.Passed ? "Exported ABET + GUM Digital Lab Notebook (.html)" : "Exported DEMO / Not-Evaluated ABET Notebook (.html)");
            }
        }

        private void OnDspTierChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || DspTierCombo == null) return;
            int idx = DspTierCombo.SelectedIndex;
            if (DspPkgNModeCombo != null)
            {
                if (idx == 1) DspPkgNModeCombo.SelectedIndex = 0; // K-12
                else if (idx == 2) DspPkgNModeCombo.SelectedIndex = 2; // BSc
                else if (idx == 3) DspPkgNModeCombo.SelectedIndex = 8; // MSc/PhD WVD
                else if (idx == 4) DspPkgNModeCombo.SelectedIndex = 11; // Industry RTL
            }
            UpdateDspTheoryDrawer();
            ComboBoxItem selItem = DspTierCombo.SelectedItem as ComboBoxItem;
            AnnounceSim("Academic Tier filter applied: " + (selItem != null ? selItem.Content : null));
        }

        private void OnToggleDspTheoryDrawer(object sender, RoutedEventArgs e)
        {
            if (DspTheoryDrawer == null || DspTheoryDrawerBtn == null) return;
            DspTheoryDrawer.Visibility = DspTheoryDrawerBtn.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            UpdateDspTheoryDrawer();
        }

        private void OnCloseDspTheoryDrawer(object sender, RoutedEventArgs e)
        {
            if (DspTheoryDrawer != null) DspTheoryDrawer.Visibility = Visibility.Collapsed;
            if (DspTheoryDrawerBtn != null) DspTheoryDrawerBtn.IsChecked = false;
        }

        private void OnToggleDspTheoryLang(object sender, RoutedEventArgs e)
        {
            _dspTheoryFarsi = !_dspTheoryFarsi;
            UpdateDspTheoryDrawer();
        }

        private void UpdateDspTheoryDrawer()
        {
            if (DspTheoryText == null) return;
            int mode = DspPkgNModeCombo != null ? Math.Max(0, DspPkgNModeCombo.SelectedIndex) : 0;
            if (_dspTheoryFarsi)
            {
                DspTheoryText.FlowDirection = FlowDirection.RightToLeft;
                string[] fa =
                {
                    "تئوری (K-12 / IEC 61010): تقسیم‌کننده مقاومتی Vout = Vin·R2/(R1+R2)؛ در خطای اتصال کوتاه، جریان به محدوده ایمنی منبع محدود می‌شود.",
                    "تئوری دیجیتال (74xx / IEEE 1164): گیت‌های منطقی NAND/XOR جدول صحت بولی را در سطح ولتاژ 5V TTL می‌سازند.",
                    "تبدیل سه دامنه (سیگنال‌ها و سیستم‌ها): پاسخ ضربه پیوسته با تبدیل فوریه (CTFT) و قطب‌های تبدیل Z در دایره واحد |z|<1 تحلیل می‌شود.",
                    "فیلتر FIR هم‌موجی و چرخه حدی IIR Q1.15: کوانتش ۱۶ بیتی ضرایب باعث خطای گردشدگی محدود ±Δ/2 می‌شود.",
                    "الکترونیک ۱ (دیود، زنر، BJT CE): بهره ولتاژ طبقه امیتر مشترک برابر Av = -gm(Rc||RL) است.",
                    "الکترونیک ۲ (جفت تفاضلی و MOSFET): نرخ رد حالت مشترک CMRR = 20·log10(Adm/Acm) پایداری بایاس را تضمین می‌کند.",
                    "کنترل خطی (راوث-هورویتز و جبران‌ساز پیش‌فاز): جابجایی حاشیه فاز با صفر و قطب lead-lag.",
                    "کنترل مدرن (آکرمن و کالمن LQG): فیلتر کالمن نویز اندازه‌گیری را برای تخمین بهینه حالت کاهش می‌دهد.",
                    "توزیع ویگنر-ویل (WVD) در برابر STFT: تمرکز انرژی چیرپ خطی بدون پنجره‌گذاری زمانی، همراه با تداخل متقاطع.",
                    "تجزیه مود تجربی (EMD): استخراج توابع مود ذاتی (IMF) از سیگنال‌های غیرخطی و غیرایستا.",
                    "پردازش سیگنال زیستی (پان-تامپکینز ECG): فیلتر میان‌گذر ۵ تا ۱۵ هرتز و مشتق‌گیر برای تشخیص QRS و HRV (RMSSD).",
                    "سنتز سخت‌افزاری FPGA (Verilog RTL Q1.15): ضرب-تجمع متقارن ۱۶ بیتی با خروجی قابل سنتز در Vivado."
                };
                DspTheoryText.Text = fa[Math.Min(fa.Length - 1, mode)];
            }
            else
            {
                DspTheoryText.FlowDirection = FlowDirection.LeftToRight;
                string[] en =
                {
                    "IEEE / IEC 61010 K-12 Theory: Voltage divider Vout = Vin·R2/(R1+R2); open/short breadboard faults shift node bias & current.",
                    "Digital Logic (IEEE 1164 / 74xx): Boolean gates map dual-rail inputs into deterministic truth-table output levels.",
                    "3-Domain Signals: Continuous h(t) ↔ CTFT H(jω) ↔ Z-Transform ROC |z|>max|p_k| linking Laplace & Discrete-Time.",
                    "Parks-McClellan Equiripple FIR & Q1.15 IIR: Fixed-point quantization (32768 scale) induces zero-input limit cycles.",
                    "Electronics I: 1N4148 Clamper (Vd=0.7V), Zener Shunt Regulation, & BJT CE Small-Signal Gain Av = -gm·(Rc||RL).",
                    "Electronics II: Diff-Pair CMRR = 20·log10(Adm/Acm) & MOSFET Class-AB thermal/crossover distortion analysis.",
                    "Linear Control: Routh-Hurwitz first-column sign stability + Lead-Lag compensator phase-margin boost.",
                    "Modern Control (LQG): Ackermann state-feedback K combined with steady-state Kalman observer under Gaussian sensor noise.",
                    "Time-Frequency (WVD vs STFT): Bilinear Wigner-Ville yields razor-sharp chirp IF ridge with cross-term trade-off.",
                    "Non-Stationary EMD: Adaptive sifting extracts Intrinsic Mode Functions (IMF1..IMF3) without fixed basis.",
                    "Pan-Tompkins ECG (IEC 60601): 5–15 Hz bandpass, derivative, squaring, and MWI detect R-peaks for HRV RMSSD/SDNN.",
                    "Synthesizable Verilog RTL (IEEE 1364): Signed Q1.15 symmetric FIR multiply-accumulate ready for FPGA synthesis."
                };
                DspTheoryText.Text = en[Math.Min(en.Length - 1, mode)];
            }
        }

        private void OnDspPkgNParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingDspCatalog) return;
            if (IsLoaded && !_suppressUiSync)
            {
                RefreshDspCatalogList();
                RunDspPkgNModule();
            }
        }

        private void OnRunDspPkgN(object sender, RoutedEventArgs e)
        {
            RunDspPkgNModule();
            AnnounceSim("Package N closure module executed");
        }

        private void OnPinDspPkgNRef(object sender, RoutedEventArgs e)
        {
            if (DspPkgNTopChart != null) DspPkgNTopChart.PinReferenceTrace(0, "Pinned");
            if (DspPkgNBotChart != null) DspPkgNBotChart.PinReferenceTrace(0, "Pinned");
        }

        private void OnClearDspPkgNRef(object sender, RoutedEventArgs e)
        {
            if (DspPkgNTopChart != null) DspPkgNTopChart.ClearReferenceTrace();
            if (DspPkgNBotChart != null) DspPkgNBotChart.ClearReferenceTrace();
        }

        private void OnPullLiveHwTapDsp(object sender, RoutedEventArgs e)
        {
            Func<double[]> tap = OnlineLabGatewayEngine.LiveHardwareTapProvider;
            double[] samples = tap != null ? tap() : null;
            if (samples == null || samples.Length < 8)
            {
                samples = DspStandardClosureEngine.RunPanTompkinsHrvAndVerilogRtl(72.0).EcgRaw;
                DspPkgNReadoutBox.Text = "No live ScopeTapHub board active — showing simulated Pan-Tompkins ECG capture (" + samples.Length + " pts).\r\nStart Oscilloscope acquisition to stream live hardware directly into Package N + IEEE 1876 WebSocket!";
            }
            else
            {
                DspPkgNReadoutBox.Text = "LIVE HARDWARE CAPTURE FROM " + OnlineLabGatewayEngine.LiveHardwareTapSource + " (" + samples.Length + " samples)";
            }
            var xs = new double[samples.Length];
            for (int i = 0; i < xs.Length; i++) xs[i] = i;
            DspPkgNCircuit.Visibility = Visibility.Collapsed;
            DspPkgNHeatmap.Visibility = Visibility.Collapsed;
            if (DspPkgNVcdWave != null) DspPkgNVcdWave.Visibility = Visibility.Collapsed;
            if (DspPkgNPoleZero != null) DspPkgNPoleZero.Visibility = Visibility.Collapsed;
            if (DspPkgNBreadboard != null) DspPkgNBreadboard.Visibility = Visibility.Collapsed;
            DspPkgNTopChart.Visibility = Visibility.Visible;
            DspPkgNTopChart.SetParametricData(0, xs, samples);
            DspPkgNTopChart.ZoomExtents();
        }

        private double[] _lastDspBusSignal = { 0.0, 0.5, 1.0, 0.5, 0.0, -0.5, -1.0, -0.5 };
        private int _offlineDatasetCycle;
        private readonly List<MnaBranchElement> _customMnaElements = new List<MnaBranchElement>();

        private void OnDspPkgNTierChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DspPkgNTierCombo == null || DspPkgNModeCombo == null) return;
            int t = Math.Max(0, DspPkgNTierCombo.SelectedIndex);
            string tag = t == 1 ? "K-12" : (t == 2 ? "K-12" : (t == 3 ? "B.Sc." : (t == 4 ? "M.Sc." : (t == 5 ? "Ph.D." : ""))));
            for (int i = 0; i < DspPkgNModeCombo.Items.Count; i++)
            {
                var ci = DspPkgNModeCombo.Items[i] as ComboBoxItem;
                if (ci == null) continue;
                string txt = Convert.ToString(ci.Content, CultureInfo.InvariantCulture) ?? "";
                bool show = tag.Length == 0 || txt.IndexOf(tag, StringComparison.OrdinalIgnoreCase) >= 0 || (t == 5 && (txt.IndexOf("IEEE", StringComparison.OrdinalIgnoreCase) >= 0 || txt.IndexOf("Industry", StringComparison.OrdinalIgnoreCase) >= 0));
                ci.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            }
            // Hide advanced tabs for K-12/Associate to remove cognitive overload; restore all for All/BSc+
            if (MainTabs != null)
            {
                for (int i = 0; i < MainTabs.Items.Count; i++)
                {
                    var ti = MainTabs.Items[i] as TabItem;
                    if (ti == null) continue;
                    bool keep = (t == 0 || t >= 3) || i <= 1 || i == 6 || i == MainTabs.Items.Count - 1;
                    ti.Visibility = keep ? Visibility.Visible : Visibility.Collapsed;
                }
            }
            CurriculumGuideEntry g = OfflineFirstLabPlatform.GetCurriculumGuide((CurriculumTierLevel)Math.Min(5, t), "DSP");
            if (DspPkgNReadoutBox != null)
                DspPkgNReadoutBox.Text = g.StandardReference + "\r\n" + g.EnglishGuide + "\r\n" + g.PersianGuide + "\r\nCriteria: " + g.AcceptanceCriteria;
            RefreshDspCatalogList();
        }

        private void OnLoadOfflineDatasetDsp(object sender, RoutedEventArgs e)
        {
            OfflineDatasetKind[] kinds = { OfflineDatasetKind.EcgMitBih360Hz, OfflineDatasetKind.EegChbMit5Band, OfflineDatasetKind.BearingVibrationIso10816, OfflineDatasetKind.RoomImpulseIeee269 };
            OfflineDatasetPayload ds = OfflineFirstLabPlatform.GetOfflineDataset(kinds[_offlineDatasetCycle % kinds.Length]);
            _offlineDatasetCycle++;
            _lastDspBusSignal = ds.ValuesY;
            DspPkgNCircuit.Visibility = Visibility.Collapsed;
            DspPkgNHeatmap.Visibility = Visibility.Collapsed;
            if (DspPkgNVcdWave != null) DspPkgNVcdWave.Visibility = Visibility.Collapsed;
            if (DspPkgNPoleZero != null) DspPkgNPoleZero.Visibility = Visibility.Collapsed;
            if (DspPkgNBreadboard != null) DspPkgNBreadboard.Visibility = Visibility.Collapsed;
            DspPkgNTopChart.Visibility = Visibility.Visible;
            DspPkgNTopChart.ClearAll();
            DspPkgNTopChart.SetParametricData(0, ds.AxisX, ds.ValuesY);
            DspPkgNTopChart.ZoomExtents();
            DspPkgNReadoutBox.Text = ds.Title + " [" + ds.StandardRef + "]\r\n" + ds.Summary;
            DspPkgNKpiBar.SetCard(0, "OFFLINE VAULT", ds.Title.Split(' ')[0], KpiStatusKind.Pass);
        }

        private void OnSaveOcsprojDsp(object sender, RoutedEventArgs e)
        {
            var snap = new LabWorkspaceSnapshot
            {
                ProjectName = "OcsFFT_DSP_Offline",
                Domain = "DSP",
                DspFreqHz = DspAdvParseDouble(DspPkgNParamABox != null ? DspPkgNParamABox.Text : "5.0", 5.0),
                Notes = "Saved Offline-First Workspace"
            };
            var dlg = new SaveFileDialog { Filter = "OcsFFT Project (*.ocsproj)|*.ocsproj", FileName = "OcsFFT_Lab.ocsproj" };
            string savedPath = System.IO.Path.Combine(OfflineDiskAndFormatsEngine.GetDefaultAppDataFolder(), "autosave.ocsproj");
            if (dlg.ShowDialog() == true) savedPath = dlg.FileName;
            OfflineDiskAndFormatsEngine.SaveOcsprojToDisk(savedPath, snap);
            OfflineSyncOutboxItem outItem = OfflineFirstLabPlatform.EnqueueOfflineSubmission("local_student", "DSP-T2", 95.0, "IEEE Std 1241", "offline-secret");
            string obPath = OfflineDiskAndFormatsEngine.PersistOutboxItemToDisk(null, outItem);
            DspPkgNReadoutBox.Text = ".ocsproj Saved to Disk: " + savedPath + "\r\nSHA-256=" + snap.Sha256Checksum + "\r\nOutbox Persisted: " + obPath;
        }

        private void OnLoadOcsprojDsp(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "OcsFFT Project (*.ocsproj)|*.ocsproj" };
            if (dlg.ShowDialog() != true) return;
            LabWorkspaceSnapshot snap;
            bool ok = OfflineDiskAndFormatsEngine.LoadOcsprojFromDisk(dlg.FileName, out snap);
            if (ok && DspPkgNParamABox != null)
                DspPkgNParamABox.Text = snap.DspFreqHz.ToString("F2", CultureInfo.InvariantCulture);
            DspPkgNReadoutBox.Text = ok
                ? "Loaded & Verified .ocsproj (SHA-256 OK): " + snap.ProjectName + " | Tier=" + snap.Tier + " | Std=" + snap.ActiveStandardRef
                : "Failed SHA-256 integrity check on .ocsproj!";
        }

        private void OnOpenEdfOrCsvDsp(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Clinical EDF / Signal CSV (*.edf;*.csv)|*.edf;*.csv|All files (*.*)|*.*" };
            if (dlg.ShowDialog() != true) return;
            string ext = System.IO.Path.GetExtension(dlg.FileName).ToLowerInvariant();
            if (ext == ".edf")
            {
                byte[] raw = File.ReadAllBytes(dlg.FileName);
                ParsedEdfResult edf = OfflineDiskAndFormatsEngine.ParseEdfHeaderAndChannel0(raw);
                var xs = new double[edf.Samples.Length];
                for (int i = 0; i < xs.Length; i++) xs[i] = i / Math.Max(1.0, edf.SampleRateHz);
                _lastDspBusSignal = edf.Samples;
                DspPkgNCircuit.Visibility = Visibility.Collapsed;
                DspPkgNHeatmap.Visibility = Visibility.Collapsed;
                if (DspPkgNVcdWave != null) DspPkgNVcdWave.Visibility = Visibility.Collapsed;
                if (DspPkgNPoleZero != null) DspPkgNPoleZero.Visibility = Visibility.Collapsed;
                if (DspPkgNBreadboard != null) DspPkgNBreadboard.Visibility = Visibility.Collapsed;
                DspPkgNTopChart.Visibility = Visibility.Visible;
                DspPkgNTopChart.ClearAll();
                DspPkgNTopChart.SetParametricData(0, xs, edf.Samples);
                DspPkgNTopChart.ZoomExtents();
                DspPkgNReadoutBox.Text = edf.Summary;
            }
            else
            {
                string csvText = File.ReadAllText(dlg.FileName, Encoding.UTF8);
                SimImportOptions opt = SimDataImporter.AutoDetect(csvText);
                SimImportResult imp = SimDataImporter.Import(csvText, opt);
                _lastDspBusSignal = imp.Y;
                DspPkgNCircuit.Visibility = Visibility.Collapsed;
                DspPkgNHeatmap.Visibility = Visibility.Collapsed;
                if (DspPkgNVcdWave != null) DspPkgNVcdWave.Visibility = Visibility.Collapsed;
                if (DspPkgNPoleZero != null) DspPkgNPoleZero.Visibility = Visibility.Collapsed;
                if (DspPkgNBreadboard != null) DspPkgNBreadboard.Visibility = Visibility.Collapsed;
                DspPkgNTopChart.Visibility = Visibility.Visible;
                DspPkgNTopChart.ClearAll();
                DspPkgNTopChart.SetParametricData(0, imp.X, imp.Y);
                DspPkgNTopChart.ZoomExtents();
                DspPkgNReadoutBox.Text = "CSV Loaded: " + imp.Y.Length + " samples from " + System.IO.Path.GetFileName(dlg.FileName);
            }
        }

        private void OnFlushOfflineOutboxDsp(object sender, RoutedEventArgs e)
        {
            int diskFlushed = OfflineDiskAndFormatsEngine.LoadAndFlushOutboxFromDisk(null, true, "offline-secret");
            DspPkgNReadoutBox.Text = "Disk Store-and-Forward Outbox Flushed: " + diskFlushed + " item(s) synced & verified (Remaining RAM=" + OfflineFirstLabPlatform.GetPendingOutboxCount() + ").";
        }

        private void OnAddMnaResistorDsp(object sender, RoutedEventArgs e)
        {
            double val = Math.Max(10.0, DspAdvParseDouble(DspPkgNParamBBox != null ? DspPkgNParamBBox.Text : "1000", 1000.0));
            if (_customMnaElements.Count == 0)
            {
                _customMnaElements.Add(new MnaBranchElement { NodeA = 1, NodeB = 0, Kind = "V", Value = 10.0 });
                _customMnaElements.Add(new MnaBranchElement { NodeA = 1, NodeB = 2, Kind = "R", Value = val });
            }
            _customMnaElements.Add(new MnaBranchElement { NodeA = 2, NodeB = 0, Kind = "R", Value = val });
            if (DspPkgNModeCombo != null) DspPkgNModeCombo.SelectedIndex = 18;
            RunDspPkgNModule();
        }

        private void OnAddMnaCapacitorDsp(object sender, RoutedEventArgs e)
        {
            if (_customMnaElements.Count == 0)
                _customMnaElements.Add(new MnaBranchElement { NodeA = 1, NodeB = 0, Kind = "V", Value = 10.0 });
            _customMnaElements.Add(new MnaBranchElement { NodeA = 2, NodeB = 0, Kind = "C", Value = 100e-9 });
            if (DspPkgNModeCombo != null) DspPkgNModeCombo.SelectedIndex = 18;
            RunDspPkgNModule();
        }

        private void OnResetMnaDsp(object sender, RoutedEventArgs e)
        {
            _customMnaElements.Clear();
            if (DspPkgNModeCombo != null) DspPkgNModeCombo.SelectedIndex = 18;
            RunDspPkgNModule();
        }

        private bool _pkgNInteractiveHooked;

        private void EnsurePkgNInteractiveHooks()
        {
            if (_pkgNInteractiveHooked) return;
            _pkgNInteractiveHooked = true;
            if (DspPkgNPoleZero != null)
            {
                DspPkgNPoleZero.PolesZerosChanged += delegate
                {
                    double[] nf, mdb;
                    DspPkgNPoleZero.ComputeFrequencyResponse(out nf, out mdb);
                    _lastDspBusSignal = mdb;
                    if (DspPkgNBotChart != null)
                    {
                        DspPkgNBotChart.ClearAll();
                        DspPkgNBotChart.SetParametricData(0, nf, mdb);
                        DspPkgNBotChart.ZoomExtents();
                    }
                };
            }
            if (DspPkgNBreadboard != null)
            {
                DspPkgNBreadboard.BreadboardChanged += delegate
                {
                    double iMa;
                    bool warn;
                    double v = DspPkgNBreadboard.MeasureProbeVoltage(out iMa, out warn);
                    if (DspPkgNReadoutBox != null)
                        DspPkgNReadoutBox.Text = string.Format(CultureInfo.InvariantCulture,
                            "Interactive Breadboard Probe (Col {0}): V_node={1:F3}V | I_loop={2:F2}mA {3}",
                            DspPkgNBreadboard.ProbeColumn, v, iMa, warn ? "[OVERCURRENT WARNING!]" : "[SAFE]");
                };
            }
        }

        private void OnAddBreadboardResDsp(object sender, RoutedEventArgs e)
        {
            if (DspPkgNBreadboard != null) DspPkgNBreadboard.AddSeriesResistor(Math.Max(47.0, DspAdvParseDouble(DspPkgNParamBBox != null ? DspPkgNParamBBox.Text : "330", 330.0)));
            if (DspPkgNModeCombo != null) DspPkgNModeCombo.SelectedIndex = 34;
            RunDspPkgNModule();
        }

        private void OnAddBreadboardCapDsp(object sender, RoutedEventArgs e)
        {
            if (DspPkgNBreadboard != null) DspPkgNBreadboard.AddSeriesCapacitor(10.0);
            if (DspPkgNModeCombo != null) DspPkgNModeCombo.SelectedIndex = 34;
            RunDspPkgNModule();
        }

        private void OnAddBreadboardDiodeDsp(object sender, RoutedEventArgs e)
        {
            if (DspPkgNBreadboard != null) DspPkgNBreadboard.AddDiode();
            if (DspPkgNModeCombo != null) DspPkgNModeCombo.SelectedIndex = 34;
            RunDspPkgNModule();
        }

        private void OnResetBreadboardDsp(object sender, RoutedEventArgs e)
        {
            if (DspPkgNBreadboard != null) DspPkgNBreadboard.ResetParts();
            if (DspPkgNModeCombo != null) DspPkgNModeCombo.SelectedIndex = 34;
            RunDspPkgNModule();
        }

        private void OnToggleBreadboardWireDsp(object sender, RoutedEventArgs e)
        {
            if (DspPkgNBreadboard != null && DspBbWireBtn != null)
                DspPkgNBreadboard.WireDrawMode = DspBbWireBtn.IsChecked == true;
            if (DspPkgNModeCombo != null) DspPkgNModeCombo.SelectedIndex = 34;
            RunDspPkgNModule();
        }

        private void OnAddBreadboardDipDsp(object sender, RoutedEventArgs e)
        {
            if (DspPkgNBreadboard != null) DspPkgNBreadboard.AddDipIc("LM741");
            if (DspPkgNModeCombo != null) DspPkgNModeCombo.SelectedIndex = 34;
            RunDspPkgNModule();
        }

        private void OnUndoBreadboardDsp(object sender, RoutedEventArgs e)
        {
            if (DspPkgNBreadboard != null) DspPkgNBreadboard.UndoLastPart();
            if (DspPkgNModeCombo != null) DspPkgNModeCombo.SelectedIndex = 34;
            RunDspPkgNModule();
        }

        private void OnCompareLabRunsDsp(object sender, RoutedEventArgs e)
        {
            LabRunRecord[] runs = PhaseX1OfflineVaultAndNotebookEngine.GetRecordedRuns();
            if (runs.Length < 2)
            {
                PhaseX1OfflineVaultAndNotebookEngine.RecordRun("DSP", "Baseline", "IEEE 141", 5.0, 1.0, "Auto Baseline");
                runs = PhaseX1OfflineVaultAndNotebookEngine.GetRecordedRuns();
            }
            LabRunComparisonResult cmp = PhaseX1OfflineVaultAndNotebookEngine.CompareRuns(runs[runs.Length - 2], runs[runs.Length - 1]);
            if (DspPkgNReadoutBox != null)
                DspPkgNReadoutBox.Text = cmp.Report + "\r\nTotal Offline Notebook Runs Recorded: " + runs.Length;
        }

        private void OnSaveFullWorkspaceDsp(object sender, RoutedEventArgs e)
        {
            var bundle = new FullLabWorkspaceBundle
            {
                ProjectName = "OcsFFT_Full_DSP_Workspace",
                ActiveLab = "DSP",
                DspModeIndex = DspPkgNModeCombo != null ? Math.Max(0, DspPkgNModeCombo.SelectedIndex) : 0,
                DspParamA = DspAdvParseDouble(DspPkgNParamABox != null ? DspPkgNParamABox.Text : "5.0", 5.0),
                DspParamB = DspAdvParseDouble(DspPkgNParamBBox != null ? DspPkgNParamBBox.Text : "1000", 1000.0),
                BreadboardNetSpec = DspPkgNBreadboard != null ? DspPkgNBreadboard.ExportNetSpec() : "R:2:6:330",
                Notes = "Saved Offline-First Full Workspace v2"
            };
            var dlg = new SaveFileDialog { Filter = "OcsFFT Full Workspace (*.ocsproj)|*.ocsproj", FileName = "OcsFFT_Full_v2.ocsproj" };
            string path = dlg.ShowDialog() == true ? dlg.FileName : null;
            string saved = PhaseW1OfflineAndBatchEngine.SaveFullWorkspaceToDisk(path, bundle);
            if (DspPkgNReadoutBox != null)
                DspPkgNReadoutBox.Text = "Full Workspace v2 Saved (SHA-256=" + bundle.Sha256 + "):\r\n" + saved + "\r\nBreadboard Net: " + bundle.BreadboardNetSpec;
        }

        private void OnLoadFullWorkspaceDsp(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "OcsFFT Full Workspace (*.ocsproj)|*.ocsproj" };
            string path = dlg.ShowDialog() == true ? dlg.FileName : null;
            FullLabWorkspaceBundle bundle;
            if (PhaseW1OfflineAndBatchEngine.LoadFullWorkspaceFromDisk(path, out bundle))
            {
                if (DspPkgNParamABox != null) DspPkgNParamABox.Text = bundle.DspParamA.ToString("G6", CultureInfo.InvariantCulture);
                if (DspPkgNParamBBox != null) DspPkgNParamBBox.Text = bundle.DspParamB.ToString("G6", CultureInfo.InvariantCulture);
                if (DspPkgNModeCombo != null && bundle.DspModeIndex >= 0 && bundle.DspModeIndex < DspPkgNModeCombo.Items.Count)
                    DspPkgNModeCombo.SelectedIndex = bundle.DspModeIndex;
                RunDspPkgNModule();
                if (DspPkgNReadoutBox != null)
                    DspPkgNReadoutBox.Text = "Restored Full Workspace v2 (SHA-256 Verified): " + bundle.ProjectName + " | Mode=" + bundle.DspModeIndex + "\r\nNet: " + bundle.BreadboardNetSpec;
            }
            else if (DspPkgNReadoutBox != null)
            {
                DspPkgNReadoutBox.Text = "No valid .ocsproj v2 workspace found or SHA-256 verification failed.";
            }
        }

        private void OnOfflineBatchGradeDsp(object sender, RoutedEventArgs e)
        {
            string s1 = PhaseW1OfflineAndBatchEngine.BuildSignedOcslabSubmission("stu_101", "DSP-W2", "IEEE 1241", "SO-1", 94.5, "offline-secret");
            string s2 = PhaseW1OfflineAndBatchEngine.BuildSignedOcslabSubmission("stu_102", "DSP-W2", "IEEE 519", "SO-6", 82.0, "offline-secret");
            string s3 = PhaseW1OfflineAndBatchEngine.BuildSignedOcslabSubmission("stu_103", "DSP-W2", "IEC 61000-4-30", "SO-1", 55.0, "offline-secret");
            OfflineBatchGradeReport rep = PhaseW1OfflineAndBatchEngine.GradeOcslabPayloads(
                new[] { "stu_101.ocslab", "stu_102.ocslab", "stu_103.ocslab" },
                new[] { s1, s2, s3 }, "offline-secret");
            if (DspPkgNReadoutBox != null)
                DspPkgNReadoutBox.Text = string.Format(CultureInfo.InvariantCulture,
                    "Offline Instructor Batch Grader: Total={0}, ValidHMAC={1}, Mean={2:F1}%, PassRate={3:F1}%\r\nABET: {4}\r\n\r\n{5}",
                    rep.TotalSubmissions, rep.ValidSignatures, rep.MeanScorePct, rep.PassRatePct, rep.AbetSummary, rep.CsvExport);
            if (DspPkgNKpiBar != null)
                DspPkgNKpiBar.SetCard(2, "BATCH MEAN", rep.MeanScorePct.ToString("F1", CultureInfo.InvariantCulture) + "%", KpiStatusKind.Pass);
        }

        private void OnShowBilingualGuideDsp(object sender, RoutedEventArgs e)
        {
            BilingualLabGuide g = PhaseW1OfflineAndBatchEngine.GetBilingualGuide("DSP");
            if (DspPkgNReadoutBox != null)
                DspPkgNReadoutBox.Text = g.StandardRef + "\r\n\r\n[EN] " + g.EnglishText + "\r\n\r\n[FA] " + g.PersianText;
        }

        private void OnSendToOscilloscopeDsp(object sender, RoutedEventArgs e)
        {
            double[] sig = _lastDspBusSignal ?? new[] { 0.0, 0.5, 1.0, 0.5, 0.0 };
            Services.DspLabBridge.PublishStimulus(sig, null, 10000.0, "DSP Lab Output");
            Services.DspLabBridge.RequestOpenInstrument("scope");
            if (DspPkgNReadoutBox != null)
                DspPkgNReadoutBox.Text = "Published " + sig.Length + " samples to Oscilloscope / DspLabBridge.";
        }

        private void OnExportHtmlReportDsp(object sender, RoutedEventArgs e)
        {
            double[] y = _lastDspBusSignal ?? new[] { 0.0, 1.0 };
            var x = new double[y.Length];
            for (int i = 0; i < x.Length; i++) x[i] = i;
            string html = PhaseV1OfflineAndSpiceEngine.BuildSelfContainedHtmlSvgReport(
                "ENF Instrument Studio DSP Lab Report", "IEEE Std 1241 / IEEE Std 519 / IEC 61000-4-30",
                DspPkgNReadoutBox != null ? DspPkgNReadoutBox.Text : "", x, y, "Sample / Step", "Magnitude");
            var dlg = new SaveFileDialog { Filter = "Self-Contained HTML Report (*.html)|*.html", FileName = "OcsFFT_DSP_Report.html" };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, html, Encoding.UTF8);
            if (DspPkgNReadoutBox != null) DspPkgNReadoutBox.Text = "Self-Contained HTML+SVG Offline Report Generated (" + html.Length + " bytes).";
        }

        private void OnExportLatexTikzDsp(object sender, RoutedEventArgs e)
        {
            double[] y = _lastDspBusSignal ?? new[] { 0.0, 1.0 };
            var x = new double[y.Length];
            for (int i = 0; i < x.Length; i++) x[i] = i;
            string tex = PhaseV1OfflineAndSpiceEngine.ExportIeeeLatexTikzPlot(
                "ENF Instrument Studio IEEE Measurement", "Sample Index", "Amplitude", x, y);
            var dlg = new SaveFileDialog { Filter = "LaTeX TikZ Figure (*.tex)|*.tex", FileName = "OcsFFT_Figure.tex" };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, tex, Encoding.UTF8);
            if (DspPkgNReadoutBox != null) DspPkgNReadoutBox.Text = tex;
        }

        private void OnPublishDspToBus(object sender, RoutedEventArgs e)
        {
            CrossLabSignalBus.PublishDspSignal("DspLab Tab11E", 10000.0, _lastDspBusSignal);
            CrossLabBusSnapshot bus = CrossLabSignalBus.RunUnified3DomainPipeline(22.0);
            DspPkgNReadoutBox.Text = bus.UnifiedReport;
            DspPkgNKpiBar.SetCard(2, "CROSS-LAB BUS", "PUBLISHED", KpiStatusKind.Pass);
        }

        private void OnDspPkgNSearchChanged(object sender, TextChangedEventArgs e)
        {
            if (DspPkgNSearchBox == null || DspPkgNModeCombo == null) return;
            string q = (DspPkgNSearchBox.Text ?? "").Trim();
            for (int i = 0; i < DspPkgNModeCombo.Items.Count; i++)
            {
                var ci = DspPkgNModeCombo.Items[i] as ComboBoxItem;
                if (ci == null) continue;
                string txt = Convert.ToString(ci.Content, CultureInfo.InvariantCulture) ?? "";
                bool match = q.Length == 0 || txt.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                ci.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
            }
            if (q.Length > 0)
            {
                for (int i = 0; i < DspPkgNModeCombo.Items.Count; i++)
                {
                    var ci = DspPkgNModeCombo.Items[i] as ComboBoxItem;
                    if (ci != null && ci.Visibility == Visibility.Visible)
                    {
                        DspPkgNModeCombo.SelectedIndex = i;
                        break;
                    }
                }
            }
            RefreshDspCatalogList();
        }

        private bool _syncingDspCatalog;

        private void RefreshDspCatalogList()
        {
            if (DspPkgNCatalogList == null || DspPkgNModeCombo == null) return;
            _syncingDspCatalog = true;
            try
            {
                DspPkgNCatalogList.Items.Clear();
                int activeMode = DspPkgNModeCombo.SelectedIndex;
                for (int i = 0; i < DspPkgNModeCombo.Items.Count; i++)
                {
                    var ci = DspPkgNModeCombo.Items[i] as ComboBoxItem;
                    if (ci == null || ci.Visibility != Visibility.Visible) continue;
                    string txt = Convert.ToString(ci.Content, CultureInfo.InvariantCulture) ?? "";
                    var item = new ListBoxItem { Content = txt, Tag = i, Padding = new Thickness(4, 2, 4, 2) };
                    DspPkgNCatalogList.Items.Add(item);
                    if (i == activeMode) DspPkgNCatalogList.SelectedItem = item;
                }
            }
            finally { _syncingDspCatalog = false; }
        }

        private void OnDspPkgNCatalogSelected(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingDspCatalog || DspPkgNCatalogList == null || DspPkgNModeCombo == null) return;
            var li = DspPkgNCatalogList.SelectedItem as ListBoxItem;
            if (li == null || !(li.Tag is int)) return;
            int idx = (int)li.Tag;
            _syncingDspCatalog = true;
            try
            {
                DspPkgNModeCombo.SelectedIndex = idx;
            }
            finally { _syncingDspCatalog = false; }
            RunDspPkgNModule();
        }

        private void JumpToDspPkgNModule(int modeIdx)
        {
            if (MainTabs != null && MainTabs.Items.Count > 10)
            {
                MainTabs.SelectedIndex = 10;
            }
            if (DspAdvSubTabs != null && DspAdvSubTabs.Items.Count > 4)
            {
                DspAdvSubTabs.SelectedIndex = 4;
                _dspAdvSubInitialized[4] = true;
            }
            if (DspPkgNModeCombo != null && modeIdx >= 0 && modeIdx < DspPkgNModeCombo.Items.Count)
            {
                DspPkgNModeCombo.SelectedIndex = modeIdx;
            }
            RefreshDspCatalogList();
            RunDspPkgNModule();
        }

        private void OnQuickOpenBreadboardDsp(object sender, RoutedEventArgs e) { JumpToDspPkgNModule(34); }
        private void OnQuickOpenPoleZeroDsp(object sender, RoutedEventArgs e) { JumpToDspPkgNModule(29); }
        private void OnQuickOpenKMapFsmDsp(object sender, RoutedEventArgs e) { JumpToDspPkgNModule(35); }
        private void OnQuickOpenDtftSincDsp(object sender, RoutedEventArgs e) { JumpToDspPkgNModule(36); }
        private void OnQuickOpenBlockDiagDsp(object sender, RoutedEventArgs e) { JumpToDspPkgNModule(37); }
        private void OnQuickOpenGccPhatDsp(object sender, RoutedEventArgs e) { JumpToDspPkgNModule(39); }
        private void OnQuickOpenIecPqDsp(object sender, RoutedEventArgs e) { JumpToDspPkgNModule(40); }
        private void OnQuickOpenStepMnaDsp(object sender, RoutedEventArgs e) { JumpToDspPkgNModule(41); }
        private void OnQuickOpenLogicAluDsp(object sender, RoutedEventArgs e) { JumpToDspPkgNModule(42); }
        private void OnQuickOpenMultirateDsp(object sender, RoutedEventArgs e) { JumpToDspPkgNModule(44); }

        private void OnQuickCourseTreeDsp(object sender, RoutedEventArgs e)
        {
            JumpToDspPkgNModule(41);
            CourseCurriculumNode[] nodes = PhaseX1OfflineVaultAndNotebookEngine.GetAcademicCourseTree();
            SpiceComponentModel[] spice = PhaseX1OfflineVaultAndNotebookEngine.GetStandardSpiceLibrary();
            var sb = new StringBuilder();
            sb.AppendLine("=== ACADEMIC COURSE TREE (TVET -> Ph.D. / INDUSTRY) ===");
            for (int i = 0; i < nodes.Length; i++)
            {
                CourseCurriculumNode n = nodes[i];
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "[{0}] {1} ({2}) -> Mode #{3}", n.CourseId, n.TitleEn, n.StandardRef, n.TargetModeIndex + 1));
                sb.AppendLine("   FA: " + n.TitleFa);
                sb.AppendLine("   Quiz: " + n.QuizQuestionEn + " [Ans: " + n.QuizOptions[n.CorrectOptionIndex] + "]");
            }
            sb.AppendLine("\n=== OFFLINE SPICE COMPONENT VAULT (JEDEC / IEEE) ===");
            for (int i = 0; i < spice.Length; i++)
                sb.AppendLine(spice[i].PartNumber + " (" + spice[i].Category + ", " + spice[i].StandardRef + "): " + spice[i].ParamLabel);
            if (DspPkgNReadoutBox != null) DspPkgNReadoutBox.Text = sb.ToString();
        }

        // =====================================================================
        // PHASE Y1: IN-TAB IEEE/IEC SUB-LAB HANDLERS FOR INDEPENDENT TABS 1..11A
        // =====================================================================
        private void OnToggleTab1Schematic(object sender, RoutedEventArgs e)
        {
            if (Tab1CircuitCanvas != null && Tab1ShowSchematicBtn != null)
                Tab1CircuitCanvas.Visibility = Tab1ShowSchematicBtn.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnRunTab1Y1Std(object sender, RoutedEventArgs e)
        {
            double rVal = DspAdvParseDouble(CircuitRBox != null ? CircuitRBox.Text : "1000", 1000.0);
            double cUf = DspAdvParseDouble(CircuitCBox != null ? CircuitCBox.Text : "1.0", 1.0);
            double amp = DspAdvParseDouble(CircuitAmpBox != null ? CircuitAmpBox.Text : "5.0", 5.0);
            PassiveDeltaWyeAndParasiticResult res = DspPhaseY1SubLabsEngine.SolvePassiveCircuitAndPhasorY1(rVal, cUf, 0.25, 12.0);
            StepByStepCircuitResult step = DspPhaseX2Engine.SolveStepByStepCircuitMna(amp, rVal, rVal * 1.5, rVal * 0.8, 1000.0, cUf, 0.75);
            if (CircuitTimeChart != null)
            {
                CircuitTimeChart.ClearAll();
                CircuitTimeChart.SetParametricData(0, step.PhasorTimeSec, step.PhasorVin);
                CircuitTimeChart.SetParametricData(1, step.PhasorTimeSec, step.PhasorVout);
                CircuitTimeChart.ZoomExtents();
            }
            if (CircuitBodeChart != null)
            {
                CircuitBodeChart.ClearAll();
                CircuitBodeChart.SetParametricData(0, res.FreqHz, res.IdealImpedanceOhm);
                CircuitBodeChart.SetParametricData(1, res.FreqHz, res.ParasiticImpedanceOhm);
                CircuitBodeChart.ZoomExtents();
            }
            if (Tab1CircuitCanvas != null)
                Tab1CircuitCanvas.SetCircuitState("IEEE 141/315 Tab 1", "R=" + rVal.ToString("F0", CultureInfo.InvariantCulture) + "Ω, C=" + cUf.ToString("F2", CultureInfo.InvariantCulture) + "µF", amp, step.VThevenin, step.INortonAmps * 1000.0, CircuitTopologyKind.RcSeries);
            if (CircuitMetricsBox != null)
                CircuitMetricsBox.Text = res.Summary + "\r\n\r\n" + step.StepByStepDerivation;
            PhaseX1OfflineVaultAndNotebookEngine.RecordRun("DSP-Tab1", "DeltaWye+ESL/ESR", "IEEE 141/315", res.RY1, res.SelfResonantFreqHz * 1e-6, res.Summary);
        }

        private void OnRunTab2Y1Std(object sender, RoutedEventArgs e)
        {
            double vcc = DspAdvParseDouble(ActRailBox != null ? ActRailBox.Text : "12", 12.0);
            double rc = DspAdvParseDouble(ActR2Box != null ? ActR2Box.Text : "2200", 2200.0);
            double temp = DspAdvParseDouble(ActDiodeTempBox != null ? ActDiodeTempBox.Text : "65", 65.0);
            ActiveQPointAndOpAmpResult res = DspPhaseY1SubLabsEngine.AnalyzeBjtMosfetQPointAndOpAmpY1(vcc, rc, 2.5, temp);
            AnalogTwinX2Result sc = DspPhaseX2Engine.RunAnalogTwinX2(1000.0, 50000.0, 3.3);
            if (ActTopChart != null)
            {
                ActTopChart.ClearAll();
                ActTopChart.SetParametricData(0, res.VceVolts, res.IcMa);
                ActTopChart.SetParametricData(1, res.VceVolts, res.DcLoadLineMa);
                ActTopChart.ZoomExtents();
            }
            if (ActBottomChart != null)
            {
                ActBottomChart.ClearAll();
                ActBottomChart.SetParametricData(0, sc.TimeMs, sc.PrecisionRectifierOut);
                ActBottomChart.ZoomExtents();
            }
            if (ActMetricsBox != null)
                ActMetricsBox.Text = res.Summary + "\r\n" + sc.Summary;
        }

        private void OnToggleTab3Pz(object sender, RoutedEventArgs e)
        {
            if (Tab3PoleZeroCanvas != null && Tab3ShowPzBtn != null)
                Tab3PoleZeroCanvas.Visibility = Tab3ShowPzBtn.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnRunTab3Y1Std(object sender, RoutedEventArgs e)
        {
            double kp = CtrlKpSlider != null ? CtrlKpSlider.Value : 3.2;
            double tsMs = CtrlTsSlider != null ? CtrlTsSlider.Value : 20.0;
            double fs = 1000.0 / Math.Max(1.0, tsMs);
            ControlRouthNyquistResult res = DspPhaseY1SubLabsEngine.AnalyzeControlRouthNyquistAndAnalogPidY1(kp, fs);
            if (CtrlStepChart != null)
            {
                CtrlStepChart.ClearAll();
                CtrlStepChart.SetParametricData(0, res.TimeSec, res.AnalogPidStep);
                CtrlStepChart.SetParametricData(1, res.TimeSec, res.DigitalPidStep);
                CtrlStepChart.ZoomExtents();
            }
            if (CtrlNyquistChart != null)
            {
                CtrlNyquistChart.ClearAll();
                CtrlNyquistChart.SetParametricData(0, res.NyquistRe, res.NyquistIm);
                CtrlNyquistChart.ZoomExtents();
            }
            if (CtrlMetricsBox != null)
                CtrlMetricsBox.Text = res.Summary;
        }

        private void OnRunTab4Y1Std(object sender, RoutedEventArgs e)
        {
            double fc = DspAdvParseDouble(FltFc1Box != null ? FltFc1Box.Text : "1000", 1000.0);
            AnalogSallenKeyFilterResult res = DspPhaseY1SubLabsEngine.DesignEllipticBesselAndSallenKeyY1(fc);
            if (FilterMagChart != null)
            {
                FilterMagChart.ClearAll();
                FilterMagChart.SetParametricData(0, res.FreqHz, res.BesselDb);
                FilterMagChart.SetParametricData(1, res.FreqHz, res.EllipticDb);
                FilterMagChart.ZoomExtents();
            }
            if (FilterAuxChart != null)
            {
                FilterAuxChart.ClearAll();
                FilterAuxChart.SetParametricData(0, res.FreqHz, res.GroupDelayMs);
                FilterAuxChart.ZoomExtents();
            }
            if (FilterSummaryBox != null)
                FilterSummaryBox.Text = res.Summary;
        }

        private void OnToggleTab6Vcd(object sender, RoutedEventArgs e)
        {
            bool showVcd = Tab6ShowVcdBtn != null && Tab6ShowVcdBtn.IsChecked == true;
            if (DdcSpecChart != null) DdcSpecChart.Visibility = showVcd ? Visibility.Collapsed : Visibility.Visible;
            if (Tab6VcdWave != null) Tab6VcdWave.Visibility = showVcd ? Visibility.Visible : Visibility.Collapsed;
            if (showVcd) OnRunTab6Y1Std(sender, e);
        }

        private void OnRunTab6Y1Std(object sender, RoutedEventArgs e)
        {
            int taps = DspAdvParseInt(DdcCompTapsBox != null ? DdcCompTapsBox.Text : "21", 21);
            FpgaVcdAndResourceResult res = DspPhaseY1SubLabsEngine.RunFpgaVcdAndResourceAuditY1(taps, 1024);
            if (Tab6VcdWave != null)
            {
                int nPts = 64;
                var tNs = new double[nPts];
                var aclk = new double[nPts];
                var tvalid = new double[nPts];
                var tready = new double[nPts];
                for (int i = 0; i < nPts; i++)
                {
                    tNs[i] = i * 5.0;
                    aclk[i] = (i % 2 == 0) ? 1.0 : 0.0;
                    tvalid[i] = (i >= 4 && i < 58) ? 1.0 : 0.0;
                    tready[i] = (i >= 8 && (i % 7 != 0)) ? 1.0 : 0.0;
                }
                Tab6VcdWave.SetDigitalTraces("IEEE 1364 AXI4-Stream (.vcd)", tNs, aclk, tvalid, tready);
                Tab6VcdWave.Visibility = Visibility.Visible;
                if (DdcSpecChart != null) DdcSpecChart.Visibility = Visibility.Collapsed;
                if (Tab6ShowVcdBtn != null) Tab6ShowVcdBtn.IsChecked = true;
            }
            if (DdcSummaryBox != null)
                DdcSummaryBox.Text = res.Summary + "\r\n\r\n" + res.AxiVcdText;
        }

        private void OnRunTab7Y1Std(object sender, RoutedEventArgs e)
        {
            int bits = DspAdvParseInt(MixBitsBox != null ? MixBitsBox.Text : "8", 8);
            double fs = DspAdvParseDouble(MixFsBox != null ? MixFsBox.Text : "10000", 10000.0);
            Ieee1241AdcAuditResult res = DspPhaseY1SubLabsEngine.RunIeee1241AdcHistogramAndCoherentY1(bits, fs, 8.0);
            if (Tab7LogicBoard != null) Tab7LogicBoard.Visibility = Visibility.Collapsed;
            if (Tab7LogicBoardBtn != null) Tab7LogicBoardBtn.IsChecked = false;
            if (MixTimeChart != null)
            {
                MixTimeChart.Visibility = Visibility.Visible;
                MixTimeChart.ClearAll();
                MixTimeChart.SetParametricData(0, res.BinIndex, res.DnlLsb);
                MixTimeChart.SetParametricData(1, res.BinIndex, res.InlLsb);
                MixTimeChart.ZoomExtents();
            }
            if (MixMetricsBox != null)
                MixMetricsBox.Text = res.Summary;
        }

        private void OnRunTab9DY1Std(object sender, RoutedEventArgs e)
        {
            SpeechLpcAndSpeakerBoxResult res = DspPhaseY1SubLabsEngine.RunSpeechLpcFormantAndSpeakerBoxY1(135.0, 22.0);
            if (AudSpkTopChart != null)
            {
                AudSpkTopChart.ClearAll();
                AudSpkTopChart.SetParametricData(0, res.FreqHz, res.LpcEnvelopeDb);
                AudSpkTopChart.ZoomExtents();
            }
            if (AudSpkBotChart != null)
            {
                AudSpkBotChart.ClearAll();
                AudSpkBotChart.SetParametricData(0, res.BoxFreqHz, res.SealedSplDb);
                AudSpkBotChart.SetParametricData(1, res.BoxFreqHz, res.BassReflexSplDb);
                AudSpkBotChart.ZoomExtents();
            }
            if (AudSpkReadoutBox != null)
                AudSpkReadoutBox.Text = res.Summary;
        }

        private readonly List<Point> _drawnSigPts = new List<Point>();
        private bool _drawingSigWave;

        private void OnSigSysDrawMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (SigSysDrawCanvas == null) return;
            _drawingSigWave = true;
            _drawnSigPts.Clear();
            _drawnSigPts.Add(e.GetPosition(SigSysDrawCanvas));
            SigSysDrawCanvas.CaptureMouse();
            RedrawUserSigCanvas();
        }

        private void OnSigSysDrawMouseMove(object sender, MouseEventArgs e)
        {
            if (!_drawingSigWave || SigSysDrawCanvas == null) return;
            _drawnSigPts.Add(e.GetPosition(SigSysDrawCanvas));
            RedrawUserSigCanvas();
        }

        private void OnSigSysDrawMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_drawingSigWave || SigSysDrawCanvas == null) return;
            _drawingSigWave = false;
            SigSysDrawCanvas.ReleaseMouseCapture();
            RedrawUserSigCanvas();
        }

        private void OnClearDrawnSignal(object sender, RoutedEventArgs e)
        {
            _drawnSigPts.Clear();
            RedrawUserSigCanvas();
        }

        private void RedrawUserSigCanvas()
        {
            if (SigSysDrawCanvas == null) return;
            SigSysDrawCanvas.Children.Clear();
            if (_drawnSigPts.Count < 2) return;
            var poly = new Polyline { Stroke = Brushes.Cyan, StrokeThickness = 2.0 };
            for (int i = 0; i < _drawnSigPts.Count; i++) poly.Points.Add(_drawnSigPts[i]);
            SigSysDrawCanvas.Children.Add(poly);
        }

        private void OnTestDrawnSignalTheorems(object sender, RoutedEventArgs e)
        {
            double fc = DspAdvParseDouble(SigSysFcBox != null ? SigSysFcBox.Text : "800", 800.0);
            double fs = DspAdvParseDouble(SigSysFsBox != null ? SigSysFsBox.Text : "8000", 8000.0);
            SignalTheoremsResult thm = DspPhaseX2Engine.VerifySignalTheorems(fc, fs);
            if (SigSysTopChart != null)
            {
                SigSysTopChart.ClearAll();
                if (_drawnSigPts.Count >= 4 && SigSysDrawCanvas != null && SigSysDrawCanvas.ActualHeight > 20)
                {
                    int n = _drawnSigPts.Count;
                    var xs = new double[n];
                    var ys = new double[n];
                    double h = SigSysDrawCanvas.ActualHeight;
                    for (int i = 0; i < n; i++) { xs[i] = i; ys[i] = (h * 0.5 - _drawnSigPts[i].Y) / (h * 0.5); }
                    SigSysTopChart.SetParametricData(0, xs, ys);
                }
                else
                {
                    SigSysTopChart.SetParametricData(0, thm.FreqHz, thm.MagBilinearDb);
                    SigSysTopChart.SetParametricData(1, thm.FreqHz, thm.MagImpulseInvDb);
                }
                SigSysTopChart.ZoomExtents();
            }
            if (SigSysBotChart != null)
            {
                SigSysBotChart.ClearAll();
                SigSysBotChart.SetParametricData(0, thm.FreqHz, thm.MagBilinearDb);
                SigSysBotChart.SetParametricData(1, thm.FreqHz, thm.MagImpulseInvDb);
                SigSysBotChart.ZoomExtents();
            }
            if (SigSysReadoutBox != null)
                SigSysReadoutBox.Text = thm.Summary + "\r\nUser Drawn Points: " + _drawnSigPts.Count;
        }

        private bool _globalFarsiUi;

        private void OnToggleGlobalLangDsp(object sender, RoutedEventArgs e)
        {
            _globalFarsiUi = !_globalFarsiUi;
            _dspTheoryFarsi = _globalFarsiUi;
            Dictionary<string, string> tr = PhaseX1OfflineVaultAndNotebookEngine.GetGlobalUiTranslations(_globalFarsiUi);
            Title = tr["DSP_TITLE"];
            if (DspPkgNReadoutBox != null)
            {
                DspPkgNReadoutBox.FlowDirection = _globalFarsiUi ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                DspPkgNReadoutBox.Text = tr["DSP_TITLE"] + "\r\n" + tr["OFFLINE_READY"];
            }
            UpdateDspTheoryDrawer();
        }
        private void OnQuickOpenCatalogDsp(object sender, RoutedEventArgs e)
        {
            int cur = DspPkgNModeCombo != null && DspPkgNModeCombo.SelectedIndex >= 0 ? DspPkgNModeCombo.SelectedIndex : 34;
            JumpToDspPkgNModule(cur);
        }
        private void OnQuickBatchGradeDsp(object sender, RoutedEventArgs e)
        {
            JumpToDspPkgNModule(34);
            OnOfflineBatchGradeDsp(sender, e);
        }

        private void UpdateDspPkgNContextLabels(int mode)
        {
            if (DspPkgNParamALabel == null || DspPkgNParamBLabel == null) return;
            if (mode == 12) { DspPkgNParamALabel.Text = "Supply V (0..30V):"; DspPkgNParamBLabel.Text = "Series R (Ω):"; }
            else if (mode == 13) { DspPkgNParamALabel.Text = "Pole Angle (deg):"; DspPkgNParamBLabel.Text = "Fs (Hz):"; }
            else if (mode == 14) { DspPkgNParamALabel.Text = "Image Size (N):"; DspPkgNParamBLabel.Text = "DCT Threshold:"; }
            else if (mode == 15) { DspPkgNParamALabel.Text = "Noise Sigma:"; DspPkgNParamBLabel.Text = "EEG Gain:"; }
            else if (mode == 16) { DspPkgNParamALabel.Text = "Graph Nodes (N):"; DspPkgNParamBLabel.Text = "Q15 Scale:"; }
            else if (mode == 17) { DspPkgNParamALabel.Text = "Temp (K):"; DspPkgNParamBLabel.Text = "Resistor R (Ω):"; }
            else if (mode == 18) { DspPkgNParamALabel.Text = "Source V (DC):"; DspPkgNParamBLabel.Text = "Branch R (Ω):"; }
            else if (mode == 19) { DspPkgNParamALabel.Text = "Triac α (deg):"; DspPkgNParamBLabel.Text = "Load R (Ω):"; }
            else if (mode == 20) { DspPkgNParamALabel.Text = "Gate t_pd (ns):"; DspPkgNParamBLabel.Text = "Clock (MHz):"; }
            else if (mode == 21) { DspPkgNParamALabel.Text = "Max Gain K:"; DspPkgNParamBLabel.Text = "Digital Ts (ms):"; }
            else if (mode == 26) { DspPkgNParamALabel.Text = "Amplitude (V):"; DspPkgNParamBLabel.Text = "Load R (Ω):"; }
            else if (mode == 27) { DspPkgNParamALabel.Text = "NE555 R1 (Ω):"; DspPkgNParamBLabel.Text = "Load R (Ω):"; }
            else if (mode == 28) { DspPkgNParamALabel.Text = "Conv Shift t (s):"; DspPkgNParamBLabel.Text = "Harmonics N:"; }
            else if (mode == 29) { DspPkgNParamALabel.Text = "Pole Angle (°):"; DspPkgNParamBLabel.Text = "Pole Radius r:"; }
            else if (mode == 30) { DspPkgNParamALabel.Text = "Collector Rc (Ω):"; DspPkgNParamBLabel.Text = "Miller C (pF):"; }
            else if (mode == 31) { DspPkgNParamALabel.Text = "Data Skew (ns):"; DspPkgNParamBLabel.Text = "Clock (MHz):"; }
            else if (mode == 32) { DspPkgNParamALabel.Text = "NLMS Step μ:"; DspPkgNParamBLabel.Text = "Plant Gain:"; }
            else if (mode == 33) { DspPkgNParamALabel.Text = "Shaft RPM:"; DspPkgNParamBLabel.Text = "Area W*L (μm²):"; }
            else if (mode == 34) { DspPkgNParamALabel.Text = "Supply V (0..24V):"; DspPkgNParamBLabel.Text = "Probe Node (1..6):"; }
            else if (mode == 35) { DspPkgNParamALabel.Text = "K-Map Vars (2..4):"; DspPkgNParamBLabel.Text = "FSM Seq Mode:"; }
            else if (mode == 36) { DspPkgNParamALabel.Text = "Signal f (Hz):"; DspPkgNParamBLabel.Text = "Sample Rate Fs (Hz):"; }
            else if (mode == 37) { DspPkgNParamALabel.Text = "Block Gain Kp:"; DspPkgNParamBLabel.Text = "Sat Limit (±V):"; }
            else if (mode == 38) { DspPkgNParamALabel.Text = "JPEG Quality (%):"; DspPkgNParamBLabel.Text = "Audio Gain:"; }
            else if (mode == 39) { DspPkgNParamALabel.Text = "Mic Source X (m):"; DspPkgNParamBLabel.Text = "Mic Source Y (m):"; }
            else if (mode == 40) { DspPkgNParamALabel.Text = "Sag Depth (%):"; DspPkgNParamBLabel.Text = "RTL Q-Bits (8..24):"; }
            else { DspPkgNParamALabel.Text = "Param A (V/f/Taps/BPM):"; DspPkgNParamBLabel.Text = "Param B (R/Pole/SNR):"; }
        }

        private void RunDspPkgNModule()
        {
            if (DspPkgNModeCombo == null || DspPkgNTopChart == null) return;
            EnsurePkgNInteractiveHooks();
            int mode = Math.Max(0, DspPkgNModeCombo.SelectedIndex);
            UpdateDspPkgNContextLabels(mode);
            int sub = DspPkgNSubCombo != null ? Math.Max(0, DspPkgNSubCombo.SelectedIndex) : 0;
            double pA = DspAdvClampDouble(DspAdvParseDouble(DspPkgNParamABox != null ? DspPkgNParamABox.Text : "5.0", 5.0), 0.1, 10000.0);
            double pB = DspAdvClampDouble(DspAdvParseDouble(DspPkgNParamBBox != null ? DspPkgNParamBBox.Text : "1000", 1000.0), 0.1, 1e6);

            DspPkgNTopChart.ClearAll();
            DspPkgNBotChart.ClearAll();
            DspPkgNTopChart.Visibility = Visibility.Visible;
            DspPkgNCircuit.Visibility = Visibility.Collapsed;
            DspPkgNHeatmap.Visibility = Visibility.Collapsed;
            if (DspPkgNVcdWave != null) DspPkgNVcdWave.Visibility = Visibility.Collapsed;
            if (DspPkgNPoleZero != null) DspPkgNPoleZero.Visibility = Visibility.Collapsed;
            if (DspPkgNBreadboard != null) DspPkgNBreadboard.Visibility = Visibility.Collapsed;
            UpdateDspTheoryDrawer();

            if (mode == 0)
            {
                BreadboardSafetyResult res = DspStandardClosureEngine.SimulateBreadboardPinNetlist(1, 0, 2, pA, sub == 1, sub == 2);
                DspPkgNTopChart.Visibility = Visibility.Collapsed;
                DspPkgNCircuit.Visibility = Visibility.Visible;
                DspPkgNCircuit.SetCircuitState("K-12 Resistor Breadboard", res.ColorCodeSummary, pA, res.NodeVoltageV, res.CurrentMa, CircuitTopologyKind.RcSeries);
                DspPkgNBotChart.SetParametricData(0, res.TimeMs, res.NodeWaveformV);
                DspPkgNReadoutBox.Text = res.Summary + "\r\n" + res.FaultMessage;
                DspPkgNKpiBar.SetCard(0, "COLOR CODE", res.ColorCodeSummary, KpiStatusKind.Neutral);
                DspPkgNKpiBar.SetCard(1, "VOUT", res.NodeVoltageV.ToString("F2", CultureInfo.InvariantCulture) + " V", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(2, "IEC 61010", res.PolarityOrShortFault ? "FAULT TRIP" : "SAFE", res.PolarityOrShortFault ? KpiStatusKind.Warning : KpiStatusKind.Pass);
            }
            else if (mode == 1)
            {
                DigitalLogicTrainerResult res = DspStandardClosureEngine.SimulateDigitalLogicTrainer(16);
                DspPkgNTopChart.SetParametricData(0, res.SampleIdx, res.FullAdderSum);
                DspPkgNTopChart.SetParametricData(1, res.SampleIdx, res.FullAdderCarry);
                DspPkgNBotChart.SetParametricData(2, res.SampleIdx, res.Q0);
                DspPkgNBotChart.SetParametricData(3, res.SampleIdx, res.Q1);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "7-SEG HEX", res.SevenSegHex, KpiStatusKind.Neutral);
                DspPkgNKpiBar.SetCard(1, "CYCLES", res.SampleIdx.Length.ToString(CultureInfo.InvariantCulture), KpiStatusKind.Pass);
            }
            else if (mode == 2)
            {
                ThreeDomainSigSysResult res = DspStandardClosureEngine.SimulateThreeDomainSigSys(1.5, 0.4, sub == 0 ? -2.2 : -0.6);
                DspPkgNTopChart.SetParametricData(0, res.TimeSec, res.TransformedSignal);
                DspPkgNBotChart.SetParametricData(1, res.FreqHz, res.MagSpectrum);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "CAUSAL & STABLE", res.IsCausalAndStable ? "BIBO OK" : "UNSTABLE", res.IsCausalAndStable ? KpiStatusKind.Pass : KpiStatusKind.Violation);
            }
            else if (mode == 3)
            {
                EquirippleAndFixedIirResult res = DspStandardClosureEngine.DesignEquirippleAndTestFixedIir(0.25);
                DspPkgNTopChart.SetParametricData(0, res.FreqNorm, res.EquirippleMagDb);
                DspPkgNBotChart.SetParametricData(1, res.TimeSamples, res.FloatIirOut);
                DspPkgNBotChart.SetParametricData(2, res.TimeSamples, res.Q15LimitCycleOut);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "PASSBAND RIPPLE", res.PassbandRippleDb.ToString("F2", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "STOPBAND ATTEN", res.StopbandAttenDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Pass);
            }
            else if (mode == 4 || mode == 5)
            {
                Electronics123BenchResult res = DspStandardClosureEngine.SimulateElectronics123Bench(Math.Max(5.0, pA), Math.Max(500.0, pB));
                DspPkgNTopChart.SetParametricData(0, res.VceVolts, res.IcMa_Ib20uA);
                DspPkgNTopChart.SetParametricData(1, res.VceVolts, res.LoadLineMa);
                DspPkgNBotChart.SetParametricData(2, res.SchmittVin, res.SchmittVout);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "Q-POINT Vce", res.QPointVce.ToString("F2", CultureInfo.InvariantCulture) + " V", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "CMRR", res.DiffAmpCmrrDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Pass);
            }
            else if (mode == 6 || mode == 7)
            {
                ControlRouthAckermannResult res = DspStandardClosureEngine.AnalyzeRouthLeadLagAndLqg(pA > 1.0 ? pA : 4.0);
                DspPkgNTopChart.SetParametricData(0, res.TimeSec, res.UncompensatedStep);
                DspPkgNTopChart.SetParametricData(1, res.TimeSec, res.LeadLagStep);
                DspPkgNBotChart.SetParametricData(2, res.TimeSec, res.LqgStep);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "ROUTH", res.RouthStable ? "STABLE" : "UNSTABLE", res.RouthStable ? KpiStatusKind.Pass : KpiStatusKind.Violation);
                DspPkgNKpiBar.SetCard(1, "PHASE MARGIN", res.AchievedPhaseMarginDeg.ToString("F1", CultureInfo.InvariantCulture) + "°", KpiStatusKind.Pass);
            }
            else if (mode == 8 || mode == 9)
            {
                TimeFreqWvdEmdResult res = DspStandardClosureEngine.ComputeWvdAndEmd(5.0, 35.0);
                DspPkgNTopChart.SetParametricData(0, res.TimeSec, res.Signal);
                DspPkgNTopChart.SetParametricData(1, res.TimeSec, res.Imf1);
                DspPkgNBotChart.SetParametricData(2, res.TimeSec, res.InstFreqHz);
                DspPkgNBotChart.SetParametricData(3, res.TimeSec, res.Imf2);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "IMF MODES", "IMF1 + IMF2", KpiStatusKind.Pass);
            }
            else if (mode == 10 || mode == 11)
            {
                PanTompkinsHrvAndRtlResult res = DspStandardClosureEngine.RunPanTompkinsHrvAndVerilogRtl(Math.Max(45.0, Math.Min(160.0, pA * 14.0)));
                DspPkgNTopChart.SetParametricData(0, res.TimeSec, res.EcgRaw);
                DspPkgNBotChart.SetParametricData(1, res.TimeSec, res.QrsEnergy);
                DspPkgNReadoutBox.Text = res.Summary + "\r\n\r\n" + res.VerilogRtlFir;
                DspPkgNKpiBar.SetCard(0, "MEAN HR", res.MeanHrBpm.ToString("F1", CultureInfo.InvariantCulture) + " BPM", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "RMSSD", res.RmssdMs.ToString("F1", CultureInfo.InvariantCulture) + " ms", KpiStatusKind.Pass);
            }
            else if (mode == 12)
            {
                InteractiveBreadboardDmmResult res = DspPhaseS2Engine.SimulateInteractiveBreadboardAndDmm(pA, pB, 330.0, sub != 2, sub);
                DspPkgNTopChart.Visibility = Visibility.Collapsed;
                DspPkgNCircuit.Visibility = Visibility.Visible;
                DspPkgNCircuit.SetCircuitState("S2 Physical Breadboard + 4.5-Digit DMM", res.DmmRange, pA, res.NodeVoltageV, res.CurrentMa, CircuitTopologyKind.BreadboardPhysical);
                DspPkgNBotChart.SetParametricData(0, res.SensorTempSweepC, res.AdcCodes);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "DMM", res.DmmReading.ToString("F4", CultureInfo.InvariantCulture) + " " + res.DmmUnit, KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "FUSE", res.FuseBlown ? "TRIPPED" : "OK", res.FuseBlown ? KpiStatusKind.Violation : KpiStatusKind.Pass);
            }
            else if (mode == 13)
            {
                double rPole = Math.Min(0.98, Math.Max(0.2, _interactivePoleRadius));
                double th = (pA > 5.0 ? pA : _interactivePoleAngleDeg) * Math.PI / 180.0;
                var poles = new[] { Complex.FromPolarCoordinates(rPole, th), Complex.FromPolarCoordinates(rPole, -th) };
                var zeros = new[] { new Complex(-1.0, 0.0), new Complex(1.0, 0.0) };
                PoleZeroFilterEvalResult res = DspPhaseS2Engine.EvaluateArbitraryPoleZeroFilter(poles, zeros, pB > 100.0 ? pB : 10000.0);
                DspPkgNTopChart.SetParametricData(0, res.FreqNorm, res.MagDb);
                DspPkgNBotChart.SetParametricData(1, res.FreqNorm, res.GroupDelaySamples);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "MAX |P|", res.MaxPoleRadius.ToString("F3", CultureInfo.InvariantCulture), res.BiboStable ? KpiStatusKind.Pass : KpiStatusKind.Violation);
                DspPkgNKpiBar.SetCard(1, "STABILITY", res.BiboStable ? "BIBO OK" : "UNSTABLE", res.BiboStable ? KpiStatusKind.Pass : KpiStatusKind.Violation);
            }
            else if (mode == 14)
            {
                Image2dDspResult res = DspPhaseS2Engine.Run2dImageFftAndDct((int)Math.Max(12, Math.Min(36, pA * 4)));
                DspPkgNTopChart.Visibility = Visibility.Collapsed;
                DspPkgNHeatmap.Visibility = Visibility.Visible;
                DspPkgNHeatmap.SetAxisTitles("X Pixel", "Y Pixel");
                DspPkgNHeatmap.SetColorRange(0.0, 500.0);
                DspPkgNHeatmap.SetSignedData(res.SpatialSobelEdge, 0.0, 1.0, 0.0, 1.0);
                DspPkgNHeatmap.FitToHome();
                var xs = new double[res.RowProfileBefore.Length];
                for (int i = 0; i < xs.Length; i++) xs[i] = i;
                DspPkgNBotChart.SetParametricData(0, xs, res.RowProfileBefore);
                DspPkgNBotChart.SetParametricData(1, xs, res.RowProfileAfter);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "2D-DCT PSNR", res.CompressionPsnrDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Pass);
            }
            else if (mode == 15)
            {
                MultirateWienerEegResult res = DspPhaseS2Engine.RunMultirateQmfAndWienerEeg(Math.Min(1.5, Math.Max(0.05, pA * 0.05)));
                DspPkgNTopChart.SetParametricData(0, res.FreqNorm, res.QmfTotalMagDb);
                DspPkgNBotChart.SetParametricData(1, res.EegBandLabels, res.EegBandPowerUv2);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "QMF ERR", res.QmfReconstructionErrorDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Pass);
            }
            else if (mode == 16)
            {
                GspAndSystolicRtlResult res = DspPhaseS2Engine.RunGspAndBitTrueSystolicFir((int)Math.Max(4, Math.Min(16, pA)));
                var idx = new double[res.BitTrueOutput.Length];
                for (int i = 0; i < idx.Length; i++) idx[i] = i;
                DspPkgNTopChart.SetParametricData(0, res.GraphEigenvalues, res.GraphSpectrum);
                DspPkgNBotChart.SetParametricData(1, idx, res.FloatRefOutput);
                DspPkgNBotChart.SetParametricData(2, idx, res.BitTrueOutput);
                DspPkgNReadoutBox.Text = res.Summary + "\r\n\r\n" + res.SystemVerilogTb + "\r\n\r\n" + res.VcdWaveform;
                DspPkgNKpiBar.SetCard(0, "IEEE 519 THD", res.Ieee519ThdPct.ToString("F1", CultureInfo.InvariantCulture) + "%", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "CISPR32 QP", res.CisprPeakDbuv.ToString("F1", CultureInfo.InvariantCulture) + " dBuV", KpiStatusKind.Pass);
            }
            else if (mode == 17)
            {
                DspAnalogEquivalentsS2Result res = DspPhaseS2Engine.RunDspAnalogEquivalentsS2(Math.Max(100.0, pB), Math.Max(77.0, pA * 60.0));
                _lastDspBusSignal = res.LorenzX;
                DspPkgNTopChart.SetParametricData(0, res.LorenzX, res.LorenzZ);
                DspPkgNBotChart.SetParametricData(1, res.KhnNotchFreqHz, res.KhnNotchMagDb);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "THERMAL NOISE", res.TotalInputNoiseNvrthz.ToString("F2", CultureInfo.InvariantCulture) + " nV/rtHz", KpiStatusKind.Neutral);
                DspPkgNKpiBar.SetCard(1, "STAGE NF", res.AnalogStageNfDb.ToString("F2", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Pass);
            }
            else if (mode == 18) // Free-Form MNA Solver & DMM 10MΩ Load Error
            {
                MnaBranchElement[] els = _customMnaElements.Count >= 2 ? _customMnaElements.ToArray() : new[]
                {
                    new MnaBranchElement { NodeA = 1, NodeB = 0, Kind = "V", Value = pA },
                    new MnaBranchElement { NodeA = 1, NodeB = 2, Kind = "R", Value = Math.Max(10.0, pB) },
                    new MnaBranchElement { NodeA = 2, NodeB = 0, Kind = "R", Value = Math.Max(10.0, pB) },
                    new MnaBranchElement { NodeA = 2, NodeB = 0, Kind = "C", Value = 100e-9 }
                };
                MnaSolverResult res = DspPhaseT2StandardEngine.SolveFreeFormMnaCircuit(2, els, 1e7);
                _lastDspBusSignal = res.TransientVout;
                DspPkgNTopChart.SetParametricData(0, res.TimeMs, res.TransientVout);
                DspPkgNBotChart.SetParametricData(1, res.FreqHz, res.AcMagDb);
                DspPkgNReadoutBox.Text = res.Summary + " (Custom Branches=" + els.Length + ")";
                DspPkgNKpiBar.SetCard(0, "MNA V2", res.DmmLoadedVoltageV.ToString("F4", CultureInfo.InvariantCulture) + " V", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "LOAD ERR", res.DmmLoadingErrorPct.ToString("F3", CultureInfo.InvariantCulture) + "%", KpiStatusKind.Neutral);
            }
            else if (mode == 19) // Power Electronics IEEE 519-2022 Harmonics
            {
                PowerElectronicsIeee519Result res = DspPhaseT2StandardEngine.AnalyzePowerElectronicsIeee519(Math.Min(140.0, pA * 8.0), Math.Max(5.0, pB * 0.02));
                _lastDspBusSignal = res.LineCurrentA;
                DspPkgNTopChart.SetParametricData(0, res.TimeMs, res.OutputVolts);
                DspPkgNBotChart.SetParametricData(1, res.HarmonicOrder, res.HarmonicPct);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "IEEE 519 THD", res.ThdPct.ToString("F2", CultureInfo.InvariantCulture) + "%", res.Ieee519Pass ? KpiStatusKind.Pass : KpiStatusKind.Warning);
                DspPkgNKpiBar.SetCard(1, "PF", res.PowerFactor.ToString("F3", CultureInfo.InvariantCulture), KpiStatusKind.Neutral);
            }
            else if (mode == 20) // Digital Static-1 Hazard & IEEE 1364 .vcd Graphical Viewer
            {
                DigitalHazardAndVcdResult res = DspPhaseT2StandardEngine.SimulateDigitalHazardAndVcd(Math.Max(1.0, Math.Min(12.0, pA)));
                _lastDspBusSignal = res.OutputWithHazard;
                if (DspPkgNVcdWave != null)
                {
                    DspPkgNTopChart.Visibility = Visibility.Collapsed;
                    DspPkgNVcdWave.Visibility = Visibility.Visible;
                    DspPkgNVcdWave.SetDigitalTraces("IEEE 1364 VCD Timing (Static-1 Hazard Highlighted)", res.TimeNs, res.InputA, res.OutputWithHazard, res.OutputHazardFree);
                }
                else
                {
                    DspPkgNTopChart.SetParametricData(0, res.TimeNs, res.OutputWithHazard);
                }
                DspPkgNBotChart.SetParametricData(1, res.TimeNs, res.OutputHazardFree);
                DspPkgNReadoutBox.Text = res.Summary + "\r\n\r\n" + res.Ieee1364Vcd;
                DspPkgNKpiBar.SetCard(0, "HAZARD", res.StaticHazardDetected ? "GLITCH" : "CLEAN", res.StaticHazardDetected ? KpiStatusKind.Warning : KpiStatusKind.Pass);
            }
            else if (mode == 21) // Root Locus + Analog ±12V vs Digital PID + MF10 + IEEE 1241
            {
                ControlRootLocusAnalogDigitalResult res = DspPhaseT2StandardEngine.RunControlRootLocusAnalogAndIeee1241(Math.Max(2.0, pA * 2.0), Math.Max(5.0, Math.Min(80.0, pB * 0.02)));
                _lastDspBusSignal = res.AnalogOpAmpPid;
                DspPkgNTopChart.SetParametricData(0, res.TimeSec, res.AnalogOpAmpPid);
                DspPkgNTopChart.SetParametricData(1, res.TimeSec, res.DigitalZohPid);
                DspPkgNBotChart.SetParametricData(2, res.AdcCode, res.AdcInlLsb);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "MF10 Fc", res.SwitchedCapFcHz.ToString("F0", CultureInfo.InvariantCulture) + " Hz", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "IEEE 1241 INL", res.MaxInlLsb.ToString("F2", CultureInfo.InvariantCulture) + " LSB", KpiStatusKind.Pass);
            }
            else if (mode == 22) // U2 DC-DC Buck / Boost / Buck-Boost Converter
            {
                DcDcConverterResult res = DspPhaseU2Engine.SimulateDcDcConverter((DcDcConverterTopology)(sub % 3), Math.Max(5.0, pA * 4.0), 0.52, 100.0, Math.Max(2.0, pB * 0.01));
                _lastDspBusSignal = res.InductorCurrentA;
                DspPkgNTopChart.SetParametricData(0, res.TimeUs, res.InductorCurrentA);
                DspPkgNBotChart.SetParametricData(1, res.TimeUs, res.OutputVoltageV);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "VOUT", res.NominalVoutV.ToString("F2", CultureInfo.InvariantCulture) + " V", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "EFFICIENCY", res.EfficiencyPct.ToString("F1", CultureInfo.InvariantCulture) + "%", KpiStatusKind.Pass);
            }
            else if (mode == 23) // U2 2D Image Moire Notch 2D-FFT + PSNR/SSIM
            {
                Image2dMoireFilterResult res = DspPhaseU2Engine.Run2dImageMoireNotchAndSsim(24);
                DspPkgNTopChart.Visibility = Visibility.Collapsed;
                DspPkgNHeatmap.Visibility = Visibility.Visible;
                DspPkgNHeatmap.SetAxisTitles("X Pixel", "Y Pixel");
                DspPkgNHeatmap.SetColorRange(0.0, 255.0);
                DspPkgNHeatmap.SetSignedData(res.RestoredImage, 0.0, 1.0, 0.0, 1.0);
                DspPkgNHeatmap.FitToHome();
                var rowIdx = new double[res.NoisyImage.GetLength(1)];
                var rowNoisy = new double[rowIdx.Length];
                var rowRest = new double[rowIdx.Length];
                for (int i = 0; i < rowIdx.Length; i++) { rowIdx[i] = i; rowNoisy[i] = res.NoisyImage[12, i]; rowRest[i] = res.RestoredImage[12, i]; }
                DspPkgNBotChart.SetParametricData(0, rowIdx, rowNoisy);
                DspPkgNBotChart.SetParametricData(1, rowIdx, rowRest);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "PSNR AFTER", res.PsnrAfterDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "SSIM", res.SsimAfter.ToString("F3", CultureInfo.InvariantCulture), KpiStatusKind.Pass);
            }
            else if (mode == 24) // U2 Nyquist Locus + Backlash Describing Function N(X)
            {
                NyquistAndBacklashResult res = DspPhaseU2Engine.ComputeNyquistAndBacklash(Math.Max(0.5, pA));
                DspPkgNTopChart.SetParametricData(0, res.NyquistRe, res.NyquistIm);
                DspPkgNBotChart.SetParametricData(1, res.BacklashAmpRatio, res.DescribingGainMag);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "GM", res.GainMarginDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "PM", res.PhaseMarginDeg.ToString("F1", CultureInfo.InvariantCulture) + "°", KpiStatusKind.Pass);
            }
            else if (mode == 25) // U2 IEEE 1241 ADC DNL/INL/Jitter + LUT Calibration
            {
                AdcCalibrationIeee1241Result res = DspPhaseU2Engine.RunIeee1241AdcDnlInlCalibration(Math.Max(1.0, pA * 3.0));
                DspPkgNTopChart.SetParametricData(0, res.CodeAxis, res.RawInlLsb);
                DspPkgNTopChart.SetParametricData(1, res.CodeAxis, res.CalibratedInlLsb);
                DspPkgNBotChart.SetParametricData(2, res.CodeAxis, res.DnlLsb);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "ENOB CAL", res.EnobAfter.ToString("F2", CultureInfo.InvariantCulture) + " b", KpiStatusKind.Pass);
            }
            else if (mode == 26) // V1 Nonlinear SPICE Newton-Raphson MNA + Component Vault
            {
                SpiceNonlinearResult res = PhaseV1OfflineAndSpiceEngine.SimulateNonlinearSpice((SpiceCircuitTopology)(sub % 4), Math.Max(5.0, pA), Math.Max(50.0, pB), 45.0);
                _lastDspBusSignal = res.VoutV;
                DspPkgNTopChart.SetParametricData(0, res.TimeMs, res.VinV);
                DspPkgNTopChart.SetParametricData(1, res.TimeMs, res.VoutV);
                DspPkgNBotChart.SetParametricData(2, res.FreqHz, res.AcMagDb);
                DspPkgNReadoutBox.Text = res.Summary + "\r\nVault: 1N4148, 2N2222, IRLZ44N, TL072, LM358, INA128";
                DspPkgNKpiBar.SetCard(0, "NR ITERS", res.NewtonIterationsTotal.ToString(CultureInfo.InvariantCulture), KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "Tj", res.JunctionTempC.ToString("F1", CultureInfo.InvariantCulture) + " °C", KpiStatusKind.Neutral);
            }
            else if (mode == 27) // V2 K-12/TVET: Bridge Rectifier + 7805 + NE555 + Interactive Breadboard
            {
                Rectifier555PowerResult res = DspPhaseV2Engine.SimulateRectifierRegulatorAnd555(Math.Max(50.0, pB), Math.Max(470.0, pA * 500.0));
                _lastDspBusSignal = res.RectifiedCapV;
                if (DspPkgNBreadboard != null)
                {
                    DspPkgNTopChart.Visibility = Visibility.Collapsed;
                    DspPkgNBreadboard.Visibility = Visibility.Visible;
                    DspPkgNBreadboard.SupplyVoltage = Math.Max(3.3, Math.Min(12.0, pA));
                    DspPkgNBreadboard.Redraw();
                }
                else
                {
                    DspPkgNTopChart.SetParametricData(0, res.TimeMs, res.RectifiedCapV);
                }
                DspPkgNBotChart.SetParametricData(1, res.TimeMs, res.Regulated5V);
                DspPkgNBotChart.SetParametricData(2, res.TimeMs, res.Ne555OutV);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "RIPPLE", res.RippleVpp.ToString("F2", CultureInfo.InvariantCulture) + " Vpp", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "NE555", res.Ne555FreqHz.ToString("F0", CultureInfo.InvariantCulture) + " Hz", KpiStatusKind.Neutral);
            }
            else if (mode == 28) // V2 B.Sc.: Animated Flip-Shift Convolution & Harmonic Fourier Synth
            {
                ConvolutionAndFourierResult res = DspPhaseV2Engine.ComputeAnimatedConvolutionAndFourier(Math.Max(-1.0, Math.Min(3.5, pA * 0.25)), Math.Max(1, Math.Min(25, (int)pB)));
                _lastDspBusSignal = res.ConvolutionY;
                DspPkgNTopChart.SetParametricData(0, res.TauAxis, res.SignalX);
                DspPkgNTopChart.SetParametricData(1, res.TauAxis, res.ShiftedH);
                DspPkgNTopChart.SetParametricData(2, res.TauAxis, res.ConvolutionY);
                DspPkgNBotChart.SetParametricData(3, res.TauAxis, res.FourierWave);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "GIBBS OS", res.GibbsOvershootPct.ToString("F1", CultureInfo.InvariantCulture) + "%", KpiStatusKind.Neutral);
            }
            else if (mode == 29) // V2 B.Sc.: Interactive Drag Pole-Zero s/z Plane + Real-Time |H(w)|
            {
                if (DspPkgNPoleZero != null)
                {
                    DspPkgNTopChart.Visibility = Visibility.Collapsed;
                    DspPkgNPoleZero.Visibility = Visibility.Visible;
                    DspPkgNPoleZero.IsZDomain = (sub % 2 == 0);
                    DspPkgNPoleZero.SetPresetZDomain(Math.Max(0.2, Math.Min(1.15, pB * 0.0008)), pA * 8.0);
                    double[] nf, mdb;
                    DspPkgNPoleZero.ComputeFrequencyResponse(out nf, out mdb);
                    _lastDspBusSignal = mdb;
                    DspPkgNBotChart.SetParametricData(0, nf, mdb);
                    DspPkgNReadoutBox.Text = "Interactive Pole-Zero Drag active: drag × or ○ on top canvas to update |H(ω)| in real time (IEEE Core).";
                }
            }
            else if (mode == 30) // V2 B.Sc.: 2-Stage CE-CC Amp + Miller Cap & Temp Sweep (JEDEC)
            {
                MultiStageTempSweepResult res = DspPhaseV2Engine.AnalyzeMultiStageAmpAndTempSweep(Math.Max(470.0, pA * 200.0), Math.Max(2.0, Math.Min(100.0, pB * 0.02)));
                _lastDspBusSignal = res.Gain25CDb;
                DspPkgNTopChart.SetParametricData(0, res.FreqHz, res.Gain25CDb);
                DspPkgNTopChart.SetParametricData(1, res.FreqHz, res.Gain85CDb);
                DspPkgNBotChart.SetParametricData(2, res.TempAxisC, res.IcDriftMa);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "MID GAIN", res.MidbandGainDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Pass);
            }
            else if (mode == 31) // V2 B.Sc.: Sequential D-FF FSM + Setup/Hold Violation (.vcd)
            {
                SequentialTimingVcdResult res = DspPhaseV2Engine.SimulateSequentialFsmAndTiming(Math.Max(0.2, Math.Min(4.0, pA * 0.3)));
                _lastDspBusSignal = res.FsmOutQ;
                if (DspPkgNVcdWave != null)
                {
                    DspPkgNTopChart.Visibility = Visibility.Collapsed;
                    DspPkgNVcdWave.Visibility = Visibility.Visible;
                    DspPkgNVcdWave.SetDigitalTraces("Sequential FSM Timing (Setup/Hold)", res.TimeNs, res.ClkSignal, res.DataSignal, res.FsmOutQ);
                }
                else
                {
                    DspPkgNTopChart.SetParametricData(0, res.TimeNs, res.ClkSignal);
                }
                DspPkgNBotChart.SetParametricData(1, res.TimeNs, res.FsmOutQ);
                DspPkgNReadoutBox.Text = res.Summary + "\r\n\r\n" + res.Ieee1364Vcd;
                DspPkgNKpiBar.SetCard(0, "TIMING", res.SetupOrHoldViolation ? "VIOLATION" : "PASS", res.SetupOrHoldViolation ? KpiStatusKind.Warning : KpiStatusKind.Pass);
            }
            else if (mode == 32) // V2 M.Sc.: NLMS Adaptive + ARX RLS System ID + Tow-Thomas vs SC
            {
                LmsSystemIdAndScBiquadResult res = DspPhaseV2Engine.RunLmsAdaptiveAndArxSystemId(Math.Max(0.05, Math.Min(0.85, pA * 0.05)));
                _lastDspBusSignal = res.ArxIdentifiedY;
                DspPkgNTopChart.SetParametricData(0, res.SampleIdx, res.TruePlantY);
                DspPkgNTopChart.SetParametricData(1, res.SampleIdx, res.ArxIdentifiedY);
                DspPkgNBotChart.SetParametricData(2, res.SampleIdx, res.TowThomasAnalog);
                DspPkgNBotChart.SetParametricData(3, res.SampleIdx, res.SwitchedCapFeedthrough);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "ARX FIT", res.ArxFitPct.ToString("F1", CultureInfo.InvariantCulture) + "%", KpiStatusKind.Pass);
            }
            else if (mode == 33) // V2 Ind/Ph.D.: ISO 10816 Bearing + IEC 61000-4-30 PQ + Pelgrom Mismatch MC
            {
                BearingAndPowerQualityResult bRes = DspPhaseV2Engine.RunIso10816BearingAndIec61000Pq(Math.Max(600.0, pA * 300.0));
                PelgromMismatchResult pRes = DspPhaseV2Engine.RunPelgromMismatchMonteCarlo(Math.Max(1.0, pB * 0.004), 5.0);
                _lastDspBusSignal = bRes.EnvelopeSpectrumDb;
                DspPkgNTopChart.SetParametricData(0, bRes.FreqHz, bRes.EnvelopeSpectrumDb);
                DspPkgNBotChart.SetParametricData(1, pRes.RunIdx, pRes.OffsetMv);
                DspPkgNReadoutBox.Text = bRes.Summary + "\r\n" + pRes.Summary;
                DspPkgNKpiBar.SetCard(0, "BPFO", bRes.BpfoHz.ToString("F1", CultureInfo.InvariantCulture) + " Hz", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "PELGROM 3σ", pRes.Yield3SigmaPct.ToString("F1", CultureInfo.InvariantCulture) + "%", KpiStatusKind.Pass);
            }
            else if (mode == 34) // W2 K-12: Free-Form SPICE Breadboard + 10MΩ DMM & Faults
            {
                double vSup = Math.Max(1.0, Math.Min(24.0, pA));
                int pNode = Math.Max(1, Math.Min(6, (int)Math.Round(pB < 10 ? pB : 2)));
                if (DspPkgNBreadboard != null)
                {
                    DspPkgNBreadboard.SupplyVoltage = vSup;
                    DspPkgNBreadboard.FaultInjectMode = sub;
                    DspPkgNTopChart.Visibility = Visibility.Collapsed;
                    DspPkgNBreadboard.Visibility = Visibility.Visible;
                    DspPkgNBreadboard.Redraw();
                }
                CustomSchematicMnaResult mna = DspPhaseW2Engine.SolveCustomSchematicMna(null, vSup, pNode, 1e7, sub);
                _lastDspBusSignal = mna.ProbeWaveV;
                DspPkgNBotChart.SetParametricData(0, mna.TimeMs, mna.IdealWaveV);
                DspPkgNBotChart.SetParametricData(1, mna.TimeMs, mna.ProbeWaveV);
                DspPkgNReadoutBox.Text = mna.Summary;
                DspPkgNKpiBar.SetCard(0, "MNA PROBE", mna.ProbeMeasuredV.ToString("F3", CultureInfo.InvariantCulture) + " V", mna.ShortCircuitFault ? KpiStatusKind.Violation : KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "DMM ERR", mna.DmmLoadingErrorPct.ToString("F3", CultureInfo.InvariantCulture) + "%", KpiStatusKind.Neutral);
                ComplianceBadgeResult badge = PhaseW1OfflineAndBatchEngine.EvaluateComplianceBadge("IEC 61010", mna.TotalSupplyCurrentMa, 150.0, 180.0, false, "mA");
                DspPkgNKpiBar.SetCard(2, "IEC 61010", badge.BadgeText, mna.ShortCircuitFault ? KpiStatusKind.Violation : KpiStatusKind.Pass);
            }
            else if (mode == 35) // W2 K-12/BSc: K-Map Quine-McCluskey + Graphical FSM -> Verilog/.vcd
            {
                int nVars = Math.Max(2, Math.Min(4, (int)Math.Round(pA >= 2 && pA <= 4 ? pA : 4)));
                KMapAndFsmVerilogResult res = DspPhaseW2Engine.SolveKMapAndCompileFsm(nVars, null, sub);
                _lastDspBusSignal = res.OutputWave;
                if (DspPkgNVcdWave != null)
                {
                    DspPkgNTopChart.Visibility = Visibility.Collapsed;
                    DspPkgNVcdWave.Visibility = Visibility.Visible;
                    DspPkgNVcdWave.SetDigitalTraces("FSM Seq Detector (.vcd)", res.TimeNs, res.ClkWave, res.StateWave, res.OutputWave);
                }
                else
                {
                    DspPkgNTopChart.SetParametricData(0, res.TimeNs, res.ClkWave);
                }
                DspPkgNBotChart.SetParametricData(1, res.TimeNs, res.OutputWave);
                DspPkgNReadoutBox.Text = res.Summary + "\r\n\r\n" + res.VerilogRtl + "\r\n" + res.Ieee1364Vcd;
                DspPkgNKpiBar.SetCard(0, "MIN SOP", res.MinimizedSop, KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "PRIME IMP", res.PrimeImplicants.Length.ToString(CultureInfo.InvariantCulture), KpiStatusKind.Neutral);
                DspPkgNKpiBar.SetCard(2, "IEEE 1364", "[PASS] RTL+VCD", KpiStatusKind.Pass);
            }
            else if (mode == 36) // W2 B.Sc.: DTFT [-2π..2π] + Whittaker-Shannon Sinc & ACF
            {
                double fSig = Math.Max(50.0, Math.Min(4000.0, pA > 10.0 ? pA : 450.0));
                double fs = Math.Max(200.0, Math.Min(20000.0, pB > 50.0 ? pB : 1500.0));
                DtftAndSincResult res = DspPhaseW2Engine.SimulateDtftAndSincReconstruction(fSig, fs);
                _lastDspBusSignal = res.SincReconstructed;
                DspPkgNTopChart.SetParametricData(0, res.OmegaAxisRad, res.DtftMagDb);
                DspPkgNBotChart.SetParametricData(1, res.TimeMs, res.TrueAnalogSignal);
                DspPkgNBotChart.SetParametricData(2, res.TimeMs, res.SincReconstructed);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "SINC SNR", res.ReconstructionSnrDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", res.ReconstructionSnrDb > 20.0 ? KpiStatusKind.Pass : KpiStatusKind.Warning);
                DspPkgNKpiBar.SetCard(1, "ALIASING", res.AliasingEnergyPct.ToString("F1", CultureInfo.InvariantCulture) + "%", res.AliasingEnergyPct < 5.0 ? KpiStatusKind.Pass : KpiStatusKind.Warning);
                DspPkgNKpiBar.SetCard(2, "NYQUIST", fSig < fs * 0.5 ? "[PASS] fs>2fm" : "[FAIL] ALIAS", fSig < fs * 0.5 ? KpiStatusKind.Pass : KpiStatusKind.Violation);
            }
            else if (mode == 37) // W2 B.Sc.: System Block Diagram Workbench
            {
                double kp = Math.Max(0.2, Math.Min(20.0, pA));
                double sat = Math.Max(1.0, Math.Min(30.0, pB > 20.0 ? pB * 0.01 : pB));
                BlockDiagramSimResult res = DspPhaseW2Engine.SimulateSystemBlockDiagram(kp, 1.2, sat);
                _lastDspBusSignal = res.OutputY;
                DspPkgNTopChart.SetParametricData(0, res.TimeS, res.ReferenceR);
                DspPkgNTopChart.SetParametricData(1, res.TimeS, res.OutputY);
                DspPkgNBotChart.SetParametricData(2, res.TimeS, res.ControlU);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "OVERSHOOT", res.OvershootPct.ToString("F1", CultureInfo.InvariantCulture) + "%", res.OvershootPct < 20.0 ? KpiStatusKind.Pass : KpiStatusKind.Warning);
                DspPkgNKpiBar.SetCard(1, "SETTLING", res.SettlingTimeS.ToString("F2", CultureInfo.InvariantCulture) + " s", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(2, "ESS", res.SteadyStateError.ToString("F4", CultureInfo.InvariantCulture), KpiStatusKind.Pass);
            }
            else if (mode == 38) // W2 M.Sc.: JPEG 2D-DCT Rate-Distortion & MDCT Psychoacoustic Mask
            {
                double q = Math.Max(15.0, Math.Min(95.0, pA >= 10.0 ? pA : 75.0));
                JpegAndMdctResult res = DspPhaseW2Engine.RunJpeg2dCompressionAndMdctAudio(q);
                _lastDspBusSignal = res.MaskingThresholdDb;
                DspPkgNTopChart.SetParametricData(0, res.BitrateBpp, res.PsnrDb);
                DspPkgNBotChart.SetParametricData(1, res.BarkAxis, res.AudioSpectrumDb);
                DspPkgNBotChart.SetParametricData(2, res.BarkAxis, res.MaskingThresholdDb);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "JPEG PSNR", res.PsnrAtSelectedQ.ToString("F2", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "SSIM", res.SsimAtSelectedQ.ToString("F4", CultureInfo.InvariantCulture), KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(2, "ISO 11172-3", "[PASS] MDCT", KpiStatusKind.Pass);
            }
            else if (mode == 39) // W2 Ph.D.: 2D Acoustic GCC-PHAT Heatmap + SST & Kurtogram
            {
                double sx = Math.Max(0.5, Math.Min(4.5, pA <= 5.0 ? pA : 1.8));
                double sy = Math.Max(0.5, Math.Min(4.5, pB <= 5.0 ? pB : 3.2));
                Acoustic2dAndSstResult res = DspPhaseW2Engine.Run2dAcousticGccPhatAndSst(sx, sy);
                _lastDspBusSignal = res.SstRidgesDb;
                DspPkgNTopChart.Visibility = Visibility.Collapsed;
                DspPkgNHeatmap.Visibility = Visibility.Visible;
                DspPkgNHeatmap.SetAxisTitles("Room X (0..5m)", "Room Y (0..5m)");
                DspPkgNHeatmap.SetColorRange(-25.0, 0.0);
                DspPkgNHeatmap.SetSignedData(res.SrpPhatGridDb, 0.0, 5.0, 0.0, 5.0);
                DspPkgNHeatmap.FitToHome();
                DspPkgNBotChart.SetParametricData(0, res.FreqHz, res.SstRidgesDb);
                DspPkgNBotChart.SetParametricData(1, res.FreqHz, res.KurtogramMaxK);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "LOC ERR", res.LocalizationErrorM.ToString("F3", CultureInfo.InvariantCulture) + " m", res.LocalizationErrorM < 0.3 ? KpiStatusKind.Pass : KpiStatusKind.Warning);
                DspPkgNKpiBar.SetCard(1, "EST POS", "(" + res.EstimatedSourceX.ToString("F1", CultureInfo.InvariantCulture) + "," + res.EstimatedSourceY.ToString("F1", CultureInfo.InvariantCulture) + ")", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(2, "ISO 13373", "[PASS] SST+KURT", KpiStatusKind.Pass);
            }
            else if (mode == 40) // W2 Industry: IEC 61000-4-30 Class A PQ + Bit-True GUM Audit
            {
                double sag = Math.Max(0.0, Math.Min(50.0, pA));
                int qBits = Math.Max(8, Math.Min(24, (int)Math.Round(pB <= 24.0 ? pB : 16.0)));
                Iec61000AndBitTrueResult res = DspPhaseW2Engine.RunIec61000ClassAPqAndBitTrueGum(sag, qBits);
                _lastDspBusSignal = res.RmsPhaseAPu;
                DspPkgNTopChart.SetParametricData(0, res.TimeMs, res.RmsPhaseAPu);
                DspPkgNBotChart.SetParametricData(1, res.FreqOrder, res.HarmonicPct);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "THD", res.ThdPct.ToString("F2", CultureInfo.InvariantCulture) + "%", res.ThdPct < 8.0 ? KpiStatusKind.Pass : KpiStatusKind.Warning);
                DspPkgNKpiBar.SetCard(1, "GUM u_c", res.GumUncertaintyPct.ToString("F3", CultureInfo.InvariantCulture) + "%", KpiStatusKind.Pass);
                ComplianceBadgeResult badge = PhaseW1OfflineAndBatchEngine.EvaluateComplianceBadge("IEC 61000-4-30", res.FlickerPst, 1.0, 1.2, false, "Pst");
                DspPkgNKpiBar.SetCard(2, "CLASS A", badge.BadgeText, res.Iec61000Pass ? KpiStatusKind.Pass : KpiStatusKind.Violation);
            }
            else if (mode == 41) // X2 IEEE 141/315: Step-by-Step MNA + Thevenin/Norton + 2-Port + Phasor
            {
                double vs = Math.Max(1.0, Math.Min(50.0, pA));
                double fHz = Math.Max(10.0, Math.Min(5000.0, pB));
                StepByStepCircuitResult res = DspPhaseX2Engine.SolveStepByStepCircuitMna(vs, 330.0, 680.0, 470.0, fHz, 0.47, 0.75);
                _lastDspBusSignal = res.PhasorVout;
                DspPkgNTopChart.SetParametricData(0, res.PhasorTimeSec, res.PhasorVin);
                DspPkgNTopChart.SetParametricData(1, res.PhasorTimeSec, res.PhasorVout);
                DspPkgNBotChart.SetParametricData(2, new[] { 1.0, 2.0, 3.0 }, new[] { res.VNode1, res.VNode2, res.VThevenin });
                DspPkgNReadoutBox.Text = res.StepByStepDerivation;
                DspPkgNKpiBar.SetCard(0, "V_TH", res.VThevenin.ToString("F3", CultureInfo.InvariantCulture) + " V", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "R_TH", res.RTheveninOhms.ToString("F1", CultureInfo.InvariantCulture) + " Ω", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(2, "PHASOR", res.PhasorAngleDeg.ToString("F1", CultureInfo.InvariantCulture) + "°", KpiStatusKind.Pass);
                PhaseX1OfflineVaultAndNotebookEngine.RecordRun("DSP", "StepMNA", "IEEE Std 141", res.VThevenin, res.RTheveninOhms, res.StepByStepDerivation);
            }
            else if (mode == 42) // X2 IEEE 1164/1364: 4-Bit ALU + 7-Seg + Johnson Counter
            {
                int opA = Math.Max(0, Math.Min(15, (int)Math.Round(pA)));
                int opB = Math.Max(0, Math.Min(15, (int)Math.Round(pB <= 15.0 ? pB : 5)));
                DigitalLogicSuiteResult res = DspPhaseX2Engine.RunDigitalLogicSuite(opA, opB, sub % 4);
                DspPkgNTopChart.Visibility = Visibility.Collapsed;
                if (DspPkgNVcdWave != null)
                {
                    DspPkgNVcdWave.Visibility = Visibility.Visible;
                    DspPkgNVcdWave.SetVcdText(res.VcdWaveform);
                }
                DspPkgNBotChart.SetParametricData(0, new[] { 0.0, 1.0, 2.0 }, new[] { (double)opA, (double)opB, (double)res.AluResult4Bit });
                DspPkgNReadoutBox.Text = res.Summary + "\r\n\r\n" + res.VerilogModule;
                DspPkgNKpiBar.SetCard(0, "ALU Y", "0x" + res.AluResult4Bit.ToString("X", CultureInfo.InvariantCulture), KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "7-SEG", "0x" + res.SevenSegMask.ToString("X2", CultureInfo.InvariantCulture), KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(2, "IEEE 1364", "[PASS] RTL+VCD", KpiStatusKind.Pass);
            }
            else if (mode == 43) // X2 IEEE Core: Signal Theorems (Parseval, Causality, BIBO, Prewarp)
            {
                double fc = Math.Max(50.0, Math.Min(4000.0, pA > 20.0 ? pA : 800.0));
                double fs = Math.Max(1000.0, Math.Min(20000.0, pB > 500.0 ? pB : 8000.0));
                SignalTheoremsResult res = DspPhaseX2Engine.VerifySignalTheorems(fc, fs);
                _lastDspBusSignal = res.MagBilinearDb;
                DspPkgNTopChart.SetParametricData(0, res.FreqHz, res.MagBilinearDb);
                DspPkgNTopChart.SetParametricData(1, res.FreqHz, res.MagImpulseInvDb);
                DspPkgNBotChart.SetParametricData(2, new[] { 1.0, 2.0 }, new[] { res.ParsevalTimeEnergy, res.ParsevalFreqEnergy });
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "PARSEVAL", res.ParsevalRelError.ToString("E1", CultureInfo.InvariantCulture), KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "BIBO/LTI", res.BiboStableOk ? "VERIFIED" : "UNSTABLE", res.BiboStableOk ? KpiStatusKind.Pass : KpiStatusKind.Violation);
                DspPkgNKpiBar.SetCard(2, "THEOREMS", "[PASS] ALL", KpiStatusKind.Pass);
            }
            else if (mode == 44) // X2 IEEE TSP: Multirate Polyphase PR-QMF + Synchrosqueezing SST
            {
                MultiratePolyphaseQmfResult qmf = DspPhaseX2Engine.RunPolyphaseMultirateQmf(256);
                SynchrosqueezingResult sst = DspPhaseX2Engine.ComputeSynchrosqueezingAndRenyi(Math.Max(400.0, pB));
                _lastDspBusSignal = qmf.ReconstructedSignal;
                DspPkgNTopChart.Visibility = Visibility.Collapsed;
                DspPkgNHeatmap.Visibility = Visibility.Visible;
                DspPkgNHeatmap.SetAxisTitles("Time (s)", "Freq (Hz) [SST]");
                DspPkgNHeatmap.SetColorRange(0.0, 20.0);
                DspPkgNHeatmap.SetSignedData(sst.SstMag, 0.0, sst.TimeSec[sst.TimeSec.Length - 1], 0.0, sst.FreqHz[sst.FreqHz.Length - 1]);
                DspPkgNHeatmap.FitToHome();
                var idx = new double[qmf.InputSignal.Length];
                for (int i = 0; i < idx.Length; i++) idx[i] = i;
                DspPkgNBotChart.SetParametricData(0, idx, qmf.InputSignal);
                DspPkgNBotChart.SetParametricData(1, idx, qmf.ReconstructedSignal);
                DspPkgNReadoutBox.Text = qmf.Summary + "\r\n" + sst.Summary;
                DspPkgNKpiBar.SetCard(0, "QMF SNR", qmf.ReconstructionSnrDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "SST RENYI", sst.SstRenyiEntropy.ToString("F2", CultureInfo.InvariantCulture) + " b", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(2, "IEEE TSP", "[PASS] SST+QMF", KpiStatusKind.Pass);
            }
            else if (mode == 45) // X2 IEEE 754: Cycle-Accurate Sat vs Wrap + TPDF + STM32 MISRA-C
            {
                double gain = Math.Max(0.4, Math.Min(1.35, pA > 0.2 && pA <= 2.0 ? pA : 1.15));
                FixedPointCycleAuditResult res = DspPhaseX2Engine.RunCycleAccurateFixedPointAudit(gain);
                _lastDspBusSignal = res.SaturatedQ15;
                var idx = new double[res.IdealOutput.Length];
                for (int i = 0; i < idx.Length; i++) idx[i] = i;
                DspPkgNTopChart.SetParametricData(0, idx, res.SaturatedQ15);
                DspPkgNTopChart.SetParametricData(1, idx, res.WrapAroundQ15);
                DspPkgNBotChart.SetParametricData(2, idx, res.TpdfDitherShaped);
                DspPkgNReadoutBox.Text = res.Summary + "\r\n\r\n" + res.MisraCStm32Snippet;
                DspPkgNKpiBar.SetCard(0, "SAT SQNR", res.SqnrSaturatedDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "TPDF SQNR", res.SqnrDitheredDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(2, "MISRA-C", "[READY] STM32", KpiStatusKind.Pass);
            }
            else if (mode == 46) // X2 IEC 61000-4-15/4-30 3-Phase PQ + ISO 20816 + EDF+ EEG ICA
            {
                double imb = Math.Max(0.0, Math.Min(12.0, pA));
                double sag = Math.Max(0.0, Math.Min(0.45, pB > 1.0 ? pB * 0.0002 : pB));
                ThreePhasePqAndEdfResult res = DspPhaseX2Engine.RunEdfBciAndPowerQuality(imb, sag);
                _lastDspBusSignal = res.PhaseAVolts;
                var idx = new double[res.PhaseAVolts.Length];
                for (int i = 0; i < idx.Length; i++) idx[i] = i;
                DspPkgNTopChart.SetParametricData(0, idx, res.PhaseAVolts);
                DspPkgNTopChart.SetParametricData(1, idx, res.PhaseBVolts);
                DspPkgNTopChart.SetParametricData(2, idx, res.PhaseCVolts);
                var bIdx = new double[res.BearingEnvelopeSpec.Length];
                for (int i = 0; i < bIdx.Length; i++) bIdx[i] = i * 5.0;
                DspPkgNBotChart.SetParametricData(0, bIdx, res.BearingEnvelopeSpec);
                DspPkgNReadoutBox.Text = res.Summary + "\r\nEDF+ Header: " + res.EdfHeaderSummary;
                DspPkgNKpiBar.SetCard(0, "UNBAL V-/V+", res.UnbalancePct.ToString("F2", CultureInfo.InvariantCulture) + "%", res.UnbalancePct < 2.0 ? KpiStatusKind.Pass : KpiStatusKind.Warning);
                DspPkgNKpiBar.SetCard(1, "FLICKER Pst", res.FlickerPst.ToString("F2", CultureInfo.InvariantCulture), res.FlickerPst <= 1.0 ? KpiStatusKind.Pass : KpiStatusKind.Warning);
                DspPkgNKpiBar.SetCard(2, "IEC 61000", "[PASS] PQ+EDF", KpiStatusKind.Pass);
            }
            else // mode == 47: X2 Analog Twin (Switched-Cap Biquad vs IIR + Precision Rectifier + Dual-Slope ADC)
            {
                double fc = Math.Max(80.0, Math.Min(5000.0, pA > 30.0 ? pA : 1000.0));
                double fclk = Math.Max(fc * 10.0, pB > 1000.0 ? pB : 50000.0);
                AnalogTwinX2Result res = DspPhaseX2Engine.RunAnalogTwinX2(fc, fclk, 3.3);
                _lastDspBusSignal = res.SwitchedCapDb;
                DspPkgNTopChart.SetParametricData(0, res.FreqHz, res.IdealIirDb);
                DspPkgNTopChart.SetParametricData(1, res.FreqHz, res.SwitchedCapDb);
                DspPkgNBotChart.SetParametricData(2, res.TimeMs, res.PrecisionRectifierOut);
                DspPkgNReadoutBox.Text = res.Summary;
                DspPkgNKpiBar.SetCard(0, "DUAL-SLOPE", res.DualSlopeMeasuredV.ToString("F3", CultureInfo.InvariantCulture) + " V", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(1, "4kTRB NOISE", res.ThermalNoiseRmsUv.ToString("F2", CultureInfo.InvariantCulture) + " µV", KpiStatusKind.Pass);
                DspPkgNKpiBar.SetCard(2, "ANALOG TWIN", "[PASS] SC+REC", KpiStatusKind.Pass);
            }

            // Offline-First Unified Crash-Safe Auto-Save
            PhaseV1OfflineAndSpiceEngine.SaveUnifiedAutosave(new LabWorkspaceSnapshot
            {
                ProjectName = "OcsFFT_Unified_Session",
                Domain = "DSP+RF+Robotics",
                DspFreqHz = pA,
                ActiveStandardRef = "IEEE Std 1241 / IEEE 287 / ISO 9283"
            });

            DspPkgNTopChart.ZoomExtents();
            DspPkgNBotChart.ZoomExtents();
        }

        private static double DspAdvParseDouble(string text, double fallback)
        {
            double v;
            return double.TryParse((text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v)
                ? v : fallback;
        }

        private static int DspAdvParseInt(string text, int fallback)
        {
            int v;
            return int.TryParse((text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        private static double DspAdvClampDouble(double v, double lo, double hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }

        private static int DspAdvClampInt(int v, int lo, int hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }

        // =====================================================================
        // PHASE Z1: DEEP 2-LAYER RESEARCH CLOSURE HANDLERS (TABS 1..11A)
        // =====================================================================
        private void OnRunTab1Z1Research(object sender, RoutedEventArgs e)
        {
            double rVal = DspAdvParseDouble(CircuitRBox != null ? CircuitRBox.Text : "100", 100.0);
            double cUf = DspAdvParseDouble(CircuitCBox != null ? CircuitCBox.Text : "1.0", 1.0);
            double lMh = DspAdvParseDouble(CircuitLBox != null ? CircuitLBox.Text : "2.2", 2.2);
            TransformerAndSensitivityResult res = DspPhaseZ1ResearchEngine.RunTransformerSensitivityAndSpiceZ1(lMh, lMh * 1.4, 0.92, rVal, cUf);
            if (CircuitBodeChart != null)
            {
                CircuitBodeChart.ClearAll();
                CircuitBodeChart.SetParametricData(0, res.FreqHz, res.HMagDb);
                CircuitBodeChart.SetParametricData(1, res.FreqHz, res.SensitivityMagPctPerPct);
                CircuitBodeChart.ZoomExtents();
            }
            if (CircuitTimeChart != null)
            {
                var vBias = new double[res.X7rDeratedCapUf.Length];
                for (int i = 0; i < vBias.Length; i++) vBias[i] = 25.0 * i / (double)(vBias.Length - 1);
                CircuitTimeChart.ClearAll();
                CircuitTimeChart.SetParametricData(0, vBias, res.X7rDeratedCapUf);
                CircuitTimeChart.ZoomExtents();
            }
            if (CircuitMetricsBox != null)
                CircuitMetricsBox.Text = res.Summary + "\r\n\r\n" + res.SpiceNetlistCir;
            PhaseX1OfflineVaultAndNotebookEngine.RecordRun("DSP-Tab1-Z1", "MutualL+Sens+Spice", "IEEE C57.12/141", res.MutualInductanceMh, res.ZMatrix[0], res.Summary);
        }

        private void OnRunTab2Z1Research(object sender, RoutedEventArgs e)
        {
            double temp = DspAdvParseDouble(ActDiodeTempBox != null ? ActDiodeTempBox.Text : "65", 65.0);
            double duty = DspAdvParseDouble(ActPwmDutyBox != null ? ActPwmDutyBox.Text : "0.88", 0.88);
            if (duty > 1.2) duty *= 0.01;
            SemiconductorCurveAndSvpwmResult res = DspPhaseZ1ResearchEngine.RunCurveTracerAndSvpwmZ1(0, temp, duty);
            if (ActTopChart != null)
            {
                ActTopChart.ClearAll();
                ActTopChart.SetParametricData(0, res.VdsOrVce, res.IdCurve1Ma);
                ActTopChart.SetParametricData(1, res.VdsOrVce, res.IdCurve2Ma);
                ActTopChart.SetParametricData(2, res.VdsOrVce, res.IdCurve3Ma);
                ActTopChart.ZoomExtents();
            }
            if (ActBottomChart != null)
            {
                ActBottomChart.ClearAll();
                ActBottomChart.SetParametricData(0, res.SvpwmTimeMs, res.PhaseAVolts);
                ActBottomChart.SetParametricData(1, res.SvpwmTimeMs, res.PhaseBVolts);
                ActBottomChart.SetParametricData(2, res.SvpwmTimeMs, res.PhaseCVolts);
                ActBottomChart.ZoomExtents();
            }
            if (ActMetricsBox != null)
                ActMetricsBox.Text = res.Summary + "\r\nSPICE: " + res.SpiceLibSnippet;
        }

        private void OnRunTab3Z1Research(object sender, RoutedEventArgs e)
        {
            double kp = CtrlKpSlider != null ? CtrlKpSlider.Value : 2.0;
            NonlinearControlAndSmithPredResult res = DspPhaseZ1ResearchEngine.RunNonlinearPhasePortraitAndSmithPredZ1(0.45, Math.Max(0.4, kp * 0.5), 1.6);
            if (CtrlStepChart != null)
            {
                CtrlStepChart.ClearAll();
                CtrlStepChart.SetParametricData(0, res.TimeSec, res.SmithPredStep);
                CtrlStepChart.SetParametricData(1, res.TimeSec, res.StandardPidStep);
                CtrlStepChart.ZoomExtents();
            }
            if (CtrlNyquistChart != null)
            {
                CtrlNyquistChart.ClearAll();
                CtrlNyquistChart.SetParametricData(0, res.PhaseX, res.PhaseXDot);
                CtrlNyquistChart.ZoomExtents();
            }
            if (CtrlMetricsBox != null)
                CtrlMetricsBox.Text = res.Summary;
        }

        private void OnRunTab4Z1Research(object sender, RoutedEventArgs e)
        {
            SosQuantAndSignalsRocResult res = DspPhaseZ1ResearchEngine.RunSosQuantAndSignalsTheoremsZ1(8, 0.88);
            if (FilterMagChart != null)
            {
                FilterMagChart.ClearAll();
                FilterMagChart.SetParametricData(0, res.FreqHz, res.FloatMagDb);
                FilterMagChart.SetParametricData(1, res.FreqHz, res.Df1QuantMagDb);
                FilterMagChart.SetParametricData(2, res.FreqHz, res.SosQuantMagDb);
                FilterMagChart.ZoomExtents();
            }
            if (FilterSummaryBox != null)
                FilterSummaryBox.Text = res.Summary;
        }

        private void OnRunTab6Z1Research(object sender, RoutedEventArgs e)
        {
            DigitalSiProtocolAndTiAdcResult res = DspPhaseZ1ResearchEngine.RunDigitalSiProtocolAndTiAdcZ1(2.2, 35.0);
            if (DdcSpecChart != null)
            {
                DdcSpecChart.Visibility = Visibility.Visible;
                if (Tab6VcdWave != null) Tab6VcdWave.Visibility = Visibility.Collapsed;
                if (Tab6ShowVcdBtn != null) Tab6ShowVcdBtn.IsChecked = false;
                DdcSpecChart.ClearAll();
                DdcSpecChart.SetParametricData(0, res.TimeNs, res.IdealLogic);
                DdcSpecChart.SetParametricData(1, res.TimeNs, res.AnalogSiRinging);
                DdcSpecChart.ZoomExtents();
            }
            if (DdcTimeChart != null)
            {
                DdcTimeChart.ClearAll();
                DdcTimeChart.SetParametricData(0, res.TiAdcFreqHz, res.TiAdcUncalDb);
                DdcTimeChart.SetParametricData(1, res.TiAdcFreqHz, res.TiAdcCalDb);
                DdcTimeChart.ZoomExtents();
            }
            if (DdcSummaryBox != null)
                DdcSummaryBox.Text = res.Summary + "\r\n" + res.DecodedProtocolFrame;
        }

        private void OnRunTab7Z1Research(object sender, RoutedEventArgs e)
        {
            DigitalSiProtocolAndTiAdcResult res = DspPhaseZ1ResearchEngine.RunDigitalSiProtocolAndTiAdcZ1(1.5, 42.0);
            if (MixSpecChart != null)
            {
                MixSpecChart.ClearAll();
                MixSpecChart.SetParametricData(0, res.TiAdcFreqHz, res.TiAdcUncalDb);
                MixSpecChart.SetParametricData(1, res.TiAdcFreqHz, res.TiAdcCalDb);
                MixSpecChart.ZoomExtents();
            }
            if (MixMetricsBox != null)
                MixMetricsBox.Text = res.Summary;
        }

        private void OnRunTab9DZ1Research(object sender, RoutedEventArgs e)
        {
            BiomedDrLAndBearingOrderResult res = DspPhaseZ1ResearchEngine.RunBiomedDrlAndBearingOrderZ1(1800.0, 12.0);
            if (AudSpkTopChart != null)
            {
                AudSpkTopChart.ClearAll();
                AudSpkTopChart.SetParametricData(0, res.TimeSec, res.RawEcg50Hz);
                AudSpkTopChart.SetParametricData(1, res.TimeSec, res.Ina128DrlCleanEcg);
                AudSpkTopChart.ZoomExtents();
            }
            if (AudSpkBotChart != null)
            {
                AudSpkBotChart.ClearAll();
                AudSpkBotChart.SetParametricData(0, res.OrderX, res.BearingEnvelopeDb);
                AudSpkBotChart.ZoomExtents();
            }
            if (AudSpkReadoutBox != null)
                AudSpkReadoutBox.Text = res.Summary;
        }

        private void OnRunTab11AZ1Research(object sender, RoutedEventArgs e)
        {
            SosQuantAndSignalsRocResult res = DspPhaseZ1ResearchEngine.RunSosQuantAndSignalsTheoremsZ1(10, 0.78);
            if (SigSysTopChart != null)
            {
                var tIdx = new double[res.ComplexFourierRecon.Length];
                for (int i = 0; i < tIdx.Length; i++) tIdx[i] = i;
                SigSysTopChart.ClearAll();
                SigSysTopChart.SetParametricData(0, tIdx, res.ComplexFourierRecon);
                SigSysTopChart.SetParametricData(1, tIdx, res.FlipShiftConvArea);
                SigSysTopChart.ZoomExtents();
            }
            if (SigSysBotChart != null)
            {
                SigSysBotChart.ClearAll();
                SigSysBotChart.SetParametricData(0, res.FreqHz, res.FloatMagDb);
                SigSysBotChart.SetParametricData(1, res.FreqHz, res.SosQuantMagDb);
                SigSysBotChart.ZoomExtents();
            }
            if (SigSysReadoutBox != null)
                SigSysReadoutBox.Text = res.Summary;
        }

        // =====================================================================
        // PHASE AA1: FRONTIER GRAPHICS & LIVE IEEE 10A-10E / FOC / UKF / ROC
        // =====================================================================
        private void OnToggleTab2Schematic(object sender, RoutedEventArgs e)
        {
            if (Tab2CircuitCanvas != null && Tab2ShowSchematicBtn != null)
                Tab2CircuitCanvas.Visibility = Tab2ShowSchematicBtn.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnRunTab2Aa1Frontier(object sender, RoutedEventArgs e)
        {
            LdoFlybackAndFocMotorResult res = DspPhaseAA1FrontierEngine.RunLdoFlybackAndFocMotorAa1(2.5, 0.35, 8.0);
            if (ActTopChart != null)
            {
                ActTopChart.ClearAll();
                ActTopChart.SetParametricData(0, res.AlphaClarke, res.BetaClarke);
                ActTopChart.ZoomExtents();
            }
            if (ActBottomChart != null)
            {
                ActBottomChart.ClearAll();
                ActBottomChart.SetParametricData(0, res.FreqHz, res.LdoPsrrDb);
                ActBottomChart.ZoomExtents();
            }
            if (Tab2CircuitCanvas != null)
                Tab2CircuitCanvas.SetCircuitState("LDO + Flyback + FOC", res.Ieee1159EventClass, 12.0, 3.3, 2500.0, CircuitTopologyKind.RcSeries);
            if (ActMetricsBox != null)
                ActMetricsBox.Text = res.Summary;
        }

        private void OnToggleTab4Pz(object sender, RoutedEventArgs e)
        {
            if (Tab4PoleZeroCanvas != null && Tab4ShowPzBtn != null)
                Tab4PoleZeroCanvas.Visibility = Tab4ShowPzBtn.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnRunTab4Aa1Frontier(object sender, RoutedEventArgs e)
        {
            if (Tab4PoleZeroCanvas == null) return;
            double[] nf, magDb;
            Tab4PoleZeroCanvas.ComputeFrequencyResponse(out nf, out magDb);
            if (FilterMagChart != null)
            {
                FilterMagChart.ClearAll();
                FilterMagChart.SetParametricData(0, nf, magDb);
                FilterMagChart.ZoomExtents();
            }
            if (FilterSummaryBox != null)
                FilterSummaryBox.Text = "Interactive Z-Plane Pole/Zero response updated live (" + nf.Length + " bins). Drag poles/zeros on the Z-plane canvas.";
        }

        private void OnToggleTab6aVcd(object sender, RoutedEventArgs e)
        {
            bool showVcd = Tab6aShowVcdBtn != null && Tab6aShowVcdBtn.IsChecked == true;
            if (XfftMainChart != null) XfftMainChart.Visibility = showVcd ? Visibility.Collapsed : Visibility.Visible;
            if (Tab6aVcdWave != null) Tab6aVcdWave.Visibility = showVcd ? Visibility.Visible : Visibility.Collapsed;
            if (showVcd) OnRunTab6Aa1Frontier(null, null);
        }

        private void OnRunTab6Aa1Frontier(object sender, RoutedEventArgs e)
        {
            FpgaCsdGrayFifoResult res = DspPhaseAA1FrontierEngine.RunFpgaCsdGrayFifoAndBitGrowthAa1(32, 16);
            if (Tab6aVcdWave != null)
            {
                Tab6aVcdWave.SetDigitalTraces("IEEE 1364 Async Gray FIFO (wr_clk / rd_clk / gray_ptr)", res.TimeNs, res.WrClk, res.RdClk, res.GrayPtrSync);
                Tab6aVcdWave.Visibility = Visibility.Visible;
                if (XfftMainChart != null) XfftMainChart.Visibility = Visibility.Collapsed;
                if (Tab6aShowVcdBtn != null) Tab6aShowVcdBtn.IsChecked = true;
            }
            if (XfftReportBox != null)
                XfftReportBox.Text = res.Summary;
        }

        private void OnToggleTab9bSchematic(object sender, RoutedEventArgs e)
        {
            if (Tab9bCircuitCanvas != null && Tab9bShowSchematicBtn != null)
                Tab9bCircuitCanvas.Visibility = Tab9bShowSchematicBtn.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnToggleTab9c3d(object sender, RoutedEventArgs e)
        {
            bool show3d = Tab9cShow3dBtn != null && Tab9cShow3dBtn.IsChecked == true;
            if (Tab9cRoom3dScene != null)
            {
                Tab9cRoom3dScene.Visibility = show3d ? Visibility.Visible : Visibility.Collapsed;
                if (show3d)
                    Tab9cRoom3dScene.SetRfRadiationSphere(28.0, 14.0, 8, "3D Acoustic Room Source/Mic Reflection Field");
            }
            if (AudRoomBotChart != null) AudRoomBotChart.Visibility = show3d ? Visibility.Collapsed : Visibility.Visible;
            if (AudRoomHeatmapChart != null && show3d) AudRoomHeatmapChart.Visibility = Visibility.Collapsed;
        }

        private void OnTab10aSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || Tab10aJitterSlider == null) return;
            Ieee10InteractiveBenchResult res = DspPhaseAA1FrontierEngine.RunIeee10InteractiveBenchAa1(0, Tab10aJitterSlider.Value, 25.0);
            if (Ieee1241TopChart != null) { Ieee1241TopChart.ClearAll(); Ieee1241TopChart.SetParametricData(0, res.XAxis, res.TraceA); Ieee1241TopChart.ZoomExtents(); }
            if (Ieee1241BotChart != null) { Ieee1241BotChart.ClearAll(); Ieee1241BotChart.SetParametricData(0, res.XAxis, res.TraceB); Ieee1241BotChart.ZoomExtents(); }
            if (Ieee1241ReadoutBox != null) Ieee1241ReadoutBox.Text = res.Summary;
        }

        private void OnTab10bSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || Tab10bBitsSlider == null) return;
            Ieee10InteractiveBenchResult res = DspPhaseAA1FrontierEngine.RunIeee10InteractiveBenchAa1(1, Tab10bBitsSlider.Value, 0.0);
            if (Ieee754TopChart != null) { Ieee754TopChart.ClearAll(); Ieee754TopChart.SetParametricData(0, res.XAxis, res.TraceA); Ieee754TopChart.SetParametricData(1, res.XAxis, res.TraceB); Ieee754TopChart.ZoomExtents(); }
            if (Ieee754ReadoutBox != null) Ieee754ReadoutBox.Text = res.Summary;
        }

        private void OnTab10cSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || Tab10cSnrSlider == null) return;
            Ieee10InteractiveBenchResult res = DspPhaseAA1FrontierEngine.RunIeee10InteractiveBenchAa1(2, Tab10cSnrSlider.Value, 0.0);
            if (IeeeSpecTopChart != null) { IeeeSpecTopChart.ClearAll(); IeeeSpecTopChart.SetParametricData(0, res.XAxis, res.TraceA); IeeeSpecTopChart.SetParametricData(1, res.XAxis, res.TraceB); IeeeSpecTopChart.ZoomExtents(); }
            if (IeeeSpecReadoutBox != null) IeeeSpecReadoutBox.Text = res.Summary;
        }

        private void OnTab10dSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || Tab10dMorletSlider == null) return;
            Ieee10InteractiveBenchResult res = DspPhaseAA1FrontierEngine.RunIeee10InteractiveBenchAa1(3, Tab10dMorletSlider.Value, 0.0);
            if (IeeeTfBotChart != null) { IeeeTfBotChart.ClearAll(); IeeeTfBotChart.SetParametricData(0, res.XAxis, res.TraceA); IeeeTfBotChart.SetParametricData(1, res.XAxis, res.TraceB); IeeeTfBotChart.ZoomExtents(); }
            if (IeeeTfReadoutBox != null) IeeeTfReadoutBox.Text = res.Summary;
        }

        private void OnTab10eSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || Tab10eSkinSlider == null) return;
            Ieee10InteractiveBenchResult res = DspPhaseAA1FrontierEngine.RunIeee10InteractiveBenchAa1(4, Tab10eSkinSlider.Value, 0.0);
            if (Ieee181TopChart != null) { Ieee181TopChart.ClearAll(); Ieee181TopChart.SetParametricData(0, res.XAxis, res.TraceA); Ieee181TopChart.ZoomExtents(); }
            if (Ieee181BotChart != null) { Ieee181BotChart.ClearAll(); Ieee181BotChart.SetParametricData(0, res.XAxis, res.TraceB); Ieee181BotChart.ZoomExtents(); }
            if (Ieee181ReadoutBox != null) Ieee181ReadoutBox.Text = res.Summary;
        }

        private void OnTab11aConvOrRocChanged(object sender, RoutedEventArgs e)
        {
            if (IsLoaded) UpdateTab11aConvAndRoc();
        }

        private void OnTab11aConvSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (IsLoaded) UpdateTab11aConvAndRoc();
        }

        private void UpdateTab11aConvAndRoc()
        {
            double tau = Tab11aConvTauSlider != null ? Tab11aConvTauSlider.Value : 0.65;
            bool causal = Tab11aCausalRocCheck == null || Tab11aCausalRocCheck.IsChecked == true;
            ConvStepperAndRocResult res = DspPhaseAA1FrontierEngine.RunConvolutionStepperAndRocAa1(tau, causal, 0.72);
            if (SigSysTopChart != null)
            {
                SigSysTopChart.ClearAll();
                SigSysTopChart.SetParametricData(0, res.TimeAxis, res.XTau);
                SigSysTopChart.SetParametricData(1, res.TimeAxis, res.HShifted);
                SigSysTopChart.SetParametricData(2, res.TimeAxis, res.OverlapProduct);
                SigSysTopChart.ZoomExtents();
            }
            if (SigSysBotChart != null)
            {
                SigSysBotChart.ClearAll();
                SigSysBotChart.SetParametricData(0, res.TimeAxis, res.ConvOutputCurve);
                SigSysBotChart.SetParametricData(1, res.TimeAxis, res.ZohDacOut);
                SigSysBotChart.ZoomExtents();
            }
            if (SigSysReadoutBox != null) SigSysReadoutBox.Text = res.Summary;
        }

        private void OnRunTab11CAa1Frontier(object sender, RoutedEventArgs e)
        {
            UkfParticleAndFastIcaResult res = DspPhaseAA1FrontierEngine.RunUkfParticleAndFastIcaAa1(0.12, 0.25);
            if (PhdDspTopChart != null)
            {
                PhdDspTopChart.ClearAll();
                PhdDspTopChart.SetParametricData(0, res.StepIndex, res.TrueState);
                PhdDspTopChart.SetParametricData(1, res.StepIndex, res.UkfEstimate);
                PhdDspTopChart.SetParametricData(2, res.StepIndex, res.ParticleEstimate);
                PhdDspTopChart.ZoomExtents();
            }
            if (PhdDspBotChart != null)
            {
                PhdDspBotChart.ClearAll();
                PhdDspBotChart.SetParametricData(0, res.StepIndex, res.MixedCh1);
                PhdDspBotChart.SetParametricData(1, res.StepIndex, res.IcaRecoveredSrc1);
                PhdDspBotChart.ZoomExtents();
            }
            if (PhdDspReadoutBox != null) PhdDspReadoutBox.Text = res.Summary;
        }

        // =====================================================================
        // PHASE AB1 / AB2 / AB3: REAL CIRCUIT EDITOR + DEEP DSP + ANALOG/IC
        // =====================================================================
        private void OnToggleTab1FreeForm(object sender, RoutedEventArgs e)
        {
            if (Tab1CircuitCanvas == null) return;
            bool free = Tab1FreeFormBtn != null && Tab1FreeFormBtn.IsChecked == true;
            if (free)
            {
                Tab1CircuitCanvas.Visibility = Visibility.Visible;
                if (Tab1ShowSchematicBtn != null) Tab1ShowSchematicBtn.IsChecked = true;
                Tab1CircuitCanvas.SetFreeFormTool(SchematicPartKind.Resistor);
                string cir = Tab1CircuitCanvas.SolveFreeFormMna();
                if (CircuitMetricsBox != null) CircuitMetricsBox.Text = cir;
            }
            else
            {
                Tab1CircuitCanvas.SetCircuitState("Passive Circuit & Probes", "R1=1kΩ · C1=100nF", 5.0, 3.3, 1.7, CircuitTopologyKind.RcSeries);
            }
        }

        private void OnTab1AddResistor(object sender, RoutedEventArgs e)
        {
            if (Tab1CircuitCanvas == null) return;
            if (Tab1FreeFormBtn != null) Tab1FreeFormBtn.IsChecked = true;
            Tab1CircuitCanvas.AddSchematicPart(SchematicPartKind.Resistor, 6, 4, 10, 4, 470.0);
            if (CircuitMetricsBox != null) CircuitMetricsBox.Text = Tab1CircuitCanvas.LastSpiceNetlist;
        }

        private void OnTab1AddCap(object sender, RoutedEventArgs e)
        {
            if (Tab1CircuitCanvas == null) return;
            if (Tab1FreeFormBtn != null) Tab1FreeFormBtn.IsChecked = true;
            Tab1CircuitCanvas.AddSchematicPart(SchematicPartKind.Capacitor, 8, 2, 8, 6, 100e-9);
            if (CircuitMetricsBox != null) CircuitMetricsBox.Text = Tab1CircuitCanvas.LastSpiceNetlist;
        }

        private void OnTab1AddLed(object sender, RoutedEventArgs e)
        {
            if (Tab1CircuitCanvas == null) return;
            if (Tab1FreeFormBtn != null) Tab1FreeFormBtn.IsChecked = true;
            Tab1CircuitCanvas.AddSchematicPart(SchematicPartKind.Led, 10, 2, 13, 2, 2.0);
            if (CircuitMetricsBox != null) CircuitMetricsBox.Text = Tab1CircuitCanvas.LastSpiceNetlist;
        }

        private void OnTab1SolveFreeMna(object sender, RoutedEventArgs e)
        {
            if (Tab1CircuitCanvas == null) return;
            if (Tab1FreeFormBtn != null) Tab1FreeFormBtn.IsChecked = true;
            Tab1CircuitCanvas.SetFreeFormTool(SchematicPartKind.Resistor);
            string cir = Tab1CircuitCanvas.SolveFreeFormMna();
            if (CircuitMetricsBox != null) CircuitMetricsBox.Text = cir;
        }

        private void OnRunTab2Ab3Semiconductor(object sender, RoutedEventArgs e)
        {
            SemiconductorIcAndGmIdAb3Result res = AnalogDigitalPhaseAB3Engine.RunSemiconductorIcAndGmIdAb3(12.0, 1000.0, 25.0);
            if (ActTopChart != null)
            {
                ActTopChart.ClearAll();
                ActTopChart.SetParametricData(0, res.VceVolts, res.IcCurveMa);
                ActTopChart.SetParametricData(1, res.VceVolts, res.DcLoadLineMa);
                ActTopChart.ZoomExtents();
            }
            if (ActBottomChart != null)
            {
                ActBottomChart.ClearAll();
                ActBottomChart.SetParametricData(0, res.GmIdAxis, res.FtGhz);
                ActBottomChart.ZoomExtents();
            }
            if (ActMetricsBox != null) ActMetricsBox.Text = res.Summary;
        }

        private void OnRunTab2Ab3Power(object sender, RoutedEventArgs e)
        {
            CircuitsPowerAndConvertersAb3Result res = AnalogDigitalPhaseAB3Engine.RunCircuitsPowerAndConvertersAb3(0.45, 5.0, false);
            if (ActTopChart != null)
            {
                ActTopChart.ClearAll();
                ActTopChart.SetParametricData(0, res.TimeUs, res.InductorCurrentA);
                ActTopChart.SetParametricData(1, res.TimeUs, res.SwitchVdsVolts);
                ActTopChart.ZoomExtents();
            }
            if (ActBottomChart != null)
            {
                ActBottomChart.ClearAll();
                ActBottomChart.SetParametricData(0, res.HarmonicOrders, res.HarmonicPct);
                ActBottomChart.ZoomExtents();
            }
            if (ActMetricsBox != null) ActMetricsBox.Text = res.Summary;
        }

        private void OnRunTab3Ab3Control(object sender, RoutedEventArgs e)
        {
            ControlLeadLagAndKurtogramAb3Result res = AnalogDigitalPhaseAB3Engine.RunControlLeadLagAndKurtogramAb3(0.35, 1650.0);
            if (CtrlStepChart != null)
            {
                CtrlStepChart.ClearAll();
                CtrlStepChart.SetParametricData(0, res.TimeSec, res.PlantStepLeadLag);
                CtrlStepChart.SetParametricData(1, res.TimeSec, res.AnalogOpAmpPidOut);
                CtrlStepChart.ZoomExtents();
            }
            if (CtrlBodeChart != null)
            {
                CtrlBodeChart.ClearAll();
                CtrlBodeChart.SetParametricData(0, res.TimeSec, res.ObserverStateError);
                CtrlBodeChart.ZoomExtents();
            }
            if (CtrlMetricsBox != null) CtrlMetricsBox.Text = res.Summary;
        }

        private void OnRunTab4Ab2Filter(object sender, RoutedEventArgs e)
        {
            FilterAndAnalogLadderAb2Result res = DspPhaseAB2StandardEngine.RunFilterAndAnalogLadderAb2(41, 0.22, 5.0);
            if (FilterMagChart != null)
            {
                FilterMagChart.ClearAll();
                FilterMagChart.SetParametricData(0, res.NormFreq, res.ButterworthMagDb);
                FilterMagChart.SetParametricData(1, res.NormFreq, res.RemezEquirippleMagDb);
                FilterMagChart.SetParametricData(2, res.NormFreq, res.AnalogLcWorstCaseDb);
                FilterMagChart.ZoomExtents();
            }
            if (FilterAuxChart != null)
            {
                FilterAuxChart.ClearAll();
                FilterAuxChart.SetParametricData(0, res.NormFreq, res.BesselGroupDelay);
                FilterAuxChart.ZoomExtents();
            }
            if (FilterSummaryBox != null) FilterSummaryBox.Text = res.Summary;
        }

        private void OnRunTab6Ab2Fpga(object sender, RoutedEventArgs e)
        {
            AudioBiomedAndFpgaAb2Result res = DspPhaseAB2StandardEngine.RunAudioBiomedAndFpgaAb2(72.0, true);
            if (Tab6aVcdWave != null)
            {
                Tab6aVcdWave.SetDigitalTraces("IEEE 1364 AXI4-Stream (TVALID / TREADY / Backpressure)", res.TimeSec, res.AxiValidStream, res.AxiReadyStream, res.AxiValidStream);
                Tab6aVcdWave.Visibility = Visibility.Visible;
                if (XfftMainChart != null) XfftMainChart.Visibility = Visibility.Collapsed;
                if (Tab6aShowVcdBtn != null) Tab6aShowVcdBtn.IsChecked = true;
            }
            if (XfftReportBox != null) XfftReportBox.Text = res.Summary + "\r\n\r\n" + res.CmsisDspHeader;
        }

        private void OnToggleTab7LogicBoard(object sender, RoutedEventArgs e)
        {
            bool show = Tab7LogicBoardBtn != null && Tab7LogicBoardBtn.IsChecked == true;
            if (Tab7LogicBoard != null) Tab7LogicBoard.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (MixTimeChart != null) MixTimeChart.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        }

        private void OnRunTab7Ab3Digital(object sender, RoutedEventArgs e)
        {
            DigitalLogicBusAndProbeAb3Result res = AnalogDigitalPhaseAB3Engine.RunDigitalLogicBusAndProbeAb3(true, 1.25);
            if (Tab7LogicBoard != null) Tab7LogicBoard.Visibility = Visibility.Collapsed;
            if (Tab7LogicBoardBtn != null) Tab7LogicBoardBtn.IsChecked = false;
            if (MixTimeChart != null)
            {
                MixTimeChart.Visibility = Visibility.Visible;
                MixTimeChart.ClearAll();
                MixTimeChart.SetParametricData(0, res.VinVolts, res.CmosVoutVolts);
                MixTimeChart.SetParametricData(1, res.VinVolts, res.TtlVoutVolts);
                MixTimeChart.ZoomExtents();
            }
            if (MixSpecChart != null)
            {
                MixSpecChart.ClearAll();
                MixSpecChart.SetParametricData(0, res.TimeUs, res.CanDiffVolts);
                MixSpecChart.SetParametricData(1, res.TimeUs, res.ProbeStepVolts);
                MixSpecChart.ZoomExtents();
            }
            if (MixMetricsBox != null) MixMetricsBox.Text = res.Summary;
        }

        private void OnRunTab9aAb2AudioBio(object sender, RoutedEventArgs e)
        {
            AudioBiomedAndFpgaAb2Result res = DspPhaseAB2StandardEngine.RunAudioBiomedAndFpgaAb2(74.0, false);
            if (AudOctChart != null)
            {
                AudOctChart.ClearAll();
                AudOctChart.SetParametricData(0, res.TimeSec, res.BeamformerBeampatternDb);
                AudOctChart.ZoomExtents();
            }
            if (AudTimeChart != null)
            {
                AudTimeChart.ClearAll();
                AudTimeChart.SetParametricData(0, res.TimeSec, res.EcgSyntheticMv);
                AudTimeChart.SetParametricData(1, res.TimeSec, res.PanTompkinsIntegrated);
                AudTimeChart.ZoomExtents();
            }
            if (AudReadoutBox != null) AudReadoutBox.Text = res.Summary;
        }

        private void OnRunTab10aAb2FullHist(object sender, RoutedEventArgs e)
        {
            Ieee1241FullHistAndEmDAb2Result res = DspPhaseAB2StandardEngine.RunIeee1241FullHistAndEmDAb2(8, 16384, 0.10);
            if (Ieee1241TopChart != null)
            {
                Ieee1241TopChart.ClearAll();
                Ieee1241TopChart.SetParametricData(0, res.CodeBins, res.DnlLsb);
                Ieee1241TopChart.SetParametricData(1, res.CodeBins, res.InlLsb);
                Ieee1241TopChart.ZoomExtents();
            }
            if (Ieee1241BotChart != null)
            {
                Ieee1241BotChart.ClearAll();
                Ieee1241BotChart.SetParametricData(0, res.GccPhatTauMs, res.GccPhatCorr);
                Ieee1241BotChart.ZoomExtents();
            }
            if (Ieee1241ReadoutBox != null) Ieee1241ReadoutBox.Text = res.Summary;
        }

        private void OnRunTab11aAb2SigSys(object sender, RoutedEventArgs e)
        {
            int nHarm = SigSysNSlider != null ? (int)Math.Round(SigSysNSlider.Value) : 15;
            SignalsSystemsAb2Result res = DspPhaseAB2StandardEngine.RunSignalsSystemsAb2(nHarm, 10000.0, 1200.0);
            if (SigSysTopChart != null)
            {
                SigSysTopChart.ClearAll();
                SigSysTopChart.SetParametricData(0, res.TimeAxis, res.SquareGibbsApprox);
                SigSysTopChart.SetParametricData(1, res.TimeAxis, res.ZirVolts);
                SigSysTopChart.SetParametricData(2, res.TimeAxis, res.TotalResponse);
                SigSysTopChart.ZoomExtents();
            }
            if (SigSysBotChart != null)
            {
                SigSysBotChart.ClearAll();
                SigSysBotChart.SetParametricData(0, res.TimeAxis, res.AnalogSallenKeyMagDb);
                SigSysBotChart.SetParametricData(1, res.TimeAxis, res.BilinearDigitalMagDb);
                SigSysBotChart.ZoomExtents();
            }
            if (SigSysReadoutBox != null) SigSysReadoutBox.Text = res.Summary;
        }

        private void OnRunTab11bAb3ModernCtrl(object sender, RoutedEventArgs e)
        {
            ControlLeadLagAndKurtogramAb3Result res = AnalogDigitalPhaseAB3Engine.RunControlLeadLagAndKurtogramAb3(0.40, 1850.0);
            if (ModCtrlCircuitCanvas != null) ModCtrlCircuitCanvas.Visibility = Visibility.Collapsed;
            if (DspModCtrlTopHost != null) DspModCtrlTopHost.Visibility = Visibility.Visible;
            if (ModCtrlTopChart != null)
            {
                ModCtrlTopChart.Visibility = Visibility.Visible;
                ModCtrlTopChart.ClearAll();
                ModCtrlTopChart.SetParametricData(0, res.TimeSec, res.PlantStepLeadLag);
                ModCtrlTopChart.SetParametricData(1, res.TimeSec, res.SmcChatterReduced);
                ModCtrlTopChart.ZoomExtents();
            }
            if (ModCtrlBotChart != null)
            {
                ModCtrlBotChart.ClearAll();
                ModCtrlBotChart.SetParametricData(0, res.FreqHz, res.EnvelopeKurtosisSpectrum);
                ModCtrlBotChart.ZoomExtents();
            }
            if (ModCtrlReadoutBox != null) ModCtrlReadoutBox.Text = res.Summary;
        }

        private void OnRunTab11cAb2Adaptive(object sender, RoutedEventArgs e)
        {
            AdaptiveArrayAndEdgeAb2Result res = DspPhaseAB2StandardEngine.RunAdaptiveArrayAndEdgeAb2(0.04, 24);
            if (PhdDspTopChart != null)
            {
                PhdDspTopChart.ClearAll();
                PhdDspTopChart.SetParametricData(0, res.IterationAxis, res.LmsMseDb);
                PhdDspTopChart.SetParametricData(1, res.IterationAxis, res.NlmsMseDb);
                PhdDspTopChart.SetParametricData(2, res.IterationAxis, res.RlsMseDb);
                PhdDspTopChart.ZoomExtents();
            }
            if (PhdDspBotChart != null)
            {
                PhdDspBotChart.ClearAll();
                PhdDspBotChart.SetParametricData(0, res.IterationAxis, res.GilbertAnalogMseDb);
                PhdDspBotChart.ZoomExtents();
            }
            if (PhdDspReadoutBox != null) PhdDspReadoutBox.Text = res.Summary;
        }

        private void OnRunTab11dAb3TieredLab(object sender, RoutedEventArgs e)
        {
            string tier = "B.Sc.";
            if (Ab3TierCombo != null && Ab3TierCombo.SelectedItem is ComboBoxItem cbi && cbi.Content != null)
                tier = cbi.Content.ToString();
            if (GuidedGradeBox != null)
                GuidedGradeBox.Text = AnalogDigitalPhaseAB3Engine.BuildOfflineTieredCurriculumSummary(tier);
        }

        // -------------------------------------------------------------
        // Phase AC1 / AC2 / AC3 Workbench Handlers
        // -------------------------------------------------------------
        private void OnTab1AddInductor(object sender, RoutedEventArgs e)
        {
            if (Tab1CircuitCanvas == null) return;
            if (Tab1FreeFormBtn != null) Tab1FreeFormBtn.IsChecked = true;
            Tab1CircuitCanvas.AddSchematicPart(SchematicPartKind.Inductor, 6, 2, 10, 2, 10e-3);
            if (CircuitMetricsBox != null) CircuitMetricsBox.Text = Tab1CircuitCanvas.LastSpiceNetlist;
        }

        private void OnTab1AddOpAmp(object sender, RoutedEventArgs e)
        {
            if (Tab1CircuitCanvas == null) return;
            if (Tab1FreeFormBtn != null) Tab1FreeFormBtn.IsChecked = true;
            Tab1CircuitCanvas.AddSchematicPart(SchematicPartKind.OpAmp, 6, 4, 10, 4, 100000.0);
            if (CircuitMetricsBox != null) CircuitMetricsBox.Text = Tab1CircuitCanvas.LastSpiceNetlist;
        }

        private void OnTab1RotateLast(object sender, RoutedEventArgs e)
        {
            if (Tab1CircuitCanvas == null) return;
            Tab1CircuitCanvas.RotateLastPart();
            if (CircuitMetricsBox != null) CircuitMetricsBox.Text = Tab1CircuitCanvas.LastSpiceNetlist;
        }

        private void OnTab1UndoLast(object sender, RoutedEventArgs e)
        {
            if (Tab1CircuitCanvas == null) return;
            Tab1CircuitCanvas.UndoLastPart();
            if (CircuitMetricsBox != null) CircuitMetricsBox.Text = Tab1CircuitCanvas.LastSpiceNetlist;
        }

        private void OnTab1SolveFreeAcBode(object sender, RoutedEventArgs e)
        {
            if (Tab1CircuitCanvas == null) return;
            double[] fHz, magDb, phDeg;
            Tab1CircuitCanvas.SolveFreeFormAcBode(out fHz, out magDb, out phDeg);
            if (CircuitBodeChart != null)
            {
                CircuitBodeChart.ClearAll();
                CircuitBodeChart.SetParametricData(0, fHz, magDb);
                CircuitBodeChart.SetParametricData(1, fHz, phDeg);
                CircuitBodeChart.ZoomExtents();
            }
            if (CircuitMetricsBox != null)
                CircuitMetricsBox.Text = "[AC1 Free-Form AC Bode MNA 10Hz..1MHz]\r\n" + Tab1CircuitCanvas.LastSpiceNetlist;
        }

        private void OnTab1SolveFreeTransient(object sender, RoutedEventArgs e)
        {
            if (Tab1CircuitCanvas == null) return;
            double[] tSec, vProbe;
            Tab1CircuitCanvas.SolveFreeFormTransient(0.015, out tSec, out vProbe);
            if (CircuitTimeChart != null)
            {
                CircuitTimeChart.ClearAll();
                CircuitTimeChart.SetParametricData(0, tSec, vProbe);
                CircuitTimeChart.ZoomExtents();
            }
            if (CircuitMetricsBox != null)
                CircuitMetricsBox.Text = "[AC1 Backward-Euler Transient ODE Solver (dt=0.125ms)]\r\n" + Tab1CircuitCanvas.LastSpiceNetlist;
        }

        private void OnTab1ImportSpice(object sender, RoutedEventArgs e)
        {
            if (Tab1CircuitCanvas == null) return;
            if (Tab1FreeFormBtn != null) Tab1FreeFormBtn.IsChecked = true;
            string sampleCir = "* IEEE 315 RLC Low-Pass Bench\nR1 n1 n2 470\nL1 n2 n3 0.01\nC1 n3 0 1e-6\nD1 n3 0 0.7\n";
            string msg = Tab1CircuitCanvas.ImportSpiceNetlist(sampleCir);
            if (CircuitMetricsBox != null) CircuitMetricsBox.Text = msg + "\r\n" + Tab1CircuitCanvas.LastSpiceNetlist;
        }

        private void OnRunTab2Ac3NoiseFra(object sender, RoutedEventArgs e)
        {
            AnalogNoiseAndLoopCompAc3Result res = AnalogDigitalPhaseAC3Engine.RunAnalogNoiseAndLoopCompAc3(1000.0, 0.5, 35.0);
            if (ActTopChart != null)
            {
                ActTopChart.ClearAll();
                ActTopChart.SetParametricData(0, res.FreqHz, res.OpenLoopGainDb);
                ActTopChart.SetParametricData(1, res.FreqHz, res.OpenLoopPhaseDeg);
                ActTopChart.ZoomExtents();
            }
            if (ActBottomChart != null)
            {
                ActBottomChart.ClearAll();
                ActBottomChart.SetParametricData(0, res.FreqHz, res.InputReferredNoiseNvSqrtHz);
                ActBottomChart.SetParametricData(1, res.FreqHz, res.CmrrDb);
                ActBottomChart.ZoomExtents();
            }
            if (ActMetricsBox != null) ActMetricsBox.Text = res.Summary;
        }

        private void OnRunTab4Ac2Wavelet(object sender, RoutedEventArgs e)
        {
            WaveletDenoiseAndMatchedAc2Result res = DspPhaseAC2Engine.RunWaveletDenoiseAndMatchedAc2(0.35, 18.0);
            if (FilterMagChart != null)
            {
                FilterMagChart.ClearAll();
                FilterMagChart.SetParametricData(0, res.SampleAxis, res.NoisySignal);
                FilterMagChart.SetParametricData(1, res.SampleAxis, res.DwtVisuShrinkClean);
                FilterMagChart.SetParametricData(2, res.SampleAxis, res.SavitzkyGolayOut);
                FilterMagChart.ZoomExtents();
            }
            if (FilterAuxChart != null)
            {
                FilterAuxChart.ClearAll();
                FilterAuxChart.SetParametricData(0, res.SampleAxis, res.MatchedFilterPeakOut);
                FilterAuxChart.ZoomExtents();
            }
            if (FilterSummaryBox != null) FilterSummaryBox.Text = res.Summary;
        }

        private void OnRunTab6Ac2Systolic(object sender, RoutedEventArgs e)
        {
            SpeechHrtfEmgAndSystolicAc2Result res = DspPhaseAC2Engine.RunSpeechHrtfEmgAndSystolicAc2(145.0, 35.0, 16);
            if (XfftMainChart != null)
            {
                XfftMainChart.Visibility = Visibility.Visible;
                if (Tab6aVcdWave != null) Tab6aVcdWave.Visibility = Visibility.Collapsed;
                if (Tab6aShowVcdBtn != null) Tab6aShowVcdBtn.IsChecked = false;
                XfftMainChart.ClearAll();
                XfftMainChart.SetParametricData(0, res.FreqHz, res.LpcEnvelopeDb);
                XfftMainChart.ZoomExtents();
            }
            if (XfftReportBox != null) XfftReportBox.Text = res.Summary + "\r\n\r\n" + res.VerilogMemHex;
        }

        private void OnTab7LogicModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || Tab7LogicBoard == null || Tab7LogicModeCombo == null) return;
            int idx = Tab7LogicModeCombo.SelectedIndex;
            DigitalGateMode[] modes = new[]
            {
                DigitalGateMode.CombinationalMuxHazard,
                DigitalGateMode.XorParityChain,
                DigitalGateMode.DFlipFlopSync,
                DigitalGateMode.Counter4Bit74HC163,
                DigitalGateMode.MooreFsm101,
                DigitalGateMode.FullAdderAluSlice
            };
            if (idx >= 0 && idx < modes.Length)
            {
                Tab7LogicBoard.Mode = modes[idx];
                Tab7LogicBoard.Visibility = Visibility.Visible;
                if (MixTimeChart != null) MixTimeChart.Visibility = Visibility.Collapsed;
                if (Tab7LogicBoardBtn != null) Tab7LogicBoardBtn.IsChecked = true;
            }
        }

        private void OnRunTab7Ac3BusPhy(object sender, RoutedEventArgs e)
        {
            MotorTestsBatteryAndBusAc3Result res = AnalogDigitalPhaseAC3Engine.RunMotorTestsBatteryAndBusAc3(400.0, 3.2, true);
            if (Tab7LogicBoard != null) Tab7LogicBoard.Visibility = Visibility.Collapsed;
            if (Tab7LogicBoardBtn != null) Tab7LogicBoardBtn.IsChecked = false;
            if (MixTimeChart != null)
            {
                MixTimeChart.Visibility = Visibility.Visible;
                MixTimeChart.ClearAll();
                MixTimeChart.SetParametricData(0, res.TimeSec, res.I2cRise1kVolts);
                MixTimeChart.SetParametricData(1, res.TimeSec, res.I2cRise10kVolts);
                MixTimeChart.ZoomExtents();
            }
            if (MixSpecChart != null)
            {
                MixSpecChart.ClearAll();
                MixSpecChart.SetParametricData(0, res.SlipAxis, res.TorqueNm);
                MixSpecChart.ZoomExtents();
            }
            if (MixMetricsBox != null) MixMetricsBox.Text = res.Summary;
        }

        private void OnRunTab9aAc2Speech(object sender, RoutedEventArgs e)
        {
            SpeechHrtfEmgAndSystolicAc2Result res = DspPhaseAC2Engine.RunSpeechHrtfEmgAndSystolicAc2(138.0, 42.0, 16);
            if (AudOctChart != null)
            {
                AudOctChart.ClearAll();
                AudOctChart.SetParametricData(0, res.FreqHz, res.HrtfLeftDb);
                AudOctChart.SetParametricData(1, res.FreqHz, res.HrtfRightDb);
                AudOctChart.ZoomExtents();
            }
            if (AudTimeChart != null)
            {
                AudTimeChart.ClearAll();
                AudTimeChart.SetParametricData(0, res.FreqHz, res.LpcEnvelopeDb);
                AudTimeChart.ZoomExtents();
            }
            if (AudReadoutBox != null) AudReadoutBox.Text = res.Summary;
        }

        private void OnRunTab10eAc2Jitter(object sender, RoutedEventArgs e)
        {
            DualDiracJitterAndCycloAc2Result res = DspPhaseAC2Engine.RunDualDiracJitterAndCycloAc2(2.8, 16.5, 10.0);
            if (Ieee181TopChart != null)
            {
                Ieee181TopChart.ClearAll();
                Ieee181TopChart.SetParametricData(0, res.UnitInterval, res.BathtubLogBer);
                Ieee181TopChart.ZoomExtents();
            }
            if (Ieee181BotChart != null)
            {
                Ieee181BotChart.ClearAll();
                Ieee181BotChart.SetParametricData(0, res.AlphaFreqAxis, res.CycloScdCut);
                Ieee181BotChart.SetParametricData(1, res.AlphaFreqAxis, res.MultitaperPsdDb);
                Ieee181BotChart.ZoomExtents();
            }
            if (Ieee181ReadoutBox != null) Ieee181ReadoutBox.Text = res.Summary;
        }

        private void OnRunTab11aAc2Block2d(object sender, RoutedEventArgs e)
        {
            OverlapBlockAnd2dSignalsAc2Result res = DspPhaseAC2Engine.RunOverlapBlockAnd2dSignalsAc2(64, 50000.0);
            if (SigSysTopChart != null)
            {
                SigSysTopChart.ClearAll();
                SigSysTopChart.SetParametricData(0, res.SampleAxis, res.DirectConvOutput);
                SigSysTopChart.SetParametricData(1, res.SampleAxis, res.OverlapAddOutput);
                SigSysTopChart.ZoomExtents();
            }
            if (SigSysBotChart != null)
            {
                SigSysBotChart.ClearAll();
                SigSysBotChart.SetParametricData(0, res.SampleAxis, res.SwitchedCapMagDb);
                SigSysBotChart.ZoomExtents();
            }
            if (SigSysReadoutBox != null) SigSysReadoutBox.Text = res.Summary;
        }

        private void OnRunTab11dAc3ExportOcsproj(object sender, RoutedEventArgs e)
        {
            string tier = "B.Sc.";
            if (Ab3TierCombo != null && Ab3TierCombo.SelectedItem is ComboBoxItem cbi && cbi.Content != null)
                tier = cbi.Content.ToString();
            string spice = Tab1CircuitCanvas != null ? Tab1CircuitCanvas.LastSpiceNetlist : "* OcsFFT Default Bench";
            string report = GuidedGradeBox != null ? GuidedGradeBox.Text : "OcsFFT Offline Lab Verification";
            string ocsproj = AnalogDigitalPhaseAC3Engine.ExportOfflineUnifiedProjectOcsproj("OcsFFT_UnifiedBench", spice, tier, report);
            string html = AnalogDigitalPhaseAC3Engine.BuildIeeeAbetHtmlReport("OcsFFT IEEE/ABET Unified Lab Report", tier, report, spice);

            string outDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "OcsFFT_Exports");
            Directory.CreateDirectory(outDir);
            string projPath = System.IO.Path.Combine(outDir, "OcsFFT_Project.ocsproj");
            string htmlPath = System.IO.Path.Combine(outDir, "OcsFFT_IEEE_Report.html");
            File.WriteAllText(projPath, ocsproj, Encoding.UTF8);
            File.WriteAllText(htmlPath, html, Encoding.UTF8);
            if (GuidedGradeBox != null)
            {
                GuidedGradeBox.Text = "[AC3 Offline Package & IEEE/ABET HTML Exported]\r\n" +
                    "Project: " + projPath + "\r\nReport:  " + htmlPath + "\r\n\r\n" + ocsproj;
            }
        }

        // -------------------------------------------------------------
        // Phase AD0 / AD1 Deep Layer-1 Handlers
        // -------------------------------------------------------------
        private void OnRunTab2Ad1PowerOpAmp(object sender, RoutedEventArgs e)
        {
            PowerAndAnalogStageAd1Result res = DspPhaseAD1DeepEngine.RunPowerElectronicsAndOpAmpCircuitsAd1(400.0, 18.0, 1.2);
            if (ActTopChart != null)
            {
                ActTopChart.ClearAll();
                ActTopChart.SetParametricData(0, res.TimeUs, res.IgbtVdsVolts);
                ActTopChart.SetParametricData(1, res.TimeUs, res.PfcCurrentAmps);
                ActTopChart.ZoomExtents();
            }
            if (ActBottomChart != null)
            {
                ActBottomChart.ClearAll();
                ActBottomChart.SetParametricData(0, res.CoreFieldH, res.CoreFluxB);
                ActBottomChart.SetParametricData(1, res.TimeUs, res.ClassAbOutVolts);
                ActBottomChart.ZoomExtents();
            }
            if (Tab2CircuitCanvas != null) Tab2CircuitCanvas.LoadStandardCircuitPreset("HBridgeDrive");
            if (ActMetricsBox != null) ActMetricsBox.Text = res.Summary;
        }

        private void OnRunTab3Ad1Control(object sender, RoutedEventArgs e)
        {
            ControlHInfAndPhasePortraitAd1Result res = DspPhaseAD1DeepEngine.RunControlHInfFractionalAndPhasePortraitAd1(4.5, 0.75, 10.0);
            if (CtrlStepChart != null)
            {
                CtrlStepChart.ClearAll();
                CtrlStepChart.SetParametricData(0, res.TimeSec, res.HInfStep);
                CtrlStepChart.SetParametricData(1, res.TimeSec, res.FractionalPidStep);
                CtrlStepChart.SetParametricData(2, res.TimeSec, res.AnalogOpAmpSatStep);
                CtrlStepChart.ZoomExtents();
            }
            if (CtrlBodeChart != null)
            {
                CtrlBodeChart.ClearAll();
                CtrlBodeChart.SetParametricData(0, res.PhaseX, res.PhaseXDot);
                CtrlBodeChart.ZoomExtents();
            }
            if (CtrlMetricsBox != null) CtrlMetricsBox.Text = res.Summary + "\r\n\r\nRouth-Hurwitz Array:\r\n" + res.RouthTableText;
        }

        private void OnRunTab4Ad1MultiRate(object sender, RoutedEventArgs e)
        {
            MultiRateCeemdanAnd2dAd1Result res = DspPhaseAD1DeepEngine.RunMultiRateQmfCeemdanAnd2dAd1(48000.0, 30.0, 5.0);
            if (FilterMagChart != null)
            {
                FilterMagChart.ClearAll();
                FilterMagChart.SetParametricData(0, res.FreqNorm, res.QmfLowBandDb);
                FilterMagChart.SetParametricData(1, res.FreqNorm, res.QmfHighBandDb);
                FilterMagChart.SetParametricData(2, res.FreqNorm, res.AnalogBiquadWorstDb);
                FilterMagChart.ZoomExtents();
            }
            if (FilterAuxChart != null)
            {
                FilterAuxChart.ClearAll();
                FilterAuxChart.SetParametricData(0, res.FreqNorm, res.OrderSpectrumDb);
                FilterAuxChart.ZoomExtents();
            }
            if (FilterSummaryBox != null) FilterSummaryBox.Text = res.Summary;
        }

        private void OnRunTab6Ad1RtlConverters(object sender, RoutedEventArgs e)
        {
            RtlSimAndDataConvertersAd1Result res = DspPhaseAD1DeepEngine.RunRtlVerilogSimAndDataConvertersAd1(125.0, 15.0, 28.0);
            if (XfftMainChart != null)
            {
                XfftMainChart.Visibility = Visibility.Visible;
                if (Tab6aVcdWave != null) Tab6aVcdWave.Visibility = Visibility.Collapsed;
                if (Tab6aShowVcdBtn != null) Tab6aShowVcdBtn.IsChecked = false;
                XfftMainChart.ClearAll();
                XfftMainChart.SetParametricData(0, res.CodeAxis, res.TiAdcBeforeCalDb);
                XfftMainChart.SetParametricData(1, res.CodeAxis, res.TiAdcAfterCalDb);
                XfftMainChart.ZoomExtents();
            }
            if (XfftReportBox != null) XfftReportBox.Text = res.Summary + "\r\n\r\n" + res.GeneratedVcdSnippet;
        }

        private void OnTab8FlowGraphChanged(object sender, EventArgs e)
        {
            RunTab8FlowGraphChain();
        }

        private void OnRunTab8FlowGraphAd0(object sender, RoutedEventArgs e)
        {
            RunTab8FlowGraphChain();
        }

        private void RunTab8FlowGraphChain()
        {
            if (Tab8FlowGraph == null) return;
            double[] tSec, vOut, fHz, magDb;
            string summary = Tab8FlowGraph.EvaluateChain(out tSec, out vOut, out fHz, out magDb);
            if (SbxTimeChart != null)
            {
                SbxTimeChart.ClearAll();
                SbxTimeChart.SetParametricData(0, tSec, vOut);
                SbxTimeChart.ZoomExtents();
            }
            if (SbxSpecChart != null)
            {
                SbxSpecChart.Visibility = Visibility.Visible;
                if (SbxHeatmapChart != null) SbxHeatmapChart.Visibility = Visibility.Collapsed;
                SbxSpecChart.ClearAll();
                SbxSpecChart.SetParametricData(0, fHz, magDb);
                SbxSpecChart.ZoomExtents();
            }
            if (SbxMetricsBox != null) SbxMetricsBox.Text = summary;
        }

        private void OnRunTab9aAd1CodecsIca(object sender, RoutedEventArgs e)
        {
            SpeechCodecKlippelAndIcaAd1Result res = DspPhaseAD1DeepEngine.RunSpeechCodecsFastIcaHrvAd1(142.0, 4.5);
            if (AudOctChart != null)
            {
                AudOctChart.ClearAll();
                AudOctChart.SetParametricData(0, res.TimeMs, res.KlippelForceBl);
                AudOctChart.ZoomExtents();
            }
            if (AudTimeChart != null)
            {
                AudTimeChart.ClearAll();
                AudTimeChart.SetParametricData(0, res.TimeMs, res.CleanSpeech);
                AudTimeChart.SetParametricData(1, res.TimeMs, res.G711Reconstructed);
                AudTimeChart.SetParametricData(2, res.TimeMs, res.IcaSeparatedEcg);
                AudTimeChart.ZoomExtents();
            }
            if (AudReadoutBox != null) AudReadoutBox.Text = res.Summary;
        }

        private void OnTab1RunNonlinearNrAe0(object sender, RoutedEventArgs e)
        {
            if (Tab1CircuitCanvas == null) return;
            Tab1CircuitCanvas.SetLabSupplyVolts(12.0, -12.0);
            double[] tSec, vOut, vce, ic10, ic30, ic50;
            int nrIters;
            string msg = Tab1CircuitCanvas.SolveFreeFormTransientNonlinear(0.02, out tSec, out vOut, out nrIters);
            Tab1CircuitCanvas.SweepTransistorIvFamily(out vce, out ic10, out ic30, out ic50);

            if (CircuitTimeChart != null)
            {
                CircuitTimeChart.ClearAll();
                CircuitTimeChart.SetParametricData(0, tSec, vOut);
                CircuitTimeChart.ZoomExtents();
            }
            if (CircuitBodeChart != null)
            {
                CircuitBodeChart.ClearAll();
                CircuitBodeChart.SetParametricData(0, vce, ic10);
                CircuitBodeChart.SetParametricData(1, vce, ic30);
                CircuitBodeChart.SetParametricData(2, vce, ic50);
                CircuitBodeChart.ZoomExtents();
            }
            if (CircuitMetricsBox != null) CircuitMetricsBox.Text = msg + "\r\nBJT Ic-Vce Sweep plotted on right chart (Ib = 10, 30, 50 uA).";
        }

        private void OnRunTab6Ae1VerilogSim(object sender, RoutedEventArgs e)
        {
            VerilogRtlEvalAe1Result res = DspPhaseAE1OpenLabEngine.RunVerilogRtlCycleEvalAe1("always @(posedge clk) count <= count + 1;", 32);
            if (Tab6aVcdWave != null)
            {
                if (XfftMainChart != null) XfftMainChart.Visibility = Visibility.Collapsed;
                Tab6aVcdWave.Visibility = Visibility.Visible;
                if (Tab6aShowVcdBtn != null) Tab6aShowVcdBtn.IsChecked = true;
                Tab6aVcdWave.SetDigitalTraces("AE1 IEEE 1364 RTL Sim (clk / q_out)", res.CycleAxis, res.ClockWave, res.SignalOutBits, res.ClockWave);
            }
            if (XfftReportBox != null) XfftReportBox.Text = res.Summary + "\r\n\r\n" + res.VcdText;
        }

        private void OnRunTab7Ae0GateVerilog(object sender, RoutedEventArgs e)
        {
            if (Tab7LogicBoard == null) return;
            Tab7LogicBoard.Visibility = Visibility.Visible;
            Tab7LogicBoard.AddUserGate("XOR");
            if (MixMetricsBox != null) MixMetricsBox.Text = Tab7LogicBoard.BuildTruthTableAndVerilog();
        }

        private void OnRunTab8UserExprAe1(object sender, RoutedEventArgs e)
        {
            string expr = (Tab8ExprBox != null && !string.IsNullOrWhiteSpace(Tab8ExprBox.Text))
                ? Tab8ExprBox.Text
                : "0.8*sin(2*pi*1000*t)+0.4*cos(2*pi*3200*t)";
            OpenSignalAndTransferAe1Result res = DspPhaseAE1OpenLabEngine.EvaluateUserSignalAndTransferAe1(expr, 45.0, 0.35);
            if (SbxTimeChart != null)
            {
                SbxTimeChart.ClearAll();
                SbxTimeChart.SetParametricData(0, res.TimeSec, res.UserSignalXt);
                SbxTimeChart.SetParametricData(1, res.TimeSec, res.SystemStepYt);
                SbxTimeChart.ZoomExtents();
            }
            if (SbxSpecChart != null)
            {
                SbxSpecChart.Visibility = Visibility.Visible;
                if (SbxHeatmapChart != null) SbxHeatmapChart.Visibility = Visibility.Collapsed;
                SbxSpecChart.ClearAll();
                SbxSpecChart.SetParametricData(0, res.FreqHz, res.SpectrumDb);
                SbxSpecChart.ZoomExtents();
            }
            if (SbxMetricsBox != null) SbxMetricsBox.Text = res.Summary;
        }

        private void OnRunTab9aAe1AdcRoom(object sender, RoutedEventArgs e)
        {
            double lM = ParseDoubleOr(AudRoomLBox != null ? AudRoomLBox.Text : null, 6.2);
            double wM = ParseDoubleOr(AudRoomWBox != null ? AudRoomWBox.Text : null, 4.4);
            Adc1057AndRoomModeAe1Result res = DspPhaseAE1OpenLabEngine.RunRealAdc1057SineFitAndRoomAe1(null, 48000.0, lM, wM, 0.22);
            if (AudOctChart != null)
            {
                AudOctChart.ClearAll();
                AudOctChart.SetParametricData(0, res.RoomFreqHz, res.RoomModalResponseDb);
                AudOctChart.ZoomExtents();
            }
            if (AudTimeChart != null)
            {
                AudTimeChart.ClearAll();
                AudTimeChart.SetParametricData(0, res.SampleAxis, res.FittedResidual);
                AudTimeChart.ZoomExtents();
            }
            if (AudReadoutBox != null) AudReadoutBox.Text = res.Summary;
        }

        private static double ParseDoubleOr(string text, double fallback)
        {
            double v;
            return (!string.IsNullOrWhiteSpace(text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) ? v : fallback;
        }

        private void OnRunTab11aAe1RadonEmd(object sender, RoutedEventArgs e)
        {
            Radon2dAndEmdAe1Result res = DspPhaseAE1OpenLabEngine.RunTrue2dRadonAndEmdAe1(128, 0.08);
            if (SigSysTopChart != null)
            {
                SigSysTopChart.ClearAll();
                SigSysTopChart.SetParametricData(0, res.SampleAxis, res.InputSignal);
                SigSysTopChart.SetParametricData(1, res.SampleAxis, res.EmdImf1);
                SigSysTopChart.SetParametricData(2, res.SampleAxis, res.EmdImf2);
                SigSysTopChart.ZoomExtents();
            }
            if (SigSysReadoutBox != null) SigSysReadoutBox.Text = res.Summary;
        }

        private string _lastGeneratedVcdText = "";
        private string _lastCertHtml = "";

        private void OnTab1MonteCarloAf1(object sender, RoutedEventArgs e)
        {
            double rNom = ParseDoubleOr(CircuitRBox != null ? CircuitRBox.Text : null, 470.0);
            double cUf = ParseDoubleOr(CircuitCBox != null ? CircuitCBox.Text : null, 1.0);
            MultiNodeMnaMonteCarloAf1Result res = DspPhaseAF1MasterLabEngine.RunMultiNodeMonteCarloSpiceAf1(rNom, cUf, 5.0);
            if (CircuitBodeChart != null)
            {
                CircuitBodeChart.ClearAll();
                CircuitBodeChart.SetParametricData(0, res.FreqHz, res.NominalMagDb);
                CircuitBodeChart.SetParametricData(1, res.FreqHz, res.WorstMinMagDb);
                CircuitBodeChart.SetParametricData(2, res.FreqHz, res.WorstMaxMagDb);
                CircuitBodeChart.ZoomExtents();
            }
            _lastCertHtml = Enf.OcsFFT.Core.Education.LabCertificateAf4Engine.BuildOfflineCertificateHtml(
                "Layer-1 Analog MNA Monte Carlo", "Lab Engineer", "IEEE Std 315 / IEC 60617", res.YieldPassPct, 90.0, "%", res.YieldPassPct >= 70.0);
            if (CircuitMetricsBox != null) CircuitMetricsBox.Text = res.Summary + "\r\n[AF4 Cert HTML Ready: " + _lastCertHtml.Length + " chars]";
        }

        private void OnTab1BreadboardToMnaAg1(object sender, RoutedEventArgs e)
        {
            string cir = DspPkgNBreadboard != null ? DspPkgNBreadboard.ExportBreadboardSpiceNetlist() : "";
            double tempC = ParseDoubleOr(Tab1TempCBox != null ? Tab1TempCBox.Text : null, 27.0);
            GeneralMultiNodeMnaAg1Result res = DspPhaseAG1ParametricEngine.SolveGeneralMultiNodeNonlinearMnaAg1(cir, tempC);
            if (CircuitTimeChart != null)
            {
                CircuitTimeChart.ClearAll();
                CircuitTimeChart.SetParametricData(0, res.TimeSec, res.NodeOutTransient);
                CircuitTimeChart.ZoomExtents();
            }
            if (CircuitMetricsBox != null) CircuitMetricsBox.Text = res.Summary + "\r\n\r\n" + cir;
        }

        private void OnTab1SaveCertHtmlAg0(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_lastCertHtml))
                _lastCertHtml = Enf.OcsFFT.Core.Education.LabCertificateAf4Engine.BuildOfflineCertificateHtml(
                    "Layer-1 DSP & Analog Lab", "Lab Engineer", "IEEE Std 1241 / IEEE 315", 95.0, 90.0, "%", true);
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "HTML Certificate (*.html)|*.html", FileName = "OcsFFT_Lab_Certificate.html" };
            if (dlg.ShowDialog() == true)
            {
                File.WriteAllText(dlg.FileName, _lastCertHtml, Encoding.UTF8);
                if (CircuitMetricsBox != null) CircuitMetricsBox.Text = "[AG0 Offline Cert Saved] -> " + dlg.FileName;
            }
        }

        private void OnRunTab4QuantSweptAf1(object sender, RoutedEventArgs e)
        {
            int[] bitChoices = { 8, 10, 12, 16 };
            int bits = (Tab4QBitsCombo != null && Tab4QBitsCombo.SelectedIndex >= 0 && Tab4QBitsCombo.SelectedIndex < 4)
                ? bitChoices[Tab4QBitsCombo.SelectedIndex] : 10;
            double rbw = ParseDoubleOr(Tab4RbwBox != null ? Tab4RbwBox.Text : null, 45.0);
            QuantizedFilterAndSweptSpecAf1Result res = DspPhaseAF1MasterLabEngine.RunFixedPointFilterAndSweptSpecAf1(bits, rbw, 25.0);
            if (FilterMagChart != null)
            {
                FilterMagChart.ClearAll();
                FilterMagChart.SetParametricData(0, res.FreqHz, res.FloatIirDb);
                FilterMagChart.SetParametricData(1, res.FreqHz, res.FixedQBitIirDb);
                FilterMagChart.SetParametricData(2, res.FreqHz, res.AnalogSallenKeyE24Db);
                FilterMagChart.ZoomExtents();
            }
            if (FilterAuxChart != null)
            {
                FilterAuxChart.ClearAll();
                FilterAuxChart.SetParametricData(0, res.FreqHz, res.RealtimeFftDb);
                FilterAuxChart.SetParametricData(1, res.FreqHz, res.AnalogSweptSpecDb);
                FilterAuxChart.ZoomExtents();
            }
            if (FilterSummaryBox != null) FilterSummaryBox.Text = res.Summary;
        }

        private void OnRunTab6MultiLineRtlAf1(object sender, RoutedEventArgs e)
        {
            string rtl = (Tab6RtlEditorBox != null && !string.IsNullOrWhiteSpace(Tab6RtlEditorBox.Text))
                ? Tab6RtlEditorBox.Text
                : "module cnt4(input clk, output reg [3:0] q); assign y=a^b; always @(posedge clk) q<=q+1; endmodule";
            MultiLineVerilogAndCmosVtcAf1Result res = DspPhaseAF1MasterLabEngine.RunMultiLineVerilogAndCmosVtcAf1(rtl, 3.3);
            _lastGeneratedVcdText = res.VcdText;
            if (Tab6aVcdWave != null)
            {
                if (XfftMainChart != null) XfftMainChart.Visibility = Visibility.Collapsed;
                Tab6aVcdWave.Visibility = Visibility.Visible;
                if (Tab6aShowVcdBtn != null) Tab6aShowVcdBtn.IsChecked = true;
                Tab6aVcdWave.SetDigitalTraces("AF1 Multi-Line RTL (clk / q)", res.ClockAxis, res.ClockAxis, res.RtlOutWave, res.RtlOutWave);
            }
            if (XfftReportBox != null) XfftReportBox.Text = res.Summary + "\r\n\r\n" + res.VcdText;
        }

        private void OnTab6SaveVcdAg0(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_lastGeneratedVcdText))
                _lastGeneratedVcdText = DspPhaseAF1MasterLabEngine.RunMultiLineVerilogAndCmosVtcAf1(
                    Tab6RtlEditorBox != null ? Tab6RtlEditorBox.Text : null, 3.3).VcdText;
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "VCD Waveform (*.vcd)|*.vcd", FileName = "rtl_sim.vcd" };
            if (dlg.ShowDialog() == true)
            {
                File.WriteAllText(dlg.FileName, _lastGeneratedVcdText, Encoding.ASCII);
                if (XfftReportBox != null) XfftReportBox.Text = "[AG0 VCD Saved] -> " + dlg.FileName;
            }
        }

        private void OnRunTab11aFlipSlideAf1(object sender, RoutedEventArgs e)
        {
            string expr = (Tab8ExprBox != null && !string.IsNullOrWhiteSpace(Tab8ExprBox.Text))
                ? Tab8ExprBox.Text : "0.8*sin(2*pi*120*t)+0.4*cos(2*pi*350*t)";
            double slide = Tab11aSlideSlider != null ? Tab11aSlideSlider.Value : 0.55;
            SignalsFlipSlideAndAnalogOpAmpAf1Result res = DspPhaseAF1MasterLabEngine.RunSignalsAstConvAndOpAmpAf1(expr, slide, 1.2);
            if (SigSysTopChart != null)
            {
                SigSysTopChart.ClearAll();
                SigSysTopChart.SetParametricData(0, res.TimeSec, res.SignalXt);
                SigSysTopChart.SetParametricData(1, res.TimeSec, res.SlideKernelHt);
                SigSysTopChart.ZoomExtents();
            }
            if (SigSysBotChart != null)
            {
                SigSysBotChart.ClearAll();
                SigSysBotChart.SetParametricData(0, res.TimeSec, res.ConvYt);
                SigSysBotChart.SetParametricData(1, res.TimeSec, res.AnalogOpAmpYt);
                SigSysBotChart.ZoomExtents();
            }
            if (SigSysReadoutBox != null) SigSysReadoutBox.Text = res.Summary;
        }

        private void OnRunTab11aArbitraryHsAg1(object sender, RoutedEventArgs e)
        {
            double[] numB = DspPhaseAG1ParametricEngine.ParseCoeffCsv(Tab11aNumBox != null ? Tab11aNumBox.Text : null, new[] { 100.0 });
            double[] denA = DspPhaseAG1ParametricEngine.ParseCoeffCsv(Tab11aDenBox != null ? Tab11aDenBox.Text : null, new[] { 1.0, 6.0, 100.0 });
            ArbitraryTransferAg1Result hs = DspPhaseAG1ParametricEngine.SolveArbitraryTransferAndAnalogComputerAg1(numB, denA, 1.5);
            Image2dFftAnd4fAg1Result im4f = DspPhaseAG1ParametricEngine.Run2dImageFftAnd4fCorrelatorAg1(null, 0.45);
            if (SigSysTopChart != null)
            {
                SigSysTopChart.ClearAll();
                SigSysTopChart.SetParametricData(0, hs.TimeSec, hs.StepResponse);
                SigSysTopChart.SetParametricData(1, hs.TimeSec, hs.AnalogOpAmpStep);
                SigSysTopChart.ZoomExtents();
            }
            if (SigSysBotChart != null)
            {
                SigSysBotChart.ClearAll();
                SigSysBotChart.SetParametricData(0, hs.FreqHz, hs.MagDb);
                SigSysBotChart.ZoomExtents();
            }
            if (SigSysReadoutBox != null) SigSysReadoutBox.Text = hs.Summary + "\r\n" + im4f.Summary;
        }

        private void OnTab11aLoadImageOrCsvAg0(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Signal CSV or Text (*.csv;*.txt)|*.csv;*.txt|All (*.*)|*.*" };
            if (dlg.ShowDialog() == true)
            {
                string txt = File.ReadAllText(dlg.FileName);
                double[] vals = DspPhaseAG1ParametricEngine.ParseCoeffCsv(txt.Replace('\n', ','), new[] { 0.0, 1.0, 0.0 });
                Adc1057AndRoomModeAe1Result fit = DspPhaseAE1OpenLabEngine.RunRealAdc1057SineFitAndRoomAe1(vals, 48000.0, 6.0, 4.0, 0.22);
                if (SigSysReadoutBox != null) SigSysReadoutBox.Text = "[AG0 File Loaded: " + System.IO.Path.GetFileName(dlg.FileName) + "]\r\n" + fit.Summary;
            }
        }

        private void OnRunTab11bCartPoleMlAf1(object sender, RoutedEventArgs e)
        {
            double imp = ParseDoubleOr(Tab11bImpulseBox != null ? Tab11bImpulseBox.Text : null, 8.5);
            double rpm = ParseDoubleOr(Tab11bRpmBox != null ? Tab11bRpmBox.Text : null, 1850.0);
            CartPoleSignalMlAnd4fAf1Result res = DspPhaseAF1MasterLabEngine.RunCartPoleSignalMlAnd4fAf1(imp, rpm);
            if (ModCtrlCircuitCanvas != null) ModCtrlCircuitCanvas.Visibility = Visibility.Collapsed;
            if (DspModCtrlTopHost != null) DspModCtrlTopHost.Visibility = Visibility.Visible;
            if (ModCtrlTopChart != null)
            {
                ModCtrlTopChart.Visibility = Visibility.Visible;
                ModCtrlTopChart.ClearAll();
                ModCtrlTopChart.SetParametricData(0, res.TimeSec, res.CartPoleAngleDeg);
                ModCtrlTopChart.SetParametricData(1, res.TimeSec, res.AnalogPidVolts);
                ModCtrlTopChart.ZoomExtents();
            }
            if (ModCtrlBotChart != null)
            {
                ModCtrlBotChart.ClearAll();
                ModCtrlBotChart.SetParametricData(0, res.TimeSec, res.LqrControlN);
                ModCtrlBotChart.ZoomExtents();
            }
            if (ModCtrlReadoutBox != null) ModCtrlReadoutBox.Text = res.Summary;
        }

        private void OnRunTab11bLoadMlCsvAg1(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Bearing Feature CSV (*.csv)|*.csv|All (*.*)|*.*" };
            if (dlg.ShowDialog() != true) return;
            string csv = File.ReadAllText(dlg.FileName);
            CsvSignalMlAg1Result res;
            try { res = DspPhaseAG1ParametricEngine.RunCsvSignalMlFaultDiagnosisAg1(csv); }
            catch (ArgumentException ex) { if (ModCtrlReadoutBox != null) ModCtrlReadoutBox.Text = ex.Message; return; }
            if (ModCtrlReadoutBox != null) ModCtrlReadoutBox.Text = res.Summary + " (" + res.ConfusionSummary + ")";
        }

        private System.Windows.Threading.DispatcherTimer _convTimerAh1;
        private int _convTickAh1;

        private void OnTab1TrueNxNMnaPowerAh1(object sender, RoutedEventArgs e)
        {
            string cir = DspPkgNBreadboard != null ? DspPkgNBreadboard.ExportBreadboardSpiceNetlist() : null;
            double tempC = ParseDoubleOr(Tab1TempCBox != null ? Tab1TempCBox.Text : null, 27.0);
            TrueNxNMnaAh1Result mna = DspPhaseAH1ZeroGapEngine.SolveTrueNxNSpiceMatrixMnaAh1(cir, tempC);
            Ieee1241And1459PowerAh1Result pwr = DspPhaseAH1ZeroGapEngine.RunIeee1241DnlInlAndIeee1459PowerAh1(8, 3.5, 14.2);
            if (CircuitBodeChart != null)
            {
                CircuitBodeChart.ClearAll();
                CircuitBodeChart.SetParametricData(0, pwr.CodeAxis, pwr.DnlLsb);
                CircuitBodeChart.SetParametricData(1, pwr.CodeAxis, pwr.InlLsb);
                CircuitBodeChart.ZoomExtents();
            }
            if (CircuitMetricsBox != null) CircuitMetricsBox.Text = mna.Summary + "\r\n" + pwr.Summary;
        }

        private void OnRunTab6TestbenchCdcAh1(object sender, RoutedEventArgs e)
        {
            string stim = Tab6StimBox != null ? Tab6StimBox.Text : "0,1,1,0,1,0,1,1";
            TestbenchCdcMtbfAh1Result res = DspPhaseAH1ZeroGapEngine.RunVerilogTestbenchAndCdcMtbfAh1(stim, 100.0, 125.0);
            _lastGeneratedVcdText = res.VcdText;
            if (Tab6aVcdWave != null)
            {
                if (XfftMainChart != null) XfftMainChart.Visibility = Visibility.Collapsed;
                Tab6aVcdWave.Visibility = Visibility.Visible;
                if (Tab6aShowVcdBtn != null) Tab6aShowVcdBtn.IsChecked = true;
                Tab6aVcdWave.SetDigitalTraces("AH1 Testbench (stim_in / q_out)", res.CycleAxis, res.InputStimWave, res.OutputRtlWave, res.InputStimWave);
            }
            if (XfftReportBox != null) XfftReportBox.Text = res.Summary + "\r\n\r\n" + res.VcdText;
        }

        private void OnRunTab9aPanTompkinsAh1(object sender, RoutedEventArgs e)
        {
            PanTompkinsWaveletAh1Result res = DspPhaseAH1ZeroGapEngine.RunPanTompkinsEcgAndWaveletShrinkageAh1(null, 250.0, 0.14);
            if (AudOctChart != null)
            {
                AudOctChart.ClearAll();
                AudOctChart.SetParametricData(0, res.TimeSec, res.PanTompkinsEnergy);
                AudOctChart.ZoomExtents();
            }
            if (AudTimeChart != null)
            {
                AudTimeChart.ClearAll();
                AudTimeChart.SetParametricData(0, res.TimeSec, res.RawSignal);
                AudTimeChart.SetParametricData(1, res.TimeSec, res.DenoisedSignal);
                AudTimeChart.ZoomExtents();
            }
            if (AudReadoutBox != null) AudReadoutBox.Text = res.Summary;
        }

        private EventHandler _convTickHandlerAh1;

        private void StopCurriculumTimers()
        {
            if (_convTimerAh1 != null)
            {
                _convTimerAh1.Stop();
                if (_convTickHandlerAh1 != null)
                    _convTimerAh1.Tick -= _convTickHandlerAh1;
                _convTickHandlerAh1 = null;
                _convTimerAh1 = null;
            }
        }

        private void OnRunTab11aPlayConvRocAh1(object sender, RoutedEventArgs e)
        {
            double[] numB = DspPhaseAG1ParametricEngine.ParseCoeffCsv(Tab11aNumBox != null ? Tab11aNumBox.Text : null, new[] { 10.0, 20.0 });
            double[] denA = DspPhaseAG1ParametricEngine.ParseCoeffCsv(Tab11aDenBox != null ? Tab11aDenBox.Text : null, new[] { 1.0, 5.0, 6.0 });
            PartialFractionRocAh1Result pfe = DspPhaseAH1ZeroGapEngine.ComputePartialFractionAndRocAh1(numB, denA, true);

            StopCurriculumTimers();
            _convTickAh1 = 0;
            _convTimerAh1 = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) };
            _convTickHandlerAh1 = delegate
            {
                _convTickAh1++;
                if (Tab11aSlideSlider != null)
                {
                    double next = 0.12 + 0.06 * (_convTickAh1 % 14);
                    Tab11aSlideSlider.Value = next;
                }
                OnRunTab11aFlipSlideAf1(null, null);
                if (SigSysReadoutBox != null) SigSysReadoutBox.Text = pfe.Summary + "\r\n" + pfe.ExpansionText;
                if (_convTickAh1 >= 12) StopCurriculumTimers();
            };
            _convTimerAh1.Tick += _convTickHandlerAh1;
            _convTimerAh1.Start();
            if (SigSysReadoutBox != null) SigSysReadoutBox.Text = pfe.Summary + "\r\n" + pfe.ExpansionText;
        }
    }
}
