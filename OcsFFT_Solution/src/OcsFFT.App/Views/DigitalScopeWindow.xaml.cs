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
//     app session's board (BoardSession — R152: THE CONNECTION IS
//     THE APP'S, and this window opens it itself; the oscilloscope
//     is NOT a gatekeeper — outputs are their own instrument).
//     A board without the PWM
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
            public TextBlock PatternParamLabel;   // R152: names itself per shape (Cycles/Pulses/Steps/Seed/Idle bits...)
            public TextBox PatternFormulaBox;     // R152: the custom f(x) text (Formula kind)
            public TextBox PatternUartBox;        // R152: the text to serialise (UART kind)
            public StackPanel PatternTextHost;    // R152: hosts the two pattern text boxes (one shows at a time)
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
        private bool _connecting;       // R152: a BoardSession open is in flight
        private bool _windowClosed;
        private Enf.OcsFFT.Transport.EnfDevice _displayedBoard;
        private string _displayedPort;

        // R152: the pattern combo's layout — indices 1..11 are the
        // built-in shapes ((PwmPatternKind)(sel-1)); then the two
        // text-driven kinds.
        private const int PatternSelFormula = 12;
        private const int PatternSelUart = 13;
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
            var app = Application.Current as App;
            if (app != null && app.Config != null && app.Config.EnfBoard != null)
            {
                _displayedPort = app.Config.EnfBoard.Port;
                BoardPortBox.Text = _displayedPort;
            }

            // R156: the motor tabs live in the LEFT dock, beside the rack.
            InitMotorTabs();
            // R66: navigation toolbar over the lanes (the LA idiom).
            LaneZoomBar.Target = LaneChart;
            LaneChart.SetTimeAxisTitle("Time (s)");
            LaneChart.TimeMarkerMoved += delegate { UpdateMarkerReadout(); };
            EncoderZoomBar.Target = EncoderChart;
            EncoderChart.SetTimeAxisTitle("Time (s)");
            EncoderChart.Visibility = Visibility.Collapsed;
            EncoderZoomBar.Visibility = Visibility.Collapsed;

            // R69: the rack panel docks LEFT by default.
            SetLanesDock(LanesDockSide.Left);
            _profile = profile ?? PerformanceProfile.For(PerformanceTier.Balanced, HardwareCapabilities.Detect());

            _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _statusTimer.Tick += OnStatusTick;
            _statusTimer.Start();
            _liveTimer.Interval = TimeSpan.FromMilliseconds(80);
            _liveTimer.Tick += OnLiveTimerTick;

            // R152: this window owns the board connection now — its
            // faults land in the hint (one stable subscription; the
            // session outlives the window).
            Enf.OcsFFT.App.Services.BoardSession.Error += OnBoardSessionError;
            Workbench.Current.DisabledChanged += OnDigitalOutputHoldChanged;
            Closed += OnWindowClosed;
            RefreshBoard();
            UpdateStatus();
            EnsureBoardAsync();   // R152: open the board connection from HERE — no scope run needed
        }

        // ==================================================================
        // The board: caps in, rack out
        // ==================================================================
        // R158: the rack file's handlers live in DigitalScopeWindow.RackFile.cs
        // (the partial). These two are the names the XAML binds.
        private void OnSaveRack(object sender, RoutedEventArgs e) { SaveRackTo(); }
        private void OnOpenRack(object sender, RoutedEventArgs e) { OpenRackFrom(); }
        // R159: the computed plan leaves the screen (file + clipboard)
        private void OnExportPlan(object sender, RoutedEventArgs e) { ExportRackPlanToFile(); }
        private void OnCopyPlan(object sender, RoutedEventArgs e) { CopyRackPlanToClipboard(); }

        private void OnUseBoardPort(object sender, RoutedEventArgs e)
        {
            var app = Application.Current as App;
            if (app == null || app.Config == null || app.Config.EnfBoard == null) return;
            string reason;
            if (!Enf.OcsFFT.App.Services.BoardSession.TryConfigurePort(
                app.Config.EnfBoard, BoardPortBox.Text, out reason))
            {
                HintText.Text = reason;
                return;
            }
            _displayedPort = app.Config.EnfBoard.Port;
            BoardPortBox.Text = _displayedPort;
            HintText.Text = "Board COM set to " + BoardPortBox.Text
                + ". Opening the shared session does not apply outputs.";
            EnsureBoardAsync();
        }

        private void OnRefreshBoard(object sender, RoutedEventArgs e)
        {
            // A usable shared session is only refreshed, never replaced:
            // changing unrelated network settings must not interrupt PWM.
            // A missing/faulted handle takes the explicit retry path.
            if (SessionBoard() != null) RefreshBoard();
            else EnsureBoardAsync();
        }

        private void RefreshBoard()
        {
            Enf.OcsFFT.Transport.EnfDevice board = SessionBoard();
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
                HintText.Text = "Design and preview freely; nothing reaches a wire until a board introduces ITSELF with a PWM descriptor (the caps law). This window opens the board connection itself — no scope run needed.";
            }
            if (board != _displayedBoard)
            {
                // No pending live-slider send may follow a disconnect or a
                // newly opened session. Re-arming Live is a user action.
                _liveTimer.Stop();
                foreach (PwmRow row in _rows)
                {
                    row.LivePending = false;
                    if (row.LiveBox != null) row.LiveBox.IsChecked = false;
                }
            }
            _displayedBoard = board;
            if (!RackMatches(outputs))
            {
                // A genuinely different descriptor needs new controls. Save
                // editable values first; re-map only matching timer/channel
                // identities and report missing rows. Never send them here.
                List<RackPin> prior = _rows.Count > 0 ? SnapshotRack() : null;
                var frequencies = new Dictionary<int, string>();
                var deadTimes = new Dictionary<int, string>();
                foreach (PwmGroup group in _groups)
                {
                    if (group.FreqBox != null) frequencies[group.Timer] = group.FreqBox.Text;
                    if (group.DeadBox != null) deadTimes[group.Timer] = group.DeadBox.Text;
                }
                BuildRack(outputs);
                if (prior != null)
                {
                    var doc = new RackDocument();
                    doc.Rows.AddRange(prior);
                    ApplyRackDocument(doc);
                    _building = true;
                    try
                    {
                        foreach (PwmGroup group in _groups)
                        {
                            string value;
                            if (group.FreqBox != null && frequencies.TryGetValue(group.Timer, out value))
                                group.FreqBox.Text = value;
                            if (group.DeadBox != null && deadTimes.TryGetValue(group.Timer, out value))
                                group.DeadBox.Text = value;
                        }
                    }
                    finally { _building = false; }
                    HintText.Text += " Board descriptor changed; motor/encoder mappings were rebuilt. Check the plan before Apply.";
                }
            }
            SeedReadoutsFromBoard(board);
            ApplyAllButton.IsEnabled = _hardwareLive && !_applyBusy;
            StopAllButton.IsEnabled = _hardwareLive && !_applyBusy;
            SolveAll();
            _previewPaintedSig = null;   // R154: a new board/rack → a forced paint
            RequestPreview();
            UpdateStatus();
        }

        private bool RackMatches(IList<PwmOutputInfo> outputs)
        {
            if (outputs == null || _rows.Count == 0 || outputs.Count != _rows.Count) return false;
            for (int i = 0; i < outputs.Count; i++)
            {
                PwmOutputInfo a = _rows[i].Info, b = outputs[i];
                if (a == null || b == null || a.Timer != b.Timer || a.Channel != b.Channel
                    || a.PinCode != b.PinCode || a.Flags != b.Flags) return false;
            }
            return true;
        }

        // R152: THE BOARD IS THE APP'S (BoardSession) — this window
        // opens the connection itself and drives pins with the scope
        // stopped, closed, or never opened. SessionBoard() is the one
        // read; EnsureOpen rides a worker (serial handshake + UDP
        // bind + PING/GET_INFO can take seconds against a dead link).
        private Enf.OcsFFT.Transport.EnfDevice SessionBoard()
        {
            return Enf.OcsFFT.App.Services.BoardSession.UsableDevice;
        }

        private void EnsureBoardAsync()
        {
            if (_connecting || _windowClosed) return;
            if (SessionBoard() != null) { RefreshBoard(); return; }
            var app = Application.Current as App;
            EnfBoardSettings configured = app != null && app.Config != null && app.Config.EnfBoard != null
                ? app.Config.EnfBoard : new EnfBoardSettings();
            EnfBoardSettings link = configured.Clone();
            _connecting = true;
            RefreshButton.IsEnabled = false;
            BoardText.Text = "Board: connecting (" + link.Port + ")\u2026";
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string failure = null;
                try { Enf.OcsFFT.App.Services.BoardSession.EnsureOpenForConfiguredPort(link, configured); }
                catch (Exception ex) { failure = ex.Message; }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_windowClosed) return;
                    _connecting = false;
                    RefreshButton.IsEnabled = true;
                    if (failure == null)
                    {
                        RefreshBoard();
                    }
                    else
                    {
                        BoardText.Text = "Board: not connected \u2014 " + failure;
                        bool useTcpStream = link.DataTransport == Enf.OcsFFT.Core.EnfDataTransport.Tcp;
                        string streamHint = useTcpStream
                            ? "TCP to board " + link.SourceIp + ":"
                                + Enf.OcsFFT.Transport.EnfProtocol.TcpStreamPort.ToString(CultureInfo.InvariantCulture)
                                + " must be reachable with outbound TCP allowed; UDP listen port "
                                + link.UdpListenPort.ToString(CultureInfo.InvariantCulture)
                                + " must be free; inbound UDP must also be allowed if the board is still using UDP for the old-path handshake."
                            : "the firewall allows inbound UDP "
                                + link.UdpListenPort.ToString(CultureInfo.InvariantCulture) + ".";
                        HintText.Text = "Check: the board is powered, its Ethernet reaches this PC, "
                            + link.Port + " is the board's COM port, and " + streamHint
                            + " Then press Refresh board. (Design + preview work without a board.)";
                    }
                }));
            });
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
            // R154: the motor planner is rebuilt from THIS board's
            // descriptor; every motor claim dies with the old board.
            ResetMotorsFor(outputs);
            ResetEncodersFor(outputs);
            // R159: bring the previous session's rack back (once per board
            // identity — the assumed list first, then the live descriptor).
            RestoreLastRack(_hardwareLive ? "live" : "assumed");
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

        private UIElement BuildOutputRow(PwmRow row)
        {
            // R152 (his verdict on the R148/R151 rows: «خیلی خطی شده!»):
            // one CARD per output, stacked under the identity line —
            // the duty fader owns a full-width line of its own, the
            // pattern fields sit in labeled pairs, and nothing needs
            // the panel stretched to be usable at the default width.
            var panel = new StackPanel();

            // line 1 (his approved shape): enable · name · duty · Inv · Apply
            // R153 (his verdict: «در حالت عادی دکمهٔ Apply دیده نمی‌شه —
            // باید پنل رو بکشم»): a DOCKED row, not a free stack — Apply
            // and Inv own the RIGHT edge (always drawn; the label column
            // gives way instead), and every gap shrank, so the whole
            // line fits the panel's default width.
            var line = new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var lineLeft = new StackPanel { Orientation = Orientation.Horizontal };
            var lineRight = new StackPanel { Orientation = Orientation.Horizontal };
            Grid.SetColumn(lineLeft, 0);
            Grid.SetColumn(lineRight, 2);
            line.Children.Add(lineLeft);
            line.Children.Add(lineRight);
            row.EnableBox = new CheckBox
            {
                IsChecked = row.OutputIndex == 0,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Enabled outputs RUN on Apply; unticked ones park at their idle level. (The preview always draws the designed waveform — an unticked row's lane reads 'off'.)"
            };
            row.EnableBox.Checked += OnRackEdited;
            row.EnableBox.Unchecked += OnRackEdited;
            lineLeft.Children.Add(row.EnableBox);

            lineLeft.Children.Add(new TextBlock
            {
                Text = row.Info.ToString(),
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 0, 0, 0),
                Width = 96,
                MinWidth = 60,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = "Board flags: " + (row.Info.Advanced ? "advanced timer" : "general-purpose timer")
                    + (row.Info.Wide32 ? " · 32-bit counter" : " · 16-bit counter")
                    + (row.Info.PatternCapable ? " · DMA pattern" : " · PWM only (this timer has no DMA request in silicon)")
            });

            row.DutyBox = new TextBox { Width = 46, Text = "50", Margin = new Thickness(6, 0, 0, 0) };
            row.DutyBox.TextChanged += OnRackEdited;
            row.DutyBox.ToolTip = "STATIC duty in percent of THIS pin's period (an N pin's high time is its own — the solver picks the matching CCR). 0..100. Used when Pattern = 'Static duty'; the fader below is this number's fast hand.";
            lineLeft.Children.Add(row.DutyBox);
            var pctInline = new TextBlock
            {
                Text = "%",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 0, 0, 0)
            };
            lineLeft.Children.Add(pctInline);

            row.InvertBox = new CheckBox
            {
                Content = "Inv",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
                ToolTip = "Active-low output (the timer's polarity bit; the parked level flips with it)."
            };
            row.InvertBox.Checked += OnRackEdited;
            row.InvertBox.Unchecked += OnRackEdited;
            lineRight.Children.Add(row.InvertBox);

            var apply = new Button
            {
                Content = "Apply",
                MinWidth = 48,
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(6, 0, 0, 0),
                Tag = row,
                ToolTip = "Send THIS output's static duty now (its group's frequency + this duty/polarity), or park it when unticked. (A running pattern on this channel is taken back.)"
            };
            apply.Click += OnApplyOne;
            lineRight.Children.Add(apply);
            panel.Children.Add(line);

            // line 2: the LIVE fader on its own line, stretched the
            // card's full width (R150's slider, R152's room).
            var liveGrid = new Grid { Margin = new Thickness(0, 5, 0, 0) };
            liveGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            liveGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            liveGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.LiveBox = new CheckBox
            {
                Content = "Live",
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Tick to drive THIS pin's duty from the slider in real time (needs the board connection; the frequency never moves). Unticking keeps the last duty on the pin."
            };
            row.LiveBox.Checked += delegate { OnLiveToggled(row, true); };
            row.LiveBox.Unchecked += delegate { OnLiveToggled(row, false); };
            Grid.SetColumn(row.LiveBox, 0);
            liveGrid.Children.Add(row.LiveBox);
            row.DutySlider = new Slider
            {
                Minimum = 0,
                Maximum = 100,
                Value = 50,
                MinWidth = 180,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsMoveToPointEnabled = true,
                ToolTip = "The duty fader (percent) — the slider and the % box above are ONE number. With Live ticked it drives the pin directly; fine-tune the last digits in the box."
            };
            row.DutySlider.ValueChanged += delegate { OnDutySliderChanged(row); };
            Grid.SetColumn(row.DutySlider, 1);
            liveGrid.Children.Add(row.DutySlider);
            var pctLabel = new TextBlock
            {
                Text = "%",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 0, 0)
            };
            Grid.SetColumn(pctLabel, 2);
            liveGrid.Children.Add(pctLabel);
            panel.Children.Add(liveGrid);

            // the PATTERN block (R151 shapes, R152 room + the two
            // text-driven kinds): kind on its own line, the four
            // numbers in labeled pairs under it.
            bool patternPin = row.Info.PatternCapable;
            var patHead = new Grid { Margin = new Thickness(0, 7, 0, 0) };
            patHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            patHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var patLabel = new TextBlock
            {
                Text = "Pattern:",
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Variable-duty pattern: a table of duties the board loops by timer DMA (zero CPU), one duty per PWM period. The preview draws exactly what 'Run pattern' uploads."
            };
            Grid.SetColumn(patLabel, 0);
            patHead.Children.Add(patLabel);
            row.PatternKindBox = new ComboBox
            {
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
            row.PatternKindBox.Items.Add("Gamma sine");
            row.PatternKindBox.Items.Add("Heartbeat");
            row.PatternKindBox.Items.Add("Exponential");
            row.PatternKindBox.Items.Add("Random");
            row.PatternKindBox.Items.Add("Formula f(x)…");
            row.PatternKindBox.Items.Add("UART text…");
            row.PatternKindBox.SelectedIndex = 0;
            row.PatternKindBox.ToolTip = patternPin
                ? "The modulation shape: one table loop = Points PWM periods, played at the group's frequency (the carrier) — so a 100-point pattern at 1 kHz loops every 100 ms. 'Formula f(x)…' = your own math; 'UART text…' = this pin becomes a serial TX (set the group frequency = the baud rate)."
                : "This pin's timer has no DMA request in silicon (TIM12) — this pin is static / live duty only, by design (no interrupt engine).";
            row.PatternKindBox.SelectionChanged += delegate { OnPatternEdited(row); };
            Grid.SetColumn(row.PatternKindBox, 1);
            patHead.Children.Add(row.PatternKindBox);
            panel.Children.Add(patHead);

            row.PatternPointsBox = PatternField(row, "64",
                "Points: the table length — how many PWM periods one full pattern loop spans (1..4096). More points = a smoother, slower curve at the same carrier. (UART text ignores this: its length comes from the text.)");
            row.PatternMinBox = PatternField(row, "0",
                "Min %: the pattern curve's LOWEST duty (its floor, this pin's own high time). Example: Min 10 / Max 90 fades between 10% and 90% without ever switching fully off.");
            row.PatternMaxBox = PatternField(row, "100",
                "Max %: the pattern curve's HIGHEST duty (its ceiling). The shape is stretched between Min % and Max %.");
            row.PatternParamBox = PatternField(row, "4",
                "The shape number — its meaning rides the selected shape (the label renames itself).");

            var fields = new Grid { Margin = new Thickness(0, 5, 0, 0) };
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            fields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            fields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var ptsLabel = new TextBlock { Text = "Points", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
            Grid.SetRow(ptsLabel, 0); Grid.SetColumn(ptsLabel, 0);
            fields.Children.Add(ptsLabel);
            Grid.SetRow(row.PatternPointsBox, 0); Grid.SetColumn(row.PatternPointsBox, 1);
            fields.Children.Add(row.PatternPointsBox);
            var minLabel = new TextBlock { Text = "Min %", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 4, 0) };
            Grid.SetRow(minLabel, 0); Grid.SetColumn(minLabel, 2);
            fields.Children.Add(minLabel);
            Grid.SetRow(row.PatternMinBox, 0); Grid.SetColumn(row.PatternMinBox, 3);
            fields.Children.Add(row.PatternMinBox);

            var maxLabel = new TextBlock { Text = "Max %", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 4, 0) };
            Grid.SetRow(maxLabel, 1); Grid.SetColumn(maxLabel, 0);
            fields.Children.Add(maxLabel);
            row.PatternMaxBox.Margin = new Thickness(0, 4, 0, 0);
            Grid.SetRow(row.PatternMaxBox, 1); Grid.SetColumn(row.PatternMaxBox, 1);
            fields.Children.Add(row.PatternMaxBox);
            row.PatternParamLabel = new TextBlock { Text = "n", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 4, 4, 0) };
            Grid.SetRow(row.PatternParamLabel, 1); Grid.SetColumn(row.PatternParamLabel, 2);
            fields.Children.Add(row.PatternParamLabel);
            row.PatternParamBox.Margin = new Thickness(0, 4, 0, 0);
            Grid.SetRow(row.PatternParamBox, 1); Grid.SetColumn(row.PatternParamBox, 3);
            fields.Children.Add(row.PatternParamBox);
            panel.Children.Add(fields);

            // the two text-driven kinds share one slot under the numbers
            row.PatternTextHost = new StackPanel { Margin = new Thickness(0, 5, 0, 0) };
            row.PatternFormulaBox = new TextBox
            {
                FontFamily = new FontFamily("Consolas"),
                Text = "0.5+0.5*sin(2*pi*x)",
                ToolTip = "Your own shape — one formula in x (the loop phase, 0..<1), u (0..1 ramp with exact ends), i (the point), n (the points). Operators + - * / % ^ · functions sin cos tan sqrt abs exp log floor ceil round min max pow · constants pi tau e. The result is the 0..1 shape (clamped), stretched between Min % and Max %. Try: u^2 · (i%2) · min(1,3*x) · 0.5+0.5*sin(2*pi*3*x) · abs(2*x-1)"
            };
            row.PatternFormulaBox.TextChanged += delegate { OnPatternEdited(row); };
            row.PatternTextHost.Children.Add(row.PatternFormulaBox);
            row.PatternUartBox = new TextBox
            {
                FontFamily = new FontFamily("Consolas"),
                Text = "Hello ENF!\\r\\n",
                ToolTip = "The text this pin transmits as TTL UART (8N1, LSB first, idle-HIGH): each character becomes start(0) + 8 data bits + stop(1). SET THE GROUP FREQUENCY = THE BAUD RATE (9600, 115200, …). Escapes: \\r \\n \\t \\0 \\\\. The table loops, so the message repeats forever — wire the pin to a USB-UART's RX (shared GND!) and open a terminal. Points/Min/Max don't apply; n = idle bits."
            };
            row.PatternUartBox.TextChanged += delegate { OnPatternEdited(row); };
            row.PatternTextHost.Children.Add(row.PatternUartBox);
            panel.Children.Add(row.PatternTextHost);

            row.PatternRunButton = new Button
            {
                Content = "Run pattern",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 6, 0, 0),
                ToolTip = patternPin
                    ? "Upload the baked table and loop it on this pin (needs the board connection + the row's enable tick + a pattern-speaking firmware). Press again (Stop) to park. Works with the oscilloscope stopped or closed."
                    : "Unavailable on this timer (no DMA request in silicon)."
            };
            row.PatternRunButton.Click += delegate { OnPatternButton(row); };
            panel.Children.Add(row.PatternRunButton);

            row.Readout = new TextBlock
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10.5,
                Margin = new Thickness(0, 3, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                Text = "—"
            };
            panel.Children.Add(row.Readout);

            var border = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x2E, 0x36)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(0, 4, 0, 0),
                Padding = new Thickness(5),
                Child = panel
            };
            SyncPatternRowUi(row);
            return border;
        }

        // R152: the pattern card's live honesty — the n box names
        // itself after the selected shape (and says so when the shape
        // ignores it), the formula/UART text shows only for its own
        // kind, fields a kind does not use go visibly inert, and a
        // no-DMA pin's whole pattern block stays disabled (one law for
        // build time and every edit after it).
        private void SyncPatternRowUi(PwmRow row)
        {
            if (row.PatternKindBox == null || row.PatternParamLabel == null) return;
            bool pin = row.Info.PatternCapable;
            int sel = row.PatternKindBox.SelectedIndex;
            string label;
            string tip;
            switch (sel)
            {
                case 1:
                    label = "Cycles n";
                    tip = "Sine: cycles per table loop (1 = one arch, the classic fade; 4 = four arches per loop — SPWM-style).";
                    break;
                case 5:
                    label = "Pulses n";
                    tip = "Pulse train: pulses per loop (each pulse segment is half at Max %, half at Min %).";
                    break;
                case 7:
                    label = "Steps n";
                    tip = "Stairs: plateaus climbing from Min % to Max % across the loop.";
                    break;
                case 8:
                    label = "Gamma n";
                    tip = "Gamma sine: the exponent ×0.1 (22 = gamma 2.2 — an LED fade that LOOKS linear; 10 = plain sine; 5 = fast-rise).";
                    break;
                case 9:
                    label = "Beats n";
                    tip = "Heartbeat: beats per loop — a big thump, a smaller echo, then rest at Min %.";
                    break;
                case 10:
                    label = "Steep n";
                    tip = "Exponential: steepness (k = n/4) — bigger n hugs Min % longer, then rushes to Max % at the loop's end.";
                    break;
                case 11:
                    label = "Seed n";
                    tip = "Random: the noise seed — the same seed always bakes the same table; any other number reshuffles it.";
                    break;
                case PatternSelUart:
                    label = "Idle bits n";
                    tip = "UART: idle (mark) bits before the message and between characters (1 = tight frames; more = visible pauses).";
                    break;
                case PatternSelFormula:
                    label = "n unused";
                    tip = "The formula carries its own numbers — this box does nothing for the Formula kind.";
                    break;
                default:
                    label = "n unused";
                    tip = "This shape ignores n — it is fully set by Points + Min % + Max % (Triangle / Saw / Breathe / static).";
                    break;
            }
            row.PatternParamLabel.Text = label;
            row.PatternParamBox.ToolTip = tip;
            row.PatternFormulaBox.Visibility = sel == PatternSelFormula
                ? Visibility.Visible : Visibility.Collapsed;
            row.PatternUartBox.Visibility = sel == PatternSelUart
                ? Visibility.Visible : Visibility.Collapsed;
            row.PatternTextHost.Visibility = sel == PatternSelFormula || sel == PatternSelUart
                ? Visibility.Visible : Visibility.Collapsed;
            bool tableBoxes = pin && sel != PatternSelUart;
            row.PatternPointsBox.IsEnabled = tableBoxes;
            row.PatternMinBox.IsEnabled = tableBoxes;
            row.PatternMaxBox.IsEnabled = tableBoxes;
            row.PatternParamBox.IsEnabled = pin;
            row.PatternKindBox.IsEnabled = pin;
            row.PatternRunButton.IsEnabled = pin;
            row.PatternFormulaBox.IsEnabled = pin;
            row.PatternUartBox.IsEnabled = pin;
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
                Width = 56,
                Text = text,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = tip
            };
            box.TextChanged += delegate { OnPatternEdited(row); };
            return box;
        }

        // R152 (R151's reader, grown up): ONE baker for every pattern
        // source — built-in shape, the custom formula, the UART text.
        // The preview and the wire eat the same table or neither.
        // Returns false + the honest reason the row is on static duty.
        private bool TryBakePattern(PwmRow row, out double[] duties, out string problem)
        {
            duties = null; problem = null;
            int sel = row.PatternKindBox != null ? row.PatternKindBox.SelectedIndex : 0;
            if (sel <= 0) { problem = "static duty selected"; return false; }
            int par;
            if (!int.TryParse((row.PatternParamBox.Text ?? "").Trim(),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out par)
                || par < 1) par = 1;
            if (sel == PatternSelUart)
            {
                // the UART table's length comes from the TEXT (points /
                // min / max do not apply — the cells are full-swing
                // 0%/100%, played at carrier = baud).
                try
                {
                    duties = PwmPatterns.UartDuties(
                        UnescapeUartText(row.PatternUartBox.Text ?? ""), par);
                    return true;
                }
                catch (ArgumentException ex)
                {
                    problem = ex.Message;
                    return false;
                }
            }
            double mn, mx;
            int pts;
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
            if (sel == PatternSelFormula)
            {
                double[] shape;
                try
                {
                    shape = PatternFormula.Evaluate(row.PatternFormulaBox.Text ?? "", pts);
                }
                catch (PatternFormulaException ex)
                {
                    problem = "formula: " + ex.Message;
                    return false;
                }
                duties = new double[pts];
                double lo = mn / 100.0;
                double span = (mx - mn) / 100.0;
                for (int i = 0; i < pts; i++)
                {
                    duties[i] = lo + span * shape[i];
                }
                return true;
            }
            duties = PwmPatterns.Generate((PwmPatternKind)(sel - 1), pts,
                mn / 100.0, mx / 100.0, par);
            return true;
        }

        // R152: the UART text's backslash escapes — a terminal line
        // reads the way it is typed ("AT" + backslash-r backslash-n).
        private static string UnescapeUartText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new System.Text.StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\\' && i + 1 < text.Length)
                {
                    char e = text[i + 1];
                    if (e == 'r') { sb.Append('\r'); i++; continue; }
                    if (e == 'n') { sb.Append('\n'); i++; continue; }
                    if (e == 't') { sb.Append('\t'); i++; continue; }
                    if (e == '0') { sb.Append('\0'); i++; continue; }
                    if (e == '\\') { sb.Append('\\'); i++; continue; }
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        private void OnPatternEdited(PwmRow row)
        {
            if (_building) return;
            SyncPatternRowUi(row);
            RefreshPatternCache(row);
            RenderPreview();
        }

        private void RefreshPatternCache(PwmRow row)
        {
            double[] baked; string problem;
            row.PatternDuties = TryBakePattern(row, out baked, out problem) ? baked : null;
        }

        private void OnPatternButton(PwmRow row)
        {
            if (row.PatternRunning)
            {
                StopPattern(row);
                return;
            }
            if (RefuseDigitalOutputStartWhileHeld()) return;
            if (!row.Info.PatternCapable)
            {
                // R174.3: the reason has ONE home (Core), so the panel and the
                // facts line can never word it differently.
                HintText.Text = row.Info + ": " + PatternTruth.NoDmaReason(row.Info.Timer)
                    + " — static/live duty only.";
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
            double[] duties; string problem;
            if (!TryBakePattern(row, out duties, out problem))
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
            // R154: the design lands on the chart the moment it is baked —
            // NOT after the upload's echo (which is a second away and
            // leaves the old picture on screen until some other control
            // forces a pass: his «باید پریویو رو بالا پایین کنم»).
            row.PatternDuties = duties;
            SyncPatternRowUi(row);
            RequestPreview();
            uint[] table = PwmPatterns.CcrTable(duties, plan.Arr, row.Info.IsNegative);
            var request = new Enf.OcsFFT.Transport.EnfPwmPatternRequest
            {
                Output = row.OutputIndex,
                Psc = plan.Psc,
                Arr = plan.Arr,
                Points = duties.Length,
                Dtg = GroupDtg(row.Group),
                Invert = row.InvertBox.IsChecked == true ? 1 : 0
            };
            Enf.OcsFFT.Transport.EnfDevice board = SessionBoard();
            if (board == null) return;
            if (_applyBusy)
            {
                // R154 (his «بعضی وقتا هیچ اتفاقی نمی‌افته»): the old code
                // RETURNED silently when another send was in flight — a
                // Run press during a Live burst simply vanished. It is
                // QUEUED now (bounded) and the hint says so.
                QueuePatternAction(row, true);
                return;
            }
            long safetyEpoch;
            if (!TryCaptureOutputEpoch(board, out safetyEpoch)) return;
            _applyBusy = true;
            SetWireButtons(false);
            Enf.OcsFFT.Transport.EnfDevice captured = board;
            PwmRow theRow = row;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                Enf.OcsFFT.Transport.EnfPwmPatternEcho echo = null;
                string failure = null;
                try
                {
                    using (captured.BeginPwmOperation(safetyEpoch))
                        echo = captured.SetPwmPattern(request, table);
                }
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
                        // R152's design law: the baked shape stays on the
                        // chart (it IS the design); the badge says it is
                        // not running.
                    }
                    _previewPaintedSig = null;   // R154: force (the badge/readout changed)
                    RequestPreview();
                    DrainPatternQueue();
                }));
            });
        }

        private void StopPattern(PwmRow row)
        {
            Enf.OcsFFT.Transport.EnfDevice board = SessionBoard();
            if (board == null || !_hardwareLive) return;
            if (_applyBusy)
            {
                QueuePatternAction(row, false);
                return;
            }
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
                        // R154: the STOP is a display change too (the badge
                        // and the readout move). The DESIGN stays drawn —
                        // the R152 law: the preview shows what the row is
                        // set to play, and the badge says whether it plays.
                        _previewPaintedSig = null;
                        RequestPreview();
                    }
                    else
                    {
                        HintText.Text = "⚠ pattern stop failed — " + failure;
                    }
                    DrainPatternQueue();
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
        // R154: the pattern action queue — a Run/Stop pressed while the
        // wire is busy is remembered (bounded) and performed the moment
        // the wire frees, in the order it was pressed.
        private readonly List<KeyValuePair<PwmRow, bool>> _patternQueue =
            new List<KeyValuePair<PwmRow, bool>>();

        private void QueuePatternAction(PwmRow row, bool run)
        {
            for (int i = _patternQueue.Count - 1; i >= 0; i--)
            {
                if (_patternQueue[i].Key == row) _patternQueue.RemoveAt(i);
            }
            if (_patternQueue.Count >= 8) _patternQueue.RemoveAt(0);
            _patternQueue.Add(new KeyValuePair<PwmRow, bool>(row, run));
            HintText.Text = "The wire is busy — " + row.Info + (run ? " Run" : " Stop")
                + " is queued and runs the moment it is free.";
        }

        private void DrainPatternQueue()
        {
            if (_applyBusy || _patternQueue.Count == 0) return;
            KeyValuePair<PwmRow, bool> next = _patternQueue[0];
            _patternQueue.RemoveAt(0);
            if (!_rows.Contains(next.Key)) { DrainPatternQueue(); return; }
            if (next.Value) OnPatternButton(next.Key);
            else StopPattern(next.Key);
        }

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

        /// <summary>R170: the greatest common divisor (the repeat law's own
        /// arithmetic — two lanes repeat together only at their LCM).</summary>
        private static long Gcd(long a, long b)
        {
            while (b != 0)
            {
                long t = a % b;
                a = b;
                b = t;
            }
            return a < 0 ? -a : a;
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

        // R154 (his verdict: «در ران پترن‌ها چارت آپدیت نمی‌شه — باید
        // پریویو رو بالا پایین کنم تا درست شه»): ONE owner for the
        // repaint. Every mutation (bake, run, stop, apply, live, edit,
        // periods, markers, resize) calls RequestPreview(); the request
        // coalesces into ONE render at Render priority, and the render
        // remembers the SIGNATURE it painted — a request that would paint
        // the same picture is dropped, and a real change can never be
        // lost in a burst of edits. Before, the render was called ad-hoc
        // from a dozen sites (and NOT at all from the pattern stop path,
        // nor before an upload), so the chart could keep an old picture
        // until some unrelated control forced a pass.
        private bool _previewDirty;
        private bool _previewScheduled;
        private string _previewPaintedSig;
        private double _previewPaintedSpan;   // R154: the loop length last painted

        private void RequestPreview()
        {
            _previewDirty = true;
            if (_previewScheduled) return;
            _previewScheduled = true;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render,
                new Action(delegate
                {
                    _previewScheduled = false;
                    if (!_previewDirty) return;
                    _previewDirty = false;
                    RenderPreview();
                }));
        }

        /// <summary>R154: a cheap, total description of what the preview
        /// should look like — anything that changes the drawing changes
        /// this string, and nothing else does.</summary>
        private string PreviewSignature()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(PreviewPeriods()).Append('|').Append(_timerClockHz.ToString("R", CultureInfo.InvariantCulture));
            foreach (PwmRow r in _rows)
            {
                sb.Append('#').Append(r.OutputIndex).Append(':')
                  .Append(r.Group.Plan == null ? "x" : (r.Group.Plan.Refused ? "r" : r.Group.Plan.Psc + "/" + r.Group.Plan.Arr))
                  .Append('/').Append(r.DutyFraction.ToString("R", CultureInfo.InvariantCulture))
                  // PreviewLevel uses the quantized dead time on pair groups.
                  .Append('/').Append(r.Group.HasPair ? GroupDtg(r.Group) : 0)
                  // R173 (his bench: n = 1 and n = 2 painted the same
                  // picture, and every later n showed the PREVIOUS design
                  // until a resize): the old signature carried the table's
                  // length and its two ENDS, and every PulseTrain table of a
                  // length starts at 1 / ends at 0 whatever n is — so the
                  // repaint gate never fired. The WHOLE table is hashed now
                  // (one law, in Core, mirrored in Python).
                  .Append('/').Append(PatternSignature.Text(r.PatternDuties))
                  .Append('/').Append(r.InvertBox != null && r.InvertBox.IsChecked == true ? '1' : '0')
                  .Append('/').Append(r.EnableBox != null && r.EnableBox.IsChecked == true ? '1' : '0')
                  .Append('/').Append(r.PatternRunning ? 'R' : '-');
            }
            return sb.ToString();
        }

        private void RenderPreview()
        {
            if (IsEncoderTabSelected()) return;
            // R154: the signature gate — the same picture is never
            // repainted (and a FAILED bake still repaints, because the
            // duties changed before the wire). A forced repaint (the
            // chart was cleared, the window resized) nulls the memorised
            // signature first.
            string sig = PreviewSignature();
            if (sig == _previewPaintedSig) return;
            RenderPreviewCore(sig);
        }

        private void RenderPreviewCore(string signature)
        {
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
                _previewPaintedSig = null;   // R154: nothing is on screen — the next render always paints
                return;
            }
            // R170: THE REPEAT LAW (his verdict: «پریویو رو بیشتر کنم نمودار
            // به سمت چپ شیفت پیدا می‌کنه … بعضی‌اش تکرار می‌شه اصلاً درست
            // نیست»). The old window was `anchor period x N`, so any lane
            // whose period was not a divisor of the anchor got a PARTIAL
            // cycle at the right edge — a truncated flat level that looked
            // like a broken repeat, and the whole picture slid left whenever N
            // changed because the window was not a whole number of cycles for
            // every lane.
            //
            // Now the window is an INTEGER number of cycles of EVERY solvable
            // group (their LCM), times the requested repeats. Every lane ends
            // exactly on a cycle boundary, the pattern tables end on their own
            // loop, and changing the repeats multiplies the whole picture — a
            // periodic design cannot shift.
            // R174 (his bench: «پریودها رو ×۲ کنم چیزی تغییر نمی‌کنه» and
            // «تکرار ۱ و ۲ مساوی» — the repeats control did not mean what it
            // said): the window is EXACTLY `periods` copies of the DESIGN
            // UNIT, and the unit is the pattern's own LOOP when one is
            // designed (otherwise the carriers' LCM). Before, the window was
            // the carriers' LCM and the R152 "stretch to a whole number of
            // loops" could multiply it behind the control's back — 1 and 2
            // landed on the same picture and 4 / 8 / 16 showed 2 / 2 / 4
            // loops. The law itself lives in Core (PreviewDensity.DesignUnit)
            // so the self-test can pin it; this window only feeds it numbers.
            var loopTicksList = new System.Collections.Generic.List<long>();
            var carrierTicksList = new System.Collections.Generic.List<long>();
            foreach (PwmGroup carrierGroup in _groups)
            {
                if (carrierGroup.Plan != null && !carrierGroup.Plan.Refused
                    && carrierGroup.Plan.Divider > 0)
                {
                    carrierTicksList.Add(carrierGroup.Plan.Divider);
                }
            }
            foreach (PwmRow loopRow in _rows)
            {
                if (loopRow.Group.Plan == null || loopRow.Group.Plan.Refused) continue;
                if (loopRow.PatternDuties == null || loopRow.PatternDuties.Length == 0) continue;
                if (loopRow.Group.Plan.Divider <= 0) continue;
                loopTicksList.Add(loopRow.Group.Plan.Divider * loopRow.PatternDuties.Length);
            }
            // the fastest edge of the design (drives both the sample step and
            // the drawable ceiling below)
            double fastestTicks = 0;
            foreach (PwmGroup group in _groups)
            {
                if (group.Plan != null && !group.Plan.Refused
                    && (double)group.Plan.Divider > 0)
                {
                    fastestTicks = fastestTicks <= 0
                        ? (double)group.Plan.Divider
                        : Math.Min(fastestTicks, (double)group.Plan.Divider);
                }
            }
            // R174.1 (his 4096-entry table at 20 kHz): the R174 ceiling was a
            // flat 4 000 000 ticks — but one loop of that table is 98 000 000
            // ticks, so every real pattern was REFUSED and the preview fell
            // back to a bare carrier. The honest ceiling is the SAMPLE
            // budget: one loop is drawable while it still fits the payload at
            // full resolution (16 samples per fastest carrier period). What
            // does not fit gets a coarser step — that is what the facts line
            // is for — and only a loop that cannot be drawn AT ALL is refused.
            long stepUnit = (long)Math.Max(1.0,
                Math.Round(fastestTicks / PreviewDensity.SamplesPerPeriod));
            long unitCeiling = (long)PreviewDensity.MaxPoints * stepUnit;
            bool lcmOk;
            long unitTicks = PreviewDensity.DesignUnit(loopTicksList.ToArray(),
                carrierTicksList.ToArray(), out lcmOk, unitCeiling);
            if (!lcmOk || unitTicks <= 0)
            {
                // too long to draw honestly: the slowest carrier, said out loud
                unitTicks = (long)anchorTicks;
                lcmOk = false;
            }
            double windowTicks = unitTicks * PreviewPeriods();
            _previewSpanSeconds = windowTicks / _timerClockHz;
            // R170b (his bench, second report: «فرکانس رو که بیارم پایین …
            // دوباره یک اکشنی باید بزنم»). THE DENSITY LAW — the sample grid is
            // chosen from the FASTEST edge, not from the window's divisors:
            //
            //   * R170's divisor law capped the sample count at 131072 whatever
            //     the span, so a LONG window (a low carrier, or 16 repeats)
            //     sampled the square once per thousands of ticks — the waveform
            //     itself degenerated, and only a resize/refresh (a full
            //     re-render at another width) made it look right again;
            //   * a DIVISOR of the window was never the real requirement: a
            //     whole number of TICKS per sample is, and that is what an
            //     integer step gives;
            //   * SamplesPerPeriod = 16 puts eight samples in each half of the
            //     fastest carrier — enough for a clean edge at every zoom, and
            //     the last partial carrier is < 1/16 of a period (invisible).
            // R171: the law itself lives in Core (PreviewDensity) so the
            // self-test can pin it — this window only feeds it the numbers.
            long windowWhole = (long)Math.Round(windowTicks);
            long step = PreviewDensity.StepFor(windowWhole, fastestTicks);
            int N = PreviewDensity.CountFor(windowWhole, step);
            double rateHz = N / _previewSpanSeconds;

            // lanes: the outputs take lanes 0..count-1; the rest dim out
            // R153 (his «خروجی‌ها روی چارت سر جای خودشون نیفتن»): the
            // visible-lane mask rides the OUTPUT INDEX (the same number
            // the words' bit and the rail name use) — never the row's
            // position in the panel. The two agreed only while the rack
            // was built in a strictly ascending order.
            var visible = new bool[16];
            foreach (PwmRow vr in _rows)
            {
                if (vr.OutputIndex >= 0 && vr.OutputIndex < 16) visible[vr.OutputIndex] = true;
            }
            LaneChart.SetVisibleLanes(visible);
            foreach (PwmRow row in _rows)
            {
                LaneChart.SetLaneName(row.OutputIndex, row.Info.PinName);
                // R154: the badge is the runtime truth, three states:
                // RUN (a pattern is looping), static (an enabled row with
                // no pattern), off (unticked — the design is still drawn).
                string state = row.PatternRunning
                    ? " \u00b7 RUN"
                    : (row.EnableBox != null && row.EnableBox.IsChecked == true
                        ? "" : " \u00b7 off");
                LaneChart.SetLaneBadge(row.OutputIndex,
                    "TIM" + row.Info.Timer + " CH" + row.Info.Channel
                    + (row.Info.IsNegative ? "N" : "") + state);
            }

            var words = new uint[N];
            // exact by construction: an INTEGER tick per sample (the loop above)
            double tickStep = step;
            for (int s = 0; s < N; s++)
            {
                double tTicks = tickStep * s;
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
            // R153 (his verdict: «بعد از تمام شدن سیگنال یک شیب به پایین
            // می‌کشه؛ باید معلوم باشه از کجا به بعد دیتا نیست»): the
            // preview's data ends at the loop's last sample and the
            // chart is TOLD so — a red dashed END line + a boundary
            // band, and every view push is clamped to it, so nothing
            // is ever drawn past the last real sample.
            // the loop length this window holds (the pattern's own table when
            // one is designed, otherwise one carrier cycle) — the repeats are
            // MARKED, so the picture says "this shape repeats N times".
            double loopSeconds = 0;
            int loopCount = 1;
            // R174: the loop the marks count IS the design unit the window
            // was built from (the pattern's loop, else the carrier LCM), so
            // `periods` and the drawn marks can never disagree — and when the
            // unit was REFUSED (longer than the ceiling) there is no honest
            // loop to mark, so the preview marks none and says why instead of
            // drawing `periods` marks over a carrier fallback.
            bool unitHonest = lcmOk && unitTicks > 0;
            double designTicks = unitHonest ? unitTicks : 0;
            if (designTicks > 0)
            {
                loopSeconds = designTicks / _timerClockHz;
                loopCount = Math.Max(1, (int)Math.Round(_previewSpanSeconds / loopSeconds));
            }
            LaneChart.SetLoopMarks(loopSeconds, loopCount);
            LaneChart.SetDataEnd(_previewSpanSeconds,
                loopCount > 1
                    ? "LOOP END \u00b7 \u00d7" + loopCount.ToString(CultureInfo.InvariantCulture)
                    : "END OF DATA");
            if (PreviewNote != null)
            {
                PreviewNote.Text = unitHonest ? string.Empty
                    : "\u26a0 one copy of this design does not fit the preview's sample budget \u2014 "
                      + "it falls back to the slowest carrier and marks no loops "
                      + "(shorten the pattern table or raise the carrier).";
                PreviewNote.Visibility = unitHonest
                    ? System.Windows.Visibility.Collapsed
                    : System.Windows.Visibility.Visible;
            }
            LaneChart.SetLaneRailLevels(words[N - 1]);
            // R148 (the view is the user's): an edit re-renders but never
            // steals a zoom that still intersects the new span; a view
            // stranded wholly outside it refits — BOTH pushes SILENT
            // (the R239 law: the programmatic push never announces).
            // R154: the user's zoom survives an edit; a view that ran past
            // the data (or never existed) is FITTED to the data plus the
            // NO-DATA zone — the boundary and its label are always on
            // screen then. Before, the fit ended exactly ON the last
            // sample, so the dashed line sat under the axis (his «یک بار
            // اومد دیگه نیومد»).
            double fitMax = LaneChart.MaxViewSeconds > 0
                ? LaneChart.MaxViewSeconds : _previewSpanSeconds;
            // R154: when the LOOP LENGTH itself moved (a 64-point shape
            // became a 4096-point one), the old view is a fragment of a
            // different design — refit instead of keeping it.
            // R174.1 (his second report of the same picture: «پریویو ۱ و ۲ یه
            // چیزه» — and the count depended on the frequency): a 20 %
            // tolerance kept an old zoom through a span change, and the view
            // is what decides how many loops the eye can count. A span that
            // MOVED AT ALL is a different design window: fit it, so the
            // repeats control is always the number of loops on screen. The
            // user's zoom still survives an edit that keeps the span (the
            // R148/R154 law it was written for).
            bool spanMoved = _previewPaintedSpan > 0
                && Math.Abs(_previewSpanSeconds - _previewPaintedSpan) > 1e-12;
            if (hadView && !spanMoved && viewHi > 0 && viewLo < _previewSpanSeconds
                && viewHi <= fitMax + 1e-12)
            {
                LaneChart.SetViewWindow(Math.Max(0.0, viewLo),
                    Math.Min(fitMax, viewHi), false);
            }
            else
            {
                LaneChart.SetViewWindow(0.0, fitMax, false);
            }
            _previewPaintedSig = signature;   // R154: what is on screen now
            _previewPaintedSpan = _previewSpanSeconds;
            if (MarkerCheck != null && MarkerCheck.IsChecked == true)
            {
                if (markA != null) LaneChart.AddTimeMarker(0, Math.Min(markA.Value, _previewSpanSeconds));
                if (markB != null) LaneChart.AddTimeMarker(1, Math.Min(markB.Value, _previewSpanSeconds));
            }
            UpdateMarkerReadout();
            // R174.1 (his demand: «باید دیباگ اساسی بشه … روی دقیقاً مرزش رو
            // پیدا کنم»): the preview SAYS the numbers it drew — the repeats,
            // the design unit, the span, the sample step and the point count.
            // A picture that disagrees with this line is a bug with a name,
            // not a matter of opinion.
            if (PreviewFacts != null)
            {
                // R174.3 (his doubt: «آیا واقعاً همون فرکانس کار می‌کنه، تعداد
                // پوینت‌هاش واقعاً در نظر گرفته می‌شه»): when a table is
                // designed, the line states the pattern's OWN arithmetic —
                // the carrier the pin plays, the points, the loop time and
                // the time one point lasts. The carrier IS the update rate
                // (one table entry per carrier period), so the shape's
                // resolution is a fact on screen, not a feeling.
                string patternTruth = "";
                foreach (PwmRow pr in _rows)
                {
                    if (pr.PatternDuties == null || pr.PatternDuties.Length == 0) continue;
                    if (pr.Group.Plan == null || pr.Group.Plan.Refused) continue;
                    PatternFacts pf = PatternTruth.Describe(_timerClockHz, pr.Group.Plan.Divider,
                        pr.PatternDuties.Length, pr.Group.Plan.ErrorPpm);
                    patternTruth = " \u00b7 TIM" + pr.Info.Timer + " CH" + pr.Info.Channel
                        + ": " + PatternTruth.Sentence(pf);
                    break;
                }
                PreviewFacts.Text = PreviewPeriods().ToString(CultureInfo.InvariantCulture)
                    + " \u00d7 " + unitTicks.ToString("N0", CultureInfo.InvariantCulture)
                    + " ticks = " + windowWhole.ToString("N0", CultureInfo.InvariantCulture)
                    + " ticks \u00b7 " + FormatPreviewSeconds(_previewSpanSeconds)
                    + " \u00b7 step " + step.ToString("N0", CultureInfo.InvariantCulture)
                    + " \u00b7 " + N.ToString("N0", CultureInfo.InvariantCulture) + " points"
                    + (unitHonest ? "" : " \u00b7 unit REFUSED")
                    + patternTruth;
            }
        }

        private static string FormatPreviewSeconds(double seconds)
        {
            if (seconds >= 1.0) return seconds.ToString("0.###", CultureInfo.InvariantCulture) + " s";
            if (seconds >= 1e-3) return (seconds * 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " ms";
            if (seconds >= 1e-6) return (seconds * 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " \u00b5s";
            return (seconds * 1e9).ToString("0", CultureInfo.InvariantCulture) + " ns";
        }

        /// <summary>The level one pin shows at tTicks — the design's
        /// integers, exactly: an enabled output plays its group's
        /// plan; the N pin's high window rides the complement (and the
        /// pair's dead time shaves BOTH rising edges); a disabled
        /// output rests at its idle level (flipping with Invert).</summary>
        private bool PreviewLevel(PwmRow row, double tTicks)
        {
            bool invert = row.InvertBox != null && row.InvertBox.IsChecked == true;
            PwmClockSolver.PwmClockPlan plan = row.Group.Plan;
            if (plan == null || plan.Refused)
            {
                return invert;   // no solvable frequency: the idle level
            }
            // R152: the preview DRAWS THE DESIGN — an unticked row still
            // shows the waveform it would play (its badge says 'off').
            // Before, designing a pattern on an unticked row previewed
            // as a flat line: indistinguishable from a broken pattern.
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
            if (RefuseDigitalOutputStartWhileHeld())
            {
                foreach (PwmRow row in _rows) row.LivePending = false;
                _liveTimer.Stop();
                return;
            }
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
            Enf.OcsFFT.Transport.EnfDevice board = SessionBoard();
            if (!_hardwareLive || board == null) { _liveTimer.Stop(); return; }
            long safetyEpoch;
            if (!TryCaptureOutputEpoch(board, out safetyEpoch)) { _liveTimer.Stop(); return; }
            _applyBusy = true;
            Enf.OcsFFT.Transport.EnfDevice captured = board;
            List<PwmAction> work = actions;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                var echoes = new Dictionary<int, Enf.OcsFFT.Transport.EnfPwmEcho>();
                string failure = null;
                try
                {
                    using (captured.BeginPwmOperation(safetyEpoch))
                    {
                        foreach (PwmAction action in work)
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
                    DrainPatternQueue();   // R154: a queued Run/Stop runs now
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
            bool hasStarts = false;
            foreach (PwmAction action in actions) if (action.Run != null) hasStarts = true;
            // Stops remain available as best effort even during a hold.
            if (hasStarts && RefuseDigitalOutputStartWhileHeld()) return;
            Enf.OcsFFT.Transport.EnfDevice board = SessionBoard();
            if (!_hardwareLive || board == null)
            {
                HintText.Text = "Apply is locked — no live board with a PWM descriptor (start a board run on the scope, then Refresh board).";
                return;
            }
            if (_applyBusy) return;
            long safetyEpoch = 0;
            if (hasStarts && !TryCaptureOutputEpoch(board, out safetyEpoch)) return;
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
                    using (hasStarts ? captured.BeginPwmOperation(safetyEpoch) : captured.BeginCommandBatch())
                    {
                        foreach (PwmAction action in work)
                        {
                            Enf.OcsFFT.Transport.EnfPwmEcho echo = action.Run != null
                                ? captured.SetPwm(action.Run)
                                : captured.SetPwmStop(action.Row.OutputIndex);
                            echoes[action.Row.OutputIndex] = echo;
                        }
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
                          + " Earlier commands may have changed outputs; the readouts show only their last confirmed echoes, not physical pin state.";
                    _previewPaintedSig = null;   // R154: the pattern-owner marks moved
                    RequestPreview();
                    UpdateStatus();
                    DrainPatternQueue();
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

        // UI ownership complements the transport gate: it also applies when
        // LA is held without a connected board. Never suppress explicit stops.
        private bool TryCaptureOutputEpoch(Enf.OcsFFT.Transport.EnfDevice board, out long epoch)
        {
            epoch = 0;
            try { epoch = board.CapturePwmSafetyEpoch(); return true; }
            catch (Exception ex) { HintText.Text = "⚠ " + ex.Message; return false; }
        }

        private bool RefuseDigitalOutputStartWhileHeld()
        {
            string held = Workbench.Current.DisabledReason(WorkbenchInstruments.DigitalScope);
            if (held == null) return false;
            HintText.Text = "⚠ Digital Output held down: " + held + " — no new output command sent.";
            return true;
        }

        private void OnDigitalOutputHoldChanged(object sender, BusyChangedEventArgs e)
        {
            if (e.InstrumentId != WorkbenchInstruments.DigitalScope || !e.Busy) return;
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => RetireOutputWorkForHold()));
                return;
            }
            RetireOutputWorkForHold();
        }

        private void RetireOutputWorkForHold()
        {
            if (_windowClosed) return;
            // Keep queued explicit stops; discard only queued starts.
            _patternQueue.RemoveAll(item => item.Value);
            _liveTimer.Stop();
            foreach (PwmRow row in _rows)
            {
                row.LivePending = false;
                if (row.LiveBox != null) row.LiveBox.IsChecked = false;
            }
            _encoderCancel = true;
            if (_encoderRunning && _encVerdictText != null)
                _encVerdictText.Text = "MAXPERF requested; encoder cancellation requested. Output state is not physically verified; use a driver-specific safe stop.";
        }

        // ==================================================================
        // Status
        // ==================================================================
        private void OnStatusTick(object sender, EventArgs e)
        {
            Enf.OcsFFT.Transport.EnfDevice board = SessionBoard();
            if (!_connecting && !_applyBusy && board != _displayedBoard) RefreshBoard();
            var app = Application.Current as App;
            if (app != null && app.Config != null && app.Config.EnfBoard != null)
            {
                if (!BoardPortBox.IsKeyboardFocusWithin
                    && string.Equals(BoardPortBox.Text, _displayedPort, StringComparison.Ordinal)
                    && !string.Equals(_displayedPort, app.Config.EnfBoard.Port, StringComparison.Ordinal))
                {
                    _displayedPort = app.Config.EnfBoard.Port;
                    BoardPortBox.Text = _displayedPort;
                }
                if (board == null && !_connecting && !_applyBusy)
                    Enf.OcsFFT.App.Services.BoardSession.RequestAutomaticConnection(app.Config.EnfBoard);
            }
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            if (StatusText == null) return;
            int running = 0;
            Enf.OcsFFT.Transport.EnfDevice board = SessionBoard();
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

        // R152: the session's device faults (a dead serial link, a
        // malformed answer) surface here — never silent.
        private void OnBoardSessionError(object sender, DeviceErrorEventArgs ev)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (!_windowClosed) HintText.Text = "Board error: " + ev.Message;
            }));
        }

        // XAML event entry point (kept beside the XAML code-behind for the
        // repository's handler-resolution check); the encoder partial owns
        // the tab-mode transition details.
        private void OnLaneDockSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            HandleLaneDockSelectionChanged(sender, e);
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            _windowClosed = true;
            _encoderCancel = true;
            if (ProtocolEncoderHost != null)
                ProtocolEncoderHost.IsVisibleChanged -= OnEncoderHostVisibilityChanged;
            SaveLastRackOnClose();   // R159: the rack survives the window
            Enf.OcsFFT.App.Services.BoardSession.Error -= OnBoardSessionError;
            Workbench.Current.DisabledChanged -= OnDigitalOutputHoldChanged;
            _statusTimer.Stop();
            _liveTimer.Stop();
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
        private GridLength _lanesPanelSize = new GridLength(392);   // R156: wide enough for the motor tabs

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

        private void OnRunDsoAa3Twin(object sender, RoutedEventArgs e)
        {
            bool twin = Aa3TwinCheck != null && Aa3TwinCheck.IsChecked == true;
            bool fault = Aa3FaultCheck != null && Aa3FaultCheck.IsChecked == true;
            var pwm = Enf.OcsFFT.Core.Signals.DspPhaseAA1FrontierEngine.RunLdoFlybackAndFocMotorAa1(fault ? 4.5 : 2.0, fault ? 0.60 : 0.20, 8.0);
            string audit = Enf.OcsFFT.Core.Signals.PhaseZ3OfflineBenchAndScpiEngine.RunBenchStandardAudit("DigitalScope", twin, fault, 25000.0, pwm.FlybackCoreLossW);
            if (HintText != null)
                HintText.Text = "[AA3 IEEE 181/PWM Twin] Flyback Loss=" + pwm.FlybackCoreLossW.ToString("F2") + " W | FOC Te=" + pwm.FocTorqueNm.ToString("F2") + " N·m | " + audit;
        }
    }
}
