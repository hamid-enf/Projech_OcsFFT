// R196 (B2) + R203 + R185: Impedance / LCR & Thiele-Small analyzer window —
// supports reference R/L/C/RLC models AND live calibrated STM32H743 hardware
// LCR sweeps via a user-entered reference resistor R_ref:
//   PA4 (DAC1) + PF7 (CH1 V_in) ──[ R_ref ]──┬── PA6 (CH2 V_dut)
//                                            └── [ DUT ] ── GND
// Z_dut(f) = V_dut / I_dut = R_ref * H(f) / (1 - H(f)), where H(f) = V_dut / V_in
// is fitted per frequency step under Shared TIM6_TRGO (0.0 ns inter-ADC skew).

using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public partial class ImpedanceAnalyzerWindow : Window
    {
        private const double HardwareFs = 200000.0;

        private Impedance[] _points;
        private double[] _freqs;
        // Belongs to the last published points, not the current combo-box selection.
        private ImpedanceSweepOrigin _publishedOrigin;
        private bool _busy;

        public ImpedanceAnalyzerWindow()
        {
            InitializeComponent();
            HintText.Text = "build " + BuildInfo.Id
                + " — pick a reference R/L/C/RLC model OR STM32H743 Hardware LCR (wire PA4+CH1 \u2192 R_ref \u2192 CH2+DUT \u2192 GND), "
                + "set R_ref(\u03a9), and press Run sweep. Left-drag = Pan, Right-drag = Zoom.";

            MagnitudeChart.SetAxisStyle("Frequency (Hz)", "|Z| (dB\u03a9)",
                AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            PhaseChart.SetAxisStyle("Frequency (Hz)", "Phase (deg)",
                AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            MagnitudeChart.SetYMarginFraction(0.14, 0.14);
            PhaseChart.SetYMarginFraction(0.14, 0.14);
            MagnitudeChart.EnableMouseDragPan = true;
            PhaseChart.EnableMouseDragPan = true;
            MagnitudeChart.AutoStickyZoom = true;
            MagnitudeChart.SetAxisAutoRange(true, true);
            PhaseChart.AutoStickyZoom = true;
            PhaseChart.SetAxisAutoRange(true, true);
            MagnitudeZoomBar.Target = MagnitudeChart;
            PhaseZoomBar.Target = PhaseChart;
        }

        private bool TryParseSweepGrid(out double[] freqs, out double rRefOhms, out string err)
        {
            freqs = null;
            rRefOhms = 100.0;
            err = null;
            double fmin, fmax;
            int steps;
            if (!double.TryParse((RrefBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out rRefOhms)
                || !(rRefOhms > 0.01 && rRefOhms <= 1e7))
            {
                err = "R_ref must be a positive resistance in Ohms (0.01 .. 10M \u03a9).";
                return false;
            }
            if (!double.TryParse((FminBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fmin)
                || !(fmin >= 10.0 && fmin <= 80000.0))
            {
                err = "Fmin must be between 10 Hz and 80 kHz.";
                return false;
            }
            if (!double.TryParse((FmaxBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fmax)
                || !(fmax > fmin && fmax <= 80000.0))
            {
                err = "Fmax must be > Fmin and <= 80 kHz.";
                return false;
            }
            if (!int.TryParse((StepsBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out steps)
                || steps < 3 || steps > 121)
            {
                err = "Steps must be between 3 and 121.";
                return false;
            }

            freqs = new double[steps];
            double logMin = Math.Log10(fmin);
            double logSpan = Math.Log10(fmax) - logMin;
            for (int i = 0; i < steps; i++)
            {
                freqs[i] = Math.Pow(10.0, logMin + logSpan * i / (steps - 1.0));
            }
            return true;
        }

        private static Impedance DividerTransferToImpedance(double gainDb, double phaseDeg, double rRefOhms)
        {
            // H = Vdut/Vin with a physical series reference resistor.
            // The shared Core law refuses ill-conditioned near-open points.
            return ImpedanceDivider.FromTransfer(gainDb, phaseDeg, rRefOhms);
        }

        private void OnRunSweep(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            double[] freqs;
            double rRefOhms;
            string err;
            if (!TryParseSweepGrid(out freqs, out rRefOhms, out err))
            {
                HintText.Text = err;
                return;
            }

            int dut = DutCombo.SelectedIndex < 0 ? 3 : DutCombo.SelectedIndex;
            if (dut == 4)
            {
                _busy = true;
                RunButton.IsEnabled = false;
                HintText.Text = "Starting calibrated STM32H743 LCR sweep via R_ref = "
                    + rRefOhms.ToString("0.###", CultureInfo.InvariantCulture) + " \u03a9 (Shared TIM6_TRGO)...";

                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        HardwareSweepCapture cap = HardwareSweepRunner.RunCalibratedSweep(
                            freqs, HardwareFs, 0.80,
                            delegate(int idx, int total, double fHz)
                            {
                                Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    HintText.Text = "STM32H743 LCR sweep step "
                                        + idx.ToString(CultureInfo.InvariantCulture) + "/"
                                        + total.ToString(CultureInfo.InvariantCulture) + " @ "
                                        + FormatFreq(fHz) + " Hz (R_ref = "
                                        + rRefOhms.ToString("0.##", CultureInfo.InvariantCulture) + " \u03a9)...";
                                }));
                            });

                        FraResult fra = FraAnalyzer.Analyze(cap.ActualSampleRateHz, cap.Steps);
                        int n = fra.Points.Length;
                        var measFreqs = new double[n];
                        var measZ = new Impedance[n];
                        for (int i = 0; i < n; i++)
                        {
                            FraPoint pt = fra.Points[i];
                            measFreqs[i] = pt.FreqHz;
                            measZ[i] = DividerTransferToImpedance(pt.GainDb, pt.PhaseDeg, rRefOhms);
                        }

                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _busy = false;
                            RunButton.IsEnabled = true;
                            string calNote = cap.WasCalibrated
                                ? ("calibrated Vref=" + cap.EffectiveVrefVolts.ToString("0.0000", CultureInfo.InvariantCulture) + " V")
                                : "nominal 3.300 V";
                            PublishImpedanceResult(measFreqs, measZ,
                                "STM32H743 Hardware LCR (R_ref = " + rRefOhms.ToString("0.###", CultureInfo.InvariantCulture)
                                + " \u03a9 · Shared TIM6_TRGO · " + calNote + ")", false,
                                ImpedanceSweepOrigin.HardwareDividerEstimate);
                        }));
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _busy = false;
                            RunButton.IsEnabled = true;
                            HintText.Text = "Hardware LCR sweep failed: " + ex.Message
                                + " No new result was published; any previous sweep remains displayed.";
                        }));
                    }
                });
                return;
            }

            var simPoints = new Impedance[freqs.Length];
            for (int i = 0; i < freqs.Length; i++)
            {
                simPoints[i] = ZOf(dut, freqs[i]);
            }
            PublishImpedanceResult(freqs, simPoints, DutName(dut), dut == 3,
                ImpedanceSweepOrigin.Model);
        }

        private void PublishImpedanceResult(double[] freqs, Impedance[] points, string label,
            bool showRlcResonance, ImpedanceSweepOrigin origin)
        {
            _freqs = freqs;
            _points = points;
            _publishedOrigin = origin;
            int n = points.Length;
            var xs = new double[n];
            var mag = new double[n];
            var phase = new double[n];
            ZList.Items.Clear();
            for (int i = 0; i < n; i++)
            {
                Impedance z = _points[i];
                xs[i] = Math.Log10(_freqs[i]);
                double zMag = Math.Max(1e-9, z.MagnitudeOhms);
                mag[i] = 20.0 * Math.Log10(zMag);
                phase[i] = z.PhaseDeg;
                double lEq, cEq;
                ImpedanceMath.SeriesModel(z, _freqs[i], out lEq, out cEq);
                string equivalent = lEq > 0
                    ? FormatInductance(lEq)
                    : (cEq > 0 ? FormatCapacitance(cEq) : "—");
                ZList.Items.Add(new ZRow(FormatFreq(_freqs[i]),
                    z.MagnitudeOhms.ToString("0.####", CultureInfo.InvariantCulture),
                    z.PhaseDeg.ToString("0.####", CultureInfo.InvariantCulture),
                    z.ReOhms.ToString("0.####", CultureInfo.InvariantCulture),
                    z.ImOhms.ToString("0.####", CultureInfo.InvariantCulture),
                    equivalent));
            }
            MagnitudeChart.SetParametricData(0, xs, mag);
            PhaseChart.SetParametricData(0, xs, phase);
            MagnitudeChart.ZoomExtents();
            PhaseChart.ZoomExtents();

            string note = n.ToString(CultureInfo.InvariantCulture) + " log steps · " + label;
            if (showRlcResonance)
            {
                double f0 = ImpedanceMath.SeriesResonanceHz(0.001, 1e-6);
                note += " — resonance f0 = 1/(2\u03c0\u221a(LC)) = "
                    + f0.ToString("0.###", CultureInfo.InvariantCulture)
                    + " Hz, |Z|min = 10 \u03a9";
            }
            SweepText.Text = note;
            HintText.Text = "Sweep done — " + label + ". Left-drag = Pan, Right-drag = Zoom, Double-click = Fit.";
        }

        private static string FormatInductance(double h)
        {
            if (h >= 1.0) return h.ToString("0.####", CultureInfo.InvariantCulture) + " H";
            if (h >= 1e-3) return (h * 1e3).ToString("0.####", CultureInfo.InvariantCulture) + " mH";
            return (h * 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " \u00b5H";
        }

        private static string FormatCapacitance(double f)
        {
            if (f >= 1e-6) return (f * 1e6).ToString("0.####", CultureInfo.InvariantCulture) + " \u00b5F";
            if (f >= 1e-9) return (f * 1e9).ToString("0.###", CultureInfo.InvariantCulture) + " nF";
            return (f * 1e12).ToString("0.##", CultureInfo.InvariantCulture) + " pF";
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
                case 0: return "the 100 \u03a9 resistor (model)";
                case 1: return "the 1 mH inductor (model)";
                case 2: return "the 1 \u00b5F capacitor (model)";
                default: return "the series RLC (10 \u03a9 \u00b7 1 mH \u00b7 1 \u00b5F model)";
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

        private void OnIdentifyTs(object sender, RoutedEventArgs e)
        {
            if (TsDriverCombo.SelectedIndex == 2)
            {
                if (_points == null || _freqs == null || _points.Length < 7)
                {
                    TsText.Text = "Run a loudspeaker sweep first (e.g. Fmin=15, Fmax=500, Steps=81), then click Identify T/S.";
                    return;
                }
                double reMeas;
                if (!double.TryParse((TsReBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out reMeas)
                    || !(reMeas > 0.1))
                {
                    TsText.Text = "Enter a valid positive DC voice-coil resistance Re(\u03a9).";
                    return;
                }
                var zCurve = new double[_points.Length];
                for (int i = 0; i < _points.Length; i++) zCurve[i] = _points[i].MagnitudeOhms;
                try
                {
                    ThieleSmallResult rm = ThieleSmallMath.Identify(_freqs, zCurve, reMeas);
                    TsText.Text = "measured curve \u2192 fs " + rm.FsHz.ToString("F3", CultureInfo.InvariantCulture)
                        + " Hz \u00b7 Rmax " + rm.RmaxOhms.ToString("F3", CultureInfo.InvariantCulture)
                        + " \u03a9 \u00b7 f1 " + rm.F1Hz.ToString("F3", CultureInfo.InvariantCulture)
                        + " Hz \u00b7 f2 " + rm.F2Hz.ToString("F3", CultureInfo.InvariantCulture) + " Hz"
                        + "\r\nQms " + rm.Qms.ToString("F4", CultureInfo.InvariantCulture)
                        + " \u00b7 Qes " + rm.Qes.ToString("F4", CultureInfo.InvariantCulture)
                        + " \u00b7 Qts " + rm.Qts.ToString("F4", CultureInfo.InvariantCulture);
                }
                catch (ArgumentException ex)
                {
                    TsText.Text = "T/S identification refused: " + ex.Message;
                }
                return;
            }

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
                    + " Hz \u00b7 Rmax " + r.RmaxOhms.ToString("F3", CultureInfo.InvariantCulture)
                    + " \u03a9 \u00b7 f1 " + r.F1Hz.ToString("F3", CultureInfo.InvariantCulture)
                    + " Hz \u00b7 f2 " + r.F2Hz.ToString("F3", CultureInfo.InvariantCulture) + " Hz"
                    + "\r\nQms " + r.Qms.ToString("F4", CultureInfo.InvariantCulture)
                    + " \u00b7 Qes " + r.Qes.ToString("F4", CultureInfo.InvariantCulture)
                    + " \u00b7 Qts " + r.Qts.ToString("F4", CultureInfo.InvariantCulture)
                    + "\r\nhonest scope: free-air off |Z| with Le = 0; Vas needs a second"
                    + " measurement (added mass / test box).";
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
                            lEq > 0 ? "0" : cEq.ToString("R", CultureInfo.InvariantCulture)));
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

        private void OnSaveTouchstone(object sender, RoutedEventArgs e)
        {
            if (_points == null || _freqs == null || _points.Length == 0)
            {
                HintText.Text = "Run a sweep first — there is no impedance result to export.";
                return;
            }
            double z0;
            if (!double.TryParse((TouchstoneZ0Box.Text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out z0)
                || double.IsNaN(z0) || double.IsInfinity(z0) || z0 <= 0)
            {
                HintText.Text = "Enter a finite positive port Z0 in ohms (not the LCR R_ref resistor).";
                return;
            }

            // Complete validation and freeze the entire file BEFORE opening a
            // destination. In particular, a failed new sweep does not relabel
            // the previously published result using the current DUT selection.
            ImpedanceSweepOrigin origin = _publishedOrigin;
            string content;
            try { content = TouchstoneOnePort.Format(_freqs, _points, z0, origin); }
            catch (ArgumentException ex)
            {
                HintText.Text = "S1P export refused: " + ex.Message + " No file was opened.";
                return;
            }

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Touchstone one-port (*.s1p)|*.s1p",
                DefaultExt = ".s1p",
                AddExtension = true,
                OverwritePrompt = false,
                FileName = "impedance_s11.s1p"
            };
            if (dialog.ShowDialog(this) != true) return;
            if (!string.Equals(Path.GetExtension(dialog.FileName), ".s1p", StringComparison.OrdinalIgnoreCase))
            {
                HintText.Text = "S1P export requires a .s1p file name. No file was opened.";
                return;
            }
            try
            {
                // ASCII has no BOM. CreateNew prevents replacing any existing
                // file, including a capture or another exported sweep.
                using (var stream = new FileStream(dialog.FileName, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, System.Text.Encoding.ASCII))
                    writer.Write(content);
                HintText.Text = "Saved " + dialog.FileName + " (computed S11 from the last published "
                    + (origin == ImpedanceSweepOrigin.Model ? "model" : "hardware LCR estimate")
                    + "; no S-parameter port calibration implied).";
            }
            catch (Exception ex)
            {
                HintText.Text = "S1P save failed: " + ex.Message
                    + " Existing files are not overwritten; a new partial file may remain after an I/O error.";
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

        private void OnRunImpedanceY3(object sender, RoutedEventArgs e)
        {
            double rRef = 100.0;
            double.TryParse(RrefBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out rRef);
            bool fault = ImpFaultModeCheck != null && ImpFaultModeCheck.IsChecked == true;
            bool twin = ImpTwinSwitch == null || ImpTwinSwitch.IsChecked == true;
            double esr = fault ? 8.5 : 0.18;
            PassiveDeltaWyeAndParasiticResult res = DspPhaseY1SubLabsEngine.SolvePassiveCircuitAndPhasorY1(Math.Max(1.0, rRef), 1.0, esr, fault ? 45.0 : 12.0);
            MagnitudeChart.ClearAll();
            MagnitudeChart.SetParametricData(0, res.FreqHz, res.IdealImpedanceOhm);
            MagnitudeChart.SetParametricData(1, res.FreqHz, res.ParasiticImpedanceOhm);
            MagnitudeChart.ZoomExtents();
            TsText.Text = string.Format(CultureInfo.InvariantCulture, "[Mode: {0} | Fault={1}]\r\n{2}", twin ? "Offline Physics Twin" : "STM32H743 Board", fault ? "High-ESR/ESL" : "Nominal", res.Summary);
            HintText.Text = "Y3 IEEE 141/315 Δ-Y + ESL/ESR Self-Resonant Impedance plotted (Ideal vs Parasitic).";
            PhaseX1OfflineVaultAndNotebookEngine.RecordRun("ImpedanceAnalyzer", fault ? "Fault-ESR" : "Nominal-SRF", "IEEE 141/315", res.SelfResonantFreqHz, res.RY1, res.Summary);
        }

        private void OnRunImpedanceDiffY3(object sender, RoutedEventArgs e)
        {
            TsText.Text = PhaseX1OfflineVaultAndNotebookEngine.CompareLastTwoRuns("ImpedanceAnalyzer");
            HintText.Text = "Run History Diff loaded from Offline Lab Notebook.";
        }

        private void OnRunImpAc1Bode(object sender, RoutedEventArgs e)
        {
            if (ImpDutCanvas == null) return;
            ImpDutCanvas.SetFreeFormTool(Enf.OcsFFT.App.Controls.SchematicPartKind.Inductor);
            double[] fHz, magDb, phDeg;
            ImpDutCanvas.SolveFreeFormAcBode(out fHz, out magDb, out phDeg);
            MagnitudeChart.ClearAll();
            MagnitudeChart.SetParametricData(0, fHz, magDb);
            MagnitudeChart.ZoomExtents();
            PhaseChart.ClearAll();
            PhaseChart.SetParametricData(0, fHz, phDeg);
            PhaseChart.ZoomExtents();
            TsText.Text = ImpDutCanvas.LastSpiceNetlist;
            HintText.Text = "AC1 Complex Nodal MNA Bode Sweep (10 Hz .. 1 MHz) solved directly from IEEE 315 fixture.";
        }
    }
}
