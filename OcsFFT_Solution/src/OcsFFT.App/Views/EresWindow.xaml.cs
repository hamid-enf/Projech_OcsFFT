// =====================================================================
// ENF OcsFFT — App / Views / EresWindow.xaml.cs
// Offline single-channel capture prefix only; never a live acquisition mode.
// =====================================================================
using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Enf.OcsFFT.Charting.Views;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    public partial class EresWindow : Window
    {
        private const int PlotBuckets = 16384;
        private readonly WelchPsdCaptureSnapshot _source;
        private readonly int[] _factors = { 2, 4, 8, 16, 32, 64 };
        private CancellationTokenSource _cancel;
        private EresResult _result;
        private bool _closed;
        private bool _saving;

        public EresWindow(WelchPsdCaptureSnapshot source)
        {
            if (source == null) throw new ArgumentNullException("source");
            _source = source;
            InitializeComponent();
            SourceText.Text = "File snapshot: " + source.SourceName + " · "
                + source.Samples.Length.ToString("N0", CultureInfo.InvariantCulture) + " of "
                + source.OriginalSamples.ToString("N0", CultureInfo.InvariantCulture) + " retained samples · "
                + source.SampleRateHz.ToString("R", CultureInfo.InvariantCulture) + " S/s · "
                + source.ProvenanceNote + " · "
                + source.Boundaries.Length.ToString(CultureInfo.InvariantCulture) + " known interior seam(s) in this prefix"
                + (source.Interrupted ? " · INTERRUPTED: stored prefix only" : "");
            for (int i = 0; i < _factors.Length; i++)
                FactorCombo.Items.Add("K=" + _factors[i].ToString(CultureInfo.InvariantCulture)
                    + " · +" + ((i + 1) * 0.5).ToString("0.0", CultureInfo.InvariantCulture) + " ideal bits");
            FactorCombo.SelectedIndex = 1;
            EresChart.SetAxisStyle("Retained input-sample index", "Block mean (input units)",
                AxisTickStyle.Plain, AxisTickStyle.Plain);
            EresChart.IsOverviewVisible = false;
            EresChart.AutoStickyZoom = true;
            EresChart.SetAxisAutoRange(true, true);
            EresZoomBar.Target = EresChart;
            FactorCombo.SelectionChanged += delegate
            {
                if (_cancel != null) _cancel.Cancel();
                InvalidateResult();
            };
            Closed += delegate
            {
                _closed = true;
                if (_cancel != null) _cancel.Cancel();
            };
            HintText.Text = "Offline preview only. Ideal bits assume independent, equal-variance noise; they are not measured ENOB. "
                + "A boxcar has passband droop and does not guarantee alias rejection.";
        }

        private void InvalidateResult()
        {
            _result = null;
            SaveButton.IsEnabled = false;
            RunPanel.IsEnabled = false;
            RunText.Text = "";
            EresChart.ClearLine(0);
            StatsText.Text = "Settings changed — compute a new result.";
        }

        private async void OnCompute(object sender, RoutedEventArgs e)
        {
            if (_cancel != null || _closed) return;
            int selected = FactorCombo.SelectedIndex;
            if (selected < 0 || selected >= _factors.Length)
            {
                HintText.Text = "Choose a block length.";
                return;
            }
            int factor = _factors[selected];
            InvalidateResult();
            FactorCombo.IsEnabled = false;
            ComputeButton.IsEnabled = false;
            CancelButton.IsEnabled = true;
            HintText.Text = "Computing block means on the frozen file snapshot…";
            var cancellation = new CancellationTokenSource();
            _cancel = cancellation;
            try
            {
                EresResult result = await Task.Run(delegate
                {
                    return EresFilter.Apply(_source.Samples, _source.SampleRateHz, factor,
                        _source.Boundaries, cancellation.Token);
                });
                if (_closed) return;
                cancellation.Token.ThrowIfCancellationRequested();
                _result = result;
                double gainDb = 20.0 * Math.Log10(result.OutputNyquistMagnitude);
                StatsText.Text = "K=" + factor.ToString(CultureInfo.InvariantCulture)
                    + "  fs in=" + result.InputSampleRateHz.ToString("G6", CultureInfo.InvariantCulture) + " S/s"
                    + "  fs out=" + result.OutputSampleRateHz.ToString("G6", CultureInfo.InvariantCulture) + " S/s"
                    + "  centre/delay=" + result.GroupDelayInputSamples.ToString("0.0", CultureInfo.InvariantCulture) + " input samples"
                    + "  ideal σ ratio=" + result.IdealNoiseStandardDeviationRatio.ToString("G5", CultureInfo.InvariantCulture)
                    + "  ideal +" + result.IdealNoiseBits.ToString("0.0", CultureInfo.InvariantCulture) + " bits (not ENOB)"
                    + "  boxcar gain @ output Nyquist=" + gainDb.ToString("0.00", CultureInfo.InvariantCulture) + " dB"
                    + "  blocks=" + result.Values.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + "  input runs=" + result.InputRuns.ToString(CultureInfo.InvariantCulture)
                    + "  short=" + result.RunsTooShort.ToString(CultureInfo.InvariantCulture)
                    + "  discarded tails=" + result.DiscardedTailSamples.ToString(CultureInfo.InvariantCulture);
                if (result.Values.Length == 0)
                {
                    HintText.Text = "No complete block exists within any reported run. Try a smaller block length or another capture.";
                    return;
                }
                RunBox.Text = "1";
                RunPanel.IsEnabled = true;
                SaveButton.IsEnabled = !_saving;
                ShowRun(0);
                HintText.Text = "Frozen derived file result; not an ADC ENOB measurement. Boxcar droop and aliasing remain. "
                    + "Known seams are split; unreported loss and wall time across gaps are unknown.";
            }
            catch (OperationCanceledException)
            {
                if (!_closed)
                {
                    InvalidateResult();
                    HintText.Text = "ERES calculation cancelled — no partial result was kept.";
                }
            }
            catch (Exception ex)
            {
                if (!_closed)
                {
                    InvalidateResult();
                    HintText.Text = "ERES calculation refused: " + ex.Message;
                }
            }
            finally
            {
                if (ReferenceEquals(_cancel, cancellation)) _cancel = null;
                cancellation.Dispose();
                if (!_closed)
                {
                    FactorCombo.IsEnabled = true;
                    ComputeButton.IsEnabled = true;
                    CancelButton.IsEnabled = false;
                }
            }
        }

        private void OnCancel(object sender, RoutedEventArgs e)
        {
            if (_cancel != null) _cancel.Cancel();
        }

        private void OnShowRun(object sender, RoutedEventArgs e)
        {
            if (_result == null || _result.Runs.Length == 0) return;
            int index;
            if (!int.TryParse((RunBox.Text ?? "").Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out index) || index < 1 || index > _result.Runs.Length)
            {
                HintText.Text = "Output run must be an integer in [1, "
                    + _result.Runs.Length.ToString(CultureInfo.InvariantCulture) + "].";
                return;
            }
            try
            {
                ShowRun(index - 1);
            }
            catch (Exception ex)
            {
                InvalidateResult();
                HintText.Text = "ERES display failed: " + ex.Message + ". Compute a new result.";
            }
        }

        private void ShowRun(int index)
        {
            EresRun run = _result.Runs[index];
            var values = new double[run.OutputCount];
            Array.Copy(_result.Values, run.OutputStart, values, 0, run.OutputCount);
            // SetLineData's x increment is 1/sampleRate. Here x is an
            // INPUT INDEX, so use 1/K and a half-sample block centre. No
            // wall-time spacing is invented across a reported seam.
            double firstCenter = run.InputStart + _result.GroupDelayInputSamples;
            EresChart.SetLineData(0, values, 1.0 / _result.Factor, firstCenter, PlotBuckets);
            EresChart.ZoomExtents();
            RunText.Text = "output " + (index + 1).ToString(CultureInfo.InvariantCulture)
                + "/" + _result.Runs.Length.ToString(CultureInfo.InvariantCulture)
                + " · input run " + run.SourceRun.ToString(CultureInfo.InvariantCulture)
                + "/" + _result.InputRuns.ToString(CultureInfo.InvariantCulture)
                + " · retained [" + run.InputStart.ToString(CultureInfo.InvariantCulture)
                + ", " + run.InputEndExclusive.ToString(CultureInfo.InvariantCulture) + ")"
                + " · " + run.OutputCount.ToString(CultureInfo.InvariantCulture) + " blocks"
                + " · tail " + run.DiscardedTailSamples.ToString(CultureInfo.InvariantCulture)
                + (run.OutputCount == 1 ? " · value " + values[0].ToString("R", CultureInfo.InvariantCulture) : "");
        }

        private async void OnSaveCsv(object sender, RoutedEventArgs e)
        {
            EresResult result = _result;
            if (result == null || result.Values.Length == 0 || _saving || _closed) return;
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save NEW full-resolution ERES blocks (no overwrite)",
                Filter = "CSV table (*.csv)|*.csv",
                DefaultExt = ".csv",
                OverwritePrompt = false,
                FileName = "eres-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            string path = dialog.FileName;
            _saving = true;
            SaveButton.IsEnabled = false;
            HintText.Text = "Saving full-resolution block indices and means…";
            try
            {
                await Task.Run(delegate
                {
                    // Atomic refusal of every existing directory entry,
                    // including aliases to source or unrelated files.
                    using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(true)))
                        EresCsv.Write(writer, result, _source);
                });
                if (!_closed) HintText.Text = "Saved full ERES block table: " + path;
            }
            catch (Exception ex)
            {
                if (!_closed) HintText.Text = "CSV save failed: " + ex.Message
                    + ". A newly created partial file may remain; existing files were not overwritten.";
            }
            finally
            {
                _saving = false;
                if (!_closed) SaveButton.IsEnabled = _result != null && _result.Values.Length > 0;
            }
        }

        private void OnRunEresAa3Twin(object sender, RoutedEventArgs e)
        {
            bool twin = Aa3TwinCheck != null && Aa3TwinCheck.IsChecked == true;
            bool fault = Aa3FaultCheck != null && Aa3FaultCheck.IsChecked == true;
            var ieee = Enf.OcsFFT.Core.Signals.DspPhaseAA1FrontierEngine.RunIeee10InteractiveBenchAa1(1, fault ? 10.0 : 14.0, 0.0);
            double osr = 16.0;
            double eresGainBits = 0.5 * Math.Log(osr) / Math.Log(2.0);
            string audit = Enf.OcsFFT.Core.Signals.PhaseZ3OfflineBenchAndScpiEngine.RunBenchStandardAudit("EresWindow", twin, fault, osr, eresGainBits);
            if (HintText != null)
                HintText.Text = "[AA3 IEEE 1241 ERES] +ERES(16x)=+" + eresGainBits.ToString("F2") + " bits | " + ieee.Summary + " | " + audit;
        }
    }
}
