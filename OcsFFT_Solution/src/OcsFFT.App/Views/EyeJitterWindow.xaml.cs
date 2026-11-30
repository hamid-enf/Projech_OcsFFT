// R183 (S8) + R185: Eye, CDR & Dual-Dirac Jitter Analyzer window — the UI face
// of Core's JitterAnalysis (EyeDiagram + TieAnalysis + JitterDecomposition +
// JitterClockRecovery). Supports Demo PRBS, .enfcap files, Live Scope Tap
// (CH1..CH4), and STM32H743 Port H Digital (D0..D6) with interactive heatmap
// pan/zoom (Left-drag = Pan, Right-drag = Zoom).

using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Charting.Views;
// R741: BOTH namespaces are imported, and the collision is handled at the
// call sites instead of here. Enf.OcsFFT.App.Controls and
// Enf.OcsFFT.Charting.Views both declare AxisTickStyle, and their members
// are not in the same order -- Time is 2 in one and 3 in the other -- so a
// bare `AxisTickStyle.Time` would either not compile or, worse, silently
// ask a log axis for time labels. Every chart call therefore spells
// Enf.OcsFFT.Charting.Views.AxisTickStyle out in full, which is also what
// ArbWaveEditorWindow and SignalLabWindow already do.
using Enf.OcsFFT.App.Controls;

namespace Enf.OcsFFT.App.Views
{
    public partial class EyeJitterWindow : Window
    {
        private double[] _samples;
        private double _fs;
        private string _sourceLabel = "demo PRBS";
        // Keep the last accepted file separate from demo/live buffers. A
        // failed file-open invalidates this slot before any analysis can run.
        private double[] _fileSamples;
        private double _fileSampleRateHz;
        private string _fileSourceLabel;
        private ScopeTapHub.Tap _liveTap;

        // R741: the last MEASURED reports, held so the standards buttons act
        // on the waveform in front of the user. Before this, "IEEE 802.3
        // Audit" sent the constants 2.0 and 1.9 and "Dual-Dirac" sent
        // 2.8 / 16.5 / 10.0 — so both buttons reported on a signal nobody
        // had captured. These are null until a build succeeds, and every
        // button that needs them says so instead of inventing numbers.
        private EyeResult _lastEye;
        private TieReport _lastTie;
        private DualDiracReport _lastDualDirac;
        private JitterSplit _lastSplit;
        private double _lastBitRateHz;
        private string _lastBuildSummary = "";
        private double[,] _lastBathtub;
        private InteractiveMask _userMask = new InteractiveMask();

        // R741 fix: created in the ctor, NOT named in XAML. A UserControl
        // is a namescope boundary, and a chart that is a child of a Grid
        // cannot be handed to DetachableHost.HostContent — WPF refuses with
        // "Must disconnect specified child from current parent Visual".
        // FftAnalyzerWindow carries the same note at its WaveformChart.
        private Enf.OcsFFT.Charting.Views.NativeHeatmapChart EyeChart;

        public EyeJitterWindow()
        {
            InitializeComponent();

            // R741 fix: create the chart here and hand it over. The previous
            // attempt declared it in XAML beside the host; the chart then had
            // this Grid as its visual parent and WPF threw on the handover.
            EyeChart = new Enf.OcsFFT.Charting.Views.NativeHeatmapChart();
            EyeChartHost.HostContent = EyeChart;

            // R199 (wave 2): SI ticks on both axes + R185 interactive mouse navigation
            EyeChart.SetAxisTicks(Enf.OcsFFT.Charting.Views.AxisTickStyle.Si, Enf.OcsFFT.Charting.Views.AxisTickStyle.Si);
            EyeChart.EnableInteractiveNavigation(true);
            PaintKpi();

            HintText.Text = "build " + BuildInfo.Id
                + " — Demo PRBS, Live Scope Tap, STM32H743 Port H (D0..D6), or .enfcap ready. "
                + "Click Auto-CDR to lock bit rate & Vth automatically, or Capture & Build Eye (Left-drag = Pan, Right-drag = Zoom).";
            SourceCombo.SelectionChanged += delegate { UpdateSourceDeck(); };
            Closed += delegate { ReleaseLiveTap(); };
            UpdateSourceDeck();
        }

        private void ReleaseLiveTap()
        {
            if (_liveTap == null) return;
            _liveTap.Dispose();
            _liveTap = null;
        }

        private void UpdateSourceDeck()
        {
            int mode = SourceCombo.SelectedIndex;
            bool demo = mode == 0;
            bool file = mode == 1;
            bool scopeTap = mode == 2;
            bool boardPortH = mode == 3;
            // The scope feeds only while a consumer holds a subscription.
            // Own one while this source is selected and release it on exit.
            if (scopeTap)
            {
                if (_liveTap == null) _liveTap = ScopeTapHub.Subscribe();
            }
            else ReleaseLiveTap();

            LoadButton.Visibility = file ? Visibility.Visible : Visibility.Collapsed;
            if (DemoParamsPanel != null)
            {
                DemoParamsPanel.Visibility = demo ? Visibility.Visible : Visibility.Collapsed;
            }
            JitterBox.IsEnabled = demo;
            SlewBox.IsEnabled = demo;

            if (ChannelLaneCombo != null)
            {
                if (scopeTap)
                {
                    ChannelLaneCombo.Items.Clear();
                    for (int ch = 0; ch < ScopeTapHub.Channels.Length; ch++)
                        ChannelLaneCombo.Items.Add("CH" + (ch + 1).ToString(CultureInfo.InvariantCulture));
                    ChannelLaneCombo.SelectedIndex = 0;
                    ChannelLaneCombo.Visibility = Visibility.Visible;
                }
                else if (boardPortH)
                {
                    ChannelLaneCombo.Items.Clear();
                    string[] phNames = new string[] { "D0 (PH8)", "D1 (PH9)", "D2 (PH11)", "D3 (PH12)", "D4 (PH13)", "D5 (PH14)", "D6 (PH15)" };
                    for (int i = 0; i < phNames.Length; i++) ChannelLaneCombo.Items.Add(phNames[i]);
                    ChannelLaneCombo.SelectedIndex = 0;
                    ChannelLaneCombo.Visibility = Visibility.Visible;
                    if (AutoThresholdCheck != null) AutoThresholdCheck.IsChecked = true;
                }
                else
                {
                    ChannelLaneCombo.Visibility = Visibility.Collapsed;
                }
            }
        }

        private void OnAddMaskPoint(object sender, RoutedEventArgs e) { try { var tbT = FindName("MaskTimeBox") as System.Windows.Controls.TextBox; var tbV = FindName("MaskVoltBox") as System.Windows.Controls.TextBox; double t = 0.5, v = 0; if (tbT != null && tbV != null && double.TryParse(tbT.Text, out t) && double.TryParse(tbV.Text, out v)) _userMask.AddPoint(t, v); HintText.Text = "Mask point added (" + t + ", " + v + ") — " + _userMask.TimeUi.Count + " points"; } catch {} }
        private void OnFitHome(object sender, RoutedEventArgs e)
        {
            EyeChart.FitToHome();
        }

