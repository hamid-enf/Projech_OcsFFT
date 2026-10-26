// =====================================================================
// ENF OcsFFT — App / Views / DigitalScopeWindow.Encoders.cs (partial)
// ---------------------------------------------------------------------------
// R189 — Hardware Timer + DMA Protocol Encoder & 64-Command TX Queue Studio
//
// Drives STM32H743 independent timer + DMA2 outputs (TIM5 PH10, TIM1 PA8,
// TIM16 PB8, TIM17 PB9 — leaving the 4th DMA2 stream dedicated to Port H
// Logic Analyzer simultaneous loopback!) with:
//   * 11 bus encoders paired 1-to-1 with LA protocol decoders:
//     UART, Modbus RTU, LIN 2.x, 1-Wire, NEC IR, Manchester, CAN 2.0A Wire,
//     I2C Master, SMBus (+PEC), SPI Master (Mode 0..3), I2S Philips Stereo.
//   * 3 TX modes: 1x Single-Shot, Nx Finite Burst, ∞ Continuous Loop.
//   * Up to 64 queued bus commands compiled into atomic <=4096-pt DMA tables
//     or automatic sequential bursts, with <10 ns multi-wire synchronous
//     timer launch via CmdPwmSyncStart (0x23).
// =====================================================================

using System;
using System.Collections.Generic;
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
        private ListBox _encQueueList;
        private TextBox _encCmdAddrBox;
        private TextBox _encCmdSubBox;
        private CheckBox _encCmdFlagCheck;
        private TextBox _encCmdPayloadBox;
        private TextBox _encCmdGapBox;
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
                Text = "PROTOCOL ENCODER & 64-CMD TX QUEUE (HW TIMER + DMA)",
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

            // 3. Transmission Mode (1x / Nx / ∞)
            var txModeRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) };
            txModeRow.Children.Add(EncLabel("TX Mode:", "1x = single hardware DMA_NORMAL shot then park idle; Nx = exact N repetitions then park; ∞ = continuous hardware DMA_CIRCULAR loop."));
            _encRepeatModeCombo = new ComboBox { MinWidth = 128, FontSize = 11, Margin = new Thickness(0, 0, 8, 0) };
            _encRepeatModeCombo.Items.Add("1x Single-Shot");
            _encRepeatModeCombo.Items.Add("Nx Finite Burst");
            _encRepeatModeCombo.Items.Add("\u221e Continuous Loop");
            _encRepeatModeCombo.SelectedIndex = 0;
            _encRepeatModeCombo.SelectionChanged += delegate
            {
                if (_encRepeatCountBox != null)
                {
                    _encRepeatCountBox.IsEnabled = _encRepeatModeCombo.SelectedIndex == 1;
                }
            };
            txModeRow.Children.Add(_encRepeatModeCombo);

            txModeRow.Children.Add(EncLabel("N:", "Number of burst repetitions in Nx Finite Burst mode (1..10000)."));
            _encRepeatCountBox = new TextBox { MinWidth = 54, Text = "3", FontSize = 11, IsEnabled = false };
            txModeRow.Children.Add(_encRepeatCountBox);
            root.Children.Add(txModeRow);

            // 4. 64-Command TX Queue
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
                Text = "TX COMMAND QUEUE (UP TO 64 COMMANDS)",
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = TryFindResource("Brush.Text") as Brush,
                Margin = new Thickness(0, 0, 0, 4)
            });

            _encQueueList = new ListBox
            {
                Height = 104,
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
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = "I2C/SMBus: Read bit (1); LIN: Enhanced checksum; 1-Wire: append CRC-8."
            };
            editRow1.Children.Add(_encCmdFlagCheck);

            editRow1.Children.Add(EncLabel("Gap:", "Post-command bus-idle ticks before the next queued command."));
            _encCmdGapBox = new TextBox { MinWidth = 40, Text = "8", FontSize = 11 };
            editRow1.Children.Add(_encCmdGapBox);
            qStack.Children.Add(editRow1);

            var editRow2 = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            TextBlock payLbl = EncLabel("Data:", "Hex bytes ('45 4E 46') or ASCII text ('text:Hello\\r\\n').");
            DockPanel.SetDock(payLbl, Dock.Left);
            editRow2.Children.Add(payLbl);
            _encCmdPayloadBox = new TextBox { Text = "text:ENF", FontFamily = new FontFamily("Consolas"), FontSize = 11 };
            editRow2.Children.Add(_encCmdPayloadBox);
            qStack.Children.Add(editRow2);

            var qBtns = new WrapPanel();
            var addBtn = new Button { Content = "+ Add Cmd", MinWidth = 72, Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 4, 0) };
            addBtn.Click += OnEncoderAddCommand;
            qBtns.Children.Add(addBtn);

            var updBtn = new Button { Content = "Update Selected", MinWidth = 96, Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 4, 0) };
            updBtn.Click += OnEncoderUpdateCommand;
            qBtns.Children.Add(updBtn);

            var remBtn = new Button { Content = "Remove", MinWidth = 58, Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 4, 0) };
            remBtn.Click += OnEncoderRemoveCommand;
            qBtns.Children.Add(remBtn);

            var clrBtn = new Button { Content = "Clear", MinWidth = 48, Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 4, 0) };
            clrBtn.Click += OnEncoderClearQueue;
            qBtns.Children.Add(clrBtn);

            var demoBtn = new Button { Content = "Demo Queue", MinWidth = 78, Padding = new Thickness(6, 2, 6, 2) };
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
                ToolTip = "Upload compiled DMA compare table(s) to STM32H743 and fire synchronously (1x / Nx / \u221e)."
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
                Text = "Ready \u2014 pick a protocol, review the TX queue, then Preview or Run Hardware TX."
            };
            root.Children.Add(_encVerdictText);

            return root;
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

            // Preferred distinct DMA-capable timers: PH10 (TIM5) first for 1-wire, then PA8 (TIM1), PB8 (TIM16), PB9 (TIM17)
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
            if (_encCmdGapBox != null) _encCmdGapBox.Text = cmd.PostGapTicks.ToString(CultureInfo.InvariantCulture);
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

        private ProtocolQueueCommand ReadCommandFromEditor()
        {
            int gap = ParseHexOrInt(_encCmdGapBox != null ? _encCmdGapBox.Text : "8", 8);
            if (gap < 2) gap = 2;
            if (gap > 512) gap = 512;
            return new ProtocolQueueCommand
            {
                Address = ParseHexOrInt(_encCmdAddrBox != null ? _encCmdAddrBox.Text : "0x50", 0x50),
                SubCommand = ParseHexOrInt(_encCmdSubBox != null ? _encCmdSubBox.Text : "0x01", 0x01),
                Flag = _encCmdFlagCheck != null && _encCmdFlagCheck.IsChecked == true,
                Payload = _encCmdPayloadBox != null ? (_encCmdPayloadBox.Text ?? "") : "",
                PostGapTicks = gap
            };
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

            return ProtocolEncoderEngine.Compile(
                kind, _encoderQueue, rateHz, parity, cpol, cpha,
                repMode, repCount, outputs, timers, patCap, allWide32, _timerClockHz);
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

        private void OnEncoderPreviewAndVerify(object sender, RoutedEventArgs e)
        {
            try
            {
                int parity, cpol, cpha;
                CompiledProtocolPlan plan = BuildCurrentEncoderPlan(out parity, out cpol, out cpha);
                PaintEncoderPlanOnPreview(plan);
                DecoderResult decoded = ProtocolEncoderEngine.VerifyDecodeRoundTrip(plan, parity, cpol, cpha);
                int frames = decoded != null ? decoded.Annotations.Count : 0;
                string sampleFrame = (decoded != null && decoded.Annotations.Count > 0)
                    ? decoded.Annotations[0].Label : "none";
                _encVerdictText.Text = "\u2713 Compiled " + plan.CommandCount + " cmd(s) -> "
                    + plan.TotalCompiledTicks.ToString("N0", CultureInfo.InvariantCulture) + " DMA ticks ("
                    + plan.Segments.Count + " hw segment(s), PSC=" + plan.Clock.Psc
                    + ", ARR=" + plan.Clock.Arr + ", bit rate "
                    + plan.ActualBitRateHz.ToString("N1", CultureInfo.InvariantCulture) + " Hz, "
                    + (plan.SinglePassDurationSeconds * 1000.0).ToString("0.###", CultureInfo.InvariantCulture) + " ms/pass).\n"
                    + "Decoder self-check: " + frames + " annotation(s) \u00b7 first: [" + sampleFrame + "]";
                HintText.Text = "Encoder preview verified with OcsFFT Logic Analyzer decoder (" + frames + " annotations).";
            }
            catch (Exception ex)
            {
                _encVerdictText.Text = "\u26a0 " + ex.Message;
            }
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
            int parity, cpol, cpha;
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
                try
                {
                    bool multiWire = plan.Outputs.Length > 1;
                    for (int segIdx = 0; segIdx < plan.Segments.Count && !_encoderCancel; segIdx++)
                    {
                        ProtocolBurstSegment seg = plan.Segments[segIdx];
                        byte syncMask = 0;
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

                        if (seg.HardwareRepeatCount == 0)
                        {
                            // Continuous hardware DMA_CIRCULAR loop is now running autonomously on silicon!
                            break;
                        }

                        // Wait for finite burst completion if another segment follows
                        if (segIdx + 1 < plan.Segments.Count)
                        {
                            double segSec = (seg.Points * Math.Max(1, seg.HardwareRepeatCount)) / Math.Max(1.0, plan.Clock.Fout);
                            int waitMs = Math.Max(4, (int)Math.Ceiling(segSec * 1000.0) + 4);
                            int waited = 0;
                            while (waited < waitMs && !_encoderCancel)
                            {
                                int step = Math.Min(20, waitMs - waited);
                                Thread.Sleep(step);
                                waited += step;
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
                        _encVerdictText.Text = "Hardware TX sequence cancelled.";
                        return;
                    }
                    string modeText = plan.RepeatMode == EncoderRepeatMode.ContinuousLoop
                        ? "Continuous \u221e DMA loop active on silicon (0% CPU)"
                        : (plan.RepeatMode == EncoderRepeatMode.SingleShot
                            ? "1x Single-Shot hardware DMA burst transmitted & parked idle"
                            : (plan.RequestedRepeatCount + "x Finite Hardware DMA burst transmitted & parked idle"));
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
