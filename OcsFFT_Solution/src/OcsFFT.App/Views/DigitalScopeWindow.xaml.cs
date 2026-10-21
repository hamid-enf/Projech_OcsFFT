// =====================================================================
// ENF OcsFFT — App / Views / DigitalScopeWindow.xaml.cs
// ---------------------------------------------------------------------------
// R148 (his order: «هر چی دیگه تستی و شبیه‌سازی هست حذف کن، اینو عملی
// و واقعی کامل بکن»): the DIGITAL OUTPUT instrument is the board's
// HARDWARE PWM rack now. The simulated D0..D15 pattern generator is
// RETIRED from this window (Core's DigitalBusGenerator/OutputRack
// stay for the simulation backend; this window never touches them).
//
// THE RACK'S LAWS:
//   * The board INTRODUCES ITSELF: the timer groups and output rows
//     are built from the v2 descriptor (GET_INFO tag 0x42) of the
//     live board (ScopeTapHub.LiveBoard — the one-session law: this
//     window never opens its own device). A board without the PWM
//     capability bit (or no board at all) shows the ASSUMED
//     EWB-NANO-FULL V6 table with Apply LOCKED — designing and
//     previewing still work; nothing reaches a wire on an assumption.
//   * The HOST plans, the device obeys (the AWG pattern): one
//     frequency per TIMER (its outputs share PSC/ARR); each output
//     owns duty + polarity. PwmClockSolver solves the divider; the
//     wire carries integers only (SET_PWM 0x19).
//   * The readout under each output shows the BOARD'S ECHO (never
//     the request), and the preview renders EXACTLY those integers
//     at the timer clock — including the N-pin inversion and the
//     complementary pair's dead time (both edges of the pair lose
//     the DTG ticks, as on silicon). The scope's ADC channels close
//     the loop with a jumper wire.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Charting;

namespace Enf.OcsFFT.App.Views
{
    public partial class DigitalScopeWindow : Window
    {
        private readonly PerformanceProfile _profile;
        private readonly DispatcherTimer _statusTimer;
        private readonly DispatcherTimer _liveTimer = new DispatcherTimer(); // R150: ~12 Hz live-send throttle
        private bool _sliderSync;          // R150: slider <-> text-box two-way guard

        // the rack model — one group per TIMER (a shared frequency),
        // one row per output (own enable/duty/polarity)
        private sealed class PwmGroup
        {
            public int Timer;
            public TextBox FreqBox;
            public TextBlock PlanText;
            public TextBox DeadBox;           // pair groups only (else null)
            public PwmClockSolver.PwmClockPlan Plan;
            public readonly List<PwmRow> Rows = new List<PwmRow>();
            public bool HasPair;              // a (main+N) pair of one channel
        }

        private sealed class PwmRow
        {
            public PwmOutputInfo Info;
            public int OutputIndex;           // the descriptor's row number
            public PwmGroup Group;
            public CheckBox EnableBox;
            public TextBox DutyBox;
            public Slider DutySlider;         // R150 (his ask): the live duty fader
            public CheckBox LiveBox;          // R150: ticked = slider drives the pin
            public bool LivePending;          // R150: a throttled send is owed
            // R151: the pattern (variable-duty) row controls + state
            public ComboBox PatternKindBox;
            public TextBox PatternPointsBox;
            public TextBox PatternMinBox;
            public TextBox PatternMaxBox;
            public TextBox PatternParamBox;
            public Button PatternRunButton;
            public double[] PatternDuties;    // cached table (the preview + upload share it)
            public bool PatternRunning;       // the board's last echo said so
            public CheckBox InvertBox;
            public TextBlock Readout;
            public double DutyFraction;       // parsed (0..1) for the render
        }

        private readonly List<PwmGroup> _groups = new List<PwmGroup>();
        private readonly List<PwmRow> _rows = new List<PwmRow>();
        private bool _hardwareLive;           // a board answered + described PWM
        private bool _patternCapable;         // R151: caps bit7 — the flash speaks patterns
        private double _timerClockHz = 240000000.0;
        private bool _applyBusy;
        private double _previewSpanSeconds;   // the rendered window (markers)
        private bool _building;               // rack construction guard

        // R148: the ASSUMED board (design/preview only — Apply locked).
        // The EWB-STM32H743-NANO-FULL V6.0 plan-A table; a live board's
        // own descriptor always replaces it.
        private static List<PwmOutputInfo> AssumedBoard()
        {
            return new List<PwmOutputInfo>
            {
                new PwmOutputInfo { Timer = 1,  Channel = 1, PinCode = 0x08, Flags = 0x18 }, // PA8
                new PwmOutputInfo { Timer = 1,  Channel = 2, PinCode = 0x1E, Flags = 0x1A }, // PB14 N
                new PwmOutputInfo { Timer = 1,  Channel = 3, PinCode = 0x11, Flags = 0x1A }, // PB1 N
                new PwmOutputInfo { Timer = 12, Channel = 2, PinCode = 0x1F, Flags = 0x00 }, // PB15
                new PwmOutputInfo { Timer = 16, Channel = 1, PinCode = 0x18, Flags = 0x18 }, // PB8
                new PwmOutputInfo { Timer = 17, Channel = 1, PinCode = 0x19, Flags = 0x19 }, // PB9
                new PwmOutputInfo { Timer = 17, Channel = 1, PinCode = 0x17, Flags = 0x1B }, // PB7 N
                new PwmOutputInfo { Timer = 5,  Channel = 1, PinCode = 0x7A, Flags = 0x14 }  // PH10
            };
        }

        public DigitalScopeWindow(PerformanceProfile profile)
        {
            InitializeComponent();

            // R66: navigation toolbar over the lanes (the LA idiom).
            LaneZoomBar.Target = LaneChart;
            LaneChart.SetTimeAxisTitle("Time (s)");
            LaneChart.TimeMarkerMoved += delegate { UpdateMarkerReadout(); };

            // R69: the rack panel docks LEFT by default.
            SetLanesDock(LanesDockSide.Left);
            _profile = profile ?? PerformanceProfile.For(PerformanceTier.Balanced, HardwareCapabilities.Detect());

            _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _statusTimer.Tick += OnStatusTick;
            _statusTimer.Start();
            _liveTimer.Interval = TimeSpan.FromMilliseconds(80);
            _liveTimer.Tick += OnLiveTimerTick;

            Closed += OnWindowClosed;
            RefreshBoard();
            UpdateStatus();
        }

