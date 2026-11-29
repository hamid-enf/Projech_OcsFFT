// =====================================================================
// Enf.OcsFFT — App / Views / MixedSignalWindow.xaml.cs
// ---------------------------------------------------------------------------
// R167 / R177 / R179 / R180: UNIFIED MIXED-SIGNAL OSCILLOSCOPE (MSO) —
// Single unified Analog + Digital + Cross-Domain Math surface (MsoUnifiedChart),
// scrollable Right Dock with per-signal Show/Hide, V/div, Y Pos (div), and
// X Skew (µs), draggable X1/X2 + Y1/Y2 oscilloscope cursors, dynamic multi-card
// Cross-Domain Math (+ Add Math) with live quantitative change readouts,
// board-profiled single-shot capacity, Deep Host Multi-Burst MSO,
// and continuous Live MSO streaming.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Channels;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Units;
using Enf.OcsFFT.Charting.Views;
using Enf.OcsFFT.App.Services;

namespace Enf.OcsFFT.App.Views
{
    public partial class MixedSignalWindow : Window
    {
        private const double DemoFs = 48000.0;

        private static readonly double[] AnalogVdivSteps = new double[]
        {
            0.0001, 0.0002, 0.0005,
            0.001, 0.002, 0.005,
            0.01, 0.02, 0.05, 0.1, 0.2, 0.5,
            1.0, 2.0, 5.0, 10.0, 20.0
        };

        private static readonly string[] AnalogVdivLabels = new string[]
        {
            "100 µV", "200 µV", "500 µV",
            "1 mV", "2 mV", "5 mV",
            "10 mV", "20 mV", "50 mV", "100 mV", "200 mV", "500 mV",
            "1 V", "2 V", "5 V", "10 V", "20 V"
        };

        private static readonly double[] DigitalVdivSteps = new double[]
        {
            10.0, 6.6, 5.0, 3.3, 2.2, 1.65
        };

        private static readonly string[] DigitalVdivLabels = new string[]
        {
            "0.33d", "0.50d", "0.66d", "1.0d", "1.5d", "2.0d"
        };

        private sealed class DockChannelRowUi
        {
            public int Slot;
            public bool IsDigital;
            public bool HasEverBeenShown;
            public Border CardBorder;
            public CheckBox VisibleCheck;
            public CheckBox MidlineCheck;
            public ComboBox VdivCombo;
            public TextBox YPosBox;
            public TextBox XSkewUsBox;
        }

        private sealed class MathCardState
        {
            public int MathIndex;
            public bool Active;
            public bool Visible;
            public bool ShowMidline;
            public int SourceASlot;
            public int SourceBSlot;
            public MsoMathOp Op;
            public bool IsPeelerStage;
            public MsoPeelerMode PeelerMode = MsoPeelerMode.PeelAmLayer;
            public double PeelerFreqHz = 28000.0;
            public double PeelerBwHz = 2000.0;
            public double PeelerTolPct = 8.0;
            public int PeelerHarmonics = 1;
            public bool PeelerOutputExtracted;
            public string LastPeelerSummary;
            public double VoltsPerDiv;
            public double YPosDiv;
            public double XSkewUs;
            public double[] EvaluatedSamples;
            public MsoMathImpact LastImpact;

            // Bound UI controls
            public CheckBox VisibleCheck;
            public CheckBox MidlineCheck;
            public ComboBox SourceACombo;
            public ComboBox OpCombo;
            public ComboBox SourceBCombo;
            public ComboBox VdivCombo;
            public TextBox YPosBox;
            public TextBox XSkewBox;
            public TextBlock ImpactText;
        }

        /// <summary>R666 (MS-01): ONE math stage, flattened into plain
        /// numbers so a worker can evaluate it without touching a single
        /// WPF object. Everything the DSP needs is copied in on the UI
        /// thread; nothing in here is a control.</summary>
        private sealed class MathEvalJob
        {
            public int MathIndex;
            public bool IsPeelerStage;
            public MsoMathOp Op;
            public MsoPeelerMode PeelerMode;
            public double PeelerFreqHz;
            public double PeelerBwHz;
            public double PeelerTolPct;
            public int PeelerHarmonics;
            public bool PeelerOutputExtracted;
            public int[] ReferenceBits;
            public bool NeedsB;
            /// <summary>Resolved here when the input is an analog or digital
            /// slot; null when it is a MATH slot, which only the worker can
            /// resolve because the upstream stage has not run yet.</summary>
            public double[] VecA;
            public double[] VecB;
            public int AMathIndex = -1;
            public int BMathIndex = -1;
            /// <summary>R666 (MS-02): what had to be done to put this input
            /// on the record's grid, in words, or null when it was already
            /// native. It travels to the face with the result.</summary>
            public string ANote;
            public string BNote;
            // ---- filled by the worker ----
            public double[] Output;
            public string Summary;
            public MsoMathImpact Impact;
            public string Refusal;
            /// <summary>R668 (MS-08): the unit of this stage's OUTPUT,
            /// computed by the engine from the units of its operands.
            /// The next stage in the cascade reads it as an input
            /// unit — that chain is the whole point of the row.</summary>
            public MsoMathUnit OutputUnit;
        }

        /// <summary>R282i's law, applied to the MSO math chain: a second
        /// evaluation supersedes the first, and a delivery whose generation
        /// has been retired draws nothing.</summary>
        private int _mathGeneration;

        private ScopeTapHub.Tap _tap;
        private MixedCapture _capture;

        /// <summary>R654 (MS-05): the transmitted pattern, when the
        /// capture is one whose transmitter we wrote. Null everywhere
        /// else, and the readout says so.</summary>
        private int[] _bpskReferenceBits;
        // Nonzero marks a multi-burst attempt; after align/crop this is not a
        // trustworthy segment index on the view's grid. Do not export it flat.
        private int _captureSegmentLen;
        // An aligned MSO view is not a lossless representation of an opened
        // unified capture. Protect the input path and warn before exporting it.
        private string _openedEnfcapPath;
        private MixedCapture _openedEnfcapView;
        private string _sourceNote = "";
        private bool _capturing;
        private bool _liveActive;
        private bool _msoClosed;
        private long _boardLaCooldownUntilTicks;
        private string _lastBoardLaError;
        private int _lastCorrLaneLimit = -1;
        private bool _lastCorrStmPins;
        private Enf.OcsFFT.Core.Devices.DeviceCapabilities _lastCorrCaps;
        // Host-side application/tail observation only, not a hardware clock.
        private readonly MsoViewFreshness _viewFreshness = new MsoViewFreshness();
        private readonly DispatcherTimer _liveTimer = new DispatcherTimer();
        private readonly DispatcherTimer _boardMonitorTimer = new DispatcherTimer();
        private Enf.OcsFFT.Transport.EnfDevice _displayedBoard;
        private int _appliedMathLaneLimit = -1;
        private bool _updatingDepthUi;
        private bool _updatingDockUi;
        private int _lastDepthModeIndex;
        private bool _rightDockCollapsed;

        private readonly DockChannelRowUi[] _channelRows = new DockChannelRowUi[NativeMsoUnifiedChart.AnalogCount + NativeMsoUnifiedChart.DigitalCount];
        private readonly List<MathCardState> _mathCards = new List<MathCardState>();
        private bool _hasPreDemoLayout;
        private readonly bool[] _preDemoVisible = new bool[NativeMsoUnifiedChart.AnalogCount + NativeMsoUnifiedChart.DigitalCount];
        private readonly string[] _preDemoYPos = new string[NativeMsoUnifiedChart.AnalogCount + NativeMsoUnifiedChart.DigitalCount];
        private int _builtDigitalRows;

        // Ping-pong reusable buffers for Live MSO (prevents ~16 MB/s LOH churn and Gen2 GC stalls).
        private readonly double[][][] _liveTapScratch = new double[2][][];
        private readonly MixedCapture.MixedCaptureBuffers[] _liveCaptureBuffers = new MixedCapture.MixedCaptureBuffers[]
        {
            new MixedCapture.MixedCaptureBuffers(),
            new MixedCapture.MixedCaptureBuffers()
        };
        private int _liveBufferBank;
        private readonly double[][] _renderAnalogScratch = new double[NativeMsoUnifiedChart.AnalogCount][];

        // Shared frozen brushes & fonts for dock row creation (eliminates ~140 brush allocs on open).
        private static readonly Brush DockCardBgBrush = MakeFrozenBrush(Color.FromRgb(0x16, 0x18, 0x20));
        private static readonly Brush DockMidTextBrush = MakeFrozenBrush(Color.FromRgb(0xB8, 0xC6, 0xDC));
        private static readonly Brush DockMutedTextBrush = MakeFrozenBrush(Color.FromRgb(0x9A, 0xA2, 0xB4));
        private static readonly FontFamily DockMonoFont = new FontFamily("Consolas");
        private readonly Brush[] _slotTitleBrushes = new Brush[NativeMsoUnifiedChart.TotalSlotCount];
        private readonly Brush[] _slotBorderBrushes = new Brush[NativeMsoUnifiedChart.TotalSlotCount];

        private static Brush MakeFrozenBrush(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private Brush GetSlotTitleBrush(int slot, Color c)
        {
            if (slot >= 0 && slot < _slotTitleBrushes.Length)
            {
                if (_slotTitleBrushes[slot] == null) _slotTitleBrushes[slot] = MakeFrozenBrush(c);
                return _slotTitleBrushes[slot];
            }
            return MakeFrozenBrush(c);
        }

        private Brush GetSlotBorderBrush(int slot, Color c)
        {
            if (slot >= 0 && slot < _slotBorderBrushes.Length)
            {
                if (_slotBorderBrushes[slot] == null)
                    _slotBorderBrushes[slot] = MakeFrozenBrush(Color.FromArgb(0x88, c.R, c.G, c.B));
                return _slotBorderBrushes[slot];
            }
            return MakeFrozenBrush(Color.FromArgb(0x88, c.R, c.G, c.B));
        }

        public MixedSignalWindow()
        {
            InitializeComponent();
            _tap = ScopeTapHub.SubscribeFftSnapshot();

            MsoChart.SetOverviewVisible(false);
            MsoChart.CursorsChanged += OnChartCursorsMoved;

            BuildChannelDockRows();
            PopulateCursorRefCombo();
            PopulateCorrelationLaneCombo(LogicLaws.GroupLanes, true);
            ApplyDockFilter(0);

            _liveTimer.Interval = TimeSpan.FromMilliseconds(160);
            _liveTimer.Tick += OnLiveTimerTick;
            _displayedBoard = BoardSession.UsableDevice;
            _boardMonitorTimer.Interval = TimeSpan.FromSeconds(1);
            _boardMonitorTimer.Tick += OnBoardMonitorTick;
            _boardMonitorTimer.Start();

            UpdateDepthSummary();
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            _msoClosed = true;
            _liveActive = false;
            _liveTimer.Stop();
            _boardMonitorTimer.Stop();
            _boardMonitorTimer.Tick -= OnBoardMonitorTick;
            if (_tap != null)
            {
                _tap.Dispose();
                _tap = null;
            }
            _liveTapScratch[0] = null;
            _liveTapScratch[1] = null;
            _liveCaptureBuffers[0].Clear();
            _liveCaptureBuffers[1].Clear();
        }

        // ==================================================================
        // Right Dock: Per-Signal Rows (CH1..CH4 + D0..D15)
        // ==================================================================

        private void BuildChannelDockRows()
        {
            AnalogChannelRowsPanel.Children.Clear();
            DigitalChannelRowsPanel.Children.Clear();
            for (int i = 0; i < _channelRows.Length; i++) _channelRows[i] = null;
            _builtDigitalRows = 0;

            for (int ch = 0; ch < NativeMsoUnifiedChart.AnalogCount; ch++)
            {
                DockChannelRowUi row = CreateChannelDockRow(ch, false,
                    "CH" + (ch + 1).ToString(CultureInfo.InvariantCulture));
                _channelRows[ch] = row;
            }

            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps = CurrentBoardCapabilities();
            int initHwLanes = LogicLaws.DetectedBoardLanes(caps);
            int initialDigital = Math.Min(NativeMsoUnifiedChart.DigitalCount, Math.Max(initHwLanes, ActiveDigitalLaneLimit()));
            EnsureDigitalDockRows(initialDigital);
            RefreshBoardDigitalLaneVisibility();
        }

        private void EnsureDigitalDockRows(int requiredCount)
        {
            int target = Math.Min(NativeMsoUnifiedChart.DigitalCount, Math.Max(0, requiredCount));
            if (target <= _builtDigitalRows) return;
            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps = CurrentBoardCapabilities();
            int initHwLanes = LogicLaws.DetectedBoardLanes(caps);
            for (int d = _builtDigitalRows; d < target; d++)
            {
                int slot = NativeMsoUnifiedChart.FirstDigitalSlot + d;
                string pinLabel = d < initHwLanes
                    ? ("D" + d.ToString(CultureInfo.InvariantCulture) + " " + LogicLaws.BoardPinName(caps, d))
                    : LogicLaws.BoardLaneName(caps, d);
                DockChannelRowUi row = CreateChannelDockRow(slot, true, pinLabel);
                if (d >= initHwLanes)
                {
                    row.VisibleCheck.IsChecked = false;
                }
                _channelRows[slot] = row;
            }
            _builtDigitalRows = target;
        }

        private Enf.OcsFFT.Core.Devices.DeviceCapabilities CurrentBoardCapabilities()
        {
            Enf.OcsFFT.Transport.EnfDevice board = BoardSession.UsableDevice;
            return board != null ? board.Capabilities : null;
        }

        private int ActiveDigitalLaneLimit()
        {
            if (_capture != null && (_capture.LaneCount <= 0 || _capture.DigitalComparatorIsDerived)) return 0;
            return LogicLaws.AvailableBoardLanes(CurrentBoardCapabilities(),
                _capture != null ? _capture.LaneCount : 0);
        }

        private void OnBoardMonitorTick(object sender, EventArgs e)
        {
            UpdateMsoObservation();
            Enf.OcsFFT.Transport.EnfDevice board = BoardSession.UsableDevice;
            if (object.ReferenceEquals(board, _displayedBoard)) return;
            _displayedBoard = board;
            RefreshBoardDigitalLaneVisibility();
            PopulateCorrelationLaneCombo(_capture != null ? _capture.LaneCount : 0, true);
            if (_capture != null) Render(false);
            UpdateCorrelationBar();
            UpdateDepthSummary();
        }

        private void RefreshBoardDigitalLaneVisibility()
        {
            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps = CurrentBoardCapabilities();
            int limit = ActiveDigitalLaneLimit();
            if (limit > _builtDigitalRows) EnsureDigitalDockRows(limit);
            for (int d = 0; d < _builtDigitalRows; d++)
            {
                int slot = NativeMsoUnifiedChart.FirstDigitalSlot + d;
                DockChannelRowUi row = _channelRows[slot];
                if (row == null) continue;
                bool available = d < limit;
                if (row.CardBorder != null)
                {
                    row.CardBorder.IsEnabled = available;
                    row.CardBorder.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
                }
                if (row.VisibleCheck != null)
                {
                    row.VisibleCheck.Content = LogicLaws.BoardLaneName(caps, d,
                        _capture != null ? _capture.LaneCount : 0);
                    if (!available && row.VisibleCheck.IsChecked == true)
                    {
                        _updatingDockUi = true;
                        try { row.VisibleCheck.IsChecked = false; }
                        finally { _updatingDockUi = false; }
                    }
                }
                if (!available) PushRowToChart(row);
            }
            if (MsoPortHPresetBtn != null)
            {
                bool stm = LogicLaws.IsStm32BoardProfile(caps);
                MsoPortHPresetBtn.Content = stm ? "Port H (7p)" : "D0..D6";
                MsoPortHPresetBtn.ToolTip = stm
                    ? "Enable D0..D6 (PH8, PH9, PH11..PH15)."
                    : "Enable available lanes D0..D6; board-specific pin names appear in the list.";
            }
            // No current board exposes Port D, and future descriptors do not
            // define a lane-to-group topology. Individual lanes remain usable.
            if (MsoPortDPresetBtn != null) MsoPortDPresetBtn.Visibility = Visibility.Collapsed;
            if (MsoDigitalLanesHeader != null)
                MsoDigitalLanesHeader.Text = LogicLaws.DescribeBoardLaCapability(caps)
                    + " · " + limit.ToString(CultureInfo.InvariantCulture) + " available in this view";
            if (_appliedMathLaneLimit != limit)
            {
                _appliedMathLaneLimit = limit;
                if (_mathCards.Count > 0) RebuildMathCardsUi();
            }
        }

        private DockChannelRowUi CreateChannelDockRow(int slot, bool isDigital, string title)
        {
            bool defVis = MsoChart.IsSlotVisible(slot);
            double defVpd = MsoChart.GetSlotVoltsPerDiv(slot);
            double defY = MsoChart.GetSlotYPosDiv(slot);
            Color color = MsoChart.GetSlotColor(slot);
            Brush titleBrush = GetSlotTitleBrush(slot, color);
            Brush borderBrush = GetSlotBorderBrush(slot, color);

            var rowState = new DockChannelRowUi
            {
                Slot = slot,
                IsDigital = isDigital,
                HasEverBeenShown = defVis
            };

            var card = new Border
            {
                Background = DockCardBgBrush,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(2, 1, 1, 1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(5, 3, 5, 3),
                Margin = new Thickness(0, 0, 0, 4)
            };
            rowState.CardBorder = card;

            var stack = new StackPanel();

            // Top line: [CheckBox Label]  [Mid CheckBox]  [-][V/div Combo][+]
            var topGrid = new Grid();
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var visCheck = new CheckBox
            {
                Content = title,
                IsChecked = defVis,
                FontWeight = FontWeights.SemiBold,
                FontSize = 11,
                Foreground = titleBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            rowState.VisibleCheck = visCheck;
            topGrid.Children.Add(visCheck);

            var midCheck = new CheckBox
            {
                Content = "Mid",
                IsChecked = MsoChart.IsSlotMidlineVisible(slot),
                FontSize = 10,
                Foreground = DockMidTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 5, 0),
                ToolTip = "Toggle dashed (Max + Min)/2 center midline guide on this signal for overlay alignment."
            };
            rowState.MidlineCheck = midCheck;
            Grid.SetColumn(midCheck, 1);
            topGrid.Children.Add(midCheck);

            var vdivWrap = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            vdivWrap.Children.Add(new TextBlock
            {
                Text = isDigital ? "H:" : "V/d:",
                FontSize = 10,
                Foreground = DockMutedTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 2, 0)
            });

            Button scaleDownBtn = null;
            Button scaleUpBtn = null;
            if (!isDigital)
            {
                scaleDownBtn = new Button { Content = "\u2212", Width = 18, Height = 24, FontSize = 10.5, Padding = new Thickness(0), Margin = new Thickness(0, 0, 2, 0), ToolTip = "Decrease V/div by current Step & Unit." };
                vdivWrap.Children.Add(scaleDownBtn);
            }

            var vdivCombo = new ComboBox
            {
                Width = isDigital ? 76 : 94,
                MinWidth = isDigital ? 76 : 94,
                Height = 24,
                Padding = new Thickness(5, 1, 3, 1),
                FontSize = 11,
                VerticalContentAlignment = VerticalAlignment.Center,
                IsEditable = !isDigital
            };
            string[] labels = isDigital ? DigitalVdivLabels : AnalogVdivLabels;
            double[] steps = isDigital ? DigitalVdivSteps : AnalogVdivSteps;
            int selIdx = 0;
            double bestDist = double.PositiveInfinity;
            for (int i = 0; i < labels.Length; i++)
            {
                double dist = Math.Abs(steps[i] - defVpd);
                if (dist < bestDist) { bestDist = dist; selIdx = i; }
            }
            vdivCombo.ItemsSource = labels;
            vdivCombo.SelectedIndex = selIdx;
            rowState.VdivCombo = vdivCombo;
            vdivWrap.Children.Add(vdivCombo);

            if (!isDigital)
            {
                scaleUpBtn = new Button { Content = "+", Width = 18, Height = 24, FontSize = 10.5, Padding = new Thickness(0), Margin = new Thickness(2, 0, 0, 0), ToolTip = "Increase V/div by current Step & Unit." };
                vdivWrap.Children.Add(scaleUpBtn);
            }

            Grid.SetColumn(vdivWrap, 2);
            topGrid.Children.Add(vdivWrap);
            stack.Children.Add(topGrid);

            // Bottom line: Y Pos [-][box][+]   X Skew (µs) [box]
            var botWrap = new WrapPanel { Margin = new Thickness(0, 3, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            botWrap.Children.Add(new TextBlock
            {
                Text = "Y(div):",
                FontSize = 10,
                Foreground = DockMutedTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 3, 0)
            });
            var btnDown = new Button { Content = "\u2212", Width = 20, Height = 20, FontSize = 10, Padding = new Thickness(0), ToolTip = "Shift vertical offset down by selected Step & Unit (div / µV / mV / V)." };
            var yBox = new TextBox
            {
                Width = 52,
                Height = 20,
                FontSize = 10.5,
                FontFamily = DockMonoFont,
                VerticalContentAlignment = VerticalAlignment.Center,
                Text = FormatAxisNumber(defY),
                Margin = new Thickness(2, 0, 2, 0),
                ToolTip = "Vertical position in divisions (or type voltage offset such as 150mV, -500uV, 1.2V)."
            };
            var btnUp = new Button { Content = "+", Width = 20, Height = 20, FontSize = 10, Padding = new Thickness(0), ToolTip = "Shift vertical offset up by selected Step & Unit (div / µV / mV / V)." };
            rowState.YPosBox = yBox;
            botWrap.Children.Add(btnDown);
            botWrap.Children.Add(yBox);
            botWrap.Children.Add(btnUp);

            botWrap.Children.Add(new TextBlock
            {
                Text = "X(\u00b5s):",
                FontSize = 10,
                Foreground = DockMutedTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 3, 0)
            });
            var xBox = new TextBox
            {
                Width = 46,
                Height = 20,
                FontSize = 10.5,
                FontFamily = DockMonoFont,
                VerticalContentAlignment = VerticalAlignment.Center,
                Text = "0"
            };
            rowState.XSkewUsBox = xBox;
            botWrap.Children.Add(xBox);
            stack.Children.Add(botWrap);

            card.Child = stack;

            visCheck.Checked += delegate
            {
                if (_updatingDockUi) return;
                if (!rowState.HasEverBeenShown)
                {
                    rowState.HasEverBeenShown = true;
                    double cleanY = MsoChart.SuggestCleanYPosDiv(rowState.Slot);
                    _updatingDockUi = true;
                    rowState.YPosBox.Text = FormatAxisNumber(cleanY);
                    _updatingDockUi = false;
                }
                PushRowToChart(rowState);
                UpdateDepthSummary();
            };
            visCheck.Unchecked += delegate
            {
                if (_updatingDockUi) return;
                PushRowToChart(rowState);
                UpdateDepthSummary();
            };
            midCheck.Checked += delegate
            {
                if (_updatingDockUi) return;
                MsoChart.SetSlotMidlineVisible(rowState.Slot, true);
            };
            midCheck.Unchecked += delegate
            {
                if (_updatingDockUi) return;
                MsoChart.SetSlotMidlineVisible(rowState.Slot, false);
            };
            vdivCombo.SelectionChanged += delegate
            {
                if (_updatingDockUi) return;
                PushRowToChart(rowState);
            };
            if (!isDigital)
            {
                vdivCombo.LostFocus += delegate
                {
                    if (_updatingDockUi) return;
                    PushRowToChart(rowState);
                };
            }
            yBox.TextChanged += delegate
            {
                if (_updatingDockUi) return;
                PushRowToChart(rowState);
            };
            xBox.TextChanged += delegate
            {
                if (_updatingDockUi) return;
                PushRowToChart(rowState);
            };
            btnDown.Click += delegate { NudgeRowY(rowState, -1.0); };
            btnUp.Click += delegate { NudgeRowY(rowState, +1.0); };
            if (scaleDownBtn != null) scaleDownBtn.Click += delegate { NudgeRowScale(rowState, -1.0); };
            if (scaleUpBtn != null) scaleUpBtn.Click += delegate { NudgeRowScale(rowState, +1.0); };

            if (isDigital) DigitalChannelRowsPanel.Children.Add(card);
            else AnalogChannelRowsPanel.Children.Add(card);

            return rowState;
        }

        private static string FormatAxisNumber(double val)
        {
            if (Math.Abs(val) < 1e-9) return "0";
            return val.ToString("0.######", CultureInfo.InvariantCulture);
        }

        private static string FormatScaleVolts(double vpd)
        {
            double av = Math.Abs(vpd);
            if (av >= 1.0) return vpd.ToString("0.####", CultureInfo.InvariantCulture) + " V";
            if (av >= 1e-3) return (vpd * 1e3).ToString("0.####", CultureInfo.InvariantCulture) + " mV";
            return (vpd * 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " \u00b5V";
        }

        private double ActiveStepMagnitude()
        {
            if (StepValueCombo == null) return 0.1;
            string raw = (StepValueCombo.Text ?? "").Trim();
            if (raw.Length == 0 && StepValueCombo.SelectedItem is ComboBoxItem)
            {
                object c = ((ComboBoxItem)StepValueCombo.SelectedItem).Content;
                if (c != null) raw = c.ToString().Trim();
            }
            double v;
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0.0 && !double.IsInfinity(v))
            {
                return v;
            }
            return 0.1;
        }

        private int ActiveStepUnitIndex()
        {
            return StepUnitCombo != null && StepUnitCombo.SelectedIndex >= 0
                ? StepUnitCombo.SelectedIndex
                : 0; // 0 = div, 1 = µV, 2 = mV, 3 = V
        }

        // Math cards may contain products, ratios or cascaded transforms.
        // These are numeric display units; engineering-voltage suffixes from
        // old configurations remain accepted as scale multipliers only.
        private static string FormatMathScale(double value)
        {
            return value.ToString("G6", CultureInfo.InvariantCulture) + " a.u.";
        }

        private static bool TryParseMathScale(string raw, out double value)
        {
            string text = (raw ?? "").Trim();
            if (text.EndsWith("a.u.", StringComparison.OrdinalIgnoreCase))
                text = text.Substring(0, text.Length - 4).Trim();
            bool ignoredSuffix;
            return TryParseEngineeringVolts(text, out value, out ignoredSuffix);
        }

        private static double UnitIndexVoltsScale(int unitIdx)
        {
            if (unitIdx == 1) return 1e-6; // µV
            if (unitIdx == 2) return 1e-3; // mV
            return 1.0;                    // V
        }

        private static bool TryParseEngineeringVolts(string raw, out double volts, out bool hadUnitSuffix)
        {
            volts = 0.0;
            hadUnitSuffix = false;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            double mul = 1.0;
            if (s.EndsWith("uV", StringComparison.OrdinalIgnoreCase)
                || s.EndsWith("\u00b5V", StringComparison.OrdinalIgnoreCase)
                || s.EndsWith("\u03bcV", StringComparison.OrdinalIgnoreCase))
            {
                mul = 1e-6;
                hadUnitSuffix = true;
                s = s.Substring(0, s.Length - 2).Trim();
            }
            else if (s.EndsWith("mV", StringComparison.OrdinalIgnoreCase))
            {
                mul = 1e-3;
                hadUnitSuffix = true;
                s = s.Substring(0, s.Length - 2).Trim();
            }
            else if (s.EndsWith("V", StringComparison.OrdinalIgnoreCase))
            {
                mul = 1.0;
                hadUnitSuffix = true;
                s = s.Substring(0, s.Length - 1).Trim();
            }
            double num;
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out num)
                || double.IsNaN(num) || double.IsInfinity(num))
            {
                return false;
            }
            volts = num * mul;
            return true;
        }

