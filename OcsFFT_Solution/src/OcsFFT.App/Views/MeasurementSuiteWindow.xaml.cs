// =====================================================================
// Enf.OcsFFT — App / Views / MeasurementSuiteWindow.xaml.cs
// ---------------------------------------------------------------------
// R168 (S4+S5+S6): the measurement suite window. A pure VIEW over the
// Core engines — ThresholdSet/ThresholdMath (the user's thresholds ARE
// the measurement engine: apply a new set and the numbers move),
// WaveHistogram (both directions: the samples and the per-cycle
// periods DeepMeasure extracts), and MeasurementLog (limits, the
// alarms feed, the CSV). The demo is the alternating-period trapezoid:
// at 10/50/90 relative the rise and fall measure EXACTLY 8 samples,
// and the horizontal histogram shows the 48/64-period jitter as two
// bars — the round's two pins, visible on screen.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Charting.Views;
using Enf.OcsFFT.App.Services;

namespace Enf.OcsFFT.App.Views
{
    public partial class MeasurementSuiteWindow : Window
    {
        private const double DemoFs = 48000;
        private const int VerticalBins = 32;
        private const int HorizontalBins = 16;
        private const int ChartMaxPoints = 4000;

        private ScopeTapHub.Tap _tap;
        private double[] _samples;
        private double _sampleRateHz = DemoFs;
        private string _sourceLabel = "synthetic demo";
        private ThresholdSet _thresholds = ThresholdSet.Relative10_50_90();
        private readonly MeasurementLog _log = new MeasurementLog();
        // R191: the trend rides the SAME DeepMeasure pass the horizontal
        // histogram uses — one extractor, three views (histogram, trend,
        // the log).
        private DeepMeasureResult _deep;
        private TrendSeries _trend;

        public MeasurementSuiteWindow()
        {
            InitializeComponent();
            _tap = ScopeTapHub.Subscribe();

            // R199 (wave 2): titled axes + SI ticks + the scope's toolbar
            WaveChart.SetAxisStyle("Time (s)", "Voltage (V)",
                AxisTickStyle.Si, AxisTickStyle.Si);
            WaveChart.AutoStickyZoom = true;
            WaveZoomBar.Target = WaveChart;
            TrendChart.SetAxisStyle("Cycle", "Value",
                AxisTickStyle.Plain, AxisTickStyle.Plain);
            TrendChart.AutoStickyZoom = true;
            TrendZoomBar.Target = TrendChart;

        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            if (_tap != null)
            {
                _tap.Dispose();
                _tap = null;
            }
        }