        // ==================================================================
        // The board: caps in, rack out
        // ==================================================================
        private void OnRefreshBoard(object sender, RoutedEventArgs e)
        {
            RefreshBoard();
        }

        private void RefreshBoard()
        {
            Enf.OcsFFT.Transport.EnfDevice board =
                Enf.OcsFFT.App.Services.ScopeTapHub.LiveBoard;
            DeviceCapabilities caps = board != null ? board.Capabilities : null;
            List<PwmOutputInfo> outputs;
            if (caps != null && caps.PwmOutputs.Count > 0 && (caps.HwCaps & 0x10u) != 0)
            {
                _hardwareLive = true;
                _patternCapable = (caps.HwCaps & 0x80u) != 0;
                _timerClockHz = caps.TimerClockHz;
                outputs = caps.PwmOutputs;
                BoardText.Text = "Board: " + caps.DeviceId + " · " + caps.Model
                    + " · fw " + caps.Firmware + " · caps 0x"
                    + caps.HwCaps.ToString("X", CultureInfo.InvariantCulture)
                    + " · " + outputs.Count + " PWM outputs (described by the board)";
                HintText.Text = "The rack below is the board's own descriptor. Outputs power up parked — Apply all runs the enabled ones.";
            }
            else
            {
                _hardwareLive = false;
                _patternCapable = false;
                _timerClockHz = 240000000.0;
                outputs = AssumedBoard();
                BoardText.Text = board == null
                    ? "Board: NO live board — showing the ASSUMED EWB-NANO-FULL V6 rack (Apply locked)."
                    : "Board: " + (caps != null && caps.DeviceId.Length > 0 ? caps.DeviceId : "the live board") + " describes no PWM outputs (a pre-R148 flash?) — showing the ASSUMED rack (Apply locked).";
                HintText.Text = "Design and preview freely; nothing reaches a wire until a board introduces ITSELF with a PWM descriptor (the caps law). Start a board run on the scope, then Refresh board.";
            }
            BuildRack(outputs);
            SeedReadoutsFromBoard(board);
            ApplyAllButton.IsEnabled = _hardwareLive && !_applyBusy;
            StopAllButton.IsEnabled = _hardwareLive && !_applyBusy;
            SolveAll();
            RenderPreview();
            UpdateStatus();
        }

        private void SeedReadoutsFromBoard(Enf.OcsFFT.Transport.EnfDevice board)
        {
            foreach (PwmRow row in _rows)
            {
                Enf.OcsFFT.Transport.EnfPwmEcho echo =
                    board != null && _hardwareLive ? board.PwmEchoed(row.OutputIndex) : null;
                row.Readout.Text = echo != null
                    ? DescribeEcho(echo, row)
                    : (_hardwareLive ? "parked (not set this session)" : "—");
            }
        }

        private string DescribeEcho(Enf.OcsFFT.Transport.EnfPwmEcho echo, PwmRow row)
        {
            if (!echo.Running) return "parked — the board holds PSC " + echo.Psc
                + " ARR " + echo.Arr + " CCR " + echo.Ccr;
            double f = PwmClockSolver.ActualFrequencyHz(_timerClockHz, echo.Psc, echo.Arr);
            double duty = PwmClockSolver.DutyForCcr(echo.Ccr, echo.Arr, row.Info.IsNegative);
            string text = "RUNNING — " + FormatHz(f)
                + " · duty " + (duty * 100.0).ToString("0.000", CultureInfo.InvariantCulture) + "%"
                + " · PSC " + echo.Psc + " ARR " + echo.Arr + " CCR " + echo.Ccr;
            if (echo.Dtg > 0)
            {
                text += " · dead "
                    + PwmClockSolver.NanosForDtg(echo.Dtg, _timerClockHz)
                        .ToString("0", CultureInfo.InvariantCulture) + " ns";
            }
            if (echo.Invert) text += " · active-low";
            return text;
        }

        // ==================================================================
        // The rack (built from the descriptor)
        // ==================================================================
        private void BuildRack(List<PwmOutputInfo> outputs)
        {
            _building = true;
            LanePanel.Children.Clear();
            _groups.Clear();
            _rows.Clear();

            // group by timer, keeping the descriptor's order
            var byTimer = new Dictionary<int, PwmGroup>();
            for (int i = 0; i < outputs.Count; i++)
            {
                PwmOutputInfo info = outputs[i];
                PwmGroup group;
                if (!byTimer.TryGetValue(info.Timer, out group))
                {
                    group = new PwmGroup { Timer = info.Timer };
                    byTimer[info.Timer] = group;
                    _groups.Add(group);
                }
                var row = new PwmRow { Info = info, OutputIndex = i, Group = group, DutyFraction = 0.5 };
                group.Rows.Add(row);
                _rows.Add(row);
            }
            foreach (PwmGroup group in _groups)
            {
                // a complementary PAIR = main + N of the same channel
                foreach (PwmRow a in group.Rows)
                {
                    foreach (PwmRow b in group.Rows)
                    {
                        if (a.Info.Channel == b.Info.Channel
                            && a.Info.IsNegative != b.Info.IsNegative
                            && a.Info.Complementary)
                        {
                            group.HasPair = true;
                        }
                    }
                }
                BuildGroupPanel(group);
            }
            _building = false;
        }

        private static string DefaultFrequency(int timer)
        {
            switch (timer)
            {
                case 1: return "20000";
                case 17: return "20000";
                case 16: return "10000";
                case 5: return "1000";
                default: return "1000";
            }
        }

        private void BuildGroupPanel(PwmGroup group)
        {
            var border = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x42)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(6)
            };
            var panel = new StackPanel();
            border.Child = panel;

            var header = new StackPanel { Orientation = Orientation.Horizontal };
            header.Children.Add(new TextBlock
            {
                Text = "TIM" + group.Timer.ToString(CultureInfo.InvariantCulture)
                    + (group.Rows[0].Info.Wide32 ? " (32-bit)" : ""),
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Width = 78
            });
            group.FreqBox = new TextBox { Width = 96, Text = DefaultFrequency(group.Timer) };
            group.FreqBox.TextChanged += OnRackEdited;
            group.FreqBox.ToolTip = "The timer's frequency — SHARED by every output of this group (one PSC/ARR). The solver picks the divider; the line below names what will actually play.";
            header.Children.Add(group.FreqBox);
            header.Children.Add(new TextBlock
            {
                Text = "Hz",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            });
            panel.Children.Add(header);

