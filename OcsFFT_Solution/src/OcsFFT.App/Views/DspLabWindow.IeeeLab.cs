// =====================================================================
// ENF OcsFFT — App / Views / DspLabWindow.IeeeLab.cs
// ---------------------------------------------------------------------
// Tab 10 of DspLabWindow: IEEE Computational Standards & Spectral Lab.
//   10A: IEEE 1241 (ADC INL/DNL, ERBW) · IEEE 1057 (4-Param Sine Fit) · IEEE 1658 (DAC Glitch)
//   10B: IEEE 754 (FP16/BF16/FP32) vs Q1.15 · Zero-Input Limit Cycles · Lattice
//   10C: Welch PSD (+95% CI) · Multitaper (DPSS) · Burg AR · MUSIC Super-Resolution
//   10D: Morlet CWT Scalogram · Haar DWT · Hilbert Envelope/InstFreq · Cepstrum · Coherence
//   10E: IEEE 181 Pulse · Eye Diagram · Jitter (RJ/PJ/TJ) · RLS vs Kalman · Farrow
// Compatible with .NET Framework 4.7.2 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    public partial class DspLabWindow
    {
        private Ieee1241AdcResult _ieee1241Result;
        private Ieee754ArithmeticResult _ieee754Result;
        private SpectralEstimationResult _ieeeSpecResult;
        private TimeFreqAdvancedResult _ieeeTfResult;
        private PulseEyeAdaptiveResult _ieee181Result;

        private void InitializeIeeeLabCharts()
        {
            if (Ieee1241TopChart == null) return;
            SetupChart(Ieee1241TopChart, "ADC Code", "Error (LSB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(Ieee1241BotChart, "Input Freq (Hz)", "ENOB (bits)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            SetupChart(Ieee754TopChart, "Normalized Freq (f/fs)", "Magnitude (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(Ieee754BotChart, "Sample n", "Amplitude", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(IeeeSpecTopChart, "Frequency (Hz)", "PSD (dB/Hz)", AxisTickStyle.Si, AxisTickStyle.Plain);
            SetupChart(IeeeSpecBotChart, "Frequency (Hz)", "PSD / Pseudospectrum (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
            SetupChart(IeeeTfBotChart, "Time / Freq", "Value", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(Ieee181TopChart, "Unit Interval (UI)", "Voltage (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(Ieee181BotChart, "Sample / UI", "Value", AxisTickStyle.Plain, AxisTickStyle.Plain);
        }

        // ==================================================================
        // 10A: IEEE 1241 / 1057 / 1658
        // ==================================================================
        private void OnIeee1241ParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync) RunIeee1241Lab();
        }

        private void OnRunIeee1241Lab(object sender, RoutedEventArgs e)
        {
            RunIeee1241Lab();
            AnnounceSim("Tab 10A IEEE 1241/1057 ADC & 4-Param Fit simulated");
        }

        private static bool IeeeFinite(TextBox box, out double value)
        {
            value = 0;
            return box != null && double.TryParse(box.Text.Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value)
                && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool IeeeInteger(TextBox box, out int value)
        {
            value = 0;
            return box != null && int.TryParse(box.Text.Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value);
        }

        private void RunIeee1241Lab()
        {
            if (Ieee1241TopChart == null) return;
            int bits = 10;
            double fs = 1000000.0, fin = 113456.0, inlAmp = 1.2, jitPs = 35.0;
            if (!IeeeInteger(IeeeAdcBitsBox, out bits) || bits < 6 || bits > 12
                || !IeeeFinite(IeeeAdcFsBox, out fs) || fs < 1000
                || !IeeeFinite(IeeeAdcFinBox, out fin) || fin <= 0 || fin >= fs * 0.48
                || !IeeeFinite(IeeeInlAmpBox, out inlAmp) || Math.Abs(inlAmp) > 10
                || !IeeeFinite(IeeeAperturePsBox, out jitPs) || jitPs < 0)
            { Ieee1241ReadoutBox.Text = "Invalid ADC parameters (6..12 bits, Fs≥1000, 0<Fin<0.48Fs, finite INL ±10 LSB, jitter≥0). Previous result kept."; return; }
            bool coherent = IeeeCoherentCheck != null && IeeeCoherentCheck.IsChecked == true;

            _ieee1241Result = IeeeDspStandardsEngine.AnalyzeIeee1241Adc(bits, fs, fin, coherent, inlAmp, jitPs);

            int topView = IeeeAdcTopViewCombo != null ? Math.Max(0, IeeeAdcTopViewCombo.SelectedIndex) : 0;
            Ieee1241TopChart.ClearAll();
            if (topView == 1)
            {
                Ieee1241TopTitle.Text = "IEEE 1057 4-PARAMETER SINE-FIT RESIDUAL (Quantization + INL + Jitter Error)";
                Ieee1241TopChart.SetAxisStyle("Time (s)", "Residual (V)", AxisTickStyle.Time, AxisTickStyle.Plain);
                Ieee1241TopChart.SetParametricData(6, _ieee1241Result.ResidualTimeSec, _ieee1241Result.ResidualVolts);
            }
            else
            {
                Ieee1241TopTitle.Text = "IEEE 1241 HISTOGRAM: ■ DNL (LSB)  ■ INL Endpoint  ■ INL Best-Fit";
                Ieee1241TopChart.SetAxisStyle("ADC Output Code", "Nonlinearity (LSB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                Ieee1241TopChart.SetParametricData(0, _ieee1241Result.Codes, _ieee1241Result.DnlLsb);
                Ieee1241TopChart.SetParametricData(1, _ieee1241Result.Codes, _ieee1241Result.InlEndpointLsb);
                Ieee1241TopChart.SetParametricData(2, _ieee1241Result.Codes, _ieee1241Result.InlBestFitLsb);
                Ieee1241TopChart.SetHorizontalGuides(new[] { -0.5, 0.5 }, new[] { "-0.5 LSB", "+0.5 LSB" }, new[] { true, true });
            }
            Ieee1241TopChart.ZoomExtents();

            int botView = IeeeAdcBotViewCombo != null ? Math.Max(0, IeeeAdcBotViewCombo.SelectedIndex) : 0;
            Ieee1241BotChart.ClearAll();
            if (botView == 1)
            {
                Ieee1241BotTitle.Text = "IEEE 1658 DAC MAJOR-CARRY GLITCH (0111... -> 1000... Settling)";
                Ieee1241BotChart.SetAxisStyle("Time (ns)", "DAC Output (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                Ieee1241BotChart.SetParametricData(2, _ieee1241Result.DacTimeNs, _ieee1241Result.DacOutputV);
            }
            else
            {
                Ieee1241BotTitle.Text = "ENOB vs INPUT FREQUENCY (APERTURE JITTER ROLL-OFF & ERBW)";
                var logF = new double[_ieee1241Result.SweepFreqHz.Length];
                for (int i = 0; i < logF.Length; i++) logF[i] = Math.Log10(_ieee1241Result.SweepFreqHz[i]);
                Ieee1241BotChart.SetAxisStyle("Input Frequency (Hz)", "Effective Bits (ENOB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                Ieee1241BotChart.SetParametricData(1, logF, _ieee1241Result.SweepEnob);
            }
            Ieee1241BotChart.ZoomExtents();

            var sb = new StringBuilder();
            sb.AppendLine("=== IEEE STD 1241-2010 ADC CHARACTERIZATION ===");
            sb.AppendLine("Bits=" + _ieee1241Result.Bits + " | fs=" + _ieee1241Result.SampleRateHz.ToString("F0", CultureInfo.InvariantCulture)
                + " Hz | fin=" + _ieee1241Result.FinHz.ToString("F2", CultureInfo.InvariantCulture) + " Hz (" + (_ieee1241Result.Coherent ? "Coherent" : "Non-Coherent") + ")");
            sb.AppendLine("Max |DNL| = " + _ieee1241Result.MaxAbsDnlLsb.ToString("F3", CultureInfo.InvariantCulture) + " LSB  |  Unobserved bins = " + _ieee1241Result.UnobservedInteriorBins
                + "  |  Missing codes = N/A (histogram insufficient to certify a zero-width code)");
            sb.AppendLine("Max |INL| (Best-Fit) = " + _ieee1241Result.MaxAbsInlLsb.ToString("F3", CultureInfo.InvariantCulture) + " LSB");
            sb.AppendLine("Predicted ERBW (-0.5b) = " + (double.IsNaN(_ieee1241Result.ErbwHz)
                ? "not crossed within 0..Nyquist" : (_ieee1241Result.ErbwHz / 1000.0).ToString("F1", CultureInfo.InvariantCulture) + " kHz"));
            sb.AppendLine();
            sb.AppendLine("=== IEEE STD 1057 4-PARAMETER SINE FIT ===");
            sb.AppendLine("Fitted f = " + _ieee1241Result.SineFitFreqHz.ToString("F3", CultureInfo.InvariantCulture) + " Hz  |  Amp = " + _ieee1241Result.SineFitAmplitudeV.ToString("F4", CultureInfo.InvariantCulture) + " V");
            sb.AppendLine("SINAD = " + _ieee1241Result.SineFitSinadDb.ToString("F2", CultureInfo.InvariantCulture) + " dB  |  ENOB = " + _ieee1241Result.SineFitEnob.ToString("F2", CultureInfo.InvariantCulture) + " bits");
            sb.AppendLine();
            sb.AppendLine("=== IEEE STD 1658 DAC MAJOR-CARRY GLITCH ===");
            sb.AppendLine("Glitch Impulse Area = " + _ieee1241Result.DacGlitchAreaPvs.ToString("F2", CultureInfo.InvariantCulture) + " pV*s  |  0.5-LSB Settling = " + _ieee1241Result.DacSettlingNs.ToString("F1", CultureInfo.InvariantCulture) + " ns");
            Ieee1241ReadoutBox.Text = sb.ToString();
        }

        // ==================================================================
        // 10B: IEEE 754 (FP16/BF16/FP32) vs Q1.15 FIXED-POINT & LIMIT CYCLES
        // ==================================================================
        private void OnRunIeee754Lab(object sender, RoutedEventArgs e)
        {
            RunIeee754Lab();
            AnnounceSim("Tab 10B IEEE 754 FP/BF16 & Kahan Precision simulated");
        }

        private void RunIeee754Lab()
        {
            if (Ieee754TopChart == null) return;
            double r = 0.985, w0 = 0.08;
            if (!IeeeFinite(Ieee754PoleRBox, out r) || r < 0.75 || r > 0.992
                || !IeeeFinite(Ieee754FreqBox, out w0) || w0 < 0.03 || w0 > 0.45)
            { Ieee754ReadoutBox.Text = "Invalid FP parameters: finite pole radius 0.75..0.992 and normalized frequency 0.03..0.45. Previous result kept."; return; }

            _ieee754Result = IeeeDspStandardsEngine.AnalyzeIeee754AndFixedPoint(r, w0);

            Ieee754TopChart.ClearAll();
            Ieee754TopChart.SetParametricData(4, _ieee754Result.FreqHz, _ieee754Result.Fp64MagDb);
            Ieee754TopChart.SetParametricData(0, _ieee754Result.FreqHz, _ieee754Result.Fp16MagDb);
            Ieee754TopChart.SetParametricData(6, _ieee754Result.FreqHz, _ieee754Result.Bf16MagDb);
            Ieee754TopChart.SetParametricData(1, _ieee754Result.FreqHz, _ieee754Result.Q15Df2MagDb);
            Ieee754TopChart.SetParametricData(2, _ieee754Result.FreqHz, _ieee754Result.LatticeQ15MagDb);
            Ieee754TopChart.ZoomExtents();

            Ieee754BotChart.ClearAll();
            Ieee754BotChart.SetParametricData(1, _ieee754Result.LimitCycleSamples, _ieee754Result.Q15ZeroInputOut);
            Ieee754BotChart.SetParametricData(2, _ieee754Result.LimitCycleSamples, _ieee754Result.LatticeZeroInputOut);
            Ieee754BotChart.SetParametricData(0, _ieee754Result.LimitCycleSamples, _ieee754Result.Fp16ZeroInputOut);
            Ieee754BotChart.ZoomExtents();

            Ieee754ReadoutBox.Text = _ieee754Result.Summary
                + "\n\nFP32 (binary32, 23m): " + _ieee754Result.Fp32SnrDb.ToString("F2", CultureInfo.InvariantCulture) + " dB"
                + "\nFP16 (binary16, 10m): " + _ieee754Result.Fp16SnrDb.ToString("F2", CultureInfo.InvariantCulture) + " dB"
                + "\nBF16 (bfloat16,  7m): " + _ieee754Result.Bf16SnrDb.ToString("F2", CultureInfo.InvariantCulture) + " dB"
                + "\nQ1.15 Direct-Form II : " + _ieee754Result.Q15Df2SnrDb.ToString("F2", CultureInfo.InvariantCulture) + " dB"
                + "\nQ1.15 Lattice-Ladder : " + _ieee754Result.LatticeQ15SnrDb.ToString("F2", CultureInfo.InvariantCulture) + " dB"
                + "\n\nNote: High-Q poles near |z|=1 amplify coefficient & roundoff quantization in DF-II and can sustain zero-input granular limit cycles.";
        }

        // ==================================================================
        // 10C: STATISTICAL SPECTRAL ESTIMATION (WELCH / DPSS / BURG / MUSIC)
        // ==================================================================
        private void OnRunIeeeSpectralLab(object sender, RoutedEventArgs e)
        {
            RunIeeeSpectralLab();
            AnnounceSim("Tab 10C Capon/MUSIC/Lomb-Scargle/Welch Spectral simulated");
        }

        private void RunIeeeSpectralLab()
        {
            if (IeeeSpecTopChart == null) return;
            double fs = 8000.0, f1 = 1000.0, f2 = 1028.0, snrDb = 18.0;
            int arOrder = 16;
            if (!IeeeFinite(IeeeSpecFsBox, out fs) || fs <= 0 || fs > 192000
                || !IeeeFinite(IeeeSpecF1Box, out f1) || f1 <= 0 || f1 >= 0.5 * fs
                || !IeeeFinite(IeeeSpecF2Box, out f2) || f2 <= 0 || f2 >= 0.5 * fs
                || !IeeeInteger(IeeeSpecOrderBox, out arOrder) || arOrder < 1 || arOrder > 128
                || !IeeeFinite(IeeeSpecSnrBox, out snrDb) || snrDb < -100 || snrDb > 160)
            { IeeeSpecReadoutBox.Text = "Invalid spectral input: positive Fs, two tones <Nyquist, AR order 1..128 and finite SNR. Previous result kept."; return; }

            _ieeeSpecResult = IeeeDspStandardsEngine.AnalyzeSpectralEstimation(fs, f1, f2, arOrder, snrDb);

            bool zoomBand = IeeeSpecZoomCheck != null && IeeeSpecZoomCheck.IsChecked == true;
            double fMid = 0.5 * (f1 + f2);
            double fLow = zoomBand ? Math.Max(0.0, fMid - 300.0) : 0.0;
            double fHigh = zoomBand ? Math.Min(fs * 0.5, fMid + 300.0) : fs * 0.5;

            var fx = new List<double>();
            var per = new List<double>(); var wel = new List<double>();
            var ciL = new List<double>(); var ciH = new List<double>();
            var mt = new List<double>(); var burg = new List<double>(); var mus = new List<double>();

            for (int i = 0; i < _ieeeSpecResult.FreqHz.Length; i++)
            {
                double f = _ieeeSpecResult.FreqHz[i];
                if (f >= fLow && f <= fHigh)
                {
                    fx.Add(f);
                    per.Add(_ieeeSpecResult.PeriodogramDb[i]);
                    wel.Add(_ieeeSpecResult.WelchDb[i]);
                    ciL.Add(_ieeeSpecResult.WelchCiLowDb[i]);
                    ciH.Add(_ieeeSpecResult.WelchCiHighDb[i]);
                    mt.Add(_ieeeSpecResult.MultitaperDb[i]);
                    burg.Add(_ieeeSpecResult.BurgArDb[i]);
                    mus.Add(_ieeeSpecResult.MusicDb[i]);
                }
            }
            double[] fArr = fx.ToArray();

            IeeeSpecTopChart.ClearAll();
            IeeeSpecTopChart.SetParametricData(0, fArr, per.ToArray());
            IeeeSpecTopChart.SetParametricData(1, fArr, wel.ToArray());
            IeeeSpecTopChart.SetParametricData(4, fArr, ciL.ToArray());
            IeeeSpecTopChart.SetParametricData(5, fArr, ciH.ToArray());
            IeeeSpecTopChart.SetParametricData(2, fArr, mt.ToArray());
            IeeeSpecTopChart.ZoomExtents();

            IeeeSpecBotChart.ClearAll();
            IeeeSpecBotChart.SetParametricData(1, fArr, burg.ToArray());
            IeeeSpecBotChart.SetParametricData(6, fArr, mus.ToArray());
            IeeeSpecBotChart.ZoomExtents();

            IeeeSpecReadoutBox.Text = _ieeeSpecResult.Summary
                + "\n\nFFT Bin Resolution dF = " + _ieeeSpecResult.FftBinWidthHz.ToString("F2", CultureInfo.InvariantCulture) + " Hz"
                + "\nTone Separation |f2-f1| = " + Math.Abs(f2 - f1).ToString("F2", CultureInfo.InvariantCulture) + " Hz"
                + "\nMUSIC Super-Resolution separates closely spaced sinusoids even when Welch/Periodogram merge into one lobe.";
        }

        // ==================================================================
        // 10D: CWT SCALOGRAM · DWT · HILBERT · CEPSTRUM · COHERENCE
        // ==================================================================
        private void OnIeeeTfViewChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync) RenderIeeeTfBottomChart();
        }

        private void OnRunIeeeTfLab(object sender, RoutedEventArgs e)
        {
            RunIeeeTfLab();
            AnnounceSim("Tab 10D Morlet CWT, Hilbert & Cepstrum simulated");
        }

        private void RunIeeeTfLab()
        {
            if (IeeeCwtHeatmapChart == null) return;
            double fs = 12000.0, echoMs = 7.5, snrDb = 10.0;
            if (!IeeeFinite(IeeeTfFsBox, out fs) || fs < 2000 || fs > 192000
                || !IeeeFinite(IeeeTfEchoBox, out echoMs) || echoMs < 1 || echoMs > 25
                || !IeeeFinite(IeeeTfSnrBox, out snrDb) || snrDb < -100 || snrDb > 160)
            { IeeeTfReadoutBox.Text = "Invalid time/frequency input; previous result kept."; return; }

            _ieeeTfResult = IeeeDspStandardsEngine.AnalyzeTimeFreqHilbertCoherence(fs, echoMs, snrDb);

            IeeeCwtHeatmapChart.SetAxisTitles("Time (ms)", "Wavelet Scale Freq (Hz)");
            IeeeCwtHeatmapChart.SetData(_ieeeTfResult.CwtScalogramDb, 0.0, _ieeeTfResult.CwtTimeStepMs,
                _ieeeTfResult.CwtFreqMinHz, _ieeeTfResult.CwtFreqStepHz);
            IeeeCwtHeatmapChart.SetColorRange(-45.0, 0.0);
            IeeeCwtHeatmapChart.ShowLegend(true);
            IeeeCwtHeatmapChart.FitToHome();

            RenderIeeeTfBottomChart();

            var sb = new StringBuilder();
            sb.AppendLine("=== WAVELET · HILBERT · CEPSTRUM · COHERENCE ===");
            sb.AppendLine(_ieeeTfResult.Summary);
            sb.Append("Haar DWT Energy [A4, D4, D3, D2, D1] (%): ");
            for (int i = 0; i < _ieeeTfResult.DwtBandEnergyPct.Length; i++)
                sb.Append((i > 0 ? " / " : "") + _ieeeTfResult.DwtBandEnergyPct[i].ToString("F1", CultureInfo.InvariantCulture) + "%");
            sb.AppendLine();
            sb.AppendLine("Echo Detected by Power Cepstrum = " + _ieeeTfResult.DetectedEchoMs.ToString("F2", CultureInfo.InvariantCulture) + " ms");
            sb.AppendLine("Mean Magnitude-Squared Coherence = " + _ieeeTfResult.MeanCoherencePassband.ToString("F3", CultureInfo.InvariantCulture));
            double wThresh, wGainDb;
            IeeeDspStandardsEngine.RunWaveletDenoise(_ieeeTfResult.Signal, 4, out wThresh, out wGainDb);
            double[] goertzel = IeeeDspStandardsEngine.AnalyzeGoertzelBank(_ieeeTfResult.Signal, fs, new[] { 697.0, 1209.0, 1800.0, 3200.0 });
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "Haar VisuShrink λ={0:F4}, SNR gain=N/A (no known clean reference); metric={1}", wThresh, "not evaluated"));
            if (goertzel.Length >= 4)
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "IEEE Goertzel Precision Bank [697/1209/1800/3200 Hz]: {0:F1} / {1:F1} / {2:F1} / {3:F1} dB",
                    goertzel[0], goertzel[1], goertzel[2], goertzel[3]));
            IeeeTfReadoutBox.Text = sb.ToString();
        }

        private void RenderIeeeTfBottomChart()
        {
            if (_ieeeTfResult == null || IeeeTfBotChart == null) return;
            int view = IeeeTfBotViewCombo != null ? Math.Max(0, IeeeTfBotViewCombo.SelectedIndex) : 0;
            IeeeTfBotChart.ClearAll();
            if (view == 1)
            {
                IeeeTfBotTitle.Text = "REAL POWER CEPSTRUM (Quefrency Echo Peak in ms)";
                IeeeTfBotChart.SetAxisStyle("Quefrency (ms)", "Cepstrum Amplitude", AxisTickStyle.Plain, AxisTickStyle.Plain);
                IeeeTfBotChart.SetParametricData(0, _ieeeTfResult.QuefrencyMs, _ieeeTfResult.PowerCepstrum);
            }
            else if (view == 2)
            {
                IeeeTfBotTitle.Text = "MAGNITUDE-SQUARED COHERENCE gamma^2_xy(f) (0..1)";
                IeeeTfBotChart.SetAxisStyle("Frequency (Hz)", "Coherence gamma^2", AxisTickStyle.Si, AxisTickStyle.Plain);
                IeeeTfBotChart.SetParametricData(2, _ieeeTfResult.CoherenceFreqHz, _ieeeTfResult.MagnitudeSqCoherence);
                IeeeTfBotChart.SetHorizontalGuides(new[] { 0.5, 1.0 }, new[] { "0.5", "1.0" }, new[] { true, false });
            }
            else if (view == 3)
            {
                IeeeTfBotTitle.Text = "HAAR DWT 4-LEVEL MULTI-RESOLUTION ENERGY (%) [1:A4, 2:D4, 3:D3, 4:D2, 5:D1]";
                IeeeTfBotChart.SetAxisStyle("DWT Sub-Band", "Energy (%)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                IeeeTfBotChart.SetParametricData(1, _ieeeTfResult.DwtBandIndex, _ieeeTfResult.DwtBandEnergyPct);
            }
            else
            {
                IeeeTfBotTitle.Text = "HILBERT ANALYTIC: ■ Signal  ■ Envelope  ■ Inst. Freq (kHz)";
                var instKhz = new double[_ieeeTfResult.HilbertInstFreqHz.Length];
                for (int i = 0; i < instKhz.Length; i++) instKhz[i] = _ieeeTfResult.HilbertInstFreqHz[i] / 1000.0;
                IeeeTfBotChart.SetAxisStyle("Time (s)", "Amplitude / Inst. Freq (kHz)", AxisTickStyle.Time, AxisTickStyle.Plain);
                IeeeTfBotChart.SetParametricData(4, _ieeeTfResult.TimeSec, _ieeeTfResult.Signal);
                IeeeTfBotChart.SetParametricData(0, _ieeeTfResult.TimeSec, _ieeeTfResult.HilbertEnvelope);
                IeeeTfBotChart.SetParametricData(1, _ieeeTfResult.TimeSec, instKhz);
            }
            IeeeTfBotChart.ZoomExtents();
        }

        // ==================================================================
        // 10E: IEEE 181 PULSE · EYE DIAGRAM · JITTER · RLS/KALMAN · FARROW
        // ==================================================================
        private void OnIeee181ViewChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync) RenderIeee181BottomChart();
        }

        private void OnRunIeee181Lab(object sender, RoutedEventArgs e)
        {
            RunIeee181Lab();
            AnnounceSim("Tab 10E IEEE 181 Pulse & IEEE 2414 Jitter simulated");
        }

        private void RunIeee181Lab()
        {
            if (Ieee181TopChart == null) return;
            double mbps = 100.0, rjPs = 18.0, pjPs = 35.0, ovPct = 12.0;
            if (!IeeeFinite(IeeeEyeMbpsBox, out mbps) || mbps < 1 || mbps > 1000
                || !IeeeFinite(IeeeEyeRjBox, out rjPs) || rjPs < 0
                || !IeeeFinite(IeeeEyePjBox, out pjPs) || pjPs < 0
                || !IeeeFinite(IeeeEyeOvBox, out ovPct) || ovPct < 0 || ovPct > 100)
            { Ieee181ReadoutBox.Text = "Invalid eye input (1..1000 Mb/s, nonnegative jitter/overshoot); previous result kept."; return; }

            _ieee181Result = IeeeDspStandardsEngine.AnalyzePulseEyeAndAdaptive(mbps, rjPs, pjPs, ovPct);

            Ieee181TopChart.ClearAll();
            Ieee181TopChart.SetParametricData(1, _ieee181Result.EyeUiX, _ieee181Result.EyeTrace1);
            Ieee181TopChart.SetParametricData(2, _ieee181Result.EyeUiX, _ieee181Result.EyeTrace2);
            Ieee181TopChart.SetParametricData(0, _ieee181Result.EyeUiX, _ieee181Result.EyeTrace3);
            Ieee181TopChart.SetParametricData(6, _ieee181Result.EyeUiX, _ieee181Result.EyeTrace4);
            Ieee181TopChart.SetHorizontalGuides(new[] { _ieee181Result.Vbase, _ieee181Result.Vtop }, new[] { "Vbase", "Vtop" }, new[] { true, true });
            Ieee181TopChart.ZoomExtents();

            RenderIeee181BottomChart();
            Ieee181ReadoutBox.Text = _ieee181Result.Summary
                + "\n\nIEEE 181-2011 Histogram Levels: Vbase=" + _ieee181Result.Vbase.ToString("F3", CultureInfo.InvariantCulture)
                + " V, Vtop=" + _ieee181Result.Vtop.ToString("F3", CultureInfo.InvariantCulture)
                + " V, Rise(10-90)=" + _ieee181Result.Rise1090Ns.ToString("F2", CultureInfo.InvariantCulture)
                + " ns, Fall(90-10)=" + _ieee181Result.Fall9010Ns.ToString("F2", CultureInfo.InvariantCulture) + " ns"
                + "\nOvershoot=" + _ieee181Result.OvershootPct.ToString("F2", CultureInfo.InvariantCulture)
                + "%, 2%-Settling=" + _ieee181Result.SettlingNs.ToString("F2", CultureInfo.InvariantCulture) + " ns"
                + "\nJitter Decomposition: RJ=" + _ieee181Result.RjPs.ToString("F1", CultureInfo.InvariantCulture)
                + " ps, PJ=" + _ieee181Result.PjPs.ToString("F1", CultureInfo.InvariantCulture)
                + " ps (@ " + (_ieee181Result.PjFreqHz / 1e6).ToString("F2", CultureInfo.InvariantCulture) + " MHz), TJ(1e-12)="
                + _ieee181Result.TjPsAt1e12.ToString("F1", CultureInfo.InvariantCulture) + " ps"
                + "\nFarrow Cubic Fractional-Delay Max Error = " + _ieee181Result.FarrowDelayErrSamples.ToString("F5", CultureInfo.InvariantCulture) + " samples";
        }

        private void RenderIeee181BottomChart()
        {
            if (_ieee181Result == null || Ieee181BotChart == null) return;
            int view = Ieee181BotViewCombo != null ? Math.Max(0, Ieee181BotViewCombo.SelectedIndex) : 0;
            Ieee181BotChart.ClearAll();
            if (view == 1)
            {
                Ieee181BotTitle.Text = "COLORED-NOISE ADAPTIVE CONVERGENCE: ■ RLS (lambda=0.985)  ■ NLMS";
                Ieee181BotChart.SetAxisStyle("Iteration n", "MSE (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                Ieee181BotChart.SetParametricData(2, _ieee181Result.AdaptIter, _ieee181Result.RlsMseDb);
                Ieee181BotChart.SetParametricData(0, _ieee181Result.AdaptIter, _ieee181Result.NlmsMseDb);
            }
            else if (view == 2)
            {
                Ieee181BotTitle.Text = "1D KALMAN STATE TRACKER: ■ True  ■ Noisy Meas  ■ Kalman Estimate";
                var kIdx = new double[_ieee181Result.KalmanTrue.Length];
                for (int i = 0; i < kIdx.Length; i++) kIdx[i] = i;
                Ieee181BotChart.SetAxisStyle("Step k", "State x[k]", AxisTickStyle.Plain, AxisTickStyle.Plain);
                Ieee181BotChart.SetParametricData(4, kIdx, _ieee181Result.KalmanTrue);
                Ieee181BotChart.SetParametricData(0, kIdx, _ieee181Result.KalmanNoisy);
                Ieee181BotChart.SetParametricData(1, kIdx, _ieee181Result.KalmanEst);
            }
            else
            {
                Ieee181BotTitle.Text = "BATHTUB BER CURVE (log10 BER vs Sampling Phase UI)";
                Ieee181BotChart.SetAxisStyle("Sampling Phase (UI)", "log10(BER)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                Ieee181BotChart.SetParametricData(6, _ieee181Result.BathtubUi, _ieee181Result.BathtubLogBer);
                Ieee181BotChart.SetHorizontalGuides(new[] { -12.0 }, new[] { "1e-12 BER" }, new[] { true });
            }
            Ieee181BotChart.ZoomExtents();
        }

        private void AppendIeeeLabHtmlSection(StringBuilder sb)
        {
            if (_ieee1241Result != null)
                sb.AppendLine("[IEEE 1241/1057/1658] " + WebUtility.HtmlEncode(_ieee1241Result.Summary));
            if (_ieee754Result != null)
                sb.AppendLine("[IEEE 754/Fixed-Point] " + WebUtility.HtmlEncode(_ieee754Result.Summary));
            if (_ieeeSpecResult != null)
                sb.AppendLine("[IEEE Spectral Est] " + WebUtility.HtmlEncode(_ieeeSpecResult.Summary));
            if (_ieeeTfResult != null)
                sb.AppendLine("[CWT/DWT/Cepstrum/Coh] " + WebUtility.HtmlEncode(_ieeeTfResult.Summary));
            if (_ieee181Result != null)
                sb.AppendLine("[IEEE 181/Eye/RLS/Kalman] " + WebUtility.HtmlEncode(_ieee181Result.Summary));
        }
    }
}