        private static double ResolveRowVoltsPerDiv(DockChannelRowUi row)
        {
            if (row.IsDigital)
            {
                int idx = row.VdivCombo.SelectedIndex;
                return (idx >= 0 && idx < DigitalVdivSteps.Length) ? DigitalVdivSteps[idx] : 5.0;
            }
            int sIdx = row.VdivCombo.SelectedIndex;
            if (sIdx >= 0 && sIdx < AnalogVdivSteps.Length)
            {
                string expected = AnalogVdivLabels[sIdx];
                string curTxt = (row.VdivCombo.Text ?? "").Trim();
                if (curTxt.Length == 0 || string.Equals(curTxt, expected, StringComparison.OrdinalIgnoreCase))
                {
                    return AnalogVdivSteps[sIdx];
                }
            }
            double parsedV;
            bool hadSuffix;
            if (TryParseEngineeringVolts(row.VdivCombo.Text, out parsedV, out hadSuffix) && parsedV >= 1e-5)
            {
                return Math.Min(100.0, parsedV);
            }
            return (sIdx >= 0 && sIdx < AnalogVdivSteps.Length) ? AnalogVdivSteps[sIdx] : 1.0;
        }

        private void NudgeRowY(DockChannelRowUi row, double sign)
        {
            double vpd = ResolveRowVoltsPerDiv(row);
            double cur;
            double parsedV;
            bool hadSuffix;
            if (TryParseEngineeringVolts(row.YPosBox.Text, out parsedV, out hadSuffix))
            {
                cur = hadSuffix ? (parsedV / Math.Max(1e-9, vpd)) : parsedV;
            }
            else
            {
                cur = MsoChart.GetSlotYPosDiv(row.Slot);
            }
            double stepMag = ActiveStepMagnitude();
            int unitIdx = ActiveStepUnitIndex();
            double deltaDiv = unitIdx == 0
                ? (sign * stepMag)
                : (sign * stepMag * UnitIndexVoltsScale(unitIdx) / Math.Max(1e-9, vpd));
            double next = Math.Max(-4.35, Math.Min(4.35, cur + deltaDiv));
            row.YPosBox.Text = FormatAxisNumber(next);
        }

        private void NudgeRowScale(DockChannelRowUi row, double sign)
        {
            if (row == null || row.IsDigital) return;
            double curVpd = ResolveRowVoltsPerDiv(row);
            double stepMag = ActiveStepMagnitude();
            int unitIdx = ActiveStepUnitIndex();
            double nextVpd;
            if (unitIdx == 0)
            {
                if (stepMag >= 1.0)
                {
                    int best = 0;
                    double bestDist = double.PositiveInfinity;
                    for (int i = 0; i < AnalogVdivSteps.Length; i++)
                    {
                        double d = Math.Abs(AnalogVdivSteps[i] - curVpd);
                        if (d < bestDist) { bestDist = d; best = i; }
                    }
                    int nextIdx = Math.Max(0, Math.Min(AnalogVdivSteps.Length - 1, best + (sign > 0 ? 1 : -1)));
                    row.VdivCombo.SelectedIndex = nextIdx;
                    return;
                }
                nextVpd = curVpd * Math.Max(0.05, 1.0 + sign * stepMag);
            }
            else
            {
                nextVpd = curVpd + sign * stepMag * UnitIndexVoltsScale(unitIdx);
            }
            nextVpd = Math.Max(1e-5, Math.Min(100.0, nextVpd));
            _updatingDockUi = true;
            try
            {
                row.VdivCombo.SelectedIndex = -1;
                row.VdivCombo.Text = FormatScaleVolts(nextVpd);
            }
            finally
            {
                _updatingDockUi = false;
            }
            PushRowToChart(row);
        }

