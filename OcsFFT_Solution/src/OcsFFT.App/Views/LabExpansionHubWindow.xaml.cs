// =====================================================================
// ENF OcsFFT — App / Views / LabExpansionHubWindow.xaml.cs
// ---------------------------------------------------------------------
// Thin WPF workbench exposing LX-01..LX-30 engines. Supports opening as
// a unified Hub or as a focused standalone tool window per lab, with
// live ScopeTapHub integration when enabled.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Enf.OcsFFT.App.Robotics;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core.Analytics;
using Enf.OcsFFT.Core.Assistant;
using Enf.OcsFFT.Core.Audio;
using Enf.OcsFFT.Core.Education;
using Enf.OcsFFT.Core.Features;
using Enf.OcsFFT.Core.Health;
using Enf.OcsFFT.Core.Pipeline;
using Enf.OcsFFT.Core.Power;
using Enf.OcsFFT.Core.Rf;
using Enf.OcsFFT.Core.Robotics;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    public partial class LabExpansionHubWindow : Window
    {
        private static readonly string[] ToolTitles =
        {
            "Current & Battery Health Lab (LX-10 / LX-11)",
            "RF-Lite (Touchstone / TDR) & Filter Lab (LX-12 / LX-13 / LX-05)",
            "Offline AI Diagnostics (LX-20)",
            "Lab Guide & Assistant (LX-21 / LX-22)",
            "Robotics 2D/3D Simulator & PID (LX-30)",
            "Visual Pipeline Studio (LX-06)"
        };

        private readonly CanvasRobot2DRenderer _robot2D;
        private readonly Viewport3DRobotRenderer _robot3D;
        private readonly RobotSafetyProfile _robotSafety = new RobotSafetyProfile();
        private double[] _curJointsRad = { 0.4, -0.5 };
        private LabWizardSession _wizard = LabWizards.CreateBatterySafetyWizard();
        private readonly PipelineGraph _pipeline = new PipelineGraph();
        private int _nodeSeq;
        private string _pendingWireSourceId;
        private WiringCard _activeWiringCard = WiringCard.ShuntCurrentLab();

        private ScopeTapHub.Tap _liveTap;
        private readonly double[] _liveReadBuf = new double[16384];
        private readonly double[] _liveAuxBuf = new double[16384];
        private readonly DispatcherTimer _liveStatusTimer;
        private readonly List<FeatureSet> _capturedGolden = new List<FeatureSet>();
        private Baseline _customBaseline;
        private string _lastExportedFilterCode = "";

        public LabExpansionHubWindow() : this(0, false) { }

        public LabExpansionHubWindow(int initialTabIndex, bool singleToolMode)
        {
            InitializeComponent();
            TouchstoneInputBox.Text =
                "# MHz S RI R 50\n"
                + "0.5  0.80 -0.20  0.10 0.05  0.10 0.05  0.75 -0.15\n"
                + "1.0  0.70 -0.30  0.12 0.04  0.12 0.04  0.68 -0.22\n"
                + "5.0  0.50 -0.40  0.15 0.02  0.15 0.02  0.48 -0.35\n"
                + "10.0 0.25 -0.15  0.22 -0.05 0.22 -0.05 0.24 -0.12\n";

            _robot2D = new CanvasRobot2DRenderer(Robot2DCanvas);
            _robot3D = new Viewport3DRobotRenderer(Robot3DViewport);

            int idx = Math.Max(0, Math.Min(MainTabs.Items.Count - 1, initialTabIndex));
            MainTabs.SelectedIndex = idx;
            if (singleToolMode)
            {
                string title = idx < ToolTitles.Length ? ToolTitles[idx] : "OcsFFT Lab";
                Title = title;
                HeaderTitleText.Text = title;
                for (int i = 0; i < MainTabs.Items.Count; i++)
                {
                    if (MainTabs.Items[i] is TabItem ti)
                        ti.Visibility = Visibility.Collapsed;
                }
            }

            _liveStatusTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(500)
            };
            _liveStatusTimer.Tick += delegate { UpdateLiveStatusBanner(); };

            UpdateWizardText();
            Loaded += delegate
            {
                RenderWiringCardPreview(_activeWiringCard);
                UpdateRobotPreview();
                RedrawPipelineCanvas();
                UpdateLiveStatusBanner();
            };
            Closed += delegate
            {
                _liveStatusTimer.Stop();
                if (_liveTap != null)
                {
                    _liveTap.Dispose();
                    _liveTap = null;
                }
            };
        }

        private void EnsureTapSubscription(bool wantLive)
        {
            if (wantLive && _liveTap == null)
            {
                _liveTap = ScopeTapHub.Subscribe();
                _liveStatusTimer.Start();
            }
            else if (!wantLive && _liveTap != null)
            {
                _liveStatusTimer.Stop();
                _liveTap.Dispose();
                _liveTap = null;
            }
        }

        private int SelectedScopeChannelIndex()
        {
            int idx = LiveScopeChCombo != null ? LiveScopeChCombo.SelectedIndex : 0;
            return (idx >= 0 && idx < ScopeTapHub.Channels.Length) ? idx : 0;
        }

        private bool TryReadLiveScope(int chIdx, out double[] samples, out double sampleRateHz, out string unit, out string note)
        {
            samples = null;
            sampleRateHz = 0.0;
            unit = "V";
            note = "";
            if (UseLiveScopeCheck == null || UseLiveScopeCheck.IsChecked != true)
                return false;

            EnsureTapSubscription(true);
            ScopeTapRunHeader header = ScopeTapHub.Current;
            if (header == null || chIdx < 0 || chIdx >= ScopeTapHub.Channels.Length)
            {
                note = "Live Scope: invalid channel.";
                return false;
            }
            ScopeTapChannel ch = ScopeTapHub.Channels[chIdx];
            if (ch == null || ch.Written <= 0)
            {
                note = "Live Scope CH" + (chIdx + 1) + " has no samples yet (start Oscilloscope Run/Single).";
                return false;
            }

            int n = ch.SnapshotLatest(_liveReadBuf);
            if (n <= 0)
            {
                note = "Live Scope CH" + (chIdx + 1) + " snapshot empty.";
                return false;
            }

            samples = new double[n];
            Array.Copy(_liveReadBuf, samples, n);
            sampleRateHz = header.SampleRateHz > 0.0 ? header.SampleRateHz : 100000.0;
            unit = header.UnitOf(chIdx);
            note = "LIVE CH" + (chIdx + 1) + " (" + n + " smp @ "
                + (sampleRateHz / 1000.0).ToString("0.##", CultureInfo.InvariantCulture) + " kS/s, " + unit + ")";
            return true;
        }

        private void UpdateLiveStatusBanner()
        {
            if (GlobalStatusText == null) return;
            bool wantLive = UseLiveScopeCheck != null && UseLiveScopeCheck.IsChecked == true;
            if (!wantLive)
            {
                GlobalStatusText.Text = "Source: Synthetic demo (check 'Use Live Scope Stream' to tap hardware).";
                return;
            }
            EnsureTapSubscription(true);
            int chIdx = SelectedScopeChannelIndex();
            ScopeTapRunHeader h = ScopeTapHub.Current;
            ScopeTapChannel ch = (chIdx >= 0 && chIdx < ScopeTapHub.Channels.Length) ? ScopeTapHub.Channels[chIdx] : null;
            if (h != null && ch != null)
            {
                GlobalStatusText.Text = "LIVE CH" + (chIdx + 1)
                    + (h.Running ? " [RUNNING]" : " [HOLD]")
                    + " | fs=" + (h.SampleRateHz / 1000.0).ToString("0.##", CultureInfo.InvariantCulture) + " kS/s"
                    + " | Written=" + ch.Written.ToString("N0", CultureInfo.InvariantCulture);
            }
            else
            {
                GlobalStatusText.Text = "LIVE: Waiting for Oscilloscope session...";
            }
        }

        private void OnLiveScopeToggled(object sender, RoutedEventArgs e)
        {
            EnsureTapSubscription(UseLiveScopeCheck.IsChecked == true);
            UpdateLiveStatusBanner();
        }

        private void OnRefreshLiveScope(object sender, RoutedEventArgs e)
        {
            UpdateLiveStatusBanner();
        }

        private void OnMainTabChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            if (MainTabs.SelectedIndex == 0) RenderWiringCardPreview(_activeWiringCard);
            else if (MainTabs.SelectedIndex == 4) UpdateRobotPreview();
            else if (MainTabs.SelectedIndex == 5) RedrawPipelineCanvas();
        }

        // ---------------- Tab 1: Current & Health + Rendered Wiring Card ----------------

        private void OnRunCurrentHealth(object sender, RoutedEventArgs e)
        {
            if (SafetyConsentCheck.IsChecked != true)
            {
                CurrentHealthOutput.Text = "LOCKED (LX-07): Confirm external safety checklist before running lab.";
                return;
            }
            double shuntOhm;
            if (!double.TryParse(ShuntOhmBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out shuntOhm) || shuntOhm <= 0)
                shuntOhm = 0.1;
            double battV;
            if (!double.TryParse(BattVoltsBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out battV))
                battV = 3.7;
            bool hasDiv = DividerFuseCheck.IsChecked == true;

            double fs;
            double[] current;
            double[] voltage;
            string sourceLabel;
            int chIdx = SelectedScopeChannelIndex();
            double[] liveSamples;
            string unit, liveNote;
            if (TryReadLiveScope(chIdx, out liveSamples, out fs, out unit, out liveNote))
            {
                current = new double[liveSamples.Length];
                for (int i = 0; i < liveSamples.Length; i++)
                    current[i] = string.Equals(unit, "A", StringComparison.OrdinalIgnoreCase)
                        ? liveSamples[i]
                        : (liveSamples[i] / shuntOhm);

                double[] busSamples;
                double busFs;
                string busUnit, busNote;
                int busCh = chIdx == 0 ? 1 : 0;
                if (TryReadLiveScope(busCh, out busSamples, out busFs, out busUnit, out busNote) && busSamples.Length == current.Length)
                    voltage = busSamples;
                else
                {
                    voltage = new double[current.Length];
                    for (int i = 0; i < voltage.Length; i++) voltage[i] = battV;
                }
                sourceLabel = liveNote;
            }
            else
            {
                fs = 10000.0;
                current = new double[2000];
                voltage = new double[2000];
                for (int i = 0; i < current.Length; i++)
                {
                    double t = i / fs;
                    current[i] = t < 0.02 ? 0.05 : 0.25 + 1.5 * Math.Exp(-(t - 0.02) / 0.015);
                    voltage[i] = battV - 0.08 * current[i];
                }
                sourceLabel = string.IsNullOrEmpty(liveNote) ? "Synthetic demo step (10 kS/s)" : (liveNote + " — fallback to synthetic");
            }

            CurrentAnalysisResult cr = CurrentAnalysis.Analyze(current, fs, voltage, new CurrentAnalysisOptions
            {
                ShuntOhms = shuntOhm,
                ShuntRatedWatts = 0.5,
                ZeroOffsetAmps = 0.0
            });

            var sb = new StringBuilder();
            sb.AppendLine("=== Current & Inrush Analysis (LX-10) ===");
            sb.AppendLine("Source: " + sourceLabel);
            sb.AppendLine("Mean A: " + cr.MeanAmps.ToString("0.4", CultureInfo.InvariantCulture)
                + " | RMS A: " + cr.RmsAmps.ToString("0.4", CultureInfo.InvariantCulture)
                + " | Peak A: " + cr.PeakAmps.ToString("0.4", CultureInfo.InvariantCulture));
            sb.AppendLine("Charge (mAh): " + cr.ChargeMilliAmpHours.ToString("0.5", CultureInfo.InvariantCulture)
                + " | Energy (mWh): " + cr.EnergyMilliWattHours.ToString("0.5", CultureInfo.InvariantCulture));
            sb.AppendLine("Inrush Peak A: " + cr.Inrush.PeakAmps.ToString("0.4", CultureInfo.InvariantCulture)
                + " | Steady A: " + cr.Inrush.SteadyStateAmps.ToString("0.4", CultureInfo.InvariantCulture)
                + " | Tau (ms): " + (double.IsNaN(cr.Inrush.TauSeconds) ? "N/A" : (cr.Inrush.TauSeconds * 1000.0).ToString("0.2", CultureInfo.InvariantCulture)));

            if (battV > 3.3 && !hasDiv)
            {
                sb.AppendLine("\n=== Battery Safety Gate Blocked (LX-11.4) ===");
                sb.AppendLine("Battery > 3.3 V requires an external resistive divider + inline fuse.");
            }
            else
            {
                double dcir = BatteryMetrics.DcirOhm(new[] { battV, battV }, new[] { battV - 0.12, battV - 0.12 }, 1.5);
                OpenCircuitResult ocv = BatteryMetrics.OpenCircuitVoltage(new[] { battV, battV }, 1.0);
                sb.AppendLine("\n=== Battery Pulse DCIR (LX-11.4) ===");
                sb.AppendLine("DCIR (Ohm): " + dcir.ToString("0.4", CultureInfo.InvariantCulture)
                    + " | OCV: " + ocv.OcvVolts.ToString("0.3", CultureInfo.InvariantCulture)
                    + " V | SoC: LOCKED (uncalibrated)");
            }
            CurrentHealthOutput.Text = sb.ToString();
        }

        private void OnCaptureGoldenSample(object sender, RoutedEventArgs e)
        {
            double fs;
            double[] samples;
            string unit, liveNote;
            if (TryReadLiveScope(SelectedScopeChannelIndex(), out samples, out fs, out unit, out liveNote))
            {
                _capturedGolden.Add(FeatureExtractor.Compute(samples, fs));
            }
            else
            {
                fs = 20000.0;
                var sig = new double[1024];
                var rng = new Random(11 + _capturedGolden.Count);
                for (int i = 0; i < sig.Length; i++)
                    sig[i] = 1.0 * Math.Sin(2.0 * Math.PI * 1000.0 * i / fs) + 0.01 * (rng.NextDouble() - 0.5);
                _capturedGolden.Add(FeatureExtractor.Compute(sig, fs));
                liveNote = "Synthetic 1 kHz golden sample";
            }

            if (_capturedGolden.Count >= 3)
                _customBaseline = HealthEvaluator.BuildBaseline("user-golden", "Bench-DUT", "Health", _capturedGolden);

            CurrentHealthOutput.Text = "Captured golden sample #" + _capturedGolden.Count
                + " (" + liveNote + ").\n"
                + (_capturedGolden.Count >= 3
                    ? "Custom baseline updated and ready for Health Verdict!"
                    : "Capture at least 3 golden runs (or click Run Golden Baseline Health Verdict for demo).");
        }

        private void OnSaveBaselineJson(object sender, RoutedEventArgs e)
        {
            Baseline b = _customBaseline;
            if (b == null)
            {
                CurrentHealthOutput.Text = "No custom baseline built yet (capture >= 3 golden samples first).";
                return;
            }
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save Golden Baseline JSON",
                Filter = "JSON (*.json)|*.json",
                FileName = "golden_baseline.json"
            };
            if (dlg.ShowDialog(this) == true)
            {
                File.WriteAllText(dlg.FileName, BaselineJson.Serialize(b), Encoding.UTF8);
                CurrentHealthOutput.Text = "Saved Baseline JSON to: " + dlg.FileName;
            }
        }

        private void OnLoadBaselineJson(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load Golden Baseline JSON",
                Filter = "JSON (*.json)|*.json"
            };
            if (dlg.ShowDialog(this) == true)
            {
                _customBaseline = BaselineJson.Deserialize(File.ReadAllText(dlg.FileName, Encoding.UTF8));
                CurrentHealthOutput.Text = "Loaded Baseline '" + _customBaseline.Id + "' ("
                    + _customBaseline.GoldenRunCount + " golden runs, fs="
                    + _customBaseline.Conditions.SampleRateHz.ToString("0.#", CultureInfo.InvariantCulture) + " Hz).";
            }
        }

        private void OnRunGoldenHealth(object sender, RoutedEventArgs e)
        {
            Baseline b = _customBaseline;
            double fs = 20000.0;
            if (b == null)
            {
                var golden = new List<FeatureSet>();
                var rng = new Random(11);
                for (int r = 0; r < 6; r++)
                {
                    var sig = new double[1024];
                    for (int i = 0; i < sig.Length; i++)
                        sig[i] = 1.0 * Math.Sin(2.0 * Math.PI * 1000.0 * i / fs) + 0.01 * (rng.NextDouble() - 0.5);
                    golden.Add(FeatureExtractor.Compute(sig, fs));
                }
                b = HealthEvaluator.BuildBaseline("1kHz-gold", "Bench-DUT", "Health", golden);
            }

            FeatureSet fsTarget;
            string sourceLabel;
            double[] liveSamples;
            double liveFs;
            string unit, liveNote;
            if (TryReadLiveScope(SelectedScopeChannelIndex(), out liveSamples, out liveFs, out unit, out liveNote))
            {
                fsTarget = FeatureExtractor.Compute(liveSamples, liveFs);
                sourceLabel = liveNote;
            }
            else
            {
                var faulty = new double[1024];
                for (int i = 0; i < faulty.Length; i++)
                    faulty[i] = 1.0 * Math.Sin(2.0 * Math.PI * 1000.0 * i / fs) + 0.25 * Math.Sin(2.0 * Math.PI * 3000.0 * i / fs);
                fsTarget = FeatureExtractor.Compute(faulty, fs);
                sourceLabel = "Synthetic 1kHz + 3kHz harmonic fault";
            }

            Verdict v = HealthEvaluator.Evaluate(b, fsTarget);

            var sb = new StringBuilder();
            sb.AppendLine("=== Health Verdict (LX-03 Advisory) ===");
            sb.AppendLine("Baseline: " + b.Id + " | Target: " + sourceLabel);
            sb.AppendLine("Status: " + v.Status + " | Score: " + v.Score.ToString("0.2", CultureInfo.InvariantCulture));
            sb.AppendLine("Summary: " + v.Summary);
            sb.AppendLine("Top Evidence:");
            for (int i = 0; i < v.Evidence.Count; i++)
            {
                Evidence ev = v.Evidence[i];
                sb.AppendLine("  - " + ev.Feature + ": val=" + ev.Value.ToString("0.4", CultureInfo.InvariantCulture)
                    + " " + ev.Unit + " (base=" + ev.BaselineMedian.ToString("0.4", CultureInfo.InvariantCulture)
                    + ", z=" + ev.RobustZ.ToString("0.2", CultureInfo.InvariantCulture) + ", " + ev.FeatureStatus + ")");
            }
            CurrentHealthOutput.Text = sb.ToString();
        }

        private void OnRunImpedanceFit(object sender, RoutedEventArgs e)
        {
            double rRef = ImpedanceMetrics.RecommendRref(10.0, 1000.0);
            int nPts = 24;
            var omega = new double[nPts];
            var zSweep = new System.Numerics.Complex[nPts];
            const double trueR = 4.2, trueL = 120e-6, trueC = 0.47e-6;
            for (int i = 0; i < nPts; i++)
            {
                double f = 500.0 * Math.Pow(1.32, i);
                double w = 2.0 * Math.PI * f;
                omega[i] = w;
                zSweep[i] = new System.Numerics.Complex(trueR, w * trueL - 1.0 / (w * trueC));
            }
            RlcFitResult fit = ImpedanceMetrics.FitRlcSeries(zSweep, omega);
            double srf = ImpedanceMetrics.FindSrfHz(zSweep, omega);
            double esr = ImpedanceMetrics.FindEsr(zSweep, omega);

            var sb = new StringBuilder();
            sb.AppendLine("=== Passive Impedance & Series RLC Fit (LX-11) ===");
            sb.AppendLine("Recommended R_ref (10..1000 Ohm): " + rRef.ToString("0.1", CultureInfo.InvariantCulture) + " Ohm");
            sb.AppendLine("Converged: " + fit.Converged + " | RelRMS Error: " + fit.RelativeRmsError.ToString("E2", CultureInfo.InvariantCulture));
            sb.AppendLine("Fitted R (ESR): " + fit.R.ToString("0.3", CultureInfo.InvariantCulture) + " Ohm (min |Z| ESR=" + esr.ToString("0.3", CultureInfo.InvariantCulture) + ")");
            sb.AppendLine("Fitted L:       " + (fit.L * 1e6).ToString("0.2", CultureInfo.InvariantCulture) + " uH");
            sb.AppendLine("Fitted C:       " + (fit.C * 1e6).ToString("0.4", CultureInfo.InvariantCulture) + " uF");
            sb.AppendLine("Series SRF:     " + (srf / 1000.0).ToString("0.2", CultureInfo.InvariantCulture) + " kHz");
            CurrentHealthOutput.Text = sb.ToString();
        }

        private void OnShowShuntWiring(object sender, RoutedEventArgs e)
        {
            _activeWiringCard = WiringCard.ShuntCurrentLab();
            RenderWiringCardPreview(_activeWiringCard);
        }

        private void OnShowImpedanceWiring(object sender, RoutedEventArgs e)
        {
            _activeWiringCard = WiringCard.ImpedanceLab();
            RenderWiringCardPreview(_activeWiringCard);
        }

        private void OnSaveWiringSvg(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save Wiring Card SVG",
                Filter = "SVG Vector (*.svg)|*.svg",
                FileName = "wiring_card.svg"
            };
            if (dlg.ShowDialog(this) == true)
            {
                File.WriteAllText(dlg.FileName, _activeWiringCard.ToSvg(), Encoding.UTF8);
                CurrentHealthOutput.Text += "\nSaved SVG to: " + dlg.FileName;
            }
        }

        private void RenderWiringCardPreview(WiringCard card)
        {
            WiringPreviewCanvas.Children.Clear();
            if (card == null) return;

            var title = new TextBlock
            {
                Text = card.Title,
                Foreground = new SolidColorBrush(Color.FromRgb(147, 197, 253)),
                FontFamily = new FontFamily("Consolas"),
                FontWeight = FontWeights.Bold,
                FontSize = 12
            };
            Canvas.SetLeft(title, 12);
            Canvas.SetTop(title, 8);
            WiringPreviewCanvas.Children.Add(title);

            var byId = new Dictionary<string, WiringNode>(StringComparer.Ordinal);
            for (int i = 0; i < card.Nodes.Count; i++)
            {
                if (card.Nodes[i] != null && !string.IsNullOrEmpty(card.Nodes[i].Id))
                    byId[card.Nodes[i].Id] = card.Nodes[i];
            }

            const double ox = 20.0, oy = 18.0;
            for (int i = 0; i < card.Edges.Count; i++)
            {
                WiringEdge edge = card.Edges[i];
                WiringNode a, b;
                if (edge == null || !byId.TryGetValue(edge.From, out a) || !byId.TryGetValue(edge.To, out b)) continue;
                Brush stroke = new SolidColorBrush(Color.FromRgb(56, 189, 248));
                try
                {
                    if (!string.IsNullOrEmpty(edge.Color))
                    {
                        var col = (Color)ColorConverter.ConvertFromString(edge.Color);
                        stroke = new SolidColorBrush(Color.FromRgb(
                            (byte)Math.Min(255, col.R + 70),
                            (byte)Math.Min(255, col.G + 90),
                            (byte)Math.Min(255, col.B + 90)));
                    }
                }
                catch { }

                WiringPreviewCanvas.Children.Add(new Line
                {
                    X1 = a.X + ox, Y1 = a.Y + oy, X2 = b.X + ox, Y2 = b.Y + oy,
                    Stroke = stroke, StrokeThickness = 2.5
                });
                if (!string.IsNullOrEmpty(edge.Label))
                {
                    var lbl = new TextBlock
                    {
                        Text = edge.Label,
                        Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                        Background = new SolidColorBrush(Color.FromArgb(200, 15, 23, 42)),
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = 10
                    };
                    Canvas.SetLeft(lbl, 0.5 * (a.X + b.X) + ox - 24);
                    Canvas.SetTop(lbl, 0.5 * (a.Y + b.Y) + oy - 14);
                    WiringPreviewCanvas.Children.Add(lbl);
                }
            }

            for (int i = 0; i < card.Nodes.Count; i++)
            {
                WiringNode n = card.Nodes[i];
                if (n == null) continue;
                var box = new Border
                {
                    MinWidth = 84, Height = 30, Padding = new Thickness(8, 3, 8, 3),
                    Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(96, 165, 250)),
                    BorderThickness = new Thickness(1.5),
                    CornerRadius = new CornerRadius(4),
                    Child = new TextBlock
                    {
                        Text = n.Label,
                        Foreground = Brushes.White,
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = 11,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                Canvas.SetLeft(box, n.X + ox - 42);
                Canvas.SetTop(box, n.Y + oy - 15);
                WiringPreviewCanvas.Children.Add(box);
            }
        }

        // ---------------- Tab 2: Audio, RF & Filter ----------------

        private void OnRunAudioAnalysis(object sender, RoutedEventArgs e)
        {
            double fs;
            double[] x;
            string sourceLabel;
            double[] liveSamples;
            string unit, liveNote;
            if (TryReadLiveScope(SelectedScopeChannelIndex(), out liveSamples, out fs, out unit, out liveNote))
            {
                x = liveSamples;
                sourceLabel = liveNote;
            }
            else
            {
                fs = 48000.0;
                x = new double[48000];
                for (int i = 0; i < x.Length; i++)
                    x[i] = 0.25 * Math.Sin(2.0 * Math.PI * 440.0 * i / fs);
                sourceLabel = "Synthetic 440 Hz @ 0.25 FS, 48 kHz";
            }

            LoudnessResult lr = LoudnessMeter.AnalyzeMono(x, fs);
            double pitch = LoudnessMeter.EstimatePitchYinHz(x, fs);
            AudioRfOutput.Text = "=== Audio BS.1770 / YIN (LX-12) ===\n"
                + "Source:              " + sourceLabel + "\n"
                + "Integrated Loudness: " + lr.IntegratedLufs.ToString("0.2", CultureInfo.InvariantCulture) + " LUFS\n"
                + "True Peak (4x OS):   " + lr.TruePeakDbtp.ToString("0.2", CultureInfo.InvariantCulture) + " dBTP\n"
                + "YIN Pitch Estimate:  " + (double.IsNaN(pitch) ? "Unvoiced / N/A" : (pitch.ToString("0.3", CultureInfo.InvariantCulture) + " Hz")) + "\n";
        }

        private void OnRunRfTouchstone(object sender, RoutedEventArgs e)
        {
            SParameterSet net = TouchstoneParser.Parse(TouchstoneInputBox.Text);
            double[] rl = RfMetrics.ReturnLossDb(net, 0);
            double[] vswr = RfMetrics.Vswr(net, 0);
            double[] il = net.Ports >= 2 ? RfMetrics.InsertionLossDb(net, 1, 0) : null;
            bool passive = RfMetrics.CheckPassivity(net);
            bool recip = RfMetrics.CheckReciprocity(net);
            TdrResult tdr = RfMetrics.ComputeTdr(net, 0.66, WindowKind.Kaiser, 6.0, 2);

            var sb = new StringBuilder();
            sb.AppendLine("=== Touchstone RF-Lite & TDR (LX-13) ===");
            sb.AppendLine("Ports: " + net.Ports + " | Z0: " + (net.RefZ.Length > 0 ? net.RefZ[0] : 50.0)
                + " Ohm | Points: " + net.FreqHz.Length + " | Passive=" + passive + " | Reciprocal=" + recip);
            for (int i = 0; i < net.FreqHz.Length; i++)
            {
                sb.AppendLine("f=" + (net.FreqHz[i] / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " MHz | RL="
                    + rl[i].ToString("0.2", CultureInfo.InvariantCulture) + " dB | VSWR="
                    + vswr[i].ToString("0.2", CultureInfo.InvariantCulture)
                    + (il != null ? (" | IL=" + il[i].ToString("0.2", CultureInfo.InvariantCulture) + " dB") : ""));
            }
            if (tdr.ImpedanceOhms.Length > 0)
            {
                sb.AppendLine("\n=== TDR Profile (Kaiser beta=6, vf=0.66) ===");
                int step = Math.Max(1, tdr.DistanceMeters.Length / 6);
                for (int i = 0; i < tdr.DistanceMeters.Length && i < step * 6; i += step)
                {
                    sb.AppendLine("  d=" + tdr.DistanceMeters[i].ToString("0.2", CultureInfo.InvariantCulture)
                        + " m -> Z=" + tdr.ImpedanceOhms[i].ToString("0.1", CultureInfo.InvariantCulture) + " Ohm");
                }
            }
            AudioRfOutput.Text = sb.ToString();
        }

        private void OnRunFilterVerify(object sender, RoutedEventArgs e)
        {
            double fs;
            double[] x;
            string sourceLabel;
            double[] liveSamples;
            string unit, liveNote;
            if (TryReadLiveScope(SelectedScopeChannelIndex(), out liveSamples, out fs, out unit, out liveNote))
            {
                x = liveSamples;
                sourceLabel = liveNote;
            }
            else
            {
                fs = 20000.0;
                x = new double[512];
                for (int i = 0; i < x.Length; i++)
                    x[i] = Math.Sin(2.0 * Math.PI * 300.0 * i / fs) + 0.5 * Math.Sin(2.0 * Math.PI * 6000.0 * i / fs);
                sourceLabel = "Synthetic 300 Hz + 6 kHz @ 20 kS/s";
            }

            double fc = Math.Min(fs * 0.15, 2000.0);
            SosFilter sos = ClassicFilterDesign.Butterworth(4, fc, fs, FilterPassType.LowPass);
            double[] yRef = FilterVerifier.RunReference(sos, x);
            double[] yDut = sos.Apply(x);
            FilterVerificationResult rep = FilterVerifier.Compare(yRef, yDut, fs);
            string cCode = FilterCoefficientExporter.ExportSos(sos, new FilterExportOptions
            {
                Target = ExportTarget.CHeaderPlain,
                SymbolName = "lpf_4th"
            });
            _lastExportedFilterCode = cCode;
            AudioRfOutput.Text = "=== Filter Verification (LX-05) ===\n"
                + "Source: " + sourceLabel + " | fc=" + fc.ToString("0.#", CultureInfo.InvariantCulture) + " Hz\n"
                + "Verdict: " + rep.Verdict + " | MaxAbsErr: " + rep.MaxAbsError.ToString("E2", CultureInfo.InvariantCulture)
                + " | RMSE: " + rep.Rmse.ToString("E2", CultureInfo.InvariantCulture)
                + "\n\n" + cCode;
        }

        private void OnSaveFilterCode(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_lastExportedFilterCode))
                OnRunFilterVerify(sender, e);
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save Exported Filter Header",
                Filter = "C Header (*.h)|*.h|Text (*.txt)|*.txt",
                FileName = "lpf_4th.h"
            };
            if (dlg.ShowDialog(this) == true)
            {
                File.WriteAllText(dlg.FileName, _lastExportedFilterCode, Encoding.UTF8);
                AudioRfOutput.Text += "\nSaved to: " + dlg.FileName;
            }
        }

        // ---------------- Tab 3: Offline AI ----------------

        private void OnSampleLiveAiVector(object sender, RoutedEventArgs e)
        {
            double fs;
            double[] liveSamples;
            string unit, liveNote;
            if (!TryReadLiveScope(SelectedScopeChannelIndex(), out liveSamples, out fs, out unit, out liveNote))
            {
                AiOutput.Text = "Enable 'Use Live Scope Stream' and acquire scope data first.\n" + liveNote;
                return;
            }
            FeatureSet feat = FeatureExtractor.Compute(liveSamples, fs);
            double rms = feat.GetValueOrNaN("rms");
            double vpp = feat.GetValueOrNaN("vpp");
            double thd = feat.GetValueOrNaN("thd");
            if (double.IsNaN(thd)) thd = 0.0;
            AiVectorBox.Text = rms.ToString("0.4", CultureInfo.InvariantCulture) + ", "
                + vpp.ToString("0.4", CultureInfo.InvariantCulture) + ", "
                + thd.ToString("0.4", CultureInfo.InvariantCulture);
            AiOutput.Text = "Sampled " + liveNote + " -> Vector [" + AiVectorBox.Text + "]";
        }

        private void OnRunOfflineAi(object sender, RoutedEventArgs e)
        {
            int nPer;
            if (!int.TryParse(AiTrainNBox.Text, out nPer) || nPer < 4) nPer = 15;
            if (UseLiveScopeCheck.IsChecked == true)
            {
                double fs;
                double[] liveSamples;
                string unit, liveNote;
                if (TryReadLiveScope(SelectedScopeChannelIndex(), out liveSamples, out fs, out unit, out liveNote))
                {
                    FeatureSet feat = FeatureExtractor.Compute(liveSamples, fs);
                    double rms = feat.GetValueOrNaN("rms");
                    double vpp = feat.GetValueOrNaN("vpp");
                    double thd = feat.GetValueOrNaN("thd");
                    if (double.IsNaN(thd)) thd = 0.0;
                    AiVectorBox.Text = rms.ToString("0.4", CultureInfo.InvariantCulture) + ", "
                        + vpp.ToString("0.4", CultureInfo.InvariantCulture) + ", "
                        + thd.ToString("0.4", CultureInfo.InvariantCulture);
                }
            }
            double[] vec = ParseCsv3(AiVectorBox.Text);

            int n = nPer * 2;
            var x = new double[n, 3];
            var healthy = new double[nPer, 3];
            var y = new int[n];
            var labels = new string[n];
            var rng = new Random(42);
            for (int i = 0; i < nPer; i++)
            {
                healthy[i, 0] = x[i, 0] = 1.0 + 0.1 * (rng.NextDouble() - 0.5);
                healthy[i, 1] = x[i, 1] = 2.0 + 0.1 * (rng.NextDouble() - 0.5);
                healthy[i, 2] = x[i, 2] = 0.05 + 0.02 * (rng.NextDouble() - 0.5);
                y[i] = 0; labels[i] = "healthy";

                int j = nPer + i;
                x[j, 0] = 3.2 + 0.15 * (rng.NextDouble() - 0.5);
                x[j, 1] = 5.1 + 0.15 * (rng.NextDouble() - 0.5);
                x[j, 2] = 0.45 + 0.04 * (rng.NextDouble() - 0.5);
                y[j] = 1; labels[j] = "fault";
            }

            string[] fNames = { "rms", "vpp", "thd" };
            string[] fUnits = { "V", "V", "%" };
            PcaModel pca = PcaModel.Fit(healthy, 2, fNames, fUnits);
            MahalanobisModel mah = MahalanobisModel.Fit(healthy, fNames, fUnits);
            KnnModel knn = KnnModel.Fit(x, labels, Math.Min(5, n), fNames, fUnits);
            LogisticRegressionModel lr = LogisticRegressionModel.Fit(x, y, 0.05, 80, fNames, fUnits);
            CvResult cv = ModelEvaluator.StratifiedKFoldBinary(
                (xt, yt) => LogisticRegressionModel.Fit(xt, yt, 0.05, 80, fNames, fUnits), x, y, Math.Min(5, nPer), 42);

            Diagnosis dPca = pca.PredictVector(vec);
            Diagnosis dMah = mah.PredictVector(vec);
            Diagnosis dKnn = knn.PredictVector(vec);
            Diagnosis dLr = lr.PredictVector(vec);

            var sb = new StringBuilder();
            sb.AppendLine("=== Offline AI Advisory Diagnostics (LX-20) ===");
            sb.AppendLine("Input Vector: [" + AiVectorBox.Text + "]");
            sb.AppendLine("PCA SHA-256: " + pca.Card.DataFingerprintSha256);
            sb.AppendLine("LogReg 5-Fold CV Accuracy: " + (cv.MeanAccuracy * 100.0).ToString("0.1", CultureInfo.InvariantCulture)
                + "% | AUC: " + cv.MeanAuc.ToString("0.3", CultureInfo.InvariantCulture));
            sb.AppendLine("PCA:          " + dPca.Status + " | " + dPca.Label + " | T2=" + dPca.AnomalyScore.ToString("0.##"));
            sb.AppendLine("Mahalanobis:  " + dMah.Status + " | " + dMah.Label + " | d=" + dMah.AnomalyScore.ToString("0.##"));
            sb.AppendLine("k-NN (k=5):   " + dKnn.Status + " | " + dKnn.Label + " | conf=" + dKnn.Confidence.ToString("0.2"));
            sb.AppendLine("LogisticReg:  " + dLr.Status + " | " + dLr.Label + " | P(fault)=" + dLr.AnomalyScore.ToString("0.3"));
            AiOutput.Text = sb.ToString();
        }

        private void OnRunAiHonestyTest(object sender, RoutedEventArgs e)
        {
            var tiny = new double[4, 2] { { 1, 2 }, { 1.1, 2.1 }, { 0.9, 1.9 }, { 1.05, 1.95 } };
            PcaModel m = PcaModel.Fit(tiny, 1);
            Diagnosis d = m.PredictVector(new[] { 1.0, 2.0 });
            AiOutput.Text = "=== Honesty Guard (n=4 < 10) ===\nStatus: " + d.Status + "\nLabel:  " + d.Label + "\nNote:   " + d.Note;
        }

        private static double[] ParseCsv3(string text)
        {
            string[] parts = (text ?? "").Split(',');
            var v = new double[3];
            for (int i = 0; i < 3; i++)
            {
                double val;
                if (i < parts.Length && double.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out val))
                    v[i] = val;
            }
            return v;
        }

        // ---------------- Tab 4: Lab Guide & Assistant (clean BiDi separation + Live ScopeState) ----------------

        private void OnAssistantLangChanged(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded) return;
            bool fa = LangFaRadio.IsChecked == true;
            FlowDirection dir = fa ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            AssistantOutput.FlowDirection = dir;
            AssistantPromptBox.FlowDirection = dir;
            if (fa && AssistantPromptBox.Text == "Set CH1 V/div to 200 mV")
                AssistantPromptBox.Text = "کانال 2 ولت دیو را 500 mV کن";
            else if (!fa && AssistantPromptBox.Text == "کانال 2 ولت دیو را 500 mV کن")
                AssistantPromptBox.Text = "Set CH1 V/div to 200 mV";
        }

        private ScopeState BuildCurrentScopeState(out string stateSourceDesc)
        {
            int chIdx = SelectedScopeChannelIndex();
            double fs;
            double[] liveSamples;
            string unit, liveNote;
            if (TryReadLiveScope(chIdx, out liveSamples, out fs, out unit, out liveNote))
            {
                ScopeTapRunHeader h = ScopeTapHub.Current;
                ChannelFrontEndState fe = ScopeTapHub.FrontEndOf(chIdx);
                FeatureSet feat = FeatureExtractor.Compute(liveSamples, fs);
                double maxAbs = 0.0;
                for (int i = 0; i < liveSamples.Length; i++)
                    if (Math.Abs(liveSamples[i]) > maxAbs) maxAbs = Math.Abs(liveSamples[i]);
                stateSourceDesc = liveNote;
                return new ScopeState
                {
                    SampleRateHz = fs,
                    CaptureSampleCount = liveSamples.Length,
                    IsRunning = h != null && h.Running,
                    LastFeatures = feat,
                    Channels = new[]
                    {
                        new ScopeChannelState
                        {
                            ChannelNumber = chIdx + 1,
                            Enabled = true,
                            Coupling = fe != null ? fe.Coupling : ChannelCoupling.DC,
                            ProbeAttenuation = fe != null && fe.Probe > 0.0 ? fe.Probe : 1.0,
                            VDiv = Math.Max(0.05, maxAbs * 0.35),
                            OffsetVolts = fe != null ? fe.Offset : 0.0,
                            BwLimit20MHz = fe != null && fe.BwLimit,
                            Inverted = fe != null && fe.Invert,
                            Unit = unit
                        }
                    }
                };
            }

            stateSourceDesc = "Synthetic diagnostic bench state (2 MS/s, 92% link, clipping 1%)";
            return new ScopeState
            {
                SampleRateHz = 2000000.0,
                CaptureSampleCount = 1024,
                LinkUtilizationFraction = 0.92,
                Channels = new[] { new ScopeChannelState { ChannelNumber = 1, Enabled = true, VDiv = 0.5, ClippedFraction = 0.01 } }
            };
        }

        private async void OnRunAssistant(object sender, RoutedEventArgs e)
        {
            bool fa = LangFaRadio.IsChecked == true;
            AssistantLanguage lang = fa ? AssistantLanguage.Persian : AssistantLanguage.English;
            string stateDesc;
            ScopeState state = BuildCurrentScopeState(out stateDesc);
            var req = new AssistantRequest
            {
                LabContext = stateDesc,
                UserQuestion = AssistantPromptBox.Text,
                UntrustedDeviceString = "DEV_ID_01",
                Language = lang
            };

            IAssistantProvider provider;
            if (LlmConsentCheck.IsChecked == true && !string.IsNullOrWhiteSpace(LlmKeyBox.Password))
                provider = new HttpLlmProvider(LlmEndpointBox.Text, LlmKeyBox.Password) { UserConsented = true };
            else
                provider = new OfflineGuideProvider();

            using (provider)
            {
                AssistantResponse resp = await provider.AskAsync(req, state, CancellationToken.None);
                var sb = new StringBuilder();
                sb.AppendLine(fa ? ("منبع وضعیت اسکوپ: " + stateDesc) : ("Provider: " + provider.Name + " | Scope: " + stateDesc));
                sb.AppendLine(resp.Text);
                for (int i = 0; i < resp.Actions.Length; i++)
                {
                    ProposedAction a = resp.Actions[i];
                    sb.AppendLine(fa
                        ? ("اقدام پیشنهادی: " + a.Kind + " | ریسک: " + a.Risk)
                        : ("Action: " + a.Kind + " | Risk=" + a.Risk + " | Rejected=" + a.RejectedBySafety));
                }
                AssistantOutput.FlowDirection = fa ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                AssistantOutput.Text = sb.ToString();
            }
        }

        private void OnWizardNext(object sender, RoutedEventArgs e)
        {
            double battV;
            if (!double.TryParse(BattVoltsBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out battV)) battV = 3.7;
            var st = new ScopeState
            {
                IsBatteryLab = true,
                BatteryVolts = battV,
                HasDividerAndFuse = DividerFuseCheck.IsChecked == true,
                CaptureSampleCount = 1024,
                Channels = new[] { new ScopeChannelState { ChannelNumber = 1, Enabled = true, ClippedFraction = 0.0 } }
            };
            if (!_wizard.TryAdvance(st))
                MessageBox.Show("Step condition not satisfied! Check divider/fuse safety on Tab 1.", "Wizard Gate", MessageBoxButton.OK, MessageBoxImage.Warning);
            UpdateWizardText();
        }

        private void OnWizardReset(object sender, RoutedEventArgs e)
        {
            _wizard = LabWizards.CreateBatterySafetyWizard();
            UpdateWizardText();
        }

        private void UpdateWizardText()
        {
            WizardStep cur = _wizard.CurrentStep;
            WizardStepText.Text = cur != null
                ? ("Step " + cur.StepNumber + ": " + cur.Title + "\n" + cur.Instruction
                   + (string.IsNullOrEmpty(cur.SafetyWarning) ? "" : ("\nWARNING: " + cur.SafetyWarning)))
                : "Wizard complete.";
        }

        // ---------------- Tab 5: Robotics 2D/3D & PID / Ziegler-Nichols ----------------

        private void OnRobotSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded) return;
            UpdateRobotPreview();
        }

        private void OnRobotOptionChanged(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded) return;
            UpdateRobotPreview();
        }

        private void OnRobotCanvasSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!IsLoaded) return;
            UpdateRobotPreview();
        }

        private void OnCameraYawChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded) return;
            CameraYawLabel.Text = "3D Camera Yaw: " + CameraYawSlider.Value.ToString("0", CultureInfo.InvariantCulture) + " deg";
            _robot3D.SetCameraYawDeg(CameraYawSlider.Value);
        }

        private void OnRobotRendererToggle(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded) return;
            bool is3D = View3DRadio.IsChecked == true;
            Robot2DCanvas.Visibility = is3D ? Visibility.Collapsed : Visibility.Visible;
            Robot3DViewport.Visibility = is3D ? Visibility.Visible : Visibility.Collapsed;
            UpdateRobotPreview();
        }

        private IRobotSceneRenderer ActiveRobotRenderer()
        {
            return View3DRadio.IsChecked == true ? (IRobotSceneRenderer)_robot3D : _robot2D;
        }

        private void UpdateRobotPreview()
        {
            double l1 = 0.30, l2 = 0.25;
            double tx = RobotXSlider.Value;
            double ty = RobotYSlider.Value;
            bool elbowUp = ElbowUpCheck.IsChecked == true;
            RobotTargetLabel.Text = "Target X=" + tx.ToString("0.00", CultureInfo.InvariantCulture)
                + " m, Y=" + ty.ToString("0.00", CultureInfo.InvariantCulture) + " m";

            IRobotSceneRenderer r = ActiveRobotRenderer();
            r.SetLinkLengths(new[] { l1, l2 });
            r.DrawWorkspace(KinematicsEngine2Link.SampleWorkspaceBoundary(l1, l2));
            r.DrawCartesianTarget(tx, ty);

            IkResult2Link ik = KinematicsEngine2Link.TryIk(l1, l2, tx, ty, elbowUp);
            if (!ik.Reachable)
            {
                _robot2D.TargetReachable = false;
                _robot3D.TargetReachable = false;
                _robot2D.StatusBadge = "OUT OF REACH: " + ik.Reason;
                RobotOutput.Text = "IK: Unreachable -> " + ik.Reason;
                r.Invalidate();
                return;
            }

            double[] targetDeg = { ik.Solution.Theta1 * 180.0 / Math.PI, ik.Solution.Theta2 * 180.0 / Math.PI };
            SafetyCheckResult safe = _robotSafety.CheckJointCommand(targetDeg, null, 0.0);
            if (!safe.Allowed)
            {
                _robot2D.TargetReachable = false;
                _robot3D.TargetReachable = false;
                _robot2D.StatusBadge = "SAFETY BLOCKED: " + safe.Reason;
                RobotOutput.Text = "SAFETY BLOCKED: " + safe.Reason;
                r.Invalidate();
                return;
            }

            _robot2D.TargetReachable = true;
            _robot3D.TargetReachable = true;
            _curJointsRad = new[] { ik.Solution.Theta1, ik.Solution.Theta2 };
            r.UpdateJoints(_curJointsRad);
            _robot2D.StatusBadge = "q1=" + targetDeg[0].ToString("0.1", CultureInfo.InvariantCulture)
                + " deg  q2=" + targetDeg[1].ToString("0.1", CultureInfo.InvariantCulture) + " deg"
                + (ik.IsSingular ? "  [SINGULARITY]" : "");
            r.Invalidate();

            RobotOutput.Text = "FK/IK OK: q1=" + targetDeg[0].ToString("0.1", CultureInfo.InvariantCulture)
                + " deg, q2=" + targetDeg[1].ToString("0.1", CultureInfo.InvariantCulture) + " deg"
                + (ik.IsSingular ? "\nWARNING: Near kinematic singularity!" : "");
        }

        private void OnRunRoboticsPid(object sender, RoutedEventArgs e)
        {
            double l1 = 0.30, l2 = 0.25;
            bool elbowUp = ElbowUpCheck.IsChecked == true;
            Point2D start = KinematicsEngine2Link.Fk(l1, l2, _curJointsRad[0], _curJointsRad[1]);
            Point2D goal = new Point2D(RobotXSlider.Value, RobotYSlider.Value);
            var pathPts = new List<Point2D>();
            try
            {
                JointTrajectory[] trajs = CartesianTrajectory.Generate2Link(l1, l2, new[] { start, goal }, 0.25, 0.02, elbowUp);
                for (int i = 0; i < trajs[0].Position.Length; i++)
                    pathPts.Add(KinematicsEngine2Link.Fk(l1, l2, trajs[0].Position[i], trajs[1].Position[i]));
                ActiveRobotRenderer().DrawTrajectory(pathPts);
                ActiveRobotRenderer().Invalidate();
            }
            catch (Exception ex)
            {
                RobotOutput.Text = "Trajectory blocked: " + ex.Message;
                return;
            }

            var plant = new SecondOrderPlant { NaturalFreqRadS = 12.0, DampingRatio = 0.7 };
            var pid = new PidController { Kp = 1.6, Ki = 8.0, Kd = 0.25, DerivativeFilterN = 20.0, UMin = -5.0, UMax = 5.0 };
            double dt = 0.005;
            var yTrace = new double[600];
            for (int i = 0; i < yTrace.Length; i++)
                yTrace[i] = plant.Step(pid.Update(1.0, plant.Y, dt), dt);
            StepResponse sr = StepMetrics.Analyze(yTrace, dt, 1.0);

            RobotOutput.Text = "Cartesian points: " + pathPts.Count
                + "\nPID 2nd-Order Step Response (Host bw <= ~50 Hz):\n"
                + "  RiseTime:   " + (sr.RiseTime * 1000.0).ToString("0.1", CultureInfo.InvariantCulture) + " ms\n"
                + "  Overshoot:  " + sr.OvershootPct.ToString("0.2", CultureInfo.InvariantCulture) + " %\n"
                + "  Settling2%: " + (sr.SettlingTime2Pct * 1000.0).ToString("0.1", CultureInfo.InvariantCulture) + " ms\n"
                + "  SS Error:   " + sr.SteadyStateError.ToString("0.4", CultureInfo.InvariantCulture);
        }

        private void OnRunZieglerNichols(object sender, RoutedEventArgs e)
        {
            double dt = 0.01;
            var yOpen = new double[400];
            for (int i = 0; i < yOpen.Length; i++)
            {
                double t = i * dt;
                yOpen[i] = t < 0.25 ? 0.0 : 2.0 * (1.0 - Math.Exp(-(t - 0.25) / 0.8));
            }
            ZnParams zn = ZieglerNichols.FitReactionCurve(yOpen, dt, 1.0);
            PidGains gains = ZieglerNichols.PidTuning(zn.L, zn.T, zn.StaticGainK);
            RobotOutput.Text = "=== Ziegler-Nichols Reaction Curve Fit ===\n"
                + "L=" + zn.L.ToString("0.3", CultureInfo.InvariantCulture) + " s | T=" + zn.T.ToString("0.3", CultureInfo.InvariantCulture)
                + " s | K=" + zn.StaticGainK.ToString("0.3", CultureInfo.InvariantCulture) + "\n"
                + "PID Gains: Kp=" + gains.Kp.ToString("0.3", CultureInfo.InvariantCulture)
                + ", Ki=" + gains.Ki.ToString("0.3", CultureInfo.InvariantCulture)
                + ", Kd=" + gains.Kd.ToString("0.3", CultureInfo.InvariantCulture);
        }

        private void OnRobotEStop(object sender, RoutedEventArgs e)
        {
            _robotSafety.TriggerEStop();
            _robot2D.TargetReachable = false;
            _robot3D.TargetReachable = false;
            _robot2D.StatusBadge = "E-STOP ACTIVE";
            ActiveRobotRenderer().Invalidate();
            RobotOutput.Text = "E-STOP ACTIVE — all joint outputs forced to zero.";
        }

        private void OnRobotClearEStop(object sender, RoutedEventArgs e)
        {
            _robotSafety.ClearEStop();
            UpdateRobotPreview();
        }

        // ---------------- Tab 6: Pipeline Drag & Drop (LX-06 Dark Theme + Live Scope) ----------------

        private void OnPaletteMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && sender is FrameworkElement el && el.Tag is string kind)
                DragDrop.DoDragDrop(el, kind, DragDropEffects.Copy);
        }

        private void OnPipelineCanvasDragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.StringFormat) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private void OnPipelineCanvasDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.StringFormat)) return;
            string kind = e.Data.GetData(DataFormats.StringFormat) as string;
            Point pos = e.GetPosition(PipelineCanvas);
            AddPipelineNode(kind, Math.Max(10, pos.X - 80), Math.Max(10, pos.Y - 24));
        }

        private void PopulateSourceNodeSignal(SignalSourceNode s)
        {
            double fs;
            double[] liveSamples;
            string unit, liveNote;
            if (TryReadLiveScope(SelectedScopeChannelIndex(), out liveSamples, out fs, out unit, out liveNote))
            {
                s.SampleRateHz = fs;
                s.SignalSamples = liveSamples;
                return;
            }
            s.SampleRateHz = 10000.0;
            var sig = new double[512];
            for (int i = 0; i < sig.Length; i++)
                sig[i] = Math.Sin(2.0 * Math.PI * 100.0 * i / 10000.0) + 0.6 * Math.Sin(2.0 * Math.PI * 3500.0 * i / 10000.0);
            s.SignalSamples = sig;
        }

        private void AddPipelineNode(string kind, double x, double y)
        {
            _nodeSeq++;
            string id = "n" + _nodeSeq;
            PipelineNode node;
            if (kind == "Source")
            {
                var s = new SignalSourceNode { Id = id, Label = "Source #" + _nodeSeq };
                PopulateSourceNodeSignal(s);
                node = s;
            }
            else if (kind == "LowPassFilter")
                node = new LowPassFilterNode { Id = id, Label = "LPF 500Hz #" + _nodeSeq, CutoffHz = 500.0, Order = 4 };
            else if (kind == "FeatureExtractor")
                node = new FeatureExtractNode { Id = id, Label = "Features #" + _nodeSeq };
            else
                node = new ChartSinkNode { Id = id, Label = "ChartSink #" + _nodeSeq };

            node.X = x;
            node.Y = y;
            _pipeline.Nodes.Add(node);
            RedrawPipelineCanvas();
        }

        private static Color NodeAccentColor(string kind)
        {
            if (kind == "Source") return Color.FromRgb(59, 130, 246);
            if (kind == "LowPassFilter") return Color.FromRgb(16, 185, 129);
            if (kind == "FeatureExtractor") return Color.FromRgb(245, 158, 11);
            return Color.FromRgb(168, 85, 247);
        }

        private void RedrawPipelineCanvas()
        {
            PipelineCanvas.Children.Clear();
            double cw = PipelineCanvas.ActualWidth > 40 ? PipelineCanvas.ActualWidth : 700;
            double ch = PipelineCanvas.ActualHeight > 40 ? PipelineCanvas.ActualHeight : 500;
            var gridBrush = new SolidColorBrush(Color.FromRgb(30, 41, 59));
            for (double gx = 24; gx < cw; gx += 24)
                PipelineCanvas.Children.Add(new Line { X1 = gx, Y1 = 0, X2 = gx, Y2 = ch, Stroke = gridBrush, StrokeThickness = 0.6 });
            for (double gy = 24; gy < ch; gy += 24)
                PipelineCanvas.Children.Add(new Line { X1 = 0, Y1 = gy, X2 = cw, Y2 = gy, Stroke = gridBrush, StrokeThickness = 0.6 });

            var byId = new Dictionary<string, PipelineNode>(StringComparer.Ordinal);
            for (int i = 0; i < _pipeline.Nodes.Count; i++) byId[_pipeline.Nodes[i].Id] = _pipeline.Nodes[i];

            for (int i = 0; i < _pipeline.Edges.Count; i++)
            {
                PipelineEdge ed = _pipeline.Edges[i];
                PipelineNode a, b;
                if (byId.TryGetValue(ed.SourceId, out a) && byId.TryGetValue(ed.TargetId, out b))
                {
                    PipelineCanvas.Children.Add(new Line
                    {
                        X1 = a.X + 164, Y1 = a.Y + 25, X2 = b.X, Y2 = b.Y + 25,
                        Stroke = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                        StrokeThickness = 2.4
                    });
                }
            }

            for (int i = 0; i < _pipeline.Nodes.Count; i++)
            {
                PipelineNode n = _pipeline.Nodes[i];
                Color accent = NodeAccentColor(n.NodeKind);
                var box = new Border
                {
                    Width = 164, Height = 50,
                    Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                    BorderBrush = new SolidColorBrush(accent),
                    BorderThickness = new Thickness(2),
                    CornerRadius = new CornerRadius(5),
                    Child = new StackPanel
                    {
                        VerticalAlignment = VerticalAlignment.Center,
                        Children =
                        {
                            new TextBlock
                            {
                                Text = n.Label, Foreground = Brushes.White,
                                FontWeight = FontWeights.SemiBold, FontSize = 12,
                                HorizontalAlignment = HorizontalAlignment.Center
                            },
                            new TextBlock
                            {
                                Text = n.NodeKind, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                                FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center
                            }
                        }
                    }
                };
                Canvas.SetLeft(box, n.X);
                Canvas.SetTop(box, n.Y);
                PipelineCanvas.Children.Add(box);

                if (n.InputPorts.Length > 0)
                {
                    var inPort = new Ellipse
                    {
                        Width = 12, Height = 12, Fill = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                        Stroke = Brushes.White, StrokeThickness = 1.5, Cursor = Cursors.Hand,
                        ToolTip = "Click to connect incoming wire to " + n.Label
                    };
                    string targetId = n.Id;
                    inPort.MouseLeftButtonDown += delegate
                    {
                        if (!string.IsNullOrEmpty(_pendingWireSourceId) && _pendingWireSourceId != targetId)
                        {
                            _pipeline.Edges.Add(new PipelineEdge { SourceId = _pendingWireSourceId, TargetId = targetId });
                            _pendingWireSourceId = null;
                            RedrawPipelineCanvas();
                        }
                    };
                    Canvas.SetLeft(inPort, n.X - 6);
                    Canvas.SetTop(inPort, n.Y + 19);
                    PipelineCanvas.Children.Add(inPort);
                }

                if (n.OutputPorts.Length > 0)
                {
                    bool selected = _pendingWireSourceId == n.Id;
                    var outPort = new Ellipse
                    {
                        Width = 12, Height = 12,
                        Fill = selected ? Brushes.Gold : new SolidColorBrush(accent),
                        Stroke = Brushes.White, StrokeThickness = 1.5, Cursor = Cursors.Hand,
                        ToolTip = "Click to start wire from " + n.Label
                    };
                    string srcId = n.Id;
                    outPort.MouseLeftButtonDown += delegate
                    {
                        _pendingWireSourceId = srcId;
                        RedrawPipelineCanvas();
                    };
                    Canvas.SetLeft(outPort, n.X + 158);
                    Canvas.SetTop(outPort, n.Y + 19);
                    PipelineCanvas.Children.Add(outPort);
                }
            }
        }

        private async void OnRunPipeline(object sender, RoutedEventArgs e)
        {
            if (_pipeline.Nodes.Count == 0)
            {
                AddPipelineNode("Source", 24, 50);
                AddPipelineNode("LowPassFilter", 224, 50);
                AddPipelineNode("FeatureExtractor", 424, 50);
                AddPipelineNode("ChartSink", 624, 50);
            }
            for (int i = 0; i < _pipeline.Nodes.Count; i++)
            {
                if (_pipeline.Nodes[i] is SignalSourceNode src)
                    PopulateSourceNodeSignal(src);
            }
            if (_pipeline.Edges.Count == 0 && _pipeline.Nodes.Count > 1)
            {
                for (int i = 0; i < _pipeline.Nodes.Count - 1; i++)
                    _pipeline.Edges.Add(new PipelineEdge { SourceId = _pipeline.Nodes[i].Id, TargetId = _pipeline.Nodes[i + 1].Id });
                RedrawPipelineCanvas();
            }

            try
            {
                Dictionary<string, NodeData> res = await _pipeline.ExecuteAsync(CancellationToken.None);
                var sb = new StringBuilder();
                sb.AppendLine("Pipeline executed " + res.Count + " nodes ("
                    + (UseLiveScopeCheck.IsChecked == true ? "Live Scope if active" : "Synthetic") + ").");
                foreach (KeyValuePair<string, NodeData> kv in res)
                {
                    sb.Append("  - ").Append(kv.Key).Append(": samples=").Append(kv.Value.Samples.Length);
                    if (kv.Value.Features != null)
                        sb.Append(", rms=").Append(kv.Value.Features.GetValueOrNaN("rms").ToString("0.4", CultureInfo.InvariantCulture));
                    sb.AppendLine();
                }
                PipelineOutput.Text = sb.ToString();
            }
            catch (Exception ex)
            {
                PipelineOutput.Text = "Pipeline error: " + ex.Message;
            }
        }

        private void OnTestPipelineCycle(object sender, RoutedEventArgs e)
        {
            var g = new PipelineGraph();
            g.Nodes.Add(new SignalSourceNode { Id = "A", Label = "A" });
            g.Nodes.Add(new LowPassFilterNode { Id = "B", Label = "B" });
            g.Edges.Add(new PipelineEdge { SourceId = "A", TargetId = "B" });
            g.Edges.Add(new PipelineEdge { SourceId = "B", TargetId = "A" });
            try
            {
                g.TopologicalSort();
            }
            catch (InvalidOperationException ex)
            {
                PipelineOutput.Text = "Cycle guard PASSED:\n" + ex.Message;
            }
        }

        private void OnExportPipelineJson(object sender, RoutedEventArgs e)
        {
            PipelineOutput.Text = _pipeline.ToJson();
        }

        private void OnClearPipeline(object sender, RoutedEventArgs e)
        {
            _pendingWireSourceId = null;
            _pipeline.Nodes.Clear();
            _pipeline.Edges.Clear();
            RedrawPipelineCanvas();
            PipelineOutput.Text = "";
        }
    }
}
