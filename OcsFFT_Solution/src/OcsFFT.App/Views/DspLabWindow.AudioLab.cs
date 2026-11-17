// =====================================================================
// ENF OcsFFT — App / Views / DspLabWindow.AudioLab.cs
// ---------------------------------------------------------------------
// Tab 9 of DspLabWindow: Unified Analog + Digital Audio & Acoustics Lab.
// Integrates all Core.Audio + ThieleSmallMath + AudioLabEngine +
// AudioLabAdvancedEngine capabilities across sub-tabs 9A..9E.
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
        private string _audMicCalText;
        private volatile bool _audMicBusy;
        private WaveInMicrophone _activeAudMic;

        private OctaveResult _audOctResult;
        private LoudnessResult _audLufsResult;
        private AudioSignalMetrics _audSigMetrics;
        private ExtendedAudioDiagnostics _audExtDiag;
        private StereoCorrelationResult _audStereoMetrics;

        private string _audAnalogSummary;
        private RoomAcousticsResult _audRoomResult;
        private AdvancedRoomResult _audAdvRoomResult;
        private FarinaEssResult _audEssResult;
        private StiResult _audStiResult;
        private double[] _audRoomIr;
        private double _audRoomFs = 48000.0;
        private FullThieleSmallResult _audFullTsResult;
        private ThieleSmallResult _audTsResult;
        private string _audRbSummary;
        private DitherNoiseShapingResult _audDithResult;
        private CompressorResult _audCompResult;
        private string _audDigitalSummary;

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
        // 9A: OCTAVE / CCIR-468 / LUFS / AES17 / MAINS HUM / .CAL / MIC / WAV
        // ==================================================================
        private void OnAudSrcParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync)
            {
                if (ReferenceEquals(sender, AudSrcCombo))
                {
                    _audBufL = null;
                    _audBufR = null;
                }
                RunAudioSpectrumLab();
            }
        }

        private void OnRunAudioSpectrumLab(object sender, RoutedEventArgs e)
        {
            if (sender != null)
            {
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
            int rawN = (int)Math.Round(fs * 1.2);
            int n = 1024;
            while ((n << 1) <= rawN) n <<= 1;
            if (n < 65536 && rawN >= 48000) n = 65536; // clean 2^16 studio block (~1.365 s @ 48 kHz)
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
                             + 0.025 * Math.Sin(2.0 * Math.PI * 3000.0 * t)
                             + 0.002 * Math.Sin(2.0 * Math.PI * 50.0 * t); // realistic -51dB mains hum trace
                    left[i] = s;
                    right[i] = s;
                }
                if (AudSrcStatusText != null) AudSrcStatusText.Text = "Source: Synthetic 1 kHz + Harmonics @ " + fs.ToString("F0", CultureInfo.InvariantCulture) + " Hz";
            }
            else if (srcIdx == 1)
            {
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
            bool isCcir468 = wIdx == 3;
            SoundWeighting wt = wIdx == 0 ? SoundWeighting.None : (wIdx == 2 ? SoundWeighting.C : (wIdx == 1 ? SoundWeighting.A : SoundWeighting.None));

            double mainsHz = 50.0, splCal = 94.0;
            if (AudMainsHzBox != null) double.TryParse(AudMainsHzBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out mainsHz);
            if (AudSplCalBox != null) double.TryParse(AudSplCalBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out splCal);
            if (!(mainsHz > 10.0 && mainsHz < 450.0)) mainsHz = 50.0;

            double fMax = Math.Min(20000.0, _audBufFs * 0.45);
            int octLen = 64;
            while ((octLen << 1) <= _audBufL.Length && (octLen << 1) <= 65536) octLen <<= 1;
            double[] octBuf = _audBufL;
            if (octLen != _audBufL.Length)
            {
                octBuf = new double[octLen];
                Array.Copy(_audBufL, 0, octBuf, 0, octLen);
            }
            _audOctResult = OctaveAnalysis.Analyze(octBuf, _audBufFs, 20.0, fMax, frac, wt);
            _audSigMetrics = AudioLabEngine.AnalyzeSignalMetrics(_audBufL, _audBufFs, 1.0);
            _audExtDiag = AudioLabAdvancedEngine.AnalyzeExtendedDiagnostics(_audBufL, _audBufFs, mainsHz, splCal);
            _audLufsResult = (_audBufR != null && _audBufR.Length == _audBufL.Length)
                ? LoudnessMeter.AnalyzeStereo(_audBufL, _audBufR, _audBufFs)
                : LoudnessMeter.AnalyzeMono(_audBufL, _audBufFs);
            _audStereoMetrics = (_audBufR != null && _audBufR.Length == _audBufL.Length)
                ? AudioLabEngine.AnalyzeStereoCorrelation(_audBufL, _audBufR, 800)
                : null;

            int nb = _audOctResult.Bands.Count;
            var centerFreqs = new double[nb];
            var logF = new double[nb];
            var flatDb = new double[nb];
            var weightDb = new double[nb];
            for (int i = 0; i < nb; i++)
            {
                centerFreqs[i] = _audOctResult.Bands[i].CenterHz;
                logF[i] = Math.Log10(centerFreqs[i]);
            }
            double[] calOffsets = !string.IsNullOrWhiteSpace(_audMicCalText)
                ? AudioLabAdvancedEngine.ParseAndInterpolateMicCal(_audMicCalText, centerFreqs)
                : new double[nb];

            for (int i = 0; i < nb; i++)
            {
                OctaveBand b = _audOctResult.Bands[i];
                double rawBandDb = b.Rms > 1e-12 ? 20.0 * Math.Log10(b.Rms) : -140.0;
                flatDb[i] = rawBandDb + calOffsets[i];
                if (isCcir468)
                    weightDb[i] = flatDb[i] + AudioLabAdvancedEngine.Ccir468GainDb(b.CenterHz);
                else
                    weightDb[i] = (b.WeightedRms > 1e-12 ? 20.0 * Math.Log10(b.WeightedRms) : -140.0) + calOffsets[i];
            }

            AudOctChart.ClearAll();
            AudOctChart.SetAxisStyle("Frequency (Hz)", "Band Level (dBFS)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            AudOctChart.SetParametricData(0, logF, flatDb);
            AudOctChart.SetParametricData(2, logF, weightDb);
            AudOctChart.SetScatterMode(2, true);
            AudOctChart.ZoomExtents();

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

            double totalP = _audOctResult.TotalInBandRms * _audOctResult.TotalInBandRms
                          + _audOctResult.OutOfBandRms * _audOctResult.OutOfBandRms;
            double sigP = 0.0;
            for (int i = 0; i < octBuf.Length; i++) sigP += octBuf[i] * octBuf[i];
            sigP /= octBuf.Length;
            double parsevalErrPct = sigP > 1e-18 ? 100.0 * Math.Abs(totalP - sigP) / sigP : 0.0;

            var sb = new StringBuilder();
            sb.AppendLine("=== LEVEL, THD+N & PRO AUDIO UNITS ===");
            sb.AppendLine(_audSigMetrics.Summary);
            sb.AppendLine("dBV=" + _audSigMetrics.Dbv.ToString("F2", CultureInfo.InvariantCulture)
                + " dBV  |  YIN Pitch=" + (double.IsNaN(_audSigMetrics.YinPitchHz) ? "-" : _audSigMetrics.YinPitchHz.ToString("F1", CultureInfo.InvariantCulture) + " Hz"));
            sb.AppendLine(_audExtDiag.Summary);
            sb.AppendLine(mainsHz.ToString("F0", CultureInfo.InvariantCulture) + "Hz Harmonics H1..H5 (dBFS): "
                + _audExtDiag.MainsHarmonicsDbfs[0].ToString("F1", CultureInfo.InvariantCulture) + " / "
                + _audExtDiag.MainsHarmonicsDbfs[1].ToString("F1", CultureInfo.InvariantCulture) + " / "
                + _audExtDiag.MainsHarmonicsDbfs[2].ToString("F1", CultureInfo.InvariantCulture) + " / "
                + _audExtDiag.MainsHarmonicsDbfs[3].ToString("F1", CultureInfo.InvariantCulture) + " / "
                + _audExtDiag.MainsHarmonicsDbfs[4].ToString("F1", CultureInfo.InvariantCulture));
            sb.AppendLine();
            sb.AppendLine("=== ITU-R BS.1770-5 / EBU R128 ===");
            sb.AppendLine("Integrated: " + (double.IsInfinity(_audLufsResult.IntegratedLufs) ? "-inf" : _audLufsResult.IntegratedLufs.ToString("F2", CultureInfo.InvariantCulture)) + " LUFS"
                + "  |  4x True-Peak: " + _audLufsResult.TruePeakDbtp.ToString("F2", CultureInfo.InvariantCulture) + " dBTP");
            sb.AppendLine("Short-Term Max: " + (_audLufsResult.ShortTermValid ? _audLufsResult.ShortTermMaxLufs.ToString("F2", CultureInfo.InvariantCulture) + " LUFS" : "N/A (<3s)")
                + "  |  Momentary Max: " + (_audLufsResult.MomentaryValid ? _audLufsResult.MomentaryMaxLufs.ToString("F2", CultureInfo.InvariantCulture) + " LUFS" : "N/A"));
            sb.AppendLine("LRA: " + (_audLufsResult.LraValid ? _audLufsResult.LoudnessRangeLu.ToString("F2", CultureInfo.InvariantCulture) + " LU" : "N/A"));
            if (_audStereoMetrics != null)
            {
                sb.AppendLine();
                sb.AppendLine("=== STEREO CORRELATION & M/S ===");
                sb.AppendLine(_audStereoMetrics.Summary);
            }
            sb.AppendLine();
            sb.AppendLine("=== IEC 61260 / PARSEVAL ENERGY CHECK ===");
            sb.AppendLine("Bands: " + nb + " (1/" + frac + " oct, " + (isCcir468 ? "CCIR-468" : wt.ToString())
                + (!string.IsNullOrWhiteSpace(_audMicCalText) ? " + Mic .cal" : "") + ") | Parseval diff: "
                + parsevalErrPct.ToString("F4", CultureInfo.InvariantCulture) + "%");
            AudReadoutBox.Text = sb.ToString();
        }

        private void OnLoadMicCal(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Load Microphone Calibration File (.cal / .txt)",
                Filter = "Calibration Files (*.cal;*.txt)|*.cal;*.txt|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                _audMicCalText = File.ReadAllText(dlg.FileName);
                GlobalHintText.Text = "Loaded Mic Calibration -> " + IOPath.GetFileName(dlg.FileName);
                RunAudioSpectrumLab();
            }
            catch (Exception ex) { GlobalHintText.Text = "Mic .cal load failed: " + ex.Message; }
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
            catch (Exception ex) { GlobalHintText.Text = "WAV load failed: " + ex.Message; }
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
            catch (Exception ex) { GlobalHintText.Text = "WAV save failed: " + ex.Message; }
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
                        if (!mic.TryOpen()) err = mic.OpenError ?? "Microphone unavailable.";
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
                lVolts[i] = _audBufL[i] * 5.0;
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
        // 9B: ANALOG AUDIO (THD, IMD, RIAA, LR4/EQ, HOCKEY/CMRR, CLASS-AB/D)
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
            double noiseDb = -94.0, strayPf = 45.0, abDead = 0.28, dDeadNs = 35.0;
            double.TryParse(AudDutA2Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out a2);
            double.TryParse(AudDutA3Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out a3);
            double.TryParse(AudSlewVusBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out slew);
            double.TryParse(AudXoverHzBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fc);
            double.TryParse(AudEqHzBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out eqHz);
            double.TryParse(AudEqGainBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out eqGain);
            double.TryParse(AudEqQBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out eqQ);
            if (AudNoiseFloorBox != null) double.TryParse(AudNoiseFloorBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out noiseDb);
            if (AudStrayCapBox != null) double.TryParse(AudStrayCapBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out strayPf);
            if (AudAbDeadBox != null) double.TryParse(AudAbDeadBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out abDead);
            if (AudDDeadNsBox != null) double.TryParse(AudDDeadNsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out dDeadNs);

            AudAnalogTopChart.ClearAll();
            AudAnalogBotChart.ClearAll();
            AudAnalogTopChart.SetScatterMode(2, false);
            AudAnalogBotChart.SetScatterMode(2, false);

            if (mode == 0)
            {
                SteppedPoint[] freqPts = SteppedDistortion.SweepFrequency(48000.0, 1.0, 100.0, 20000.0, 35, a2, a3, 6000.0, 48000, 2400);
                SteppedPoint[] lvlPts = SteppedDistortion.SweepLevel(48000.0, 1000.0, 0.1, 1.0, 10, a2, a3, 6000.0, 48000, 2400);
                var fx = new List<double>(); var fy = new List<double>();
                for (int i = 0; i < freqPts.Length; i++)
                {
                    if (double.IsNaN(freqPts[i].ThdPercent)) continue;
                    fx.Add(Math.Log10(freqPts[i].FreqHz)); fy.Add(freqPts[i].ThdPercent);
                }
                var lx = new List<double>(); var ly = new List<double>();
                for (int i = 0; i < lvlPts.Length; i++)
                {
                    if (double.IsNaN(lvlPts[i].ThdPercent)) continue;
                    lx.Add(lvlPts[i].Level); ly.Add(lvlPts[i].ThdPercent);
                }
                AudAnalogTopTitle.Text = "STEPPED-SINE THD vs FREQUENCY (100 Hz .. 20 kHz)";
                AudAnalogTopChart.SetAxisStyle("Frequency (Hz)", "THD (%)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                AudAnalogTopChart.SetParametricData(0, fx.ToArray(), fy.ToArray());
                AudAnalogTopChart.ZoomExtents();

                AudAnalogBotTitle.Text = "STEPPED-SINE THD vs LEVEL @ 1 kHz (0.1 .. 1.0 V)";
                AudAnalogBotChart.SetAxisStyle("Drive Level (V)", "THD (%)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                AudAnalogBotChart.SetParametricData(1, lx.ToArray(), ly.ToArray());
                AudAnalogBotChart.ZoomExtents();

                _audAnalogSummary = "Stepped-Sine THD @ 1kHz 1V = " + lvlPts[lvlPts.Length - 1].ThdPercent.ToString("F4", CultureInfo.InvariantCulture) + "%";
                AudAnalogReadoutBox.Text = _audAnalogSummary + "\nLevel sweep verifies H2 ~ A^2 and H3 ~ A^3 scaling laws.";
            }
            else if (mode == 1)
            {
                ImdTestMode imdMode = (AudImdKindCombo != null && AudImdKindCombo.SelectedIndex == 1)
                    ? ImdTestMode.Ccif19k20k : ImdTestMode.Smpte60Hz7kHz;
                ImdAnalysisResult r = AudioLabEngine.AnalyzeImd(imdMode, 48000.0, a2, a3, slew);

                AudAnalogTopTitle.Text = imdMode == ImdTestMode.Smpte60Hz7kHz
                    ? "SMPTE IMD SPECTRUM (60 Hz + 7 kHz)"
                    : "CCIF / ITU-R TWIN-TONE IMD (19 kHz + 20 kHz)";
                AudAnalogTopChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dBc)", AxisTickStyle.Si, AxisTickStyle.Plain);
                AudAnalogTopChart.SetParametricData(0, r.FreqHz, r.MagDbc);
                AudAnalogTopChart.ZoomExtents();

                var zf = new List<double>(); var zm = new List<double>();
                double zMin = imdMode == ImdTestMode.Smpte60Hz7kHz ? 6500.0 : 500.0;
                double zMax = imdMode == ImdTestMode.Smpte60Hz7kHz ? 7500.0 : 22000.0;
                for (int i = 0; i < r.FreqHz.Length; i++)
                    if (r.FreqHz[i] >= zMin && r.FreqHz[i] <= zMax) { zf.Add(r.FreqHz[i]); zm.Add(r.MagDbc[i]); }
                AudAnalogBotTitle.Text = "IMD SIDEBAND / DIFFERENCE PRODUCT DETAIL";
                AudAnalogBotChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dBc)", AxisTickStyle.Si, AxisTickStyle.Plain);
                AudAnalogBotChart.SetParametricData(2, zf.ToArray(), zm.ToArray());
                AudAnalogBotChart.ZoomExtents();

                _audAnalogSummary = r.Summary;
                AudAnalogReadoutBox.Text = r.Summary + "\nSlew Rate Limit = " + slew.ToString("F2", CultureInfo.InvariantCulture) + " V/us";
            }
            else if (mode == 2)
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

                AudAnalogBotTitle.Text = "DIGITAL BILINEAR REALIZATION ERROR (dB)";
                AudAnalogBotChart.SetAxisStyle("Frequency (Hz)", "Error (dB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                AudAnalogBotChart.SetParametricData(2, logF, r.ErrorDb);
                AudAnalogBotChart.ZoomExtents();

                _audAnalogSummary = r.Summary;
                AudAnalogReadoutBox.Text = r.Summary;
            }
            else if (mode == 3)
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
                AudAnalogReadoutBox.Text = r.Summary;
            }
            else if (mode == 4) // THD+N Hockey Curve & Crosstalk / CMRR
            {
                ThdNLevelResult r = AudioLabAdvancedEngine.AnalyzeThdNHockeyAndCrosstalk(48000.0, noiseDb, a2, a3, strayPf, 0.25);
                var logF = new double[r.FreqHz.Length];
                for (int i = 0; i < logF.Length; i++) logF[i] = Math.Log10(r.FreqHz[i]);

                AudAnalogTopTitle.Text = "THD+N vs LEVEL ('HOCKEY CURVE', dB re Signal)";
                AudAnalogTopChart.SetAxisStyle("Drive Level (dBFS)", "THD+N (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                AudAnalogTopChart.SetParametricData(6, r.LevelsDbfs, r.ThdNDb);
                AudAnalogTopChart.ZoomExtents();

                AudAnalogBotTitle.Text = "■ CROSSTALK L->R (dB)   ■ BALANCED CMRR (dB)";
                AudAnalogBotChart.SetAxisStyle("Frequency (Hz)", "Rejection (dB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                AudAnalogBotChart.SetParametricData(0, logF, r.CrosstalkDb);
                AudAnalogBotChart.SetParametricData(2, logF, r.CmrrDb);
                AudAnalogBotChart.ZoomExtents();

                _audAnalogSummary = r.Summary;
                AudAnalogReadoutBox.Text = r.Summary
                    + "\nLow level: thermal noise dominates (-1 dB/dB slope).\nHigh level: soft-clipping knee causes vertical distortion surge.";
            }
            else // Class-AB Crossover vs Class-D PWM + Dead-Time + LC Filter
            {
                ClassAbVsClassDResult r = AudioLabAdvancedEngine.SimulateClassAbVsClassD(1000.0, 4.0, abDead, dDeadNs, 300.0);
                int showN = Math.Min(240, r.TimeSec.Length);
                var tSub = new double[showN];
                var abSub = new double[showN];
                var dSub = new double[showN];
                var refSub = new double[showN];
                for (int i = 0; i < showN; i++)
                {
                    tSub[i] = r.TimeSec[i];
                    abSub[i] = r.ClassAbOut[i];
                    dSub[i] = r.ClassDOut[i];
                    refSub[i] = r.IdealRef[i];
                }

                AudAnalogTopTitle.Text = "TIME: ■ Ideal  ■ Class-AB (Crossover Notch)  ■ Class-D (PWM+DeadTime+LC)";
                AudAnalogTopChart.SetAxisStyle("Time (s)", "Output Voltage (V)", AxisTickStyle.Time, AxisTickStyle.Plain);
                AudAnalogTopChart.SetParametricData(4, tSub, refSub);
                AudAnalogTopChart.SetParametricData(0, tSub, abSub);
                AudAnalogTopChart.SetParametricData(1, tSub, dSub);
                AudAnalogTopChart.ZoomExtents();

                AudAnalogBotTitle.Text = "OUTPUT SPECTRUM (dBc): ■ Class-AB  ■ Class-D";
                AudAnalogBotChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dBc)", AxisTickStyle.Si, AxisTickStyle.Plain);
                AudAnalogBotChart.SetParametricData(0, r.FreqHz, r.ClassAbSpecDbc);
                AudAnalogBotChart.SetParametricData(1, r.FreqHz, r.ClassDSpecDbc);
                AudAnalogBotChart.ZoomExtents();

                _audAnalogSummary = r.Summary;
                AudAnalogReadoutBox.Text = r.Summary
                    + "\nClass-AB shows odd-harmonic crossover notch at zero crossings.\nClass-D dead-time injects zero-crossing polarity step smoothed by 22uH/1.5uF LC filter.";
            }
        }

        // ==================================================================
        // 9C: ROOM ACOUSTICS (WATERFALL CSD, OCTAVE RT60, MODES, STIPA, AUTO-EQ)
        // ==================================================================
        private void OnAudRoomParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync) RunAudioRoomLab();
        }

        private void OnRunAudioRoomLab(object sender, RoutedEventArgs e)
        {
            _audRoomIr = null;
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
            double rmL = 5.2, rmW = 4.1, rmH = 2.8;
            double.TryParse(AudRt60TargetBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out rtTarget);
            double.TryParse(AudEssF1Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out f1);
            double.TryParse(AudEssF2Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out f2);
            double.TryParse(AudEssDurBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out essDur);
            double.TryParse(AudEssA2Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out a2);
            double.TryParse(AudEssA3Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out a3);
            double.TryParse(AudStiSnrBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out snrDb);
            if (AudRoomLBox != null) double.TryParse(AudRoomLBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out rmL);
            if (AudRoomWBox != null) double.TryParse(AudRoomWBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out rmW);
            if (AudRoomHBox != null) double.TryParse(AudRoomHBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out rmH);

            rtTarget = Math.Max(0.08, Math.Min(4.0, rtTarget));
            if (_audRoomIr == null)
            {
                _audRoomFs = 48000.0;
                int nIr = (int)Math.Round(Math.Min(2.0, rtTarget * 1.4) * _audRoomFs);
                _audRoomIr = new double[nIr];
                var rng = new Random(77);
                double decayTau = rtTarget / 6.907755;
                _audRoomIr[0] = 1.0;
                // Add early boundary reflection + diffuse exponential tail
                int r1 = (int)(0.008 * _audRoomFs);
                if (r1 < nIr) _audRoomIr[r1] = 0.42;
                for (int i = 1; i < nIr; i++)
                {
                    double t = i / _audRoomFs;
                    _audRoomIr[i] += (rng.NextDouble() * 2.0 - 1.0) * 0.14 * Math.Exp(-t / decayTau);
                }
            }

            _audRoomResult = RoomAcoustics.Analyze(_audRoomIr, _audRoomFs);
            _audAdvRoomResult = AudioLabAdvancedEngine.AnalyzeAdvancedRoom(_audRoomIr, _audRoomFs, rmL, rmW, rmH, snrDb);
            _audEssResult = AudioLabEngine.RunFarinaEssDeconvolution(48000.0, f1, f2, essDur, a2, a3, rtTarget);

            double m = SpeechIntelligibility.MFromSnr(snrDb);
            var mtf = new double[7][];
            for (int b = 0; b < 7; b++) { mtf[b] = new double[14]; for (int k = 0; k < 14; k++) mtf[b][k] = m; }
            _audStiResult = SpeechIntelligibility.Analyze(mtf);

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

            int viewIdx = AudRoomViewCombo != null ? Math.Max(0, AudRoomViewCombo.SelectedIndex) : 0;
            bool showHeatmap = viewIdx == 2;
            AudRoomBotChart.Visibility = showHeatmap ? Visibility.Collapsed : Visibility.Visible;
            if (AudRoomHeatmapChart != null) AudRoomHeatmapChart.Visibility = showHeatmap ? Visibility.Visible : Visibility.Collapsed;

            if (showHeatmap && AudRoomHeatmapChart != null)
            {
                if (AudRoomBotTitle != null) AudRoomBotTitle.Text = "3D WATERFALL / CUMULATIVE SPECTRAL DECAY (Time ms x Frequency Hz)";
                AudRoomHeatmapChart.SetAxisTitles("Decay Time (ms)", "Frequency (Hz)");
                AudRoomHeatmapChart.SetData(_audAdvRoomResult.CsdWaterfallDb, 0.0, _audAdvRoomResult.CsdTimeStepMs, 0.0, _audAdvRoomResult.CsdFreqStepHz);
                AudRoomHeatmapChart.SetColorRange(-75.0, 0.0);
                AudRoomHeatmapChart.ShowLegend(true);
                AudRoomHeatmapChart.FitToHome();
            }
            else
            {
                AudRoomBotChart.ClearAll();
                if (viewIdx == 1)
                {
                    if (AudRoomBotTitle != null) AudRoomBotTitle.Text = "ROOM IMPULSE RESPONSE h(t)";
                    int nShow = Math.Min(_audRoomIr.Length, 2400);
                    var it = new double[nShow]; var iy = new double[nShow];
                    for (int i = 0; i < nShow; i++) { it[i] = i / _audRoomFs; iy[i] = _audRoomIr[i]; }
                    AudRoomBotChart.SetAxisStyle("Time (s)", "h(t)", AxisTickStyle.Time, AxisTickStyle.Plain);
                    AudRoomBotChart.SetParametricData(2, it, iy);
                }
                else if (viewIdx == 3)
                {
                    if (AudRoomBotTitle != null) AudRoomBotTitle.Text = "KIRKEBY AUTO-EQ: ■ Room |H|  ■ Inverse EQ  ■ Corrected";
                    var logF = new double[_audAdvRoomResult.AutoEqFreqHz.Length];
                    for (int i = 0; i < logF.Length; i++) logF[i] = Math.Log10(_audAdvRoomResult.AutoEqFreqHz[i]);
                    AudRoomBotChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                    AudRoomBotChart.SetParametricData(0, logF, _audAdvRoomResult.RoomMagDb);
                    AudRoomBotChart.SetParametricData(4, logF, _audAdvRoomResult.AutoEqGainDb);
                    AudRoomBotChart.SetParametricData(2, logF, _audAdvRoomResult.CorrectedMagDb);
                }
                else
                {
                    if (AudRoomBotTitle != null) AudRoomBotTitle.Text = "FARINA ESS DECONVOLVED IR (t<0 Harmonics, t>=0 Linear IR)";
                    int stepEss = Math.Max(1, _audEssResult.TimeSec.Length / 1800);
                    var et = new List<double>(); var ey = new List<double>();
                    for (int i = 0; i < _audEssResult.TimeSec.Length; i += stepEss)
                    {
                        et.Add(_audEssResult.TimeSec[i]); ey.Add(_audEssResult.DeconvolvedDb[i]);
                    }
                    AudRoomBotChart.SetAxisStyle("Time rel. t0 (s)", "Deconvolved IR (dB)", AxisTickStyle.Time, AxisTickStyle.Plain);
                    AudRoomBotChart.SetParametricData(1, et.ToArray(), ey.ToArray());
                }
                AudRoomBotChart.ZoomExtents();
            }

            var sb = new StringBuilder();
            sb.AppendLine("=== ROOM ACOUSTICS (ISO 3382 / SCHROEDER EDC) ===");
            sb.AppendLine("EDT=" + (double.IsNaN(_audRoomResult.EdtSeconds) ? "-" : _audRoomResult.EdtSeconds.ToString("F3", CultureInfo.InvariantCulture) + "s")
                + " | RT60=" + (double.IsNaN(_audRoomResult.Rt60Seconds) ? "-" : _audRoomResult.Rt60Seconds.ToString("F3", CultureInfo.InvariantCulture) + "s")
                + " | C50=" + _audRoomResult.C50Db.ToString("F1", CultureInfo.InvariantCulture) + "dB | C80="
                + _audRoomResult.C80Db.ToString("F1", CultureInfo.InvariantCulture) + "dB");
            sb.Append("Oct RT60 (125..4k): ");
            for (int b = 0; b < _audAdvRoomResult.OctaveRt60Sec.Length; b++)
            {
                double v = _audAdvRoomResult.OctaveRt60Sec[b];
                sb.Append((b > 0 ? ", " : "") + (double.IsNaN(v) ? "-" : v.ToString("F2", CultureInfo.InvariantCulture) + "s"));
            }
            sb.AppendLine();
            sb.AppendLine("STI=" + _audStiResult.Sti.ToString("F3", CultureInfo.InvariantCulture) + " | STIPA=" + _audAdvRoomResult.Stipa.ToString("F3", CultureInfo.InvariantCulture)
                + " | Schroeder fS=" + _audAdvRoomResult.SchroederFreqHz.ToString("F0", CultureInfo.InvariantCulture) + " Hz");
            sb.Append("1st Room Modes: ");
            for (int i = 0; i < Math.Min(4, _audAdvRoomResult.Modes.Count); i++)
            {
                RoomModeEntry md = _audAdvRoomResult.Modes[i];
                sb.Append((i > 0 ? " | " : "") + "(" + md.P + "," + md.Q + "," + md.R + ") " + md.FreqHz.ToString("F1", CultureInfo.InvariantCulture) + "Hz " + md.Kind);
            }
            sb.AppendLine();
            sb.AppendLine("=== FARINA ESS DECONVOLUTION ===");
            sb.AppendLine(_audEssResult.Summary);
            AudRoomReadoutBox.Text = sb.ToString();
        }

        // ==================================================================
        // 9D: SPEAKER DRIVER (FULL T/S + Le + ENCLOSURE) & RUB/BUZZ QC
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
            double re = 6.4, fsDrv = 42.0, qms = 4.2, qes = 0.48, leMh = 0.45, addMass = 20.0, sdCm2 = 135.0, vbL = 22.0, fbHz = 38.0, portDia = 5.0;
            double.TryParse(AudTsReBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out re);
            double.TryParse(AudTsFsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fsDrv);
            double.TryParse(AudTsQmsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out qms);
            double.TryParse(AudTsQesBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out qes);
            if (AudTsLeBox != null) double.TryParse(AudTsLeBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out leMh);
            if (AudTsMassBox != null) double.TryParse(AudTsMassBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out addMass);
            if (AudTsSdBox != null) double.TryParse(AudTsSdBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out sdCm2);
            if (AudBoxVbBox != null) double.TryParse(AudBoxVbBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out vbL);
            if (AudBoxFbBox != null) double.TryParse(AudBoxFbBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fbHz);
            if (AudBoxPortDiaBox != null) double.TryParse(AudBoxPortDiaBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out portDia);

            re = Math.Max(1.0, re);
            fsDrv = Math.Max(15.0, Math.Min(500.0, fsDrv));
            qms = Math.Max(0.5, qms);
            qes = Math.Max(0.1, qes);

            const int nPts = 200;
            var fArr = new double[nPts];
            var zArr = new double[nPts];
            for (int i = 0; i < nPts; i++)
            {
                double f = 10.0 * Math.Pow(500.0 / 10.0, (double)i / (nPts - 1));
                fArr[i] = f;
                zArr[i] = ThieleSmallMath.DriverMagnitudeOhms(re, fsDrv, qms, qes, f);
            }
            _audTsResult = ThieleSmallMath.Identify(fArr, zArr, re);
            _audFullTsResult = AudioLabAdvancedEngine.AnalyzeFullSpeakerAndBox(re, fsDrv, qms, qes, leMh, addMass, sdCm2, vbL, fbHz, portDia);

            var logFullF = new double[_audFullTsResult.FreqHz.Length];
            for (int i = 0; i < logFullF.Length; i++) logFullF[i] = Math.Log10(_audFullTsResult.FreqHz[i]);

            int topView = AudSpkTopViewCombo != null ? Math.Max(0, AudSpkTopViewCombo.SelectedIndex) : 0;
            AudSpkTopChart.ClearAll();
            AudSpkTopChart.SetScatterMode(2, false);
            if (topView == 1)
            {
                AudSpkTopChart.SetAxisStyle("Frequency (Hz)", "Phase theta_Z (deg)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                AudSpkTopChart.SetParametricData(1, logFullF, _audFullTsResult.ZPhaseDeg);
                AudSpkTopChart.SetHorizontalGuides(new[] { 0.0 }, new[] { "0 deg" }, new[] { true });
            }
            else if (topView == 2)
            {
                AudSpkTopChart.SetAxisStyle("Frequency (Hz)", "Normalized SPL (dB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                AudSpkTopChart.SetParametricData(0, logFullF, _audFullTsResult.SealedSplDb);
                AudSpkTopChart.SetParametricData(2, logFullF, _audFullTsResult.BoxSplDb);
                AudSpkTopChart.SetHorizontalGuides(new[] { -3.01 }, new[] { "-3 dB" }, new[] { true });
            }
            else
            {
                double rSqrt = Math.Sqrt(re * _audTsResult.RmaxOhms);
                AudSpkTopChart.SetAxisStyle("Frequency (Hz)", "Impedance |Z| (Ohm)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                AudSpkTopChart.SetParametricData(0, logFullF, _audFullTsResult.ZMagOhms);
                AudSpkTopChart.SetParametricData(2, new[] { Math.Log10(_audTsResult.F1Hz), Math.Log10(_audTsResult.FsHz), Math.Log10(_audTsResult.F2Hz) },
                    new[] { rSqrt, _audTsResult.RmaxOhms, rSqrt });
                AudSpkTopChart.SetScatterMode(2, true);
                AudSpkTopChart.SetHorizontalGuides(new[] { re, rSqrt }, new[] { "Re", "sqrt(Re*Rmax)" }, new[] { false, true });
            }
            AudSpkTopChart.ZoomExtents();

            int dutUi = AudRbDutCombo != null ? Math.Max(0, AudRbDutCombo.SelectedIndex) : 0;
            // UI combo: 0=Buzz, 1=Clean, 2=Rub; RubAndBuzz core: 0=clean, 1=buzz, 2=rub
            int dutCore = dutUi == 0 ? 1 : (dutUi == 1 ? 0 : 2);
            RubBuzzPoint[] rbPts = RubAndBuzz.SweepFrequency(dutCore, 48000.0, 0.8, 100.0, 5000.0, 21, 24, 0.02, 10.0, 0.5, 0.2, 7, 48000, 1200);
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

            string dutName = dutUi == 2 ? "Rub (Coil Scrape)" : (dutUi == 1 ? "Clean (Healthy Cubic)" : "Buzz (Loose Part)");
            _audRbSummary = dutName + " worst >=7th harm = " + worstDb.ToString("F1", CultureInfo.InvariantCulture) + " dB re H1 @ " + worstHz.ToString("F0", CultureInfo.InvariantCulture) + " Hz";

            var sb = new StringBuilder();
            sb.AppendLine("=== THIELE-SMALL FULL ID (ADDED MASS + Le) ===");
            sb.AppendLine("Re=" + re.ToString("F2", CultureInfo.InvariantCulture) + " Ohm | Le=" + leMh.ToString("F2", CultureInfo.InvariantCulture)
                + " mH | fs=" + _audTsResult.FsHz.ToString("F1", CultureInfo.InvariantCulture) + " Hz (with mass: " + _audFullTsResult.FsMassHz.ToString("F1", CultureInfo.InvariantCulture) + " Hz)");
            sb.AppendLine("Qms=" + _audTsResult.Qms.ToString("F2", CultureInfo.InvariantCulture)
                + " | Qes=" + _audTsResult.Qes.ToString("F2", CultureInfo.InvariantCulture)
                + " | Qts=" + _audTsResult.Qts.ToString("F3", CultureInfo.InvariantCulture)
                + " | Cms=" + _audFullTsResult.CmsMmPerN.ToString("F3", CultureInfo.InvariantCulture) + " mm/N");
            sb.AppendLine(_audFullTsResult.Summary);
            sb.AppendLine("Ref Efficiency eta0=" + _audFullTsResult.Eta0Percent.ToString("F3", CultureInfo.InvariantCulture) + "%");
            sb.AppendLine();
            sb.AppendLine("=== RUB & BUZZ PRODUCTION LINE QC ===");
            sb.AppendLine(_audRbSummary);
            AudSpkReadoutBox.Text = sb.ToString();
        }

        // ==================================================================
        // 9E: DIGITAL AUDIO (DITHER, COMP, STEREO, J-TEST/ASRC, NLMS, PDM/I2S)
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

            if (mode == 0)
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

                var zf = new List<double>(); var zt = new List<double>(); var zs = new List<double>();
                for (int i = 0; i < _audDithResult.FreqHz.Length; i++)
                {
                    if (_audDithResult.FreqHz[i] <= 6000.0)
                    {
                        zf.Add(_audDithResult.FreqHz[i]); zt.Add(_audDithResult.TruncatedSpecDbfs[i]); zs.Add(_audDithResult.NoiseShapedSpecDbfs[i]);
                    }
                }
                AudDigBotTitle.Text = "IN-BAND 0..6 kHz ZOOM: TRUNCATION SPURS vs NOISE-SHAPED FLOOR";
                AudDigBotChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dBFS)", AxisTickStyle.Si, AxisTickStyle.Plain);
                AudDigBotChart.SetParametricData(0, zf.ToArray(), zt.ToArray());
                AudDigBotChart.SetParametricData(2, zf.ToArray(), zs.ToArray());
                AudDigBotChart.ZoomExtents();

                _audDigitalSummary = _audDithResult.Summary;
                AudDigReadoutBox.Text = _audDithResult.Summary
                    + "\n\nTruncated SNR=" + _audDithResult.TruncSnrDb.ToString("F2", CultureInfo.InvariantCulture) + " dB (THD=" + _audDithResult.TruncThdPercent.ToString("F2", CultureInfo.InvariantCulture) + "%)"
                    + "\nTPDF Dither SNR=" + _audDithResult.TpdfSnrDb.ToString("F2", CultureInfo.InvariantCulture) + " dB (THD=" + _audDithResult.TpdfThdPercent.ToString("F2", CultureInfo.InvariantCulture) + "%)"
                    + "\nNoise-Shaped A-Weighted SNR=" + _audDithResult.ShapedAWeightedSnrDb.ToString("F2", CultureInfo.InvariantCulture) + " dB";
            }
            else if (mode == 1)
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
                AudDigTopChart.SetParametricData(4, _audCompResult.StaticInDbfs, _audCompResult.StaticInDbfs);
                AudDigTopChart.SetParametricData(2, _audCompResult.StaticInDbfs, _audCompResult.StaticOutDbfs);
                AudDigTopChart.ZoomExtents();

                AudDigBotTitle.Text = "TRANSIENT BURST BALLISTICS: ■ Input  ■ Output  ■ Gain Reduction (dB)";
                AudDigBotChart.SetAxisStyle("Time (s)", "Level / GR (dB)", AxisTickStyle.Time, AxisTickStyle.Plain);
                AudDigBotChart.SetParametricData(0, _audCompResult.TimeSec, _audCompResult.InputEnvDbfs);
                AudDigBotChart.SetParametricData(2, _audCompResult.TimeSec, _audCompResult.OutputEnvDbfs);
                AudDigBotChart.SetParametricData(6, _audCompResult.TimeSec, _audCompResult.GainReductionDb);
                AudDigBotChart.ZoomExtents();

                _audDigitalSummary = _audCompResult.Summary;
                AudDigReadoutBox.Text = _audCompResult.Summary;
            }
            else if (mode == 2)
            {
                double phaseDeg = 45.0;
                double.TryParse(AudStereoPhaseBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out phaseDeg);
                double phRad = phaseDeg * Math.PI / 180.0;

                const int n = 4096;
                var l = new double[n]; var r = new double[n];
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

                const int nSub = 600;
                var ts = new double[nSub]; var mid = new double[nSub]; var side = new double[nSub];
                const double invSq2 = 0.7071067811865475;
                for (int i = 0; i < nSub; i++) { ts[i] = i / 48000.0; mid[i] = (l[i] + r[i]) * invSq2; side[i] = (l[i] - r[i]) * invSq2; }
                AudDigBotTitle.Text = "MID (L+R)/sqrt(2) vs SIDE (L-R)/sqrt(2) WAVEFORMS";
                AudDigBotChart.SetAxisStyle("Time (s)", "Amplitude", AxisTickStyle.Time, AxisTickStyle.Plain);
                AudDigBotChart.SetParametricData(2, ts, mid);
                AudDigBotChart.SetParametricData(0, ts, side);
                AudDigBotChart.ZoomExtents();

                _audDigitalSummary = sr.Summary;
                AudDigReadoutBox.Text = sr.Summary + "\nPhase Shift = " + phaseDeg.ToString("F1", CultureInfo.InvariantCulture) + " deg";
            }
            else if (mode == 3) // Dunn J-Test Jitter + ASRC 44.1->48k + Clock Drift
            {
                double jitPs = 120.0, driftPpm = 50.0;
                if (AudJitterPsBox != null) double.TryParse(AudJitterPsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out jitPs);
                if (AudDriftPpmBox != null) double.TryParse(AudDriftPpmBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out driftPpm);

                JitterAsrcResult jr = AudioLabAdvancedEngine.SimulateJTestAndAsrc(jitPs, driftPpm);
                var zf = new List<double>(); var zm = new List<double>();
                for (int i = 0; i < jr.JTestFreqHz.Length; i++)
                {
                    if (jr.JTestFreqHz[i] >= 9000.0 && jr.JTestFreqHz[i] <= 15000.0)
                    { zf.Add(jr.JTestFreqHz[i]); zm.Add(jr.JTestSpecDbc[i]); }
                }
                AudDigTopTitle.Text = "DUNN J-TEST SPECTRUM AROUND fs/4 (12 kHz +/- 3 kHz Jitter Sidebands)";
                AudDigTopChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dBc)", AxisTickStyle.Si, AxisTickStyle.Plain);
                AudDigTopChart.SetParametricData(6, zf.ToArray(), zm.ToArray());
                AudDigTopChart.ZoomExtents();

                AudDigBotTitle.Text = "ASRC 44.1 kHz -> 48 kHz (19 kHz Tone Image Suppression)";
                AudDigBotChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dBc)", AxisTickStyle.Si, AxisTickStyle.Plain);
                AudDigBotChart.SetParametricData(1, jr.AsrcFreqHz, jr.AsrcSpecDb);
                AudDigBotChart.ZoomExtents();

                _audDigitalSummary = jr.Summary;
                AudDigReadoutBox.Text = jr.Summary
                    + "\nJ-Test excites 250 Hz (fs/192) LSB toggles to expose DAC/SPDIF clock sidebands at 12 kHz +/- k*250 Hz.";
            }
            else if (mode == 4) // NLMS Adaptive ANC/AEC
            {
                double mu = 0.35; int taps = 32;
                if (AudNlmsMuBox != null) double.TryParse(AudNlmsMuBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out mu);
                if (AudNlmsTapsBox != null) int.TryParse(AudNlmsTapsBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out taps);

                AdaptiveFilterResult ar = AudioLabAdvancedEngine.SimulateAdaptiveNlms(16000.0, mu, taps);
                AudDigTopTitle.Text = "NLMS ADAPTIVE CONVERGENCE LEARNING CURVE (MSE dB vs Time)";
                AudDigTopChart.SetAxisStyle("Time (s)", "Residual MSE (dB)", AxisTickStyle.Time, AxisTickStyle.Plain);
                AudDigTopChart.SetParametricData(2, ar.TimeSec, ar.MseCurveDb);
                AudDigTopChart.ZoomExtents();

                int showN = Math.Min(800, ar.TimeSec.Length);
                var ts = new double[showN]; var pri = new double[showN]; var err = new double[showN];
                for (int i = 0; i < showN; i++) { ts[i] = ar.TimeSec[i]; pri[i] = ar.PrimaryPlusNoise[i]; err[i] = ar.ResidualError[i]; }
                AudDigBotTitle.Text = "ANC/AEC WAVEFORM: ■ Primary Noise/Echo  ■ Residual Cancelled Error";
                AudDigBotChart.SetAxisStyle("Time (s)", "Amplitude", AxisTickStyle.Time, AxisTickStyle.Plain);
                AudDigBotChart.SetParametricData(0, ts, pri);
                AudDigBotChart.SetParametricData(1, ts, err);
                AudDigBotChart.ZoomExtents();

                _audDigitalSummary = ar.Summary;
                AudDigReadoutBox.Text = ar.Summary;
            }
            else // PDM MEMS (CIC4+HB) + Real I2sDecoder Bus-to-Audio Bridge
            {
                bool philips = AudI2sFmtCombo == null || AudI2sFmtCombo.SelectedIndex == 0;
                DigitalAudioBusResult br = AudioLabAdvancedEngine.SimulatePdmAndI2sAudioBridge(philips);

                AudDigTopTitle.Text = "PDM MEMS MIC (3.072 MHz Sigma-Delta -> CIC4 -> HB -> 48 kHz Spectrum)";
                AudDigTopChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dBc)", AxisTickStyle.Si, AxisTickStyle.Plain);
                AudDigTopChart.SetParametricData(1, br.PdmFreqHz, br.PdmSpecDbfs);
                AudDigTopChart.ZoomExtents();

                int showI2s = Math.Min(160, br.I2sTimeSec.Length);
                var it = new double[showI2s]; var il = new double[showI2s]; var ir = new double[showI2s];
                for (int i = 0; i < showI2s; i++) { it[i] = br.I2sTimeSec[i]; il[i] = br.I2sLeftPcm[i]; ir[i] = br.I2sRightPcm[i]; }
                AudDigBotTitle.Text = "CORE I2S DECODER -> STEREO PCM AUDIO (■ Left  ■ Right)";
                AudDigBotChart.SetAxisStyle("Time (s)", "Decoded PCM", AxisTickStyle.Time, AxisTickStyle.Plain);
                AudDigBotChart.SetParametricData(2, it, il);
                AudDigBotChart.SetParametricData(0, it, ir);
                AudDigBotChart.ZoomExtents();

                _audDigitalSummary = br.Summary;
                AudDigReadoutBox.Text = br.Summary
                    + "\nDecoded via Core/Signals/Decoders/I2sDecoder from synthesized 3-wire SCK/WS/SD logic frames.";
            }
        }

        private void AppendAudioLabHtmlSection(StringBuilder sb)
        {
            if (_audSigMetrics != null)
                sb.AppendLine("[Audio Level/THD+N] " + WebUtility.HtmlEncode(_audSigMetrics.Summary));
            if (_audExtDiag != null)
                sb.AppendLine("[Audio Extended] " + WebUtility.HtmlEncode(_audExtDiag.Summary));
            if (_audLufsResult != null)
                sb.AppendLine("[Audio BS.1770-5] LUFS=" + _audLufsResult.IntegratedLufs.ToString("F2", CultureInfo.InvariantCulture)
                    + " | TruePeak=" + _audLufsResult.TruePeakDbtp.ToString("F2", CultureInfo.InvariantCulture) + " dBTP");
            if (!string.IsNullOrEmpty(_audAnalogSummary))
                sb.AppendLine("[Audio Analog] " + WebUtility.HtmlEncode(_audAnalogSummary));
            if (_audEssResult != null)
                sb.AppendLine("[Audio Room/ESS] " + WebUtility.HtmlEncode(_audEssResult.Summary));
            if (_audAdvRoomResult != null)
                sb.AppendLine("[Audio Room Adv] " + WebUtility.HtmlEncode(_audAdvRoomResult.Summary));
            if (_audFullTsResult != null)
                sb.AppendLine("[Speaker Full T/S] " + WebUtility.HtmlEncode(_audFullTsResult.Summary));
            if (!string.IsNullOrEmpty(_audRbSummary))
                sb.AppendLine("[Speaker Rub/Buzz] " + WebUtility.HtmlEncode(_audRbSummary));
            if (!string.IsNullOrEmpty(_audDigitalSummary))
                sb.AppendLine("[Digital Audio/Bus] " + WebUtility.HtmlEncode(_audDigitalSummary));
        }
    }
}