        private void PushRowToChart(DockChannelRowUi row)
        {
            if (row == null) return;
            bool vis = row.VisibleCheck.IsChecked == true
                && (!row.IsDigital || row.Slot - NativeMsoUnifiedChart.FirstDigitalSlot < ActiveDigitalLaneLimit());
            double vpd = ResolveRowVoltsPerDiv(row);
            double yDiv;
            double parsedV;
            bool hadSuffix;
            if (TryParseEngineeringVolts(row.YPosBox.Text, out parsedV, out hadSuffix))
            {
                yDiv = hadSuffix ? (parsedV / Math.Max(1e-9, vpd)) : parsedV;
            }
            else
            {
                yDiv = MsoChart.GetSlotYPosDiv(row.Slot);
            }
            double xUs;
            if (!double.TryParse((row.XSkewUsBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out xUs))
            {
                xUs = 0.0;
            }
            string shortLabel = row.IsDigital
                ? ("D" + (row.Slot - NativeMsoUnifiedChart.FirstDigitalSlot).ToString(CultureInfo.InvariantCulture))
                : ("CH" + (row.Slot + 1).ToString(CultureInfo.InvariantCulture));
            MsoChart.ConfigureSlot(row.Slot, vis, vpd, yDiv, xUs * 1e-6, shortLabel);
            if (row.MidlineCheck != null)
            {
                MsoChart.SetSlotMidlineVisible(row.Slot, row.MidlineCheck.IsChecked == true);
            }
            SyncCursorReferenceScale();
        }

        private void SyncDockRowsFromChart()
        {
            _updatingDockUi = true;
            try
            {
                for (int s = 0; s < _channelRows.Length; s++)
                {
                    DockChannelRowUi row = _channelRows[s];
                    if (row == null) continue;
                    row.VisibleCheck.IsChecked = MsoChart.IsSlotVisible(s);
                    if (row.MidlineCheck != null)
                    {
                        row.MidlineCheck.IsChecked = MsoChart.IsSlotMidlineVisible(s);
                    }
                    row.YPosBox.Text = FormatAxisNumber(MsoChart.GetSlotYPosDiv(s));
                    double vpd = MsoChart.GetSlotVoltsPerDiv(s);
                    double[] steps = row.IsDigital ? DigitalVdivSteps : AnalogVdivSteps;
                    int best = 0;
                    double bestDist = double.PositiveInfinity;
                    for (int i = 0; i < steps.Length; i++)
                    {
                        double d = Math.Abs(steps[i] - vpd);
                        if (d < bestDist) { bestDist = d; best = i; }
                    }
                    if (!row.IsDigital && bestDist > 1e-7 * Math.Max(1.0, vpd))
                    {
                        row.VdivCombo.SelectedIndex = -1;
                        row.VdivCombo.Text = FormatScaleVolts(vpd);
                    }
                    else
                    {
                        row.VdivCombo.SelectedIndex = best;
                    }
                }
            }
            finally
            {
                _updatingDockUi = false;
            }
        }

        private void OnQuickStep001(object sender, RoutedEventArgs e)
        {
            if (StepValueCombo != null) StepValueCombo.Text = "0.01";
        }

        private void OnQuickStep01(object sender, RoutedEventArgs e)
        {
            if (StepValueCombo != null) StepValueCombo.Text = "0.1";
        }

        private void OnEnableVisibleMidlines(object sender, RoutedEventArgs e)
        {
            _updatingDockUi = true;
            try
            {
                for (int s = 0; s < _channelRows.Length; s++)
                {
                    if (_channelRows[s] == null) continue;
                    bool on = _channelRows[s].VisibleCheck.IsChecked == true;
                    if (_channelRows[s].MidlineCheck != null) _channelRows[s].MidlineCheck.IsChecked = on;
                    MsoChart.SetSlotMidlineVisible(s, on);
                }
                for (int i = 0; i < _mathCards.Count; i++)
                {
                    MathCardState mc = _mathCards[i];
                    if (!mc.Active) continue;
                    mc.ShowMidline = mc.Visible;
                    if (mc.MidlineCheck != null) mc.MidlineCheck.IsChecked = mc.ShowMidline;
                    MsoChart.SetSlotMidlineVisible(NativeMsoUnifiedChart.FirstMathSlot + mc.MathIndex, mc.ShowMidline);
                }
            }
            finally
            {
                _updatingDockUi = false;
            }
        }

        private void OnClearAllMidlines(object sender, RoutedEventArgs e)
        {
            _updatingDockUi = true;
            try
            {
                for (int s = 0; s < _channelRows.Length; s++)
                {
                    if (_channelRows[s] != null && _channelRows[s].MidlineCheck != null)
                    {
                        _channelRows[s].MidlineCheck.IsChecked = false;
                    }
                    MsoChart.SetSlotMidlineVisible(s, false);
                }
                for (int i = 0; i < _mathCards.Count; i++)
                {
                    _mathCards[i].ShowMidline = false;
                    if (_mathCards[i].MidlineCheck != null) _mathCards[i].MidlineCheck.IsChecked = false;
                    MsoChart.SetSlotMidlineVisible(NativeMsoUnifiedChart.FirstMathSlot + _mathCards[i].MathIndex, false);
                }
            }
            finally
            {
                _updatingDockUi = false;
            }
        }

        private void OnSnapMidlines(object sender, RoutedEventArgs e)
        {
            var targets = new List<int>();
            for (int s = 0; s < _channelRows.Length; s++)
            {
                if (_channelRows[s] != null
                    && _channelRows[s].VisibleCheck.IsChecked == true
                    && _channelRows[s].MidlineCheck != null
                    && _channelRows[s].MidlineCheck.IsChecked == true)
                {
                    targets.Add(s);
                }
            }
            for (int i = 0; i < _mathCards.Count; i++)
            {
                if (_mathCards[i].Active && _mathCards[i].Visible && _mathCards[i].ShowMidline)
                {
                    targets.Add(NativeMsoUnifiedChart.FirstMathSlot + _mathCards[i].MathIndex);
                }
            }

            // If fewer than 2 signals currently have Mid enabled, enable Mid on all visible signals first
            if (targets.Count < 2)
            {
                OnEnableVisibleMidlines(sender, e);
                targets.Clear();
                for (int s = 0; s < _channelRows.Length; s++)
                {
                    if (_channelRows[s] != null && _channelRows[s].VisibleCheck.IsChecked == true) targets.Add(s);
                }
                for (int i = 0; i < _mathCards.Count; i++)
                {
                    if (_mathCards[i].Active && _mathCards[i].Visible)
                    {
                        targets.Add(NativeMsoUnifiedChart.FirstMathSlot + _mathCards[i].MathIndex);
                    }
                }
            }
            if (targets.Count == 0) return;

            double anchorMidDiv;
            double anchorOffsetDiv;
            double unusedVolts;
            if (!MsoChart.TryGetSlotMidlineDiv(targets[0], out anchorMidDiv, out anchorOffsetDiv, out unusedVolts))
            {
                anchorMidDiv = 0.0;
            }
            anchorMidDiv = Math.Max(-3.5, Math.Min(3.5, anchorMidDiv));

            _updatingDockUi = true;
            try
            {
                for (int k = 0; k < targets.Count; k++)
                {
                    int slot = targets[k];
                    double curMidDiv;
                    double midOffsetDiv;
                    double midV;
                    if (!MsoChart.TryGetSlotMidlineDiv(slot, out curMidDiv, out midOffsetDiv, out midV)) continue;
                    double newYPos = Math.Max(-4.35, Math.Min(4.35, anchorMidDiv - midOffsetDiv));
                    if (slot < _channelRows.Length && _channelRows[slot] != null)
                    {
                        _channelRows[slot].YPosBox.Text = FormatAxisNumber(newYPos);
                    }
                    else
                    {
                        int mIdx = slot - NativeMsoUnifiedChart.FirstMathSlot;
                        for (int m = 0; m < _mathCards.Count; m++)
                        {
                            if (_mathCards[m].Active && _mathCards[m].MathIndex == mIdx)
                            {
                                _mathCards[m].YPosDiv = newYPos;
                                if (_mathCards[m].YPosBox != null)
                                {
                                    _mathCards[m].YPosBox.Text = FormatAxisNumber(newYPos);
                                }
                            }
                        }
                    }
                }
            }
            finally
            {
                _updatingDockUi = false;
            }
            for (int s = 0; s < _channelRows.Length; s++) PushRowToChart(_channelRows[s]);
            ReevaluateAllMathCards();
        }

        private void OnPresetDefaultChannels(object sender, RoutedEventArgs e)
        {
            _updatingDockUi = true;
            try
            {
                double[] anaY = new double[] { 2.2, 0.5, -0.5, -1.5 };
                for (int ch = 0; ch < NativeMsoUnifiedChart.AnalogCount; ch++)
                {
                    if (_channelRows[ch] == null) continue;
                    _channelRows[ch].VisibleCheck.IsChecked = ch < 2;
                    _channelRows[ch].YPosBox.Text = anaY[ch].ToString("0.##", CultureInfo.InvariantCulture);
                    _channelRows[ch].XSkewUsBox.Text = "0";
                }
                for (int d = 0; d < _builtDigitalRows; d++)
                {
                    int slot = NativeMsoUnifiedChart.FirstDigitalSlot + d;
                    if (_channelRows[slot] == null) continue;
                    bool on = d < 3;
                    _channelRows[slot].VisibleCheck.IsChecked = on;
                    _channelRows[slot].HasEverBeenShown = on;
                    if (on)
                    {
                        _channelRows[slot].YPosBox.Text = (-1.4 - d * 1.0).ToString("0.##", CultureInfo.InvariantCulture);
                    }
                    _channelRows[slot].XSkewUsBox.Text = "0";
                }
            }
            finally
            {
                _updatingDockUi = false;
            }
            MsoChart.BeginUpdate();
            try
            {
                for (int s = 0; s < _channelRows.Length; s++) PushRowToChart(_channelRows[s]);
            }
            finally { MsoChart.EndUpdate(); }
            UpdateDepthSummary();
        }

        private void OnPresetPortH(object sender, RoutedEventArgs e)
        {
            SetDigitalRangePreset(0, LogicLaws.GroupHLanes - 1);
        }

        private void OnPresetPortD(object sender, RoutedEventArgs e)
        {
            SetDigitalRangePreset(LogicLaws.GroupHLanes, LogicLaws.GroupLanes - 1);
        }

        private void SetDigitalRangePreset(int firstLane, int lastLane)
        {
            int limit = ActiveDigitalLaneLimit();
            if (limit > _builtDigitalRows) EnsureDigitalDockRows(limit);
            _updatingDockUi = true;
            try
            {
                int count = Math.Max(1, lastLane - firstLane + 1);
                double step = Math.Min(0.85, 4.8 / count);
                for (int d = 0; d < _builtDigitalRows; d++)
                {
                    int slot = NativeMsoUnifiedChart.FirstDigitalSlot + d;
                    if (_channelRows[slot] == null) continue;
                    bool on = d >= firstLane && d <= lastLane && d < limit;
                    _channelRows[slot].VisibleCheck.IsChecked = on;
                    _channelRows[slot].HasEverBeenShown = on;
                    if (on)
                    {
                        double y = -0.4 - (d - firstLane) * step;
                        _channelRows[slot].YPosBox.Text = y.ToString("0.##", CultureInfo.InvariantCulture);
                    }
                }
            }
            finally
            {
                _updatingDockUi = false;
            }
            MsoChart.BeginUpdate();
            try
            {
                for (int d = 0; d < _builtDigitalRows; d++)
                {
                    PushRowToChart(_channelRows[NativeMsoUnifiedChart.FirstDigitalSlot + d]);
                }
            }
            finally { MsoChart.EndUpdate(); }
            UpdateDepthSummary();
        }

        private void OnAutoStackVisibleChannels(object sender, RoutedEventArgs e)
        {
            var activeSlots = new List<int>();
            for (int s = 0; s < _channelRows.Length; s++)
            {
                if (_channelRows[s] != null && _channelRows[s].VisibleCheck.IsChecked == true) activeSlots.Add(s);
            }
            for (int i = 0; i < _mathCards.Count; i++)
            {
                if (_mathCards[i].Active && _mathCards[i].Visible)
                {
                    activeSlots.Add(NativeMsoUnifiedChart.FirstMathSlot + _mathCards[i].MathIndex);
                }
            }
            if (activeSlots.Count == 0) return;

            double top = 3.3;
            double bottom = -3.5;
            double step = activeSlots.Count == 1 ? 0.0 : (top - bottom) / (activeSlots.Count - 1);

            _updatingDockUi = true;
            try
            {
                for (int idx = 0; idx < activeSlots.Count; idx++)
                {
                    int slot = activeSlots[idx];
                    double y = Math.Round(top - idx * step, 2);
                    if (slot < _channelRows.Length)
                    {
                        if (_channelRows[slot] != null)
                            _channelRows[slot].YPosBox.Text = y.ToString("0.##", CultureInfo.InvariantCulture);
                    }
                    else
                    {
                        int mIdx = slot - NativeMsoUnifiedChart.FirstMathSlot;
                        for (int m = 0; m < _mathCards.Count; m++)
                        {
                            if (_mathCards[m].MathIndex == mIdx)
                            {
                                _mathCards[m].YPosDiv = y;
                                if (_mathCards[m].YPosBox != null)
                                    _mathCards[m].YPosBox.Text = y.ToString("0.##", CultureInfo.InvariantCulture);
                            }
                        }
                    }
                }
            }
            finally
            {
                _updatingDockUi = false;
            }
            MsoChart.BeginUpdate();
            try
            {
                for (int s = 0; s < _channelRows.Length; s++) PushRowToChart(_channelRows[s]);
                ReevaluateAllMathCards();
            }
            finally { MsoChart.EndUpdate(); }
        }

        // ==================================================================
        // Dynamic Cross-Domain Math Studio (+ Add Math -> M1..M6)
        // ==================================================================

        private static readonly string[] MathOpLabels = new string[]
        {
            "A + B (Sum)",
            "A \u2212 B (Diff)",
            "A \u00d7 B (Multiply)",
            "A / B (Ratio)",
            "Gate(A | B=1)",
            "S&H(A @ B\u2191)",
            "AND(A, B)",
            "OR(A, B)",
            "XOR(A, B)",
            "Difference (display-scaled)",
            "AC accumulator (display-scaled)",
            "dA/dt ([A]/s)",
            "Integral A ([A]*s)"
        };

        private void OnAddMathChannel(object sender, RoutedEventArgs e)
        {
            int freeIdx = -1;
            var used = new HashSet<int>();
            for (int i = 0; i < _mathCards.Count; i++)
            {
                if (_mathCards[i].Active) used.Add(_mathCards[i].MathIndex);
            }
            for (int m = 0; m < NativeMsoUnifiedChart.MathCount; m++)
            {
                if (!used.Contains(m)) { freeIdx = m; break; }
            }
            if (freeIdx < 0)
            {
                MessageBox.Show(this,
                    "Up to 6 simultaneous Cross-Domain Math channels (M1..M6) are supported. Remove an unused card to add another.",
                    "MSO Math Studio", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            int chartSlot = NativeMsoUnifiedChart.FirstMathSlot + freeIdx;
            double cleanY = MsoChart.SuggestCleanYPosDiv(chartSlot);
            var state = new MathCardState
            {
                MathIndex = freeIdx,
                Active = true,
                Visible = true,
                SourceASlot = 0, // CH1
                SourceBSlot = NativeMsoUnifiedChart.FirstDigitalSlot, // D0
                Op = (freeIdx == 0) ? MsoMathOp.GateHigh : MsoMathOp.Add,
                VoltsPerDiv = 1.0,
                YPosDiv = cleanY,
                XSkewUs = 0.0
            };
            _mathCards.Add(state);
            RebuildMathCardsUi();
            PopulateCursorRefCombo();
            ReevaluateAllMathCards();
        }

        private static readonly MsoPeelerMode[] PeelerModesList = new MsoPeelerMode[]
        {
            MsoPeelerMode.PeelToneHarmonics,
            MsoPeelerMode.PeelAmLayer,
            MsoPeelerMode.PeelAskLayer,
            MsoPeelerMode.PeelBpskLayer,
            MsoPeelerMode.PeelFmLayer,
            MsoPeelerMode.CancelReferenceChannel,
            MsoPeelerMode.ZeroPhaseLowPass,
            MsoPeelerMode.ZeroPhaseHighPass,
            MsoPeelerMode.ZeroPhaseBandPass,
            MsoPeelerMode.ZeroPhaseBandStop,
            MsoPeelerMode.DemodAmEnvelope,
            MsoPeelerMode.DemodFmDiscriminator,
            MsoPeelerMode.DemodBpskCostas,
            MsoPeelerMode.DemodAskOok
        };

        private void AutoDetectCardPeelerParameters(MathCardState cardState, out bool detectedFromSignal)
        {
            detectedFromSignal = false;
            if (cardState == null) return;
            int n = _capture != null ? _capture.SampleCount : 0;
            double fs = _capture != null ? _capture.SampleRateHz : 0.0;
            if (n >= 32 && fs > 0.0 && !IsUnavailableMathInput(cardState.SourceASlot))
            {
                double[] srcVec = ExtractSlotVoltageVector(cardState.SourceASlot, n);
                double estFc, estBw;
                // R666 (MS-02): the extractor refuses with null now instead
                // of handing back fabricated zeros.
                if (srcVec != null
                    && MsoSignalPeeler.AutoEstimateCarrierAndMod(srcVec, fs, cardState.PeelerMode, out estFc, out estBw))
                {
                    cardState.PeelerFreqHz = Math.Round(estFc, 2);
                    cardState.PeelerBwHz = Math.Round(estBw, 2);
                    detectedFromSignal = true;
                    return;
                }
            }
            // A failed estimate is not a measurement and must not overwrite
            // the operator's previously chosen parameters with demo defaults.
        }

        private void SavePreDemoChannelLayoutIfNeeded()
        {
            if (_hasPreDemoLayout) return;
            for (int r = 0; r < _channelRows.Length; r++)
            {
                DockChannelRowUi row = _channelRows[r];
                if (row == null) continue;
                _preDemoVisible[r] = row.VisibleCheck != null && row.VisibleCheck.IsChecked == true;
                _preDemoYPos[r] = row.YPosBox != null ? (row.YPosBox.Text ?? "0") : "0";
            }
            _hasPreDemoLayout = true;
        }

        private void RestorePreDemoChannelLayoutIfActive()
        {
            if (!_hasPreDemoLayout) return;
            _updatingDockUi = true;
            try
            {
                for (int r = 0; r < _channelRows.Length; r++)
                {
                    DockChannelRowUi row = _channelRows[r];
                    if (row == null) continue;
                    if (row.VisibleCheck != null) row.VisibleCheck.IsChecked = _preDemoVisible[r];
                    if (row.YPosBox != null && !string.IsNullOrEmpty(_preDemoYPos[r])) row.YPosBox.Text = _preDemoYPos[r];
                }
            }
            finally
            {
                _updatingDockUi = false;
            }
            _hasPreDemoLayout = false;
            RefreshBoardDigitalLaneVisibility();
            for (int r = 0; r < _channelRows.Length; r++)
            {
                if (_channelRows[r] != null) PushRowToChart(_channelRows[r]);
            }
        }

        private void OnClearAllMathStages(object sender, RoutedEventArgs e)
        {
            for (int m = 0; m < NativeMsoUnifiedChart.MathCount; m++)
            {
                MsoChart.ResetMathSlot(m);
            }
            _mathCards.Clear();
            RestorePreDemoChannelLayoutIfActive();
            RebuildMathCardsUi();
            PopulateCursorRefCombo();
            ReevaluateAllMathCards();
            MsoChart.RenderCapture(false);
            StatusText.Text = "Cleared all Math & Signal Peeler stages (M1..M6) and restored original channel layout.";
        }

        private void OnAddPeelerChannel(object sender, RoutedEventArgs e)
        {
            int freeIdx = -1;
            int prevMathIdx = -1;
            var used = new HashSet<int>();
            for (int i = 0; i < _mathCards.Count; i++)
            {
                if (_mathCards[i].Active)
                {
                    used.Add(_mathCards[i].MathIndex);
                    if (_mathCards[i].MathIndex > prevMathIdx) prevMathIdx = _mathCards[i].MathIndex;
                }
            }
            for (int m = 0; m < NativeMsoUnifiedChart.MathCount; m++)
            {
                if (!used.Contains(m)) { freeIdx = m; break; }
            }
            if (freeIdx < 0)
            {
                MessageBox.Show(this,
                    "Up to 6 simultaneous Math / Peeler stages (M1..M6) are supported. Remove an unused card to add another.",
                    "MSO Signal Peeler Studio", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // Ensure any pending upstream stages are freshly evaluated before auto-detecting the next stage's spectrum
            if (_mathCards.Count > 0) ReevaluateAllMathCards();

            int chartSlot = NativeMsoUnifiedChart.FirstMathSlot + freeIdx;
            double cleanY = MsoChart.SuggestCleanYPosDiv(chartSlot);
            int defaultSrcSlot = (prevMathIdx >= 0 && prevMathIdx < freeIdx)
                ? (NativeMsoUnifiedChart.FirstMathSlot + prevMathIdx)
                : 0; // Automatically chain CH1 -> M1 -> M2 -> M3!

            MsoPeelerMode defMode = freeIdx == 0 ? MsoPeelerMode.PeelAmLayer
                : (freeIdx == 1 ? MsoPeelerMode.PeelAskLayer : MsoPeelerMode.PeelToneHarmonics);

            var state = new MathCardState
            {
                MathIndex = freeIdx,
                Active = true,
                Visible = true,
                IsPeelerStage = true,
                SourceASlot = defaultSrcSlot,
                SourceBSlot = 1, // CH2 if CancelReferenceChannel selected
                PeelerMode = defMode,
                PeelerFreqHz = 3500.0,
                PeelerBwHz = 250.0,
                PeelerTolPct = 12.0,
                PeelerHarmonics = 1,
                PeelerOutputExtracted = false,
                VoltsPerDiv = MsoChart.GetSlotVoltsPerDiv(0),
                YPosDiv = cleanY,
                XSkewUs = 0.0
            };
            bool autoDetected;
            AutoDetectCardPeelerParameters(state, out autoDetected);
            _mathCards.Add(state);
            RebuildMathCardsUi();
            PopulateCursorRefCombo();
            ReevaluateAllMathCards();
            if (autoDetected && StatusText != null)
            {
                StatusText.Text = "M" + (freeIdx + 1).ToString(CultureInfo.InvariantCulture)
                    + " Auto-Guided: " + MsoSignalPeeler.ModeDisplayName(state.PeelerMode)
                    + " \u2192 " + (state.LastPeelerSummary ?? "");
            }
        }

        private void OnLoadPeelerCompositeDemo(object sender, RoutedEventArgs e)
        {
            if (_liveActive)
            {
                _liveActive = false;
                _liveTimer.Stop();
                LiveMsoButton.Content = "\u25cf Live";
            }
            const int nSamples = 16000;
            const double fs = 200000.0;
            int[] trueBits;
            double[] pureBpsk;
            double[] composite = MsoSignalPeeler.SynthesizeCompositeAmFmBpsk(nSamples, fs, out trueBits, out pureBpsk);

            var words = new uint[nSamples];
            double spb = fs / 1000.0;
            for (int i = 0; i < nSamples; i++)
            {
                int bitIdx = ((int)(i / spb)) % trueBits.Length;
                if (trueBits[bitIdx] != 0) words[i] |= 1u; // D0 = ground-truth BPSK NRZ bit stream
                if (((int)(2.0 * i / spb) & 1) == 0) words[i] |= 2u; // D1 = 1 kHz symbol clock
            }

            // R668 (MS-10): words[] was built from the SAME bit array and
            // the same index as composite[] and pureBpsk[], a few lines
            // above. Nothing was acquired, so the two domains share an
            // origin by construction and the cross-domain delay is a
            // measurement rather than an assumption. Every capture that
            // arrives from the instrument instead of from this loop
            // leaves Alignment at Unknown, and should.
            _capture = new MixedCapture(new double[][] { composite, pureBpsk }, words, fs,
                LogicLaws.DetectedBoardLanes(CurrentBoardCapabilities()),
                TimeAlignment.SameAcquisition(fs,
                    "synthetic BPSK demo: the lane words and the analog "
                    + "samples are generated together from one bit array"));
            _captureSegmentLen = 0;
            // R654 (MS-05): this demo is the one capture in the product
            // that KNOWS what was transmitted, so it is the one capture
            // that can carry a reference vector. The BPSK decode stage
            // reports a real bit error rate against it, with the 180°
            // ambiguity resolved and named. On any other capture the
            // field stays null and the readout says the BER needs a
            // reference vector rather than printing a number it cannot
            // have measured.
            _bpskReferenceBits = trueBits;
            _sourceNote = "synthetic 3-Layer Composite Demo (AM 28.35 kHz +41\u00b0 + FM 52 kHz \u221263\u00b0 + BPSK 12.12 kHz +28\u00b0)";

            // Clear old math cards and create the 3-stage peeling + Costas recovery chain:
            SavePreDemoChannelLayoutIfNeeded();
            for (int m = 0; m < NativeMsoUnifiedChart.MathCount; m++)
            {
                MsoChart.ResetMathSlot(m);
            }
            _mathCards.Clear();

            // Configure clean vertical layout: CH1 (composite top), M1 (after AM peel), M2 (after FM peel = pure BPSK), M3 (Costas decoded bits), D0 (TX NRZ truth)
            _updatingDockUi = true;
            try
            {
                for (int r = 0; r < _channelRows.Length; r++)
                {
                    DockChannelRowUi row = _channelRows[r];
                    if (row == null) continue;
                    bool vis = (row.Slot == 0) || (row.Slot == NativeMsoUnifiedChart.FirstDigitalSlot);
                    if (row.VisibleCheck != null) row.VisibleCheck.IsChecked = vis;
                    if (row.Slot == 0 && row.YPosBox != null) row.YPosBox.Text = "3.2";
                    if (row.Slot == NativeMsoUnifiedChart.FirstDigitalSlot && row.YPosBox != null) row.YPosBox.Text = "-3.5";
                }
            }
            finally
            {
                _updatingDockUi = false;
            }
            for (int r = 0; r < _channelRows.Length; r++) PushRowToChart(_channelRows[r]);

            _mathCards.Add(new MathCardState
            {
                MathIndex = 0, Active = true, Visible = true, IsPeelerStage = true,
                SourceASlot = 0, SourceBSlot = 1,
                PeelerMode = MsoPeelerMode.PeelAmLayer,
                PeelerFreqHz = 28000.0, PeelerBwHz = 2000.0, PeelerTolPct = 8.0, PeelerHarmonics = 1,
                VoltsPerDiv = 1.0, YPosDiv = 1.6
            });
            _mathCards.Add(new MathCardState
            {
                MathIndex = 1, Active = true, Visible = true, IsPeelerStage = true,
                SourceASlot = NativeMsoUnifiedChart.FirstMathSlot + 0, SourceBSlot = 1,
                PeelerMode = MsoPeelerMode.PeelFmLayer,
                PeelerFreqHz = 52000.0, PeelerBwHz = 4500.0, PeelerTolPct = 8.0, PeelerHarmonics = 1,
                VoltsPerDiv = 1.0, YPosDiv = 0.0
            });
            _mathCards.Add(new MathCardState
            {
                MathIndex = 2, Active = true, Visible = true, IsPeelerStage = true,
                SourceASlot = NativeMsoUnifiedChart.FirstMathSlot + 1, SourceBSlot = 1,
                PeelerMode = MsoPeelerMode.DemodBpskCostas,
                PeelerFreqHz = 12000.0, PeelerBwHz = 1000.0, PeelerTolPct = 8.0, PeelerHarmonics = 1,
                VoltsPerDiv = 1.0, YPosDiv = -1.7
            });

            RebuildMathCardsUi();
            PopulateCursorRefCombo();
            ApplyNewCapture(true);
            MsoChart.SetViewportRange(0.0, 0.016, NativeMsoUnifiedChart.DefaultYMinDiv, NativeMsoUnifiedChart.DefaultYMaxDiv); // frame 16 bits cleanly on open!
            StatusText.Text = "Loaded 3-Layer Composite Peeler Demo: CH1=Raw (AM+FM+BPSK) \u2192 M1 peels AM (locks 28.35 kHz, +41\u00b0) \u2192 M2 peels FM (locks 52 kHz) \u2192 M3 Costas-locks 12.12 kHz BPSK & recovers bits matching D0!";
        }

        private List<KeyValuePair<int, string>> BuildOperandOptions(int maxMathIndexExclusive)
        {
            var list = new List<KeyValuePair<int, string>>();
            for (int ch = 0; ch < NativeMsoUnifiedChart.AnalogCount; ch++)
            {
                list.Add(new KeyValuePair<int, string>(ch, "CH" + (ch + 1).ToString(CultureInfo.InvariantCulture)));
            }
            for (int d = 0; d < NativeMsoUnifiedChart.DigitalCount; d++)
            {
                list.Add(new KeyValuePair<int, string>(
                    NativeMsoUnifiedChart.FirstDigitalSlot + d,
                    LogicLaws.BoardLaneName(CurrentBoardCapabilities(), d,
                        _capture != null ? _capture.LaneCount : 0)));
            }
            for (int i = 0; i < _mathCards.Count; i++)
            {
                if (_mathCards[i].Active && _mathCards[i].MathIndex < maxMathIndexExclusive)
                {
                    int m = _mathCards[i].MathIndex;
                    list.Add(new KeyValuePair<int, string>(
                        NativeMsoUnifiedChart.FirstMathSlot + m,
                        "M" + (m + 1).ToString(CultureInfo.InvariantCulture)));
                }
            }
            return list;
        }

        private void RebuildMathCardsUi()
        {
            MathCardsPanel.Children.Clear();
            for (int i = 0; i < _mathCards.Count; i++)
            {
                MathCardState cardState = _mathCards[i];
                if (!cardState.Active) continue;

                int slot = NativeMsoUnifiedChart.FirstMathSlot + cardState.MathIndex;
                Color color = MsoChart.GetSlotColor(slot);
                string mName = "M" + (cardState.MathIndex + 1).ToString(CultureInfo.InvariantCulture);

                var border = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(0x16, 0x18, 0x22)),
                    BorderBrush = new SolidColorBrush(color),
                    BorderThickness = new Thickness(2, 1, 1, 1),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(6, 5, 6, 5),
                    Margin = new Thickness(0, 0, 0, 6)
                };

                var sp = new StackPanel();

                // Header: [x] M1   [Mid]   [-][V/div][+]   [Remove]
                var hdr = new Grid();
                hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
                hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var visChk = new CheckBox
                {
                    Content = mName,
                    IsChecked = cardState.Visible,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(color),
                    VerticalAlignment = VerticalAlignment.Center
                };
                cardState.VisibleCheck = visChk;
                hdr.Children.Add(visChk);

                var midChk = new CheckBox
                {
                    Content = "Mid",
                    IsChecked = cardState.ShowMidline,
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xC6, 0xDC)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(4, 0, 4, 0),
                    ToolTip = "Toggle dashed (Max + Min)/2 center midline guide on this Math trace."
                };
                cardState.MidlineCheck = midChk;
                Grid.SetColumn(midChk, 1);
                hdr.Children.Add(midChk);

                var mScaleWrap = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 4, 0) };
                var mScaleDown = new Button { Content = "\u2212", Width = 18, Height = 24, FontSize = 10.5, Padding = new Thickness(0), Margin = new Thickness(0, 0, 2, 0) };
                var vdivCombo = new ComboBox
                {
                    Width = 92,
                    MinWidth = 92,
                    Height = 24,
                    Padding = new Thickness(5, 1, 3, 1),
                    FontSize = 11,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    IsEditable = true,
                    ToolTip = "Math scale is numeric units per division; physical units are not tracked through stages."
                };
                int bestV = 12;
                double bestDist = double.PositiveInfinity;
                for (int k = 0; k < AnalogVdivLabels.Length; k++)
                {
                    vdivCombo.Items.Add(FormatMathScale(AnalogVdivSteps[k]));
                    double d = Math.Abs(AnalogVdivSteps[k] - cardState.VoltsPerDiv);
                    if (d < bestDist) { bestDist = d; bestV = k; }
                }
                if (bestDist > 1e-7 * Math.Max(1.0, cardState.VoltsPerDiv))
                {
                    vdivCombo.SelectedIndex = -1;
                    vdivCombo.Text = FormatMathScale(cardState.VoltsPerDiv);
                }
                else
                {
                    vdivCombo.SelectedIndex = bestV;
                }
                cardState.VdivCombo = vdivCombo;
                var mScaleUp = new Button { Content = "+", Width = 18, Height = 24, FontSize = 10.5, Padding = new Thickness(0), Margin = new Thickness(2, 0, 0, 0) };
                mScaleWrap.Children.Add(mScaleDown);
                mScaleWrap.Children.Add(vdivCombo);
                mScaleWrap.Children.Add(mScaleUp);
                Grid.SetColumn(mScaleWrap, 2);
                hdr.Children.Add(mScaleWrap);

                var rmBtn = new Button { Content = "\u2715", Width = 22, Height = 24, FontSize = 10.5, Padding = new Thickness(0) };
                Grid.SetColumn(rmBtn, 3);
                hdr.Children.Add(rmBtn);
                sp.Children.Add(hdr);

                // Expression / Peeler Studio row
                List<KeyValuePair<int, string>> opts = BuildOperandOptions(cardState.MathIndex);
                ComboBox cbA = null, cbOp = null, cbB = null, outModeCombo = null;
                TextBlock freqLbl = null, bwLbl = null, tolLbl = null, harmLbl = null;
                TextBox freqBox = null, bwBox = null, tolBox = null, harmBox = null;
                Button autoPeelBtn = null, applyPeelBtn = null;
                Action refreshPeelParamVisibility = null;

                if (!cardState.IsPeelerStage)
                {
                    var exprGrid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
                    exprGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
                    exprGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
                    exprGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

                    cbA = new ComboBox { Height = 22, FontSize = 10.5, Margin = new Thickness(0, 0, 3, 0) };
                    cbB = new ComboBox { Height = 22, FontSize = 10.5, Margin = new Thickness(3, 0, 0, 0) };
                    int selA = 0, selB = Math.Min(4, opts.Count - 1);
                    for (int k = 0; k < opts.Count; k++)
                    {
                        bool allowed = !IsUnavailableDigitalSlot(opts[k].Key);
                        cbA.Items.Add(new ComboBoxItem { Content = opts[k].Value, IsEnabled = allowed });
                        cbB.Items.Add(new ComboBoxItem { Content = opts[k].Value, IsEnabled = allowed });
                        if (opts[k].Key == cardState.SourceASlot) selA = k;
                        if (opts[k].Key == cardState.SourceBSlot) selB = k;
                    }
                    if (opts.Count > 0)
                    {
                        cardState.SourceASlot = opts[selA].Key;
                        cardState.SourceBSlot = opts[selB].Key;
                    }
                    cbA.SelectedIndex = selA;
                    cbB.SelectedIndex = selB;
                    cbB.IsEnabled = MsoMathEngine.UsesSecondOperand(cardState.Op);

                    cbOp = new ComboBox { Height = 22, FontSize = 10.5 };
                    for (int k = 0; k < MathOpLabels.Length; k++) cbOp.Items.Add(MathOpLabels[k]);
                    cbOp.SelectedIndex = (int)cardState.Op;

                    cardState.SourceACombo = cbA;
                    cardState.OpCombo = cbOp;
                    cardState.SourceBCombo = cbB;
                    Grid.SetColumn(cbA, 0);
                    Grid.SetColumn(cbOp, 1);
                    Grid.SetColumn(cbB, 2);
                    exprGrid.Children.Add(cbA);
                    exprGrid.Children.Add(cbOp);
                    exprGrid.Children.Add(cbB);
                    sp.Children.Add(exprGrid);
                }
                else
                {
                    var peelTopGrid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
                    peelTopGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
                    peelTopGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

                    cbA = new ComboBox { Height = 22, FontSize = 10.5, Margin = new Thickness(0, 0, 4, 0), ToolTip = "Input channel or prior M-stage to peel/filter/decode." };
                    cbB = new ComboBox { Height = 22, FontSize = 10.5, Width = 78, Margin = new Thickness(0, 0, 5, 2), ToolTip = "Reference channel B for 41-tap Wiener adaptive interference cancellation." };
                    int selA = 0, selB = Math.Min(1, opts.Count - 1);
                    for (int k = 0; k < opts.Count; k++)
                    {
                        bool allowed = !IsUnavailableDigitalSlot(opts[k].Key);
                        cbA.Items.Add(new ComboBoxItem { Content = opts[k].Value, IsEnabled = allowed });
                        cbB.Items.Add(new ComboBoxItem { Content = opts[k].Value, IsEnabled = allowed });
                        if (opts[k].Key == cardState.SourceASlot) selA = k;
                        if (opts[k].Key == cardState.SourceBSlot) selB = k;
                    }
                    if (opts.Count > 0)
                    {
                        cardState.SourceASlot = opts[selA].Key;
                        cardState.SourceBSlot = opts[selB].Key;
                    }
                    cbA.SelectedIndex = selA;
                    cbB.SelectedIndex = selB;

                    cbOp = new ComboBox { Height = 22, FontSize = 10.5 };
                    int selMode = 0;
                    for (int k = 0; k < PeelerModesList.Length; k++)
                    {
                        cbOp.Items.Add(MsoSignalPeeler.ModeDisplayName(PeelerModesList[k]));
                        if (PeelerModesList[k] == cardState.PeelerMode) selMode = k;
                    }
                    cbOp.SelectedIndex = selMode;

                    cardState.SourceACombo = cbA;
                    cardState.OpCombo = cbOp;
                    cardState.SourceBCombo = cbB;
                    Grid.SetColumn(cbA, 0);
                    Grid.SetColumn(cbOp, 1);
                    peelTopGrid.Children.Add(cbA);
                    peelTopGrid.Children.Add(cbOp);
                    sp.Children.Add(peelTopGrid);

                    var paramWrap = new WrapPanel { Margin = new Thickness(0, 4, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                    freqLbl = new TextBlock { FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA2, 0xB4)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 2) };
                    freqBox = new TextBox
                    {
                        Width = 62, Height = 20, FontSize = 10.5, FontFamily = new FontFamily("Consolas"),
                        VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 2),
                        Text = cardState.PeelerFreqHz.ToString("0.##", CultureInfo.InvariantCulture),
                        ToolTip = "Approximate carrier / tone / filter cutoff in Hz (Peeler automatically locks exact sub-Hz frequency & phase within ±Tol%)."
                    };
                    paramWrap.Children.Add(freqLbl);
                    paramWrap.Children.Add(freqBox);

                    bwLbl = new TextBlock { FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA2, 0xB4)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 2) };
                    bwBox = new TextBox
                    {
                        Width = 52, Height = 20, FontSize = 10.5, FontFamily = new FontFamily("Consolas"),
                        VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 2),
                        Text = cardState.PeelerBwHz.ToString("0.##", CultureInfo.InvariantCulture),
                        ToolTip = "Modulation / sideband frequency (Hz) for AM, symbol rate (Baud) for ASK/BPSK, peak deviation (Hz) for FM, or bandwidth (Hz) for BPF/Notch."
                    };
                    paramWrap.Children.Add(bwLbl);
                    paramWrap.Children.Add(bwBox);

                    harmLbl = new TextBlock { Text = "Harmonics:", FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA2, 0xB4)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 2) };
                    harmBox = new TextBox
                    {
                        Width = 28, Height = 20, FontSize = 10.5, FontFamily = new FontFamily("Consolas"),
                        VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 2),
                        Text = cardState.PeelerHarmonics.ToString(CultureInfo.InvariantCulture),
                        ToolTip = "Number of harmonics (1..9) to lock & peel jointly with fundamental f0."
                    };
                    paramWrap.Children.Add(harmLbl);
                    paramWrap.Children.Add(harmBox);

                    tolLbl = new TextBlock { Text = "\u00b1Tol%:", FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA2, 0xB4)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 2, 2) };
                    tolBox = new TextBox
                    {
                        Width = 34, Height = 20, FontSize = 10.5, FontFamily = new FontFamily("Consolas"),
                        VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 2),
                        Text = cardState.PeelerTolPct.ToString("0.#", CultureInfo.InvariantCulture),
                        ToolTip = "Automatic carrier search window (±%) around Fc."
                    };
                    paramWrap.Children.Add(tolLbl);
                    paramWrap.Children.Add(tolBox);

                    paramWrap.Children.Add(cbB);
                    sp.Children.Add(paramWrap);

                    var actionWrap = new WrapPanel { Margin = new Thickness(0, 3, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                    outModeCombo = new ComboBox
                    {
                        Height = 20, FontSize = 10, Width = 148, Margin = new Thickness(0, 0, 5, 2),
                        ToolTip = "Choose whether this M-stage displays the Cleaned Residual (after removing the layer) or the Removed Layer itself."
                    };
                    outModeCombo.Items.Add("Out: Cleaned Residual");
                    outModeCombo.Items.Add("Out: Removed Layer");
                    outModeCombo.SelectedIndex = cardState.PeelerOutputExtracted ? 1 : 0;
                    actionWrap.Children.Add(outModeCombo);

                    autoPeelBtn = new Button
                    {
                        Content = "Auto Detect",
                        Height = 20, Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(0, 0, 4, 2),
                        FontSize = 10, FontWeight = FontWeights.SemiBold,
                        Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x26, 0x38)),
                        Foreground = new SolidColorBrush(Color.FromRgb(0x7E, 0xE8, 0xFA)),
                        BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x59, 0x73)),
                        ToolTip = "Automatically scan the input signal spectrum to detect Carrier Fc and Mod Fm / Baud for the selected mode."
                    };
                    actionWrap.Children.Add(autoPeelBtn);

                    applyPeelBtn = new Button
                    {
                        Content = "Lock & Peel",
                        Height = 20, Padding = new Thickness(7, 0, 7, 0), Margin = new Thickness(0, 0, 0, 2),
                        FontSize = 10, FontWeight = FontWeights.SemiBold,
                        Background = new SolidColorBrush(Color.FromRgb(0x19, 0x2B, 0x22)),
                        Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0xE9, 0x9A)),
                        BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x7A, 0x4B)),
                        ToolTip = "Lock onto exact carrier frequency & phase and apply this Peel / Filter / Decode stage."
                    };
                    actionWrap.Children.Add(applyPeelBtn);
                    sp.Children.Add(actionWrap);

                    refreshPeelParamVisibility = delegate
                    {
                        MsoPeelerMode pm = cardState.PeelerMode;
                        bool hasFc = MsoSignalPeeler.UsesPrimaryFrequencyParam(pm);
                        bool hasBw = MsoSignalPeeler.UsesBandwidthParam(pm);
                        bool hasTol = MsoSignalPeeler.UsesToleranceParam(pm);
                        bool hasHarm = MsoSignalPeeler.UsesHarmonicsParam(pm);
                        bool hasRefB = MsoSignalPeeler.UsesReferenceChannel(pm);
                        bool hasOutToggle = MsoSignalPeeler.SupportsOutputLayerToggle(pm);

                        freqLbl.Text = MsoSignalPeeler.PrimaryFrequencyLabel(pm);
                        freqLbl.Visibility = hasFc ? Visibility.Visible : Visibility.Collapsed;
                        freqBox.Visibility = hasFc ? Visibility.Visible : Visibility.Collapsed;

                        bwLbl.Text = MsoSignalPeeler.SecondaryBandwidthLabel(pm);
                        bwLbl.Visibility = hasBw ? Visibility.Visible : Visibility.Collapsed;
                        bwBox.Visibility = hasBw ? Visibility.Visible : Visibility.Collapsed;

                        harmLbl.Text = MsoSignalPeeler.HarmonicsParamLabel(pm);
                        harmLbl.Visibility = hasHarm ? Visibility.Visible : Visibility.Collapsed;
                        harmBox.Visibility = hasHarm ? Visibility.Visible : Visibility.Collapsed;

                        tolLbl.Visibility = hasTol ? Visibility.Visible : Visibility.Collapsed;
                        tolBox.Visibility = hasTol ? Visibility.Visible : Visibility.Collapsed;

                        cbB.Visibility = hasRefB ? Visibility.Visible : Visibility.Collapsed;
                        outModeCombo.Visibility = hasOutToggle ? Visibility.Visible : Visibility.Collapsed;
                        autoPeelBtn.Visibility = hasFc ? Visibility.Visible : Visibility.Collapsed;
                        applyPeelBtn.Content = MsoSignalPeeler.IsDemodMode(pm) ? "Lock & Demod"
                            : (hasOutToggle ? "Lock & Peel" : "Apply Filter");
                    };
                    refreshPeelParamVisibility();
                }

                // Position row: Y(div) [-][box][+] & X(µs)
                var posWrap = new WrapPanel { Margin = new Thickness(0, 4, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                posWrap.Children.Add(new TextBlock
                {
                    Text = "Y(div):",
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA2, 0xB4)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 3, 0)
                });
                var mYDown = new Button { Content = "\u2212", Width = 20, Height = 20, FontSize = 10, Padding = new Thickness(0) };
                var yBox = new TextBox
                {
                    Width = 52,
                    Height = 20,
                    FontSize = 10.5,
                    FontFamily = new FontFamily("Consolas"),
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(2, 0, 2, 0),
                    Text = FormatAxisNumber(cardState.YPosDiv)
                };
                var mYUp = new Button { Content = "+", Width = 20, Height = 20, FontSize = 10, Padding = new Thickness(0) };
                cardState.YPosBox = yBox;
                posWrap.Children.Add(mYDown);
                posWrap.Children.Add(yBox);
                posWrap.Children.Add(mYUp);

                posWrap.Children.Add(new TextBlock
                {
                    Text = "X(\u00b5s):",
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA2, 0xB4)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 3, 0)
                });
                var xBox = new TextBox
                {
                    Width = 48,
                    Height = 20,
                    FontSize = 10.5,
                    FontFamily = new FontFamily("Consolas"),
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Text = cardState.XSkewUs.ToString("0.##", CultureInfo.InvariantCulture)
                };
                cardState.XSkewBox = xBox;
                posWrap.Children.Add(xBox);

                var sendArbBtn = new Button
                {
                    Content = "\u2192 Arb Lab",
                    Height = 20,
                    FontSize = 9.8,
                    Padding = new Thickness(5, 0, 5, 0),
                    Margin = new Thickness(6, 0, 0, 0),
                    ToolTip = "Send this recovered/peeled waveform directly to Arbitrary Waveform Editor & DAC Lab."
                };
                posWrap.Children.Add(sendArbBtn);
                sp.Children.Add(posWrap);

                // Live Analytical Impact Readout
                var impactTxt = new TextBlock
                {
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 10,
                    Foreground = new SolidColorBrush(cardState.IsPeelerStage ? Color.FromRgb(0x9E, 0xF0, 0xB8) : Color.FromRgb(0xC8, 0xD6, 0xEC)),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 0),
                    Text = cardState.IsPeelerStage
                        ? (!string.IsNullOrEmpty(cardState.LastPeelerSummary) ? cardState.LastPeelerSummary : "Capture or load a composite signal to lock & peel.")
                        : (cardState.LastImpact != null ? cardState.LastImpact.SummaryText : "Capture a signal to compute live delta analytics.")
                };
                cardState.ImpactText = impactTxt;
                sp.Children.Add(impactTxt);

                border.Child = sp;
                MathCardsPanel.Children.Add(border);

                // R666 (MS-01): visibility is a display property. Restyle.
                visChk.Checked += delegate { cardState.Visible = true; RestyleAllMathCards(); };
                visChk.Unchecked += delegate { cardState.Visible = false; RestyleAllMathCards(); };
                sendArbBtn.Click += delegate { SendMathCardToArbEditor(cardState); };
                midChk.Checked += delegate
                {
                    cardState.ShowMidline = true;
                    MsoChart.SetSlotMidlineVisible(NativeMsoUnifiedChart.FirstMathSlot + cardState.MathIndex, true);
                };
                midChk.Unchecked += delegate
                {
                    cardState.ShowMidline = false;
                    MsoChart.SetSlotMidlineVisible(NativeMsoUnifiedChart.FirstMathSlot + cardState.MathIndex, false);
                };
                vdivCombo.SelectionChanged += delegate
                {
                    int idx = vdivCombo.SelectedIndex;
                    if (idx >= 0 && idx < AnalogVdivSteps.Length) cardState.VoltsPerDiv = AnalogVdivSteps[idx];
                    RestyleAllMathCards();   // R666 (MS-01): V/div moves no sample.
                };
                vdivCombo.LostFocus += delegate
                {
                    double customVpd;
                    if (vdivCombo.SelectedIndex < 0 && TryParseMathScale(vdivCombo.Text, out customVpd) && customVpd >= 1e-5)
                    {
                        cardState.VoltsPerDiv = Math.Min(100.0, customVpd);
                        RestyleAllMathCards();   // R666 (MS-01): display only.
                    }
                };
                mScaleDown.Click += delegate { NudgeMathScale(cardState, -1.0); };
                mScaleUp.Click += delegate { NudgeMathScale(cardState, +1.0); };
                mYDown.Click += delegate { NudgeMathY(cardState, -1.0); };
                mYUp.Click += delegate { NudgeMathY(cardState, +1.0); };
                cbA.SelectionChanged += delegate
                {
                    int idx = cbA.SelectedIndex;
                    if (idx >= 0 && idx < opts.Count) cardState.SourceASlot = opts[idx].Key;
                    ReevaluateAllMathCards();
                };
                cbB.SelectionChanged += delegate
                {
                    int idx = cbB.SelectedIndex;
                    if (idx >= 0 && idx < opts.Count) cardState.SourceBSlot = opts[idx].Key;
                    ReevaluateAllMathCards();
                };
                if (!cardState.IsPeelerStage)
                {
                    cbOp.SelectionChanged += delegate
                    {
                        int idx = cbOp.SelectedIndex;
                        if (idx >= 0) cardState.Op = (MsoMathOp)idx;
                        cbB.IsEnabled = MsoMathEngine.UsesSecondOperand(cardState.Op);
                        ReevaluateAllMathCards();
                    };
                }
                else
                {
                    Action commitPeelParams = delegate
                    {
                        double fv, bv, tv;
                        int hv;
                        if (freqBox != null && double.TryParse((freqBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fv) && fv > 0.0)
                            cardState.PeelerFreqHz = fv;
                        if (bwBox != null && double.TryParse((bwBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out bv) && bv > 0.0)
                            cardState.PeelerBwHz = bv;
                        if (tolBox != null && double.TryParse((tolBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tv) && tv >= 0.0)
                            cardState.PeelerTolPct = tv;
                        if (harmBox != null && int.TryParse((harmBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out hv) && hv >= 1)
                            cardState.PeelerHarmonics = Math.Min(9, hv);
                        ReevaluateAllMathCards();
                    };
                    cbOp.SelectionChanged += delegate
                    {
                        int idx = cbOp.SelectedIndex;
                        if (idx >= 0 && idx < PeelerModesList.Length)
                        {
                            cardState.PeelerMode = PeelerModesList[idx];
                            if (refreshPeelParamVisibility != null) refreshPeelParamVisibility();
                            bool det;
                            AutoDetectCardPeelerParameters(cardState, out det);
                            if (det)
                            {
                                if (freqBox != null) freqBox.Text = cardState.PeelerFreqHz.ToString("0.##", CultureInfo.InvariantCulture);
                                if (bwBox != null) bwBox.Text = cardState.PeelerBwHz.ToString("0.##", CultureInfo.InvariantCulture);
                            }
                        }
                        commitPeelParams();
                    };
                    if (outModeCombo != null)
                    {
                        outModeCombo.SelectionChanged += delegate
                        {
                            cardState.PeelerOutputExtracted = outModeCombo.SelectedIndex == 1;
                            ReevaluateAllMathCards();
                        };
                    }
                    if (autoPeelBtn != null)
                    {
                        autoPeelBtn.Click += delegate
                        {
                            bool det;
                            AutoDetectCardPeelerParameters(cardState, out det);
                            if (freqBox != null) freqBox.Text = cardState.PeelerFreqHz.ToString("0.##", CultureInfo.InvariantCulture);
                            if (bwBox != null) bwBox.Text = cardState.PeelerBwHz.ToString("0.##", CultureInfo.InvariantCulture);
                            ReevaluateAllMathCards();
                            if (StatusText != null)
                            {
                                StatusText.Text = det
                                    ? (mName + " Auto-Detected: " + (cardState.LastPeelerSummary ?? ""))
                                    : (mName + ": auto-detect could not estimate this input/mode; parameters were kept. Check the source and signal content.");
                            }
                        };
                    }
                    if (applyPeelBtn != null)
                    {
                        applyPeelBtn.Click += delegate
                        {
                            commitPeelParams();
                            if (StatusText != null)
                            {
                                StatusText.Text = mName + " Applied \u2192 " + (cardState.LastPeelerSummary ?? "Capture a signal first.");
                            }
                        };
                    }
                    KeyEventHandler enterCommit = delegate(object s, KeyEventArgs ke)
                    {
                        if (ke.Key == Key.Enter)
                        {
                            commitPeelParams();
                            if (StatusText != null && !string.IsNullOrEmpty(cardState.LastPeelerSummary))
                                StatusText.Text = mName + " Applied \u2192 " + cardState.LastPeelerSummary;
                            ke.Handled = true;
                        }
                    };
                    if (freqBox != null) { freqBox.LostFocus += delegate { commitPeelParams(); }; freqBox.KeyDown += enterCommit; }
                    if (bwBox != null) { bwBox.LostFocus += delegate { commitPeelParams(); }; bwBox.KeyDown += enterCommit; }
                    if (tolBox != null) { tolBox.LostFocus += delegate { commitPeelParams(); }; tolBox.KeyDown += enterCommit; }
                    if (harmBox != null) { harmBox.LostFocus += delegate { commitPeelParams(); }; harmBox.KeyDown += enterCommit; }
                }
                yBox.TextChanged += delegate
                {
                    double yv;
                    bool hadSuf;
                    if (TryParseEngineeringVolts(yBox.Text, out yv, out hadSuf))
                    {
                        cardState.YPosDiv = hadSuf ? (yv / Math.Max(1e-9, cardState.VoltsPerDiv)) : yv;
                        RestyleAllMathCards();   // R666 (MS-01): display only.
                    }
                };
                xBox.TextChanged += delegate
                {
                    double xv;
                    if (double.TryParse((xBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out xv))
                    {
                        cardState.XSkewUs = xv;
                        RestyleAllMathCards();   // R666 (MS-01): display only.
                    }
                };
                rmBtn.Click += delegate
                {
                    int removedSlot = NativeMsoUnifiedChart.FirstMathSlot + cardState.MathIndex;
                    int upstreamFallbackSlot = cardState.SourceASlot;
                    if (upstreamFallbackSlot == removedSlot) upstreamFallbackSlot = 0;

                    cardState.Active = false;
                    cardState.Visible = false;
                    cardState.ShowMidline = false;
                    cardState.EvaluatedSamples = null;

                    // Re-link any downstream stages that were chained to this deleted M-slot so no card points to a dead slot!
                    for (int k = 0; k < _mathCards.Count; k++)
                    {
                        MathCardState downstream = _mathCards[k];
                        if (downstream == null || downstream == cardState) continue;
                        if (downstream.SourceASlot == removedSlot) downstream.SourceASlot = upstreamFallbackSlot;
                        if (downstream.SourceBSlot == removedSlot) downstream.SourceBSlot = 0;
                    }

                    MsoChart.ResetMathSlot(cardState.MathIndex);
                    _mathCards.Remove(cardState);
                    if (_mathCards.Count == 0)
                    {
                        RestorePreDemoChannelLayoutIfActive();
                    }
                    RebuildMathCardsUi();
                    PopulateCursorRefCombo();
                    ReevaluateAllMathCards();
                    MsoChart.RenderCapture(false);
                };
            }
        }

        private void SendMathCardToArbEditor(MathCardState cardState)
        {
            if (cardState == null || cardState.EvaluatedSamples == null || cardState.EvaluatedSamples.Length == 0)
            {
                StatusText.Text = "Capture or evaluate this Math/Peeler stage first before sending to Arb Lab.";
                return;
            }
            if (_capture == null || double.IsNaN(_capture.SampleRateHz)
                || double.IsInfinity(_capture.SampleRateHz) || !(_capture.SampleRateHz > 0.0))
            {
                StatusText.Text = "Cannot send Math/Peeler values without the capture's finite sample rate.";
                return;
            }
            if (MessageBox.Show(this,
                    "Math/Peeler dimensions and calibration are not tracked through all stages. "
                    + "Arb Lab will interpret these numeric values as volts, not preserve their original units. Continue?",
                    "Interpret Math values as volts?", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
            double fs = _capture.SampleRateHz;
            string mName = "MSO M" + (cardState.MathIndex + 1).ToString(CultureInfo.InvariantCulture)
                + (cardState.IsPeelerStage
                    ? (" · " + MsoSignalPeeler.ModeDisplayName(cardState.PeelerMode))
                    : (" · " + cardState.Op.ToString()));
            var win = new ArbWaveEditorWindow(null);
            win.Owner = this;
            win.Show();
            win.LoadExternalWaveform(cardState.EvaluatedSamples, fs, mName);
            StatusText.Text = "Sent " + cardState.EvaluatedSamples.Length.ToString(CultureInfo.InvariantCulture)
                + " samples from " + mName + " to Arbitrary Waveform Editor.";
        }

        private void NudgeMathY(MathCardState card, double sign)
        {
            if (card == null) return;
            double vpd = Math.Max(1e-9, card.VoltsPerDiv);
            double stepMag = ActiveStepMagnitude();
            int unitIdx = ActiveStepUnitIndex();
            double deltaDiv = unitIdx == 0
                ? (sign * stepMag)
                : (sign * stepMag * UnitIndexVoltsScale(unitIdx) / vpd);
            card.YPosDiv = Math.Max(-4.35, Math.Min(4.35, card.YPosDiv + deltaDiv));
            if (card.YPosBox != null) card.YPosBox.Text = FormatAxisNumber(card.YPosDiv);
            RestyleAllMathCards();   // R666 (MS-01): a nudge is not a re-demodulation.
        }

        private void NudgeMathScale(MathCardState card, double sign)
        {
            if (card == null) return;
            double curVpd = Math.Max(1e-5, card.VoltsPerDiv);
            double stepMag = ActiveStepMagnitude();
            int unitIdx = ActiveStepUnitIndex();
            if (unitIdx == 0 && stepMag >= 1.0 && card.VdivCombo != null)
            {
                int best = 0;
                double bestDist = double.PositiveInfinity;
                for (int i = 0; i < AnalogVdivSteps.Length; i++)
                {
                    double d = Math.Abs(AnalogVdivSteps[i] - curVpd);
                    if (d < bestDist) { bestDist = d; best = i; }
                }
                int nextIdx = Math.Max(0, Math.Min(AnalogVdivSteps.Length - 1, best + (sign > 0 ? 1 : -1)));
                card.VdivCombo.SelectedIndex = nextIdx;
                return;
            }
            double nextVpd = unitIdx == 0
                ? (curVpd * Math.Max(0.05, 1.0 + sign * stepMag))
                : (curVpd + sign * stepMag * UnitIndexVoltsScale(unitIdx));
            card.VoltsPerDiv = Math.Max(1e-5, Math.Min(100.0, nextVpd));
            if (card.VdivCombo != null)
            {
                card.VdivCombo.SelectedIndex = -1;
                card.VdivCombo.Text = FormatMathScale(card.VoltsPerDiv);
            }
            RestyleAllMathCards();   // R666 (MS-01): a nudge is not a re-demodulation.
        }

        private bool IsUnavailableDigitalSlot(int slot)
        {
            return slot >= NativeMsoUnifiedChart.FirstDigitalSlot && slot < NativeMsoUnifiedChart.FirstMathSlot
                && slot - NativeMsoUnifiedChart.FirstDigitalSlot >= ActiveDigitalLaneLimit();
        }

        private bool IsUnavailableMathInput(int slot)
        {
            if (_capture == null || slot < 0 || slot >= NativeMsoUnifiedChart.TotalSlotCount) return true;
            if (slot < NativeMsoUnifiedChart.AnalogCount)
                return _capture.AnalogMonitorIsDerived || slot >= _capture.AnalogChannelCount
                    || _capture.Analog[slot] == null || _capture.Analog[slot].Length != _capture.SampleCount;
            if (slot >= NativeMsoUnifiedChart.FirstDigitalSlot && slot < NativeMsoUnifiedChart.FirstMathSlot
                && _capture.DigitalComparatorIsDerived) return true;
            if (IsUnavailableDigitalSlot(slot)) return true;
            if (slot >= NativeMsoUnifiedChart.FirstMathSlot)
            {
                int index = slot - NativeMsoUnifiedChart.FirstMathSlot;
                foreach (MathCardState item in _mathCards)
                    if (item.Active && item.MathIndex == index)
                        return item.EvaluatedSamples == null || item.EvaluatedSamples.Length != _capture.SampleCount;
                return true;
            }
            return false;
        }

        /// <summary>R666 (MS-02): the length the samples of this slot were
        /// actually acquired at, before anything put them on the record's
        /// grid. -1 when the slot has nothing to say.</summary>
        private int SlotNativeLength(int slot)
        {
            if (_capture == null || slot < 0 || slot >= NativeMsoUnifiedChart.TotalSlotCount) return -1;
            if (slot < NativeMsoUnifiedChart.AnalogCount)
                return slot < _capture.AnalogChannelCount && _capture.Analog[slot] != null
                    ? _capture.Analog[slot].Length : -1;
            if (slot >= NativeMsoUnifiedChart.FirstDigitalSlot && slot < NativeMsoUnifiedChart.FirstMathSlot)
                return _capture.Words != null ? _capture.Words.Length : -1;
            if (slot >= NativeMsoUnifiedChart.FirstMathSlot)
            {
                int index = slot - NativeMsoUnifiedChart.FirstMathSlot;
                for (int i = 0; i < _mathCards.Count; i++)
                    if (_mathCards[i].Active && _mathCards[i].MathIndex == index
                        && _mathCards[i].EvaluatedSamples != null)
                        return _mathCards[i].EvaluatedSamples.Length;
            }
            return -1;
        }

        /// <summary>R668 (MS-08): the unit an upstream math stage
        /// produced. A stage that refused (no entry, or a null unit)
        /// poisons everything downstream of it — which is correct: a
        /// chain built on a stage that could not run has no unit, and
        /// saying "volts" there would be the guess this row exists to
        /// remove.</summary>
        private static MsoMathUnit UnitOfStage(
            Dictionary<int, MsoMathUnit> ledger, int stageIndex)
        {
            MsoMathUnit u;
            if (ledger != null && ledger.TryGetValue(stageIndex, out u) && u != null) return u;
            return MsoMathUnit.Incoherent;
        }

        /// <summary>R666 (MS-02): the sentence this operand must carry, or
        /// null when it was already on the record's own grid.</summary>
        private string SlotGridNote(int slot, int targetLength, string what)
        {
            int native = SlotNativeLength(slot);
            if (native < 0) return null;
            MsoMathEngine.GridProvenance p = MsoMathEngine.Describe(native, targetLength, what);
            return p.Native ? null : p.Note;
        }

        private double[] ExtractSlotVoltageVector(int slot, int targetLength)
        {
            if (targetLength <= 0 || IsUnavailableMathInput(slot)) return null;
            if (slot >= 0 && slot < NativeMsoUnifiedChart.AnalogCount)
            {
                double[] src = slot < _capture.AnalogChannelCount ? _capture.Analog[slot] : null;
                return MsoMathEngine.AlignAnalogLength(src, targetLength);
            }
            if (slot >= NativeMsoUnifiedChart.FirstDigitalSlot && slot < NativeMsoUnifiedChart.FirstMathSlot)
            {
                int lane = slot - NativeMsoUnifiedChart.FirstDigitalSlot;
                return MsoMathEngine.DigitalLaneToVolts(_capture.Words, lane, targetLength, MsoMathEngine.DefaultLogicHighVolts);
            }
            if (slot >= NativeMsoUnifiedChart.FirstMathSlot && slot < NativeMsoUnifiedChart.TotalSlotCount)
            {
                int mIdx = slot - NativeMsoUnifiedChart.FirstMathSlot;
                for (int i = 0; i < _mathCards.Count; i++)
                {
                    if (_mathCards[i].Active && _mathCards[i].MathIndex == mIdx && _mathCards[i].EvaluatedSamples != null)
                    {
                        return MsoMathEngine.AlignAnalogLength(_mathCards[i].EvaluatedSamples, targetLength);
                    }
                }
            }
            return null;
        }

        /// <summary>R666 (MS-01): REDRAW THE CARDS, COMPUTE NOTHING.
        ///
        /// V/div, Y position, X skew, visibility and the midline are
        /// DISPLAY properties: not one of them changes a sample. They
        /// nevertheless called ReevaluateAllMathCards(), which re-ran the
        /// whole DSP chain of EVERY active card -- the Costas loop, the
        /// outward lobe scan (up to 512 full-record power evaluations per
        /// tone, each O(n)), the 42-parameter Wiener solve. Nudging a math
        /// trace half a division re-demodulated the capture.
        ///
        /// This is the display half, and it is the ONLY thing those knobs
        /// are allowed to call. It republishes nothing: the samples the
        /// chart already holds are still the right samples.</summary>
        private void RestyleAllMathCards()
        {
            MsoChart.BeginUpdate();
            try
            {
                for (int i = 0; i < _mathCards.Count; i++)
                {
                    MathCardState card = _mathCards[i];
                    if (card == null || !card.Active) continue;
                    int slot = NativeMsoUnifiedChart.FirstMathSlot + card.MathIndex;
                    string badge = "M" + (card.MathIndex + 1).ToString(CultureInfo.InvariantCulture);
                    MsoChart.ConfigureSlot(slot, card.Visible, card.VoltsPerDiv, card.YPosDiv,
                        card.XSkewUs * 1e-6, badge);
                    MsoChart.SetSlotMidlineVisible(slot, card.ShowMidline);
                }
            }
            finally { MsoChart.EndUpdate(); }
            SyncCursorReferenceScale();
        }

        /// <summary>R666 (MS-01): THE MSO MATH CHAIN LEAVES THE UI THREAD.
        ///
        /// Every stage of this chain is a full-record DSP pass, and some of
        /// them are expensive in a way no button can suggest. One tone lock
        /// alone (RefineTonePeakHz) evaluates the windowed power of the
        /// WHOLE record at up to 512 scan points plus 28 golden-section
        /// probes: 540 x n multiply-accumulates for ONE tone, which on a
        /// 524,288-sample record is ~283 million operations. The 41-tap
        /// Wiener canceller builds a 42x42 normal matrix in one pass of
        /// n x 41 x 42 ~= 903 million accumulations on the same record.
        /// Every one of those ran inside the Click/SelectionChanged handler
        /// that asked for it, with the window frozen and no way to cancel.
        ///
        /// Now: the UI thread flattens each stage into a MathEvalJob
        /// (plain numbers and arrays, no controls), the chain is walked on
        /// a worker, and the delivery is marshalled back. The generation
        /// guard is R282i's -- a second request supersedes the first, and a
        /// retired delivery draws nothing.
        ///
        /// The DAG contract is unchanged and is still enforced: a stage may
        /// only consume a LOWER-numbered stage, so the worker can resolve
        /// math inputs from its own results in index order and no cycle or
        /// previous-pass value can enter.</summary>
        private void ReevaluateAllMathCards()
        {
            int n = _capture != null ? _capture.SampleCount : 0;
            double fs = _capture != null ? _capture.SampleRateHz : 0.0;

            // Cards can be removed and re-added, so insertion order is not
            // dependency order. Clear the previous pass first, then evaluate
            // the lower-numbered prerequisites before their dependent cards.
            MathCardState[] ordered = _mathCards.ToArray();
            for (int i = 0; i < ordered.Length; i++)
            {
                ordered[i].EvaluatedSamples = null;
                ordered[i].LastImpact = null;
                ordered[i].LastPeelerSummary = null;
            }
            Array.Sort(ordered, delegate(MathCardState a, MathCardState b) { return a.MathIndex.CompareTo(b.MathIndex); });

            var jobs = new List<MathEvalJob>();
            var cards = new List<MathCardState>();
            for (int i = 0; i < ordered.Length; i++)
            {
                MathCardState card = ordered[i];
                if (!card.Active) continue;
                int slot = NativeMsoUnifiedChart.FirstMathSlot + card.MathIndex;
                string badge = "M" + (card.MathIndex + 1).ToString(CultureInfo.InvariantCulture);

                // The display properties belong to the chart whatever the
                // evaluation decides, and they are published without it.
                MsoChart.ConfigureSlot(slot, card.Visible, card.VoltsPerDiv, card.YPosDiv, card.XSkewUs * 1e-6, badge);
                MsoChart.SetSlotMidlineVisible(slot, card.ShowMidline);

                if (n <= 0 || !(fs > 0.0))
                {
                    card.EvaluatedSamples = null;
                    MsoChart.SetMathSlotData(card.MathIndex, null, 0.0, badge);
                    string reason = card.IsPeelerStage
                        ? "Capture or load a record to run " + MsoSignalPeeler.ModeDisplayName(card.PeelerMode) + "."
                        : "Capture or open a record to evaluate " + MsoMathEngine.OperatorSymbol(card.Op) + ".";
                    if (card.IsPeelerStage) card.LastPeelerSummary = reason;
                    if (card.ImpactText != null) card.ImpactText.Text = reason;
                    continue;
                }

                bool needsB = card.IsPeelerStage
                    ? MsoSignalPeeler.UsesReferenceChannel(card.PeelerMode)
                    : MsoMathEngine.UsesSecondOperand(card.Op);
                // The UI offers only lower-numbered math prerequisites.
                // Enforce that same DAG contract at evaluation too, so a
                // stale or programmatically supplied self/forward reference
                // cannot form a cycle or consume a previous-pass result.
                bool invalidA = card.SourceASlot >= slot && card.SourceASlot < NativeMsoUnifiedChart.TotalSlotCount;
                bool invalidB = needsB && card.SourceBSlot >= slot && card.SourceBSlot < NativeMsoUnifiedChart.TotalSlotCount;
                // R666 (MS-01): a MATH input cannot be judged here -- the
                // stage that produces it has not run yet in this pass. Only
                // the non-math inputs are resolved on the UI thread; the
                // worker refuses an upstream stage that produced nothing.
                bool aIsMath = card.SourceASlot >= NativeMsoUnifiedChart.FirstMathSlot
                    && card.SourceASlot < NativeMsoUnifiedChart.TotalSlotCount;
                bool bIsMath = card.SourceBSlot >= NativeMsoUnifiedChart.FirstMathSlot
                    && card.SourceBSlot < NativeMsoUnifiedChart.TotalSlotCount;
                if (invalidA || invalidB
                    || (!aIsMath && IsUnavailableMathInput(card.SourceASlot))
                    || (needsB && !bIsMath && IsUnavailableMathInput(card.SourceBSlot)))
                {
                    card.EvaluatedSamples = null;
                    MsoChart.SetMathSlotData(card.MathIndex, null, 0.0, badge);
                    string reason = invalidA || invalidB
                        ? "A math stage cannot use itself or a later math stage; choose a lower-numbered stage."
                        : "Input is unavailable on this board/capture or an upstream math stage.";
                    if (card.IsPeelerStage) card.LastPeelerSummary = reason;
                    if (card.ImpactText != null) card.ImpactText.Text = reason;
                    continue;
                }

                MathEvalJob job = new MathEvalJob
                {
                    MathIndex = card.MathIndex,
                    IsPeelerStage = card.IsPeelerStage,
                    Op = card.Op,
                    PeelerMode = card.PeelerMode,
                    PeelerFreqHz = card.PeelerFreqHz,
                    PeelerBwHz = card.PeelerBwHz,
                    PeelerTolPct = card.PeelerTolPct,
                    PeelerHarmonics = card.PeelerHarmonics,
                    PeelerOutputExtracted = card.PeelerOutputExtracted,
                    NeedsB = needsB,
                    // R654 (MS-05): null on every real capture -- a BER
                    // without a known pattern is a self-graded exam.
                    ReferenceBits = card.PeelerMode == MsoPeelerMode.DemodBpskCostas
                        ? _bpskReferenceBits : null,
                    AMathIndex = aIsMath ? card.SourceASlot - NativeMsoUnifiedChart.FirstMathSlot : -1,
                    BMathIndex = (needsB && bIsMath) ? card.SourceBSlot - NativeMsoUnifiedChart.FirstMathSlot : -1
                };
                job.VecA = aIsMath ? null : ExtractSlotVoltageVector(card.SourceASlot, n);
                job.VecB = (needsB && !bIsMath) ? ExtractSlotVoltageVector(card.SourceBSlot, n) : null;
                // R666 (MS-02): a cross-domain operand is a RESAMPLED
                // operand, and the card says so rather than presenting the
                // answer as if both inputs had been measured on one clock.
                job.ANote = SlotGridNote(card.SourceASlot, n, "source A");
                job.BNote = needsB ? SlotGridNote(card.SourceBSlot, n, "source B") : null;
                jobs.Add(job);
                cards.Add(card);

                MsoChart.SetMathSlotData(card.MathIndex, null, 0.0, badge);
                if (card.ImpactText != null)
                {
                    card.ImpactText.Text = "evaluating " + n.ToString("N0", CultureInfo.InvariantCulture)
                        + " sample(s)\u2026";
                }
            }

            SyncCursorReferenceScale();
            if (jobs.Count == 0) return;

            int generation = ++_mathGeneration;
            int sampleCount = n;
            double rate = fs;
            MathEvalJob[] work = jobs.ToArray();
            MathCardState[] owners = cards.ToArray();
            System.Threading.Tasks.Task.Run(delegate
            {
                EvaluateMathJobs(work, rate, sampleCount);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    ApplyMathJobs(generation, work, owners, rate);
                }));
            });
        }

        /// <summary>R666 (MS-01): the worker body. It sees plain arrays and
        /// plain numbers, and it resolves a math input from THIS pass's
        /// results -- never from a card, never from the chart.</summary>
        private static void EvaluateMathJobs(MathEvalJob[] jobs, double fs, int n)
        {
            var produced = new Dictionary<int, double[]>();
            // R668 (MS-08): the unit ledger of the cascade, keyed exactly
            // like `produced` and filled in the same order, so stage k
            // can only ever read units that stage k-1 already wrote.
            var producedUnits = new Dictionary<int, MsoMathUnit>();
            // Provenance is part of a stage's output, not merely its own
            // card text: M2 = integral(M1) must not erase the fact that M1
            // was built from a repeated/decimated foreign grid.
            var producedGridNotes = new Dictionary<int, string>();
            for (int i = 0; i < jobs.Length; i++)
            {
                MathEvalJob job = jobs[i];
                double[] vecA = job.VecA;
                if (job.AMathIndex >= 0)
                {
                    double[] upstream;
                    vecA = produced.TryGetValue(job.AMathIndex, out upstream) && upstream != null
                        ? MsoMathEngine.AlignAnalogLength(upstream, n) : null;
                    string inherited;
                    if (producedGridNotes.TryGetValue(job.AMathIndex, out inherited))
                        job.ANote = inherited;
                }
                double[] vecB = job.VecB;
                if (job.NeedsB && job.BMathIndex >= 0)
                {
                    double[] upstream;
                    vecB = produced.TryGetValue(job.BMathIndex, out upstream) && upstream != null
                        ? MsoMathEngine.AlignAnalogLength(upstream, n) : null;
                    string inherited;
                    if (producedGridNotes.TryGetValue(job.BMathIndex, out inherited))
                        job.BNote = inherited;
                }
                // Repeating source samples changes the physical time axis of
                // derivatives/integrals. A provenance note alone cannot
                // repair their units; require a native input grid.
                if (!job.IsPeelerStage && job.ANote != null
                    && (job.Op == MsoMathOp.Derivative || job.Op == MsoMathOp.DerivativePerSecond
                        || job.Op == MsoMathOp.IntegralAc || job.Op == MsoMathOp.IntegralSeconds))
                {
                    job.Refusal = "Derivative/integral requires native source grid; nearest-sample resampling changes time and area.";
                    continue;
                }
                if (vecA == null || (job.NeedsB && vecB == null))
                {
                    job.Refusal = "Input is unavailable on this board/capture or an upstream math stage.";
                    continue;
                }

                if (job.IsPeelerStage)
                {
                    MsoPeelerRequest preq = new MsoPeelerRequest
                    {
                        Mode = job.PeelerMode,
                        SampleRateHz = fs,
                        ApproxFreqHz = job.PeelerFreqHz,
                        BandwidthOrModHz = job.PeelerBwHz,
                        SearchTolerancePct = job.PeelerTolPct,
                        Harmonics = job.PeelerHarmonics,
                        OutputExtractedLayer = job.PeelerOutputExtracted,
                        ReferenceBits = job.ReferenceBits
                    };
                    MsoPeelerResult pres = MsoSignalPeeler.Process(vecA, vecB, preq);
                    job.Output = pres.OutputSamples;
                    job.Summary = pres.TelemetrySummary;
                    // R668 (MS-08): a peel extracts a LAYER of its input.
                    // It scales nothing and differentiates nothing, so
                    // the unit passes through unchanged — which still has
                    // to be stated, or the stage after it inherits a null
                    // and the chain loses the thread.
                    job.OutputUnit = job.AMathIndex >= 0
                        ? UnitOfStage(producedUnits, job.AMathIndex) : MsoMathUnit.Volts;
                }
                else
                {
                    // R668 (MS-08): THE CHAIN'S UNIT, carried instead of
                    // guessed. An operand that is a raw analog or digital
                    // slot is volts (the digital rows are projected onto
                    // the logic rail before they get here). An operand
                    // that is an UPSTREAM MATH STAGE carries whatever
                    // that stage produced — V/s out of dA/dt, V*s out of
                    // the integral, and "not a quantity" out of a stage
                    // that added two different kinds. That is how
                    //     M1 = dCH1/dt ;  M2 = M1 + CH2
                    // stops printing a tidy "[A]" for a sum of volts and
                    // volts-per-second, and how
                    //     M1 = dCH1/dt ;  M2 = integral of M1
                    // comes back to V.
                    MsoMathUnit unitA = job.AMathIndex >= 0
                        ? UnitOfStage(producedUnits, job.AMathIndex) : MsoMathUnit.Volts;
                    MsoMathUnit unitB = job.NeedsB
                        ? (job.BMathIndex >= 0
                            ? UnitOfStage(producedUnits, job.BMathIndex) : MsoMathUnit.Volts)
                        : MsoMathUnit.Volts;
                    MsoMathResult res = MsoMathEngine.Evaluate(vecA, vecB, job.Op, fs,
                        MsoMathEngine.DefaultLogicHighVolts,
                        MsoMathEngine.DefaultLogicThresholdVolts, unitA, unitB);
                    job.Output = res.Samples;
                    job.Impact = res.Impact;
                    job.OutputUnit = res.Unit;
                    job.Summary = res.Impact != null ? res.Impact.SummaryText : null;
                }
                produced[job.MathIndex] = job.Output;
                producedUnits[job.MathIndex] = job.OutputUnit;
                if (job.Output != null)
                    producedGridNotes[job.MathIndex] = job.ANote == null ? job.BNote
                        : (job.BNote == null ? job.ANote : job.ANote + " " + job.BNote);
            }
        }

        /// <summary>R666 (MS-01): the delivery. A retired generation draws
        /// nothing -- the capture or the settings that produced it are no
        /// longer what the window is showing.</summary>
        private void ApplyMathJobs(int generation, MathEvalJob[] jobs, MathCardState[] owners, double fs)
        {
            if (generation != _mathGeneration) return;
            for (int i = 0; i < jobs.Length; i++)
            {
                MathEvalJob job = jobs[i];
                MathCardState card = owners[i];
                if (card == null || !card.Active) continue;
                string badge = "M" + (card.MathIndex + 1).ToString(CultureInfo.InvariantCulture);
                if (job.Refusal != null)
                {
                    card.EvaluatedSamples = null;
                    MsoChart.SetMathSlotData(card.MathIndex, null, 0.0, badge);
                    if (card.IsPeelerStage) card.LastPeelerSummary = job.Refusal;
                    if (card.ImpactText != null) card.ImpactText.Text = job.Refusal;
                    continue;
                }
                card.EvaluatedSamples = job.Output;
                // R666 (MS-02): the grid note is part of the result, not a
                // footnote -- an answer computed across two clocks is a
                // different kind of answer from one computed on one.
                string grid = job.ANote;
                if (job.BNote != null) grid = grid == null ? job.BNote : (grid + " " + job.BNote);
                string summary = job.Summary;
                if (grid != null) summary = (summary == null ? "" : summary + " \u00b7 ") + grid;
                if (job.IsPeelerStage) card.LastPeelerSummary = summary;
                else card.LastImpact = job.Impact;
                MsoChart.SetMathSlotData(card.MathIndex, job.Output, fs, badge);
                if (card.ImpactText != null && summary != null) card.ImpactText.Text = summary;
            }
            SyncCursorReferenceScale();
        }

        // ==================================================================
        // Right Dock Filter, Collapse & Draggable Oscilloscope Cursors
        // ==================================================================

        private void ApplyDockFilter(int mode)
        {
            CursorsDockSection.Visibility = (mode == 0 || mode == 3) ? Visibility.Visible : Visibility.Collapsed;
            if (VerticalAlignmentSection != null)
            {
                VerticalAlignmentSection.Visibility = (mode == 0 || mode == 1 || mode == 2)
                    ? Visibility.Visible : Visibility.Collapsed;
            }
            MathDockSection.Visibility = (mode == 0 || mode == 2) ? Visibility.Visible : Visibility.Collapsed;
            ChannelsDockSection.Visibility = (mode == 0 || mode == 1) ? Visibility.Visible : Visibility.Collapsed;

            StyleFilterBtn(DockFilterAllBtn, mode == 0);
            StyleFilterBtn(DockFilterChBtn, mode == 1);
            StyleFilterBtn(DockFilterMathBtn, mode == 2);
            StyleFilterBtn(DockFilterCurBtn, mode == 3);
        }

        private static void StyleFilterBtn(Button btn, bool active)
        {
            if (btn == null) return;
            btn.Background = active
                ? new SolidColorBrush(Color.FromRgb(0x2B, 0x5B, 0x84))
                : new SolidColorBrush(Color.FromRgb(0x25, 0x28, 0x32));
            btn.Foreground = active
                ? Brushes.White
                : new SolidColorBrush(Color.FromRgb(0xC8, 0xCE, 0xDC));
        }

        private void OnDockFilterAll(object sender, RoutedEventArgs e) { ApplyDockFilter(0); }
        private void OnDockFilterChannels(object sender, RoutedEventArgs e) { ApplyDockFilter(1); }
        private void OnDockFilterMath(object sender, RoutedEventArgs e) { ApplyDockFilter(2); }
        private void OnDockFilterCursors(object sender, RoutedEventArgs e) { ApplyDockFilter(3); }

        private void OnToggleRightDock(object sender, RoutedEventArgs e)
        {
            _rightDockCollapsed = !_rightDockCollapsed;
            if (_rightDockCollapsed)
            {
                RightDockBorder.Visibility = Visibility.Collapsed;
                RightDockSplitter.Visibility = Visibility.Collapsed;
                RightDockSplitterCol.Width = new GridLength(0);
                RightDockCol.MinWidth = 0;
                RightDockCol.Width = new GridLength(0);
                ToggleRightDockButton.Content = "\u25c2 Signal Dock";
                if (FloatingExpandDockButton != null) FloatingExpandDockButton.Visibility = Visibility.Visible;
            }
            else
            {
                RightDockBorder.Visibility = Visibility.Visible;
                RightDockSplitter.Visibility = Visibility.Visible;
                RightDockSplitterCol.Width = new GridLength(6);
                RightDockCol.MinWidth = 280;
                RightDockCol.Width = new GridLength(388);
                ToggleRightDockButton.Content = "Signal Dock \u25b8";
                if (FloatingExpandDockButton != null) FloatingExpandDockButton.Visibility = Visibility.Collapsed;
            }
        }

        private void PopulateCursorRefCombo()
        {
            if (CursorRefCombo == null) return;
            int prev = CursorRefCombo.SelectedIndex >= 0 ? CursorRefCombo.SelectedIndex : 0;
            CursorRefCombo.Items.Clear();
            for (int ch = 0; ch < NativeMsoUnifiedChart.AnalogCount; ch++)
            {
                CursorRefCombo.Items.Add("CH" + (ch + 1).ToString(CultureInfo.InvariantCulture));
            }
            for (int i = 0; i < _mathCards.Count; i++)
            {
                if (_mathCards[i].Active)
                {
                    CursorRefCombo.Items.Add("M" + (_mathCards[i].MathIndex + 1).ToString(CultureInfo.InvariantCulture));
                }
            }
            CursorRefCombo.SelectedIndex = Math.Min(prev, CursorRefCombo.Items.Count - 1);
            SyncCursorReferenceScale();
        }

        private void SyncCursorReferenceScale()
        {
            if (CursorRefCombo == null || MsoChart == null) return;
            string sel = CursorRefCombo.SelectedItem as string ?? "CH1";
            int slot = 0;
            if (sel.StartsWith("CH", StringComparison.Ordinal))
            {
                int chNum;
                if (int.TryParse(sel.Substring(2), NumberStyles.Integer, CultureInfo.InvariantCulture, out chNum))
                    slot = Math.Max(0, Math.Min(NativeMsoUnifiedChart.AnalogCount - 1, chNum - 1));
            }
            else if (sel.StartsWith("M", StringComparison.Ordinal))
            {
                int mNum;
                if (int.TryParse(sel.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out mNum))
                    slot = NativeMsoUnifiedChart.FirstMathSlot + Math.Max(0, Math.Min(NativeMsoUnifiedChart.MathCount - 1, mNum - 1));
            }
            MsoChart.SetCursorReferenceScale(sel, MsoChart.GetSlotVoltsPerDiv(slot), MsoChart.GetSlotYPosDiv(slot),
                slot < NativeMsoUnifiedChart.AnalogCount);
            UpdateCursorDockReadout();
        }

        private void OnCursorCheckChanged(object sender, RoutedEventArgs e)
        {
            if (MsoChart == null) return;
            MsoChart.SetTimeCursors(EnableXCursorsCheck.IsChecked == true);
            MsoChart.SetVoltageCursors(EnableYCursorsCheck.IsChecked == true);
            UpdateCursorDockReadout();
        }

        private void OnCursorRefChanged(object sender, SelectionChangedEventArgs e)
        {
            SyncCursorReferenceScale();
        }

        private void OnResetCursorsToView(object sender, RoutedEventArgs e)
        {
            if (MsoChart == null) return;
            bool xOn = EnableXCursorsCheck.IsChecked == true;
            bool yOn = EnableYCursorsCheck.IsChecked == true;
            if (!xOn && !yOn)
            {
                EnableXCursorsCheck.IsChecked = true;
                EnableYCursorsCheck.IsChecked = true;
                return;
            }
            MsoChart.SetTimeCursors(false);
            MsoChart.SetVoltageCursors(false);
            MsoChart.SetTimeCursors(xOn);
            MsoChart.SetVoltageCursors(yOn);
            UpdateCursorDockReadout();
        }

        private void OnChartCursorsMoved(object sender, EventArgs e)
        {
            UpdateCursorDockReadout();
        }

        private void UpdateCursorDockReadout()
        {
            if (CursorDockReadout == null || MsoChart == null) return;
            var lines = new List<string>();
            double t1, t2;
            if (MsoChart.TryGetTimeCursors(out t1, out t2))
            {
                double dt = t2 - t1;
                double adt = Math.Abs(dt);
                string fStr = adt > 1e-12 ? ("  1/\u0394t=" + EngineeringFormat.Format(1.0 / adt, "Hz")) : "";
                lines.Add("X1=" + EngineeringFormat.Format(t1, "s") + "  X2=" + EngineeringFormat.Format(t2, "s"));
                lines.Add("\u0394t=" + EngineeringFormat.Format(dt, "s") + fStr);
            }
            double v1, v2;
            if (MsoChart.TryGetCursorValues(out v1, out v2))
            {
                string refLbl = CursorRefCombo != null && CursorRefCombo.SelectedItem != null
                    ? CursorRefCombo.SelectedItem.ToString() : "CH1";
                double dv = v2 - v1;
                string unit = MsoChart.CursorReferenceIsVoltage ? " V" : " a.u.";
                string delta = MsoChart.CursorReferenceIsVoltage ? "\u0394V=" : "\u0394Y=";
                lines.Add("Y[" + refLbl + "] Y1=" + v1.ToString("G6", CultureInfo.InvariantCulture)
                    + unit + "  Y2=" + v2.ToString("G6", CultureInfo.InvariantCulture) + unit);
                lines.Add(delta + (dv >= 0.0 ? "+" : "") + dv.ToString("G6", CultureInfo.InvariantCulture) + unit);
            }
            CursorDockReadout.Text = lines.Count > 0
                ? string.Join("\n", lines.ToArray())
                : "Enable X1/X2 or Y1/Y2 above, then drag markers directly on the MSO chart.";
        }

        // ==================================================================
        // Hardware Depth Law: board-reported single-shot capacity · Deep Host Multi-Burst
        // ==================================================================

        private int ActiveHardwareGroupMask()
        {
            // No descriptor currently defines per-group lane mapping.
            return LogicLaws.DetectedBoardGroups(CurrentBoardCapabilities());
        }

        private void PopulateCorrelationLaneCombo(int laneCount, bool stmPinNames)
        {
            if (CorrLaneCombo == null) return;
            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps = CurrentBoardCapabilities();
            int count = ActiveDigitalLaneLimit();
            if (count == _lastCorrLaneLimit && stmPinNames == _lastCorrStmPins
                && ReferenceEquals(caps, _lastCorrCaps) && CorrLaneCombo.Items.Count == count)
                return;
            _lastCorrLaneLimit = count;
            _lastCorrStmPins = stmPinNames;
            _lastCorrCaps = caps;
            int prev = CorrLaneCombo.SelectedIndex >= 0 ? CorrLaneCombo.SelectedIndex : 0;
            CorrLaneCombo.Items.Clear();
            for (int lane = 0; lane < count; lane++)
            {
                string label = LogicLaws.BoardLaneName(caps, lane,
                    _capture != null ? _capture.LaneCount : 0);
                CorrLaneCombo.Items.Add(label);
            }
            CorrLaneCombo.SelectedIndex = CorrLaneCombo.Items.Count > 0
                ? Math.Min(prev, CorrLaneCombo.Items.Count - 1) : -1;
        }

        private void OnOverviewToggled(object sender, RoutedEventArgs e)
        {
            if (MsoChart == null || CaptureOverviewCheck == null) return;
            MsoChart.SetOverviewVisible(CaptureOverviewCheck.IsChecked == true);
        }

        private void OnAutoScaleAnalog(object sender, RoutedEventArgs e)
        {
            if (MsoChart == null) return;
            MsoChart.AutoScaleVisibleAnalogWithHeadroom();
            SyncDockRowsFromChart();
        }

        private void OnSourceSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LaRateCombo == null) return;
            LaRateCombo.IsEnabled = SourceCombo.SelectedIndex == 0;
            RefreshBoardDigitalLaneVisibility();
            UpdateDepthSummary();
        }

        private void OnRateOrDepthChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateDepthSummary();
        }

        private void OnDepthTextChanged(object sender, TextChangedEventArgs e)
        {
            if (_updatingDepthUi) return;
            UpdateDepthSummary();
        }

        private void OnDepthModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DepthModeCombo == null || DepthBox == null || _updatingDepthUi) return;
            int newMode = DepthModeCombo.SelectedIndex;
            if (newMode == _lastDepthModeIndex) { UpdateDepthSummary(); return; }
            double fs = EffectiveReferenceRateHz();
            int samples;
            string converted, reason;
            if (!MsoDepthPlanner.TryParse(DepthBox.Text, _lastDepthModeIndex, fs, out samples, out reason)
                || !MsoDepthPlanner.TryFormat(samples, newMode, fs, out converted, out reason))
            {
                // Do not reinterpret an invalid old value in the new unit.
                _updatingDepthUi = true;
                try { DepthModeCombo.SelectedIndex = _lastDepthModeIndex; }
                finally { _updatingDepthUi = false; }
                if (StatusText != null) StatusText.Text = reason + " Depth unit unchanged.";
                UpdateDepthSummary();
                return;
            }
            _updatingDepthUi = true;
            try { DepthBox.Text = converted; }
            finally { _updatingDepthUi = false; }
            _lastDepthModeIndex = newMode;
            UpdateDepthSummary();
        }

        private double SelectedLaRateHz()
        {
            if (LaRateCombo == null) return 1000000.0;
            switch (LaRateCombo.SelectedIndex)
            {
                case 0: return 10000000.0;
                case 1: return 5000000.0;
                case 2: return 2000000.0;
                case 3: return 1000000.0;
                case 4: return 500000.0;
                case 5: return 250000.0;
                case 6: return 100000.0;
                case 7: return 50000.0;
                case 8: return 20000.0;
                case 9: return 10000.0;
                default: return 1000000.0;
            }
        }

        private double EffectiveReferenceRateHz()
        {
            int src = SourceCombo != null ? SourceCombo.SelectedIndex : 0;
            if (src == 0) return SelectedLaRateHz();
            if (src == 3) return DemoFs;
            // A file's depth is on its own displayed grid, not an unrelated
            // live Scope Tap's current header.
            if (src == 2) return _capture != null ? _capture.SampleRateHz : 48000.0;
            ScopeTapRunHeader hdr = ScopeTapHub.Current;
            if (hdr != null && (hdr.RunId != 0 || hdr.SampleRateHz != 0.0)) return hdr.SampleRateHz;
            return _capture != null && _capture.SampleRateHz > 0 ? _capture.SampleRateHz : 48000.0;
        }

        private static string DescribeDepthPlan(int samples, int singleShotHw,
            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps, int groups)
        {
            // This is a host-side estimate until the capture queries the port.
            // An unknown/unsupported group must not divide the UI by zero.
            if (singleShotHw <= 0) return " (board capacity unknown)";
            if (samples <= singleShotHw)
            {
                if (LogicLaws.IsStm32BoardProfile(caps) && groups == LogicLaws.GroupH
                    && singleShotHw == LogicLaws.PortHByteSamples)
                    return " (Port H 65.5k DMA; host estimate)";
                return " (single-shot capacity " + singleShotHw.ToString("N0", CultureInfo.InvariantCulture)
                    + " pts; host estimate)";
            }
            long bursts = ((long)samples + singleShotHw - 1) / singleShotHw;
            return " (Host Multi-Burst \u00d7" + bursts.ToString(CultureInfo.InvariantCulture)
                + "; capacity estimate)";
        }

        private void UpdateDepthSummary()
        {
            if (DepthSummaryText == null || DepthBox == null || DepthModeCombo == null) return;
            double fs = EffectiveReferenceRateHz();
            int samples;
            string reason;
            if (!MsoDepthPlanner.TryParse(DepthBox.Text, DepthModeCombo.SelectedIndex, fs, out samples, out reason))
            {
                DepthSummaryText.Text = "= invalid depth";
                return;
            }
            bool boardMode = SourceCombo != null && SourceCombo.SelectedIndex == 0;
            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps = CurrentBoardCapabilities();
            int grpMask = ActiveHardwareGroupMask();
            int singleShotHw = LogicLaws.BoardDepthCeiling(grpMask, caps);
            string modeTag = boardMode ? DescribeDepthPlan(samples, singleShotHw, caps, grpMask) : "";
            double durSec = (double)samples / fs;
            DepthSummaryText.Text = "= " + samples.ToString("N0", CultureInfo.InvariantCulture)
                + " pts \u00b7 " + EngineeringFormat.Format(durSec, "s") + modeTag;
        }

        private bool TryParseDepth(double sampleRateHz, out int depth)
        {
            int mode = DepthModeCombo != null ? DepthModeCombo.SelectedIndex : MsoDepthPlanner.Samples;
            string reason;
            if (MsoDepthPlanner.TryParse(DepthBox != null ? DepthBox.Text : null, mode,
                sampleRateHz, out depth, out reason)) return true;
            string message = reason + " No new view was applied; any previous view remains.";
            if (StatusText != null) StatusText.Text = message;
            // A live timer must not open the same modal dialog on every tick.
            if (!_liveActive)
                MessageBox.Show(this, message, "Mixed Signal Capture", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        private static bool TrySnapshotScopeTap(int maxSamples, out double[][] analog, out double sampleRateHz,
            out string refusal, MsoSnapshotStamp stamp = null)
        {
            analog = null;
            sampleRateHz = 0.0;
            refusal = null;
            bool published = false, threw = false;
            MsoSnapshotTelemetry.Begin();
            try
            {
            if (maxSamples <= 0)
            {
                refusal = "Scope Tap snapshot depth must be positive.";
                return false;
            }
            ScopeTapRunHeader header = ScopeTapHub.Current;
            if (header == null) return false;
            if (!MsoDepthPlanner.IsPositiveFinite(header.SampleRateHz))
            {
                // The initial hub header (id 0, rate 0) simply means no run.
                // A malformed advertised run must not become a digital-only view.
                if (header.RunId != 0 || header.SampleRateHz != 0.0)
                    refusal = "Scope Tap sample rate must be positive and finite.";
                return false;
            }

            // Keep each physical channel at its original slot. MixedCapture
            // currently cannot represent gaps between analog channel numbers.
            int chLimit = ScopeTapHub.Channels.Length;
            var slots = new double[chLimit][];
            // Do not silently ignore a future hub with more physical slots.
            if (chLimit > MixedCapture.MaxAnalogChannels)
                return MsoTapSnapshotGuard.TrySelect(slots, out analog, out refusal);

            if (ScopeTapHub.IsPlanarFftActiveFor(header))
            {
                double[][] planarSlots;
                double planarFs;
                long planarEnd;
                string planarRefusal;
                if (!ScopeTapHub.TrySnapshotPlanarMso(header, maxSamples,
                    out planarSlots, out planarFs, out planarEnd, out planarRefusal))
                {
                    refusal = planarRefusal;
                    return false;
                }
                if (!MsoTapSnapshotGuard.TrySelect(planarSlots, out analog, out refusal))
                    return false;
                sampleRateHz = planarFs;
                if (stamp != null) stamp.Set(header.RunId, planarEnd, header.Running);
                published = true;
                return true;
            }

            // SnapshotLatest cannot return more than one ring's capacity.
            // Do not allocate millions of doubles per channel to ask for it.
            int snapshotCapacity = Math.Min(maxSamples, ScopeTapChannel.RingCapacity);
            var buffers = new double[chLimit][];
            var counts = new int[chLimit];
            try
            {
                // Take any discarded scratch before copying starts. Missing
                // buffers are allocated just before their own channel copy:
                // batching new large arrays worsened stable-full GC in tests.
                for (int i = 0; i < chLimit; i++)
                    buffers[i] = ScopeTapHub.TryTakeMsoScratch(i, snapshotCapacity);
                long firstEnd = -1;
                bool differentEnds = false;
                long subscriptionEpoch = ScopeTapHub.MsoSubscriptionEpoch;
                var snapshotVersions = new long[chLimit];
                bool triggered = string.Equals(header.Mode, "triggered", StringComparison.Ordinal);
                object firstWindowId = null;
                for (int c = 0; c < chLimit; c++)
                {
                    var buf = buffers[c];
                    if (buf == null)
                    {
                        buf = ScopeTapHub.RentMsoScratch(c, snapshotCapacity);
                        buffers[c] = buf;
                    }
                    long endWritten;
                    bool identityMismatch;
                    object windowId;
                    int got = ScopeTapHub.Channels[c].SnapshotLatestForMso(buf, header,
                        out endWritten, out identityMismatch, out windowId, out snapshotVersions[c]);
                    if (identityMismatch)
                    {
                        refusal = "Scope Tap run or observed feed provenance changed or was unverified; wait for a consistent new capture.";
                        return false;
                    }
                    if (got > 0)
                    {
                        if (triggered)
                        {
                            if (windowId == null || (firstWindowId != null
                                && !object.ReferenceEquals(firstWindowId, windowId)))
                            {
                                refusal = "Scope Tap channels belong to different triggered windows; wait and retry.";
                                return false;
                            }
                            firstWindowId = windowId;
                        }
                        if (firstEnd < 0) firstEnd = endWritten;
                        else if (endWritten != firstEnd) differentEnds = true;
                        counts[c] = got;
                    }
                }
                // Every header update creates a new immutable object. A change
                // while copying channels is refused, even if each copy was safe.
                if (!object.ReferenceEquals(header, ScopeTapHub.Current))
                {
                    refusal = "Scope Tap header changed during snapshot; wait and retry.";
                    return false;
                }
                if (subscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch)
                {
                    refusal = "Scope Tap subscription changed during snapshot; wait and retry.";
                    return false;
                }
                // Each channel is locked separately. Revalidate every slot,
                // including empty ones, after all copies: this establishes a
                // common instant at which the copied ring states coexisted.
                // It is a conservative software observation, not a shared clock.
                for (int c = 0; c < chLimit; c++)
                {
                    if (!ScopeTapHub.Channels[c].IsMsoSnapshotCurrent(snapshotVersions[c]))
                    {
                        refusal = "Scope Tap channel state changed during snapshot; wait and retry.";
                        return false;
                    }
                }
                // Either global identity may change while the channel stamps are
                // being checked. Recheck both after the last channel gate.
                if (!object.ReferenceEquals(header, ScopeTapHub.Current))
                {
                    refusal = "Scope Tap header changed during snapshot; wait and retry.";
                    return false;
                }
                if (subscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch)
                {
                    refusal = "Scope Tap subscription changed during snapshot; wait and retry.";
                    return false;
                }
                // Trimming can allocate and copy, so postpone it until all
                // channel and shared-identity checks have succeeded.
                for (int c = 0; c < chLimit; c++)
                {
                    int got = counts[c];
                    if (got <= 0) continue;
                    var buf = buffers[c];
                    if (got < buf.Length)
                    {
                        var trimmed = new double[got];
                        Array.Copy(buf, 0, trimmed, 0, got);
                        slots[c] = trimmed;
                    }
                    else
                    {
                        slots[c] = buf;
                    }
                }
                // Trimming can itself take time. A header or subscriber
                // change during it must not escape the shared-identity guard.
                if (!object.ReferenceEquals(header, ScopeTapHub.Current))
                {
                    refusal = "Scope Tap header changed during snapshot; wait and retry.";
                    return false;
                }
                if (subscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch)
                {
                    refusal = "Scope Tap subscription changed during snapshot; wait and retry.";
                    return false;
                }
                if (!MsoTapSnapshotGuard.TrySelect(slots, out analog, out refusal)) return false;
                if (differentEnds)
                {
                    analog = null;
                    refusal = "Scope Tap channel feed positions differ; relative channel alignment is unknown.";
                    return false;
                }
                sampleRateHz = header.SampleRateHz;
                if (stamp != null) stamp.Set(header.RunId, firstEnd, header.Running);
                // Full-size rows are the returned owned data, not scratch any
                // longer. Partial rows were copied into independent arrays.
                for (int i = 0; i < chLimit; i++)
                    if (object.ReferenceEquals(slots[i], buffers[i])) buffers[i] = null;
                published = true;
                return true;
            }
            finally
            {
                // A failed/throwing attempt must not expose pooled storage.
                if (!published) { analog = null; sampleRateHz = 0.0; }
                for (int i = 0; i < chLimit; i++)
                    ScopeTapHub.ReturnMsoScratch(i, buffers[i]);
            }
            }
            catch { threw = true; throw; }
            finally { MsoSnapshotTelemetry.Complete(published && !threw, refusal, threw); }
        }

        // An additional complete optimistic snapshot is allowed only on a
        // live rolling request whose first attempt lost a race. It is not a
        // shared lock, a physical time anchor, or a guarantee of freshness.
        // The scratch cap bounds extra requested samples, not elapsed time,
        // in-flight memory, or producer latency. Manual and triggered captures
        // keep their original single-attempt behaviour.
        private static bool TryRetryLiveScopeTap(int maxSamples, ScopeTapRunHeader plannedHeader, long plannedEpoch,
            long plannedBoundaryEpoch, ref double[][] analog, ref double sampleRateHz, ref string refusal,
            MsoSnapshotStamp stamp = null)
        {
            if (plannedHeader == null || !string.Equals(plannedHeader.Mode, "rolling", StringComparison.Ordinal)
                || maxSamples <= 0 || maxSamples > ScopeTapHub.MaxRetainedMsoScratchSamples
                || (refusal != "Scope Tap channel state changed during snapshot; wait and retry."
                    && refusal != "Scope Tap channel feed positions differ; relative channel alignment is unknown."))
                return false;
            if (!object.ReferenceEquals(plannedHeader, ScopeTapHub.Current))
            {
                analog = null; sampleRateHz = 0.0;
                refusal = "Scope Tap header changed between snapshot attempts; wait and retry.";
                return false;
            }
            if (plannedEpoch != ScopeTapHub.MsoSubscriptionEpoch)
            {
                analog = null; sampleRateHz = 0.0;
                refusal = "Scope Tap subscription changed between snapshot attempts; wait and retry.";
                return false;
            }
            if (plannedBoundaryEpoch != ScopeTapHub.MsoBoundaryEpoch)
            {
                analog = null; sampleRateHz = 0.0;
                refusal = "Scope Tap gap, clear, or observed feed state changed between snapshot attempts; wait and retry.";
                return false;
            }
            bool success = TrySnapshotScopeTap(maxSamples, out analog, out sampleRateHz, out refusal, stamp);
            // A second attempt is allowed to publish only under the same
            // header and subscriber epoch as the first, including after trim.
            if (!object.ReferenceEquals(plannedHeader, ScopeTapHub.Current))
            {
                analog = null; sampleRateHz = 0.0;
                refusal = "Scope Tap header changed during snapshot retry; wait and retry.";
                return false;
            }
            if (plannedEpoch != ScopeTapHub.MsoSubscriptionEpoch)
            {
                analog = null; sampleRateHz = 0.0;
                refusal = "Scope Tap subscription changed during snapshot retry; wait and retry.";
                return false;
            }
            if (plannedBoundaryEpoch != ScopeTapHub.MsoBoundaryEpoch)
            {
                analog = null; sampleRateHz = 0.0;
                refusal = "Scope Tap gap, clear, or observed feed state changed during snapshot retry; wait and retry.";
                return false;
            }
            return success;
        }

        private static bool TrySnapshotScopeTapReusing(int maxSamples, double[][] reusableTapSlots,
            out double[][] analog, out double sampleRateHz, out string refusal, MsoSnapshotStamp stamp = null)
        {
            if (reusableTapSlots != null && maxSamples > 0)
            {
                ScopeTapRunHeader header = ScopeTapHub.Current;
                if (header != null && MsoDepthPlanner.IsPositiveFinite(header.SampleRateHz)
                    && ScopeTapHub.Channels.Length <= MixedCapture.MaxAnalogChannels
                    && ScopeTapHub.IsPlanarFftActiveFor(header))
                {
                    analog = null;
                    sampleRateHz = 0.0;
                    refusal = null;
                    bool published = false, threw = false;
                    MsoSnapshotTelemetry.Begin();
                    try
                    {
                        double[][] planarSlots;
                        double planarFs;
                        long planarEnd;
                        string planarRefusal;
                        if (!ScopeTapHub.TrySnapshotPlanarMsoReusing(header, maxSamples, reusableTapSlots,
                            out planarSlots, out planarFs, out planarEnd, out planarRefusal))
                        {
                            refusal = planarRefusal;
                            return false;
                        }
                        if (!MsoTapSnapshotGuard.TrySelect(planarSlots, out analog, out refusal))
                            return false;
                        sampleRateHz = planarFs;
                        if (stamp != null) stamp.Set(header.RunId, planarEnd, header.Running);
                        published = true;
                        return true;
                    }
                    catch { threw = true; throw; }
                    finally { MsoSnapshotTelemetry.Complete(published && !threw, refusal, threw); }
                }
            }
            return TrySnapshotScopeTap(maxSamples, out analog, out sampleRateHz, out refusal, stamp);
        }

        private static bool TryRetryLiveScopeTapReusing(int maxSamples, ScopeTapRunHeader plannedHeader, long plannedEpoch,
            long plannedBoundaryEpoch, double[][] reusableTapSlots,
            ref double[][] analog, ref double sampleRateHz, ref string refusal, MsoSnapshotStamp stamp = null)
        {
            if (reusableTapSlots == null)
                return TryRetryLiveScopeTap(maxSamples, plannedHeader, plannedEpoch, plannedBoundaryEpoch,
                    ref analog, ref sampleRateHz, ref refusal, stamp);
            if (plannedHeader == null || !string.Equals(plannedHeader.Mode, "rolling", StringComparison.Ordinal)
                || maxSamples <= 0 || maxSamples > ScopeTapHub.MaxRetainedMsoScratchSamples
                || (refusal != "Scope Tap channel state changed during snapshot; wait and retry."
                    && refusal != "Scope Tap channel feed positions differ; relative channel alignment is unknown."))
                return false;
            if (!object.ReferenceEquals(plannedHeader, ScopeTapHub.Current))
            {
                analog = null; sampleRateHz = 0.0;
                refusal = "Scope Tap header changed between snapshot attempts; wait and retry.";
                return false;
            }
            if (plannedEpoch != ScopeTapHub.MsoSubscriptionEpoch)
            {
                analog = null; sampleRateHz = 0.0;
                refusal = "Scope Tap subscription changed between snapshot attempts; wait and retry.";
                return false;
            }
            if (plannedBoundaryEpoch != ScopeTapHub.MsoBoundaryEpoch)
            {
                analog = null; sampleRateHz = 0.0;
                refusal = "Scope Tap gap, clear, or observed feed state changed between snapshot attempts; wait and retry.";
                return false;
            }
            bool success = TrySnapshotScopeTapReusing(maxSamples, reusableTapSlots, out analog, out sampleRateHz, out refusal, stamp);
            if (!object.ReferenceEquals(plannedHeader, ScopeTapHub.Current))
            {
                analog = null; sampleRateHz = 0.0;
                refusal = "Scope Tap header changed during snapshot retry; wait and retry.";
                return false;
            }
            if (plannedEpoch != ScopeTapHub.MsoSubscriptionEpoch)
            {
                analog = null; sampleRateHz = 0.0;
                refusal = "Scope Tap subscription changed during snapshot retry; wait and retry.";
                return false;
            }
            if (plannedBoundaryEpoch != ScopeTapHub.MsoBoundaryEpoch)
            {
                analog = null; sampleRateHz = 0.0;
                refusal = "Scope Tap gap, clear, or observed feed state changed during snapshot retry; wait and retry.";
                return false;
            }
            return success;
        }

        // ==================================================================
        // Single & Live MSO Acquisition (including Deep Host Multi-Burst)
        // ==================================================================

        private void OnToggleLiveMso(object sender, RoutedEventArgs e)
        {
            if (_liveActive)
            {
                _liveActive = false;
                _liveTimer.Stop();
                LiveMsoButton.Content = "\u25cf Live";
                StatusText.Text = "Live MSO stopped — Left-drag to Pan, Right-drag to Zoom In/Out.";
                UpdateMsoObservation();
                return;
            }
            int src = SourceCombo != null ? SourceCombo.SelectedIndex : 0;
            if (src == 2)
            {
                StatusText.Text = "Live MSO requires Board LA + Scope Tap, Scope Tap Only, or Demo source.";
                return;
            }
            _liveActive = true;
            LiveMsoButton.Content = "\u25a0 Stop";
            UpdateMsoObservation();
            RunCapturePass(true);
            _liveTimer.Start();
        }

        private void OnLiveTimerTick(object sender, EventArgs e)
        {
            UpdateMsoObservation();
            if (!_liveActive) { _liveTimer.Stop(); return; }
            if (_capturing) return;
            Enf.OcsFFT.Transport.EnfDevice activeBoard = BoardSession.Device;
            bool boardStreaming = activeBoard != null
                && activeBoard.State == Enf.OcsFFT.Core.Devices.DeviceState.Streaming;
            int targetMs = boardStreaming ? 300 : 160;
            if ((int)_liveTimer.Interval.TotalMilliseconds != targetMs)
                _liveTimer.Interval = TimeSpan.FromMilliseconds(targetMs);
            RunCapturePass(true);
        }

        private void OnCapture(object sender, RoutedEventArgs e)
        {
            if (_liveActive)
            {
                _liveActive = false;
                _liveTimer.Stop();
                LiveMsoButton.Content = "\u25cf Live";
            }
            RunCapturePass(false);
        }

        private void RunCapturePass(bool isLiveTick)
        {
            if (_capturing) return;

            int mode = SourceCombo != null ? SourceCombo.SelectedIndex : 0;
            if (mode == 2)
            {
                if (!isLiveTick) OnOpenEnfcap(this, new RoutedEventArgs());
                return;
            }

            if (mode == 3)
            {
                int demoDepth;
                if (!TryParseDepth(DemoFs, out demoDepth)) return;
                if (isLiveTick) demoDepth = Math.Min(demoDepth, 65536);
                try
                {
                    _capture = MixedDemo.Generate(DemoFs, demoDepth);
                    _bpskReferenceBits = null;   // R654 (MS-05): a reference belongs to ONE capture
                    _captureSegmentLen = 0;
                    _sourceNote = "synthetic demo (777 Hz + comparator/counter)";
                    ApplyNewCapture(!isLiveTick);
                }
                catch (Exception ex)
                {
                    if (!isLiveTick)
                        MessageBox.Show(this, ex.Message, "Capture failed", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                return;
            }

            ScopeTapRunHeader tapHdr = ScopeTapHub.Current;
            bool hasAdvertisedTap = tapHdr != null && (tapHdr.RunId != 0 || tapHdr.SampleRateHz != 0.0);
            double refTapFs = hasAdvertisedTap ? tapHdr.SampleRateHz : 48000.0;

            bool reuseLiveBuffers = isLiveTick && _mathCards.Count == 0;
            int nextBank = _liveBufferBank ^ 1;
            double[][] tapScratch = null;
            MixedCapture.MixedCaptureBuffers captureScratch = null;
            if (reuseLiveBuffers)
            {
                if (_liveTapScratch[nextBank] == null || _liveTapScratch[nextBank].Length != ScopeTapHub.Channels.Length)
                    _liveTapScratch[nextBank] = new double[ScopeTapHub.Channels.Length][];
                tapScratch = _liveTapScratch[nextBank];
                captureScratch = _liveCaptureBuffers[nextBank];
            }

            if (mode == 1)
            {
                int tapDepth;
                if (!TryParseDepth(refTapFs, out tapDepth)) return;
                if (isLiveTick) tapDepth = Math.Min(tapDepth, 49152);
                _capturing = true;
                if (!isLiveTick)
                {
                    CaptureButton.IsEnabled = false;
                    StatusText.Text = "Capturing Scope Tap\u2026";
                }
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    double[][] onlyTap = null;
                    double onlyFs = 0.0;
                    string onlyRefusal = null;
                    var onlyStamp = new MsoSnapshotStamp();
                    MixedCapture candidate = null;
                    string note = null;
                    string numericRefusal = null;
                    try
                    {
                        long onlyTapEpoch = isLiveTick ? ScopeTapHub.MsoSubscriptionEpoch : 0L;
                        long onlyBoundaryEpoch = isLiveTick ? ScopeTapHub.MsoBoundaryEpoch : 0L;
                        if (TrySnapshotScopeTapReusing(tapDepth, tapScratch, out onlyTap, out onlyFs, out onlyRefusal, onlyStamp)
                            || (isLiveTick && TryRetryLiveScopeTapReusing(tapDepth, tapHdr, onlyTapEpoch,
                                onlyBoundaryEpoch, tapScratch, ref onlyTap, ref onlyFs, ref onlyRefusal, onlyStamp)))
                        {
                            if (!object.ReferenceEquals(tapHdr, ScopeTapHub.Current))
                            {
                                onlyRefusal = "Scope Tap header changed while planning the snapshot.";
                            }
                            else
                            {
                                MsoLiveAlignmentGuard.TryAlignReusing(onlyTap, onlyFs, null, 0.0, 0, tapDepth,
                                    captureScratch, out candidate, out note, out numericRefusal);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        onlyRefusal = "Scope Tap capture failed: " + ex.Message;
                    }
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_msoClosed) return;
                        _capturing = false;
                        CaptureButton.IsEnabled = true;
                        if (onlyRefusal != null)
                        {
                            StatusText.Text = onlyRefusal + " No new view was applied; any previous view remains.";
                            return;
                        }
                        if (candidate == null)
                        {
                            if (numericRefusal != null)
                                StatusText.Text = numericRefusal + " No new view was applied; any previous view remains.";
                            else if (!isLiveTick)
                                StatusText.Text = "Scope Tap has no samples yet \u2014 start a run in Oscilloscope, or pick Board LA / .enfcap / Demo.";
                            return;
                        }
                        if (!object.ReferenceEquals(tapHdr, ScopeTapHub.Current))
                        {
                            StatusText.Text = "Scope Tap header changed before publication. No new view was applied; any previous view remains.";
                            return;
                        }
                        if (reuseLiveBuffers) _liveBufferBank = nextBank;
                        _capture = candidate;
                        _bpskReferenceBits = null;   // R654 (MS-05): a reference belongs to ONE capture
                        _captureSegmentLen = 0;
                        bool planarNow = ScopeTapHub.IsPlanarFftActiveFor(tapHdr);
                        _sourceNote = note + (planarNow ? " [Planar lockstep]" : " [Scope Tap timing and continuity unverified]")
                            + (!planarNow && tapDepth > ScopeTapChannel.RingCapacity
                                ? " [Scope Tap history limited to " + ScopeTapChannel.RingCapacity.ToString("N0", CultureInfo.InvariantCulture)
                                    + " samples/channel; view may be shorter]" : "");
                        ApplyNewCapture(!isLiveTick, onlyStamp);
                    }));
                });
                return;
            }

            // Mode 0: Real STM32H743 Board LA + Live Scope Tap MSO
            Enf.OcsFFT.Transport.EnfDevice activeBoard = BoardSession.Device;
            bool boardStreaming = activeBoard != null
                && activeBoard.State == Enf.OcsFFT.Core.Devices.DeviceState.Streaming;

            int laRate = (int)SelectedLaRateHz();
            int depth;
            if (!TryParseDepth(laRate, out depth)) return;
            // Concurrent Board LA (TIM4 + DMA2 + GPIOH/D) is hardware-isolated from
            // ADC (TIM6/8/3 + DMA1); cap live-tick depth while ADC streams so USB/CDC
            // block reads stay brief and do not perturb ENF_Poll latency.
            if (isLiveTick) depth = Math.Min(depth, boardStreaming ? 16384 : 49152);
            if (!isLiveTick) _boardLaCooldownUntilTicks = 0L;

            int tapAsk = depth;
            bool tapDepthCapped = false;
            if (hasAdvertisedTap)
            {
                string planRefusal;
                if (!MsoDepthPlanner.TryPlanTapSamples(depth, laRate, tapHdr.SampleRateHz,
                    out tapAsk, out tapDepthCapped, out planRefusal))
                {
                    StatusText.Text = planRefusal + " No new view was applied; any previous view remains.";
                    return;
                }
            }
            string tapDepthNote = (tapDepthCapped
                ? " [Scope Tap request capped at " + MsoDepthPlanner.MaxSamples.ToString("N0", CultureInfo.InvariantCulture) + " samples]" : "")
                + (!ScopeTapHub.IsPlanarFftActiveFor(tapHdr) && tapAsk > ScopeTapChannel.RingCapacity
                    ? " [Scope Tap history limited to " + ScopeTapChannel.RingCapacity.ToString("N0", CultureInfo.InvariantCulture)
                            + " samples/channel; view may be shorter]" : "");
            double[][] tapAnalog = null;
            double tapFs = 0.0;
            string held = Workbench.Current.DisabledReason(WorkbenchInstruments.LogicAnalyzer);
            int grpMask = ActiveHardwareGroupMask();
            var app = Application.Current as App;
            EnfBoardSettings link = app != null && app.Config != null
                ? app.Config.EnfBoard : new EnfBoardSettings();

            _capturing = true;
            if (!isLiveTick)
            {
                CaptureButton.IsEnabled = false;
                StatusText.Text = "Capturing board MSO @ " + (laRate / 1000.0).ToString("N0", CultureInfo.InvariantCulture)
                    + " kS/s (" + EngineeringFormat.Format((double)depth / laRate, "s") + ")\u2026";
            }

            bool skipBoardInLiveCooldown = held != null
                || (isLiveTick && System.Diagnostics.Stopwatch.GetTimestamp() < _boardLaCooldownUntilTicks);
            string cachedBoardErr = held != null
                ? ("LA held: " + held)
                : _lastBoardLaError;

            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                uint[] words = null;
                double actualLaRate = laRate;
                int segLen = 0;
                int burstCount = 0;
                int capturedLaneExtent = 0;
                bool capturedOnStm32 = false;
                bool boardRateAssumed = false;
                bool boardIntegrityFailure = false;
                string boardErr = null;
                string freshTapRefusal = null;
                ScopeTapRunHeader freshTapHeader = null;
                var freshStamp = new MsoSnapshotStamp();
                bool hasTap = false;
                if (skipBoardInLiveCooldown)
                {
                    boardErr = cachedBoardErr;
                }
                else
                {
                bool claimedBoardLa = false;
                try
                {
                    string laOwner;
                    if (!Workbench.Current.TryClaim(WorkbenchResources.BoardLogicHardware,
                        WorkbenchInstruments.MixedSignal, out laOwner))
                    {
                        throw new InvalidOperationException("Board Logic Analyzer hardware is currently in use by "
                            + (WorkbenchInstruments.LabelOf(laOwner) ?? laOwner) + ".");
                    }
                    claimedBoardLa = true;
                    Enf.OcsFFT.Transport.EnfDevice board = BoardSession.Device ?? BoardSession.EnsureOpen(link);
                    // Opening the board may change the descriptor after the UI
                    // snapshot; always acquire its full advertised groups.
                    grpMask = LogicLaws.DetectedBoardGroups(board.Capabilities);
                    capturedOnStm32 = LogicLaws.IsStm32BoardProfile(board.Capabilities);
                    capturedLaneExtent = LogicLaws.CaptureLaneExtent(board.Capabilities, grpMask);
                    if (capturedLaneExtent <= 0)
                        throw new InvalidOperationException("The selected group width is not described by this board.");
                    int hwPoolMax = board.QueryLogicDepthMax(grpMask);
                    if (hwPoolMax <= 0) hwPoolMax = LogicLaws.BoardDepthCeiling(grpMask, board.Capabilities);
                    if (hwPoolMax <= 0)
                        throw new InvalidOperationException("The board did not report a usable LA capture capacity.");

                    if (depth <= hwPoolMax)
                    {
                        // One board-record attempt; a missing loss report does not prove continuity.
                        Enf.OcsFFT.Transport.EnfDevice.EnfLogicCapture rec = board.CaptureRecord(
                            laRate, depth, 0, 0, 0,
                            LogicLaws.SettleMsFor(depth, laRate), grpMask);
                        if (double.IsNaN(rec.ActualRateHz) || double.IsInfinity(rec.ActualRateHz)
                            || rec.ActualRateHz < 0)
                        {
                            boardIntegrityFailure = true;
                            throw new InvalidOperationException("Board LA returned an invalid sample rate.");
                        }
                        if (rec.ActualRateHz > 0) actualLaRate = rec.ActualRateHz;
                        else boardRateAssumed = true;
                        if (rec.Words != null && rec.Words.Length > 0)
                        {
                            if (rec.Words.Length > depth)
                            {
                                boardIntegrityFailure = true;
                                throw new InvalidOperationException("Board LA returned more words than requested.");
                            }
                            words = UnpackGroupWords(rec.Words);
                        }
                        burstCount = 1;
                    }
                    else
                    {
                        // Deep Host Multi-Burst MSO: stream multiple hardware bursts into host PC RAM!
                        int chunk = hwPoolMax;
                        // Keep CAP-M2's conservative attempt marker even if
                        // a later board error falls back to analog-only data.
                        // It blocks flat export; it is not a physical timestamp.
                        segLen = chunk;
                        int plannedBursts = Math.Min(160, (depth + chunk - 1) / chunk);
                        var totalWords = new List<uint>(depth);
                        int completedBursts = 0;
                        for (int b = 0; b < plannedBursts && totalWords.Count < depth; b++)
                        {
                            int ask = Math.Min(chunk, depth - totalWords.Count);
                            if (b < plannedBursts - 1) ask = chunk; // non-final seams require a full uniform stride
                            Enf.OcsFFT.Transport.EnfDevice.EnfLogicCapture rec = board.CaptureRecord(
                                laRate, ask, 0, 0, 0,
                                LogicLaws.SettleMsFor(ask, laRate), grpMask);
                            if (double.IsNaN(rec.ActualRateHz) || double.IsInfinity(rec.ActualRateHz)
                                || rec.ActualRateHz < 0)
                            {
                                boardIntegrityFailure = true;
                                throw new InvalidOperationException("A board LA burst returned an invalid sample rate.");
                            }
                            double burstRate = rec.ActualRateHz > 0 ? rec.ActualRateHz : laRate;
                            if (rec.ActualRateHz == 0) boardRateAssumed = true;
                            if (completedBursts > 0 && burstRate != actualLaRate)
                            {
                                boardIntegrityFailure = true;
                                throw new InvalidOperationException("Board LA burst rates differ; one uniform segment grid cannot represent them.");
                            }
                            actualLaRate = burstRate;
                            int got = rec.Words == null ? 0 : rec.Words.Length;
                            if (got == 0 || got > ask || (got < ask && b < plannedBursts - 1))
                            {
                                boardIntegrityFailure = true;
                                throw new InvalidOperationException("A board LA burst returned an invalid or short non-final segment; seam positions are unknown.");
                            }
                            uint[] part = UnpackGroupWords(rec.Words);
                            for (int i = 0; i < part.Length; i++) totalWords.Add(part[i]);
                            completedBursts++;
                        }
                        if (totalWords.Count > 0)
                        {
                            words = totalWords.ToArray();
                            burstCount = completedBursts;
                        }
                    }
                }
                catch (Exception ex)
                {
                    boardErr = ex.Message;
                    if (isLiveTick && !boardIntegrityFailure)
                    {
                        _lastBoardLaError = boardErr;
                        _boardLaCooldownUntilTicks = System.Diagnostics.Stopwatch.GetTimestamp()
                            + 3L * System.Diagnostics.Stopwatch.Frequency;
                    }
                }
                finally
                {
                    if (claimedBoardLa)
                        Workbench.Current.Release(WorkbenchResources.BoardLogicHardware, WorkbenchInstruments.MixedSignal);
                }
                }
                if (!skipBoardInLiveCooldown && boardErr == null)
                {
                    _lastBoardLaError = null;
                    _boardLaCooldownUntilTicks = 0L;
                }

                // Discard the earlier tap regardless of whether the board
                // succeeded. A fresh snapshot is not proof of sync, but an
                // empty/refused fresh snapshot must not revive stale rows.
                try
                {
                    double[][] freshTap = null;
                    double freshFs = 0.0;
                    ScopeTapRunHeader freshHeader = ScopeTapHub.Current;
                    freshTapHeader = freshHeader;
                    int freshAsk = tapAsk;
                    bool freshCapped = tapDepthCapped;
                    // A single-shot result can use the returned count and
                    // board-reported rate. Replan against the current tap
                    // header rather than the stale pre-capture request.
                    if (words != null && segLen == 0 && freshHeader != null
                        && (freshHeader.RunId != 0 || freshHeader.SampleRateHz != 0.0))
                    {
                        if (!MsoDepthPlanner.TryPlanReturnedTapSamples(words.Length, actualLaRate,
                            freshHeader.SampleRateHz, out freshAsk, out freshCapped, out freshTapRefusal))
                            freshAsk = 0;
                    }
                    if (freshTapRefusal == null)
                    {
                        long freshTapEpoch = isLiveTick ? ScopeTapHub.MsoSubscriptionEpoch : 0L;
                        long freshBoundaryEpoch = isLiveTick ? ScopeTapHub.MsoBoundaryEpoch : 0L;
                        hasTap = TrySnapshotScopeTapReusing(freshAsk, tapScratch, out freshTap, out freshFs, out freshTapRefusal, freshStamp);
                        if (!hasTap && isLiveTick)
                            hasTap = TryRetryLiveScopeTapReusing(freshAsk, freshHeader, freshTapEpoch,
                                freshBoundaryEpoch, tapScratch, ref freshTap, ref freshFs, ref freshTapRefusal, freshStamp);
                        if (!object.ReferenceEquals(freshHeader, ScopeTapHub.Current))
                        {
                            hasTap = false;
                            freshTap = null;
                            freshFs = 0.0;
                            freshTapRefusal = "Scope Tap header changed while planning the fresh snapshot; wait and retry.";
                        }
                        tapDepthNote = (freshCapped
                            ? " [Scope Tap request capped at " + MsoDepthPlanner.MaxSamples.ToString("N0", CultureInfo.InvariantCulture) + " samples]" : "")
                            + (freshAsk > ScopeTapChannel.RingCapacity
                                ? " [Scope Tap history limited to " + ScopeTapChannel.RingCapacity.ToString("N0", CultureInfo.InvariantCulture)
                                    + " samples/channel; view may be shorter]" : "");
                    }
                    else hasTap = false;
                    tapAnalog = freshTap;
                    tapFs = freshFs;
                }
                catch (Exception ex)
                {
                    hasTap = false;
                    tapAnalog = null;
                    tapFs = 0.0;
                    freshTapRefusal = "Scope Tap snapshot failed: " + ex.Message;
                }

                if (boardIntegrityFailure)
                    freshTapRefusal = "Board LA capture refused: " + boardErr;

                bool planarFresh = hasTap && freshTapHeader != null && ScopeTapHub.IsPlanarFftActiveFor(freshTapHeader);
                MixedCapture alignedCandidate = null;
                string alignNote = null;
                string alignRefusal = null;
                string outputSpanNote = "";
                if (freshTapRefusal == null && (words != null || hasTap))
                {
                    try
                    {
                        if (segLen > 0 && hasTap && words != null)
                        {
                            alignRefusal = "Mixed Scope Tap and multi-burst LA cannot be aligned with reliable seam positions.";
                        }
                        else
                        {
                            int alignTarget = words != null ? words.Length : depth;
                            bool singleShotMixed = hasTap && words != null && segLen == 0;
                            bool outputCapped = false;
                            string numericRefusal = null;
                            if (singleShotMixed && !MsoOutputSpanPlanner.TryPlanSingleShot(
                                words.Length, actualLaRate, tapFs, out alignTarget, out outputCapped, out numericRefusal))
                            {
                                alignRefusal = numericRefusal;
                            }
                            else if (!MsoLiveAlignmentGuard.TryAlignReusing(
                                tapAnalog, tapFs,
                                words, words != null ? actualLaRate : 0.0,
                                words != null ? capturedLaneExtent : 0,
                                alignTarget, captureScratch, out alignedCandidate, out alignNote, out numericRefusal))
                            {
                                alignRefusal = numericRefusal;
                            }
                            else
                            {
                                outputSpanNote = !singleShotMixed ? "" :
                                    (words.Length < depth ? " [board LA returned "
                                        + words.Length.ToString("N0", CultureInfo.InvariantCulture) + " of "
                                        + depth.ToString("N0", CultureInfo.InvariantCulture)
                                        + " requested words; view may be shorter]" : "")
                                    + (outputCapped ? " [aligned grid capped at "
                                        + MsoDepthPlanner.MaxSamples.ToString("N0", CultureInfo.InvariantCulture)
                                        + " samples; view may be shorter]" : "")
                                    + (alignedCandidate.SampleCount < alignTarget
                                        ? " [aligned view shorter than relative grid limit; source history may be insufficient]" : "");
                                if (segLen > 0 && words != null && words.Length < depth)
                                    outputSpanNote += " [board LA returned " + words.Length.ToString("N0", CultureInfo.InvariantCulture)
                                        + " of " + depth.ToString("N0", CultureInfo.InvariantCulture) + " requested words]";
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        alignRefusal = "Alignment failed: " + ex.Message;
                    }
                }

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_msoClosed) return;
                    _capturing = false;
                    CaptureButton.IsEnabled = true;
                    if (freshTapRefusal != null)
                    {
                        StatusText.Text = freshTapRefusal + " No new view was applied; any previous view remains.";
                        return;
                    }
                    if (words == null && !hasTap)
                    {
                        if (_liveActive)
                        {
                            _liveActive = false;
                            _liveTimer.Stop();
                            LiveMsoButton.Content = "\u25cf Live";
                        }
                        StatusText.Text = "Board LA unavailable (" + (boardErr ?? "no words")
                            + ") and Scope Tap is idle \u2014 connect STM32H743, start Oscilloscope, or open .enfcap / Demo.";
                        return;
                    }
                    if (alignRefusal != null || alignedCandidate == null)
                    {
                        StatusText.Text = (alignRefusal ?? "Alignment failed.") + " No new view was applied; any previous view remains.";
                        return;
                    }
                    if (hasTap && !object.ReferenceEquals(freshTapHeader, ScopeTapHub.Current))
                    {
                        StatusText.Text = "Scope Tap header changed before publication. No new view was applied; any previous view remains.";
                        return;
                    }
                    try
                    {
                        if (reuseLiveBuffers) _liveBufferBank = nextBank;
                        MixedCapture candidate = alignedCandidate;
                        _capture = segLen > 0 ? candidate.WithSegmentLength(segLen) : candidate;
                        _bpskReferenceBits = null;   // R654 (MS-05): a reference belongs to ONE capture
                        _captureSegmentLen = segLen;
                        string depthProvenance = words == null ? " [no board LA words]"
                            : (burstCount > 1
                                ? (" [Deep Host Multi-Burst: " + burstCount + " bursts; nominal stride " + segLen.ToString("N0", CultureInfo.InvariantCulture) + " samples]")
                                : (capturedOnStm32 ? " [7-Pin Port H 1-Byte 65.5k DMA]"
                                    : " [" + capturedLaneExtent.ToString(CultureInfo.InvariantCulture) + " advertised digital lanes]"));
                        string tapHint = hasTap ? "" : " \u00b7 [Tip: Start Oscilloscope to feed Analog CH1..CH"
                            + ScopeTapHub.Channels.Length.ToString(CultureInfo.InvariantCulture) + " via Scope Tap]";
                        string tapTag = !hasTap ? ""
                            : (planarFresh ? " [Planar lockstep]" : " [relative alignment only; Scope Tap timing and continuity unverified]" + tapDepthNote);
                        _sourceNote = (boardErr != null
                            ? (alignNote + " [board LA skipped: " + boardErr + "]")
                            : alignNote) + depthProvenance + tapHint
                            + (words != null && boardRateAssumed
                                ? " [board LA rate not reported for at least one capture; requested rate used and unverified]" : "")
                            + tapTag
                            + outputSpanNote;
                        ApplyNewCapture(!isLiveTick, hasTap ? freshStamp : null);
                    }
                    catch (Exception ex)
                    {
                        StatusText.Text = "Alignment failed: " + ex.Message;
                    }
                }));
            });
        }

        private static uint[] UnpackGroupWords(ushort[] rawWords)
        {
            var res = new uint[rawWords.Length];
            // Preserve every bit from the wire. The profile gates visibility
            // and the current STM32 firmware itself masks its seven inputs;
            // truncating here would corrupt wider boards and saved captures.
            for (int i = 0; i < rawWords.Length; i++)
            {
                res[i] = rawWords[i];
            }
            return res;
        }

        // ==================================================================
        // Unified .enfcap v1 / v2 File Open & Save
        // ==================================================================

        private static bool IsOpenedCapturePath(string candidate, string openedPath)
        {
            if (string.IsNullOrWhiteSpace(candidate) || string.IsNullOrWhiteSpace(openedPath)) return false;
            return string.Equals(System.IO.Path.GetFullPath(candidate), System.IO.Path.GetFullPath(openedPath),
                StringComparison.OrdinalIgnoreCase);
        }

        private void OnOpenEnfcap(object sender, RoutedEventArgs e)
        {
            if (_liveActive || _capturing)
            {
                string busy = "Stop Live and wait for the current capture before opening a file. No new file was applied; any previous view remains displayed.";
                StatusText.Text = busy;
                MessageBox.Show(this, busy, "Mixed Signal Capture", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var dlg = new OpenFileDialog
            {
                Title = "Open Mixed-Signal or Analog Capture (.enfcap)",
                Filter = "ENF Capture (*.enfcap)|*.enfcap|All Files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            bool fileApplied = false;
            try
            {
                UnifiedCapture unified = CaptureFile.LoadUnifiedForMixedCapture(dlg.FileName);
                // Duration depth is expressed on the same fastest grid that
                // FromUnified will use, not automatically on the LA clock.
                double fileFs = 0.0;
                if (unified.Digital != null && unified.Digital.Count > 0 && unified.Digital[0].SampleRateHz > 0)
                    fileFs = unified.Digital[0].SampleRateHz;
                if (unified.Analog != null && unified.Analog.Count > 0 && unified.Analog[0].SampleRateHz > fileFs)
                    fileFs = unified.Analog[0].SampleRateHz;
                if (!(fileFs > 0)) fileFs = 48000.0;

                int depth;
                // Invalid depth is a refusal, not permission to open a
                // different-sized view behind the user's warning.
                if (!TryParseDepth(fileFs, out depth)) return;

                // Convert into a candidate first: FromUnified preflights the
                // whole file before cropping/resampling and can refuse it.
                string note;
                MixedCapture candidate = MixedCapture.FromUnified(unified, depth, out note);
                string openedPath = System.IO.Path.GetFullPath(dlg.FileName);
                string sourceNote = System.IO.Path.GetFileName(dlg.FileName) + " — " + note
                    + " [aligned view; Save exports a derived file]";
                _capture = candidate;
                _bpskReferenceBits = null;   // R654 (MS-05): a reference belongs to ONE capture
                _captureSegmentLen = 0;
                _openedEnfcapPath = openedPath;
                _openedEnfcapView = candidate;
                _sourceNote = sourceNote;
                fileApplied = true;
                if (SourceCombo != null) SourceCombo.SelectedIndex = 2;
                ApplyNewCapture(true);
            }
            catch (Exception ex)
            {
                string state = fileApplied
                    ? "The file was applied, but the view may be incomplete."
                    : "The new file was not applied; any previous view remains displayed.";
                StatusText.Text = state;
                MessageBox.Show(this, ex.Message + "\n\n" + state, "Open .enfcap failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private bool CanExportMsoView(MixedCapture expected)
        {
            string reason = MsoExportGuard.RefusalReason(expected, _capture,
                _captureSegmentLen, _liveActive, _capturing);
            if (reason == null) return true;
            StatusText.Text = reason;
            MessageBox.Show(this, reason, "MSO export blocked", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        private void OnSaveEnfcap(object sender, RoutedEventArgs e)
        {
            if (_capture == null) return;
            MixedCapture candidate = _capture;
            if (!CanExportMsoView(candidate)) return;
            // Freeze source ownership before any modal dialog can pump UI events.
            string openedPath = _openedEnfcapPath;
            bool openedView = object.ReferenceEquals(candidate, _openedEnfcapView);
            string candidateSourceNote = _sourceNote;
            var dlg = new SaveFileDialog
            {
                Title = "Export Aligned MSO View (.enfcap v2)",
                Filter = "ENF Unified Capture (*.enfcap)|*.enfcap|All Files (*.*)|*.*",
                FileName = "mso_aligned.enfcap",
                OverwritePrompt = false
            };
            if (dlg.ShowDialog(this) != true) return;
            if (!CanExportMsoView(candidate)) return;
            try
            {
                if (IsOpenedCapturePath(dlg.FileName, openedPath))
                {
                    MessageBox.Show(this, "Choose a different file name. The opened capture is protected from an aligned export.",
                        "Original capture protected", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (openedView)
                {
                    string warning = "This export contains the aligned MSO view, not the original file. Samples may be cropped or resampled; extra groups, events, metadata and any recorded gap markers are not preserved. Choose a new file name and keep the original capture.";
                    if (MessageBox.Show(this, warning + "\n\nExport anyway?", "Export derived MSO view",
                        MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                }
                if (!CanExportMsoView(candidate)) return;
                // This view does not retain the calibration snapshot of the
                // source acquisition. Never stamp the board's CURRENT table
                // onto an older file, demo or other already-captured samples.
                var unified = new UnifiedCapture
                {
                    CreatedUtc = DateTime.UtcNow,
                    SourceType = "mso/aligned-view",
                    Notes = "Derived MSO view; samples may be cropped or resampled. Continuity, synchronization and sample provenance are unverified. "
                        + (candidate.AnalogMonitorIsDerived ? "Generated analog monitor omitted. " : "")
                        + (candidate.DigitalComparatorIsDerived ? "Generated digital comparator omitted. " : "")
                        + "View source: " + (candidateSourceNote ?? "not specified")
                };
                if (!string.IsNullOrWhiteSpace(candidateSourceNote))
                    unified.SourceParams["mso_view_source"] = candidateSourceNote;
                for (int c = 0; !candidate.AnalogMonitorIsDerived && c < candidate.AnalogChannelCount; c++)
                {
                    unified.Analog.Add(new AnalogChannel
                    {
                        Name = "CH" + (c + 1).ToString(CultureInfo.InvariantCulture),
                        Samples = candidate.Analog[c],
                        SampleRateHz = candidate.SampleRateHz,
                        ProbeScale = 1.0,
                        Unit = "V"
                    });
                }
                if (!candidate.DigitalComparatorIsDerived && candidate.Words != null && candidate.Words.Length > 0 && candidate.LaneCount > 0)
                {
                    unified.Digital.Add(new DigitalGroup
                    {
                        Name = "MSO_LA",
                        Words = candidate.Words,
                        LaneCount = candidate.LaneCount,
                        SampleRateHz = candidate.SampleRateHz
                    });
                }
                CaptureFile.SaveUnifiedNew(dlg.FileName, unified);
                StatusText.Text = "Exported aligned MSO view (.enfcap v2): " + dlg.FileName;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message + "\n\nThe export requires a new file name. An I/O error may leave a partial new file; keep the original capture.",
                    "Save .enfcap failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ==================================================================
        // Unified Render + Cross-Domain Correlation
        // ==================================================================

        private void ApplyNewCapture(bool fitSpan, MsoSnapshotStamp tapStamp = null)
        {
            if (_msoClosed) return;
            if (SaveFileButton != null) SaveFileButton.IsEnabled = _capture != null;
            RefreshBoardDigitalLaneVisibility();
            PopulateCorrelationLaneCombo(
                _capture != null ? _capture.LaneCount : LogicLaws.GroupLanes,
                _capture != null && _capture.LaneCount == LogicLaws.GroupLanes);
            Render(fitSpan);
            UpdateCorrelationBar();
            if (_capture != null && MsoChart != null)
                _viewFreshness.Applied(_capture, tapStamp, System.Diagnostics.Stopwatch.GetTimestamp());
            UpdateMsoObservation();
        }

        private void UpdateMsoObservation()
        {
            ScopeTapRunHeader current = ScopeTapHub.Current;
            if (MsoFreshnessText != null)
                MsoFreshnessText.Text = _viewFreshness.Describe(_capture, _liveActive,
                    System.Diagnostics.Stopwatch.GetTimestamp(), System.Diagnostics.Stopwatch.Frequency,
                    current != null && current.Running, current != null ? current.RunId : 0);
            if (MsoSnapshotTelemetryText != null)
                MsoSnapshotTelemetryText.Text = MsoSnapshotTelemetry.Read().Describe();
        }

        private void OnExtents(object sender, RoutedEventArgs e)
        {
            if (MsoChart != null) MsoChart.ZoomExtents();
        }

        private void OnCorrelationSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateCorrelationBar();
        }

        private void OnNativeMsoAnalogPreviewClicked(object sender, RoutedEventArgs e)
        {
            OnNativeMsoAnalogPreview(sender, e);
        }

        private void OnNativeMsoDigitalPreviewClicked(object sender, RoutedEventArgs e)
        {
            OnNativeMsoDigitalPreview(sender, e);
        }

        private void UpdateCorrelationBar()
        {
            if (CorrelationText == null) return;
            if (_capture == null)
            {
                CorrelationText.Text = "Capture or open a record to measure cross-domain \u0394t (Analog\u2191 \u2192 Digital edge) and sampled Analog V @ Digital strobe.";
                return;
            }
            // The nominal stride marks separately acquired bursts, not the
            // elapsed time between them. Do not count the seam as an edge or
            // report cross-burst frequency, voltage, or delay statistics.
            if (_captureSegmentLen > 0)
            {
                CorrelationText.Text = "Correlation unavailable for multi-burst data: time between bursts and cross-burst continuity are unknown.";
                return;
            }
            int aCh = CorrAnalogCombo != null && CorrAnalogCombo.SelectedIndex >= 0 ? CorrAnalogCombo.SelectedIndex : 0;
            int dLane = CorrLaneCombo != null && CorrLaneCombo.SelectedIndex >= 0 ? CorrLaneCombo.SelectedIndex : -1;
            if (dLane >= ActiveDigitalLaneLimit()) dLane = -1;
            bool rising = CorrEdgeCombo == null || CorrEdgeCombo.SelectedIndex == 0;

            MixedCorrelationReport rep = MixedCorrelationMath.Analyze(_capture, aCh, dLane, rising);
            var parts = new List<string>();
            if (!_capture.AnalogMonitorIsDerived && aCh < _capture.AnalogChannelCount)
            {
                if (double.IsNaN(rep.AnalogVpp) || double.IsNaN(rep.AnalogVrms))
                    parts.Add("CH" + (aCh + 1) + ": n/a (non-finite or excessive analog samples)");
                else
                    parts.Add("CH" + (aCh + 1) + ": " + EngineeringFormat.Format(rep.AnalogVpp, "Vpp")
                        + " (" + EngineeringFormat.Format(rep.AnalogVrms, "Vrms total incl DC") + ")"
                        + (double.IsNaN(rep.AnalogFreqHz) ? "" : " @ " + EngineeringFormat.Format(rep.AnalogFreqHz, "Hz")));
            }
            else
            {
                parts.Add("CH" + (aCh + 1) + ": not active");
            }

            if (dLane >= 0 && dLane < _capture.LaneCount)
            {
                string dName = LogicLaws.BoardLaneName(CurrentBoardCapabilities(), dLane, _capture.LaneCount);
                parts.Add(dName + ": "
                    + (double.IsNaN(rep.DigitalDutyPercent) ? "n/a" : rep.DigitalDutyPercent.ToString("0.0", CultureInfo.InvariantCulture) + "% duty")
                    + (double.IsNaN(rep.DigitalFreqHz) ? "" : " @ " + EngineeringFormat.Format(rep.DigitalFreqHz, "Hz"))
                    + " (" + rep.DigitalEdgeCount + " edges)");
            }

            if (rep.MatchedDelayCount > 0 && rep.DelayIsMeasured && !double.IsNaN(rep.MeanDelaySec))
            {
                bool resolvable = Math.Abs(rep.MeanDelaySec) > rep.DelayFloorSeconds;
                parts.Add("\u0394t(A\u2191\u2192D" + (rising ? "\u2191" : "\u2193") + ") = "
                    + (resolvable ? EngineeringFormat.Format(rep.MeanDelaySec, "s") : "indistinguishable from zero")
                    + (resolvable ? " [min " + EngineeringFormat.Format(rep.MinDelaySec, "s")
                        + " .. max " + EngineeringFormat.Format(rep.MaxDelaySec, "s") : " [")
                    + "n=" + rep.MatchedDelayCount + "/" + rep.SelectedDigitalEdges
                    + ", unpaired=" + rep.UnpairedDigitalEdges + "]"
                    + " (digital edge midpoint estimate; interval "
                    + EngineeringFormat.Format(rep.DigitalEdgeIntervalSeconds, "s")
                    + ", floor " + EngineeringFormat.Format(rep.DelayFloorSeconds, "s")
                    + ")");
            }
            if (!rep.DelayIsMeasured && rep.SelectedDigitalEdges > 0)
                parts.Add("Cross-domain delay unavailable: " + rep.CaptureAlignment.Describe()
                    + " (" + rep.SelectedDigitalEdges + " selected digital edges; "
                    + rep.UnpairedDigitalEdges + " unpaired)");
            if (!double.IsNaN(rep.MeanAnalogAtEdgeV))
            {
                parts.Add("V@D" + (rising ? "\u2191" : "\u2193") + " midpoint estimate = "
                    + EngineeringFormat.Format(rep.MeanAnalogAtEdgeV, "V")
                    + " [" + EngineeringFormat.Format(rep.MinAnalogAtEdgeV, "V")
                    + " .. " + EngineeringFormat.Format(rep.MaxAnalogAtEdgeV, "V") + ", n="
                    + rep.StrobeVoltageCount + "/" + rep.SelectedDigitalEdges + "]");
            }
            else if (rep.SelectedDigitalEdges > 0)
                parts.Add(rep.CaptureAlignment.AbsoluteDelayIsMeasurable
                    ? "V@D unavailable: no valid analog samples at the selected digital midpoints"
                    : "V@D unavailable: analog/digital time origin not proved");

            CorrelationText.Text = string.Join("   |   ", parts.ToArray());
        }

        private void Render(bool fitSpan)
        {
            if (_capture == null || MsoChart == null) return;

            int total = _capture.SampleCount;
            double spanSec = total / _capture.SampleRateHz;

            for (int c = 0; c < NativeMsoUnifiedChart.AnalogCount; c++)
            {
                _renderAnalogScratch[c] = !_capture.AnalogMonitorIsDerived && c < _capture.AnalogChannelCount ? _capture.Analog[c] : null;
            }

            MsoChart.BeginUpdate();
            try
            {
                MsoChart.SetAnalogData(_renderAnalogScratch, _capture.SampleRateHz, 0.0);
                MsoChart.SetDigitalData(_capture.DigitalComparatorIsDerived ? null : _capture.Words,
                    _capture.SampleRateHz, _captureSegmentLen, 0);
                if (_mathCards.Count > 0) ReevaluateAllMathCards();
                MsoChart.RenderCapture(fitSpan);
            }
            finally { MsoChart.EndUpdate(); }
            UpdateCursorDockReadout();

            StatusText.Text = _capture.SampleCount.ToString("N0", CultureInfo.InvariantCulture) + " pts ("
                + EngineeringFormat.Format(spanSec, "s") + ") @ "
                + EngineeringFormat.Format(_capture.SampleRateHz, "S/s") + "  \u00b7  "
                + (_capture.AnalogMonitorIsDerived ? 0 : _capture.AnalogChannelCount) + " analog + "
                + (_capture.DigitalComparatorIsDerived ? 0 : _capture.LaneCount) + " stored digital lanes ("
                + ActiveDigitalLaneLimit().ToString(CultureInfo.InvariantCulture) + " available)  \u00b7  "
                + _sourceNote;
            UpdateDepthSummary();
        }

        private void OnRunMsoAa3Twin(object sender, RoutedEventArgs e)
        {
            bool twin = Aa3TwinCheck != null && Aa3TwinCheck.IsChecked == true;
            bool fault = Aa3FaultCheck != null && Aa3FaultCheck.IsChecked == true;
            var hw = Enf.OcsFFT.Core.Signals.DspPhaseAA1FrontierEngine.RunFpgaCsdGrayFifoAndBitGrowthAa1(32, 16);
            string audit = Enf.OcsFFT.Core.Signals.PhaseZ3OfflineBenchAndScpiEngine.RunBenchStandardAudit("MixedSignal", twin, fault, 1e6, hw.SafeBusWidthBits);
            if (StatusText != null)
                StatusText.Text = "[AA3 MSO Twin] CSD LUT Save=" + hw.LutSavingPct.ToString("F1") + "% | Bus=" + hw.SafeBusWidthBits + "b | " + audit;
        }

        private void OnRunMsoAb3Logic(object sender, RoutedEventArgs e)
        {
            bool fault = Aa3FaultCheck != null && Aa3FaultCheck.IsChecked == true;
            var res = Enf.OcsFFT.Core.Signals.AnalogDigitalPhaseAB3Engine.RunDigitalLogicBusAndProbeAb3(fault, 1.0);
            if (StatusText != null)
                StatusText.Text = "[AB3 TTL/CMOS VTC + CAN] " + res.Summary;
        }
    }
}
