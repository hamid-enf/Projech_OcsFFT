// =====================================================================
// ENF OcsFFT — App / Views / FftAnalyzerWindow.xaml.cs
// ---------------------------------------------------------------------------
// Phase 5 flagship instrument, stage 5.1: block spectrum analysis over
// the FFTA-aligned host engine (Core/Fft: FftEngine + WindowFunctions +
// SpectrumAnalyzer). Sources: a declared demo signal (1 kHz + 2% 2nd +
// 5% 3rd harmonic + noise, fs = 48 kS/s) or a .enfcap capture. The
// spectrum EDITOR (bin editing, masks, IFFT round-trip) and STFT arrive
// in stages 5.2/5.3 — this view is the honest measurement foundation
// they build on.
//
// The chart is the SimpleLineChart façade — this file never touches
// SciChart. The X axis is the frequency axis (bins are uniformly spaced
// at fs/N, so the façade's uniform-time API maps directly: pass the
// inverse bin width as the "sample rate").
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
    public partial class FftAnalyzerWindow : Window
    {
        private readonly PerformanceProfile _profile;

        private CaptureData _loadedCapture;
        private string _loadedFileName;
        private double[] _demoSamples;
        private double _demoRate;

        public FftAnalyzerWindow(PerformanceProfile profile)
        {
            InitializeComponent();
            _profile = profile ?? PerformanceProfile.For(PerformanceTier.Balanced,
                HardwareCapabilities.Detect());
        }

        // ==================================================================
        // Sources
        // ==================================================================
        private void OnDemo(object sender, RoutedEventArgs e)
        {
            _loadedCapture = null;
            _loadedFileName = null;

            int n = SelectedBlock();
            double fs = 48000;
            var generator = new SignalGenerator(
                fs,
                new[]
                {
                    new Tone(1000, 1.0, 0),
                    new Tone(2000, 0.02, 0),
                    new Tone(3000, 0.05, 0)
                },
                noiseRms: 0.001,
                dcOffset: 0,
                seed: 0x454E46); // "ENF"
            _demoSamples = generator.Generate(n);
            _demoRate = fs;

            HintText.Text = "Demo source (declared): 1 kHz A=1.0 + 2 kHz A=0.02 + 3 kHz A=0.05 + noise RMS 0.001, fs = 48 kS/s, N = "
                + n.ToString("N0", CultureInfo.InvariantCulture) + ".";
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
                samples = SelectBlock(_loadedCapture.Samples);
            }
            else if (_demoSamples != null && _demoSamples.Length > 0)
            {
                fs = _demoRate;
                samples = SelectBlock(_demoSamples);
            }
            else
            {
                HintText.Text = "Pick a source first: Demo signal or Open .enfcap…";
                return;
            }

            SpectrumResult result;
            try
            {
                result = SpectrumAnalyzer.Analyze(samples, fs, SelectedWindow(), 8);
            }
            catch (Exception ex)
            {
                HintText.Text = "Analysis failed: " + ex.Message;
                return;
            }

            Display(result, samples.Length, fs);
        }

        private double[] SelectBlock(double[] available)
        {
            int wanted = SelectedBlock();
            if (FftEngine.IsPowerOfTwo(available.Length) && available.Length <= wanted)
            {
                // Whole capture is already a valid block.
                return available;
            }
            int n = wanted;
            while (n > available.Length)
            {
                n /= 2;
            }
            var block = new double[n];
            Array.Copy(available, block, n);
            return block;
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

        private int SelectedBlock()
        {
            switch (BlockCombo.SelectedIndex)
            {
                case 0: return 4096;
                case 1: return 16384;
                case 3: return 262144;
                default: return 65536;
            }
        }

        private void Display(SpectrumResult r, int blockLength, double fs)
        {
            // Frequency axis via the façade's uniform-spacing API: the
            // "sample rate" of the bin sequence is the inverse bin width.
            SpectrumChart.SetAxisAutoRange(false, true);
            SpectrumChart.SetXRange(0, fs / 2);
            SpectrumChart.SetLineData(0, r.Db, r.Length / fs, _profile.ScopeMaxPointsPerRender);

            var sb = new StringBuilder();
            sb.Append("block ").Append(r.Length.ToString("N0", CultureInfo.InvariantCulture));
            sb.Append("  |  window ").Append(r.Window);
            sb.Append("  |  bin ").Append(r.BinWidthHz.ToString("F3", CultureInfo.InvariantCulture)).Append(" Hz");
            sb.Append("  |  f0 ").Append(r.FundamentalHz.ToString("F2", CultureInfo.InvariantCulture)).Append(" Hz");
            sb.Append("  |  A1 ").Append(r.FundamentalAmplitude.ToString("F4", CultureInfo.InvariantCulture));
            sb.Append(" (").Append(ToDb(r.FundamentalAmplitude)).Append(" dB)");
            sb.Append("  |  THD ").Append(r.ThdPercent.ToString("F3", CultureInfo.InvariantCulture)).Append(" %");
            sb.AppendLine();
            sb.Append("harmonics:");
            for (int h = 0; h < r.HarmonicAmplitudes.Length; h++)
            {
                double amp = r.HarmonicAmplitudes[h];
                if (amp == 0) continue;
                double freq = r.FundamentalHz * (h + 2);
                sb.Append("  H").Append((h + 2).ToString(CultureInfo.InvariantCulture))
                  .Append(" ").Append(freq.ToString("F1", CultureInfo.InvariantCulture))
                  .Append(" Hz A=").Append(amp.ToString("F4", CultureInfo.InvariantCulture))
                  .Append(" (").Append(ToDb(amp)).Append(" dB)");
            }
            sb.AppendLine();
            sb.Append("noise floor ").Append(r.NoiseFloorDb.ToString("F1", CultureInfo.InvariantCulture)).Append(" dB");
            sb.Append("  |  DC ").Append(r.DcOffset.ToString("F4", CultureInfo.InvariantCulture));
            sb.Append("  |  RMS ").Append(r.TotalRms.ToString("F4", CultureInfo.InvariantCulture));
            MeasureText.Text = sb.ToString();

            if (blockLength != r.Length)
            {
                HintText.Text = "Capture shorter than the selected block — analyzed the first "
                    + r.Length.ToString("N0", CultureInfo.InvariantCulture) + " samples (largest fitting power of two).";
            }
        }

        private static string ToDb(double amplitude)
        {
            if (amplitude <= 0) return "-inf";
            return (20.0 * Math.Log10(amplitude)).ToString("F1", CultureInfo.InvariantCulture);
        }

        private static string FormatRate(double value)
        {
            if (value >= 1e6) return (value / 1e6).ToString("F2", CultureInfo.InvariantCulture) + " M";
            if (value >= 1e3) return (value / 1e3).ToString("F1", CultureInfo.InvariantCulture) + " k";
            return value.ToString("F0", CultureInfo.InvariantCulture) + " ";
        }
    }
}