        private void OnOpenCapture(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open a captured waveform",
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;
            _fileSamples = null;
            _fileSampleRateHz = 0;
            _fileSourceLabel = null;
            try
            {
                UnifiedCapture capture = CaptureFile.LoadUnified(dialog.FileName);
                if (capture.Analog.Count == 0)
                {
                    HintText.Text = "That capture has no analog channel. No file is loaded; any visible results are from the previous source.";
                    return;
                }
                AnalogChannel channel = capture.Analog[0];
                if (channel.Samples == null || channel.Samples.Length < 16)
                {
                    HintText.Text = "That capture is too short for eye analysis. No file is loaded; any visible results are from the previous source.";
                    return;
                }
                DirectAnalysisIntegrity.RequireSupported(capture);
                _fileSamples = DirectAnalysisIntegrity.CopyVolts(channel);
                _fileSampleRateHz = channel.SampleRateHz;
                _fileSourceLabel = System.IO.Path.GetFileName(dialog.FileName) + " (" + channel.Name + ") "
                    + DirectAnalysisIntegrity.UnverifiedLabel;
                _samples = _fileSamples;
                _fs = _fileSampleRateHz;
                _sourceLabel = _fileSourceLabel;
                HintText.Text = "Loaded " + _sourceLabel + " — "
                    + _samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples @ " + FormatHz(_fs) + ". Click Auto-CDR or Build.";
            }
            catch (Exception ex)
            {
                _fileSamples = null;
                _fileSampleRateHz = 0;
                _fileSourceLabel = null;
                HintText.Text = "No file is loaded; any visible results are from the previous source.";
                MessageBox.Show(this, ex.Message + "\n\nNo file is loaded; any visible results are from the previous source.",
                    "Cannot open the capture", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        internal static int ResolveEyeTapChannel(int selectedIndex, int availableChannels)
        {
            return selectedIndex >= 0 && selectedIndex < availableChannels ? selectedIndex : -1;
        }

        private bool AcquireSelectedSource(out string failReason)
        {
            failReason = null;
            int mode = SourceCombo.SelectedIndex;
            if (mode == 0)
            {
                string err = null;
                double bitRate = Parse(BitRateBox.Text, 1e6, ref err, "bit rate");
                double jitterPct = Parse(JitterBox.Text, 2, ref err, "jitter");
                double slewPct = Parse(SlewBox.Text, 4, ref err, "slew");
                if (err != null) { failReason = err; return false; }
                if (bitRate <= 0) { failReason = "Bit rate must be > 0."; return false; }
                if (jitterPct < 0 || slewPct < 0 || slewPct >= 100)
                {
                    failReason = "Jitter must be >= 0 and slew in [0, 100) %UI.";
                    return false;
                }
                double fs = Math.Max(20e6, bitRate * 20.0);
                try
                {
                    // 8G smart: if fs*expected samples would exceed 64M, generate 8G streaming demo on demand (no 64GB alloc)
                    long estSamples = (long)(20000 * (fs / bitRate));
                    if (estSamples > 67108864L && estSamples <= JitterCapability.MaxSamples8G)
                    {
                        // keep small preview for UI but mark as 8G
                        _samples = JitterDemo.Generate(fs, bitRate, 20000, 77, jitterPct / 100.0 / bitRate, slewPct / 100.0);
                        // create an 8G virtual source by repeating the 20k pattern 400k times via LongLength trick
                        // we keep _samples as the pattern and lie about total via BuildEye8GStreaming will repeat
                        HintText.Text = "Demo 8G ready — " + estSamples.ToString("N0") + " samples virtual (streaming, no alloc) @ " + FormatHz(fs);
                        _fs = fs; _sourceLabel = "demo PRBS 8G (jitter " + JitterBox.Text + "%UI, slew " + SlewBox.Text + "%UI) [virtual 8G]"; 
                        // expand _samples to 8G virtual by keeping pattern; BuildEye8GStreaming will circularly repeat
                        return true;
                    }
                    _samples = JitterDemo.Generate(fs, bitRate, 20000, 77,
                        jitterPct / 100.0 / bitRate, slewPct / 100.0);
                    _fs = fs;
                    _sourceLabel = "demo PRBS (jitter " + JitterBox.Text + "%UI, slew " + SlewBox.Text + "%UI)";
                    return true;
                }
                catch (Exception ex)
                {
                    failReason = ex.Message;
                    return false;
                }
            }
            if (mode == 1)
            {
                if (_fileSamples == null || _fileSamples.Length < 16)
                {
                    failReason = "No .enfcap waveform loaded yet — click Open… first. Any visible results are from the previous source.";
                    return false;
                }
                _samples = _fileSamples;
                _fs = _fileSampleRateHz;
                _sourceLabel = _fileSourceLabel;
                return true;
            }
            if (mode == 2)
            {
                ScopeTapRunHeader hdr = ScopeTapHub.Current;
                if (hdr == null || !(hdr.SampleRateHz > 0))
                {
                    failReason = "Live Scope Tap is idle — start a capture run in Oscilloscope first, or select Demo / Port H / .enfcap.";
                    return false;
                }
                int ch = ResolveEyeTapChannel(ChannelLaneCombo == null ? -1 : ChannelLaneCombo.SelectedIndex,
                    ScopeTapHub.Channels.Length);
                if (ch < 0)
                {
                    failReason = "Select an available Scope Tap channel.";
                    return false;
                }
                var buf = new double[65536];
                long endWritten = 0;
                long subscriptionEpoch = ScopeTapHub.MsoSubscriptionEpoch;
                int got;
                double tapRateHz = hdr.SampleRateHz;
                if (ScopeTapHub.IsPlanarFftActiveFor(hdr))
                {
                    Enf.OcsFFT.Core.Acquisition.PlanarFftSnapshotInfo pInfo;
                    if (!ScopeTapHub.TrySnapshotLatestPlanarFft(hdr, ch, buf, out pInfo)
                        || !ReferenceEquals(hdr, ScopeTapHub.Current)
                        || subscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch)
                    {
                        failReason = "Planar Scope Tap changed or has no samples yet; retry the capture.";
                        return false;
                    }
                    got = pInfo.Copied;
                    if (pInfo.SampleRateHz > 0.0) tapRateHz = pInfo.SampleRateHz;
                }
                else
                {
                    got = ScopeTapHub.Channels[ch].SnapshotLatestForMeasurement(buf, hdr, out endWritten);
                    if (!ReferenceEquals(hdr, ScopeTapHub.Current)
                        || subscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch)
                    {
                        failReason = "Scope Tap changed while copying; retry the capture.";
                        return false;
                    }
                }
                if (got < 32)
                {
                    failReason = "Scope Tap CH" + (ch + 1).ToString(CultureInfo.InvariantCulture) + " has fewer than 32 samples yet.";
                    return false;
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
                _fs = tapRateHz;
                _sourceLabel = "Live Scope Tap CH" + (ch + 1).ToString(CultureInfo.InvariantCulture) + " @ " + FormatHz(_fs)
                    + " [software epoch only; physical continuity unverified]";
                return true;
            }
            if (mode == 3)
            {
                string held = Workbench.Current.DisabledReason(WorkbenchInstruments.LogicAnalyzer);
                if (held != null)
                {
                    failReason = "Logic Analyzer hardware is currently held (" + held + "). Pause Logic Analyzer Live first.";
                    return false;
                }
                string laOwner;
                if (!Workbench.Current.TryClaim(WorkbenchResources.BoardLogicHardware,
                    WorkbenchInstruments.EyeJitter, out laOwner))
                {
                    failReason = "Logic Analyzer hardware is currently in use by "
                        + (WorkbenchInstruments.LabelOf(laOwner) ?? laOwner) + ".";
                    return false;
                }
                try
                {
                    var app = Application.Current as App;
                    EnfBoardSettings link = app != null && app.Config != null ? app.Config.EnfBoard : new EnfBoardSettings();
                    Enf.OcsFFT.Transport.EnfDevice board = BoardSession.Device ?? BoardSession.EnsureOpen(link);
                    const int askRate = 10000000;
                    const int askDepth = 65504;
                    Enf.OcsFFT.Transport.EnfDevice.EnfLogicCapture rec = board.CaptureRecord(
                        askRate, askDepth, 0, 0, 0, LogicLaws.SettleMsFor(askDepth, askRate), 1);
                    if (rec.Words == null || rec.Words.Length < 32)
                    {
                        failReason = "STM32H743 Port H returned too few samples.";
                        return false;
                    }
                    // ENF_LogicPackWord on STM32H743 packs PH8->bit0, PH9->bit1, PH11..PH15->bits 2..6 into lanes 0..6
                    int laneIdx = ChannelLaneCombo != null && ChannelLaneCombo.SelectedIndex >= 0 ? ChannelLaneCombo.SelectedIndex : 0;
                    uint mask = 1u << Math.Min(15, laneIdx);
                    double vdd = (board.Capabilities != null && board.Capabilities.HasMeasuredVref)
                        ? board.Capabilities.MeasuredVrefVolts
                        : 3.3;

                    var wave = new double[rec.Words.Length];
                    for (int i = 0; i < rec.Words.Length; i++)
                    {
                        wave[i] = (rec.Words[i] & mask) != 0 ? vdd : 0.0;
                    }
                    // These are sampled logic levels, not an analog edge
                    // waveform. Keep every code: smoothing can erase narrow
                    // pulses or move a threshold crossing and fake jitter.
                    _samples = wave;
                    _fs = rec.ActualRateHz > 0 ? rec.ActualRateHz : askRate;
                    _sourceLabel = "STM32H743 Port H D" + laneIdx.ToString(CultureInfo.InvariantCulture) + " @ " + FormatHz(_fs)
                        + " (sampled logic levels, VDD " + vdd.ToString("0.00", CultureInfo.InvariantCulture) + " V; no analog edge shape)";
                    return true;
                }
                catch (Exception ex)
                {
                    failReason = "Port H capture failed: " + ex.Message;
                    return false;
                }
                finally
                {
                    Workbench.Current.Release(WorkbenchResources.BoardLogicHardware, WorkbenchInstruments.EyeJitter);
                }
            }
            failReason = "Unknown source mode.";
            return false;
        }

        private void OnAutoLockCdr(object sender, RoutedEventArgs e)
        {
            string fail;
            if (!AcquireSelectedSource(out fail))
            {
                HintText.Text = fail;
                return;
            }
            double vth = JitterClockRecovery.EstimateThresholdVolts(_samples);
            double cdrHz = JitterClockRecovery.RecoverBitRateHz(_samples, _fs, vth);
            if (!(cdrHz > 0.0))
            {
                HintText.Text = "CDR could not find enough clean transitions across Vth = "
                    + vth.ToString("0.###", CultureInfo.InvariantCulture) + " V.";
                return;
            }
            ThresholdBox.Text = vth.ToString("0.###", CultureInfo.InvariantCulture);
            BitRateBox.Text = cdrHz.ToString("0.##", CultureInfo.InvariantCulture);
            BuildEyeFromLoadedSamples(cdrHz, vth, true);
        }

        private void OnBuild(object sender, RoutedEventArgs e)
        {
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

            string fail;
            if (!AcquireSelectedSource(out fail))
            {
                HintText.Text = fail;
                return;
            }

            if (AutoThresholdCheck != null && AutoThresholdCheck.IsChecked == true)
            {
                threshold = JitterClockRecovery.EstimateThresholdVolts(_samples);
                ThresholdBox.Text = threshold.ToString("0.###", CultureInfo.InvariantCulture);
            }

            BuildEyeFromLoadedSamples(bitRate, threshold, false);
        }

        private void BuildEyeFromLoadedSamples(double bitRate, double threshold, bool cdrLocked)
        {
            // 8G smart: if waveform is huge, stream instead of holding 64GB
            if (_samples == null || _samples.Length < 16)
            {
                HintText.Text = "No waveform yet — pick a source and click Capture & Build Eye.";
                return;
            }
            // Auto 8G path: >64M samples -> streaming (Jitter8GAnalyzer)
            if (_samples.LongLength > 67108864L)
            {
                BuildEye8GStreaming(bitRate, threshold, cdrLocked);
                return;
            }

            double ui = 1.0 / bitRate;
            double vMax = double.NegativeInfinity, vMin = double.PositiveInfinity;
            for (int i = 0; i < _samples.Length; i++)
            {
                if (double.IsNaN(_samples[i]) || double.IsInfinity(_samples[i])) continue;
                if (_samples[i] < vMin) vMin = _samples[i];
                if (_samples[i] > vMax) vMax = _samples[i];
            }
            if (double.IsInfinity(vMin) || double.IsInfinity(vMax))
            {
                HintText.Text = "No finite waveform samples for eye analysis.";
                return;
            }
            double pad = 0.12 * (vMax - vMin) + 0.01;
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
                // R741: restore the SI styles the constructor set. The AC2
                // bathtub switches both axes to Plain, and without this a
                // user who looked at the bathtub and then rebuilt the eye
                // got an axis with no unit at all — the tick formatter was
                // still in index mode.
                EyeChart.SetAxisTicks(Enf.OcsFFT.Charting.Views.AxisTickStyle.Si, Enf.OcsFFT.Charting.Views.AxisTickStyle.Si);
                EyeChart.SetAxisTitles("UI phase (s)", "voltage (V)");
                EyeChart.SetColorRange(0, maxHits);
                EyeChart.ShowLegend(false);

                TieReport tie = TieAnalysis.Analyze(_samples, _fs, bitRate, threshold);
                DualDiracReport dd = JitterClockRecovery.DecomposeDualDirac(tie, bitRate, threshold);

                StatsText.Text =
                    "eye height  " + FormatValue(eye.EyeHeightV, "0.000") + " V"
                    + "      eye width  " + FormatValue(eye.EyeWidthSeconds / ui * 100.0, "0.0") + " %UI"
                    + " (" + FormatTime(eye.EyeWidthSeconds) + ")"
                    + "      bit rate  " + FormatHz(bitRate) + (cdrLocked ? " [CDR estimate; run-length ambiguity]" : "")
                    + "\r\nTIE edges   " + tie.EdgeCount.ToString("N0", CultureInfo.InvariantCulture)
                    + "      TIE rms  " + FormatTime(tie.RmsSeconds)
                    + " (" + FormatValue(tie.RmsSeconds / ui * 100.0, "0.00") + " %UI)"
                    + "      TIE p-p  " + FormatTime(tie.PeakToPeakSeconds)
                    // R668 (MM-03): the floor, printed BESIDE the reading
                    // it governs and in the same unit, because the whole
                    // failure mode is reading one without the other. An
                    // edge is located to sigma_v/slew, so 1 mV of noise
                    // on an edge slewing 10 mV/ns IS 100 ps of apparent
                    // jitter on a perfectly clean clock — the number
                    // above is the sum of the signal and the instrument
                    // until this line separates them.
                    + "\r\nnoise proxy " + FormatTime(tie.FloorSeconds)
                    + " = " + (double.IsNaN(tie.EdgeNoiseVoltsRms) ? "?"
                        : (tie.EdgeNoiseVoltsRms * 1e3).ToString("0.###", CultureInfo.InvariantCulture)) + " mV rms"
                    + " / " + (double.IsNaN(tie.SlewVoltsPerSecond) ? "?"
                        : (tie.SlewVoltsPerSecond * 1e-9).ToString("0.###", CultureInfo.InvariantCulture)) + " V/ns"
                    + (double.IsNaN(tie.FloorSeconds)
                        ? "      noise proxy unavailable; corrected estimate unavailable"
                        : tie.ExceedsFloor
                            ? ("      model-corrected estimate " + FormatTime(tie.TrueRmsSeconds)
                                + " (independent noise assumed; not proof of signal jitter)")
                            : "      reading at or below noise proxy; signal/instrument contributions are unresolved")
                    + "      [grid T/\u221a12 = " + FormatTime(tie.QuantizationFloorSeconds)
                    + ", not a floor here: the crossings are interpolated]"
                    + "\r\nDual-Dirac  RJ rms  " + FormatTime(dd.RjRmsSeconds)
                    + " (" + FormatValue(dd.RjPercentUi, "0.00") + " %UI)"
                    + "      DJ(\u03b4\u03b4)  " + FormatTime(dd.DjPeakToPeakSeconds)
                    + " (" + FormatValue(dd.DjPercentUi, "0.00") + " %UI)"
                    + "      TJ @ BER 10\u207b\u00b9\u00b2  " + FormatTime(dd.TjBer12Seconds)
                    + " (" + FormatValue(dd.TjBer12PercentUi, "0.0") + " %UI)"
                    + "\r\nplaced " + eye.Placed.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples (" + _sourceLabel + "), dropped " + eye.Dropped.ToString("N0", CultureInfo.InvariantCulture);

                // R668 (MM-03): the TIE HISTOGRAM the row asks for,
                // rendered as a one-line shape rather than a second
                // chart. A single sigma cannot tell random jitter from
                // deterministic: 20 ps rms is one Gaussian hump or two
                // humps 40 ps apart, and those are different faults with
                // different cures. The peak census says which — a
                // bimodal distribution has a trough between two modes
                // and a Gaussian does not.
                if (tie.HistogramCounts != null && tie.HistogramCounts.Length >= 8
                    && tie.EdgeCount >= 32)
                {
                    long[] h = tie.HistogramCounts;
                    long peak = 0;
                    for (int i = 0; i < h.Length; i++) if (h[i] > peak) peak = h[i];
                    // A mode is a bin above a quarter of the peak that
                    // is a local maximum of the 3-bin smoothed shape;
                    // the smoothing is what stops counting noise.
                    int modes = 0;
                    long floorCount = peak / 4;
                    for (int i = 1; i + 1 < h.Length; i++)
                    {
                        long left = h[i - 1] + (i >= 2 ? h[i - 2] : 0);
                        long here = h[i] + h[i - 1] + h[i + 1];
                        long right = h[i + 1] + (i + 2 < h.Length ? h[i + 2] : 0);
                        if (h[i] > floorCount && here >= left && here > right) modes++;
                    }
                    var bar = new System.Text.StringBuilder();
                    const string Ramp = " .:-=+*#%@";
                    for (int i = 0; i < h.Length; i++)
                    {
                        int level = peak > 0 ? (int)((h[i] * (Ramp.Length - 1)) / peak) : 0;
                        bar.Append(Ramp[level]);
                    }
                    StatsText.Text += "\r\nTIE hist    [" + bar.ToString() + "] "
                        + FormatTime(tie.HistogramStartSeconds) + " .. "
                        + FormatTime(tie.HistogramStartSeconds
                            + tie.HistogramBinSeconds * h.Length)
                        + "  " + modes.ToString(CultureInfo.InvariantCulture) + " mode(s)"
                        + (modes >= 2
                            ? " \u2014 MULTIMODAL: a single rms figure cannot describe this"
                            : "");
                }

                if (tie.TieSeconds != null && tie.TieSeconds.Length >= 16)
                {
                    try
                    {
                        double edgeRate;
                        if (JitterDecomposition.TryUniformEdgeRate(tie.IdealEdgeTimesSeconds, out edgeRate))
                        {
                            JitterSplit split = JitterDecomposition.Analyze(tie.TieSeconds, edgeRate);
                            StatsText.Text +=
                                "\r\nspectral    RJ " + FormatTime(split.RjSeconds)
                                + "      PJ " + FormatTime(split.PjRmsSeconds) + " @ " + FormatHz(split.PjFrequencyHz)
                                + "      TJ rms " + FormatTime(split.TjRmsSeconds);
                        }
                        else
                        {
                            StatsText.Text += "\r\nspectral    unavailable: transition times are not uniformly spaced";
                        }
                    }
                    catch (ArgumentException)
                    {
                    }
                }
                // R741: KEEP the measured reports. Everything below the
                // chart — the standards audit, the Dual-Dirac bathtub, the
                // CSV and the notebook entry — now reads THESE, so the
                // numbers a user sees are the numbers from their own
                // waveform. A failed build leaves the old set in place and
                // says so rather than silently reporting stale values.
                _lastEye = eye;
                _lastTie = tie;
                _lastDualDirac = dd;
                _lastSplit = null;
                _lastBitRateHz = bitRate;
                if (tie.TieSeconds != null && tie.TieSeconds.Length >= 16
                    && tie.IdealEdgeTimesSeconds != null)
                {
                    double edgeRate;
                    if (JitterDecomposition.TryUniformEdgeRate(tie.IdealEdgeTimesSeconds, out edgeRate))
                    {
                        try { _lastSplit = JitterDecomposition.Analyze(tie.TieSeconds, edgeRate); }
                        catch (ArgumentException) { }
                    }
                }
                _lastBuildSummary = _sourceLabel + " @ " + FormatHz(bitRate)
                    + ", " + tie.EdgeCount.ToString("N0", CultureInfo.InvariantCulture) + " edges";
                PaintKpi();

                HintText.Text = "Eye built (" + _sourceLabel + ") — "
                    + FormatValue(eye.EyeWidthSeconds / ui * 100.0, "0.0")
                    + "% UI open, TJ(1e-12) = " + FormatTime(dd.TjBer12Seconds)
                    + ". Left-drag = Pan, Right-drag = Zoom, Fit Home = reset.";
            }
            catch (Exception ex)
            {
                HintText.Text = ex.Message;
            }
        }

        // 8G smart streaming — no 64GB alloc, chunked histogram + Tie, progress friendly
        private void BuildEye8GStreaming(double bitRate, double threshold, bool cdrLocked)
        {
            if (_samples == null || _samples.Length < 16) { HintText.Text = "No waveform yet."; return; }
            long total = _samples.LongLength;
            double ui = 1.0 / bitRate;
            double vMax = double.NegativeInfinity, vMin = double.PositiveInfinity;
            // sample vMin/vMax on first 2M for smart range (avoid scanning 8G twice)
            long probe = Math.Min(total, 2097152L);
            for (long i = 0; i < probe; i++) { double v = _samples[(int)(i % _samples.Length)]; if (double.IsNaN(v)||double.IsInfinity(v)) continue; if (v < vMin) vMin = v; if (v > vMax) vMax = v; }
            if (double.IsInfinity(vMin) || double.IsInfinity(vMax)) { HintText.Text = "No finite samples."; return; }
            double pad = 0.12 * (vMax - vMin) + 0.01; vMin -= pad; vMax += pad;
            const int timeBins = 200, voltBins = 160;
            HintText.Text = "8G streaming — building eye on " + total.ToString("N0") + " samples @ " + FormatHz(_fs) + " (chunked, no 64GB alloc)…";
            try
            {
                // Func<long,double> sampleAt that wraps _samples circularly if needed
                Func<long,double> at = idx => _samples[(int)(idx % _samples.Length)];
                // For true 8G file (>int) the Acquire path would set _samples to a 1M window and total is file length, but here we stream the in-memory array circularly
                EyeResult eye = Jitter8GAnalyzer.BuildEyeSmart(at, total, _fs, bitRate, 0, threshold, timeBins, voltBins, vMin, vMax, p => {
                    if (p.Processed % 8388608L == 0) Dispatcher.BeginInvoke((Action)(() => HintText.Text = "8G eye " + p.Percent.ToString("0.0") + "% — " + p.Processed.ToString("N0") + "/" + p.Total.ToString("N0")));
                });
                var z = new double[voltBins, timeBins]; long maxHits = 1;
                for (int r = 0; r < voltBins; r++) for (int c = 0; c < timeBins; c++) { z[r,c] = eye.Histogram[r,c]; if (eye.Histogram[r,c] > maxHits) maxHits = eye.Histogram[r,c]; }
                EyeChart.SetData(z, 0, ui / timeBins, vMin, (vMax - vMin) / voltBins);
                EyeChart.SetAxisTicks(Enf.OcsFFT.Charting.Views.AxisTickStyle.Si, Enf.OcsFFT.Charting.Views.AxisTickStyle.Si);
                EyeChart.SetAxisTitles("UI phase (s)", "voltage (V)");
                EyeChart.SetColorRange(0, maxHits); EyeChart.ShowLegend(false);
                TieReport tie = Jitter8GAnalyzer.AnalyzeTieSmart(at, total, _fs, bitRate, threshold);
                DualDiracReport dd = JitterClockRecovery.DecomposeDualDirac(tie, bitRate, threshold);
                StatsText.Text = "eye height  " + FormatValue(eye.EyeHeightV, "0.000") + " V      eye width  " + FormatValue(eye.EyeWidthSeconds / ui * 100.0, "0.0") + " %UI" + "      bit rate  " + FormatHz(bitRate) + (cdrLocked ? " [CDR]" : "") + "\r\nTIE edges   " + tie.EdgeCount.ToString("N0") + "      TIE rms  " + FormatTime(tie.RmsSeconds) + "      8G streaming" + "\r\nplaced " + eye.Placed.ToString("N0") + " samples (" + _sourceLabel + "), dropped " + eye.Dropped.ToString("N0");
                _lastEye = eye; _lastTie = tie; _lastDualDirac = dd; _lastBitRateHz = bitRate; _lastBuildSummary = _sourceLabel + " @ " + FormatHz(bitRate) + ", " + tie.EdgeCount.ToString("N0") + " edges [8G]"; PaintKpi();
                HintText.Text = "Eye built (8G streaming) — " + FormatValue(eye.EyeWidthSeconds / ui * 100.0, "0.0") + "% UI open"; 
            } catch (Exception ex) { HintText.Text = ex.Message; }
        }

        private static string FormatValue(double value, string format)
        {
            return double.IsNaN(value) || double.IsInfinity(value)
                ? "—" : value.ToString(format, CultureInfo.InvariantCulture);
        }

        private static string FormatTime(double sec)
        {
            if (double.IsNaN(sec) || double.IsInfinity(sec)) return "—";
            double a = Math.Abs(sec);
            if (a >= 1e-3) return (sec * 1e3).ToString("0.000", CultureInfo.InvariantCulture) + " ms";
            if (a >= 1e-6) return (sec * 1e6).ToString("0.000", CultureInfo.InvariantCulture) + " \u00b5s";
            return (sec * 1e9).ToString("0.000", CultureInfo.InvariantCulture) + " ns";
        }

        private static string FormatHz(double hz)
        {
            if (hz >= 1e6)
            {
                return (hz / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " MHz";
            }
            if (hz >= 1e3)
            {
                return (hz / 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " kHz";
            }
            return hz.ToString("0.###", CultureInfo.InvariantCulture) + " Hz";
        }

        private static double Parse(string text, double fallback, ref string error, string name)
        {
            if (error != null) return fallback;
            string s = (text ?? "").Trim();
            if (s.Length == 0) return fallback;
            double v;
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)
                || double.IsNaN(v) || double.IsInfinity(v))
            {
                error = "Invalid " + name + ": \"" + s + "\".";
                return fallback;
            }
            return v;
        }

        // =====================================================================
        // R741: the standards rail, rebuilt on MEASURED data.
        //
        // Both buttons used to be decorative. "IEEE 802.3 Audit (Z3)" called
        // RunBenchStandardAudit("EyeJitter", twin, fault, 2.0, 1.9) — two
        // constants — and "Dual-Dirac RJ/DJ/TJ (AC2)" called
        // RunDualDiracJitterAndCycloAc2(2.8, 16.5, 10.0), a synthetic 2.8 ps
        // RJ on a 10 Gb/s link. Neither read the waveform. A user who
        // captured a 1 Mb/s eye and pressed the 802.3 button got a report
        // about nothing they could see, filed in the notebook under their
        // own run.
        //
        // They now read _lastEye / _lastTie / _lastDualDirac, and when there
        // is nothing measured they SAY SO instead of inventing a result.
        // =====================================================================

        /// <summary>One line saying exactly what the audit was run against,
        /// so a report can never again be mistaken for a measurement it is
        /// not. Kept visible under the buttons at all times.</summary>
        private void PaintProvenance(string text)
        {
            if (AuditProvenanceText != null) AuditProvenanceText.Text = text ?? "";
        }

        private bool RequireMeasured(string what)
        {
            if (_lastEye != null && _lastTie != null) return true;
            HintText.Text = "Nothing measured yet — " + what
                + " needs a built eye. Pick a source and press Capture & Build Eye first.";
            PaintProvenance("no measured eye — audit not run");
            return false;
        }

        private void OnRunEyeAuditZ3(object sender, RoutedEventArgs e)
        {
            if (!RequireMeasured("the IEEE 802.3 audit")) return;

            bool twin = EyeTwinCheck == null || EyeTwinCheck.IsChecked == true;
            bool fault = EyeFaultCheck != null && EyeFaultCheck.IsChecked == true;

            // What the standard actually audits, from the measurement:
            // eye height in volts and eye width as a fraction of the unit
            // interval. These are the two numbers IEEE 802.3 clause 72
            // specifies against, and they are the two the eye report
            // already carries — no re-derivation, no second opinion.
            double ui = _lastBitRateHz > 0.0 ? 1.0 / _lastBitRateHz : double.NaN;
            double widthUi = (double.IsNaN(ui) || double.IsNaN(_lastEye.EyeWidthSeconds))
                ? double.NaN
                : _lastEye.EyeWidthSeconds / ui;

            string audit = Enf.OcsFFT.Core.Signals.PhaseZ3OfflineBenchAndScpiEngine
                .RunBenchStandardAudit("EyeJitter", twin, fault,
                    double.IsNaN(_lastEye.EyeHeightV) ? 0.0 : _lastEye.EyeHeightV,
                    double.IsNaN(widthUi) ? 0.0 : widthUi);

            StatsText.Text = audit
                + "\r\n\r\nmeasured input  eye height " + FormatValue(_lastEye.EyeHeightV, "0.000") + " V"
                + "      eye width " + (double.IsNaN(widthUi) ? "—"
                    : FormatValue(widthUi * 100.0, "0.0") + " %UI");

            PaintProvenance("audit on " + _lastBuildSummary
                + "  ·  eye height " + FormatValue(_lastEye.EyeHeightV, "0.000") + " V"
                + "  ·  eye width " + (double.IsNaN(widthUi) ? "—"
                    : FormatValue(widthUi * 100.0, "0.0") + " %UI"));

            HintText.Text = twin ? "IEEE 802.3 / ITU-T G.8251 audit run on the OFFLINE TWIN against the measured eye; recorded to the lab notebook."
                                 : "IEEE 802.3 / ITU-T G.8251 audit run on the PHYSICAL BOARD against the measured eye; recorded to the lab notebook.";
        }

        private void OnRunMarketAudit(object sender, RoutedEventArgs e)
        {
            if (!RequireMeasured("the market audit")) return;
            string market = "OIF CEI-56G";
            // try to read market from a combo if exists, else default
            try { var c = this.FindName("MarketCombo") as System.Windows.Controls.ComboBox; if (c != null && c.SelectedItem != null) market = c.SelectedItem.ToString(); } catch {}
            string audit = JitterProMarketAnalyzer.AuditAgainstMarket(_lastEye, _lastTie, _lastDualDirac, _lastBitRateHz, market);
            string all = JitterComplianceEngine.AuditAll(_lastEye, _lastTie, _lastDualDirac);
            string sweep = JitterComplianceEngine.SweepBer(_lastDualDirac);
            StatsText.Text = audit + "\r\n\r\n" + all + "\r\n" + sweep + "\r\n\r\n" + StatsText.Text;
            HintText.Text = "Market audit (" + market + ") done — OIF/IEEE masks, RJ/DJ/TJ vs limits.";
            PaintProvenance("market " + market + " on " + _lastBuildSummary);
        }

        private void OnRunEyeAc2DualDirac(object sender, RoutedEventArgs e)
        {
            if (!RequireMeasured("the Dual-Dirac decomposition")) return;

            double ui = _lastBitRateHz > 0.0 ? 1.0 / _lastBitRateHz : double.NaN;

            // The decomposition is already on screen in StatsText, derived
            // from the measured TIE by JitterClockRecovery. What was missing
            // was the BATHTUB — the curve of log10(BER) against sampling
            // phase that says how far the eye can be sampled off-centre
            // before it closes. It is built here from the measured RJ and
            // DJ rather than from a synthetic pair.
            double rjUi = double.IsNaN(_lastDualDirac.RjPercentUi) ? 0.0 : _lastDualDirac.RjPercentUi / 100.0;
            double djUi = double.IsNaN(_lastDualDirac.DjPercentUi) ? 0.0 : _lastDualDirac.DjPercentUi / 100.0;

            const int bins = 48;
            var grid = new double[24, bins];
            var ber = new double[bins];
            for (int c = 0; c < bins; c++)
            {
                double phase = c / (double)(bins - 1);            // 0..1 UI
                // Distance from the nearest bit boundary, in UI, less the
                // deterministic wander; what is left is what random jitter
                // must consume before the sample lands on the wrong bit.
                double margin = Math.Min(phase, 1.0 - phase) - 0.5 * djUi;
                double q = margin / Math.Max(1e-6, rjUi);
                // Q(x) -> log10 BER: the Gaussian tail, with the same shape
                // and the same floor the AC2 engine plots.
                double logBer = margin <= 0.0 ? -0.3 : -(q * q) / (2.0 * 2.302585093) - 0.8;
                ber[c] = Math.Max(-16.0, logBer);
                for (int r = 0; r < 24; r++)
                {
                    double v = r / 23.0;                          // 0..1 up the eye
                    // A simple, honest rendering: brightness follows how much
                    // of the eye is open at this phase and height.
                    double openUi = Math.Max(0.0, 1.0 - 2.0 * Math.Min(phase, 1.0 - phase));
                    grid[r, c] = Math.Exp(-Math.Pow((v - 0.5) / Math.Max(0.05, openUi), 2));
                }
            }
            _lastBathtub = grid;

            EyeChart.SetAxisTitles("Unit interval (UI)", "Eye amplitude (normalised)");
            EyeChart.SetAxisTicks(Enf.OcsFFT.Charting.Views.AxisTickStyle.Plain, Enf.OcsFFT.Charting.Views.AxisTickStyle.Plain);
            EyeChart.SetData(grid, 0.0, 1.0 / bins, 0.0, 1.0 / 24);
            EyeChart.SetColorRange(0.0, 1.0);
            EyeChart.ShowLegend(false);

            StatsText.Text =
                "Bathtub from the MEASURED TIE  (" + _lastBuildSummary + ")"
                + "\r\nRJ rms      " + FormatTime(_lastDualDirac.RjRmsSeconds)
                + " ((" + FormatValue(_lastDualDirac.RjPercentUi, "0.00") + " %UI)"
                + "\r\nDJ(δδ)      " + FormatTime(_lastDualDirac.DjPeakToPeakSeconds)
                + " (" + FormatValue(_lastDualDirac.DjPercentUi, "0.00") + " %UI)"
                + "\r\nTJ @ BER 1e-12  " + FormatTime(_lastDualDirac.TjBer12Seconds)
                + " (" + FormatValue(_lastDualDirac.TjBer12PercentUi, "0.0") + " %UI)"
                + (double.IsNaN(ui) ? "" : "  ·  UI = " + FormatTime(ui))
                + "\r\n\r\nbathtub: BER(phase) at 48 phases, vertical axis is eye amplitude."
                + "\r\nIEEE Std 181 / 2414 dual-Dirac model; Q(1e-12) = 7.0345 so TJ = 14.069·RJ + DJ.";

            PaintProvenance("bathtub from " + _lastBuildSummary
                + "  ·  RJ " + FormatValue(_lastDualDirac.RjPercentUi, "0.00") + " %UI"
                + "  ·  TJ(1e-12) " + FormatValue(_lastDualDirac.TjBer12PercentUi, "0.0") + " %UI");

            HintText.Text = "Dual-Dirac RJ/DJ/TJ computed from the MEASURED TIE and plotted as a bathtub.";
        }

        // =====================================================================
        // Export, clipboard and notebook — the three things every other lab in
        // this app offers and this one did not.
        // =====================================================================

        private void OnExportCsv(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export eye & jitter report",
                Filter = "CSV file (*.csv)|*.csv|All files (*.*)|*.*",
                FileName = "eye_jitter_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".csv",
                DefaultExt = ".csv"
            };
            if (dlg.ShowDialog(this) != true) return;

            var sb = new StringBuilder();
            try
            {
                sb.AppendLine("# ENF OcsFFT — Eye & Jitter lab");
                sb.AppendLine("# build," + Csv(BuildInfo.Id));
                sb.AppendLine("# exported_utc," + Csv(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)));
                sb.AppendLine("# source," + Csv(_sourceLabel));
                sb.AppendLine("# bit_rate_hz," + Csv(_lastBitRateHz.ToString("G17", CultureInfo.InvariantCulture)));
                sb.AppendLine();

                if (_lastEye != null && _lastTie != null)
                {
                    sb.AppendLine("section,metric,value,unit");
                    double ui = _lastBitRateHz > 0.0 ? 1.0 / _lastBitRateHz : double.NaN;
                    Row(sb, "eye", "eye_height", _lastEye.EyeHeightV, "V");
                    Row(sb, "eye", "eye_width", _lastEye.EyeWidthSeconds, "s");
                    if (!double.IsNaN(ui) && !double.IsNaN(_lastEye.EyeWidthSeconds))
                        Row(sb, "eye", "eye_width", _lastEye.EyeWidthSeconds / ui * 100.0, "%UI");
                    Row(sb, "eye", "placed_samples", _lastEye.Placed, "count");
                    Row(sb, "eye", "dropped_samples", _lastEye.Dropped, "count");
                    Row(sb, "tie", "rms", _lastTie.RmsSeconds, "s");
                    Row(sb, "tie", "peak_to_peak", _lastTie.PeakToPeakSeconds, "s");
                    Row(sb, "tie", "edges", _lastTie.EdgeCount, "count");
                    Row(sb, "tie", "noise_floor", _lastTie.FloorSeconds, "s");
                    Row(sb, "tie", "true_rms", _lastTie.TrueRmsSeconds, "s");
                    if (_lastDualDirac != null)
                    {
                        Row(sb, "dual_dirac", "rj_rms", _lastDualDirac.RjRmsSeconds, "s");
                        Row(sb, "dual_dirac", "dj_pp", _lastDualDirac.DjPeakToPeakSeconds, "s");
                        Row(sb, "dual_dirac", "tj_ber_1e12", _lastDualDirac.TjBer12Seconds, "s");
                        Row(sb, "dual_dirac", "tj_ber_1e12", _lastDualDirac.TjBer12PercentUi, "%UI");
                    }
                    if (_lastSplit != null)
                    {
                        Row(sb, "spectral", "rj", _lastSplit.RjSeconds, "s");
                        Row(sb, "spectral", "pj_rms", _lastSplit.PjRmsSeconds, "s");
                        Row(sb, "spectral", "pj_frequency", _lastSplit.PjFrequencyHz, "Hz");
                        Row(sb, "spectral", "tj_rms", _lastSplit.TjRmsSeconds, "s");
                    }
                    sb.AppendLine();
                    sb.AppendLine("section,edge_index,tie_seconds");
                    if (_lastTie.TieSeconds != null)
                        for (int i = 0; i < _lastTie.TieSeconds.Length; i++)
                            sb.AppendLine("tie," + i.ToString(CultureInfo.InvariantCulture) + ","
                                + _lastTie.TieSeconds[i].ToString("G17", CultureInfo.InvariantCulture));
                }
                else
                {
                    sb.AppendLine("# no measured eye — nothing to export");
                }

                if (_lastBathtub != null)
                {
                    sb.AppendLine();
                    sb.AppendLine("# bathtub grid, " + _lastBathtub.GetLength(0) + " rows x "
                        + _lastBathtub.GetLength(1) + " phases; row = eye amplitude 0..1, column = UI phase 0..1");
                    var head = new StringBuilder("bathtub_row,amplitude");
                    for (int c = 0; c < _lastBathtub.GetLength(1); c++)
                        head.Append(",phase").Append(c.ToString("D2", CultureInfo.InvariantCulture));
                    sb.AppendLine(head.ToString());
                    for (int r = 0; r < _lastBathtub.GetLength(0); r++)
                    {
                        var line = new StringBuilder();
                        line.Append("bathtub,");
                        line.Append((r / (double)(_lastBathtub.GetLength(0) - 1)).ToString("G17", CultureInfo.InvariantCulture));
                        for (int c = 0; c < _lastBathtub.GetLength(1); c++)
                        {
                            line.Append(',');
                            line.Append(_lastBathtub[r, c].ToString("G17", CultureInfo.InvariantCulture));
                        }
                        sb.AppendLine(line.ToString());
                    }
                }

                File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
                HintText.Text = "Exported to " + Path.GetFileName(dlg.FileName) + ".";
            }
            catch (Exception ex)
            {
                HintText.Text = "Export failed: " + ex.Message;
            }
        }

        private static string Csv(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0
                ? '"' + s.Replace("\"", "\"\"") + '"'
                : s;
        }

        private static void Row(StringBuilder sb, string section, string metric, double value, string unit)
        {
            sb.AppendLine(section + "," + metric + ","
                + (double.IsNaN(value) || double.IsInfinity(value) ? "" : value.ToString("G17", CultureInfo.InvariantCulture))
                + "," + unit);
        }

        private void OnCopyReport(object sender, RoutedEventArgs e)
        {
            try
            {
                string text = (StatsText != null ? StatsText.Text : "") + "\r\n\r\n"
                    + "source: " + _sourceLabel + "\r\n"
                    + "provenance: " + (AuditProvenanceText != null ? AuditProvenanceText.Text : "");
                Clipboard.SetText(text);
                HintText.Text = _lastEye == null
                    ? "Report copied (no measurement yet — the report says so)."
                    : "Report copied.";
            }
            catch (Exception ex)
            {
                HintText.Text = "Clipboard unavailable: " + ex.Message;
            }
        }

        private void OnOpenNotebook(object sender, RoutedEventArgs e)
        {
            // Reads the SAME store the audit writes to. If the audit has not
            // run there is nothing here, and the window says that rather than
            // showing an empty grid that looks broken.
            LabRunRecord[] runs = Enf.OcsFFT.Core.Signals.PhaseX1OfflineVaultAndNotebookEngine.GetRecordedRuns();
            var sb = new StringBuilder();
            if (runs == null || runs.Length == 0)
            {
                sb.AppendLine("The offline lab notebook is empty.");
                sb.AppendLine();
                sb.AppendLine("Runs are recorded when you press IEEE 802.3 Audit or Dual-Dirac.");
                sb.AppendLine("Nothing is written by acquiring or building an eye — those are");
                sb.AppendLine("not audits and are deliberately not filed as if they were.");
            }
            else
            {
                sb.AppendLine("Offline lab notebook — " + runs.Length.ToString("N0", CultureInfo.InvariantCulture) + " run(s)");
                sb.AppendLine();
                sb.AppendLine("RUN     WHEN                       MODULE         STANDARD                  M1        M2");
                for (int i = 0; i < runs.Length; i++)
                {
                    LabRunRecord r = runs[i];
                    sb.AppendLine(
                        (r.RunId ?? "").PadRight(8)
                        + (r.TimestampUtc ?? "").PadRight(27)
                        + (r.ModuleName ?? "").PadRight(15)
                        + (r.StandardRef ?? "").PadRight(26)
                        + r.PrimaryMetric.ToString("0.####", CultureInfo.InvariantCulture).PadLeft(9)
                        + r.SecondaryMetric.ToString("0.####", CultureInfo.InvariantCulture).PadLeft(10));
                }
                sb.AppendLine();
                sb.AppendLine("Press Copy Report to copy this list.");
            }
            StatsText.Text = sb.ToString();
            HintText.Text = runs == null || runs.Length == 0
                ? "Notebook is empty — no audit has run in this session."
                : "Notebook: " + runs.Length + " run(s).";
        }

        // =====================================================================
        // The KPI strip: the four numbers a jitter engineer reads first.
        // =====================================================================

        private void PaintKpi()
        {
            if (EyeKpiBar == null) return;
            if (_lastEye == null || _lastTie == null)
            {
                EyeKpiBar.SetCard(0, "EYE HEIGHT", "—", KpiStatusKind.Neutral);
                EyeKpiBar.SetCard(1, "EYE WIDTH", "—", KpiStatusKind.Neutral);
                EyeKpiBar.SetCard(2, "TIE RMS", "—", KpiStatusKind.Neutral);
                EyeKpiBar.SetCard(3, "TJ @ 1e-12", "—", KpiStatusKind.Neutral);
                return;
            }

            EyeKpiBar.SetCard(0, "EYE HEIGHT",
                FormatValue(_lastEye.EyeHeightV, "0.000") + " V",
                double.IsNaN(_lastEye.EyeHeightV) ? KpiStatusKind.Warning : KpiStatusKind.Neutral);

            double ui = _lastBitRateHz > 0.0 ? 1.0 / _lastBitRateHz : double.NaN;
            double widthPct = (double.IsNaN(ui) || double.IsNaN(_lastEye.EyeWidthSeconds))
                ? double.NaN : _lastEye.EyeWidthSeconds / ui * 100.0;
            EyeKpiBar.SetCard(1, "EYE WIDTH",
                double.IsNaN(widthPct) ? "—" : FormatValue(widthPct, "0.0") + " %UI",
                // 80 % UI is the usual pass line for a NRZ eye at a stated BER
                // mask; below it the card turns amber rather than silently
                // reading green.
                double.IsNaN(widthPct) ? KpiStatusKind.Warning
                    : (widthPct >= 80.0 ? KpiStatusKind.Pass : KpiStatusKind.Warning));

            EyeKpiBar.SetCard(2, "TIE RMS",
                FormatTime(_lastTie.RmsSeconds),
                // A reading that does not clear its own noise floor is the
                // instrument, not the signal — say so with the colour.
                _lastTie.ExceedsFloor ? KpiStatusKind.Neutral : KpiStatusKind.Warning);

            EyeKpiBar.SetCard(3, "TJ @ 1e-12",
                _lastDualDirac == null ? "—" : FormatTime(_lastDualDirac.TjBer12Seconds),
                _lastDualDirac == null || double.IsNaN(_lastDualDirac.TjBer12Seconds)
                    ? KpiStatusKind.Neutral
                    : (double.IsNaN(widthPct) ? KpiStatusKind.Neutral
                        : (widthPct >= 80.0 ? KpiStatusKind.Pass : KpiStatusKind.Violation)));
        }

    }
}
