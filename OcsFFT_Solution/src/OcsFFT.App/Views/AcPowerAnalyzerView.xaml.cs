// =====================================================================
// ENF OcsFFT — App / Views / AcPowerAnalyzerView.xaml.cs
// ---------------------------------------------------------------------------
// R131 (E4.1, the Power pack): the single-phase AC power analyzer — the
// R129/R130 core made visible: the P/Q/S/PF readout (true PF kept apart
// from DPF), the PHASOR at the fundamental (V is the reference; I drawn
// at phi — a lagging current hangs below the axis, inductive), the per-order
// harmonics table and the compliance gates (IEC 61000-3-2 Class A/B,
// the THD limit). English-only product (R110).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Power;

namespace Enf.OcsFFT.App.Views
{
    public partial class AcPowerAnalyzerView : UserControl
    {
        private const int MaxOrder = 20;

        private CaptureData _voltageCapture;
        private CaptureData _currentCapture;
        private PowerMetrics _metrics;
        private bool _viewReady;
        // UI-thread-owned identity; workers only use the captured token. A
        // retired job is disposed by its own continuation, never by Cancel.
        private CancellationTokenSource _switchingJob;
        private CancellationTokenSource _analysisJob;
        private CancellationTokenSource _loadJob;
        // Capture loading, AC spectra and manual switching integration share
        // one worker per window. This is not a global RAM or latency bound.
        private readonly SemaphoreSlim _powerWorkGate = new SemaphoreSlim(1, 1);
        private int _liveGeneration;
        private bool _switchingClosed;
        private Window _hostWindow;

        public AcPowerAnalyzerView()
        {
            InitializeComponent();
            PowerLabWaveformPlot.Configure(LiveWaveformChart, 2);
            LiveWaveformZoomBar.Target = LiveWaveformChart;
            _viewReady = true;
            Loaded += OnPowerAnalyzerLoaded;
        }

        public PowerStreamConfiguration CreateLiveSummaryConfiguration(
            int voltageScopeChannel, int currentScopeChannel,
            double voltsPerUnit, double ampsPerUnit)
        {
            return new PowerStreamConfiguration(voltageScopeChannel,
                currentScopeChannel, voltsPerUnit, ampsPerUnit);
        }

        public Action<PlanarLiveReadBlock> CreateLiveBlockHandler(
            int voltageScopeChannel, int currentScopeChannel,
            double voltsPerUnit, double ampsPerUnit)
        {
            var configuration = PowerLaboratoryStreamConfiguration.ForAcPower(
                voltageScopeChannel, currentScopeChannel, voltsPerUnit,
                ampsPerUnit, 16384, MaxOrder);
            var processor = new PowerLaboratoryStreamProcessor(configuration);
            int generation = Interlocked.Increment(ref _liveGeneration);
            PowerLabWaveformPlot.Clear(LiveWaveformChart, 2);
            LiveAcText.Text = "Starting a 16,384-sample contiguous live AC window. Frequency and harmonic resolution depend on acquired rate and signal; analysis is throttled to at most 10 updates/s.";
            return delegate(PlanarLiveReadBlock block)
            {
                PowerLaboratoryStreamSnapshot result = processor.Process(block);
                if (!result.HasData)
                {
                    if (result.Status != PowerLaboratoryStreamStatus.NoData
                        || result.SegmentBoundary || result.GapDetected || result.GapAfter)
                        PublishLiveAcStatus(result, generation);
                    return;
                }
                PublishLiveAcResult(result, generation);
            };
        }

        public void StopLiveAnalysis(string message)
        {
            Interlocked.Increment(ref _liveGeneration);
            PowerLabWaveformPlot.Clear(LiveWaveformChart, 2);
            if (!string.IsNullOrEmpty(message)) LiveAcText.Text = message;
        }

