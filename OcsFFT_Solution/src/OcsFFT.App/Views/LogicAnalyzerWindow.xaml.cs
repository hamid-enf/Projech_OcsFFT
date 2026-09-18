// =====================================================================
// ENF OcsFFT — App / Views / LogicAnalyzerWindow.xaml.cs
// ---------------------------------------------------------------------------
// Phase 6 stage 6.1: the LOGIC ANALYZER view. A FINITE capture from one of
// the synthetic pattern sources (Counter / Walking-one / seeded Random /
// per-line PWM — the same generators the digital scope streams from, but
// captured once into a LogicCapture snapshot), rendered through the
// DigitalLaneChart façade with edge-snapped A/B timing markers, per-lane
// statistics and the decoder extension point (tabular view; the Activity
// decoder ships now, UART/I²C/SPI implement the same interface in 6.2+).
// Phase 7 replaces the synthetic sources with hardware input.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Channels;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;

namespace Enf.OcsFFT.App.Views
{
    public partial class LogicAnalyzerWindow : Window
    {
        private const double Fs = 1000000.0;   // synthetic capture rate (1 MS/s)

        private LogicCapture _capture;
        private readonly IDecoder[] _decoders = { new ActivityDecoder() };

        public LogicAnalyzerWindow(PerformanceProfile profile)
        {
            InitializeComponent();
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
            DecoderCombo.SelectedIndex = 0;

            // Markers ON by default — set HERE (never IsChecked="True" in the
            // XAML: that fires Checked during InitializeComponent, the R59b
            // lesson). The handler no-ops until a capture exists.
            MarkerCheck.IsChecked = true;
            LaneChart.TimeMarkerMoved += delegate { UpdateMarkerReadout(); };
        }

        // ==================================================================
        // Capture
        // ==================================================================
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
                default:
                    words = new DigitalBusGenerator(Fs, DigitalBusPattern.WalkingOne).Generate(depth);
                    sourceName = "walking one";
                    break;
            }

            _capture = new LogicCapture(words, Fs, ChannelCatalog.DigitalInputCount);
            LaneChart.BeginStream(Math.Max(100000, depth + 16));
            LaneChart.AppendStream(words, Fs);
            DecodeButton.IsEnabled = true;
            DecodeList.Items.Clear();

            FillLaneStatistics();
            HintText.Text = "Captured " + depth.ToString("N0", CultureInfo.InvariantCulture)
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
            DecodeList.Items.Clear();
            StatsList.Items.Clear();
            DecodeButton.IsEnabled = false;
            MarkerText.Text = "A @ — · B @ — · Δt = — · 1/Δt = —";
            HintText.Text = "Cleared.";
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
        // Decoder extension point (tabular view)
        // ==================================================================
        private void OnDecode(object sender, RoutedEventArgs e)
        {
            if (_capture == null)
            {
                HintText.Text = "Capture a signal first — the decoder needs samples.";
                return;
            }
            IDecoder decoder = _decoders[Math.Max(0, DecoderCombo.SelectedIndex)];
            DecoderResult result;
            try
            {
                result = decoder.Decode(_capture, new DecoderConfig());
            }
            catch (Exception ex)
            {
                HintText.Text = "Decode failed: " + ex.Message;
                return;
            }
            DecodeList.Items.Clear();
            if (result.Error != null)
            {
                HintText.Text = "Decode: " + result.Error;
                return;
            }
            foreach (DecoderRow row in result.Rows)
            {
                DecodeList.Items.Add(new DecodeRowItem(
                    row.StartSeconds.ToString("F6", CultureInfo.InvariantCulture),
                    row.EndSeconds.ToString("F6", CultureInfo.InvariantCulture),
                    row.Kind, row.Text));
            }
            HintText.Text = "Decoded with " + decoder.Name + ": " + result.Rows.Count.ToString("N0", CultureInfo.InvariantCulture)
                + " rows · " + result.Annotations.Count.ToString("N0", CultureInfo.InvariantCulture)
                + " annotations (inline overlays arrive with the protocol decoders, 6.2+).";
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
    }
}
