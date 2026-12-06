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
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Audio;
using Enf.OcsFFT.Core.Calibration;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;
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
        private volatile bool _audMicStopRequested;
        private WaveInMicrophone _activeAudMic;
        private volatile bool _audPlayStopRequested;
        private volatile bool _audDacBusy;
        private long _audDacGeneration;
        private int _audDacActiveCh = -1;
        private readonly object _audDacGate = new object();
        private bool _audBufIsVolts;
        private double[] _audCalOffsets = new double[0];

        // ---- Digital Mixer state (9F) ----
        private double[] _mixCh2WavL;
        private double[] _mixCh2WavR;
        private double _mixCh2Fs = 48000.0;
        private MixerProcessResult _mixLastResult;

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

        private void InitializeAudioLabCharts()
        {
            if (AudOctChart == null) return;
            SetupChart(AudOctChart, "Frequency (Hz)", "Band Level (dB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            SetupChart(AudTimeChart, "Time (s)", "Amplitude (FS)", AxisTickStyle.Time, AxisTickStyle.Plain);
            SetupChart(AudAnalogTopChart, "Frequency (Hz)", "Level (dB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            SetupChart(AudAnalogBotChart, "Frequency (Hz)", "Phase / Level", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            SetupChart(AudRoomTopChart, "Time (s)", "EDC (dB)", AxisTickStyle.Time, AxisTickStyle.Plain);
            SetupChart(AudRoomBotChart, "Time (s)", "Normalized IR (dB)", AxisTickStyle.Time, AxisTickStyle.Plain);
            SetupChart(AudSpkTopChart, "Frequency (Hz)", "Impedance |Z| (Ohm)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            SetupChart(AudSpkBotChart, "Frequency (Hz)", "Harmonics >=7th (dB re H1)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            SetupChart(AudDigTopChart, "Frequency (Hz)", "Magnitude (dBFS)", AxisTickStyle.Si, AxisTickStyle.Plain);
            SetupChart(AudDigBotChart, "Time / Input", "Amplitude / Output", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(AudMixTopChart, "Time (s)", "Amplitude (FS)", AxisTickStyle.Time, AxisTickStyle.Plain);
            SetupChart(AudMixBotChart, "Frequency (Hz)", "Magnitude (dBFS)", AxisTickStyle.Si, AxisTickStyle.Plain);
            SetupChart(AudAncTopChart, "Time (s)", "Amplitude (FS)", AxisTickStyle.Time, AxisTickStyle.Plain);
            SetupChart(AudAncBotChart, "Frequency (Hz)", "Magnitude (dBFS)", AxisTickStyle.Si, AxisTickStyle.Plain);

            AudTimeChart.CursorMoved += delegate { UpdateCursorReadout(AudTimeChart, AudTimeCursorReadout, true); };
        }

        private void StopAudioLabResources()
        {
            _audMicStopRequested = true;
            _audPlayStopRequested = true;
            Interlocked.Increment(ref _audDacGeneration);
            int chToStop = _audDacActiveCh;
            _audDacActiveCh = -1;
            if (chToStop >= 0)
            {
                EnfDevice board = BoardSession.Device;
                if (board != null)
                {
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        lock (_audDacGate)
                        {
                            string stopResult;
                            StopSharedDspDacOutput(board, chToStop, _audioDacLease, out stopResult);
                        }
                    });
                }
            }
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
            AnnounceSim("Tab 9A Audio FFT / BS.1770 / Octave simulated");
        }

        private void EnsureSyntheticAudioBuffer()
        {
            double fs = 48000.0;
            if (AudFsBox != null)
                double.TryParse(AudFsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fs);
            if (!(fs >= 8000.0 && fs <= 192000.0)) fs = 48000.0;
            // Never overwrite an imported waveform with a demo tone and
            // never relabel its native sample rate without resampling.
            if (_audBufL != null && _audBufL.Length > 0) return;
            _audBufFs = fs;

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
            _audBufIsVolts = false;
        }

        private void RunAudioSpectrumLab()
        {
            if (AudOctChart == null) return;
            EnsureSyntheticAudioBuffer();
            if (_audBufL == null || _audBufL.Length < 64)
            {
                _audSigMetrics = null;
                if (AudSrcStatusText != null) AudSrcStatusText.Text =
                    "Insufficient samples for audio FFT: need ≥64; source preserved (no synthetic fallback).";
                return;
            }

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
            _audCalOffsets = calOffsets;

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
            AudOctChart.SetAxisStyle("Frequency (Hz)", _audBufIsVolts ? "Band Level (dBV)" : "Band Level (dBFS)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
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

        // Common 9A/9G CSV contract: one numeric amplitude per row, or
        // timestamp seconds + amplitude. Never interpret the time column
        // as a waveform. A timestamped file supplies its own clock.
        private static double[] ReadAudioCsv(string text, double fallbackFs, out double fs)
        {
            fs = fallbackFs;

            var samples = new List<double>();
            var times = new List<double>();
            bool? stamped = null;
            string[] rows = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < rows.Length; i++)
            {
                string row = rows[i].Trim();
                if (row.Length == 0 || row.StartsWith("#")) continue;
                string[] cols = row.Split(new[] { ',', ';', '\t' }, StringSplitOptions.None);
                double amplitude;
                if (cols.Length != 1 && cols.Length != 2)
                    throw new FormatException("CSV line " + (i + 1) + ": expected amplitude or time,amplitude.");
                if (!double.TryParse(cols[cols.Length-1].Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out amplitude))
                {
                    if (samples.Count == 0 && row.IndexOf("amplitude", StringComparison.OrdinalIgnoreCase) >= 0)
                        continue; // optional named header
                    throw new FormatException("CSV line " + (i + 1) + ": invalid amplitude.");
                }
                if (double.IsNaN(amplitude) || double.IsInfinity(amplitude))
                    throw new FormatException("CSV line " + (i + 1) + ": non-finite amplitude.");
                bool hasTime = cols.Length == 2;
                if (stamped.HasValue && stamped.Value != hasTime)
                    throw new FormatException("CSV cannot mix timestamped and single-column rows.");
                stamped = hasTime;
                if (hasTime)
                {
                    double t;
                    if (!double.TryParse(cols[0].Trim(), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out t) || double.IsInfinity(t) || double.IsNaN(t)
                        || (times.Count > 0 && t <= times[times.Count - 1]))
                        throw new FormatException("CSV line " + (i + 1) + ": timestamp must increase in seconds.");
                    times.Add(t);
                }
                samples.Add(amplitude);
            }
            if (samples.Count < 64) throw new FormatException("CSV needs at least 64 real samples for audio FFT/ANC.");
            if (stamped != true && (!(fs > 0) || double.IsNaN(fs) || double.IsInfinity(fs)))
                throw new FormatException("CSV without timestamps needs a finite positive Fs.");
            if (stamped == true)
            {
                double dt = (times[times.Count-1]-times[0])/(times.Count-1);
                for (int i = 1; i < times.Count; i++)
                    if (Math.Abs((times[i]-times[i-1])/dt - 1.0) > 0.001)
                        throw new FormatException("CSV has nonuniform timestamps (>0.1%); resampling is required.");
                fs = 1.0/dt;
            }
            return samples.ToArray();
        }

        private void OnLoadAudioWav(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Load Standard Audio / Capture File (.wav, .enfcap, .csv)",
                Filter = "All Audio/Capture (*.wav;*.enfcap;*.csv)|*.wav;*.enfcap;*.csv|WAV Audio (*.wav)|*.wav|ENF Capture (*.enfcap)|*.enfcap|CSV Waveform (*.csv)|*.csv"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                string ext = IOPath.GetExtension(dlg.FileName).ToLowerInvariant();
                if (ext == ".enfcap")
                {
                    CaptureData cap = CaptureFile.Load(dlg.FileName);
                    if (cap == null || cap.Samples == null || cap.Samples.Length == 0)
                        throw new InvalidOperationException("Capture file contains no samples.");
                    _audBufFs = cap.SampleRateHz > 0 ? cap.SampleRateHz : 48000.0;
                    _audBufL = (double[])cap.Samples.Clone();
                    _audBufIsVolts = true;
                    _audBufR = null;
                    if (AudSrcStatusText != null)
                        AudSrcStatusText.Text = "ENFCAP: " + IOPath.GetFileName(dlg.FileName) + " (" + _audBufL.Length + " smp @ " + _audBufFs.ToString("F0", CultureInfo.InvariantCulture) + " Hz)";
                }
                else if (ext == ".csv")
                {
                    double configuredFs;
                    double.TryParse(AudFsBox.Text.Trim(), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out configuredFs);
                    double csvFs;
                    double[] samples = ReadAudioCsv(File.ReadAllText(dlg.FileName), configuredFs, out csvFs);
                    _audBufL = samples; _audBufR = null;
                    _audBufFs = csvFs; _audBufIsVolts = true;
                    if (AudSrcStatusText != null)
                        AudSrcStatusText.Text = "CSV: " + IOPath.GetFileName(dlg.FileName)
                            + " (" + samples.Length + " smp @ " + csvFs.ToString("F0", CultureInfo.InvariantCulture) + " Hz)";
                }
                else
                {
                    WavData wav = WavFile.Read(dlg.FileName);
                    _audBufFs = wav.SampleRateHz;
                    _audBufL = wav.Channels[0];
                    _audBufR = wav.ChannelCount > 1 ? wav.Channels[1] : null;
                    _audBufIsVolts = false;
                    if (AudSrcStatusText != null)
                        AudSrcStatusText.Text = "WAV: " + IOPath.GetFileName(dlg.FileName) + " (" + wav.ChannelCount + "ch, " + wav.BitsPerSample + "-bit, " + wav.SampleCount + " smp)";
                }
                if (AudFsBox != null) AudFsBox.Text = _audBufFs.ToString("F0", CultureInfo.InvariantCulture);
                RunAudioSpectrumLab();
                AnnounceSim("Audio file loaded: " + IOPath.GetFileName(dlg.FileName));
            }
            catch (Exception ex) { GlobalHintText.Text = "Audio load failed: " + ex.Message; }
        }

        private void OnSaveAudioWav(object sender, RoutedEventArgs e)
        {
            EnsureSyntheticAudioBuffer();
            if (_audBufL == null || _audBufL.Length == 0) return;
            var dlg = new SaveFileDialog
            {
                Title = "Export Audio Buffer (WAV / ENFCAP / CSV)",
                Filter = "24-bit Studio PCM WAV (*.wav)|*.wav|32-bit IEEE Float WAV (*.wav)|*.wav|16-bit PCM WAV (*.wav)|*.wav|ENF Capture (*.enfcap)|*.enfcap|CSV Waveform (*.csv)|*.csv",
                DefaultExt = ".wav",
                FileName = "dsplab_audio.wav"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                string ext = IOPath.GetExtension(dlg.FileName).ToLowerInvariant();
                if (ext == ".enfcap")
                {
                    CaptureFile.Save(dlg.FileName, new CaptureData
                    {
                        SampleRateHz = _audBufFs,
                        Samples = (double[])_audBufL.Clone(),
                        CreatedUtc = DateTime.UtcNow,
                        SourceType = "DSP Lab Audio"
                    });
                    GlobalHintText.Text = "Saved ENFCAP -> " + IOPath.GetFileName(dlg.FileName);
                }
                else if (ext == ".csv")
                {
                    var sb = new StringBuilder();
                    sb.AppendLine("sample_idx,time_s,left_fs,right_fs");
                    for (int i = 0; i < _audBufL.Length; i++)
                    {
                        double rVal = (_audBufR != null && i < _audBufR.Length) ? _audBufR[i] : _audBufL[i];
                        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0},{1:G9},{2:G9},{3:G9}",
                            i, i / _audBufFs, _audBufL[i], rVal));
                    }
                    File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8);
                    GlobalHintText.Text = "Saved Audio CSV -> " + IOPath.GetFileName(dlg.FileName);
                }
                else
                {
                    WavDepth depth = dlg.FilterIndex == 2 ? WavDepth.Float32 : (dlg.FilterIndex == 3 ? WavDepth.Pcm16 : WavDepth.Pcm24);
                    double[][] chans = (_audBufR != null && _audBufR.Length == _audBufL.Length)
                        ? new[] { _audBufL, _audBufR }
                        : new[] { _audBufL };
                    WavFile.Write(dlg.FileName, chans, _audBufFs, depth);
                    GlobalHintText.Text = "Saved WAV (" + depth + ", " + chans.Length + "ch) -> " + IOPath.GetFileName(dlg.FileName);
                }
            }
            catch (Exception ex) { GlobalHintText.Text = "Audio save failed: " + ex.Message; }
        }

        private double ReadRequestedMicDurationSeconds()
        {
            double val = 2.0;
            if (AudMicDurBox != null)
                double.TryParse(AudMicDurBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out val);
            bool isMs = AudMicUnitCombo != null && AudMicUnitCombo.SelectedIndex == 1;
            double sec = isMs ? (val * 0.001) : val;
            if (double.IsNaN(sec) || double.IsInfinity(sec) || sec < 0.05) sec = 0.05;
            if (sec > 30.0) sec = 30.0;
            return sec;
        }

        private void OnCaptureAudioMic(object sender, RoutedEventArgs e)
        {
            if (!EnsureAnalogHardwareAccess("Microphone recording")) return;
            if (_audMicBusy) return;
            double durSec = ReadRequestedMicDurationSeconds();
            int fs = 48000;
            int targetSamples = Math.Max(2400, (int)Math.Round(durSec * fs));
            int ringCap = Math.Max(96000, targetSamples + fs);

            _audMicBusy = true;
            _audMicStopRequested = false;
            if (AudMicBtn != null) AudMicBtn.IsEnabled = false;
            if (AudMicStopBtn != null) AudMicStopBtn.IsEnabled = true;
            if (AudSrcStatusText != null)
                AudSrcStatusText.Text = string.Format(CultureInfo.InvariantCulture, "Recording live PC microphone ({0:0.###} s @ 48 kHz)…", durSec);

            ThreadPool.QueueUserWorkItem(delegate
            {
                double[] captured = null;
                string err = null;
                try
                {
                    using (var mic = new WaveInMicrophone(fs, 1, 480, ringCap))
                    {
                        _activeAudMic = mic;
                        if (!mic.TryOpen()) err = mic.OpenError ?? "Microphone unavailable.";
                        else
                        {
                            int totalMs = Math.Max(60, (int)Math.Round(durSec * 1000.0) + 60);
                            int elapsed = 0;
                            while (elapsed < totalMs && !_audMicStopRequested)
                            {
                                int step = Math.Min(100, totalMs - elapsed);
                                Thread.Sleep(step);
                                elapsed += step;
                                int eMs = elapsed;
                                Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    if (_audMicBusy && AudSrcStatusText != null)
                                        AudSrcStatusText.Text = string.Format(CultureInfo.InvariantCulture,
                                            "Recording mic: {0:F2} / {1:F2} s @ 48 kHz…", eMs * 0.001, durSec);
                                }));
                            }
                            int want = _audMicStopRequested ? Math.Max(256, (int)Math.Round((elapsed * 0.001) * fs)) : targetSamples;
                            captured = mic.ReadLatest(want);
                        }
                        _activeAudMic = null;
                    }
                }
                catch (Exception ex) { err = ex.Message; }

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _audMicBusy = false;
                    if (AudMicBtn != null) AudMicBtn.IsEnabled = true;
                    if (AudMicStopBtn != null) AudMicStopBtn.IsEnabled = false;
                    if (err != null || captured == null || captured.Length < 128)
                    {
                        if (AudSrcStatusText != null) AudSrcStatusText.Text = "Mic capture skipped: " + (err ?? "no samples recorded");
                        return;
                    }
                    _audBufFs = fs;
                    _audBufL = captured;
                    _audBufR = null;
                    if (AudFsBox != null) AudFsBox.Text = "48000";
                    double recSec = (double)captured.Length / fs;
                    if (AudSrcStatusText != null)
                        AudSrcStatusText.Text = string.Format(CultureInfo.InvariantCulture,
                            "Mic Captured: {0} samples ({1:F2} s @ 48 kHz)", captured.Length, recSec);
                    RunAudioSpectrumLab();
                    AnnounceSim(string.Format(CultureInfo.InvariantCulture, "Mic recorded {0:F2} s -> Audio Lab analyzed", recSec));
                }));
            });
        }

        private void OnStopAudioMic(object sender, RoutedEventArgs e)
        {
            _audMicStopRequested = true;
        }

        private void OnPullAudioScopeCh1(object sender, RoutedEventArgs e) { PullScopeIntoAudio(0, false); }
        private void OnPullAudioScopeCh2(object sender, RoutedEventArgs e) { PullScopeIntoAudio(1, false); }
        private void OnPullAudioScopeStereo(object sender, RoutedEventArgs e) { PullScopeIntoAudio(0, true); }

        private void PullScopeIntoAudio(int chIndex, bool stereo)
        {
            ScopeTapRunHeader hdr = ScopeTapHub.Current;
            if (hdr == null || !hdr.Running || !(hdr.SampleRateHz > 0)
                || chIndex < 0 || chIndex >= ScopeTapHub.Channels.Length
                || (stereo && (hdr.Channels < 2 || ScopeTapHub.Channels.Length < 2)))
            {
                if (AudSrcStatusText != null) AudSrcStatusText.Text = "Audio Scope pull refused: running channels and real sample clock required.";
                return;
            }
            double fs = hdr.SampleRateHz;
            if (stereo)
            {
                double[] leftRaw, rightRaw;
                if (!TrySnapshotDspScopeDualChannels(hdr, 0, 1, 32768, out leftRaw, out rightRaw)
                    || leftRaw.Length < 64 || rightRaw.Length < 64)
                {
                    _audBufL = _audBufR = null;
                    if (AudSrcStatusText != null)
                        AudSrcStatusText.Text = "Stereo refused: CH1/CH2 software windows, position or epoch differ; no mono fallback. Physical synchrony also unverified.";
                    return;
                }
                _audBufL = RemoveDcOnly(leftRaw);
                _audBufR = RemoveDcOnly(rightRaw);
            }
            else
            {
                double[] leftRaw;
                if (!TrySnapshotDspScopeChannel(hdr, chIndex, 32768, out leftRaw) || leftRaw.Length < 64)
                {
                    if (AudSrcStatusText != null) AudSrcStatusText.Text = "Audio Scope pull refused: no valid current-run samples.";
                    return;
                }
                _audBufL = RemoveDcOnly(leftRaw);
                _audBufR = null;
            }

            _audBufIsVolts = true;
            _audBufFs = fs;
            if (AudFsBox != null) AudFsBox.Text = fs.ToString("0.###", CultureInfo.InvariantCulture);
            string tag = stereo ? "Scope Stereo (CH1+CH2, V_AC)" : ("Scope CH" + (chIndex + 1) + " (V_AC)");
            string rateWarn = fs > 192000.0 ? " (high-rate scope stream; audio THD/SINAD covers 20 Hz..20 kHz)" : "";
            if (AudSrcStatusText != null)
                AudSrcStatusText.Text = tag + ": " + _audBufL.Length + " samples @ " + FormatSiValue(fs, "Hz") + rateWarn;
            RunAudioSpectrumLab();
            AnnounceSim("Captured " + tag + " (" + _audBufL.Length + " samples) into Audio Lab" + rateWarn);
        }

        private static double[] RemoveDcOnly(double[] x)
        {
            double mean = 0.0;
            for (int i = 0; i < x.Length; i++) mean += x[i];
            mean /= Math.Max(1, x.Length);
            var y = new double[x.Length];
            for (int i = 0; i < x.Length; i++) y[i] = x[i] - mean;
            return y;
        }

        private void OnPlayAudioBuffer(object sender, RoutedEventArgs e)
        {
            EnsureSyntheticAudioBuffer();
            PlayAudioArrays(_audBufL, _audBufR, _audBufFs, "Audio Lab buffer");
        }

        private void OnStopAudioPlayback(object sender, RoutedEventArgs e)
        {
            _audPlayStopRequested = true;
            GlobalHintText.Text = "Stopping audio speaker playback…";
        }

        private void PlayAudioArrays(double[] left, double[] right, double fs, string label)
        {
            if (_audioPlaying) { GlobalHintText.Text = "Audio playback already in progress…"; return; }
            if (left == null || left.Length == 0) return;

            int n = Math.Min(left.Length, (int)Math.Max(256, fs * 30.0));
            double commonPeak = 0.0;
            for (int i = 0; i < n; i++)
            {
                if (Math.Abs(left[i]) > commonPeak) commonPeak = Math.Abs(left[i]);
                if (right != null && i < right.Length && Math.Abs(right[i]) > commonPeak) commonPeak = Math.Abs(right[i]);
            }
            double commonGain = commonPeak > 1.0 ? (0.9 / commonPeak) : 1.0;

            var lVolts = new double[n];
            var rVolts = new double[n];
            for (int i = 0; i < n; i++)
            {
                lVolts[i] = left[i] * commonGain * 5.0;
                rVolts[i] = (right != null && i < right.Length) ? (right[i] * commonGain * 5.0) : lVolts[i];
            }
            if (!TryAcquireSharedSpeakerOutput())
            {
                GlobalHintText.Text = "Speaker output is busy in the sibling DSP Lab; wait for playback to finish.";
                return;
            }
            _audioPlaying = true;
            _audPlayStopRequested = false;
            if (AudPlayBtn != null) AudPlayBtn.IsEnabled = false;
            if (AudStopPlayBtn != null) AudStopPlayBtn.IsEnabled = true;
            GlobalHintText.Text = string.Format(CultureInfo.InvariantCulture,
                "Playing {0} ({1:F2} s @ {2:F0} Hz) via PC speaker…", label, n / fs, fs);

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
                            int pos = 0;
                            int chunk = (int)Math.Max(1024, Math.Min(32768, fs * 0.2));
                            while (pos < n && !_audPlayStopRequested)
                            {
                                int take = Math.Min(chunk, n - pos);
                                var subL = new double[take];
                                var subR = new double[take];
                                Array.Copy(lVolts, pos, subL, 0, take);
                                Array.Copy(rVolts, pos, subR, 0, take);
                                engine.WriteChunk(subL, subR);
                                pos += take;
                                Thread.Sleep(Math.Max(20, (int)(900.0 * take / fs)));
                            }
                            if (!_audPlayStopRequested)
                            {
                                engine.Flush();
                                Thread.Sleep(150);
                            }
                            msg = _audPlayStopRequested ? "Speaker playback stopped." : ("Finished playing " + label + ".");
                        }
                    }
                }
                catch (Exception ex) { msg = "Playback failed: " + ex.Message; }
                finally { ReleaseSharedSpeakerOutput(); }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _audioPlaying = false;
                    if (AudPlayBtn != null) AudPlayBtn.IsEnabled = _domain == DspLabDomain.Analog;
                    if (AudStopPlayBtn != null) AudStopPlayBtn.IsEnabled = false;
                    GlobalHintText.Text = msg;
                }));
            });
        }

        private void OnSendAudioToDac(object sender, RoutedEventArgs e)
        {
            EnsureSyntheticAudioBuffer();
            SendArrayToBoardDac(_audBufL, _audBufFs, "Audio Lab Buffer");
        }

        private void OnStopAudioDac(object sender, RoutedEventArgs e)
        {
            long stopGen = Interlocked.Increment(ref _audDacGeneration);
            EnfDevice board = BoardSession.Device;
            int selCh = AudDacPinCombo != null ? AudDacPinCombo.SelectedIndex : 0;
            if (selCh < 0 || selCh > 1) selCh = 0;
            int activeCh = _audDacActiveCh;
            _audDacActiveCh = -1;
            if (board == null)
            {
                GlobalHintText.Text = "Board not connected — DAC stop recorded (generation #" + stopGen + "); output state remains unknown.";
                return;
            }
            int mask = 1 << selCh;
            if (activeCh >= 0 && activeCh <= 1) mask |= 1 << activeCh;
            mask = SharedDspDacStopMask(mask);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string[] results = new string[2];
                lock (_audDacGate)
                {
                    for (int ch = 0; ch < 2; ch++)
                    {
                        if ((mask & (1 << ch)) == 0) continue;
                        StopSharedDspDacOutput(board, ch, _audioDacLease, out results[ch]);
                    }
                }
                string msg = results[0] != null && results[1] != null
                    ? results[0] + " " + results[1]
                    : results[0] ?? results[1] ?? "No audio DAC output selected for STOP.";
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    GlobalHintText.Text = msg;
                    if (AudSrcStatusText != null) AudSrcStatusText.Text = msg;
                }));
            });
        }

        private void SendArrayToBoardDac(double[] samples, double fs, string label)
        {
            if (_audDacBusy || samples == null || samples.Length < 16) return;
            CalTable cal = BoardSession.ActiveCalibration;
            double vref = cal != null && cal.EffectiveVrefVolts > 0.5 ? cal.EffectiveVrefVolts : 3.3;
            double uiVref;
            if (AudDacVrefBox != null && double.TryParse(AudDacVrefBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out uiVref)
                && !double.IsNaN(uiVref) && !double.IsInfinity(uiVref) && uiVref >= 0.5 && uiVref <= 10.0)
            {
                vref = uiVref;
            }
            double scale = 1.0;
            if (AudDacScaleBox != null && (!double.TryParse(AudDacScaleBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out scale)
                || double.IsNaN(scale) || double.IsInfinity(scale) || scale <= 0.0))
            {
                GlobalHintText.Text = "Audio DAC aborted: invalid Scale factor.";
                return;
            }

            int dacCh = AudDacPinCombo != null ? AudDacPinCombo.SelectedIndex : 0;
            if (dacCh < 0 || dacCh > 1)
            {
                GlobalHintText.Text = "Board DAC refused: select DAC1 or DAC2.";
                return;
            }
            int pts = Math.Min(4096, samples.Length);
            double stride = (double)samples.Length / pts;
            var voltsTable = new double[pts];
            double midV = 0.5 * vref;
            // Anti-alias boxcar decimation across each stride bin before DAC table encoding
            for (int i = 0; i < pts; i++)
            {
                int i0 = Math.Max(0, Math.Min(samples.Length - 1, (int)Math.Floor(i * stride)));
                int i1 = Math.Max(i0 + 1, Math.Min(samples.Length, (int)Math.Ceiling((i + 1) * stride)));
                double acc = 0.0;
                for (int j = i0; j < i1; j++) acc += samples[j];
                double avg = acc / (i1 - i0);
                voltsTable[i] = _audBufIsVolts ? (midV + avg * scale) : (midV + avg * scale * midV);
            }
            int clipped;
            double[] encVolts = cal != null ? cal.CompensateDacTable(dacCh, voltsTable) : voltsTable;
            ushort[] codes = DacClock.EncodeCodes(encVolts, vref, out clipped);
            double targetLoopHz = fs / Math.Max(1.0, samples.Length);
            DacClock.DacClockPlan clkPlan = DacClock.Solve(SignalLabDacPlanner.DefaultTimclkHz, targetLoopHz, pts, 1);
            if (!string.IsNullOrEmpty(clkPlan.Refusal))
            {
                GlobalHintText.Text = "Board DAC plan refused (loop=" + targetLoopHz.ToString("F3", CultureInfo.InvariantCulture) + " Hz): " + clkPlan.Refusal;
                return;
            }
            if (clipped > 0)
            {
                GlobalHintText.Text = string.Format(CultureInfo.InvariantCulture,
                    "Warning: {0}/{1} DAC samples clip against [0, {2:F2} V]. Reduce scale before precision measurement.",
                    clipped, pts, vref);
            }
            string leaseRefusal;
            if (!TryAcquireSharedDspDacLease(dacCh, _audioDacLease, "Audio / mixer DAC", out leaseRefusal))
            {
                GlobalHintText.Text = leaseRefusal;
                return;
            }

            long myGen = Interlocked.Increment(ref _audDacGeneration);
            var app = Application.Current as App;
            EnfBoardSettings link = app != null && app.Config != null ? app.Config.EnfBoard : new EnfBoardSettings();
            _audDacBusy = true;
            if (AudSendDacBtn != null) AudSendDacBtn.IsEnabled = false;
            GlobalHintText.Text = "Uploading " + label + " (" + pts + " pts @ " + FormatSiValue(clkPlan.Fout, "Hz") + " loop) to Board DAC" + (dacCh + 1) + "…";

            ThreadPool.QueueUserWorkItem(delegate
            {
                string verdict;
                bool ok = false;
                bool commandAttempted = false;
                lock (_audDacGate)
                {
                    if (Interlocked.Read(ref _audDacGeneration) != myGen)
                    {
                        verdict = "Audio DAC upload cancelled by newer Stop/Upload command.";
                    }
                    else
                    {
                        try
                        {
                            EnfDevice board = BoardSession.Device ?? BoardSession.EnsureOpen(link);
                            if (!SignalLabDacPlanner.IsHardwareChannelSupported(board.Capabilities, dacCh))
                            {
                                verdict = "Audio -> DAC" + (dacCh + 1) + " (" + (dacCh == 0 ? "PA4" : "PA5")
                                    + ") unavailable — board exposes "
                                    + SignalLabDacPlanner.SupportedDacChannels(board.Capabilities) + " hardware DAC channel(s).";
                            }
                            else
                            {
                                commandAttempted = true;
                                _audDacActiveCh = dacCh;
                                EnfDacEcho echo = SendSharedDspDacWaveform(board, dacCh, _audioDacLease,
                                    codes, clkPlan.Psc, clkPlan.Arr, targetLoopHz);
                                ok = echo.Received == echo.Points;
                                verdict = ok
                                    ? ("Audio -> DAC" + (dacCh + 1) + (dacCh == 0 ? " (PA4)" : " (PA5)")
                                        + " ACTIVE (" + pts + " pts @ " + FormatSiValue(clkPlan.Fout, "Hz") + " loop, clipped=" + clipped + ")")
                                    : ("Audio -> DAC" + (dacCh + 1) + " ACK mismatch (sent=" + pts + ", rx=" + echo.Received + ")");
                            }
                        }
                        catch (Exception ex)
                        {
                            verdict = "Board DAC upload FAILED (" + pts + " pts, clipped=" + clipped + "): " + ex.Message;
                        }
                    }
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!commandAttempted)
                        ReleaseSharedDspDacLeaseIfIdle(dacCh, _audioDacLease);
                    if (commandAttempted) _audDacActiveCh = dacCh;
                    _audDacBusy = false;
                    if (AudSendDacBtn != null) AudSendDacBtn.IsEnabled = true;
                    if (AudSrcStatusText != null) AudSrcStatusText.Text = verdict;
                    AnnounceSim(verdict);
                    if (ok && Interlocked.Read(ref _audDacGeneration) == myGen)
                        Services.ScopeTapHub.ReportAwgLive(dacCh, clkPlan.Fout, clkPlan.Path == "exact");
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
            var calDb = new double[n];
            var wt = new double[n];
            for (int i = 0; i < n; i++)
            {
                double calOff = (_audCalOffsets != null && i < _audCalOffsets.Length) ? _audCalOffsets[i] : 0.0;
                f[i] = _audOctResult.Bands[i].CenterHz;
                double rawDb = _audOctResult.Bands[i].Rms > 1e-12 ? 20.0 * Math.Log10(_audOctResult.Bands[i].Rms) : -140.0;
                calDb[i] = rawDb + calOff;
                wt[i] = (_audOctResult.Bands[i].WeightedRms > 1e-12 ? 20.0 * Math.Log10(_audOctResult.Bands[i].WeightedRms) : -140.0) + calOff;
            }
            string unitCol = _audBufIsVolts ? "cal_dbv,weighted_dbv" : "cal_dbfs,weighted_dbfs";
            ExportTwoColumnsCsv("audio_octave_bands.csv", "center_hz," + unitCol, f, calDb, wt);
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
            AnnounceSim("Tab 9B Analog Audio & Amp Class AB/D simulated");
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
                _audLastSteppedThdPts = freqPts;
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
        private SteppedPoint[] _audLastSteppedThdPts;

        private void OnExportAudAnalogThdCsv(object sender, RoutedEventArgs e)
        {
            if (_audLastSteppedThdPts == null || _audLastSteppedThdPts.Length == 0)
            {
                if (AudAnalogModeCombo != null) AudAnalogModeCombo.SelectedIndex = 0;
                RunAudioAnalogLab();
            }
            if (_audLastSteppedThdPts == null || _audLastSteppedThdPts.Length == 0) return;
            var dlg = new SaveFileDialog
            {
                Title = "Export Stepped-Sine THD Sweep CSV",
                Filter = "CSV (*.csv)|*.csv",
                FileName = "dsplab_stepped_thd.csv"
            };
            if (dlg.ShowDialog(this) != true) return;
            var sb = new StringBuilder();
            sb.AppendLine("FreqHz,LevelV,DcV,H1V,H2V,H3V,ThdPercent");
            for (int i = 0; i < _audLastSteppedThdPts.Length; i++)
            {
                SteppedPoint p = _audLastSteppedThdPts[i];
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F3},{2:G5},{3:G5},{4:G5},{5:G5},{6:G5}",
                    p.FreqHz, p.Level, p.Dc, p.H[1], p.H[2], p.H[3], p.ThdPercent));
            }
            File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
            GlobalHintText.Text = "Exported Stepped THD CSV -> " + IOPath.GetFileName(dlg.FileName);
        }

        private void OnAudRoomIrPresetChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || _suppressUiSync) return;
            _audRoomIr = null;
            RunAudioRoomLab();
        }

        private void OnAudRoomParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync) RunAudioRoomLab();
        }

        private void OnRunAudioRoomLab(object sender, RoutedEventArgs e)
        {
            _audRoomIr = null;
            RunAudioRoomLab();
            AnnounceSim("Tab 9C Room Acoustics / RT60 / Schroeder simulated");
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
                int irPreset = AudRoomIrPresetCombo != null ? AudRoomIrPresetCombo.SelectedIndex : 0;
                if (irPreset == 1)
                {
                    _audRoomIr = new double[1000];
                    _audRoomIr[100] = 1.0; // Reference delta at 2.083 ms
                }
                else if (irPreset == 2)
                {
                    _audRoomIr = new double[100];
                    for (int i = 0; i < _audRoomIr.Length; i++) _audRoomIr[i] = 1.0; // Reference flat box
                }
                else
                {
                    int nIr = (int)Math.Round(Math.Min(2.0, rtTarget * 1.4) * _audRoomFs);
                    _audRoomIr = new double[nIr];
                    var rng = new Random(77);
                    double decayTau = rtTarget / 6.907755;
                    _audRoomIr[0] = 1.0;
                    int r1 = (int)(0.008 * _audRoomFs);
                    if (r1 < nIr) _audRoomIr[r1] = 0.42;
                    for (int i = 1; i < nIr; i++)
                    {
                        double t = i / _audRoomFs;
                        _audRoomIr[i] += (rng.NextDouble() * 2.0 - 1.0) * 0.14 * Math.Exp(-t / decayTau);
                    }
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
                + " | T20=" + (double.IsNaN(_audRoomResult.T20Seconds) ? "-" : _audRoomResult.T20Seconds.ToString("F3", CultureInfo.InvariantCulture) + "s")
                + " | RT60(T30)=" + (double.IsNaN(_audRoomResult.Rt60Seconds) ? "-" : _audRoomResult.Rt60Seconds.ToString("F3", CultureInfo.InvariantCulture) + "s")
                + " | C50=" + _audRoomResult.C50Db.ToString("F1", CultureInfo.InvariantCulture) + "dB | C80="
                + _audRoomResult.C80Db.ToString("F1", CultureInfo.InvariantCulture) + "dB");
            sb.Append("Oct RT60 (125..4k): ");
            for (int b = 0; b < _audAdvRoomResult.OctaveRt60Sec.Length; b++)
            {
                double v = _audAdvRoomResult.OctaveRt60Sec[b];
                sb.Append((b > 0 ? ", " : "") + (double.IsNaN(v) ? "-" : v.ToString("F2", CultureInfo.InvariantCulture) + "s"));
            }
            sb.AppendLine();
            sb.AppendLine("STI (SNR-only model est., independent of IR)=" + _audStiResult.Sti.ToString("F3", CultureInfo.InvariantCulture)
                + " | STIPA=" + _audAdvRoomResult.Stipa.ToString("F3", CultureInfo.InvariantCulture)
                + " | Schroeder fS=" + _audAdvRoomResult.SchroederFreqHz.ToString("F0", CultureInfo.InvariantCulture) + " Hz");
            sb.Append("1st Room Modes: ");
            for (int i = 0; i < Math.Min(4, _audAdvRoomResult.Modes.Count); i++)
            {
                RoomModeEntry md = _audAdvRoomResult.Modes[i];
                sb.Append((i > 0 ? " | " : "") + "(" + md.P + "," + md.Q + "," + md.R + ") " + md.FreqHz.ToString("F1", CultureInfo.InvariantCulture) + "Hz " + md.Kind);
            }
            sb.AppendLine();
            sb.AppendLine("=== FARINA ESS DECONVOLUTION (SYNTHETIC DEMO) ===");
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
            AnnounceSim("Tab 9D Speaker T/S, Enclosure & Rub/Buzz simulated");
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
            AnnounceSim("Tab 9E Digital Audio / ASRC / I2S / PDM simulated");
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

        // ==================================================================
        // 9F: DIGITAL SIGNAL MIXER & DSP FX BUS
        // ==================================================================
        private void OnLoadMixerCh2Wav(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Load Auxiliary Channel 2 WAV",
                Filter = "WAV Audio (*.wav)|*.wav|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                WavData wav = WavFile.Read(dlg.FileName);
                _mixCh2WavL = wav.Channels[0];
                _mixCh2WavR = wav.ChannelCount > 1 ? wav.Channels[1] : null;
                _mixCh2Fs = wav.SampleRateHz;
                if (MixCh2SrcCombo != null) MixCh2SrcCombo.SelectedIndex = 3;
                RunDigitalMixerLab();
                AnnounceSim("Loaded Mixer CH2 WAV: " + IOPath.GetFileName(dlg.FileName));
            }
            catch (Exception ex) { GlobalHintText.Text = "Mixer CH2 WAV load failed: " + ex.Message; }
        }

        private void OnPullMixerCh2Scope(object sender, RoutedEventArgs e)
        {
            ScopeTapRunHeader hdr = ScopeTapHub.Current;
            if (hdr == null || !hdr.Running || !(hdr.SampleRateHz > 0))
            {
                GlobalHintText.Text = "Oscilloscope stream idle — start Oscilloscope capture first.";
                return;
            }
            int ch = (MixCh2SrcCombo != null && MixCh2SrcCombo.SelectedIndex == 2) ? 1 : 0;
            if (ch >= hdr.Channels || ch >= ScopeTapHub.Channels.Length)
            {
                GlobalHintText.Text = "Mixer: selected Scope channel is not active.";
                return;
            }
            double[] raw;
            if (!TrySnapshotDspScopeChannel(hdr, ch, 32768, out raw) || raw.Length < 64)
            { GlobalHintText.Text = "Mixer: no valid current-run CH" + (ch + 1) + " snapshot."; return; }
            _mixCh2WavL = RemoveDcOnly(raw);
            _mixCh2WavR = null;
            _mixCh2Fs = hdr.SampleRateHz;
            if (MixCh2SrcCombo != null) MixCh2SrcCombo.SelectedIndex = ch + 1;
            RunDigitalMixerLab();
            AnnounceSim("Captured Scope CH" + (ch + 1) + " into Mixer CH2");
        }

        private void OnRunDigitalMixer(object sender, RoutedEventArgs e)
        {
            RunDigitalMixerLab();
            AnnounceSim("Tab 9F Digital Signal Mixer processed");
        }

        private void RunDigitalMixerLab()
        {
            if (AudMixTopChart == null) return;
            EnsureSyntheticAudioBuffer();
            double fs = _audBufFs > 0 ? _audBufFs : 48000.0;
            int len = (_audBufL != null && _audBufL.Length >= 256) ? Math.Min(_audBufL.Length, 48000 * 4) : 16384;

            // CH1: Main Audio Lab buffer
            var ch1L = new double[len];
            double[] ch1R = null;
            if (_audBufL != null)
            {
                int cp = Math.Min(len, _audBufL.Length);
                Array.Copy(_audBufL, ch1L, cp);
                if (_audBufR != null)
                {
                    ch1R = new double[len];
                    Array.Copy(_audBufR, ch1R, Math.Min(len, _audBufR.Length));
                }
            }

            // CH2: Internal aux / Scope live / Aux WAV
            int ch2Src = MixCh2SrcCombo != null ? MixCh2SrcCombo.SelectedIndex : 0;
            double[] ch2L;
            double[] ch2R = null;
            if (ch2Src == 1 || ch2Src == 2)
            {
                ScopeTapRunHeader mixHdr = ScopeTapHub.Current;
                int sCh = ch2Src == 2 ? 1 : 0;
                if (mixHdr == null || !mixHdr.Running || sCh >= mixHdr.Channels
                    || sCh >= ScopeTapHub.Channels.Length)
                {
                    GlobalHintText.Text = "Mixer: selected Scope channel is not running; no synthetic replacement.";
                    _mixLastResult = null; return;
                }
                double scopeFs = mixHdr.SampleRateHz;
                if (!(scopeFs > 0) || Math.Abs(scopeFs - fs) > fs * 1e-6)
                {
                    GlobalHintText.Text = "Mixer: Scope Fs differs from master audio Fs. Resample with anti-aliasing or use a matching source; no result produced.";
                    _mixLastResult = null; return;
                }
                double[] raw;
                if (TrySnapshotDspScopeChannel(mixHdr, sCh, len, out raw) && raw.Length >= 64)
                {
                    ch2L = RemoveDcOnly(raw);
                }
                else
                {
                    GlobalHintText.Text = "Mixer: selected Scope CH has fewer than 64 samples; no synthetic replacement.";
                    _mixLastResult = null; return;
                }
            }
            else if (ch2Src == 3 && _mixCh2WavL != null && _mixCh2WavL.Length >= 64)
            {
                ch2L = _mixCh2WavL;
                ch2R = _mixCh2WavR;
            }
            else if (ch2Src == 1 || ch2Src == 2 || ch2Src == 3)
            {
                GlobalHintText.Text = "Mixer: selected external CH2 source has no usable samples; not a demo tone.";
                _mixLastResult = null; return;
            }
            else
            {
                ch2L = DigitalSignalMixer.GenerateTestWave(MixerWaveShape.Sine, 2200.0, 4400.0, 0.45, fs, len, 101);
            }

            if (ch2Src == 3 && _mixCh2WavL != null && Math.Abs(_mixCh2Fs - fs) > 0.01)
            {
                GlobalHintText.Text = "Mixer CH2 Fs=" + _mixCh2Fs.ToString("F0", CultureInfo.InvariantCulture)
                    + " differs from master Fs=" + fs.ToString("F0", CultureInfo.InvariantCulture)
                    + ": resample with anti-aliasing before mix; no false pitch result produced.";
                _mixLastResult = null;
                return;
            }

            // CH3: Digital Waveform Generator
            double f3a = 440.0, f3b = 1320.0;
            if (MixCh3F1Box != null) double.TryParse(MixCh3F1Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out f3a);
            if (MixCh3F2Box != null) double.TryParse(MixCh3F2Box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out f3b);
            var wShape = (MixerWaveShape)(MixCh3WaveCombo != null ? Math.Max(0, MixCh3WaveCombo.SelectedIndex) : 0);
            double[] ch3L = DigitalSignalMixer.GenerateTestWave(wShape, Math.Max(10.0, f3a), Math.Max(10.0, f3b), 0.55, fs, len, 303);

            // CH4: Tab 4 Filtered CH1 (or sub-harmonic carrier if no filter yet)
            double[] ch4L;
            if (_fltFirTaps != null)
            {
                ch4L = FilterVerifier.RunReference(_fltFirTaps, ch1L);
            }
            else if (_fltSos != null)
            {
                ch4L = FilterVerifier.RunReference(_fltSos, ch1L);
            }
            else if (_fltCustomB != null && _fltCustomA != null)
            {
                ch4L = RationalFilter.Apply(ch1L, _fltCustomB, _fltCustomA);
            }
            else
            {
                ch4L = DigitalSignalMixer.GenerateTestWave(MixerWaveShape.Triangle, 110.0, 220.0, 0.45, fs, len, 404);
            }

            var configs = new[]
            {
                BuildMixChannelConfig("CH1 Main", MixCh1Enable, MixCh1Mute, MixCh1Solo, MixCh1Inv, MixCh1GainBox, MixCh1PanBox, null),
                BuildMixChannelConfig("CH2 Aux/Scope", MixCh2Enable, MixCh2Mute, MixCh2Solo, MixCh2Inv, MixCh2GainBox, MixCh2PanBox, MixCh2DelayBox),
                BuildMixChannelConfig("CH3 Synth", MixCh3Enable, MixCh3Mute, MixCh3Solo, MixCh3Inv, MixCh3GainBox, MixCh3PanBox, MixCh3DelayBox),
                BuildMixChannelConfig("CH4 Filtered", MixCh4Enable, MixCh4Mute, MixCh4Solo, MixCh4Inv, MixCh4GainBox, MixCh4PanBox, MixCh4DelayBox)
            };

            var fx = new MixerFxConfig
            {
                RingModEnabled = MixFxRingCheck != null && MixFxRingCheck.IsChecked == true,
                RingModFreqHz = ParseDoubleOrDefault(MixFxRingFreqBox, 180.0),
                RingModDepth = ParseDoubleOrDefault(MixFxRingDepthBox, 0.65),
                EqEnabled = MixFxEqCheck != null && MixFxEqCheck.IsChecked == true,
                LowShelfDb = ParseDoubleOrDefault(MixFxEqLoBox, 2.5),
                MidPeakDb = ParseDoubleOrDefault(MixFxEqMidBox, -1.0),
                HighShelfDb = ParseDoubleOrDefault(MixFxEqHiBox, 3.0),
                CrushEnabled = MixFxCrushCheck != null && MixFxCrushCheck.IsChecked == true,
                CrushBits = (int)Math.Round(ParseDoubleOrDefault(MixFxCrushBitsBox, 8.0)),
                DownsampleFactor = (int)Math.Round(ParseDoubleOrDefault(MixFxCrushDecBox, 3.0)),
                SaturationDrive = ParseDoubleOrDefault(MixFxCrushDrvBox, 1.8),
                EchoEnabled = MixFxEchoCheck != null && MixFxEchoCheck.IsChecked == true,
                EchoDelayMs = ParseDoubleOrDefault(MixFxEchoMsBox, 75.0),
                EchoFeedback = ParseDoubleOrDefault(MixFxEchoFbBox, 0.35),
                EchoMix = ParseDoubleOrDefault(MixFxEchoMixBox, 0.28),
                NormalizeMinus1Dbfs = MixNormCheck == null || MixNormCheck.IsChecked == true,
                MasterGainDb = ParseDoubleOrDefault(MixMasterGainBox, 0.0)
            };

            _mixLastResult = DigitalSignalMixer.ProcessMix(
                new[] { ch1L, ch2L, ch3L, ch4L },
                new[] { ch1R, ch2R, null, null },
                configs, fx, fs);

            // Render Top Waveform (first 2400 samples)
            int showN = Math.Min(2400, _mixLastResult.OutLeft.Length);
            var tArr = new double[showN];
            var lArr = new double[showN];
            var rArr = new double[showN];
            var pArr = new double[showN];
            for (int i = 0; i < showN; i++)
            {
                tArr[i] = i / fs;
                lArr[i] = _mixLastResult.OutLeft[i];
                rArr[i] = _mixLastResult.OutRight[i];
                pArr[i] = _mixLastResult.PreMixMono[i];
            }
            AudMixTopChart.ClearAll();
            AudMixTopChart.SetParametricData(3, tArr, pArr);
            AudMixTopChart.SetParametricData(2, tArr, lArr);
            AudMixTopChart.SetParametricData(0, tArr, rArr);
            AudMixTopChart.ZoomExtents();

            AudMixBotChart.ClearAll();
            AudMixBotChart.SetParametricData(3, _mixLastResult.SpecFreqHz, _mixLastResult.PreSpecDb);
            AudMixBotChart.SetParametricData(1, _mixLastResult.SpecFreqHz, _mixLastResult.PostSpecDb);
            AudMixBotChart.ZoomExtents();

            if (AudMixReadoutBox != null)
            {
                AudMixReadoutBox.Text = _mixLastResult.Summary
                    + "\r\nFX Chain: "
                    + (fx.RingModEnabled ? ("[RingMod " + fx.RingModFreqHz.ToString("0.#", CultureInfo.InvariantCulture) + " Hz] ") : "")
                    + (fx.EqEnabled ? ("[3-Band EQ " + fx.LowShelfDb.ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture) + "/" + fx.MidPeakDb.ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture) + "/" + fx.HighShelfDb.ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture) + " dB] ") : "")
                    + (fx.CrushEnabled ? ("[Crush " + fx.CrushBits + "b /" + fx.DownsampleFactor + "] ") : "")
                    + (fx.EchoEnabled ? ("[Echo " + fx.EchoDelayMs.ToString("0", CultureInfo.InvariantCulture) + " ms] ") : "")
                    + (fx.NormalizeMinus1Dbfs ? "[Norm -1dBFS]" : "");
            }
        }

        private void OnApplyMixerToMainBuffer(object sender, RoutedEventArgs e)
        {
            if (_mixLastResult == null) RunDigitalMixerLab();
            if (_mixLastResult == null) return;
            _audBufL = (double[])_mixLastResult.OutLeft.Clone();
            _audBufR = (double[])_mixLastResult.OutRight.Clone();
            _audBufFs = _mixLastResult.SampleRateHz;
            if (AudFsBox != null) AudFsBox.Text = _audBufFs.ToString("F0", CultureInfo.InvariantCulture);
            if (AudSrcStatusText != null) AudSrcStatusText.Text = "Mixer Output Applied (" + _audBufL.Length + " stereo samples @ " + _audBufFs.ToString("F0", CultureInfo.InvariantCulture) + " Hz)";
            RunAudioSpectrumLab();
            AnnounceSim("Applied Digital Mixer output -> Main Audio Lab Buffer");
        }

        private void OnPlayMixedAudio(object sender, RoutedEventArgs e)
        {
            if (_mixLastResult == null) RunDigitalMixerLab();
            if (_mixLastResult == null) return;
            PlayAudioArrays(_mixLastResult.OutLeft, _mixLastResult.OutRight, _mixLastResult.SampleRateHz, "Digital Mixer Bus");
        }

        private void OnSaveMixedWav(object sender, RoutedEventArgs e)
        {
            if (_mixLastResult == null) RunDigitalMixerLab();
            if (_mixLastResult == null) return;
            var dlg = new SaveFileDialog
            {
                Title = "Save Digital Mixer Output as WAV",
                Filter = "24-bit Studio PCM WAV (*.wav)|*.wav|32-bit IEEE Float WAV (*.wav)|*.wav|16-bit PCM WAV (*.wav)|*.wav",
                DefaultExt = ".wav",
                FileName = "dsplab_mixed_bus.wav"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                WavDepth depth = dlg.FilterIndex == 2 ? WavDepth.Float32 : (dlg.FilterIndex == 3 ? WavDepth.Pcm16 : WavDepth.Pcm24);
                WavFile.Write(dlg.FileName, new[] { _mixLastResult.OutLeft, _mixLastResult.OutRight }, _mixLastResult.SampleRateHz, depth);
                AnnounceSim("Exported Digital Mix WAV -> " + IOPath.GetFileName(dlg.FileName));
            }
            catch (Exception ex) { GlobalHintText.Text = "Save Mix WAV failed: " + ex.Message; }
        }

        private void OnSendMixToDac(object sender, RoutedEventArgs e)
        {
            if (_mixLastResult == null) RunDigitalMixerLab();
            if (_mixLastResult == null) return;
            var mono = new double[_mixLastResult.OutLeft.Length];
            for (int i = 0; i < mono.Length; i++)
                mono[i] = 0.5 * (_mixLastResult.OutLeft[i] + _mixLastResult.OutRight[i]);
            SendArrayToBoardDac(mono, _mixLastResult.SampleRateHz, "Digital Mixer Output");
        }

        private static MixerChannelConfig BuildMixChannelConfig(string name, CheckBox en, CheckBox mute, CheckBox solo, CheckBox inv,
            TextBox gainBox, TextBox panBox, TextBox delayBox)
        {
            return new MixerChannelConfig
            {
                Name = name,
                Enabled = en == null || en.IsChecked == true,
                Mute = mute != null && mute.IsChecked == true,
                Solo = solo != null && solo.IsChecked == true,
                PhaseInvert = inv != null && inv.IsChecked == true,
                GainDb = ParseDoubleOrDefault(gainBox, 0.0),
                Pan = ParseDoubleOrDefault(panBox, 0.0),
                DelayMs = ParseDoubleOrDefault(delayBox, 0.0)
            };
        }

        private static double ParseDoubleOrDefault(TextBox box, double fallback)
        {
            if (box == null) return fallback;
            double v;
            return double.TryParse(box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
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
            if (_mixLastResult != null)
                sb.AppendLine("[Digital Signal Mixer] " + WebUtility.HtmlEncode(_mixLastResult.Summary));
            if (_ancLastResult != null)
                sb.AppendLine("[ANC & Filter Lab] " + WebUtility.HtmlEncode(_ancLastResult.Summary));
        }

        // ==================================================================
        // 9G: ACTIVE NOISE CANCELLATION (ANC) & TAB-4 FILTER CHAIN LAB
        // ==================================================================
        private double[] _ancCustomL;
        private double[] _ancCustomR;
        private double _ancCustomFs = 48000.0;
        private string _ancCustomLabel = "Main Audio Buffer (9A)";
        private AncProcessResult _ancLastResult;

        private void OnSendFilterToAudioAnc(object sender, RoutedEventArgs e)
        {
            EnsureFilterDesigned();
            if (AudioTabItem != null) MainTabs.SelectedItem = AudioTabItem;
            if (AudioSubTabs != null) AudioSubTabs.SelectedIndex = 6;
            if (AudAncPostFilterCombo != null) AudAncPostFilterCombo.SelectedIndex = 1;
            RunAncLab();
            GlobalHintText.Text = "Tab 4 Filter routed directly into Audio ANC Lab (9G).";
        }

        private void OnAudAncParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync && AudAncTopChart != null) RunAncLab();
        }

        private void OnAudAncBotModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync) RenderAncBottomChart();
        }

        private void OnRunAncLab(object sender, RoutedEventArgs e)
        {
            RunAncLab();
        }

        private void OnAudAncUseMainBuffer(object sender, RoutedEventArgs e)
        {
            _ancCustomL = null;
            _ancCustomR = null;
            _ancCustomLabel = "Main Audio Buffer (9A)";
            if (AudAncSourceLabel != null) AudAncSourceLabel.Text = "Source: " + _ancCustomLabel;
            RunAncLab();
        }

        private void OnAudAncLoadFile(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Load Audio (.wav) or Numeric Data (.csv/.txt) for ANC & Filtering",
                Filter = "Audio & Signal Files (*.wav;*.csv;*.txt)|*.wav;*.csv;*.txt|WAV Audio (*.wav)|*.wav|Text/CSV Data (*.csv;*.txt)|*.csv;*.txt"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                string ext = IOPath.GetExtension(dlg.FileName).ToLowerInvariant();
                if (ext == ".wav")
                {
                    WavData wav = WavFile.Read(dlg.FileName);
                    if (wav != null && wav.Channels != null && wav.ChannelCount > 0 && wav.Channels[0].Length > 0)
                    {
                        _ancCustomL = wav.Channels[0];
                        _ancCustomR = wav.ChannelCount > 1 ? wav.Channels[1] : null;
                        _ancCustomFs = wav.SampleRateHz;
                        _ancCustomLabel = IOPath.GetFileName(dlg.FileName) + " (" + wav.ChannelCount + "ch, " + wav.SampleRateHz + " Hz)";
                    }
                }
                else
                {
                    double configuredFs;
                    double.TryParse(AudFsBox.Text.Trim(), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out configuredFs);
                    double csvFs;
                    double[] parsed = ReadAudioCsv(File.ReadAllText(dlg.FileName), configuredFs, out csvFs);
                    _ancCustomL = parsed; _ancCustomR = null;
                    _ancCustomFs = csvFs;
                    _ancCustomLabel = IOPath.GetFileName(dlg.FileName) + " (" + parsed.Length
                        + " real samples @ " + csvFs.ToString("F0", CultureInfo.InvariantCulture) + " Hz)";
                }
                if (AudAncSourceLabel != null) AudAncSourceLabel.Text = "Source: " + _ancCustomLabel;
                RunAncLab();
            }
            catch (Exception ex)
            {
                GlobalHintText.Text = "ANC file load error: " + ex.Message;
            }
        }

        private void RunAncLab()
        {
            if (AudAncTopChart == null) return;
            EnsureFilterDesigned();

            double[] srcL = _ancCustomL;
            double[] srcR = _ancCustomR;
            double fs = _ancCustomFs;
            if (srcL == null || srcL.Length < 64)
            {
                if (_audBufL == null || _audBufL.Length < 64) RunAudioSpectrumLab();
                srcL = _audBufL;
                srcR = _audBufR;
                fs = _audBufFs > 100 ? _audBufFs : 48000.0;
                if (AudAncSourceLabel != null)
                    AudAncSourceLabel.Text = "Source: Main 9A Audio Buffer (" + (srcL != null ? srcL.Length : 0) + " smp @ " + fs.ToString("F0", CultureInfo.InvariantCulture) + " Hz)";
            }

            int order = (int)Math.Round(ParseDoubleOrDefault(AudAncOrderBox, 32));
            double mu = ParseDoubleOrDefault(AudAncMuBox, 0.08);
            double lambda = ParseDoubleOrDefault(AudAncLambdaBox, 0.995);
            double snr = ParseDoubleOrDefault(AudAncSnrBox, 3.0);

            var cfg = new AncProcessConfig
            {
                Algorithm = (AncAlgorithmKind)(AudAncAlgoCombo != null ? Math.Max(0, AudAncAlgoCombo.SelectedIndex) : 1),
                Scenario = (AncNoiseScenario)(AudAncScenarioCombo != null ? Math.Max(0, AudAncScenarioCombo.SelectedIndex) : 0),
                PostFilter = (AncPostFilterKind)(AudAncPostFilterCombo != null ? Math.Max(0, AudAncPostFilterCombo.SelectedIndex) : 1),
                FilterOrder = Math.Max(4, Math.Min(128, order)),
                StepSizeMu = Math.Max(1e-5, Math.Min(1.5, mu)),
                ForgettingFactorLambda = Math.Max(0.90, Math.Min(0.9999, lambda)),
                NoiseSnrDb = snr,
                SampleRateHz = fs
            };

            _ancLastResult = ActiveNoiseCanceller.Process(srcL, srcR, cfg, _fltFirTaps, _fltSos, _fltCustomB, _fltCustomA);

            if (AudAncFilterStatusText != null)
                AudAncFilterStatusText.Text = "Active Post-Filter: " + _ancLastResult.FilterAppliedDesc;

            AudAncTopChart.ClearAll();
            AudAncTopChart.SetParametricData(0, _ancLastResult.TimeSeconds, _ancLastResult.PrimaryNoisy);
            AudAncTopChart.SetParametricData(1, _ancLastResult.TimeSeconds, _ancLastResult.CleanedOutput);
            AudAncTopChart.SetParametricData(4, _ancLastResult.TimeSeconds, _ancLastResult.CleanReference);
            AudAncTopChart.ZoomExtents();

            RenderAncBottomChart();

            if (AudAncReadoutBox != null) AudAncReadoutBox.Text = _ancLastResult.Summary;
            GlobalHintText.Text = "ANC (" + cfg.Algorithm + ") + " + _ancLastResult.FilterAppliedDesc
                + " -> NR=" + _ancLastResult.NoiseReductionDb.ToString("F2", CultureInfo.InvariantCulture) + " dB";
        }

        private void RenderAncBottomChart()
        {
            if (_ancLastResult == null || AudAncBotChart == null) return;
            int mode = AudAncBotModeCombo != null ? Math.Max(0, AudAncBotModeCombo.SelectedIndex) : 0;
            AudAncBotChart.ClearAll();
            if (mode == 1)
            {
                if (AudAncBotTitle != null) AudAncBotTitle.Text = "LEARNING CURVE: Adaptive MSE Convergence (dB vs Time)";
                AudAncBotChart.SetAxisStyle("Time (s)", "Residual MSE (dB)", AxisTickStyle.Time, AxisTickStyle.Plain);
                AudAncBotChart.SetParametricData(2, _ancLastResult.TimeSeconds, _ancLastResult.LearningCurveDb);
            }
            else if (mode == 2)
            {
                if (AudAncBotTitle != null) AudAncBotTitle.Text = "CONVERGED ADAPTIVE FILTER WEIGHTS w[k]";
                var idx = new double[_ancLastResult.FinalWeights.Length];
                for (int i = 0; i < idx.Length; i++) idx[i] = i;
                AudAncBotChart.SetAxisStyle("Tap Index k", "Weight w[k]", AxisTickStyle.Plain, AxisTickStyle.Plain);
                AudAncBotChart.SetParametricData(3, idx, _ancLastResult.FinalWeights);
            }
            else
            {
                if (AudAncBotTitle != null) AudAncBotTitle.Text = "SPECTRUM: ■ Noisy Input   ■ Cleaned Output (ANC + Post-Filter)";
                AudAncBotChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dBFS)", AxisTickStyle.Si, AxisTickStyle.Plain);
                AudAncBotChart.SetParametricData(0, _ancLastResult.FreqHz, _ancLastResult.PreSpecDb);
                AudAncBotChart.SetParametricData(1, _ancLastResult.FreqHz, _ancLastResult.PostSpecDb);
            }
            AudAncBotChart.ZoomExtents();
        }

        private void OnAudAncPlayNoisy(object sender, RoutedEventArgs e)
        {
            if (_ancLastResult == null) RunAncLab();
            if (_ancLastResult == null) return;
            PlayAudioArrays(_ancLastResult.PrimaryNoisy, _ancLastResult.PrimaryNoisy, _ancLastResult.SampleRateHz, "ANC Primary Noisy Input");
        }

        private void OnAudAncPlayCleaned(object sender, RoutedEventArgs e)
        {
            if (_ancLastResult == null) RunAncLab();
            if (_ancLastResult == null) return;
            PlayAudioArrays(_ancLastResult.CleanedOutput, _ancLastResult.CleanedOutput, _ancLastResult.SampleRateHz, "ANC + Filter Cleaned Output");
        }

        private void OnAudAncApplyToMain(object sender, RoutedEventArgs e)
        {
            if (_ancLastResult == null) RunAncLab();
            if (_ancLastResult == null) return;
            _audBufL = (double[])_ancLastResult.CleanedOutput.Clone();
            _audBufR = (double[])_ancLastResult.CleanedOutput.Clone();
            _audBufFs = _ancLastResult.SampleRateHz;
            if (AudSrcStatusText != null)
                AudSrcStatusText.Text = "ANC Cleaned (" + _ancLastResult.FilterAppliedDesc + ")";
            RunAudioSpectrumLab();
            GlobalHintText.Text = "Cleaned ANC output copied to Main 9A Audio Buffer.";
        }

        private void OnAudAncSaveWav(object sender, RoutedEventArgs e)
        {
            if (_ancLastResult == null) RunAncLab();
            if (_ancLastResult == null) return;
            var dlg = new SaveFileDialog
            {
                Title = "Save ANC + Filtered Audio WAV",
                Filter = "24-bit Studio PCM WAV (*.wav)|*.wav|32-bit IEEE Float WAV (*.wav)|*.wav|16-bit PCM WAV (*.wav)|*.wav",
                DefaultExt = ".wav",
                FileName = "OcsFFT_ANC_Cleaned.wav"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                WavDepth depth = dlg.FilterIndex == 2 ? WavDepth.Float32 : (dlg.FilterIndex == 3 ? WavDepth.Pcm16 : WavDepth.Pcm24);
                WavFile.Write(dlg.FileName, new[] { _ancLastResult.CleanedOutput }, _ancLastResult.SampleRateHz, depth);
                GlobalHintText.Text = "Saved ANC cleaned audio: " + dlg.FileName;
            }
            catch (Exception ex) { GlobalHintText.Text = "Save ANC WAV failed: " + ex.Message; }
        }
    }
}
