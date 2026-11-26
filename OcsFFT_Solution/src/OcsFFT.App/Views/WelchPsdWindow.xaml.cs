// =====================================================================
// ENF OcsFFT — App / Views / WelchPsdWindow.xaml.cs
// ---------------------------------------------------------------------
// Offline file-snapshot Welch PSD. This is not the FFT editor, live
// metrology, a wall-time gate, or the future chart engine.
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

namespace Enf.OcsFFT.App.Views
{
    public partial class WelchPsdWindow : Window
    {
        private const int PlotBuckets = 16384;
        private const double DisplayFloorDb = -300.0;
        private readonly WelchPsdCaptureSnapshot _source;
        private readonly string _sourcePath;
        private readonly WindowKind[] _windows =
        {
            WindowKind.Rect, WindowKind.Hann, WindowKind.Hamming,
            WindowKind.Blackman, WindowKind.BlackmanHarris, WindowKind.FlatTop,
            WindowKind.Kaiser, WindowKind.Gaussian
        };
        private CancellationTokenSource _cancel;
        private WelchPsdResult _result;
        private bool _closed;

        public WelchPsdWindow(WelchPsdCaptureSnapshot source, string sourcePath,
            WindowKind initialWindow, WindowParams initialParams)
        {
            if (source == null) throw new ArgumentNullException("source");
            _source = source;
            _sourcePath = sourcePath;
            InitializeComponent();
            SourceText.Text = "File snapshot: " + source.SourceName + " · "
                + source.Samples.Length.ToString("N0", CultureInfo.InvariantCulture) + " of "
                + source.OriginalSamples.ToString("N0", CultureInfo.InvariantCulture) + " retained samples · "
                + source.SampleRateHz.ToString("R", CultureInfo.InvariantCulture) + " S/s · "
                + source.ProvenanceNote + " · "
                + source.Boundaries.Length.ToString(CultureInfo.InvariantCulture) + " known interior seam(s) in this prefix"
                + (source.Interrupted ? " · INTERRUPTED: stored prefix only" : "");
            GateStartBox.Text = "0";
            GateEndBox.Text = source.Samples.Length.ToString(CultureInfo.InvariantCulture);
            int selectedFrame = -1;
            for (int n = 2; n <= source.Samples.Length && n <= WelchPsd.MaxFrameLength; n *= 2)
            {
                FrameCombo.Items.Add(n);
                if (n <= 1024) selectedFrame = FrameCombo.Items.Count - 1;
                if (n == WelchPsd.MaxFrameLength) break;
            }
            FrameCombo.SelectedIndex = selectedFrame;
            OverlapCombo.Items.Add("0 %");
            OverlapCombo.Items.Add("50 %");
            OverlapCombo.Items.Add("75 % (sample-rounded)");
            OverlapCombo.SelectedIndex = 1;
            foreach (WindowKind kind in _windows) WindowCombo.Items.Add(kind.ToString());
            int initial = Array.IndexOf(_windows, initialWindow);
            WindowCombo.SelectedIndex = initial >= 0 ? initial : 1;
            SetParameter(initialParams);

            PsdChart.SetAxisStyle("Frequency (Hz)", "PSD (dB re 1 input-unit²/Hz)",
                AxisTickStyle.Si, AxisTickStyle.Plain);
            PsdChart.IsOverviewVisible = false;
            PsdChart.AutoStickyZoom = true;
            PsdChart.SetAxisAutoRange(true, true);
            PsdZoomBar.Target = PsdChart;
            FrameCombo.SelectionChanged += delegate { InvalidateResult(); };
            OverlapCombo.SelectionChanged += delegate { InvalidateResult(); };
            WindowCombo.SelectionChanged += delegate { SetParameter(null); InvalidateResult(); };
            ParamBox.TextChanged += delegate { InvalidateResult(); };
            GateStartBox.TextChanged += delegate { InvalidateResult(); };
            GateEndBox.TextChanged += delegate { InvalidateResult(); };
            RemoveMeanCheck.Checked += delegate { InvalidateResult(); };
            RemoveMeanCheck.Unchecked += delegate { InvalidateResult(); };
            Closed += delegate { _closed = true; if (_cancel != null) _cancel.Cancel(); };
            HintText.Text = "Compute applies these settings to this frozen FILE prefix. No reported gaps is not proof of physical continuity. "
                + "Input units are not inferred; V²/Hz applies only when the input is volts. Live PSD is not yet enabled.";
        }

