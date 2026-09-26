// R191 (A1): the FRA / Bode analyzer window — the UI face of Core's
// FraAnalyzer (mirror-verified). The demo sweep is the EXACT twin of
// FraAnalyzerTests' builder: fs = 200 kHz, a 1 V sine stepped through
// 100 Hz .. 10 kHz (7 steps), 6 measured cycles per step, and the
// settle region (the max of 2 cycles or 12 time constants) sliced away
// before the fit — the engine measures exactly the steady window it is
// given. The trivial DUTs (×0.5, ×2, ×−2.5) prove the gain/phase
// arithmetic; the RC low-pass is the one-pole IIR at fc = 1 kHz.

using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public partial class FraAnalyzerWindow : Window
    {
        private const double Fs = 200000.0;      // the demo sample rate
        private const double Fc = 1000.0;        // the RC demo corner
        private const int MeasureCycles = 6;     // steady cycles per step
        private const double SettleTau = 12.0;   // settle 12 tau (or 2 cycles)

        private static readonly double[] SweepFreqs =
        {
            100.0, 200.0, 500.0, 1000.0, 2000.0, 5000.0, 10000.0
        };

        private FraResult _result;

        public FraAnalyzerWindow()
        {
            InitializeComponent();
            HintText.Text = "build " + BuildInfo.Tag
                + " — the demo sweep is ready: pick a DUT and press Run sweep. "
                + "The gain and phase are fitted per step (a 3-parameter sine "
                + "fit on both sides); the RC corner at fc = 1 kHz reads about "
                + "−3.01 dB / −45°.";
            // R198: the log-frequency axes read in HERTZ now (the tick
            // raises 10^log10(f) then formats in SI) — not the bare
            // 2..4 decades; zoom sticks; the scope's toolbar rides both
            GainChart.SetAxisStyle("Frequency (Hz)", "Gain (dB)",
                AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            PhaseChart.SetAxisStyle("Frequency (Hz)", "Phase (deg)",
                AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            GainChart.AutoStickyZoom = true;
            PhaseChart.AutoStickyZoom = true;
            GainZoomBar.Target = GainChart;
            PhaseZoomBar.Target = PhaseChart;
        }

        private void OnRunSweep(object sender, RoutedEventArgs e)
        {
            int dut = DutCombo.SelectedIndex < 0 ? 0 : DutCombo.SelectedIndex;
            var steps = new FraStep[SweepFreqs.Length];
            for (int i = 0; i < SweepFreqs.Length; i++)
            {
                steps[i] = BuildStep(SweepFreqs[i], dut);
            }
            try
            {
                _result = FraAnalyzer.Analyze(Fs, steps);
            }
            catch (Exception ex)
            {
                _result = null;
                BodeList.Items.Clear();
                GainChart.ClearAll();
                PhaseChart.ClearAll();
                SweepText.Text = "no sweep yet";
                HintText.Text = ex.Message;
                return;
            }
            int count = _result.Points.Length;
            var xs = new double[count];
            var gain = new double[count];
            var phase = new double[count];
            BodeList.Items.Clear();
            for (int i = 0; i < count; i++)
            {
                FraPoint point = _result.Points[i];
                xs[i] = Math.Log10(point.FreqHz);
                gain[i] = point.GainDb;
                phase[i] = point.PhaseDeg;
                BodeList.Items.Add(new BodeRow(FormatFreq(point.FreqHz),
                    point.GainDb.ToString("0.000", CultureInfo.InvariantCulture),
                    point.PhaseDeg.ToString("0.000", CultureInfo.InvariantCulture)));
            }
            GainChart.SetParametricData(0, xs, gain);
            PhaseChart.SetParametricData(0, xs, phase);
            GainChart.ZoomExtents();    // R198: every sweep refits
            PhaseChart.ZoomExtents();
            SweepText.Text = count.ToString(CultureInfo.InvariantCulture)
                + " steps · fs 200 kHz · 6 cycles per step · " + DutName(dut);
            HintText.Text = "Sweep done — " + count.ToString(CultureInfo.InvariantCulture)
                + " steps fitted (" + DutName(dut) + "). The stimulus and "
                + "response windows are 6 steady cycles each; the settle "
                + "region is sliced away before the fit, so the engine "
                + "measures exactly what it is given.";
        }

        private void OnSaveCsv(object sender, RoutedEventArgs e)
        {
            if (_result == null || _result.Points.Length == 0)
            {
                HintText.Text = "Run a sweep first — there is no Bode table to save yet.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save the Bode table",
                Filter = "CSV bode (*.csv)|*.csv|All files|*.*",
                FileName = "bode-"
                    + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                var builder = new System.Text.StringBuilder();
                builder.Append("freq_hz,gain_db,phase_deg\n");
                for (int i = 0; i < _result.Points.Length; i++)
                {
                    FraPoint point = _result.Points[i];
                    builder.Append(point.FreqHz.ToString("R", CultureInfo.InvariantCulture));
                    builder.Append(',');
                    builder.Append(point.GainDb.ToString("R", CultureInfo.InvariantCulture));
                    builder.Append(',');
                    builder.Append(point.PhaseDeg.ToString("R", CultureInfo.InvariantCulture));
                    builder.Append("\n");
                }
                File.WriteAllText(dialog.FileName, builder.ToString(),
                    new System.Text.UTF8Encoding(true));   // BOM: Excel opens it clean
                HintText.Text = "Bode saved: " + dialog.FileName;
            }
            catch (Exception ex)
            {
                HintText.Text = "Bode save failed: " + ex.Message;
            }
        }

        /// <summary>The exact twin of the test's BuildArrays: the settle
        /// region sliced away, the max of 2 cycles or 12 time constants,
        /// 6 measured cycles. The engine settles nothing — this builder
        /// owns the honesty.</summary>
        private static FraStep BuildStep(double freqHz, int dut)
        {
            double cycle = Fs / freqHz;
            double settle = Math.Max(2.0 * cycle, SettleTau * Fs / (2.0 * Math.PI * Fc));
            int settleN = (int)Math.Round(settle);
            int total = settleN + (int)Math.Round(MeasureCycles * cycle);
            var stimFull = new double[total];
            var respFull = new double[total];
            double a = 1.0 - Math.Exp(-2.0 * Math.PI * Fc / Fs);
            double y = 0.0;
            for (int k = 0; k < total; k++)
            {
                double v = Math.Sin(2.0 * Math.PI * freqHz * k / Fs);
                stimFull[k] = v;
                if (dut == 1) respFull[k] = 0.5 * v;
                else if (dut == 2) respFull[k] = 2.0 * v;
                else if (dut == 3) respFull[k] = -2.5 * v;
                else
                {
                    y += a * (v - y);   // the one-pole IIR at fc
                    respFull[k] = y;
                }
            }
            int measured = total - settleN;
            var stim = new double[measured];
            var resp = new double[measured];
            Buffer.BlockCopy(stimFull, settleN * 8, stim, 0, measured * 8);
            Buffer.BlockCopy(respFull, settleN * 8, resp, 0, measured * 8);
            return new FraStep { FreqHz = freqHz, Stimulus = stim, Response = resp };
        }

        private static string DutName(int dut)
        {
            if (dut == 1) return "attenuator ×0.5";
            if (dut == 2) return "gain ×2";
            if (dut == 3) return "inverter ×−2.5";
            return "RC low-pass (fc = 1 kHz)";
        }

        private static string FormatFreq(double freqHz)
        {
            if (freqHz >= 1000.0)
            {
                return (freqHz / 1000.0).ToString("0.###", CultureInfo.InvariantCulture) + " kHz";
            }
            return freqHz.ToString("0.###", CultureInfo.InvariantCulture) + " Hz";
        }

        /// <summary>One display row of the Bode table.</summary>
        private sealed class BodeRow
        {
            public string Freq { get; private set; }
            public string Gain { get; private set; }
            public string Phase { get; private set; }

            public BodeRow(string freq, string gain, string phase)
            {
                Freq = freq;
                Gain = gain;
                Phase = phase;
            }
        }
    }
}
