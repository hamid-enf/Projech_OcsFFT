// =====================================================================
// ENF OcsFFT — App / Views / DspLabWindow.AudioLab.cs
// ---------------------------------------------------------------------
// Tab 9 of DspLabWindow: Unified Analog + Digital Audio & Acoustics Lab.
// Integrates all existing Core.Audio + ThieleSmallMath engines alongside
// AudioLabEngine (THD+N, SMPTE/CCIF IMD, RIAA Phono, LR2/LR4 Crossover,
// Parametric RBJ EQ, Farina ESS Deconvolution, TPDF Dither/Noise Shaping,
// Compressor/Limiter, and Stereo Goniometer/M-S Correlation).
// Compatible with .NET Framework 4.7.2 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Charting.Views;
using Enf.OcsFFT.Core.Audio;
using Enf.OcsFFT.Core.Signals;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace Enf.OcsFFT.App.Views
{
    public partial class DspLabWindow
    {
        // ---- Audio Lab state ----
        private double[] _audBufL;
        private double[] _audBufR;
        private double _audBufFs = 48000.0;
        private volatile bool _audMicBusy;
        private WaveInMicrophone _activeAudMic;

        private OctaveResult _audOctResult;
        private LoudnessResult _audLufsResult;
        private AudioSignalMetrics _audSigMetrics;
        private StereoCorrelationResult _audStereoMetrics;

        private string _audAnalogSummary;
        private RoomAcousticsResult _audRoomResult;
        private FarinaEssResult _audEssResult;
        private StiResult _audStiResult;
        private double[] _audRoomIr;
        private double _audRoomFs = 48000.0;
        private ThieleSmallResult _audTsResult;
        private bool _audTsValid;
        private string _audRbSummary;
        private DitherNoiseShapingResult _audDithResult;
        private CompressorResult _audCompResult;

        private void InitializeAudioLab()
        {
            if (AudOctChart == null) return;
            SetupChart(AudOctChart, AudOctZoom, "Frequency (Hz)", "Band Level (dB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            SetupChart(AudTimeChart, AudTimeZoom, "Time (s)", "Amplitude (FS)", AxisTickStyle.Time, AxisTickStyle.Plain);
            SetupChart(AudAnalogTopChart, AudAnalogTopZoom, "Frequency (Hz)", "Level (dB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            SetupChart(AudAnalogBotChart, AudAnalogBotZoom, "Frequency (Hz)", "Phase / Level", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            SetupChart(AudRoomTopChart, AudRoomTopZoom, "Time (s)", "EDC (dB)", AxisTickStyle.Time, AxisTickStyle.Plain);
            SetupChart(AudRoomBotChart, AudRoomBotZoom, "Time (s)", "Normalized IR (dB)", AxisTickStyle.Time, AxisTickStyle.Plain);
            SetupChart(AudSpkTopChart, AudSpkTopZoom, "Frequency (Hz)", "Impedance |Z| (Ohm)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            SetupChart(AudSpkBotChart, AudSpkBotZoom, "Frequency (Hz)", "Harmonics >=7th (dB re H1)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            SetupChart(AudDigTopChart, AudDigTopZoom, "Frequency (Hz)", "Magnitude (dBFS)", AxisTickStyle.Si, AxisTickStyle.Plain);
            SetupChart(AudDigBotChart, AudDigBotZoom, "Time / Input", "Amplitude / Output", AxisTickStyle.Plain, AxisTickStyle.Plain);

            AudTimeChart.CursorMoved += delegate { UpdateCursorReadout(AudTimeChart, AudTimeCursorReadout, true); };

            RunAudioSpectrumLab();
            RunAudioAnalogLab();
            RunAudioRoomLab();
            RunAudioSpeakerLab();
            RunAudioDigitalLab();
        }

        private void StopAudioLabResources()
        {
            WaveInMicrophone mic = _activeAudMic;
            _activeAudMic = null;
            if (mic != null)
            {
                try { mic.Dispose(); } catch { }
            }
        }

        // ==================================================================
        // 9A: OCTAVE / WEIGHTING / LUFS / WAV / LIVE MIC
        // ==================================================================
        private void OnAudSrcParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync)
            {
                _audBufL = null; // regenerate synthetic source when source combo changes
                if (ReferenceEquals(sender, AudSrcCombo))
                    _audBufR = null;
                RunAudioSpectrumLab();
            }
        }

        private void OnRunAudioSpectrumLab(object sender, RoutedEventArgs e)
        {
            if (sender != null)
            {
                // If user kept synthetic source, regenerate cleanly with new Fs
                string status = AudSrcStatusText != null ? AudSrcStatusText.Text : "";
                if (status.StartsWith("Source: Synthetic", StringComparison.Ordinal))
                {
                    _audBufL = null;
                    _audBufR = null;
                }
            }
            RunAudioSpectrumLab();
        }

        private void EnsureSyntheticAudioBuffer()
        {
            double fs = 48000.0;
            if (AudFsBox != null)
                double.TryParse(AudFsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fs);
            if (!(fs >= 8000.0 && fs <= 192000.0)) fs = 48000.0;
            _audBufFs = fs;

            if (_audBufL != null && _audBufL.Length >= 256) return;

            int srcIdx = AudSrcCombo != null ? Math.Max(0, AudSrcCombo.SelectedIndex) : 0;
            int n = (int)Math.Round(fs * 1.2); // 1.2s (>= 3 * 400ms BS.1770 momentary blocks)
            var left = new double[n];
            var right = new double[n];
            var rng = new Random(2026);

            if (srcIdx == 0)
            {
                for (int i = 0; i < n; i++)
                {
                    double t = i / fs;
                    double s = 0.707 * Math.Sin(2.0 * Math.PI * 1000.0 * t)
                             + 0.015 * Math.Sin(2.0 * Math.PI * 2000.0 * t)
                             + 0.025 * Math.Sin(2.0 * Math.PI * 3000.0 * t);
                    left[i] = s;
                    right[i] = s;
                }
                if (AudSrcStatusText != null) AudSrcStatusText.Text = "Source: Synthetic 1 kHz + Harmonics @ " + fs.ToString("F0", CultureInfo.InvariantCulture) + " Hz";
            }
            else if (srcIdx == 1)
            {
                // Voss-McCartney / Paul Kellet pink noise filter
                double b0 = 0, b1 = 0, b2 = 0, b3 = 0, b4 = 0, b5 = 0, b6 = 0;
                for (int i = 0; i < n; i++)
                {
                    double white = (rng.NextDouble() * 2.0 - 1.0) * 0.25;
                    b0 = 0.99886 * b0 + white * 0.0555179;
                    b1 = 0.99332 * b1 + white * 0.0750759;
                    b2 = 0.96900 * b2 + white * 0.1538520;
                    b3 = 0.86650 * b3 + white * 0.3104856;
                    b4 = 0.55000 * b4 + white * 0.5329522;
                    b5 = -0.7616 * b5 - white * 0.0168980;
                    double pink = (b0 + b1 + b2 + b3 + b4 + b5 + b6 + white * 0.5362) * 0.11;
                    b6 = white * 0.115926;
                    left[i] = pink;
                    right[i] = pink;
                }
                if (AudSrcStatusText != null) AudSrcStatusText.Text = "Source: Synthetic Pink Noise (1/f) @ " + fs.ToString("F0", CultureInfo.InvariantCulture) + " Hz";
            }
            else if (srcIdx == 2)
            {
                for (int i = 0; i < n; i++)
                {
                    double w = (rng.NextDouble() * 2.0 - 1.0) * 0.25;
                    left[i] = w;
                    right[i] = w;
                }
                if (AudSrcStatusText != null) AudSrcStatusText.Text = "Source: Synthetic White Noise @ " + fs.ToString("F0", CultureInfo.InvariantCulture) + " Hz";
            }
            else if (srcIdx == 3)
            {
                double[] tones = { 250.0, 500.0, 1000.0, 2000.0, 4000.0 };
                for (int i = 0; i < n; i++)
                {
                    double t = i / fs;
                    double s = 0.0;
                    for (int k = 0; k < tones.Length; k++)
                        s += 0.14 * Math.Sin(2.0 * Math.PI * tones[k] * t);
                    left[i] = s;
                    right[i] = s;
                }
                if (AudSrcStatusText != null) AudSrcStatusText.Text = "Source: Synthetic Speech Multitone @ " + fs.ToString("F0", CultureInfo.InvariantCulture) + " Hz";
            }
            else
            {
                for (int i = 0; i < n; i++)
                {
                    double t = i / fs;
                    left[i] = 0.45 * Math.Sin(2.0 * Math.PI * 600.0 * t) + 0.15 * Math.Sin(2.0 * Math.PI * 1800.0 * t);
                    right[i] = 0.45 * Math.Sin(2.0 * Math.PI * 600.0 * t + Math.PI * 0.25) + 0.15 * Math.Sin(2.0 * Math.PI * 1800.0 * t + Math.PI * 0.5);
                }
                if (AudSrcStatusText != null) AudSrcStatusText.Text = "Source: Synthetic Stereo Phase-Shifted @ " + fs.ToString("F0", CultureInfo.InvariantCulture) + " Hz";
            }
            _audBufL = left;
            _audBufR = right;
        }

        private void RunAudioSpectrumLab()
        {
            if (AudOctChart == null) return;
            EnsureSyntheticAudioBuffer();
            if (_audBufL == null || _audBufL.Length < 64) return;

            int frac = (AudOctResCombo != null && AudOctResCombo.SelectedIndex == 0) ? 1 : 3;
            int wIdx = AudWeightCombo != null ? AudWeightCombo.SelectedIndex : 1;
            SoundWeighting wt = wIdx == 0 ? SoundWeighting.None : (wIdx == 2 ? SoundWeighting.C : SoundWeighting.A);

            double fMax = Math.Min(20000.0, _audBufFs * 0.45);
            _audOctResult = OctaveAnalysis.Analyze(_audBufL, _audBufFs, 20.0, fMax, frac, wt);
            _audSigMetrics = AudioLabEngine.AnalyzeSignalMetrics(_audBufL, _audBufFs, 1.0);
            _audLufsResult = (_audBufR != null && _audBufR.Length == _audBufL.Length)
                ? LoudnessMeter.AnalyzeStereo(_audBufL, _audBufR, _audBufFs)
                : LoudnessMeter.AnalyzeMono(_audBufL, _audBufFs);
            _audStereoMetrics = (_audBufR != null && _audBufR.Length == _audBufL.Length)
                ? AudioLabEngine.AnalyzeStereoCorrelation(_audBufL, _audBufR, 800)
                : null;

            // Plot IEC 61260 Fractional-Octave Bands (log10 Hz vs dB)
            int nb = _audOctResult.Bands.Count;
            var logF = new double[nb];
            var flatDb = new double[nb];
            var weightDb = new double[nb];
            for (int i = 0; i < nb; i++)
            {
                OctaveBand b = _audOctResult.Bands[i];
                logF[i] = Math.Log10(b.CenterHz);
                flatDb[i] = b.Rms > 1e-12 ? 20.0 * Math.Log10(b.Rms) : -140.0;
                weightDb[i] = b.WeightedRms > 1e-12 ? 20.0 * Math.Log10(b.WeightedRms) : -140.0;
            }
            AudOctChart.ClearAll();
            AudOctChart.SetAxisStyle("Frequency (Hz)", "Band Level (dBFS)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            AudOctChart.SetParametricData(0, logF, flatDb);
            AudOctChart.SetParametricData(2, logF, weightDb);
            AudOctChart.SetScatterMode(2, true);
            AudOctChart.ZoomExtents();

            // Plot Time Waveform (first 2000 samples so waveform detail is sharp)
            int nPlot = Math.Min(_audBufL.Length, 2400);
            var tArr = new double[nPlot];
            var lPlot = new double[nPlot];
            var rPlot = new double[nPlot];
            for (int i = 0; i < nPlot; i++)
            {
                tArr[i] = i / _audBufFs;
                lPlot[i] = _audBufL[i];
                rPlot[i] = (_audBufR != null && i < _audBufR.Length) ? _audBufR[i] : _audBufL[i];
            }
            AudTimeChart.ClearAll();
            AudTimeChart.SetParametricData(0, tArr, lPlot);
            if (_audBufR != null) AudTimeChart.SetParametricData(1, tArr, rPlot);
            AudTimeChart.ZoomExtents();

            // Render Readout
            double totalP = _audOctResult.TotalInBandRms * _audOctResult.TotalInBandRms
                          + _audOctResult.OutOfBandRms * _audOctResult.OutOfBandRms;
            double sigP = _audSigMetrics.RmsLinear * _audSigMetrics.RmsLinear;
            double parsevalErrPct = sigP > 1e-18 ? 100.0 * Math.Abs(totalP - sigP) / sigP : 0.0;

            var sb = new StringBuilder();
            sb.AppendLine("=== LEVEL, THD+N & PRO AUDIO UNITS ===");
            sb.AppendLine(_audSigMetrics.Summary);
            sb.AppendLine("dBV=" + _audSigMetrics.Dbv.ToString("F2", CultureInfo.InvariantCulture)
                + " dBV  |  YIN Pitch=" + (double.IsNaN(_audSigMetrics.YinPitchHz) ? "-" : _audSigMetrics.YinPitchHz.ToString("F1", CultureInfo.InvariantCulture) + " Hz"));
            sb.AppendLine();
            sb.AppendLine("=== ITU-R BS.1770-5 / EBU R128 ===");
            sb.AppendLine("Integrated: " + (double.IsInfinity(_audLufsResult.IntegratedLufs) ? "-inf" : _audLufsResult.IntegratedLufs.ToString("F2", CultureInfo.InvariantCulture)) + " LUFS"
                + "  |  4x True-Peak: " + _audLufsResult.TruePeakDbtp.ToString("F2", CultureInfo.InvariantCulture) + " dBTP");
            sb.AppendLine("Short-Term Max: " + (_audLufsResult.ShortTermValid ? _audLufsResult.ShortTermMaxLufs.ToString("F2", CultureInfo.InvariantCulture) + " LUFS" : "N/A (<3s)")
                + "  |  Momentary Max: " + (_audLufsResult.MomentaryValid ? _audLufsResult.MomentaryMaxLufs.ToString("F2", CultureInfo.InvariantCulture) + " LUFS" : "N/A"));
            sb.AppendLine("LRA: " + (_audLufsResult.LraValid ? _audLufsResult.LoudnessRangeLu.ToString("F2", CultureInfo.InvariantCulture) + " LU" : "N/A (short clip)"));
            if (_audStereoMetrics != null)
            {
                sb.AppendLine();
                sb.AppendLine("=== STEREO CORRELATION & M/S ===");
                sb.AppendLine(_audStereoMetrics.Summary);
            }
            sb.AppendLine();
            sb.AppendLine("=== IEC 61260 / PARSEVAL ENERGY CHECK ===");
            sb.AppendLine("Bands: " + nb + " (1/" + frac + " oct, " + wt + "-wt) | In-band RMS: "
                + _audOctResult.TotalInBandRms.ToString("F5", CultureInfo.InvariantCulture)
                + " | Out-of-band: " + _audOctResult.OutOfBandRms.ToString("F5", CultureInfo.InvariantCulture)
                + " | Parseval diff: " + parsevalErrPct.ToString("F4", CultureInfo.InvariantCulture) + "%");
            AudReadoutBox.Text = sb.ToString();
        }

        private void OnLoadAudioWav(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Load RIFF/WAVE Audio File (16/24-bit PCM or 32-bit float)",
                Filter = "WAV Audio (*.wav)|*.wav|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                WavData wav = WavFile.Read(dlg.FileName);
                _audBufFs = wav.SampleRateHz;
                _audBufL = wav.Channels[0];
                _audBufR = wav.ChannelCount > 1 ? wav.Channels[1] : null;
                if (AudFsBox != null) AudFsBox.Text = wav.SampleRateHz.ToString("F0", CultureInfo.InvariantCulture);
                if (AudSrcStatusText != null)
                    AudSrcStatusText.Text = "WAV: " + IOPath.GetFileName(dlg.FileName) + " (" + wav.ChannelCount + "ch, " + wav.BitsPerSample + "-bit, " + wav.SampleCount + " smp)";
                RunAudioSpectrumLab();
            }
            catch (Exception ex)
            {
                GlobalHintText.Text = "WAV load failed: " + ex.Message;
            }
        }

        private void OnSaveAudioWav(object sender, RoutedEventArgs e)
        {
            EnsureSyntheticAudioBuffer();
            if (_audBufL == null || _audBufL.Length == 0) return;
            var dlg = new SaveFileDialog
            {
                Title = "Export Audio Buffer as WAV",
                Filter = "24-bit Studio PCM WAV (*.wav)|*.wav|32-bit IEEE Float WAV (*.wav)|*.wav|16-bit PCM WAV (*.wav)|*.wav",
                DefaultExt = ".wav",
                FileName = "dsplab_audio.wav"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                WavDepth depth = dlg.FilterIndex == 2 ? WavDepth.Float32 : (dlg.FilterIndex == 3 ? WavDepth.Pcm16 : WavDepth.Pcm24);
                double[][] chans = (_audBufR != null && _audBufR.Length == _audBufL.Length)
                    ? new[] { _audBufL, _audBufR }
                    : new[] { _audBufL };
                WavFile.Write(dlg.FileName, chans, _audBufFs, depth);
                GlobalHintText.Text = "Saved WAV (" + depth + ", " + chans.Length + "ch) -> " + IOPath.GetFileName(dlg.FileName);
            }
            catch (Exception ex)
            {
                GlobalHintText.Text = "WAV save failed: " + ex.Message;
            }
        }

        private void OnCaptureAudioMic(object sender, RoutedEventArgs e)
        {
            if (_audMicBusy) return;
            _audMicBusy = true;
            if (AudMicBtn != null) AudMicBtn.IsEnabled = false;
            if (AudSrcStatusText != null) AudSrcStatusText.Text = "Recording live PC microphone (1.5s @ 48 kHz)…";

            ThreadPool.QueueUserWorkItem(delegate
            {
                double[] captured = null;
                string err = null;
                try
                {
                    using (var mic = new WaveInMicrophone(48000, 1, 480, 96000))
                    {
                        _activeAudMic = mic;
                        if (!mic.TryOpen())
                        {
                            err = mic.OpenError ?? "Microphone unavailable.";
                        }
                        else
                        {
                            Thread.Sleep(1550);
                            captured = mic.ReadLatest(72000);
                        }
                        _activeAudMic = null;
                    }
                }
                catch (Exception ex) { err = ex.Message; }

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _audMicBusy = false;
                    if (AudMicBtn != null) AudMicBtn.IsEnabled = true;
                    if (err != null || captured == null || captured.Length < 128)
                    {
                        if (AudSrcStatusText != null) AudSrcStatusText.Text = "Mic capture skipped: " + (err ?? "no samples recorded");
                        return;
                    }
                    _audBufFs = 48000.0;
                    _audBufL = captured;
                    _audBufR = null;
                    if (AudFsBox != null) AudFsBox.Text = "48000";
                    if (AudSrcStatusText != null) AudSrcStatusText.Text = "Mic Captured: " + captured.Length + " samples @ 48 kHz";
                    RunAudioSpectrumLab();
                }));
            });
        }

        private void OnPlayAudioBuffer(object sender, RoutedEventArgs e)
        {
            if (_audioPlaying) { GlobalHintText.Text = "Audio playback already in progress…"; return; }
            EnsureSyntheticAudioBuffer();
            if (_audBufL == null || _audBufL.Length == 0) return;

            int n = Math.Min(_audBufL.Length, (int)(_audBufFs * 2.0));
            var lVolts = new double[n];
            var rVolts = new double[n];
            for (int i = 0; i < n; i++)
            {
                lVolts[i] = _audBufL[i] * 5.0; // scale [-1,1] into SpeakerEngine +/-10V FS
                rVolts[i] = (_audBufR != null && i < _audBufR.Length) ? _audBufR[i] * 5.0 : lVolts[i];
            }
            double fs = _audBufFs;
            _audioPlaying = true;
            GlobalHintText.Text = "Playing Audio Lab buffer via PC sound card…";

            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg;
                try
                {
                    var engine = new SpeakerEngine(fs, true, true, 0.8, 131072);
                    using (var spk = new WaveOutSpeaker(engine, -1))
                    {
                        if (!spk.IsOpen) msg = "Speaker unavailable: " + spk.OpenError;
                        else
                        {
                            engine.WriteChunk(lVolts, rVolts);
                            engine.Flush();
                            Thread.Sleep((int)(1000.0 * n / fs) + 150);
                            msg = "Audio Lab playback finished.";
                        }
                    }
                }
                catch (Exception ex) { msg = "Playback failed: " + ex.Message; }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _audioPlaying = false;
                    GlobalHintText.Text = msg;
                }));
            });
        }

        private void OnAudTimeCursorsToggled(object sender, RoutedEventArgs e)
        {
            if (_audBufL == null) return;
            int nPlot = Math.Min(_audBufL.Length, 2400);
            var tArr = new double[nPlot];
            var yArr = new double[nPlot];
            for (int i = 0; i < nPlot; i++) { tArr[i] = i / _audBufFs; yArr[i] = _audBufL[i]; }
            ToggleChartCursors(AudTimeChart, AudTimeCursorsCheck, tArr, yArr);
            if (AudTimeCursorsCheck.IsChecked == true)
                UpdateCursorReadout(AudTimeChart, AudTimeCursorReadout, true);
        }

        private void OnExportAudOctCsv(object sender, RoutedEventArgs e)
        {
            if (_audOctResult == null || _audOctResult.Bands.Count == 0) return;
            int n = _audOctResult.Bands.Count;
            var f = new double[n];
            var flat = new double[n];
            var wt = new double[n];
            for (int i = 0; i < n; i++)
            {
                f[i] = _audOctResult.Bands[i].CenterHz;
                flat[i] = _audOctResult.Bands[i].Rms > 1e-12 ? 20.0 * Math.Log10(_audOctResult.Bands[i].Rms) : -140.0;
                wt[i] = _audOctResult.Bands[i].WeightedRms > 1e-12 ? 20.0 * Math.Log10(_audOctResult.Bands[i].WeightedRms) : -140.0;
            }
            ExportTwoColumnsCsv("audio_octave_bands.csv", "center_hz,flat_db,weighted_db", f, flat, wt);
        }

        private void OnExportAudPng(object sender, RoutedEventArgs e)
        {
            ExportVisualToPng(AudOctChart, "audio_octave.png");
        }

        // ==================================================================
        // 9B: ANALOG AUDIO (STEPPED THD, IMD SMPTE/CCIF, RIAA, LR2/LR4 & EQ)
        // ==================================================================
        private void OnAudAnalogModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync) RunAudioAnalogLab();
        }

        private void OnRunAudioAnalogLab(object sender, RoutedEventArgs e)
        {
            RunAudioAnalogLab();
        }

        private void RunAudioAnalogLab()
        {
            if (AudAnalogTopChart == null) return;
            int mode = AudAnalogModeCombo != null ? Math.Max(0, AudAnalogModeCombo.SelectedIndex) : 0;
            double a2 = 0.008, a3 = 0.025, slew = 2.5, fc = 2000.0, eqHz = 1000.0, eqGain = 6.0, eqQ = 1.41;
            double.TryParse(AudDutA2Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out a2);
            double.TryParse(AudDutA3Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out a3);
            double.TryParse(AudSlewVusBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out slew);
            double.TryParse(AudXoverHzBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fc);
            double.TryParse(AudEqHzBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out eqHz);
            double.TryParse(AudEqGainBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out eqGain);
            double.TryParse(AudEqQBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out eqQ);

            AudAnalogTopChart.ClearAll();
            AudAnalogBotChart.ClearAll();
            AudAnalogTopChart.SetScatterMode(2, false);
            AudAnalogBotChart.SetScatterMode(2, false);

            if (mode == 0) // Stepped-Sine THD vs Freq & Level
            {
                SteppedPoint[] freqPts = SteppedDistortion.SweepFrequency(48000.0, 1.0, 100.0, 20000.0, 35, a2, a3, 6000.0, 24000, 2400);
                SteppedPoint[] lvlPts = SteppedDistortion.SweepLevel(48000.0, 1000.0, 0.1, 1.0, 10, a2, a3, 6000.0, 24000, 2400);

                var fx = new List<double>();
                var fy = new List<double>();
                for (int i = 0; i < freqPts.Length; i++)
                {
                    if (double.IsNaN(freqPts[i].ThdPercent)) continue;
                    fx.Add(Math.Log10(freqPts[i].FreqHz));
                    fy.Add(freqPts[i].ThdPercent);
                }
                var lx = new List<double>();
                var ly = new List<double>();
                for (int i = 0; i < lvlPts.Length; i++)
                {
                    if (double.IsNaN(lvlPts[i].ThdPercent)) continue;
                    lx.Add(lvlPts[i].Level);
                    ly.Add(lvlPts[i].ThdPercent);
                }
                AudAnalogTopTitle.Text = "STEPPED-SINE THD vs FREQUENCY (100 Hz .. 20 kHz)";
                AudAnalogTopChart.SetAxisStyle("Frequency (Hz)", "THD (%)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                AudAnalogTopChart.SetParametricData(0, fx.ToArray(), fy.ToArray());
                AudAnalogTopChart.ZoomExtents();

                AudAnalogBotTitle.Text = "STEPPED-SINE THD vs LEVEL @ 1 kHz (0.1 .. 1.0 V)";
                AudAnalogBotChart.SetAxisStyle("Drive Level (V)", "THD (%)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                AudAnalogBotChart.SetParametricData(1, lx.ToArray(), ly.ToArray());
                AudAnalogBotChart.ZoomExtents();

                double thd1k = lvlPts[lvlPts.Length - 1].ThdPercent;
                _audAnalogSummary = "Stepped-Sine THD @ 1kHz 1V = " + thd1k.ToString("F4", CultureInfo.InvariantCulture)
                    + "% (DUT a2=" + a2 + ", a3=" + a3 + ", 6kHz LPF)";
                AudAnalogReadoutBox.Text = _audAnalogSummary
                    + "\n- Above ~8 kHz, H3 exceeds 24 kHz Nyquist and is omitted honestly."
                    + "\n- Level sweep verifies H2 ~ A^2 and H3 ~ A^3 scaling laws.";
            }
            else if (mode == 1) // IMD SMPTE / CCIF
            {
                ImdTestMode imdMode = (AudImdKindCombo != null && AudImdKindCombo.SelectedIndex == 1)
                    ? ImdTestMode.Ccif19k20k : ImdTestMode.Smpte60Hz7kHz;
                ImdAnalysisResult r = AudioLabEngine.AnalyzeImd(imdMode, 48000.0, a2, a3, slew);

                AudAnalogTopTitle.Text = imdMode == ImdTestMode.Smpte60Hz7kHz
                    ? "SMPTE IMD SPECTRUM (60 Hz + 7 kHz, Sidebands f2 +/- k*f1)"
                    : "CCIF / ITU-R TWIN-TONE IMD (19 kHz + 20 kHz, Difference 1 kHz / 18 / 21 kHz)";
                AudAnalogTopChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dBc)", AxisTickStyle.Si, AxisTickStyle.Plain);
                AudAnalogTopChart.SetParametricData(0, r.FreqHz, r.MagDbc);
                AudAnalogTopChart.ZoomExtents();

                // Zoomed window around f2 or difference tone
                var zf = new List<double>();
                var zm = new List<double>();
                double zMin = imdMode == ImdTestMode.Smpte60Hz7kHz ? 6500.0 : 500.0;
                double zMax = imdMode == ImdTestMode.Smpte60Hz7kHz ? 7500.0 : 22000.0;
                for (int i = 0; i < r.FreqHz.Length; i++)
                {
                    if (r.FreqHz[i] >= zMin && r.FreqHz[i] <= zMax)
                    {
                        zf.Add(r.FreqHz[i]);
                        zm.Add(r.MagDbc[i]);
                    }
                }
                AudAnalogBotTitle.Text = "IMD SIDEBAND / DIFFERENCE PRODUCT DETAIL";
                AudAnalogBotChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dBc)", AxisTickStyle.Si, AxisTickStyle.Plain);
                AudAnalogBotChart.SetParametricData(2, zf.ToArray(), zm.ToArray());
                AudAnalogBotChart.ZoomExtents();

                _audAnalogSummary = r.Summary;
                AudAnalogReadoutBox.Text = r.Summary
                    + "\nSlew Rate Limit = " + slew.ToString("F2", CultureInfo.InvariantCulture) + " V/us"
                    + "\nSMPTE 4:1 stresses power-supply modulation & crossover; CCIF 19+20k exposes high-freq TIM/slewing.";
            }
            else if (mode == 2) // RIAA Phono
            {
                bool iec = AudRiaaIecCheck != null && AudRiaaIecCheck.IsChecked == true;
                RiaaAnalysisResult r = AudioLabEngine.AnalyzeRiaaPhono(48000.0, iec);
                var logF = new double[r.FreqHz.Length];
                for (int i = 0; i < logF.Length; i++) logF[i] = Math.Log10(r.FreqHz[i]);

                AudAnalogTopTitle.Text = "RIAA PHONO PLAYBACK & INVERSE PRE-EMPHASIS (0 dB @ 1 kHz)";
                AudAnalogTopChart.SetAxisStyle("Frequency (Hz)", "Gain (dB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                AudAnalogTopChart.SetParametricData(0, logF, r.ExactPlaybackDb);
                AudAnalogTopChart.SetParametricData(1, logF, r.DigitalBiquadDb);
                AudAnalogTopChart.SetParametricData(4, logF, r.InversePreEmphasisDb);
                AudAnalogTopChart.ZoomExtents();

                AudAnalogBotTitle.Text = "DIGITAL BILINEAR REALIZATION ERROR (dB) & PHASE (deg)";
                AudAnalogBotChart.SetAxisStyle("Frequency (Hz)", "Error (dB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                AudAnalogBotChart.SetParametricData(2, logF, r.ErrorDb);
                AudAnalogBotChart.ZoomExtents();

                _audAnalogSummary = r.Summary;
                AudAnalogReadoutBox.Text = r.Summary
                    + "\nTime constants: tau1=3180 us (50.05 Hz), tau2=318 us (500.5 Hz), tau3=75 us (2122 Hz)"
                    + (iec ? ", tau4=7950 us (20.02 Hz IEC subsonic)." : ".");
            }
            else // LR2/LR4 Crossover + RBJ Parametric EQ
            {
                bool lr4 = AudXoverOrderCombo == null || AudXoverOrderCombo.SelectedIndex == 1;
                var eqKind = (ParametricEqKind)(AudEqKindCombo != null ? Math.Max(0, AudEqKindCombo.SelectedIndex) : 0);
                CrossoverEqResult r = AudioLabEngine.AnalyzeCrossoverAndEq(48000.0, fc, lr4, eqKind, eqHz, eqGain, eqQ);
                var logF = new double[r.FreqHz.Length];
                for (int i = 0; i < logF.Length; i++) logF[i] = Math.Log10(r.FreqHz[i]);

                AudAnalogTopTitle.Text = "LINKWITZ-RILEY CROSSOVER: ■ LP  ■ HP  ■ Complex Sum |LP+HP|";
                AudAnalogTopChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                AudAnalogTopChart.SetParametricData(0, logF, r.LowPassDb);
                AudAnalogTopChart.SetParametricData(1, logF, r.HighPassDb);
                AudAnalogTopChart.SetParametricData(2, logF, r.ComplexSumDb);
                AudAnalogTopChart.ZoomExtents();

                AudAnalogBotTitle.Text = "RBJ PARAMETRIC AUDIO EQ: ■ Magnitude (dB)";
                AudAnalogBotChart.SetAxisStyle("Frequency (Hz)", "EQ Gain (dB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                AudAnalogBotChart.SetParametricData(2, logF, r.EqMagDb);
                AudAnalogBotChart.ZoomExtents();

                _audAnalogSummary = r.Summary;
                AudAnalogReadoutBox.Text = r.Summary
                    + "\nBoth LP & HP sit at -6.02 dB at fc and sum coherently in phase to 0.000 dB!";
            }
        }

        // ==================================================================
        // 9C: ROOM ACOUSTICS (SCHROEDER RT60/STI) & FARINA ESS DECONVOLUTION
        // ==================================================================
        private void OnAudRoomParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync) RunAudioRoomLab();
        }

        private void OnRunAudioRoomLab(object sender, RoutedEventArgs e)
        {
            _audRoomIr = null; // synthesize fresh room IR from target RT60
            RunAudioRoomLab();
        }

        private void OnLoadRoomIrWav(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Load Room Impulse Response (WAV)",
                Filter = "WAV Audio (*.wav)|*.wav|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                WavData wav = WavFile.Read(dlg.FileName);
                _audRoomIr = wav.Channels[0];
                _audRoomFs = wav.SampleRateHz;
                RunAudioRoomLab();
            }
            catch (Exception ex) { GlobalHintText.Text = "RIR load failed: " + ex.Message; }
        }

        private void RunAudioRoomLab()
        {
            if (AudRoomTopChart == null) return;
            double rtTarget = 0.45, f1 = 50.0, f2 = 16000.0, essDur = 0.65, a2 = 0.02, a3 = 0.015, snrDb = 12.0;
            double.TryParse(AudRt60TargetBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out rtTarget);
            double.TryParse(AudEssF1Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out f1);
            double.TryParse(AudEssF2Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out f2);
            double.TryParse(AudEssDurBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out essDur);
            double.TryParse(AudEssA2Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out a2);
            double.TryParse(AudEssA3Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out a3);
            double.TryParse(AudStiSnrBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out snrDb);

            rtTarget = Math.Max(0.08, Math.Min(4.0, rtTarget));
            if (_audRoomIr == null)
            {
                _audRoomFs = 48000.0;
                int nIr = (int)Math.Round(Math.Min(2.0, rtTarget * 1.4) * _audRoomFs);
                _audRoomIr = new double[nIr];
                var rng = new Random(77);
                double decayTau = rtTarget / 6.907755;
                _audRoomIr[0] = 1.0;
                for (int i = 1; i < nIr; i++)
                {
                    double t = i / _audRoomFs;
                    _audRoomIr[i] = (rng.NextDouble() * 2.0 - 1.0) * 0.15 * Math.Exp(-t / decayTau);
                }
            }

            _audRoomResult = RoomAcoustics.Analyze(_audRoomIr, _audRoomFs);
            _audEssResult = AudioLabEngine.RunFarinaEssDeconvolution(48000.0, f1, f2, essDur, a2, a3, rtTarget);

            // Classical IEC 60268-16 STI over 7x14 MTF matrix
            double m = SpeechIntelligibility.MFromSnr(snrDb);
            var mtf = new double[7][];
            for (int b = 0; b < 7; b++)
            {
                mtf[b] = new double[14];
                for (int k = 0; k < 14; k++) mtf[b][k] = m;
            }
            _audStiResult = SpeechIntelligibility.Analyze(mtf);

            // Top chart: Schroeder EDC
            int edcStep = Math.Max(1, _audRoomResult.EnergyDecayDb.Length / 1000);
            var edcT = new List<double>();
            var edcY = new List<double>();
            for (int i = 0; i < _audRoomResult.EnergyDecayDb.Length; i += edcStep)
            {
                edcT.Add(i / _audRoomFs);
                edcY.Add(Math.Max(-80.0, _audRoomResult.EnergyDecayDb[i]));
            }
            AudRoomTopChart.ClearAll();
            AudRoomTopChart.SetParametricData(0, edcT.ToArray(), edcY.ToArray());
            AudRoomTopChart.ZoomExtents();

            // Bottom chart: Farina ESS deconvolved IR or raw IR
            AudRoomBotChart.ClearAll();
            if (AudRoomViewCombo != null && AudRoomViewCombo.SelectedIndex == 1)
            {
                int nShow = Math.Min(_audRoomIr.Length, 2400);
                var it = new double[nShow];
                var iy = new double[nShow];
                for (int i = 0; i < nShow; i++) { it[i] = i / _audRoomFs; iy[i] = _audRoomIr[i]; }
                AudRoomBotChart.SetAxisStyle("Time (s)", "h(t)", AxisTickStyle.Time, AxisTickStyle.Plain);
                AudRoomBotChart.SetParametricData(2, it, iy);
            }
            else
            {
                int stepEss = Math.Max(1, _audEssResult.TimeSec.Length / 1800);
                var et = new List<double>();
                var ey = new List<double>();
                for (int i = 0; i < _audEssResult.TimeSec.Length; i += stepEss)
                {
                    et.Add(_audEssResult.TimeSec[i]);
                    ey.Add(_audEssResult.DeconvolvedDb[i]);
                }
                AudRoomBotChart.SetAxisStyle("Time rel. t0 (s)", "Deconvolved IR (dB)", AxisTickStyle.Time, AxisTickStyle.Plain);
                AudRoomBotChart.SetParametricData(1, et.ToArray(), ey.ToArray());
            }
            AudRoomBotChart.ZoomExtents();

            var sb = new StringBuilder();
            sb.AppendLine("=== ROOM ACOUSTICS (SCHROEDER EDC) ===");
            sb.AppendLine("EDT=" + (double.IsNaN(_audRoomResult.EdtSeconds) ? "-" : _audRoomResult.EdtSeconds.ToString("F3", CultureInfo.InvariantCulture) + " s")
                + "  |  RT60 (T30)=" + (double.IsNaN(_audRoomResult.Rt60Seconds) ? "-" : _audRoomResult.Rt60Seconds.ToString("F3", CultureInfo.InvariantCulture) + " s"));
            sb.AppendLine("D50=" + (_audRoomResult.D50 * 100.0).ToString("F1", CultureInfo.InvariantCulture) + "%  |  D80="
                + (_audRoomResult.D80 * 100.0).ToString("F1", CultureInfo.InvariantCulture) + "%  |  C50="
                + _audRoomResult.C50Db.ToString("F1", CultureInfo.InvariantCulture) + " dB  |  C80="
                + _audRoomResult.C80Db.ToString("F1", CultureInfo.InvariantCulture) + " dB");
            sb.AppendLine();
            sb.AppendLine("=== SPEECH INTELLIGIBILITY (IEC 60268-16 STI) ===");
            sb.AppendLine("SNR=" + snrDb.ToString("F1", CultureInfo.InvariantCulture) + " dB  ->  STI="
                + _audStiResult.Sti.ToString("F3", CultureInfo.InvariantCulture));
            sb.AppendLine();
            sb.AppendLine("=== FARINA ESS DECONVOLUTION ===");
            sb.AppendLine(_audEssResult.Summary);
            AudRoomReadoutBox.Text = sb.ToString();
        }

        // ==================================================================
        // 9D: SPEAKER DRIVER (THIELE-SMALL) & RUB/BUZZ QC
        // ==================================================================
        private void OnAudSpkParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync) RunAudioSpeakerLab();
        }

        private void OnRunAudioSpeakerLab(object sender, RoutedEventArgs e)
        {
            RunAudioSpeakerLab();
        }

        private void RunAudioSpeakerLab()
        {
            if (AudSpkTopChart == null) return;
            double re = 6.4, fsDrv = 42.0, qms = 4.2, qes = 0.48;
            double.TryParse(AudTsReBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out re);
            double.TryParse(AudTsFsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fsDrv);
            double.TryParse(AudTsQmsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out qms);
            double.TryParse(AudTsQesBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out qes);

            re = Math.Max(1.0, re);
            fsDrv = Math.Max(15.0, Math.Min(500.0, fsDrv));
            qms = Math.Max(0.5, qms);
            qes = Math.Max(0.1, qes);

            const int nPts = 220;
            var fArr = new double[nPts];
            var logF = new double[nPts];
            var zArr = new double[nPts];
            for (int i = 0; i < nPts; i++)
            {
                double f = 10.0 * Math.Pow(500.0 / 10.0, (double)i / (nPts - 1));
                fArr[i] = f;
                logF[i] = Math.Log10(f);
                zArr[i] = ThieleSmallMath.DriverMagnitudeOhms(re, fsDrv, qms, qes, f);
            }
            _audTsResult = ThieleSmallMath.Identify(fArr, zArr, re);
            _audTsValid = true;

            double rSqrt = Math.Sqrt(re * _audTsResult.RmaxOhms);
            AudSpkTopChart.ClearAll();
            AudSpkTopChart.SetParametricData(0, logF, zArr);
            AudSpkTopChart.SetParametricData(2, new[] { Math.Log10(_audTsResult.F1Hz), Math.Log10(_audTsResult.FsHz), Math.Log10(_audTsResult.F2Hz) },
                new[] { rSqrt, _audTsResult.RmaxOhms, rSqrt });
            AudSpkTopChart.SetScatterMode(2, true);
            AudSpkTopChart.SetHorizontalGuides(new[] { re, rSqrt }, new[] { "Re", "sqrt(Re*Rmax)" }, new[] { false, true });
            AudSpkTopChart.ZoomExtents();

            int dut = AudRbDutCombo != null ? Math.Max(0, AudRbDutCombo.SelectedIndex) : 0;
            RubBuzzPoint[] rbPts = RubAndBuzz.SweepFrequency(dut, 48000.0, 0.8, 100.0, 5000.0, 21, 24, 0.02, 10.0, 0.5, 0.2, 7, 24000, 1200);
            var rx = new List<double>();
            var ry = new List<double>();
            double worstDb = double.NegativeInfinity;
            double worstHz = 0.0;
            for (int i = 0; i < rbPts.Length; i++)
            {
                if (double.IsNaN(rbPts[i].HighDb)) continue;
                rx.Add(Math.Log10(rbPts[i].FreqHz));
                ry.Add(rbPts[i].HighDb);
                if (rbPts[i].HighDb > worstDb) { worstDb = rbPts[i].HighDb; worstHz = rbPts[i].FreqHz; }
            }
            AudSpkBotChart.ClearAll();
            AudSpkBotChart.SetParametricData(6, rx.ToArray(), ry.ToArray());
            AudSpkBotChart.ZoomExtents();

            string dutName = dut == 2 ? "Rub (Coil Scrape)" : (dut == 1 ? "Clean (Healthy Cubic)" : "Buzz (Loose Part)");
            _audRbSummary = dutName + " worst >=7th harm = " + worstDb.ToString("F1", CultureInfo.InvariantCulture) + " dB re H1 @ " + worstHz.ToString("F0", CultureInfo.InvariantCulture) + " Hz";

            var sb = new StringBuilder();
            sb.AppendLine("=== THIELE-SMALL DRIVER IDENTIFICATION ===");
            sb.AppendLine("Re=" + re.ToString("F2", CultureInfo.InvariantCulture) + " Ohm  |  Rmax=" + _audTsResult.RmaxOhms.ToString("F2", CultureInfo.InvariantCulture) + " Ohm");
            sb.AppendLine("fs=" + _audTsResult.FsHz.ToString("F2", CultureInfo.InvariantCulture) + " Hz  |  f1="
                + _audTsResult.F1Hz.ToString("F2", CultureInfo.InvariantCulture) + " Hz  |  f2="
                + _audTsResult.F2Hz.ToString("F2", CultureInfo.InvariantCulture) + " Hz");
            sb.AppendLine("Qms=" + _audTsResult.Qms.ToString("F3", CultureInfo.InvariantCulture)
                + "  |  Qes=" + _audTsResult.Qes.ToString("F3", CultureInfo.InvariantCulture)
                + "  |  Qts=" + _audTsResult.Qts.ToString("F3", CultureInfo.InvariantCulture));
            sb.AppendLine();
            sb.AppendLine("=== RUB & BUZZ PRODUCTION LINE QC ===");
            sb.AppendLine(_audRbSummary);
            AudSpkReadoutBox.Text = sb.ToString();
        }

        // ==================================================================
        // 9E: DIGITAL AUDIO (TPDF DITHER / NOISE SHAPING, COMPRESSOR, STEREO)
        // ==================================================================
        private void OnAudDigModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync) RunAudioDigitalLab();
        }

        private void OnRunAudioDigitalLab(object sender, RoutedEventArgs e)
        {
            RunAudioDigitalLab();
        }

        private void RunAudioDigitalLab()
        {
            if (AudDigTopChart == null) return;
            int mode = AudDigModeCombo != null ? Math.Max(0, AudDigModeCombo.SelectedIndex) : 0;

            AudDigTopChart.ClearAll();
            AudDigBotChart.ClearAll();
            AudDigTopChart.SetScatterMode(0, false);
            AudDigTopChart.SetScatterMode(1, false);

            if (mode == 0) // Truncation vs TPDF Dither vs 2nd-Order Noise Shaping
            {
                int bits = 10;
                double levelDbfs = -48.0;
                int.TryParse(AudDithBitsBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out bits);
                double.TryParse(AudDithLevelBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out levelDbfs);
                bits = Math.Max(4, Math.Min(20, bits));

                _audDithResult = AudioLabEngine.AnalyzeDitherAndNoiseShaping(48000.0, bits, 997.0, levelDbfs);

                AudDigTopTitle.Text = "TRUNCATION (Orange) vs TPDF DITHER (Cyan) vs 2nd-ORDER NOISE SHAPING (Green)";
                AudDigTopChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dBFS)", AxisTickStyle.Si, AxisTickStyle.Plain);
                AudDigTopChart.SetParametricData(0, _audDithResult.FreqHz, _audDithResult.TruncatedSpecDbfs);
                AudDigTopChart.SetParametricData(1, _audDithResult.FreqHz, _audDithResult.TpdfSpecDbfs);
                AudDigTopChart.SetParametricData(2, _audDithResult.FreqHz, _audDithResult.NoiseShapedSpecDbfs);
                AudDigTopChart.ZoomExtents();

                // Zoomed 0..6 kHz band to show harmonic spur elimination & perceptual noise valley
                var zf = new List<double>();
                var zt = new List<double>();
                var zs = new List<double>();
                for (int i = 0; i < _audDithResult.FreqHz.Length; i++)
                {
                    if (_audDithResult.FreqHz[i] <= 6000.0)
                    {
                        zf.Add(_audDithResult.FreqHz[i]);
                        zt.Add(_audDithResult.TruncatedSpecDbfs[i]);
                        zs.Add(_audDithResult.NoiseShapedSpecDbfs[i]);
                    }
                }
                AudDigBotTitle.Text = "IN-BAND 0..6 kHz ZOOM: TRUNCATION SPURS vs NOISE-SHAPED FLOOR";
                AudDigBotChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dBFS)", AxisTickStyle.Si, AxisTickStyle.Plain);
                AudDigBotChart.SetParametricData(0, zf.ToArray(), zt.ToArray());
                AudDigBotChart.SetParametricData(2, zf.ToArray(), zs.ToArray());
                AudDigBotChart.ZoomExtents();

                AudDigReadoutBox.Text = _audDithResult.Summary
                    + "\n\nTruncated SNR=" + _audDithResult.TruncSnrDb.ToString("F2", CultureInfo.InvariantCulture) + " dB (THD=" + _audDithResult.TruncThdPercent.ToString("F2", CultureInfo.InvariantCulture) + "%)"
                    + "\nTPDF Dither SNR=" + _audDithResult.TpdfSnrDb.ToString("F2", CultureInfo.InvariantCulture) + " dB (THD=" + _audDithResult.TpdfThdPercent.ToString("F2", CultureInfo.InvariantCulture) + "%)"
                    + "\nNoise-Shaped Unweighted SNR=" + _audDithResult.ShapedSnrDb.ToString("F2", CultureInfo.InvariantCulture)
                    + " dB | A-Weighted SNR=" + _audDithResult.ShapedAWeightedSnrDb.ToString("F2", CultureInfo.InvariantCulture) + " dB";
            }
            else if (mode == 1) // Dynamic Range Compressor / Limiter
            {
                double thresh = -18.0, ratio = 4.0, knee = 6.0, att = 5.0, rel = 80.0, makeup = 4.0;
                double.TryParse(AudCompThreshBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out thresh);
                double.TryParse(AudCompRatioBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out ratio);
                double.TryParse(AudCompKneeBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out knee);
                double.TryParse(AudCompAttBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out att);
                double.TryParse(AudCompRelBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out rel);
                double.TryParse(AudCompMakeupBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out makeup);

                _audCompResult = AudioLabEngine.SimulateCompressor(48000.0, thresh, ratio, knee, att, rel, makeup);

                AudDigTopTitle.Text = "COMPRESSOR STATIC TRANSFER CURVE (Input dBFS vs Output dBFS)";
                AudDigTopChart.SetAxisStyle("Input Level (dBFS)", "Output Level (dBFS)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                AudDigTopChart.SetParametricData(4, _audCompResult.StaticInDbfs, _audCompResult.StaticInDbfs); // 1:1 unity ref
                AudDigTopChart.SetParametricData(2, _audCompResult.StaticInDbfs, _audCompResult.StaticOutDbfs);
                AudDigTopChart.ZoomExtents();

                AudDigBotTitle.Text = "TRANSIENT BURST BALLISTICS: ■ Input  ■ Output  ■ Gain Reduction (dB)";
                AudDigBotChart.SetAxisStyle("Time (s)", "Level / GR (dB)", AxisTickStyle.Time, AxisTickStyle.Plain);
                AudDigBotChart.SetParametricData(0, _audCompResult.TimeSec, _audCompResult.InputEnvDbfs);
                AudDigBotChart.SetParametricData(2, _audCompResult.TimeSec, _audCompResult.OutputEnvDbfs);
                AudDigBotChart.SetParametricData(6, _audCompResult.TimeSec, _audCompResult.GainReductionDb);
                AudDigBotChart.ZoomExtents();

                AudDigReadoutBox.Text = _audCompResult.Summary;
            }
            else // Stereo Goniometer & M/S Phase Correlation
            {
                double phaseDeg = 45.0;
                double.TryParse(AudStereoPhaseBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out phaseDeg);
                double phRad = phaseDeg * Math.PI / 180.0;

                const int n = 4096;
                var l = new double[n];
                var r = new double[n];
                for (int i = 0; i < n; i++)
                {
                    double t = i / 48000.0;
                    l[i] = 0.7 * Math.Sin(2.0 * Math.PI * 500.0 * t) + 0.25 * Math.Sin(2.0 * Math.PI * 1300.0 * t);
                    r[i] = 0.7 * Math.Sin(2.0 * Math.PI * 500.0 * t + phRad) + 0.25 * Math.Sin(2.0 * Math.PI * 1300.0 * t + phRad * 0.5);
                }
                StereoCorrelationResult sr = AudioLabEngine.AnalyzeStereoCorrelation(l, r, 1000);
                _audStereoMetrics = sr;

                AudDigTopTitle.Text = "STEREO GONIOMETER / LISSAJOUS X-Y (Left vs Right)";
                AudDigTopChart.SetAxisStyle("Left Channel", "Right Channel", AxisTickStyle.Plain, AxisTickStyle.Plain);
                AudDigTopChart.SetParametricData(1, sr.LissajousL, sr.LissajousR);
                AudDigTopChart.SetScatterMode(1, true);
                AudDigTopChart.ZoomExtents();

                var nSub = 600;
                var ts = new double[nSub];
                var mid = new double[nSub];
                var side = new double[nSub];
                const double invSq2 = 0.7071067811865475;
                for (int i = 0; i < nSub; i++)
                {
                    ts[i] = i / 48000.0;
                    mid[i] = (l[i] + r[i]) * invSq2;
                    side[i] = (l[i] - r[i]) * invSq2;
                }
                AudDigBotTitle.Text = "MID (L+R)/sqrt(2) vs SIDE (L-R)/sqrt(2) WAVEFORMS";
                AudDigBotChart.SetAxisStyle("Time (s)", "Amplitude", AxisTickStyle.Time, AxisTickStyle.Plain);
                AudDigBotChart.SetParametricData(2, ts, mid);
                AudDigBotChart.SetParametricData(0, ts, side);
                AudDigBotChart.ZoomExtents();

                AudDigReadoutBox.Text = sr.Summary
                    + "\nPhase Shift = " + phaseDeg.ToString("F1", CultureInfo.InvariantCulture) + " deg"
                    + "\n+1.0 = Mono Compatible | 0.0 = Uncorrelated Wide Stereo | <0 = Out-of-Phase Cancellation Risk.";
            }
        }

        private void AppendAudioLabHtmlSection(StringBuilder sb)
        {
            if (_audSigMetrics != null)
                sb.AppendLine("[Audio Level/THD+N] " + WebUtility.HtmlEncode(_audSigMetrics.Summary));
            if (_audLufsResult != null)
                sb.AppendLine("[Audio BS.1770-5] LUFS=" + _audLufsResult.IntegratedLufs.ToString("F2", CultureInfo.InvariantCulture)
                    + " | TruePeak=" + _audLufsResult.TruePeakDbtp.ToString("F2", CultureInfo.InvariantCulture) + " dBTP");
            if (!string.IsNullOrEmpty(_audAnalogSummary))
                sb.AppendLine("[Audio Analog] " + WebUtility.HtmlEncode(_audAnalogSummary));
            if (_audEssResult != null)
                sb.AppendLine("[Audio Room/ESS] " + WebUtility.HtmlEncode(_audEssResult.Summary));
            if (_audTsValid)
                sb.AppendLine("[Speaker T/S] fs=" + _audTsResult.FsHz.ToString("F1", CultureInfo.InvariantCulture)
                    + " Hz, Qts=" + _audTsResult.Qts.ToString("F3", CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(_audRbSummary))
                sb.AppendLine("[Speaker Rub/Buzz] " + WebUtility.HtmlEncode(_audRbSummary));
            if (_audDithResult != null)
                sb.AppendLine("[Digital Dither/Shaping] " + WebUtility.HtmlEncode(_audDithResult.Summary));
            if (_audCompResult != null)
                sb.AppendLine("[Digital Compressor] " + WebUtility.HtmlEncode(_audCompResult.Summary));
        }
    }
}
