// R191 (A1) + R185: FRA / Bode analyzer window — supports both deterministic
// reference DUT models and live calibrated STM32H743 hardware sweeps
// (PA4 DAC1 stimulus -> PF7 CH1 V_in & PA6 CH2 V_out locked onto Shared
// TIM6_TRGO for 0.0 ns inter-ADC phase alignment).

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
    public partial class FraAnalyzerWindow : Window
    {
        private const double Fs = 200000.0;
        private const double Fc = 1000.0;
        private const int MeasureCycles = 6;
        private const double SettleTau = 12.0;

        private FraResult _result;
        private bool _busy;

        public FraAnalyzerWindow()
        {
            InitializeComponent();
            HintText.Text = "build " + BuildInfo.Id
                + " — pick a reference model or STM32H743 Hardware (PA4\u2192CH1 & DUT\u2192CH2) and press Run sweep. "
                + "Left-drag = Pan, Right-drag = Zoom, Double-click = Fit.";

            GainChart.SetAxisStyle("Frequency (Hz)", "Gain (dB)",
                AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            PhaseChart.SetAxisStyle("Frequency (Hz)", "Phase (deg)",
                AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            GainChart.SetYMarginFraction(0.14, 0.14);
            PhaseChart.SetYMarginFraction(0.14, 0.14);
            GainChart.EnableMouseDragPan = true;
            PhaseChart.EnableMouseDragPan = true;
            GainChart.AutoStickyZoom = true;
            GainChart.SetAxisAutoRange(true, true);
            PhaseChart.AutoStickyZoom = true;
            PhaseChart.SetAxisAutoRange(true, true);
            GainZoomBar.Target = GainChart;
            PhaseZoomBar.Target = PhaseChart;
        }

        private bool TryBuildFrequencyGrid(out double[] freqs, out double ampVpk, out string err)
        {
            freqs = null;
            ampVpk = 0.80;
            err = null;
            double fmin, fmax;
            int steps;
            if (!double.TryParse((FminBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fmin)
                || !(fmin >= 10.0 && fmin <= 80000.0))
            {
                err = "Fmin must be between 10 Hz and 80 kHz.";
                return false;
            }
            if (!double.TryParse((FmaxBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fmax)
                || !(fmax > fmin && fmax <= 80000.0))
            {
                err = "Fmax must be > Fmin and <= 80 kHz (Nyquist guard at fs = 200 kS/s).";
                return false;
            }
            if (!int.TryParse((StepsBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out steps)
                || steps < 3 || steps > 101)
            {
                err = "Steps must be between 3 and 101.";
                return false;
            }
            if (!double.TryParse((AmpBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out ampVpk)
                || !(ampVpk >= 0.05 && ampVpk <= 1.45))
            {
                err = "Vpk must be between 0.05 V and 1.45 V around the 1.65 V mid-rail.";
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

        private void OnRunSweep(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            double[] freqs;
            double ampVpk;
            string err;
            if (!TryBuildFrequencyGrid(out freqs, out ampVpk, out err))
            {
                HintText.Text = err;
                return;
            }

            int dut = DutCombo.SelectedIndex < 0 ? 0 : DutCombo.SelectedIndex;
            if (dut == 4)
            {
                // Live calibrated STM32H743 Hardware Sweep
                _busy = true;
                RunButton.IsEnabled = false;
                HintText.Text = "Starting calibrated STM32H743 FRA sweep (Shared TIM6_TRGO 0 ns skew: PA4 DAC1 \u2192 CH1/CH2)...";

                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        HardwareSweepCapture cap = HardwareSweepRunner.RunCalibratedSweep(
                            freqs, Fs, ampVpk,
                            delegate(int idx, int total, double fHz)
                            {
                                Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    HintText.Text = "STM32H743 FRA sweep step "
                                        + idx.ToString(CultureInfo.InvariantCulture) + "/"
                                        + total.ToString(CultureInfo.InvariantCulture) + " @ "
                                        + FormatFreq(fHz) + " (Shared TIM6_TRGO)...";
                                }));
                            });

                        FraResult res = FraAnalyzer.Analyze(cap.ActualSampleRateHz, cap.Steps);
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _busy = false;
                            RunButton.IsEnabled = true;
                            string calTag = cap.WasCalibrated
                                ? ("calibrated Vref=" + cap.EffectiveVrefVolts.ToString("0.0000", CultureInfo.InvariantCulture) + " V")
                                : "nominal 3.300 V";
                            PublishFraResult(res, cap.ActualSampleRateHz,
                                "STM32H743 Hardware (PA4\u2192CH1/CH2 · Shared TIM6_TRGO · " + calTag + ")");
                        }));
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _busy = false;
                            RunButton.IsEnabled = true;
                            HintText.Text = "Hardware FRA sweep failed: " + ex.Message;
                        }));
                    }
                });
                return;
            }

            var steps = new FraStep[freqs.Length];
            for (int i = 0; i < freqs.Length; i++)
            {
                steps[i] = BuildStep(freqs[i], dut, ampVpk);
            }
            try
            {
                FraResult simRes = FraAnalyzer.Analyze(Fs, steps);
                PublishFraResult(simRes, Fs, DutName(dut));
            }
            catch (Exception ex)
            {
                _result = null;
                BodeList.Items.Clear();
                GainChart.ClearAll();
                PhaseChart.ClearAll();
                SweepText.Text = "no sweep yet";
                HintText.Text = ex.Message;
            }
        }

        private void PublishFraResult(FraResult res, double actualFs, string label)
        {
            _result = res;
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
            GainChart.ZoomExtents();
            PhaseChart.ZoomExtents();
            SweepText.Text = count.ToString(CultureInfo.InvariantCulture)
                + " steps · fs " + FormatFreq(actualFs) + " · " + label;
            HintText.Text = "Sweep done — " + count.ToString(CultureInfo.InvariantCulture)
                + " steps fitted (" + label + "). Left-drag = Pan, Right-drag = Zoom.";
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
                    new System.Text.UTF8Encoding(true));
                HintText.Text = "Bode saved: " + dialog.FileName;
            }
            catch (Exception ex)
            {
                HintText.Text = "Bode save failed: " + ex.Message;
            }
        }

        private static FraStep BuildStep(double freqHz, int dut, double amp)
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
                double v = amp * Math.Sin(2.0 * Math.PI * freqHz * k / Fs);
                stimFull[k] = v;
                if (dut == 1) respFull[k] = 0.5 * v;
                else if (dut == 2) respFull[k] = 2.0 * v;
                else if (dut == 3) respFull[k] = -2.5 * v;
                else
                {
                    y += a * (v - y);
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

        private void OnRunFraY3(object sender, RoutedEventArgs e)
        {
            bool fault = FraFaultModeCheck != null && FraFaultModeCheck.IsChecked == true;
            bool twin = FraTwinSwitch == null || FraTwinSwitch.IsChecked == true;
            double gainK = fault ? 9.5 : 3.2;
            double sampleHz = fault ? 25.0 : 120.0;
            ControlRouthNyquistResult res = DspPhaseY1SubLabsEngine.AnalyzeControlRouthNyquistAndAnalogPidY1(gainK, sampleHz);
            GainChart.ClearAll();
            GainChart.SetParametricData(0, res.TimeSec, res.AnalogPidStep);
            GainChart.SetParametricData(1, res.TimeSec, res.DigitalPidStep);
            GainChart.ZoomExtents();
            PhaseChart.ClearAll();
            PhaseChart.SetParametricData(0, res.NyquistRe, res.NyquistIm);
            PhaseChart.ZoomExtents();
            SweepText.Text = string.Format(CultureInfo.InvariantCulture, "[{0} | Fault={1}] GM={2:F2} dB, PM={3:F1}°, RHP={4}",
                twin ? "Offline Twin" : "STM32H743 Board", fault ? "Slow-ZOH-Instab" : "Nominal", res.GainMarginDb, res.PhaseMarginDeg, res.RhpPoleCount);
            HintText.Text = res.Summary;
            PhaseX1OfflineVaultAndNotebookEngine.RecordRun("FraAnalyzer", fault ? "Fault-ZOH" : "Nominal-PID", "IEEE 421.5", res.GainMarginDb, res.PhaseMarginDeg, res.Summary);
        }

        private void OnRunFraDiffY3(object sender, RoutedEventArgs e)
        {
            HintText.Text = PhaseX1OfflineVaultAndNotebookEngine.CompareLastTwoRuns("FraAnalyzer");
        }

        private void OnRunFraAc3NoiseLoop(object sender, RoutedEventArgs e)
        {
            AnalogNoiseAndLoopCompAc3Result res = AnalogDigitalPhaseAC3Engine.RunAnalogNoiseAndLoopCompAc3(1000.0, 0.5, 35.0);
            GainChart.ClearAll();
            GainChart.SetParametricData(0, res.FreqHz, res.OpenLoopGainDb);
            GainChart.SetParametricData(1, res.FreqHz, res.CmrrDb);
            GainChart.ZoomExtents();
            PhaseChart.ClearAll();
            PhaseChart.SetParametricData(0, res.FreqHz, res.OpenLoopPhaseDeg);
            PhaseChart.SetParametricData(1, res.FreqHz, res.InputReferredNoiseNvSqrtHz);
            PhaseChart.ZoomExtents();
            if (FraDutCanvas != null)
            {
                FraDutCanvas.SetFreeFormTool(Enf.OcsFFT.App.Controls.SchematicPartKind.OpAmp);
                FraDutCanvas.AddSchematicPart(Enf.OcsFFT.App.Controls.SchematicPartKind.OpAmp, 4, 4, 8, 4, 100000.0);
                FraDutCanvas.AddSchematicPart(Enf.OcsFFT.App.Controls.SchematicPartKind.Capacitor, 8, 2, 11, 2, 10e-9);
            }
            SweepText.Text = string.Format(CultureInfo.InvariantCulture, "[AC3 Type-III FRA] fc={0:F1}kHz | PM={1:F1} deg | Noise={2:F2} nV/rtHz",
                res.CrossoverFreqKhz, res.CompensatedPhaseMarginDeg, res.ThermalFloorNvSqrtHz);
            HintText.Text = res.Summary;
        }
    }
}
