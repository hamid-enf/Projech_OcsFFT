using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.App.Services;

namespace Enf.OcsFFT.App.Views
{
    public partial class OscilloscopeWindow
    {
        private static readonly string[] LogMetricNames =
            { "Samples", "P-P", "Minimum", "Maximum", "Mean", "RMS", "Frequency", "Duty", "Rise", "Fall" };
        private readonly CheckBox[,] _logMetricChecks = new CheckBox[2, 10];
        private readonly bool[,] _logMetrics = new bool[2, 10];
        private readonly bool[] _logWave = new bool[2], _logInput = new bool[2], _logFft = new bool[2];
        private volatile ScopeSessionWriter _scopeLog;
        private DispatcherTimer _scopeLogTimer;
        private bool _logFinalizing;
        private bool _logClosePending;

        private void OnScopeLoggerWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_scopeLog == null && !_logFinalizing) return;
            e.Cancel = true; // keep the process alive while the writer and exports finish
            _logClosePending = true;
            if (_scopeLog != null) StopScopeLogger();
            LogStatus.Text = "Closing after session flush / export completes. Please wait; the window stays responsive.";
        }

        private void InitializeScopeLogger()
        {
            Closing += OnScopeLoggerWindowClosing;
            for (int ch = 0; ch < 2; ch++)
            {
                WrapPanel panel = ch == 0 ? Log1Metrics : Log2Metrics;
                for (int i = 0; i < LogMetricNames.Length; i++)
                {
                    var check = new CheckBox { Content = LogMetricNames[i], Margin = new Thickness(0, 0, 12, 4),
                        ToolTip = "Recorded independently for this channel once per second; only valid readings are emitted." };
                    _logMetricChecks[ch, i] = check;
                    panel.Children.Add(check);
                }
            }
            _scopeLogTimer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(1) };
            _scopeLogTimer.Tick += OnScopeLogTick;
        }
        private void OnSelectTabLogger(object sender, RoutedEventArgs e) { SelectOptionsTab(5); }
        private void OnLogBrowse(object sender, RoutedEventArgs e)
        {
            var d = new Microsoft.Win32.SaveFileDialog { Filter = "ENF session (*.enflog)|*.enflog",
                FileName = "scope-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".enflog" };
            if (d.ShowDialog(this) == true) LogPath.Text = d.FileName;
        }
        private void OnLogToggle(object sender, RoutedEventArgs e)
        {
            if (_scopeLog != null) { StopScopeLogger(); return; }
            if (_logFinalizing) return;
            if (ModeCombo.SelectedIndex != 0) { LogStatus.Text = "Rolling mode is required for a continuous session."; return; }
            bool selected = false;
            for (int ch = 0; ch < 2; ch++)
            {
                _logWave[ch] = (ch == 0 ? Log1Wave : Log2Wave).IsChecked == true;
                _logInput[ch] = (ch == 0 ? Log1Input : Log2Input).IsChecked == true;
                _logFft[ch] = (ch == 0 ? Log1Fft : Log2Fft).IsChecked == true;
                for (int i = 0; i < LogMetricNames.Length; i++)
                {
                    _logMetrics[ch, i] = _logMetricChecks[ch, i].IsChecked == true;
                    selected |= _logMetrics[ch, i];
                }
                bool enabled = ch == 0 ? Ch1Enable.IsChecked == true : Ch2Enable.IsChecked == true;
                if (!enabled && (_logWave[ch] || _logInput[ch] || _logFft[ch] || HasLogMetrics(ch)))
                { LogStatus.Text = "CH" + (ch + 1) + " is disabled; enable it or unselect its streams."; return; }
                selected |= _logWave[ch] || _logInput[ch] || _logFft[ch];
            }
            if (!selected || (LogNative.IsChecked != true && LogCsv.IsChecked != true
                && LogExcel.IsChecked != true && LogMat.IsChecked != true))
            { LogStatus.Text = "Select at least one data stream and one output format."; return; }
            var fftConfig = ScopeTapHub.GetLiveFftConfig();
            if ((_logFft[0] || _logFft[1]) && (!fftConfig.Enabled
                || (_logFft[0] && !fftConfig.ComputeCh1) || (_logFft[1] && !fftConfig.ComputeCh2)))
            { LogStatus.Text = "Enable live FFT and the selected CH FFT engine in the FFT tab first."; return; }
            string path = LogPath.Text.Trim();
            if (!string.Equals(System.IO.Path.GetExtension(path), ".enflog", StringComparison.OrdinalIgnoreCase))
            { LogStatus.Text = "Session path must end in .enflog (the intermediate binary session)."; return; }
            try
            {
                string stem = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path), System.IO.Path.GetFileNameWithoutExtension(path));
                var destinations = new List<string> { path };
                if (LogCsv.IsChecked == true) destinations.Add(stem + ".csv");
                if (LogExcel.IsChecked == true) destinations.Add(stem + ".xlsx");
                if (LogMat.IsChecked == true) { destinations.Add(stem + ".mat"); destinations.Add(stem + "-manifest.csv"); }
                foreach (string candidate in destinations)
                    if (File.Exists(candidate)) { LogStatus.Text = "File exists; choose a fresh session name: " + candidate; return; }
                _scopeLog = new ScopeSessionWriter(path);
            }
            catch (Exception ex) { LogStatus.Text = "Could not start session: " + ex.Message; return; }
            if (!_running)
            {
                StartRolling();
                if (!_running) { StopScopeLogger(); LogStatus.Text = "Acquisition did not start; session closed."; return; }
            }
            LogToggle.Content = "Stop recording";
            LogPath.IsEnabled = false;
            SetLogSelectionEnabled(false);
            _scopeLogTimer.Start();
            LogStatus.Text = "Recording full-precision values · bounded 64 MiB queue. Watch backlog / loss below.";
        }
        private bool HasLogMetrics(int ch)
        {
            for (int i = 0; i < LogMetricNames.Length; i++) if (_logMetrics[ch, i]) return true;
            return false;
        }
        private void SetLogSelectionEnabled(bool enabled)
        {
            foreach (CheckBox box in new[] { Log1Wave, Log1Input, Log1Fft, Log2Wave, Log2Input, Log2Fft,
                LogNative, LogCsv, LogExcel, LogMat }) box.IsEnabled = enabled;
            foreach (CheckBox box in _logMetricChecks) box.IsEnabled = enabled;
            LogReplayChannel.IsEnabled = enabled;
            LogOpenButton.IsEnabled = enabled;
        }
        private void StopScopeLogger()
        {
            var session = _scopeLog;
            if (session == null) return;
            _scopeLog = null; // disarm first; in-flight producers see closed queue after Complete
            if (_scopeLogTimer != null) _scopeLogTimer.Stop();
            bool native = LogNative.IsChecked == true, csv = LogCsv.IsChecked == true;
            bool excel = LogExcel.IsChecked == true, mat = LogMat.IsChecked == true;
            _logFinalizing = true;
            LogToggle.IsEnabled = false;
            LogStatus.Text = "Finalizing session on background worker; exports may take a long time…";
            Task.Run(() =>
            {
                try
                {
                    session.Complete();
                    string path = session.Path;
                    string stem = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path), System.IO.Path.GetFileNameWithoutExtension(path));
                    string outputs = native ? path : "";
                    if (csv) { ScopeSessionExport.CsvFile(path, stem + ".csv"); outputs += " · CSV " + stem + ".csv"; }
                    if (excel)
                    {
                        int parts = ScopeSessionExport.ExcelFiles(path, stem + ".xlsx");
                        outputs += " · XLSX " + stem + ".xlsx (" + parts + " file(s))";
                    }
                    if (mat)
                    {
                        int parts = ScopeSessionExport.MatFiles(path, stem + ".mat");
                        outputs += " · MAT " + stem + ".mat (" + parts + " file(s) + manifest)";
                    }
                    long lost = session.RefusedValues;
                    long written = session.WrittenValues;
                    if (!native) File.Delete(path); // only after ALL selected exports succeed
                    Dispatcher.BeginInvoke(new Action(() => FinishScopeLogUi("Saved " + written.ToString("N0", CultureInfo.InvariantCulture)
                        + " values; " + lost.ToString("N0", CultureInfo.InvariantCulture)
                        + " refused (gap-marked). " + outputs)));
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(() => FinishScopeLogUi("Export/finalize failed: " + ex.Message
                        + ". Keep the .enflog source for recovery: " + session.Path)));
                }
            });
        }
        private void FinishScopeLogUi(string message)
        {
            _logFinalizing = false;
            if (LogStatus == null) return;
            LogStatus.Text = message;
            LogToggle.Content = "Start recording";
            LogToggle.IsEnabled = true;
            LogPath.IsEnabled = true;
            SetLogSelectionEnabled(true);
            if (_logClosePending)
            {
                _logClosePending = false;
                Close();
            }
        }
        private void OnScopeLogTick(object sender, EventArgs args)
        {
            var log = _scopeLog;
            if (log == null) return;
            if (log.Error != null) { StopScopeLogger(); return; }
            for (int ch = 0; ch < 2; ch++)
            {
                if ((ch == 0 ? Ch1Enable.IsChecked != true : Ch2Enable.IsChecked != true)) continue;
                if (!HasLogMetrics(ch) || _measurements == null || ch >= _measurements.Length) continue;
                var m = _measurements[ch];
                if (m == null || m.Count == 0) continue;
                double hz = MeasurementRateHz();
                double[] values = { m.Count, m.Vpp, m.Min, m.Max, m.Mean, m.Rms,
                    m.FrequencyHz(hz), m.Duty * 100.0, m.RiseSeconds(hz), m.FallSeconds(hz) };
                long ticks = DateTime.UtcNow.Ticks;
                string u = ChannelUnit(ch);
                for (int i = 0; i < values.Length; i++)
                {
                    if (!_logMetrics[ch, i] || double.IsNaN(values[i]) || double.IsInfinity(values[i])) continue;
                    string unit = i == 0 ? "count" : i == 6 ? "Hz" : i == 7 ? "%" : i >= 8 ? "s" : u;
                    log.TryAdd(ScopeLogKind.Measurement, ch, new[] { values[i] }, -1, 1, unit, LogMetricNames[i], ticks);
                }
            }
            LogStatus.Text = "Recording · " + log.WrittenValues.ToString("N0", CultureInfo.InvariantCulture)
                + " values · backlog " + (log.QueuedBytes / 1048576.0).ToString("F1", CultureInfo.InvariantCulture)
                + " MiB · refused " + log.RefusedValues.ToString("N0", CultureInfo.InvariantCulture)
                + (log.Error == null ? "" : " · WRITER ERROR: " + log.Error);
        }
        private void LogAcquiredStream(int ch, double[] values, long index, double rate, long gap, string provenance)
        {
            var log = _scopeLog;
            if (log == null || !_logWave[ch] || values.Length == 0) return;
            long ticks = DateTime.UtcNow.Ticks;
            string unit = ChannelUnit(ch);
            if (gap > 0) log.NoteGap(ch, gap, index, rate, unit, ticks);
            LogBlocks(log, ScopeLogKind.Waveform, ch, values, index, rate, unit, provenance, ticks);
        }
        private void LogScopeInput(int ch, double[] values, double rate)
        {
            var log = _scopeLog;
            if (log == null || !_logInput[ch] || values.Length == 0) return;
            LogBlocks(log, ScopeLogKind.ScopeInput, ch, values, -1, rate, ChannelUnit(ch),
                "post_decimation_front_end_pre_acquire_mode", DateTime.UtcNow.Ticks);
        }
        private static void LogBlocks(ScopeSessionWriter log, ScopeLogKind kind, int ch, double[] source,
            long index, double rate, string unit, string name, long ticks)
        {
            for (int off = 0; off < source.Length; off += ScopeSessionFormat.MaxValues)
            {
                int count = Math.Min(ScopeSessionFormat.MaxValues, source.Length - off);
                // Most acquisition slices already fit; avoid a second copy on that path.
                double[] slice = source;
                if (off != 0 || count != source.Length)
                { slice = new double[count]; Array.Copy(source, off, slice, 0, count); }
                log.TryAdd(kind, ch, slice, index < 0 ? -1 : index + off, rate, unit, name, ticks);
            }
        }
        private bool WantsLogFftSpectrum(int ch) { return _scopeLog != null && ch >= 0 && ch < 2 && _logFft[ch]; }
        private void LogScopeFft(int ch, ScopeTapHub.LiveFftChannelSnapshot snap)
        {
            var log = _scopeLog;
            if (log == null || ch < 0 || ch > 1 || !_logFft[ch] || !snap.Valid || snap.SpectrumDb == null) return;
            LogBlocks(log, ScopeLogKind.FftDb, ch, snap.SpectrumDb, 0, snap.BinWidthHz, "dB",
                "fft_" + snap.Window.ToString(), DateTime.UtcNow.Ticks);
        }
        private void OnLogOpen(object sender, RoutedEventArgs e)
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "ENF session (*.enflog)|*.enflog" };
            if (d.ShowDialog(this) != true) return;
            string path = d.FileName;
            int wantedChannel = LogReplayChannel.SelectedIndex;
            LogStatus.Text = "Reading bounded waveform preview on background worker…";
            Task.Run(() =>
            {
                try
                {
                    var samples = new List<double>();
                    double rate = 0; int channel = -1; int blocks = 0;
                    long nextIndex = -1; string provenance = null;
                    // A first contiguous acquired prefix (at most 1M values):
                    // never join different rates or cross a recorded gap.
                    foreach (var r in ScopeSessionFormat.Read(path))
                    {
                        if (r.Kind == ScopeLogKind.Gap && wantedChannel == r.Channel && blocks > 0
                            && (r.Name == "acquisition_gap" || r.Name == "writer_backpressure_Waveform")) break;
                        if (r.Kind != ScopeLogKind.Waveform || r.Channel != wantedChannel) continue;
                        if (channel < 0) { channel = r.Channel; rate = r.RateHz; provenance = r.Name; }
                        if (rate != r.RateHz || provenance != r.Name
                            || (nextIndex >= 0 && r.FirstIndex != nextIndex)
                            || samples.Count + r.Values.Length > 1000000) break;
                        samples.AddRange(r.Values); blocks++;
                        nextIndex = r.FirstIndex < 0 ? -1 : r.FirstIndex + r.Values.Length;
                    }
                    if (samples.Count == 0)
                    {
                        Dispatcher.BeginInvoke(new Action(() => LogStatus.Text = "No CH" + (wantedChannel + 1) + " waveform in this session."));
                        return;
                    }
                    double[] preview = samples.ToArray();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_running) Stop(null);
                        RetireFileViewJobs();
                        _loadedCapture = new CaptureData { SampleRateHz = rate, Samples = preview,
                            SourceType = "scope-session-preview/CH" + (channel + 1),
                            SourceParams = new Dictionary<string, object>(), SchemaVersion = 1 };
                        _loadedBigPath = null; _loadedBigCount = 0; _loadedBigHeader = null;
                        _loadedFileName = System.IO.Path.GetFileName(path);
                        DisplayLoadedCapture();
                        LogStatus.Text = "Opened CH" + (channel + 1) + " first contiguous waveform prefix (max 1,000,000 values). The complete multi-stream session remains on disk.";
                    }));
                }
                catch (Exception ex)
                {
                    string error = ex.Message;
                    Dispatcher.BeginInvoke(new Action(() => LogStatus.Text = "Cannot read session: " + error));
                }
            });
        }
    }
}