            group.PlanText = new TextBlock
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10.5,
                Margin = new Thickness(0, 3, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            panel.Children.Add(group.PlanText);

            if (group.HasPair)
            {
                var deadRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
                deadRow.Children.Add(new TextBlock
                {
                    Text = "Dead time:",
                    VerticalAlignment = VerticalAlignment.Center,
                    Width = 78
                });
                group.DeadBox = new TextBox { Width = 64, Text = "100" };
                group.DeadBox.TextChanged += OnRackEdited;
                group.DeadBox.ToolTip = "The complementary pair's dead time (the BDTR generator): both pins rest LOW this long around every switch — the shoot-through guard. 0.."
                    + PwmClockSolver.MaxDeadTimeNanos(_timerClockHz).ToString("0", CultureInfo.InvariantCulture)
                    + " ns at this timer clock; clamped at the generator's ceiling, named in the plan line.";
                deadRow.Children.Add(group.DeadBox);
                deadRow.Children.Add(new TextBlock
                {
                    Text = "ns (pair)",
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(6, 0, 0, 0)
                });
                panel.Children.Add(deadRow);
            }

            foreach (PwmRow row in group.Rows)
            {
                panel.Children.Add(BuildOutputRow(row));
            }
            LanePanel.Children.Add(border);
        }

        private StackPanel BuildOutputRow(PwmRow row)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            var line = new StackPanel { Orientation = Orientation.Horizontal };

            row.EnableBox = new CheckBox
            {
                IsChecked = row.OutputIndex == 0,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Enabled outputs RUN on Apply; unticked ones park at their idle level."
            };
            row.EnableBox.Checked += OnRackEdited;
            row.EnableBox.Unchecked += OnRackEdited;
            line.Children.Add(row.EnableBox);

            line.Children.Add(new TextBlock
            {
                Text = row.Info.ToString(),
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
                Width = 118,
                ToolTip = "Board flags: " + (row.Info.Advanced ? "advanced timer" : "general-purpose timer")
                    + (row.Info.Wide32 ? " · 32-bit counter" : " · 16-bit counter")
                    + (row.Info.PatternCapable ? " · DMA pattern" : " · PWM only (this timer has no DMA request in silicon)")
            });