        private void SetParameter(WindowParams initial)
        {
            int selected = WindowCombo.SelectedIndex;
            WindowKind kind = selected >= 0 && selected < _windows.Length ? _windows[selected] : WindowKind.Hann;
            bool kaiser = kind == WindowKind.Kaiser;
            bool gaussian = kind == WindowKind.Gaussian;
            ParamLabel.Text = kaiser ? "β:" : gaussian ? "σ:" : "parameter:";
            ParamBox.IsEnabled = kaiser || gaussian;
            ParamBox.Text = kaiser
                ? (initial == null ? 8.6 : initial.KaiserBeta).ToString("R", CultureInfo.InvariantCulture)
                : gaussian ? (initial == null ? 0.5 : initial.GaussianSigma).ToString("R", CultureInfo.InvariantCulture) : "—";
        }

        private void InvalidateResult()
        {
            if (_closed) return;
            _result = null;
            SaveButton.IsEnabled = false;
            PsdChart.ClearLine(0);
            StatsText.Text = "Settings changed — compute a new PSD.";
        }

        private async void OnCompute(object sender, RoutedEventArgs e)
        {
            if (_cancel != null || _closed) return;
            int start, end;
            if (!int.TryParse((GateStartBox.Text ?? "").Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out start)
                || !int.TryParse((GateEndBox.Text ?? "").Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out end)
                || start < 0 || end <= start || end > _source.Samples.Length)
            {
                HintText.Text = "Gate must be integer sample indices with 0 ≤ start < end ≤ "
                    + _source.Samples.Length.ToString(CultureInfo.InvariantCulture) + ".";
                return;
            }
            if (!(FrameCombo.SelectedItem is int) || WindowCombo.SelectedIndex < 0)
            {
                HintText.Text = "Select a frame length and window.";
                return;
            }
            int frame = (int)FrameCombo.SelectedItem;
            int overlap = OverlapCombo.SelectedIndex == 0 ? 0
                : OverlapCombo.SelectedIndex == 2 ? frame * 3 / 4 : frame / 2;
            WindowKind window = _windows[WindowCombo.SelectedIndex];
            WindowParams parameters = null;
            if (window == WindowKind.Kaiser || window == WindowKind.Gaussian)
            {
                double parameter;
                if (!double.TryParse((ParamBox.Text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out parameter)
                    || double.IsNaN(parameter) || double.IsInfinity(parameter))
                {
                    HintText.Text = "Window parameter must be a finite number using a decimal point.";
                    return;
                }
                parameters = new WindowParams();
                if (window == WindowKind.Kaiser) parameters.KaiserBeta = parameter;
                else parameters.GaussianSigma = parameter;
            }
            bool removeMean = RemoveMeanCheck.IsChecked == true;
            InvalidateResult();
            SettingsPanel.IsEnabled = false;
            ComputeButton.IsEnabled = false;
            CancelButton.IsEnabled = true;
            HintText.Text = "Computing Welch PSD on the frozen snapshot…";
            var cancellation = new CancellationTokenSource();
            _cancel = cancellation;
            try
            {
                WelchPsdResult result = await Task.Run(delegate
                {
                    return WelchPsd.Analyze(_source.Samples, _source.SampleRateHz, frame, overlap,
                        window, parameters, start, end, _source.Boundaries, removeMean, cancellation.Token);
                });
                if (_closed) return;
                cancellation.Token.ThrowIfCancellationRequested();
                var db = new double[result.Density.Length];
                double integrated = 0;
                for (int i = 0; i < db.Length; i++)
                {
                    double value = result.Density[i];
                    db[i] = value > 1e-30 ? 10.0 * Math.Log10(value) : DisplayFloorDb;
                    integrated += value * result.BinWidthHz;
                }
                // The chart is a display envelope when necessary. The
                // unmodified full-resolution linear bins remain in result.
                PsdChart.SetLineData(0, db, result.FrameLength / result.SampleRateHz, PlotBuckets);
                PsdChart.ZoomExtents();
                _result = result;
                SaveButton.IsEnabled = true;
                string windowName = result.Window.ToString()
                    + (result.WindowParameter.HasValue ? "=" + result.WindowParameter.Value.ToString("R", CultureInfo.InvariantCulture) : "");
                StatsText.Text = "N=" + result.FrameLength.ToString(CultureInfo.InvariantCulture)
                    + "  overlap=" + result.OverlapSamples.ToString(CultureInfo.InvariantCulture)
                    + "  window=" + windowName + "  mean/frame=" + (result.MeanRemovedPerFrame ? "removed" : "kept")
                    + "  averages=" + result.Averages.ToString(CultureInfo.InvariantCulture)
                    + "  runs=" + result.RunsUsed.ToString(CultureInfo.InvariantCulture)
                    + "  short=" + result.RunsTooShort.ToString(CultureInfo.InvariantCulture)
                    + "  seams=" + result.BoundariesInsideGate.ToString(CultureInfo.InvariantCulture)
                    + "  unused=" + result.UnusedSamples.ToString(CultureInfo.InvariantCulture)
                    + "  Δf=" + result.BinWidthHz.ToString("G6", CultureInfo.InvariantCulture) + " Hz"
                    + "  ENBW=" + result.EquivalentNoiseBandwidthHz.ToString("G6", CultureInfo.InvariantCulture) + " Hz"
                    + "  ΣPSD·Δf=" + (double.IsInfinity(integrated) ? "outside numeric range" : integrated.ToString("G6", CultureInfo.InvariantCulture))
                    + " input-unit² (window-weighted)";
                HintText.Text = "Frozen file result. Chart uses a −300 dB display floor and may use an extrema envelope; CSV has every unfloored linear bin. "
                    + "Known seams are split; unreported gaps and physical continuity remain unknown.";
            }
            catch (OperationCanceledException)
            {
                if (!_closed) HintText.Text = "PSD calculation cancelled — no partial result was kept.";
            }
            catch (Exception ex)
            {
                if (!_closed) HintText.Text = "PSD calculation refused: " + ex.Message;
            }
            finally
            {
                if (ReferenceEquals(_cancel, cancellation)) _cancel = null;
                cancellation.Dispose();
                if (!_closed)
                {
                    SettingsPanel.IsEnabled = true;
                    ComputeButton.IsEnabled = true;
                    CancelButton.IsEnabled = false;
                }
            }
        }

        private void OnCancel(object sender, RoutedEventArgs e)
        {
            if (_cancel != null) _cancel.Cancel();
        }

        private void OnSaveCsv(object sender, RoutedEventArgs e)
        {
            if (_result == null) return;
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save NEW full-resolution Welch PSD (no overwrite)",
                Filter = "CSV curve (*.csv)|*.csv",
                DefaultExt = ".csv",
                OverwritePrompt = false,
                FileName = "welch-psd-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                if (!string.IsNullOrEmpty(_sourcePath)
                    && string.Equals(Path.GetFullPath(dialog.FileName), Path.GetFullPath(_sourcePath), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The CSV destination must not be the source capture file.");
                // CreateNew refuses every existing directory entry, including
                // aliases of the source and unrelated user files. A separate
                // File.Exists check would race another process creating it.
                using (var stream = new FileStream(dialog.FileName, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(true)))
                    WelchPsdCsv.Write(writer, _result, _source);
                HintText.Text = "Saved full linear PSD and # metadata rows: " + dialog.FileName;
            }
            catch (Exception ex)
            {
                HintText.Text = "CSV save failed: " + ex.Message;
            }
        }

        private void OnRunWelchAuditZ3(object sender, RoutedEventArgs e)
        {
            bool twin = WelchTwinCheck == null || WelchTwinCheck.IsChecked == true;
            bool fault = WelchFaultCheck != null && WelchFaultCheck.IsChecked == true;
            string audit = Enf.OcsFFT.Core.Signals.PhaseZ3OfflineBenchAndScpiEngine.RunBenchStandardAudit("WelchPSD", twin, fault, -64.2, 12.5);
            StatsText.Text = audit;
            HintText.Text = "IEEE Std 1241 Spectral Audit recorded to Offline Lab Notebook.";
        }

        private void OnRunWelchAc2Dpss(object sender, RoutedEventArgs e)
        {
            Enf.OcsFFT.Core.Signals.DualDiracJitterAndCycloAc2Result res = Enf.OcsFFT.Core.Signals.DspPhaseAC2Engine.RunDualDiracJitterAndCycloAc2(2.6, 15.0, 10.0);
            PsdChart.ClearAll();
            PsdChart.SetParametricData(0, res.AlphaFreqAxis, res.MultitaperPsdDb);
            PsdChart.SetParametricData(1, res.AlphaFreqAxis, res.CycloScdCut);
            PsdChart.ZoomExtents();
            StatsText.Text = res.Summary;
            HintText.Text = "AC2 Thomson Multitaper DPSS PSD & Cyclostationary Spectral Correlation Density (SCD) plotted.";
        }
    }
}
