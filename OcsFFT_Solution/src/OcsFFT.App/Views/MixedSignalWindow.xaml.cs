// =====================================================================
// Enf.OcsFFT — App / Views / MixedSignalWindow.xaml.cs
// ---------------------------------------------------------------------------
// R167 / R177: MIXED SIGNAL OSCILLOSCOPE (MSO) — real live ScopeTapHub
// analog channels + real STM32H743 13-pin Logic Analyzer (Port H + Port D)
// + .enfcap v1/v2 captures + synthetic coherent demo on ONE shared timebase.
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
using Enf.OcsFFT.Charting.Views;
using Enf.OcsFFT.App.Services;

namespace Enf.OcsFFT.App.Views
{
    public partial class MixedSignalWindow : Window
    {
        private const double DemoFs = 48000;

        private ScopeTapHub.Tap _tap;
        private MixedCapture _capture;
        private string _sourceNote = "";
        private bool _capturing;
        private double _zoom = 1.0;
        private double _offset;

        public MixedSignalWindow()
        {
            InitializeComponent();
            _tap = ScopeTapHub.Subscribe();

            AnalogChart.SetAxisStyle("Time (s)", "Voltage (V)",
                AxisTickStyle.Si, AxisTickStyle.Si);
            AnalogChart.AutoStickyZoom = true;
            AnalogZoomBar.Target = AnalogChart;
            LaneChart.SetLaneRailWidth(134.0);
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            if (_tap != null)
            {
                _tap.Dispose();
                _tap = null;
            }
        }

