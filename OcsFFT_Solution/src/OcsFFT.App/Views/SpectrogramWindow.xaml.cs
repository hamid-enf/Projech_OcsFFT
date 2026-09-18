// =====================================================================
// ENF OcsFFT — App / Views / SpectrogramWindow.xaml.cs
// ---------------------------------------------------------------------------
// Phase 5 stage 5.4: the STFT spectrogram view — a time-frequency heatmap
// over the FFTA-aligned host engine (Core/Fft/StftAnalyzer; frame k covers
// [k·hop, k·hop+N), the FFTA scheduler). Sources: a declared demo chirp
// (SweepGenerator: 200 Hz -> 15 kHz linear, 1 s @ 48 kS/s) or a .enfcap
// capture. The chart is the SimpleHeatmapChart façade — this file never
// touches SciChart.
// =====================================================================

using System;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    public partial class SpectrogramWindow : Window
    {
        private CaptureData _loadedCapture;
        private string _loadedFileName;
        private double[] _demoSamples;
        private double _demoRate;
        private StftResult _lastResult;
        private string _lastSourceKind;
        private string _lastSourceName;

        // Stage 5.7: live waterfall + markers.
        private System.Windows.Threading.DispatcherTimer _liveTimer;
        private StftStreamer _liveStreamer;
        private double _liveFs;
        private double _livePhase;
        private Random _liveRandom;
        private readonly System.Collections.Generic.List<double[]> _liveRows =
            new System.Collections.Generic.List<double[]>();
        private long _liveFirstFrame;
        private bool _liveRunning;
        private const int LiveCapacityFrames = 300;

        public SpectrogramWindow(PerformanceProfile profile)
        {
            InitializeComponent();
            // The profile parameter keeps the window-factory signature uniform
            // across instrument views (the heatmap needs no point budget —
            // the data series is one cell per frame×bin).
            HintText.Text = "build " + BuildInfo.Tag
                + " — pick a source: Demo chirp or Open .enfcap…, then Analyze.";

            // R71: the source deck docks RIGHT by default (the scope/FFT
            // panel pattern); the heatmap owns the window centre.
            SetOptionsDock(OptionsDockSide.Right);

            // Stage 5.7: draggable-marker readouts (the markers themselves are
            // added per render / live start when the checkbox is on).
            SpectrogramChart.TimeMarkerMoved += delegate { UpdateMarkerReadout(); };
            SpectrogramChart.FreqMarkerMoved += delegate { UpdateMarkerReadout(); };
        }

        // ==================================================================
        // Sources
        // ==================================================================
        private void OnDemo(object sender, RoutedEventArgs e)
        {
            _loadedCapture = null;
            _loadedFileName = null;

            const double fs = 48000;
            var generator = new SweepGenerator(
                fs, 200, 15000, 1.0, 1.0, 0, SweepMode.Linear);
            _demoSamples = generator.Generate(48000);
            _demoRate = fs;

            HintText.Text = "Demo source (declared): linear chirp 200 Hz -> 15 kHz, A=1.0, "
                + "1.0 s @ 48 kS/s (48,000 samples).";
            AnalyzeButton.IsEnabled = true;
        }

        private void OnOpenCapture(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;

            CaptureData loaded;
            try
            {
                loaded = CaptureFile.Load(dialog.FileName);
            }
            catch (Exception ex)
            {
                HintText.Text = "Could not open capture: " + ex.Message;
                return;
            }

            _demoSamples = null;
            _loadedCapture = loaded;
            _loadedFileName = System.IO.Path.GetFileName(dialog.FileName);
            HintText.Text = "File: " + _loadedFileName
                + "  ·  " + loaded.Samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ " + FormatRate(loaded.SampleRateHz) + "S/s"
                + "  ·  " + loaded.SourceType;
            AnalyzeButton.IsEnabled = true;
        }

        // ==================================================================
        // Analysis
        // ==================================================================
        private void OnAnalyze(object sender, RoutedEventArgs e)
        {
            double[] samples;
            double fs;

            if (_loadedCapture != null && _loadedCapture.Samples != null && _loadedCapture.Samples.Length > 0)
            {
                fs = _loadedCapture.SampleRateHz;
                samples = _loadedCapture.Samples;
            }
            else if (_demoSamples != null && _demoSamples.Length > 0)
            {
                fs = _demoRate;
                samples = _demoSamples;
            }
            else
            {
                HintText.Text = "Pick a source first: Demo chirp or Open .enfcap…";
                return;
            }

            double floor;
            if (!double.TryParse(FloorBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out floor)
                && !double.TryParse(FloorBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out floor))
            {
                HintText.Text = "Floor must be a number (dB), e.g. -110.";
                return;
            }

            int n = SelectedSize();
            int hop = SelectedHop(n);
            WindowKind window = SelectedWindow();

            StftResult result;
            try
            {
                result = StftAnalyzer.Analyze(samples, fs, window, n, hop);
            }
            catch (Exception ex)
            {
                HintText.Text = "Analysis failed: " + ex.Message;
                return;
            }

            _lastSourceKind = _loadedCapture != null ? "file" : "demo";
            _lastSourceName = _loadedCapture != null
                ? (_loadedFileName ?? "capture")
                : "demo chirp: 200 Hz -> 15 kHz linear, 1.0 s @ 48 kS/s";
            Render(result, fs, floor);
        }

        private void Render(StftResult r, double fs, double floor)
        {
            // Heatmap orientation: X = time (frames), Y = frequency (bins).
            var z = new double[r.Bins, r.FrameCount];
            for (int f = 0; f < r.FrameCount; f++)
            {
                var row = r.Db[f];
                for (int k = 0; k < r.Bins; k++)
                {
                    z[k, f] = row[k];
                }
            }

            SpectrogramChart.SetData(z, 0.0, r.HopSeconds, 0.0, r.BinWidthHz);
            double ceiling = Math.Ceiling(r.MaxDb);
            SpectrogramChart.SetColorRange(floor, Math.Max(ceiling, floor + 20.0));
            SpectrogramChart.SetAxisRanges(0.0, r.FrameCount * r.HopSeconds, 0.0, fs / 2);

            var sb = new StringBuilder();
            sb.Append("frames ").Append(r.FrameCount.ToString("N0", CultureInfo.InvariantCulture));
            sb.Append("  |  window ").Append(r.Window).Append(" N = ").Append(r.FftSize.ToString("N0", CultureInfo.InvariantCulture));
            sb.Append(" (").Append(r.WindowSeconds.ToString("F2", CultureInfo.InvariantCulture)).Append(" s)");
            sb.Append("  |  hop ").Append(r.Hop.ToString("N0", CultureInfo.InvariantCulture));
            sb.Append(" = ").Append((100.0 * (r.FftSize - r.Hop) / r.FftSize).ToString("F0", CultureInfo.InvariantCulture)).Append(" % overlap");
            sb.Append("  |  bin ").Append(r.BinWidthHz.ToString("F2", CultureInfo.InvariantCulture)).Append(" Hz");
            sb.Append("  |  duration ").Append((r.FrameCount * r.HopSeconds).ToString("F3", CultureInfo.InvariantCulture)).Append(" s");
            sb.Append("  |  colors ").Append(floor.ToString("F0", CultureInfo.InvariantCulture)).Append(" .. ")
              .Append(Math.Max(Math.Ceiling(r.MaxDb), floor + 20.0).ToString("F0", CultureInfo.InvariantCulture)).Append(" dB");
            sb.Append("  |  strongest ").Append(r.MaxDb.ToString("F1", CultureInfo.InvariantCulture)).Append(" dB");
            MeasureText.Text = sb.ToString();
            _lastResult = r;
            ExportButton.IsEnabled = true;
            _liveRows.Clear();   // the static view replaces any frozen live image (readout follows _lastResult)

            // Stage 5.7: colormap legend + draggable markers with a readout.
            SpectrogramChart.ShowLegend(true);
            if (MarkerCheck.IsChecked == true)
            {
                SpectrogramChart.AddTimeMarker(r.FrameCount * r.HopSeconds / 2.0);
                SpectrogramChart.AddFreqMarker(fs / 4.0);
            }
            UpdateMarkerReadout();
        }

        // ==================================================================
        // Stage 5.7: live waterfall (simulated real-time stream) + markers.
        // ==================================================================
        private void OnLiveToggle(object sender, RoutedEventArgs e)
        {
            if (_liveRunning)
            {
                StopLive();
                return;
            }

            double floor;
            if (!double.TryParse(FloorBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out floor)
                && !double.TryParse(FloorBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out floor))
            {
                HintText.Text = "Floor must be a number (dB), e.g. -110.";
                return;
            }

            _liveFs = 48000;
            int n = SelectedSize();
            int hop = SelectedHop(n);
            _liveStreamer = new StftStreamer(n, hop, SelectedWindow(), _liveFs);
            _liveRows.Clear();
            _liveFirstFrame = 0;
            _livePhase = 0;
            _liveRandom = new Random(20260917);

            SpectrogramChart.BeginStream(LiveCapacityFrames, n / 2 + 1,
                hop / _liveFs, _liveFs / n);
            SpectrogramChart.SetColorRange(floor, 0.0);   // stable ceiling: no color flicker
            SpectrogramChart.SetAxisRanges(0.0, LiveCapacityFrames * hop / _liveFs, 0.0, _liveFs / 2);
            SpectrogramChart.ShowLegend(true);
            if (MarkerCheck.IsChecked == true)
            {
                SpectrogramChart.AddTimeMarker(LiveCapacityFrames * hop / _liveFs / 2.0);
                SpectrogramChart.AddFreqMarker(_liveFs / 8.0);
            }

            // The analysis controls would invalidate the stream mid-run.
            AnalyzeButton.IsEnabled = false;
            ExportButton.IsEnabled = false;
            WindowCombo.IsEnabled = false;
            SizeCombo.IsEnabled = false;
            HopCombo.IsEnabled = false;
            FloorBox.IsEnabled = false;
            LiveButton.Content = "Stop live";

            _liveTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(100)
            };
            _liveTimer.Tick += OnLiveTick;
            _liveRunning = true;
            _liveTimer.Start();
            HintText.Text = "Live waterfall running — simulated real time (100 ms ticks, 48 kS/s). "
                + "Drag the amber time marker and the cyan frequency marker; the readout follows. Phase 7 replaces the demo source with hardware.";
            UpdateMarkerReadout();
        }

        private void OnLiveTick(object sender, EventArgs e)
        {
            // One tick = 100 ms of simulated signal time.
            const int samplesPerTick = 4800;
            var block = new double[samplesPerTick];
            double t0 = (double)_liveStreamer.SamplesConsumed / _liveFs;
            for (int i = 0; i < samplesPerTick; i++)
            {
                double t = t0 + i / _liveFs;
                double f = 2200.0 - 2000.0 * Math.Cos(2.0 * Math.PI * t / 10.0);   // 200..4200 Hz and back
                double v = 0.8 * Math.Sin(_livePhase) + 0.02 * (_liveRandom.NextDouble() * 2.0 - 1.0);
                _livePhase += 2.0 * Math.PI * f / _liveFs;
                block[i] = v;
            }

            System.Collections.Generic.List<double[]> rows = _liveStreamer.Feed(block, 0, block.Length);
            if (rows.Count > 0)
            {
                _liveRows.AddRange(rows);
                int hop = _liveStreamer.Hop;
                while (_liveRows.Count > LiveCapacityFrames)
                {
                    _liveRows.RemoveAt(0);   // ring semantics: the newest stay
                }
                _liveFirstFrame = _liveStreamer.FramesEmitted - _liveRows.Count;

                double firstTime = _liveFirstFrame * hop / _liveFs;
                SpectrogramChart.PushStreamFrames(rows, firstTime);
                SpectrogramChart.SetAxisRanges(firstTime,
                    (_liveFirstFrame + _liveRows.Count) * hop / _liveFs, 0.0, _liveFs / 2);
                UpdateMarkerReadout();
            }
        }

        private void StopLive()
        {
            _liveTimer.Stop();
            _liveRunning = false;
            LiveButton.Content = "Run live demo";
            AnalyzeButton.IsEnabled = true;
            WindowCombo.IsEnabled = true;
            SizeCombo.IsEnabled = true;
            HopCombo.IsEnabled = true;
            FloorBox.IsEnabled = true;
            HintText.Text = "Live stopped — the last " + _liveRows.Count.ToString("N0", CultureInfo.InvariantCulture)
                + " frames stay on screen (Analyze returns to the static view).";
        }

        private void OnMarkersChanged(object sender, RoutedEventArgs e)
        {
            // IsChecked="True" in the XAML fires Checked DURING
            // InitializeComponent — before the chart field (the LAST element)
            // exists. Guard: the initial checked state needs no action here;
            // Render/live-start add the markers when there is something to
            // mark (same event-timing class as the R58b tooltip bug).
            if (SpectrogramChart == null) return;
            if (MarkerCheck.IsChecked == true)
            {
                if (_liveRunning)
                {
                    SpectrogramChart.AddTimeMarker((_liveFirstFrame + _liveRows.Count / 2.0) * _liveStreamer.Hop / _liveFs);
                    SpectrogramChart.AddFreqMarker(_liveFs / 8.0);
                }
                else if (_lastResult != null)
                {
                    SpectrogramChart.AddTimeMarker(_lastResult.FrameCount * _lastResult.HopSeconds / 2.0);
                    SpectrogramChart.AddFreqMarker(_lastResult.SampleRateHz / 4.0);
                }
            }
            else
            {
                SpectrogramChart.RemoveMarkers();
            }
            UpdateMarkerReadout();
        }

        /// <summary>
        /// The marker-intersection readout: dB at (time marker, frequency
        /// marker). Static view: the batch result via StftAnalyzer.CellDb;
        /// live view: the rolling row ring. "—" anywhere outside the grid.
        /// </summary>
        private void UpdateMarkerReadout()
        {
            double? t = SpectrogramChart.TimeMarkerPosition;
            double? f = SpectrogramChart.FreqMarkerPosition;
            string levelText = "—";
            if (t != null && f != null)
            {
                double? db = null;
                if (_liveRows.Count > 0)
                {
                    db = LiveCellDb(t.Value, f.Value);
                }
                else if (_lastResult != null)
                {
                    db = StftAnalyzer.CellDb(_lastResult, t.Value, f.Value);
                }
                if (db != null)
                {
                    levelText = db.Value.ToString("F1", CultureInfo.InvariantCulture) + " dB";
                }
            }
            MarkerText.Text = "markers: t = " + (t == null ? "—" : t.Value.ToString("F3", CultureInfo.InvariantCulture) + " s")
                + " · f = " + (f == null ? "—" : FormatFreq(f.Value))
                + " · level = " + levelText;
        }

        private double? LiveCellDb(double t, double f)
        {
            int hop = _liveStreamer.Hop;
            int n = _liveStreamer.FftSize;
            int frame = (int)Math.Floor(t * _liveFs / hop);
            int bin = (int)Math.Floor(f / (_liveFs / n));
            int index = frame - (int)_liveFirstFrame;
            if (index < 0 || index >= _liveRows.Count || bin < 0 || bin >= _liveStreamer.Bins)
            {
                return null;
            }
            return _liveRows[index][bin];
        }

        private static string FormatFreq(double hz)
        {
            if (hz >= 1e6) return (hz / 1e6).ToString("F3", CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("F3", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("F1", CultureInfo.InvariantCulture) + " Hz";
        }

        // ==================================================================
        // Export (stage 5.5): CSV matrix (time x frequency) or JSON metadata.
        // ==================================================================
        private void OnExport(object sender, RoutedEventArgs e)
        {
            if (_lastResult == null)
            {
                HintText.Text = "Analyze a source first — export needs a spectrogram.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Spectrogram CSV matrix (*.csv)|*.csv|Spectrogram JSON metadata (*.json)|*.json",
                FileName = "spectrogram"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                string content = dialog.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                    ? SpectrumExport.StftToJson(_lastResult, _lastSourceKind ?? "unknown",
                        _lastSourceName ?? "", "exported from the ENF STFT Spectrogram")
                    : SpectrumExport.StftToCsv(_lastResult);
                System.IO.File.WriteAllText(dialog.FileName, content, Encoding.UTF8);
                HintText.Text = "Exported: " + dialog.FileName
                    + "  ·  " + _lastResult.FrameCount.ToString("N0", CultureInfo.InvariantCulture)
                    + " frames x " + _lastResult.Bins.ToString("N0", CultureInfo.InvariantCulture)
                    + " bins (CSV) / metadata (JSON)";
            }
            catch (Exception ex)
            {
                HintText.Text = "Export failed: " + ex.Message;
            }
        }

        private WindowKind SelectedWindow()
        {
            switch (WindowCombo.SelectedIndex)
            {
                case 0: return WindowKind.Rect;
                case 2: return WindowKind.Hamming;
                case 3: return WindowKind.BlackmanHarris;
                case 4: return WindowKind.FlatTop;
                default: return WindowKind.Hann;
            }
        }

        private int SelectedSize()
        {
            switch (SizeCombo.SelectedIndex)
            {
                case 0: return 256;
                case 2: return 4096;
                default: return 1024;
            }
        }

        private int SelectedHop(int n)
        {
            switch (HopCombo.SelectedIndex)
            {
                case 1: return n / 2;
                case 2: return n;
                default: return n / 4;
            }
        }

        private static string FormatRate(double value)
        {
            if (value >= 1e6) return (value / 1e6).ToString("F2", CultureInfo.InvariantCulture) + " M";
            if (value >= 1e3) return (value / 1e3).ToString("F1", CultureInfo.InvariantCulture) + " k";
            return value.ToString("F0", CultureInfo.InvariantCulture) + " ";
        }
        // ------------------------------------------------------------------
        // R71: the options-panel dock system (the scope/FFT pattern,
        // proportionate to this instrument: one source deck in the panel;
        // the heatmap owns the centre cell).
        // ------------------------------------------------------------------
        private enum OptionsDockSide { Left, Right, Top, Bottom }

        private OptionsDockSide _optionsDock = OptionsDockSide.Right;
        private GridLength _optionsPanelSize = new GridLength(320);

        private void OnToggleOptionsPanel(object sender, RoutedEventArgs e)
        {
            if (OptionsPanel == null) return;   // during InitializeComponent
            bool open = OptionsPanel.Visibility != Visibility.Visible;
            OptionsPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            OptionsSplitter.Visibility = OptionsPanel.Visibility;
            ApplyOptionsDock();
            OptionsPanelToggle.Content = open ? "\u2715 Options" : "\u2630 Options";
        }

        private void OnDockOptionsLeft(object sender, RoutedEventArgs e) { SetOptionsDock(OptionsDockSide.Left); }
        private void OnDockOptionsRight(object sender, RoutedEventArgs e) { SetOptionsDock(OptionsDockSide.Right); }
        private void OnDockOptionsTop(object sender, RoutedEventArgs e) { SetOptionsDock(OptionsDockSide.Top); }
        private void OnDockOptionsBottom(object sender, RoutedEventArgs e) { SetOptionsDock(OptionsDockSide.Bottom); }

        private void CaptureOptionsPanelSize()
        {
            if (OptionsPanel == null || OptionsPanel.Visibility != Visibility.Visible) return;
            switch (_optionsDock)
            {
                case OptionsDockSide.Left:
                    if (DockLeftCol.ActualWidth > 10) _optionsPanelSize = new GridLength(DockLeftCol.ActualWidth);
                    break;
                case OptionsDockSide.Right:
                    if (DockRightCol.ActualWidth > 10) _optionsPanelSize = new GridLength(DockRightCol.ActualWidth);
                    break;
                case OptionsDockSide.Top:
                    if (DockTopRow.ActualHeight > 10) _optionsPanelSize = new GridLength(DockTopRow.ActualHeight);
                    break;
                case OptionsDockSide.Bottom:
                    if (DockBottomRow.ActualHeight > 10) _optionsPanelSize = new GridLength(DockBottomRow.ActualHeight);
                    break;
            }
        }

        private void SetOptionsDock(OptionsDockSide side)
        {
            if (OptionsPanel == null) return;
            CaptureOptionsPanelSize();
            _optionsDock = side;
            ApplyOptionsDock();
            OptionsDockLeftButton.FontWeight = side == OptionsDockSide.Left ? FontWeights.Bold : FontWeights.Normal;
            OptionsDockRightButton.FontWeight = side == OptionsDockSide.Right ? FontWeights.Bold : FontWeights.Normal;
            OptionsDockTopButton.FontWeight = side == OptionsDockSide.Top ? FontWeights.Bold : FontWeights.Normal;
            OptionsDockBottomButton.FontWeight = side == OptionsDockSide.Bottom ? FontWeights.Bold : FontWeights.Normal;
        }

        private void ApplyOptionsDock()
        {
            if (OptionsPanel == null || OptionsSplitter == null) return;
            bool open = OptionsPanel.Visibility == Visibility.Visible;
            var zero = new GridLength(0);
            var auto = new GridLength(1, GridUnitType.Auto);
            var size = _optionsPanelSize;

            DockLeftCol.Width = zero; DockLeftSplitCol.Width = zero;
            DockRightCol.Width = zero; DockRightSplitCol.Width = zero;
            DockTopRow.Height = zero; DockTopSplitRow.Height = zero;
            DockBottomRow.Height = zero; DockBottomSplitRow.Height = zero;

            bool vertical = _optionsDock == OptionsDockSide.Left || _optionsDock == OptionsDockSide.Right;
            OptionsSplitter.Width = vertical ? 4 : double.NaN;
            OptionsSplitter.Height = vertical ? double.NaN : 4;
            OptionsSplitter.HorizontalAlignment = vertical ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            OptionsSplitter.VerticalAlignment = vertical ? VerticalAlignment.Stretch : VerticalAlignment.Center;
            OptionsSplitter.Margin = vertical ? new Thickness(2, 0, 2, 0) : new Thickness(0, 6, 0, 6);

            switch (_optionsDock)
            {
                case OptionsDockSide.Left:
                    Grid.SetRow(OptionsPanel, 2); Grid.SetColumn(OptionsPanel, 0);
                    Grid.SetRow(OptionsSplitter, 2); Grid.SetColumn(OptionsSplitter, 1);
                    if (open) { DockLeftCol.Width = size; DockLeftSplitCol.Width = auto; }
                    break;
                case OptionsDockSide.Right:
                    Grid.SetRow(OptionsPanel, 2); Grid.SetColumn(OptionsPanel, 4);
                    Grid.SetRow(OptionsSplitter, 2); Grid.SetColumn(OptionsSplitter, 3);
                    if (open) { DockRightCol.Width = size; DockRightSplitCol.Width = auto; }
                    break;
                case OptionsDockSide.Top:
                    Grid.SetRow(OptionsPanel, 0); Grid.SetColumn(OptionsPanel, 2);
                    Grid.SetRow(OptionsSplitter, 1); Grid.SetColumn(OptionsSplitter, 2);
                    if (open) { DockTopRow.Height = size; DockTopSplitRow.Height = auto; }
                    break;
                case OptionsDockSide.Bottom:
                    Grid.SetRow(OptionsPanel, 4); Grid.SetColumn(OptionsPanel, 2);
                    Grid.SetRow(OptionsSplitter, 3); Grid.SetColumn(OptionsSplitter, 2);
                    if (open) { DockBottomRow.Height = size; DockBottomSplitRow.Height = auto; }
                    break;
            }
        }

    }
}
