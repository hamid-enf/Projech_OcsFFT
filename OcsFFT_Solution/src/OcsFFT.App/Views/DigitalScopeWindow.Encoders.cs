// =====================================================================
// ENF OcsFFT — App / Views / DigitalScopeWindow.Encoders.cs (partial)
// ---------------------------------------------------------------------------
// R189 / R189b — Hardware Timer + DMA Protocol Encoder, 64-Command TX Queue,
// Per-Command Bus-Idle Delay & Adjustable Repeat Interval / Rate Studio
//
// Drives STM32H743 independent timer + DMA2 outputs (TIM5 PH10, TIM1 PA8,
// TIM16 PB8, TIM17 PB9 — leaving the 4th DMA2 stream dedicated to Port H
// Logic Analyzer simultaneous loopback!) with:
//   * 11 bus encoders paired 1-to-1 with LA protocol decoders:
//     UART, Modbus RTU, LIN 2.x, 1-Wire, NEC IR, Manchester, CAN 2.0A Wire,
//     I2C Master, SMBus (+PEC), SPI Master (Mode 0..3), I2S Philips Stereo.
//   * 3 TX modes: 1x Single-Shot, Nx Finite Burst, ∞ Continuous Loop.
//   * Adjustable Repeat Interval / Rate (ms, us, s, Hz rep/s, ticks) — baked
//     directly into circular/burst DMA when <=4096 pts or Stopwatch-paced
//     with parked-idle pins across arbitrary millisecond/second intervals.
//   * Up to 64 queued bus commands with independent Per-Command Delays
//     (us, ms, s, ticks) + <10 ns multi-wire CmdPwmSyncStart (0x23).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;
using Enf.OcsFFT.Transport;

namespace Enf.OcsFFT.App.Views
{
    public partial class DigitalScopeWindow
    {
        private List<PwmOutputInfo> _encoderBoardOutputs = new List<PwmOutputInfo>();
        private readonly List<ProtocolQueueCommand> _encoderQueue = new List<ProtocolQueueCommand>();
        private ComboBox _encProtoCombo;
        private TextBox _encRateBox;
        private ComboBox _encUartParityCombo;
        private ComboBox _encSpiModeCombo;
        private StackPanel _encPinSelectorsPanel;
        private readonly ComboBox[] _encRolePinCombos = new ComboBox[3];
        private ComboBox _encRepeatModeCombo;
        private TextBox _encRepeatCountBox;
        private TextBox _encRepeatIntervalBox;
        private ComboBox _encRepeatUnitCombo;
        private WrapPanel _encRepeatTimingPanel;
        private ListBox _encQueueList;
        private TextBox _encCmdAddrBox;
        private TextBox _encCmdSubBox;
        private CheckBox _encCmdFlagCheck;
        private TextBox _encCmdPayloadBox;
        private TextBox _encCmdGapBox;
        private ComboBox _encCmdDelayUnitCombo;
        private Button _encRunBtn;
        private Button _encStopBtn;
        private TextBlock _encVerdictText;
        private bool _encUiGuard;
        private volatile bool _encoderCancel;
        private bool _encoderRunning;
        private int[] _activeEncoderOutputs = new int[0];

        private void ResetEncodersFor(List<PwmOutputInfo> outputs)
        {
            _encoderBoardOutputs = outputs ?? new List<PwmOutputInfo>();
            if (ProtocolEncoderHost == null) return;
            ProtocolEncoderHost.Content = BuildEncoderStudioTab();
            LoadDefaultEncoderPreset(EncoderProtocolKind.Uart);
        }

        private UIElement BuildEncoderStudioTab()
        {
            var root = new StackPanel();

            root.Children.Add(new TextBlock
            {
                Text = "PROTOCOL ENCODER & TIMED 64-CMD TX QUEUE (HW DMA)",
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x4D, 0xC3, 0xFF)),
                Margin = new Thickness(0, 0, 0, 4)
            });

            root.Children.Add(new TextBlock
            {
                Text = "Generates zero-jitter hardware Timer+DMA bus frames on PH10 / PA8 / PB8 / PB9 while leaving Port H (PH8,9,11..15) free for simultaneous Logic Analyzer loopback.",
                FontSize = 10.5,
                TextWrapping = TextWrapping.Wrap,
                Foreground = TryFindResource("Brush.TextDim") as Brush,
                Margin = new Thickness(0, 0, 0, 8)
            });

            // 1. Protocol + Rate + Framing
            var protoRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            protoRow.Children.Add(EncLabel("Protocol:", "Digital bus protocol compiled to 240 MHz timer + DMA2 compare words."));
            _encProtoCombo = new ComboBox { MinWidth = 215, FontSize = 11 };
            foreach (EncoderProtocolKind k in Enum.GetValues(typeof(EncoderProtocolKind)))
            {
                _encProtoCombo.Items.Add(ProtocolEncoderEngine.DisplayName(k));
            }
            _encProtoCombo.SelectedIndex = 0;
            _encProtoCombo.SelectionChanged += OnEncoderProtocolChanged;
            protoRow.Children.Add(_encProtoCombo);
            root.Children.Add(protoRow);

            var rateRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            rateRow.Children.Add(EncLabel("Rate / Baud:", "Bit rate or clock rate in Hz/bps (e.g. 115200 UART, 100000 I2C, 250000 SPI)."));
            _encRateBox = new TextBox { MinWidth = 84, Text = "115200", FontSize = 11, Margin = new Thickness(0, 0, 8, 0) };
            rateRow.Children.Add(_encRateBox);

            rateRow.Children.Add(EncLabel("Parity:", "UART parity bit (8N1 / 8E1 / 8O1)."));
            _encUartParityCombo = new ComboBox { MinWidth = 68, FontSize = 11, Margin = new Thickness(0, 0, 8, 0) };
            _encUartParityCombo.Items.Add("None");
            _encUartParityCombo.Items.Add("Even");
            _encUartParityCombo.Items.Add("Odd");
            _encUartParityCombo.SelectedIndex = 0;
            rateRow.Children.Add(_encUartParityCombo);