        // ------------------------------------------------------------------
        // capture (R177: real ScopeTapHub CH1/CH2, .enfcap, or deterministic demo)
        // ------------------------------------------------------------------
        private void OnCapture(object sender, RoutedEventArgs e)
        {
            double depth;
            if (!double.TryParse((DepthBox.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out depth) || depth < MeasurementDemo.MinimumDepth || depth > 4000000)
            {
                MessageBox.Show(this, "Samples must be a number between "
                    + MeasurementDemo.MinimumDepth.ToString(CultureInfo.InvariantCulture)
                    + " and 4,000,000.", "Capture",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            int want = (int)depth;
            int mode = SourceCombo != null ? SourceCombo.SelectedIndex : 0;

            if (mode == 2)
            {
                OnOpenEnfcap(sender, e);
                return;
            }

            if (mode == 0 || mode == 1)
            {
                int ch = mode == 1 ? 1 : 0;
                ScopeTapRunHeader header = ScopeTapHub.Current;
                if (header == null || !(header.SampleRateHz > 0) || ch >= ScopeTapHub.Channels.Length)
                {
                    StatusText.Text = "Scope Live Tap (CH" + (ch + 1) + ") has no active run — start Oscilloscope first, or choose .enfcap / Synthetic Demo.";
                    return;
                }
                var buf = new double[want];
                int got = ScopeTapHub.Channels[ch].SnapshotLatest(buf);
                if (got < 16)
                {
                    StatusText.Text = "Scope Live Tap (CH" + (ch + 1) + ") holds " + got + " samples (need >= 16) — wait for scope data or pick CH1 / .enfcap / Demo.";
                    return;
                }
                if (got < buf.Length)
                {
                    var trimmed = new double[got];
                    Array.Copy(buf, 0, trimmed, 0, got);
                    _samples = trimmed;
                }
                else
                {
                    _samples = buf;
                }
                _sampleRateHz = header.SampleRateHz;
                _sourceLabel = "Scope Live Tap CH" + (ch + 1);
                Render();
                StatusText.Text = "captured " + _samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples @ " + _sampleRateHz.ToString("0.##", CultureInfo.InvariantCulture)
                    + " Hz — " + _sourceLabel;
                return;
            }

            try
            {
                _samples = MeasurementDemo.Generate(DemoFs, want);
                _sampleRateHz = DemoFs;
                _sourceLabel = "synthetic alternating-period demo (48/64 samples)";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Capture failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            Render();
            StatusText.Text = "captured " + _samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ " + _sampleRateHz.ToString("0.##", CultureInfo.InvariantCulture)
                + " Hz — " + _sourceLabel;
        }

        private void OnOpenEnfcap(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Open Analog or Unified Capture (.enfcap)",
                Filter = "ENF Capture (*.enfcap)|*.enfcap|All Files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                UnifiedCapture unified = CaptureFile.LoadUnified(dlg.FileName);
                if (unified.Analog == null || unified.Analog.Count == 0 || unified.Analog[0].Samples == null || unified.Analog[0].Samples.Length < 16)
                {
                    MessageBox.Show(this, "This .enfcap file contains fewer than 16 analog samples.",
                        "Open .enfcap", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                AnalogChannel a0 = unified.Analog[0];
                double scale = a0.ProbeScale == 0.0 ? 1.0 : a0.ProbeScale;
                var scaled = new double[a0.Samples.Length];
                for (int i = 0; i < scaled.Length; i++) scaled[i] = a0.Samples[i] * scale;
                _samples = scaled;
                _sampleRateHz = a0.SampleRateHz > 0 ? a0.SampleRateHz : DemoFs;
                _sourceLabel = Path.GetFileName(dlg.FileName) + " (" + (a0.Name ?? "CH1") + ")";
                if (SourceCombo != null) SourceCombo.SelectedIndex = 2;
                Render();
                StatusText.Text = "loaded " + _samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples @ " + _sampleRateHz.ToString("0.##", CultureInfo.InvariantCulture)
                    + " Hz — " + _sourceLabel;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Open .enfcap failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ------------------------------------------------------------------
        // R195 (the scan's B8): the rainflow count rides the captured
        // trace - the four-point extraction, the count only.
        // ------------------------------------------------------------------
        private void UpdateRainflow()
        {
            if (RainflowText == null) return;   // during InitializeComponent
            if (_samples == null || _samples.Length == 0)
            {
                RainflowText.Text = "no capture yet";
                return;
            }
            try
            {
                RainflowReport report = RainflowAnalysis.Analyze(_samples);
                var sb = new System.Text.StringBuilder();
                sb.Append("cycles   ").Append(report.FullCycles.ToString(CultureInfo.InvariantCulture))
                    .Append(" full + ").Append(report.HalfCycles.ToString(CultureInfo.InvariantCulture))
                    .Append(" half = ").Append(report.EquivalentCycles.ToString("0.##", CultureInfo.InvariantCulture))
                    .Append(" equivalent · max range ").Append(report.MaxRange.ToString("0.###", CultureInfo.InvariantCulture))
                    .Append(" · ").Append(report.ReversalCount.ToString(CultureInfo.InvariantCulture))
                    .Append(" reversals");
                // the five largest-range cycles, biggest first
                var top = new List<RainflowCycle>(report.Cycles);
                top.Sort(delegate(RainflowCycle a, RainflowCycle b)
                {
                    return b.Range.CompareTo(a.Range);
                });
                int shown = Math.Min(5, top.Count);
                if (shown > 0)
                {
                    sb.Append("\r\ntop ranges   ");
                    for (int i = 0; i < shown; i++)
                    {
                        if (i > 0) sb.Append(" · ");
                        sb.Append(top[i].Range.ToString("0.###", CultureInfo.InvariantCulture))
                            .Append(" @ mean ").Append(top[i].Mean.ToString("0.###", CultureInfo.InvariantCulture))
                            .Append(" (×").Append(top[i].Count.ToString("0.#", CultureInfo.InvariantCulture))
                            .Append(")");
                    }
                }
                sb.Append("\r\nthe count only — no S-N curve, no damage integral (bring your own Basquin/Miner math).");
                RainflowText.Text = sb.ToString();
            }
            catch (ArgumentException ex)
            {
                RainflowText.Text = "Refused — " + ex.Message;
            }
        }

        // ------------------------------------------------------------------
        // thresholds — the S4 engine
        // ------------------------------------------------------------------
        private void OnApplyThresholds(object sender, RoutedEventArgs e)
        {
            bool absolute = ModeBox.SelectedIndex == 1;
            double low, mid, high;
            if (!ParseBox(LowBox, out low) || !ParseBox(MidBox, out mid) || !ParseBox(HighBox, out high))
            {
                MessageBox.Show(this, "The thresholds must be numbers.", "Thresholds",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                _thresholds = absolute
                    ? ThresholdSet.Absolute(low, mid, high)
                    : ThresholdSet.Relative(low, mid, high);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Thresholds refused",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (_samples != null)
            {
                Render();
            }
            else
            {
                StatusText.Text = "thresholds applied — capture a waveform to measure";
            }
        }

        private static bool ParseBox(TextBox box, out double value)
        {
            return double.TryParse((box.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value);
        }

        // ------------------------------------------------------------------
        // the render — measurements, histograms, alarms
        // ------------------------------------------------------------------
        private void Render()
        {
            UpdateRainflow();   // R195: the rainflow count rides the capture
            if (_samples == null) return;
            int last = _samples.Length - 1;

            // the waveform
            WaveChart.SetLineData(0, _samples, _sampleRateHz, ChartMaxPoints);

            // the thresholded measurements (the full window, one gate)
            double rise = ThresholdMath.RiseTime(_samples, _sampleRateHz, 0, last, _thresholds);
            double fall = ThresholdMath.FallTime(_samples, _sampleRateHz, 0, last, _thresholds);
            double posWidth = ThresholdMath.PositiveWidth(_samples, _sampleRateHz, 0, last, _thresholds);
            double negWidth = ThresholdMath.NegativeWidth(_samples, _sampleRateHz, 0, last, _thresholds);
            double duty = ThresholdMath.DutyCycle(_samples, _sampleRateHz, 0, last, _thresholds);
            RiseText.Text = FormatSeconds(rise);
            FallText.Text = FormatSeconds(fall);
            PosWidthText.Text = FormatSeconds(posWidth);
            NegWidthText.Text = FormatSeconds(negWidth);
            DutyText.Text = double.IsNaN(duty) ? "—" : duty.ToString("0.####", CultureInfo.InvariantCulture);

            // the resolved levels readout (what the thresholds mean on THIS waveform)
            double vmin = double.PositiveInfinity, vmax = double.NegativeInfinity;
            for (int i = 0; i < _samples.Length; i++)
            {
                if (_samples[i] < vmin) vmin = _samples[i];
                if (_samples[i] > vmax) vmax = _samples[i];
            }
            double lo, mid, hi;
            _thresholds.Levels(vmin, vmax, out lo, out mid, out hi);
            LevelsText.Text = "levels: " + FormatVolts(lo) + " / " + FormatVolts(mid) + " / " + FormatVolts(hi)
                + (_thresholds.IsAbsolute ? " V (absolute)" : " V (relative to "
                    + FormatVolts(vmin) + ".." + FormatVolts(vmax) + ")");

            // the vertical histogram — the sample distribution
            WaveHistogram vertical = WaveHistogram.Build(_samples, VerticalBins);
            DrawBars(VerticalCanvas, vertical);
            VerticalStatsText.Text = vertical.TotalCount.ToString(CultureInfo.InvariantCulture)
                + " samples · mode " + FormatVolts(vertical.ModeLevel) + " V (bin "
                + vertical.ModeIndex.ToString(CultureInfo.InvariantCulture) + ", "
                + vertical.ModeCount.ToString(CultureInfo.InvariantCulture) + " hits) · mean "
                + FormatVolts(vertical.Mean) + " V · σ " + FormatVolts(vertical.StdDev)
                + " V · median " + FormatVolts(vertical.MedianLevel) + " V";

            // the horizontal histogram — the per-cycle period distribution
            DeepMeasureResult deep = DeepMeasure.Analyze(_samples, _sampleRateHz);
            _deep = deep;
            var periods = new List<double>();
            foreach (DeepCycle cycle in deep.Cycles)
            {
                periods.Add(cycle.PeriodSeconds);
            }
            if (periods.Count > 0)
            {
                WaveHistogram horizontal = WaveHistogram.Build(periods.ToArray(), HorizontalBins);
                DrawBars(HorizontalCanvas, horizontal);
                HorizontalStatsText.Text = deep.CycleCount.ToString(CultureInfo.InvariantCulture)
                    + " complete cycles · mode " + FormatSeconds(horizontal.ModeLevel)
                    + " · mean " + FormatSeconds(horizontal.Mean)
                    + " · σ " + FormatSeconds(horizontal.StdDev)
                    + " (" + _sourceLabel + ")";
            }
            else
            {
                HorizontalCanvas.Children.Clear();
                HorizontalStatsText.Text = "no complete cycle in the window";
            }

            RefreshLogReadout();
            UpdateTrend();
        }

        // ------------------------------------------------------------------
        // R191: the measurement trend (the S7 engine)
        // ------------------------------------------------------------------
        private void UpdateTrend()
        {
            if (TrendStatsText == null || TrendChart == null) return;   // during InitializeComponent
            if (_deep == null)
            {
                TrendStatsText.Text = "no capture yet";
                return;
            }
            string metric = TrendMetricCombo.SelectedIndex >= 0 && TrendMetricCombo.Text != null
                ? TrendMetricCombo.Text.Trim() : "period";
            try
            {
                _trend = TrendSeries.Build(_deep.Cycles, metric);
            }
            catch (Exception ex)
            {
                _trend = null;
                TrendChart.ClearAll();
                TrendStatsText.Text = ex.Message;
                return;
            }
            int count = _trend.Count;
            var xs = new double[count];
            for (int i = 0; i < count; i++)
            {
                xs[i] = _trend.CycleIndices[i];
            }
            TrendChart.SetParametricData(0, xs, _trend.Values);
            // R199: the trend's Y axis follows the metric's unit
            if (metric.IndexOf("period", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                TrendChart.SetAxisStyle("Cycle", "Period (s)",
                    AxisTickStyle.Plain, AxisTickStyle.Si);
            }
            else if (metric.IndexOf("frequency", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                TrendChart.SetAxisStyle("Cycle", "Frequency (Hz)",
                    AxisTickStyle.Plain, AxisTickStyle.Si);
            }
            else if (metric.IndexOf("duty", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                TrendChart.SetAxisStyle("Cycle", "Duty (fraction)",
                    AxisTickStyle.Plain, AxisTickStyle.Plain);
            }
            TrendStatsText.Text = metric + " · " + count.ToString(CultureInfo.InvariantCulture)
                + " cycles" + (_trend.SkippedCount > 0
                    ? " · " + _trend.SkippedCount.ToString(CultureInfo.InvariantCulture)
                        + " skipped (no value)"
                    : "")
                + " · min " + FormatTrend(_trend.Min)
                + " · max " + FormatTrend(_trend.Max)
                + " · mean " + FormatTrend(_trend.Mean)
                + " · σ " + FormatTrend(_trend.StdDev);
        }

        private void OnTrendMetricChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateTrend();
        }

        private void OnSaveTrendCsv(object sender, RoutedEventArgs e)
        {
            if (_trend == null)
            {
                StatusText.Text = "No trend to save yet — capture a waveform first.";
                return;
            }
            string metric = TrendMetricCombo.Text != null ? TrendMetricCombo.Text.Trim() : "period";
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "CSV trend (*.csv)|*.csv|All files|*.*",
                FileName = "trend-" + metric + "-"
                    + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                var builder = new System.Text.StringBuilder();
                builder.Append("cycle_index,");
                builder.Append(metric);
                builder.Append("\n");
                for (int i = 0; i < _trend.Count; i++)
                {
                    builder.Append(_trend.CycleIndices[i].ToString(
                        CultureInfo.InvariantCulture));
                    builder.Append(',');
                    builder.Append(_trend.Values[i].ToString("R",
                        CultureInfo.InvariantCulture));
                    builder.Append("\n");
                }
                File.WriteAllText(dialog.FileName, builder.ToString(),
                    new System.Text.UTF8Encoding(true));   // BOM: Excel opens it clean
                StatusText.Text = "Trend saved: " + dialog.FileName;
            }
            catch (Exception ex)
            {
                StatusText.Text = "Trend save failed: " + ex.Message;
            }
        }

        private static string FormatTrend(double value)
        {
            return value.ToString("0.######", CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------------
        // the bar drawing (a plain Canvas — no chart control needed)
        // ------------------------------------------------------------------
        private void DrawBars(Canvas canvas, WaveHistogram histogram)
        {
            canvas.Children.Clear();
            if (canvas.ActualWidth < 20 || canvas.ActualHeight < 20 || histogram.TotalCount == 0) return;

            double left = 6, right = 6, top = 6, bottom = 16;
            double plotWidth = canvas.ActualWidth - left - right;
            double plotHeight = canvas.ActualHeight - top - bottom;
            double barWidth = plotWidth / histogram.BinCount;

            Brush barBrush = FindResource("Brush.Accent") as Brush ?? Brushes.SteelBlue;
            Brush modeBrush = FindResource("Brush.Rx") as Brush ?? Brushes.Teal;
            Brush labelBrush = FindResource("Brush.TextDim") as Brush ?? Brushes.Gray;

            for (int k = 0; k < histogram.BinCount; k++)
            {
                if (histogram.Counts[k] == 0) continue;
                double height = plotHeight * histogram.Counts[k] / histogram.ModeCount;
                var bar = new System.Windows.Shapes.Rectangle
                {
                    Width = Math.Max(1.0, barWidth - 1),
                    Height = Math.Max(1.0, height),
                    Fill = k == histogram.ModeIndex ? modeBrush : barBrush
                };
                Canvas.SetLeft(bar, left + k * barWidth);
                Canvas.SetTop(bar, top + plotHeight - bar.Height);
                canvas.Children.Add(bar);
            }

            var lowLabel = new TextBlock
            {
                Text = FormatVolts(histogram.Low),
                Foreground = labelBrush,
                FontSize = 10
            };
            Canvas.SetLeft(lowLabel, left);
            Canvas.SetTop(lowLabel, canvas.ActualHeight - bottom + 1);
            canvas.Children.Add(lowLabel);

            var highLabel = new TextBlock
            {
                Text = FormatVolts(histogram.High),
                Foreground = labelBrush,
                FontSize = 10
            };
            highLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(highLabel, canvas.ActualWidth - right - highLabel.DesiredSize.Width);
            Canvas.SetTop(highLabel, canvas.ActualHeight - bottom + 1);
            canvas.Children.Add(highLabel);
        }

        private void OnCanvasSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_samples == null) return;
            try
            {
                DrawBars(VerticalCanvas, WaveHistogram.Build(_samples, VerticalBins));
                DeepMeasureResult deep = DeepMeasure.Analyze(_samples, _sampleRateHz);
                var periods = new List<double>();
                foreach (DeepCycle cycle in deep.Cycles)
                {
                    periods.Add(cycle.PeriodSeconds);
                }
                if (periods.Count > 0)
                {
                    DrawBars(HorizontalCanvas, WaveHistogram.Build(periods.ToArray(), HorizontalBins));
                }
            }
            catch
            {
                // a resize during a torn state must not crash the window
            }
        }

        // ------------------------------------------------------------------
        // the log (S6)
        // ------------------------------------------------------------------
        private void OnLog(object sender, RoutedEventArgs e)
        {
            if (_samples == null)
            {
                MessageBox.Show(this, "Capture a waveform first.", "Log",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            double? minLimit = ParseLimit(MinLimitBox);
            double? maxLimit = ParseLimit(MaxLimitBox);
            int last = _samples.Length - 1;
            int logged = 0;
            try
            {
                LogOne("Rise", ThresholdMath.RiseTime(_samples, _sampleRateHz, 0, last, _thresholds), minLimit, maxLimit, ref logged);
                LogOne("Fall", ThresholdMath.FallTime(_samples, _sampleRateHz, 0, last, _thresholds), minLimit, maxLimit, ref logged);
                LogOne("Width+", ThresholdMath.PositiveWidth(_samples, _sampleRateHz, 0, last, _thresholds), minLimit, maxLimit, ref logged);
                LogOne("Width-", ThresholdMath.NegativeWidth(_samples, _sampleRateHz, 0, last, _thresholds), minLimit, maxLimit, ref logged);
                double duty = ThresholdMath.DutyCycle(_samples, _sampleRateHz, 0, last, _thresholds);
                if (!double.IsNaN(duty))
                {
                    _log.Add(0.0, "Duty", duty, minLimit, maxLimit);
                    logged++;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Log refused",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            StatusText.Text = "logged " + logged.ToString(CultureInfo.InvariantCulture)
                + " measurements with limits ("
                + (minLimit == null ? "-inf" : minLimit.Value.ToString("0.######", CultureInfo.InvariantCulture))
                + " .. "
                + (maxLimit == null ? "+inf" : maxLimit.Value.ToString("0.######", CultureInfo.InvariantCulture))
                + ")";
            RefreshLogReadout();
        }

        private void LogOne(string label, double value, double? minLimit, double? maxLimit, ref int logged)
        {
            if (double.IsNaN(value)) return;   // an absent measurement is not logged, not invented
            _log.Add(0.0, label, value, minLimit, maxLimit);
            logged++;
        }

        private static double? ParseLimit(TextBox box)
        {
            double value;
            if (double.TryParse((box.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value))
            {
                return value;
            }
            return null;
        }

        private void RefreshLogReadout()
        {
            LogCountText.Text = _log.Entries.Count.ToString(CultureInfo.InvariantCulture)
                + " entries · " + _log.Alarms().Count.ToString(CultureInfo.InvariantCulture) + " alarms";
            AlarmsList.Items.Clear();
            foreach (MeasurementLogEntry alarm in _log.Alarms())
            {
                AlarmsList.Items.Add("#" + alarm.Index.ToString(CultureInfo.InvariantCulture)
                    + "  " + alarm.Label + " = " + alarm.Value.ToString("0.######", CultureInfo.InvariantCulture)
                    + "  (limits "
                    + (alarm.MinLimit == null ? "-inf" : alarm.MinLimit.Value.ToString("0.######", CultureInfo.InvariantCulture))
                    + " .. "
                    + (alarm.MaxLimit == null ? "+inf" : alarm.MaxLimit.Value.ToString("0.######", CultureInfo.InvariantCulture))
                    + ") — ALARM");
            }
        }

        private void OnSaveCsv(object sender, RoutedEventArgs e)
        {
            if (_log.Entries.Count == 0)
            {
                MessageBox.Show(this, "The log is empty — log measurements first.", "Save CSV",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save the measurement log",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                FileName = "measurements.csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, _log.ToCsv());
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Save failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            StatusText.Text = "saved " + dialog.FileName;
        }

        // ------------------------------------------------------------------
        // formatting helpers
        // ------------------------------------------------------------------
        private static string FormatSeconds(double seconds)
        {
            if (double.IsNaN(seconds)) return "—";
            if (seconds >= 1.0) return seconds.ToString("0.###", CultureInfo.InvariantCulture) + " s";
            if (seconds >= 1e-3) return (seconds * 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " ms";
            if (seconds >= 1e-6) return (seconds * 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " µs";
            return (seconds * 1e9).ToString("0.###", CultureInfo.InvariantCulture) + " ns";
        }

        private static string FormatVolts(double volts)
        {
            return volts.ToString("0.####", CultureInfo.InvariantCulture);
        }
    }
}