        private void PublishLiveAcStatus(PowerLaboratoryStreamSnapshot result, int generation)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_switchingClosed || generation != Volatile.Read(ref _liveGeneration)) return;
                PowerLabWaveformPlot.Clear(LiveWaveformChart, 2);
                string note = string.IsNullOrEmpty(result.Message) ? result.Status.ToString() : result.Message;
                LiveAcText.Text = "LIVE HOLD · " + note + " · buffered "
                    + result.BufferedSampleCount.ToString(CultureInfo.InvariantCulture) + "/"
                    + result.WindowSampleCount.ToString(CultureInfo.InvariantCulture)
                    + (result.GapDetected ? " · gap/overflow; no samples bridged" : "");
            }));
        }

        private void PublishLiveAcResult(PowerLaboratoryStreamSnapshot result, int generation)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_switchingClosed || generation != Volatile.Read(ref _liveGeneration)) return;
                // ForAcPower preserves [mapped voltage, mapped current] as signal slots 0 and 1.
                PowerLabWaveformPlot.Render(LiveWaveformChart, result, new[] { 0, 1 });
                PowerMetrics m = result.AcMetrics;
                if (m == null) return;
                bool voltageFundamental = PowerCompliance.HasFundamentalVoltage(m);
                bool currentFundamental = PowerCompliance.HasFundamentalCurrent(m);
                bool hasDisplacementReference = voltageFundamental && currentFundamental;
                bool hasVoltageThd = voltageFundamental && PowerCompliance.HasMeasuredOvertones(m);
                bool hasCurrentThd = currentFundamental && PowerCompliance.HasMeasuredOvertones(m);
                var text = new System.Text.StringBuilder();
                text.Append("CONDITIONAL LIVE · run ").Append(result.RunId.ToString(CultureInfo.InvariantCulture))
                    .Append(" · window [").Append(result.WindowStartSampleIndex.ToString(CultureInfo.InvariantCulture))
                    .Append("..").Append(result.WindowEndSampleIndex.ToString(CultureInfo.InvariantCulture))
                    .Append(") · f0 ").Append(voltageFundamental ? FormatValue(m.FundamentalHz, "Hz") : "n/m")
                    .Append(" · Vrms ").Append(FormatValue(m.Vrms, "V"))
                    .Append(" · Irms ").Append(FormatValue(m.Irms, "A"))
                    .Append(" · P/Q/S ").Append(FormatValue(m.ActiveW, "W"))
                    .Append(" / ").Append(m.ApparentVa > 0.0 ? FormatValue(m.NonActiveVar, "var") : "n/m")
                    .Append(" / ").Append(FormatValue(m.ApparentVa, "VA"))
                    .Append(" · PF/DPF ").Append(m.ApparentVa > 0.0 ? m.PowerFactor.ToString("0.####", CultureInfo.InvariantCulture) : "n/m")
                    .Append(" / ").Append(hasDisplacementReference ? m.DisplacementFactor.ToString("0.####", CultureInfo.InvariantCulture) : "n/m")
                    .Append(" · φ ").Append(hasDisplacementReference ? m.PhaseDeg.ToString("0.##", CultureInfo.InvariantCulture) + "°" : "n/m")
                    .Append(" · THD V/I ").Append(hasVoltageThd ? m.VoltageThdPercent.ToString("0.##", CultureInfo.InvariantCulture) : "n/m")
                    .Append(" / ").Append(hasCurrentThd ? m.CurrentThdPercent.ToString("0.##", CultureInfo.InvariantCulture) : "n/m").Append(" %");
                if (result.SkippedAnalysisWindows > 0)
                    text.Append(" · throttled ").Append(result.SkippedAnalysisWindows.ToString(CultureInfo.InvariantCulture)).Append(" full window(s)");
                if (result.SegmentBoundary) text.Append(" · new segment");
                if (result.GapDetected || result.Overflowed || result.GapAfter)
                    text.Append(" · gap/overflow boundary; window does not cross it");
                if (result.SampleIndexEstimated) text.Append(" · estimated sample index");
                text.AppendLine();
                bool any = false;
                foreach (PowerHarmonicRow row in m.Harmonics)
                {
                    if (!voltageFundamental || !row.IsMeasured) continue;
                    if (any) text.Append("  |  ");
                    text.Append("H").Append(row.Order.ToString(CultureInfo.InvariantCulture)).Append(' ')
                        .Append(FormatValue(row.FrequencyHz, "Hz")).Append(" V=")
                        .Append(FormatValue(row.VoltsRms, "V")).Append(" I=")
                        .Append(FormatValue(row.AmpsRms, "A")).Append(" P=")
                        .Append(FormatValue(row.Watts, "W")).Append(" φ=")
                        .Append(row.PhaseDeg.ToString("0.#", CultureInfo.InvariantCulture)).Append('°');
                    any = true;
                }
                if (!voltageFundamental)
                    text.Append("Harmonics withheld: no measurable voltage fundamental reference.");
                else if (!any)
                    text.Append("No harmonic order is measurable inside this window's Nyquist/bin limits.");
                text.Append(" · bounded ").Append(result.WindowSampleCount.ToString(CultureInfo.InvariantCulture))
                    .Append("-sample window; no samples are retained between windows. Conditional sensor scales are not calibration evidence.");
                LiveAcText.Text = text.ToString();
            }));
        }

        private void OnPowerAnalyzerLoaded(object sender, RoutedEventArgs e)
        {
            Window host = Window.GetWindow(this);
            if (object.ReferenceEquals(host, _hostWindow)) return;
            if (_hostWindow != null) _hostWindow.Closed -= OnPowerAnalyzerHostClosed;
            _hostWindow = host;
            if (_hostWindow != null) _hostWindow.Closed += OnPowerAnalyzerHostClosed;
        }

        private void OnPowerAnalyzerHostClosed(object sender, EventArgs e)
        {
            Window host = _hostWindow;
            _hostWindow = null;
            if (host != null) host.Closed -= OnPowerAnalyzerHostClosed;
            OnPowerAnalyzerClosed(sender, e);
        }

        // ---- loading ------------------------------------------------------

        private async void OnLoadVoltage(object sender, RoutedEventArgs e)
        {
            await LoadCaptureAsync(true);
        }

        private async void OnLoadCurrent(object sender, RoutedEventArgs e)
        {
            await LoadCaptureAsync(false);
        }

        // The dialog and publication stay on the window's UI context. The
        // path is captured before background I/O; a retired job may finish
        // later but cannot replace inputs, results or the current message.
        private async Task LoadCaptureAsync(bool voltage)
        {
            if (_switchingClosed) return;
            RetireLoadJob();
            ClearResult();
            CancellationTokenSource job = null;
            try
            {
                job = new CancellationTokenSource();
                _loadJob = job;
                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Title = voltage ? "Load the VOLTAGE channel" : "Load the CURRENT channel",
                    Filter = "ENF capture (*.enfcap)|*.enfcap|All files (*.*)|*.*"
                };
                Window owner = Window.GetWindow(this);
                bool? accepted = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
                if (_switchingClosed || !object.ReferenceEquals(_loadJob, job)) return;
                if (accepted != true)
                {
                    ClearResult();
                    SetStatus("Load canceled — prior inputs remain; the prior result was cleared.", WarnBrush);
                    return;
                }
                string path = dialog.FileName;
                CancellationToken token = job.Token;
                SetStatus(voltage ? "Loading voltage in the background…" : "Loading current in the background…", WarnBrush);
                CaptureData capture = await Task.Run(delegate
                {
                    _powerWorkGate.Wait(token);
                    try
                    {
                        token.ThrowIfCancellationRequested();
                        return ReadPowerCapture(path, token);
                    }
                    finally { _powerWorkGate.Release(); }
                }, token);
                if (_switchingClosed || !object.ReferenceEquals(_loadJob, job)) return;
                ClearResult();
                AssumeAlignedCheck.IsChecked = false;
                if (voltage) _voltageCapture = capture; else _currentCapture = capture;
                SetStatus(voltage
                    ? "V loaded — " + capture.Samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                        + " samples @ " + FormatValue(capture.SampleRateHz, "Hz")
                        + ". Capture alignment and units are not verified."
                    : "I file loaded — " + capture.Samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                        + " samples @ " + FormatValue(capture.SampleRateHz, "Hz")
                        + ". The current shunt setting is applied at Analyze; alignment and units are not verified.", WarnBrush);
            }
            catch (OperationCanceledException)
            {
                if (!_switchingClosed && job != null && object.ReferenceEquals(_loadJob, job))
                {
                    ClearResult();
                    SetStatus("Load canceled — prior inputs remain; the prior result was cleared.", WarnBrush);
                }
            }
            catch (Exception ex)
            {
                if (_switchingClosed || (job != null && !object.ReferenceEquals(_loadJob, job))) return;
                ClearResult();
                SetStatus("Cannot load — " + ex.Message + " Prior inputs remain; the prior result was cleared.", FailBrush);
            }
            finally
            {
                if (job != null)
                {
                    if (object.ReferenceEquals(_loadJob, job)) _loadJob = null;
                    job.Dispose();
                }
            }
        }

        // The same stream validates the header, full payload and checksum;
        // ledger checks also observe cancellation at entry intervals.
        private static CaptureData ReadPowerCapture(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            CaptureData capture = CaptureFile.LoadBounded(path, CaptureFile.MaxSamples, token);
            token.ThrowIfCancellationRequested();
            PowerCaptureGuard.ValidateCapture(capture, token);
            token.ThrowIfCancellationRequested();
            return capture;
        }

        private void OnCancelLoad(object sender, RoutedEventArgs e)
        {
            if (_switchingClosed || _loadJob == null) return;
            RetireLoadJob();
            ClearResult();
            SetStatus("Load canceled — prior inputs remain; the prior result was cleared.", WarnBrush);
        }

        private void RetireLoadJob()
        {
            CancellationTokenSource retired = _loadJob;
            _loadJob = null;
            if (retired != null) retired.Cancel();
        }

        // ---- analysis -----------------------------------------------------

        private async void OnAnalyze(object sender, RoutedEventArgs e)
        {
            await AnalyzeAcAsync();
        }

        // UI controls and captures are snapshotted here; only the immutable
        // values and stable input references enter the worker. Presentation
        // is allowed only for the still-current job on this UI context.
        private async Task AnalyzeAcAsync()
        {
            if (_switchingClosed) return;
            if (_loadJob != null)
            {
                SetStatus("Wait for the file load or cancel it before AC analysis.", WarnBrush);
                return;
            }
            ClearResult();
            CaptureData voltage = _voltageCapture, current = _currentCapture;
            if (voltage == null || current == null)
            {
                SetStatus("Load BOTH channels first (voltage and current).", FailBrush);
                return;
            }
            CancellationTokenSource job = null;
            try
            {
                // Parse even when limits are disabled: malformed nonblank input
                // must never silently turn a requested limit off.
                double thdLimit = ThdLimit();
                int limitIndex = LimitCombo.SelectedIndex;
                string shuntText = ShuntBox.Text;
                bool alignmentAssumed = AssumeAlignedCheck.IsChecked == true;
                job = new CancellationTokenSource();
                _analysisJob = job;
                CancellationToken cancellationToken = job.Token;
                SetStatus("Analyzing AC in the background…", WarnBrush);
                PowerMetrics result = await Task.Run(delegate
                {
                    _powerWorkGate.Wait(cancellationToken);
                    try
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        return PowerCaptureGuard.AnalyzeAssumingAligned(voltage, current,
                            shuntText, alignmentAssumed, MaxOrder, cancellationToken);
                    }
                    finally { _powerWorkGate.Release(); }
                }, cancellationToken);
                if (_switchingClosed || !object.ReferenceEquals(_analysisJob, job)) return;
                RenderMetrics(result, limitIndex, thdLimit);
                _metrics = result;
                SetStatus("CONDITIONAL — file alignment and units assumed, not verified"
                    + (voltage.Interrupted || current.Interrupted ? "; interrupted stored prefix" : "")
                    + (voltage.Provenance == null || current.Provenance == null ? "; legacy RAW assumed" : "")
                    + ". Fundamental " + (PowerCompliance.HasFundamentalVoltage(result) || PowerCompliance.HasFundamentalCurrent(result)
                        ? FormatValue(result.FundamentalHz, "Hz") : "n/m")
                    + ", P " + FormatValue(result.ActiveW, "W")
                    + ", PF " + (result.ApparentVa > 0 ? result.PowerFactor.ToString("0.####", CultureInfo.InvariantCulture) : "n/m")
                    + (limitIndex > 0 || thdLimit > 0 ? " — comparisons below are not certification." : "."), WarnBrush);
            }
            catch (OperationCanceledException)
            {
                if (!_switchingClosed && job != null && object.ReferenceEquals(_analysisJob, job))
                {
                    ClearAnalysisResult();
                    SetStatus("AC analysis canceled — no result is displayed.", WarnBrush);
                }
            }
            catch (Exception ex)
            {
                if (_switchingClosed || (job != null && !object.ReferenceEquals(_analysisJob, job))) return;
                ClearAnalysisResult();
                SetStatus("INVALID — " + ex.Message + " No result is displayed.", FailBrush);
            }
            finally
            {
                if (job != null)
                {
                    if (object.ReferenceEquals(_analysisJob, job)) _analysisJob = null;
                    job.Dispose();
                }
            }
        }

        private void OnCancelAnalysis(object sender, RoutedEventArgs e)
        {
            if (_analysisJob == null) return;
            ClearAnalysisResult();
            SetStatus("AC analysis canceled — no result is displayed.", WarnBrush);
        }

        private void RetireAnalysisJob()
        {
            CancellationTokenSource retired = _analysisJob;
            _analysisJob = null;
            if (retired != null) retired.Cancel();
        }

        private void OnAnalysisInputChanged(object sender, RoutedEventArgs e)
        {
            if (!_viewReady) return;
            ClearResult();
            SetStatus("Settings changed — Analyze again. Capture alignment remains unverified.", WarnBrush);
        }

        // Only snapshots and presentation touch WPF controls. The worker owns
        // no controls, and at most one worker per window integrates at once.
        private async void OnSwitchingAnalyze(object sender, RoutedEventArgs e)
        {
            await AnalyzeSwitchingAsync();
        }

        private async Task AnalyzeSwitchingAsync()
        {
            if (_switchingClosed) return;
            if (_loadJob != null)
            {
                SwitchingResultText.Text = "Wait for the file load or cancel it before integrating windows.";
                SwitchingResultText.Foreground = WarnBrush;
                return;
            }
            ClearSwitchingResult();
            CaptureData voltage = _voltageCapture, current = _currentCapture;
            if (voltage == null || current == null)
            {
                SwitchingResultText.Text = "INVALID — load both V and I files first.";
                SwitchingResultText.Foreground = FailBrush;
                return;
            }
            CancellationTokenSource job = null;
            try
            {
                var on = new SwitchingSampleWindow(ParseSampleIndex(SwitchOnFirstBox.Text, "ON first"),
                    ParseSampleIndex(SwitchOnLastBox.Text, "ON last"));
                var off = new SwitchingSampleWindow(ParseSampleIndex(SwitchOffFirstBox.Text, "OFF first"),
                    ParseSampleIndex(SwitchOffLastBox.Text, "OFF last"));
                double frequency = PowerCaptureGuard.ParseOptionalPositive(SwitchFrequencyBox.Text, "Repetition frequency");
                int currentOffset = ParseSampleOffset(SwitchDeskewBox.Text);
                string shuntText = ShuntBox.Text;
                bool alignmentAssumed = AssumeAlignedCheck.IsChecked == true;
                job = new CancellationTokenSource();
                _switchingJob = job;
                CancellationToken cancellationToken = job.Token;
                SwitchingResultText.Text = "Integrating selected windows…";
                SwitchingPairResult result = await Task.Run(delegate
                {
                    _powerWorkGate.Wait(cancellationToken);
                    try
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        return SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(
                            voltage, current, shuntText, alignmentAssumed, on, off,
                            frequency == 0.0 ? (double?)null : frequency, currentOffset, cancellationToken);
                    }
                    finally { _powerWorkGate.Release(); }
                }, cancellationToken);
                if (_switchingClosed || !object.ReferenceEquals(_switchingJob, job)) return;
                var text = new System.Text.StringBuilder();
                text.Append("CONDITIONAL — signed sampled-power trapezoids: ON [")
                    .Append(on.FirstIndex).Append("..").Append(on.LastIndex).Append("] ")
                    .Append(FormatSwitchingValue(result.OnWindow.SignedEnergyJoules)).Append(" J; OFF [")
                    .Append(off.FirstIndex).Append("..").Append(off.LastIndex).Append("] ")
                    .Append(FormatSwitchingValue(result.OffWindow.SignedEnergyJoules)).Append(" J; sum ")
                    .Append(FormatSwitchingValue(result.SumSignedEnergyJoules)).Append(" J.");
                if (result.EstimatedRepeatedPowerWatts.HasValue)
                    text.Append(" Repeated-event estimate ").Append(FormatSwitchingValue(result.EstimatedRepeatedPowerWatts.Value))
                        .Append(" W: assumes these two events once per cycle at ")
                        .Append(FormatSwitchingValue(result.AssumedFrequencyHz.Value)).Append(" Hz; excludes conduction and other losses.");
                if (result.OnWindow.HasNegativeSampledPower || result.OffWindow.HasNegativeSampledPower)
                    text.Append(" Negative sampled power is retained, not clamped.");
                if (result.ContainsInterruptedPrefix) text.Append(" Interrupted stored prefix.");
                if (result.LegacyProvenanceAssumed) text.Append(" Legacy RAW assumed.");
                text.Append(" Current offset ").Append(currentOffset).Append(" samples (I aligned[i] = I raw[i + offset]).");
                text.Append(" User-selected labels and boundaries are not verified or standard-defined; alignment, probe deskew, units, calibration and continuity remain unverified.");
                SwitchingResultText.Text = text.ToString();
                SwitchingResultText.Foreground = WarnBrush;
            }
            catch (OperationCanceledException)
            {
                if (!_switchingClosed && job != null && object.ReferenceEquals(_switchingJob, job))
                {
                    SwitchingResultText.Text = "Canceled — no switching-window result is displayed.";
                    SwitchingResultText.Foreground = WarnBrush;
                }
            }
            catch (Exception ex)
            {
                // A failure from an abandoned input must not replace the
                // current result/status either.
                if (_switchingClosed || (job != null && !object.ReferenceEquals(_switchingJob, job))) return;
                SwitchingResultText.Text = "INVALID — " + ex.Message + " No switching-window result is displayed.";
                SwitchingResultText.Foreground = FailBrush;
            }
            finally
            {
                if (job != null)
                {
                    if (object.ReferenceEquals(_switchingJob, job)) _switchingJob = null;
                    job.Dispose();
                }
            }
        }

        private async void OnAutoSwitchingAnalyze(object sender, RoutedEventArgs e)
        {
            await AnalyzeAutoSwitchingAsync();
        }

        // Detection and integration share the manual job identity and work
        // gate. No worker reads WPF controls, and editing any input retires
        // the result, including an already-queued UI continuation.
        private async Task AnalyzeAutoSwitchingAsync()
        {
            if (_switchingClosed) return;
            if (_loadJob != null)
            {
                SwitchingResultText.Text = "Wait for the file load or cancel it before detecting events.";
                SwitchingResultText.Foreground = WarnBrush;
                return;
            }
            ClearSwitchingResult();
            CaptureData voltage = _voltageCapture, current = _currentCapture;
            if (voltage == null || current == null)
            {
                SwitchingResultText.Text = "INVALID — load both V and I files first.";
                SwitchingResultText.Foreground = FailBrush;
                return;
            }
            CancellationTokenSource job = null;
            try
            {
                var onSearch = new SwitchingSampleWindow(ParseSampleIndex(AutoOnFirstBox.Text, "ON search first"),
                    ParseSampleIndex(AutoOnLastBox.Text, "ON search last"));
                var offSearch = new SwitchingSampleWindow(ParseSampleIndex(AutoOffFirstBox.Text, "OFF search first"),
                    ParseSampleIndex(AutoOffLastBox.Text, "OFF search last"));
                double vThreshold = ParseFiniteThreshold(AutoVoltageThresholdBox.Text, "Voltage threshold");
                double iThreshold = ParseFiniteThreshold(AutoCurrentThresholdBox.Text, "Current threshold");
                int currentOffset = ParseSampleOffset(SwitchDeskewBox.Text);
                double frequency = PowerCaptureGuard.ParseOptionalPositive(SwitchFrequencyBox.Text, "Repetition frequency");
                string shuntText = ShuntBox.Text;
                bool alignmentAssumed = AssumeAlignedCheck.IsChecked == true;
                job = new CancellationTokenSource();
                _switchingJob = job;
                CancellationToken token = job.Token;
                SwitchingResultText.Text = "Detecting and integrating threshold windows…";
                SwitchingDetectedPair result = await Task.Run(delegate
                {
                    _powerWorkGate.Wait(token);
                    try
                    {
                        token.ThrowIfCancellationRequested();
                        return SwitchingEventDetection.DetectAndAnalyzeCapturesAssumingAligned(
                            voltage, current, shuntText, alignmentAssumed, onSearch, offSearch,
                            vThreshold, iThreshold, currentOffset,
                            frequency == 0.0 ? (double?)null : frequency, token);
                    }
                    finally { _powerWorkGate.Release(); }
                }, token);
                if (_switchingClosed || !object.ReferenceEquals(_switchingJob, job)) return;
                SwitchingPairResult energy = result.Energy;
                var text = new System.Text.StringBuilder();
                text.Append("CONDITIONAL AUTO — ON window [").Append(result.On.Window.FirstIndex).Append("..")
                    .Append(result.On.Window.LastIndex).Append("] ")
                    .Append(FormatSwitchingValue(energy.OnWindow.SignedEnergyJoules)).Append(" J; I crossing [")
                    .Append(result.On.CurrentCrossingIndex - 1).Append("..").Append(result.On.CurrentCrossingIndex)
                    .Append("], V crossing [").Append(result.On.VoltageCrossingIndex - 1).Append("..")
                    .Append(result.On.VoltageCrossingIndex).Append("]. OFF window [")
                    .Append(result.Off.Window.FirstIndex).Append("..").Append(result.Off.Window.LastIndex).Append("] ")
                    .Append(FormatSwitchingValue(energy.OffWindow.SignedEnergyJoules)).Append(" J; V crossing [")
                    .Append(result.Off.VoltageCrossingIndex - 1).Append("..").Append(result.Off.VoltageCrossingIndex)
                    .Append("], I crossing [").Append(result.Off.CurrentCrossingIndex - 1).Append("..")
                    .Append(result.Off.CurrentCrossingIndex).Append("]. Sum ")
                    .Append(FormatSwitchingValue(energy.SumSignedEnergyJoules)).Append(" J.");
                if (energy.EstimatedRepeatedPowerWatts.HasValue)
                    text.Append(" Repeated-event estimate ").Append(FormatSwitchingValue(energy.EstimatedRepeatedPowerWatts.Value))
                        .Append(" W at assumed ").Append(FormatSwitchingValue(energy.AssumedFrequencyHz.Value))
                        .Append(" Hz; excludes conduction and other losses.");
                if (energy.OnWindow.HasNegativeSampledPower || energy.OffWindow.HasNegativeSampledPower)
                    text.Append(" Negative sampled power is retained, not clamped.");
                if (energy.ContainsInterruptedPrefix) text.Append(" Interrupted stored prefix.");
                if (energy.LegacyProvenanceAssumed) text.Append(" Legacy RAW assumed.");
                text.Append(" Thresholds ").Append(FormatSwitchingValue(vThreshold)).Append(" V / ")
                    .Append(FormatSwitchingValue(iThreshold)).Append(" A; current offset ").Append(currentOffset)
                    .Append(" samples (I aligned[i] = I raw[i + offset]). No interpolation or standard DPT claim; physical alignment, probe deskew, units, calibration and continuity are not verified.");
                SwitchingResultText.Text = text.ToString();
                SwitchingResultText.Foreground = WarnBrush;
            }
            catch (OperationCanceledException)
            {
                if (!_switchingClosed && job != null && object.ReferenceEquals(_switchingJob, job))
                {
                    SwitchingResultText.Text = "Canceled — no switching-window result is displayed.";
                    SwitchingResultText.Foreground = WarnBrush;
                }
            }
            catch (Exception ex)
            {
                if (_switchingClosed || (job != null && !object.ReferenceEquals(_switchingJob, job))) return;
                SwitchingResultText.Text = "INVALID — " + ex.Message + " No switching-window result is displayed.";
                SwitchingResultText.Foreground = FailBrush;
            }
            finally
            {
                if (job != null)
                {
                    if (object.ReferenceEquals(_switchingJob, job)) _switchingJob = null;
                    job.Dispose();
                }
            }
        }

        private void OnCancelSwitching(object sender, RoutedEventArgs e)
        {
            if (_switchingJob == null) return;
            ClearSwitchingResult();
            SwitchingResultText.Text = "Canceled — no switching-window result is displayed.";
        }

        private void OnPowerAnalyzerClosed(object sender, EventArgs e)
        {
            _switchingClosed = true;
            RetireLoadJob();
            RetireAnalysisJob();
            RetireSwitchingJob();
        }

        private void RetireSwitchingJob()
        {
            CancellationTokenSource retired = _switchingJob;
            _switchingJob = null;
            if (retired != null) retired.Cancel();
        }

        private static int ParseSampleIndex(string text, string field)
        {
            int value;
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) || value < 0)
                throw new ArgumentException(field + " must be a nonnegative whole sample index.");
            return value;
        }

        private static int ParseSampleOffset(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0;
            int value;
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                throw new ArgumentException("Current offset must be a signed whole number of samples or blank.");
            return value;
        }

        private static double ParseFiniteThreshold(string text, string field)
        {
            double value;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentException(field + " must be a finite number (use a decimal point).");
            return value;
        }

        private static string FormatSwitchingValue(double value)
        {
            return value.ToString("G6", CultureInfo.InvariantCulture);
        }

        private void OnSwitchingInputChanged(object sender, RoutedEventArgs e)
        {
            if (!_viewReady || SwitchingResultText == null) return;
            ClearSwitchingResult();
        }

        private void ClearSwitchingResult()
        {
            RetireSwitchingJob();
            if (SwitchingResultText == null) return;
            SwitchingResultText.Text = "No current switching-window result.";
            SwitchingResultText.Foreground = WarnBrush;
        }

        private void ClearResult()
        {
            ClearSwitchingResult();
            ClearAnalysisResult();
        }

        private void ClearAnalysisResult()
        {
            RetireAnalysisJob();
            _metrics = null;
            foreach (TextBlock value in new[] { VrmsValue, IrmsValue, PValue, SValue, QValue,
                PfValue, DpfValue, PhiValue, ThdVValue, ThdIValue, F0Value, BlockValue })
                value.Text = "—";
            PhasorCanvas.Children.Clear();
            PhasorCaption.Text = "—";
            HarmonicsList.Items.Clear();
            GateText.Text = "No current result.";
            GateText.Foreground = WarnBrush;
        }

        // ---- rendering ------------------------------------------------------

        private void OnPhasorSizeChanged(object sender, SizeChangedEventArgs e)
        {
            // R132: Canvas children keep their coordinates forever — without
            // this, a resize left the phasor small and off-centre (ENF's
            // screenshot). Every size change re-centres the drawing.
            if (_metrics != null) DrawPhasor(_metrics);
        }

        private void RenderMetrics(PowerMetrics m, int limitIndex, double thdLimit)
        {
            bool vFundamental = PowerCompliance.HasFundamentalVoltage(m);
            bool iFundamental = PowerCompliance.HasFundamentalCurrent(m);
            bool hasPhase = vFundamental && iFundamental;
            VrmsValue.Text = FormatValue(m.Vrms, "V");
            IrmsValue.Text = FormatValue(m.Irms, "A");
            PValue.Text = FormatValue(m.ActiveW, "W");
            SValue.Text = FormatValue(m.ApparentVa, "VA");
            QValue.Text = hasPhase ? FormatValue(m.NonActiveVar, "VAR") : "n/m";
            PfValue.Text = m.ApparentVa > 0 ? m.PowerFactor.ToString("0.####", CultureInfo.InvariantCulture) : "n/m";
            DpfValue.Text = hasPhase ? m.DisplacementFactor.ToString("0.####", CultureInfo.InvariantCulture) : "n/m";
            PhiValue.Text = hasPhase ? m.PhaseDeg.ToString("0.##", CultureInfo.InvariantCulture) : "n/m";
            ThdVValue.Text = PowerCompliance.HasFundamentalVoltage(m) && PowerCompliance.HasMeasuredOvertones(m)
                ? m.VoltageThdPercent.ToString("0.##", CultureInfo.InvariantCulture) + " %" : "n/m";
            ThdIValue.Text = PowerCompliance.HasFundamentalCurrent(m) && PowerCompliance.HasMeasuredOvertones(m)
                ? m.CurrentThdPercent.ToString("0.##", CultureInfo.InvariantCulture) + " %" : "n/m";
            F0Value.Text = vFundamental ? FormatValue(m.FundamentalHz, "Hz")
                : iFundamental ? FormatValue(m.FundamentalHz, "Hz") + " (I reference only)" : "n/m";
            BlockValue.Text = m.SampleCount.ToString("N0", CultureInfo.InvariantCulture)
                + " @ " + FormatValue(m.SampleRateHz, "Hz");
            DrawPhasor(m);
            FillHarmonics(m, limitIndex, thdLimit);
        }

        /// <summary>The phasor at the fundamental: V is the reference
        /// (pointing right); I is drawn at phi — a lagging current hangs
        /// BELOW the axis (inductive). Vector lengths are normalized
        /// (V and I are different units); the values are labeled.</summary>
        private void DrawPhasor(PowerMetrics m)
        {
            PhasorCanvas.Children.Clear();
            double w = PhasorCanvas.ActualWidth, h = PhasorCanvas.ActualHeight;
            if (w < 60 || h < 60) return;
            if (!PowerCompliance.HasFundamentalVoltage(m) || !PowerCompliance.HasFundamentalCurrent(m))
            {
                PhasorCaption.Text = "No measurable fundamental on both channels — no phasor.";
                return;
            }

            double cx = w / 2.0, cy = h / 2.0;
            double radius = Math.Min(w, h) / 2.0 - 34.0;
            if (radius < 40) return;

            // the reference circle + axes
            AddCircle(cx, cy, radius);
            AddLine(cx - radius - 10, cy, cx + radius + 10, cy, AxisBrush, 1.0);
            AddLine(cx, cy - radius - 10, cx, cy + radius + 10, AxisBrush, 1.0);

            // V at 0 deg (the reference), I at phi (canvas y grows downward)
            double length = 0.62 * radius;
            double vTipX = cx + length, vTipY = cy;
            AddArrow(cx, cy, vTipX, vTipY, VoltBrush, 2.4);
            AddLabel(vTipX + 6, vTipY - 20, "V " + FormatValue(m.Harmonics[0].VoltsRms, "V"), VoltBrush);

            double theta = m.PhaseDeg * Math.PI / 180.0;
            double iTipX = cx + length * Math.Cos(theta);
            double iTipY = cy - length * Math.Sin(theta);
            AddArrow(cx, cy, iTipX, iTipY, AmpBrush, 2.4);
            AddLabel(iTipX + 6, iTipY + 8,
                "I " + FormatValue(m.Harmonics[0].AmpsRms, "A")
                + " (" + m.PhaseDeg.ToString("0.#", CultureInfo.InvariantCulture)
                + "\u00b0" + ")", AmpBrush);

            // the angle arc between the two vectors
            double arcRadius = 0.36 * radius;
            var arc = new Polyline { Stroke = AxisBrush, StrokeThickness = 1.2 };
            const int steps = 28;
            for (int i = 0; i <= steps; i++)
            {
                double a = theta * i / steps;
                arc.Points.Add(new Point(cx + arcRadius * Math.Cos(a),
                    cy - arcRadius * Math.Sin(a)));
            }
            PhasorCanvas.Children.Add(arc);
            double mid = theta / 2.0;
            AddLabel(cx + (arcRadius + 12) * Math.Cos(mid) - 12,
                cy - (arcRadius + 12) * Math.Sin(mid),
                Math.Abs(m.PhaseDeg).ToString("0.#", CultureInfo.InvariantCulture) + "\u00b0", AxisBrush);

            double phi = m.PhaseDeg;
            PhasorCaption.Text = phi < -1e-9
                ? "I lags V by " + (-phi).ToString("0.#", CultureInfo.InvariantCulture)
                    + "\u00b0" + " — inductive (Q > 0)"
                : phi > 1e-9
                    ? "I leads V by " + phi.ToString("0.#", CultureInfo.InvariantCulture)
                        + "\u00b0" + " — capacitive (Q < 0)"
                    : "I is in phase with V — resistive (Q = 0)";
        }

        private void FillHarmonics(PowerMetrics m, int limitIndex, double thdLimit)
        {
            HarmonicGateResult gate = null;
            HarmonicLimitTable table = null;
            string gateName = null;
            string gateRefusal = null;
            if (limitIndex == 1) table = HarmonicLimitTable.Iec61000_3_2_ClassA(230.0);
            else if (limitIndex == 2) table = HarmonicLimitTable.Iec61000_3_2_ClassB(230.0);
            if (table != null)
            {
                gate = PowerCompliance.EvaluateCurrent(m, table);
                gateName = table.Name;
            }
            else if (limitIndex == 3 || limitIndex == 4)
            {
                // R135: Class C/D limits are MEASUREMENT-RELATIVE (percent
                // of the fundamental current / mA per watt). An honest
                // refusal (no fundamental; active power outside 75..600 W)
                // is reported in the gate line \u2014 never a silent pass.
                try
                {
                    if (limitIndex == 3)
                    {
                        gate = PowerCompliance.EvaluateClassC(m);
                        gateName = "IEC 61000-3-2 Class C (lighting)";
                    }
                    else
                    {
                        gate = PowerCompliance.EvaluateClassD(m);
                        gateName = "IEC 61000-3-2 Class D (75-600 W)";
                    }
                }
                catch (Exception ex)
                {
                    gateRefusal = ex.Message;
                }
            }
            var verdictByOrder = new Dictionary<int, HarmonicVerdict>();
            if (gate != null)
            {
                foreach (HarmonicVerdict verdict in gate.Verdicts)
                {
                    verdictByOrder[verdict.Order] = verdict;
                }
            }

            HarmonicsList.Items.Clear();
            string none = "—";
            foreach (PowerHarmonicRow row in m.Harmonics)
            {
                HarmonicVerdict verdict;
                string limit = none, verdictText = none;
                if (gate != null && verdictByOrder.TryGetValue(row.Order, out verdict))
                {
                    limit = verdict.Limit.ToString("0.###", CultureInfo.InvariantCulture);
                    verdictText = verdict.Status == LimitStatus.Pass ? "PASS"
                        : verdict.Status == LimitStatus.Fail ? "FAIL" : "n/m";
                }
                HarmonicsList.Items.Add(new HarmonicRow
                {
                    Order = row.Order.ToString(CultureInfo.InvariantCulture),
                    F = m.FundamentalHz > 0 ? row.FrequencyHz.ToString("0.##", CultureInfo.InvariantCulture) : none,
                    V = row.IsMeasured ? FormatValue(row.VoltsRms, "V") : "n/m",
                    I = row.IsMeasured ? FormatValue(row.AmpsRms, "A") : "n/m",
                    W = row.IsMeasured ? FormatValue(row.Watts, "W") : "n/m",
                    Phase = row.IsMeasured && row.VoltsRms > PowerCompliance.FundamentalFloorFraction * m.Vrms
                        && row.AmpsRms > PowerCompliance.FundamentalFloorFraction * m.Irms
                        ? row.PhaseDeg.ToString("0.#", CultureInfo.InvariantCulture) : "n/m",
                    Limit = limit,
                    Verdict = verdictText
                });
            }

            // the gate summary line
            var summary = new System.Text.StringBuilder();
            bool pass = true, incomplete = false;
            if (gateRefusal != null)
            {
                GateText.Text = "Conditional comparison (not certification): INVALID — " + gateRefusal;
                GateText.Foreground = FailBrush;
                return;   // the per-order table above stays visible
            }
            if (gate != null)
            {
                int unmeasured = 0;
                foreach (HarmonicVerdict verdict in gate.Verdicts)
                    if (verdict.Status == LimitStatus.NotMeasured) unmeasured++;
                incomplete = unmeasured > 0;
                summary.Append(!gate.Passed ? "FAIL" : incomplete ? "INCOMPLETE" : "PASS")
                    .Append(" — ").Append(gateName).Append(": ");
                if (!gate.Passed)
                {
                    pass = false;
                    summary.Append(gate.FailingCount + " measured order(s) over limit, first H"
                        + gate.FirstFailingOrder + ".");
                }
                else if (incomplete)
                    summary.Append(unmeasured + " order(s) not measured; no overall PASS.");
                else
                    summary.Append("every listed order was measured within its limit.");
            }
            if (thdLimit > 0)
            {
                if (summary.Length > 0) summary.Append("  |  ");
                LimitStatus status = PowerCompliance.EvaluateCurrentThd(m, thdLimit);
                summary.Append("Partial THD I (in-band through H20) ")
                    .Append(status == LimitStatus.NotMeasured ? "n/m" : m.CurrentThdPercent.ToString("0.##", CultureInfo.InvariantCulture) + " %")
                    .Append(" vs ").Append(thdLimit.ToString("0.##", CultureInfo.InvariantCulture))
                    .Append(" % limit: ");
                if (status == LimitStatus.NotMeasured)
                {
                    incomplete = true;
                    summary.Append("no usable fundamental or overtone — no verdict.");
                }
                else if (status == LimitStatus.Pass)
                {
                    summary.Append("PASS.");
                }
                else
                {
                    pass = false;
                    summary.Append("FAIL.");
                }
            }
            GateText.Text = "Conditional comparison (not certification): " + (summary.Length > 0 ? summary.ToString() : "Limits off.");
            GateText.Foreground = !pass ? FailBrush : incomplete ? WarnBrush
                : summary.Length == 0 ? GateText.Foreground : PassBrush;
        }

        private double ThdLimit()
        {
            return PowerCaptureGuard.ParseOptionalPositive(ThdLimitBox.Text, "THD limit");
        }

        // ---- phasor drawing helpers ------------------------------------------

        private void AddCircle(double cx, double cy, double radius)
        {
            var circle = new Ellipse
            {
                Width = 2 * radius, Height = 2 * radius,
                Stroke = AxisBrush, StrokeThickness = 1.0
            };
            PhasorCanvas.Children.Add(circle);
            Canvas.SetLeft(circle, cx - radius);
            Canvas.SetTop(circle, cy - radius);
        }

        private void AddLine(double x1, double y1, double x2, double y2,
            SolidColorBrush brush, double thickness)
        {
            PhasorCanvas.Children.Add(new Line
            {
                X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
                Stroke = brush, StrokeThickness = thickness
            });
        }

        private void AddArrow(double x1, double y1, double x2, double y2,
            SolidColorBrush brush, double thickness)
        {
            AddLine(x1, y1, x2, y2, brush, thickness);
            double angle = Math.Atan2(y2 - y1, x2 - x1);
            const double head = 11.0;
            const double spread = 0.46;
            AddLine(x2, y2, x2 - head * Math.Cos(angle - spread),
                y2 - head * Math.Sin(angle - spread), brush, thickness);
            AddLine(x2, y2, x2 - head * Math.Cos(angle + spread),
                y2 - head * Math.Sin(angle + spread), brush, thickness);
        }

        private void AddLabel(double x, double y, string text, SolidColorBrush brush)
        {
            var label = new TextBlock { Text = text, FontSize = 11.5, Foreground = brush };
            PhasorCanvas.Children.Add(label);
            Canvas.SetLeft(label, x);
            Canvas.SetTop(label, y);
        }

        // ---- formatting + status ----------------------------------------------

        /// <summary>Adaptive engineering format: 12.3 uA, 1.04 mA, 405.9 uJ ...</summary>
        private static string FormatValue(double value, string unit)
        {
            if (double.IsInfinity(value)) return "\u221e";
            double abs = Math.Abs(value);
            if (abs != 0 && abs < 1e-6) return (value * 1e9).ToString("0.##", CultureInfo.InvariantCulture) + " n" + unit;
            if (abs != 0 && abs < 1e-3) return (value * 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " u" + unit;
            if (abs < 1.0) return (value * 1e3).ToString("0.##", CultureInfo.InvariantCulture) + " m" + unit;
            if (abs < 1e6) return value.ToString("0.##", CultureInfo.InvariantCulture) + " " + unit;
            return (value / 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " M" + unit;
        }

        private void SetStatus(string text, SolidColorBrush brush)
        {
            StatusText.Text = text;
            StatusText.Foreground = brush ?? StatusText.Foreground;
        }

        private static readonly SolidColorBrush WarnBrush = MakeBrush(0x9A, 0x4B, 0x00);
        private static readonly SolidColorBrush PassBrush = MakeBrush(0x1B, 0x5E, 0x20);
        private static readonly SolidColorBrush FailBrush = MakeBrush(0xB7, 0x1C, 0x1C);
        private static readonly SolidColorBrush VoltBrush = MakeBrush(0x15, 0x65, 0xC0);
        private static readonly SolidColorBrush AmpBrush = MakeBrush(0xE6, 0x51, 0x00);
        private static readonly SolidColorBrush AxisBrush = MakeBrush(0x90, 0x90, 0x90);

        private static SolidColorBrush MakeBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        /// <summary>One harmonics row (property names bind the GridView).</summary>
        private sealed class HarmonicRow
        {
            public string Order { get; set; }
            public string F { get; set; }
            public string V { get; set; }
            public string I { get; set; }
            public string W { get; set; }
            public string Phase { get; set; }
            public string Limit { get; set; }
            public string Verdict { get; set; }
        }

        private void OnRunPowerSvpwmZ3(object sender, RoutedEventArgs e)
        {
            bool twin = PowTwinCheck == null || PowTwinCheck.IsChecked == true;
            bool fault = PowFaultCheck != null && PowFaultCheck.IsChecked == true;
            Enf.OcsFFT.Core.Signals.SemiconductorCurveAndSvpwmResult sv = Enf.OcsFFT.Core.Signals.DspPhaseZ1ResearchEngine.RunCurveTracerAndSvpwmZ1(0, fault ? 125.0 : 45.0, fault ? 1.12 : 0.90);
            StatusText.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture, "[{0}] {1}", twin ? "Offline Twin" : "Hardware", sv.Summary);
            Enf.OcsFFT.Core.Signals.PhaseZ3OfflineBenchAndScpiEngine.RunBenchStandardAudit("PowerAnalyzer", twin, fault, sv.Ieee519ThdPct, sv.DiffPairCmrrDb);
        }

        private void OnRunPwrAb3Converter(object sender, RoutedEventArgs e)
        {
            bool fault = PowFaultCheck != null && PowFaultCheck.IsChecked == true;
            var res = Enf.OcsFFT.Core.Signals.AnalogDigitalPhaseAB3Engine.RunCircuitsPowerAndConvertersAb3(0.42, 4.5, fault);
            StatusText.Text = "[AB3 Buck & IEEE 519] " + res.Summary;
        }
    }
}
