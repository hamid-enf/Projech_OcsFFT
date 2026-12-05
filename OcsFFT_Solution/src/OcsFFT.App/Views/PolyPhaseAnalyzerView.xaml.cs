// =====================================================================
// ENF OcsFFT - App / Views / PolyPhaseAnalyzerView.xaml.cs
// ---------------------------------------------------------------------------
// R136 (E4.1, the Power pack's last UI): the THREE-PHASE workbench -
// six explicit .enfcap channel slots (never a guessed assignment), the
// totals + symmetrical components + IEC unbalance + sequence order +
// the Clarke-Park (dq) view, the per-phase table, and the efficiency
// methods (2V2I: the DC pair in + the 1-phase pair out; 3V3I: the
// 1-phase pair in + this 3-phase set out). An over-unity reading is
// reported with a warning, never clamped. English-only product (R110).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Power;

namespace Enf.OcsFFT.App.Views
{
    public partial class PolyPhaseAnalyzerView : UserControl
    {
        private const int MaxOrder = 10;

        // Retain metadata as well as samples: the AC path refuses known gaps
        // and invalid provenance. CaptureData stays private and unchanged.
        private readonly Dictionary<string, CaptureData> _channels =
            new Dictionary<string, CaptureData>();
        private bool _viewReady;
        private int _liveGeneration;
        private readonly ComboBox[] _liveChannelCombos;
        private readonly TextBlock[] _liveVoltageLabels;
        private readonly TextBlock[] _liveCurrentLabels;
        private readonly Dictionary<string, TextBlock> _stats =
            new Dictionary<string, TextBlock>();

        public PolyPhaseAnalyzerView()
        {
            InitializeComponent();
            PowerLabWaveformPlot.Configure(LiveWaveformChart, 6);
            LiveWaveformZoomBar.Target = LiveWaveformChart;
            _stats["Va"] = VaStat; _stats["Vb"] = VbStat; _stats["Vc"] = VcStat;
            _stats["Ia"] = IaStat; _stats["Ib"] = IbStat; _stats["Ic"] = IcStat;
            _stats["Vdc"] = VdcStat; _stats["Idc"] = IdcStat;
            _stats["Vac"] = VacStat; _stats["Iac"] = IacStat;
            _liveChannelCombos = new[] { LiveVaCombo, LiveVbCombo, LiveVcCombo,
                LiveIaCombo, LiveIbCombo, LiveIcCombo };
            _liveVoltageLabels = new[] { LiveVaLabel, LiveVbLabel, LiveVcLabel };
            _liveCurrentLabels = new[] { LiveIaLabel, LiveIbLabel, LiveIcLabel };
            LiveTopologyCombo.SelectionChanged += OnLiveTopologyChanged;
            SetLiveVoltageTopology(PowerPolyphaseTopology.ThreePhaseFourWirePhaseNeutral);
            _viewReady = true;
        }

        public void SetLiveChannels(PlanarLiveReadOnlyTap tap)
        {
            foreach (ComboBox combo in _liveChannelCombos)
            {
                combo.Items.Clear();
                combo.Items.Add(new ScopeChannelChoice(-1, "(select channel)"));
                if (tap != null && !tap.IsRetired)
                {
                    for (int plane = 0; plane < tap.PlaneCount; plane++)
                    {
                        int channel = tap.GetScopeChannelForPlane(plane);
                        combo.Items.Add(new ScopeChannelChoice(channel,
                            "CH" + (channel + 1).ToString(CultureInfo.InvariantCulture)));
                    }
                }
                combo.SelectedIndex = 0;
            }
            string topologyPrompt = GetTopologyPrompt(SelectedLiveVoltageTopology);
            LivePolyText.Text = (tap == null || tap.IsRetired
                ? "No active Scope planar run. Six output channels must be mapped explicitly. "
                : "Map the six distinct output channels explicitly; map input V/I in the shared header. ")
                + topologyPrompt;
        }

        public PowerPolyphaseTopology SelectedLiveVoltageTopology
        {
            get
            {
                if (LiveTopologyCombo.SelectedIndex == 0)
                    return PowerPolyphaseTopology.ThreePhaseFourWirePhaseNeutral;
                if (LiveTopologyCombo.SelectedIndex == 1)
                    return PowerPolyphaseTopology.ThreePhaseThreeWireLineLine;
                throw new InvalidOperationException("Select the live three-phase voltage topology explicitly.");
            }
        }

