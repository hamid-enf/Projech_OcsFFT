// =====================================================================
// Enf.OcsFFT — App / Views / MeasurementSuiteWindow.xaml.cs
// ---------------------------------------------------------------------
// R168 / R177 / R179: Precision Measurement Suite workbench:
//   * ThresholdSet + ThresholdMath + DeepMeasure.Analyze / AnalyzeWithThresholds
//     so user Low/Mid/High thresholds (Relative % or Absolute V) drive every
//     metric, histogram, horizontal guide line, and per-cycle trend plot.
//   * Standardized SI X/Y axis units on BOTH Waveform and Trend charts,
//     full 2D drag-pan + wheel zoom parity with Logic Analyzer, and
//     default-off Capture Overview toggles.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Units;
using Enf.OcsFFT.Charting.Views;
using Enf.OcsFFT.App.Services;

namespace Enf.OcsFFT.App.Views
{
    public partial class MeasurementSuiteWindow : Window
    {
        private const double DemoFs = 48000;
        private const int VerticalBins = 32;
        private const int HorizontalBins = 16;
        private const int ChartMaxPoints = 32768;

        private ScopeTapHub.Tap _tap;
        private double[] _samples;
        private double _sampleRateHz = DemoFs;
        private string _sourceLabel = "synthetic demo";
        private ThresholdSet _thresholds = ThresholdSet.Relative10_50_90();
        private bool _isDefault10_50_90 = true;
        private readonly MeasurementLog _log = new MeasurementLog();
        private DeepMeasureResult _deep;
        private TrendSeries _trend;
        private double[] _trendTimesSec;

        private bool _updatingModeBoxes;
        private int _lastThresholdModeIndex;
        private bool _updatingDepthUi;
        private int _lastDepthModeIndex;
        private bool _syncingXAxes;
        private GridLength _leftDockWidth = new GridLength(320);
        private GridLength _rightDockWidth = new GridLength(346);