        private void OnSourceSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LaRateCombo == null) return;
            LaRateCombo.IsEnabled = SourceCombo.SelectedIndex == 0;
        }

        private double SelectedLaRateHz()
        {
            if (LaRateCombo == null) return 1000000.0;
            switch (LaRateCombo.SelectedIndex)
            {
                case 0: return 1000000.0;
                case 1: return 2000000.0;
                case 2: return 5000000.0;
                case 3: return 10000000.0;
                case 4: return 100000.0;
                case 5: return 10000.0;
                default: return 1000000.0;
            }
        }

        private bool TryParseDepth(out int depth)
        {
            double raw;
            if (!double.TryParse((DepthBox.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out raw) || raw < 16 || raw > 4000000)
            {
                MessageBox.Show(this, "Samples must be a number between 16 and 4,000,000.",
                    "Mixed Signal Capture", MessageBoxButton.OK, MessageBoxImage.Warning);
                depth = 48000;
                return false;
            }
            depth = (int)raw;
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
            int depth;
            if (!TryParseDepth(out depth)) return;

            int mode = SourceCombo != null ? SourceCombo.SelectedIndex : 0;
            if (mode == 2)
            {
                OnOpenEnfcap(sender, e);
                return;
            }

            if (mode == 3)
            {
                try
                {
                    _capture = MixedDemo.Generate(DemoFs, depth);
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

            double[][] tapAnalog;
            double tapFs;
            bool hasTap = TrySnapshotScopeTap(depth, out tapAnalog, out tapFs);

            if (mode == 1)
            {
                if (!hasTap)
                {
                    StatusText.Text = "Scope Tap has no samples yet — start a run in Oscilloscope, or pick Board LA / .enfcap / Demo.";
                    return;
                }
                string note;
                _capture = MixedCapture.AlignStreams(tapAnalog, tapFs, null, 0.0, 0, depth, out note);
                _sourceNote = note;
                ApplyNewCapture();
                return;
            }

            // Mode 0: Real STM32H743 Board LA + Live Scope Tap MSO
            string held = Workbench.Current.DisabledReason(WorkbenchInstruments.LogicAnalyzer);
            if (held != null)
            {
                if (hasTap)
                {
                    string fallbackNote;
                    _capture = MixedCapture.AlignStreams(tapAnalog, tapFs, null, 0.0, 0, depth, out fallbackNote);
                    _sourceNote = "Scope Tap only (LA held: " + held + ")";
                    ApplyNewCapture();
                }
                else
                {
                    StatusText.Text = "Logic Analyzer held (" + held + ") and Scope Tap is empty.";
                }
                return;
            }

            int laRate = (int)SelectedLaRateHz();
            int laDepth = Math.Min(depth, LogicLaws.MaxDepth);
            var app = Application.Current as App;
            EnfBoardSettings link = app != null && app.Config != null
                ? app.Config.EnfBoard : new EnfBoardSettings();

            _capturing = true;
            CaptureButton.IsEnabled = false;
            StatusText.Text = "Capturing STM32H743 13-pin LA @ " + (laRate / 1000.0).ToString("N0", CultureInfo.InvariantCulture)
                + " kS/s" + (hasTap ? " + Live Scope Tap" : "") + "\u2026";

            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                uint[] words = null;
                string boardErr = null;
                try
                {
                    Enf.OcsFFT.Transport.EnfDevice board = BoardSession.Device ?? BoardSession.EnsureOpen(link);
                    int budget = board.QueryLogicDepthMax(LogicLaws.GroupBoth);
                    int askDepth = budget > 0 ? Math.Min(laDepth, budget) : laDepth;
                    Enf.OcsFFT.Transport.EnfDevice.EnfLogicCapture rec = board.CaptureRecord(
                        laRate, askDepth, 0, 0, 0,
                        LogicLaws.SettleMsFor(askDepth, laRate), LogicLaws.GroupBoth);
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
                        string alignNote;
                        _capture = MixedCapture.AlignStreams(
                            tapAnalog, tapFs,
                            words, words != null ? (double)laRate : 0.0, LogicLaws.GroupLanes,
                            depth, out alignNote);
                        _sourceNote = boardErr != null
                            ? (alignNote + " [board LA skipped: " + boardErr + "]")
                            : alignNote;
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
            int depth;
            if (!TryParseDepth(out depth)) depth = 262144;
            var dlg = new OpenFileDialog
            {
                Title = "Open Mixed-Signal or Analog Capture (.enfcap)",
                Filter = "ENF Capture (*.enfcap)|*.enfcap|All Files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                UnifiedCapture unified = CaptureFile.LoadUnified(dlg.FileName);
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

        private void ApplyNewCapture()
        {
            _zoom = 1.0;
            _offset = 0;
            OffsetSlider.Value = 0;
            ConfigureLaneRailForCapture();
            Render();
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

        private void OnZoomIn(object sender, RoutedEventArgs e)
        {
            _zoom = Math.Max(0.001, _zoom / 2.0);
            Render();
        }

        private void OnZoomOut(object sender, RoutedEventArgs e)
        {
            _zoom = Math.Min(1.0, _zoom * 2.0);
            Render();
        }

        private void OnExtents(object sender, RoutedEventArgs e)
        {
            _zoom = 1.0;
            _offset = 0;
            OffsetSlider.Value = 0;
            Render();
        }

        private void OnOffsetChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_capture == null) return;
            _offset = e.NewValue;
            Render();
        }

        /// <summary>Re-slice ONE window from the capture and feed BOTH
        /// charts — the single timebase, by construction.</summary>
        private void Render()
        {
            if (_capture == null) return;

            int i0, count;
            MixedViewMath.Window(_capture.SampleCount, _zoom, _offset, out i0, out count);

            var words = new uint[count];
            Array.Copy(_capture.Words, i0, words, 0, count);
            LaneChart.BeginStream(Math.Max(1000, count + 16));
            LaneChart.AppendStream(words, _capture.SampleRateHz);

            int maxPoints = Math.Max(4096, count);
            for (int ch = 0; ch < MixedCapture.MaxAnalogChannels; ch++)
            {
                if (ch < _capture.AnalogChannelCount)
                {
                    var slice = new double[count];
                    Array.Copy(_capture.Analog[ch], i0, slice, 0, count);
                    AnalogChart.SetLineData(ch, slice, _capture.SampleRateHz, maxPoints);
                }
                else
                {
                    AnalogChart.ClearLine(ch);
                }
            }

            double t0Sec = i0 / _capture.SampleRateHz;
            double spanSec = count / _capture.SampleRateHz;
            ZoomText.Text = "window: " + count.ToString("N0", CultureInfo.InvariantCulture)
                + " / " + _capture.SampleCount.ToString("N0", CultureInfo.InvariantCulture)
                + " (" + (100.0 * count / _capture.SampleCount).ToString("0.#", CultureInfo.InvariantCulture) + "%)"
                + " @ t0 " + t0Sec.ToString("0.###", CultureInfo.InvariantCulture) + " s";
            StatusText.Text = _capture.AnalogChannelCount + " analog + "
                + _capture.LaneCount + " lanes @ "
                + (_capture.SampleRateHz / 1000.0).ToString("0.###", CultureInfo.InvariantCulture) + " kS/s · "
                + spanSec.ToString("0.####", CultureInfo.InvariantCulture) + " s span · "
                + _sourceNote;
        }
    }
}
