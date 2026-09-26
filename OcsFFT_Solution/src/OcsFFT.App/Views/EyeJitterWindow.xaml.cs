// R183 (S8): the Eye & Jitter analyzer window — the UI face of Core's
// JitterAnalysis (mirror-verified). The eye renders as a persistence
// heatmap over one unit interval (time = UI phase, voltage = the y
// axis); the stats line reports the eye height/width and the TIE
// jitter. The demo source is the deterministic PRBS with injected
// jitter and slew — the whole flow is explorable with no hardware.

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public partial class EyeJitterWindow : Window
    {
        private double[] _samples;
        private double _fs;

        public EyeJitterWindow()
        {
            InitializeComponent();

            // R199 (wave 2): SI ticks on both axes
            EyeChart.SetAxisTicks(AxisTickStyle.Si, AxisTickStyle.Si);

            HintText.Text = "build " + BuildInfo.Tag
                + " — the demo PRBS (jitter + slew) is ready: press Build, or open a captured "
                + "waveform and set its bit rate. The eye shows one unit interval; TIE is measured "
                + "against the nominal bit rate.";
            SourceCombo.SelectionChanged += delegate { UpdateSourceDeck(); };
        }

        private void UpdateSourceDeck()
        {
            bool file = SourceCombo.SelectedIndex == 1;
            LoadButton.Visibility = file ? Visibility.Visible : Visibility.Collapsed;
            JitterBox.IsEnabled = !file;
            SlewBox.IsEnabled = !file;
        }

        private void OnOpenCapture(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open a captured waveform",
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                UnifiedCapture capture = CaptureFile.LoadUnified(dialog.FileName);
                if (capture.Analog.Count == 0)
                {
                    HintText.Text = "That capture has no analog channel — the eye analyzer needs a waveform.";
                    return;
                }
                AnalogChannel channel = capture.Analog[0];
                if (channel.Samples == null || channel.Samples.Length < 16)
                {
                    HintText.Text = "That capture is too short for an eye analysis.";
                    return;
                }
                _samples = channel.Samples;
                _fs = channel.SampleRateHz;
                HintText.Text = "Loaded " + System.IO.Path.GetFileName(dialog.FileName)
                    + " — " + channel.Name + ", "
                    + _samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples @ " + _fs.ToString("0.###", CultureInfo.InvariantCulture)
                    + " Hz. Set the bit rate, then Build.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Cannot open the capture",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnBuild(object sender, RoutedEventArgs e)
        {
            // ---- parse -------------------------------------------------
            string error = null;
            double bitRate = Parse(BitRateBox.Text, 1e6, ref error, "bit rate");
            double threshold = Parse(ThresholdBox.Text, 0, ref error, "threshold");
            if (error != null)
            {
                HintText.Text = error;
                return;
            }
            if (bitRate <= 0)
            {
                HintText.Text = "Bit rate must be > 0.";
                return;
            }

            // ---- the source --------------------------------------------
            bool demo = SourceCombo.SelectedIndex != 1;
            if (demo)
            {
                double fs = 20e6;
                double jitterPct = Parse(JitterBox.Text, 2, ref error, "jitter");
                double slewPct = Parse(SlewBox.Text, 4, ref error, "slew");
                if (error != null)
                {
                    HintText.Text = error;
                    return;
                }
                if (jitterPct < 0 || slewPct < 0 || slewPct >= 100)
                {
                    HintText.Text = "Jitter must be >= 0 and slew in [0, 100) %UI.";
                    return;
                }
                try
                {
                    // 20,000 bits: a dense, honest eye at 20 samples/UI
                    _samples = JitterDemo.Generate(fs, bitRate, 20000, 77,
                        jitterPct / 100.0 / bitRate, slewPct / 100.0);
                    _fs = fs;
                }
                catch (Exception ex)
                {
                    HintText.Text = ex.Message;
                    return;
                }
            }
            if (_samples == null || _samples.Length < 16)
            {
                HintText.Text = "No waveform yet — pick the demo source or open a capture first.";
                return;
            }

            // ---- the eye + the TIE --------------------------------------
            double ui = 1.0 / bitRate;
            double vMax = double.MinValue, vMin = double.MaxValue;
            for (int i = 0; i < _samples.Length; i++)
            {
                if (_samples[i] < vMin) vMin = _samples[i];
                if (_samples[i] > vMax) vMax = _samples[i];
            }
            double pad = 0.1 * (vMax - vMin) + 0.01;
            vMin -= pad;
            vMax += pad;
            try
            {
                const int timeBins = 200, voltBins = 160;
                EyeResult eye = EyeDiagram.Build(_samples, _fs, bitRate, 0,
                    threshold, timeBins, voltBins, vMin, vMax);
                var z = new double[voltBins, timeBins];
                long maxHits = 1;
                for (int r = 0; r < voltBins; r++)
                {
                    for (int c = 0; c < timeBins; c++)
                    {
                        z[r, c] = eye.Histogram[r, c];
                        if (eye.Histogram[r, c] > maxHits) maxHits = eye.Histogram[r, c];
                    }
                }
                EyeChart.SetData(z, 0, ui / timeBins, vMin, (vMax - vMin) / voltBins);
                EyeChart.SetAxisTitles("UI phase (s)", "voltage (V)");
                EyeChart.SetColorRange(0, maxHits);
                EyeChart.ShowLegend(false);

                TieReport tie = TieAnalysis.Analyze(_samples, _fs, bitRate, threshold);
                string source = demo ? "demo PRBS (jitter " + JitterBox.Text + "%UI, slew "
                    + SlewBox.Text + "%UI)" : "the loaded capture";
                StatsText.Text =
                    "eye height  " + eye.EyeHeightV.ToString("0.000", CultureInfo.InvariantCulture) + " V"
                    + "      eye width  " + (eye.EyeWidthSeconds / ui).ToString("0.0", CultureInfo.InvariantCulture) + " % UI"
                    + " (" + (eye.EyeWidthSeconds * 1e9).ToString("0.0", CultureInfo.InvariantCulture) + " ns)"
                    + "\r\nTIE edges   " + tie.EdgeCount.ToString("N0", CultureInfo.InvariantCulture)
                    + "      TIE rms  " + (tie.RmsSeconds * 1e9).ToString("0.000", CultureInfo.InvariantCulture) + " ns"
                    + " (" + (tie.RmsSeconds / ui * 100).ToString("0.00", CultureInfo.InvariantCulture) + " %UI)"
                    + "      p-p  " + (tie.PeakToPeakSeconds * 1e9).ToString("0.0", CultureInfo.InvariantCulture) + " ns"
                    + "\r\nplaced " + eye.Placed.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples (" + source + "), dropped " + eye.Dropped.ToString("N0", CultureInfo.InvariantCulture);
                // R195 (the scan's B1): the spectral RJ/PJ split rides the
                // TIE the window already computed. DDJ (the data-dependent
                // part) needs pattern context - it rides unseparated inside
                // both numbers, stated here, never invented away.
                if (tie.TieSeconds != null && tie.TieSeconds.Length >= 16)
                {
                    try
                    {
                        double edgeRate = tie.EdgeCount
                            / (_samples.Length / (double)_fs);
                        JitterSplit split = JitterDecomposition.Analyze(
                            tie.TieSeconds, edgeRate);
                        StatsText.Text +=
                            "\r\njitter split   RJ " + (split.RjSeconds * 1e9).ToString("0.000", CultureInfo.InvariantCulture) + " ns"
                            + "      PJ " + (split.PjRmsSeconds * 1e9).ToString("0.000", CultureInfo.InvariantCulture) + " ns @ "
                            + FormatHz(split.PjFrequencyHz)
                            + "      TJ rms " + (split.TjRmsSeconds * 1e9).ToString("0.000", CultureInfo.InvariantCulture) + " ns"
                            + "  (the spectral split; DDJ rides unseparated - needs pattern context)";
                    }
                    catch (ArgumentException)
                    {
                        // the honest absence - the stats above still stand
                    }
                }
                HintText.Text = "Eye built — " + (eye.EyeWidthSeconds / ui).ToString("0.0", CultureInfo.InvariantCulture)
                    + "% UI open. TIE is measured against the nominal bit rate (the clock fit absorbs any constant offset).";
            }
            catch (Exception ex)
            {
                HintText.Text = ex.Message;
            }
        }

        private static string FormatHz(double hz)
        {
            if (hz >= 1e6)
            {
                return (hz / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " MHz";
            }
            if (hz >= 1e3)
            {
                return (hz / 1e3).ToString("0.##", CultureInfo.InvariantCulture) + " kHz";
            }
            return hz.ToString("0.##", CultureInfo.InvariantCulture) + " Hz";
        }

        private static double Parse(string text, double fallback, ref string error, string field)
        {
            if (error != null) return fallback;
            double value;
            if (double.TryParse((text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value))
            {
                return value;
            }
            error = field + ": not a number.";
            return fallback;
        }
    }
}
