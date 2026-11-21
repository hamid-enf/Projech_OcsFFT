using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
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
        private readonly CheckBox[,] _logFftMetricChecks = new CheckBox[2, ScopeSessionSelection.FftMetricCount];
        private readonly bool[][] _logFftMetrics = { new bool[ScopeSessionSelection.FftMetricCount], new bool[ScopeSessionSelection.FftMetricCount] };
        private readonly bool[] _logWave = new bool[2], _logInput = new bool[2], _logFft = new bool[2];
        private volatile ScopeSessionWriter _scopeLog;
        private DispatcherTimer _scopeLogTimer;
        private bool _logFinalizing;
        private bool _logClosePending;
        private CancellationTokenSource _logExportCancellation;

        private void OnScopeLoggerWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_scopeLog == null && !_logFinalizing) return;
            e.Cancel = true; // keep the process alive until the native file is sealed
            _logClosePending = true;
            if (_scopeLog != null) StopScopeLogger();
            if (_logExportCancellation != null) _logExportCancellation.Cancel();
            LogStatus.Text = "Sealing native session and cancelling external exports before close; keep the .enflog file.";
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
                WrapPanel fftPanel = ch == 0 ? Log1FftMetrics : Log2FftMetrics;
                for (int i = 0; i < ScopeSessionSelection.FftMetricCount; i++)
                {
                    var check = new CheckBox { Content = ScopeSessionSelection.MetricName(i),
                        Margin = new Thickness(0, 0, 12, 4),
                        ToolTip = "FFT snapshot · " + ScopeSessionSelection.MetricUnit(i, "V")
                            + " (channel quantity unit for amplitude/DC/RMS)" };
                    _logFftMetricChecks[ch, i] = check;
                    fftPanel.Children.Add(check);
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
            if (_logFinalizing)
            {
                if (_logExportCancellation != null)
                {
                    _logExportCancellation.Cancel();
                    LogStatus.Text = "Cancelling exports; sealing/preserving the native .enflog…";
                }
                return;
            }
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
                for (int i = 0; i < ScopeSessionSelection.FftMetricCount; i++)
                {
                    _logFftMetrics[ch][i] = _logFftMetricChecks[ch, i].IsChecked == true;
                    selected |= _logFftMetrics[ch][i];
                }
                bool enabled = ch == 0 ? Ch1Enable.IsChecked == true : Ch2Enable.IsChecked == true;
                if (!enabled && (_logWave[ch] || _logInput[ch] || _logFft[ch] || HasLogMetrics(ch) || HasLogFftMetrics(ch)))
                { LogStatus.Text = "CH" + (ch + 1) + " is disabled; enable it or unselect its streams."; return; }
                selected |= _logWave[ch] || _logInput[ch] || _logFft[ch];
            }
            if (!selected || (LogNative.IsChecked != true && LogCsv.IsChecked != true
                && LogExcel.IsChecked != true && LogMat.IsChecked != true))
            { LogStatus.Text = "Select at least one data stream and one output format."; return; }
            var fftConfig = ScopeTapHub.GetLiveFftConfig();
            bool fftCh1 = _logFft[0] || HasLogFftMetrics(0), fftCh2 = _logFft[1] || HasLogFftMetrics(1);
            if ((fftCh1 || fftCh2) && (!fftConfig.Enabled
                || (fftCh1 && !fftConfig.ComputeCh1) || (fftCh2 && !fftConfig.ComputeCh2)))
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
        private bool HasLogFftMetrics(int ch)
        {
            for (int i = 0; i < ScopeSessionSelection.FftMetricCount; i++)
                if (_logFftMetrics[ch][i]) return true;
            return false;
        }
        private void SetLogSelectionEnabled(bool enabled)
        {
            foreach (CheckBox box in new[] { Log1Wave, Log1Input, Log1Fft, Log2Wave, Log2Input, Log2Fft,
                LogNative, LogCsv, LogExcel, LogMat }) box.IsEnabled = enabled;
            foreach (CheckBox box in _logMetricChecks) box.IsEnabled = enabled;
            foreach (CheckBox box in _logFftMetricChecks) box.IsEnabled = enabled;
            LogReplayChannel.IsEnabled = enabled;
            LogOpenButton.IsEnabled = enabled;
            LogRecoverButton.IsEnabled = enabled;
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
            var cancellation = new CancellationTokenSource();
            _logExportCancellation = cancellation;
            LogToggle.Content = "Cancel exports";
            LogToggle.IsEnabled = true; // STOP is complete; cancel is safe while the native writer seals
            LogStatus.Text = "Capture stopped. Sealing the native session; Cancel exports preserves .enflog.";
            Task.Run(() =>
            {
                string message;
                try
                {
                    session.Complete();
                    string path = session.Path;
                    string stem = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path), System.IO.Path.GetFileNameWithoutExtension(path));
                    string outputs = native ? path : "";
                    string warning = null;
                    bool keepNative = native;
                    cancellation.Token.ThrowIfCancellationRequested();
                    if (excel)
                    {
                        try
                        {
                            SetScopeLogProgress("Excel preflight (at most 1,000,000 rows / 4 workbooks)…");
                            int parts = ScopeSessionExport.ExcelFiles(path, stem + ".xlsx", cancellation.Token,
                                (done, total) => SetScopeLogProgress("Excel " + done.ToString("N0", CultureInfo.InvariantCulture)
                                    + " / " + total.ToString("N0", CultureInfo.InvariantCulture)
                                    + " rows · Cancel exports keeps .enflog"));
                            outputs += " · XLSX " + stem + ".xlsx (" + parts + " file(s))";
                        }
                        catch (ScopeSessionExcelLimitException ex)
                        {
                            keepNative = true;
                            warning = "XLSX SKIPPED: " + ex.Message;
                            SetScopeLogProgress(warning);
                        }
                    }
                    cancellation.Token.ThrowIfCancellationRequested();
                    if (csv)
                    {
                        SetScopeLogProgress("Writing CSV · Cancel exports keeps .enflog…");
                        ScopeSessionExport.CsvFile(path, stem + ".csv", cancellation.Token);
                        outputs += " · CSV " + stem + ".csv";
                    }
                    cancellation.Token.ThrowIfCancellationRequested();
                    if (mat)
                    {
                        SetScopeLogProgress("Writing MAT · Cancel exports keeps .enflog…");
                        int parts = ScopeSessionExport.MatFiles(path, stem + ".mat", cancellation.Token);
                        outputs += " · MAT " + stem + ".mat (" + parts + " file(s) + manifest)";
                    }
                    cancellation.Token.ThrowIfCancellationRequested();
                    long lost = session.RefusedValues, written = session.WrittenValues;
                    if (!keepNative) File.Delete(path); // only after all selected exports succeeded
                    message = "Stopped. Saved " + written.ToString("N0", CultureInfo.InvariantCulture)
                        + " values; " + lost.ToString("N0", CultureInfo.InvariantCulture)
                        + " refused (gap-marked). " + outputs
                        + (warning == null ? "" : " · " + warning + " Native: " + path);
                }
                catch (OperationCanceledException)
                {
                    message = "Capture stopped; exports cancelled. Native session retained: " + session.Path;
                }
                catch (Exception ex)
                {
                    message = "Export/finalize failed: " + ex.Message
                        + ". Keep the .enflog source for recovery: " + session.Path;
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (ReferenceEquals(_logExportCancellation, cancellation)) _logExportCancellation = null;
                    cancellation.Dispose();
                    FinishScopeLogUi(message);
                }));
            });
        }
        private void SetScopeLogProgress(string message)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_logFinalizing && LogStatus != null && _logExportCancellation != null
                    && !_logExportCancellation.IsCancellationRequested) LogStatus.Text = message;
            }));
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
            if (log == null || ch < 0 || ch > 1 || !snap.Valid
                || (!_logFft[ch] && !HasLogFftMetrics(ch))) return;
            double[] scalars = { snap.BlockLength, snap.BinWidthHz, snap.FundamentalHz,
                snap.FundamentalDb, snap.FundamentalAmplitudeV, snap.ThdPercent,
                snap.SnrDb, snap.SinadDb, snap.Enob, snap.SfdrDb, snap.NoiseFloorDb,
                snap.DcOffsetV, snap.RmsV, snap.SampleRateHz };
            ScopeSessionSelection.WriteFft(log, ch, scalars, _logFftMetrics[ch], _logFft[ch],
                snap.SpectrumDb, snap.BinWidthHz, ChannelUnit(ch), snap.Window.ToString(), DateTime.UtcNow.Ticks);
        }
        private void OnLogOpen(object sender, RoutedEventArgs e)
        {
            if (_scopeLog != null || _logFinalizing) return;
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "ENF session (*.enflog)|*.enflog" };
            if (d.ShowDialog(this) != true) return;
            string path = d.FileName;
            int choice = LogReplayChannel.SelectedIndex;
            LogStatus.Text = "Verifying file and preparing bounded channel preview on background worker…";
            Task.Run(() =>
            {
                try
                {
                    ScopeSessionPreview preview = ScopeSessionPreview.Read(path, choice != 1, choice != 0);
                    ScopeSessionInspection audit = ScopeSessionFormat.Inspect(path);
                    Dispatcher.BeginInvoke(new Action(() => ShowScopeSessionPreview(path, preview, audit)));
                }
                catch (Exception ex)
                {
                    string error = ex.Message;
                    Dispatcher.BeginInvoke(new Action(() => LogStatus.Text = "Cannot read session: " + error));
                }
            });
        }
        private void ShowScopeSessionPreview(string path, ScopeSessionPreview preview, ScopeSessionInspection audit)
        {
            int count = preview.Samples[0].Length + preview.Samples[1].Length;
            string integrity = audit.Complete ? (audit.Recovered ? "RECOVERED PREFIX" : "complete")
                : "INTERRUPTED/CORRUPT: only checksum-verified prefix; " + audit.Warning;
            if (audit.Legacy) integrity = "LEGACY UNCHECKSUMMED v1: " + audit.Warning;
            if (count == 0) { LogStatus.Text = "No selected-channel waveform in verified prefix. " + integrity; return; }
            if (_running) Stop(null);
            RetireFileViewJobs();
            _loadedCapture = null; // never pass a two-channel preview to the single-channel .enfcap file tools
            _loadedBigPath = null; _loadedBigCount = 0; _loadedBigHeader = null;
            _loadedFileName = System.IO.Path.GetFileName(path);
            SetFileMeasurementWindow(null, -1);
            _triggerMode = true;
            _activeSampleRate = preview.Rates[0] > 0 ? preview.Rates[0] : preview.Rates[1];
            ApplyGraticule();
            ScopeChart.ClearAll();
            if (ScopeZoomChart != null) ScopeZoomChart.ClearAll();
            long first = preview.TimeAligned ? Math.Min(preview.FirstIndices[0], preview.FirstIndices[1]) : 0;
            double span = 0;
            for (int ch = 0; ch < 2; ch++)
            {
                double[] samples = preview.Samples[ch];
                if (samples.Length == 0) continue;
                double t0 = preview.TimeAligned ? (preview.FirstIndices[ch] - first) / preview.Rates[ch] : 0;
                ScopeChart.SetLineData(ch, Transform(ch, samples), preview.Rates[ch], t0,
                    _profile.ScopeMaxPointsPerRender);
                span = Math.Max(span, t0 + samples.Length / preview.Rates[ch]);
            }
            _lastWindowT0 = 0;
            _lastWindowSpanSeconds = span;
            ScopeChart.SetXRange(0, Math.Max(span, 1.0 / _activeSampleRate));
            ShowGoControls(false);
            string alignment = preview.Samples[0].Length > 0 && preview.Samples[1].Length > 0
                ? (preview.TimeAligned ? "CH1+CH2 aligned by recorded index/rate (device clock integrity not independently verified)"
                    : "CH1+CH2 zero-origin preview ONLY; wire synchronization unverified")
                : "single available channel";
            LogStatus.Text = "Preview: CH1 " + preview.Samples[0].Length.ToString("N0", CultureInfo.InvariantCulture)
                + " + CH2 " + preview.Samples[1].Length.ToString("N0", CultureInfo.InvariantCulture)
                + " values (max 1M/channel) · " + alignment + " · " + integrity;
            ConfigHint.Text = "Session preview " + _loadedFileName + " · " + alignment + " · " + integrity
                + " · complete multi-stream data remain on disk.";
        }
        private void OnLogRecover(object sender, RoutedEventArgs e)
        {
            if (_scopeLog != null || _logFinalizing) return;
            var source = new Microsoft.Win32.OpenFileDialog { Filter = "ENF session (*.enflog)|*.enflog" };
            if (source.ShowDialog(this) != true) return;
            var target = new Microsoft.Win32.SaveFileDialog { Filter = "ENF session (*.enflog)|*.enflog",
                FileName = System.IO.Path.GetFileNameWithoutExtension(source.FileName) + ".recovered.enflog" };
            if (target.ShowDialog(this) != true) return;
            string from = source.FileName, to = target.FileName;
            bool csv = LogCsv.IsChecked == true, excel = LogExcel.IsChecked == true, mat = LogMat.IsChecked == true;
            _logFinalizing = true;
            LogToggle.IsEnabled = false;
            LogOpenButton.IsEnabled = false;
            LogRecoverButton.IsEnabled = false;
            LogStatus.Text = "Recovering verified prefix to a NEW file; original is untouched…";
            Task.Run(() =>
            {
                try
                {
                    ScopeSessionInspection original = ScopeSessionFormat.Recover(from, to);
                    string stem = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(to), System.IO.Path.GetFileNameWithoutExtension(to));
                    string warning = null;
                    if (excel)
                    {
                        try { ScopeSessionExport.ExcelFiles(to, stem + ".xlsx"); }
                        catch (ScopeSessionExcelLimitException ex) { warning = "XLSX SKIPPED: " + ex.Message; }
                    }
                    if (csv) ScopeSessionExport.CsvFile(to, stem + ".csv");
                    if (mat) ScopeSessionExport.MatFiles(to, stem + ".mat");
                    Dispatcher.BeginInvoke(new Action(() => FinishScopeLogUi("Recovered " + original.Records
                        + " checksum-verified frames to " + to + ". Unknown tail NOT reconstructed. "
                        + (original.Warning ?? "") + (warning == null ? "" : " · " + warning)
                        + (csv || mat || excel && warning == null ? " · completed selected external exports" : ""))));
                }
                catch (Exception ex)
                {
                    string message = ex.Message;
                    Dispatcher.BeginInvoke(new Action(() => FinishScopeLogUi("Recovery/export failed: " + message
                        + ". Original remains unchanged: " + from)));
                }
            });
        }
    }
}