        public MeasurementSuiteWindow()
        {
            InitializeComponent();
            _tap = ScopeTapHub.Subscribe();

            WaveChart.SetAxisStyle("Time (s)", "Voltage (V)",
                AxisTickStyle.Si, AxisTickStyle.Si);
            WaveChart.AutoStickyZoom = true;
            WaveChart.EnableMouseDragPan = true;
            WaveChart.IsOverviewVisible = false;
            WaveZoomBar.Target = WaveChart;

            TrendChart.SetAxisStyle("Time (s)", "Period (s)",
                AxisTickStyle.Si, AxisTickStyle.Si);
            TrendChart.AutoStickyZoom = true;
            TrendChart.EnableMouseDragPan = true;
            TrendChart.IsOverviewVisible = false;
            TrendZoomBar.Target = TrendChart;

            WaveChart.UserViewChanged += OnWaveViewportChanged;
            WaveChart.ViewFit += OnWaveViewFit;
            TrendChart.UserViewChanged += OnTrendViewportChanged;
            TrendChart.ViewFit += OnTrendViewFit;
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
        // Dock toggles, Overview toggles & X-Axis synchronization
        // ------------------------------------------------------------------
        private void OnToggleLeftDock(object sender, RoutedEventArgs e)
        {
            if (LeftStudioPanel == null) return;
            bool open = LeftStudioPanel.Visibility != Visibility.Visible;
            if (!open && LeftStudioCol.ActualWidth > 40) _leftDockWidth = new GridLength(LeftStudioCol.ActualWidth);
            LeftStudioPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            LeftStudioSplitter.Visibility = LeftStudioPanel.Visibility;
            LeftSplitCol.Width = open ? GridLength.Auto : new GridLength(0);
            LeftStudioCol.Width = open ? _leftDockWidth : new GridLength(0);
            LeftDockToggle.Content = open ? "\u2715 Thresholds" : "\u2630 Thresholds";
        }

        private void OnToggleRightDock(object sender, RoutedEventArgs e)
        {
            if (RightStudioPanel == null) return;
            bool open = RightStudioPanel.Visibility != Visibility.Visible;
            if (!open && RightStudioCol.ActualWidth > 40) _rightDockWidth = new GridLength(RightStudioCol.ActualWidth);
            RightStudioPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            RightStudioSplitter.Visibility = RightStudioPanel.Visibility;
            RightSplitCol.Width = open ? GridLength.Auto : new GridLength(0);
            RightStudioCol.Width = open ? _rightDockWidth : new GridLength(0);
            RightDockToggle.Content = open ? "\u2715 Hist & Log" : "\u2630 Hist & Log";
        }

        private void OnOverviewToggled(object sender, RoutedEventArgs e)
        {
            if (WaveChart != null && WaveOverviewCheck != null)
            {
                WaveChart.IsOverviewVisible = WaveOverviewCheck.IsChecked == true;
            }
            if (TrendChart != null && TrendOverviewCheck != null)
            {
                TrendChart.IsOverviewVisible = TrendOverviewCheck.IsChecked == true;
            }
        }

        private void OnGuidesToggled(object sender, RoutedEventArgs e)
        {
            if (_samples != null) UpdateWaveformGuides();
        }

        private void OnFitCharts(object sender, RoutedEventArgs e)
        {
            _syncingXAxes = true;
            try
            {
                WaveChart.ZoomExtents();
                TrendChart.ZoomExtents();
            }
            finally
            {
                _syncingXAxes = false;
            }
        }

        private bool IsTimeTrendAxisSelected()
        {
            return TrendXAxisCombo == null || TrendXAxisCombo.SelectedIndex == 0;
        }

        private void OnWaveViewportChanged(object sender, EventArgs e)
        {
            if (_syncingXAxes || _samples == null || LinkTimeAxesCheck == null || LinkTimeAxesCheck.IsChecked != true || !IsTimeTrendAxisSelected()) return;
            double x0, x1;
            if (!WaveChart.TryGetVisibleXRange(out x0, out x1) || !(x1 > x0)) return;
            _syncingXAxes = true;
            try
            {
                TrendChart.SetXRange(x0, x1);
            }
            finally
            {
                _syncingXAxes = false;
            }
        }

        private void OnWaveViewFit(object sender, EventArgs e)
        {
            if (_syncingXAxes || LinkTimeAxesCheck == null || LinkTimeAxesCheck.IsChecked != true || !IsTimeTrendAxisSelected()) return;
            _syncingXAxes = true;
            try { TrendChart.ZoomExtents(); }
            finally { _syncingXAxes = false; }
        }

        private void OnTrendViewportChanged(object sender, EventArgs e)
        {
            if (_syncingXAxes || _samples == null || LinkTimeAxesCheck == null || LinkTimeAxesCheck.IsChecked != true || !IsTimeTrendAxisSelected()) return;
            double x0, x1;
            if (!TrendChart.TryGetVisibleXRange(out x0, out x1) || !(x1 > x0)) return;
            _syncingXAxes = true;
            try
            {
                WaveChart.SetXRange(x0, x1);
            }
            finally
            {
                _syncingXAxes = false;
            }
        }

        private void OnTrendViewFit(object sender, EventArgs e)
        {
            if (_syncingXAxes || LinkTimeAxesCheck == null || LinkTimeAxesCheck.IsChecked != true || !IsTimeTrendAxisSelected()) return;
            _syncingXAxes = true;
            try { WaveChart.ZoomExtents(); }
            finally { _syncingXAxes = false; }
        }

        // ------------------------------------------------------------------
        // Depth mode (Samples vs Duration s / ms) & Capture
        // ------------------------------------------------------------------
        private double EffectiveRefSampleRate()
        {
            int src = SourceCombo != null ? SourceCombo.SelectedIndex : 0;
            if (src == 0 || src == 1)
            {
                ScopeTapRunHeader h = ScopeTapHub.Current;
                if (h != null && h.SampleRateHz > 0) return h.SampleRateHz;
            }
            return _sampleRateHz > 0 ? _sampleRateHz : DemoFs;
        }

        private void OnDepthModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DepthModeCombo == null || DepthBox == null || _updatingDepthUi) return;
            int newMode = DepthModeCombo.SelectedIndex;
            double fs = EffectiveRefSampleRate();
            double raw;
            if (double.TryParse((DepthBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out raw) && raw > 0 && fs > 0)
            {
                double pts = _lastDepthModeIndex == 1 ? raw * fs
                    : (_lastDepthModeIndex == 2 ? (raw * 1e-3) * fs : raw);
                pts = Math.Max(MeasurementDemo.MinimumDepth, Math.Min(4000000.0, Math.Round(pts)));
                _updatingDepthUi = true;
                try
                {
                    if (newMode == 0) DepthBox.Text = ((int)pts).ToString(CultureInfo.InvariantCulture);
                    else if (newMode == 1) DepthBox.Text = (pts / fs).ToString("0.######", CultureInfo.InvariantCulture);
                    else DepthBox.Text = ((pts / fs) * 1e3).ToString("0.###", CultureInfo.InvariantCulture);
                }
                finally { _updatingDepthUi = false; }
            }
            _lastDepthModeIndex = newMode;
        }

