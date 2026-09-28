// =====================================================================
// ENF OcsFFT — App / Views / DigitalScopeWindow.xaml.cs
// ---------------------------------------------------------------------------
// R237 (the conceptual fix, ENF: the name was backwards): this is the
// DIGITAL OUTPUT — the pattern generator instrument. It DRIVES the
// sixteen-line bus D0..D15 (DigitalBusGenerator: per-line PWM with own
// frequency/duty/invert per line, or counter / walking-one /
// seeded-random patterns) and shows exactly what it drives. Input-side
// capture and protocol decode live in the LOGIC ANALYZER; the "align"
// row below only aligns THIS view's window onto the generated stream.
// The lane rail on the chart (names + colour chips + live levels), the
// follow-live window control and the per-lane invert are the display
// law: every signal stays clear and identified. The chart is the
// DigitalLaneChart façade -- this file never touches SciChart.
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Channels;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Charting;

namespace Enf.OcsFFT.App.Views
{
    public partial class DigitalScopeWindow : Window
    {
        private readonly PerformanceProfile _profile;
        private readonly FpsMeter _fps = new FpsMeter();
        private readonly DispatcherTimer _streamTimer;
        private readonly DispatcherTimer _statusTimer;

        private readonly CheckBox[] _laneEnable = new CheckBox[ChannelCatalog.DigitalInputCount];
        private readonly TextBox[] _laneFreq = new TextBox[ChannelCatalog.DigitalInputCount];
        private readonly TextBox[] _laneDuty = new TextBox[ChannelCatalog.DigitalInputCount];
        private readonly CheckBox[] _laneInvert = new CheckBox[ChannelCatalog.DigitalInputCount];
        private readonly TextBlock[] _laneLevel = new TextBlock[ChannelCatalog.DigitalInputCount];

        // R237: the follow-live window (display law). _followSpanSeconds ==
        // 0 means the full capture (auto-follow).
        private double _followSpanSeconds;

        private DigitalBusGenerator _generator;
        // Stage 4.3b: triggered mode. UI values are parsed ONCE on the UI
        // thread (StartTriggered); the background loop builds triggers from
        // these FIELDS only — never touching WPF controls off-thread.
        private bool _stopTriggered;
        private int _triggerGeneration;
        private System.Threading.Tasks.Task _triggerTask;
        private int _trigModeParsed;
        private int _trigLaneParsed;
        private TriggerEdge _trigEdgeParsed;
        private uint _patternValueParsed;
        private uint _patternMaskParsed;
        private bool _patternNotEqualParsed;
        private RateCounter _edgeRate = new RateCounter();
        private bool _running;
        private int _wordsPerTick;
        private double _activeSampleRate;
        private uint _lastWord;
        private bool _lastWordValid;

        public DigitalScopeWindow(PerformanceProfile profile)
        {
            InitializeComponent();

            // R66: navigation toolbar over the lanes (X axis only).
            LaneZoomBar.Target = LaneChart;

            // R237 (the display-units law): the time axis carries SECONDS
            // with SI ticks (the R198/R219 pattern — this window never
            // titled its axis) and a user zoom releases the follow-live
            // window (the view is theirs; the badge in the status row
            // tells them how to come back).
            LaneChart.SetTimeAxisTitle("Time (s)");
            LaneChart.UserViewChanged += delegate
            {
                if (FollowCheck != null && FollowCheck.IsChecked == true)
                {
                    FollowCheck.IsChecked = false;   // the user took the view
                    HintText.Text = "View released — check Follow live to resume the live window.";
                }
            };
            // R239: re-sync the follow span explicitly — the XAML early-fire
            // (SelectedIndex during InitializeComponent) races the field
            // wiring, and the 1 ms default must not silently stay 0.
            OnSpanChanged(null, null);

            // R69: the lanes panel docks LEFT by default (the scope's options
            // panel pattern); toggle + four dock buttons in the command strip.
            SetLanesDock(LanesDockSide.Left);
            _profile = profile ?? PerformanceProfile.For(PerformanceTier.Balanced, HardwareCapabilities.Detect());

            BuildLaneRows();

            // Show the selected rate on the status line before the first Run.
            _activeSampleRate = SelectedSampleRate();

            _streamTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(Math.Max(4.0, _profile.FrameIntervalMs))
            };
            _streamTimer.Tick += OnStreamTick;

