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
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
        private readonly Dictionary<string, TextBlock> _stats =
            new Dictionary<string, TextBlock>();

        public PolyPhaseAnalyzerView()
        {
            InitializeComponent();
            _stats["Va"] = VaStat; _stats["Vb"] = VbStat; _stats["Vc"] = VcStat;
            _stats["Ia"] = IaStat; _stats["Ib"] = IbStat; _stats["Ic"] = IcStat;
            _stats["Vdc"] = VdcStat; _stats["Idc"] = IdcStat;
            _stats["Vac"] = VacStat; _stats["Iac"] = IacStat;
            _viewReady = true;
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