        private bool TryResolveRequestedSamples(double sampleRateHz, out int want)
        {
            double raw;
            int dMode = DepthModeCombo != null ? DepthModeCombo.SelectedIndex : 0;
            if (!double.TryParse((DepthBox.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out raw) || raw <= 0)
            {
                MessageBox.Show(this,
                    dMode == 0
                        ? ("Samples must be a number between " + MeasurementDemo.MinimumDepth + " and 4,000,000.")
                        : "Duration must be a positive number (s or ms).",
                    "Capture", MessageBoxButton.OK, MessageBoxImage.Warning);
                want = 16384;
                return false;
            }
            double pts = dMode == 1 ? raw * sampleRateHz
                : (dMode == 2 ? (raw * 1e-3) * sampleRateHz : raw);
            if (dMode == 0 && (pts < MeasurementDemo.MinimumDepth || pts > 4000000))
            {
                MessageBox.Show(this, "Samples must be between "
                    + MeasurementDemo.MinimumDepth.ToString(CultureInfo.InvariantCulture)
                    + " and 4,000,000.", "Capture",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                want = 16384;
                return false;
            }
            want = (int)Math.Max(MeasurementDemo.MinimumDepth, Math.Min(4000000.0, Math.Round(pts)));
            return true;
        }

        private void OnCapture(object sender, RoutedEventArgs e)
        {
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
                int tapWant;
                if (!TryResolveRequestedSamples(header.SampleRateHz, out tapWant)) return;
                var buf = new double[tapWant];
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
                StatusText.Text = "Captured " + _samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples (" + EngineeringFormat.Format(_samples.Length / _sampleRateHz, "s") + ") @ "
                    + EngineeringFormat.Format(_sampleRateHz, "S/s") + " — " + _sourceLabel;
                return;
            }

            int want;
            if (!TryResolveRequestedSamples(DemoFs, out want)) return;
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
            StatusText.Text = "Captured " + _samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " samples (" + EngineeringFormat.Format(_samples.Length / _sampleRateHz, "s") + ") @ "
                + EngineeringFormat.Format(_sampleRateHz, "S/s") + " — " + _sourceLabel;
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
                StatusText.Text = "Loaded " + _samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples (" + EngineeringFormat.Format(_samples.Length / _sampleRateHz, "s") + ") @ "
                    + EngineeringFormat.Format(_sampleRateHz, "S/s") + " — " + _sourceLabel;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Open .enfcap failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ------------------------------------------------------------------
        // R195: Rainflow fatigue count (ASTM E1049 four-point extraction)
        // ------------------------------------------------------------------
        private void UpdateRainflow()
        {
            if (RainflowText == null) return;
            if (_samples == null || _samples.Length == 0)
            {
                RainflowText.Text = "no capture yet";
                return;
            }
            try
            {
                RainflowReport report = RainflowAnalysis.Analyze(_samples);
                var sb = new StringBuilder();
                sb.Append("cycles: ").Append(report.FullCycles.ToString(CultureInfo.InvariantCulture))
                    .Append(" full + ").Append(report.HalfCycles.ToString(CultureInfo.InvariantCulture))
                    .Append(" half = ").Append(report.EquivalentCycles.ToString("0.##", CultureInfo.InvariantCulture))
                    .Append(" eq\r\nmax range: ").Append(EngineeringFormat.Format(report.MaxRange, "V"))
                    .Append(" · ").Append(report.ReversalCount.ToString(CultureInfo.InvariantCulture))
                    .Append(" reversals");
                var top = new List<RainflowCycle>(report.Cycles);
                top.Sort(delegate (RainflowCycle a, RainflowCycle b)
                {
                    return b.Range.CompareTo(a.Range);
                });
                int shown = Math.Min(4, top.Count);
                if (shown > 0)
                {
                    sb.Append("\r\ntop: ");
                    for (int i = 0; i < shown; i++)
                    {
                        if (i > 0) sb.Append(" · ");
                        sb.Append(top[i].Range.ToString("0.###", CultureInfo.InvariantCulture)).Append(" V")
                            .Append(" (×").Append(top[i].Count.ToString("0.#", CultureInfo.InvariantCulture)).Append(")");
                    }
                }
                RainflowText.Text = sb.ToString();
            }
            catch (ArgumentException ex)
            {
                RainflowText.Text = "Refused — " + ex.Message;
            }
        }

        // ------------------------------------------------------------------
        // Thresholds (S4): auto-conversion between % and V + quick presets
        // ------------------------------------------------------------------
        private void GetReferenceBounds(out double vmin, out double vmax)
        {
            if (_samples != null && _samples.Length > 0)
            {
                vmin = _samples[0];
                vmax = _samples[0];
                for (int i = 1; i < _samples.Length; i++)
                {
                    if (_samples[i] < vmin) vmin = _samples[i];
                    if (_samples[i] > vmax) vmax = _samples[i];
                }
                if (vmax - vmin > 1e-9) return;
            }
            vmin = 0.0;
            vmax = 3.3;
        }

        private void OnThresholdModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ModeBox == null || LowBox == null || MidBox == null || HighBox == null || _updatingModeBoxes) return;
            int newMode = ModeBox.SelectedIndex;
            bool toAbs = newMode == 1;
            if (LowLabel != null) LowLabel.Text = toAbs ? "Low (V)" : "Low (%)";
            if (MidLabel != null) MidLabel.Text = toAbs ? "Mid (V)" : "Mid (%)";
            if (HighLabel != null) HighLabel.Text = toAbs ? "High (V)" : "High (%)";

            double l, m, h;
            if (newMode != _lastThresholdModeIndex
                && ParseBox(LowBox, out l) && ParseBox(MidBox, out m) && ParseBox(HighBox, out h))
            {
                double vmin, vmax;
                GetReferenceBounds(out vmin, out vmax);
                double span = vmax - vmin;
                if (span > 1e-9)
                {
                    _updatingModeBoxes = true;
                    try
                    {
                        if (toAbs)
                        {
                            LowBox.Text = (vmin + (l / 100.0) * span).ToString("0.####", CultureInfo.InvariantCulture);
                            MidBox.Text = (vmin + (m / 100.0) * span).ToString("0.####", CultureInfo.InvariantCulture);
                            HighBox.Text = (vmin + (h / 100.0) * span).ToString("0.####", CultureInfo.InvariantCulture);
                        }
                        else
                        {
                            double lp = Math.Max(0.1, Math.Min(99.7, 100.0 * (l - vmin) / span));
                            double mp = Math.Max(lp + 0.1, Math.Min(99.8, 100.0 * (m - vmin) / span));
                            double hp = Math.Max(mp + 0.1, Math.Min(99.9, 100.0 * (h - vmin) / span));
                            LowBox.Text = lp.ToString("0.##", CultureInfo.InvariantCulture);
                            MidBox.Text = mp.ToString("0.##", CultureInfo.InvariantCulture);
                            HighBox.Text = hp.ToString("0.##", CultureInfo.InvariantCulture);
                        }
                    }
                    finally { _updatingModeBoxes = false; }
                }
            }
            _lastThresholdModeIndex = newMode;
        }

