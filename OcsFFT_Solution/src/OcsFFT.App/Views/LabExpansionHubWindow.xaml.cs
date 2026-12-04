// =====================================================================
// ENF OcsFFT — App / Views / LabExpansionHubWindow.xaml.cs
// ---------------------------------------------------------------------
// Full-featured WPF engineering workbench exposing LX-01..LX-30 engines
// with real-time ScopeTapHub integration, interactive Canvas/Viewport3D
// plots (I-V, Bode, Smith Chart, Pole-Zero, PCA Scatter, EWMA Drift,
// PID Step Response, 2D/3D Waypoint Animation, and Visual DSP Pipeline).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
using Enf.OcsFFT.Core.Fft;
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
            "Power, Health & Components Lab (LX-01..11)",
            "Audio, RF Smith/TDR & Filter Studio (LX-12 / LX-13 / LX-05)",
            "Offline AI & Drift Monitor (LX-20)",
            "Lab Guide & Assistant (LX-21 / LX-22)",
            "Robotics 2D/3D Simulator, Waypoints & PID (LX-30)",
            "Visual DSP Pipeline Studio (LX-06)"
        };

        private readonly CanvasRobot2DRenderer _robot2D;
        private readonly Viewport3DRobotRenderer _robot3D;
        private readonly RobotSafetyProfile _robotSafety = new RobotSafetyProfile();
        private double[] _curJointsRad = { 0.4, -0.5 };
        private readonly List<Point2D> _waypoints = new List<Point2D>();
        private readonly List<RobotFrame> _robotLogFrames = new List<RobotFrame>();
        private JointTrajectory[] _animTrajs;
        private int _animStep;
        private readonly DispatcherTimer _robotAnimTimer;
        private bool _draggingRobotTarget;

        private LabWizardSession _wizard = LabWizards.CreateBatterySafetyWizard();
        private readonly PipelineGraph _pipeline = new PipelineGraph();
        private int _nodeSeq;
        private string _pendingWireSourceId;
        private string _selectedPipeNodeId;
        private string _draggingPipeNodeId;
        private Point _pipeDragOffset;

        private WiringCard _activeWiringCard = WiringCard.ShuntCurrentLab();
        private ScopeTapHub.Tap _liveTap;
        private readonly double[] _liveReadBuf = new double[16384];
        private readonly double[] _liveAuxBuf = new double[16384];
        private readonly DispatcherTimer _liveStatusTimer;
        private readonly List<FeatureSet> _capturedGolden = new List<FeatureSet>();
        private Baseline _customBaseline;
        private string _lastExportedFilterCode = "";
        private ProposedAction[] _lastProposedActions = new ProposedAction[0];
        private readonly List<AssistantAuditEntry> _auditTrail = new List<AssistantAuditEntry>();
        private enum Tab2PlotMode { None, Audio, Rf, Filter, Rlc }


        private SParameterSet _lastRfNet;
        private SosFilter _lastSosFilter;
        private Tab2PlotMode _tab2Mode = Tab2PlotMode.None;
        private VerdictStatus _lastHealthVerdict = VerdictStatus.Unknown;
        private bool _hasLoadedTouchstone;
        private bool _rfBusy;
        // Port count taken from the last loaded .s1p.. .s4p file name; null = unknown.
        private int? _rfTouchstonePortHint;
        private bool _filterBusy;
        private double[] _lastPowerX, _lastPowerY, _lastPowerY2;

        private string _lastPowerTitle = "", _lastPowerXLabel = "", _lastPowerYLabel = "";
        private int _lastPowerMarkerIdx = -1;

        public LabExpansionHubWindow() : this(0, false) { }

        public LabExpansionHubWindow(int initialTabIndex, bool singleToolMode)
        {
            InitializeComponent();
            TouchstoneInputBox.Text =
                "# MHz S RI R 50\n"
                + "0.5   0.82 -0.18   0.11  0.04   0.11  0.04   0.78 -0.15\n"
                + "1.0   0.72 -0.32   0.14  0.03   0.14  0.03   0.69 -0.25\n"
                + "2.5   0.58 -0.42   0.17  0.01   0.17  0.01   0.54 -0.36\n"
                + "5.0   0.42 -0.40   0.20 -0.02   0.20 -0.02   0.40 -0.35\n"
                + "7.5   0.28 -0.26   0.24 -0.05   0.24 -0.05   0.27 -0.22\n"
                + "10.0  0.16 -0.10   0.28 -0.08   0.28 -0.08   0.15 -0.09\n";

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

            _robotAnimTimer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(20)
            };
            _robotAnimTimer.Tick += OnRobotAnimTick;

            UpdateWizardText();
            Loaded += delegate
            {
                SeedDefaultPipelineIfEmpty();
                RenderWiringCardPreview(_activeWiringCard);
                UpdateRobotPreview();
                RunPidStepSimulationAndPlot();
                RedrawPipelineCanvas();
                UpdateLiveStatusBanner();
                OnRunRfTouchstone(null, null);
                OnRunOfflineAi(null, null);
                OnRunEwmaDrift(null, null);
            };
            Closed += delegate
            {
                _liveStatusTimer.Stop();
                _robotAnimTimer.Stop();
                if (_liveTap != null)
                {
                    _liveTap.Dispose();
                    _liveTap = null;
                }
            };
        }

        // ---------------- Global Live Scope Integration ----------------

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
            if (ScopeTapHub.IsPlanarFftActiveFor(header))
            {
                Enf.OcsFFT.Core.Acquisition.PlanarFftSnapshotInfo pInfo;
                if (ScopeTapHub.TrySnapshotLatestPlanarFft(header, chIdx, _liveReadBuf, out pInfo)
                    && pInfo.Copied > 0)
                {
                    samples = new double[pInfo.Copied];
                    Array.Copy(_liveReadBuf, samples, pInfo.Copied);
                    sampleRateHz = pInfo.SampleRateHz > 0.0 ? pInfo.SampleRateHz : (header.SampleRateHz > 0.0 ? header.SampleRateHz : 100000.0);
                    unit = header.UnitOf(chIdx);
                    note = "LIVE CH" + (chIdx + 1) + " (" + pInfo.Copied + " smp @ "
                        + (sampleRateHz / 1000.0).ToString("0.##", CultureInfo.InvariantCulture) + " kS/s, " + unit + ")";
                    return true;
                }
                note = "Live Scope CH" + (chIdx + 1) + " has no planar samples yet.";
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
            if (UseLiveScopeCheck == null || UseLiveScopeCheck.IsChecked != true)
            {
                GlobalStatusText.Text = "Source: Synthetic / offline labs (enable 'Use Live Scope Stream' to tap hardware).";
                return;
            }
            int chIdx = SelectedScopeChannelIndex();
            ScopeTapRunHeader header = ScopeTapHub.Current;
            if (header != null && ScopeTapHub.IsPlanarFftActiveFor(header))
            {
                long pg, epoch;
                if (ScopeTapHub.TryGetPlanarFftCursor(header, chIdx, out pg, out epoch) && pg > 0)
                {
                    GlobalStatusText.Text = "LIVE CH" + (chIdx + 1) + ": " + pg + " planar samples @ "
                        + (header.SampleRateHz / 1000.0).ToString("0.##", CultureInfo.InvariantCulture)
                        + " kS/s (" + header.UnitOf(chIdx) + ") | Running=" + header.Running;
                    return;
                }
            }
            ScopeTapChannel ch = (chIdx >= 0 && chIdx < ScopeTapHub.Channels.Length) ? ScopeTapHub.Channels[chIdx] : null;
            if (header == null || ch == null || ch.Written <= 0)
            {
                GlobalStatusText.Text = "LIVE TAP ARMED: waiting for Oscilloscope CH" + (chIdx + 1) + " frames...";
                return;
            }
            GlobalStatusText.Text = "LIVE CH" + (chIdx + 1) + ": " + ch.Written + " samples @ "
                + (header.SampleRateHz / 1000.0).ToString("0.##", CultureInfo.InvariantCulture)
                + " kS/s (" + header.UnitOf(chIdx) + ") | Running=" + header.Running;
        }

        private void OnLiveScopeToggled(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded) return;
            EnsureTapSubscription(UseLiveScopeCheck.IsChecked == true);
            UpdateLiveStatusBanner();
        }

        private void OnLiveChannelChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            UpdateLiveStatusBanner();
        }

        private void OnRefreshLiveScope(object sender, RoutedEventArgs e)
        {
            UpdateLiveStatusBanner();
        }

        private void OnMainTabChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            if (MainTabs.SelectedIndex == 4)
            {
                UpdateRobotPreview();
                RunPidStepSimulationAndPlot();
            }
            else if (MainTabs.SelectedIndex == 5)
            {
                RedrawPipelineCanvas();
            }
        }

        // ---------------- Generic Engineering Plotter Helper ----------------

        private static void DrawXyPlot(
            Canvas c,
            string title,
            string xLabel,
            string yLabel,
            double[] x,
            double[] y1,
            Color c1,
            double[] y2 = null,
            Color? c2 = null,
            int highlightIdx = -1,
            double? hLineVal = null,
            string hLineLabel = null)
        {
            if (c == null) return;
            c.Children.Clear();
            double w = c.ActualWidth > 40 ? c.ActualWidth : 520;
            double h = c.ActualHeight > 40 ? c.ActualHeight : 210;
            double left = 52, right = 14, top = 22, bottom = 26;
            double pw = Math.Max(40, w - left - right);
            double ph = Math.Max(40, h - top - bottom);

            var gridBrush = new SolidColorBrush(Color.FromRgb(30, 41, 59));
            var axisBrush = new SolidColorBrush(Color.FromRgb(100, 116, 139));
            var textBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184));

            for (int g = 0; g <= 4; g++)
            {
                double gy = top + ph * g / 4.0;
                c.Children.Add(new Line { X1 = left, Y1 = gy, X2 = left + pw, Y2 = gy, Stroke = gridBrush, StrokeThickness = 0.8 });
                double gx = left + pw * g / 4.0;
                c.Children.Add(new Line { X1 = gx, Y1 = top, X2 = gx, Y2 = top + ph, Stroke = gridBrush, StrokeThickness = 0.8 });
            }
            c.Children.Add(new Rectangle { Width = pw, Height = ph, Stroke = axisBrush, StrokeThickness = 1 });
            Canvas.SetLeft(c.Children[c.Children.Count - 1], left);
            Canvas.SetTop(c.Children[c.Children.Count - 1], top);

            var titleTb = new TextBlock
            {
                Text = title,
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                FontWeight = FontWeights.Bold
            };
            Canvas.SetLeft(titleTb, left);
            Canvas.SetTop(titleTb, 3);
            c.Children.Add(titleTb);

            if (x == null || y1 == null || x.Length < 2 || y1.Length < 2) return;
            int n = Math.Min(x.Length, y1.Length);
            double xMin = x[0], xMax = x[0], yMin = y1[0], yMax = y1[0];
            for (int i = 0; i < n; i++)
            {
                if (double.IsNaN(x[i]) || double.IsInfinity(x[i])) continue;
                if (x[i] < xMin) xMin = x[i];
                if (x[i] > xMax) xMax = x[i];
                if (!double.IsNaN(y1[i]) && !double.IsInfinity(y1[i]))
                {
                    if (y1[i] < yMin) yMin = y1[i];
                    if (y1[i] > yMax) yMax = y1[i];
                }
                if (y2 != null && i < y2.Length && !double.IsNaN(y2[i]) && !double.IsInfinity(y2[i]))
                {
                    if (y2[i] < yMin) yMin = y2[i];
                    if (y2[i] > yMax) yMax = y2[i];
                }
            }
            if (hLineVal.HasValue && !double.IsNaN(hLineVal.Value))
            {
                if (hLineVal.Value < yMin) yMin = hLineVal.Value;
                if (hLineVal.Value > yMax) yMax = hLineVal.Value;
            }
            if (Math.Abs(xMax - xMin) < 1e-12) xMax = xMin + 1.0;
            if (Math.Abs(yMax - yMin) < 1e-12) { yMax = yMin + 1.0; yMin -= 1.0; }
            double yPad = 0.08 * (yMax - yMin);
            yMin -= yPad;
            yMax += yPad;

            Func<double, double> mapX = xv => left + (xv - xMin) / (xMax - xMin) * pw;
            Func<double, double> mapY = yv => top + ph - (yv - yMin) / (yMax - yMin) * ph;

            // Y & X tick labels
            for (int t = 0; t <= 2; t++)
            {
                double val = yMin + (yMax - yMin) * (2 - t) / 2.0;
                var ytb = new TextBlock { Text = FormatCompact(val), Foreground = textBrush, FontFamily = new FontFamily("Consolas"), FontSize = 9.5 };
                Canvas.SetLeft(ytb, 4);
                Canvas.SetTop(ytb, top + ph * t / 2.0 - 7);
                c.Children.Add(ytb);
            }
            var xl0 = new TextBlock { Text = FormatCompact(xMin), Foreground = textBrush, FontFamily = new FontFamily("Consolas"), FontSize = 9.5 };
            Canvas.SetLeft(xl0, left);
            Canvas.SetTop(xl0, top + ph + 4);
            c.Children.Add(xl0);

            var xlMid = new TextBlock { Text = xLabel + " / " + yLabel, Foreground = textBrush, FontFamily = new FontFamily("Consolas"), FontSize = 9.5 };
            Canvas.SetLeft(xlMid, left + pw * 0.34);
            Canvas.SetTop(xlMid, top + ph + 4);
            c.Children.Add(xlMid);

            var xl1 = new TextBlock { Text = FormatCompact(xMax), Foreground = textBrush, FontFamily = new FontFamily("Consolas"), FontSize = 9.5 };
            Canvas.SetLeft(xl1, left + pw - 38);
            Canvas.SetTop(xl1, top + ph + 4);
            c.Children.Add(xl1);

            if (hLineVal.HasValue && !double.IsNaN(hLineVal.Value))
            {
                double hy = mapY(hLineVal.Value);
                c.Children.Add(new Line
                {
                    X1 = left, Y1 = hy, X2 = left + pw, Y2 = hy,
                    Stroke = new SolidColorBrush(Color.FromRgb(245, 158, 11)),
                    StrokeThickness = 1.2,
                    StrokeDashArray = new DoubleCollection { 4, 3 }
                });
                if (!string.IsNullOrEmpty(hLineLabel))
                {
                    var htb = new TextBlock
                    {
                        Text = hLineLabel,
                        Foreground = new SolidColorBrush(Color.FromRgb(251, 191, 36)),
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = 9.5
                    };
                    Canvas.SetLeft(htb, left + 6);
                    Canvas.SetTop(htb, Math.Max(top + 2, hy - 14));
                    c.Children.Add(htb);
                }
            }

            if (y2 != null && c2.HasValue)
            {
                var pl2 = new Polyline { Stroke = new SolidColorBrush(c2.Value), StrokeThickness = 1.6 };
                int m2 = Math.Min(n, y2.Length);
                int step2 = Math.Max(1, m2 / 600);
                for (int i = 0; i < m2; i += step2)
                {
                    if (double.IsNaN(y2[i]) || double.IsInfinity(y2[i])) continue;
                    pl2.Points.Add(new Point(mapX(x[i]), mapY(y2[i])));
                }
                c.Children.Add(pl2);
            }

            var pl1 = new Polyline { Stroke = new SolidColorBrush(c1), StrokeThickness = 2.0 };
            int step1 = Math.Max(1, n / 600);
            for (int i = 0; i < n; i += step1)
            {
                if (double.IsNaN(y1[i]) || double.IsInfinity(y1[i])) continue;
                pl1.Points.Add(new Point(mapX(x[i]), mapY(y1[i])));
            }
            c.Children.Add(pl1);

            if (highlightIdx >= 0 && highlightIdx < n && !double.IsNaN(y1[highlightIdx]))
            {
                double hx = mapX(x[highlightIdx]);
                double hy = mapY(y1[highlightIdx]);
                var marker = new Ellipse
                {
                    Width = 9, Height = 9,
                    Fill = new SolidColorBrush(Color.FromRgb(239, 68, 68)),
                    Stroke = Brushes.White,
                    StrokeThickness = 1.5
                };
                Canvas.SetLeft(marker, hx - 4.5);
                Canvas.SetTop(marker, hy - 4.5);
                c.Children.Add(marker);
            }
        }

        private static string FormatCompact(double v)
        {
            double a = Math.Abs(v);
            if (a >= 1e6) return (v / 1e6).ToString("0.##", CultureInfo.InvariantCulture) + "M";
            if (a >= 1e3) return (v / 1e3).ToString("0.##", CultureInfo.InvariantCulture) + "k";
            if (a > 0 && a < 1e-3) return v.ToString("0.##e0", CultureInfo.InvariantCulture);
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        }

        // ---------------- Tab 1: Current, Diode I-V, Regulator, Impedance, Health & Wiring ----------------

        private bool TryPassTab1Safety(out string reason)
        {
            var profile = LabSafetyProfile.BoardDirect3V3();
            int checkedCount = 0;
            if (SafetyConsentCheck != null && SafetyConsentCheck.IsChecked == true) checkedCount++;
            if (DividerFuseCheck != null && DividerFuseCheck.IsChecked == true) checkedCount++;
            var consent = new SafetyConsentRecord
            {
                LabId = "PowerHealth",
                OperatorName = "BenchUser",
                Accepted = SafetyConsentCheck != null && SafetyConsentCheck.IsChecked == true,
                CheckedItems = checkedCount
            };
            if (!profile.IsConsentSatisfied(consent, out reason))
                return false;
            reason = "";
            return true;
        }

        private void OnPowerPlotResized(object sender, SizeChangedEventArgs e)
        {
            if (_lastPowerX != null && _lastPowerY != null)
            {
                DrawXyPlot(PowerPlotCanvas, _lastPowerTitle, _lastPowerXLabel, _lastPowerYLabel,
                    _lastPowerX, _lastPowerY, Color.FromRgb(56, 189, 248),
                    _lastPowerY2, Color.FromRgb(245, 158, 11), _lastPowerMarkerIdx);
            }
        }

        private void OnRunCurrentHealth(object sender, RoutedEventArgs e)
        {
            double shunt, battV;
            if (!double.TryParse(ShuntOhmBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out shunt) || shunt <= 0) shunt = 0.1;
            if (!double.TryParse(BattVoltsBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out battV)) battV = 3.7;
            bool hasDiv = DividerFuseCheck.IsChecked == true;

            string blockReason;
            if (!TryPassTab1Safety(out blockReason))
            {
                CurrentHealthOutput.Text = "LOCKED (LX-07): Confirm all external safety checklist items before running lab.\n" + blockReason;
                return;
            }

            double fs;
            double[] samples;
            string unit, liveNote, sourceLabel;
            double effectiveAmpGain = 50.0;
            if (TryReadLiveScope(SelectedScopeChannelIndex(), out samples, out fs, out unit, out liveNote))
            {
                if (!string.Equals(unit, "A", StringComparison.OrdinalIgnoreCase))
                {
                    for (int i = 0; i < samples.Length; i++) samples[i] /= shunt;
                    // Direct pin-voltage division V/R_shunt has unity amplifier gain (1.0), not 50x
                    effectiveAmpGain = 1.0;
                    sourceLabel = liveNote + " (converted V / " + shunt.ToString("0.###", CultureInfo.InvariantCulture) + " Ohm -> A, AmpGain=1)";
                }
                else
                    sourceLabel = liveNote;
            }
            else
            {
                fs = 20000.0;
                samples = new double[2048];
                for (int i = 0; i < samples.Length; i++)
                {
                    double t = i / fs;
                    double inrush = t < 0.01 ? 0.0 : 1.15 * Math.Exp(-(t - 0.01) / 0.008);
                    samples[i] = 0.15 + inrush + 0.012 * Math.Sin(2.0 * Math.PI * 120.0 * t);
                }
                sourceLabel = "Synthetic inrush transient (20 kS/s, peak ~1.3 A)";
            }

            CurrentAnalysisResult cr = CurrentAnalysis.Analyze(samples, fs, null, new CurrentAnalysisOptions
            {
                ShuntOhms = shunt,
                AmpGain = effectiveAmpGain,
                ShuntRatedWatts = 0.5,
                SupplyVolts = 3.3,
                BatteryCapacityMah = 1200.0
            });

            var tx = new double[samples.Length];
            for (int i = 0; i < tx.Length; i++) tx[i] = i * 1000.0 / fs;
            _lastPowerTitle = "Current Waveform & Inrush Transient (LX-10)";
            _lastPowerXLabel = "ms";
            _lastPowerYLabel = "Amps (A)";
            _lastPowerX = tx;
            _lastPowerY = samples;
            _lastPowerY2 = null;
            _lastPowerMarkerIdx = cr.Inrush.PeakIndex;
            DrawXyPlot(PowerPlotCanvas, _lastPowerTitle, _lastPowerXLabel, _lastPowerYLabel,
                tx, samples, Color.FromRgb(56, 189, 248), null, null, cr.Inrush.PeakIndex,
                cr.Inrush.SteadyStateAmps, "Steady=" + cr.Inrush.SteadyStateAmps.ToString("F3", CultureInfo.InvariantCulture) + " A");

            var sb = new StringBuilder();
            sb.AppendLine("=== Current, Inrush & GUM Uncertainty (LX-10) ===");
            sb.AppendLine("Source: " + sourceLabel);
            sb.AppendLine("Mean A: " + cr.MeanAmps.ToString("F4", CultureInfo.InvariantCulture)
                + " | RMS A: " + cr.RmsAmps.ToString("F4", CultureInfo.InvariantCulture)
                + " | Peak A: " + cr.PeakAmps.ToString("F4", CultureInfo.InvariantCulture));
            sb.AppendLine("Charge (mAh): " + cr.ChargeMilliAmpHours.ToString("F5", CultureInfo.InvariantCulture)
                + " | Energy (mWh): " + cr.EnergyMilliWattHours.ToString("F5", CultureInfo.InvariantCulture));
            sb.AppendLine("Inrush Peak A: " + cr.Inrush.PeakAmps.ToString("F4", CultureInfo.InvariantCulture)
                + " | Steady A: " + cr.Inrush.SteadyStateAmps.ToString("F4", CultureInfo.InvariantCulture)
                + " | Tau (ms): " + (double.IsNaN(cr.Inrush.TauSeconds) ? "N/A" : (cr.Inrush.TauSeconds * 1000.0).ToString("F2", CultureInfo.InvariantCulture)));
            if (cr.Uncertainty != null)
                sb.AppendLine("GUM Uncertainty: " + cr.Uncertainty.FormatSummary());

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
                sb.AppendLine("DCIR (Ohm): " + dcir.ToString("F4", CultureInfo.InvariantCulture)
                    + " | OCV: " + ocv.OcvVolts.ToString("F3", CultureInfo.InvariantCulture)
                    + " V | SoC: LOCKED (uncalibrated)");
            }
            CurrentHealthOutput.Text = sb.ToString();
        }

        private void OnRunDiodeTracer(object sender, RoutedEventArgs e)
        {
            string blockReason;
            if (!TryPassTab1Safety(out blockReason))
            {
                CurrentHealthOutput.Text = "LOCKED (LX-07): " + blockReason;
                return;
            }

            // Generate Shockley diode + 5.1V Zener breakdown curve over 100 Ohm series resistor
            int n = 160;
            var vDac = new double[n];
            var vCh1 = new double[n];
            double rSeries = 100.0;
            double isat = 2.5e-9;
            double nVt = 1.8 * 0.02585;

            for (int k = 0; k < n; k++)
            {
                double vs = -7.0 + 9.0 * k / (n - 1);
                vDac[k] = vs;
                double vd = vs;
                if (vs > 0)
                {
                    // Solve vd + rSeries * isat * (exp(vd/nVt) - 1) = vs
                    vd = Math.Min(0.85, vs);
                    for (int it = 0; it < 20; it++)
                    {
                        double ex = Math.Exp(Math.Min(40.0, vd / nVt));
                        double f = vd + rSeries * isat * (ex - 1.0) - vs;
                        double df = 1.0 + rSeries * isat * ex / nVt;
                        vd -= f / df;
                    }
                }
                else if (vs < -5.1)
                {
                    vd = -5.1 + (vs + 5.1) * 0.06; // Zener knee around -5.1 V
                }
                vCh1[k] = vd;
            }

            DiodeIVCurve iv = DiodeMetrics.ExtractIV(vDac, vCh1, rSeries);
            double vf1mA = DiodeMetrics.ForwardVoltage(iv.V, iv.I, 1e-3);
            double nIdeal = DiodeMetrics.IdealityFactor(iv.V, iv.I);
            double rd = DiodeMetrics.DynamicResistance(iv.V, iv.I, vf1mA);
            double ileak = DiodeMetrics.ReverseLeakageMean(iv.V, iv.I);
            double? vz = DiodeMetrics.ZenerVoltage(iv.V, iv.I, 0.005);

            var iMa = new double[iv.I.Length];
            for (int k = 0; k < iMa.Length; k++) iMa[k] = iv.I[k] * 1000.0;

            _lastPowerTitle = "Diode / Zener I-V Curve Tracer (LX-11.2)";
            _lastPowerXLabel = "Vd (V)";
            _lastPowerYLabel = "Current (mA)";
            _lastPowerX = iv.V;
            _lastPowerY = iMa;
            _lastPowerY2 = null;
            _lastPowerMarkerIdx = -1;
            DrawXyPlot(PowerPlotCanvas, _lastPowerTitle, _lastPowerXLabel, _lastPowerYLabel,
                iv.V, iMa, Color.FromRgb(16, 185, 129), null, null, -1, 0.0, "I = 0 mA");

            CurrentHealthOutput.Text =
                "=== Diode & Zener I-V Curve Tracer (LX-11.2) ===\n"
                + "Vf (@ 1 mA):       " + vf1mA.ToString("F4", CultureInfo.InvariantCulture) + " V\n"
                + "Ideality Factor n: " + nIdeal.ToString("F3", CultureInfo.InvariantCulture) + "\n"
                + "Dynamic Rd (@1mA): " + rd.ToString("F2", CultureInfo.InvariantCulture) + " Ohm\n"
                + "Reverse Leakage:   " + (ileak * 1e6).ToString("F3", CultureInfo.InvariantCulture) + " uA\n"
                + "Zener Breakdown:   " + (vz.HasValue ? (vz.Value.ToString("F3", CultureInfo.InvariantCulture) + " V") : "None detected");
        }

        private void OnRunRegulatorLab(object sender, RoutedEventArgs e)
        {
            string blockReason;
            if (!TryPassTab1Safety(out blockReason))
            {
                CurrentHealthOutput.Text = "LOCKED (LX-07): " + blockReason;
                return;
            }

            double fs = 50000.0, dt = 1.0 / fs;
            int n = 400;
            var tMs = new double[n];
            var vOut = new double[n];
            var vAc = new double[n];
            for (int i = 0; i < n; i++)
            {
                double t = i * dt;
                tMs[i] = t * 1000.0;
                double env = t < 0.0005 ? 0.0 : 3.3 * (1.0 - Math.Exp(-(t - 0.0005) / 0.0009));
                double ring = t < 0.0005 ? 0.0 : 0.14 * Math.Exp(-(t - 0.0005) / 0.0012) * Math.Sin(2.0 * Math.PI * 1400.0 * t);
                double rip = 0.018 * Math.Sin(2.0 * Math.PI * 12000.0 * t);
                vOut[i] = env + ring + rip;
                vAc[i] = rip;
            }

            double lineReg = RegulatorMetrics.LineRegulationPct(new[] { 4.5, 5.5 }, new[] { 3.302, 3.306 });
            double loadReg = RegulatorMetrics.LoadRegulationPct(3.305, 3.289);
            double ripplePp = RegulatorMetrics.RipplePp(vAc);
            double psrr = RegulatorMetrics.PsrrDb(0.5, ripplePp);
            RegulatorStartupResult st = RegulatorMetrics.StartupMetrics(vOut, dt, 3.3, 0.02);

            _lastPowerTitle = "LDO / Buck Regulator Startup & Ripple (LX-11.3)";
            _lastPowerXLabel = "ms";
            _lastPowerYLabel = "Vout (V)";
            _lastPowerX = tMs;
            _lastPowerY = vOut;
            _lastPowerY2 = null;
            _lastPowerMarkerIdx = -1;
            DrawXyPlot(PowerPlotCanvas, _lastPowerTitle, _lastPowerXLabel, _lastPowerYLabel,
                tMs, vOut, Color.FromRgb(168, 85, 247), null, null, -1, 3.3, "Vnom = 3.30 V");

            CurrentHealthOutput.Text =
                "=== Voltage Regulator Characterization (LX-11.3) ===\n"
                + "Line Regulation:   " + lineReg.ToString("F4", CultureInfo.InvariantCulture) + " %/V\n"
                + "Load Regulation:   " + loadReg.ToString("F4", CultureInfo.InvariantCulture) + " %\n"
                + "Output Ripple PP:  " + (ripplePp * 1000.0).ToString("F2", CultureInfo.InvariantCulture) + " mVpp\n"
                + "PSRR (@12 kHz):    " + psrr.ToString("F2", CultureInfo.InvariantCulture) + " dB\n"
                + "Startup Settling:  " + (st.SettlingSeconds * 1000.0).ToString("F3", CultureInfo.InvariantCulture) + " ms\n"
                + "Overshoot:         " + st.OvershootPct.ToString("F2", CultureInfo.InvariantCulture) + " %\n"
                + "Peak / Steady V:   " + st.PeakVolts.ToString("F3", CultureInfo.InvariantCulture) + " / " + st.FinalSteadyVolts.ToString("F3", CultureInfo.InvariantCulture) + " V\n"
                + "Settled (2%):      " + st.Settled;
        }

        private void OnRunImpedanceFit(object sender, RoutedEventArgs e)
        {
            string blockReason;
            if (!TryPassTab1Safety(out blockReason))
            {
                CurrentHealthOutput.Text = "LOCKED (LX-07): " + blockReason;
                return;
            }

            double trueR = 2.2, trueL = 47e-6, trueC = 4.7e-6;
            double[] freqs =
            {
                100, 200, 500, 1000, 2000, 4000, 7000, 10000, 10700, 12000, 15000, 25000, 50000, 100000
            };
            var omega = new double[freqs.Length];
            var zArr = new System.Numerics.Complex[freqs.Length];
            var fKHz = new double[freqs.Length];
            var zMag = new double[freqs.Length];
            var zPhase = new double[freqs.Length];

            for (int i = 0; i < freqs.Length; i++)
            {
                double w = 2.0 * Math.PI * freqs[i];
                omega[i] = w;
                fKHz[i] = freqs[i] / 1000.0;
                zArr[i] = new System.Numerics.Complex(trueR, w * trueL - 1.0 / (w * trueC));
                zMag[i] = zArr[i].Magnitude;
                zPhase[i] = zArr[i].Phase * 180.0 / Math.PI;
            }

            RlcFitResult fit = ImpedanceMetrics.FitRlcSeries(zArr, omega);
            double cLow = ImpedanceMetrics.FindCapacitance(zArr, omega);
            double lHigh = ImpedanceMetrics.FindInductance(zArr, omega);
            double esr = ImpedanceMetrics.FindEsr(zArr, omega);
            double srf = ImpedanceMetrics.FindSrfHz(zArr, omega);

            int srfIdx = 0;
            for (int i = 1; i < zMag.Length; i++)
                if (zMag[i] < zMag[srfIdx]) srfIdx = i;

            _lastPowerTitle = "Impedance Sweep |Z(f)| & Series Resonance SRF (LX-11.1)";
            _lastPowerXLabel = "f (kHz)";
            _lastPowerYLabel = "|Z| (Ohm)";
            _lastPowerX = fKHz;
            _lastPowerY = zMag;
            _lastPowerY2 = null;
            _lastPowerMarkerIdx = srfIdx;
            DrawXyPlot(PowerPlotCanvas, _lastPowerTitle, _lastPowerXLabel, _lastPowerYLabel,
                fKHz, zMag, Color.FromRgb(56, 189, 248), null, null, srfIdx, esr, "ESR=" + esr.ToString("F2", CultureInfo.InvariantCulture) + " Ohm");

            CurrentHealthOutput.Text =
                "=== Passive Impedance & Series RLC Fit (LX-11.1) ===\n"
                + "True Model:   R=" + trueR.ToString("0.##", CultureInfo.InvariantCulture)
                + " Ohm, L=47.0 uH, C=4.70 uF\n"
                + "Fitted RLC:   R=" + fit.R.ToString("F3", CultureInfo.InvariantCulture)
                + " Ohm, L=" + (fit.L * 1e6).ToString("F2", CultureInfo.InvariantCulture)
                + " uH, C=" + (fit.C * 1e6).ToString("F3", CultureInfo.InvariantCulture)
                + " uF (RMS err=" + (fit.RelativeRmsError * 100.0).ToString("F3", CultureInfo.InvariantCulture) + "%)\n"
                + "C (low-f):    " + (cLow * 1e6).ToString("F3", CultureInfo.InvariantCulture) + " uF\n"
                + "L (high-f):   " + (lHigh * 1e6).ToString("F2", CultureInfo.InvariantCulture) + " uH\n"
                + "ESR (min|Z|): " + esr.ToString("F3", CultureInfo.InvariantCulture) + " Ohm\n"
                + "SRF:          " + srf.ToString("F1", CultureInfo.InvariantCulture) + " Hz\n"
                + "Q @ 100 Hz:   " + ImpedanceMetrics.FindQAtIndex(zArr[0]).ToString("F2", CultureInfo.InvariantCulture);
        }

        private void OnRunBusHealth(object sender, RoutedEventArgs e)
        {
            var stats = new CanSessionStats
            {
                TotalFrames = 12000,
                ErrorFrames = 144,
                StuffErrors = 48,
                AckMissingErrors = 72,
                OverloadFrames = 24,
                BusLoadPct = 68.5,
                DominantIdRatio = 0.24,
                InterFrameGapStdSeconds = 0.00018,
                CaptureSeconds = 1.0
            };
            FeatureSet feats = BusHealthMetrics.ExtractBusFeatures(stats);
            Verdict v = BusHealthMetrics.EvaluateBusHealth(stats, null);
            _lastHealthVerdict = v.Status;

            var bx = new double[24];
            var by = new double[24];
            for (int i = 0; i < bx.Length; i++)
            {
                bx[i] = i * 40.0;
                by[i] = i == 12 ? 12.0 : (1.2 + 0.4 * Math.Sin(i * 0.7));
            }
            _lastPowerTitle = "CAN Bus Frame Error Rate Burst (LX-14)";
            _lastPowerXLabel = "ms";
            _lastPowerYLabel = "Error %";
            _lastPowerX = bx;
            _lastPowerY = by;
            _lastPowerY2 = null;
            _lastPowerMarkerIdx = 12;
            DrawXyPlot(PowerPlotCanvas, _lastPowerTitle, _lastPowerXLabel, _lastPowerYLabel,
                bx, by, Color.FromRgb(239, 68, 68), null, null, 12, 5.0, "5% Fail Limit");

            CurrentHealthOutput.Text =
                "=== CAN / Protocol Bus Health Verdict (LX-14) ===\n"
                + "Total Frames:   " + stats.TotalFrames + " (Load=" + stats.BusLoadPct.ToString("F1", CultureInfo.InvariantCulture) + "%)\n"
                + "Error Frames:   " + stats.ErrorFrames + " (Stuff=" + stats.StuffErrors + ", ACK=" + stats.AckMissingErrors + ")\n"
                + "Error Rate:     " + (feats.GetValueOrNaN("error_rate") * 100.0).ToString("F2", CultureInfo.InvariantCulture) + " %\n"
                + "Bus Verdict:    " + v.Status + " | " + v.Summary + "\n"
                + "Tip: Click 'Jump Scope/LA' to navigate open Scope / LA windows to the anomaly.";
        }

        private void OnCrossWindowJump(object sender, RoutedEventArgs e)
        {
            double tTarget = 0.0048;
            long sampleIdx = 480;
            CrossWindowEventBus.NavigateTo(sampleIdx, "LabExpansionHub", tTarget, "Anomaly Marker (t=4.80 ms)");
            CurrentHealthOutput.Text =
                "=== CrossWindowEventBus.NavigateTo Dispatched (LX-14) ===\n"
                + "SampleIndex: " + sampleIdx + " | Time: " + (tTarget * 1000.0).ToString("F2", CultureInfo.InvariantCulture) + " ms\n"
                + "Any open OscilloscopeWindow or LogicAnalyzerWindow has been centered on this event.";
        }

        private void OnImportSimData(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Import LTspice / CSV Simulation Waveform",
                Filter = "CSV/TXT (*.csv;*.txt)|*.csv;*.txt|All (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                string txt = File.ReadAllText(dlg.FileName, Encoding.UTF8);
                SimImportResult res = SimDataImporter.Import(txt);
                if (res.Y.Length < 2)
                {
                    CurrentHealthOutput.Text = "Imported file has fewer than 2 samples.";
                    return;
                }
                _lastPowerTitle = "Imported Simulation Waveform (" + res.LinesParsed + " pts)";
                _lastPowerXLabel = "X / Time";
                _lastPowerYLabel = "Y";
                _lastPowerX = res.X;
                _lastPowerY = res.Y;
                _lastPowerY2 = null;
                _lastPowerMarkerIdx = -1;
                DrawXyPlot(PowerPlotCanvas, _lastPowerTitle, _lastPowerXLabel, _lastPowerYLabel,
                    res.X, res.Y, Color.FromRgb(56, 189, 248));
                CurrentHealthOutput.Text = "Imported " + res.LinesParsed + " samples from " + System.IO.Path.GetFileName(dlg.FileName);
            }
            catch (Exception ex)
            {
                CurrentHealthOutput.Text = "Sim import error: " + ex.Message;
            }
        }

        private void OnExportSimData(object sender, RoutedEventArgs e)
        {
            double[] y = _lastPowerY;
            if (y == null || y.Length < 2)
            {
                y = new double[256];
                for (int i = 0; i < y.Length; i++) y[i] = Math.Sin(2.0 * Math.PI * 5.0 * i / 256.0);
            }
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export Simulation / Captured Waveform CSV",
                Filter = "CSV (*.csv)|*.csv",
                FileName = "ocsfft_waveform.csv"
            };
            if (dlg.ShowDialog(this) == true)
            {
                string csv = SimDataExporter.Export(y, new SignalExportOptions
                {
                    Format = SimExportFileFormat.CsvTwoColumn,
                    UseTimeAxis = true,
                    SampleRateHz = 20000.0,
                    SymbolName = "ocs_wave"
                });
                File.WriteAllText(dlg.FileName, csv, Encoding.UTF8);
                CurrentHealthOutput.Text = "Exported " + y.Length + " samples to: " + dlg.FileName;
            }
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

            int minRuns = HealthEvalOptions.Default.MinGoldenRuns;
            if (_capturedGolden.Count >= minRuns)
                _customBaseline = HealthEvaluator.BuildBaseline("user-golden", "Bench-DUT", "Health", _capturedGolden);

            CurrentHealthOutput.Text = "Captured golden sample #" + _capturedGolden.Count
                + " (" + liveNote + ").\n"
                + (_capturedGolden.Count >= minRuns
                    ? "Custom baseline updated (" + _capturedGolden.Count + " runs) and ready for Health Verdict!"
                    : "Capture at least " + minRuns + " golden runs (or click Evaluate Health Verdict for demo).");
        }

        private void OnSaveBaselineJson(object sender, RoutedEventArgs e)
        {
            if (_customBaseline == null)
            {
                CurrentHealthOutput.Text = "No custom baseline built yet (capture >= "
                    + HealthEvalOptions.Default.MinGoldenRuns + " golden samples first).";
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
                File.WriteAllText(dlg.FileName, BaselineJson.Serialize(_customBaseline), Encoding.UTF8);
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
                try
                {
                    _customBaseline = BaselineJson.Deserialize(File.ReadAllText(dlg.FileName, Encoding.UTF8));
                    CurrentHealthOutput.Text = "Loaded Baseline '" + _customBaseline.DeviceName
                        + "' (runs=" + _customBaseline.GoldenRunCount + ") from: " + dlg.FileName;
                }
                catch (Exception ex)
                {
                    CurrentHealthOutput.Text = "Failed to load Baseline JSON: " + ex.Message;
                }
            }
        }

        private void OnRunGoldenHealth(object sender, RoutedEventArgs e)
        {
            if (UseLiveScopeCheck != null && UseLiveScopeCheck.IsChecked == true)
            {
                string blockReason;
                if (!TryPassTab1Safety(out blockReason))
                {
                    CurrentHealthOutput.Text = "LOCKED (LX-07): Confirm safety checklist before tapping live scope.\n" + blockReason;
                    return;
                }
            }
            double fs = 20000.0;
            Baseline baseline = _customBaseline;
            string baselineSrc = _customBaseline != null ? ("Custom Baseline (" + _customBaseline.DeviceName + ")") : "Synthetic Golden Reference (8 runs)";

            if (baseline == null)
            {
                var golden = new List<FeatureSet>();
                var rng = new Random(7);
                for (int r = 0; r < 8; r++)
                {
                    var s = new double[1024];
                    for (int i = 0; i < s.Length; i++)
                        s[i] = 1.0 * Math.Sin(2.0 * Math.PI * 1000.0 * i / fs) + 0.015 * (rng.NextDouble() - 0.5);
                    golden.Add(FeatureExtractor.Compute(s, fs));
                }
                baseline = HealthEvaluator.BuildBaseline("golden-cap", "DUT-Golden", "Health", golden);
            }

            double[] testSig;
            double testFs;
            string unit, liveNote, testSource;
            if (TryReadLiveScope(SelectedScopeChannelIndex(), out testSig, out testFs, out unit, out liveNote))
            {
                testSource = liveNote;
            }
            else
            {
                testFs = fs;
                testSig = new double[1024];
                for (int i = 0; i < testSig.Length; i++)
                    testSig[i] = 0.62 * Math.Sin(2.0 * Math.PI * 1000.0 * i / testFs) + 0.14 * Math.Sin(2.0 * Math.PI * 3000.0 * i / testFs);
                testSource = "Synthetic degraded DUT (drop + 3rd harmonic)";
            }

            FeatureSet fsTest = FeatureExtractor.Compute(testSig, testFs, null, unit ?? "V");
            int clippedCount = 0;
            for (int i = 0; i < testSig.Length; i++)
            {
                if (Math.Abs(testSig[i]) >= 3.29) clippedCount++;
            }
            var qCtx = new HealthQualityContext
            {
                ClippedFraction = testSig.Length > 0 ? (double)clippedCount / testSig.Length : 0.0,
                MinSamples = 64
            };
            Verdict v = HealthEvaluator.Evaluate(baseline, fsTest, qCtx);
            _lastHealthVerdict = v.Status;

            var idxX = new double[Math.Min(512, testSig.Length)];
            var yPlot = new double[idxX.Length];
            for (int i = 0; i < idxX.Length; i++) { idxX[i] = i * 1000.0 / testFs; yPlot[i] = testSig[i]; }
            _lastPowerTitle = "Golden Health Test Waveform (" + v.Status + ")";
            _lastPowerXLabel = "ms";
            _lastPowerYLabel = unit ?? "V";
            _lastPowerX = idxX;
            _lastPowerY = yPlot;
            _lastPowerY2 = null;
            _lastPowerMarkerIdx = -1;
            DrawXyPlot(PowerPlotCanvas, _lastPowerTitle, _lastPowerXLabel, _lastPowerYLabel,
                idxX, yPlot, v.Status == VerdictStatus.Pass ? Color.FromRgb(16, 185, 129) : Color.FromRgb(239, 68, 68));

            var sb = new StringBuilder();
            sb.AppendLine("=== Health Verdict (LX-03 Advisory) ===");
            sb.AppendLine("Baseline:   " + baselineSrc);
            sb.AppendLine("Test Input: " + testSource);
            sb.AppendLine("Status:     " + v.Status + " | Score: " + v.Score.ToString("F2", CultureInfo.InvariantCulture)
                + " | Mahalanobis d: " + (double.IsNaN(v.MahalanobisDistance) ? "N/A" : v.MahalanobisDistance.ToString("F2", CultureInfo.InvariantCulture)));
            sb.AppendLine("Summary:    " + v.Summary);
            for (int i = 0; i < v.Evidence.Count; i++)
                sb.AppendLine("  * " + v.Evidence[i].Feature + ": obs=" + v.Evidence[i].Value.ToString("F4", CultureInfo.InvariantCulture)
                    + " vs ref=" + v.Evidence[i].BaselineMedian.ToString("F4", CultureInfo.InvariantCulture)
                    + " (z=" + v.Evidence[i].RobustZ.ToString("F2", CultureInfo.InvariantCulture) + ")");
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

        private void OnShowDiodeWiring(object sender, RoutedEventArgs e)
        {
            var card = new WiringCard { Title = "Diode / Zener I-V Tracer (DAC -> 100 Ohm -> DUT -> GND)" };
            card.Nodes.Add(new WiringNode { Id = "dac", Label = "DAC Out", X = 70, Y = 55 });
            card.Nodes.Add(new WiringNode { Id = "rser", Label = "R = 100 Ohm", X = 210, Y = 55 });
            card.Nodes.Add(new WiringNode { Id = "dut", Label = "Diode / Zener", X = 355, Y = 55 });
            card.Nodes.Add(new WiringNode { Id = "gnd", Label = "AGND", X = 490, Y = 55 });
            card.Nodes.Add(new WiringNode { Id = "ch1", Label = "Scope CH1", X = 355, Y = 115 });
            card.Edges.Add(new WiringEdge { From = "dac", To = "rser", Label = "V_sweep", Color = "#38BDF8" });
            card.Edges.Add(new WiringEdge { From = "rser", To = "dut", Label = "I = (Vd-V1)/R", Color = "#22C55E" });
            card.Edges.Add(new WiringEdge { From = "dut", To = "gnd", Label = "Return", Color = "#94A3B8" });
            card.Edges.Add(new WiringEdge { From = "dut", To = "ch1", Label = "V_anode", Color = "#F59E0B" });
            _activeWiringCard = card;
            RenderWiringCardPreview(card);
        }

        private void OnShowBatteryWiring(object sender, RoutedEventArgs e)
        {
            var card = new WiringCard { Title = "Battery Safety Lab (Inline Fuse + 2:1 Divider)" };
            card.Nodes.Add(new WiringNode { Id = "bat", Label = "Cell (+)", X = 70, Y = 55 });
            card.Nodes.Add(new WiringNode { Id = "fuse", Label = "Fuse 2A", X = 200, Y = 55 });
            card.Nodes.Add(new WiringNode { Id = "div", Label = "Divider 10k/10k", X = 350, Y = 55 });
            card.Nodes.Add(new WiringNode { Id = "adc", Label = "CH1 <= 3.3V", X = 500, Y = 55 });
            card.Edges.Add(new WiringEdge { From = "bat", To = "fuse", Label = "Vbat", Color = "#EF4444" });
            card.Edges.Add(new WiringEdge { From = "fuse", To = "div", Label = "Protected", Color = "#F59E0B" });
            card.Edges.Add(new WiringEdge { From = "div", To = "adc", Label = "Vbat / 2", Color = "#22C55E" });
            _activeWiringCard = card;
            RenderWiringCardPreview(card);
        }

        private void OnSaveWiringSvg(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save Wiring Diagram SVG",
                Filter = "SVG Image (*.svg)|*.svg",
                FileName = "wiring_card.svg"
            };
            if (dlg.ShowDialog(this) == true)
            {
                File.WriteAllText(dlg.FileName, _activeWiringCard.ToSvg(), Encoding.UTF8);
                CurrentHealthOutput.Text = "Saved wiring SVG to: " + dlg.FileName;
            }
        }

        private void RenderWiringCardPreview(WiringCard card)
        {
            WiringPreviewCanvas.Children.Clear();
            if (card == null) return;
            var title = new TextBlock
            {
                Text = card.Title,
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.5,
                FontWeight = FontWeights.Bold
            };
            Canvas.SetLeft(title, 10);
            Canvas.SetTop(title, 6);
            WiringPreviewCanvas.Children.Add(title);

            var byId = new Dictionary<string, WiringNode>(StringComparer.Ordinal);
            for (int i = 0; i < card.Nodes.Count; i++) byId[card.Nodes[i].Id] = card.Nodes[i];

            double ox = 16, oy = 18;
            for (int i = 0; i < card.Edges.Count; i++)
            {
                WiringEdge edge = card.Edges[i];
                WiringNode a, b;
                if (!byId.TryGetValue(edge.From, out a) || !byId.TryGetValue(edge.To, out b)) continue;
                Brush stroke = new SolidColorBrush(Color.FromRgb(56, 189, 248));
                try
                {
                    if (!string.IsNullOrEmpty(edge.Color))
                    {
                        var conv = ColorConverter.ConvertFromString(edge.Color);
                        if (conv is Color c) stroke = new SolidColorBrush(c);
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
                        FontSize = 9.5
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
                    MinWidth = 86, Height = 28, Padding = new Thickness(7, 2, 7, 2),
                    Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(96, 165, 250)),
                    BorderThickness = new Thickness(1.5),
                    CornerRadius = new CornerRadius(4),
                    Child = new TextBlock
                    {
                        Text = n.Label,
                        Foreground = Brushes.White,
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = 10.5,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                Canvas.SetLeft(box, n.X + ox - 43);
                Canvas.SetTop(box, n.Y + oy - 14);
                WiringPreviewCanvas.Children.Add(box);
            }
        }

        // ---------------- Tab 2: Audio (+Mic), RF (Smith Chart + S2P + TDR), Filter (Bode + Pole-Zero) ----------------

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
                    x[i] = 0.25 * Math.Sin(2.0 * Math.PI * 440.0 * i / fs)
                         + 0.06 * Math.Sin(2.0 * Math.PI * 880.0 * i / fs);
                sourceLabel = "Synthetic 440 Hz + 2nd harmonic @ 48 kHz";
            }
            RunAudioPipelineAndPlot(x, fs, sourceLabel);
        }

        private async void OnCaptureMicAudio(object sender, RoutedEventArgs e)
        {
            if (WaveInMicrophone.GetDeviceCount() <= 0)
            {
                MicStatusText.Text = "No sound-card input device detected.";
                return;
            }

            MicCaptureBtn.IsEnabled = false;
            string[] mics = WaveInMicrophone.EnumerateDeviceNames();
            string micLabel = mics.Length > 0 ? mics[0] : "default sound card";
            MicStatusText.Text = "Recording 2.0 s @ 48 kHz from '" + micLabel + "'...";
            try
            {
                using (var mic = new WaveInMicrophone(48000, 1))
                {
                    if (!mic.TryOpen())
                    {
                        MicStatusText.Text = "Mic open failed: " + mic.OpenError;
                        return;
                    }
                    await Task.Delay(2000);
                    double[] captured = mic.ReadLatest(96000);
                    MicStatusText.Text = "Captured " + captured.Length + " samples from " + micLabel
                        + (mic.OverrunEvents > 0 ? (" [overruns=" + mic.OverrunEvents + "]") : "")
                        + " (" + WaveInMicrophone.ClockSyncNote + ")";
                    if (captured.Length >= 256)
                        RunAudioPipelineAndPlot(captured, mic.SampleRateHz, "Live Mic '" + micLabel + "' (" + captured.Length + " smp @ 48 kHz)");
                }
            }
            catch (Exception ex)
            {
                MicStatusText.Text = "Mic error: " + ex.Message;
            }
            finally
            {
                MicCaptureBtn.IsEnabled = true;
            }
        }

        private void RunAudioPipelineAndPlot(double[] x, double fs, string sourceLabel)
        {
            LoudnessResult lr = LoudnessMeter.AnalyzeMono(x, fs);
            double pitch = LoudnessMeter.EstimatePitchYinHz(x, fs);

            int nFft = 2048;
            while (nFft > x.Length && nFft > 256) nFft >>= 1;
            var block = new double[nFft];
            int start = Math.Max(0, x.Length - nFft);
            for (int i = 0; i < nFft && start + i < x.Length; i++)
            {
                double win = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (nFft - 1));
                block[i] = x[start + i] * win;
            }
            var re = new double[nFft / 2 + 1];
            var im = new double[nFft / 2 + 1];
            FftEngine.RealForward(block, re, im);

            int bins = re.Length;
            var fx = new double[bins];
            var db = new double[bins];
            var psd = new double[bins];
            double df = fs / nFft;
            for (int k = 0; k < bins; k++)
            {
                fx[k] = k * df;
                double mag = Math.Sqrt(re[k] * re[k] + im[k] * im[k]) / (nFft * 0.25);
                psd[k] = (mag * mag) / Math.Max(1e-9, df);
                db[k] = 20.0 * Math.Log10(Math.Max(1e-7, mag));
            }
            ObwResult obw = SpectrumMetrics.OccupiedBandwidth(psd, fx, 0.99);

            _tab2Mode = Tab2PlotMode.Audio;
            LeftPolarGroup.Header = "Audio Waveform (Tail)";
            RightFreqGroup.Header = "Audio FFT Spectrum (dBFS)";
            int tailN = Math.Min(1024, x.Length);
            var tx = new double[tailN];
            var ty = new double[tailN];
            for (int i = 0; i < tailN; i++) { tx[i] = i * 1000.0 / fs; ty[i] = x[x.Length - tailN + i]; }
            DrawXyPlot(PolarPlotCanvas, "Time Domain Tail", "ms", "Amp", tx, ty, Color.FromRgb(56, 189, 248));
            DrawXyPlot(FreqPlotCanvas, "Audio Spectrum (Hann FFT)", "Hz", "dBFS", fx, db, Color.FromRgb(34, 197, 94));

            AudioRfOutput.Text = "=== Audio BS.1770-5 / YIN & Spectrum Metrics (LX-12) ===\n"
                + "Source:              " + sourceLabel + "\n"
                + "Integrated Loudness: " + lr.IntegratedLufs.ToString("F2", CultureInfo.InvariantCulture) + " LUFS\n"
                + "Short-Term Max:      " + (lr.ShortTermValid ? (lr.ShortTermMaxLufs.ToString("F2", CultureInfo.InvariantCulture) + " LUFS") : "N/A (<3 s window)") + "\n"
                + "Loudness Range LRA:  " + (lr.LraValid ? (lr.LoudnessRangeLu.ToString("F2", CultureInfo.InvariantCulture) + " LU") : "N/A (<3 s window)") + "\n"
                + "True Peak (4x OS):   " + lr.TruePeakDbtp.ToString("F2", CultureInfo.InvariantCulture) + " dBTP\n"
                + "YIN Pitch Estimate:  " + (double.IsNaN(pitch) ? "Unvoiced / N/A" : (pitch.ToString("F3", CultureInfo.InvariantCulture) + " Hz")) + "\n"
                + "99% OBW:             " + obw.BandwidthHz.ToString("F1", CultureInfo.InvariantCulture) + " Hz ("
                + obw.LowFreqHz.ToString("F1", CultureInfo.InvariantCulture) + ".." + obw.HighFreqHz.ToString("F1", CultureInfo.InvariantCulture) + " Hz)\n"
                + "Spectrum Reference:  dBFS (uncalibrated sound-card full-scale)\n";
        }

        private void OnOpenFullRfLab(object sender, RoutedEventArgs e)
        {
            DspLabBridge.RequestOpenInstrument(Enf.OcsFFT.Core.WorkbenchInstruments.RfLab);
        }

        private void OnLoadTouchstoneFile(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open Touchstone S-Parameter File",
                Filter = "Touchstone (*.s1p;*.s2p;*.snp)|*.s1p;*.s2p;*.snp|All (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) == true)
            {
                try
                {
                    // Validate first: the extension states the port count and wins over the
                    // ambiguous header-less inference. Bad files leave the old text alone.
                    string text = File.ReadAllText(dlg.FileName, Encoding.UTF8);
                    int? hint = TouchstonePortHintFromName(dlg.FileName) ?? 2;
                    TouchstoneParser.Parse(text, hint);
                    _rfTouchstonePortHint = hint;
                    TouchstoneInputBox.Text = text;
                }
                catch (Exception ex)
                {
                    AudioRfOutput.Text = "Touchstone load error (previous input retained): " + ex.Message;
                    return;
                }
                OnRunRfTouchstone(sender, e);
            }
        }

        private void OnRfPlotModeChanged(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded || _lastRfNet == null) return;
            PlotRfCharts(_lastRfNet);
        }

        private void OnRfPolarResized(object sender, SizeChangedEventArgs e)
        {
            if (!IsLoaded) return;
            if (_lastSosFilter != null && (_tab2Mode == Tab2PlotMode.Filter || _tab2Mode == Tab2PlotMode.Rlc))
                DrawPoleZeroDiagram(PolarPlotCanvas, _lastSosFilter);
            else if (_lastRfNet != null && _tab2Mode == Tab2PlotMode.Rf)
                DrawSmithChart(PolarPlotCanvas, _lastRfNet);
        }

        private void OnRfFreqResized(object sender, SizeChangedEventArgs e)
        {
            if (!IsLoaded) return;
            if (_lastSosFilter != null && _tab2Mode == Tab2PlotMode.Filter)
                PlotSosBode(FreqPlotCanvas, _lastSosFilter);
            else if (_lastRfNet != null && _tab2Mode == Tab2PlotMode.Rf)
                PlotRfCharts(_lastRfNet);
        }


        /// <summary>
        /// Port count stated by a .s1p.. .s4p name, or null when the name cannot say it.
        /// Pasted 1.x text without a header is otherwise ambiguous for 9-token records.
        /// </summary>
        private static int? TouchstonePortHintFromName(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string ext = System.IO.Path.GetExtension(path);
            if (ext != null && ext.Length == 4 && (ext[1] == 's' || ext[1] == 'S')
                && (ext[3] == 'p' || ext[3] == 'P') && ext[2] >= '1' && ext[2] <= '4')
                return ext[2] - '0';
            return null;
        }

        private async void OnRunRfTouchstone(object sender, RoutedEventArgs e)
        {
            if (_rfBusy) return;
            _rfBusy = true;
            string touchstoneText = TouchstoneInputBox.Text;
            try
            {
                var computed = await Task.Run(() =>
                {
                    // A 2-port job: if the text does not declare its port count, ask for 2
                    // ports early so a header-less record cannot be read as 1-port data.
                    SParameterSet net = TouchstoneParser.Parse(touchstoneText, _rfTouchstonePortHint ?? 2);
                    double[] rl = RfMetrics.ReturnLossDb(net, 0);
                    double[] vswr = RfMetrics.Vswr(net, 0);
                    double[] il = net.Ports >= 2 ? RfMetrics.InsertionLossDb(net, 1, 0) : null;
                    bool passive = RfMetrics.CheckPassivity(net);
                    bool recip = RfMetrics.CheckReciprocity(net);
                    // A sparse or short sweep can exceed the TDR synthesis limits. That must
                    // not hide the S-parameter results: TDR failure is reported separately.
                    TdrResult tdr = null;
                    string tdrError = null;
                    try { tdr = RfMetrics.ComputeTdr(net, 0.66, Enf.OcsFFT.Core.Fft.WindowKind.Kaiser, 6.0, 2); }
                    catch (ArgumentException ex) { tdrError = ex.Message; }
                    return Tuple.Create(net, rl, vswr, il, passive, recip, tdr, tdrError);
                });

                SParameterSet netRes = computed.Item1;
                double[] rlRes = computed.Item2;
                double[] vswrRes = computed.Item3;
                double[] ilRes = computed.Item4;
                bool passiveRes = computed.Item5;
                bool recipRes = computed.Item6;
                TdrResult tdrRes = computed.Item7;
                string tdrErrorRes = computed.Item8;

                _lastRfNet = netRes;
                _hasLoadedTouchstone = true;
                _tab2Mode = Tab2PlotMode.Rf;

                LeftPolarGroup.Header = "Smith Chart (S11 Reflection)";
                RightFreqGroup.Header = RfPlotTdrRadio.IsChecked == true ? "TDR Impedance Z(distance)" : "S-Parameters (Return & Insertion Loss)";
                DrawSmithChart(PolarPlotCanvas, netRes);
                PlotRfCharts(netRes, tdrRes);

                var sb = new StringBuilder();
                sb.AppendLine("=== Touchstone RF-Lite, Smith Chart & TDR (LX-13) ===");
                sb.AppendLine("Points: " + netRes.FreqHz.Length + " | Ports: " + netRes.Ports
                    + " | Passive: " + passiveRes + " | Reciprocal: " + recipRes);
                if (tdrErrorRes != null)
                    sb.AppendLine("TDR unavailable: " + tdrErrorRes);
                else if (tdrRes != null && tdrRes.StartHzWarning)
                    sb.AppendLine("WARNING: Start frequency > 50 kHz; TDR step DC/low-f extrapolated.");
                for (int i = 0; i < netRes.FreqHz.Length; i++)
                {
                    sb.AppendLine("  f=" + (netRes.FreqHz[i] / 1e6).ToString("0.###", CultureInfo.InvariantCulture)
                        + " MHz | RL=" + rlRes[i].ToString("F2", CultureInfo.InvariantCulture)
                        + " dB | VSWR=" + vswrRes[i].ToString("F2", CultureInfo.InvariantCulture)
                        + (ilRes != null ? (" | IL=" + ilRes[i].ToString("F2", CultureInfo.InvariantCulture) + " dB") : ""));
                }
                if (tdrRes != null && tdrRes.ImpedanceOhms.Length > 0)
                {
                    if (tdrRes.HasNonPassiveStep)
                        sb.AppendLine("Note: the TDR step exceeds the passivity bound (|Gamma|>1) in "
                            + CountTrue(tdrRes.NonPassiveMask) + " bin(s); Z is shown but the fixture is active or miscalibrated there.");
                    double maxZ = tdrRes.ImpedanceOhms[0];
                    for (int i = 1; i < tdrRes.ImpedanceOhms.Length; i++)
                        if (tdrRes.ImpedanceOhms[i] > maxZ) maxZ = tdrRes.ImpedanceOhms[i];
                    sb.AppendLine("TDR Step Points: " + tdrRes.ImpedanceOhms.Length
                        + " | Max Z: " + maxZ.ToString("F2", CultureInfo.InvariantCulture) + " Ohm");
                }
                AudioRfOutput.Text = sb.ToString();
            }
            catch (Exception ex)
            {
                // Do not leave the previous network on screen beside a new error, and do not
                // let the status bar keep saying the last analysis succeeded.
                _lastRfNet = null;
                _hasLoadedTouchstone = false;
                AudioRfOutput.Text = "Touchstone analysis error (previous result cleared): " + ex.Message;
                if (GlobalStatusText != null) GlobalStatusText.Text = "[ERROR] Touchstone analysis failed; see the readout.";
            }
            finally
            {
                _rfBusy = false;
            }
        }

        private void OnRunDeembedding(object sender, RoutedEventArgs e)

        {
            try
            {
                SParameterSet net = TouchstoneParser.Parse(TouchstoneInputBox.Text, _rfTouchstonePortHint ?? 2);
                if (net.Ports < 2 || net.FreqHz.Length == 0)
                {
                    AudioRfOutput.Text = "2-Port S-parameter Touchstone data required for ABCD fixture de-embedding.";
                    return;
                }
                int nf = net.FreqHz.Length;
                var fixS = new System.Numerics.Complex[nf, 2, 2];
                for (int i = 0; i < nf; i++)
                {
                    double theta = 0.08 * (net.FreqHz[i] / 1e6);
                    var s21Fix = System.Numerics.Complex.FromPolarCoordinates(0.91, -theta);
                    var s11Fix = System.Numerics.Complex.FromPolarCoordinates(0.06, -0.5 * theta);
                    fixS[i, 0, 0] = s11Fix;
                    fixS[i, 0, 1] = s21Fix;
                    fixS[i, 1, 0] = s21Fix;
                    fixS[i, 1, 1] = s11Fix;
                }
                var fixSet = new SParameterSet
                {
                    Ports = 2,
                    RefZ = net.RefZ,
                    FreqHz = (double[])net.FreqHz.Clone(),
                    S = fixS
                };
                DeembedSweepResult sweep = Deembedding.RemoveFixturesSweep(net, fixSet, fixSet);
                var fMhz = new double[nf];
                var ilBefore = new double[nf];
                var ilAfter = new double[nf];
                var sb = new StringBuilder();
                sb.AppendLine("=== 2-Port Fixture De-Embedding (ABCD Cascade, LX-13) ===");
                if (sweep.FailedIndices.Length > 0)
                    sb.AppendLine("Singular/low-S21 bins skipped: " + sweep.FailedIndices.Length);

                for (int i = 0; i < nf; i++)
                {
                    fMhz[i] = net.FreqHz[i] / 1e6;
                    ilBefore[i] = -20.0 * Math.Log10(Math.Max(1e-6, net.S[i, 1, 0].Magnitude));
                    ilAfter[i] = -20.0 * Math.Log10(Math.Max(1e-6, sweep.Dut.S[i, 1, 0].Magnitude));
                    sb.AppendLine("  f=" + fMhz[i].ToString("F2", CultureInfo.InvariantCulture)
                        + " MHz | IL_meas=" + ilBefore[i].ToString("F2", CultureInfo.InvariantCulture)
                        + " dB -> IL_DUT=" + ilAfter[i].ToString("F2", CultureInfo.InvariantCulture) + " dB");
                }

                _lastRfNet = net;
                _tab2Mode = Tab2PlotMode.Rf;
                LeftPolarGroup.Header = "Smith Chart (Measured S11)";
                RightFreqGroup.Header = "Insertion Loss: Measured (Amber) vs De-embedded DUT (Cyan)";
                DrawSmithChart(PolarPlotCanvas, net);
                DrawXyPlot(FreqPlotCanvas, "Fixture De-Embedding: IL Before (Amber) vs DUT (Cyan)", "MHz", "Loss (dB)",
                    fMhz, ilAfter, Color.FromRgb(56, 189, 248), ilBefore, Color.FromRgb(245, 158, 11));
                AudioRfOutput.Text = sb.ToString();
            }
            catch (Exception ex)
            {
                AudioRfOutput.Text = "De-embedding error: " + ex.Message;
            }
        }

        private void OnRunRlcAndGroupDelay(object sender, RoutedEventArgs e)
        {
            double fs = 20000.0;
            double dt = 1.0 / fs;
            int n = 400;
            var uStep = new double[n];
            var tMs = new double[n];
            for (int i = 0; i < n; i++) { uStep[i] = 1.0; tMs[i] = i * dt * 1000.0; }

            double[] rlcY = LinearSystem2.SimulateRlc(12.0, 1.5e-3, 2.2e-6, uStep, dt);
            SystemMetrics sm = LinearSystem2.MeasureStep(rlcY, dt, 1.0);

            var pz = new PoleZeroSystem { Gain = 0.28 };
            pz.Poles.Add(new System.Numerics.Complex(0.76, 0.38));
            pz.Poles.Add(new System.Numerics.Complex(0.76, -0.38));
            pz.Zeros.Add(new System.Numerics.Complex(-0.9, 0.0));
            SosFilter pzSos = pz.ToSos(fs);
            double[] gd = pz.GroupDelay(256, fs);
            _lastSosFilter = pzSos;
            _tab2Mode = Tab2PlotMode.Rlc;
            LeftPolarGroup.Header = "Z-Plane Pole-Zero (PoleZeroSystem)";
            RightFreqGroup.Header = "2nd-Order Series RLC Step Response (LinearSystem2)";
            DrawPoleZeroDiagram(PolarPlotCanvas, pzSos);
            DrawXyPlot(FreqPlotCanvas,
                "Series RLC (12Ω, 1.5mH, 2.2uF) | Rise=" + (sm.RiseTime10To90Seconds * 1000.0).ToString("F2", CultureInfo.InvariantCulture)
                + "ms | OS=" + sm.OvershootPct.ToString("F1", CultureInfo.InvariantCulture) + "%",
                "ms", "V_cap (V)", tMs, rlcY, Color.FromRgb(16, 185, 129), null, null, -1, 1.0, "Steady = 1.0 V");

            double gdMax = 0.0;
            for (int i = 0; i < gd.Length; i++) if (gd[i] > gdMax) gdMax = gd[i];
            AudioRfOutput.Text =
                "=== 2nd-Order LinearSystem2 RLC & PoleZeroSystem (LX-05) ===\n"
                + "RLC Model:      R=12 Ohm, L=1.5 mH, C=2.2 uF @ 20 kS/s\n"
                + "Rise Time:      " + (sm.RiseTime10To90Seconds * 1000.0).ToString("F3", CultureInfo.InvariantCulture) + " ms\n"
                + "Overshoot:      " + sm.OvershootPct.ToString("F2", CultureInfo.InvariantCulture) + " %\n"
                + "Settling (2%):  " + (sm.SettlingTime2PctSeconds * 1000.0).ToString("F3", CultureInfo.InvariantCulture) + " ms\n"
                + "Steady State:   " + sm.SteadyState.ToString("F4", CultureInfo.InvariantCulture) + " V\n"
                + "PoleZeroSystem: Stable=" + pz.IsStable() + " | MinPhase=" + pz.IsMinimumPhase()
                + " | Peak GroupDelay=" + gdMax.ToString("F2", CultureInfo.InvariantCulture) + " samples";
        }

        private static int CountTrue(bool[] mask)
        {
            int n = 0;
            if (mask == null) return 0;
            for (int i = 0; i < mask.Length; i++) if (mask[i]) n++;
            return n;
        }

        private void PlotRfCharts(SParameterSet net, TdrResult tdrPre = null)
        {
            if (net == null || net.FreqHz.Length < 2) return;
            if (RfPlotTdrRadio.IsChecked == true)
            {
                TdrResult tdr = tdrPre;
                if (tdr == null)
                {
                    try { tdr = RfMetrics.ComputeTdr(net, 0.66, Enf.OcsFFT.Core.Fft.WindowKind.Kaiser, 6.0, 2); }
                    catch (ArgumentException) { return; }
                }
                var dist = tdr.DistanceMeters;
                if (dist == null || dist.Length != tdr.ImpedanceOhms.Length)
                {
                    dist = new double[tdr.ImpedanceOhms.Length];
                    for (int i = 0; i < dist.Length; i++) dist[i] = i;
                }
                DrawXyPlot(FreqPlotCanvas, "TDR Impedance Profile Z(d)", "Meters", "Ohms",
                    dist, tdr.ImpedanceOhms, Color.FromRgb(245, 158, 11), null, null, -1, 50.0, "Z0 = 50 Ohm");
            }
            else
            {
                var fMhz = new double[net.FreqHz.Length];
                for (int i = 0; i < fMhz.Length; i++) fMhz[i] = net.FreqHz[i] / 1e6;
                double[] rl = RfMetrics.ReturnLossDb(net, 0);
                double[] il = net.Ports >= 2 ? RfMetrics.InsertionLossDb(net, 1, 0) : null;
                DrawXyPlot(FreqPlotCanvas, "Return Loss (Cyan) & Insertion Loss (Amber)", "MHz", "dB",
                    fMhz, rl, Color.FromRgb(56, 189, 248), il, Color.FromRgb(245, 158, 11));
            }
        }

        private static void DrawSmithChart(Canvas c, SParameterSet net)
        {
            c.Children.Clear();
            double w = c.ActualWidth > 40 ? c.ActualWidth : 240;
            double h = c.ActualHeight > 40 ? c.ActualHeight : 230;
            double r = Math.Min(w, h) * 0.42;
            double cx = w * 0.5, cy = h * 0.52;
            var gridBrush = new SolidColorBrush(Color.FromRgb(51, 65, 85));

            // Outer unit circle (r = 0) & constant resistance circles r = 0.5, 1, 2
            double[] rVals = { 0.0, 0.5, 1.0, 2.0 };
            for (int i = 0; i < rVals.Length; i++)
            {
                double rv = rVals[i];
                double cr = r / (1.0 + rv);
                double xCenter = cx + r * rv / (1.0 + rv);
                var el = new Ellipse
                {
                    Width = cr * 2, Height = cr * 2,
                    Stroke = i == 0 ? new SolidColorBrush(Color.FromRgb(148, 163, 184)) : gridBrush,
                    StrokeThickness = i == 0 ? 1.4 : 0.8
                };
                Canvas.SetLeft(el, xCenter - cr);
                Canvas.SetTop(el, cy - cr);
                c.Children.Add(el);
            }
            // Real axis
            c.Children.Add(new Line { X1 = cx - r, Y1 = cy, X2 = cx + r, Y2 = cy, Stroke = gridBrush, StrokeThickness = 0.9 });

            // Constant reactance arcs clipped inside unit circle
            double[] xVals = { -2.0, -1.0, -0.5, 0.5, 1.0, 2.0 };
            for (int xi = 0; xi < xVals.Length; xi++)
            {
                double xv = xVals[xi];
                var arc = new Polyline { Stroke = gridBrush, StrokeThickness = 0.7 };
                for (int k = 0; k <= 40; k++)
                {
                    double rv = 0.0 + 10.0 * (k / 40.0) * (k / 40.0);
                    double den = (rv + 1.0) * (rv + 1.0) + xv * xv;
                    double gr = (rv * rv - 1.0 + xv * xv) / den;
                    double gi = (2.0 * xv) / den;
                    arc.Points.Add(new Point(cx + gr * r, cy - gi * r));
                }
                c.Children.Add(arc);
            }

            var hdr = new TextBlock
            {
                Text = "Smith Chart S11 (Green=fMin -> Red=fMax)",
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 9.5
            };
            Canvas.SetLeft(hdr, 6);
            Canvas.SetTop(hdr, 3);
            c.Children.Add(hdr);

            if (net == null || net.FreqHz.Length == 0) return;
            var trace = new Polyline { Stroke = new SolidColorBrush(Color.FromRgb(56, 189, 248)), StrokeThickness = 2.2 };
            for (int i = 0; i < net.FreqHz.Length; i++)
            {
                System.Numerics.Complex s11 = net.S[i, 0, 0];
                double px = cx + s11.Real * r;
                double py = cy - s11.Imaginary * r;
                trace.Points.Add(new Point(px, py));

                if (i == 0 || i == net.FreqHz.Length - 1)
                {
                    var dot = new Ellipse
                    {
                        Width = 8, Height = 8,
                        Fill = new SolidColorBrush(i == 0 ? Color.FromRgb(34, 197, 94) : Color.FromRgb(239, 68, 68)),
                        Stroke = Brushes.White, StrokeThickness = 1
                    };
                    Canvas.SetLeft(dot, px - 4);
                    Canvas.SetTop(dot, py - 4);
                    c.Children.Add(dot);
                }
            }
            c.Children.Add(trace);
        }

        private void OnFilterParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            OnRunFilterVerify(sender, null);
        }

        private async void OnRunFilterVerify(object sender, RoutedEventArgs e)
        {
            if (_filterBusy) return;
            _filterBusy = true;
            int order;
            double fc, fcHigh, fs;
            if (!int.TryParse(FilterOrderBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out order) || order < 1) order = 4;
            order = Math.Min(10, order);
            if (!double.TryParse(FilterFcBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out fc) || fc <= 1) fc = 1500.0;
            if (!double.TryParse(FilterFcHighBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out fcHigh) || fcHigh <= fc) fcHigh = fc * 2.5;
            if (!double.TryParse(FilterFsBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out fs) || fs <= 10) fs = 20000.0;

            if (fc >= fs * 0.49) fc = fs * 0.45;
            if (fcHigh >= fs * 0.49) fcHigh = fs * 0.48;

            FilterPassType pass = FilterPassType.LowPass;
            if (FilterPassCombo.SelectedIndex == 1) pass = FilterPassType.HighPass;
            else if (FilterPassCombo.SelectedIndex == 2) pass = FilterPassType.BandPass;
            else if (FilterPassCombo.SelectedIndex == 3) pass = FilterPassType.BandStop;

            int fam = FilterFamilyCombo.SelectedIndex;
            string famText = FilterFamilyCombo.Text;
            int exportIdx = FilterExportCombo.SelectedIndex;

            try
            {
                var result = await Task.Run(() =>
                {
                    SosFilter sos;
                    if (fam == 1) sos = ClassicFilterDesign.ChebyshevI(order, fc, fs, 0.5, pass, fcHigh);
                    else if (fam == 2) sos = ClassicFilterDesign.ChebyshevII(order, fc, fs, 40.0, pass, fcHigh);
                    else if (fam == 3) sos = ClassicFilterDesign.Bessel(order, fc, fs, pass, fcHigh);
                    else if (fam == 4) sos = ClassicFilterDesign.Elliptic(order, fc, fs, 0.5, 40.0, pass, fcHigh);
                    else sos = ClassicFilterDesign.Butterworth(order, fc, fs, pass, fcHigh);

                    var testSig = new double[2048];
                    for (int i = 0; i < testSig.Length; i++)
                        testSig[i] = Math.Sin(2.0 * Math.PI * (fc * 0.35) * i / fs)
                                   + 0.7 * Math.Sin(2.0 * Math.PI * Math.Min(fs * 0.42, fc * 2.5) * i / fs);

                    double[] yRef = FilterVerifier.RunReference(sos, testSig);
                    var flat = new double[sos.SectionCount * 6];
                    for (int s = 0; s < sos.SectionCount; s++)
                        for (int c = 0; c < 6; c++) flat[s * 6 + c] = sos.Sos[s, c];
                    double[] q = ClassicFilterDesign.QuantizeCoefficients(flat, 16);
                    var qSos = new double[sos.SectionCount, 6];
                    for (int s = 0; s < sos.SectionCount; s++)
                        for (int c = 0; c < 6; c++) qSos[s, c] = q[s * 6 + c];
                    var sosQ15 = new SosFilter { Sos = qSos, Gain = sos.Gain, SampleRateHz = sos.SampleRateHz };
                    double[] yQ15 = FilterVerifier.RunReference(sosQ15, testSig);

                    FilterVerificationResult vr = FilterVerifier.Compare(yRef, yQ15, fs);

                    ExportTarget tgt = ExportTarget.CHeaderPlain;
                    if (exportIdx == 1) tgt = ExportTarget.CHeaderCmsisDsp;
                    else if (exportIdx == 2) tgt = ExportTarget.PythonArray;
                    else if (exportIdx == 3) tgt = ExportTarget.XilinxCoe;

                    string code = FilterCoefficientExporter.ExportSos(sos, new FilterExportOptions
                    {
                        Target = tgt,
                        FpFormat = tgt == ExportTarget.XilinxCoe ? FixedPointFormat.Q15 : null,
                        SymbolName = "ocs_iir_filter"
                    });
                    return Tuple.Create(sos, vr, code);
                });

                SosFilter sosRes = result.Item1;
                FilterVerificationResult vrRes = result.Item2;
                string exported = result.Item3;

                _lastSosFilter = sosRes;
                _tab2Mode = Tab2PlotMode.Filter;
                LeftPolarGroup.Header = "Z-Plane Pole-Zero Diagram (x=Pole, o=Zero)";
                RightFreqGroup.Header = "Filter Bode Magnitude Response (dB vs Hz)";
                DrawPoleZeroDiagram(PolarPlotCanvas, sosRes);
                PlotSosBode(FreqPlotCanvas, sosRes);

                _lastExportedFilterCode = exported;
                AudioRfOutput.Text = "=== Filter Design, Pole-Zero & Q15 Verification (LX-05) ===\n"
                    + "Family: " + famText + " | Pass: " + pass
                    + " | Order: " + order + " | Sections: " + sosRes.SectionCount + " | Stable: " + sosRes.IsStable() + "\n"
                    + "Q15 SQNR: " + vrRes.SqnrDb.ToString("F2", CultureInfo.InvariantCulture)
                    + " dB | MaxAbsErr: " + vrRes.MaxAbsError.ToString("F5", CultureInfo.InvariantCulture)
                    + " | Verdict: " + vrRes.Verdict + "\n\n"
                    + _lastExportedFilterCode;
            }
            catch (Exception ex)
            {
                AudioRfOutput.Text = "Filter design error: " + ex.Message;
            }
            finally
            {
                _filterBusy = false;
            }
        }

        private void PlotSosBode(Canvas c, SosFilter sos)
        {
            if (sos == null) return;
            SosFrequencyResponse resp = sos.FrequencyResponse(256);
            DrawXyPlot(c, "Bode Magnitude (fc=" + FilterFcBox.Text + " Hz, fs=" + FilterFsBox.Text + " Hz)",
                "Hz", "Mag (dB)", resp.FrequenciesHz, resp.MagnitudeDb, Color.FromRgb(56, 189, 248),
                null, null, -1, -3.0, "-3 dB");
        }

        private static void DrawPoleZeroDiagram(Canvas c, SosFilter sos)
        {
            c.Children.Clear();
            double w = c.ActualWidth > 40 ? c.ActualWidth : 240;
            double h = c.ActualHeight > 40 ? c.ActualHeight : 230;
            double r = Math.Min(w, h) * 0.36;
            double cx = w * 0.5, cy = h * 0.54;
            var gridBrush = new SolidColorBrush(Color.FromRgb(51, 65, 85));

            c.Children.Add(new Line { X1 = cx - r * 1.25, Y1 = cy, X2 = cx + r * 1.25, Y2 = cy, Stroke = gridBrush, StrokeThickness = 0.9 });
            c.Children.Add(new Line { X1 = cx, Y1 = cy - r * 1.25, X2 = cx, Y2 = cy + r * 1.25, Stroke = gridBrush, StrokeThickness = 0.9 });

            var uc = new Ellipse { Width = r * 2, Height = r * 2, Stroke = new SolidColorBrush(Color.FromRgb(148, 163, 184)), StrokeThickness = 1.3, StrokeDashArray = new DoubleCollection { 3, 2 } };
            Canvas.SetLeft(uc, cx - r);
            Canvas.SetTop(uc, cy - r);
            c.Children.Add(uc);

            var hdr = new TextBlock
            {
                Text = "Z-Plane (x=Poles, o=Zeros, |z|=1)",
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 9.5
            };
            Canvas.SetLeft(hdr, 6);
            Canvas.SetTop(hdr, 3);
            c.Children.Add(hdr);

            if (sos == null) return;
            for (int s = 0; s < sos.SectionCount; s++)
            {
                // Zeros: b0*z^2 + b1*z + b2 = 0
                foreach (System.Numerics.Complex z in SolveQuadratic(sos.Sos[s, 0], sos.Sos[s, 1], sos.Sos[s, 2]))
                {
                    double px = cx + z.Real * r;
                    double py = cy - z.Imaginary * r;
                    var o = new Ellipse { Width = 8, Height = 8, Stroke = new SolidColorBrush(Color.FromRgb(34, 197, 94)), StrokeThickness = 1.6 };
                    Canvas.SetLeft(o, px - 4);
                    Canvas.SetTop(o, py - 4);
                    c.Children.Add(o);
                }
                // Poles: a0*z^2 + a1*z + a2 = 0
                foreach (System.Numerics.Complex p in SolveQuadratic(sos.Sos[s, 3], sos.Sos[s, 4], sos.Sos[s, 5]))
                {
                    double px = cx + p.Real * r;
                    double py = cy - p.Imaginary * r;
                    var pBrush = new SolidColorBrush(Color.FromRgb(239, 68, 68));
                    c.Children.Add(new Line { X1 = px - 4, Y1 = py - 4, X2 = px + 4, Y2 = py + 4, Stroke = pBrush, StrokeThickness = 1.8 });
                    c.Children.Add(new Line { X1 = px - 4, Y1 = py + 4, X2 = px + 4, Y2 = py - 4, Stroke = pBrush, StrokeThickness = 1.8 });
                }
            }
        }

        private static System.Numerics.Complex[] SolveQuadratic(double a, double b, double c)
        {
            if (Math.Abs(a) < 1e-12)
            {
                if (Math.Abs(b) < 1e-12) return new System.Numerics.Complex[0];
                return new[] { new System.Numerics.Complex(-c / b, 0.0) };
            }
            double disc = b * b - 4.0 * a * c;
            if (disc >= 0)
            {
                double sq = Math.Sqrt(disc);
                return new[]
                {
                    new System.Numerics.Complex((-b + sq) / (2.0 * a), 0.0),
                    new System.Numerics.Complex((-b - sq) / (2.0 * a), 0.0)
                };
            }
            double sqi = Math.Sqrt(-disc);
            return new[]
            {
                new System.Numerics.Complex(-b / (2.0 * a), sqi / (2.0 * a)),
                new System.Numerics.Complex(-b / (2.0 * a), -sqi / (2.0 * a))
            };
        }

        private void OnSaveFilterCode(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_lastExportedFilterCode))
                OnRunFilterVerify(sender, e);
            if (string.IsNullOrEmpty(_lastExportedFilterCode)) return;
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save Generated Filter Coefficients",
                Filter = "C Header (*.h)|*.h|Python (*.py)|*.py|Xilinx COE (*.coe)|*.coe|All (*.*)|*.*",
                FileName = "ocs_iir_filter.h"
            };
            if (dlg.ShowDialog(this) == true)
                File.WriteAllText(dlg.FileName, _lastExportedFilterCode, Encoding.UTF8);
        }

        // ---------------- Tab 3: Offline AI (PCA 2D Scatter + EWMA Drift Chart) ----------------

        private void OnSampleLiveAiVector(object sender, RoutedEventArgs e)
        {
            double fs;
            double[] samples;
            string unit, liveNote;
            if (!TryReadLiveScope(SelectedScopeChannelIndex(), out samples, out fs, out unit, out liveNote))
            {
                AiOutput.Text = "Live Scope not active or empty (" + liveNote + ").";
                return;
            }
            FeatureSet f = FeatureExtractor.Compute(samples, fs);
            AiVectorBox.Text = f.GetValueOrNaN("rms").ToString("F4", CultureInfo.InvariantCulture) + ", "
                + f.GetValueOrNaN("p2p").ToString("F4", CultureInfo.InvariantCulture) + ", "
                + f.GetValueOrNaN("thd_pct").ToString("F4", CultureInfo.InvariantCulture);
            AiOutput.Text = "Extracted from " + liveNote + " -> [" + AiVectorBox.Text + "]";
        }

        private void OnRunOfflineAi(object sender, RoutedEventArgs e)
        {
            double[] vec = ParseCsv3(AiVectorBox.Text);
            int nPer;
            if (!int.TryParse(AiTrainNBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out nPer) || nPer < 6) nPer = 20;
            nPer = Math.Min(100, nPer);
            int n = nPer * 2;
            var x = new double[n, 3];
            var healthy = new double[nPer, 3];
            var labels = new string[n];
            var y = new int[n];
            var rng = new Random(2026);
            for (int i = 0; i < nPer; i++)
            {
                healthy[i, 0] = 3.30 + (rng.NextDouble() - 0.5) * 0.08;
                healthy[i, 1] = 5.00 + (rng.NextDouble() - 0.5) * 0.16;
                healthy[i, 2] = 0.05 + rng.NextDouble() * 0.03;
                x[i, 0] = healthy[i, 0]; x[i, 1] = healthy[i, 1]; x[i, 2] = healthy[i, 2];
                labels[i] = "healthy"; y[i] = 0;

                x[nPer + i, 0] = 2.85 + (rng.NextDouble() - 0.5) * 0.12;
                x[nPer + i, 1] = 4.20 + (rng.NextDouble() - 0.5) * 0.22;
                x[nPer + i, 2] = 0.45 + rng.NextDouble() * 0.15;
                labels[nPer + i] = "fault"; y[nPer + i] = 1;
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

            DrawPcaScatterPlot(AiScatterCanvas, pca, x, y, vec, dPca.Status);

            var sb = new StringBuilder();
            sb.AppendLine("=== Offline AI Advisory Diagnostics (LX-20) ===");
            sb.AppendLine("Input Vector: [" + AiVectorBox.Text + "]");
            sb.AppendLine("PCA SHA-256:  " + pca.Card.DataFingerprintSha256);
            sb.AppendLine("LogReg 5-Fold CV Accuracy: " + (cv.MeanAccuracy * 100.0).ToString("F1", CultureInfo.InvariantCulture)
                + "% | AUC: " + cv.MeanAuc.ToString("F3", CultureInfo.InvariantCulture));
            sb.AppendLine("PCA:          " + dPca.Status + " | " + dPca.Label + " | T2=" + dPca.AnomalyScore.ToString("0.##", CultureInfo.InvariantCulture));
            sb.AppendLine("Mahalanobis:  " + dMah.Status + " | " + dMah.Label + " | d=" + dMah.AnomalyScore.ToString("0.##", CultureInfo.InvariantCulture));
            sb.AppendLine("k-NN (k=5):   " + dKnn.Status + " | " + dKnn.Label + " | conf=" + dKnn.Confidence.ToString("F2", CultureInfo.InvariantCulture));
            sb.AppendLine("LogisticReg:  " + dLr.Status + " | " + dLr.Label + " | P(fault)=" + dLr.AnomalyScore.ToString("F3", CultureInfo.InvariantCulture));
            if (dPca.Why.Count > 0)
            {
                sb.AppendLine("\nTop Feature Evidence:");
                for (int i = 0; i < dPca.Why.Count; i++)
                    sb.AppendLine("  * " + dPca.Why[i].Feature + ": obs=" + dPca.Why[i].Value.ToString("F3", CultureInfo.InvariantCulture)
                        + " (ref=" + dPca.Why[i].BaselineMedian.ToString("F3", CultureInfo.InvariantCulture)
                        + ", z=" + dPca.Why[i].RobustZ.ToString("F2", CultureInfo.InvariantCulture) + ")");
            }
            AiOutput.Text = sb.ToString();
        }

        private static void DrawPcaScatterPlot(Canvas c, PcaModel pca, double[,] x, int[] y, double[] testVec, VerdictStatus testStatus)
        {
            c.Children.Clear();
            double w = c.ActualWidth > 40 ? c.ActualWidth : 400;
            double h = c.ActualHeight > 40 ? c.ActualHeight : 220;
            double left = 40, right = 16, top = 22, bottom = 24;
            double pw = Math.Max(40, w - left - right);
            double ph = Math.Max(40, h - top - bottom);

            int n = x.GetLength(0);
            var pts = new double[n, 2];
            double[] testPc = pca.Transform(testVec);
            double minX = testPc[0], maxX = testPc[0], minY = testPc[1], maxY = testPc[1];
            for (int i = 0; i < n; i++)
            {
                double[] row = { x[i, 0], x[i, 1], x[i, 2] };
                double[] pc = pca.Transform(row);
                pts[i, 0] = pc[0]; pts[i, 1] = pc[1];
                if (pc[0] < minX) minX = pc[0]; if (pc[0] > maxX) maxX = pc[0];
                if (pc[1] < minY) minY = pc[1]; if (pc[1] > maxY) maxY = pc[1];
            }
            double rx = Math.Max(1.0, maxX - minX) * 0.15;
            double ry = Math.Max(1.0, maxY - minY) * 0.15;
            minX -= rx; maxX += rx; minY -= ry; maxY += ry;

            Func<double, double> mx = v => left + (v - minX) / (maxX - minX) * pw;
            Func<double, double> my = v => top + ph - (v - minY) / (maxY - minY) * ph;

            var gridBrush = new SolidColorBrush(Color.FromRgb(30, 41, 59));
            c.Children.Add(new Line { X1 = mx(0), Y1 = top, X2 = mx(0), Y2 = top + ph, Stroke = gridBrush, StrokeThickness = 1 });
            c.Children.Add(new Line { X1 = left, Y1 = my(0), X2 = left + pw, Y2 = my(0), Stroke = gridBrush, StrokeThickness = 1 });

            var hdr = new TextBlock
            {
                Text = "PCA 2D: Blue=Healthy, Red=Fault, Star=Test (" + testStatus + ")",
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                FontFamily = new FontFamily("Consolas"), FontSize = 9.5
            };
            Canvas.SetLeft(hdr, 8); Canvas.SetTop(hdr, 3);
            c.Children.Add(hdr);

            for (int i = 0; i < n; i++)
            {
                var dot = new Ellipse
                {
                    Width = 6.5, Height = 6.5,
                    Fill = new SolidColorBrush(y[i] == 0 ? Color.FromRgb(56, 189, 248) : Color.FromRgb(239, 68, 68))
                };
                Canvas.SetLeft(dot, mx(pts[i, 0]) - 3.25);
                Canvas.SetTop(dot, my(pts[i, 1]) - 3.25);
                c.Children.Add(dot);
            }

            var testDot = new Ellipse
            {
                Width = 12, Height = 12,
                Fill = new SolidColorBrush(Color.FromRgb(250, 204, 21)),
                Stroke = Brushes.White, StrokeThickness = 1.8
            };
            Canvas.SetLeft(testDot, mx(testPc[0]) - 6);
            Canvas.SetTop(testDot, my(testPc[1]) - 6);
            c.Children.Add(testDot);
        }

        private void OnRunEwmaDrift(object sender, RoutedEventArgs e)
        {
            int n = 30;
            var frameIdx = new double[n];
            var series = new double[n];
            var rng = new Random(99);
            for (int i = 0; i < n; i++)
            {
                frameIdx[i] = i + 1;
                double drift = i < 18 ? 0.0 : (i - 17) * 0.025;
                series[i] = 3.30 + drift + (rng.NextDouble() - 0.5) * 0.04;
            }
            bool[] alerts = DriftDetector.EwmaControlChart(series, 3.30, 0.03, 0.25, 3.0);
            int firstAlert = -1;
            int count = 0;
            for (int i = 0; i < alerts.Length; i++)
            {
                if (alerts[i])
                {
                    if (firstAlert < 0) firstAlert = i;
                    count++;
                }
            }
            DrawXyPlot(AiDriftCanvas, "EWMA Drift Monitor (" + count + " alerts)", "Frame #", "Vrms (V)",
                frameIdx, series, Color.FromRgb(16, 185, 129), null, null, firstAlert, 3.39, "3-sigma Alert Level");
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

        // ---------------- Tab 4: Bilingual Lab Guide, Action Runner & Wizards ----------------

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

        private void OnQuickAssistantCmd(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string cmd)
            {
                bool isFa = cmd.IndexOf("کانال", StringComparison.Ordinal) >= 0;
                LangFaRadio.IsChecked = isFa;
                LangEnRadio.IsChecked = !isFa;
                AssistantPromptBox.Text = cmd;
                OnRunAssistant(sender, e);
            }
        }

        private ScopeState BuildCurrentScopeState(out string stateSourceDesc)
        {
            double battV = 3.7;
            if (BattVoltsBox != null) double.TryParse(BattVoltsBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out battV);
            bool hasDivider = DividerFuseCheck != null && DividerFuseCheck.IsChecked == true;
            bool consentChecked = SafetyConsentCheck != null && SafetyConsentCheck.IsChecked == true;
            bool isBatteryLab = MainTabs != null && MainTabs.SelectedIndex == 0;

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
                    HasExternalShuntModule = consentChecked && string.Equals(unit, "A", StringComparison.OrdinalIgnoreCase),
                    HasVnaFileLoaded = _hasLoadedTouchstone,
                    IsBatteryLab = isBatteryLab,
                    BatteryVolts = battV,
                    HasDividerAndFuse = hasDivider,
                    LastVerdict = _lastHealthVerdict,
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

            stateSourceDesc = "Synthetic bench state (2 MS/s, 92% link, 1% clipping)";
            return new ScopeState
            {
                SampleRateHz = 2000000.0,
                CaptureSampleCount = 1024,
                LinkUtilizationFraction = 0.92,
                HasExternalShuntModule = consentChecked,
                HasVnaFileLoaded = _hasLoadedTouchstone,
                IsBatteryLab = isBatteryLab,
                BatteryVolts = battV,
                HasDividerAndFuse = hasDivider,
                LastVerdict = _lastHealthVerdict,
                Channels = new[] { new ScopeChannelState { ChannelNumber = 1, Enabled = true, VDiv = 0.5, ClippedFraction = 0.01 } }
            };
        }

        private async void OnRunAssistant(object sender, RoutedEventArgs e)
        {
            bool fa = LangFaRadio.IsChecked == true;
            AssistantLanguage lang = fa ? AssistantLanguage.Persian : AssistantLanguage.English;
            string promptText = AssistantPromptBox.Text;
            string endpointText = LlmEndpointBox.Text;
            string keyText = LlmKeyBox.Password;
            bool llmConsented = LlmConsentCheck.IsChecked == true;

            string stateDesc;
            ScopeState state = BuildCurrentScopeState(out stateDesc);
            RuleResult[] hits = await Task.Run(() => RuleEngine.Evaluate(state, lang));

            RuleAlertsList.Items.Clear();
            if (hits.Length == 0)
            {
                RuleAlertsList.Items.Add("[OK] All " + RuleEngine.AllRules.Count + " deterministic bench rules evaluated — no alerts.");
            }
            else
            {
                for (int i = 0; i < hits.Length; i++)
                    RuleAlertsList.Items.Add("[" + hits[i].Severity + "] " + hits[i].RuleId + ": " + hits[i].Message);
            }

            var req = new AssistantRequest
            {
                LabContext = stateDesc,
                UserQuestion = promptText,
                UntrustedDeviceString = "DEV_ID_01",
                Language = lang
            };

            IAssistantProvider provider;
            if (llmConsented && !string.IsNullOrWhiteSpace(keyText))
                provider = new HttpLlmProvider(endpointText, keyText) { UserConsented = true };
            else
                provider = new OfflineGuideProvider();

            using (provider)
            {
                AssistantResponse resp = await provider.AskAsync(req, state, CancellationToken.None);
                _lastProposedActions = resp.Actions ?? new ProposedAction[0];
                int approvedCount = 0;

                var sb = new StringBuilder();
                sb.AppendLine(fa ? ("منبع وضعیت اسکوپ: " + stateDesc) : ("Provider: " + provider.Name + " | Scope: " + stateDesc));
                sb.AppendLine(resp.Text);
                sb.AppendLine();
                for (int i = 0; i < _lastProposedActions.Length; i++)
                {
                    ProposedAction a = _lastProposedActions[i];
                    if (!a.RejectedBySafety) approvedCount++;
                    sb.AppendLine(fa
                        ? ("اقدام پیشنهادی: " + a.Kind + " | ریسک: " + a.Risk + " | رد ایمنی: " + a.RejectedBySafety)
                        : ("Proposed Action: " + a.Kind + " | Risk=" + a.Risk + " | Rejected=" + a.RejectedBySafety + " | " + a.Explanation));
                }
                ApplyActionsBtn.IsEnabled = approvedCount > 0;
                AssistantOutput.FlowDirection = fa ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                AssistantOutput.Text = sb.ToString();
            }
        }

        private void OnApplyProposedActions(object sender, RoutedEventArgs e)
        {
            if (_lastProposedActions == null || _lastProposedActions.Length == 0) return;
            int approvedCount = 0;
            for (int i = 0; i < _lastProposedActions.Length; i++)
                if (_lastProposedActions[i] != null && !_lastProposedActions[i].RejectedBySafety) approvedCount++;

            var entry = new AssistantAuditEntry
            {
                ProviderName = LlmConsentCheck.IsChecked == true ? "HttpLlmProvider" : "OfflineGuideProvider",
                ActionCount = approvedCount,
                ApprovedByUser = true
            };
            _auditTrail.Add(entry);
            for (int i = 0; i < _lastProposedActions.Length; i++)
            {
                ProposedAction a = _lastProposedActions[i];
                if (a.RejectedBySafety) continue;
                int delivered = ScopeTapHub.DispatchAssistantAction(a);
                if (a.Kind == IntentKind.OpenLab && a.Params.TryGetValue("name", out object labObj))
                {
                    string ln = Convert.ToString(labObj, CultureInfo.InvariantCulture) ?? "";
                    if (ln.Contains("Current")) MainTabs.SelectedIndex = 0;
                    else if (ln.Contains("RF") || ln.Contains("Audio") || ln.Contains("Filter")) MainTabs.SelectedIndex = 1;
                    else if (ln.Contains("Robotics")) MainTabs.SelectedIndex = 4;
                }
                string statusTag = delivered > 0
                    ? ("SENT TO " + delivered + " SCOPE")
                    : (a.Kind == IntentKind.OpenLab ? "OPENED IN HUB" : "NO OPEN SCOPE LISTENER");
                RuleAlertsList.Items.Add("[" + statusTag + " @" + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
                    + "] " + a.Kind + " (" + a.Explanation + ")");
            }
            ApplyActionsBtn.IsEnabled = false;
        }

        private void OnWizardKindChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            OnWizardReset(sender, null);
        }

        private void OnWizardNext(object sender, RoutedEventArgs e)
        {
            double battV;
            if (!double.TryParse(BattVoltsBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out battV)) battV = 3.7;
            var st = new ScopeState
            {
                IsBatteryLab = WizardKindCombo.SelectedIndex == 0,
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
            _wizard = WizardKindCombo.SelectedIndex == 1
                ? LabWizards.CreateCircuitHealthWizard()
                : LabWizards.CreateBatterySafetyWizard();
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

        // ---------------- Tab 5: Interactive Robotics 2D/3D, Waypoints, Animation & PID Plot ----------------

        private double RobotL1 { get { return RobotL1Slider != null ? RobotL1Slider.Value : 0.30; } }
        private double RobotL2 { get { return RobotL2Slider != null ? RobotL2Slider.Value : 0.25; } }

        private void OnRobotCanvasSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!IsLoaded) return;
            UpdateRobotPreview();
        }

        private void OnRobotSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded) return;
            UpdateRobotPreview();
        }

        private void OnRobotLinkChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded) return;
            L1Label.Text = "L1: " + RobotL1.ToString("0.00", CultureInfo.InvariantCulture) + " m";
            L2Label.Text = "L2: " + RobotL2.ToString("0.00", CultureInfo.InvariantCulture) + " m";
            UpdateRobotPreview();
        }

        private void OnRobotOptionChanged(object sender, RoutedEventArgs e)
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

        private void OnRobotCameraPreset(object sender, RoutedEventArgs e)
        {
            var btn = sender as Button;
            string preset = btn != null ? Convert.ToString(btn.Tag, CultureInfo.InvariantCulture) : "Isometric";
            _robot3D.SetCameraPreset(preset);
            CameraYawLabel.Text = "3D Camera Preset: " + preset;
        }

        private void OnRobotRendererToggle(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded) return;
            bool is3D = View3DRadio.IsChecked == true;
            Robot2DCanvas.Visibility = is3D ? Visibility.Collapsed : Visibility.Visible;
            Robot3DViewport.Visibility = is3D ? Visibility.Visible : Visibility.Collapsed;
            UpdateRobotPreview();
        }

        private void OnRobot2DMouseDown(object sender, MouseButtonEventArgs e)
        {
            _draggingRobotTarget = true;
            Robot2DCanvas.CaptureMouse();
            MoveRobotTargetFromMouse(e.GetPosition(Robot2DCanvas));
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                OnAddWaypoint(sender, null);
        }

        private void OnRobot2DMouseMove(object sender, MouseEventArgs e)
        {
            if (!_draggingRobotTarget) return;
            MoveRobotTargetFromMouse(e.GetPosition(Robot2DCanvas));
        }

        private void OnRobot2DMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_draggingRobotTarget)
            {
                _draggingRobotTarget = false;
                Robot2DCanvas.ReleaseMouseCapture();
            }
        }

        private void MoveRobotTargetFromMouse(Point pt)
        {
            double w = Robot2DCanvas.ActualWidth > 20 ? Robot2DCanvas.ActualWidth : 480;
            double h = Robot2DCanvas.ActualHeight > 20 ? Robot2DCanvas.ActualHeight : 380;
            double maxReach = Math.Max(0.1, RobotL1 + RobotL2);
            double scale = Math.Min(_robot2D.PixelsPerMeter, Math.Min(w, h) * 0.40 / maxReach);
            double xm = Math.Max(-0.65, Math.Min(0.65, (pt.X - w * 0.5) / scale));
            double ym = Math.Max(-0.65, Math.Min(0.65, (h * 0.5 - pt.Y) / scale));
            RobotXSlider.Value = xm;
            RobotYSlider.Value = ym;
        }

        private IRobotSceneRenderer ActiveRobotRenderer()
        {
            return View3DRadio.IsChecked == true ? (IRobotSceneRenderer)_robot3D : _robot2D;
        }

        private void UpdateRobotPreview()
        {
            double l1 = RobotL1, l2 = RobotL2;
            double tx = RobotXSlider.Value;
            double ty = RobotYSlider.Value;
            bool elbowUp = ElbowUpCheck.IsChecked == true;
            bool threeLink = ThreeLinkDhCheck != null && ThreeLinkDhCheck.IsChecked == true;
            RobotTargetLabel.Text = "Target X=" + tx.ToString("0.00", CultureInfo.InvariantCulture)
                + " m, Y=" + ty.ToString("0.00", CultureInfo.InvariantCulture) + " m"
                + (threeLink ? " [3-Link DH]" : "")
                + (_waypoints.Count > 0 ? (" | Waypoints=" + _waypoints.Count) : "");

            if (threeLink && View2DRadio.IsChecked == true)
            {
                DrawThreeLinkDh2D(tx, ty);
                return;
            }

            IRobotSceneRenderer r = ActiveRobotRenderer();
            r.SetLinkLengths(new[] { l1, l2 });
            r.DrawWorkspace(KinematicsEngine2Link.SampleWorkspaceBoundary(l1, l2));
            r.DrawCartesianTarget(tx, ty);
            if (_waypoints.Count >= 2)
                r.DrawTrajectory(_waypoints);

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
            _robot2D.StatusBadge = "q1=" + targetDeg[0].ToString("F1", CultureInfo.InvariantCulture)
                + " deg  q2=" + targetDeg[1].ToString("F1", CultureInfo.InvariantCulture) + " deg"
                + (ik.IsSingular ? "  [SINGULARITY]" : "");
            r.Invalidate();

            RobotOutput.Text = "FK/IK OK: q1=" + targetDeg[0].ToString("F1", CultureInfo.InvariantCulture)
                + " deg, q2=" + targetDeg[1].ToString("F1", CultureInfo.InvariantCulture) + " deg"
                + (ik.IsSingular ? "\nWARNING: Near kinematic singularity!" : "");
        }

        private void DrawThreeLinkDh2D(double tx, double ty)
        {
            Robot2DCanvas.Children.Clear();
            double w = Robot2DCanvas.ActualWidth > 20 ? Robot2DCanvas.ActualWidth : 480;
            double h = Robot2DCanvas.ActualHeight > 20 ? Robot2DCanvas.ActualHeight : 380;
            double l1 = RobotL1 * 0.85, l2 = RobotL2 * 0.85, l3 = 0.14;
            double maxReach = l1 + l2 + l3;
            double scale = Math.Min(_robot2D.PixelsPerMeter, Math.Min(w, h) * 0.40 / maxReach);
            double cx = w * 0.5, cy = h * 0.5;

            var axisBrush = new SolidColorBrush(Color.FromRgb(51, 65, 85));
            Robot2DCanvas.Children.Add(new Line { X1 = 10, Y1 = cy, X2 = w - 10, Y2 = cy, Stroke = axisBrush, StrokeThickness = 1 });
            Robot2DCanvas.Children.Add(new Line { X1 = cx, Y1 = 10, X2 = cx, Y2 = h - 10, Stroke = axisBrush, StrokeThickness = 1 });

            var ring = new Ellipse
            {
                Width = 2 * maxReach * scale, Height = 2 * maxReach * scale,
                Stroke = new SolidColorBrush(Color.FromArgb(140, 56, 189, 248)),
                StrokeThickness = 1.2, StrokeDashArray = new DoubleCollection { 4, 3 }
            };
            Canvas.SetLeft(ring, cx - maxReach * scale);
            Canvas.SetTop(ring, cy - maxReach * scale);
            Robot2DCanvas.Children.Add(ring);

            if (_robotSafety.EStopActive)
            {
                RobotOutput.Text = "E-STOP ACTIVE — 3-Link DH motion blocked.";
                return;
            }

            var links = new[]
            {
                new DhLink { A = l1, Alpha = 0, D = 0, Theta = 0.4 },
                new DhLink { A = l2, Alpha = 0, D = 0, Theta = -0.3 },
                new DhLink { A = l3, Alpha = 0, D = 0, Theta = -0.2 }
            };
            double[] q = NLinkKinematics.NumericalIk(links, new[] { tx, ty, 0.0 }, 0.01, 180, 1e-4);
            if (q == null)
            {
                RobotOutput.Text = "3-Link DH Numerical IK failed.";
                return;
            }

            double[] xs = new double[4], ys = new double[4];
            double th = 0.0;
            double[] lens = { l1, l2, l3 };
            for (int i = 0; i < 3; i++)
            {
                th += q[i];
                xs[i + 1] = xs[i] + lens[i] * Math.Cos(th);
                ys[i + 1] = ys[i] + lens[i] * Math.Sin(th);
            }

            Color[] cols = { Color.FromRgb(56, 189, 248), Color.FromRgb(16, 185, 129), Color.FromRgb(245, 158, 11) };
            for (int i = 0; i < 3; i++)
            {
                Robot2DCanvas.Children.Add(new Line
                {
                    X1 = cx + xs[i] * scale, Y1 = cy - ys[i] * scale,
                    X2 = cx + xs[i + 1] * scale, Y2 = cy - ys[i + 1] * scale,
                    Stroke = new SolidColorBrush(cols[i]), StrokeThickness = 6 - i,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
                });
                var jDot = new Ellipse { Width = 10, Height = 10, Fill = Brushes.White, Stroke = new SolidColorBrush(cols[i]), StrokeThickness = 2 };
                Canvas.SetLeft(jDot, cx + xs[i] * scale - 5);
                Canvas.SetTop(jDot, cy - ys[i] * scale - 5);
                Robot2DCanvas.Children.Add(jDot);
            }

            var tgtDot = new Ellipse { Width = 10, Height = 10, Fill = new SolidColorBrush(Color.FromRgb(239, 68, 68)), Stroke = Brushes.White, StrokeThickness = 1.5 };
            Canvas.SetLeft(tgtDot, cx + tx * scale - 5);
            Canvas.SetTop(tgtDot, cy - ty * scale - 5);
            Robot2DCanvas.Children.Add(tgtDot);

            double errMm = 1000.0 * Math.Sqrt((tx - xs[3]) * (tx - xs[3]) + (ty - ys[3]) * (ty - ys[3]));
            RobotOutput.Text = "3-Link DH Numerical IK (DLS):\n"
                + "q=[" + (q[0] * 180.0 / Math.PI).ToString("F1", CultureInfo.InvariantCulture) + ", "
                + (q[1] * 180.0 / Math.PI).ToString("F1", CultureInfo.InvariantCulture) + ", "
                + (q[2] * 180.0 / Math.PI).ToString("F1", CultureInfo.InvariantCulture) + "] deg\n"
                + "Residual End-Effector Error: " + errMm.ToString("F2", CultureInfo.InvariantCulture) + " mm";
        }

        private void OnCompareTrajProfiles(object sender, RoutedEventArgs e)
        {
            JointTrajectory trap = TrapezoidalProfile.Generate(0.0, 1.0, 1.5, 4.0, 0.01);
            JointTrajectory scurve = SCurveProfile.Generate(0.0, 1.0, 1.5, 4.0, 20.0, 0.01);
            int n = Math.Max(trap.Time.Length, scurve.Time.Length);
            var tAxis = new double[n];
            var vTrap = new double[n];
            var vScurve = new double[n];
            for (int i = 0; i < n; i++)
            {
                tAxis[i] = i * 0.01;
                vTrap[i] = i < trap.Velocity.Length ? trap.Velocity[i] : 0.0;
                vScurve[i] = i < scurve.Velocity.Length ? scurve.Velocity[i] : 0.0;
            }
            DrawXyPlot(PidStepPlotCanvas,
                "Velocity Profile: Trapezoidal (Amber) vs Jerk-Limited S-Curve (Cyan)",
                "Time (s)", "Vel (rad/s)", tAxis, vScurve, Color.FromRgb(56, 189, 248), vTrap, Color.FromRgb(245, 158, 11));
            RobotOutput.Text = "=== Trajectory Profile Comparison (LX-30) ===\n"
                + "Trapezoidal: duration=" + (trap.Time.Length > 0 ? trap.Time[trap.Time.Length - 1].ToString("F3", CultureInfo.InvariantCulture) : "0") + " s\n"
                + "S-Curve:     duration=" + (scurve.Time.Length > 0 ? scurve.Time[scurve.Time.Length - 1].ToString("F3", CultureInfo.InvariantCulture) : "0") + " s (jerk-limited)";
        }

        private void OnAddWaypoint(object sender, RoutedEventArgs e)
        {
            double l1 = RobotL1, l2 = RobotL2;
            if (_waypoints.Count == 0)
                _waypoints.Add(KinematicsEngine2Link.Fk(l1, l2, _curJointsRad[0], _curJointsRad[1]));
            _waypoints.Add(new Point2D(RobotXSlider.Value, RobotYSlider.Value));
            UpdateRobotPreview();
        }

        private void OnClearWaypoints(object sender, RoutedEventArgs e)
        {
            _robotAnimTimer.Stop();
            _waypoints.Clear();
            ActiveRobotRenderer().DrawTrajectory(null);
            UpdateRobotPreview();
        }

        private void OnPlayRobotTrajectory(object sender, RoutedEventArgs e)
        {
            double l1 = RobotL1, l2 = RobotL2;
            bool elbowUp = ElbowUpCheck.IsChecked == true;
            Point2D[] pts;
            if (_waypoints.Count >= 2)
            {
                pts = _waypoints.ToArray();
            }
            else
            {
                Point2D start = KinematicsEngine2Link.Fk(l1, l2, _curJointsRad[0], _curJointsRad[1]);
                Point2D goal = new Point2D(RobotXSlider.Value, RobotYSlider.Value);
                pts = new[] { start, goal };
            }
            try
            {
                _animTrajs = CartesianTrajectory.Generate2Link(l1, l2, pts, 0.28, 0.02, elbowUp);
                var pathPts = new List<Point2D>(_animTrajs[0].Position.Length);
                for (int i = 0; i < _animTrajs[0].Position.Length; i++)
                    pathPts.Add(KinematicsEngine2Link.Fk(l1, l2, _animTrajs[0].Position[i], _animTrajs[1].Position[i]));
                ActiveRobotRenderer().DrawTrajectory(pathPts);
                _robotLogFrames.Clear();
                _animStep = 0;
                _robotAnimTimer.Start();
            }
            catch (Exception ex)
            {
                RobotOutput.Text = "Trajectory blocked: " + ex.Message;
            }
        }

        private void OnRobotAnimTick(object sender, EventArgs e)
        {
            if (_animTrajs == null || _animStep >= _animTrajs[0].Position.Length || _robotSafety.EStopActive)
            {
                _robotAnimTimer.Stop();
                return;
            }
            double q1 = _animTrajs[0].Position[_animStep];
            double q2 = _animTrajs[1].Position[_animStep];
            double[] deg = { q1 * 180.0 / Math.PI, q2 * 180.0 / Math.PI };
            double[] prevDeg = (_curJointsRad != null && _curJointsRad.Length >= 2)
                ? new[] { _curJointsRad[0] * 180.0 / Math.PI, _curJointsRad[1] * 180.0 / Math.PI }
                : deg;
            SafetyCheckResult safe = _robotSafety.CheckJointCommand(deg, prevDeg, 0.02);
            if (!safe.Allowed)
            {
                _robotAnimTimer.Stop();
                RobotOutput.Text = "Animation halted by safety gate: " + safe.Reason;
                return;
            }

            _curJointsRad = new[] { q1, q2 };
            IRobotSceneRenderer r = ActiveRobotRenderer();
            r.UpdateJoints(_curJointsRad);
            Point2D ee = KinematicsEngine2Link.Fk(RobotL1, RobotL2, q1, q2);
            _robot2D.StatusBadge = "Animating step " + (_animStep + 1) + "/" + _animTrajs[0].Position.Length
                + " | (" + ee.X.ToString("F2", CultureInfo.InvariantCulture) + ", " + ee.Y.ToString("F2", CultureInfo.InvariantCulture) + ")";
            r.Invalidate();

            _robotLogFrames.Add(new RobotFrame
            {
                Timestamp = _animTrajs[0].Time[_animStep],
                JointAngles = new[] { deg[0], deg[1] },
                CartesianPos = new[] { ee.X, ee.Y },
                StatusFlags = safe.StatusFlags
            });
            _animStep++;
        }

        private void OnPidGainChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded) return;
            RunPidStepSimulationAndPlot();
        }

        private void OnPidPlotResized(object sender, SizeChangedEventArgs e)
        {
            if (!IsLoaded) return;
            RunPidStepSimulationAndPlot();
        }

        private void RunPidStepSimulationAndPlot()
        {
            if (KpSlider == null || KiSlider == null || KdSlider == null) return;
            double kp = KpSlider.Value, ki = KiSlider.Value, kd = KdSlider.Value;
            PidGainsLabel.Text = "Kp=" + kp.ToString("F2", CultureInfo.InvariantCulture)
                + "  Ki=" + ki.ToString("F2", CultureInfo.InvariantCulture)
                + "  Kd=" + kd.ToString("F2", CultureInfo.InvariantCulture);

            var plant = new SecondOrderPlant { NaturalFreqRadS = 12.0, DampingRatio = 0.7 };
            var pid = new PidController { Kp = kp, Ki = ki, Kd = kd, DerivativeFilterN = 20.0, UMin = -5.0, UMax = 5.0 };
            double dt = 0.005;
            int n = 400;
            var tMs = new double[n];
            var yTrace = new double[n];
            for (int i = 0; i < n; i++)
            {
                tMs[i] = i * dt * 1000.0;
                yTrace[i] = plant.Step(pid.Update(1.0, plant.Y, dt), dt);
            }
            StepResponse sr = StepMetrics.Analyze(yTrace, dt, 1.0);
            DrawXyPlot(PidStepPlotCanvas,
                "Step Response: Rise=" + (sr.RiseTime * 1000.0).ToString("F1", CultureInfo.InvariantCulture)
                + "ms  Overshoot=" + sr.OvershootPct.ToString("F1", CultureInfo.InvariantCulture)
                + "%  Settling=" + (sr.SettlingTime2Pct * 1000.0).ToString("F1", CultureInfo.InvariantCulture) + "ms",
                "ms", "Position", tMs, yTrace, Color.FromRgb(56, 189, 248), null, null, -1, 1.0, "Setpoint = 1.0");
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
            KpSlider.Value = Math.Max(KpSlider.Minimum, Math.Min(KpSlider.Maximum, gains.Kp));
            KiSlider.Value = Math.Max(KiSlider.Minimum, Math.Min(KiSlider.Maximum, gains.Ki));
            KdSlider.Value = Math.Max(KdSlider.Minimum, Math.Min(KdSlider.Maximum, gains.Kd));
            RunPidStepSimulationAndPlot();
            RobotOutput.Text = "Ziegler-Nichols Auto-Tune applied:\n"
                + "L=" + zn.L.ToString("F3", CultureInfo.InvariantCulture) + " s, T=" + zn.T.ToString("F3", CultureInfo.InvariantCulture)
                + " s, K=" + zn.StaticGainK.ToString("F3", CultureInfo.InvariantCulture)
                + "\nApplied Kp=" + gains.Kp.ToString("F2", CultureInfo.InvariantCulture)
                + ", Ki=" + gains.Ki.ToString("F2", CultureInfo.InvariantCulture)
                + ", Kd=" + gains.Kd.ToString("F2", CultureInfo.InvariantCulture);
        }

        private void OnExportRobotTelemetry(object sender, RoutedEventArgs e)
        {
            var log = new RobotTelemetryLog();
            if (_robotLogFrames.Count > 0)
            {
                log.Frames.AddRange(_robotLogFrames);
            }
            else
            {
                Point2D ee = KinematicsEngine2Link.Fk(RobotL1, RobotL2, _curJointsRad[0], _curJointsRad[1]);
                log.Frames.Add(new RobotFrame
                {
                    Timestamp = 0.0,
                    JointAngles = new[] { _curJointsRad[0] * 180.0 / Math.PI, _curJointsRad[1] * 180.0 / Math.PI },
                    CartesianPos = new[] { ee.X, ee.Y }
                });
            }

            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export Robot Telemetry",
                Filter = "CSV (*.csv)|*.csv|JSON (*.json)|*.json",
                FileName = "robot_telemetry.csv"
            };
            if (dlg.ShowDialog(this) == true)
            {
                string content = dlg.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? log.ToJson() : log.ToCsv();
                File.WriteAllText(dlg.FileName, content, Encoding.UTF8);
                RobotOutput.Text = "Exported " + log.Frames.Count + " telemetry frame(s) to " + dlg.FileName;
            }
        }

        private void OnRobotEStop(object sender, RoutedEventArgs e)
        {
            _robotAnimTimer.Stop();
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

        // ---------------- Tab 6: Visual Pipeline Studio (Move, Inspector, Bezier, Waveform+FFT) ----------------

        private void SeedDefaultPipelineIfEmpty()
        {
            if (_pipeline.Nodes.Count > 0) return;
            AddPipelineNode("Source", 30, 65);
            AddPipelineNode("LowPassFilter", 240, 65);
            AddPipelineNode("FeatureExtractor", 450, 65);
            AddPipelineNode("ChartSink", 660, 65);
            _pipeline.Edges.Add(new PipelineEdge { SourceId = "n1", TargetId = "n2" });
            _pipeline.Edges.Add(new PipelineEdge { SourceId = "n2", TargetId = "n3" });
            _pipeline.Edges.Add(new PipelineEdge { SourceId = "n3", TargetId = "n4" });
        }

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
            AddPipelineNode(kind, Math.Max(10, pos.X - 82), Math.Max(10, pos.Y - 25));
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
                sig[i] = Math.Sin(2.0 * Math.PI * 120.0 * i / 10000.0) + 0.65 * Math.Sin(2.0 * Math.PI * 2800.0 * i / 10000.0);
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
            SelectPipeNode(node);
            RedrawPipelineCanvas();
        }

        private void SelectPipeNode(PipelineNode node)
        {
            _selectedPipeNodeId = node != null ? node.Id : null;
            if (node == null)
            {
                PipeSelLabel.Text = "Click a node on canvas to edit/drag";
                return;
            }
            PipeSelLabel.Text = "Selected: " + node.Label + " (" + node.NodeKind + ")";
            if (node is LowPassFilterNode lpf)
            {
                PipeLpfFcBox.Text = lpf.CutoffHz.ToString("0.##", CultureInfo.InvariantCulture);
                PipeLpfOrderBox.Text = lpf.Order.ToString(CultureInfo.InvariantCulture);
            }
        }

        private void OnApplySelectedPipeNode(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_selectedPipeNodeId)) return;
            for (int i = 0; i < _pipeline.Nodes.Count; i++)
            {
                if (_pipeline.Nodes[i].Id == _selectedPipeNodeId && _pipeline.Nodes[i] is LowPassFilterNode lpf)
                {
                    double fc; int ord;
                    if (double.TryParse(PipeLpfFcBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out fc) && fc > 1)
                        lpf.CutoffHz = fc;
                    if (int.TryParse(PipeLpfOrderBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out ord) && ord >= 1)
                        lpf.Order = Math.Min(8, ord);
                    lpf.Label = "LPF " + lpf.CutoffHz.ToString("0", CultureInfo.InvariantCulture) + "Hz #" + lpf.Id;
                    RedrawPipelineCanvas();
                    OnRunPipeline(sender, e);
                    return;
                }
            }
        }

        private void OnDeleteSelectedPipeNode(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_selectedPipeNodeId)) return;
            _pipeline.Nodes.RemoveAll(n => n.Id == _selectedPipeNodeId);
            _pipeline.Edges.RemoveAll(ed => ed.SourceId == _selectedPipeNodeId || ed.TargetId == _selectedPipeNodeId);
            _selectedPipeNodeId = null;
            PipeSelLabel.Text = "Node removed.";
            RedrawPipelineCanvas();
        }

        private void OnPipelineCanvasMouseMove(object sender, MouseEventArgs e)
        {
            if (string.IsNullOrEmpty(_draggingPipeNodeId) || e.LeftButton != MouseButtonState.Pressed) return;
            Point pos = e.GetPosition(PipelineCanvas);
            for (int i = 0; i < _pipeline.Nodes.Count; i++)
            {
                if (_pipeline.Nodes[i].Id == _draggingPipeNodeId)
                {
                    _pipeline.Nodes[i].X = Math.Max(4, pos.X - _pipeDragOffset.X);
                    _pipeline.Nodes[i].Y = Math.Max(4, pos.Y - _pipeDragOffset.Y);
                    RedrawPipelineCanvas();
                    break;
                }
            }
        }

        private void OnPipelineCanvasMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!string.IsNullOrEmpty(_draggingPipeNodeId))
            {
                _draggingPipeNodeId = null;
                PipelineCanvas.ReleaseMouseCapture();
            }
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
            double cw = PipelineCanvas.ActualWidth > 40 ? PipelineCanvas.ActualWidth : 740;
            double ch = PipelineCanvas.ActualHeight > 40 ? PipelineCanvas.ActualHeight : 420;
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
                    double x1 = a.X + 164, y1 = a.Y + 25, x2 = b.X, y2 = b.Y + 25;
                    double dx = Math.Max(40, Math.Abs(x2 - x1) * 0.45);
                    var seg = new BezierSegment(new Point(x1 + dx, y1), new Point(x2 - dx, y2), new Point(x2, y2), true);
                    var fig = new PathFigure { StartPoint = new Point(x1, y1) };
                    fig.Segments.Add(seg);
                    var geom = new PathGeometry();
                    geom.Figures.Add(fig);
                    PipelineCanvas.Children.Add(new System.Windows.Shapes.Path
                    {
                        Data = geom,
                        Stroke = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                        StrokeThickness = 2.4
                    });
                }
            }

            for (int i = 0; i < _pipeline.Nodes.Count; i++)
            {
                PipelineNode n = _pipeline.Nodes[i];
                Color accent = NodeAccentColor(n.NodeKind);
                bool isSel = n.Id == _selectedPipeNodeId;
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                if (n.InputPorts.Length > 0)
                {
                    var inBtn = new Button
                    {
                        Content = "IN", Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(0, 0, 5, 0),
                        Background = new SolidColorBrush(Color.FromRgb(51, 65, 85)), Foreground = Brushes.White,
                        Tag = n.Id, FontSize = 10
                    };
                    inBtn.Click += OnWireInClick;
                    sp.Children.Add(inBtn);
                }
                sp.Children.Add(new TextBlock
                {
                    Text = n.Label, Foreground = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                    FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
                    FontSize = 11, Margin = new Thickness(2, 0, 6, 0)
                });
                if (n.OutputPorts.Length > 0)
                {
                    var outBtn = new Button
                    {
                        Content = "OUT", Padding = new Thickness(5, 1, 5, 1),
                        Background = new SolidColorBrush(_pendingWireSourceId == n.Id ? Color.FromRgb(234, 179, 8) : accent),
                        Foreground = Brushes.White, Tag = n.Id, FontSize = 10
                    };
                    outBtn.Click += OnWireOutClick;
                    sp.Children.Add(outBtn);
                }

                var card = new Border
                {
                    MinWidth = 164, Height = 50, Padding = new Thickness(6), CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                    BorderBrush = new SolidColorBrush(isSel ? Color.FromRgb(250, 204, 21) : accent),
                    BorderThickness = new Thickness(isSel ? 2.5 : 1.8),
                    Cursor = Cursors.SizeAll,
                    Tag = n.Id,
                    Child = sp
                };
                card.MouseLeftButtonDown += (s, ev) =>
                {
                    SelectPipeNode(n);
                    _draggingPipeNodeId = n.Id;
                    Point p = ev.GetPosition(PipelineCanvas);
                    _pipeDragOffset = new Point(p.X - n.X, p.Y - n.Y);
                    PipelineCanvas.CaptureMouse();
                    RedrawPipelineCanvas();
                };
                Canvas.SetLeft(card, n.X);
                Canvas.SetTop(card, n.Y);
                PipelineCanvas.Children.Add(card);
            }
        }

        private void OnWireOutClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button b && b.Tag is string id)
            {
                _pendingWireSourceId = id;
                PipelineOutput.Text = "Wiring started from " + id + " -> click an IN port.";
                RedrawPipelineCanvas();
            }
        }

        private void OnWireInClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button b && b.Tag is string targetId && !string.IsNullOrEmpty(_pendingWireSourceId))
            {
                if (_pendingWireSourceId != targetId)
                    _pipeline.Edges.Add(new PipelineEdge { SourceId = _pendingWireSourceId, TargetId = targetId });
                _pendingWireSourceId = null;
                RedrawPipelineCanvas();
            }
        }

        private async void OnRunPipeline(object sender, RoutedEventArgs e)
        {
            for (int i = 0; i < _pipeline.Nodes.Count; i++)
                if (_pipeline.Nodes[i] is SignalSourceNode src) PopulateSourceNodeSignal(src);

            if (_pipeline.Edges.Count == 0 && _pipeline.Nodes.Count > 1)
            {
                PipelineOutput.Text = "Pipeline has unwired nodes — wire Source -> Filter/Features -> Sink explicitly before running.";
                return;
            }

            try
            {
                Dictionary<string, NodeData> res = await _pipeline.ExecuteAsync(CancellationToken.None);
                var sb = new StringBuilder();
                sb.AppendLine("=== Pipeline Execution OK ===");
                double[] sourceSamples = null, sinkSamples = null;
                double fs = 10000.0;

                foreach (KeyValuePair<string, NodeData> kv in res)
                {
                    if (sourceSamples == null && kv.Value.Samples != null && kv.Value.Samples.Length > 8)
                    {
                        sourceSamples = kv.Value.Samples;
                        fs = kv.Value.SampleRateHz > 0 ? kv.Value.SampleRateHz : fs;
                    }
                    if (kv.Value.Samples != null && kv.Value.Samples.Length > 8)
                    {
                        sinkSamples = kv.Value.Samples;
                        if (kv.Value.SampleRateHz > 0) fs = kv.Value.SampleRateHz;
                    }
                    sb.AppendLine(kv.Key + ": samples=" + kv.Value.Samples.Length
                        + (kv.Value.Features != null ? (" | RMS=" + kv.Value.Features.GetValueOrNaN("rms").ToString("F4", CultureInfo.InvariantCulture)
                        + ", f_dom=" + kv.Value.Features.GetValueOrNaN("dominant_freq").ToString("F1", CultureInfo.InvariantCulture) + " Hz") : ""));
                }

                if (sinkSamples != null && sinkSamples.Length >= 32)
                {
                    int tail = Math.Min(256, sinkSamples.Length);
                    var tx = new double[tail];
                    var ySrc = new double[tail];
                    var yOut = new double[tail];
                    int offset = sinkSamples.Length - tail;
                    for (int i = 0; i < tail; i++)
                    {
                        tx[i] = i * 1000.0 / fs;
                        yOut[i] = sinkSamples[offset + i];
                        ySrc[i] = (sourceSamples != null && offset + i < sourceSamples.Length) ? sourceSamples[offset + i] : yOut[i];
                    }
                    DrawXyPlot(PipelineWaveCanvas, "Source (Amber) vs Filtered Output (Cyan)", "ms", "Amp",
                        tx, yOut, Color.FromRgb(56, 189, 248), ySrc, Color.FromRgb(245, 158, 11));

                    int nFft = 512;
                    while (nFft > sinkSamples.Length && nFft > 64) nFft >>= 1;
                    var block = new double[nFft];
                    for (int i = 0; i < nFft; i++)
                        block[i] = sinkSamples[sinkSamples.Length - nFft + i] * (0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (nFft - 1)));
                    var re = new double[nFft / 2 + 1];
                    var im = new double[nFft / 2 + 1];
                    FftEngine.RealForward(block, re, im);
                    var fx = new double[re.Length];
                    var db = new double[re.Length];
                    for (int k = 0; k < re.Length; k++)
                    {
                        fx[k] = k * fs / nFft;
                        double mag = Math.Sqrt(re[k] * re[k] + im[k] * im[k]) / (nFft * 0.25);
                        db[k] = 20.0 * Math.Log10(Math.Max(1e-7, mag));
                    }
                    DrawXyPlot(PipelineFftCanvas, "Processed Sink FFT Spectrum", "Hz", "dB", fx, db, Color.FromRgb(168, 85, 247));
                }
                PipelineOutput.Text = sb.ToString();
            }
            catch (Exception ex)
            {
                PipelineOutput.Text = "Pipeline error: " + ex.Message;
            }
        }

        private void OnExportPipelineJson(object sender, RoutedEventArgs e)
        {
            PipelineOutput.Text = _pipeline.ToJson();
        }

        private void OnImportPipelineJson(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Import Pipeline JSON",
                Filter = "JSON (*.json)|*.json"
            };
            if (dlg.ShowDialog(this) == true)
            {
                try
                {
                    PipelineGraph g = PipelineGraph.FromJson(File.ReadAllText(dlg.FileName, Encoding.UTF8));
                    _pipeline.Nodes.Clear();
                    _pipeline.Edges.Clear();
                    _pipeline.Nodes.AddRange(g.Nodes);
                    _pipeline.Edges.AddRange(g.Edges);
                    RedrawPipelineCanvas();
                    PipelineOutput.Text = "Imported pipeline (" + _pipeline.Nodes.Count + " nodes, " + _pipeline.Edges.Count + " edges).";
                }
                catch (Exception ex)
                {
                    PipelineOutput.Text = "Import failed: " + ex.Message;
                }
            }
        }

        private void OnTestPipelineCycle(object sender, RoutedEventArgs e)
        {
            var cyc = new PipelineGraph();
            cyc.Nodes.Add(new LowPassFilterNode { Id = "A" });
            cyc.Nodes.Add(new LowPassFilterNode { Id = "B" });
            cyc.Edges.Add(new PipelineEdge { SourceId = "A", TargetId = "B" });
            cyc.Edges.Add(new PipelineEdge { SourceId = "B", TargetId = "A" });
            try
            {
                cyc.TopologicalSort();
                PipelineOutput.Text = "UNEXPECTED: cycle not rejected!";
            }
            catch (InvalidOperationException ex)
            {
                PipelineOutput.Text = "Cycle Guard OK: " + ex.Message;
            }
        }

        private void OnClearPipeline(object sender, RoutedEventArgs e)
        {
            _pipeline.Nodes.Clear();
            _pipeline.Edges.Clear();
            _pendingWireSourceId = null;
            _selectedPipeNodeId = null;
            _nodeSeq = 0;
            PipelineCanvas.Children.Clear();
            PipelineWaveCanvas.Children.Clear();
            PipelineFftCanvas.Children.Clear();
            PipelineOutput.Text = "Cleared.";
        }

        private void OnExportUnifiedOcsprojAd(object sender, RoutedEventArgs e)
        {
            string spice = "* OcsFFT ExpansionHub Unified Bench\nR1 in out 470\nC1 out 0 100e-9\n";
            string proj = Enf.OcsFFT.Core.Signals.AnalogDigitalPhaseAC3Engine.ExportOfflineUnifiedProjectOcsproj(
                "LabExpansionHub_Unified", spice, "All Tiers (K12..PhD..Industry)", GlobalStatusText.Text);
            string outDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "OcsFFT_Exports");
            System.IO.Directory.CreateDirectory(outDir);
            string path = System.IO.Path.Combine(outDir, "LabExpansionHub_Unified.ocsproj");
            System.IO.File.WriteAllText(path, proj, System.Text.Encoding.UTF8);
            GlobalStatusText.Text = "AD Offline Unified .ocsproj Exported -> " + path;
        }
    }
}
