// R196 (B4): the Morlet scalogram window — the UI face of Core's
// CwtAnalysis (mirror-verified). The demo is a 500 Hz -> 8 kHz linear
// chirp over 16384 samples at 48 kS/s (0.341 s) — INSIDE the map's
// span (the 6-octave/4-voice scale set maps 213 Hz .. 11.5 kHz at
// 48 kS/s). Large loaded captures are reduced to an overview before
// the FFT correlation runs on a worker. The display is honest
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
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Charting.Views;
using Enf.OcsFFT.App.Services;

namespace Enf.OcsFFT.App.Views
{
    public partial class ScalogramWindow : Window
    {
        private const double DemoFs = 48000.0;
        private const int DemoN = 16384;
        private const int PreviewSamples = Cwt8GAnalyzer.PreviewSamples;

        private double[] _demoSamples;
        private CaptureData _loadedCapture;
        private string _loadedFileName;
        private bool _analyzing;   // S14-07: the re-entrancy gate
        private bool _liveMode;
        private ScopeTapHub.Tap _liveTap;

        public ScalogramWindow()
        {
            InitializeComponent();
            for (int ch = 0; ch < ScopeTapHub.Channels.Length; ch++)
                LiveChannelCombo.Items.Add("CH" + (ch + 1).ToString(CultureInfo.InvariantCulture));
            LiveChannelCombo.SelectedIndex = 0;
            Closed += delegate { ReleaseLiveTap(); };

            // R199 (wave 2): SI ticks (the row axis stays plain - rows)
            HeatChart.SetAxisTicks(AxisTickStyle.Si, AxisTickStyle.Plain);

            // Default to a scope snapshot, not a demo or an implicit file.
            // This selects the source only; the scope may not be running yet.
            SelectLiveSource();
            HintText.Text = "build " + BuildInfo.Id
                + " — Live Scope selected. Start the scope, choose a channel, then Snapshot / Analyze. "
                + "This is one snapshot, not continuous live refresh. The y rows are log-spaced scales; "
                + "per-row frequencies are shown in the measure line.";
        }