        private void ApplyPresetBoxes(bool absolute, string low, string mid, string high)
        {
            _updatingModeBoxes = true;
            try
            {
                ModeBox.SelectedIndex = absolute ? 1 : 0;
                _lastThresholdModeIndex = ModeBox.SelectedIndex;
                if (LowLabel != null) LowLabel.Text = absolute ? "Low (V)" : "Low (%)";
                if (MidLabel != null) MidLabel.Text = absolute ? "Mid (V)" : "Mid (%)";
                if (HighLabel != null) HighLabel.Text = absolute ? "High (V)" : "High (%)";
                LowBox.Text = low;
                MidBox.Text = mid;
                HighBox.Text = high;
            }
            finally { _updatingModeBoxes = false; }
            OnApplyThresholds(this, new RoutedEventArgs());
        }

        private void OnPreset10_90(object sender, RoutedEventArgs e) { ApplyPresetBoxes(false, "10", "50", "90"); }
        private void OnPreset20_80(object sender, RoutedEventArgs e) { ApplyPresetBoxes(false, "20", "50", "80"); }
        private void OnPresetCmos33(object sender, RoutedEventArgs e) { ApplyPresetBoxes(true, "0.99", "1.65", "2.31"); }
        private void OnPresetTtl(object sender, RoutedEventArgs e) { ApplyPresetBoxes(true, "0.8", "1.4", "2.0"); }