            rateRow.Children.Add(EncLabel("SPI:", "SPI clock polarity / phase (Mode 0..3)."));
            _encSpiModeCombo = new ComboBox { MinWidth = 76, FontSize = 11 };
            _encSpiModeCombo.Items.Add("Mode 0");
            _encSpiModeCombo.Items.Add("Mode 1");
            _encSpiModeCombo.Items.Add("Mode 2");
            _encSpiModeCombo.Items.Add("Mode 3");
            _encSpiModeCombo.SelectedIndex = 0;
            rateRow.Children.Add(_encSpiModeCombo);
            root.Children.Add(rateRow);

            // 2. Wire-to-Pin selectors (1..3 independent DMA timers)
            _encPinSelectorsPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            root.Children.Add(_encPinSelectorsPanel);

            // 3. Transmission Mode (1x / Nx / ∞) + Adjustable Repeat Interval / Rate
            var txModeRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
            txModeRow.Children.Add(EncLabel("TX Mode:", "1x = single hardware DMA_NORMAL shot then park idle; Nx = exact N repetitions then park; ∞ = continuous loop."));
            _encRepeatModeCombo = new ComboBox { MinWidth = 128, FontSize = 11, Margin = new Thickness(0, 0, 8, 0) };
            _encRepeatModeCombo.Items.Add("1x Single-Shot");
            _encRepeatModeCombo.Items.Add("Nx Finite Burst");
            _encRepeatModeCombo.Items.Add("\u221e Continuous Loop");
            _encRepeatModeCombo.SelectedIndex = 0;
            _encRepeatModeCombo.SelectionChanged += delegate { SyncEncoderRepeatUiState(); };
            txModeRow.Children.Add(_encRepeatModeCombo);

            txModeRow.Children.Add(EncLabel("N:", "Number of burst repetitions in Nx Finite Burst mode (1..10000)."));
            _encRepeatCountBox = new TextBox { MinWidth = 54, Text = "5", FontSize = 11, IsEnabled = false };
            txModeRow.Children.Add(_encRepeatCountBox);
            root.Children.Add(txModeRow);

