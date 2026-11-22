// R183 (S8) + R185: Eye, CDR & Dual-Dirac Jitter Analyzer window — the UI face
// of Core's JitterAnalysis (EyeDiagram + TieAnalysis + JitterDecomposition +
// JitterClockRecovery). Supports Demo PRBS, .enfcap files, Live Scope Tap
// (CH1..CH4), and STM32H743 Port H Digital (D0..D6) with interactive heatmap
// pan/zoom (Left-drag = Pan, Right-drag = Zoom).

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Services;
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
        private string _sourceLabel = "demo PRBS";
        // Keep the last accepted file separate from demo/live buffers. A
        // failed file-open invalidates this slot before any analysis can run.
        private double[] _fileSamples;
        private double _fileSampleRateHz;
        private string _fileSourceLabel;
        private ScopeTapHub.Tap _liveTap;

        public EyeJitterWindow()
        {
            InitializeComponent();

            // R199 (wave 2): SI ticks on both axes + R185 interactive mouse navigation
            EyeChart.SetAxisTicks(AxisTickStyle.Si, AxisTickStyle.Si);
            EyeChart.EnableInteractiveNavigation(true);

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
                long endWritten;
                long subscriptionEpoch = ScopeTapHub.MsoSubscriptionEpoch;
                int got = ScopeTapHub.Channels[ch].SnapshotLatestForMeasurement(buf, hdr, out endWritten);
                if (!ReferenceEquals(hdr, ScopeTapHub.Current)
                    || subscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch)
                {
                    failReason = "Scope Tap changed while copying; retry the capture.";
                    return false;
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
                _fs = hdr.SampleRateHz;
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

                    var wave = new double[rec.Words.Length];
                    for (int i = 0; i < rec.Words.Length; i++)
                    {
                        wave[i] = (rec.Words[i] & mask) != 0 ? 3.3 : 0.0;
                    }
                    // These are sampled logic levels, not an analog edge
                    // waveform. Keep every code: smoothing can erase narrow
                    // pulses or move a threshold crossing and fake jitter.
                    _samples = wave;
                    _fs = rec.ActualRateHz > 0 ? rec.ActualRateHz : askRate;
                    _sourceLabel = "STM32H743 Port H D" + laneIdx.ToString(CultureInfo.InvariantCulture) + " @ " + FormatHz(_fs)
                        + " (sampled logic levels; no analog edge shape)";
                    return true;
                }
                catch (Exception ex)
                {
                    failReason = "Port H capture failed: " + ex.Message;
                    return false;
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
            if (_samples == null || _samples.Length < 16)
            {
                HintText.Text = "No waveform yet — pick a source and click Capture & Build Eye.";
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

        private void OnRunEyeAuditZ3(object sender, RoutedEventArgs e)
        {
            bool twin = EyeTwinCheck == null || EyeTwinCheck.IsChecked == true;
            bool fault = EyeFaultCheck != null && EyeFaultCheck.IsChecked == true;
            double j = 2.0;
            double.TryParse(JitterBox.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out j);
            string audit = Enf.OcsFFT.Core.Signals.PhaseZ3OfflineBenchAndScpiEngine.RunBenchStandardAudit("EyeJitter", twin, fault, j, 1.0 - j * 0.05);
            StatsText.Text = audit;
            HintText.Text = "IEEE 802.3 / ITU-T G.8251 Eye Audit recorded to Offline Lab Notebook.";
        }

        private void OnRunEyeAc2DualDirac(object sender, RoutedEventArgs e)
        {
            Enf.OcsFFT.Core.Signals.DualDiracJitterAndCycloAc2Result res = Enf.OcsFFT.Core.Signals.DspPhaseAC2Engine.RunDualDiracJitterAndCycloAc2(2.8, 16.5, 10.0);
            int rows = 24;
            int cols = Math.Min(48, res.BathtubLogBer.Length);
            var eyeGrid = new double[rows, cols];
            for (int r = 0; r < rows; r++)
            {
                double vNorm = -1.0 + 2.0 * r / (double)(rows - 1);
                for (int c = 0; c < cols; c++)
                {
                    double open = Math.Max(0.1, (-res.BathtubLogBer[c]) / 12.0);
                    double ideal = Math.Sin(Math.PI * c / (double)Math.Max(1, cols - 1)) * 0.8 * open;
                    eyeGrid[r, c] = Math.Exp(-Math.Pow((Math.Abs(vNorm) - ideal) / 0.14, 2));
                }
            }
            EyeChart.SetAxisTitles("Unit Interval (UI)", "Eye Amplitude (V)");
            EyeChart.SetData(eyeGrid, 0.0, 1.0 / cols, -1.0, 2.0 / rows);
            StatsText.Text = res.Summary;
            HintText.Text = "AC2 IEEE 2414 / 181 Dual-Dirac Jitter Decomposition (RJ, DJ, TJ @ BER=1e-12) rendered.";
        }
    }
}