        private void OnDemo(object sender, RoutedEventArgs e)
        {
            if (_analyzing) { HintText.Text = "Wait for the current analysis before changing source."; return; }
            ReleaseLiveTap();
            _liveMode = false;
            _loadedCapture = null;
            _loadedFileName = null;
            _demoSamples = new double[DemoN];
            for (int i = 0; i < DemoN; i++)
            {
                double t = i / DemoFs;
                double duration = DemoN / DemoFs;
                double phase = 2.0 * Math.PI * (500.0 * t + 0.5 * (8000.0 - 500.0) * t * t / duration);
                _demoSamples[i] = Math.Sin(phase);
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
            if (_analyzing) { HintText.Text = "Wait for the current analysis before changing source."; return; }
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
            ReleaseLiveTap();
            _liveMode = false;
            _demoSamples = null;
            _loadedFileName = System.IO.Path.GetFileName(dialog.FileName);
            HintText.Text = "File: " + _loadedFileName
                + "  ·  " + _loadedCapture.Samples.Length.ToString("N0",
                    CultureInfo.InvariantCulture)
                + " samples @ " + _loadedCapture.SampleRateHz.ToString("0.##",
                    CultureInfo.InvariantCulture) + " Hz. Press Analyze.";
            AnalyzeButton.IsEnabled = true;
        }

        private void ReleaseLiveTap()
        {
            if (_liveTap != null) { _liveTap.Dispose(); _liveTap = null; }
        }

        private void SelectLiveSource()
        {
            if (_liveTap == null) _liveTap = ScopeTapHub.Subscribe();
            _liveMode = true;
            AnalyzeButton.IsEnabled = true;
        }

        private void OnLiveScope(object sender, RoutedEventArgs e)
        {
            if (_analyzing) { HintText.Text = "Wait for the current analysis before changing source."; return; }
            SelectLiveSource();
            // The explicit button takes a snapshot immediately, or explains
            // why the selected live channel is not ready. It is not a timer.
            OnAnalyze(sender, e);
        }

        private bool TryCaptureLive(out double[] samples, out double fs, out string source)
        {
            samples = null;
            fs = 0.0;
            source = "";
            ScopeTapRunHeader hdr = ScopeTapHub.Current;
            int channel = LiveChannelCombo.SelectedIndex;
            if (hdr == null || !hdr.Running || !(hdr.SampleRateHz > 0.0))
            {
                HintText.Text = "Live scope is idle. Start an oscilloscope acquisition and retry.";
                return false;
            }
            if (channel < 0 || channel >= hdr.Channels || channel >= ScopeTapHub.Channels.Length)
            {
                HintText.Text = "The selected live channel is not available in this acquisition.";
                return false;
            }
            var verdict = SpectrumEligibility.Evaluate(hdr.Provenance);
            if (!verdict.SpectrumAllowed)
            {
                HintText.Text = "Cannot analyze this source: " + verdict.Reason;
                return false;
            }
            var buf = new double[65536];
            long epoch = ScopeTapHub.MsoSubscriptionEpoch;
            int count;
            fs = hdr.SampleRateHz;
            if (ScopeTapHub.IsPlanarFftActiveFor(hdr))
            {
                Enf.OcsFFT.Core.Acquisition.PlanarFftSnapshotInfo info;
                if (!ScopeTapHub.TrySnapshotLatestPlanarFft(hdr, channel, buf, out info))
                {
                    HintText.Text = "No planar samples available yet; retry.";
                    return false;
                }
                count = info.Copied;
                if (info.SampleRateHz > 0.0) fs = info.SampleRateHz;
            }
            else
            {
                long endWritten;
                count = ScopeTapHub.Channels[channel].SnapshotLatestForMeasurement(buf, hdr, out endWritten);
            }
            if (!ReferenceEquals(hdr, ScopeTapHub.Current) || epoch != ScopeTapHub.MsoSubscriptionEpoch)
            {
                HintText.Text = "Scope source changed while copying; retry.";
                return false;
            }
            if (count < 16)
            {
                HintText.Text = "The selected channel has fewer than 16 contiguous samples; retry.";
                return false;
            }
            if (count == buf.Length) samples = buf;
            else { samples = new double[count]; Array.Copy(buf, samples, count); }
            source = "Live Scope CH" + (channel + 1).ToString(CultureInfo.InvariantCulture)
                + " [" + verdict.RepresentationName + "; " + verdict.Disclaimer
                + " Software epoch only; physical continuity unverified]";
            return true;
        }

        private void OnAnalyze(object sender, RoutedEventArgs e)
        {
            double[] samples;
            double fs;
            string source;
            if (_analyzing) return;
            if (_liveMode)
            {
                if (!TryCaptureLive(out samples, out fs, out source)) return;
            }
            else if (_loadedCapture != null && _loadedCapture.Samples != null
                && _loadedCapture.Samples.Length > 0)
            {
                string captureDescription;
                try { captureDescription = Cwt8GAnalyzer.DescribeCapture(_loadedCapture); }
                catch (ArgumentException ex) { HintText.Text = "Cannot analyze capture: " + ex.Message; return; }
                fs = _loadedCapture.SampleRateHz;
                samples = _loadedCapture.Samples;
                source = (_loadedFileName ?? "capture") + " [" + captureDescription + "]";
                if (samples.Length > PreviewSamples) source += " (" + samples.Length.ToString("N0") + " samples, overview x" + Math.Ceiling(samples.Length/(double)PreviewSamples).ToString("0") + ")";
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
                    // A capture file is not a headerless stream of doubles; use the
                    // already decoded samples, and keep the returned rate and width.
                    result = Cwt8GAnalyzer.AnalyzeSmart(run, fsRun, oct, voc, out note8G);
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
                    Render(result, src);
                });
            });
        }

        private void Render(CwtResult r, string source)
        {
            double fs = r.SampleRateHz;
            int n = r.MagnitudeSq.GetLength(1);
            int scales = r.ScaleSamples.Length;
            // reversed rows: row 0 (bottom) = the COARSEST scale = the
            // lowest map frequency — the STFT's DC-at-the-bottom orientation
            var z = new double[scales, n];
            double max = double.NegativeInfinity;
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
            // The heatmap API takes cell edges, while CWT columns are
            // sample times. Center each cell on the corresponding time.
            double xEdge = r.TimeOriginSec - 0.5 / fs;
            HeatChart.SetData(z, xEdge, 1.0 / fs, 0.0, 1.0);
            HeatChart.SetColorRange(max - 70.0, Math.Max(max, max - 70.0 + 1.0));
            HeatChart.SetAxisRanges(xEdge, xEdge + n / fs, 0.0, scales);
            HeatChart.SetAxisTitles("time (s)", "scale row (0 = coarsest, lowest f)");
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
            HintText.Text = "Scalogram done — "
                + "frequency = 6·fs/(2π·a) per row (the "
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
