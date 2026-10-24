// =====================================================================
// Enf.OcsFFT — App / Views / MixedSignalWindow.xaml.cs
// ---------------------------------------------------------------------------
// R167 / R177 / R179: MIXED SIGNAL OSCILLOSCOPE (MSO) — real live
// ScopeTapHub analog channels + real STM32H743 13-pin Logic Analyzer
// (Port H + Port D) + .enfcap v1/v2 captures + cross-domain timing
// correlation on ONE lockstep timebase.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
        private const double DemoFs = 48000;
        private const int MinCaptureSamples = 16;
        private const int MaxCaptureSamples = 4000000;

        private ScopeTapHub.Tap _tap;
        private MixedCapture _capture;
        private string _sourceNote = "";
        private bool _capturing;
        private bool _syncingViewport;
        private bool _updatingDepthUi;
        private int _lastDepthModeIndex;

        public MixedSignalWindow()
        {
            InitializeComponent();
            _tap = ScopeTapHub.Subscribe();

            AnalogChart.SetAxisStyle("Time (s)", "Voltage (V)",
                AxisTickStyle.Si, AxisTickStyle.Si);
            AnalogChart.AutoStickyZoom = true;
            AnalogChart.EnableMouseDragPan = true;
            AnalogChart.IsOverviewVisible = false;
            AnalogZoomBar.Target = AnalogChart;

            LaneChart.SetLaneRailWidth(134.0);
            LaneChart.SetTimeAxisTitle("Time (s)");

            // Lockstep X-viewport synchronization between AnalogChart and LaneChart
            AnalogChart.UserViewChanged += OnAnalogViewportChanged;
            AnalogChart.ViewFit += OnAnalogViewFit;
            LaneChart.UserViewChanged += OnDigitalViewportChanged;
            LaneChart.ViewFit += OnDigitalViewFit;

            PopulateCorrelationLaneCombo(LogicLaws.GroupLanes, true);
            UpdateDepthSummary();
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            if (_tap != null)
            {
                _tap.Dispose();
                _tap = null;
            }
        }

        private void PopulateCorrelationLaneCombo(int laneCount, bool stmPinNames)
        {
            if (CorrLaneCombo == null) return;
            int prev = CorrLaneCombo.SelectedIndex >= 0 ? CorrLaneCombo.SelectedIndex : 0;
            CorrLaneCombo.Items.Clear();
            int count = Math.Max(1, laneCount);
            for (int lane = 0; lane < count; lane++)
            {
                string label = stmPinNames && lane < LogicLaws.GroupLanes
                    ? LogicLaws.LaneName(lane)
                    : ("D" + lane.ToString(CultureInfo.InvariantCulture));
                CorrLaneCombo.Items.Add(label);
            }
            CorrLaneCombo.SelectedIndex = Math.Min(prev, CorrLaneCombo.Items.Count - 1);
        }

        private void OnOverviewToggled(object sender, RoutedEventArgs e)
        {
            if (AnalogChart == null || CaptureOverviewCheck == null) return;
            AnalogChart.IsOverviewVisible = CaptureOverviewCheck.IsChecked == true;
        }

        private void OnAnalogViewportChanged(object sender, EventArgs e)
        {
            if (_syncingViewport || _capture == null) return;
            double x0, x1;
            if (!AnalogChart.TryGetVisibleXRange(out x0, out x1) || !(x1 > x0)) return;
            _syncingViewport = true;
            try
            {
                LaneChart.SetViewWindow(x0, x1, false);
            }
            finally
            {
                _syncingViewport = false;
            }
        }

        private void OnAnalogViewFit(object sender, EventArgs e)
        {
            if (_syncingViewport || _capture == null) return;
            _syncingViewport = true;
            try
            {
                LaneChart.ZoomExtents();
            }
            finally
            {
                _syncingViewport = false;
            }
        }

        private void OnDigitalViewportChanged(object sender, EventArgs e)
        {
            if (_syncingViewport || _capture == null) return;
            double x0, x1;
            if (!LaneChart.TryGetViewWindow(out x0, out x1) || !(x1 > x0)) return;
            _syncingViewport = true;
            try
            {
                AnalogChart.SetXRange(x0, x1);
            }
            finally
            {
                _syncingViewport = false;
            }
        }

        private void OnDigitalViewFit(object sender, EventArgs e)
        {
            if (_syncingViewport || _capture == null) return;
            _syncingViewport = true;
            try
            {
                AnalogChart.ZoomExtents();
            }
            finally
            {
                _syncingViewport = false;
            }
        }

        private void OnSourceSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LaRateCombo == null) return;
            LaRateCombo.IsEnabled = SourceCombo.SelectedIndex == 0;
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
            double fs = EffectiveReferenceRateHz();
            double val;
            if (double.TryParse((DepthBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out val) && val > 0 && fs > 0)
            {
                // Convert current value into samples first using previous mode
                double samples = _lastDepthModeIndex == 1 ? val * fs
                    : (_lastDepthModeIndex == 2 ? (val * 1e-3) * fs : val);
                samples = Math.Max(MinCaptureSamples, Math.Min(MaxCaptureSamples, Math.Round(samples)));
                _updatingDepthUi = true;
                try
                {
                    if (newMode == 0)
                    {
                        DepthBox.Text = ((int)samples).ToString(CultureInfo.InvariantCulture);
                    }
                    else if (newMode == 1)
                    {
                        DepthBox.Text = (samples / fs).ToString("0.######", CultureInfo.InvariantCulture);
                    }
                    else
                    {
                        DepthBox.Text = ((samples / fs) * 1e3).ToString("0.###", CultureInfo.InvariantCulture);
                    }
                }
                finally
                {
                    _updatingDepthUi = false;
                }
            }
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
            if (src == 3) return DemoFs;
            if (src == 1)
            {
                ScopeTapRunHeader h = ScopeTapHub.Current;
                return h != null && h.SampleRateHz > 0 ? h.SampleRateHz : 48000.0;
            }
            if (src == 2 && _capture != null && _capture.SampleRateHz > 0)
            {
                return _capture.SampleRateHz;
            }
            return SelectedLaRateHz();
        }

        private void UpdateDepthSummary()
        {
            if (DepthSummaryText == null || DepthBox == null || DepthModeCombo == null) return;
            double raw;
            double fs = EffectiveReferenceRateHz();
            if (!double.TryParse((DepthBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out raw) || raw <= 0 || !(fs > 0))
            {
                DepthSummaryText.Text = "= invalid depth";
                return;
            }
            int mode = DepthModeCombo.SelectedIndex;
            int samples;
            if (mode == 1)
            {
                samples = MixedCorrelationMath.SamplesForDuration(raw, fs, MinCaptureSamples, MaxCaptureSamples);
            }
            else if (mode == 2)
            {
                samples = MixedCorrelationMath.SamplesForDuration(raw * 1e-3, fs, MinCaptureSamples, MaxCaptureSamples);
            }
            else
            {
                samples = (int)Math.Max(MinCaptureSamples, Math.Min(MaxCaptureSamples, Math.Round(raw)));
            }
            bool boardMode = SourceCombo != null && SourceCombo.SelectedIndex == 0;
            int hwCap = 24576; // 96 KB dual-port SRAM pool (24,576 x 16-bit words per port)
            string clampTag = (boardMode && samples > hwCap) ? " (LA pool 24,576 max)" : "";
            double durSec = samples / fs;
            DepthSummaryText.Text = "= " + samples.ToString("N0", CultureInfo.InvariantCulture)
                + " pts \u00b7 " + EngineeringFormat.Format(durSec, "s") + clampTag;
        }

        private bool TryParseDepth(double sampleRateHz, out int depth)
        {
            double raw;
            int mode = DepthModeCombo != null ? DepthModeCombo.SelectedIndex : 0;
            if (!double.TryParse((DepthBox.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out raw) || raw <= 0)
            {
                MessageBox.Show(this,
                    mode == 0
                        ? "Samples must be a number between 16 and 4,000,000."
                        : "Capture duration must be a positive number (s or ms).",
                    "Mixed Signal Capture", MessageBoxButton.OK, MessageBoxImage.Warning);
                depth = 24576;
                return false;
            }

            if (mode == 1)
            {
                depth = MixedCorrelationMath.SamplesForDuration(raw, sampleRateHz, MinCaptureSamples, MaxCaptureSamples);
                return true;
            }
            if (mode == 2)
            {
                depth = MixedCorrelationMath.SamplesForDuration(raw * 1e-3, sampleRateHz, MinCaptureSamples, MaxCaptureSamples);
                return true;
            }

            if (raw < MinCaptureSamples || raw > MaxCaptureSamples)
            {
                MessageBox.Show(this, "Samples must be between 16 and 4,000,000.",
                    "Mixed Signal Capture", MessageBoxButton.OK, MessageBoxImage.Warning);
                depth = 24576;
                return false;
            }
            depth = (int)Math.Round(raw);
            return true;
        }

        private static bool TrySnapshotScopeTap(int maxSamples, out double[][] analog, out double sampleRateHz)
        {
            analog = null;
            sampleRateHz = 0.0;
            ScopeTapRunHeader header = ScopeTapHub.Current;
            if (header == null || !(header.SampleRateHz > 0)) return false;

            var list = new List<double[]>();
            int chLimit = Math.Min(MixedCapture.MaxAnalogChannels, ScopeTapHub.Channels.Length);
            for (int c = 0; c < chLimit; c++)
            {
                var buf = new double[maxSamples];
                int got = ScopeTapHub.Channels[c].SnapshotLatest(buf);
                if (got > 0)
                {
                    if (got < buf.Length)
                    {
                        var trimmed = new double[got];
                        Array.Copy(buf, 0, trimmed, 0, got);
                        list.Add(trimmed);
                    }
                    else
                    {
                        list.Add(buf);
                    }
                }
            }
            if (list.Count == 0) return false;
            analog = list.ToArray();
            sampleRateHz = header.SampleRateHz;
            return true;
        }

        private void OnCapture(object sender, RoutedEventArgs e)
        {
            if (_capturing) return;

            int mode = SourceCombo != null ? SourceCombo.SelectedIndex : 0;
            if (mode == 2)
            {
                OnOpenEnfcap(sender, e);
                return;
            }

            if (mode == 3)
            {
                int demoDepth;
                if (!TryParseDepth(DemoFs, out demoDepth)) return;
                try
                {
                    _capture = MixedDemo.Generate(DemoFs, demoDepth);
                    _sourceNote = "synthetic demo (777 Hz + comparator/counter)";
                    ApplyNewCapture();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "Capture failed",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
                return;
            }

            ScopeTapRunHeader tapHdr = ScopeTapHub.Current;
            double refTapFs = tapHdr != null && tapHdr.SampleRateHz > 0 ? tapHdr.SampleRateHz : 48000.0;

            if (mode == 1)
            {
                int tapDepth;
                if (!TryParseDepth(refTapFs, out tapDepth)) return;
                double[][] onlyTap;
                double onlyFs;
                if (!TrySnapshotScopeTap(tapDepth, out onlyTap, out onlyFs))
                {
                    StatusText.Text = "Scope Tap has no samples yet — start a run in Oscilloscope, or pick Board LA / .enfcap / Demo.";
                    return;
                }
                string note;
                _capture = MixedCapture.AlignStreams(onlyTap, onlyFs, null, 0.0, 0, tapDepth, out note);
                _sourceNote = note;
                ApplyNewCapture();
                return;
            }

            // Mode 0: Real STM32H743 Board LA + Live Scope Tap MSO
            int laRate = (int)SelectedLaRateHz();
            int depth;
            if (!TryParseDepth(laRate, out depth)) return;

            int tapAsk = depth;
            if (tapHdr != null && tapHdr.SampleRateHz > 0)
            {
                double spanSec = (double)depth / laRate;
                tapAsk = Math.Max(MinCaptureSamples, Math.Min(MaxCaptureSamples, (int)Math.Ceiling(spanSec * tapHdr.SampleRateHz)));
            }
            double[][] tapAnalog;
            double tapFs;
            bool hasTap = TrySnapshotScopeTap(tapAsk, out tapAnalog, out tapFs);

            string held = Workbench.Current.DisabledReason(WorkbenchInstruments.LogicAnalyzer);
            if (held != null)
            {
                if (hasTap)
                {
                    string fallbackNote;
                    _capture = MixedCapture.AlignStreams(tapAnalog, tapFs, null, 0.0, 0, tapAsk, out fallbackNote);
                    _sourceNote = "Scope Tap only (LA held: " + held + ")";
                    ApplyNewCapture();
                }
                else
                {
                    StatusText.Text = "Logic Analyzer held (" + held + ") and Scope Tap is empty.";
                }
                return;
            }

            int laDepth = Math.Min(depth, LogicLaws.MaxDepth);
            var app = Application.Current as App;
            EnfBoardSettings link = app != null && app.Config != null
                ? app.Config.EnfBoard : new EnfBoardSettings();

            _capturing = true;
            CaptureButton.IsEnabled = false;
            StatusText.Text = "Capturing STM32H743 13-pin LA @ " + (laRate / 1000.0).ToString("N0", CultureInfo.InvariantCulture)
                + " kS/s (" + EngineeringFormat.Format((double)laDepth / laRate, "s") + ")"
                + (hasTap ? " + Live Scope Tap" : "") + "\u2026";

            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                uint[] words = null;
                double actualLaRate = laRate;
                int clampedBudget = 0;
                string boardErr = null;
                try
                {
                    Enf.OcsFFT.Transport.EnfDevice board = BoardSession.Device ?? BoardSession.EnsureOpen(link);
                    int budget = board.QueryLogicDepthMax(LogicLaws.GroupBoth);
                    int askDepth = budget > 0 ? Math.Min(laDepth, budget) : laDepth;
                    if (budget > 0 && depth > budget) clampedBudget = budget;
                    Enf.OcsFFT.Transport.EnfDevice.EnfLogicCapture rec = board.CaptureRecord(
                        laRate, askDepth, 0, 0, 0,
                        LogicLaws.SettleMsFor(askDepth, laRate), LogicLaws.GroupBoth);
                    if (rec.ActualRateHz > 0) actualLaRate = rec.ActualRateHz;
                    if (rec.Words != null && rec.Words.Length > 0)
                    {
                        words = new uint[rec.Words.Length];
                        for (int i = 0; i < rec.Words.Length; i++)
                        {
                            words[i] = (uint)(rec.Words[i] & ((1u << LogicLaws.GroupLanes) - 1u));
                        }
                    }
                }
                catch (Exception ex)
                {
                    boardErr = ex.Message;
                }

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _capturing = false;
                    CaptureButton.IsEnabled = true;
                    if (words == null && !hasTap)
                    {
                        StatusText.Text = "Board LA unavailable (" + (boardErr ?? "no words")
                            + ") and Scope Tap is idle — connect STM32H743, start Oscilloscope, or open .enfcap / Demo.";
                        return;
                    }
                    try
                    {
                        int alignTarget = words != null ? words.Length : depth;
                        string alignNote;
                        _capture = MixedCapture.AlignStreams(
                            tapAnalog, tapFs,
                            words, words != null ? actualLaRate : 0.0, LogicLaws.GroupLanes,
                            alignTarget, out alignNote);
                        string clampInfo = clampedBudget > 0
                            ? (" [clamped from " + depth.ToString("N0", CultureInfo.InvariantCulture)
                                + " to hardware dual-port pool " + clampedBudget.ToString("N0", CultureInfo.InvariantCulture)
                                + " = " + EngineeringFormat.Format(clampedBudget / actualLaRate, "s") + "]")
                            : "";
                        _sourceNote = (boardErr != null
                            ? (alignNote + " [board LA skipped: " + boardErr + "]")
                            : alignNote) + clampInfo;
                        ApplyNewCapture();
                    }
                    catch (Exception ex)
                    {
                        StatusText.Text = "Alignment failed: " + ex.Message;
                    }
                }));
            });
        }

        private void OnOpenEnfcap(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Open Mixed-Signal or Analog Capture (.enfcap)",
                Filter = "ENF Capture (*.enfcap)|*.enfcap|All Files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                UnifiedCapture unified = CaptureFile.LoadUnified(dlg.FileName);
                double fileFs = 48000.0;
                if (unified.Digital != null && unified.Digital.Count > 0 && unified.Digital[0].SampleRateHz > 0)
                    fileFs = unified.Digital[0].SampleRateHz;
                else if (unified.Analog != null && unified.Analog.Count > 0 && unified.Analog[0].SampleRateHz > 0)
                    fileFs = unified.Analog[0].SampleRateHz;

                int depth;
                if (!TryParseDepth(fileFs, out depth)) depth = 262144;

                string note;
                _capture = MixedCapture.FromUnified(unified, depth, out note);
                _sourceNote = System.IO.Path.GetFileName(dlg.FileName) + " — " + note;
                if (SourceCombo != null) SourceCombo.SelectedIndex = 2;
                ApplyNewCapture();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Open .enfcap failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnSaveEnfcap(object sender, RoutedEventArgs e)
        {
            if (_capture == null) return;
            var dlg = new SaveFileDialog
            {
                Title = "Save Aligned MSO Capture (.enfcap v2)",
                Filter = "ENF Unified Capture (*.enfcap)|*.enfcap|All Files (*.*)|*.*",
                FileName = "mso_capture.enfcap"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                var unified = new UnifiedCapture { CreatedUtc = DateTime.UtcNow };
                for (int c = 0; c < _capture.AnalogChannelCount; c++)
                {
                    unified.Analog.Add(new AnalogChannel
                    {
                        Name = "CH" + (c + 1).ToString(CultureInfo.InvariantCulture),
                        Samples = _capture.Analog[c],
                        SampleRateHz = _capture.SampleRateHz,
                        ProbeScale = 1.0,
                        Unit = "V"
                    });
                }
                if (_capture.Words != null && _capture.Words.Length > 0 && _capture.LaneCount > 0)
                {
                    unified.Digital.Add(new DigitalGroup
                    {
                        Name = "MSO_LA",
                        Words = _capture.Words,
                        LaneCount = _capture.LaneCount,
                        SampleRateHz = _capture.SampleRateHz
                    });
                }
                CaptureFile.SaveUnified(dlg.FileName, unified);
                StatusText.Text = "Saved unified MSO .enfcap v2: " + dlg.FileName;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Save .enfcap failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ApplyNewCapture()
        {
            if (SaveFileButton != null) SaveFileButton.IsEnabled = _capture != null;
            ConfigureLaneRailForCapture();
            PopulateCorrelationLaneCombo(
                _capture != null ? _capture.LaneCount : LogicLaws.GroupLanes,
                _capture != null && _capture.LaneCount == LogicLaws.GroupLanes);
            Render();
            UpdateCorrelationBar();
        }

        private void ConfigureLaneRailForCapture()
        {
            if (_capture == null || LaneChart == null) return;
            Color portHColor = Color.FromRgb(0x38, 0xBD, 0xF8);
            Color portDColor = Color.FromRgb(0xF5, 0x9E, 0x0B);
            Color genericColor = Color.FromRgb(0x94, 0xA3, 0xB8);

            var visible = new bool[ChannelCatalog.DigitalInputCount];
            bool isStm13 = _capture.LaneCount == LogicLaws.GroupLanes;
            for (int lane = 0; lane < ChannelCatalog.DigitalInputCount; lane++)
            {
                visible[lane] = lane < _capture.LaneCount;
                if (isStm13)
                {
                    LaneChart.SetLaneName(lane, LogicLaws.LaneName(lane));
                    string badge = LogicLaws.PortGroupBadge(lane);
                    string group = LogicLaws.PortGroupName(lane);
                    if (lane < LogicLaws.GroupHLanes)
                    {
                        LaneChart.SetLanePortGroup(
                            lane,
                            badge,
                            lane == 0 ? badge + "\u00b77p" : badge,
                            portHColor,
                            group + " (7 pins: PH8, PH9, PH11..PH15 \u2014 PH10 is TIM5_CH1 PWM output, excluded).\n"
                            + "Sampled atomically in one GPIOH->IDR DMA read (DMA2_Stream4 / TIM4_UP).");
                    }
                    else if (lane < LogicLaws.GroupLanes)
                    {
                        LaneChart.SetLanePortGroup(
                            lane,
                            badge,
                            lane == LogicLaws.GroupHLanes ? badge + "\u00b76p" : badge,
                            portDColor,
                            group + " (6 pins: PD2..PD7 \u2014 FMC SDRAM pins untouched).\n"
                            + "Sampled in a separate GPIOD->IDR DMA read (DMA2_Stream5 / TIM4_CH1).");
                    }
                    else
                    {
                        LaneChart.SetLanePortGroup(
                            lane,
                            "NC",
                            group,
                            genericColor,
                            "Not wired on STM32H743 board (13 digital inputs total: 7 Port H + 6 Port D).");
                    }
                }
                else
                {
                    LaneChart.SetLaneName(lane, "D" + lane.ToString(CultureInfo.InvariantCulture));
                    LaneChart.SetLanePortGroup(
                        lane,
                        "D",
                        "D",
                        genericColor,
                        "Digital logic lane (aligned onto shared MSO timebase).");
                }
            }
            LaneChart.SetVisibleLanes(visible);
        }

        private void OnExtents(object sender, RoutedEventArgs e)
        {
            if (_capture == null) return;
            _syncingViewport = true;
            try
            {
                AnalogChart.ZoomExtents();
                LaneChart.ZoomExtents();
            }
            finally
            {
                _syncingViewport = false;
            }
        }

        private void OnCorrelationSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateCorrelationBar();
        }

        private void UpdateCorrelationBar()
        {
            if (CorrelationText == null) return;
            if (_capture == null)
            {
                CorrelationText.Text = "Capture or open a record to measure cross-domain \u0394t (Analog\u2191 \u2192 Digital edge) and sampled Analog V @ Digital strobe.";
                return;
            }
            int aCh = CorrAnalogCombo != null && CorrAnalogCombo.SelectedIndex >= 0 ? CorrAnalogCombo.SelectedIndex : 0;
            int dLane = CorrLaneCombo != null && CorrLaneCombo.SelectedIndex >= 0 ? CorrLaneCombo.SelectedIndex : 0;
            bool rising = CorrEdgeCombo == null || CorrEdgeCombo.SelectedIndex == 0;

            MixedCorrelationReport rep = MixedCorrelationMath.Analyze(_capture, aCh, dLane, rising);
            var parts = new List<string>();
            if (aCh < _capture.AnalogChannelCount)
            {
                parts.Add("CH" + (aCh + 1) + ": " + EngineeringFormat.Format(rep.AnalogVpp, "Vpp")
                    + " (" + EngineeringFormat.Format(rep.AnalogVrms, "Vrms") + ")"
                    + (double.IsNaN(rep.AnalogFreqHz) ? "" : " @ " + EngineeringFormat.Format(rep.AnalogFreqHz, "Hz")));
            }
            else
            {
                parts.Add("CH" + (aCh + 1) + ": not active");
            }

            if (dLane < _capture.LaneCount)
            {
                string dName = _capture.LaneCount == LogicLaws.GroupLanes && dLane < LogicLaws.GroupLanes
                    ? LogicLaws.LaneName(dLane) : ("D" + dLane);
                parts.Add(dName + ": "
                    + (double.IsNaN(rep.DigitalDutyPercent) ? "n/a" : rep.DigitalDutyPercent.ToString("0.1", CultureInfo.InvariantCulture) + "% duty")
                    + (double.IsNaN(rep.DigitalFreqHz) ? "" : " @ " + EngineeringFormat.Format(rep.DigitalFreqHz, "Hz"))
                    + " (" + rep.DigitalEdgeCount + " edges)");
            }

            if (rep.MatchedDelayCount > 0 && !double.IsNaN(rep.MeanDelaySec))
            {
                parts.Add("\u0394t(A\u2191\u2192D" + (rising ? "\u2191" : "\u2193") + ") = "
                    + EngineeringFormat.Format(rep.MeanDelaySec, "s")
                    + " [min " + EngineeringFormat.Format(rep.MinDelaySec, "s")
                    + " .. max " + EngineeringFormat.Format(rep.MaxDelaySec, "s")
                    + ", n=" + rep.MatchedDelayCount + "]");
            }
            if (!double.IsNaN(rep.MeanAnalogAtEdgeV))
            {
                parts.Add("V@D" + (rising ? "\u2191" : "\u2193") + " = "
                    + EngineeringFormat.Format(rep.MeanAnalogAtEdgeV, "V")
                    + " [" + EngineeringFormat.Format(rep.MinAnalogAtEdgeV, "V")
                    + " .. " + EngineeringFormat.Format(rep.MaxAnalogAtEdgeV, "V") + "]");
            }

            CorrelationText.Text = string.Join("   |   ", parts.ToArray());
        }

        private void Render()
        {
            if (_capture == null) return;

            int total = _capture.SampleCount;
            double spanSec = total / _capture.SampleRateHz;

            _syncingViewport = true;
            try
            {
                LaneChart.BeginStream(Math.Max(1000, total + 16));
                LaneChart.AppendStream(_capture.Words, _capture.SampleRateHz);
                LaneChart.SetViewWindow(0.0, spanSec, false);

                int maxPoints = Math.Min(262144, Math.Max(8192, total));
                for (int ch = 0; ch < MixedCapture.MaxAnalogChannels; ch++)
                {
                    if (ch < _capture.AnalogChannelCount)
                    {
                        AnalogChart.SetLineData(ch, _capture.Analog[ch], _capture.SampleRateHz, maxPoints);
                    }
                    else
                    {
                        AnalogChart.ClearLine(ch);
                    }
                }
                AnalogChart.ZoomExtents();
                AnalogChart.SetXRange(0.0, spanSec);
            }
            finally
            {
                _syncingViewport = false;
            }

            StatusText.Text = _capture.SampleCount.ToString("N0", CultureInfo.InvariantCulture) + " pts ("
                + EngineeringFormat.Format(spanSec, "s") + ") @ "
                + EngineeringFormat.Format(_capture.SampleRateHz, "S/s") + "  \u00b7  "
                + _capture.AnalogChannelCount + " analog + " + _capture.LaneCount + " digital lanes  \u00b7  "
                + _sourceNote;
            UpdateDepthSummary();
        }
    }
}
