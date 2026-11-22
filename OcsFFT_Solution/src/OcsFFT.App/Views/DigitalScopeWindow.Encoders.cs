// =====================================================================
// ENF OcsFFT — App / Views / DigitalScopeWindow.Encoders.cs (partial)
// ---------------------------------------------------------------------------
// R189 / R189b / R190 — Hardware Timer + DMA Protocol Encoder Studio,
// Responsive Card UI, Live Reference Clock + Bit/Cycle Guide & 64-Cmd Queue
//
// Drives STM32H743 independent timer + DMA2 outputs (TIM5 PH10, TIM1 PA8,
// TIM16 PB8, TIM17 PB9 — leaving the 4th DMA2 stream dedicated to Port H
// Logic Analyzer simultaneous loopback!) with:
//   * 11 bus encoders paired 1-to-1 with LA protocol decoders:
//     UART, Modbus RTU, LIN 2.x, 1-Wire, NEC IR, Manchester, CAN 2.0A Wire,
//     I2C Master, SMBus (+PEC), SPI Master (Mode 0..3), I2S Philips Stereo.
//   * Live Reference Clock (REF CLK) top lane + dashed vertical bit-grid +
//     0/1 bit badges + explicit Byte/Word/Command start-end cycle brackets.
//   * Real-time two-way command editor sync + LA-style pan/zoom navigation
//     across 10..2,000+ character payloads.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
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
        private TextBlock _encRateLabel;
        private StackPanel _encUartFramingCell;
        private StackPanel _encSpiFramingCell;
        private StackPanel _encStdFramingCell;
        private ComboBox _encUartParityCombo;
        private ComboBox _encSpiModeCombo;
        private StackPanel _encPinSelectorsPanel;
        private readonly ComboBox[] _encRolePinCombos = new ComboBox[3];
        private ComboBox _encRepeatModeCombo;
        private TextBox _encRepeatCountBox;
        private TextBox _encRepeatIntervalBox;
        private ComboBox _encRepeatUnitCombo;
        private StackPanel _encRepeatTimingPanel;
        private CheckBox _encShowRefClockCheck;
        private CheckBox _encShowBitGridCheck;
        private CheckBox _encShowBitBadgesCheck;
        private CheckBox _encShowCycleSpansCheck;
        private TextBlock _encQueueHeaderText;
        private ListBox _encQueueList;
        private Grid _encCmdFieldsRow;
        private StackPanel _encAddrCell;
        private TextBlock _encAddrLabel;
        private TextBox _encCmdAddrBox;
        private StackPanel _encSubCell;
        private TextBlock _encSubLabel;
        private TextBox _encCmdSubBox;
        private CheckBox _encCmdFlagCheck;
        private StackPanel _encPayloadCell;
        private TextBlock _encPayloadLabel;
        private TextBox _encCmdPayloadBox;
        private TextBox _encCmdGapBox;
        private ComboBox _encCmdDelayUnitCombo;
        private Button _encRunBtn;
        private Button _encStopBtn;
        private TextBlock _encVerdictText;
        private CompiledProtocolPlan _lastEncoderPlan;
        private int _focusedCommandIndex;
        private int _focusedCycleIndex;
        private TextBlock _encCycleNavText;
        private DispatcherTimer _encLivePreviewTimer;
        private bool _encUiGuard;
        private bool _encTabHooked;
        private int _observedLaneDockIndex = -1;
        private volatile bool _encoderCancel;
        private bool _encoderRunning;
        private bool _encoderContinuousArmed; // worker may exit while board DMA keeps looping
        private int[] _activeEncoderOutputs = new int[0];

        internal bool IsEncoderTabSelected()
        {
            return LaneDock != null && LaneDock.SelectedIndex == 4;
        }

        private void EnsureEncoderTabHook()
        {
            if (_encTabHooked || LaneDock == null) return;
            _encTabHooked = true;
            _observedLaneDockIndex = LaneDock.SelectedIndex;
            // The handler is wired in XAML. This method seeds the state after
            // the chart/Encoder host exist, then adds an independent content
            // visibility observer as a fallback if a routed selector event is
            // swallowed by WPF's nested SelectionChanged event route.
            if (ProtocolEncoderHost != null)
                ProtocolEncoderHost.IsVisibleChanged += OnEncoderHostVisibilityChanged;
        }

        private void HandleLaneDockSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (EncoderChart == null || !ReferenceEquals(sender, LaneDock) || LaneDock == null) return;
            bool dockEvent = ReferenceEquals(e.OriginalSource, LaneDock);
            for (int i = 0; i < e.AddedItems.Count && !dockEvent; i++)
                dockEvent = e.AddedItems[i] is TabItem;
            for (int i = 0; i < e.RemovedItems.Count && !dockEvent; i++)
                dockEvent = e.RemovedItems[i] is TabItem;
            if (!dockEvent) return; // ignore child ComboBox/ListBox selection bubbles
            ProcessLaneDockSelection(LaneDock.SelectedIndex);
        }

        private void OnEncoderHostVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (EncoderChart == null || LaneDock == null || ProtocolEncoderHost == null) return;
            ProcessLaneDockSelection(LaneDock.SelectedIndex);
        }

        private void ProcessLaneDockSelection(int selected)
        {
            if (selected == _observedLaneDockIndex) return;
            int previous = _observedLaneDockIndex;
            _observedLaneDockIndex = selected;

            if (selected == 4)
            {
                // The Rack chart remains populated and retains its exact zoom;
                // Encoder gets its own chart/control set and cannot mutate it.
                LaneChart.Visibility = Visibility.Collapsed;
                LaneZoomBar.Visibility = Visibility.Collapsed;
                EncoderChart.Visibility = Visibility.Visible;
                EncoderZoomBar.Visibility = Visibility.Visible;
                RefreshEncoderLivePreview(true);
            }
            else if (previous == 4)
            {
                if (_encLivePreviewTimer != null) _encLivePreviewTimer.Stop();
                EncoderChart.Visibility = Visibility.Collapsed;
                EncoderZoomBar.Visibility = Visibility.Collapsed;
                LaneChart.Visibility = Visibility.Visible;
                LaneZoomBar.Visibility = Visibility.Visible;
            }
        }

        private void ResetEncodersFor(List<PwmOutputInfo> outputs)
        {
            _encoderBoardOutputs = outputs ?? new List<PwmOutputInfo>();
            EnsureEncoderTabHook();
            if (_encLivePreviewTimer == null)
            {
                _encLivePreviewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) };
                _encLivePreviewTimer.Tick += delegate
                {
                    _encLivePreviewTimer.Stop();
                    if (IsEncoderTabSelected())
                    {
                        RefreshEncoderLivePreview(true);
                    }
                };
            }
            if (ProtocolEncoderHost == null) return;
            ProtocolEncoderHost.Content = BuildEncoderStudioTab();
            LoadDefaultEncoderPreset(EncoderProtocolKind.Uart);
        }

        private void ScheduleEncoderLivePreview()
        {
            if (_encUiGuard || _encLivePreviewTimer == null || !IsEncoderTabSelected()) return;
            _encLivePreviewTimer.Stop();
            _encLivePreviewTimer.Start();
        }

        private static Border MakeEncoderCard(string title, string badgeText, out TextBlock badgeOut)
        {
            badgeOut = null;
            var outer = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x32, 0x39, 0x4A)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(7, 6, 7, 7),
                Margin = new Thickness(0, 0, 0, 7),
                Background = new SolidColorBrush(Color.FromRgb(0x18, 0x1C, 0x25))
            };
            var stack = new StackPanel();
            var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            if (badgeText != null)
            {
                var b = new TextBlock
                {
                    Text = badgeText,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 9.5,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x7E, 0xE7, 0x87)),
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(b, Dock.Right);
                hdr.Children.Add(b);
                badgeOut = b;
            }
            hdr.Children.Add(new TextBlock
            {
                Text = title,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x6C, 0xC6, 0xFF)),
                VerticalAlignment = VerticalAlignment.Center
            });
            stack.Children.Add(hdr);
            outer.Child = stack;
            return outer;
        }

        private UIElement BuildEncoderStudioTab()
        {
            var root = new StackPanel();

            // ==================== CARD 1: BUS, FRAMING & HARDWARE PINS ====================
            TextBlock unusedBadge;
            Border busCard = MakeEncoderCard("1 \u00b7 PROTOCOL & HARDWARE PINS", "240 MHz DMA", out unusedBadge);
            var busStack = (StackPanel)busCard.Child;

            _encProtoCombo = new ComboBox
            {
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 0, 5),
                ToolTip = "Select 1-wire, 2-wire, or 3-wire digital protocol compiled to STM32H743 Timer+DMA2."
            };
            foreach (EncoderProtocolKind k in Enum.GetValues(typeof(EncoderProtocolKind)))
            {
                _encProtoCombo.Items.Add(ProtocolEncoderEngine.DisplayName(k));
            }
            _encProtoCombo.SelectedIndex = 0;
            _encProtoCombo.SelectionChanged += OnEncoderProtocolChanged;
            busStack.Children.Add(_encProtoCombo);

            var rateFramingGrid = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            rateFramingGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rateFramingGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            rateFramingGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var rateCell = new StackPanel();
            _encRateLabel = EncFieldCaption("Bit Rate / Baud (Hz)");
            rateCell.Children.Add(_encRateLabel);
            _encRateBox = new TextBox { Text = "115200", FontFamily = new FontFamily("Consolas"), FontSize = 11, Padding = new Thickness(4, 2, 4, 2) };
            _encRateBox.TextChanged += delegate { ScheduleEncoderLivePreview(); };
            rateCell.Children.Add(_encRateBox);
            Grid.SetColumn(rateCell, 0);
            rateFramingGrid.Children.Add(rateCell);

            _encUartFramingCell = new StackPanel();
            _encUartFramingCell.Children.Add(EncFieldCaption("UART Parity"));
            _encUartParityCombo = new ComboBox { FontSize = 11 };
            _encUartParityCombo.Items.Add("8N1 (None)");
            _encUartParityCombo.Items.Add("8E1 (Even)");
            _encUartParityCombo.Items.Add("8O1 (Odd)");
            _encUartParityCombo.SelectedIndex = 0;
            _encUartParityCombo.SelectionChanged += delegate { ScheduleEncoderLivePreview(); };
            _encUartFramingCell.Children.Add(_encUartParityCombo);
            Grid.SetColumn(_encUartFramingCell, 2);
            rateFramingGrid.Children.Add(_encUartFramingCell);

            _encSpiFramingCell = new StackPanel { Visibility = Visibility.Collapsed };
            _encSpiFramingCell.Children.Add(EncFieldCaption("SPI Clock Mode"));
            _encSpiModeCombo = new ComboBox { FontSize = 11 };
            _encSpiModeCombo.Items.Add("Mode 0 (0,0)");
            _encSpiModeCombo.Items.Add("Mode 1 (0,1)");
            _encSpiModeCombo.Items.Add("Mode 2 (1,0)");
            _encSpiModeCombo.Items.Add("Mode 3 (1,1)");
            _encSpiModeCombo.SelectedIndex = 0;
            _encSpiModeCombo.SelectionChanged += delegate { ScheduleEncoderLivePreview(); };
            _encSpiFramingCell.Children.Add(_encSpiModeCombo);
            Grid.SetColumn(_encSpiFramingCell, 2);
            rateFramingGrid.Children.Add(_encSpiFramingCell);

            _encStdFramingCell = new StackPanel { Visibility = Visibility.Collapsed };
            _encStdFramingCell.Children.Add(EncFieldCaption("Bus Standard"));
            _encStdFramingCell.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x21, 0x27, 0x34)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x36, 0x41, 0x56)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(5, 3, 5, 3),
                Child = new TextBlock
                {
                    Text = "Auto CRC / Sync",
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xB0, 0xCC))
                }
            });
            Grid.SetColumn(_encStdFramingCell, 2);
            rateFramingGrid.Children.Add(_encStdFramingCell);
            busStack.Children.Add(rateFramingGrid);

            _encPinSelectorsPanel = new StackPanel();
            busStack.Children.Add(_encPinSelectorsPanel);
            root.Children.Add(busCard);

            // ==================== CARD 2: TX REPEAT & TIMING ====================
            Border repCard = MakeEncoderCard("2 \u00b7 TX MODE & REPEAT TIMING", null, out unusedBadge);
            var repStack = (StackPanel)repCard.Child;

            var txModeGrid = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            txModeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            txModeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            txModeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });

            var modeCol = new StackPanel();
            modeCol.Children.Add(EncFieldCaption("Transmission Mode"));
            _encRepeatModeCombo = new ComboBox { FontSize = 11 };
            _encRepeatModeCombo.Items.Add("1x Single-Shot");
            _encRepeatModeCombo.Items.Add("Nx Finite Burst");
            _encRepeatModeCombo.Items.Add("\u221e Continuous Loop");
            _encRepeatModeCombo.SelectedIndex = 0;
            _encRepeatModeCombo.SelectionChanged += delegate
            {
                SyncEncoderRepeatUiState();
                ScheduleEncoderLivePreview();
            };
            modeCol.Children.Add(_encRepeatModeCombo);
            Grid.SetColumn(modeCol, 0);
            txModeGrid.Children.Add(modeCol);

            var countCol = new StackPanel();
            countCol.Children.Add(EncFieldCaption("Burst N"));
            _encRepeatCountBox = new TextBox
            {
                Text = "5",
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                Padding = new Thickness(4, 2, 4, 2),
                IsEnabled = false
            };
            _encRepeatCountBox.TextChanged += delegate { ScheduleEncoderLivePreview(); };
            countCol.Children.Add(_encRepeatCountBox);
            Grid.SetColumn(countCol, 2);
            txModeGrid.Children.Add(countCol);
            repStack.Children.Add(txModeGrid);

            _encRepeatTimingPanel = new StackPanel { IsEnabled = false, Opacity = 0.52 };
            _encRepeatTimingPanel.Children.Add(EncFieldCaption("Repeat Idle Gap / Rate (between passes)"));
            var repInputGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            repInputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            repInputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            repInputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) });

            _encRepeatIntervalBox = new TextBox { Text = "0", FontFamily = new FontFamily("Consolas"), FontSize = 11, Padding = new Thickness(4, 2, 4, 2) };
            _encRepeatIntervalBox.TextChanged += delegate { ScheduleEncoderLivePreview(); };
            Grid.SetColumn(_encRepeatIntervalBox, 0);
            repInputGrid.Children.Add(_encRepeatIntervalBox);

            _encRepeatUnitCombo = new ComboBox { FontSize = 11 };
            _encRepeatUnitCombo.Items.Add("ms");
            _encRepeatUnitCombo.Items.Add("\u00b5s");
            _encRepeatUnitCombo.Items.Add("s");
            _encRepeatUnitCombo.Items.Add("Hz (rep/s)");
            _encRepeatUnitCombo.Items.Add("ticks");
            _encRepeatUnitCombo.SelectedIndex = 0;
            _encRepeatUnitCombo.SelectionChanged += delegate { ScheduleEncoderLivePreview(); };
            Grid.SetColumn(_encRepeatUnitCombo, 2);
            repInputGrid.Children.Add(_encRepeatUnitCombo);
            _encRepeatTimingPanel.Children.Add(repInputGrid);

            var repChips = new UniformGrid { Columns = 5 };
            repChips.Children.Add(MakeRepeatPresetChip("Max", "0", 0));
            repChips.Children.Add(MakeRepeatPresetChip("500\u00b5s", "500", 1));
            repChips.Children.Add(MakeRepeatPresetChip("10ms", "10", 0));
            repChips.Children.Add(MakeRepeatPresetChip("100ms", "100", 0));
            repChips.Children.Add(MakeRepeatPresetChip("10Hz", "10", 3));
            _encRepeatTimingPanel.Children.Add(repChips);
            repStack.Children.Add(_encRepeatTimingPanel);
            root.Children.Add(repCard);

            // ==================== CARD 3: CHART REFERENCE CLOCK & BIT GUIDE ====================
            Border guideCard = MakeEncoderCard("3 \u00b7 CHART GUIDE & NAVIGATION", "LA PAN/ZOOM", out unusedBadge);
            var guideStack = (StackPanel)guideCard.Child;

            var toggleGrid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 5) };
            _encShowRefClockCheck = MakeGuideToggle("Ref Clock Lane", true, "Show top REF CLK bit-slot reference trace (Encoder preview only).");
            _encShowBitGridCheck = MakeGuideToggle("Dashed Bit Grid", true, "Draw vertical dashed lines on every bit cell boundary.");
            _encShowBitBadgesCheck = MakeGuideToggle("0 / 1 Bit Badges", true, "Label every bit slot (0, 1, S, Sp, ACK, STF) when zoomed in.");
            _encShowCycleSpansCheck = MakeGuideToggle("Byte / Word Spans", true, "Mark exact Start & End boundaries of every byte/word/CRC.");
            toggleGrid.Children.Add(_encShowRefClockCheck);
            toggleGrid.Children.Add(_encShowBitGridCheck);
            toggleGrid.Children.Add(_encShowBitBadgesCheck);
            toggleGrid.Children.Add(_encShowCycleSpansCheck);
            guideStack.Children.Add(toggleGrid);

            var navGrid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 3) };
            var fitAllBtn = MakeCompactBtn("Fit All", "Zoom chart out to show all queued commands.");
            fitAllBtn.Click += delegate { if (EncoderChart != null) EncoderChart.ZoomExtents(); };
            navGrid.Children.Add(fitAllBtn);

            var prevCmdBtn = MakeCompactBtn("\u25c0 Cmd", "Focus previous command on waveform chart.");
            prevCmdBtn.Click += delegate { FocusCommandOnChart(_focusedCommandIndex - 1); };
            navGrid.Children.Add(prevCmdBtn);

            var nextCmdBtn = MakeCompactBtn("Cmd \u25b6", "Focus next command on waveform chart.");
            nextCmdBtn.Click += delegate { FocusCommandOnChart(_focusedCommandIndex + 1); };
            navGrid.Children.Add(nextCmdBtn);

            var zoomByteBtn = MakeCompactBtn("1st Byte", "Zoom directly into the first byte/word to inspect individual 0/1 bits and REF CLK.");
            zoomByteBtn.Click += delegate { ZoomToFirstByteCycle(); };
            navGrid.Children.Add(zoomByteBtn);
            guideStack.Children.Add(navGrid);

            var cycleNavGrid = new UniformGrid { Columns = 3 };
            var prevCycleBtn = MakeCompactBtn("\u25c0 Byte / Cycle", "Focus the previous protocol byte, word, CAN field, or symbol on the waveform.");
            prevCycleBtn.Click += delegate { FocusCycleOnChart(_focusedCycleIndex - 1); };
            cycleNavGrid.Children.Add(prevCycleBtn);
            _encCycleNavText = new TextBlock
            {
                Text = "Cycle —",
                FontFamily = new FontFamily("Consolas"),
                FontSize = 9.3,
                Foreground = new SolidColorBrush(Color.FromRgb(0xA9, 0xB8, 0xCC)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            cycleNavGrid.Children.Add(_encCycleNavText);
            var nextCycleBtn = MakeCompactBtn("Byte / Cycle \u25b6", "Focus the next protocol byte, word, CAN field, or symbol on the waveform.");
            nextCycleBtn.Click += delegate { FocusCycleOnChart(_focusedCycleIndex + 1); };
            cycleNavGrid.Children.Add(nextCycleBtn);
            guideStack.Children.Add(cycleNavGrid);
            root.Children.Add(guideCard);

            // ==================== CARD 4: TIMED 64-CMD TX QUEUE ====================
            Border qCard = MakeEncoderCard("4 \u00b7 TX COMMAND QUEUE", "1 / 64", out _encQueueHeaderText);
            var qStack = (StackPanel)qCard.Child;

            var qTopActions = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 5) };
            var demoBtn = MakeCompactBtn("\u21ba Load Demo Preset", "Reset queue to protocol's verified golden demo commands.");
            demoBtn.Click += delegate { LoadDefaultEncoderPreset(SelectedEncoderProtocol()); };
            qTopActions.Children.Add(demoBtn);

            var clrBtn = MakeCompactBtn("\u2715 Clear Queue", "Remove all commands from the TX queue.");
            clrBtn.Click += OnEncoderClearQueue;
            qTopActions.Children.Add(clrBtn);
            qStack.Children.Add(qTopActions);

            _encQueueList = new ListBox
            {
                Height = 96,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10.5,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 0, 6)
            };
            _encQueueList.SelectionChanged += OnEncoderQueueSelectionChanged;
            _encQueueList.MouseDoubleClick += delegate
            {
                if (_encQueueList.SelectedIndex >= 0) FocusCommandOnChart(_encQueueList.SelectedIndex);
            };
            qStack.Children.Add(_encQueueList);

            // Protocol-adaptive Address / SubCommand / Flag row
            _encCmdFieldsRow = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            _encCmdFieldsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _encCmdFieldsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            _encCmdFieldsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _encAddrCell = new StackPanel();
            _encAddrLabel = EncFieldCaption("Addr / ID (Hex)");
            _encAddrCell.Children.Add(_encAddrLabel);
            _encCmdAddrBox = new TextBox { Text = "0x50", FontFamily = new FontFamily("Consolas"), FontSize = 11, Padding = new Thickness(4, 2, 4, 2) };
            _encCmdAddrBox.TextChanged += OnEditorFieldLiveEdited;
            _encAddrCell.Children.Add(_encCmdAddrBox);
            Grid.SetColumn(_encAddrCell, 0);
            _encCmdFieldsRow.Children.Add(_encAddrCell);

            _encSubCell = new StackPanel();
            _encSubLabel = EncFieldCaption("Cmd / Fn (Hex)");
            _encSubCell.Children.Add(_encSubLabel);
            _encCmdSubBox = new TextBox { Text = "0x01", FontFamily = new FontFamily("Consolas"), FontSize = 11, Padding = new Thickness(4, 2, 4, 2) };
            _encCmdSubBox.TextChanged += OnEditorFieldLiveEdited;
            _encSubCell.Children.Add(_encCmdSubBox);
            Grid.SetColumn(_encSubCell, 2);
            _encCmdFieldsRow.Children.Add(_encSubCell);
            qStack.Children.Add(_encCmdFieldsRow);

            _encCmdFlagCheck = new CheckBox
            {
                Content = "Read (R/W=1)",
                FontSize = 10.5,
                Margin = new Thickness(0, 0, 0, 5),
                Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xD4, 0xE6))
            };
            _encCmdFlagCheck.Checked += OnEditorFieldLiveEdited;
            _encCmdFlagCheck.Unchecked += OnEditorFieldLiveEdited;
            qStack.Children.Add(_encCmdFlagCheck);

            // Payload box (supports 10..2,000+ chars with clean wrap!)
            _encPayloadCell = new StackPanel { Margin = new Thickness(0, 0, 0, 5) };
            _encPayloadLabel = EncFieldCaption("Payload (ASCII text or 'hex:45 4E 46')");
            _encPayloadCell.Children.Add(_encPayloadLabel);
            _encCmdPayloadBox = new TextBox
            {
                Text = "text:ENF\\r\\n",
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                Padding = new Thickness(4, 3, 4, 3),
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 68,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            _encCmdPayloadBox.TextChanged += OnEditorFieldLiveEdited;
            _encPayloadCell.Children.Add(_encCmdPayloadBox);
            qStack.Children.Add(_encPayloadCell);

            // Per-Command Post Delay
            qStack.Children.Add(EncFieldCaption("Post-Command Idle Delay (before next cmd)"));
            var cmdDelayGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            cmdDelayGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cmdDelayGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            cmdDelayGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });

            _encCmdGapBox = new TextBox { Text = "100", FontFamily = new FontFamily("Consolas"), FontSize = 11, Padding = new Thickness(4, 2, 4, 2) };
            _encCmdGapBox.TextChanged += OnEditorFieldLiveEdited;
            Grid.SetColumn(_encCmdGapBox, 0);
            cmdDelayGrid.Children.Add(_encCmdGapBox);

            _encCmdDelayUnitCombo = new ComboBox { FontSize = 11 };
            _encCmdDelayUnitCombo.Items.Add("\u00b5s");
            _encCmdDelayUnitCombo.Items.Add("ms");
            _encCmdDelayUnitCombo.Items.Add("s");
            _encCmdDelayUnitCombo.Items.Add("ticks");
            _encCmdDelayUnitCombo.SelectedIndex = 0;
            _encCmdDelayUnitCombo.SelectionChanged += OnEditorFieldLiveEdited;
            Grid.SetColumn(_encCmdDelayUnitCombo, 2);
            cmdDelayGrid.Children.Add(_encCmdDelayUnitCombo);
            qStack.Children.Add(cmdDelayGrid);

            var dlyChips = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 6) };
            dlyChips.Children.Add(MakeCmdDelayPresetChip("50\u00b5s", "50", 0));
            dlyChips.Children.Add(MakeCmdDelayPresetChip("1ms", "1", 1));
            dlyChips.Children.Add(MakeCmdDelayPresetChip("10ms", "10", 1));
            dlyChips.Children.Add(MakeCmdDelayPresetChip("50ms", "50", 1));
            qStack.Children.Add(dlyChips);

            // Responsive 5-column UniformGrid Queue Toolbar — never breaks or scrambles at narrow widths!
            var qBtns = new UniformGrid { Columns = 5 };
            var addBtn = MakeCompactBtn("+ Cmd", "Append a new command to the TX queue.");
            addBtn.Click += OnEncoderAddCommand;
            qBtns.Children.Add(addBtn);

            var dupBtn = MakeCompactBtn("Clone", "Duplicate the selected command.");
            dupBtn.Click += OnEncoderCloneCommand;
            qBtns.Children.Add(dupBtn);

            var upBtn = MakeCompactBtn("\u2191 Up", "Move selected command earlier in TX queue.");
            upBtn.Click += delegate { MoveSelectedEncoderCommand(-1); };
            qBtns.Children.Add(upBtn);

            var dnBtn = MakeCompactBtn("\u2193 Dn", "Move selected command later in TX queue.");
            dnBtn.Click += delegate { MoveSelectedEncoderCommand(+1); };
            qBtns.Children.Add(dnBtn);

            var remBtn = MakeCompactBtn("\u2212 Del", "Remove selected command from TX queue.");
            remBtn.Click += OnEncoderRemoveCommand;
            qBtns.Children.Add(remBtn);
            qStack.Children.Add(qBtns);
            root.Children.Add(qCard);

            // ==================== CARD 5: VERIFY & HARDWARE TX TRANSPORT ====================
            Border txCard = MakeEncoderCard("5 \u00b7 PREVIEW, VERIFY & HARDWARE TX", null, out unusedBadge);
            var txStack = (StackPanel)txCard.Child;

            var actionGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.72, GridUnitType.Star) });

            var previewBtn = new Button
            {
                Content = "\u2713 Verify",
                FontSize = 11,
                Padding = new Thickness(4, 5, 4, 5),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ToolTip = "Compile exact 240 MHz timer+DMA tables, render Reference Clock + Bit/Byte guide, and verify round-trip with OcsFFT's Logic Analyzer protocol decoder."
            };
            previewBtn.Click += OnEncoderPreviewAndVerify;
            Grid.SetColumn(previewBtn, 0);
            actionGrid.Children.Add(previewBtn);

            _encRunBtn = new Button
            {
                Content = "\u25b6 Run TX",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(4, 5, 4, 5),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ToolTip = "Upload compiled DMA compare table(s) to STM32H743 and fire synchronously (1x / Nx / \u221e)."
            };
            _encRunBtn.Click += OnEncoderRunHardware;
            Grid.SetColumn(_encRunBtn, 2);
            actionGrid.Children.Add(_encRunBtn);

            _encStopBtn = new Button
            {
                Content = "\u25a0 Stop",
                FontSize = 11,
                Padding = new Thickness(4, 5, 4, 5),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ToolTip = "Stop running hardware encoder DMA timer(s) and park wires cleanly."
            };
            _encStopBtn.Click += OnEncoderStopHardware;
            Grid.SetColumn(_encStopBtn, 4);
            actionGrid.Children.Add(_encStopBtn);
            txStack.Children.Add(actionGrid);

            _encVerdictText = new TextBlock
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(0xC9, 0xD8, 0xEB)),
                Text = "Ready \u2014 edits sync live to the waveform preview & protocol decoder."
            };
            txStack.Children.Add(_encVerdictText);
            root.Children.Add(txCard);

            return root;
        }

        private CheckBox MakeGuideToggle(string label, bool defaultOn, string tip)
        {
            var cb = new CheckBox
            {
                Content = label,
                IsChecked = defaultOn,
                FontSize = 10,
                Margin = new Thickness(0, 0, 4, 3),
                Foreground = new SolidColorBrush(Color.FromRgb(0xC6, 0xD2, 0xE4)),
                ToolTip = tip
            };
            cb.Checked += delegate
            {
                if (!_encUiGuard) RefreshEncoderLivePreview(true);
            };
            cb.Unchecked += delegate
            {
                if (!_encUiGuard) RefreshEncoderLivePreview(true);
            };
            return cb;
        }

        private static Button MakeCompactBtn(string text, string tip)
        {
            return new Button
            {
                Content = text,
                FontSize = 10,
                Padding = new Thickness(3, 3, 3, 3),
                Margin = new Thickness(1.5, 0, 1.5, 0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ToolTip = tip
            };
        }

        private static TextBlock EncFieldCaption(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 9.8,
                Foreground = new SolidColorBrush(Color.FromRgb(0x93, 0xA4, 0xBE)),
                Margin = new Thickness(0, 0, 0, 2)
            };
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
                _encRepeatTimingPanel.Opacity = active ? 1.0 : 0.52;
            }
        }

        private void SyncProtocolSpecificFieldVisibility(EncoderProtocolKind kind)
        {
            if (_encUartFramingCell != null)
                _encUartFramingCell.Visibility = kind == EncoderProtocolKind.Uart ? Visibility.Visible : Visibility.Collapsed;
            if (_encSpiFramingCell != null)
                _encSpiFramingCell.Visibility = kind == EncoderProtocolKind.Spi ? Visibility.Visible : Visibility.Collapsed;
            if (_encStdFramingCell != null)
                _encStdFramingCell.Visibility = (kind != EncoderProtocolKind.Uart && kind != EncoderProtocolKind.Spi)
                    ? Visibility.Visible : Visibility.Collapsed;

            if (_encRateBox != null)
            {
                _encRateBox.IsEnabled = (kind != EncoderProtocolKind.NecIr);
            }
            if (_encRateLabel != null)
            {
                switch (kind)
                {
                    case EncoderProtocolKind.Uart:
                    case EncoderProtocolKind.ModbusRtu:
                    case EncoderProtocolKind.Lin:
                        _encRateLabel.Text = "Baud Rate (bps)"; break;
                    case EncoderProtocolKind.I2c:
                    case EncoderProtocolKind.Smbus:
                    case EncoderProtocolKind.Spi:
                    case EncoderProtocolKind.I2s:
                        _encRateLabel.Text = "Clock Rate (Hz)"; break;
                    case EncoderProtocolKind.OneWire:
                        _encRateLabel.Text = "Slot Carrier (100kHz)"; break;
                    case EncoderProtocolKind.NecIr:
                        _encRateLabel.Text = "Fixed 560 \u00b5s NEC"; break;
                    default:
                        _encRateLabel.Text = "Bit Rate (bps)"; break;
                }
            }

            bool hasAddr = kind == EncoderProtocolKind.I2c
                || kind == EncoderProtocolKind.Smbus
                || kind == EncoderProtocolKind.ModbusRtu
                || kind == EncoderProtocolKind.Lin
                || kind == EncoderProtocolKind.CanWire
                || kind == EncoderProtocolKind.NecIr;
            bool hasSub = kind == EncoderProtocolKind.Smbus
                || kind == EncoderProtocolKind.ModbusRtu
                || kind == EncoderProtocolKind.NecIr;

            if (_encCmdFieldsRow != null)
                _encCmdFieldsRow.Visibility = (hasAddr || hasSub) ? Visibility.Visible : Visibility.Collapsed;
            if (_encAddrCell != null)
                _encAddrCell.Visibility = hasAddr ? Visibility.Visible : Visibility.Collapsed;
            if (_encSubCell != null)
                _encSubCell.Visibility = hasSub ? Visibility.Visible : Visibility.Collapsed;

            if (_encAddrLabel != null)
            {
                if (kind == EncoderProtocolKind.I2c || kind == EncoderProtocolKind.Smbus) _encAddrLabel.Text = "7-Bit Addr (Hex)";
                else if (kind == EncoderProtocolKind.ModbusRtu) _encAddrLabel.Text = "Slave ID (Hex)";
                else if (kind == EncoderProtocolKind.Lin) _encAddrLabel.Text = "6-Bit Frame ID";
                else if (kind == EncoderProtocolKind.CanWire) _encAddrLabel.Text = "11-Bit CAN ID";
                else if (kind == EncoderProtocolKind.NecIr) _encAddrLabel.Text = "NEC Addr (Hex)";
            }
            if (_encSubLabel != null)
            {
                if (kind == EncoderProtocolKind.ModbusRtu) _encSubLabel.Text = "Function Code";
                else if (kind == EncoderProtocolKind.Smbus) _encSubLabel.Text = "Command Byte";
                else if (kind == EncoderProtocolKind.NecIr) _encSubLabel.Text = "NEC Cmd Byte";
            }

            if (_encCmdFlagCheck != null)
            {
                if (kind == EncoderProtocolKind.I2c || kind == EncoderProtocolKind.Smbus)
                {
                    _encCmdFlagCheck.Visibility = Visibility.Visible;
                    _encCmdFlagCheck.Content = "Read Transaction (R/W = 1)";
                }
                else if (kind == EncoderProtocolKind.Lin)
                {
                    _encCmdFlagCheck.Visibility = Visibility.Visible;
                    _encCmdFlagCheck.Content = "Enhanced Checksum (LIN 2.x)";
                }
                else if (kind == EncoderProtocolKind.OneWire)
                {
                    _encCmdFlagCheck.Visibility = Visibility.Visible;
                    _encCmdFlagCheck.Content = "Append Dallas CRC-8 Byte";
                }
                else
                {
                    _encCmdFlagCheck.Visibility = Visibility.Collapsed;
                }
            }

            if (_encPayloadCell != null)
            {
                _encPayloadCell.Visibility = (kind == EncoderProtocolKind.NecIr) ? Visibility.Collapsed : Visibility.Visible;
            }
            if (_encPayloadLabel != null)
            {
                if (kind == EncoderProtocolKind.Uart)
                    _encPayloadLabel.Text = "UART Text / Hex (e.g. Hello\\r\\n or hex:45 4E 46)";
                else if (kind == EncoderProtocolKind.I2s)
                    _encPayloadLabel.Text = "16-Bit Stereo Bytes (e.g. 12 34 56 78)";
                else
                    _encPayloadLabel.Text = "Data Bytes Hex (e.g. 00 42 A5 or text:ENF)";
            }
        }

        private Button MakeRepeatPresetChip(string label, string valText, int unitIndex)
        {
            var b = MakeCompactBtn(label, "Set repeat interval / rate preset.");
            b.FontSize = 9.5;
            b.Click += delegate
            {
                _encUiGuard = true;
                if (_encRepeatIntervalBox != null) _encRepeatIntervalBox.Text = valText;
                if (_encRepeatUnitCombo != null && unitIndex >= 0 && unitIndex < _encRepeatUnitCombo.Items.Count)
                {
                    _encRepeatUnitCombo.SelectedIndex = unitIndex;
                }
                _encUiGuard = false;
                ScheduleEncoderLivePreview();
            };
            return b;
        }

        private Button MakeCmdDelayPresetChip(string label, string valText, int unitIndex)
        {
            var b = MakeCompactBtn(label, "Set post-command bus-idle delay preset.");
            b.FontSize = 9.5;
            b.Click += delegate
            {
                _encUiGuard = true;
                if (_encCmdGapBox != null) _encCmdGapBox.Text = valText;
                if (_encCmdDelayUnitCombo != null && unitIndex >= 0 && unitIndex < _encCmdDelayUnitCombo.Items.Count)
                {
                    _encCmdDelayUnitCombo.SelectedIndex = unitIndex;
                }
                _encUiGuard = false;
                SyncEditorToSelectedQueueCommand();
                ScheduleEncoderLivePreview();
            };
            return b;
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
            SyncProtocolSpecificFieldVisibility(kind);
            if (_encRateBox != null)
            {
                _encRateBox.Text = ProtocolEncoderEngine.DefaultRateFor(kind)
                    .ToString("0.###", CultureInfo.InvariantCulture);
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
            _focusedCommandIndex = 0;
            _focusedCycleIndex = 0;
            _encUiGuard = false;
            if (IsEncoderTabSelected())
            {
                RefreshEncoderLivePreview(false);
            }
        }

        private void RebuildEncoderPinSelectors(EncoderProtocolKind kind)
        {
            if (_encPinSelectorsPanel == null) return;
            _encPinSelectorsPanel.Children.Clear();
            string[] roles = ProtocolEncoderEngine.RolesFor(kind);

            EnfDevice board = _hardwareLive ? SessionBoard() : null;
            EnfEncoderCaps caps = board != null ? board.NegotiatedEncoderCaps : null;
            bool sharedTim1 = caps != null && caps.SupportsSharedTim1;
            int[] preferredTimers = roles.Length == 1
                ? new[] { 5, 1, 16, 17 }
                : (sharedTim1 ? new[] { 1, 1, 1, 16, 17, 5 }
                              : new[] { 1, 16, 17, 5 });

            var usedTimers = new HashSet<int>();
            var usedChannels = new HashSet<int>();
            for (int r = 0; r < roles.Length; r++)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var lbl = new TextBlock
                {
                    Text = roles[r] + " Pin:",
                    FontSize = 10.2,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xC4, 0xD8)),
                    ToolTip = "Hardware timer + DMA output pin for wire role " + roles[r] + "."
                };
                Grid.SetColumn(lbl, 0);
                row.Children.Add(lbl);

                var cb = new ComboBox { FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch };
                int defaultSel = 0;
                int chosenTimer = -1;

                for (int i = 0; i < _encoderBoardOutputs.Count; i++)
                {
                    PwmOutputInfo p = _encoderBoardOutputs[i];
                    string tag = p.PatternCapable ? " [DMA]" : " [PWM]";
                    cb.Items.Add("#" + i.ToString(CultureInfo.InvariantCulture) + " " + p.PinName
                        + " (TIM" + p.Timer.ToString(CultureInfo.InvariantCulture)
                        + "_CH" + p.Channel.ToString(CultureInfo.InvariantCulture)
                        + (p.IsNegative ? "N" : "") + ")" + tag);
                }

                for (int pt = 0; pt < preferredTimers.Length && chosenTimer < 0; pt++)
                {
                    int wantTim = preferredTimers[pt];
                    if (usedTimers.Contains(wantTim) && !(sharedTim1 && wantTim == 1)) continue;
                    for (int i = 0; i < _encoderBoardOutputs.Count; i++)
                    {
                        PwmOutputInfo p = _encoderBoardOutputs[i];
                        int channelKey = (p.Timer << 8) | p.Channel;
                        if (p.PatternCapable && (sharedTim1 || !p.IsNegative)
                            && p.Timer == wantTim && !usedChannels.Contains(channelKey))
                        {
                            defaultSel = i;
                            chosenTimer = p.Timer;
                            usedTimers.Add(p.Timer);
                            usedChannels.Add(channelKey);
                            break;
                        }
                    }
                }
                if (cb.Items.Count > 0) cb.SelectedIndex = defaultSel;
                cb.SelectionChanged += delegate
                {
                    if (!_encUiGuard) ScheduleEncoderLivePreview();
                };
                _encRolePinCombos[r] = cb;
                Grid.SetColumn(cb, 1);
                row.Children.Add(cb);
                _encPinSelectorsPanel.Children.Add(row);
            }
        }

        private void RefreshEncoderQueueList()
        {
            if (_encQueueList == null) return;
            EncoderProtocolKind kind = SelectedEncoderProtocol();
            int prev = _encQueueList.SelectedIndex;
            bool oldGuard = _encUiGuard;
            _encUiGuard = true;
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
            if (_encQueueHeaderText != null)
            {
                _encQueueHeaderText.Text = _encoderQueue.Count.ToString(CultureInfo.InvariantCulture)
                    + " / " + ProtocolEncoderEngine.MaxQueueCommands.ToString(CultureInfo.InvariantCulture);
            }
            _encUiGuard = oldGuard;
        }

        private void OnEncoderQueueSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_encUiGuard || _encQueueList == null) return;
            int idx = _encQueueList.SelectedIndex;
            if (idx >= 0 && idx < _encoderQueue.Count)
            {
                _focusedCommandIndex = idx;
                _encUiGuard = true;
                LoadCommandIntoEditor(_encoderQueue[idx]);
                _encUiGuard = false;
                if (_lastEncoderPlan != null && idx < _lastEncoderPlan.CommandSpans.Count)
                {
                    FocusCommandOnChart(idx);
                }
            }
        }

        private void OnEditorFieldLiveEdited(object sender, RoutedEventArgs e)
        {
            if (_encUiGuard) return;
            SyncEditorToSelectedQueueCommand();
            ScheduleEncoderLivePreview();
        }

        private void SyncEditorToSelectedQueueCommand()
        {
            if (_encQueueList == null) return;
            int idx = _encQueueList.SelectedIndex;
            if (idx < 0 || idx >= _encoderQueue.Count) return;
            _encoderQueue[idx] = ReadCommandFromEditor();
            RefreshEncoderQueueList();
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
                    _encCmdDelayUnitCombo.SelectedIndex = 3;
                }
            }
        }

        private static int ParseHexOrInt(string raw, int fallback)
        {
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            string s = raw.Trim();
            int v = 0;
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
            _encUiGuard = true;
            _encQueueList.SelectedIndex = dst;
            _encUiGuard = false;
            _focusedCommandIndex = dst;
            RefreshEncoderLivePreview(true);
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
            _encUiGuard = true;
            _encQueueList.SelectedIndex = _encoderQueue.Count - 1;
            _encUiGuard = false;
            _focusedCommandIndex = _encoderQueue.Count - 1;
            RefreshEncoderLivePreview(false);
        }

        private void OnEncoderCloneCommand(object sender, RoutedEventArgs e)
        {
            if (_encoderQueue.Count >= ProtocolEncoderEngine.MaxQueueCommands)
            {
                _encVerdictText.Text = "Queue full: maximum " + ProtocolEncoderEngine.MaxQueueCommands + " commands.";
                return;
            }
            ProtocolQueueCommand clone = ReadCommandFromEditor();
            int idx = (_encQueueList != null && _encQueueList.SelectedIndex >= 0 && _encQueueList.SelectedIndex < _encoderQueue.Count)
                ? (_encQueueList.SelectedIndex + 1)
                : _encoderQueue.Count;
            _encoderQueue.Insert(idx, clone);
            RefreshEncoderQueueList();
            _encUiGuard = true;
            _encQueueList.SelectedIndex = idx;
            _encUiGuard = false;
            _focusedCommandIndex = idx;
            RefreshEncoderLivePreview(false);
        }

        private void OnEncoderRemoveCommand(object sender, RoutedEventArgs e)
        {
            int idx = _encQueueList != null ? _encQueueList.SelectedIndex : -1;
            if (idx < 0 || idx >= _encoderQueue.Count) return;
            _encoderQueue.RemoveAt(idx);
            RefreshEncoderQueueList();
            if (_encoderQueue.Count > 0)
            {
                int nextIdx = Math.Min(idx, _encoderQueue.Count - 1);
                _encUiGuard = true;
                _encQueueList.SelectedIndex = nextIdx;
                LoadCommandIntoEditor(_encoderQueue[nextIdx]);
                _encUiGuard = false;
                _focusedCommandIndex = nextIdx;
            }
            RefreshEncoderLivePreview(false);
        }

        private void OnEncoderClearQueue(object sender, RoutedEventArgs e)
        {
            _encoderQueue.Clear();
            RefreshEncoderQueueList();
            _lastEncoderPlan = null;
            if (EncoderChart != null)
            {
                EncoderChart.ClearProtocolGuide();
                EncoderChart.ClearAll();
            }
            _encVerdictText.Text = "Queue cleared \u2014 click '+ Cmd' or '\u21ba Load Demo Preset' to build a TX sequence.";
        }

        private CompiledProtocolPlan BuildCurrentEncoderPlan(out int parity, out int cpol, out int cpha)
        {
            SyncEditorToSelectedQueueCommand();
            if (_encoderQueue.Count == 0 && _encCmdPayloadBox != null && !string.IsNullOrWhiteSpace(_encCmdPayloadBox.Text))
            {
                _encoderQueue.Add(ReadCommandFromEditor());
                RefreshEncoderQueueList();
                _encUiGuard = true;
                _encQueueList.SelectedIndex = 0;
                _encUiGuard = false;
            }

            EncoderProtocolKind kind = SelectedEncoderProtocol();
            string[] roles = ProtocolEncoderEngine.RolesFor(kind);
            var outputs = new int[roles.Length];
            var timers = new int[roles.Length];
            var patCap = new bool[roles.Length];
            var channels = new int[roles.Length];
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
                    channels[r] = p.Channel;
                    patCap[r] = p.PatternCapable;
                    if (!p.Wide32) allWide32 = false;
                }
            }

            double rateHz = 0.0;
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

            EnfDevice device = _hardwareLive ? SessionBoard() : null;
            EnfEncoderCaps caps = device != null ? device.NegotiatedEncoderCaps : null;
            if (caps == null && device != null) caps = device.GetEncoderCaps();
            return ProtocolEncoderEngine.CompileWithTiming(
                kind, _encoderQueue, rateHz, parity, cpol, cpha,
                repMode, repCount, outputs, timers, patCap,
                allWide32, _timerClockHz, repVal, repUnit,
                caps != null && caps.SupportsSharedTim1, channels);
        }

        private void PaintEncoderPlanOnPreview(CompiledProtocolPlan plan, bool preserveZoomIfValid)
        {
            if (plan == null || EncoderChart == null || plan.PreviewWords.Length == 0) return;
            _lastEncoderPlan = plan;

            bool showRefClk = _encShowRefClockCheck == null || _encShowRefClockCheck.IsChecked == true;
            bool showGrid = _encShowBitGridCheck == null || _encShowBitGridCheck.IsChecked == true;
            bool showBits = _encShowBitBadgesCheck == null || _encShowBitBadgesCheck.IsChecked == true;
            bool showCycles = _encShowCycleSpansCheck == null || _encShowCycleSpansCheck.IsChecked == true;

            int roleCount = plan.Roles.Length;
            int busLaneOffset = showRefClk ? 1 : 0;
            int totalActiveLanes = Math.Min(16, busLaneOffset + roleCount);

            // Subdivide each carrier tick into 2 preview samples so 1-tick/bit protocols
            // (UART, Modbus, LIN, CAN) render a crisp 50%-duty Reference Clock square wave!
            int sub = plan.PreviewWords.Length <= 131072 ? 2 : 1;
            int nSamples = plan.PreviewWords.Length * sub;
            var chartWords = new uint[nSamples];

            for (int t = 0; t < plan.PreviewWords.Length; t++)
            {
                uint srcW = plan.PreviewWords[t];
                uint mappedBus = 0u;
                for (int r = 0; r < roleCount; r++)
                {
                    int dstLane = busLaneOffset + r;
                    if (dstLane < 16 && ((srcW >> r) & 1u) != 0u)
                    {
                        mappedBus |= (1u << dstLane);
                    }
                }
                for (int k = 0; k < sub; k++)
                {
                    chartWords[t * sub + k] = mappedBus;
                }
            }

            if (showRefClk)
            {
                for (int b = 0; b < plan.BitCells.Count; b++)
                {
                    ProtocolBitCell bc = plan.BitCells[b];
                    int s0 = Math.Max(0, bc.StartTick * sub);
                    int s1 = Math.Min(nSamples, bc.EndTick * sub);
                    int half = s0 + Math.Max(1, (s1 - s0) / 2);
                    for (int s = s0; s < half && s < nSamples; s++)
                    {
                        chartWords[s] |= 1u; // Lane 0 = REF CLK HIGH during first half of bit cell
                    }
                }
            }

            EncoderChart.CompactHiddenLanes = true;
            EncoderChart.ClearLaneBadges();
            var vis = new bool[16];
            if (showRefClk)
            {
                vis[0] = true;
                EncoderChart.SetLaneName(0, "REF CLK");
                EncoderChart.SetLaneBadge(0, "BIT SLOT");
            }
            for (int r = 0; r < roleCount; r++)
            {
                int dstLane = busLaneOffset + r;
                if (dstLane >= 16) break;
                vis[dstLane] = true;
                int outIdx = plan.Outputs[r];
                string pinLabel = (outIdx >= 0 && outIdx < _encoderBoardOutputs.Count)
                    ? ("#" + outIdx.ToString(CultureInfo.InvariantCulture) + " " + _encoderBoardOutputs[outIdx].PinName)
                    : ("OUT" + r.ToString(CultureInfo.InvariantCulture));
                EncoderChart.SetLaneName(dstLane, pinLabel);
                EncoderChart.SetLaneBadge(dstLane, plan.Roles[r]);
            }
            EncoderChart.SetVisibleLanes(vis);

            double sampleRate = plan.Clock.Fout * sub;
            double spanSec = chartWords.Length / sampleRate;

            EncoderChart.ShowCapture(chartWords, sampleRate);
            EncoderChart.SetDataEnd(spanSec,
                plan.RepeatMode == EncoderRepeatMode.ContinuousLoop ? "LOOP BOUNDARY" : "BURST END (IDLE)");

            if (!preserveZoomIfValid)
            {
                // For very long packets (> 24 bytes / cycles), open zoomed onto the first ~14 cycles
                // so individual 0/1 bit cells and REF CLK edges are immediately legible (pan/Fit All shows rest!)
                if (plan.CycleSpans.Count > 18)
                {
                    int lastCy = Math.Min(plan.CycleSpans.Count - 1, 11);
                    double focusEnd = Math.Min(spanSec, (plan.CycleSpans[lastCy].EndTick + 8.0) / plan.Clock.Fout);
                    EncoderChart.ZoomToTimeRange(0.0, focusEnd);
                }
                else
                {
                    EncoderChart.SetViewWindow(0.0, EncoderChart.MaxViewSeconds > 0 ? EncoderChart.MaxViewSeconds : spanSec, false);
                }
            }

            EncoderChart.SetProtocolGuide(plan, showRefClk, showGrid, showBits, showCycles);
            _focusedCycleIndex = Math.Max(0, Math.Min(_focusedCycleIndex, plan.CycleSpans.Count - 1));
            if (_encCycleNavText != null)
            {
                // R678: the overlay is REAL now, so this line stops
                // apologising and starts reporting. It says how many guides
                // are on screen, and -- only when the budget actually bit --
                // how many the current zoom could not show. The guide
                // budget is spent per visible window, so "not shown at this
                // zoom" is a true and actionable statement: zoom in and
                // they come back.
                string guideNote = "  · " + EncoderChart.GuideCount.ToString(CultureInfo.InvariantCulture)
                    + " guides";
                if (EncoderChart.GuideStatus.Length > 0)
                    guideNote += "  · " + EncoderChart.GuideStatus;
                _encCycleNavText.Text = (plan.CycleSpans.Count == 0
                    ? "Cycle —"
                    : (_focusedCycleIndex + 1).ToString("N0", CultureInfo.InvariantCulture)
                        + " / " + plan.CycleSpans.Count.ToString("N0", CultureInfo.InvariantCulture)
                        + "  " + plan.CycleSpans[_focusedCycleIndex].Label) + guideNote;
            }
        }

        private void FocusCommandOnChart(int cmdIndex)
        {
            if (_lastEncoderPlan == null || EncoderChart == null || _lastEncoderPlan.CommandSpans.Count == 0) return;
            if (cmdIndex < 0) cmdIndex = 0;
            if (cmdIndex >= _lastEncoderPlan.CommandSpans.Count) cmdIndex = _lastEncoderPlan.CommandSpans.Count - 1;
            _focusedCommandIndex = cmdIndex;
            if (_encQueueList != null && cmdIndex < _encQueueList.Items.Count)
            {
                _encUiGuard = true;
                _encQueueList.SelectedIndex = cmdIndex;
                LoadCommandIntoEditor(_encoderQueue[cmdIndex]);
                _encUiGuard = false;
            }
            ProtocolCommandSpan cs = _lastEncoderPlan.CommandSpans[cmdIndex];
            double fout = Math.Max(1.0, _lastEncoderPlan.Clock.Fout);
            double dur = Math.Max(4.0 / fout, (cs.EndTick - cs.StartTick) / fout);
            double pad = dur * 0.08;
            EncoderChart.ZoomToTimeRange(Math.Max(0.0, cs.StartTick / fout - pad), cs.EndTick / fout + pad);
        }

        private void FocusCycleOnChart(int cycleIndex)
        {
            if (_lastEncoderPlan == null || EncoderChart == null || _lastEncoderPlan.Clock == null
                || _lastEncoderPlan.CycleSpans.Count == 0) return;
            if (cycleIndex < 0) cycleIndex = 0;
            if (cycleIndex >= _lastEncoderPlan.CycleSpans.Count) cycleIndex = _lastEncoderPlan.CycleSpans.Count - 1;
            _focusedCycleIndex = cycleIndex;
            ProtocolCycleSpan cy = _lastEncoderPlan.CycleSpans[cycleIndex];
            double fout = Math.Max(1.0, _lastEncoderPlan.Clock.Fout);
            double dur = Math.Max(2.0 / fout, (cy.EndTick - cy.StartTick) / fout);
            double pad = Math.Max(2.0 / fout, dur * 0.12);
            EncoderChart.ZoomToTimeRange(Math.Max(0.0, cy.StartTick / fout - pad), cy.EndTick / fout + pad);
            if (_encCycleNavText != null)
            {
                _encCycleNavText.Text = (cycleIndex + 1).ToString("N0", CultureInfo.InvariantCulture)
                    + " / " + _lastEncoderPlan.CycleSpans.Count.ToString("N0", CultureInfo.InvariantCulture)
                    + "  " + cy.Label;
            }
            if (cy.CommandIndex >= 0 && cy.CommandIndex < _lastEncoderPlan.CommandSpans.Count)
            {
                FocusCommandEditorWithoutChangingViewport(cy.CommandIndex);
            }
        }

        private void FocusCommandEditorWithoutChangingViewport(int commandIndex)
        {
            if (_encQueueList == null || commandIndex < 0 || commandIndex >= _encoderQueue.Count) return;
            _focusedCommandIndex = commandIndex;
            _encUiGuard = true;
            _encQueueList.SelectedIndex = commandIndex;
            LoadCommandIntoEditor(_encoderQueue[commandIndex]);
            _encUiGuard = false;
        }

        private void ZoomToFirstByteCycle()
        {
            if (_lastEncoderPlan == null || EncoderChart == null || _lastEncoderPlan.Clock == null) return;
            if (_lastEncoderPlan.CycleSpans.Count > 0)
            {
                FocusCycleOnChart(0);
            }
        }

        private static string FormatDurationEngineering(double sec)
        {
            if (sec <= 0.0) return "0 \u00b5s";
            if (sec < 1e-3) return (sec * 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " \u00b5s";
            if (sec < 1.0) return (sec * 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " ms";
            return sec.ToString("0.###", CultureInfo.InvariantCulture) + " s";
        }

        private void RefreshEncoderLivePreview(bool preserveViewport)
        {
            try
            {
                int parity = 0, cpol = 0, cpha = 0;
                CompiledProtocolPlan plan = BuildCurrentEncoderPlan(out parity, out cpol, out cpha);
                DecoderResult decoded = ProtocolEncoderEngine.VerifyDecodeRoundTrip(plan, parity, cpol, cpha);
                PaintEncoderPlanOnPreview(plan, preserveViewport);

                int frames = decoded != null ? decoded.Annotations.Count : 0;
                string sampleFrame = (decoded != null && decoded.Annotations.Count > 0)
                    ? decoded.Annotations[0].Label : "none";
                int errorRows = 0;
                if (decoded != null && decoded.Rows != null)
                {
                    for (int ri = 0; ri < decoded.Rows.Count; ri++)
                    {
                        if (decoded.Rows[ri].Kind.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0) errorRows++;
                    }
                }
                int verifiedCommands = 0;
                for (int ci = 0; ci < plan.CommandSpans.Count; ci++)
                {
                    if (plan.CommandSpans[ci].VerifiedOk) verifiedCommands++;
                }
                string engineTag = plan.SingleAtomicDmaBuffer && !plan.PacedRepeat
                    ? "1-table DMA plan"
                    : (plan.PacedRepeat
                        ? ("Host-paced DMA (nominal <= " + plan.EffectiveRepeatRateHz.ToString("0.##", CultureInfo.InvariantCulture)
                            + " Hz; upload latency not included)")
                        : (plan.Segments.Count.ToString(CultureInfo.InvariantCulture) + "-Seg HW DMA"));
                bool decOk = decoded != null
                    && string.IsNullOrEmpty(decoded.Error)
                    && errorRows == 0
                    && verifiedCommands == plan.CommandCount;
                string decFailure = decoded == null ? "No decoder result"
                    : (!string.IsNullOrEmpty(decoded.Error) ? decoded.Error
                        : (errorRows > 0 ? errorRows.ToString(CultureInfo.InvariantCulture) + " error row(s)"
                            : verifiedCommands.ToString(CultureInfo.InvariantCulture) + "/" + plan.CommandCount.ToString(CultureInfo.InvariantCulture) + " command(s) annotated"));
                _encVerdictText.Text = (decOk ? "\u2713 " : "\u26a0 ")
                    + plan.CommandCount + " cmd(s), " + plan.CycleSpans.Count + " byte/cycle(s), "
                    + plan.BitCells.Count + " bit(s) \u2192 " + engineTag
                    + "\nPSC=" + plan.Clock.Psc + ", ARR=" + plan.Clock.Arr
                    + " \u00b7 " + plan.ActualBitRateHz.ToString("N1", CultureInfo.InvariantCulture) + " Hz"
                    + " \u00b7 active " + FormatDurationEngineering(plan.ActiveWireDurationSeconds)
                    + "\nSynthetic preview decoder: " + (decOk
                        ? ("PASS (" + verifiedCommands + "/" + plan.CommandCount + " commands, " + frames + " items, 1st: " + sampleFrame + ")")
                        : "FAIL (" + decFailure + ")") + " · pin waveform not measured";
                string spiSamplingAdvice = SpiLoopbackAdvice.Describe(plan);
                if (!string.IsNullOrEmpty(spiSamplingAdvice)) _encVerdictText.Text += "\n" + spiSamplingAdvice;
                // R668 (A-PC-11): and the same advice as a value, so the
                // Logic Analyzer can compare it with the rate it is
                // actually capturing at. Until this line the number
                // existed only as text in this window and the transfer
                // medium was the operator's memory. Publishing is
                // unconditional, including the null that WITHDRAWS a
                // stale offer when this plan stops being an SPI plan —
                // advice that outlives its subject is worse than none.
                try
                {
                    LogicRateOffer spiOffer = SpiLoopbackAdvice.Offer(plan);
                    LogicRateExchange.Publish(spiOffer);
                    // R669 (B19): and ask the return question here, in
                    // the window the operator is actually typing in. The
                    // LA has been able to see this plan since R668; the
                    // plan could not see the LA, so the one warning that
                    // mattered was printed in the room nobody was
                    // looking at.
                    string laVerdict = LogicRateExchange.CaptureVerdictFor(spiOffer);
                    if (!string.IsNullOrEmpty(laVerdict) && _encVerdictText != null)
                    {
                        _encVerdictText.Text += "\n" + laVerdict
                            + " Set the Logic Analyzer to "
                            + LogicRateExchange.SuggestedCaptureRateHz.ToString(
                                "0", CultureInfo.InvariantCulture)
                            + " Hz (it reports "
                            + LogicRateExchange.CaptureRateHz.ToString(
                                "0", CultureInfo.InvariantCulture)
                            + " Hz now).";
                    }
                }
                catch (Exception)
                {
                }
                if (HintText != null)
                {
                    HintText.Text = "Encoder preview live \u2014 Left-drag to pan, Right-drag/wheel to zoom across bits & bytes ("
                        + frames + " decoded items).";
                }
            }
            catch (Exception ex)
            {
                if (_encVerdictText != null)
                {
                    _encVerdictText.Text = "\u26a0 " + ex.Message;
                }
            }
        }

        private void OnEncoderPreviewAndVerify(object sender, RoutedEventArgs e)
        {
            RefreshEncoderLivePreview(false);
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

        /// <summary>
        /// R682e (B14): ask the board what its pattern wire can do, once,
        /// before anything is uploaded to it.
        ///
        /// <para>R681 built the 0x27 negotiation and proved it in both
        /// directions, and the product never called it: every upload went
        /// out on the host's pre-R681 ASSUMPTIONS. That is the whole of
        /// what this row was still waiting for.</para>
        ///
        /// <para>Backward compatibility is the default, not a special
        /// case. A board that answers ST_BAD_CMD is a board that has
        /// never been asked, and GetEncoderCaps hands back
        /// EnfEncoderCaps.Legacy() with Negotiated = false -- exactly the
        /// contract this code already ran under. Nothing an old board can
        /// do gets harder; only the claims a NEW board refuses get
        /// caught, and caught HERE, before a table the board will not
        /// store drives half a waveform.</para>
        /// </summary>
        private EnfEncoderCaps NegotiateEncoderCapsR682e(EnfDevice board)
        {
            if (board == null) return null;
            try
            {
                return board.GetEncoderCaps();
            }
            catch (Exception ex)
            {
                // A refused negotiation is a refused upload: continuing on
                // assumptions is what this row exists to stop. The caller
                // turns a null into a visible failure rather than a quiet
                // fallback.
                Enf.OcsFFT.Core.Log.Warn("Encoder caps negotiation failed: " + ex.Message);
                return null;
            }
        }

        /// <summary>R682e (B14): the board's own limits, applied. Returns
        /// null when the upload may proceed, or the reason it may
        /// not.</summary>
        private static string RefuseAgainstEncoderCapsR682e(
            EnfEncoderCaps caps, int points, bool holdStart, int repeatCount)
        {
            if (caps == null) return null;   // never negotiated: legacy path
            if (caps.MaxPoints > 0 && points > caps.MaxPoints)
            {
                return "the board stores at most "
                    + caps.MaxPoints.ToString(CultureInfo.InvariantCulture)
                    + " pattern points and this segment needs "
                    + points.ToString(CultureInfo.InvariantCulture);
            }
            if (holdStart && caps.Negotiated && !caps.SupportsHeldStart)
            {
                return "this board does not support a held start, so the "
                    + "wires cannot be released together";
            }
            if (repeatCount > 1 && caps.Negotiated && !caps.SupportsFiniteRepeat)
            {
                return "this board does not support a finite hardware "
                    + "repeat, so a burst of "
                    + repeatCount.ToString(CultureInfo.InvariantCulture)
                    + " would run forever";
            }
            return null;
        }

        private bool FireHardwareBurstSegment(EnfDevice board, CompiledProtocolPlan plan, ProtocolBurstSegment seg, long safetyEpoch)
        {
            using (board.BeginPwmOperation(safetyEpoch))
            {
                if (_encoderCancel) throw new InvalidOperationException("Encoder TX cancelled before upload.");
                bool multiWire = plan.Outputs.Length > 1;
                bool sharedTim1 = false;
                if (multiWire)
                {
                    for (int r = 0; r < plan.Timers.Length; r++)
                        for (int k = 0; k < r; k++)
                            if (plan.Timers[k] == plan.Timers[r])
                            {
                                EnfEncoderCaps caps = board.GetEncoderCaps();
                                if (!caps.SupportsSharedTim1 || plan.Timers[r] != 1)
                                    throw new InvalidOperationException("Shared TIM1 encoder output requires firmware advertising the shared-channel capability.");
                                sharedTim1 = true;
                            }
                }
                byte syncMask = 0;
                // R682e (B14): negotiate BEFORE the first upload of the segment.
                // GetEncoderCaps caches per connection, so this is one command
                // on the first segment and a field read on every one after.
                EnfEncoderCaps encoderCaps = NegotiateEncoderCapsR682e(board);
                if (multiWire)
                {
                    // The wire command carries exactly eight bits. Validate the
                    // complete set before uploading any table, never omit a line.
                    for (int r = 0; r < plan.Outputs.Length; r++)
                    {
                        int output = plan.Outputs[r];
                        if (output < 0 || output >= 8 || (syncMask & (1 << output)) != 0)
                            throw new InvalidOperationException("The synchronized plan has an invalid or duplicate PWM output.");
                        syncMask |= (byte)(1 << output);
                    }
                }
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
                        // TIM1 CH2N/CH3N must not inherit unrelated rack PWM
                        // dead time: it would shift the encoder's logical edges.
                        Dtg = sharedTim1 ? 0 : -1,
                        Invert = 0,
                        RepeatCount = seg.HardwareRepeatCount,
                        HoldStart = multiWire
                    };
                    string refusal = RefuseAgainstEncoderCapsR682e(
                        encoderCaps, ccrTable.Length, multiWire, seg.HardwareRepeatCount);
                    if (refusal != null)
                    {
                        throw new InvalidOperationException(
                            "The pattern was not uploaded: " + refusal + ".");
                    }
                    board.SetPwmPatternEx(req, ccrTable);
                }
                if (multiWire)
                {
                    byte started = 0;
                    syncUsed = board.TrySyncStartPwmPatterns(syncMask, out started);
                    if (!syncUsed)
                        throw new InvalidOperationException("Synchronized PWM start is unsupported; no sequential fallback was attempted.");
                }
                return syncUsed;
            }
        }

        private void OnEncoderRunHardware(object sender, RoutedEventArgs e)
        {
            if (_encoderRunning)
            {
                if (_encoderContinuousArmed)
                {
                    OnEncoderStopHardware(sender, e);
                    return;
                }
                _encoderCancel = true;
                _encVerdictText.Text = "Stopping hardware TX sequence\u2026";
                return;
            }
            if (RefuseDigitalOutputStartWhileHeld())
            {
                _encVerdictText.Text = HintText.Text;
                return;
            }
            EnfDevice board = SessionBoard();
            if (board == null || !_hardwareLive)
            {
                _encVerdictText.Text = "\u26a0 No connected STM32H743 board \u2014 click 'Refresh board' above first (Preview & Verify works offline).";
                return;
            }

            CompiledProtocolPlan plan = null;
            long safetyEpoch = 0;
            int parity = 0, cpol = 0, cpha = 0;
            try
            {
                safetyEpoch = board.CapturePwmSafetyEpoch();
                // Negotiate before compilation: old firmware must never see a
                // shared-timer plan that its port would silently evict.
                board.GetEncoderCaps();
                plan = BuildCurrentEncoderPlan(out parity, out cpol, out cpha);
                for (int ci = 0; ci < plan.CommandSpans.Count; ci++)
                {
                    if (!plan.CommandSpans[ci].HardwareAtomic)
                    {
                        throw new ArgumentException("Command #" + (ci + 1).ToString(CultureInfo.InvariantCulture)
                            + " cannot fit one 4,096-point DMA frame. Preview is synthetic; hardware TX is refused because host-paced stitching would insert an uncontrolled wire gap. Split only at a protocol-safe command boundary.");
                    }
                }
                DecoderResult verification = ProtocolEncoderEngine.VerifyDecodeRoundTrip(plan, parity, cpol, cpha);
                if (plan.Protocol == EncoderProtocolKind.Spi)
                {
                    if (verification == null || !string.IsNullOrEmpty(verification.Error))
                        throw new InvalidOperationException("SPI preview decode failed; hardware TX was not started.");
                    for (int ci = 0; ci < plan.CommandSpans.Count; ci++)
                    {
                        if (!plan.CommandSpans[ci].VerifiedOk)
                            throw new InvalidOperationException("SPI command #" + (ci + 1).ToString(CultureInfo.InvariantCulture)
                                + " did not match its requested bytes/mode in the synthetic preview; hardware TX was not started.");
                    }
                }
                PaintEncoderPlanOnPreview(plan, true);
            }
            catch (Exception ex)
            {
                _encVerdictText.Text = "\u26a0 " + ex.Message;
                return;
            }

            _activeEncoderOutputs = (int[])plan.Outputs.Clone();
            _encoderRunning = true;
            _encoderContinuousArmed = false;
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
                            syncUsed = FireHardwareBurstSegment(board, plan, seg, safetyEpoch);
                            if (seg.HardwareRepeatCount == 0)
                            {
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
                        long firstPassStart = 0;
                        long lastPassStart = 0;
                        double maxUploadMs = 0.0;

                        for (int pass = 0; (infinite || pass < maxPasses) && !_encoderCancel; pass++)
                        {
                            lastPassStart = Stopwatch.GetTimestamp();
                            if (firstPassStart == 0) firstPassStart = lastPassStart;
                            for (int s = 0; s < plan.PassTemplateSegments.Count && !_encoderCancel; s++)
                            {
                                ProtocolBurstSegment seg = plan.PassTemplateSegments[s];
                                Stopwatch uploadWatch = Stopwatch.StartNew();
                                syncUsed = FireHardwareBurstSegment(board, plan, seg, safetyEpoch);
                                uploadWatch.Stop();
                                maxUploadMs = Math.Max(maxUploadMs, uploadWatch.Elapsed.TotalMilliseconds);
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
                                double nominalHz = plan.EffectiveRepeatRateHz;
                                double seconds = (lastPassStart - firstPassStart)
                                    / (double)Stopwatch.Frequency;
                                double dispatchedHz = snap > 1 && seconds > 0.0
                                    ? (snap - 1) / seconds : 0.0;
                                double uploadMs = maxUploadMs;
                                Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    if (_encoderRunning && !_encoderCancel)
                                    {
                                        _encVerdictText.Text = "\u25cf Host-paced DMA TX \u2014 Pass #"
                                            + snap.ToString("N0", CultureInfo.InvariantCulture)
                                            + (infinite ? " (\u221e)" : (" / " + maxPasses.ToString("N0", CultureInfo.InvariantCulture)))
                                            + " \u00b7 nominal <= " + nominalHz.ToString("0.##", CultureInfo.InvariantCulture)
                                            + " Hz; host dispatch " + (dispatchedHz > 0.0
                                                ? dispatchedHz.ToString("0.##", CultureInfo.InvariantCulture) + " Hz"
                                                : "measuring")
                                            + "; slowest upload " + uploadMs.ToString("0.##", CultureInfo.InvariantCulture)
                                            + " ms (not a pin measurement)"
                                            + (dispatchedHz > 0.0 && nominalHz > 0.0
                                                && dispatchedHz < nominalHz * 0.95
                                                ? " \u26a0 target repeat rate not met" : "");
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

                // Make the completion/cancellation decision on the UI thread:
                // a late click cannot slip between the worker's last check and
                // the completion callback. Stop commands themselves stay on a
                // worker; acknowledgements are not physical pin measurements.
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (err != null || _encoderCancel)
                    {
                        _encVerdictText.Text = "Stopping selected hardware outputs…";
                        ThreadPool.QueueUserWorkItem(delegate
                        {
                            int stopFailures = 0;
                            for (int i = 0; i < plan.Outputs.Length; i++)
                            {
                                try { board.SetPwmPatternStop(plan.Outputs[i]); }
                                catch { stopFailures++; }
                            }
                            string stopNote = stopFailures == 0
                                ? "Stop commands acknowledged for all selected outputs; pin state not measured."
                                : "Stop NOT acknowledged for " + stopFailures.ToString(CultureInfo.InvariantCulture)
                                    + " output(s); verify them manually.";
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                _encoderRunning = false;
                                _encoderContinuousArmed = false;
                                _encRunBtn.Content = "\u25b6 Run TX";
                                _encVerdictText.Text = err != null
                                    ? "\u26a0 Hardware TX error: " + err + " " + stopNote
                                    : (stopFailures != 0 ? "\u26a0 " : "")
                                        + "Hardware TX cancellation requested. " + stopNote;
                            }));
                        });
                        return;
                    }
                    _encoderContinuousArmed = plan.RepeatMode == EncoderRepeatMode.ContinuousLoop
                        && !plan.PacedRepeat && plan.Segments.Count == 1
                        && plan.Segments[0].HardwareRepeatCount == 0;
                    _encoderRunning = _encoderContinuousArmed;
                    _encRunBtn.Content = _encoderContinuousArmed ? "\u25a0 Stop TX" : "\u25b6 Run TX";
                    string modeText = plan.PacedRepeat
                        ? (plan.RequestedRepeatCount + "x host-paced DMA sequence dispatched")
                        : (plan.RepeatMode == EncoderRepeatMode.ContinuousLoop
                            ? "Continuous DMA loop requested and upload acknowledged"
                            : (plan.RepeatMode == EncoderRepeatMode.SingleShot
                                ? "Single-shot DMA requested and upload acknowledged"
                                : (plan.RequestedRepeatCount + "x finite DMA repeat requested and upload acknowledged")));
                    _encVerdictText.Text = "\u2713 " + modeText
                        + (_encoderContinuousArmed ? " (running until Stop; pin not measured)" : "")
                        + (plan.Outputs.Length > 1 && syncUsed
                            ? " \u00b7 synchronized start acknowledged (skew not measured)."
                            : ".")
                        + " Completion and pin waveform not measured.";
                }));
            });
        }

        private void OnEncoderStopHardware(object sender, RoutedEventArgs e)
        {
            _encoderCancel = true;
            EnfDevice board = SessionBoard();
            if (board == null || !_hardwareLive)
            {
                _encVerdictText.Text = "Stop request not sent (board offline); output state is unknown.";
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
            if (stopped == _activeEncoderOutputs.Length && _encoderContinuousArmed)
            {
                _encoderContinuousArmed = false;
                _encoderRunning = false;
                _encRunBtn.Content = "\u25b6 Run TX";
            }
            _encVerdictText.Text = "Stop acknowledged for " + stopped.ToString(CultureInfo.InvariantCulture)
                + " / " + _activeEncoderOutputs.Length.ToString(CultureInfo.InvariantCulture)
                + " hardware encoder output(s); pin state not measured.";
        }
    }
}
