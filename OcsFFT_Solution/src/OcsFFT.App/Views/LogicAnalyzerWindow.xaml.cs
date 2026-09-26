// =====================================================================
// ENF OcsFFT — App / Views / LogicAnalyzerWindow.xaml.cs
// ---------------------------------------------------------------------------
// Phase 6 stage 6.1: the LOGIC ANALYZER view. A FINITE capture from one of
// the synthetic pattern sources (Counter / Walking-one / seeded Random /
// per-line PWM — the same generators the digital scope streams from, but
// captured once into a LogicCapture snapshot), rendered through the
// DigitalLaneChart façade with edge-snapped A/B timing markers, per-lane
// statistics and the decoder extension point. Stage 6.2 adds the UART
// decoder: baud/data/stop/parity options, rx = the selected lane (tx =
// next lane, optional), tabular rows AND inline bands on the lanes —
// the Saleae dual view. I²C/SPI follow on the same interface.
// Phase 7 replaces the synthetic sources with hardware input.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Channels;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public partial class LogicAnalyzerWindow : Window
    {
        private const double Fs = 1000000.0;   // synthetic capture rate (1 MS/s)

        private LogicCapture _capture;
        private readonly IDecoder[] _decoders =
            { new ActivityDecoder(), new UartDecoder(), new I2cDecoder(), new SpiDecoder(),
              new ModbusRtuDecoder(), new ModbusAsciiDecoder(), new ParallelBusDecoder(),
              new LinDecoder(), new OneWireDecoder(), new CanWireDecoder(),
              new I2sDecoder(), new ManchesterDecoder(), new SmbusDecoder(),
              new Ps2Decoder(), new NecIrDecoder(), new DmxDecoder(),
              new JtagDecoder(), new CanFdWireDecoder() };
        private readonly ComboBox[] _triggerQualifiers = new ComboBox[ChannelCatalog.DigitalInputCount];
        // R80 (stage 7.4): the FULL decoded row set + the filtered/visible
        // subset (table<->chart sync + filter + export).
        private readonly List<DecoderRow> _decodeRows = new List<DecoderRow>();
        private readonly List<DecoderRow> _visibleRows = new List<DecoderRow>();
        private bool _rebuildingTable;
        // R99 (Epoch 1.2): the event pipeline — the capture's events (decode
        // output via DecodeEvents) in the queryable EventDatabase the
        // timeline strip renders. Rebuilt whole on Capture/Decode (a decode
        // REPLACES the previous decode's events, like the bands).
        private UnifiedCapture _eventCapture;
        private EventDatabase _events;

        // R118 (E2.5 UI): the pattern-search state — matches of the last
        // Find, with the jump cursor (Enter / Find cycles through them).
        private List<ProtocolMatch> _patternMatches = new List<ProtocolMatch>();
        private int _patternMatchIndex = -1;

        /// <summary>R181: the lane chart. Created in code-behind (the
        /// R78/R79 namescope lesson: a UserControl is a XAML namescope
        /// boundary, so an x:Name'd chart inside DetachableHost.HostContent
        /// cannot compile) and handed to LaneHost — every existing
        /// LaneChart reference keeps resolving to this same instance.</summary>
        private readonly DigitalLaneChart LaneChart;

        public LogicAnalyzerWindow(PerformanceProfile profile)
        {
            InitializeComponent();
            // R181: build the lane chart FIRST, then hand it to the host.
            LaneChart = new DigitalLaneChart();
            LaneHost.HostContent = LaneChart;
            // R181 (the free-SKU polish): the keyboard map — Space Capture,
            // D Decode, F pattern search (the scope's guarded pattern).
            PreviewKeyDown += OnWindowPreviewKeyDown;

            // Stage 7.0: zoom toolbar (X axis; the Y lane geometry is fixed).
            LaneZoomBar.Target = LaneChart;

            // R69: the capture deck is collapsible (the chart owns the window).
            UpdateCaptureToggle();
            // The profile keeps the window-factory signature uniform; the
            // lane chart carries its own point discipline (edge-preserving).
            HintText.Text = "build " + BuildInfo.Tag
                + " — pick a source and depth, then Capture.";
            LaneCombo.Items.Clear();
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                LaneCombo.Items.Add(ChannelCatalog.DigitalInputName(lane));
            }
            LaneCombo.SelectedIndex = 0;
            foreach (IDecoder decoder in _decoders)
            {
                DecoderCombo.Items.Add(decoder.Name);
            }
            // Set here, NOT in the XAML: the SelectionChanged handler would
            // fire during InitializeComponent while the options panel does not
            // exist yet (the R59b lesson, applied to combo boxes too).
            DecoderCombo.SelectedIndex = 0;

            // Markers ON by default — set HERE (never IsChecked="True" in the
            // XAML: that fires Checked during InitializeComponent, the R59b
            // lesson). The handler no-ops until a capture exists.
            MarkerCheck.IsChecked = true;
            LaneChart.TimeMarkerMoved += delegate { UpdateMarkerReadout(); };
            // R80: clicking an inline band selects its decode row (and the
            // row-selection handler zooms the chart to that frame).
            LaneChart.DecoderBandClicked += OnBandClicked;
            // R99: the timeline follows the chart's window; a click follows
            // the same contract as the inline bands (select the row, else zoom).
            LaneChart.UserViewChanged += delegate { SyncTimelineWindow(); };
            TimelineStrip.EventClicked += OnTimelineEventClicked;
            // Pattern trigger qualifiers (6.5): one small combo per lane,
            // X/0/1/↑/↓, built here (the DigitalScope lane-row pattern).
            // No handlers — the pattern is read at Capture time only.
            var dimBrush = TryFindResource("Brush.TextDim") as System.Windows.Media.Brush;
            string[] qualifiers = { "X", "0", "1", "↑", "↓" };
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                TriggerLanes.Children.Add(new TextBlock
                {
                    Text = "D" + lane,
                    FontSize = 10,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(lane == 0 ? 0 : 6, 0, 2, 0),
                    Foreground = dimBrush
                });
                var combo = new ComboBox { MinWidth = 42, FontSize = 11 };
                foreach (string q in qualifiers)
                {
                    combo.Items.Add(q);
                }
                combo.SelectedIndex = 0;
                TriggerLanes.Children.Add(combo);
                _triggerQualifiers[lane] = combo;
            }
        }

        // ==================================================================
        // Capture
        // ==================================================================
        // ==================================================================
        // R181 (the free-SKU polish): the keyboard map — the scope's
        // guarded pattern, LA edition. Space = Capture, D = Decode,
        // F = focus the pattern search. The text-entry guard first: a
        // focused box owns its keys (typing a baud rate must never
        // fire a capture).
        // ==================================================================
        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            object focused = Keyboard.FocusedElement;
            if (focused is TextBox || focused is ComboBox || focused is System.Windows.Controls.Primitives.ButtonBase
                || focused is Slider || focused is CheckBox || focused is PasswordBox)
            {
                return;   // the control owns its keys
            }
            if (e.Key == Key.Space)
            {
                OnCapture(CaptureButton, new RoutedEventArgs());
                e.Handled = true;
                HintText.Text = "Space — Capture.";
            }
            else if (e.Key == Key.D)
            {
                if (DecodeButton.IsEnabled)
                {
                    OnDecode(DecodeButton, new RoutedEventArgs());
                    e.Handled = true;
                    HintText.Text = "D — Decode.";
                }
            }
            else if (e.Key == Key.F)
            {
                PatternBox.Focus();
                PatternBox.SelectAll();
                e.Handled = true;
                HintText.Text = "F — pattern search (Enter cycles the matches).";
            }
        }

        private void OnCapture(object sender, RoutedEventArgs e)
        {
            int depth = SelectedDepth();
            uint[] words;
            string sourceName;
            switch (SourceCombo.SelectedIndex)
            {
                case 0:
                    words = new DigitalBusGenerator(Fs, DigitalBusPattern.Counter).Generate(depth);
                    sourceName = "counter 0..1023";
                    break;
                case 2:
                    words = new DigitalBusGenerator(Fs, DigitalBusPattern.Random).Generate(depth);
                    sourceName = "seeded random";
                    break;
                case 3:
                    var pwm = new DigitalBusGenerator(Fs, DigitalBusPattern.PerLinePwm);
                    pwm.SetLine(0, true, 1000, 0.5);
                    pwm.SetLine(1, true, 2000, 0.25);
                    pwm.SetLine(2, true, 500, 0.75);
                    words = pwm.Generate(depth);
                    sourceName = "per-line PWM (D0 1 kHz 50 % · D1 2 kHz 25 % · D2 500 Hz 75 %)";
                    break;
                case 4:
                    // Stage 6.2 demo: a REAL UART stream the decoder can chew —
                    // 'ENF' on D0 (rx) and 'OCS' on D1 (tx) at 100 kbaud
                    // (10 samples per bit at 1 MS/s). The other synthetic
                    // sources are not serial streams; this one exercises the
                    // dual view end-to-end. Selecting it pre-sets the decoder.
                    words = BuildUartDemo(depth);
                    sourceName = "UART demo — 'ENF' on D0 · 'OCS' on D1, 100 kbaud 8N1";
                    DecoderCombo.SelectedIndex = 1;
                    BaudBox.Text = "100000";
                    break;
                case 5:
                    // Stage 6.3 demo: a REAL I2C bus — write 0x01+'B' to 0x50,
                    // then read 0x7F back (NACK on the last byte). SCL on D0,
                    // SDA on D1, 100 kHz (10 samples per clock at 1 MS/s).
                    words = BuildI2cDemo(depth);
                    sourceName = "I²C demo — write to 0x50 then read back, 100 kHz";
                    DecoderCombo.SelectedIndex = 2;
                    LaneCombo.SelectedIndex = 0;   // SCL = D0, SDA = D1
                    break;
                case 6:
                    // Stage 6.4 demo: a REAL SPI bus, mode 0 (CPOL 0 / CPHA 0)
                    // — 'E' 'N' out on MOSI and 0x2A 0x2B back on MISO at
                    // 100 kHz. SCLK D0 · MOSI D1 · MISO D2 · CS D3.
                    words = BuildSpiDemo(depth);
                    sourceName = "SPI demo — 'E' 'N' out · 0x2A 0x2B in, mode 0, 100 kHz";
                    DecoderCombo.SelectedIndex = 3;
                    LaneCombo.SelectedIndex = 0;   // SCLK = D0
                    CpolCombo.SelectedIndex = 0;
                    CphaCombo.SelectedIndex = 0;
                    break;
                case 7:
                    // R155 demo: a REAL Modbus RTU exchange - a read-holding-
                    // registers query and its 10-register response on D0 at
                    // 100 kbaud, separated by honest inter-frame silences
                    // (400 samples > the 385-sample spec boundary).
                    words = BuildModbusDemo(depth);
                    sourceName = "Modbus RTU demo \u2014 query + response, 100 kbaud on D0";
                    DecoderCombo.SelectedIndex = 4;
                    LaneCombo.SelectedIndex = 0;
                    BaudBox.Text = "100000";
                    break;
                case 8:
                    // R155c demo: a REAL LIN frame at the classic rate -
                    // break (13 bit times) + sync 0x55 + PID 0x50 (id
                    // 0x10) + 2 data bytes + the classic checksum, all
                    // at 19200 baud on D0.
                    words = BuildLinDemo(depth);
                    sourceName = "LIN demo \u2014 frame id 0x10, 19200 baud on D0";
                    DecoderCombo.SelectedIndex = 7;
                    LaneCombo.SelectedIndex = 0;
                    BaudBox.Text = "19200";
                    break;
                case 9:
                    // R155c demo: a REAL 1-Wire transaction - reset +
                    // presence, 0x33 (read ROM), and a DS18B20 family
                    // ROM (0x28 + serial + a TRUE CRC tail) on D0.
                    words = BuildOneWireDemo(depth);
                    sourceName = "1-Wire demo \u2014 read ROM (DS18B20 family) on D0";
                    DecoderCombo.SelectedIndex = 8;
                    LaneCombo.SelectedIndex = 0;
                    break;
                case 10:
                    // R156 demo: a REAL CAN frame on a raw lane - id
                    // 0x123, 8 zero bytes (a stuffing workhorse: 14
                    // stuff bits on the wire), the CRC computed with
                    // CanWire.Crc15, acked, 125 kbit/s on D0.
                    words = BuildCanDemo(depth);
                    sourceName = "CAN demo \u2014 frame 0x123, 8 bytes, D0";
                    DecoderCombo.SelectedIndex = 9;
                    LaneCombo.SelectedIndex = 0;
                    BaudBox.Text = "125000";
                    break;
                case 11:
                    // R177 demo: a REAL Philips-I2S stream - a partial
                    // lead word (never completes - never invented), then
                    // L 0x1234 / R 0x5678 / L 0x0ABC / R 0x0DEF, 16-bit
                    // words at a 100 kHz SCK (10 samples per clock at
                    // 1 MS/s). SCK D0, WS D1, SD D2.
                    words = BuildI2sDemo(depth);
                    sourceName = "I\u00b2S demo \u2014 stereo 16-bit words, 100 kHz SCK";
                    DecoderCombo.SelectedIndex = 10;
                    LaneCombo.SelectedIndex = 0;   // SCK = D0
                    I2sFormatCombo.SelectedIndex = 0;
                    I2sBitsBox.Text = "16";
                    break;
                case 12:
                    // R177 demo: a REAL Manchester stream - 'ENF' at
                    // 100 kbit/s on D0, IEEE 802.3 convention (0 =
                    // rising mid-bit transition), the burst starting
                    // the documented way (first half at the idle level).
                    words = BuildManchesterDemo(depth);
                    sourceName = "Manchester demo \u2014 'ENF', 100 kbit/s on D0";
                    DecoderCombo.SelectedIndex = 11;
                    LaneCombo.SelectedIndex = 0;
                    BaudBox.Text = "100000";
                    ManchesterConventionCombo.SelectedIndex = 0;
                    break;
                case 13:
                    // R177 demo: a REAL SMBus exchange - Write Byte
                    // (0x50, cmd 0x01, data 0x2A) and Read Word (cmd
                    // 0x07 -> 0x0242), both with a TRUE PEC computed
                    // with SmbusDecoder.Crc8 (never hand-written).
                    words = BuildSmbusDemo(depth);
                    sourceName = "SMBus demo \u2014 Write Byte + Read Word, PEC on";
                    DecoderCombo.SelectedIndex = 12;
                    LaneCombo.SelectedIndex = 0;   // SCL = D0, SDA = D1
                    SmbusPecCheck.IsChecked = true;
                    break;
                case 14:
                    // R188 demo: a REAL PS/2 keyboard stream - the 'E' 'N' 'F'
                    // MAKE codes of scancode set 2 (0x24 0x31 0x21) at a 10 kHz
                    // clock (100 samples per period at 1 MS/s), TRUE odd parity,
                    // honest inter-frame gaps. CLK on D0, DAT on D1.
                    words = BuildPs2Demo(depth);
                    sourceName = "PS/2 demo \u2014 'ENF' make codes, 10 kHz clock";
                    DecoderCombo.SelectedIndex = 13;
                    LaneCombo.SelectedIndex = 0;   // CLK = D0, DAT = D1
                    break;
                case 15:
                    // R188 demo: a REAL NEC infrared sequence on a demodulated
                    // line - a button (addr 0x04, cmd 0x08), two repeats, then
                    // an extended-address frame (addr 0xFF with a non-inverted
                    // second byte - the mismatch flag is the point).
                    words = BuildNecIrDemo(depth);
                    sourceName = "NEC-IR demo \u2014 button + repeats + extended address";
                    DecoderCombo.SelectedIndex = 14;
                    LaneCombo.SelectedIndex = 0;
                    NecToleranceBox.Text = "25";
                    break;
                case 16:
                    // R189 demo: a REAL DMX512 frame at the spec rate - the
                    // 88 us break, the MAB, start code 0x00 and an 8-slot
                    // chase (a moving bright pixel), 250 kbaud 8N2 on D0.
                    words = BuildDmxDemo(depth);
                    sourceName = "DMX512 demo \u2014 SC 0x00 + an 8-slot chase, 250 kbaud on D0";
                    DecoderCombo.SelectedIndex = 15;
                    LaneCombo.SelectedIndex = 0;
                    DmxBaudBox.Text = "250000";
                    break;
                case 17:
                    // R189 demo: a REAL JTAG TAP session - the 5xTMS=1 reset
                    // burst, IR shift 0x02 (the IDCODE instruction), then a
                    // 32-bit DR shift whose TDO is a device IDCODE. TCK D0,
                    // TMS D1, TDI D2, TDO D3, a 125 kHz clock (8 samples per
                    // period at 1 MS/s).
                    words = BuildJtagDemo(depth);
                    sourceName = "JTAG demo \u2014 IR 0x02, then the 32-bit DR (an IDCODE read)";
                    DecoderCombo.SelectedIndex = 16;
                    LaneCombo.SelectedIndex = 0;   // TCK = D0
                    break;
                case 18:
                    // R192 demo: a REAL CAN FD frame with the bit-rate
                    // switch - id 0x123, DLC 9 (the FD step: 12 data
                    // bytes), a BRS hop from 125 kbit/s to 500 kbit/s
                    // (8 -> 2 samples per bit at 1 MS/s), the gray-code
                    // stuff count, a CRC-17 computed with CanFdWire.Crc17,
                    // fixed stuff bits in the CRC field, acked, on D0.
                    words = BuildCanFdDemo(depth);
                    sourceName = "CAN FD demo \u2014 BRS 125k\u2192500k, frame 0x123 with 12 data bytes, D0";
                    DecoderCombo.SelectedIndex = 17;
                    LaneCombo.SelectedIndex = 0;   // rx = D0
                    FdArbBox.Text = "125000";
                    FdDataBox.Text = "500000";
                    break;
                default:
                    words = new DigitalBusGenerator(Fs, DigitalBusPattern.WalkingOne).Generate(depth);
                    sourceName = "walking one";
                    break;
            }

            // ------------------------------------------------------------------
            // Pattern trigger (6.5): when armed and a lane is qualified, the
            // capture is SLICED at the first match — t = 0 is the trigger
            // moment. No match -> honest abort (the previous capture stays).
            // All X -> not a condition: captured untriggered, hint says so.
            // ------------------------------------------------------------------
            if (TriggerCheck.IsChecked == true)
            {
                var pattern = new LogicPattern();
                for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
                {
                    var qualifier = (LogicQualifier)Math.Max(0, _triggerQualifiers[lane].SelectedIndex);
                    if (qualifier != LogicQualifier.Ignore)
                    {
                        pattern.SetLane(lane, qualifier);
                    }
                }
                if (pattern.IsEmpty)
                {
                    TriggerText.Text = "all X — captured untriggered";
                }
                else
                {
                    var fullCapture = new LogicCapture(words, Fs, ChannelCatalog.DigitalInputCount);
                    int triggerIndex = LogicTrigger.Find(fullCapture, pattern, 0);
                    if (triggerIndex < 0)
                    {
                        HintText.Text = "Trigger pattern not found in "
                            + depth.ToString("N0", CultureInfo.InvariantCulture)
                            + " samples — capture aborted (the previous capture is kept).";
                        return;
                    }
                    var sliced = new uint[words.Length - triggerIndex];
                    Array.Copy(words, triggerIndex, sliced, 0, sliced.Length);
                    words = sliced;
                    TriggerText.Text = "trigger @ sample "
                        + triggerIndex.ToString(CultureInfo.InvariantCulture)
                        + " · t = " + FormatSeconds(triggerIndex / Fs)
                        + " · " + sliced.Length.ToString("N0", CultureInfo.InvariantCulture)
                        + " post-trigger samples";
                }
            }
            else
            {
                TriggerText.Text = "untriggered";
            }

            _capture = new LogicCapture(words, Fs, ChannelCatalog.DigitalInputCount);
            LaneChart.BeginStream(Math.Max(100000, depth + 16));
            LaneChart.AppendStream(words, Fs);
            DecodeButton.IsEnabled = true;
            DecodeList.Items.Clear();
            _decodeRows.Clear();
            _visibleRows.Clear();
            DecodeCountText.Text = "0 rows";
            ExportDecodeButton.IsEnabled = false;
            LaneChart.ClearDecoderBands();
            RebuildTimeline(null, null);

            FillLaneStatistics();
            HintText.Text = "Captured " + words.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ 1 MS/s — " + sourceName + ". Drag the A/B markers; they snap to the selected lane's edges.";

            if (MarkerCheck.IsChecked == true)
            {
                double span = (depth - 1) / Fs;
                LaneChart.AddTimeMarker(0, span / 4.0);
                LaneChart.AddTimeMarker(1, span * 3.0 / 4.0);
            }
            UpdateMarkerReadout();
        }

        private void OnClear(object sender, RoutedEventArgs e)
        {
            _capture = null;
            LaneChart.ClearAll();
            RebuildTimeline(null, null);
            DecodeList.Items.Clear();
            _decodeRows.Clear();
            _visibleRows.Clear();
            DecodeCountText.Text = "0 rows";
            ExportDecodeButton.IsEnabled = false;
            StatsList.Items.Clear();
            DecodeButton.IsEnabled = false;
            MarkerText.Text = "A @ — · B @ — · Δt = — · 1/Δt = —";
            HintText.Text = "Cleared.";
        }
        // ==================================================================
        // R99 (Epoch 1.2): the EVENT TIMELINE pipeline
        // ==================================================================
        /// <summary>Rebuild the event capture + database (whole replacement):
        /// the logic capture bridged to UnifiedCapture, plus the decode
        /// output as typed events. Null capture clears.</summary>
        private void RebuildTimeline(IDecoder decoder, DecoderResult result)
        {
            _eventCapture = _capture == null ? null : UnifiedCapture.FromLogic(_capture, "LA");
            if (_eventCapture != null && result != null && result.Error == null)
            {
                DecodeEvents.AddTo(_eventCapture, decoder == null ? "decode" : decoder.Name, result);
            }
            _events = _eventCapture == null ? null : new EventDatabase(_eventCapture);
            _patternMatches.Clear();   // R118: a new decode invalidates the old matches
            _patternMatchIndex = -1;
            if (SearchStatus != null) SearchStatus.Text = "";
            TimelineStrip.SetEvents(_events);
            TimelineHeaderText.Text = _events == null
                ? Enf.OcsFFT.App.Loc.Get("Str.EventTimeline")
                : Enf.OcsFFT.App.Loc.Get("Str.EventTimeline") + " — " + _events.Summary();
            SyncTimelineWindow();
        }

        /// <summary>Push the chart's visible window to the strip.</summary>
        private void SyncTimelineWindow()
        {
            double a, b;
            if (LaneChart.TryGetViewWindow(out a, out b))
            {
                TimelineStrip.SetWindow(a, b);
            }
        }

        /// <summary>Timeline click -> the R80 band contract: select the matching
        /// decode row (its handler zooms the chart); events without a row zoom
        /// the chart directly around their span.</summary>
        private void OnTimelineEventClicked(CaptureEvent evt)
        {
            int found = -1;
            for (int i = 0; i < _visibleRows.Count; i++)
            {
                if (Math.Abs(_visibleRows[i].StartSeconds - evt.TimeSeconds) < 1e-12)
                {
                    found = i;
                    break;
                }
            }
            if (found < 0)
            {
                for (int i = 0; i < _visibleRows.Count; i++)
                {
                    DecoderRow row = _visibleRows[i];
                    if (row.StartSeconds <= evt.TimeSeconds && evt.TimeSeconds <= row.EndSeconds)
                    {
                        found = i;
                        break;
                    }
                }
            }
            if (found >= 0)
            {
                DecodeList.SelectedIndex = found;
                DecodeList.ScrollIntoView(DecodeList.Items[found]);
                return;
            }
            double a, b;
            if (!LaneChart.TryGetViewWindow(out a, out b)) return;
            double viewSpan = Math.Max(b - a, 1e-6);
            double end = evt.EndSeconds ?? evt.TimeSeconds;
            double margin = Math.Max((end - evt.TimeSeconds) * 0.25, viewSpan * 0.1);
            LaneChart.SetViewWindow(evt.TimeSeconds - margin, end + margin);
            HintText.Text = "Timeline: " + evt.Kind
                + (string.IsNullOrEmpty(evt.Source) ? "" : " · " + evt.Source)
                + " @ " + FormatSeconds(evt.TimeSeconds)
                + (evt.EndSeconds.HasValue ? "…" + FormatSeconds(evt.EndSeconds.Value) : "")
                + (string.IsNullOrEmpty(evt.Label) ? "" : " — " + evt.Label);
        }

        // ==================================================================
        // Per-lane statistics table
        // ==================================================================
        private void FillLaneStatistics()
        {
            StatsList.Items.Clear();
            for (int lane = 0; lane < _capture.LaneCount; lane++)
            {
                LaneStats s = LogicAnalyzer.Statistics(_capture, lane);
                StatsList.Items.Add(new LaneRow(
                    "D" + lane,
                    s.EdgeCount.ToString(CultureInfo.InvariantCulture),
                    s.RisingCount.ToString(CultureInfo.InvariantCulture),
                    s.FallingCount.ToString(CultureInfo.InvariantCulture),
                    s.FrequencyHz > 0
                        ? s.FrequencyHz.ToString("F0", CultureInfo.InvariantCulture)
                        : "—",
                    (s.MinHighSamples.HasValue ? s.MinHighSamples.Value.ToString(CultureInfo.InvariantCulture) : "—")
                        + "/" + (s.MaxHighSamples.HasValue ? s.MaxHighSamples.Value.ToString(CultureInfo.InvariantCulture) : "—"),
                    (s.MinLowSamples.HasValue ? s.MinLowSamples.Value.ToString(CultureInfo.InvariantCulture) : "—")
                        + "/" + (s.MaxLowSamples.HasValue ? s.MaxLowSamples.Value.ToString(CultureInfo.InvariantCulture) : "—"),
                    (100.0 * s.HighFraction).ToString("F1", CultureInfo.InvariantCulture)));
            }
        }

        private sealed class LaneRow
        {
            private readonly string _lane, _edges, _rising, _falling, _frequency, _high, _low, _highPercent;
            public LaneRow(string lane, string edges, string rising, string falling,
                string frequency, string high, string low, string highPercent)
            {
                _lane = lane; _edges = edges; _rising = rising; _falling = falling;
                _frequency = frequency; _high = high; _low = low; _highPercent = highPercent;
            }
            public string Lane { get { return _lane; } }
            public string Edges { get { return _edges; } }
            public string Rising { get { return _rising; } }
            public string Falling { get { return _falling; } }
            public string Frequency { get { return _frequency; } }
            public string High { get { return _high; } }
            public string Low { get { return _low; } }
            public string HighPercent { get { return _highPercent; } }
        }

        // ==================================================================
        // A/B timing markers (edge-snapped on the selected lane)
        // ==================================================================
        private void OnMarkersChanged(object sender, RoutedEventArgs e)
        {
            // The constructor sets IsChecked after InitializeComponent; with
            // no capture yet there is nothing to mark (the R59b guard).
            if (_capture == null) return;
            if (MarkerCheck.IsChecked == true)
            {
                double span = (_capture.SampleCount - 1) / Fs;
                if (LaneChart.TimeMarkerPosition(0) == null)
                {
                    LaneChart.AddTimeMarker(0, span / 4.0);
                }
                if (LaneChart.TimeMarkerPosition(1) == null)
                {
                    LaneChart.AddTimeMarker(1, span * 3.0 / 4.0);
                }
            }
            else
            {
                LaneChart.RemoveTimeMarkers();
            }
            UpdateMarkerReadout();
        }

        private void OnLaneChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateMarkerReadout();
        }

        private void UpdateMarkerReadout()
        {
            if (_capture == null)
            {
                MarkerText.Text = "A @ — · B @ — · Δt = — · 1/Δt = —";
                return;
            }
            int lane = Math.Max(0, LaneCombo.SelectedIndex);
            EdgeList edges = LogicAnalyzer.Edges(_capture, lane);
            double? ta = LaneChart.TimeMarkerPosition(0);
            double? tb = LaneChart.TimeMarkerPosition(1);

            string aText = "—", bText = "—", deltaText = "—", rateText = "—";
            if (ta != null && tb != null)
            {
                long a = LogicAnalyzer.SnapToEdge(edges, (long)Math.Round(ta.Value * Fs));
                long b = LogicAnalyzer.SnapToEdge(edges, (long)Math.Round(tb.Value * Fs));
                aText = a < 0 ? "no edges" : FormatSeconds(a / Fs) + " (edge " + a + ")";
                bText = b < 0 ? "no edges" : FormatSeconds(b / Fs) + " (edge " + b + ")";
                if (a >= 0 && b >= 0 && b != a)
                {
                    double delta = LogicAnalyzer.SecondsBetween(_capture, a, b);
                    deltaText = FormatSeconds(delta);
                    rateText = FormatRate(1.0 / delta);
                }
            }
            MarkerText.Text = "A @ " + aText + " · B @ " + bText
                + " · Δt = " + deltaText + " · 1/Δt = " + rateText;
        }

        // ==================================================================
        // Decoder extension point (tabular + inline dual view, stage 6.2)
        // ==================================================================
        private void OnDecoderChanged(object sender, SelectionChangedEventArgs e)
        {
            // Guard: the ctor sets SelectedIndex after InitializeComponent, but
            // a defensive null keeps any future XAML change safe (R59b).
            if (UartOptionsPanel == null || SpiOptionsPanel == null
                || I2sOptionsPanel == null || ManchesterOptionsPanel == null
                || SmbusOptionsPanel == null || CanFdOptionsPanel == null) return;
            // R155: the serial options panel (baud/bits/parity) also feeds the
            // Modbus RTU/ASCII decoders - the shared UART byte engine.
            int serialDecoderIndex = DecoderCombo.SelectedIndex;
            // R155c: LIN (index 7) and R156: CAN (index 9) take their
            // baud/bit rate from the same panel; R177: Manchester (index
            // 11) takes its BIT RATE from the baud box (the data bits /
            // parity / stop boxes are irrelevant to it - the hint says so).
            bool serialOptions = serialDecoderIndex == 1
                || serialDecoderIndex == 4 || serialDecoderIndex == 5
                || serialDecoderIndex == 7 || serialDecoderIndex == 9
                || serialDecoderIndex == 11;
            UartOptionsPanel.Visibility =
                serialOptions ? Visibility.Visible : Visibility.Collapsed;
            SpiOptionsPanel.Visibility =
                DecoderCombo.SelectedIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
            // R177 (decoder wave 2): the three new panels.
            I2sOptionsPanel.Visibility =
                DecoderCombo.SelectedIndex == 10 ? Visibility.Visible : Visibility.Collapsed;
            ManchesterOptionsPanel.Visibility =
                DecoderCombo.SelectedIndex == 11 ? Visibility.Visible : Visibility.Collapsed;
            SmbusOptionsPanel.Visibility =
                DecoderCombo.SelectedIndex == 12 ? Visibility.Visible : Visibility.Collapsed;
            NecOptionsPanel.Visibility =
                DecoderCombo.SelectedIndex == 14 ? Visibility.Visible : Visibility.Collapsed;
            Ps2OptionsPanel.Visibility =
                DecoderCombo.SelectedIndex == 13 ? Visibility.Visible : Visibility.Collapsed;
            DmxOptionsPanel.Visibility =
                DecoderCombo.SelectedIndex == 15 ? Visibility.Visible : Visibility.Collapsed;
            JtagOptionsPanel.Visibility =
                DecoderCombo.SelectedIndex == 16 ? Visibility.Visible : Visibility.Collapsed;
            CanFdOptionsPanel.Visibility =
                DecoderCombo.SelectedIndex == 17 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnDecode(object sender, RoutedEventArgs e)
        {
            if (_capture == null)
            {
                HintText.Text = "Capture a signal first — the decoder needs samples.";
                return;
            }
            IDecoder decoder = _decoders[Math.Max(0, DecoderCombo.SelectedIndex)];
            int lane = Math.Max(0, LaneCombo.SelectedIndex);
            DecoderResult result;
            try
            {
                var config = new DecoderConfig();
                UartDecoder uart = decoder as UartDecoder;
                if (uart != null)
                {
                    config.MapPin(UartDecoder.RxPin, lane);
                    if (TxCheck.IsChecked == true && lane < ChannelCatalog.DigitalInputCount - 1)
                    {
                        config.MapPin(UartDecoder.TxPin, lane + 1);
                    }
                    config.SetOption(UartDecoder.BaudOption, BaudBox.Text.Trim());
                    config.SetOption(UartDecoder.DataBitsOption,
                        (DataBitsCombo.SelectedIndex + 5).ToString(CultureInfo.InvariantCulture));
                    config.SetOption(UartDecoder.StopBitsOption,
                        (StopBitsCombo.SelectedIndex + 1).ToString(CultureInfo.InvariantCulture));
                    string[] parities = { "none", "even", "odd" };
                    config.SetOption(UartDecoder.ParityOption,
                        parities[Math.Max(0, ParityCombo.SelectedIndex)]);
                }
                I2cDecoder i2c = decoder as I2cDecoder;
                if (i2c != null)
                {
                    // SCL = the selected lane, SDA = the next one (D9 has no
                    // next lane -> the decoder's own Error explains it).
                    config.MapPin(I2cDecoder.SclPin, lane);
                    if (lane < ChannelCatalog.DigitalInputCount - 1)
                    {
                        config.MapPin(I2cDecoder.SdaPin, lane + 1);
                    }
                }
                SpiDecoder spi = decoder as SpiDecoder;
                if (spi != null)
                {
                    // SCLK = the selected lane, MOSI/MISO/CS = +1/+2/+3 (the
                    // hint line says so; lanes beyond D9 are simply unmapped
                    // and the decoder's own Error explains any shortage).
                    config.MapPin(SpiDecoder.SclkPin, lane);
                    if (lane < ChannelCatalog.DigitalInputCount - 1)
                    {
                        config.MapPin(SpiDecoder.MosiPin, lane + 1);
                    }
                    if (lane < ChannelCatalog.DigitalInputCount - 2)
                    {
                        config.MapPin(SpiDecoder.MisoPin, lane + 2);
                    }
                    if (lane < ChannelCatalog.DigitalInputCount - 3)
                    {
                        config.MapPin(SpiDecoder.CsPin, lane + 3);
                    }
                    config.SetOption(SpiDecoder.CpolOption,
                        CpolCombo.SelectedIndex.ToString(CultureInfo.InvariantCulture));
                    config.SetOption(SpiDecoder.CphaOption,
                        CphaCombo.SelectedIndex.ToString(CultureInfo.InvariantCulture));
                    config.SetOption(SpiDecoder.BitOrderOption,
                        BitOrderCombo.SelectedIndex == 1 ? "lsb" : "msb");
                }
                ModbusRtuDecoder modbusRtu = decoder as ModbusRtuDecoder;
                ModbusAsciiDecoder modbusAscii = decoder as ModbusAsciiDecoder;
                if (modbusRtu != null || modbusAscii != null)
                {
                    // The same serial vocabulary as UART: rx = the selected
                    // lane, tx = the next one when checked (the shared panel
                    // feeds baud/bits/parity into the byte engine).
                    config.MapPin(ModbusRtuDecoder.RxPin, lane);
                    if (TxCheck.IsChecked == true && lane < ChannelCatalog.DigitalInputCount - 1)
                    {
                        config.MapPin(ModbusRtuDecoder.TxPin, lane + 1);
                    }
                    config.SetOption(ModbusRtuDecoder.BaudOption, BaudBox.Text.Trim());
                    config.SetOption(ModbusRtuDecoder.DataBitsOption,
                        (DataBitsCombo.SelectedIndex + 5).ToString(CultureInfo.InvariantCulture));
                    config.SetOption(ModbusRtuDecoder.StopBitsOption,
                        (StopBitsCombo.SelectedIndex + 1).ToString(CultureInfo.InvariantCulture));
                    string[] modbusParities = { "none", "even", "odd" };
                    config.SetOption(ModbusRtuDecoder.ParityOption,
                        modbusParities[Math.Max(0, ParityCombo.SelectedIndex)]);
                }
                LinDecoder lin = decoder as LinDecoder;
                if (lin != null)
                {
                    // LIN: the selected lane is the bus; baud from the
                    // serial panel; length/checksum stay at the decoder's
                    // documented defaults (2 data, classic).
                    config.MapPin(LinDecoder.RxPin, lane);
                    config.SetOption(LinDecoder.BaudOption, BaudBox.Text.Trim());
                }
                OneWireDecoder oneWire = decoder as OneWireDecoder;
                if (oneWire != null)
                {
                    config.MapPin(OneWireDecoder.DioPin, lane);
                }
                CanWireDecoder canWire = decoder as CanWireDecoder;
                if (canWire != null)
                {
                    // CAN: the selected lane is the bus; the bit rate
                    // comes from the serial panel's baud box.
                    config.MapPin(CanWireDecoder.RxPin, lane);
                    config.SetOption(CanWireDecoder.BitrateOption, BaudBox.Text.Trim());
                }
                I2sDecoder i2s = decoder as I2sDecoder;
                if (i2s != null)
                {
                    // I2S: SCK = the selected lane, WS/SD = +1/+2 (the
                    // hint line says so; lanes beyond D15 are simply
                    // unmapped and the decoder's own Error explains any
                    // shortage).
                    config.MapPin(I2sDecoder.SckPin, lane);
                    if (lane < ChannelCatalog.DigitalInputCount - 1)
                    {
                        config.MapPin(I2sDecoder.WsPin, lane + 1);
                    }
                    if (lane < ChannelCatalog.DigitalInputCount - 2)
                    {
                        config.MapPin(I2sDecoder.SdPin, lane + 2);
                    }
                    config.SetOption(I2sDecoder.FormatOption,
                        I2sFormatCombo.SelectedIndex == 1 ? "left" : "i2s");
                    config.SetOption(I2sDecoder.WordBitsOption, I2sBitsBox.Text.Trim());
                }
                ManchesterDecoder manchester = decoder as ManchesterDecoder;
                if (manchester != null)
                {
                    // Manchester: rx = the selected lane, tx = the next
                    // one when checked (the UART pattern); the bit rate
                    // is the serial panel's baud box.
                    config.MapPin(ManchesterDecoder.RxPin, lane);
                    if (TxCheck.IsChecked == true && lane < ChannelCatalog.DigitalInputCount - 1)
                    {
                        config.MapPin(ManchesterDecoder.TxPin, lane + 1);
                    }
                    config.SetOption(ManchesterDecoder.BitrateOption, BaudBox.Text.Trim());
                    config.SetOption(ManchesterDecoder.ConventionOption,
                        ManchesterConventionCombo.SelectedIndex == 1 ? "thomas" : "ieee8023");
                }
                SmbusDecoder smbus = decoder as SmbusDecoder;
                if (smbus != null)
                {
                    // SMBus: the I2C wiring (SCL = the selected lane,
                    // SDA = +1) + the PEC toggle.
                    config.MapPin(SmbusDecoder.SclPin, lane);
                    if (lane < ChannelCatalog.DigitalInputCount - 1)
                    {
                        config.MapPin(SmbusDecoder.SdaPin, lane + 1);
                    }
                    config.SetOption(SmbusDecoder.PecOption,
                        SmbusPecCheck.IsChecked == true ? "on" : "off");
                }
                ParallelBusDecoder parallelBus = decoder as ParallelBusDecoder;
                if (parallelBus != null)
                {
                    // d0 = the selected lane; the bus occupies 8 consecutive
                    // lanes from it (the decoder's own Error explains shortages).
                    config.MapPin(ParallelBusDecoder.D0Pin, lane);
                    config.SetOption(ParallelBusDecoder.WidthOption, "8");
                }
                Ps2Decoder ps2 = decoder as Ps2Decoder;
                if (ps2 != null)
                {
                    // PS/2: CLK = the selected lane, DAT = the next one (D9
                    // has no next lane -> the decoder's own Error explains it).
                    config.MapPin(Ps2Decoder.ClkPin, lane);
                    if (lane < ChannelCatalog.DigitalInputCount - 1)
                    {
                        config.MapPin(Ps2Decoder.DatPin, lane + 1);
                    }
                }
                NecIrDecoder necIr = decoder as NecIrDecoder;
                if (necIr != null)
                {
                    config.MapPin(NecIrDecoder.IrPin, lane);
                    config.SetOption(NecIrDecoder.ToleranceOption,
                        NecToleranceBox.Text.Trim());
                }
                DmxDecoder dmx = decoder as DmxDecoder;
                if (dmx != null)
                {
                    config.MapPin(DmxDecoder.DmxPin, lane);
                    config.SetOption(DmxDecoder.BaudOption, DmxBaudBox.Text.Trim());
                }
                JtagDecoder jtag = decoder as JtagDecoder;
                if (jtag != null)
                {
                    // TCK = the selected lane; TMS/TDI/TDO = +1/+2/+3 (the
                    // hint line says so; lanes beyond the capture are simply
                    // unmapped and the decoder's own Error explains it).
                    config.MapPin(JtagDecoder.TckPin, lane);
                    if (lane < ChannelCatalog.DigitalInputCount - 1)
                    {
                        config.MapPin(JtagDecoder.TmsPin, lane + 1);
                    }
                    if (lane < ChannelCatalog.DigitalInputCount - 2)
                    {
                        config.MapPin(JtagDecoder.TdiPin, lane + 2);
                    }
                    if (lane < ChannelCatalog.DigitalInputCount - 3)
                    {
                        config.MapPin(JtagDecoder.TdoPin, lane + 3);
                    }
                }
                CanFdWireDecoder canFd = decoder as CanFdWireDecoder;
                if (canFd != null)
                {
                    // CAN FD: the selected lane is the bus; the arbitration
                    // and data rates come from the FD panel's two boxes (the
                    // serial baud box stays with the single-rate decoders).
                    config.MapPin(CanFdWireDecoder.RxPin, lane);
                    config.SetOption(CanFdWireDecoder.BitrateOption,
                        FdArbBox.Text.Trim());
                    config.SetOption(CanFdWireDecoder.DataBitrateOption,
                        FdDataBox.Text.Trim());
                }
                result = decoder.Decode(_capture, config);
            }
            catch (Exception ex)
            {
                HintText.Text = "Decode failed: " + ex.Message;
                return;
            }
            DecodeList.Items.Clear();
            _decodeRows.Clear();
            _visibleRows.Clear();
            if (result.Error != null)
            {
                DecodeCountText.Text = "0 rows";
                ExportDecodeButton.IsEnabled = false;
                LaneChart.ClearDecoderBands();
                RebuildTimeline(null, null);
                HintText.Text = "Decode: " + result.Error;
                return;
            }

            // R80: the FULL row set is kept; the table renders the filtered
            // rows (search box above) with a display cap, and Export writes
            // every row matching the filter.
            _decodeRows.AddRange(result.Rows);
            RebuildDecodeTable();
            ExportDecodeButton.IsEnabled = _decodeRows.Count > 0;

            // Inline view: EVERY annotation goes to the chart — the fixed cap
            // is gone; the chart's zoom-LOD merges what is too dense to draw
            // (errors stay red). Primary lane amber, secondary cyan, errors red.
            var amber = Color.FromRgb(0xFF, 0xB8, 0x3D);
            var cyan = Color.FromRgb(0x4D, 0xC3, 0xFF);
            var red = Color.FromRgb(0xE0, 0x5A, 0x5A);
            int secondaryLane = -1;   // uart tx / spi miso render cyan
            if (decoder is UartDecoder && TxCheck.IsChecked == true
                && lane < ChannelCatalog.DigitalInputCount - 1)
            {
                secondaryLane = lane + 1;
            }
            else if (decoder is SpiDecoder && lane < ChannelCatalog.DigitalInputCount - 2)
            {
                secondaryLane = lane + 2;
            }
            var bands = new List<LaneBand>();
            foreach (DecoderAnnotation annotation in result.Annotations)
            {
                bool isError = annotation.Label == "ERR";
                Color color = isError ? red : (annotation.Lane == secondaryLane ? cyan : amber);
                bands.Add(new LaneBand(annotation.Lane, annotation.StartSeconds,
                    annotation.EndSeconds, annotation.Label, color, isError));
            }
            LaneChart.SetDecoderBands(bands);
            RebuildTimeline(decoder, result);

            HintText.Text = "Decoded with " + decoder.Name + ": "
                + result.Rows.Count.ToString("N0", CultureInfo.InvariantCulture) + " rows · "
                + result.Annotations.Count.ToString("N0", CultureInfo.InvariantCulture)
                + " annotations (inline bands zoom-merge; errors stay red).";
        }

        // ==================================================================
        // R80 (stage 7.4): filter + table<->chart sync + export
        // ==================================================================

        private void RebuildDecodeTable()
        {
            _rebuildingTable = true;
            DecodeList.Items.Clear();
            _visibleRows.Clear();
            string filter = DecodeFilterBox != null ? DecodeFilterBox.Text : "";
            filter = (filter ?? "").Trim();
            const int tableCap = 5000;   // display cap only — export ignores it
            // Count the matches first so the overflow note is honest even
            // when the render loop stops at the cap.
            int matched = 0;
            foreach (DecoderRow row in _decodeRows)
            {
                if (filter.Length == 0 || RowMatches(row, filter)) matched++;
            }
            bool overflow = false;
            foreach (DecoderRow row in _decodeRows)
            {
                if (_visibleRows.Count >= tableCap)
                {
                    overflow = true;
                    break;
                }
                if (filter.Length > 0 && !RowMatches(row, filter)) continue;
                _visibleRows.Add(row);
                DecodeList.Items.Add(new DecodeRowItem(
                    row.StartSeconds.ToString("F6", CultureInfo.InvariantCulture),
                    row.EndSeconds.ToString("F6", CultureInfo.InvariantCulture),
                    row.Kind, row.Text));
            }
            if (overflow)
            {
                DecodeList.Items.Add(new DecodeRowItem("…", "…", "…",
                    "… and " + (matched - _visibleRows.Count).ToString("N0", CultureInfo.InvariantCulture)
                    + " more matching rows (Export writes them all)"));
            }
            DecodeCountText.Text = filter.Length == 0
                ? _decodeRows.Count.ToString("N0", CultureInfo.InvariantCulture) + " rows"
                : _visibleRows.Count.ToString("N0", CultureInfo.InvariantCulture)
                  + " of " + matched.ToString("N0", CultureInfo.InvariantCulture) + " matching · "
                  + _decodeRows.Count.ToString("N0", CultureInfo.InvariantCulture) + " total";
            _rebuildingTable = false;
        }

        private static bool RowMatches(DecoderRow row, string filter)
        {
            return row.Kind.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0
                || row.Text.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // ------------------------------------------------------------------
        // R118 (E2.5 UI): pattern search + auto-detect adoption.
        // ------------------------------------------------------------------
        private void OnPatternKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                FindPattern();
            }
        }

        private void OnFindPattern(object sender, RoutedEventArgs e)
        {
            FindPattern();
        }

        private void FindPattern()
        {
            if (_events == null)
            {
                SearchStatus.Text = "decode first";
                return;
            }
            string text = PatternBox.Text.Trim();
            if (text.Length == 0)
            {
                _patternMatches.Clear();
                _patternMatchIndex = -1;
                SearchStatus.Text = "";
                return;
            }
            ProtocolPattern pattern;
            try
            {
                pattern = ProtocolPattern.Parse(text);
            }
            catch (ArgumentException)
            {
                // Not hex — accept literal text ("ENF") when printable.
                bool printable = true;
                foreach (char c in text)
                {
                    if (c < 0x20 || c > 0x7E) { printable = false; break; }
                }
                if (!printable)
                {
                    SearchStatus.Text = "bad pattern — hex (48 69) or text (Hi)";
                    return;
                }
                try { pattern = ProtocolPattern.Text(text); }
                catch (ArgumentException ex)
                {
                    SearchStatus.Text = "bad pattern: " + ex.Message;
                    return;
                }
            }
            try { _patternMatches = ProtocolMatcher.Find(_events, pattern); }
            catch (Exception ex)
            {
                SearchStatus.Text = "search failed: " + ex.Message;
                return;
            }
            _patternMatchIndex = -1;
            if (_patternMatches.Count == 0)
            {
                SearchStatus.Text = "0 matches";
                return;
            }
            JumpToNextPatternMatch();
        }

        private void JumpToNextPatternMatch()
        {
            if (_patternMatches.Count == 0) return;
            _patternMatchIndex = (_patternMatchIndex + 1) % _patternMatches.Count;
            ProtocolMatch match = _patternMatches[_patternMatchIndex];
            // Same contract as the timeline click: select the row that
            // starts the match (the existing handler zooms the chart).
            for (int i = 0; i < _visibleRows.Count; i++)
            {
                if (Math.Abs(_visibleRows[i].StartSeconds - match.StartSeconds) < 1e-12)
                {
                    DecodeList.SelectedIndex = i;
                    DecodeList.ScrollIntoView(DecodeList.Items[i]);
                    break;
                }
            }
            SearchStatus.Text = (_patternMatchIndex + 1).ToString(CultureInfo.InvariantCulture)
                + "/" + _patternMatches.Count.ToString(CultureInfo.InvariantCulture) + " @ "
                + match.StartSeconds.ToString("F6", CultureInfo.InvariantCulture) + " s"
                + (match.Lane.HasValue
                    ? " D" + match.Lane.Value.ToString(CultureInfo.InvariantCulture)
                    : "");
        }

        // ==================================================================
        // R180 (L9): the .enfla session — the round trip the LA lacked
        // ==================================================================
        private void OnSaveLaSession(object sender, RoutedEventArgs e)
        {
            if (_capture == null)
            {
                HintText.Text = "Session save: capture something first.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save the LA session",
                Filter = "ENF LA session (*.enfla)|*.enfla|All files|*.*",
                FileName = "la-session.enfla"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                var document = new LaSessionDocument
                {
                    Name = System.IO.Path.GetFileNameWithoutExtension(dialog.FileName),
                    AppTag = Enf.OcsFFT.Core.BuildInfo.Tag,
                    SampleRateHz = _capture.SampleRateHz,
                    LaneCount = _capture.LaneCount,
                    Words = _capture.Words,
                    Config = CollectSessionConfig()
                };
                LaSessionFile.Save(dialog.FileName, document);
                HintText.Text = "Session saved — " + System.IO.Path.GetFileName(dialog.FileName)
                    + " (" + _capture.Words.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples, the capture + the decoder setup).";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Cannot save the session",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnOpenLaSession(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open an LA session",
                Filter = "ENF LA session (*.enfla)|*.enfla|All files|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;
            LaSessionDocument document;
            try
            {
                document = LaSessionFile.Load(dialog.FileName);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Cannot open the session",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _capture = new LogicCapture(document.Words, document.SampleRateHz,
                document.LaneCount);
            LaneChart.BeginStream(Math.Max(100000, document.Words.Length + 16));
            LaneChart.AppendStream(document.Words, document.SampleRateHz);
            DecodeButton.IsEnabled = true;
            DecodeList.Items.Clear();
            _decodeRows.Clear();
            _visibleRows.Clear();
            DecodeCountText.Text = "0 rows";
            ExportDecodeButton.IsEnabled = false;
            LaneChart.ClearDecoderBands();
            RebuildTimeline(null, null);
            FillLaneStatistics();
            ApplySessionConfig(document.Config);
            HintText.Text = "Session loaded — " + System.IO.Path.GetFileName(dialog.FileName)
                + " (" + document.Words.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ " + document.SampleRateHz.ToString("0.###", CultureInfo.InvariantCulture)
                + " Hz, " + document.LaneCount + " lanes"
                + (document.Config.Count > 0 ? ", the decoder setup restored" : "")
                + "). Decode runs on demand.";
        }

        /// <summary>The decoder + options UI state, as opaque scalars (the
        /// SessionDocument.Config contract — Core carries, this window
        /// interprets; unknown keys survive round-trips).</summary>
        private Dictionary<string, object> CollectSessionConfig()
        {
            var config = new Dictionary<string, object>();
            config["decoder"] = (long)Math.Max(0, DecoderCombo.SelectedIndex);
            config["lane"] = (long)Math.Max(0, LaneCombo.SelectedIndex);
            config["baud"] = BaudBox.Text ?? "";
            config["databits"] = (long)Math.Max(0, DataBitsCombo.SelectedIndex);
            config["stopbits"] = (long)Math.Max(0, StopBitsCombo.SelectedIndex);
            config["parity"] = (long)Math.Max(0, ParityCombo.SelectedIndex);
            config["tx"] = TxCheck.IsChecked == true;
            config["cpol"] = (long)Math.Max(0, CpolCombo.SelectedIndex);
            config["cpha"] = (long)Math.Max(0, CphaCombo.SelectedIndex);
            config["bitorder"] = (long)Math.Max(0, BitOrderCombo.SelectedIndex);
            return config;
        }

        /// <summary>Apply a loaded session's config back to the UI (every
        /// key optional — a session saved without it keeps the current
        /// UI state).</summary>
        private void ApplySessionConfig(Dictionary<string, object> config)
        {
            if (config == null || config.Count == 0) return;
            ApplyCombo(DecoderCombo, config, "decoder");
            ApplyCombo(LaneCombo, config, "lane");
            object baud;
            if (config.TryGetValue("baud", out baud) && baud != null
                && !(baud is string && ((string)baud).Length == 0))
            {
                BaudBox.Text = baud.ToString();
            }
            ApplyCombo(DataBitsCombo, config, "databits");
            ApplyCombo(StopBitsCombo, config, "stopbits");
            ApplyCombo(ParityCombo, config, "parity");
            object tx;
            if (config.TryGetValue("tx", out tx) && tx is bool)
            {
                TxCheck.IsChecked = (bool)tx;
            }
            ApplyCombo(CpolCombo, config, "cpol");
            ApplyCombo(CphaCombo, config, "cpha");
            ApplyCombo(BitOrderCombo, config, "bitorder");
            OnDecoderChanged(DecoderCombo, null);
        }

        private static void ApplyCombo(System.Windows.Controls.Primitives.Selector combo,
            Dictionary<string, object> config, string key)
        {
            // R180b: the JSON layer (JavaScriptSerializer) hands small
            // integral scalars back as INT, not the long the collector
            // stores - a type check here would silently never restore
            // anything. Dicts.AsInt is the house converter (the scope
            // session's round-18 lesson, applied one level deeper).
            int index = Dicts.AsInt(config, key, -1);
            if (index >= 0 && index < combo.Items.Count)
            {
                combo.SelectedIndex = index;
            }
        }

        private void OnExportVcd(object sender, RoutedEventArgs e)
        {
            // R126 (E3.5): the FPGA interchange — the capture as a standard
            // VCD (changes only, honest timescale, deterministic).
            if (_capture == null)
            {
                HintText.Text = "VCD export: capture something first.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export the capture as VCD",
                Filter = "Value Change Dump (*.vcd)|*.vcd|All files|*.*",
                FileName = "logic-capture.vcd"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                Enf.OcsFFT.Core.Capture.VcdExport.Save(dialog.FileName, _capture);
                HintText.Text = "VCD saved — " + System.IO.Path.GetFileName(dialog.FileName)
                    + " (" + _capture.LaneCount + " lanes @ "
                    + _capture.SampleRateHz.ToString("0.###", CultureInfo.InvariantCulture)
                    + " Hz) — opens in GTKWave / Vivado.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Cannot save the VCD",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnAutoDetect(object sender, RoutedEventArgs e)
        {
            if (_capture == null)
            {
                HintText.Text = "Capture a signal first — auto-detect reads the lanes.";
                return;
            }
            List<ProtocolGuess> guesses;
            try { guesses = ProtocolAutoDetect.Detect(_capture); }
            catch (Exception ex)
            {
                HintText.Text = "Auto-detect failed: " + ex.Message;
                return;
            }
            if (guesses.Count == 0)
            {
                HintText.Text = "Auto-detect: nothing recognised — no fabricated guesses.";
                return;
            }
            var lines = new StringBuilder("Auto-detect: ");
            for (int i = 0; i < guesses.Count; i++)
            {
                if (i > 0) lines.Append("  |  ");
                lines.Append(guesses[i].Summary);
            }
            HintText.Text = lines.ToString();

            // v1: apply the TOP UART/I2C/SPI guess to the decoder UI (PWM
            // is informational — the LA has no PWM decoder to configure).
            ProtocolGuess top = guesses[0];
            bool applied = false;
            if (top.Protocol == "UART")
            {
                DecoderCombo.SelectedIndex = 1;
                LaneCombo.SelectedIndex = (int)top.Suggested["lane"];
                object standard = top.Suggested["standard-baud"];
                BaudBox.Text = standard is long
                    ? ((long)standard).ToString(CultureInfo.InvariantCulture)
                    : ((double)top.Suggested["baud"]).ToString("0.#", CultureInfo.InvariantCulture);
                applied = true;
            }
            else if (top.Protocol == "I2C")
            {
                DecoderCombo.SelectedIndex = 2;
                LaneCombo.SelectedIndex = (int)top.Suggested["scl-lane"];
                applied = true;
            }
            else if (top.Protocol == "SPI")
            {
                DecoderCombo.SelectedIndex = 3;
                LaneCombo.SelectedIndex = (int)top.Suggested["clk-lane"];
                applied = true;
            }
            HintText.Text += applied
                ? "  —  decoder mapping applied; press Decode."
                : "  (PWM is informational — nothing to configure)";
        }

        private void OnDecodeFilterChanged(object sender, TextChangedEventArgs e)
        {
            if (_rebuildingTable || DecodeList == null) return;
            RebuildDecodeTable();
        }

        private void OnDecodeRowSelected(object sender, SelectionChangedEventArgs e)
        {
            if (_rebuildingTable) return;
            int index = DecodeList.SelectedIndex;
            if (index < 0 || index >= _visibleRows.Count) return;
            // Zoom the chart to the frame: span + 75% padding each side
            // (never thinner than 10 samples so a zero-span row stays readable).
            DecoderRow row = _visibleRows[index];
            double span = Math.Max(row.EndSeconds - row.StartSeconds, 10.0 / Fs);
            double pad = 0.75 * span;
            LaneChart.SetViewWindow(row.StartSeconds - pad, row.EndSeconds + pad);
        }

        private void OnBandClicked(int lane, double startSeconds)
        {
            // Chart -> table: select the row the band was built from — exact
            // start match first (merged LOD blocks report their FIRST band's
            // start), then span containment.
            int found = -1;
            for (int i = 0; i < _visibleRows.Count; i++)
            {
                if (Math.Abs(_visibleRows[i].StartSeconds - startSeconds) < 1e-12)
                {
                    found = i;
                    break;
                }
            }
            if (found < 0)
            {
                for (int i = 0; i < _visibleRows.Count; i++)
                {
                    DecoderRow row = _visibleRows[i];
                    if (row.StartSeconds <= startSeconds && startSeconds <= row.EndSeconds)
                    {
                        found = i;
                        break;
                    }
                }
            }
            if (found >= 0)
            {
                DecodeList.SelectedIndex = found;
                DecodeList.ScrollIntoView(DecodeList.Items[found]);
            }
        }

        private void OnExportDecode(object sender, RoutedEventArgs e)
        {
            if (_decodeRows.Count == 0) return;
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export decode rows",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                FileName = "decode.csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            string filter = (DecodeFilterBox.Text ?? "").Trim();
            var sb = new StringBuilder();
            sb.AppendLine("start_s,end_s,kind,text");
            int written = 0;
            foreach (DecoderRow row in _decodeRows)
            {
                if (filter.Length > 0 && !RowMatches(row, filter)) continue;
                sb.Append(row.StartSeconds.ToString("F6", CultureInfo.InvariantCulture)).Append(',');
                sb.Append(row.EndSeconds.ToString("F6", CultureInfo.InvariantCulture)).Append(',');
                sb.Append(EscapeCsv(row.Kind)).Append(',');
                sb.AppendLine(EscapeCsv(row.Text));
                written++;
            }
            try
            {
                File.WriteAllText(dialog.FileName, sb.ToString(), new UTF8Encoding(true));
            }
            catch (Exception ex)
            {
                HintText.Text = "Export failed: " + ex.Message;
                return;
            }
            HintText.Text = "Exported " + written.ToString("N0", CultureInfo.InvariantCulture)
                + (filter.Length > 0 ? " filtered" : "") + " rows to " + dialog.FileName + ".";
        }

        private static string EscapeCsv(string value)
        {
            value = value ?? "";
            if (value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private sealed class DecodeRowItem
        {
            private readonly string _start, _end, _kind, _text;
            public DecodeRowItem(string start, string end, string kind, string text)
            {
                _start = start; _end = end; _kind = kind; _text = text;
            }
            public string Start { get { return _start; } }
            public string End { get { return _end; } }
            public string Kind { get { return _kind; } }
            public string Text { get { return _text; } }
        }

        // ==================================================================
        // Helpers
        // ==================================================================
        /// <summary>
        /// The UART demo stream: one text per lane, idle-high padding to the
        /// selected depth. Frames are start bit + 8 LSB-first data bits +
        /// stop bit at 100 kbaud (exactly 10 samples per bit at 1 MS/s) —
        /// the same shape the self-test builder produces.
        /// </summary>
        private static uint[] BuildUartDemo(int depth)
        {
            uint[] rx = UartLaneWords("ENF", 0, depth);
            uint[] tx = UartLaneWords("OCS", 1, depth);
            int total = Math.Max(rx.Length, tx.Length);
            var words = new uint[total];
            for (int i = 0; i < total; i++)
            {
                words[i] = (i < rx.Length ? rx[i] : 0u) | (i < tx.Length ? tx[i] : 0u);
            }
            return words;
        }

        private static uint[] UartLaneWords(string text, int lane, int depth)
        {
            var bits = new List<int> { 1, 1, 1 };
            foreach (char ch in text)
            {
                bits.Add(0);
                for (int k = 0; k < 8; k++) bits.Add((ch >> k) & 1);
                bits.Add(1);
            }
            bits.Add(1);
            bits.Add(1);
            double spb = Fs / 100000.0;
            int total = Math.Max(depth, (int)Math.Floor(bits.Count * spb));
            var words = new uint[total];
            for (int s = 0; s < total; s++)
            {
                int bit = (int)Math.Floor(s / spb);
                if (bit < bits.Count && bits[bit] == 1) words[s] = 1u << lane;
            }
            return words;
        }

        /// <summary>
        /// The Modbus RTU demo stream (R155): a read-holding-registers
        /// query (slave 1, registers 0..9) and its 10-register response on
        /// D0, 8N1 at 100 kbaud (10 samples per bit at 1 MS/s), separated
        /// by 400-sample inter-frame silences (the spec boundary is 385 at
        /// this rate) - the same shape the self-test builder produces.
        /// </summary>
        private static uint[] BuildModbusDemo(int depth)
        {
            var query = new List<int> { 0x01, 0x03, 0x00, 0x00, 0x00, 0x0A };
            int queryCrc = Modbus.Crc16(query, query.Count);
            query.Add(queryCrc & 0xFF);
            query.Add(queryCrc >> 8);
            var response = new List<int> { 0x01, 0x03, 0x14 };
            for (int register = 0; register < 10; register++)
            {
                response.Add(0x00);
                response.Add(0x0A + register);
            }
            int responseCrc = Modbus.Crc16(response, response.Count);
            response.Add(responseCrc & 0xFF);
            response.Add(responseCrc >> 8);
            return ModbusLaneWords(new[] { query.ToArray(), response.ToArray() }, depth);
        }

        private static uint[] ModbusLaneWords(int[][] frames, int depth)
        {
            var levels = new List<int>();
            for (int i = 0; i < 100; i++) levels.Add(1);
            for (int f = 0; f < frames.Length; f++)
            {
                if (f > 0)
                {
                    for (int i = 0; i < 400; i++) levels.Add(1);
                }
                foreach (int value in frames[f])
                {
                    var bits = new List<int> { 0 };
                    for (int k = 0; k < 8; k++) bits.Add((value >> k) & 1);
                    bits.Add(1);
                    foreach (int bit in bits)
                    {
                        for (int r = 0; r < 10; r++) levels.Add(bit);
                    }
                }
            }
            int total = Math.Max(depth, levels.Count + 100);
            var words = new uint[total];
            for (int s = 0; s < total; s++)
            {
                bool idle = s >= levels.Count || levels[s] == 1;
                words[s] = idle ? 1u : 0u;
            }
            return words;
        }

        /// <summary>
        /// <summary>
        /// The CAN demo stream (R156): one standard data frame on a
        /// raw lane - id 0x123, 8 zero bytes (the stuffing
        /// workhorse: 14 stuff bits on the wire), the CRC computed
        /// with CanWire.Crc15, acked, at 125 kbit/s (8 samples per
        /// bit at 1 MS/s).
        /// </summary>
        private static uint[] BuildCanDemo(int depth)
        {
            var frame = new List<int> { 0 };                   // SOF
            AppendDemoBits(frame, 0x123, 11);                 // id
            frame.Add(0);                                     // RTR
            frame.Add(0);                                     // IDE
            frame.Add(0);                                     // r0
            AppendDemoBits(frame, 8, 4);                      // DLC
            for (int i = 0; i < 8; i++) AppendDemoBits(frame, 0x00, 8);
            AppendDemoBits(frame, CanWire.Crc15(frame), 15);  // CRC
            // the transmitter: after 5 identical bits insert the
            // complement (SOF..CRC sequence)
            var stuffed = new List<int>();
            int run = 0;
            int last = -1;
            foreach (int bit in frame)
            {
                if (run == 5)
                {
                    stuffed.Add(1 - last);
                    run = 0;
                }
                stuffed.Add(bit);
                if (bit == last) run++;
                else { run = 1; last = bit; }
            }
            // the fixed-form tail (never stuffed): CRC delimiter,
            // ACK (acked), ACK delimiter, EOF, intermission
            stuffed.Add(1);
            stuffed.Add(0);
            stuffed.Add(1);
            for (int i = 0; i < 10; i++) stuffed.Add(1);
            var levels = new List<int>();
            for (int i = 0; i < 100; i++) levels.Add(1);
            foreach (int bit in stuffed)
            {
                for (int r = 0; r < 8; r++) levels.Add(bit);
            }
            int total = Math.Max(depth, levels.Count + 100);
            var words = new uint[total];
            for (int s = 0; s < total; s++)
            {
                words[s] = (s >= levels.Count || levels[s] == 1) ? 1u : 0u;
            }
            return words;
        }

        private static void AppendDemoBits(List<int> bits, int value, int width)
        {
            for (int i = width - 1; i >= 0; i--)
            {
                bits.Add((value >> i) & 1);
            }
        }

        /// <summary>
        /// The I2S demo stream (R177): SCK D0, WS D1, SD D2, Philips
        /// format, 16-bit words, 5 samples per SCK half (100 kHz at
        /// 1 MS/s). A PARTIAL lead word (8 clocks - never completes, so
        /// the first row is honest), then L 0x1234, R 0x5678, L 0x0ABC,
        /// R 0x0DEF.
        /// </summary>
        /// <summary>
        /// The PS/2 demo stream (R188): the 'E' 'N' 'F' MAKE codes of
        /// scancode set 2 (0x24 0x31 0x21) at a 10 kHz clock (100
        /// samples per period at 1 MS/s), TRUE odd parity (computed,
        /// never hand-written), honest inter-frame gaps. CLK on D0,
        /// DAT on D1; the data is held across each bit's full clock
        /// period (it changes on the rising edge - the protocol rule).
        /// </summary>
        private static uint[] BuildPs2Demo(int depth)
        {
            var clk = new List<int>();
            var dat = new List<int>();
            int[] makeCodes = { 0x24, 0x31, 0x21 };
            for (int idle = 0; idle < 500; idle++) { clk.Add(1); dat.Add(1); }
            for (int c = 0; c < makeCodes.Length; c++)
            {
                int data = makeCodes[c];
                int ones = 0;
                for (int b = 0; b < 8; b++)
                {
                    if (((data >> b) & 1) == 1) ones++;
                }
                int parity = ones % 2 == 0 ? 1 : 0;
                var bits = new int[11];
                bits[0] = 0;   // start
                for (int k = 0; k < 8; k++) bits[1 + k] = (data >> k) & 1;
                bits[9] = parity;
                bits[10] = 1;   // stop
                for (int i = 0; i < 11; i++)
                {
                    for (int s = 0; s < 50; s++) { clk.Add(0); dat.Add(bits[i]); }
                    for (int s = 0; s < 50; s++) { clk.Add(1); dat.Add(bits[i]); }
                }
                for (int gap = 0; gap < 300; gap++) { clk.Add(1); dat.Add(1); }
            }
            for (int tail = 0; tail < 200; tail++) { clk.Add(1); dat.Add(1); }
            return DemoWords(depth, clk.Count, delegate(int sample, int laneIndex)
            {
                if (laneIndex == 0) return clk[sample];
                if (laneIndex == 1) return dat[sample];
                return 0;
            });
        }

        /// <summary>
        /// The NEC-IR demo stream (R188), on a demodulated line: a
        /// button (addr 0x04, cmd 0x08), two repeats, then an
        /// extended-address frame (addr 0xFF whose second byte is NOT
        /// the inverse - the mismatch flag is the point). All timings
        /// at the NEC nominals; the inverses are computed.
        /// </summary>
        private static uint[] BuildNecIrDemo(int depth)
        {
            var levels = new List<int>();
            AppendNecIdle(levels, 2000);
            AppendNecFrame(levels, 0x04, 0x08, true);
            AppendNecIdle(levels, 8000);
            AppendNecRepeat(levels);
            AppendNecIdle(levels, 8000);
            AppendNecRepeat(levels);
            AppendNecIdle(levels, 8000);
            AppendNecFrame(levels, 0xFF, 0x09, false);
            AppendNecIdle(levels, 5000);
            return DemoWords(depth, levels.Count, delegate(int sample, int laneIndex)
            {
                return laneIndex == 0 ? levels[sample] : 0;
            });
        }

        private static void AppendNecFrame(List<int> levels, int addr, int cmd,
            bool inverseAddr)
        {
            AppendNecLevels(levels, 0, 9000);   // the leader
            AppendNecLevels(levels, 1, 4500);   // the data-frame space
            AppendNecBits(levels, addr);
            AppendNecBits(levels, inverseAddr ? (addr ^ 0xFF) : 0x1F);
            AppendNecBits(levels, cmd);
            AppendNecBits(levels, cmd ^ 0xFF);
            AppendNecLevels(levels, 0, 560);    // the trailing burst
        }

        private static void AppendNecBits(List<int> levels, int value)
        {
            for (int k = 0; k < 8; k++)
            {
                AppendNecLevels(levels, 0, 560);
                AppendNecLevels(levels, 1, ((value >> k) & 1) == 1 ? 1687 : 560);
            }
        }

        private static void AppendNecRepeat(List<int> levels)
        {
            AppendNecLevels(levels, 0, 9000);
            AppendNecLevels(levels, 1, 2250);
        }

        private static void AppendNecIdle(List<int> levels, int samples)
        {
            AppendNecLevels(levels, 1, samples);
        }

        private static void AppendNecLevels(List<int> levels, int level, int samples)
        {
            for (int i = 0; i < samples; i++) levels.Add(level);
        }

        /// <summary>
        /// The DMX512 demo stream (R189): one frame at the spec rate -
        /// idle, the 100 µs break, a 12 µs MAB, start code 0x00 and an
        /// 8-slot chase (a moving bright pixel: 255 with a rolling
        /// position), every byte 8N2 at 250 kbaud (4 samples per bit at
        /// 1 MS/s).
        /// </summary>
        private static uint[] BuildDmxDemo(int depth)
        {
            var levels = new List<int>();
            AppendNecLevels(levels, 1, 200);    // idle
            AppendNecLevels(levels, 0, 100);    // the break (>= 88 µs)
            AppendNecLevels(levels, 1, 12);     // the MAB (>= 8 µs)
            AppendDmxByte(levels, 0x00);        // the start code
            for (int slot = 0; slot < 8; slot++)
            {
                AppendDmxByte(levels, slot == 0 ? 255 : 0);   // the chase pixel
            }
            AppendNecLevels(levels, 1, 500);    // the inter-frame idle
            return DemoWords(depth, levels.Count, delegate(int sample, int laneIndex)
            {
                return laneIndex == 0 ? levels[sample] : 0;
            });
        }

        private static void AppendDmxByte(List<int> levels, int value)
        {
            AppendNecLevels(levels, 0, 4);      // the start bit
            for (int k = 0; k < 8; k++)
            {
                AppendNecLevels(levels, (value >> k) & 1, 4);   // LSB first
            }
            AppendNecLevels(levels, 1, 8);      // TWO stop bits
        }

        /// <summary>
        /// The JTAG demo stream (R189): the 5×TMS=1 reset burst, IR
        /// shift 0x02 (the IDCODE instruction), then a 32-bit DR shift
        /// whose TDO carries a device IDCODE (0x149511C3 - the classic
        /// arm-marker pattern), TDI all ones. TCK D0 · TMS D1 · TDI D2
        /// · TDO D3; a 125 kHz clock (8 samples per period, 2 per
        /// phase - the rate guard's own floor).
        /// </summary>
        private static uint[] BuildJtagDemo(int depth)
        {
            const int phase = 2;   // samples per clock phase
            var tck = new List<int>();
            var tms = new List<int>();
            var tdi = new List<int>();
            var tdo = new List<int>();
            AppendJtagIdle(tck, tms, tdi, tdo, 4);
            for (int i = 0; i < 5; i++)
            {
                AppendJtagClock(tck, tms, tdi, tdo, 1, 1, 1, phase);   // the reset burst
            }
            AppendJtagClock(tck, tms, tdi, tdo, 0, 1, 1, phase);   // idle
            AppendJtagClock(tck, tms, tdi, tdo, 1, 1, 1, phase);   // Select-DR
            AppendJtagClock(tck, tms, tdi, tdo, 1, 1, 1, phase);   // Select-IR
            AppendJtagClock(tck, tms, tdi, tdo, 0, 1, 1, phase);   // Capture-IR
            AppendJtagClock(tck, tms, tdi, tdo, 0, 1, 1, phase);   // -> Shift-IR (the ENTER edge)
            for (int k = 0; k < 8; k++)
            {
                AppendJtagClock(tck, tms, tdi, tdo, k == 7 ? 1 : 0,
                    (0x02 >> k) & 1, 1, phase);   // IR bits, the last exits
            }
            AppendJtagClock(tck, tms, tdi, tdo, 1, 1, 1, phase);   // Update-IR
            AppendJtagClock(tck, tms, tdi, tdo, 0, 1, 1, phase);   // idle
            AppendJtagClock(tck, tms, tdi, tdo, 1, 1, 1, phase);   // Select-DR
            AppendJtagClock(tck, tms, tdi, tdo, 0, 1, 1, phase);   // Capture-DR
            AppendJtagClock(tck, tms, tdi, tdo, 0, 1, 1, phase);   // -> Shift-DR (the ENTER edge)
            for (int k = 0; k < 32; k++)
            {
                AppendJtagClock(tck, tms, tdi, tdo, k == 31 ? 1 : 0,
                    1, (0x149511C3 >> k) & 1, phase);   // DR bits, the last exits
            }
            AppendJtagClock(tck, tms, tdi, tdo, 1, 1, 1, phase);   // Update-DR
            AppendJtagClock(tck, tms, tdi, tdo, 0, 1, 1, phase);   // idle
            AppendJtagIdle(tck, tms, tdi, tdo, 4);
            return DemoWords(depth, tck.Count, delegate(int sample, int laneIndex)
            {
                if (laneIndex == 0) return tck[sample];
                if (laneIndex == 1) return tms[sample];
                if (laneIndex == 2) return tdi[sample];
                return tdo[sample];
            });
        }

        private static void AppendJtagIdle(List<int> tck, List<int> tms,
            List<int> tdi, List<int> tdo, int samples)
        {
            for (int i = 0; i < samples; i++)
            {
                tck.Add(1); tms.Add(1); tdi.Add(1); tdo.Add(1);
            }
        }

        /// <summary>
        /// The CAN FD demo stream (R192): id 0x123, DLC 9 (12 data
        /// bytes), BRS on with the 125k→500k hop (8 → 2 samples per
        /// bit at 1 MS/s). The stuff count, CRC-17, fixed stuff bits
        /// and two-rate rendering are all COMPUTED (CanFdWire's own
        /// arithmetic — never hand-written); the builder is the
        /// transmitter, the decoder is the receiver.
        /// </summary>
        private static uint[] BuildCanFdDemo(int depth)
        {
            // SOF..data, UNstuffed (the stuffing comes next)
            var fields = new List<int> { 0 };                  // SOF
            AppendDemoBits(fields, 0x123, 11);                 // id
            fields.Add(0);                                     // RRS
            fields.Add(0);                                     // IDE
            fields.Add(1);                                     // FDF (recessive = FD)
            fields.Add(0);                                     // res
            fields.Add(1);                                     // BRS (recessive = switch)
            fields.Add(0);                                     // ESI (error-active)
            AppendDemoBits(fields, 9, 4);                      // DLC 9 -> 12 bytes
            int[] payload = { 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF,
                0xFF, 0xFF, 0x55, 0xAA, 0x00, 0xFF };
            foreach (int value in payload) AppendDemoBits(fields, value, 8);

            // the transmitter: after 5 identical bits insert the
            // complement (SOF..last data byte, both phases). The
            // stuffing loop also records the STUFFED index of the BRS
            // bit — the phase switch point — and counts the stuff bits.
            var stuffed = new List<int>();
            int run = 0;
            int last = -1;
            int stuffCount = 0;
            int idxBrs = -1;
            for (int i = 0; i < fields.Count; i++)
            {
                int bit = fields[i];
                if (run == 5)
                {
                    stuffed.Add(1 - last);
                    stuffCount++;
                    run = 0;
                }
                if (i == 16) idxBrs = stuffed.Count;   // SOF+id+RRS+IDE+FDF+res+BRS
                stuffed.Add(bit);
                if (bit == last) run++;
                else { run = 1; last = bit; }
            }

            // the gray-coded stuff count + its parity (the CRC's last input)
            int gray = CanFdWire.Gray3(stuffCount % 8);
            var countBits = new List<int>
            {
                (gray >> 2) & 1, (gray >> 1) & 1, gray & 1,
                CanFdWire.Parity3(gray)
            };

            // the CRC-17 over the stuffed stream + the count field...
            var crcInput = new List<int>(stuffed.Count + countBits.Count);
            crcInput.AddRange(stuffed);
            crcInput.AddRange(countBits);
            AppendDemoBits(countBits, CanFdWire.Crc17(crcInput), 17);
            // ...then the fixed stuff bits: after every complete group
            // of 4 CRC-field bits, the complement of the previous bit.
            var body = new List<int>();
            for (int i = 0; i < countBits.Count; i++)
            {
                body.Add(countBits[i]);
                if ((i + 1) % 4 == 0 && (i + 1) < countBits.Count)
                {
                    body.Add(1 - countBits[i]);
                }
            }

            // the wire: stuffed bits at the arbitration rate up to and
            // including BRS, then the data rate (ESI..CRC); the fixed
            // tail (delimiter, ACK, delimiter, EOF) is back at the
            // arbitration rate. <level, isData>
            var wireBits = new List<int>();
            var wireData = new List<bool>();
            for (int i = 0; i < stuffed.Count; i++)
            {
                wireBits.Add(stuffed[i]);
                wireData.Add(i > idxBrs);
            }
            for (int i = 0; i < body.Count; i++)
            {
                wireBits.Add(body[i]);
                wireData.Add(true);
            }
            wireBits.Add(1); wireData.Add(false);   // CRC delimiter
            wireBits.Add(0); wireData.Add(false);   // ACK (acked)
            wireBits.Add(1); wireData.Add(false);   // ACK delimiter
            for (int i = 0; i < 7; i++)             // EOF
            {
                wireBits.Add(1); wireData.Add(false);
            }

            // the two-rate render: 8 samples per arbitration bit,
            // 2 per data bit (125k / 500k at 1 MS/s)
            var levels = new List<int>();
            for (int i = 0; i < 100; i++) levels.Add(1);
            for (int i = 0; i < wireBits.Count; i++)
            {
                int samplesPerBit = wireData[i] ? 2 : 8;
                for (int s = 0; s < samplesPerBit; s++) levels.Add(wireBits[i]);
            }
            int total = Math.Max(depth, levels.Count + 100);
            var words = new uint[total];
            for (int i = 0; i < total; i++)
            {
                words[i] = (i >= levels.Count || levels[i] == 1) ? 1u : 0u;
            }
            return words;
        }

        private static void AppendJtagClock(List<int> tck, List<int> tms,
            List<int> tdi, List<int> tdo, int tmsBit, int tdiBit, int tdoBit, int phase)
        {
            for (int i = 0; i < phase; i++)
            {
                tck.Add(0); tms.Add(tmsBit); tdi.Add(tdiBit); tdo.Add(tdoBit);
            }
            for (int i = 0; i < phase; i++)
            {
                tck.Add(1); tms.Add(tmsBit); tdi.Add(tdiBit); tdo.Add(tdoBit);
            }
        }

        private static uint[] BuildI2sDemo(int depth)
        {
            const int spc = 5;
            var sck = new List<int>();
            var ws = new List<int>();
            var sd = new List<int>();
            int[][] words = { new[] { 0, 0x1234 }, new[] { 1, 0x5678 },
                new[] { 0, 0x0ABC }, new[] { 1, 0x0DEF } };
            AppendI2sSlot(sck, ws, sd, 1, 0, spc, 8);       // the partial lead (WS high)
            foreach (int[] word in words)
            {
                AppendI2sSlot(sck, ws, sd, word[0], 0, spc, 1);   // the delay bit
                for (int k = 15; k >= 0; k--)
                {
                    AppendI2sSlot(sck, ws, sd, word[0], (word[1] >> k) & 1, spc, 1);
                }
            }
            AppendI2sSlot(sck, ws, sd, 1, 0, spc, 3);
            return DemoWords(depth, sck.Count, delegate(int sample, int laneIndex)
            {
                if (laneIndex == 0) return sck[sample];
                if (laneIndex == 1) return ws[sample];
                return sd[sample];
            });
        }

        private static void AppendI2sSlot(List<int> sck, List<int> ws, List<int> sd,
            int wsLevel, int sdBit, int spc, int count)
        {
            for (int c = 0; c < count; c++)
            {
                for (int i = 0; i < spc; i++) { sck.Add(0); ws.Add(wsLevel); sd.Add(sdBit); }
                for (int i = 0; i < spc; i++) { sck.Add(1); ws.Add(wsLevel); sd.Add(sdBit); }
            }
        }

        /// <summary>
        /// The Manchester demo stream (R177): 'ENF' on D0 at 100 kbit/s
        /// (10 samples per bit at 1 MS/s), IEEE 802.3 convention. The
        /// burst starts with a half-bit of idle at the first bit's start
        /// level - the decoder's documented assumption (after an idle
        /// the first transition is the first bit's mid-bit transition).
        /// </summary>
        private static uint[] BuildManchesterDemo(int depth)
        {
            const int spb = 10;
            var levels = new List<int>();
            int[] data = { 0x45, 0x4E, 0x46 };
            bool first = true;
            foreach (int value in data)
            {
                for (int k = 7; k >= 0; k--)
                {
                    int bit = (value >> k) & 1;
                    int lo = bit == 0 ? 0 : 1;    // IEEE 802.3: 0 = rising mid-bit
                    int hi = bit == 0 ? 1 : 0;
                    if (first)
                    {
                        for (int i = 0; i < spb / 2; i++) levels.Add(lo);
                        first = false;
                    }
                    for (int i = 0; i < spb / 2; i++) levels.Add(lo);
                    for (int i = 0; i < spb / 2; i++) levels.Add(hi);
                }
            }
            for (int i = 0; i < 40; i++) levels.Add(levels[levels.Count - 1]);
            return DemoWords(depth, levels.Count, delegate(int sample, int laneIndex)
            {
                return laneIndex == 0 ? levels[sample] : 0;
            });
        }

        /// <summary>
        /// The SMBus demo stream (R177): a Write Byte (0x50, cmd 0x01,
        /// data 0x2A) and a Read Word (cmd 0x07 -> 0x0242, little-endian)
        /// on the I2C wiring (SCL D0, SDA D1, 100 kHz), both with a TRUE
        /// PEC computed with SmbusDecoder.Crc8 - never hand-written.
        /// </summary>
        private static uint[] BuildSmbusDemo(int depth)
        {
            const int half = 5;
            int wbPec = SmbusDecoder.Crc8(new[] { 0xA0, 0x01, 0x2A });
            int rwPec = SmbusDecoder.Crc8(new[] { 0xA0, 0x07, 0xA1, 0x42, 0x02 });
            var scl = new List<int>();
            var sda = new List<int>();
            AppendI2cLevels(scl, sda, 1, 1, 20);
            AppendSmbusTransaction(scl, sda, half,
                new[] { new[] { 0x50, 0, 0x01, 0x2A, wbPec } });
            AppendSmbusTransaction(scl, sda, half,
                new[] { new[] { 0x50, 0, 0x07 }, new[] { 0x50, 1, 0x42, 0x02, rwPec } });
            AppendI2cLevels(scl, sda, 1, 1, 20);
            return DemoWords(depth, scl.Count, delegate(int sample, int laneIndex)
            {
                if (laneIndex == 0) return scl[sample];
                return sda[sample];
            });
        }

        private static void AppendSmbusTransaction(List<int> scl, List<int> sda,
            int half, int[][] segments)
        {
            AppendI2cLevels(scl, sda, 1, 0, half);          // START
            for (int s = 0; s < segments.Length; s++)
            {
                if (s > 0)
                {
                    AppendI2cLevels(scl, sda, 0, 0, half);  // repeated start setup
                    AppendI2cLevels(scl, sda, 0, 1, half);
                    AppendI2cLevels(scl, sda, 1, 1, half);
                    AppendI2cLevels(scl, sda, 1, 0, half);  // RESTART
                }
                int[] segment = segments[s];
                for (int bi = -1; bi < segment.Length - 2; bi++)
                {
                    int value = bi < 0 ? ((segment[0] << 1) | segment[1]) & 0xFF
                        : segment[bi + 2];
                    for (int k = 7; k >= 0; k--)
                    {
                        int bit = (value >> k) & 1;
                        AppendI2cLevels(scl, sda, 0, bit, half);
                        AppendI2cLevels(scl, sda, 1, bit, half);
                    }
                    AppendI2cLevels(scl, sda, 0, 0, half);  // the 9th clock: ACK
                    AppendI2cLevels(scl, sda, 1, 0, half);
                }
            }
            AppendI2cLevels(scl, sda, 0, 0, half);          // STOP setup
            AppendI2cLevels(scl, sda, 1, 0, half);
            AppendI2cLevels(scl, sda, 1, 1, half);          // STOP
            AppendI2cLevels(scl, sda, 1, 1, 20);
        }

        private static void AppendI2cLevels(List<int> scl, List<int> sda,
            int sclLevel, int sdaLevel, int count)
        {
            for (int i = 0; i < count; i++)
            {
                scl.Add(sclLevel);
                sda.Add(sdaLevel);
            }
        }

        /// <summary>Pack demo lane levels into capture words: 'levelAt'
        /// answers the level of (sample, lane); samples past the stream
        /// are idle-zero (D0 idles high in the CAN builder's convention
        /// and that builder does not use this helper).</summary>
        private static uint[] DemoWords(int depth, int streamLength,
            Func<int, int, int> levelAt)
        {
            int total = Math.Max(depth, streamLength + 100);
            var words = new uint[total];
            for (int sample = 0; sample < total; sample++)
            {
                uint word = 0;
                for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
                {
                    if (sample < streamLength && levelAt(sample, lane) != 0)
                    {
                        word |= (uint)(1 << lane);
                    }
                }
                words[sample] = word;
            }
            return words;
        }

        /// <summary>
        /// The LIN demo stream (R155c): one frame at the classic 19200
        /// baud - a 13-bit-time break, the delimiter, sync 0x55, PID
        /// 0x50 (id 0x10), 2 data bytes and the classic checksum
        /// (computed with Lin.Checksum, never hand-written).
        /// </summary>
        private static uint[] BuildLinDemo(int depth)
        {
            double spb = Fs / 19200.0;
            var levels = new List<int>();
            for (int i = 0; i < 100; i++) levels.Add(1);
            int breakSamples = (int)Math.Floor(13 * spb);
            for (int i = 0; i < breakSamples; i++) levels.Add(0);
            for (int i = 0; i < (int)Math.Floor(2 * spb); i++) levels.Add(1);
            int[] frame = { 0x55, 0x50, 0x2A, 0x01,
                Lin.Checksum(false, 0x50, new[] { 0x2A, 0x01 }) };
            foreach (int value in frame)
            {
                var bits = new List<int> { 0 };
                for (int k = 0; k < 8; k++) bits.Add((value >> k) & 1);
                bits.Add(1);
                foreach (int bit in bits)
                {
                    for (int r = 0; r < (int)Math.Floor(spb); r++) levels.Add(bit);
                }
            }
            int total = Math.Max(depth, levels.Count + 100);
            var words = new uint[total];
            for (int s = 0; s < total; s++)
            {
                words[s] = (s >= levels.Count || levels[s] == 1) ? 1u : 0u;
            }
            return words;
        }

        /// <summary>
        /// The 1-Wire demo stream (R155c): a reset (500 us) + presence
        /// (100 us), the 0x33 READ ROM command (write slots), and a
        /// DS18B20-family ROM read back (read slots) with a TRUE CRC
        /// tail (OneWire.RomCrc8) - the same shape the self-test
        /// builder produces.
        /// </summary>
        private static uint[] BuildOneWireDemo(int depth)
        {
            var levels = new List<int>();
            for (int i = 0; i < 100; i++) levels.Add(1);
            Action<int, int> add = delegate(int value, int samples)
            {
                for (int i = 0; i < samples; i++) levels.Add(value);
            };
            add(0, 500);
            add(1, 20);
            add(0, 100);
            add(1, 10);
            int[] rom = { 0x28, 0x46, 0x8B, 0x2D, 0x05, 0x00, 0x00 };
            var romFull = new List<int>(rom);
            romFull.Add(OneWire.RomCrc8(rom));
            // the command byte: master WRITE slots
            int command = 0x33;
            for (int k = 0; k < 8; k++)
            {
                int bit = (command >> k) & 1;
                int low = bit == 1 ? 6 : 60;
                add(0, low);
                add(1, 70 - low);
            }
            // the ROM: slave READ slots
            foreach (int value in romFull)
            {
                for (int k = 0; k < 8; k++)
                {
                    int bit = (value >> k) & 1;
                    add(0, 3);
                    if (bit == 0)
                    {
                        add(0, 30);
                        add(1, 37);
                    }
                    else
                    {
                        add(1, 67);
                    }
                }
            }
            int total = Math.Max(depth, levels.Count + 100);
            var words = new uint[total];
            for (int s = 0; s < total; s++)
            {
                words[s] = (s >= levels.Count || levels[s] == 1) ? 1u : 0u;
            }
            return words;
        }

        /// The I²C demo bus (100 kHz at 1 MS/s = 10 samples per clock,
        /// 5 low + 5 high): idle, WRITE 0x01 and 'B' to address 0x50, idle,
        /// READ one byte 0x7F back from 0x50 (NACK on the last byte), idle.
        /// SCL on lane 0, SDA on lane 1 — the same shape the self-test
        /// builder produces (mirror63-verified timings).
        /// </summary>
        private static uint[] BuildI2cDemo(int depth)
        {
            var seq = new List<uint>();
            int Idle(int samples)
            {
                for (int i = 0; i < samples; i++) seq.Add((1u << 0) | (1u << 1));
                return seq.Count;
            }
            void Start() { seq.Add(1u << 0); }                     // SDA falls, SCL high
            void Stop() { seq.Add((1u << 0) | (1u << 1)); }        // SDA rises, SCL high
            void Bit(int b)
            {
                for (int i = 0; i < 5; i++) seq.Add(b == 0 ? 0u : 1u << 1);
                uint high = (1u << 0) | (b == 0 ? 0u : 1u << 1);
                for (int i = 0; i < 5; i++) seq.Add(high);
            }
            void Byte(int value)
            {
                for (int k = 7; k >= 0; k--) Bit((value >> k) & 1);
            }

            Idle(10);
            Start();
            Byte(0xA0); Bit(0);          // 0x50 W, ACK
            Byte(0x01); Bit(0);          // register, ACK
            Byte(0x42); Bit(0);          // 'B', ACK
            Stop();
            Idle(10);
            Start();
            Byte(0xA1); Bit(0);          // 0x50 R, ACK
            Byte(0x7F); Bit(1);          // read back, NACK (last byte)
            Stop();
            Idle(10);
            while (seq.Count < depth) seq.Add((1u << 0) | (1u << 1));
            return seq.ToArray();
        }

        /// <summary>
        /// The SPI demo bus (mode 0, 100 kHz at 1 MS/s = 10 samples per
        /// clock): one CS-low frame clocking 'E' 'N' out on MOSI (D1) and
        /// 0x2A 0x2B back on MISO (D2); SCLK on D0, CS on D3. The clock
        /// blocks and the CPHA=0 data-drive rule (data changes on trailing
        /// edges) match the mirror64-verified builder.
        /// </summary>
        private static uint[] BuildSpiDemo(int depth)
        {
            const int sclkLane = 0, mosiLane = 1, misoLane = 2, csLane = 3;
            int[] mosi = { 0x45, 0x4E };
            int[] miso = { 0x2A, 0x2B };
            int bits = 16;

            // Clock inside the CS-low window: for CPHA=0 each bit period is
            // [5 samples active (1), 5 samples idle (0)]; the leading edge
            // (rising) lands on each period's first sample.
            var clock = new List<int>();
            for (int b = 0; b < bits; b++)
            {
                for (int i = 0; i < 5; i++) clock.Add(1);
                for (int i = 0; i < 5; i++) clock.Add(0);
            }

            int lo0 = 10 + 5;                       // idle + CS assert
            int lo1 = lo0 + clock.Count;
            int total = Math.Max(depth, lo1 + 5 + 10);
            var words = new uint[total];
            for (int i = 0; i < total; i++)
            {
                words[i] = (1u << csLane) | (1u << mosiLane) | (1u << misoLane);
            }
            for (int i = lo0; i < lo1; i++)
            {
                words[i] = (uint)(clock[i - lo0] << sclkLane) | (1u << mosiLane) | (1u << misoLane);
            }

            // Rising (leading) edges at lo0 + 10k; falling (trailing) at
            // lo0 + 10k + 5. CPHA=0 data drive: bit k spans
            // [trailing_{k-1}, trailing_k) — changes on trailing edges.
            for (int lane = 0; lane < 2; lane++)
            {
                int[] bytes_ = lane == 0 ? mosi : miso;
                int laneIdx = lane == 0 ? mosiLane : misoLane;
                for (int m = 0; m < bits; m++)
                {
                    int bit = (bytes_[m / 8] >> (7 - m % 8)) & 1;
                    int a = m == 0 ? lo0 : lo0 + 10 * (m - 1) + 5;
                    int z = m < bits - 1 ? lo0 + 10 * m + 5 : lo1;
                    for (int i = a; i < z; i++)
                    {
                        if (bit == 0) words[i] &= ~(1u << laneIdx);
                        else words[i] |= 1u << laneIdx;
                    }
                }
            }
            return words;
        }

        private int SelectedDepth()
        {
            switch (DepthCombo.SelectedIndex)
            {
                case 0: return 1000;
                case 2: return 100000;
                default: return 10000;
            }
        }

        private static string FormatSeconds(double seconds)
        {
            if (seconds >= 1e-3) return (seconds * 1e3).ToString("F3", CultureInfo.InvariantCulture) + " ms";
            if (seconds >= 1e-6) return (seconds * 1e6).ToString("F3", CultureInfo.InvariantCulture) + " µs";
            return (seconds * 1e9).ToString("F0", CultureInfo.InvariantCulture) + " ns";
        }

        private static string FormatRate(double hz)
        {
            if (hz >= 1e6) return (hz / 1e6).ToString("F3", CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("F3", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("F1", CultureInfo.InvariantCulture) + " Hz";
        }
        // ------------------------------------------------------------------
        // R69: collapse/expand the capture options deck.
        // ------------------------------------------------------------------
        private void OnToggleCapturePanel(object sender, RoutedEventArgs e)
        {
            if (CapturePanel == null) return;
            bool open = CapturePanel.Visibility != Visibility.Visible;
            CapturePanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            UpdateCaptureToggle();
        }

        private void UpdateCaptureToggle()
        {
            if (CapturePanel == null || CapturePanelToggle == null) return;   // during InitializeComponent
            bool open = CapturePanel.Visibility == Visibility.Visible;
            CapturePanelToggle.Content = open ? "\u2699 Capture \u25BE" : "\u2699 Capture \u25B4";
        }

    }
}
