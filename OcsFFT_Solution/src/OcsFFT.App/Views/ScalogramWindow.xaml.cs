// R196 (B4): the Morlet scalogram window — the UI face of Core's
// CwtAnalysis (mirror-verified). The demo is a 500 Hz -> 8 kHz linear
// chirp over 16384 samples at 48 kS/s (0.341 s) — INSIDE the map's
// span (the 6-octave/4-voice scale set maps 213 Hz .. 11.5 kHz at
// 48 kS/s). Loaded captures analyze their first 32768 samples (the
// direct correlation is O(N*K), one-shot). The display is honest
// about its axes: the y rows are log-spaced in frequency, so the axis
// shows the ROW INDEX (row 0 at the bottom = the coarsest scale = the
// lowest map frequency) and the measure line carries the map.

using System;
using System.Globalization;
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

        private double[] _demoSamples;
        private CaptureData _loadedCapture;
        private string _loadedFileName;

        public ScalogramWindow()
        {
            InitializeComponent();

            // R199 (wave 2): SI ticks (the row axis stays plain - rows)
            HeatChart.SetAxisTicks(AxisTickStyle.Si, AxisTickStyle.Plain);

            HintText.Text = "build " + BuildInfo.Tag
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
            if (_loadedCapture != null && _loadedCapture.Samples != null
                && _loadedCapture.Samples.Length > 0)
            {
                fs = _loadedCapture.SampleRateHz;
                samples = _loadedCapture.Samples;
                source = _loadedFileName ?? "capture";
                if (samples.Length > MaxSamples)
                {
                    var cut = new double[MaxSamples];
                    Array.Copy(samples, cut, MaxSamples);
                    samples = cut;
                    source += " (first " + MaxSamples.ToString("N0",
                        CultureInfo.InvariantCulture) + " samples)";
                }
            }
            else if (_demoSamples != null && _demoSamples.Length > 0)
            {
                fs = DemoFs;
                samples = _demoSamples;
                source = "demo chirp 500 Hz -> 8 kHz";
            }
            else
            {
                HintText.Text = "Pick a source first: Demo chirp or Open .enfcap…";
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
            CwtResult result;
            try
            {
                result = CwtAnalysis.Analyze(samples, fs, octaves, voices);
            }
            catch (Exception ex)
            {
                HintText.Text = "Analysis failed: " + ex.Message;
                return;
            }
            Render(result, fs, samples.Length, source);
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
            HeatChart.SetData(z, 0.0, 1.0 / fs, 0.0, 1.0);
            HeatChart.SetColorRange(max - 70.0, Math.Max(max, max - 70.0 + 1.0));
            HeatChart.SetAxisRanges(0.0, n / fs, 0.0, scales);
            HeatChart.SetAxisTitles("time (s)", "scale row (0 = coarsest, lowest f)");
            HeatChart.ShowLegend(true);

            var sb = new System.Text.StringBuilder();
            sb.Append("scales ").Append(scales.ToString(CultureInfo.InvariantCulture))
                .Append(" = ").Append(((int)(r.ScaleSamples.Length > 0
                    ? Math.Log(r.ScaleSamples[scales - 1] / r.ScaleSamples[0], 2.0)
                    : 0)).ToString(CultureInfo.InvariantCulture))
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
                CultureInfo.InvariantCulture)).Append(" rel dB");
            sb.Append("  |  ").Append(source);
            MeasureText.Text = sb.ToString();
            HintText.Text = "Scalogram done — the chirp's ridge sweeps upward "
                + "through the rows (frequency = 6·fs/(2π·a) per row, the "
                + "measure line carries both ends). The magnitudes are "
                + "UN-normalized |W|² in relative dB — the view half; the "
                + "ridge positions are what the view is for.";
        }
    }
}
