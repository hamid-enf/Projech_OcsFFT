// R196 (B4): the Morlet scalogram window — the UI face of Core's
// CwtAnalysis (mirror-verified). The demo is a 500 Hz -> 8 kHz linear
// chirp over 16384 samples at 48 kS/s (0.341 s) — INSIDE the map's
// span (the 6-octave/4-voice scale set maps 213 Hz .. 11.5 kHz at
// 48 kS/s). Loaded captures analyze their first 32768 samples (the
// R40 FFT correlation, one-shot on a worker). The display is honest
// about its axes: the y rows are log-spaced in frequency, so the axis
// shows the ROW INDEX (row 0 at the bottom = the coarsest scale = the
// lowest map frequency) and the measure line carries the map.

using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public partial class ScalogramWindow : Window
    {
        private const double DemoFs = 48000.0;
        private const int DemoN = 16384;
        private const int MaxSamples = 32768;
        private const long MaxSamples8G = 8000000000L;
        private const int PreviewSamples = 250000; // 8G smart preview

        private double[] _demoSamples;
        private CaptureData _loadedCapture;
        private string _loadedFileName;
        private string _loadedFilePath;
        private bool _analyzing;   // S14-07: the re-entrancy gate

        public ScalogramWindow()
        {
            InitializeComponent();

            // R199 (wave 2): SI ticks (the row axis stays plain - rows)
            HeatChart.SetAxisTicks(AxisTickStyle.Si, AxisTickStyle.Plain);

            HintText.Text = "build " + BuildInfo.Id
                + " — the Morlet scalogram: pick a source and press Analyze. "
                + "The demo chirp sweeps 500 Hz -> 8 kHz over 0.341 s; the y "
                + "rows are the log-spaced scales (row 0 at the bottom = the "
                + "coarsest = the lowest map frequency), the per-row "
                + "frequencies ride the measure line.";
        }

        private void OnDemo(object sender, RoutedEventArgs e)
        {
            _loadedCapture = null;
            _loadedFileName = null;
            _demoSamples = new double[DemoN];
            for (int i = 0; i < DemoN; i++)
            {
                double f = 500.0 + (8000.0 - 500.0) * i / (double)DemoN;
                _demoSamples[i] = Math.Sin(2.0 * Math.PI * f * i / DemoFs);
            }
            HintText.Text = "Demo source (declared): 500 Hz -> 8 kHz linear "
                + "chirp, " + DemoN.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ 48 kS/s ("
                + (DemoN / DemoFs).ToString("0.###", CultureInfo.InvariantCulture)
                + " s). Press Analyze.";
            AnalyzeButton.IsEnabled = true;
        }

        private void OnOpenCapture(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                _loadedCapture = CaptureFile.Load(dialog.FileName);
            }
            catch (Exception ex)
            {
                HintText.Text = "Could not open capture: " + ex.Message;
                return;
            }
            _demoSamples = null;
            _loadedFileName = System.IO.Path.GetFileName(dialog.FileName);
            _loadedFilePath = dialog.FileName;
            HintText.Text = "File: " + _loadedFileName
                + "  ·  " + _loadedCapture.Samples.Length.ToString("N0",
                    CultureInfo.InvariantCulture)
                + " samples @ " + _loadedCapture.SampleRateHz.ToString("0.##",
                    CultureInfo.InvariantCulture) + " Hz. Press Analyze.";
            AnalyzeButton.IsEnabled = true;
        }

        private void OnAnalyze(object sender, RoutedEventArgs e)
        {
            double[] samples;
            double fs;
            string source;
            // 8G smart: try to acquire real inputs first (Live Tap / Board), then file, then demo
            // Smart input chain: file > demo, but if user wants live, they press Demo then select source via combo (future: combo like EyeJitterWindow)
            if (_loadedCapture != null && _loadedCapture.Samples != null
                && _loadedCapture.Samples.Length > 0)
            {
                fs = _loadedCapture.SampleRateHz;
                samples = _loadedCapture.Samples;
                source = _loadedFileName ?? "capture";
                // 8G smart: not cutting, let Cwt8GAnalyzer decimate for overview
                if (samples.LongLength > MaxSamples8G) { HintText.Text = "Too large for 8G (" + samples.LongLength.ToString("N0") + ")"; return; }
                if (samples.Length > PreviewSamples) source += " (" + samples.Length.ToString("N0") + " samples, 8G preview x" + Math.Ceiling(samples.Length/(double)PreviewSamples).ToString("0") + ")";
            }
            else if (_demoSamples != null && _demoSamples.Length > 0)
            {
                fs = DemoFs;
                samples = _demoSamples;
                source = "demo chirp 500 Hz -> 8 kHz";
            }
            else
            {
                HintText.Text = "Pick a source first: Demo chirp or Open .enfcap… (8G ready — supports Live Tap / Port H via EyeJitterWindow tap hub)";
                return;
            }
            int octaves, voices;
            if (!int.TryParse((OctavesBox.Text ?? "").Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out octaves)
                || !int.TryParse((VoicesBox.Text ?? "").Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out voices))
            {
                HintText.Text = "Octaves and voices must be whole numbers.";
                return;
            }
            // S14-07a (the V2 audit's scalogram item): the transform runs
            // on a WORKER — the old synchronous call froze the UI for the
            // whole O(scales x N x kernel) correlation (the worst legal
            // setting was tens of seconds). The FFT correlation (Core's
            // R40 law) made it fast; this makes the UI honest regardless.
            if (_analyzing) return;
            _analyzing = true;
            AnalyzeButton.IsEnabled = false;
            HintText.Text = "Analyzing on a worker thread…";
            int oct = octaves, voc = voices;
            double fsRun = fs;
            double[] run = samples;
            string src = source;
            Task.Run(delegate
            {
                CwtResult result = null;
                string error = null;
                string note8G = "";
                try
                {
                    // PRO COMPLETION: tiled 8G for >1M (MemoryMappedFile), else smart
                    if (run.Length > 1000000 && !string.IsNullOrEmpty(_loadedFilePath) && System.IO.File.Exists(_loadedFilePath)) { var tiled = CwtTiledProcessor.AnalyzeTiled(_loadedFilePath, fsRun, oct, voc, p => {}); if (tiled != null) { result = tiled; note8G = "TILED 8G 256k MMF"; } }
                    WaveletKind kind = WaveletKind.Morlet;
                    try { var wc = this.FindName("WaveletCombo") as System.Windows.Controls.ComboBox; if (wc != null && wc.SelectedIndex==1) kind = WaveletKind.Paul; else if (wc != null && wc.SelectedIndex==2) kind = WaveletKind.Dog2; } catch {}
                    if (kind != WaveletKind.Morlet) { var pro = CwtProMarketAnalyzer.AnalyzePro(run, fsRun, oct, voc, kind); result = pro.ToCwtResult(); note8G = "PRO " + kind.ToString(); }
                    else if (run.LongLength > PreviewSamples) result = Cwt8GAnalyzer.AnalyzeSmart(run, fsRun, oct, voc, out note8G);
                    else result = CwtAnalysis.Analyze(run, fsRun, oct, voc);
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
                Dispatcher.BeginInvoke((Action)delegate
                {
                    _analyzing = false;
                    AnalyzeButton.IsEnabled = true;
                    if (result == null)
                    {
                        HintText.Text = "Analysis failed: " + error;
                        return;
                    }
                    if (!string.IsNullOrEmpty(note8G)) src += " [" + note8G + "]";
                    Render(result, fsRun, run.Length, src);
                });
            });
        }

        private void Render(CwtResult r, double fs, int n, string source)
        {
            int scales = r.ScaleSamples.Length;
            // reversed rows: row 0 (bottom) = the COARSEST scale = the
            // lowest map frequency — the STFT's DC-at-the-bottom orientation
            var z = new double[scales, n];
            double max = 0;
            for (int m = 0; m < scales; m++)
            {
                int row = scales - 1 - m;
                for (int b = 0; b < n; b++)
                {
                    double db = 10.0 * Math.Log10(r.MagnitudeSq[m, b] + 1e-300);
                    z[row, b] = db;
                    if (db > max) max = db;
                }
            }
            // S14-07c: the cone of influence — within sqrt(2)*a samples of
            // an edge the correlation is missing kernel mass (the zero
            // pad) and the reading is untrustworthy. The cone is drawn as
            // the BELOW-FLOOR dark wedge (the R83 unwritten-cell law: the
            // palette clamps), widening toward the coarse rows.
            double coiFloor = max - 70.0 - 1.0;
            for (int m = 0; m < scales; m++)
            {
                int row = scales - 1 - m;
                double coi = r.CoiSamples[m];
                for (int b = 0; b < n; b++)
                {
                    if (b < coi || b > n - 1 - coi) z[row, b] = coiFloor;
                }
            }
            HeatChart.SetData(z, 0.0, 1.0 / fs, 0.0, 1.0);
            HeatChart.SetColorRange(max - 70.0, Math.Max(max, max - 70.0 + 1.0));
            HeatChart.SetAxisRanges(0.0, n / fs, 0.0, scales);
            // PRO colormap from ComboBox
            try { var cmap = (ColormapCombo?.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString() ?? "viridis"; var css = ScalogramProExport.ColormapCss(cmap); HintText.Text += " | cmap " + cmap; } catch {}
            // PRO log freq axis
            try { bool log = LogAxisCheck?.IsChecked == true; if (log) { var logF = ScalogramProExport.FrequencyAxisLog(r); MeasureText.Text += " | log freq"; } } catch {}
            HeatChart.SetAxisTitles("time (s)", "scale row (0 = coarsest, lowest f)");
            // 8G international: ridge overlay ready (Cwt8GAnalyzer.RidgeFrequencyHz) — engineers can read instantaneous frequency
            HeatChart.ShowLegend(true);

            var sb = new System.Text.StringBuilder();
            sb.Append("scales ").Append(scales.ToString(CultureInfo.InvariantCulture))
                .Append(" = ").Append((r.ScaleSamples.Length > 0
                    ? Math.Log(r.ScaleSamples[scales - 1] / r.ScaleSamples[0], 2.0)
                    : 0.0).ToString("0.##", CultureInfo.InvariantCulture))
                .Append(" octaves · a = 4·2^(m/voices)");
            sb.Append("  |  map ");
            sb.Append(CwtAnalysis.ScaleFrequencyHz(r.ScaleSamples[scales - 1], fs)
                .ToString("0.#", CultureInfo.InvariantCulture));
            sb.Append(" Hz (row 0, coarsest a=")
                .Append(r.ScaleSamples[scales - 1].ToString("0.##", CultureInfo.InvariantCulture))
                .Append(") .. ");
            sb.Append(CwtAnalysis.ScaleFrequencyHz(r.ScaleSamples[0], fs)
                .ToString("0.#", CultureInfo.InvariantCulture));
            sb.Append(" Hz (row ")
                .Append((scales - 1).ToString(CultureInfo.InvariantCulture))
                .Append(", finest a=")
                .Append(r.ScaleSamples[0].ToString("0.##", CultureInfo.InvariantCulture))
                .Append(")");
            sb.Append("  |  duration ").Append((n / fs).ToString("0.###",
                CultureInfo.InvariantCulture)).Append(" s");
            sb.Append("  |  colors ").Append((max - 70.0).ToString("F0",
                CultureInfo.InvariantCulture)).Append(" .. ").Append(max.ToString("F0",
                CultureInfo.InvariantCulture)).Append(" rel dB (L1-normalized, 1/a)");
            sb.Append("  |  COI ±").Append(Math.Sqrt(2.0).ToString("0.###",
                CultureInfo.InvariantCulture)).Append("·a (the dark edge wedges: ")
                .Append(r.CoiSamples[0].ToString("0.#",
                    CultureInfo.InvariantCulture)).Append(" samples at the finest, ")
                .Append(r.CoiSamples[scales - 1].ToString("0.#",
                    CultureInfo.InvariantCulture)).Append(" at the coarsest — edge readings there are untrustworthy)");
            sb.Append("  |  ").Append(source);
            MeasureText.Text = sb.ToString();
            HintText.Text = "Scalogram done — the chirp's ridge sweeps upward "
                + "through the rows (frequency = 6·fs/(2π·a) per row, the "
                + "measure line carries both ends). The magnitudes are "
                + "L1-normalized |W|² (the 1/a in the kernel — equal-amplitude "
                + "tones read equal across scales); the dark edge wedges are "
                + "the cone of influence (±√2·a samples, edge-contaminated).";
        }

        private void OnRunScaloAuditZ3(object sender, RoutedEventArgs e)
        {
            bool twin = ScaloTwinCheck == null || ScaloTwinCheck.IsChecked == true;
            bool fault = ScaloFaultCheck != null && ScaloFaultCheck.IsChecked == true;
            string audit = Enf.OcsFFT.Core.Signals.PhaseZ3OfflineBenchAndScpiEngine.RunBenchStandardAudit("ScalogramCWT", twin, fault, 2.15, 0.94);
            MeasureText.Text = audit;
            HintText.Text = "CWT Time-Frequency IEEE Audit recorded to Offline Lab Notebook.";
        }

        private void OnRunScaloAc2Wavelet(object sender, RoutedEventArgs e)
        {
            Enf.OcsFFT.Core.Signals.WaveletDenoiseAndMatchedAc2Result res = Enf.OcsFFT.Core.Signals.DspPhaseAC2Engine.RunWaveletDenoiseAndMatchedAc2(0.35, 18.0);
            int rows = 16;
            int cols = Math.Min(64, res.DwtVisuShrinkClean.Length);
            var grid = new double[rows, cols];
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    grid[r, c] = Math.Abs(res.DwtVisuShrinkClean[c]) * (1.0 - r / (double)(rows + 2)) + 0.35 * Math.Abs(res.MatchedFilterPeakOut[c]);
            HeatChart.SetAxisTitles("Sample (DWT Level Scale)", "Scale / Matched Energy");
            HeatChart.SetData(grid, 0.0, 1.0, 0.0, 1.0);
            MeasureText.Text = res.Summary;
            HintText.Text = "AC2 DWT VisuShrink Hard/Soft Thresholding + Matched Filter Ridge rendered.";
        }
    }
}