            row.DutyBox = new TextBox { Width = 58, Text = "50" };
            row.DutyBox.TextChanged += OnRackEdited;
            row.DutyBox.ToolTip = "Duty cycle in percent of THIS pin's period (an N pin's high time is its own — the solver picks the matching CCR). 0..100.";
            line.Children.Add(row.DutyBox);
            line.Children.Add(new TextBlock
            {
                Text = "%",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 0, 0)
            });

            row.InvertBox = new CheckBox
            {
                Content = "Inv",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0),
                ToolTip = "Active-low output (the timer's polarity bit; the parked level flips with it)."
            };
            row.InvertBox.Checked += OnRackEdited;
            row.InvertBox.Unchecked += OnRackEdited;
            line.Children.Add(row.InvertBox);

            var apply = new Button
            {
                Content = "Apply",
                MinWidth = 52,
                Margin = new Thickness(10, 0, 0, 0),
                Tag = row,
                ToolTip = "Send THIS output now (its group's current frequency + this duty/polarity), or park it when unticked."
            };
            apply.Click += OnApplyOne;
            line.Children.Add(apply);
            panel.Children.Add(line);

            // R150 (his ask): the LIVE duty fader — a 0..100 slider and
            // its enable tick under the Apply line. Ticked, the slider
            // drives the pin's duty in real time (the frequency is
            // never touched); unticked, the slider is just a faster
            // way to set the box.
            var liveLine = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(28, 4, 0, 0)
            };
            row.LiveBox = new CheckBox
            {
                Content = "Live",
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Tick to drive THIS pin's duty from the slider in real time (needs a connected board; the frequency never moves). Unticking keeps the last duty on the pin."
            };
            row.LiveBox.Checked += delegate { OnLiveToggled(row, true); };
            row.LiveBox.Unchecked += delegate { OnLiveToggled(row, false); };
            liveLine.Children.Add(row.LiveBox);
            row.DutySlider = new Slider
            {
                Minimum = 0,
                Maximum = 100,
                Value = 50,
                Width = 170,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsMoveToPointEnabled = true,
                ToolTip = "Duty fader (percent). With Live ticked it drives the pin directly; fine-tune the last digits in the % box above."
            };
            row.DutySlider.ValueChanged += delegate { OnDutySliderChanged(row); };
            liveLine.Children.Add(row.DutySlider);
            liveLine.Children.Add(new TextBlock
            {
                Text = "%",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 0, 0)
            });
            panel.Children.Add(liveLine);

            // R151 (his order): the PATTERN line — a variable-duty
            // algorithm this pin loops by DMA (zero CPU on the board).
            // "Static duty" = the plain % above; any other shape feeds
            // the preview exactly what Run pattern would upload.
            var patLine = new WrapPanel { Margin = new Thickness(28, 4, 0, 0) };
            patLine.Children.Add(new TextBlock
            {
                Text = "Pattern:",
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Variable-duty pattern (the board loops the table by timer DMA — no CPU). The preview draws exactly what would upload."
            });
            row.PatternKindBox = new ComboBox
            {
                MinWidth = 92,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            row.PatternKindBox.Items.Add("Static duty");
            row.PatternKindBox.Items.Add("Sine");
            row.PatternKindBox.Items.Add("Triangle");
            row.PatternKindBox.Items.Add("Saw up");
            row.PatternKindBox.Items.Add("Saw down");
            row.PatternKindBox.Items.Add("Pulse train");
            row.PatternKindBox.Items.Add("Breathe");
            row.PatternKindBox.Items.Add("Stairs");
            row.PatternKindBox.SelectedIndex = 0;
            bool patternPin = row.Info.PatternCapable;
            row.PatternKindBox.ToolTip = patternPin
                ? "The modulation shape (one table loop = Points PWM periods)."
                : "This pin's timer has no DMA request in silicon (TIM12) — patterns are unavailable here; its IRQ pattern engine is a later phase.";
            row.PatternKindBox.SelectionChanged += delegate { OnPatternEdited(row); };
            patLine.Children.Add(row.PatternKindBox);
            row.PatternPointsBox = PatternField(row, "64", "Table points (1..1024 PWM periods per loop).");
            row.PatternMinBox = PatternField(row, "0", "The pattern's lowest duty in % (this pin's own high time).");
            row.PatternMaxBox = PatternField(row, "100", "The pattern's highest duty in %.");
            row.PatternParamBox = PatternField(row, "4", "Shape number: Pulse train = pulses per loop · Stairs = step count · ignored by the other shapes.");
            patLine.Children.Add(new TextBlock { Text = "pts", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 2, 0) });
            patLine.Children.Add(row.PatternPointsBox);
            patLine.Children.Add(new TextBlock { Text = "min%", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 2, 0) });
            patLine.Children.Add(row.PatternMinBox);
            patLine.Children.Add(new TextBlock { Text = "max%", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 2, 0) });
            patLine.Children.Add(row.PatternMaxBox);
            patLine.Children.Add(new TextBlock { Text = "n", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 2, 0) });
            patLine.Children.Add(row.PatternParamBox);
            row.PatternRunButton = new Button
            {
                Content = "Run pattern",
                MinWidth = 74,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = patternPin
                    ? "Upload the table and loop it on this pin (needs a pattern-speaking board + the row's enable tick). Press again (Stop) to park."
                    : "Unavailable on this timer (no DMA request in silicon)."
            };
            row.PatternRunButton.Click += delegate { OnPatternButton(row); };
            patLine.Children.Add(row.PatternRunButton);
            foreach (UIElement el in patLine.Children) el.IsEnabled = patternPin;
            panel.Children.Add(patLine);

            row.Readout = new TextBlock
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10.5,
                Margin = new Thickness(28, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                Text = "—"
            };
            panel.Children.Add(row.Readout);
            return panel;
        }

        // ==================================================================
        // Solve + preview
        // ==================================================================
        private void OnRackEdited(object sender, RoutedEventArgs e)
        {
            if (_building) return;
            SolveAll();
            SyncSlidersFromBoxes();
            RenderPreview();
        }

        // R150: typed duties raise their fader thumbs (the slider is a
        // view of the box, never a second truth).
        private void SyncSlidersFromBoxes()
        {
            if (_sliderSync) return;
            _sliderSync = true;
            foreach (PwmRow row in _rows)
            {
                double dutyPct;
                if (row.DutySlider != null && row.DutyBox != null
                    && double.TryParse((row.DutyBox.Text ?? "").Trim(),
                        NumberStyles.Float, CultureInfo.InvariantCulture, out dutyPct)
                    && dutyPct >= 0 && dutyPct <= 100)
                {
                    row.DutySlider.Value = dutyPct;
                }
            }
            _sliderSync = false;
        }


        private TextBox PatternField(PwmRow row, string text, string tip)
        {
            var box = new TextBox
            {
                Width = 42,
                Text = text,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = tip
            };
            box.TextChanged += delegate { OnPatternEdited(row); };
            return box;
        }

        // R151: the pattern row's fields, read honestly (one reader for
        // the preview cache and the wire). Returns false + the reason
        // the row is on static duty right now.
        private bool TryReadPattern(PwmRow row, out PwmPatternKind kind,
            out int points, out double minDuty, out double maxDuty,
            out int param, out string problem)
        {
            kind = PwmPatternKind.Sine;
            points = 0; minDuty = 0; maxDuty = 0; param = 1; problem = null;
            int sel = row.PatternKindBox != null ? row.PatternKindBox.SelectedIndex : 0;
            if (sel <= 0) { problem = "static duty selected"; return false; }
            kind = (PwmPatternKind)(sel - 1);
            double mn, mx;
            int pts, par;
            if (!int.TryParse((row.PatternPointsBox.Text ?? "").Trim(),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out pts)
                || pts < 1 || pts > PwmPatterns.MaxPoints)
            {
                problem = "points must be 1.." + PwmPatterns.MaxPoints;
                return false;
            }
            if (!double.TryParse((row.PatternMinBox.Text ?? "").Trim(),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out mn)
                || !(mn >= 0 && mn <= 100))
            {
                problem = "min% must be 0..100";
                return false;
            }
            if (!double.TryParse((row.PatternMaxBox.Text ?? "").Trim(),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out mx)
                || !(mx >= 0 && mx <= 100) || mx < mn)
            {
                problem = "max% must be min%..100";
                return false;
            }
            if (!int.TryParse((row.PatternParamBox.Text ?? "").Trim(),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out par)
                || par < 1) par = 1;
            points = pts; minDuty = mn / 100.0; maxDuty = mx / 100.0; param = par;
            return true;
        }

        private void OnPatternEdited(PwmRow row)
        {
            if (_building) return;
            RefreshPatternCache(row);
            RenderPreview();
        }

        private void RefreshPatternCache(PwmRow row)
        {
            PwmPatternKind kind; int points, param; double mn, mx; string problem;
            row.PatternDuties = TryReadPattern(row, out kind, out points, out mn, out mx, out param, out problem)
                ? PwmPatterns.Generate(kind, points, mn, mx, param)
                : null;
        }

        private void OnPatternButton(PwmRow row)
        {
            if (row.PatternRunning)
            {
                StopPattern(row);
                return;
            }
            if (!row.Info.PatternCapable)
            {
                HintText.Text = row.Info + ": this timer has no DMA pattern path (TIM12) — static/live duty only.";
                return;
            }
            if (!_hardwareLive || !_patternCapable)
            {
                HintText.Text = "Pattern needs a live board whose firmware speaks it (caps bit 7 — connect one, or reflash R151+).";
                return;
            }
            if (row.EnableBox.IsChecked != true)
            {
                HintText.Text = "Tick the row's enable first — a pattern drives the pin like Apply does.";
                return;
            }
            PwmPatternKind kind; int points, param; double mn, mx; string problem;
            if (!TryReadPattern(row, out kind, out points, out mn, out mx, out param, out problem))
            {
                HintText.Text = "⚠ " + row.Info + " pattern: " + problem + " — nothing was sent.";
                return;
            }
            SolveAll();
            PwmClockSolver.PwmClockPlan plan = row.Group.Plan;
            if (plan == null || plan.Refused)
            {
                HintText.Text = "⚠ TIM" + row.Group.Timer + " has no solvable plan — a pattern needs its group's frequency first.";
                return;
            }
            double[] duties = PwmPatterns.Generate(kind, points, mn, mx, param);
            row.PatternDuties = duties;
            uint[] table = PwmPatterns.CcrTable(duties, plan.Arr, row.Info.IsNegative);
            var request = new Enf.OcsFFT.Transport.EnfPwmPatternRequest
            {
                Output = row.OutputIndex,
                Psc = plan.Psc,
                Arr = plan.Arr,
                Points = points,
                Dtg = GroupDtg(row.Group),
                Invert = row.InvertBox.IsChecked == true ? 1 : 0
            };
            Enf.OcsFFT.Transport.EnfDevice board =
                Enf.OcsFFT.App.Services.ScopeTapHub.LiveBoard;
            if (board == null || _applyBusy) return;
            _applyBusy = true;
            SetWireButtons(false);
            Enf.OcsFFT.Transport.EnfDevice captured = board;
            PwmRow theRow = row;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                Enf.OcsFFT.Transport.EnfPwmPatternEcho echo = null;
                string failure = null;
                try { echo = captured.SetPwmPattern(request, table); }
                catch (Exception ex) { failure = ex.Message; }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _applyBusy = false;
                    SetWireButtons(true);
                    if (echo != null)
                    {
                        MarkPatternRunning(theRow);
                        double f = PwmClockSolver.ActualFrequencyHz(_timerClockHz, echo.Psc, echo.Arr);
                        theRow.Readout.Text = "PATTERN — " + PatternKindName(theRow)
                            + " · " + echo.Points + " pts looping at " + FormatHz(f)
                            + " carrier · sum 0x" + echo.Sum.ToString("X8", CultureInfo.InvariantCulture);
                        HintText.Text = "Pattern running on " + theRow.Info + " — the echo verified the table (counts + content sum).";
                    }
                    else
                    {
                        HintText.Text = "⚠ pattern REFUSED — " + failure;
                    }
                    RenderPreview();
                }));
            });
        }

        private void StopPattern(PwmRow row)
        {
            Enf.OcsFFT.Transport.EnfDevice board =
                Enf.OcsFFT.App.Services.ScopeTapHub.LiveBoard;
            if (board == null || _applyBusy || !_hardwareLive) return;
            _applyBusy = true;
            SetWireButtons(false);
            Enf.OcsFFT.Transport.EnfDevice captured = board;
            PwmRow theRow = row;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string failure = null;
                try { captured.SetPwmPatternStop(theRow.OutputIndex); }
                catch (Exception ex) { failure = ex.Message; }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _applyBusy = false;
                    SetWireButtons(true);
                    if (failure == null)
                    {
                        theRow.PatternRunning = false;
                        theRow.PatternRunButton.Content = "Run pattern";
                        theRow.Readout.Text = "parked (pattern stopped)";
                    }
                    else
                    {
                        HintText.Text = "⚠ pattern stop failed — " + failure;
                    }
                }));
            });
        }

        private string PatternKindName(PwmRow row)
        {
            int sel = row.PatternKindBox != null ? row.PatternKindBox.SelectedIndex : 0;
            var item = sel >= 0 && row.PatternKindBox.Items.Count > sel
                ? row.PatternKindBox.Items[sel] : null;
            return item != null ? item.ToString() : "pattern";
        }

        // the host mirror of the board's owner law: a running pattern
        // claims its timer's one DMA path; a static/live Apply takes
        // the channel back (the board does the real halting — these
        // marks keep the BUTTONS honest between echoes).
        private void MarkPatternRunning(PwmRow running)
        {
            foreach (PwmRow other in _rows)
            {
                if (other.Info.Timer == running.Info.Timer)
                {
                    bool on = other == running;
                    other.PatternRunning = on;
                    if (other.PatternRunButton != null)
                    {
                        other.PatternRunButton.Content = on ? "Stop" : "Run pattern";
                    }
                }
            }
        }

        private void MarkPatternHalted(PwmRow taken)
        {
            foreach (PwmRow other in _rows)
            {
                if (other.PatternRunning
                    && other.Info.Timer == taken.Info.Timer
                    && other.Info.Channel == taken.Info.Channel)
                {
                    other.PatternRunning = false;
                    if (other.PatternRunButton != null)
                    {
                        other.PatternRunButton.Content = "Run pattern";
                    }
                }
            }
        }

        private void OnPeriodsChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LanePanel == null || _groups.Count == 0) return; // XAML early-fire
            RenderPreview();
        }

        private void SolveAll()
        {
            foreach (PwmGroup group in _groups)
            {
                double freq;
                bool wide = group.Rows[0].Info.Wide32;
                if (!double.TryParse((group.FreqBox.Text ?? "").Trim(),
                        NumberStyles.Float, CultureInfo.InvariantCulture, out freq)
                    || !(freq > 0))
                {
                    group.Plan = null;
                    group.PlanText.Text = "⚠ the frequency is not a positive number";
                    continue;
                }
                group.Plan = PwmClockSolver.Solve(_timerClockHz, freq, wide);
                group.PlanText.Text = group.Plan.Refused
                    ? "⚠ refused — " + group.Plan.Refusal
                    : "→ " + FormatHz(group.Plan.Fout)
                      + (group.Plan.Exact ? " EXACT"
                         : " (" + group.Plan.ErrorPpm.ToString("+0.0;-0.0", CultureInfo.InvariantCulture) + " ppm)")
                      + " · PSC " + group.Plan.Psc + " ARR " + group.Plan.Arr
                      + " · " + GroupDeadNote(group);
            }
            foreach (PwmRow row in _rows)
            {
                double dutyPct;
                if (double.TryParse((row.DutyBox.Text ?? "").Trim(),
                        NumberStyles.Float, CultureInfo.InvariantCulture, out dutyPct))
                {
                    row.DutyFraction = Math.Max(0.0, Math.Min(100.0, dutyPct)) / 100.0;
                }
            }
        }

        private string GroupDeadNote(PwmGroup group)
        {
            if (group.DeadBox == null) return "no pair";
            double ns;
            if (!double.TryParse((group.DeadBox.Text ?? "").Trim(),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out ns) || !(ns >= 0))
            {
                return "⚠ dead time unread";
            }
            int dtg = PwmClockSolver.DtgForNanos(ns, _timerClockHz);
            double actual = PwmClockSolver.NanosForDtg(dtg, _timerClockHz);
            return "dead " + actual.ToString("0", CultureInfo.InvariantCulture)
                + " ns (DTG " + dtg.ToString(CultureInfo.InvariantCulture) + ")";
        }

        private int GroupDtg(PwmGroup group)
        {
            if (group.DeadBox == null) return 0;
            double ns;
            if (!double.TryParse((group.DeadBox.Text ?? "").Trim(),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out ns) || !(ns >= 0))
            {
                return 0;
            }
            return PwmClockSolver.DtgForNanos(ns, _timerClockHz);
        }

        private int PreviewPeriods()
        {
            switch (PeriodsCombo != null ? PeriodsCombo.SelectedIndex : 1)
            {
                case 0: return 1;
                case 2: return 4;
                case 3: return 8;
                case 4: return 16;
                default: return 2;
            }
        }

        private void RenderPreview()
        {
            const int N = 4096;
            // the anchor: the LONGEST period among solvable groups
            double anchorTicks = 0;
            foreach (PwmGroup group in _groups)
            {
                if (group.Plan != null && !group.Plan.Refused)
                {
                    anchorTicks = Math.Max(anchorTicks, (double)group.Plan.Divider);
                }
            }
            if (anchorTicks <= 0)
            {
                LaneChart.ClearAll();
                _previewSpanSeconds = 0;
                return;
            }
            double windowTicks = anchorTicks * PreviewPeriods();
            _previewSpanSeconds = windowTicks / _timerClockHz;
            double rateHz = N / _previewSpanSeconds;

            // lanes: the outputs take lanes 0..count-1; the rest dim out
            var visible = new bool[16];
            for (int i = 0; i < _rows.Count && i < 16; i++) visible[i] = true;
            LaneChart.SetVisibleLanes(visible);
            foreach (PwmRow row in _rows)
            {
                LaneChart.SetLaneName(row.OutputIndex, row.Info.PinName);
                LaneChart.SetLaneBadge(row.OutputIndex,
                    "TIM" + row.Info.Timer + " CH" + row.Info.Channel
                    + (row.Info.IsNegative ? "N" : ""));
            }

            var words = new uint[N];
            for (int s = 0; s < N; s++)
            {
                double tTicks = windowTicks * s / N;
                uint word = 0;
                foreach (PwmRow row in _rows)
                {
                    if (PreviewLevel(row, tTicks)) word |= 1u << row.OutputIndex;
                }
                words[s] = word;
            }

            double? markA = LaneChart.TimeMarkerPosition(0);
            double? markB = LaneChart.TimeMarkerPosition(1);
            double viewLo, viewHi;
            bool hadView = LaneChart.TryGetViewWindow(out viewLo, out viewHi)
                && viewHi > viewLo;
            LaneChart.ShowCapture(words, rateHz);
            LaneChart.SetLaneRailLevels(words[N - 1]);
            // R148 (the view is the user's): an edit re-renders but never
            // steals a zoom that still intersects the new span; a view
            // stranded wholly outside it refits — BOTH pushes SILENT
            // (the R239 law: the programmatic push never announces).
            if (hadView && viewHi > 0 && viewLo < _previewSpanSeconds)
            {
                LaneChart.SetViewWindow(Math.Max(0.0, viewLo),
                    Math.Min(_previewSpanSeconds, viewHi), false);
            }
            else
            {
                LaneChart.SetViewWindow(0.0, _previewSpanSeconds, false);
            }
            if (MarkerCheck != null && MarkerCheck.IsChecked == true)
            {
                if (markA != null) LaneChart.AddTimeMarker(0, Math.Min(markA.Value, _previewSpanSeconds));
                if (markB != null) LaneChart.AddTimeMarker(1, Math.Min(markB.Value, _previewSpanSeconds));
            }
            UpdateMarkerReadout();
        }

        /// <summary>The level one pin shows at tTicks — the design's
        /// integers, exactly: an enabled output plays its group's
        /// plan; the N pin's high window rides the complement (and the
        /// pair's dead time shaves BOTH rising edges); a disabled
        /// output rests at its idle level (flipping with Invert).</summary>
        private bool PreviewLevel(PwmRow row, double tTicks)
        {
            bool invert = row.InvertBox != null && row.InvertBox.IsChecked == true;
            bool enabled = row.EnableBox != null && row.EnableBox.IsChecked == true;
            PwmClockSolver.PwmClockPlan plan = row.Group.Plan;
            if (!enabled || plan == null || plan.Refused)
            {
                return invert;   // parked: the idle level (polarity-aware)
            }
            double periodTicks = plan.Divider;
            double k = plan.Psc + 1.0;
            double dutyHere = row.DutyFraction;
            if (row.PatternDuties != null && row.PatternDuties.Length > 0 && periodTicks > 0)
            {
                // R151: the pattern's period index at this tick (the
                // table loops, exactly like the board's DMA)
                long pIdx = (long)Math.Floor(tTicks / periodTicks);
                int at = (int)(pIdx % row.PatternDuties.Length);
                if (at < 0) at += row.PatternDuties.Length;
                dutyHere = row.PatternDuties[at];
            }
            long ccr = PwmClockSolver.CcrForDuty(dutyHere, plan.Arr, row.Info.IsNegative);
            double dtg = row.Group.HasPair
                ? PwmClockSolver.TicksForDtg(GroupDtg(row.Group)) : 0.0;
            double phase = tTicks % periodTicks;
            bool level;
            if (!row.Info.IsNegative)
            {
                // silicon: the main rises dtg after the reference, falls AT it
                level = phase >= dtg && phase < ccr * k;
            }
            else
            {
                // silicon: the N rises dtg after the reference FALLS
                level = phase >= ccr * k + dtg;
            }
            return invert ? !level : level;
        }

        // ==================================================================
        // Apply (the wire) — the AWG idiom: UI plans, a worker sends,
        // the echo renders the verdict
        // ==================================================================
        private sealed class PwmAction
        {
            public PwmRow Row;
            public Enf.OcsFFT.Transport.EnfPwmRequest Run;   // null = stop
        }

        private bool TryCollectActions(PwmRow only, out List<PwmAction> actions)
        {
            actions = new List<PwmAction>();
            foreach (PwmRow row in _rows)
            {
                if (only != null && row != only) continue;
                bool enabled = row.EnableBox.IsChecked == true;
                if (!enabled)
                {
                    actions.Add(new PwmAction { Row = row, Run = null });
                    continue;
                }
                PwmClockSolver.PwmClockPlan plan = row.Group.Plan;
                if (plan == null || plan.Refused)
                {
                    HintText.Text = "⚠ TIM" + row.Group.Timer + " has no solvable plan ("
                        + (plan != null ? plan.Refusal : "unreadable frequency")
                        + ") — nothing was sent.";
                    return false;
                }
                double dutyPct;
                if (!double.TryParse((row.DutyBox.Text ?? "").Trim(),
                        NumberStyles.Float, CultureInfo.InvariantCulture, out dutyPct)
                    || !(dutyPct >= 0 && dutyPct <= 100))
                {
                    HintText.Text = "⚠ " + row.Info + ": the duty must be 0..100 % — nothing was sent.";
                    return false;
                }
                actions.Add(new PwmAction
                {
                    Row = row,
                    Run = new Enf.OcsFFT.Transport.EnfPwmRequest
                    {
                        Output = row.OutputIndex,
                        Psc = plan.Psc,
                        Arr = plan.Arr,
                        Ccr = PwmClockSolver.CcrForDuty(dutyPct / 100.0, plan.Arr, row.Info.IsNegative),
                        Dtg = GroupDtg(row.Group),
                        Invert = row.InvertBox.IsChecked == true ? 1 : 0
                    }
                });
            }
            return true;
        }

        private void OnApplyAll(object sender, RoutedEventArgs e)
        {
            List<PwmAction> actions;
            if (TryCollectActions(null, out actions)) SendActions(actions);
        }

        private void OnApplyOne(object sender, RoutedEventArgs e)
        {
            var row = (sender as Button) != null ? (sender as Button).Tag as PwmRow : null;
            if (row == null) return;
            if (!_hardwareLive)
            {
                HintText.Text = "Apply is locked — no board has described itself yet (the caps law).";
                return;
            }
            SolveAll();
            List<PwmAction> actions;
            if (TryCollectActions(row, out actions)) SendActions(actions);
        }

        // ==================================================================
        // R150: the live duty fader engine. The slider writes the %
        // box (one source of truth — SolveAll/preview follow through
        // the usual edit path) and owes a WIRE send, throttled to
        // ~12 Hz with trailing-edge delivery: a fast drag sends the
        // latest value, never a queue of stale ones. Frequency is
        // NEVER touched here — the send reuses the group's current
        // PSC/ARR plan and only the CCR moves. The echo readout
        // still renders the board's verdict.
        // ==================================================================
        private void OnDutySliderChanged(PwmRow row)
        {
            if (_building || _sliderSync || row.DutyBox == null) return;
            _sliderSync = true;
            row.DutyBox.Text = row.DutySlider.Value.ToString("0.###", CultureInfo.InvariantCulture);
            _sliderSync = false;
            if (row.LiveBox.IsChecked == true) ScheduleLiveSend(row);
        }

        private void OnLiveToggled(PwmRow row, bool on)
        {
            if (_building) return;
            if (on && !_hardwareLive)
            {
                row.LiveBox.IsChecked = false;
                HintText.Text = "Live needs a connected board first (Refresh board) — nothing was sent.";
                return;
            }
            if (on)
            {
                // a (main + N) pair shares ONE compare register — two
                // faders on it would fight; the latest tick wins the pair
                foreach (PwmRow other in _rows)
                {
                    if (other != row
                        && other.Info.Timer == row.Info.Timer
                        && other.Info.Channel == row.Info.Channel
                        && other.LiveBox.IsChecked == true)
                    {
                        other.LiveBox.IsChecked = false;
                    }
                }
                ScheduleLiveSend(row);   // the pin matches the slider NOW
            }
            else row.LivePending = false;    // the pin keeps its last duty
        }

        private void ScheduleLiveSend(PwmRow row)
        {
            row.LivePending = true;
            if (!_liveTimer.IsEnabled) _liveTimer.Start();
        }

        private void OnLiveTimerTick(object sender, EventArgs e)
        {
            if (_applyBusy) return;   // an Apply is on the wire — next tick
            var actions = new List<PwmAction>();
            foreach (PwmRow row in _rows)
            {
                if (!row.LivePending) continue;
                row.LivePending = false;
                if (row.LiveBox.IsChecked != true || row.EnableBox.IsChecked != true) continue;
                List<PwmAction> one;
                if (TryCollectActions(row, out one)) actions.AddRange(one);
            }
            if (actions.Count == 0) { _liveTimer.Stop(); return; }
            Enf.OcsFFT.Transport.EnfDevice board =
                Enf.OcsFFT.App.Services.ScopeTapHub.LiveBoard;
            if (!_hardwareLive || board == null) { _liveTimer.Stop(); return; }
            _applyBusy = true;
            Enf.OcsFFT.Transport.EnfDevice captured = board;
            List<PwmAction> work = actions;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                var echoes = new Dictionary<int, Enf.OcsFFT.Transport.EnfPwmEcho>();
                string failure = null;
                try
                {
                    foreach (PwmAction action in work)
                    {
                        echoes[action.Row.OutputIndex] = captured.SetPwm(action.Run);
                    }
                }
                catch (Exception ex)
                {
                    failure = ex.Message;
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _applyBusy = false;
                    foreach (PwmRow row in _rows)
                    {
                        Enf.OcsFFT.Transport.EnfPwmEcho echo;
                        if (echoes.TryGetValue(row.OutputIndex, out echo))
                        {
                            row.Readout.Text = DescribeEcho(echo, row);
                            MarkPatternHalted(row);   // R151 owner law (live takes the channel)
                        }
                    }
                    if (failure != null) HintText.Text = "⚠ Live send failed — " + failure;
                }));
            });
        }

        private void OnStopAll(object sender, RoutedEventArgs e)
        {
            var actions = new List<PwmAction>();
            foreach (PwmRow row in _rows)
            {
                actions.Add(new PwmAction { Row = row, Run = null });
            }
            SendActions(actions);
        }

        private void SendActions(List<PwmAction> actions)
        {
            Enf.OcsFFT.Transport.EnfDevice board =
                Enf.OcsFFT.App.Services.ScopeTapHub.LiveBoard;
            if (!_hardwareLive || board == null)
            {
                HintText.Text = "Apply is locked — no live board with a PWM descriptor (start a board run on the scope, then Refresh board).";
                return;
            }
            if (_applyBusy) return;
            _applyBusy = true;
            SetWireButtons(false);
            Enf.OcsFFT.Transport.EnfDevice captured = board;
            List<PwmAction> work = actions;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                var echoes = new Dictionary<int, Enf.OcsFFT.Transport.EnfPwmEcho>();
                string failure = null;
                try
                {
                    foreach (PwmAction action in work)
                    {
                        Enf.OcsFFT.Transport.EnfPwmEcho echo = action.Run != null
                            ? captured.SetPwm(action.Run)
                            : captured.SetPwmStop(action.Row.OutputIndex);
                        echoes[action.Row.OutputIndex] = echo;
                    }
                }
                catch (Exception ex)
                {
                    failure = ex.Message;
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _applyBusy = false;
                    SetWireButtons(true);
                    foreach (PwmRow row in _rows)
                    {
                        Enf.OcsFFT.Transport.EnfPwmEcho echo;
                        if (echoes.TryGetValue(row.OutputIndex, out echo))
                        {
                            row.Readout.Text = DescribeEcho(echo, row);
                            MarkPatternHalted(row);   // R151 owner law
                        }
                    }
                    HintText.Text = failure == null
                        ? "Applied — the readouts show the board's own echoes."
                        : "⚠ REFUSED — " + failure
                          + (failure.IndexOf("bad command", StringComparison.OrdinalIgnoreCase) >= 0
                             ? " → the flash predates R148 (reflash the board)." : "")
                          + " Outputs already sent keep their PREVIOUS program; the readouts name what the board last confirmed.";
                    RenderPreview();
                    UpdateStatus();
                }));
            });
        }

        private void SetWireButtons(bool enabled)
        {
            ApplyAllButton.IsEnabled = enabled && _hardwareLive;
            StopAllButton.IsEnabled = enabled && _hardwareLive;
        }

        // ==================================================================
        // Markers (the Logic Analyzer's idiom)
        // ==================================================================
        private void OnMarkersChanged(object sender, RoutedEventArgs e)
        {
            if (LaneChart == null || MarkerCheck == null) return;
            if (MarkerCheck.IsChecked == true)
            {
                if (LaneChart.TimeMarkerPosition(0) == null
                    || LaneChart.TimeMarkerPosition(1) == null)
                {
                    // D-5 law: markers are born INSIDE the visible window
                    double va, vb, a, b;
                    if (LaneChart.TryGetViewWindow(out va, out vb) && vb > va)
                    {
                        a = va + (vb - va) * 0.3;
                        b = va + (vb - va) * 0.7;
                    }
                    else
                    {
                        a = _previewSpanSeconds / 4.0;
                        b = _previewSpanSeconds * 3.0 / 4.0;
                    }
                    LaneChart.AddTimeMarker(0, a);
                    LaneChart.AddTimeMarker(1, b);
                }
            }
            else
            {
                LaneChart.RemoveTimeMarkers();
            }
            UpdateMarkerReadout();
        }

        private void UpdateMarkerReadout()
        {
            if (MarkerText == null || LaneChart == null) return;
            double? ta = LaneChart.TimeMarkerPosition(0);
            double? tb = LaneChart.TimeMarkerPosition(1);
            if (ta == null || tb == null)
            {
                MarkerText.Text = "A @ — · B @ — · Δt = — · 1/Δt = —";
                return;
            }
            double delta = Math.Abs(tb.Value - ta.Value);
            MarkerText.Text = "A @ " + FormatSeconds(ta.Value)
                + " · B @ " + FormatSeconds(tb.Value)
                + " · Δt = " + FormatSeconds(delta)
                + " · 1/Δt = " + (delta > 0 ? FormatHz(1.0 / delta) : "—");
        }

        // ==================================================================
        // Status
        // ==================================================================
        private void OnStatusTick(object sender, EventArgs e)
        {
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            if (StatusText == null) return;
            int running = 0;
            Enf.OcsFFT.Transport.EnfDevice board =
                Enf.OcsFFT.App.Services.ScopeTapHub.LiveBoard;
            if (board != null && _hardwareLive)
            {
                foreach (PwmRow row in _rows)
                {
                    Enf.OcsFFT.Transport.EnfPwmEcho echo = board.PwmEchoed(row.OutputIndex);
                    if (echo != null && echo.Running) running++;
                }
            }
            string view = "";
            double viewMin, viewMax;
            if (LaneChart != null && LaneChart.TryGetViewWindow(out viewMin, out viewMax) && viewMax > viewMin)
            {
                view = "  |  view " + FormatSeconds(viewMax - viewMin);
            }
            StatusText.Text = (_hardwareLive
                    ? "HARDWARE LIVE — " + running + " of " + _rows.Count + " outputs running"
                    : "ASSUMED rack — design/preview only")
                + "  |  preview " + FormatSeconds(LaneChart.LatestSeconds > 0
                    ? LaneChart.LatestSeconds : _previewSpanSeconds)
                + " at " + FormatHz(_timerClockHz) + " timer clock"
                + view;
            Workbench.Current.SetBusy(WorkbenchInstruments.DigitalScope,
                running > 0, running > 0 ? "driving PWM" : null);
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            _statusTimer.Stop();
            Workbench.Current.SetBusy(WorkbenchInstruments.DigitalScope, false, null);
        }

        // ==================================================================
        // Helpers
        // ==================================================================
        private static string FormatSeconds(double seconds)
        {
            if (seconds >= 1.0) return seconds.ToString("0.###", CultureInfo.InvariantCulture) + " s";
            if (seconds >= 1e-3) return (seconds * 1e3).ToString("0.##", CultureInfo.InvariantCulture) + " ms";
            if (seconds >= 1e-6) return (seconds * 1e6).ToString("0.#", CultureInfo.InvariantCulture) + " µs";
            return (seconds * 1e9).ToString("0", CultureInfo.InvariantCulture) + " ns";
        }

        private static string FormatHz(double hz)
        {
            if (!(hz > 0)) return "0 Hz";
            if (hz >= 1e6) return (hz / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " kHz";
            if (hz >= 1.0) return hz.ToString("0.###", CultureInfo.InvariantCulture) + " Hz";
            return (hz * 1e3).ToString("0.##", CultureInfo.InvariantCulture) + " mHz";
        }

        // ------------------------------------------------------------------
        // R69: the rack panel dock system (unchanged from the pattern
        // window — the layout law outlives the instrument change).
        // ------------------------------------------------------------------
        private enum LanesDockSide { Left, Right, Top, Bottom }

        private LanesDockSide _lanesDock = LanesDockSide.Left;
        private GridLength _lanesPanelSize = new GridLength(340);

        private void OnToggleLanesPanel(object sender, RoutedEventArgs e)
        {
            if (LanesPanel == null) return;   // during InitializeComponent
            bool open = LanesPanel.Visibility != Visibility.Visible;
            LanesPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            LanesSplitter.Visibility = LanesPanel.Visibility;
            ApplyLanesDock();
            LanesPanelToggle.Content = open ? "✕ Rack" : "☰ Rack";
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