            _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _statusTimer.Tick += OnStatusTick;
            _statusTimer.Start();

            CompositionTarget.Rendering += OnCompositionFrame;
            Closed += OnWindowClosed;
            UpdateStatus();
        }

        // ==================================================================
        // Lane rows (built in code: 10 rows of enable/name/freq/duty/level)
        // ==================================================================
        private void BuildLaneRows()
        {
            // R73: 16 entries — the R72 bus grew to D0..D15 but this defaults table
            // stayed 10 long: opening the window threw IndexOutOfRange at lane 10.
            string[] defaultFreq = { "10000", "5000", "1000", "2000", "100", "20000", "50000", "500", "5", "100000",
                                     "2500", "50", "4000", "250", "8000", "40" };
            string[] defaultDuty = { "0.5", "0.25", "0.5", "0.75", "0.5", "0.5", "0.1", "0.5", "0.5", "0.05",
                                     "0.2", "0.5", "0.6", "0.25", "0.5", "0.5" };

            var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 0, 2) };
            header.Children.Add(MakeLabel("Line", 40, true));
            header.Children.Add(MakeLabel("Frequency (Hz)", 96, true));
            header.Children.Add(MakeLabel("Duty", 50, true));
            header.Children.Add(MakeLabel("Inv", 30, true));
            header.Children.Add(MakeLabel("Lvl", 30, true));
            LanePanel.Children.Add(header);

            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0) };

                var enable = new CheckBox { IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
                enable.Checked += OnLaneToggled;
                enable.Unchecked += OnLaneToggled;
                _laneEnable[lane] = enable;
                row.Children.Add(enable);

                var name = new TextBlock
                {
                    Text = ChannelCatalog.DigitalInputName(lane),
                    Width = 40,
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    FontWeight = FontWeights.SemiBold
                };
                row.Children.Add(name);

                var freq = new TextBox { Width = 96, Text = defaultFreq[lane] };
                freq.TextChanged += OnLaneTextChanged;
                _laneFreq[lane] = freq;
                row.Children.Add(freq);

                var duty = new TextBox { Width = 50, Margin = new Thickness(6, 0, 0, 0), Text = defaultDuty[lane] };
                duty.TextChanged += OnLaneTextChanged;
                _laneDuty[lane] = duty;
                row.Children.Add(duty);

                // R237: the lane's POLARITY control — an output instrument
                // inverts the pattern it drives (duty' = 1 - duty).
                var invert = new CheckBox { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = "Invert this lane's polarity in the driven pattern (duty -> 1 - duty)." };
                invert.Checked += OnLaneToggled;
                invert.Unchecked += OnLaneToggled;
                _laneInvert[lane] = invert;
                row.Children.Add(invert);

                var level = new TextBlock
                {
                    Text = "\u2014",
                    Width = 30,
                    Margin = new Thickness(10, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    FontFamily = new FontFamily("Consolas")
                };
                _laneLevel[lane] = level;
                row.Children.Add(level);

                LanePanel.Children.Add(row);
            }
        }

        private static TextBlock MakeLabel(string text, double width, bool bold)
        {
            var label = new TextBlock
            {
                Text = text,
                Width = width,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (bold) label.FontWeight = FontWeights.SemiBold;
            return label;
        }

        // ==================================================================
        // Run / Stop
        // ==================================================================
        private void OnRunStop(object sender, RoutedEventArgs e)
        {
            if (_running)
            {
                Stop("Stopped.");
                return;
            }

            string error;
            if (!TryBuildGenerator(out error))
            {
                HintText.Text = error;
                return;
            }

            _lastWordValid = false;
            _edgeRate = new RateCounter();
            _fps.Reset();

            if (SelectedTriggerMode() != 0)
            {
                StartTriggered();
                return;
            }

            _wordsPerTick = Math.Max(500, Math.Min(50000, _profile.ScopeMaxPointsPerRender / 10));
            LaneChart.BeginStream(Math.Max(10000, _profile.ScopeMaxPointsPerRender));

            _running = true;
            RunButton.Content = "Stop";
            HintText.Text = "";
            _streamTimer.Start();
            UpdateStatus();
            ReportWorkbenchBusy();
        }

        // ==================================================================
        // Stage 4.3b: triggered acquisition (lane edge / bus pattern)
        // ==================================================================
        private int SelectedTriggerMode()
        {
            return TrigModeCombo == null ? 0 : Math.Max(0, TrigModeCombo.SelectedIndex);
        }

        private void OnTriggerConfigChanged(object sender, RoutedEventArgs e)
        {
            if (LanePanel == null || TrigModeCombo == null) return; // during InitializeComponent
            int mode = SelectedTriggerMode();
            bool laneEdge = mode == 1;
            bool pattern = mode == 2;
            TrigLaneCombo.Visibility = laneEdge ? Visibility.Visible : Visibility.Collapsed;
            TrigEdgeCombo.Visibility = laneEdge ? Visibility.Visible : Visibility.Collapsed;
            PatternValueLabel.Visibility = pattern ? Visibility.Visible : Visibility.Collapsed;
            PatternValueBox.Visibility = pattern ? Visibility.Visible : Visibility.Collapsed;
            PatternMaskLabel.Visibility = pattern ? Visibility.Visible : Visibility.Collapsed;
            PatternMaskBox.Visibility = pattern ? Visibility.Visible : Visibility.Collapsed;
            PatternModeCombo.Visibility = pattern ? Visibility.Visible : Visibility.Collapsed;
            ConfigChanged();   // same rule as every config edit: restart
        }

        private static bool TryParseHex(string text, out uint value)
        {
            string trimmed = (text ?? "").Trim();
            if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("0X"))
            {
                trimmed = trimmed.Substring(2);
            }
            return uint.TryParse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        }

        /// <summary>UI-thread: parse the trigger boxes into the _parsed fields.</summary>
        private bool TryParseTriggerFromUi(out string error)
        {
            error = null;
            _trigModeParsed = SelectedTriggerMode();
            _trigLaneParsed = Math.Max(0, TrigLaneCombo.SelectedIndex);
            _trigEdgeParsed = TrigEdgeCombo.SelectedIndex == 1 ? TriggerEdge.Falling
                : TrigEdgeCombo.SelectedIndex == 2 ? TriggerEdge.Both : TriggerEdge.Rising;
            if (_trigModeParsed == 2)
            {
                if (!TryParseHex(PatternValueBox.Text, out _patternValueParsed)
                    || !TryParseHex(PatternMaskBox.Text, out _patternMaskParsed))
                {
                    error = "Pattern value/mask must be hex (e.g. 0x0004 / 0xFFFF).";
                    return false;
                }
                _patternNotEqualParsed = PatternModeCombo.SelectedIndex == 1;
            }
            return true;
        }

        /// <summary>Thread-safe: build a trigger from the parsed fields (no UI access).</summary>
        private IWordStreamTrigger BuildWordTrigger()
        {
            switch (_trigModeParsed)
            {
                case 1:
                    return new DigitalEdgeTrigger(_trigLaneParsed, _trigEdgeParsed);
                case 2:
                    return new BusPatternTrigger(_patternValueParsed, _patternMaskParsed,
                        _patternNotEqualParsed ? BusPatternMode.NotEqual : BusPatternMode.Equal);
                default:
                    return null;
            }
        }

        private void StartTriggered()
        {
            string error;
            if (!TryParseTriggerFromUi(out error))
            {
                HintText.Text = error;
                return;
            }
            if (BuildWordTrigger() == null)
            {
                HintText.Text = "Invalid trigger configuration.";
                return;
            }

            _stopTriggered = false;
            _running = true;
            RunButton.Content = "Stop";
            HintText.Text = "aligned view — waiting for the first match…";
            // R237 (the industrial law): ONE BeginStream before the loop —
            // the old code rebuilt all SIXTEEN series on EVERY fire (up to
            // ~400 fresh XyDataSeries per second in the align loop).
            LaneChart.BeginStream(4096);
            UpdateStatus();
            ReportWorkbenchBusy();
            int generation = ++_triggerGeneration;
            _triggerTask = System.Threading.Tasks.Task.Run(delegate { TriggerLoop(generation); });
        }

        private void TriggerLoop(int generation)
        {
            while (!_stopTriggered && _running)
            {
                TriggeredWordResult result = null;
                try
                {
                    result = TriggeredWordAcquisition.Capture(
                        _generator, BuildWordTrigger(),
                        512, 512, 4096,
                        delegate { return _stopTriggered; });
                }
                catch (Exception ex)
                {
                    string message = ex.Message;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (generation != _triggerGeneration) return;
                        HintText.Text = "Triggered acquisition failed: " + message;
                        Stop(null);
                    }));
                    return;
                }

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (generation != _triggerGeneration || !_running) return;
                    if (result.Window != null && result.Window.Length > 0)
                    {
                        LaneChart.AppendStream(result.Window, _activeSampleRate);
                        _fps.AddPoints(result.Window.Length);
                        _lastWord = result.Window[result.Window.Length - 1];
                        _lastWordValid = true;
                    }
                    HintText.Text = result.Triggered
                        ? "VIEW ALIGNED at word " + ToBinary16(result.Window[Math.Max(0, Math.Min(result.Window.Length - 1, result.TriggerIndexInWindow))])
                          + " (window " + result.Window.Length + " words, match at +" + result.TriggerIndexInWindow + ")"
                        : "no match — honest tail shown (last " + (result.Window == null ? 0 : result.Window.Length) + " words)";
                    // R239: the align view CENTRES the window on the match —
                    // the R237 card promised it, but nobody ever called
                    // SetViewWindow, so the auto-range showed the whole
                    // capture instead. No match: the honest tail is the
                    // newest data; the live window keeps it readable. The
                    // push is SILENT (it must not release Follow live).
                    if (FollowCheck != null && FollowCheck.IsChecked == true && _followSpanSeconds > 0)
                    {
                        double latest = LaneChart.LatestSeconds;
                        if (latest > 0 && result.Window != null && result.Window.Length > 0)
                        {
                            if (result.Triggered)
                            {
                                double matchT = latest
                                    - (result.Window.Length - 1 - Math.Max(0, Math.Min(result.Window.Length - 1, result.TriggerIndexInWindow)))
                                      / _activeSampleRate;
                                double lo = Math.Max(0.0, matchT - _followSpanSeconds * 0.5);
                                LaneChart.SetViewWindow(lo, lo + _followSpanSeconds, false);
                            }
                            else
                            {
                                LaneChart.SetViewWindow(Math.Max(0.0, latest - _followSpanSeconds), latest, false);
                            }
                        }
                    }
                    UpdateStatus();
                }));

                // Re-arm pacing — the analog scope's TriggerLoop sleeps 40 ms
                // between windows; without it this loop spins as fast as the
                // thread pool allows and floods the UI thread with renders
                // (the R42 freeze). Same constant as the analog loop.
                System.Threading.Thread.Sleep(40);
            }
        }

        private bool TryBuildGenerator(out string error)
        {
            error = null;
            double fs = SelectedSampleRate();
            DigitalBusPattern pattern = SelectedPattern();
            _generator = new DigitalBusGenerator(fs, pattern);

            if (pattern == DigitalBusPattern.PerLinePwm)
            {
                for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
                {
                    string name = ChannelCatalog.DigitalInputName(lane);
                    if (_laneEnable[lane].IsChecked != true)
                    {
                        _generator.SetLine(lane, false, 1000, 0.5);
                        continue;
                    }

                    double freq = Parse(_laneFreq[lane].Text, 0, ref error, name + " frequency");
                    double duty = Parse(_laneDuty[lane].Text, 0, ref error, name + " duty");
                    if (error != null) return false;

                    // R237: the invert control is the OUTPUT's polarity —
                    // the driven pattern carries duty' = 1 - duty.
                    if (_laneInvert[lane] != null && _laneInvert[lane].IsChecked == true)
                    {
                        duty = 1.0 - duty;
                    }

                    try
                    {
                        _generator.SetLine(lane, true, freq, duty);
                    }
                    catch (ArgumentOutOfRangeException ex)
                    {
                        error = name + ": " + ex.Message;
                        return false;
                    }
                }
            }

            // R237 (the every-signal-clear law): the disabled lanes leave
            // the view (the chart's lane rail dims with them); the bus
            // patterns drive all sixteen lines.
            var visible = new bool[ChannelCatalog.DigitalInputCount];
            for (int lane = 0; lane < visible.Length; lane++)
            {
                visible[lane] = pattern != DigitalBusPattern.PerLinePwm
                    || _laneEnable[lane].IsChecked == true;
            }
            LaneChart.SetVisibleLanes(visible);

            _activeSampleRate = fs;
            return true;
        }

        private DigitalBusPattern SelectedPattern()
        {
            switch (PatternCombo.SelectedIndex)
            {
                case 1: return DigitalBusPattern.Counter;
                case 2: return DigitalBusPattern.WalkingOne;
                case 3: return DigitalBusPattern.Random;
                default: return DigitalBusPattern.PerLinePwm;
            }
        }

        // R72: the STANDARD rate ladder (index -> Hz) — identical to the
        // oscilloscope's: 1 MHz..10 GS/s, 13 rungs, 1-2.5-5 per decade.
        private static readonly double[] RateLadderValues =
        {
            1e6, 2.5e6, 5e6, 1e7, 2.5e7, 5e7, 1e8, 2.5e8, 5e8,
            1e9, 2.5e9, 5e9, 1e10
        };

        private double SelectedSampleRate()
        {
            int index = RateCombo.SelectedIndex;
            return (index >= 0 && index < RateLadderValues.Length) ? RateLadderValues[index] : 1e6;
        }

        private void Stop(string reason)
        {
            _stopTriggered = true;
            _triggerGeneration++;
            _streamTimer.Stop();
            _running = false;
            RunButton.Content = "Run";
            if (reason != null)
            {
                HintText.Text = reason;
            }
            UpdateStatus();
            ReportWorkbenchBusy();
        }

        /// <summary>Stage 3.9: report the running state to the workbench rail.</summary>
        private void ReportWorkbenchBusy()
        {
            Workbench.Current.SetBusy(WorkbenchInstruments.DigitalScope, _running,
                _running ? "acquiring" : null);
        }

        // ==================================================================
        // Streaming
        // ==================================================================
        private void OnStreamTick(object sender, EventArgs e)
        {
            if (!_running || _generator == null) return;

            uint[] words = _generator.Generate(_wordsPerTick);
            if (words.Length == 0) return;

            LaneChart.AppendStream(words, _activeSampleRate);
            _fps.AddPoints(words.Length);

            // Edge rate: count bit changes between consecutive words of
            // the REAL stream (including the boundary to the last chunk).
            uint previous = _lastWordValid ? _lastWord : words[0];
            long edges = 0;
            for (int i = 0; i < words.Length; i++)
            {
                edges += Popcount16[(int)((previous ^ words[i]) & ChannelCatalog.DigitalInputMask)];
                previous = words[i];
            }
            _edgeRate.Add(edges);

            _lastWord = words[words.Length - 1];
            _lastWordValid = true;
            LaneChart.SetLaneRailLevels(_lastWord);   // R237: the rail's live badges

            // R237: FOLLOW LIVE — the newest sample stays at the window's
            // right edge at the chosen span (a released view stays where
            // the user put it; Full = the whole capture).
            if (FollowCheck != null && FollowCheck.IsChecked == true && _followSpanSeconds > 0)
            {
                double latest = LaneChart.LatestSeconds;
                if (latest > 0)
                {
                    // R239: announceViewChange: FALSE — the announcing form
                    // unchecked FollowCheck on its own first push (the
                    // release handler heard UserViewChanged) and the view
                    // snapped back to the whole-capture wall.
                    LaneChart.SetViewWindow(Math.Max(0.0, latest - _followSpanSeconds), latest, false);
                }
            }
        }

        private void OnCompositionFrame(object sender, EventArgs e)
        {
            _fps.Frame();
        }

        // ==================================================================
        // Status + lane levels
        // ==================================================================
        private void OnStatusTick(object sender, EventArgs e)
        {
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            string tier = _profile.Tier.Label();
            string bus = _lastWordValid
                ? "  |  bus D15..D0 " + ToBinary16(_lastWord)
                : "";
            string view = "";
            double viewMin, viewMax;
            if (LaneChart != null && LaneChart.TryGetViewWindow(out viewMin, out viewMax) && viewMax > viewMin)
            {
                view = "  |  view " + FormatSeconds(viewMax - viewMin);
            }
            StatusText.Text =
                "profile " + tier +
                "  |  fs " + FormatRate(_activeSampleRate) + "S/s" +
                "  |  achieved " + FormatRate(_fps.PointsPerSecond) + "S/s" +
                "  |  " + FormatRate(_edgeRate.RatePerSecond()) + " edges/s" +
                "  |  " + _fps.Fps.ToString("F0", CultureInfo.InvariantCulture) + " FPS" +
                view +
                bus;

            if (_lastWordValid)
            {
                for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
                {
                    int bit = (int)((_lastWord >> lane) & 1u);
                    _laneLevel[lane].Text = bit.ToString(CultureInfo.InvariantCulture);
                }
            }
        }

        private static string ToBinary16(uint word)
        {
            return Convert.ToString(word & ChannelCatalog.DigitalInputMask, 2).PadLeft(16, '0');
        }

        private static string FormatSeconds(double seconds)
        {
            if (seconds >= 1.0) return seconds.ToString("0.###", CultureInfo.InvariantCulture) + " s";
            if (seconds >= 1e-3) return (seconds * 1e3).ToString("0.##", CultureInfo.InvariantCulture) + " ms";
            if (seconds >= 1e-6) return (seconds * 1e6).ToString("0.#", CultureInfo.InvariantCulture) + " µs";
            return (seconds * 1e9).ToString("0", CultureInfo.InvariantCulture) + " ns";
        }

        private static string FormatRate(double value)
        {
            if (value >= 1e6) return (value / 1e6).ToString("F2", CultureInfo.InvariantCulture) + " M";
            if (value >= 1e3) return (value / 1e3).ToString("F1", CultureInfo.InvariantCulture) + " k";
            return value.ToString("F0", CultureInfo.InvariantCulture) + " ";
        }

        // ==================================================================
        // Config edits
        // ==================================================================
        private void OnSourceSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Fires during XAML parsing (SelectedIndex attributes) before
            // the lane panel exists; guard.
            if (LanePanel == null || HintText == null) return;

            // Lane editors only apply to the per-line PWM pattern.
            LanePanel.IsEnabled = SelectedPattern() == DigitalBusPattern.PerLinePwm;
            if (SelectedPattern() != DigitalBusPattern.PerLinePwm && !_running)
            {
                HintText.Text = "Lane settings apply to Per-line PWM mode.";
            }
            ConfigChanged();
        }

        private void OnLaneToggled(object sender, RoutedEventArgs e)
        {
            ConfigChanged();
        }

        private void OnLaneTextChanged(object sender, TextChangedEventArgs e)
        {
            ConfigChanged();
        }

        private void ConfigChanged()
        {
            if (_running)
            {
                Stop("Configuration changed \u2014 press Run to restart acquisition.");
            }
        }

        private void OnClear(object sender, RoutedEventArgs e)
        {
            Stop(null);
            LaneChart.ClearAll();
            _lastWordValid = false;
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                _laneLevel[lane].Text = "\u2014";
            }
            HintText.Text = "";
            UpdateStatus();
        }

        // ==================================================================
        // R237: the follow-live window controls
        // ==================================================================
        private void OnFollowToggled(object sender, RoutedEventArgs e)
        {
            if (FollowCheck == null || SpanCombo == null) return;
            if (FollowCheck.IsChecked == true)
            {
                HintText.Text = "Follow live: the newest sample rides the window's right edge"
                    + (_followSpanSeconds > 0 ? " (" + FormatSeconds(_followSpanSeconds) + " span)." : " (full capture).");
            }
        }

        private void OnSpanChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SpanCombo == null) return;
            // R239: the ladder follows the instrument's real time scales —
            // the generator runs kHz-scale PWM at MS/s sample rates, so the
            // readable windows are microseconds and milliseconds, not the
            // old 100 ms..10 s set (100 ms at 1 MS/s was a WALL of edges:
            // the 10 kHz lane alone packed a thousand periods into the
            // view). Default: 1 ms.
            _followSpanSeconds = SpanCombo.SelectedIndex == 0 ? 0.0
                : SpanCombo.SelectedIndex == 1 ? 1e-4
                : SpanCombo.SelectedIndex == 2 ? 5e-4
                : SpanCombo.SelectedIndex == 3 ? 1e-3
                : SpanCombo.SelectedIndex == 4 ? 5e-3
                : SpanCombo.SelectedIndex == 5 ? 1e-2
                : SpanCombo.SelectedIndex == 6 ? 5e-2
                : SpanCombo.SelectedIndex == 7 ? 0.1
                : SpanCombo.SelectedIndex == 8 ? 0.5
                : 1.0;
            if (FollowCheck != null && FollowCheck.IsChecked == true && HintText != null)
            {
                HintText.Text = _followSpanSeconds > 0
                    ? "Follow live: " + FormatSeconds(_followSpanSeconds) + " window."
                    : "Follow live: the full capture.";
            }
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            _running = false;
            _stopTriggered = true;
            _triggerGeneration++;
            _streamTimer.Stop();
            _statusTimer.Stop();
            CompositionTarget.Rendering -= OnCompositionFrame;
            ReportWorkbenchBusy();
        }

        // ==================================================================
        // Helpers
        // ==================================================================
        private static double Parse(string text, double fallback, ref string error, string field)
        {
            double value;
            if (double.TryParse((text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return value;
            }
            if (error == null) error = "Invalid number for " + field + ": \"" + (text ?? "").Trim() + "\"";
            return fallback;
        }

        // Popcount for 16-bit bus words (edges/s measurement).
        private static readonly int[] Popcount16 = BuildPopcount16();

        private static int[] BuildPopcount16()
        {
            var table = new int[ChannelCatalog.DigitalInputMask + 1];
            for (int value = 0; value < table.Length; value++)
            {
                int bits = 0;
                int rest = value;
                while (rest != 0)
                {
                    bits += rest & 1;
                    rest >>= 1;
                }
                table[value] = bits;
            }
            return table;
        }
        // ------------------------------------------------------------------
        // R69: the lanes panel dock system (the scope's options-panel
        // pattern, proportionate to the digital view's needs).
        // ------------------------------------------------------------------
        private enum LanesDockSide { Left, Right, Top, Bottom }

        private LanesDockSide _lanesDock = LanesDockSide.Left;
        private GridLength _lanesPanelSize = new GridLength(322);

        private void OnToggleLanesPanel(object sender, RoutedEventArgs e)
        {
            if (LanesPanel == null) return;   // during InitializeComponent
            bool open = LanesPanel.Visibility != Visibility.Visible;
            LanesPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            LanesSplitter.Visibility = LanesPanel.Visibility;
            ApplyLanesDock();
            LanesPanelToggle.Content = open ? "\u2715 Lanes" : "\u2630 Lanes";
        }

        private void OnDockLanesLeft(object sender, RoutedEventArgs e) { SetLanesDock(LanesDockSide.Left); }
        private void OnDockLanesRight(object sender, RoutedEventArgs e) { SetLanesDock(LanesDockSide.Right); }
        private void OnDockLanesTop(object sender, RoutedEventArgs e) { SetLanesDock(LanesDockSide.Top); }
        private void OnDockLanesBottom(object sender, RoutedEventArgs e) { SetLanesDock(LanesDockSide.Bottom); }

        private void CaptureLanesPanelSize()
        {
            if (LanesPanel == null || LanesPanel.Visibility != Visibility.Visible) return;
            switch (_lanesDock)
            {
                case LanesDockSide.Left:
                    if (DockLeftCol.ActualWidth > 10) _lanesPanelSize = new GridLength(DockLeftCol.ActualWidth);
                    break;
                case LanesDockSide.Right:
                    if (DockRightCol.ActualWidth > 10) _lanesPanelSize = new GridLength(DockRightCol.ActualWidth);
                    break;
                case LanesDockSide.Top:
                    if (DockTopRow.ActualHeight > 10) _lanesPanelSize = new GridLength(DockTopRow.ActualHeight);
                    break;
                case LanesDockSide.Bottom:
                    if (DockBottomRow.ActualHeight > 10) _lanesPanelSize = new GridLength(DockBottomRow.ActualHeight);
                    break;
            }
        }

        private void SetLanesDock(LanesDockSide side)
        {
            if (LanesPanel == null) return;
            CaptureLanesPanelSize();
            _lanesDock = side;
            ApplyLanesDock();
            LanesDockLeftButton.FontWeight = side == LanesDockSide.Left ? FontWeights.Bold : FontWeights.Normal;
            LanesDockRightButton.FontWeight = side == LanesDockSide.Right ? FontWeights.Bold : FontWeights.Normal;
            LanesDockTopButton.FontWeight = side == LanesDockSide.Top ? FontWeights.Bold : FontWeights.Normal;
            LanesDockBottomButton.FontWeight = side == LanesDockSide.Bottom ? FontWeights.Bold : FontWeights.Normal;
        }

        private void ApplyLanesDock()
        {
            if (LanesPanel == null || LanesSplitter == null) return;
            bool open = LanesPanel.Visibility == Visibility.Visible;
            var zero = new GridLength(0);
            var auto = new GridLength(1, GridUnitType.Auto);
            var size = _lanesPanelSize;

            DockLeftCol.Width = zero; DockLeftSplitCol.Width = zero;
            DockRightCol.Width = zero; DockRightSplitCol.Width = zero;
            DockTopRow.Height = zero; DockTopSplitRow.Height = zero;
            DockBottomRow.Height = zero; DockBottomSplitRow.Height = zero;

            bool vertical = _lanesDock == LanesDockSide.Left || _lanesDock == LanesDockSide.Right;
            LanesSplitter.Width = vertical ? 4 : double.NaN;
            LanesSplitter.Height = vertical ? double.NaN : 4;
            LanesSplitter.HorizontalAlignment = vertical ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            LanesSplitter.VerticalAlignment = vertical ? VerticalAlignment.Stretch : VerticalAlignment.Center;
            LanesSplitter.Margin = vertical ? new Thickness(2, 10, 2, 0) : new Thickness(0, 6, 0, 6);

            switch (_lanesDock)
            {
                case LanesDockSide.Left:
                    Grid.SetRow(LanesPanel, 2); Grid.SetColumn(LanesPanel, 0);
                    Grid.SetRow(LanesSplitter, 2); Grid.SetColumn(LanesSplitter, 1);
                    if (open) { DockLeftCol.Width = size; DockLeftSplitCol.Width = auto; }
                    LanesPanel.Margin = new Thickness(0, 10, 0, 0);
                    break;
                case LanesDockSide.Right:
                    Grid.SetRow(LanesPanel, 2); Grid.SetColumn(LanesPanel, 4);
                    Grid.SetRow(LanesSplitter, 2); Grid.SetColumn(LanesSplitter, 3);
                    if (open) { DockRightCol.Width = size; DockRightSplitCol.Width = auto; }
                    LanesPanel.Margin = new Thickness(0, 10, 0, 0);
                    break;
                case LanesDockSide.Top:
                    Grid.SetRow(LanesPanel, 0); Grid.SetColumn(LanesPanel, 2);
                    Grid.SetRow(LanesSplitter, 1); Grid.SetColumn(LanesSplitter, 2);
                    if (open) { DockTopRow.Height = size; DockTopSplitRow.Height = auto; }
                    LanesPanel.Margin = new Thickness(0, 0, 0, 0);
                    break;
                case LanesDockSide.Bottom:
                    Grid.SetRow(LanesPanel, 4); Grid.SetColumn(LanesPanel, 2);
                    Grid.SetRow(LanesSplitter, 3); Grid.SetColumn(LanesSplitter, 2);
                    if (open) { DockBottomRow.Height = size; DockBottomSplitRow.Height = auto; }
                    LanesPanel.Margin = new Thickness(0, 10, 0, 0);
                    break;
            }
        }

    }
}
