// R196 (B2): the impedance / LCR analyzer window — the UI face of
// Core's ImpedanceMath (mirror-verified). The demo DUTs are COMPUTED
// models (stated everywhere — never a silent measurement claim): a
// resistor, a pure L, a pure C, or the series RLC whose resonance at
// f0 = 1/(2π√(LC)) = 5032.92 Hz reads |Z| = exactly R = 10 Ω. The
// sweep runs 41 log steps 100 Hz .. 20 kHz; the LCR face rides every
// row: R + X and X read back as an equivalent Ls or Cs (exact for a
// pure component — a mixed RLC reads its NET reactance as one
// equivalent part, said in the hint).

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
    public partial class ImpedanceAnalyzerWindow : Window
    {
        private const int Steps = 41;
        private const double Fmin = 100.0;
        private const double Fmax = 20000.0;

        private Impedance[] _points;
        private double[] _freqs;

        public ImpedanceAnalyzerWindow()
        {
            InitializeComponent();
            HintText.Text = "build " + BuildInfo.Tag
                + " — the demo models are ready: pick a DUT and press Run sweep. "
                + "HONEST SCOPE: the demo DUTs are COMPUTED from the R/L/C you "
                + "pick; a real measurement needs a real reference resistor — the "
                + "engine's FromVI half carries the per-bin V/I division a "
                + "two-channel capture feeds.";
            // R198: the log-frequency axes read in HERTZ (LogDecade ticks),
            // zoom sticks, the scope's toolbar rides both charts
            MagnitudeChart.SetAxisStyle("Frequency (Hz)", "|Z| (dBΩ)",
                AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            PhaseChart.SetAxisStyle("Frequency (Hz)", "Phase (deg)",
                AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            MagnitudeChart.AutoStickyZoom = true;
            PhaseChart.AutoStickyZoom = true;
            MagnitudeZoomBar.Target = MagnitudeChart;
            PhaseZoomBar.Target = PhaseChart;
        }

        private void OnRunSweep(object sender, RoutedEventArgs e)
        {
            int dut = DutCombo.SelectedIndex < 0 ? 3 : DutCombo.SelectedIndex;
            _points = new Impedance[Steps];
            _freqs = new double[Steps];
            for (int i = 0; i < Steps; i++)
            {
                double f = Math.Pow(10.0,
                    Math.Log10(Fmin) + (Math.Log10(Fmax) - Math.Log10(Fmin))
                    * i / (Steps - 1.0));
                _freqs[i] = f;
                _points[i] = ZOf(dut, f);
            }
            var xs = new double[Steps];
            var mag = new double[Steps];
            var phase = new double[Steps];
            ZList.Items.Clear();
            for (int i = 0; i < Steps; i++)
            {
                Impedance z = _points[i];
                xs[i] = Math.Log10(_freqs[i]);
                mag[i] = 20.0 * Math.Log10(z.MagnitudeOhms);
                phase[i] = z.PhaseDeg;
                double lEq, cEq;
                ImpedanceMath.SeriesModel(z, _freqs[i], out lEq, out cEq);
                string equivalent = lEq > 0
                    ? (lEq * 1000.0).ToString("0.####", CultureInfo.InvariantCulture) + " mH"
                    : (cEq > 0
                        ? (cEq * 1e6).ToString("0.####", CultureInfo.InvariantCulture) + " µF"
                        : "—");
                ZList.Items.Add(new ZRow(FormatFreq(_freqs[i]),
                    z.MagnitudeOhms.ToString("0.####", CultureInfo.InvariantCulture),
                    z.PhaseDeg.ToString("0.####", CultureInfo.InvariantCulture),
                    z.ReOhms.ToString("0.####", CultureInfo.InvariantCulture),
                    z.ImOhms.ToString("0.####", CultureInfo.InvariantCulture),
                    equivalent));
            }
            MagnitudeChart.SetParametricData(0, xs, mag);
            PhaseChart.SetParametricData(0, xs, phase);
            MagnitudeChart.ZoomExtents();   // R198: every sweep refits
            PhaseChart.ZoomExtents();
            string note = Steps.ToString(CultureInfo.InvariantCulture)
                + " log steps · 100 Hz .. 20 kHz · " + DutName(dut);
            if (dut == 3)
            {
                double f0 = ImpedanceMath.SeriesResonanceHz(0.001, 1e-6);
                note += " — resonance f0 = 1/(2π√(LC)) = "
                    + f0.ToString("0.###", CultureInfo.InvariantCulture)
                    + " Hz, |Z|min = exactly R = 10 Ω";
            }
            SweepText.Text = note;
            HintText.Text = "Sweep done — " + DutName(dut) + ". The |Z| chart "
                + "rides dBΩ (20·log10|Z|); the Ls/Cs column is the "
                + "series-model readout (exact for a pure component — a mixed "
                + "RLC reads its NET reactance as one equivalent part). "
                + "Computed models, stated: a real measurement needs a real "
                + "reference resistor.";
        }

        private static Impedance ZOf(int dut, double f)
        {
            switch (dut)
            {
                case 0: return ImpedanceMath.Resistor(100.0);
                case 1: return ImpedanceMath.Inductor(0.001, f);
                case 2: return ImpedanceMath.Capacitor(1e-6, f);
                default: return ImpedanceMath.SeriesRlc(10.0, 0.001, 1e-6, f);
            }
        }

        private static string DutName(int dut)
        {
            switch (dut)
            {
                case 0: return "the 100 Ω resistor";
                case 1: return "the 1 mH inductor";
                case 2: return "the 1 µF capacitor";
                default: return "the series RLC (10 Ω · 1 mH · 1 µF)";
            }
        }

        private static string FormatFreq(double hz)
        {
            if (hz >= 1000.0)
            {
                return (hz / 1000.0).ToString("0.##", CultureInfo.InvariantCulture) + "k";
            }
            return hz.ToString("0.##", CultureInfo.InvariantCulture);
        }

        // R203 (the B6 tail, part 2): the free-air Thiele/Small
        // identification off the synthesized demo curve — the self-test
        // construction verbatim (12001 log steps, a decade each side of
        // fs; the k = 0 sample lands exactly on fs).
        private void OnIdentifyTs(object sender, RoutedEventArgs e)
        {
            double re, fs, qms, qes;
            if (TsDriverCombo.SelectedIndex == 1)
            {
                re = 3.5; fs = 28.0; qms = 4.5; qes = 0.38;
            }
            else
            {
                re = 6.2; fs = 47.3; qms = 2.85; qes = 0.52;
            }
            var freq = new double[12001];
            var z = new double[12001];
            for (int k = -6000; k <= 6000; k++)
            {
                int i = k + 6000;
                freq[i] = fs * Math.Pow(10.0, k / 6000.0);
                z[i] = ThieleSmallMath.DriverMagnitudeOhms(re, fs, qms, qes, freq[i]);
            }
            try
            {
                ThieleSmallResult r = ThieleSmallMath.Identify(freq, z, re);
                TsText.Text = "fs " + r.FsHz.ToString("F3", CultureInfo.InvariantCulture)
                    + " Hz · Rmax " + r.RmaxOhms.ToString("F3", CultureInfo.InvariantCulture)
                    + " Ω · f1 " + r.F1Hz.ToString("F3", CultureInfo.InvariantCulture)
                    + " Hz · f2 " + r.F2Hz.ToString("F3", CultureInfo.InvariantCulture) + " Hz"
                    + "\r\nQms " + r.Qms.ToString("F4", CultureInfo.InvariantCulture)
                    + " · Qes " + r.Qes.ToString("F4", CultureInfo.InvariantCulture)
                    + " · Qts " + r.Qts.ToString("F4", CultureInfo.InvariantCulture)
                    + "\r\nhonest scope: free-air off |Z| with Le = 0; Vas needs a second"
                    + " measurement (added mass / test box) — a later epoch.";
            }
            catch (ArgumentException ex)
            {
                TsText.Text = ex.Message;
            }
        }

        private void OnSaveCsv(object sender, RoutedEventArgs e)
        {
            if (_points == null || _points.Length == 0)
            {
                HintText.Text = "Run a sweep first — there is no impedance table to save yet.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "CSV with BOM (*.csv)|*.csv|All files|*.*",
                FileName = "impedance.csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                using (var writer = new StreamWriter(dialog.FileName, false,
                    new System.Text.UTF8Encoding(true)))
                {
                    writer.WriteLine("freq_hz,z_mag_ohm,phase_deg,r_ohm,x_ohm,ls_h,cs_f");
                    for (int i = 0; i < _points.Length; i++)
                    {
                        double lEq, cEq;
                        ImpedanceMath.SeriesModel(_points[i], _freqs[i],
                            out lEq, out cEq);
                        writer.WriteLine(string.Join(",",
                            _freqs[i].ToString("R", CultureInfo.InvariantCulture),
                            _points[i].MagnitudeOhms.ToString("R", CultureInfo.InvariantCulture),
                            _points[i].PhaseDeg.ToString("R", CultureInfo.InvariantCulture),
                            _points[i].ReOhms.ToString("R", CultureInfo.InvariantCulture),
                            _points[i].ImOhms.ToString("R", CultureInfo.InvariantCulture),
                            lEq.ToString("R", CultureInfo.InvariantCulture),
                            cEq.ToString("R", CultureInfo.InvariantCulture)));
                    }
                }
                HintText.Text = "Saved " + dialog.FileName
                    + " (" + _points.Length.ToString(CultureInfo.InvariantCulture)
                    + " rows, UTF-8 BOM).";
            }
            catch (Exception ex)
            {
                HintText.Text = "Save failed: " + ex.Message;
            }
        }

        private sealed class ZRow
        {
            public string Freq { get; private set; }
            public string Magnitude { get; private set; }
            public string Phase { get; private set; }
            public string SeriesR { get; private set; }
            public string SeriesX { get; private set; }
            public string Equivalent { get; private set; }

            public ZRow(string freq, string magnitude, string phase,
                string seriesR, string seriesX, string equivalent)
            {
                Freq = freq;
                Magnitude = magnitude;
                Phase = phase;
                SeriesR = seriesR;
                SeriesX = seriesX;
                Equivalent = equivalent;
            }
        }
    }
}