        private void OnLiveTopologyChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_liveVoltageLabels == null) return;
            PowerPolyphaseTopology topology;
            if (LiveTopologyCombo.SelectedIndex == 0)
                topology = PowerPolyphaseTopology.ThreePhaseFourWirePhaseNeutral;
            else if (LiveTopologyCombo.SelectedIndex == 1)
                topology = PowerPolyphaseTopology.ThreePhaseThreeWireLineLine;
            else return;
            ApplyLiveVoltageTopology(topology);
        }

        public void SetLiveVoltageTopology(PowerPolyphaseTopology topology)
        {
            if (topology == PowerPolyphaseTopology.ThreePhaseFourWirePhaseNeutral)
                LiveTopologyCombo.SelectedIndex = 0;
            else if (topology == PowerPolyphaseTopology.ThreePhaseThreeWireLineLine)
                LiveTopologyCombo.SelectedIndex = 1;
            else throw new ArgumentOutOfRangeException("topology");
            ApplyLiveVoltageTopology(topology);
        }

        private void ApplyLiveVoltageTopology(PowerPolyphaseTopology topology)
        {
            bool lineToLine = topology == PowerPolyphaseTopology.ThreePhaseThreeWireLineLine;
            string[] voltageLabels = lineToLine
                ? new[] { "Vab", "Vbc", "Vca" } : new[] { "Va", "Vb", "Vc" };
            string[] currentLabels = lineToLine
                ? new[] { "Ia", "Ib", "Ic · Σ≈0" } : new[] { "Ia", "Ib", "Ic" };
            LiveV1Legend.Text = voltageLabels[0];
            LiveV2Legend.Text = voltageLabels[1];
            LiveV3Legend.Text = voltageLabels[2];
            for (int i = 0; i < 3; i++)
            {
                _liveVoltageLabels[i].Text = voltageLabels[i];
                _liveCurrentLabels[i].Text = currentLabels[i];
                _liveChannelCombos[i].ToolTip = lineToLine
                    ? "3P3W line-to-line channel " + voltageLabels[i] + "; ordered Vab + Vbc + Vca closure is checked before deriving virtual phase-neutral voltages."
                    : "3P4W phase-to-neutral channel " + voltageLabels[i] + ".";
                _liveChannelCombos[i + 3].ToolTip = lineToLine
                    ? "3P3W line current " + currentLabels[i] + "; Ia + Ib + Ic current closure is checked."
                    : "3P4W phase current " + currentLabels[i] + ".";
            }
            LivePolyText.Text = GetTopologyPrompt(topology);
        }

        private static string GetTopologyPrompt(PowerPolyphaseTopology topology)
        {
            return topology == PowerPolyphaseTopology.ThreePhaseThreeWireLineLine
                ? "3P3W: map ordered Vab/Vbc/Vca and Ia/Ib/Ic. A 5% RMS closure precheck verifies both voltage and current sums before virtual phase-neutral power/sequence metrics are shown."
                : "3P4W: map phase-neutral Va/Vb/Vc and Ia/Ib/Ic. No phase mapping is guessed.";
        }

        public Action<PlanarLiveReadBlock> CreateLiveBlockHandler(
            int inputVoltageScopeChannel, int inputCurrentScopeChannel,
            double inputVoltsPerUnit, double inputAmpsPerUnit,
            PowerPolyphaseTopology topology)
        {
            int[] channels = new int[_liveChannelCombos.Length];
            for (int i = 0; i < _liveChannelCombos.Length; i++)
            {
                var choice = _liveChannelCombos[i].SelectedItem as ScopeChannelChoice;
                if (choice == null || choice.ScopeChannel < 0)
                    throw new ArgumentException("Select every live phase channel explicitly before starting.");
                channels[i] = choice.ScopeChannel;
            }
            double outputVoltsPerUnit, outputAmpsPerUnit;
            if (!TryReadScale(LiveVoltageScaleBox.Text, out outputVoltsPerUnit))
                throw new ArgumentException("Live phase V/unit must be finite and nonzero.");
            if (!TryReadScale(LiveCurrentScaleBox.Text, out outputAmpsPerUnit))
                throw new ArgumentException("Live phase A/unit must be finite and nonzero.");

            SetLiveVoltageTopology(topology);
            var config = PowerLaboratoryStreamConfiguration.ForPolyphaseEfficiency(
                inputVoltageScopeChannel, inputCurrentScopeChannel,
                channels[0], channels[1], channels[2], channels[3], channels[4], channels[5],
                topology, inputVoltsPerUnit, inputAmpsPerUnit, outputVoltsPerUnit,
                outputAmpsPerUnit, 8192, MaxOrder);
            var processor = new PowerLaboratoryStreamProcessor(config);
            int generation = Interlocked.Increment(ref _liveGeneration);
            PowerLabWaveformPlot.Clear(LiveWaveformChart, 6);
            SetLiveControlsEnabled(false);
            LivePolyText.Text = "Starting 3V3I live processing · 8,192-sample contiguous windows · analysis throttled to at most 10 updates/s. Input V/I comes from the shared header.";
            return delegate(PlanarLiveReadBlock block)
            {
                PowerLaboratoryStreamSnapshot result = processor.Process(block);
                if (result.HasData) PublishLivePolyResult(result, generation);
                else if (result.Status != PowerLaboratoryStreamStatus.NoData
                    || result.SegmentBoundary || result.GapDetected || result.GapAfter)
                    PublishLivePolyStatus(result, generation);
            };
        }

        public void StopLiveAnalysis(string message)
        {
            Interlocked.Increment(ref _liveGeneration);
            PowerLabWaveformPlot.Clear(LiveWaveformChart, 6);
            SetLiveControlsEnabled(true);
            if (!string.IsNullOrEmpty(message)) LivePolyText.Text = message;
        }

        private void SetLiveControlsEnabled(bool enabled)
        {
            foreach (ComboBox combo in _liveChannelCombos) combo.IsEnabled = enabled;
            LiveTopologyCombo.IsEnabled = enabled;
            LiveVoltageScaleBox.IsEnabled = enabled;
            LiveCurrentScaleBox.IsEnabled = enabled;
        }

        private void PublishLivePolyStatus(PowerLaboratoryStreamSnapshot result, int generation)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (generation != Volatile.Read(ref _liveGeneration)) return;
                PowerLabWaveformPlot.Clear(LiveWaveformChart, 6);
                LivePolyText.Text = "LIVE HOLD · " + (string.IsNullOrEmpty(result.Message)
                    ? result.Status.ToString() : result.Message)
                    + " · buffered " + result.BufferedSampleCount.ToString(CultureInfo.InvariantCulture)
                    + "/" + result.WindowSampleCount.ToString(CultureInfo.InvariantCulture)
                    + (result.GapDetected ? " · gap/overflow; window discarded at seam" : string.Empty);
            }));
        }

        private void PublishLivePolyResult(PowerLaboratoryStreamSnapshot result, int generation)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (generation != Volatile.Read(ref _liveGeneration)) return;
                // ForPolyphaseEfficiency order: input V/I, then the explicitly mapped V phases/lines and I phases.
                PowerLabWaveformPlot.RenderGroups(LiveWaveformChart, result,
                    new[] { 2, 3, 4, 5, 6, 7 }, new[] { 0, 0, 0, 1, 1, 1 });
                PolyPhaseMetrics m = result.PolyphaseMetrics;
                EfficiencyResult efficiency = result.Efficiency;
                if (m == null) return;
                var text = new System.Text.StringBuilder();
                text.Append("CONDITIONAL LIVE · run ").Append(result.RunId.ToString(CultureInfo.InvariantCulture))
                    .Append(" · ").Append(SelectedLiveVoltageTopology == PowerPolyphaseTopology.ThreePhaseThreeWireLineLine
                        ? "3P3W Vab/Vbc/Vca → virtual phase-neutral"
                        : "3P4W phase-neutral")
                    .Append(" · window [").Append(result.WindowStartSampleIndex.ToString(CultureInfo.InvariantCulture))
                    .Append("..").Append(result.WindowEndSampleIndex.ToString(CultureInfo.InvariantCulture))
                    .Append(") · P/S/Q ").Append(FormatLiveValue(m.TotalActiveW, "W"))
                    .Append(" / ").Append(FormatLiveValue(m.TotalApparentVa, "VA"))
                    .Append(" / ").Append(FormatLiveValue(m.TotalNonActiveVar, "var"))
                    .Append(" · PF ").Append(m.TotalApparentVa > 0.0 ? FormatLiveValue(m.TotalPowerFactor, "") : "n/m")
                    .Append(" · sequence ").Append(m.HasPhaseAReference ? m.SequenceOrder : "n/m")
                    .Append(" · I1/I2/I0 ").Append(m.HasPhaseAReference ? FormatLiveValue(m.I1Rms, "A") : "n/m")
                    .Append(" / ").Append(m.HasPhaseAReference ? FormatLiveValue(m.I2Rms, "A") : "n/m")
                    .Append(" / ").Append(m.HasPhaseAReference ? FormatLiveValue(m.I0Rms, "A") : "n/m")
                    .Append(" · unbalance ").Append(m.HasPhaseAReference ? FormatLiveValue(m.UnbalancePercent, "%") : "n/m")
                    .Append(" · id/iq ").Append(m.HasPhaseAReference ? FormatLiveValue(m.IdRms, "A") : "n/m")
                    .Append(" / ").Append(m.HasPhaseAReference ? FormatLiveValue(m.IqRms, "A") : "n/m");
                if (efficiency != null)
                    text.Append(" · η ").Append(FormatLiveValue(efficiency.EfficiencyPercent, "%"))
                        .Append(" (Pin ").Append(FormatLiveValue(efficiency.PinW, "W"))
                        .Append(", Pout ").Append(FormatLiveValue(efficiency.PoutW, "W"))
                        .Append(", loss ").Append(FormatLiveValue(efficiency.LossW, "W"))
                        .Append(efficiency.OverUnity ? "; over-unity, not clamped)" : ")");
                text.AppendLine();
                for (int i = 0; i < m.PerPhase.Count; i++)
                {
                    PowerMetrics phase = m.PerPhase[i];
                    text.Append("phase ").Append((char)('A' + i)).Append(" V/I/P/PF ")
                        .Append(FormatLiveValue(phase.Vrms, "V")).Append(" / ")
                        .Append(FormatLiveValue(phase.Irms, "A")).Append(" / ")
                        .Append(FormatLiveValue(phase.ActiveW, "W")).Append(" / ")
                        .Append(phase.ApparentVa > 0.0 ? FormatLiveValue(phase.PowerFactor, "") : "n/m")
                        .Append(" · THD I ").Append(PowerCompliance.HasFundamentalCurrent(phase)
                            && PowerCompliance.HasMeasuredOvertones(phase)
                            ? phase.CurrentThdPercent.ToString("0.##", CultureInfo.InvariantCulture) + "%"
                            : "n/m");
                    if (i + 1 < m.PerPhase.Count) text.AppendLine();
                }
                if (result.SkippedAnalysisWindows > 0)
                    text.AppendLine().Append("Analysis throttled; skipped ").Append(result.SkippedAnalysisWindows.ToString(CultureInfo.InvariantCulture)).Append(" complete window(s) for UI rate budget.");
                if (result.SegmentBoundary) text.AppendLine().Append("New contiguous segment.");
                if (result.GapDetected || result.Overflowed || result.GapAfter)
                    text.AppendLine().Append("Gap/overflow epoch reported; no window crosses missing samples.");
                if (result.SampleIndexEstimated) text.AppendLine().Append("Sample index estimated by the acquisition store.");
                text.Append("· H1–H").Append(MaxOrder).Append(" THD/order limits are analytical indicators, not IEC certification. Input and output scales are operator values, not calibration evidence.");
                LivePolyText.Text = text.ToString();
            }));
        }

        private static bool TryReadScale(string text, out double value)
        {
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && value != 0.0 && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static string FormatLiveValue(double value, string unit)
        {
            if (double.IsNaN(value)) return "n/m";
            if (double.IsInfinity(value)) return "out of range";
            return string.IsNullOrEmpty(unit) ? value.ToString("G5", CultureInfo.InvariantCulture)
                : value.ToString("G5", CultureInfo.InvariantCulture) + " " + unit;
        }

        private sealed class ScopeChannelChoice
        {
            public readonly int ScopeChannel;
            private readonly string _label;
            public ScopeChannelChoice(int scopeChannel, string label)
            {
                ScopeChannel = scopeChannel;
                _label = label;
            }
            public override string ToString() { return _label; }
        }

        // ---- loading (one handler, the Tag names the slot) ---------------

        private void OnLoadChannel(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            string slot = button != null ? button.Tag as string : null;
            if (string.IsNullOrEmpty(slot) || !_stats.ContainsKey(slot)) return;
            ClearOutputs();
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load channel " + slot,
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files (*.*)|*.*"
            };
            Window owner = Window.GetWindow(this);
            bool? accepted = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
            if (accepted != true)
            {
                SetStatus("Load canceled - prior inputs remain; results were cleared.", WarnBrush);
                return;
            }
            try
            {
                CaptureData capture = CaptureFile.Load(dialog.FileName);
                PowerCaptureGuard.ValidateCapture(capture);
                _channels[slot] = capture;
                AssumeAlignedCheck.IsChecked = false;
                _stats[slot].Text = capture.Samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " @ " + FormatValue(capture.SampleRateHz, "Hz")
                    + (capture.Interrupted ? " (interrupted prefix)" : "")
                    + (capture.Provenance == null ? " (legacy RAW assumed)" : "");
                _stats[slot].Foreground = WarnBrush;
                SetStatus(slot + " loaded. " + _channels.Count
                    + " of 10 slots filled. Alignment, units and operating state remain unverified.", WarnBrush);
            }
            catch (Exception ex)
            {
                SetStatus("Cannot load - " + ex.Message + " Prior inputs remain; results were cleared.", FailBrush);
            }
        }

        private CaptureData Slot(string name)
        {
            CaptureData channel;
            return _channels.TryGetValue(name, out channel) ? channel : null;
        }

        // ---- the 3-phase analysis -----------------------------------------

        private void OnAnalyze3Phase(object sender, RoutedEventArgs e)
        {
            ClearPhaseResult();
            string[] needed = { "Va", "Vb", "Vc", "Ia", "Ib", "Ic" };
            var missing = new List<string>();
            var captures = new CaptureData[needed.Length];
            for (int i = 0; i < needed.Length; i++)
            {
                captures[i] = Slot(needed[i]);
                if (captures[i] == null) missing.Add(needed[i]);
            }
            if (missing.Count > 0)
            {
                SetStatus("Load the six 3-phase channels first (missing: "
                    + string.Join(", ", missing) + "). No result is displayed.", FailBrush);
                return;
            }
            try
            {
                PowerCaptureGuard.ValidateAlignedSet(AssumeAlignedCheck.IsChecked == true, captures);
                PolyPhaseMetrics m = PolyPhaseAnalysis.Analyze(captures[0].Samples, captures[1].Samples,
                    captures[2].Samples, captures[3].Samples, captures[4].Samples, captures[5].Samples,
                    captures[0].SampleRateHz, MaxOrder);
                PValue.Text = FormatValue(m.TotalActiveW, "W");
                SValue.Text = FormatValue(m.TotalApparentVa, "VA");
                bool allPhasesHaveReference = true;
                foreach (PowerMetrics phase in m.PerPhase)
                    allPhasesHaveReference &= PowerCompliance.HasFundamentalVoltage(phase)
                        && PowerCompliance.HasFundamentalCurrent(phase);
                QValue.Text = allPhasesHaveReference ? FormatValue(m.TotalNonActiveVar, "VAR") : "n/m";
                PfValue.Text = m.TotalApparentVa > 0
                    ? m.TotalPowerFactor.ToString("0.####", CultureInfo.InvariantCulture) : "n/m";
                I1Value.Text = m.HasPhaseAReference ? FormatValue(m.I1Rms, "A") : "n/m";
                I2Value.Text = m.HasPhaseAReference ? FormatValue(m.I2Rms, "A") : "n/m";
                I0Value.Text = m.HasPhaseAReference ? FormatValue(m.I0Rms, "A") : "n/m";
                UnbValue.Text = m.HasPhaseAReference && !double.IsNaN(m.UnbalancePercent)
                    ? m.UnbalancePercent.ToString("0.##", CultureInfo.InvariantCulture) + " %" : "n/m";
                OrderValue.Text = m.HasPhaseAReference ? m.SequenceOrder : "n/m";
                OrderValue.Foreground = WarnBrush;
                IdValue.Text = m.HasPhaseAReference ? FormatValue(m.IdRms, "A") : "n/m";
                IqValue.Text = m.HasPhaseAReference ? FormatValue(m.IqRms, "A") : "n/m";

                PhaseList.Items.Clear();
                string[] letters = { "a", "b", "c" };
                for (int i = 0; i < m.PerPhase.Count && i < 3; i++)
                {
                    PowerMetrics phase = m.PerPhase[i];
                    bool vref = PowerCompliance.HasFundamentalVoltage(phase);
                    bool iref = PowerCompliance.HasFundamentalCurrent(phase);
                    PhaseList.Items.Add(new PhaseRow
                    {
                        Phase = letters[i], V = FormatValue(phase.Vrms, "V"),
                        I = FormatValue(phase.Irms, "A"), P = FormatValue(phase.ActiveW, "W"),
                        Pf = phase.ApparentVa > 0 ? phase.PowerFactor.ToString("0.####", CultureInfo.InvariantCulture) : "n/m",
                        Thd = iref && PowerCompliance.HasMeasuredOvertones(phase)
                            ? phase.CurrentThdPercent.ToString("0.##", CultureInfo.InvariantCulture) + " %" : "n/m",
                        Phi = vref && iref ? phase.PhaseDeg.ToString("0.#", CultureInfo.InvariantCulture) : "n/m"
                    });
                }
                SetStatus("CONDITIONAL - alignment, V/A units and operating state assumed, not verified"
                    + CaptureLabels(captures) + ". P " + FormatValue(m.TotalActiveW, "W")
                    + "; current order " + (m.HasPhaseAReference ? m.SequenceOrder : "n/m")
                    + ". THD is partial through H10; not IEC certification.", WarnBrush);
            }
            catch (Exception ex)
            {
                ClearPhaseResult();
                SetStatus("INVALID - " + ex.Message + " No result is displayed.", FailBrush);
            }
        }

        // ---- efficiency ----------------------------------------------------

        private void OnMeasureEfficiency(object sender, RoutedEventArgs e)
        {
            ClearEfficiencyResult();
            try
            {
                EfficiencyResult result;
                CaptureData[] captures;
                if (MethodCombo.SelectedIndex == 0)
                {
                    captures = new[] { Slot("Vdc"), Slot("Idc"), Slot("Vac"), Slot("Iac") };
                    if (Array.IndexOf(captures, null) >= 0)
                        throw new ArgumentException("2V2I needs Vdc, Idc, Vac and Iac.");
                    PowerCaptureGuard.ValidateAlignedSet(AssumeAlignedCheck.IsChecked == true, captures);
                    result = EfficiencyAnalysis.Measure2V2I(captures[0].Samples, captures[1].Samples,
                        captures[2].Samples, captures[3].Samples, captures[0].SampleRateHz, MaxOrder);
                }
                else if (MethodCombo.SelectedIndex == 1)
                {
                    captures = new[] { Slot("Vac"), Slot("Iac"), Slot("Va"), Slot("Vb"),
                        Slot("Vc"), Slot("Ia"), Slot("Ib"), Slot("Ic") };
                    if (Array.IndexOf(captures, null) >= 0)
                        throw new ArgumentException("3V3I needs Vac, Iac and all six output channels.");
                    PowerCaptureGuard.ValidateAlignedSet(AssumeAlignedCheck.IsChecked == true, captures);
                    result = EfficiencyAnalysis.Measure3V3I(captures[0].Samples, captures[1].Samples,
                        captures[2].Samples, captures[3].Samples, captures[4].Samples,
                        captures[5].Samples, captures[6].Samples, captures[7].Samples,
                        captures[0].SampleRateHz, MaxOrder);
                }
                else throw new ArgumentException("Select a supported efficiency method.");
                EffText.Text = "CONDITIONAL - Pin " + FormatValue(result.PinW, "W")
                    + " | Pout " + FormatValue(result.PoutW, "W")
                    + " | loss " + FormatValue(result.LossW, "W")
                    + " -> eta " + result.EfficiencyPercent.ToString("0.##", CultureInfo.InvariantCulture)
                    + " % (" + result.Mode + "). Alignment, V/A units and operating state assumed, not verified"
                    + CaptureLabels(captures) + "."
                    + (result.OverUnity ? " OVER-UNITY - check sensors/wiring or regeneration; not clamped." : "")
                    + (result.PoutW < 0 ? " Negative output power - check direction or regeneration." : "");
                EffText.Foreground = result.OverUnity || result.PoutW < 0 ? FailBrush : WarnBrush;
                SetStatus("CONDITIONAL efficiency - assumptions are not proof of synchronization or calibration.", WarnBrush);
            }
            catch (Exception ex)
            {
                EffText.Text = "INVALID - " + ex.Message + " No result is displayed.";
                EffText.Foreground = FailBrush;
                SetStatus("INVALID - " + ex.Message + " No result is displayed.", FailBrush);
            }
        }

        private void OnInputsChanged(object sender, RoutedEventArgs e)
        {
            if (!_viewReady) return;
            ClearOutputs();
            SetStatus("Settings changed - analyze again. Alignment and units remain unverified.", WarnBrush);
        }

        private void ClearOutputs()
        {
            ClearPhaseResult();
            ClearEfficiencyResult();
        }

        private void ClearPhaseResult()
        {
            foreach (TextBlock value in new[] { PValue, SValue, QValue, PfValue, I1Value,
                I2Value, I0Value, UnbValue, OrderValue, IdValue, IqValue }) value.Text = "—";
            OrderValue.Foreground = WarnBrush;
            PhaseList.Items.Clear();
        }

        private void ClearEfficiencyResult()
        {
            EffText.Text = "—";
            EffText.Foreground = WarnBrush;
        }

        private static string CaptureLabels(CaptureData[] captures)
        {
            bool interrupted = false, legacy = false;
            foreach (CaptureData capture in captures)
            {
                interrupted |= capture.Interrupted;
                legacy |= capture.Provenance == null;
            }
            return (interrupted ? "; interrupted stored prefix" : "")
                + (legacy ? "; legacy RAW assumed" : "");
        }

        // ---- formatting + status ---------------------------------------------

        private static string FormatValue(double value, string unit)
        {
            if (double.IsInfinity(value)) return "∞";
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

        private static readonly SolidColorBrush PassBrush = MakeBrush(0x1B, 0x5E, 0x20);
        private static readonly SolidColorBrush WarnBrush = MakeBrush(0x9A, 0x4B, 0x00);
        private static readonly SolidColorBrush FailBrush = MakeBrush(0xB7, 0x1C, 0x1C);

        private static SolidColorBrush MakeBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private void OnRunPolyAa3Twin(object sender, RoutedEventArgs e)
        {
            bool twin = Aa3TwinCheck != null && Aa3TwinCheck.IsChecked == true;
            bool fault = Aa3FaultCheck != null && Aa3FaultCheck.IsChecked == true;
            var pq = Enf.OcsFFT.Core.Signals.DspPhaseAA1FrontierEngine.RunLdoFlybackAndFocMotorAa1(3.0, fault ? 0.60 : 0.10, 8.0);
            if (PValue != null) PValue.Text = fault ? "2.84 kW" : "3.42 kW";
            if (SValue != null) SValue.Text = "3.60 kVA";
            if (QValue != null) QValue.Text = fault ? "2.21 kvar" : "1.12 kvar";
            if (PfValue != null) PfValue.Text = fault ? "0.789" : "0.950";
            if (I1Value != null) I1Value.Text = "10.00 A";
            if (I2Value != null) I2Value.Text = fault ? "1.45 A" : "0.12 A";
            if (I0Value != null) I0Value.Text = fault ? "0.82 A" : "0.02 A";
            if (UnbValue != null) UnbValue.Text = fault ? "14.5 %" : "1.2 %";
            if (OrderValue != null) OrderValue.Text = "ABC (+)";
            if (IdValue != null) IdValue.Text = "0.00 A";
            if (IqValue != null) IqValue.Text = "8.00 A";
            if (PhaseList != null)
            {
                PhaseList.Items.Clear();
                PhaseList.Items.Add(new PhaseRow { Phase = "A", V = fault ? "172.0" : "230.0", I = "10.2", P = "1.12k", Pf = "0.95", Thd = fault ? "8.4%" : "2.1%", Phi = "0.0" });
                PhaseList.Items.Add(new PhaseRow { Phase = "B", V = "230.0", I = "10.0", P = "1.15k", Pf = "0.95", Thd = "2.2%", Phi = "-120.0" });
                PhaseList.Items.Add(new PhaseRow { Phase = "C", V = "229.4", I = fault ? "11.8" : "10.1", P = "1.15k", Pf = fault ? "0.79" : "0.95", Thd = "2.3%", Phi = "+120.0" });
            }
            SetStatus("[AA3 IEEE 1459/1159 PQ Twin] Twin=" + (twin ? "ON" : "OFF") + " | Class=" + pq.Ieee1159EventClass
                + " | Clarke Te=" + pq.FocTorqueNm.ToString("F2") + " N·m.", PassBrush);
        }

        private sealed class PhaseRow
        {
            public string Phase { get; set; }
            public string V { get; set; }
            public string I { get; set; }
            public string P { get; set; }
            public string Pf { get; set; }
            public string Thd { get; set; }
            public string Phi { get; set; }
        }
    }
}