            _encRepeatTimingPanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), IsEnabled = false, Opacity = 0.55 };
            _encRepeatTimingPanel.Children.Add(EncLabel("Repeat Gap / Rate:", "Idle interval between consecutive Nx or ∞ repeats (or target repeat rate in Hz). Short gaps bake directly into STM32 DMA; longer gaps pace cleanly on bus-idle."));
            _encRepeatIntervalBox = new TextBox { MinWidth = 52, Text = "10", FontSize = 11, Margin = new Thickness(0, 0, 4, 0) };
            _encRepeatTimingPanel.Children.Add(_encRepeatIntervalBox);

            _encRepeatUnitCombo = new ComboBox { MinWidth = 78, FontSize = 11, Margin = new Thickness(0, 0, 6, 0) };
            _encRepeatUnitCombo.Items.Add("ms");
            _encRepeatUnitCombo.Items.Add("\u00b5s");
            _encRepeatUnitCombo.Items.Add("s");
            _encRepeatUnitCombo.Items.Add("Hz (rep/s)");
            _encRepeatUnitCombo.Items.Add("ticks");
            _encRepeatUnitCombo.SelectedIndex = 0; // ms default
            _encRepeatTimingPanel.Children.Add(_encRepeatUnitCombo);

            _encRepeatTimingPanel.Children.Add(MakeRepeatPresetChip("Max", "0", 0));
            _encRepeatTimingPanel.Children.Add(MakeRepeatPresetChip("500\u00b5s", "500", 1));
            _encRepeatTimingPanel.Children.Add(MakeRepeatPresetChip("10ms", "10", 0));
            _encRepeatTimingPanel.Children.Add(MakeRepeatPresetChip("100ms", "100", 0));
            _encRepeatTimingPanel.Children.Add(MakeRepeatPresetChip("10Hz", "10", 3));
            root.Children.Add(_encRepeatTimingPanel);

            // 4. 64-Command TX Queue + Per-Command Delay
            var qBorder = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x36, 0x3C, 0x4E)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6),
                Margin = new Thickness(0, 0, 0, 8),
                Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1E, 0x28))
            };
            var qStack = new StackPanel();
            qStack.Children.Add(new TextBlock
            {
                Text = "TX COMMAND QUEUE (UP TO 64 TIMED COMMANDS)",
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = TryFindResource("Brush.Text") as Brush,
                Margin = new Thickness(0, 0, 0, 4)
            });

            _encQueueList = new ListBox
            {
                Height = 106,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10.5,
                Margin = new Thickness(0, 0, 0, 6)
            };
            _encQueueList.SelectionChanged += OnEncoderQueueSelectionChanged;
            qStack.Children.Add(_encQueueList);

            var editRow1 = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            editRow1.Children.Add(EncLabel("Addr/ID:", "Hex address / frame ID (e.g. 0x50 I2C, 0x01 Modbus, 0x10 LIN, 0x123 CAN, 0x04 NEC)."));
            _encCmdAddrBox = new TextBox { MinWidth = 48, Text = "0x50", FontSize = 11, Margin = new Thickness(0, 0, 6, 0) };
            editRow1.Children.Add(_encCmdAddrBox);

            editRow1.Children.Add(EncLabel("Cmd/Fn:", "Hex register / function / NEC command byte (e.g. 0x03 Modbus, 0x01 SMBus, 0x1A NEC)."));
            _encCmdSubBox = new TextBox { MinWidth = 46, Text = "0x01", FontSize = 11, Margin = new Thickness(0, 0, 6, 0) };
            editRow1.Children.Add(_encCmdSubBox);

            _encCmdFlagCheck = new CheckBox
            {
                Content = "Read / Enh / +CRC8",
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0),
                ToolTip = "I2C/SMBus: Read bit (1); LIN: Enhanced checksum; 1-Wire: append CRC-8."
            };
            editRow1.Children.Add(_encCmdFlagCheck);
            qStack.Children.Add(editRow1);

            var delayRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            delayRow.Children.Add(EncLabel("Cmd Delay:", "Bus-idle wait inserted right after THIS command before the next command in the queue (e.g. 100 us inter-frame gap or 25 ms sensor conversion wait)."));
            _encCmdGapBox = new TextBox { MinWidth = 48, Text = "100", FontSize = 11, Margin = new Thickness(0, 0, 4, 0) };
            delayRow.Children.Add(_encCmdGapBox);

            _encCmdDelayUnitCombo = new ComboBox { MinWidth = 60, FontSize = 11, Margin = new Thickness(0, 0, 6, 0) };
            _encCmdDelayUnitCombo.Items.Add("\u00b5s");
            _encCmdDelayUnitCombo.Items.Add("ms");
            _encCmdDelayUnitCombo.Items.Add("s");
            _encCmdDelayUnitCombo.Items.Add("ticks");
            _encCmdDelayUnitCombo.SelectedIndex = 0; // us default
            delayRow.Children.Add(_encCmdDelayUnitCombo);

            delayRow.Children.Add(MakeCmdDelayPresetChip("50\u00b5s", "50", 0));
            delayRow.Children.Add(MakeCmdDelayPresetChip("1ms", "1", 1));
            delayRow.Children.Add(MakeCmdDelayPresetChip("10ms", "10", 1));
            delayRow.Children.Add(MakeCmdDelayPresetChip("50ms", "50", 1));
            qStack.Children.Add(delayRow);

            var editRow2 = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            TextBlock payLbl = EncLabel("Data:", "Hex bytes ('45 4E 46') or ASCII text ('text:Hello\\r\\n').");
            DockPanel.SetDock(payLbl, Dock.Left);
            editRow2.Children.Add(payLbl);
            _encCmdPayloadBox = new TextBox { Text = "text:ENF", FontFamily = new FontFamily("Consolas"), FontSize = 11 };
            editRow2.Children.Add(_encCmdPayloadBox);
            qStack.Children.Add(editRow2);

            var qBtns = new WrapPanel();
            var addBtn = new Button { Content = "+ Add", MinWidth = 54, Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 4, 0) };
            addBtn.Click += OnEncoderAddCommand;
            qBtns.Children.Add(addBtn);

            var updBtn = new Button { Content = "Update", MinWidth = 56, Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 4, 0) };
            updBtn.Click += OnEncoderUpdateCommand;
            qBtns.Children.Add(updBtn);

            var upBtn = new Button { Content = "\u2191", MinWidth = 24, Padding = new Thickness(4, 2, 4, 2), Margin = new Thickness(0, 0, 3, 0), ToolTip = "Move selected command earlier in TX queue." };
            upBtn.Click += delegate { MoveSelectedEncoderCommand(-1); };
            qBtns.Children.Add(upBtn);

            var dnBtn = new Button { Content = "\u2193", MinWidth = 24, Padding = new Thickness(4, 2, 4, 2), Margin = new Thickness(0, 0, 4, 0), ToolTip = "Move selected command later in TX queue." };
            dnBtn.Click += delegate { MoveSelectedEncoderCommand(+1); };
            qBtns.Children.Add(dnBtn);

            var remBtn = new Button { Content = "Remove", MinWidth = 56, Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 4, 0) };
            remBtn.Click += OnEncoderRemoveCommand;
            qBtns.Children.Add(remBtn);

            var clrBtn = new Button { Content = "Clear", MinWidth = 46, Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 4, 0) };
            clrBtn.Click += OnEncoderClearQueue;
            qBtns.Children.Add(clrBtn);

            var demoBtn = new Button { Content = "Demo", MinWidth = 50, Padding = new Thickness(6, 2, 6, 2) };
            demoBtn.Click += delegate { LoadDefaultEncoderPreset(SelectedEncoderProtocol()); };
            qBtns.Children.Add(demoBtn);
            qStack.Children.Add(qBtns);

            qBorder.Child = qStack;
            root.Children.Add(qBorder);

            // 5. Preview / Self-Decode + Hardware TX Run / Stop
            var actionRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            var previewBtn = new Button
            {
                Content = "Preview & Verify Decode",
                MinWidth = 142,
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = "Compile exact 240 MHz timer+DMA tables, plot on preview chart, and self-verify with OcsFFT's Logic Analyzer protocol decoder."
            };
            previewBtn.Click += OnEncoderPreviewAndVerify;
            actionRow.Children.Add(previewBtn);

            _encRunBtn = new Button
            {
                Content = "\u25b6 Run Hardware TX",
                MinWidth = 122,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = "Upload compiled DMA compare table(s) to STM32H743 and fire synchronously (1x / Nx / \u221e) with exact inter-command and inter-repeat timing."
            };
            _encRunBtn.Click += OnEncoderRunHardware;
            actionRow.Children.Add(_encRunBtn);

            _encStopBtn = new Button
            {
                Content = "\u25a0 Stop",
                MinWidth = 62,
                Padding = new Thickness(8, 4, 8, 4),
                ToolTip = "Stop running hardware encoder DMA timer(s) and park wires cleanly."
            };
            _encStopBtn.Click += OnEncoderStopHardware;
            actionRow.Children.Add(_encStopBtn);
            root.Children.Add(actionRow);

            _encVerdictText = new TextBlock
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10.5,
                TextWrapping = TextWrapping.Wrap,
                Foreground = TryFindResource("Brush.Text") as Brush,
                Text = "Ready \u2014 pick a protocol, tune command/repeat delays, then Preview or Run Hardware TX."
            };
            root.Children.Add(_encVerdictText);

            return root;
        }

        private void SyncEncoderRepeatUiState()
        {
            int mode = _encRepeatModeCombo != null ? _encRepeatModeCombo.SelectedIndex : 0;
            if (_encRepeatCountBox != null)
            {
                _encRepeatCountBox.IsEnabled = (mode == 1);
            }
            if (_encRepeatTimingPanel != null)
            {
                bool active = (mode == 1 || mode == 2);
                _encRepeatTimingPanel.IsEnabled = active;
                _encRepeatTimingPanel.Opacity = active ? 1.0 : 0.55;
            }
        }

        private Button MakeRepeatPresetChip(string label, string valText, int unitIndex)
        {
            var b = new Button
            {
                Content = label,
                FontSize = 9.5,
                Padding = new Thickness(4, 1, 4, 1),
                Margin = new Thickness(0, 0, 3, 0),
                MinWidth = 34
            };
            b.Click += delegate
            {
                if (_encRepeatIntervalBox != null) _encRepeatIntervalBox.Text = valText;
                if (_encRepeatUnitCombo != null && unitIndex >= 0 && unitIndex < _encRepeatUnitCombo.Items.Count)
                {
                    _encRepeatUnitCombo.SelectedIndex = unitIndex;
                }
            };
            return b;
        }

        private Button MakeCmdDelayPresetChip(string label, string valText, int unitIndex)
        {
            var b = new Button
            {
                Content = label,
                FontSize = 9.5,
                Padding = new Thickness(4, 1, 4, 1),
                Margin = new Thickness(0, 0, 3, 0),
                MinWidth = 34
            };
            b.Click += delegate
            {
                if (_encCmdGapBox != null) _encCmdGapBox.Text = valText;
                if (_encCmdDelayUnitCombo != null && unitIndex >= 0 && unitIndex < _encCmdDelayUnitCombo.Items.Count)
                {
                    _encCmdDelayUnitCombo.SelectedIndex = unitIndex;
                }
            };
            return b;
        }

        private static TextBlock EncLabel(string text, string tip)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0),
                Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xC2, 0xD6)),
                ToolTip = tip
            };
        }

        private EncoderProtocolKind SelectedEncoderProtocol()
        {
            int idx = _encProtoCombo != null ? Math.Max(0, _encProtoCombo.SelectedIndex) : 0;
            Array vals = Enum.GetValues(typeof(EncoderProtocolKind));
            if (idx >= vals.Length) idx = 0;
            return (EncoderProtocolKind)vals.GetValue(idx);
        }

        private void OnEncoderProtocolChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_encUiGuard) return;
            LoadDefaultEncoderPreset(SelectedEncoderProtocol());
        }

        private void LoadDefaultEncoderPreset(EncoderProtocolKind kind)
        {
            _encUiGuard = true;
            if (_encRateBox != null)
            {
                _encRateBox.Text = ProtocolEncoderEngine.DefaultRateFor(kind)
                    .ToString("0.###", CultureInfo.InvariantCulture);
            }
            if (_encUartParityCombo != null)
            {
                _encUartParityCombo.IsEnabled = kind == EncoderProtocolKind.Uart;
            }
            if (_encSpiModeCombo != null)
            {
                _encSpiModeCombo.IsEnabled = kind == EncoderProtocolKind.Spi;
            }
            RebuildEncoderPinSelectors(kind);
            _encoderQueue.Clear();
            _encoderQueue.AddRange(ProtocolEncoderEngine.DefaultDemoQueue(kind));
            RefreshEncoderQueueList();
            if (_encoderQueue.Count > 0)
            {
                _encQueueList.SelectedIndex = 0;
                LoadCommandIntoEditor(_encoderQueue[0]);
            }
            _encUiGuard = false;
        }

        private void RebuildEncoderPinSelectors(EncoderProtocolKind kind)
        {
            if (_encPinSelectorsPanel == null) return;
            _encPinSelectorsPanel.Children.Clear();
            string[] roles = ProtocolEncoderEngine.RolesFor(kind);

            int[] preferredTimers = roles.Length == 1
                ? new[] { 5, 1, 16, 17 }
                : new[] { 1, 16, 17, 5 };

            var usedTimers = new HashSet<int>();
            for (int r = 0; r < roles.Length; r++)
            {
                var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
                row.Children.Add(EncLabel(roles[r] + " Pin:", "Hardware timer + DMA output pin for wire role " + roles[r] + "."));
                var cb = new ComboBox { MinWidth = 210, FontSize = 11 };
                int defaultSel = 0;
                int chosenTimer = -1;

                for (int i = 0; i < _encoderBoardOutputs.Count; i++)
                {
                    PwmOutputInfo p = _encoderBoardOutputs[i];
                    string tag = p.PatternCapable ? " [DMA]" : " [PWM-only]";
                    cb.Items.Add("#" + i.ToString(CultureInfo.InvariantCulture) + " " + p.PinName
                        + " (TIM" + p.Timer.ToString(CultureInfo.InvariantCulture)
                        + "_CH" + p.Channel.ToString(CultureInfo.InvariantCulture)
                        + (p.IsNegative ? "N" : "") + ")" + tag);
                }

                for (int pt = 0; pt < preferredTimers.Length && chosenTimer < 0; pt++)
                {
                    int wantTim = preferredTimers[pt];
                    if (usedTimers.Contains(wantTim)) continue;
                    for (int i = 0; i < _encoderBoardOutputs.Count; i++)
                    {
                        PwmOutputInfo p = _encoderBoardOutputs[i];
                        if (p.PatternCapable && !p.IsNegative && p.Timer == wantTim)
                        {
                            defaultSel = i;
                            chosenTimer = p.Timer;
                            usedTimers.Add(p.Timer);
                            break;
                        }
                    }
                }
                if (cb.Items.Count > 0) cb.SelectedIndex = defaultSel;
                _encRolePinCombos[r] = cb;
                row.Children.Add(cb);
                _encPinSelectorsPanel.Children.Add(row);
            }
        }

        private void RefreshEncoderQueueList()
        {
            if (_encQueueList == null) return;
            EncoderProtocolKind kind = SelectedEncoderProtocol();
            int prev = _encQueueList.SelectedIndex;
            _encQueueList.Items.Clear();
            for (int i = 0; i < _encoderQueue.Count; i++)
            {
                _encQueueList.Items.Add((i + 1).ToString("D2", CultureInfo.InvariantCulture)
                    + ": " + _encoderQueue[i].Summary(kind));
            }
            if (prev >= 0 && prev < _encQueueList.Items.Count)
            {
                _encQueueList.SelectedIndex = prev;
            }
        }

        private void OnEncoderQueueSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_encUiGuard || _encQueueList == null) return;
            int idx = _encQueueList.SelectedIndex;
            if (idx >= 0 && idx < _encoderQueue.Count)
            {
                LoadCommandIntoEditor(_encoderQueue[idx]);
            }
        }

        private void LoadCommandIntoEditor(ProtocolQueueCommand cmd)
        {
            if (cmd == null) return;
            if (_encCmdAddrBox != null) _encCmdAddrBox.Text = "0x" + cmd.Address.ToString("X2", CultureInfo.InvariantCulture);
            if (_encCmdSubBox != null) _encCmdSubBox.Text = "0x" + cmd.SubCommand.ToString("X2", CultureInfo.InvariantCulture);
            if (_encCmdFlagCheck != null) _encCmdFlagCheck.IsChecked = cmd.Flag;
            if (_encCmdPayloadBox != null) _encCmdPayloadBox.Text = cmd.Payload ?? "";
            if (_encCmdGapBox != null && _encCmdDelayUnitCombo != null)
            {
                if (cmd.PostDelayValue > 0.0)
                {
                    _encCmdGapBox.Text = cmd.PostDelayValue.ToString("0.###", CultureInfo.InvariantCulture);
                    int uiIdx = 0;
                    if (cmd.PostDelayUnit == EncoderTimeUnit.Milliseconds) uiIdx = 1;
                    else if (cmd.PostDelayUnit == EncoderTimeUnit.Seconds) uiIdx = 2;
                    else if (cmd.PostDelayUnit == EncoderTimeUnit.Ticks) uiIdx = 3;
                    _encCmdDelayUnitCombo.SelectedIndex = uiIdx;
                }
                else
                {
                    _encCmdGapBox.Text = cmd.PostGapTicks.ToString(CultureInfo.InvariantCulture);
                    _encCmdDelayUnitCombo.SelectedIndex = 3; // ticks
                }
            }
        }

        private static int ParseHexOrInt(string raw, int fallback)
        {
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            string s = raw.Trim();
            int v;
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v))
                {
                    return v;
                }
            }
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
            {
                return v;
            }
            return fallback;
        }

        private static EncoderTimeUnit MapCmdDelayUnitIndex(int sel)
        {
            switch (sel)
            {
                case 1: return EncoderTimeUnit.Milliseconds;
                case 2: return EncoderTimeUnit.Seconds;
                case 3: return EncoderTimeUnit.Ticks;
                default: return EncoderTimeUnit.Microseconds;
            }
        }

        private static EncoderTimeUnit MapRepeatUnitIndex(int sel)
        {
            switch (sel)
            {
                case 1: return EncoderTimeUnit.Microseconds;
                case 2: return EncoderTimeUnit.Seconds;
                case 3: return EncoderTimeUnit.RateHz;
                case 4: return EncoderTimeUnit.Ticks;
                default: return EncoderTimeUnit.Milliseconds;
            }
        }

        private ProtocolQueueCommand ReadCommandFromEditor()
        {
            double dlyVal = 0.0;
            if (_encCmdGapBox != null)
            {
                double.TryParse((_encCmdGapBox.Text ?? "0").Trim(),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out dlyVal);
            }
            if (dlyVal < 0.0 || double.IsNaN(dlyVal) || double.IsInfinity(dlyVal)) dlyVal = 0.0;
            EncoderTimeUnit unit = MapCmdDelayUnitIndex(_encCmdDelayUnitCombo != null ? _encCmdDelayUnitCombo.SelectedIndex : 0);
            int legacyTicks = unit == EncoderTimeUnit.Ticks ? Math.Max(2, (int)Math.Round(dlyVal)) : 8;
            return new ProtocolQueueCommand
            {
                Address = ParseHexOrInt(_encCmdAddrBox != null ? _encCmdAddrBox.Text : "0x50", 0x50),
                SubCommand = ParseHexOrInt(_encCmdSubBox != null ? _encCmdSubBox.Text : "0x01", 0x01),
                Flag = _encCmdFlagCheck != null && _encCmdFlagCheck.IsChecked == true,
                Payload = _encCmdPayloadBox != null ? (_encCmdPayloadBox.Text ?? "") : "",
                PostGapTicks = legacyTicks,
                PostDelayValue = dlyVal,
                PostDelayUnit = unit
            };
        }

        private void MoveSelectedEncoderCommand(int delta)
        {
            if (_encQueueList == null) return;
            int idx = _encQueueList.SelectedIndex;
            int dst = idx + delta;
            if (idx < 0 || idx >= _encoderQueue.Count || dst < 0 || dst >= _encoderQueue.Count) return;
            ProtocolQueueCommand item = _encoderQueue[idx];
            _encoderQueue.RemoveAt(idx);
            _encoderQueue.Insert(dst, item);
            RefreshEncoderQueueList();
            _encQueueList.SelectedIndex = dst;
        }

        private void OnEncoderAddCommand(object sender, RoutedEventArgs e)
        {
            if (_encoderQueue.Count >= ProtocolEncoderEngine.MaxQueueCommands)
            {
                _encVerdictText.Text = "Queue full: maximum " + ProtocolEncoderEngine.MaxQueueCommands + " commands.";
                return;
            }
            _encoderQueue.Add(ReadCommandFromEditor());
            RefreshEncoderQueueList();
            _encQueueList.SelectedIndex = _encoderQueue.Count - 1;
        }

        private void OnEncoderUpdateCommand(object sender, RoutedEventArgs e)
        {
            int idx = _encQueueList != null ? _encQueueList.SelectedIndex : -1;
            if (idx < 0 || idx >= _encoderQueue.Count) return;
            _encoderQueue[idx] = ReadCommandFromEditor();
            RefreshEncoderQueueList();
        }

        private void OnEncoderRemoveCommand(object sender, RoutedEventArgs e)
        {
            int idx = _encQueueList != null ? _encQueueList.SelectedIndex : -1;
            if (idx < 0 || idx >= _encoderQueue.Count) return;
            _encoderQueue.RemoveAt(idx);
            RefreshEncoderQueueList();
        }

        private void OnEncoderClearQueue(object sender, RoutedEventArgs e)
        {
            _encoderQueue.Clear();
            RefreshEncoderQueueList();
        }

        private CompiledProtocolPlan BuildCurrentEncoderPlan(out int parity, out int cpol, out int cpha)
        {
            EncoderProtocolKind kind = SelectedEncoderProtocol();
            string[] roles = ProtocolEncoderEngine.RolesFor(kind);
            var outputs = new int[roles.Length];
            var timers = new int[roles.Length];
            var patCap = new bool[roles.Length];
            bool allWide32 = true;

            for (int r = 0; r < roles.Length; r++)
            {
                int sel = (_encRolePinCombos[r] != null) ? _encRolePinCombos[r].SelectedIndex : -1;
                if (sel < 0 || sel >= _encoderBoardOutputs.Count)
                {
                    outputs[r] = -1;
                    allWide32 = false;
                }
                else
                {
                    PwmOutputInfo p = _encoderBoardOutputs[sel];
                    outputs[r] = sel;
                    timers[r] = p.Timer;
                    patCap[r] = p.PatternCapable;
                    if (!p.Wide32) allWide32 = false;
                }
            }

            double rateHz;
            if (!double.TryParse((_encRateBox != null ? _encRateBox.Text : "115200").Trim(),
                NumberStyles.Float, CultureInfo.InvariantCulture, out rateHz))
            {
                throw new ArgumentException("Invalid Rate / Baud number.");
            }
            parity = _encUartParityCombo != null ? Math.Max(0, _encUartParityCombo.SelectedIndex) : 0;
            int spiMode = _encSpiModeCombo != null ? Math.Max(0, _encSpiModeCombo.SelectedIndex) : 0;
            cpol = (spiMode == 2 || spiMode == 3) ? 1 : 0;
            cpha = (spiMode == 1 || spiMode == 3) ? 1 : 0;

            EncoderRepeatMode repMode = EncoderRepeatMode.SingleShot;
            if (_encRepeatModeCombo != null)
            {
                if (_encRepeatModeCombo.SelectedIndex == 1) repMode = EncoderRepeatMode.BurstCount;
                else if (_encRepeatModeCombo.SelectedIndex == 2) repMode = EncoderRepeatMode.ContinuousLoop;
            }
            int repCount = ParseHexOrInt(_encRepeatCountBox != null ? _encRepeatCountBox.Text : "1", 1);

            double repVal = 0.0;
            if (_encRepeatIntervalBox != null)
            {
                double.TryParse((_encRepeatIntervalBox.Text ?? "0").Trim(),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out repVal);
            }
            if (repVal < 0.0 || double.IsNaN(repVal) || double.IsInfinity(repVal)) repVal = 0.0;
            EncoderTimeUnit repUnit = MapRepeatUnitIndex(_encRepeatUnitCombo != null ? _encRepeatUnitCombo.SelectedIndex : 0);

            return ProtocolEncoderEngine.CompileWithTiming(
                kind, _encoderQueue, rateHz, parity, cpol, cpha,
                repMode, repCount, outputs, timers, patCap,
                allWide32, _timerClockHz, repVal, repUnit);
        }

        private void PaintEncoderPlanOnPreview(CompiledProtocolPlan plan)
        {
            if (plan == null || LaneChart == null || plan.PreviewWords.Length == 0) return;
            int roleCount = plan.Roles.Length;
            var chartWords = new uint[plan.PreviewWords.Length];
            for (int i = 0; i < plan.PreviewWords.Length; i++)
            {
                uint srcW = plan.PreviewWords[i];
                uint mapped = 0u;
                for (int r = 0; r < roleCount; r++)
                {
                    int outIdx = plan.Outputs[r];
                    if (outIdx >= 0 && outIdx < 16 && ((srcW >> r) & 1u) != 0u)
                    {
                        mapped |= (1u << outIdx);
                    }
                }
                chartWords[i] = mapped;
            }

            var vis = new bool[16];
            LaneChart.ClearLaneBadges();
            for (int r = 0; r < roleCount; r++)
            {
                int outIdx = plan.Outputs[r];
                if (outIdx >= 0 && outIdx < 16)
                {
                    vis[outIdx] = true;
                    PwmOutputInfo p = _encoderBoardOutputs[outIdx];
                    LaneChart.SetLaneName(outIdx, p.PinName);
                    LaneChart.SetLaneBadge(outIdx, plan.Roles[r]);
                }
            }
            LaneChart.SetVisibleLanes(vis);
            double spanSec = chartWords.Length / plan.Clock.Fout;
            _previewSpanSeconds = spanSec;
            LaneChart.ShowCapture(chartWords, plan.Clock.Fout);
            LaneChart.SetDataEnd(spanSec, plan.RepeatMode == EncoderRepeatMode.ContinuousLoop ? "LOOP BOUNDARY" : "BURST END (IDLE)");
            LaneChart.SetViewWindow(0.0, LaneChart.MaxViewSeconds > 0 ? LaneChart.MaxViewSeconds : spanSec, false);
        }

        private static string FormatDurationEngineering(double sec)
        {
            if (sec <= 0.0) return "0 \u00b5s";
            if (sec < 1e-3) return (sec * 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " \u00b5s";
            if (sec < 1.0) return (sec * 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " ms";
            return sec.ToString("0.###", CultureInfo.InvariantCulture) + " s";
        }

        private void OnEncoderPreviewAndVerify(object sender, RoutedEventArgs e)
        {
            try
            {
                int parity = 0, cpol = 0, cpha = 0;
                CompiledProtocolPlan plan = BuildCurrentEncoderPlan(out parity, out cpol, out cpha);
                PaintEncoderPlanOnPreview(plan);
                DecoderResult decoded = ProtocolEncoderEngine.VerifyDecodeRoundTrip(plan, parity, cpol, cpha);
                int frames = decoded != null ? decoded.Annotations.Count : 0;
                string sampleFrame = (decoded != null && decoded.Annotations.Count > 0)
                    ? decoded.Annotations[0].Label : "none";
                string engineTag = plan.SingleAtomicDmaBuffer && !plan.PacedRepeat
                    ? "Pure 1-Table Hardware DMA (0% CPU)"
                    : (plan.PacedRepeat
                        ? ("Hybrid HW DMA Burst + Pacer (" + FormatDurationEngineering(plan.SinglePassDurationSeconds)
                            + "/pass, " + plan.EffectiveRepeatRateHz.ToString("0.##", CultureInfo.InvariantCulture) + " Hz)")
                        : "Multi-Segment Hardware DMA");
                _encVerdictText.Text = "\u2713 Compiled " + plan.CommandCount + " cmd(s) -> "
                    + engineTag + " \u00b7 PSC=" + plan.Clock.Psc
                    + ", ARR=" + plan.Clock.Arr + ", bit rate "
                    + plan.ActualBitRateHz.ToString("N1", CultureInfo.InvariantCulture) + " Hz, wire active "
                    + FormatDurationEngineering(plan.ActiveWireDurationSeconds)
                    + (plan.RepeatMode != EncoderRepeatMode.SingleShot
                        ? (", repeat gap " + FormatDurationEngineering(plan.RepeatIntervalSeconds))
                        : "")
                    + ".\nDecoder self-check: " + frames + " annotation(s) \u00b7 first: [" + sampleFrame + "]";
                HintText.Text = "Encoder preview verified with OcsFFT Logic Analyzer decoder (" + frames + " annotations).";
            }
            catch (Exception ex)
            {
                _encVerdictText.Text = "\u26a0 " + ex.Message;
            }
        }

        private void WaitPreciseCancelable(double seconds)
        {
            if (seconds <= 0.0 || _encoderCancel) return;
            Stopwatch sw = Stopwatch.StartNew();
            while (!_encoderCancel)
            {
                double rem = seconds - sw.Elapsed.TotalSeconds;
                if (rem <= 0.0) break;
                if (rem > 0.025)
                {
                    Thread.Sleep(15);
                }
                else if (rem > 0.002)
                {
                    Thread.Sleep(1);
                }
                else
                {
                    Thread.SpinWait(64);
                }
            }
        }

        private bool FireHardwareBurstSegment(EnfDevice board, CompiledProtocolPlan plan, ProtocolBurstSegment seg)
        {
            bool multiWire = plan.Outputs.Length > 1;
            byte syncMask = 0;
            bool syncUsed = false;
            for (int r = 0; r < plan.Outputs.Length; r++)
            {
                int outIdx = plan.Outputs[r];
                bool isNeg = (outIdx >= 0 && outIdx < _encoderBoardOutputs.Count)
                    && _encoderBoardOutputs[outIdx].IsNegative;
                uint[] ccrTable = PwmPatterns.CcrTable(seg.RoleDuties[r], plan.Clock.Arr, isNeg);
                var req = new EnfPwmPatternRequest
                {
                    Output = outIdx,
                    Psc = plan.Clock.Psc,
                    Arr = plan.Clock.Arr,
                    Points = ccrTable.Length,
                    Dtg = -1,
                    Invert = 0,
                    RepeatCount = seg.HardwareRepeatCount,
                    HoldStart = multiWire
                };
                board.SetPwmPatternEx(req, ccrTable);
                if (outIdx >= 0 && outIdx < 8)
                {
                    syncMask |= (byte)(1 << outIdx);
                }
            }
            if (multiWire)
            {
                byte started;
                syncUsed = board.TrySyncStartPwmPatterns(syncMask, out started);
            }
            return syncUsed;
        }

        private void OnEncoderRunHardware(object sender, RoutedEventArgs e)
        {
            if (_encoderRunning)
            {
                _encoderCancel = true;
                _encVerdictText.Text = "Stopping hardware TX sequence\u2026";
                return;
            }
            EnfDevice board = SessionBoard();
            if (board == null || !_hardwareLive)
            {
                _encVerdictText.Text = "\u26a0 No connected STM32H743 board \u2014 click 'Refresh board' above first (Preview & Verify works offline).";
                return;
            }

            CompiledProtocolPlan plan;
            int parity = 0, cpol = 0, cpha = 0;
            try
            {
                plan = BuildCurrentEncoderPlan(out parity, out cpol, out cpha);
                PaintEncoderPlanOnPreview(plan);
            }
            catch (Exception ex)
            {
                _encVerdictText.Text = "\u26a0 " + ex.Message;
                return;
            }

            _activeEncoderOutputs = (int[])plan.Outputs.Clone();
            _encoderRunning = true;
            _encoderCancel = false;
            _encRunBtn.Content = "\u2715 Cancel TX";
            _encVerdictText.Text = "Uploading DMA compare table(s) to STM32H743\u2026";

            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = null;
                bool syncUsed = false;
                long completedPasses = 0;
                try
                {
                    if (!plan.PacedRepeat)
                    {
                        for (int segIdx = 0; segIdx < plan.Segments.Count && !_encoderCancel; segIdx++)
                        {
                            ProtocolBurstSegment seg = plan.Segments[segIdx];
                            syncUsed = FireHardwareBurstSegment(board, plan, seg);
                            if (seg.HardwareRepeatCount == 0)
                            {
                                // Autonomous 100% hardware DMA_CIRCULAR loop running on silicon!
                                break;
                            }
                            double wireSec = (seg.Points * Math.Max(1, seg.HardwareRepeatCount)) / Math.Max(1.0, plan.Clock.Fout);
                            if (seg.PostDelaySeconds > 0.0 || segIdx + 1 < plan.Segments.Count)
                            {
                                WaitPreciseCancelable(wireSec + seg.PostDelaySeconds + 0.0015);
                            }
                        }
                        completedPasses = plan.RepeatMode == EncoderRepeatMode.BurstCount
                            ? plan.RequestedRepeatCount : 1;
                    }
                    else
                    {
                        bool infinite = (plan.RepeatMode == EncoderRepeatMode.ContinuousLoop);
                        int maxPasses = infinite ? int.MaxValue : Math.Max(1, plan.RequestedRepeatCount);
                        Stopwatch uiTick = Stopwatch.StartNew();

                        for (int pass = 0; (infinite || pass < maxPasses) && !_encoderCancel; pass++)
                        {
                            for (int s = 0; s < plan.PassTemplateSegments.Count && !_encoderCancel; s++)
                            {
                                ProtocolBurstSegment seg = plan.PassTemplateSegments[s];
                                syncUsed = FireHardwareBurstSegment(board, plan, seg);
                                double wireSec = (seg.Points * Math.Max(1, seg.HardwareRepeatCount)) / Math.Max(1.0, plan.Clock.Fout);
                                bool hasMoreInPass = (s + 1 < plan.PassTemplateSegments.Count);
                                bool hasNextPass = infinite || (pass + 1 < maxPasses);
                                if (hasMoreInPass || seg.PostDelaySeconds > 0.0)
                                {
                                    WaitPreciseCancelable(wireSec + seg.PostDelaySeconds);
                                }
                                else if (hasNextPass)
                                {
                                    WaitPreciseCancelable(wireSec + plan.TailRepeatWaitSeconds);
                                }
                            }
                            completedPasses++;
                            if (uiTick.ElapsedMilliseconds >= 180)
                            {
                                uiTick.Restart();
                                long snap = completedPasses;
                                double hz = plan.EffectiveRepeatRateHz;
                                Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    if (_encoderRunning && !_encoderCancel)
                                    {
                                        _encVerdictText.Text = "\u25cf Paced Hardware DMA TX active \u2014 Pass #"
                                            + snap.ToString("N0", CultureInfo.InvariantCulture)
                                            + (infinite ? " (\u221e)" : (" / " + maxPasses.ToString("N0", CultureInfo.InvariantCulture)))
                                            + " \u00b7 ~" + hz.ToString("0.##", CultureInfo.InvariantCulture) + " Hz ("
                                            + FormatDurationEngineering(plan.RepeatIntervalSeconds) + " idle gap)";
                                    }
                                }));
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    err = ex.Message;
                }

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _encoderRunning = false;
                    _encRunBtn.Content = "\u25b6 Run Hardware TX";
                    if (err != null)
                    {
                        _encVerdictText.Text = "\u26a0 Hardware TX error: " + err;
                        return;
                    }
                    if (_encoderCancel)
                    {
                        _encVerdictText.Text = "Hardware TX sequence stopped after "
                            + completedPasses.ToString("N0", CultureInfo.InvariantCulture) + " pass(es).";
                        return;
                    }
                    string modeText = plan.RepeatMode == EncoderRepeatMode.ContinuousLoop
                        ? ("Continuous \u221e DMA loop active on silicon (0% CPU, gap "
                            + FormatDurationEngineering(plan.RepeatIntervalSeconds) + ")")
                        : (plan.RepeatMode == EncoderRepeatMode.SingleShot
                            ? "1x Single-Shot hardware DMA burst transmitted & parked idle"
                            : (plan.RequestedRepeatCount + "x Finite Hardware DMA burst transmitted & parked idle (gap "
                                + FormatDurationEngineering(plan.RepeatIntervalSeconds) + ")"));
                    _encVerdictText.Text = "\u2713 " + modeText
                        + (plan.Outputs.Length > 1
                            ? (syncUsed ? " \u00b7 <10 ns CmdPwmSyncStart." : " \u00b7 sequential start (pre-R189 fw).")
                            : ".");
                }));
            });
        }

        private void OnEncoderStopHardware(object sender, RoutedEventArgs e)
        {
            _encoderCancel = true;
            EnfDevice board = SessionBoard();
            if (board == null || !_hardwareLive)
            {
                _encVerdictText.Text = "Stopped (offline).";
                return;
            }
            int stopped = 0;
            for (int i = 0; i < _activeEncoderOutputs.Length; i++)
            {
                try
                {
                    board.SetPwmPatternStop(_activeEncoderOutputs[i]);
                    stopped++;
                }
                catch { }
            }
            _encVerdictText.Text = "Stopped " + stopped + " hardware encoder output(s); pins parked.";
        }
    }
}