        private void OnApplyThresholds(object sender, RoutedEventArgs e)
        {
            bool absolute = ModeBox.SelectedIndex == 1;
            double low, mid, high;
            if (!ParseBox(LowBox, out low) || !ParseBox(MidBox, out mid) || !ParseBox(HighBox, out high))
            {
                MessageBox.Show(this, "Thresholds (Low, Mid, High) must be valid numbers.", "Thresholds",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                _thresholds = absolute
                    ? ThresholdSet.Absolute(low, mid, high)
                    : ThresholdSet.Relative(low, mid, high);
                _isDefault10_50_90 = !absolute
                    && Math.Abs(low - 10.0) < 1e-9
                    && Math.Abs(mid - 50.0) < 1e-9
                    && Math.Abs(high - 90.0) < 1e-9;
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
                StatusText.Text = "Applied thresholds ("
                    + (absolute ? "Absolute V" : "Relative %") + ": "
                    + low.ToString("0.###", CultureInfo.InvariantCulture) + " / "
                    + mid.ToString("0.###", CultureInfo.InvariantCulture) + " / "
                    + high.ToString("0.###", CultureInfo.InvariantCulture) + ") — all metrics, histograms & trend updated.";
            }
            else
            {
                StatusText.Text = "Thresholds armed — capture or open a waveform to measure.";
            }
        }

        private static bool ParseBox(TextBox box, out double value)
        {
            return double.TryParse((box.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value);
        }

        private void UpdateWaveformGuides()
        {
            if (WaveChart == null || _samples == null || _samples.Length == 0) return;
            WaveChart.ClearMarkers();
            if (ThresholdGuidesCheck != null && ThresholdGuidesCheck.IsChecked != true) return;
            double vmin, vmax;
            GetReferenceBounds(out vmin, out vmax);
            double lo, mid, hi;
            _thresholds.Levels(vmin, vmax, out lo, out mid, out hi);
            WaveChart.SetHorizontalGuides(
                new double[] { mid, lo, hi },
                new string[]
                {
                    "Mid " + FormatVolts(mid) + " V",
                    "Low " + FormatVolts(lo) + " V",
                    "High " + FormatVolts(hi) + " V"
                },
                new bool[] { true, false, true });
        }

        // ------------------------------------------------------------------
        // Render — waveform, thresholded + multi-cycle stats, histograms, trend
        // ------------------------------------------------------------------
        private void Render()
        {
            UpdateRainflow();
            if (_samples == null || _samples.Length == 0) return;
            int last = _samples.Length - 1;

            _syncingXAxes = true;
            try
            {
                WaveChart.SetLineData(0, _samples, _sampleRateHz, Math.Max(ChartMaxPoints, Math.Min(262144, _samples.Length)));
                UpdateWaveformGuides();
                WaveChart.ZoomExtents();
            }
            finally
            {
                _syncingXAxes = false;
            }

            // DeepMeasure: canonical 10/50/90 law when default, threshold-driven law when custom
            DeepMeasureResult deep = _isDefault10_50_90
                ? DeepMeasure.Analyze(_samples, _sampleRateHz)
                : DeepMeasure.AnalyzeWithThresholds(_samples, _sampleRateHz, _thresholds);
            _deep = deep;

            // ThresholdMath single-edge/cycle + robust multi-cycle fallback when sample[0] starts mid-edge
            double rise = ThresholdMath.RiseTime(_samples, _sampleRateHz, 0, last, _thresholds);
            double fall = ThresholdMath.FallTime(_samples, _sampleRateHz, 0, last, _thresholds);
            double posWidth = ThresholdMath.PositiveWidth(_samples, _sampleRateHz, 0, last, _thresholds);
            double negWidth = ThresholdMath.NegativeWidth(_samples, _sampleRateHz, 0, last, _thresholds);
            double duty = ThresholdMath.DutyCycle(_samples, _sampleRateHz, 0, last, _thresholds);

            double meanPeriod = double.NaN, meanFreq = double.NaN, meanDuty = double.NaN;
            double meanRise = double.NaN, meanFall = double.NaN;
            if (deep.Cycles != null && deep.Cycles.Count > 0)
            {
                double pSum = 0.0, dSum = 0.0, rSum = 0.0, fSum = 0.0;
                int dN = 0, rN = 0, fN = 0;
                for (int i = 0; i < deep.Cycles.Count; i++)
                {
                    DeepCycle c = deep.Cycles[i];
                    pSum += c.PeriodSeconds;
                    if (c.Duty.HasValue) { dSum += c.Duty.Value; dN++; }
                    if (c.RiseSeconds.HasValue) { rSum += c.RiseSeconds.Value; rN++; }
                    if (c.FallSeconds.HasValue) { fSum += c.FallSeconds.Value; fN++; }
                }
                meanPeriod = pSum / deep.Cycles.Count;
                if (meanPeriod > 0) meanFreq = 1.0 / meanPeriod;
                if (dN > 0) meanDuty = dSum / dN;
                if (rN > 0) meanRise = rSum / rN;
                if (fN > 0) meanFall = fSum / fN;

                if (double.IsNaN(rise) && !double.IsNaN(meanRise)) rise = meanRise;
                if (double.IsNaN(fall) && !double.IsNaN(meanFall)) fall = meanFall;
                if (double.IsNaN(duty) && !double.IsNaN(meanDuty)) duty = meanDuty;
                if (double.IsNaN(posWidth) && !double.IsNaN(meanPeriod) && !double.IsNaN(duty)) posWidth = meanPeriod * duty;
                if (double.IsNaN(negWidth) && !double.IsNaN(meanPeriod) && !double.IsNaN(duty)) negWidth = meanPeriod * (1.0 - duty);
            }

            if (FreqText != null) FreqText.Text = double.IsNaN(meanFreq) ? "—" : EngineeringFormat.Format(meanFreq, "Hz");
            if (PeriodText != null) PeriodText.Text = FormatSeconds(meanPeriod);
            DutyText.Text = double.IsNaN(duty) ? "—" : (duty * 100.0).ToString("0.###", CultureInfo.InvariantCulture) + " %";
            RiseText.Text = FormatSeconds(rise)
                + (!double.IsNaN(meanRise) && deep.CycleCount > 1 ? " (avg " + FormatSeconds(meanRise) + ")" : "");
            FallText.Text = FormatSeconds(fall)
                + (!double.IsNaN(meanFall) && deep.CycleCount > 1 ? " (avg " + FormatSeconds(meanFall) + ")" : "");
            PosWidthText.Text = FormatSeconds(posWidth);
            NegWidthText.Text = FormatSeconds(negWidth);
            if (VppText != null) VppText.Text = EngineeringFormat.Format(deep.Vpp, "Vpp")
                + " [" + FormatVolts(deep.Vmin) + " .. " + FormatVolts(deep.Vmax) + " V]";
            if (MeanRmsText != null) MeanRmsText.Text = EngineeringFormat.Format(deep.Mean, "V")
                + "  /  " + EngineeringFormat.Format(deep.Rms, "Vrms");
            if (CycleSummaryText != null) CycleSummaryText.Text = deep.CycleCount.ToString("N0", CultureInfo.InvariantCulture)
                + " complete cycles in " + EngineeringFormat.Format(_samples.Length / _sampleRateHz, "s");

            double lo, mid, hi;
            _thresholds.Levels(deep.Vmin, deep.Vmax, out lo, out mid, out hi);
            LevelsText.Text = "Resolved: Low " + FormatVolts(lo) + " V · Mid " + FormatVolts(mid) + " V · High " + FormatVolts(hi) + " V"
                + (_thresholds.IsAbsolute ? " (absolute)" : " (relative to " + FormatVolts(deep.Vmin) + ".." + FormatVolts(deep.Vmax) + " V)");

            // Vertical histogram (Voltage V)
            WaveHistogram vertical = WaveHistogram.Build(_samples, VerticalBins);
            DrawBars(VerticalCanvas, vertical, true);
            VerticalStatsText.Text = vertical.TotalCount.ToString("N0", CultureInfo.InvariantCulture)
                + " pts · mode " + FormatVolts(vertical.ModeLevel) + " V · mean "
                + FormatVolts(vertical.Mean) + " V · \u03c3 " + FormatVolts(vertical.StdDev)
                + " V · median " + FormatVolts(vertical.MedianLevel) + " V";

            // Horizontal histogram (Period s)
            var periods = new List<double>();
            foreach (DeepCycle cycle in deep.Cycles)
            {
                periods.Add(cycle.PeriodSeconds);
            }
            if (periods.Count > 0)
            {
                WaveHistogram horizontal = WaveHistogram.Build(periods.ToArray(), HorizontalBins);
                DrawBars(HorizontalCanvas, horizontal, false);
                HorizontalStatsText.Text = deep.CycleCount.ToString("N0", CultureInfo.InvariantCulture)
                    + " cycles · mode " + FormatSeconds(horizontal.ModeLevel)
                    + " · mean " + FormatSeconds(horizontal.Mean)
                    + " · \u03c3 " + FormatSeconds(horizontal.StdDev);
            }
            else
            {
                HorizontalCanvas.Children.Clear();
                HorizontalStatsText.Text = "no complete cycle in the window (check threshold levels)";
            }

            RefreshLogReadout();
            UpdateTrend();
        }

        // ------------------------------------------------------------------
        // R191 / R179: Standardized Per-Cycle Measurement Trend
        // ------------------------------------------------------------------
        private string SelectedTrendMetric()
        {
            if (TrendMetricCombo == null) return "period";
            var item = TrendMetricCombo.SelectedItem as ComboBoxItem;
            if (item != null && item.Content != null)
            {
                string s = item.Content.ToString().Trim();
                if (s.Length > 0) return s;
            }
            return TrendMetricCombo.Text != null && TrendMetricCombo.Text.Trim().Length > 0
                ? TrendMetricCombo.Text.Trim() : "period";
        }

        private static void TrendMetricAxisSpec(string metric, out string yTitle, out AxisTickStyle yStyle, out double scale, out string statUnit)
        {
            scale = 1.0;
            yStyle = AxisTickStyle.Si;
            string m = (metric ?? "period").ToLowerInvariant();
            switch (m)
            {
                case "period":
                    yTitle = "Period (s)"; statUnit = "s"; break;
                case "frequency":
                    yTitle = "Frequency (Hz)"; statUnit = "Hz"; break;
                case "duty":
                    yTitle = "Duty (%)"; yStyle = AxisTickStyle.Plain; scale = 100.0; statUnit = "%"; break;
                case "rise":
                    yTitle = "Rise Time (s)"; statUnit = "s"; break;
                case "fall":
                    yTitle = "Fall Time (s)"; statUnit = "s"; break;
                case "vpp":
                    yTitle = "Cycle Amplitude (Vpp)"; statUnit = "Vpp"; break;
                case "mean":
                    yTitle = "Cycle Mean (V)"; statUnit = "V"; break;
                case "rms":
                    yTitle = "Cycle RMS (Vrms)"; statUnit = "Vrms"; break;
                default:
                    yTitle = "Value"; yStyle = AxisTickStyle.Plain; statUnit = ""; break;
            }
        }

        private static string FormatTrendStat(double val, string statUnit)
        {
            if (double.IsNaN(val) || double.IsInfinity(val)) return "—";
            if (statUnit == "%") return val.ToString("0.###", CultureInfo.InvariantCulture) + " %";
            if (statUnit == "s") return FormatSeconds(val);
            if (statUnit.Length > 0) return EngineeringFormat.Format(val, statUnit);
            return val.ToString("0.######", CultureInfo.InvariantCulture);
        }

        private void UpdateTrend()
        {
            if (TrendStatsText == null || TrendChart == null) return;
            if (_deep == null || _deep.Cycles == null || _deep.Cycles.Count == 0)
            {
                _trend = null;
                _trendTimesSec = null;
                TrendChart.ClearAll();
                TrendStatsText.Text = _samples == null ? "no capture yet" : "0 complete cycles for current thresholds";
                return;
            }

            string metric = SelectedTrendMetric();
            try
            {
                _trend = TrendSeries.Build(_deep.Cycles, metric);
            }
            catch (Exception ex)
            {
                _trend = null;
                _trendTimesSec = null;
                TrendChart.ClearAll();
                TrendStatsText.Text = ex.Message;
                return;
            }

            string yTitle;
            AxisTickStyle yStyle;
            double yScale;
            string statUnit;
            TrendMetricAxisSpec(metric, out yTitle, out yStyle, out yScale, out statUnit);

            bool useTimeX = IsTimeTrendAxisSelected();
            string xTitle = useTimeX ? "Time (s)" : "Cycle (#)";
            AxisTickStyle xStyle = useTimeX ? AxisTickStyle.Si : AxisTickStyle.Plain;

            int count = _trend.Count;
            var xs = new double[count];
            var ys = new double[count];
            _trendTimesSec = new double[count];
            for (int i = 0; i < count; i++)
            {
                int cycIdx = _trend.CycleIndices[i];
                double tSec = (cycIdx >= 0 && cycIdx < _deep.Cycles.Count && _sampleRateHz > 0)
                    ? (_deep.Cycles[cycIdx].StartIndex / _sampleRateHz)
                    : cycIdx;
                _trendTimesSec[i] = tSec;
                xs[i] = useTimeX ? tSec : cycIdx;
                ys[i] = _trend.Values[i] * yScale;
            }

            _syncingXAxes = true;
            try
            {
                TrendChart.SetAxisStyle(xTitle, yTitle, xStyle, yStyle);
                if (count > 0)
                {
                    TrendChart.SetParametricData(0, xs, ys);
                    TrendChart.ZoomExtents();
                    if (useTimeX && _samples != null && _sampleRateHz > 0)
                    {
                        double w0, w1;
                        if (LinkTimeAxesCheck != null && LinkTimeAxesCheck.IsChecked == true && WaveChart.TryGetVisibleXRange(out w0, out w1) && w1 > w0)
                        {
                            TrendChart.SetXRange(w0, w1);
                        }
                    }
                }
                else
                {
                    TrendChart.ClearAll();
                }
            }
            finally
            {
                _syncingXAxes = false;
            }

            TrendStatsText.Text = metric + " · " + count.ToString("N0", CultureInfo.InvariantCulture)
                + " cycles" + (_trend.SkippedCount > 0
                    ? " (" + _trend.SkippedCount.ToString(CultureInfo.InvariantCulture) + " skipped)"
                    : "")
                + " · min " + FormatTrendStat(_trend.Min * yScale, statUnit)
                + " · max " + FormatTrendStat(_trend.Max * yScale, statUnit)
                + " · mean " + FormatTrendStat(_trend.Mean * yScale, statUnit)
                + " · \u03c3 " + FormatTrendStat(_trend.StdDev * yScale, statUnit);
        }

        private void OnTrendMetricChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateTrend();
        }

        private void OnSaveTrendCsv(object sender, RoutedEventArgs e)
        {
            if (_trend == null || _trend.Count == 0)
            {
                StatusText.Text = "No trend data to save yet — capture a waveform first.";
                return;
            }
            string metric = SelectedTrendMetric();
            var dialog = new SaveFileDialog
            {
                Filter = "CSV trend (*.csv)|*.csv|All files|*.*",
                FileName = "trend-" + metric + "-"
                    + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                var builder = new StringBuilder();
                builder.Append("cycle_index,time_s,").Append(metric).Append("\n");
                for (int i = 0; i < _trend.Count; i++)
                {
                    double tSec = (_trendTimesSec != null && i < _trendTimesSec.Length) ? _trendTimesSec[i] : 0.0;
                    builder.Append(_trend.CycleIndices[i].ToString(CultureInfo.InvariantCulture))
                        .Append(',')
                        .Append(tSec.ToString("R", CultureInfo.InvariantCulture))
                        .Append(',')
                        .Append(_trend.Values[i].ToString("R", CultureInfo.InvariantCulture))
                        .Append("\n");
                }
                File.WriteAllText(dialog.FileName, builder.ToString(), new UTF8Encoding(true));
                StatusText.Text = "Trend saved: " + dialog.FileName;
            }
            catch (Exception ex)
            {
                StatusText.Text = "Trend save failed: " + ex.Message;
            }
        }

        // ------------------------------------------------------------------
        // Histogram canvas drawing (unit-aware X endpoint labels: V vs s)
        // ------------------------------------------------------------------
        private void DrawBars(Canvas canvas, WaveHistogram histogram, bool isVoltage)
        {
            canvas.Children.Clear();
            if (canvas.ActualWidth < 20 || canvas.ActualHeight < 20 || histogram.TotalCount == 0 || histogram.ModeCount == 0) return;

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

            string lowStr = isVoltage ? (FormatVolts(histogram.Low) + " V") : FormatSeconds(histogram.Low);
            string highStr = isVoltage ? (FormatVolts(histogram.High) + " V") : FormatSeconds(histogram.High);

            var lowLabel = new TextBlock
            {
                Text = lowStr,
                Foreground = labelBrush,
                FontSize = 10
            };
            Canvas.SetLeft(lowLabel, left);
            Canvas.SetTop(lowLabel, canvas.ActualHeight - bottom + 1);
            canvas.Children.Add(lowLabel);

            var highLabel = new TextBlock
            {
                Text = highStr,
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
                DrawBars(VerticalCanvas, WaveHistogram.Build(_samples, VerticalBins), true);
                if (_deep != null && _deep.Cycles != null && _deep.Cycles.Count > 0)
                {
                    var periods = new List<double>();
                    foreach (DeepCycle cycle in _deep.Cycles) periods.Add(cycle.PeriodSeconds);
                    DrawBars(HorizontalCanvas, WaveHistogram.Build(periods.ToArray(), HorizontalBins), false);
                }
            }
            catch
            {
                // resize during torn state ignored safely
            }
        }

        // ------------------------------------------------------------------
        // Measurement Log & Limit Alarms (S6)
        // ------------------------------------------------------------------
        private void OnLog(object sender, RoutedEventArgs e)
        {
            if (_samples == null)
            {
                MessageBox.Show(this, "Capture or open a waveform first.", "Log",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            double? minLimit = ParseLimit(MinLimitBox);
            double? maxLimit = ParseLimit(MaxLimitBox);
            int last = _samples.Length - 1;
            int targetIdx = LogTargetCombo != null ? LogTargetCombo.SelectedIndex : 0;
            double stampSec = _log.Entries.Count;
            int logged = 0;

            double rise = ThresholdMath.RiseTime(_samples, _sampleRateHz, 0, last, _thresholds);
            double fall = ThresholdMath.FallTime(_samples, _sampleRateHz, 0, last, _thresholds);
            double posW = ThresholdMath.PositiveWidth(_samples, _sampleRateHz, 0, last, _thresholds);
            double negW = ThresholdMath.NegativeWidth(_samples, _sampleRateHz, 0, last, _thresholds);
            double duty = ThresholdMath.DutyCycle(_samples, _sampleRateHz, 0, last, _thresholds);
            double meanPeriod = double.NaN, meanFreq = double.NaN;
            if (_deep != null && _deep.Cycles != null && _deep.Cycles.Count > 0)
            {
                double pSum = 0.0;
                foreach (DeepCycle c in _deep.Cycles) pSum += c.PeriodSeconds;
                meanPeriod = pSum / _deep.Cycles.Count;
                if (meanPeriod > 0) meanFreq = 1.0 / meanPeriod;
                if (double.IsNaN(rise) && _deep.Cycles[0].RiseSeconds.HasValue) rise = _deep.Cycles[0].RiseSeconds.Value;
                if (double.IsNaN(fall) && _deep.Cycles[0].FallSeconds.HasValue) fall = _deep.Cycles[0].FallSeconds.Value;
                if (double.IsNaN(duty) && _deep.Cycles[0].Duty.HasValue) duty = _deep.Cycles[0].Duty.Value;
            }

            try
            {
                switch (targetIdx)
                {
                    case 1: LogOne(stampSec, "Frequency (Hz)", meanFreq, minLimit, maxLimit, ref logged); break;
                    case 2: LogOne(stampSec, "Period (s)", meanPeriod, minLimit, maxLimit, ref logged); break;
                    case 3: LogOne(stampSec, "Duty (%)", double.IsNaN(duty) ? double.NaN : duty * 100.0, minLimit, maxLimit, ref logged); break;
                    case 4: LogOne(stampSec, "Rise (s)", rise, minLimit, maxLimit, ref logged); break;
                    case 5: LogOne(stampSec, "Fall (s)", fall, minLimit, maxLimit, ref logged); break;
                    case 6: LogOne(stampSec, "Vpp (V)", _deep != null ? _deep.Vpp : double.NaN, minLimit, maxLimit, ref logged); break;
                    default:
                        LogOne(stampSec, "Rise (s)", rise, minLimit, maxLimit, ref logged);
                        LogOne(stampSec, "Fall (s)", fall, minLimit, maxLimit, ref logged);
                        LogOne(stampSec, "Width+ (s)", posW, minLimit, maxLimit, ref logged);
                        LogOne(stampSec, "Width- (s)", negW, minLimit, maxLimit, ref logged);
                        LogOne(stampSec, "Duty (%)", double.IsNaN(duty) ? double.NaN : duty * 100.0, minLimit, maxLimit, ref logged);
                        break;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Log refused",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            StatusText.Text = "Logged " + logged.ToString(CultureInfo.InvariantCulture)
                + " measurement(s) with limits ["
                + (minLimit == null ? "-\u221e" : minLimit.Value.ToString("0.######", CultureInfo.InvariantCulture))
                + " .. "
                + (maxLimit == null ? "+\u221e" : maxLimit.Value.ToString("0.######", CultureInfo.InvariantCulture))
                + "]";
            RefreshLogReadout();
        }

        private void OnClearLog(object sender, RoutedEventArgs e)
        {
            _log.Entries.Clear();
            RefreshLogReadout();
            StatusText.Text = "Measurement log cleared.";
        }

        private void LogOne(double timeSec, string label, double value, double? minLimit, double? maxLimit, ref int logged)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return;
            _log.Add(timeSec, label, value, minLimit, maxLimit);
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
            IList<MeasurementLogEntry> alarms = _log.Alarms();
            LogCountText.Text = _log.Entries.Count.ToString(CultureInfo.InvariantCulture)
                + " entries · " + alarms.Count.ToString(CultureInfo.InvariantCulture) + " alarms";
            AlarmsList.Items.Clear();
            // Show alarms first, then recent pass entries so the log list is always informative
            for (int i = alarms.Count - 1; i >= 0; i--)
            {
                MeasurementLogEntry alarm = alarms[i];
                AlarmsList.Items.Add("[ALARM] #" + alarm.Index.ToString(CultureInfo.InvariantCulture)
                    + " " + alarm.Label + " = " + alarm.Value.ToString("0.######", CultureInfo.InvariantCulture)
                    + " [" + (alarm.MinLimit == null ? "-\u221e" : alarm.MinLimit.Value.ToString("0.####", CultureInfo.InvariantCulture))
                    + ".." + (alarm.MaxLimit == null ? "+\u221e" : alarm.MaxLimit.Value.ToString("0.####", CultureInfo.InvariantCulture)) + "]");
            }
            int passShown = 0;
            for (int i = _log.Entries.Count - 1; i >= 0 && passShown < 25; i--)
            {
                MeasurementLogEntry entry = _log.Entries[i];
                if (!entry.InLimits) continue;
                AlarmsList.Items.Add("[PASS]  #" + entry.Index.ToString(CultureInfo.InvariantCulture)
                    + " " + entry.Label + " = " + entry.Value.ToString("0.######", CultureInfo.InvariantCulture));
                passShown++;
            }
        }

        private void OnSaveCsv(object sender, RoutedEventArgs e)
        {
            if (_log.Entries.Count == 0)
            {
                MessageBox.Show(this, "The log is empty — click Log Now first.", "Save CSV",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var dialog = new SaveFileDialog
            {
                Title = "Save the measurement log",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                FileName = "measurements.csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, _log.ToCsv(), new UTF8Encoding(true));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Save failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            StatusText.Text = "Saved " + dialog.FileName;
        }

        // ------------------------------------------------------------------
        // Formatting helpers
        // ------------------------------------------------------------------
        private static string FormatSeconds(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds)) return "—";
            if (seconds >= 1.0) return seconds.ToString("0.###", CultureInfo.InvariantCulture) + " s";
            if (seconds >= 1e-3) return (seconds * 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " ms";
            if (seconds >= 1e-6) return (seconds * 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " \u00b5s";
            return (seconds * 1e9).ToString("0.###", CultureInfo.InvariantCulture) + " ns";
        }

        private static string FormatVolts(double volts)
        {
            return volts.ToString("0.####", CultureInfo.InvariantCulture);
        }
    }
}
