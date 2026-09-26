// =====================================================================
// ENF OcsFFT — App / Views / ArbWaveEditorWindow.xaml.cs
// ---------------------------------------------------------------------------
// Phase 3 stage 3.7: the arbitrary-waveform editor — three real paths to
// one sample table (anchor points + interpolation / safe math expression /
// WAV + CSV import), previewed on the honest line chart and sent to the
// Signal Lab as an arbitrary recipe. Numeric-entry convention (chart
// dragging is a later façade extension), errors to HintText, per the
// established UI rules.
// =====================================================================

using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public partial class ArbWaveEditorWindow : Window
    {
        private readonly PerformanceProfile _profile;
        private double[] _table;
        private double _tableFs;

        public ArbWaveEditorWindow(PerformanceProfile profile)
        {
            InitializeComponent();

            // R199 (wave 2): titled axes + SI ticks; the arb is normalized
            PreviewChart.SetAxisStyle("Time (s)", "Amplitude",
                AxisTickStyle.Si, AxisTickStyle.Plain);
            PreviewChart.AutoStickyZoom = true;
            PreviewZoomBar.Target = PreviewChart;

            _profile = profile ?? PerformanceProfile.For(PerformanceTier.Balanced, HardwareCapabilities.Detect());
            // R76: the stage-7.0 zoom + fit toolbar on the preview chart.
            PreviewZoomBar.Target = PreviewChart;
        }

        // ==================================================================
        // Table sources
        // ==================================================================
        private PointInterpolation SelectedInterpolation()
        {
            switch (InterpolationCombo.SelectedIndex)
            {
                case 1: return PointInterpolation.Step;
                case 2: return PointInterpolation.Smooth;
                default: return PointInterpolation.Linear;
            }
        }

        private bool TryGetSettings(out double fs, out int length)
        {
            fs = 0;
            length = 0;
            if (!TryParseDouble(SampleRateBox.Text, out fs) || fs <= 0)
            {
                HintText.Text = "Sample rate must be a positive number.";
                return false;
            }
            if (!TryParseInt(LengthBox.Text, out length) || length <= 0 || length > 16 * 1024 * 1024)
            {
                HintText.Text = "Length must be 1..16777216 samples.";
                return false;
            }
            return true;
        }

        private void OnBuildFromPoints(object sender, RoutedEventArgs e)
        {
            double fs;
            int length;
            if (!TryGetSettings(out fs, out length)) return;

            try
            {
                _table = PointWave.Build(PointWave.Parse(PointsBox.Text), SelectedInterpolation(), length);
                _tableFs = fs;
                Render("points (" + SelectedInterpolation() + ")");
            }
            catch (Exception ex)
            {
                HintText.Text = "Points: " + ex.Message;
            }
        }

        private void OnGenerate(object sender, RoutedEventArgs e)
        {
            double fs;
            int length;
            if (!TryGetSettings(out fs, out length)) return;

            string expression = ExpressionBox.Text;
            double result;
            string error;
            if (!ExpressionEvaluator.TryEvaluate(expression, 0, 0, fs, out result, out error))
            {
                HintText.Text = "Expression: " + error;
                return;
            }

            try
            {
                _table = ExpressionEvaluator.Sample(expression, fs, length);
                _tableFs = fs;
                Render("expression");
            }
            catch (Exception ex)
            {
                HintText.Text = "Expression: " + ex.Message;
            }
        }

        private void OnImportWav(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "WAV files (*.wav)|*.wav|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                WaveFile wave = WaveImport.FromWav(File.ReadAllBytes(dialog.FileName));
                _table = wave.Samples;
                _tableFs = wave.SampleRateHz;
                SampleRateBox.Text = wave.SampleRateHz.ToString("0.###", CultureInfo.InvariantCulture);
                LengthBox.Text = wave.Samples.Length.ToString(CultureInfo.InvariantCulture);
                Render("WAV import (" + wave.BitsPerSample + "-bit "
                    + (wave.IsFloat ? "float" : "PCM") + ", " + wave.Channels
                    + (wave.Channels == 1 ? " channel" : " channels — first taken") + ")");
            }
            catch (Exception ex)
            {
                HintText.Text = "WAV import: " + ex.Message;
            }
        }

        private void OnImportCsv(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "CSV files (*.csv)|*.csv|Text files (*.txt)|*.txt|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                double fs;
                int length;
                if (!TryGetSettings(out fs, out length))
                {
                    return;   // fs needed for the preview time axis
                }
                _table = WaveImport.FromCsv(File.ReadAllText(dialog.FileName));
                if (_table.Length == 0)
                {
                    HintText.Text = "CSV import: no samples found in the file.";
                    return;
                }
                _tableFs = fs;
                LengthBox.Text = _table.Length.ToString(CultureInfo.InvariantCulture);
                Render("CSV import");
            }
            catch (Exception ex)
            {
                HintText.Text = "CSV import: " + ex.Message;
            }
        }

        private void OnExportCsv(object sender, RoutedEventArgs e)
        {
            if (_table == null || _table.Length == 0)
            {
                HintText.Text = "Build a table first — export needs samples.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "CSV sample table (*.csv)|*.csv",
                FileName = "arbitrary-wave"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                File.WriteAllText(dialog.FileName, WaveImport.ToCsv(_table), System.Text.Encoding.UTF8);
                HintText.Text = "Exported " + _table.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples to " + dialog.FileName;
            }
            catch (Exception ex)
            {
                HintText.Text = "Export failed: " + ex.Message;
            }
        }

        // ==================================================================
        // Preview + hand-off
        // ==================================================================
        private void Render(string source)
        {
            PreviewChart.SetLineData(0, _table, _tableFs, _profile.ScopeMaxPointsPerRender);

            double min = double.PositiveInfinity, max = double.NegativeInfinity, sumSquares = 0;
            for (int i = 0; i < _table.Length; i++)
            {
                double v = _table[i];
                if (v < min) min = v;
                if (v > max) max = v;
                sumSquares += v * v;
            }
            double rms = Math.Sqrt(sumSquares / _table.Length);

            MeasureText.Text = "source: " + source
                + "   ·   samples " + _table.Length.ToString("N0", CultureInfo.InvariantCulture)
                + "   ·   fs " + _tableFs.ToString("0.###", CultureInfo.InvariantCulture) + " Hz"
                + "   ·   duration " + (_table.Length / _tableFs).ToString("0.####", CultureInfo.InvariantCulture) + " s"
                + "   ·   min " + min.ToString("0.####", CultureInfo.InvariantCulture)
                + "   ·   max " + max.ToString("0.####", CultureInfo.InvariantCulture)
                + "   ·   RMS " + rms.ToString("0.####", CultureInfo.InvariantCulture);
            SendButton.IsEnabled = true;
            ExportButton.IsEnabled = true;
            HintText.Text = "Table ready — Send to Signal Lab turns it into an arbitrary recipe.";
        }

        private void OnSendToSignalLab(object sender, RoutedEventArgs e)
        {
            if (_table == null || _table.Length == 0)
            {
                HintText.Text = "Build a table first.";
                return;
            }
            try
            {
                var lab = new SignalLabWindow(_profile) { Owner = this };
                lab.LoadArbitraryTable(_table, _tableFs);
                lab.Show();
                HintText.Text = "Sent " + _table.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples to the Signal Lab (arbitrary recipe).";
            }
            catch (Exception ex)
            {
                HintText.Text = "Signal Lab hand-off failed: " + ex.Message;
            }
        }

        // ==================================================================
        // Invariant numeric parsing (UI convention)
        // ==================================================================
        private static bool TryParseDouble(string text, out double value)
        {
            return double.TryParse((text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value);
        }

        private static bool TryParseInt(string text, out int value)
        {
            return int.TryParse((text ?? "").Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value);
        }
    }
}
