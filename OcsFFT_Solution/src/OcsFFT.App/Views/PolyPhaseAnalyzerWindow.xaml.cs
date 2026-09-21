// =====================================================================
// ENF OcsFFT - App / Views / PolyPhaseAnalyzerWindow.xaml.cs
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
    public partial class PolyPhaseAnalyzerWindow : Window
    {
        private const int MaxOrder = 10;

        private sealed class Channel
        {
            public double[] Samples;
            public double Fs;
        }

        private readonly Dictionary<string, Channel> _channels =
            new Dictionary<string, Channel>();
        private readonly Dictionary<string, TextBlock> _stats =
            new Dictionary<string, TextBlock>();

        public PolyPhaseAnalyzerWindow()
        {
            InitializeComponent();
            _stats["Va"] = VaStat; _stats["Vb"] = VbStat; _stats["Vc"] = VcStat;
            _stats["Ia"] = IaStat; _stats["Ib"] = IbStat; _stats["Ic"] = IcStat;
            _stats["Vdc"] = VdcStat; _stats["Idc"] = IdcStat;
            _stats["Vac"] = VacStat; _stats["Iac"] = IacStat;
        }

        // ---- loading (one handler, the Tag names the slot) ---------------

        private void OnLoadChannel(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            string slot = button != null ? button.Tag as string : null;
            if (string.IsNullOrEmpty(slot)) return;
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load channel " + slot,
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                CaptureData capture = CaptureFile.Load(dialog.FileName);
                if (capture == null || capture.Samples == null
                    || capture.Samples.Length == 0)
                {
                    SetStatus("Cannot load - the capture is empty.", FailBrush);
                    return;
                }
                _channels[slot] = new Channel
                {
                    Samples = capture.Samples,
                    Fs = capture.SampleRateHz
                };
                _stats[slot].Text = capture.Samples.Length.ToString("N0",
                    CultureInfo.InvariantCulture) + " @ "
                    + FormatValue(capture.SampleRateHz, "Hz");
                _stats[slot].Foreground = PassBrush;
                SetStatus(slot + " loaded. "
                    + _channels.Count + " of 10 slot(s) filled.", null);
            }
            catch (Exception ex)
            {
                SetStatus("Cannot load - " + ex.Message, FailBrush);
            }
        }

        private Channel Slot(string name)
        {
            Channel channel;
            return _channels.TryGetValue(name, out channel) ? channel : null;
        }

        // ---- the 3-phase analysis -----------------------------------------

        private void OnAnalyze3Phase(object sender, RoutedEventArgs e)
        {
            string[] needed = { "Va", "Vb", "Vc", "Ia", "Ib", "Ic" };
            var missing = new List<string>();
            foreach (string slot in needed)
            {
                if (Slot(slot) == null) missing.Add(slot);
            }
            if (missing.Count > 0)
            {
                SetStatus("Load the six 3-phase channels first (missing: "
                    + string.Join(", ", missing) + ").", FailBrush);
                return;
            }
            Channel va = Slot("Va");
            double fs = va.Fs;
            foreach (KeyValuePair<string, Channel> entry in _channels)
            {
                if (entry.Value.Fs != fs && Array.IndexOf(needed, entry.Key) >= 0)
                {
                    SetStatus("INVALID - channel " + entry.Key + " was sampled at "
                        + FormatValue(entry.Value.Fs, "Hz") + " but Va is "
                        + FormatValue(fs, "Hz") + "; paired analysis needs one clock.",
                        FailBrush);
                    return;
                }
            }
            PolyPhaseMetrics m;
            try
            {
                m = PolyPhaseAnalysis.Analyze(va.Samples, Slot("Vb").Samples,
                    Slot("Vc").Samples, Slot("Ia").Samples, Slot("Ib").Samples,
                    Slot("Ic").Samples, fs, MaxOrder);
            }
            catch (Exception ex)
            {
                SetStatus("INVALID - " + ex.Message, FailBrush);
                return;
            }

            PValue.Text = FormatValue(m.TotalActiveW, "W");
            SValue.Text = FormatValue(m.TotalApparentVa, "VA");
            QValue.Text = FormatValue(m.TotalNonActiveVar, "VAR");
            PfValue.Text = m.TotalPowerFactor.ToString("0.####",
                CultureInfo.InvariantCulture);
            I1Value.Text = FormatValue(m.I1Rms, "A");
            I2Value.Text = FormatValue(m.I2Rms, "A");
            I0Value.Text = FormatValue(m.I0Rms, "A");
            UnbValue.Text = double.IsNaN(m.UnbalancePercent) ? "—"
                : m.UnbalancePercent.ToString("0.##", CultureInfo.InvariantCulture) + " %";
            OrderValue.Text = m.SequenceOrder;
            OrderValue.Foreground = m.SequenceOrder == "ACB" ? FailBrush
                : m.SequenceOrder == "ABC" ? PassBrush : OrderValue.Foreground;
            IdValue.Text = FormatValue(m.IdRms, "A");
            IqValue.Text = FormatValue(m.IqRms, "A");

            PhaseList.Items.Clear();
            string[] letters = { "a", "b", "c" };
            for (int i = 0; i < m.PerPhase.Count && i < 3; i++)
            {
                PowerMetrics phase = m.PerPhase[i];
                PhaseList.Items.Add(new PhaseRow
                {
                    Phase = letters[i],
                    V = FormatValue(phase.Vrms, "V"),
                    I = FormatValue(phase.Irms, "A"),
                    P = FormatValue(phase.ActiveW, "W"),
                    Pf = phase.PowerFactor.ToString("0.####",
                        CultureInfo.InvariantCulture),
                    Thd = phase.CurrentThdPercent.ToString("0.##",
                        CultureInfo.InvariantCulture) + " %",
                    Phi = phase.PhaseDeg.ToString("0.#",
                        CultureInfo.InvariantCulture)
                });
            }

            string unbalance = double.IsNaN(m.UnbalancePercent)
                ? "no positive sequence - no unbalance verdict"
                : "unbalance " + m.UnbalancePercent.ToString("0.##",
                    CultureInfo.InvariantCulture) + " %";
            SetStatus("Analyzed - P " + FormatValue(m.TotalActiveW, "W")
                + ", order " + m.SequenceOrder + ", " + unbalance + ".", PassBrush);
        }

        // ---- efficiency ----------------------------------------------------

        private void OnMeasureEfficiency(object sender, RoutedEventArgs e)
        {
            EfficiencyResult result;
            try
            {
                if (MethodCombo.SelectedIndex == 0)
                {
                    Channel vdc = Slot("Vdc"), idc = Slot("Idc");
                    Channel vac = Slot("Vac"), iac = Slot("Iac");
                    if (vdc == null || idc == null || vac == null || iac == null)
                    {
                        SetStatus("2V2I needs the DC pair (Vdc, Idc) and the "
                            + "1-phase AC pair (V, I).", FailBrush);
                        return;
                    }
                    result = EfficiencyAnalysis.Measure2V2I(vdc.Samples, idc.Samples,
                        vac.Samples, iac.Samples, vac.Fs, MaxOrder);
                }
                else
                {
                    Channel vac = Slot("Vac"), iac = Slot("Iac");
                    if (vac == null || iac == null)
                    {
                        SetStatus("3V3I needs the 1-phase AC input pair (V, I).",
                            FailBrush);
                        return;
                    }
                    Channel va = Slot("Va");
                    if (va == null || Slot("Vb") == null || Slot("Vc") == null
                        || Slot("Ia") == null || Slot("Ib") == null
                        || Slot("Ic") == null)
                    {
                        SetStatus("3V3I uses this window's 3-phase set as the "
                            + "output - load all six channels first.", FailBrush);
                        return;
                    }
                    if (vac.Fs != va.Fs)
                    {
                        SetStatus("INVALID - the input pair (" + FormatValue(vac.Fs, "Hz")
                            + ") and the 3-phase set (" + FormatValue(va.Fs, "Hz")
                            + ") were sampled at different rates.", FailBrush);
                        return;
                    }
                    result = EfficiencyAnalysis.Measure3V3I(vac.Samples, iac.Samples,
                        va.Samples, Slot("Vb").Samples, Slot("Vc").Samples,
                        Slot("Ia").Samples, Slot("Ib").Samples, Slot("Ic").Samples,
                        va.Fs, MaxOrder);
                }
            }
            catch (Exception ex)
            {
                EffText.Text = "INVALID - " + ex.Message;
                EffText.Foreground = FailBrush;
                return;
            }

            EffText.Text = "Pin " + FormatValue(result.PinW, "W")
                + " | Pout " + FormatValue(result.PoutW, "W")
                + " | loss " + FormatValue(result.LossW, "W")
                + " -> eta " + result.EfficiencyPercent.ToString("0.##",
                    CultureInfo.InvariantCulture) + " %  (" + result.Mode + ")"
                + (result.OverUnity
                    ? "  OVER-UNITY reading - check sensors/wiring (regeneration reads high too); reported, never clamped."
                    : "");
            EffText.Foreground = result.OverUnity ? FailBrush : PassBrush;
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
        private static readonly SolidColorBrush FailBrush = MakeBrush(0xB7, 0x1C, 0x1C);

        private static SolidColorBrush MakeBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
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
