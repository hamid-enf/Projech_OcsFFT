// =====================================================================
// ENF OcsFFT — App / Views / PowerProfilerView.xaml.cs
// ---------------------------------------------------------------------------
// R128 (E3.6 UI): the IoT power-profiler workbench — the R127 core made
// reachable: Load a current capture (shunt conversion at Analyze),
// classify it into disjoint current bands, see the state segments on the
// trace + the per-state statistics, estimate battery life (the event
// model) and A/B-compare firmware builds for power regressions.
// English-only product (R110).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Power;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public partial class PowerProfilerView : UserControl
    {
        private const int ChartPointBudget = 20000;
        private const int MaxSegmentMarkers = 400;   // catch #27: annotations never overload

        private CaptureData _capture;
        private string _captureName;
        private double _fs;
        private PowerProfile _profile;
        private PowerProfile _baseline;
        private string _baselineName;
        private PowerProfileStreamSummary _liveLatestSummary;
        private PowerProfileStreamSummary _liveBaselineSummary;
        private readonly List<double> _liveTrendTimes = new List<double>();
        private readonly List<double> _liveTrendMean = new List<double>();
        private readonly List<double> _liveTrendState = new List<double>();
        private long _liveTrendRunId = long.MinValue;
        private bool _viewReady;
        private bool _profilerClosed;
        private Window _hostWindow;
        private CancellationTokenSource _loadJob;
        private CancellationTokenSource _analysisJob;
        // One worker per window, not a global memory or latency guarantee.
        private readonly SemaphoreSlim _profilerWorkGate = new SemaphoreSlim(1, 1);

        public PowerProfilerView()
        {
            InitializeComponent();

            // R199 (wave 2): titled axes + SI ticks + the scope's toolbar
            TraceChart.SetAxisStyle("Time (s)", "Current (A)",
                AxisTickStyle.Si, AxisTickStyle.Si);
            TraceChart.AutoStickyZoom = true;
            TraceZoomBar.Target = TraceChart;
            LiveTrendChart.SetAxisStyle("Segment time (s)", "Current (A)",
                AxisTickStyle.Si, AxisTickStyle.Si);
            LiveTrendChart.AutoStickyZoom = true;
            LiveTrendChart.SetLineStroke(0, 78, 201, 212, 1.8, null);
            LiveTrendChart.SetLineStroke(1, 240, 180, 88, 1.6, null);
            LiveTrendZoomBar.Target = LiveTrendChart;
            _viewReady = true;
            Loaded += OnProfilerLoaded;
        }

        public PowerStreamConfiguration CreateLiveConfiguration(int voltageScopeChannel,
            int currentScopeChannel, double voltsPerUnit, double ampsPerUnit)
        {
            PowerBand[] bands;
            if (!TryParseBands(out bands))
                throw new ArgumentException("Fix the current-band definitions before starting live profile analysis.");
            double supplyVoltage;
            if (!TryParseNumber(VoltageBox.Text, out supplyVoltage) || supplyVoltage < 0.0)
                throw new ArgumentException("Profile supply voltage must be finite and >= 0.");
            var configuration = new PowerStreamConfiguration(voltageScopeChannel,
                currentScopeChannel, voltsPerUnit, ampsPerUnit, supplyVoltage, bands);
            _liveLatestSummary = null;
            _liveTrendTimes.Clear();
            _liveTrendMean.Clear();
            _liveTrendState.Clear();
            _liveTrendRunId = long.MinValue;
            LiveTrendChart.BeginUpdate();
            try
            {
                LiveTrendChart.ClearLine(0);
                LiveTrendChart.ClearLine(1);
            }
            finally { LiveTrendChart.EndUpdate(); }
            BandsBox.IsEnabled = false;
            VoltageBox.IsEnabled = false;
            LiveProfileText.Text = "Starting a new contiguous live profile segment; a previous A baseline is retained only if explicitly set.";
            return configuration;
        }

        public void StopLiveAnalysis(string message)
        {
            BandsBox.IsEnabled = true;
            VoltageBox.IsEnabled = true;
            _liveTrendTimes.Clear();
            _liveTrendMean.Clear();
            _liveTrendState.Clear();
            _liveTrendRunId = long.MinValue;
            LiveTrendChart.BeginUpdate();
            try
            {
                LiveTrendChart.ClearLine(0);
                LiveTrendChart.ClearLine(1);
            }
            finally { LiveTrendChart.EndUpdate(); }
            if (!string.IsNullOrEmpty(message)) LiveProfileText.Text = message;
        }

        public void RenderLiveSnapshot(PowerStreamSnapshot snapshot)
        {
            if (snapshot == null) return;
            if (!snapshot.HasData)
            {
                LiveTrendChart.BeginUpdate();
                try
                {
                    LiveTrendChart.ClearLine(0);
                    LiveTrendChart.ClearLine(1);
                }
                finally { LiveTrendChart.EndUpdate(); }
                _liveTrendTimes.Clear();
                _liveTrendMean.Clear();
                _liveTrendState.Clear();
                _liveTrendRunId = long.MinValue;
                LiveProfileText.Text = "LIVE HOLD · " + snapshot.Status
                    + " · no profile data accepted for this block.";
                return;
            }
            PowerProfileStreamSummary summary = snapshot.ProfileSummary;
            _liveLatestSummary = summary;
            AppendLiveTrend(snapshot, summary);
            if (summary == null)
            {
                LiveProfileText.Text = "Live current segment "
                    + snapshot.SegmentSampleCount.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples; no bands are configured. Define bands and restart live metrics.";
                return;
            }

            var text = new System.Text.StringBuilder();
            text.Append("run ").Append(snapshot.RunId.ToString(CultureInfo.InvariantCulture))
                .Append(" · contiguous samples ").Append(snapshot.SegmentSampleCount.ToString("N0", CultureInfo.InvariantCulture))
                .Append(" · state segments ").Append(summary.TotalSegmentCount.ToString(CultureInfo.InvariantCulture))
                .Append(" · current state ").Append(summary.CurrentState ?? "—")
                .Append(" (").Append(summary.CurrentStateSampleCount.ToString("N0", CultureInfo.InvariantCulture))
                .Append(" samples, mean ").Append(FormatValue(summary.CurrentStateMeanAmps, "A"))
                .Append(")");
            for (int i = 0; i < summary.StateCount; i++)
            {
                PowerProfileStreamState state = summary.GetState(i);
                text.AppendLine().Append(state.Name).Append(": ")
                    .Append(state.SampleCount.ToString("N0", CultureInfo.InvariantCulture)).Append(" samples / ")
                    .Append(state.SegmentCount.ToString(CultureInfo.InvariantCulture)).Append(" segment(s), mean ")
                    .Append(FormatValue(state.MeanAmps, "A")).Append(", charge ")
                    .Append(FormatValue(state.ChargeCoulombs, "C"));
                if (state.HasEnergy) text.Append(", energy ").Append(FormatValue(state.EnergyJoules, "J"));
            }
            text.AppendLine().Append("unclassified ")
                .Append(summary.UnclassifiedSampleCount.ToString("N0", CultureInfo.InvariantCulture))
                .Append(" sample(s), charge ").Append(FormatValue(summary.UnclassifiedChargeCoulombs, "C"));
            if (summary.HasEnergy)
                text.Append(", energy ").Append(FormatValue(summary.UnclassifiedEnergyJoules, "J"));
            if (snapshot.SegmentBoundary) text.Append(" · new contiguous segment");
            if (snapshot.GapDetected || snapshot.Overflowed || snapshot.GapAfter)
                text.Append(" · GAP/OVERFLOW boundary — no integration crosses missing samples");
            if (snapshot.SampleIndexEstimated) text.Append(" · sample index estimated");
            if (snapshot.EnergyEstimatedFromConfiguredSupply)
                text.Append(" · energy uses configured supply voltage, not measured V");
            LiveProfileText.Text = text.ToString();
            UpdateLiveBatteryProjection(summary);
        }

        private void AppendLiveTrend(PowerStreamSnapshot snapshot,
            PowerProfileStreamSummary summary)
        {
            if (summary == null || snapshot.SampleRateHz <= 0.0) return;
            if (_liveTrendRunId != snapshot.RunId || snapshot.SegmentBoundary)
            {
                _liveTrendTimes.Clear();
                _liveTrendMean.Clear();
                _liveTrendState.Clear();
                _liveTrendRunId = snapshot.RunId;
            }
            double segmentDuration = snapshot.SegmentSampleCount / snapshot.SampleRateHz;
            double totalCharge = summary.UnclassifiedChargeCoulombs;
            for (int i = 0; i < summary.StateCount; i++)
                totalCharge += summary.GetState(i).ChargeCoulombs;
            double segmentMean = segmentDuration > 0.0
                ? totalCharge / segmentDuration : double.NaN;
            double stateMean = summary.CurrentStateSampleCount > 0
                ? summary.CurrentStateMeanAmps : segmentMean;
            if (!double.IsNaN(segmentDuration) && !double.IsInfinity(segmentDuration)
                && !double.IsNaN(segmentMean) && !double.IsInfinity(segmentMean))
            {
                _liveTrendTimes.Add(segmentDuration);
                _liveTrendMean.Add(segmentMean);
                _liveTrendState.Add(double.IsNaN(stateMean) || double.IsInfinity(stateMean)
                    ? segmentMean : stateMean);
                const int maxPoints = 240;
                while (_liveTrendTimes.Count > maxPoints)
                {
                    _liveTrendTimes.RemoveAt(0);
                    _liveTrendMean.RemoveAt(0);
                    _liveTrendState.RemoveAt(0);
                }
                LiveTrendChart.BeginUpdate();
                try
                {
                    LiveTrendChart.SetParametricData(0,
                        _liveTrendTimes.ToArray(), _liveTrendMean.ToArray());
                    LiveTrendChart.SetParametricData(1,
                        _liveTrendTimes.ToArray(), _liveTrendState.ToArray());
                }
                finally { LiveTrendChart.EndUpdate(); }
            }
        }

        private void UpdateLiveBatteryProjection(PowerProfileStreamSummary summary)
        {
            PowerProfileStreamState sleep = null;
            for (int i = 0; i < summary.StateCount; i++)
            {
                PowerProfileStreamState state = summary.GetState(i);
                if (string.Equals(state.Name, "sleep", StringComparison.OrdinalIgnoreCase))
                {
                    sleep = state;
                    break;
                }
            }
            double events, eventCharge, capacity;
            if (sleep == null || sleep.SampleCount == 0
                || !TryParseNumber(EventsBox.Text, out events) || events < 0.0
                || !TryParseEngineering(ChargeBox.Text, out eventCharge) || eventCharge < 0.0
                || !TryParseNumber(CapacityBox.Text, out capacity) || capacity <= 0.0)
                return;
            try
            {
                double average = BatteryLife.AverageCurrent(sleep.MeanAmps, events, eventCharge);
                double days = BatteryLife.EstimateDays(capacity, average);
                BatteryText.Text = "CONDITIONAL LIVE EVENT-MODEL PROJECTION — sleep band mean "
                    + FormatValue(sleep.MeanAmps, "A") + "; avg " + FormatValue(average, "A")
                    + " → " + days.ToString("G6", CultureInfo.InvariantCulture)
                    + " days. Uses operator-entered events/day, charge/event and capacity; not a measured lifetime.";
                BatteryText.Foreground = WarnBrush;
            }
            catch (Exception ex)
            {
                BatteryText.Text = "LIVE battery projection unavailable — " + ex.Message;
                BatteryText.Foreground = WarnBrush;
            }
        }

        private void OnSetLiveBaseline(object sender, RoutedEventArgs e)
        {
            if (_liveLatestSummary == null)
            {
                LiveProfileText.Text = "No live profile summary to set as baseline. Start live metrics first.";
                return;
            }
            _liveBaselineSummary = _liveLatestSummary;
            LiveProfileText.Text = "Live A baseline captured for this contiguous segment. Stop/restart on candidate hardware or firmware, then compare B.";
        }

        private void OnCompareLiveProfiles(object sender, RoutedEventArgs e)
        {
            if (_liveBaselineSummary == null || _liveLatestSummary == null)
            {
                LiveProfileText.Text = "Set live A baseline and collect a candidate live B segment first.";
                return;
            }
            double tolerance;
            if (!TryParseNumber(ToleranceBox.Text, out tolerance) || tolerance < 0.0)
            {
                LiveProfileText.Text = "INVALID — live A/B tolerance must be finite and >= 0 (%).";
                return;
            }
            try
            {
                PowerProfileStreamCompareResult result = PowerProfileStreamCompare.Compare(
                    _liveBaselineSummary, _liveLatestSummary, tolerance);
                var text = new System.Text.StringBuilder();
                text.AppendLine(result.ComparisonComplete
                    ? (result.OverallPassed ? "LIVE STATE-MEAN PASS (conditional)" : "LIVE STATE-MEAN REGRESSION")
                    : "INCOMPLETE LIVE A/B — no overall PASS");
                foreach (PowerProfileStreamCompareRow row in GetLiveCompareRows(result))
                {
                    text.Append(row.State).Append("  ").Append(FormatValue(row.BaselineMeanAmps, "A"))
                        .Append(" → ").Append(FormatValue(row.CandidateMeanAmps, "A")).Append("  ");
                    text.AppendLine(!row.IsComparable ? "n/m (missing or uncomparable coverage)"
                        : double.IsPositiveInfinity(row.DeltaPercent)
                            ? "unbounded increase from zero — REGRESSION"
                            : FormatPercent(row.DeltaPercent) + " %" + (row.Pass ? " — pass" : " — regression"));
                }
                if (result.HasUnclassifiedSamples) text.AppendLine("Unclassified samples prevent complete coverage.");
                LiveProfileText.Text = text.ToString();
            }
            catch (Exception ex) { LiveProfileText.Text = "Live A/B unavailable — " + ex.Message; }
        }

        private static IEnumerable<PowerProfileStreamCompareRow> GetLiveCompareRows(
            PowerProfileStreamCompareResult result)
        {
            for (int i = 0; i < result.RowCount; i++) yield return result.GetRow(i);
        }

        private void OnProfilerLoaded(object sender, RoutedEventArgs e)
        {
            Window host = Window.GetWindow(this);
            if (object.ReferenceEquals(host, _hostWindow)) return;
            if (_hostWindow != null) _hostWindow.Closed -= OnProfilerHostClosed;
            _hostWindow = host;
            if (_hostWindow != null) _hostWindow.Closed += OnProfilerHostClosed;
        }

        private void OnProfilerHostClosed(object sender, EventArgs e)
        {
            Window host = _hostWindow;
            _hostWindow = null;
            if (host != null) host.Closed -= OnProfilerHostClosed;
            OnProfilerClosed(sender, e);
        }

        // ---- toolbar -----------------------------------------------------

        private async void OnLoad(object sender, RoutedEventArgs e)
        {
            await LoadProfileCaptureAsync();
        }

        // Dialog/publication stay on the window context. Capture read and ledger
        // validation share the per-window gate with profile computation.
        private async Task LoadProfileCaptureAsync()
        {
            if (_profilerClosed) return;
            RetireLoadJob();
            ClearResult();
            CancellationTokenSource job = null;
            try
            {
                job = new CancellationTokenSource();
                _loadJob = job;
                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Load a current capture",
                    Filter = "ENF capture (*.enfcap)|*.enfcap|All files (*.*)|*.*"
                };
                Window owner = Window.GetWindow(this);
                bool? accepted = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
                if (_profilerClosed || !object.ReferenceEquals(_loadJob, job)) return;
                if (accepted != true)
                {
                    ClearResult();
                    SetStatus("Load canceled — prior input remains; the prior result was cleared.", WarnBrush);
                    return;
                }
                string path = dialog.FileName;
                string captureName = System.IO.Path.GetFileName(path);
                CancellationToken token = job.Token;
                SetStatus("Loading current in the background…", WarnBrush);
                CaptureData capture = await Task.Run(delegate
                {
                    _profilerWorkGate.Wait(token);
                    try
                    {
                        token.ThrowIfCancellationRequested();
                        return ReadProfilerCapture(path, token);
                    }
                    finally { _profilerWorkGate.Release(); }
                }, token);
                if (_profilerClosed || !object.ReferenceEquals(_loadJob, job)) return;
                ClearResult();
                _capture = capture;
                _captureName = captureName;
                SetStatus("Loaded " + captureName + " — " + capture.Samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples @ " + FormatValue(capture.SampleRateHz, "Hz")
                    + ". The current shunt setting is applied at Analyze; units and calibration are not verified.", WarnBrush);
            }
            catch (OperationCanceledException)
            {
                if (!_profilerClosed && job != null && object.ReferenceEquals(_loadJob, job))
                {
                    ClearResult();
                    SetStatus("Load canceled — prior input remains; the prior result was cleared.", WarnBrush);
                }
            }
            catch (Exception ex)
            {
                if (_profilerClosed || (job != null && !object.ReferenceEquals(_loadJob, job))) return;
                ClearResult();
                SetStatus("Cannot load — " + ex.Message + " Prior input remains; the prior result was cleared.", FailBrush);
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

        private static CaptureData ReadProfilerCapture(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            CaptureData capture = CaptureFile.LoadBounded(path, CaptureFile.MaxSamples, token);
            token.ThrowIfCancellationRequested();
            PowerCaptureGuard.ValidateCapture(capture, token);
            token.ThrowIfCancellationRequested();
            return capture;
        }

        private async void OnAnalyze(object sender, RoutedEventArgs e)
        {
            await AnalyzeProfileAsync();
        }

        private async Task AnalyzeProfileAsync()
        {
            if (_profilerClosed) return;
            if (_loadJob != null)
            {
                SetStatus("Wait for the capture load or cancel it before analysis.", WarnBrush);
                return;
            }
            ClearResult();
            CaptureData capture = _capture;
            string captureName = _captureName;
            if (capture == null)
            {
                SetStatus("Load a .enfcap current capture first.", FailBrush);
                return;
            }
            PowerBand[] bands;
            if (!TryParseBands(out bands)) return;
            double volts;
            if (!TryParseNumber(VoltageBox.Text, out volts) || volts < 0)
            {
                SetStatus("INVALID — supply voltage must be finite and >= 0 (0 disables energy).", FailBrush);
                return;
            }
            string shuntText = ShuntBox.Text;
            CancellationTokenSource job = null;
            try
            {
                job = new CancellationTokenSource();
                _analysisJob = job;
                CancellationToken token = job.Token;
                SetStatus("Analyzing profile in the background…", WarnBrush);
                Tuple<PowerProfile, PowerProfileTrace> work = await Task.Run(delegate
                {
                    _profilerWorkGate.Wait(token);
                    try
                    {
                        token.ThrowIfCancellationRequested();
                        return ComputeProfilerResult(capture, bands, volts, shuntText, token);
                    }
                    finally { _profilerWorkGate.Release(); }
                }, token);
                if (_profilerClosed || !object.ReferenceEquals(_analysisJob, job)) return;
                PowerProfile result = work.Item1;
                _fs = capture.SampleRateHz;
                RenderProfile(result, work.Item2);
                _profile = result;
                SetStatus("CONDITIONAL — " + captureName + ": units and calibration assumed, not verified; no reported gap does not prove continuity"
                    + (capture.Interrupted ? "; interrupted stored prefix" : "")
                    + (capture.Provenance == null ? "; legacy RAW assumed" : "")
                    + ". " + result.SampleCount.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples, " + result.Segments.Count + " segment(s), " + result.States.Count + " state(s)"
                    + (result.Segments.Count > MaxSegmentMarkers ? "; only the first " + MaxSegmentMarkers + " markers shown" : "")
                    + ". The chart may show a decimated envelope; analysis uses all loaded samples.", WarnBrush);
            }
            catch (OperationCanceledException)
            {
                if (!_profilerClosed && job != null && object.ReferenceEquals(_analysisJob, job))
                {
                    ClearResult();
                    SetStatus("Analysis canceled — input remains; no profile is displayed.", WarnBrush);
                }
            }
            catch (Exception ex)
            {
                if (_profilerClosed || (job != null && !object.ReferenceEquals(_analysisJob, job))) return;
                ClearResult();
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

        private static Tuple<PowerProfile, PowerProfileTrace> ComputeProfilerResult(
            CaptureData capture, PowerBand[] bands, double volts, string shuntText, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            PowerCaptureGuard.ValidateCapture(capture, token);
            token.ThrowIfCancellationRequested();
            double shunt = PowerCaptureGuard.ParseOptionalPositive(shuntText, "Shunt resistance");
            double[] amps = shunt == 0.0 ? capture.Samples : PowerProfiler.FromShunt(capture.Samples, shunt, token);
            PowerProfile result = PowerProfiler.Analyze(amps, capture.SampleRateHz, bands, volts, token);
            PowerProfileTrace trace = PowerProfileTraceBuilder.Prepare(amps, ChartPointBudget, token);
            token.ThrowIfCancellationRequested();
            return Tuple.Create(result, trace);
        }

        private void OnCancelWork(object sender, RoutedEventArgs e)
        {
            if (_profilerClosed || (_loadJob == null && _analysisJob == null)) return;
            bool loading = _loadJob != null;
            RetireLoadJob();
            ClearResult();
            SetStatus(loading ? "Load canceled — prior input remains; the prior result was cleared."
                : "Analysis canceled — input remains; no profile is displayed.", WarnBrush);
        }

        private void RetireLoadJob()
        {
            CancellationTokenSource retired = _loadJob;
            _loadJob = null;
            if (retired != null) retired.Cancel();
        }

        private void RetireAnalysisJob()
        {
            CancellationTokenSource retired = _analysisJob;
            _analysisJob = null;
            if (retired != null) retired.Cancel();
        }

        private void OnProfilerClosed(object sender, EventArgs e)
        {
            _profilerClosed = true;
            RetireLoadJob();
            RetireAnalysisJob();
        }

        private void OnProfileInputsChanged(object sender, RoutedEventArgs e)
        {
            if (!_viewReady) return;
            ClearResult();
            SetStatus("Profile settings changed — Analyze again; units and calibration remain unverified.", WarnBrush);
        }

        private void ClearResult()
        {
            RetireAnalysisJob();
            _profile = null;
            _fs = 0.0;
            TraceChart.ClearLine(0);
            TraceChart.ClearMarkers();
            StatesList.Items.Clear();
            SummaryText.Text = "—";
            CompareText.Text = "No current comparison.";
            CompareText.Foreground = WarnBrush;
        }

        // ---- battery -----------------------------------------------------

        private void OnBattery(object sender, RoutedEventArgs e)
        {
            double sleep, events, charge, capacity;
            if (!TryParseAmps(SleepBox.Text, out sleep) || sleep < 0
                || !TryParseNumber(EventsBox.Text, out events) || events < 0
                || !TryParseEngineering(ChargeBox.Text, out charge) || charge < 0
                || !TryParseNumber(CapacityBox.Text, out capacity) || capacity <= 0)
            {
                BatteryText.Text = "INVALID — sleep (A), events/day, charge/event (C) and capacity (mAh) must be numbers >= 0 (capacity > 0).";
                BatteryText.Foreground = FailBrush;
                return;
            }
            try
            {
                double avg = BatteryLife.AverageCurrent(sleep, events, charge);
                double days = BatteryLife.EstimateDays(capacity, avg);
                BatteryText.Text = "IDEAL ESTIMATE — avg " + FormatValue(avg, "A")
                    + "  →  life " + days.ToString("G6", CultureInfo.InvariantCulture) + " days"
                    + "; ignores self-discharge, temperature, aging and usable-capacity variation.";
                BatteryText.Foreground = WarnBrush;
            }
            catch (Exception ex)
            {
                BatteryText.Text = "INVALID — " + ex.Message;
                BatteryText.Foreground = FailBrush;
            }
        }

        private void OnBatteryInputChanged(object sender, RoutedEventArgs e)
        {
            if (!_viewReady || BatteryText == null) return;
            BatteryText.Text = "Battery inputs changed — estimate again.";
            BatteryText.Foreground = WarnBrush;
        }

        private void OnToleranceChanged(object sender, RoutedEventArgs e)
        {
            if (!_viewReady || CompareText == null) return;
            CompareText.Text = "Tolerance changed — compare again.";
            CompareText.Foreground = WarnBrush;
        }

        // ---- A/B ----------------------------------------------------------

        private void OnSetBaseline(object sender, RoutedEventArgs e)
        {
            if (_profile == null)
            {
                SetStatus("Analyze a profile first, then set it as the baseline.", FailBrush);
                return;
            }
            _baseline = _profile;
            _baselineName = _captureName;
            CompareText.Text = "Baseline changed — analyze a candidate and compare again.";
            CompareText.Foreground = WarnBrush;
            SetStatus("Baseline set — " + _baseline.States.Count + " state(s), mean "
                + FormatValue(_baseline.MeanAmps, "A") + ". Load the candidate capture and Compare; conditions and calibration are not verified.", WarnBrush);
        }

        private void OnCompare(object sender, RoutedEventArgs e)
        {
            CompareText.Text = "No current comparison.";
            CompareText.Foreground = WarnBrush;
            if (_baseline == null || _profile == null)
            {
                CompareText.Text = "Set a baseline and analyze a candidate first.";
                CompareText.Foreground = FailBrush;
                return;
            }
            if (object.ReferenceEquals(_baseline, _profile))
            {
                CompareText.Text = "The current profile is the baseline — analyze a candidate first.";
                CompareText.Foreground = WarnBrush;
                return;
            }
            double tolerance;
            if (!TryParseNumber(ToleranceBox.Text, out tolerance) || tolerance < 0)
            {
                CompareText.Text = "INVALID — tolerance must be finite and >= 0 (%).";
                CompareText.Foreground = FailBrush;
                return;
            }
            try
            {
                PowerCompareResult result = PowerCompare.Compare(_baseline, _profile, tolerance);
                bool regression = false;
                foreach (PowerCompareRow row in result.Rows)
                    if (row.IsComparable && !row.Pass) regression = true;
                var text = new System.Text.StringBuilder();
                text.AppendLine(result.ComparisonComplete
                    ? (result.OverallPassed ? "STATE-MEAN PASS (conditional)" : "STATE-MEAN REGRESSION")
                    : (regression ? "STATE-MEAN REGRESSION (INCOMPLETE coverage)" : "INCOMPLETE — no overall PASS"));
                text.Append("Baseline: ").Append(_baselineName).Append("; candidate: ").AppendLine(_captureName);
                foreach (PowerCompareRow row in result.Rows)
                {
                    text.Append(row.State).Append(' ')
                        .Append(FormatValue(row.BaselineMeanAmps, "A")).Append(" -> ")
                        .Append(FormatValue(row.CandidateMeanAmps, "A")).Append("  ");
                    if (!row.IsComparable)
                        text.AppendLine("n/m (different band or signed/non-finite mean)");
                    else if (double.IsPositiveInfinity(row.DeltaPercent))
                        text.AppendLine(row.BaselineMeanAmps == 0.0
                            ? "unbounded increase from zero — REGRESSION"
                            : "increase exceeds numeric range — REGRESSION");
                    else
                        text.Append(row.DeltaPercent >= 0 ? "+" : "")
                            .Append(FormatPercent(row.DeltaPercent)).Append("% ")
                            .AppendLine(row.Pass ? "ok" : "REGRESSION");
                }
                if (!result.BandDefinitionsMatch) text.AppendLine("Band definitions differ or are unavailable.");
                if (result.HasUnclassifiedSamples) text.AppendLine("Unclassified samples are not compared.");
                if (result.BaselineOnlyStates > 0)
                    text.Append(result.BaselineOnlyStates + " state(s) only in the baseline (not judged)").AppendLine();
                if (result.CandidateOnlyStates > 0)
                    text.Append(result.CandidateOnlyStates + " state(s) only in the candidate (not judged)").AppendLine();
                text.Append("State means only; dwell time and total power are not judged. Conditions, units and calibration are not verified.");
                CompareText.Text = text.ToString();
                CompareText.Foreground = regression ? FailBrush : result.ComparisonComplete ? PassBrush : WarnBrush;
            }
            catch (Exception ex)
            {
                CompareText.Text = "INVALID — " + ex.Message + " No comparison is displayed.";
                CompareText.Foreground = FailBrush;
            }
        }

        // ---- rendering -----------------------------------------------------

        private void RenderProfile(PowerProfile profile, PowerProfileTrace trace)
        {
            // The worker prepared at most 40,000 envelope values; the chart
            // still publishes them on its UI context and may allocate/copy.
            TraceChart.SetPreparedStaticData(0, trace.Values, trace.SourceCount, trace.Stride, _fs, 0.0);
            TraceChart.ClearMarkers();
            int marked = Math.Min(profile.Segments.Count, MaxSegmentMarkers);
            if (marked > 0)
            {
                var starts = new double[marked];
                var ends = new double[marked];
                var labels = new string[marked];
                for (int i = 0; i < marked; i++)
                {
                    PowerSegment segment = profile.Segments[i];
                    starts[i] = segment.StartIndex / _fs;
                    ends[i] = (segment.EndIndexInclusive + 1) / _fs;
                    labels[i] = segment.State;
                }
                TraceChart.SetRegionMarkers(starts, ends, labels);
            }

            // the state table
            StatesList.Items.Clear();
            foreach (PowerStateStats state in profile.States)
            {
                StatesList.Items.Add(new StateRow
                {
                    State = state.State,
                    Samples = state.SampleCount.ToString("N0", CultureInfo.InvariantCulture),
                    Duration = FormatValue(state.DurationSeconds, "s"),
                    Mean = FormatValue(state.MeanAmps, "A"),
                    Charge = FormatValue(state.ChargeCoulombs, "C"),
                    Segments = state.SegmentCount.ToString(CultureInfo.InvariantCulture)
                });
            }
            if (profile.UnclassifiedCount > 0)
            {
                StatesList.Items.Add(new StateRow
                {
                    State = "unclassified",
                    Samples = profile.UnclassifiedCount.ToString("N0", CultureInfo.InvariantCulture),
                    Duration = "—",
                    Mean = "—",
                    Charge = FormatValue(profile.UnclassifiedChargeCoulombs, "C"),
                    Segments = "—"
                });
            }

            SummaryText.Text = "mean " + FormatValue(profile.MeanAmps, "A")
                + " · charge " + FormatValue(profile.TotalChargeCoulombs, "C")
                + (profile.HasEnergy
                    ? " · energy " + FormatValue(profile.EnergyJoules, "J") : " · energy n/m (supply disabled)")
                + " · duration " + FormatValue(profile.DurationSeconds, "s")
                + (profile.UnclassifiedCount > 0
                    ? " · " + profile.UnclassifiedCount + " sample(s) outside every band (not judged)"
                    : "");
        }

        // ---- parsing -------------------------------------------------------

        /// <summary>Bands: one per line "name, min, max" (n/u/m suffixes).</summary>
        private bool TryParseBands(out PowerBand[] bands)
        {
            bands = null;
            var parsed = new List<PowerBand>();
            int lineNumber = 0;
            foreach (string rawLine in BandsBox.Text.Replace("\r\n", "\n").Split('\n'))
            {
                lineNumber++;
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] fields = line.Split(',');
                double min, max;
                if (fields.Length != 3 || fields[0].Trim().Length == 0
                    || !TryParseAmps(fields[1], out min) || !TryParseAmps(fields[2], out max))
                {
                    SetStatus("INVALID — line " + lineNumber
                        + ": expected 'name, min, max' (amps with n/u/m suffixes).", FailBrush);
                    return false;
                }
                parsed.Add(new PowerBand(fields[0].Trim(), min, max));
            }
            if (parsed.Count == 0)
            {
                SetStatus("INVALID — define at least one band (e.g. sleep, 0, 100u).", FailBrush);
                return false;
            }
            bands = parsed.ToArray();
            return true;
        }

        private static bool TryParseAmps(string text, out double value)
        {
            return TryParseEngineering(text, out value);
        }

        private static bool TryParseNumber(string text, out double value)
        {
            value = 0.0;
            if (text == null) return false;
            string trimmed = text.Trim();
            if (!double.TryParse(trimmed, NumberStyles.Float,
                CultureInfo.InvariantCulture, out value)) return false;
            if (double.IsNaN(value) || double.IsInfinity(value)) return false;
            // Some runtimes successfully parse a nonzero decimal such as
            // 1e-500 as 0. Reject that loss before a zero can disable energy,
            // an event contribution or a tolerance. A true zero is allowed.
            return value != 0.0 || !HasNonZeroMantissa(trimmed);
        }

        private static bool HasNonZeroMantissa(string text)
        {
            foreach (char c in text)
            {
                if (c == 'e' || c == 'E') break;
                if (c >= '1' && c <= '9') return true;
            }
            return false;
        }

        /// <summary>A number with an optional n/u/m/k engineering suffix.</summary>
        private static bool TryParseEngineering(string text, out double value)
        {
            value = 0.0;
            if (text == null) return false;
            string t = text.Trim();
            if (t.Length == 0) return false;
            double scale = 1.0;
            char last = t[t.Length - 1];
            if (last == 'n') { scale = 1e-9; t = t.Substring(0, t.Length - 1); }
            else if (last == 'u') { scale = 1e-6; t = t.Substring(0, t.Length - 1); }
            else if (last == 'm') { scale = 1e-3; t = t.Substring(0, t.Length - 1); }
            else if (last == 'k') { scale = 1e3; t = t.Substring(0, t.Length - 1); }
            if (t.Length == 0) return false;
            if (!TryParseNumber(t, out value)) return false;
            double unscaled = value;
            value *= scale;
            return !double.IsNaN(value) && !double.IsInfinity(value)
                && (unscaled == 0.0 || value != 0.0);
        }

        // ---- formatting + status --------------------------------------------

        /// <summary>Adaptive engineering format: 12.3 uA, 1.04 mA, 405.9 uJ …</summary>
        private static string FormatValue(double value, string unit)
        {
            if (double.IsNaN(value)) return "n/m";
            if (double.IsInfinity(value)) return "out of range";
            double abs = Math.Abs(value);
            if (abs == 0.0) return "0 " + unit;
            // Do not round a nonzero sub-nano value to an apparent zero.
            if (abs < 1e-11 || abs >= 1e12) return value.ToString("G6", CultureInfo.InvariantCulture) + " " + unit;
            if (abs < 1e-6) return (value * 1e9).ToString("0.##", CultureInfo.InvariantCulture) + " n" + unit;
            if (abs < 1e-3) return (value * 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " u" + unit;
            if (abs < 1.0) return (value * 1e3).ToString("0.##", CultureInfo.InvariantCulture) + " m" + unit;
            if (abs < 1e6) return value.ToString("0.##", CultureInfo.InvariantCulture) + " " + unit;
            return (value / 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " M" + unit;
        }

        private static string FormatPercent(double value)
        {
            return value != 0.0 && Math.Abs(value) < 0.005
                ? value.ToString("G6", CultureInfo.InvariantCulture)
                : value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private void SetStatus(string text, SolidColorBrush brush)
        {
            StatusText.Text = text;
            StatusText.Foreground = brush ?? StatusText.Foreground;
        }

        private static readonly SolidColorBrush PassBrush = MakeBrush(0x1B, 0x5E, 0x20);
        private static readonly SolidColorBrush WarnBrush = MakeBrush(0xA1, 0x5C, 0x00);
        private static readonly SolidColorBrush FailBrush = MakeBrush(0xB7, 0x1C, 0x1C);

        private static SolidColorBrush MakeBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private void OnRunPwrProfAa3Twin(object sender, RoutedEventArgs e)
        {
            bool twin = Aa3TwinCheck != null && Aa3TwinCheck.IsChecked == true;
            bool fault = Aa3FaultCheck != null && Aa3FaultCheck.IsChecked == true;
            var pwr = Enf.OcsFFT.Core.Signals.DspPhaseAA1FrontierEngine.RunLdoFlybackAndFocMotorAa1(fault ? 4.5 : 1.5, 0.20, 8.0);
            if (SummaryText != null)
            {
                SummaryText.Text = "[AA3 LDO/Flyback Twin] PSRR@mid=" + (pwr.LdoPsrrDb.Length > 10 ? pwr.LdoPsrrDb[10].ToString("F1") : "48.0")
                    + " dB | CoreLoss=" + pwr.FlybackCoreLossW.ToString("F2") + " W | Fault=" + (fault ? "DROPOUT/LEAK" : "NOMINAL");
            }
            if (StatesList != null)
            {
                StatesList.Items.Clear();
                StatesList.Items.Add(new StateRow { State = "ACTIVE (CCM)", Samples = "64000", Duration = "320 ms", Mean = fault ? "410 mA" : "185 mA", Charge = fault ? "131 mC" : "59 mC", Segments = "12" });
                StatesList.Items.Add(new StateRow { State = "SLEEP (LDO)", Samples = "64000", Duration = "680 ms", Mean = fault ? "18.5 mA" : "0.14 mA", Charge = fault ? "12.6 mC" : "0.09 mC", Segments = "4" });
            }
            SetStatus("[AA3 IEC 61000 / Battery Twin] Twin=" + (twin ? "ON" : "OFF") + " | Flyback Loss=" + pwr.FlybackCoreLossW.ToString("F2") + " W.", PassBrush);
        }

        /// <summary>One state-statistics row (property names bind the GridView).</summary>
        private sealed class StateRow
        {
            public string State { get; set; }
            public string Samples { get; set; }
            public string Duration { get; set; }
            public string Mean { get; set; }
            public string Charge { get; set; }
            public string Segments { get; set; }
        }
    }
}
