using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Enf.OcsFFT.Core;              // R746f: Log lives here; a using is per-FILE, not per-partial-class
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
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
        private readonly long[] _planarLogCursorG = new long[2] { -1L, -1L };
        private double[] _planarLogRawScratch;
        private double[] _planarLogFeScratch;
        private double[] _planarLogOutScratch;
        private double[] _planarLogExactWave;
        private double[] _planarLogExactFe;
        private volatile ScopeSessionWriter _scopeLog;
        private bool _scopeLogTimerActive;
        private bool _logFinalizing;
        private bool _logConverting;
        private bool _logClosePending;
        private CancellationTokenSource _logConvertCancellation;
        // A preview is a request for the CURRENT screen, not a future right
        // to stop a newer run or overwrite a later file. Owned on dispatcher.
        private int _logPreviewGeneration;

        private void OnScopeLoggerWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_scopeLog == null && !_logFinalizing && !_logConverting) return;
            e.Cancel = true; // native writer and converter finish or cancel before window teardown
            _logClosePending = true;
            _logPreviewGeneration++; // close is not a future preview publication lease
            if (_scopeLog != null) StopScopeLogger();
            if (_logConvertCancellation != null) _logConvertCancellation.Cancel();
            LogStatus.Text = "Sealing native session before close; independent conversion is cancelling…";
        }
        private void CloseAfterScopeJobs()
        {
            if (!_logClosePending || _scopeLog != null || _logFinalizing || _logConverting) return;
            _logClosePending = false;
            Close();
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
            _logPreviewGeneration++; // recording intent must not be stopped by an older file-open post
            if (_scopeLog != null) { StopScopeLogger(); return; }
            if (_logFinalizing) return; // sealing is independent of the offline converter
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
            if (!selected)
            { LogStatus.Text = "Select at least one data stream; live recording always writes one native .enflog."; return; }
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
                if (File.Exists(path)) { LogStatus.Text = "Native session already exists; choose a fresh name: " + path; return; }
                _scopeLog = new ScopeSessionWriter(path);
            }
            catch (Exception ex) { LogStatus.Text = "Could not start session: " + ex.Message; return; }
            if (!_running)
            {
                StartRolling();
                if (!_running) { StopScopeLogger(); LogStatus.Text = "Acquisition did not start; session closed."; return; }
            }
            else if (_runPlanarLive && _runPlanarShadow != null)
            {
                var snap = _runPlanarShadow.Store.CaptureSnapshot();
                ResetDirectPlanarScopeLogger(snap.IsSeeded ? snap.PublishedG : -1L);
            }
            LogToggle.Content = "Stop recording";
            LogPath.IsEnabled = false;
            SetLogSelectionEnabled(false);
            _scopeLogTimerActive = true;
            LogStatus.Text = "Recording full-precision values · bounded 64 MiB queue. Watch backlog / loss below.";
        }
        internal bool AnyScopeLogWaveOrInputActive()
        {
            if (_scopeLog == null) return false;
            for (int ch = 0; ch < _logWave.Length && ch < _logInput.Length; ch++)
                if (_logWave[ch] || _logInput[ch]) return true;
            return false;
        }
        internal void ResetDirectPlanarScopeLogger(long initialCursorG)
        {
            for (int i = 0; i < _planarLogCursorG.Length; i++)
                _planarLogCursorG[i] = initialCursorG;
        }
        internal void ServiceDirectPlanarScopeLogger(
            PlanarLiveSession session, ScopeChannel[] chanCfg,
            AcquireMode acqMode, int decimFactor, int avgCount)
        {
            var log = _scopeLog;
            if (log == null || session == null || chanCfg == null || !AnyScopeLogWaveOrInputActive()) return;
            int d = decimFactor > 1 ? decimFactor : 1;
            long stepAlign = PlanarConditioningTracker.RawSamplesPerProcessingGroup(acqMode, d);
            // Refuse an unbounded geometry before any narrowing cast or
            // scratch allocation; the drain's fault path handles the error.
            if (stepAlign > PlanarAcquisitionStore.MaxSynchronizedDisplayPoints)
                throw new InvalidOperationException("Direct planar logging processing group exceeds its bounded input capacity.");
            const int targetChunk = 65536;
            int maxAlignedChunk = targetChunk - (targetChunk % (int)stepAlign);
            if (maxAlignedChunk < (int)stepAlign) maxAlignedChunk = (int)stepAlign;
            int scratchCap = maxAlignedChunk + (int)stepAlign + 16;
            if (_planarLogRawScratch == null || _planarLogRawScratch.Length < scratchCap)
                _planarLogRawScratch = new double[scratchCap];
            if (_planarLogFeScratch == null || _planarLogFeScratch.Length < scratchCap)
                _planarLogFeScratch = new double[scratchCap];
            if (_planarLogOutScratch == null || _planarLogOutScratch.Length < scratchCap)
                _planarLogOutScratch = new double[scratchCap];

            for (int ch = 0; ch < 2; ch++)
            {
                if (!_logWave[ch] && !_logInput[ch]) continue;
                int plane = session.GetPlaneForScopeChannel(ch);
                if (plane < 0 || ch >= chanCfg.Length || chanCfg[ch] == null) continue;
                ChannelLinearMap condMap = session.UpdateConditioningMap(plane, chanCfg[ch]);
                // An unstable conditioning boundary must not consume a raw
                // cursor. Retry on a later tick while samples are retained;
                // normal overrun reporting applies if retention expires.
                if (!condMap.IsValid) continue;
                for (int chunkIdx = 0; chunkIdx < 4; chunkIdx++)
                {
                    long wireStart, gapRawSkipped, publishedGOut, bufferedRemaining;
                    int gapEventsSkipped;
                    bool overflowed, holeCapped, rateCapped, estimated;
                    double rawRateHz;
                    int got = session.Store.TryCopyNextContiguousCalibratedSegment(
                        plane, ref _planarLogCursorG[ch], _planarLogRawScratch, maxAlignedChunk,
                        out wireStart, out gapRawSkipped, out gapEventsSkipped, out overflowed,
                        out holeCapped, out rateCapped, out rawRateHz, out estimated, out publishedGOut, out bufferedRemaining);
                    if (!(rawRateHz > 0.0)) break;

                    double effRate = PlanarConditioningTracker.EffectiveProcessedRateHz(rawRateHz, acqMode, d);
                    long outputIndex = got > 0
                        ? PlanarConditioningTracker.ExactOutputGridIndexOrUnknown(wireStart, acqMode, d) : -1L;
                    long recGap = (gapRawSkipped > 0 || overflowed) && effRate > 0.0
                        ? Math.Max(1L, (long)Math.Round(gapRawSkipped * effRate / rawRateHz))
                        : 0L;

                    int usable = got > 0 ? (got / (int)stepAlign) * (int)stepAlign : 0;
                    if (!holeCapped && !rateCapped && got > usable)
                        _planarLogCursorG[ch] = wireStart + usable;
                    int discardedTail = (rateCapped || holeCapped) ? got - usable : 0;
                    string tailName = rateCapped && holeCapped ? "planar_rate_gap_discarded_raw_tail"
                        : rateCapped ? "planar_rate_epoch_discarded_raw_tail" : "planar_gap_discarded_raw_tail";

                    if (usable <= 0)
                    {
                        if (recGap > 0 && _logWave[ch] && effRate > 0.0)
                            log.NoteGap(ch, recGap, outputIndex, effRate, ChannelUnit(ch), DateTime.UtcNow.Ticks);
                        NoteDirectPlanarDiscardedTail(log, ch, discardedTail, rawRateHz, tailName);
                        if (got == 0 || bufferedRemaining < stepAlign) break;
                        continue;
                    }

                    // The return is the number of finite values, NOT the
                    // copied length. All usable positions were filled, with
                    // NaNs for nonfinite or unavailable samples. Retain those
                    // positions rather than dropping the valid suffix.
                    PlanarConditioningTracker.ReadConditionedWindow(
                        session.Store, plane, wireStart, usable, condMap,
                        chanCfg[ch].BwLimit, rawRateHz, _planarLogRawScratch, 0);
                    int feLen = usable;

                    if (_logInput[ch])
                    {
                        if (d == 1)
                        {
                            if (_planarLogExactFe == null || _planarLogExactFe.Length != feLen)
                                _planarLogExactFe = new double[feLen];
                            Array.Copy(_planarLogRawScratch, 0, _planarLogExactFe, 0, feLen);
                            LogScopeInput(ch, _planarLogExactFe, rawRateHz);
                        }
                        else
                        {
                            int feOutLen;
                            PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(
                                _planarLogRawScratch, feLen, AcquireMode.Sample, d, 1,
                                _planarLogFeScratch, out feOutLen);
                            if (feOutLen > 0)
                            {
                                if (_planarLogExactFe == null || _planarLogExactFe.Length != feOutLen)
                                    _planarLogExactFe = new double[feOutLen];
                                Array.Copy(_planarLogFeScratch, 0, _planarLogExactFe, 0, feOutLen);
                                LogScopeInput(ch, _planarLogExactFe, rawRateHz / d);
                            }
                        }
                    }

                    if (_logWave[ch])
                    {
                        int outLen;
                        PlanarConditioningTracker.ProcessDecimatedAndAcquireMode(
                            _planarLogRawScratch, feLen, acqMode, d, avgCount,
                            _planarLogOutScratch, out outLen);
                        if (outLen > 0)
                        {
                            if (_planarLogExactWave == null || _planarLogExactWave.Length != outLen)
                                _planarLogExactWave = new double[outLen];
                            Array.Copy(_planarLogOutScratch, 0, _planarLogExactWave, 0, outLen);
                            string prov = "planar_" + acqMode.ToString() + "_D" + d.ToString(CultureInfo.InvariantCulture)
                                + "_N" + avgCount.ToString(CultureInfo.InvariantCulture);
                            LogAcquiredStream(ch, _planarLogExactWave, outputIndex, effRate, recGap, prov);
                        }
                        else if (recGap > 0 && effRate > 0.0)
                        {
                            log.NoteGap(ch, recGap, outputIndex, effRate, ChannelUnit(ch), DateTime.UtcNow.Ticks);
                        }
                    }

                    NoteDirectPlanarDiscardedTail(log, ch, discardedTail, rawRateHz, tailName);
                    if (bufferedRemaining < stepAlign) break;
                }
            }
        }

        // Incomplete processing groups cannot be joined across a gap or
        // different clocks. Record their raw length explicitly, not as a fabricated
        // physical gap or as an exact missing-output-sample count.
        private static void NoteDirectPlanarDiscardedTail(ScopeSessionWriter log, int ch, int rawSamples, double rawRateHz, string name)
        {
            if (rawSamples <= 0) return;
            log.TryAdd(ScopeLogKind.Measurement, ch, new[] { (double)rawSamples }, -1, rawRateHz,
                "raw samples", name, DateTime.UtcNow.Ticks);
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
            foreach (CheckBox box in new[] { Log1Wave, Log1Input, Log1Fft, Log2Wave, Log2Input, Log2Fft })
                box.IsEnabled = enabled;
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
            _scopeLog = null; // stop acquisition logging before waiting for the native writer
            _scopeLogTimerActive = false;
            _logFinalizing = true;
            LogToggle.IsEnabled = false;
            LogStatus.Text = "Capture stopped; sealing the ONE native .enflog in background…";
            Task.Run(() =>
            {
                string message;
                try
                {
                    session.Complete();
                    message = "Native session sealed: " + session.Path + " · "
                        + (session.WrittenValues == long.MaxValue ? "≥" : "")
                        + session.WrittenValues.ToString("N0", CultureInfo.InvariantCulture) + " values; "
                        + (session.RefusedValues == long.MaxValue ? "≥" : "")
                        + session.RefusedValues.ToString("N0", CultureInfo.InvariantCulture)
                        + " refused (gap-marked). Convert it separately below, whenever you want.";
                }
                catch (Exception ex)
                {
                    message = "Native session sealing FAILED: " + ex.Message
                        + ". Preserve this .enflog for inspection/recovery: " + session.Path;
                }
                // R743e: THE SEAL OUTLIVES THE WINDOW ON PURPOSE, SO THE
                // HAND-BACK MUST NOT.
                //
                // session.Complete() is a native flush and can take seconds.
                // It is deliberately off the close path's critical section --
                // OnWindowClosed calls StopScopeLogger() and does not wait.
                // That is right: closing must not block on a disk write. But
                // the post-back below had no window guard at all, while every
                // other late delivery in this panel has one (_scopeFftClosed,
                // _fileZoomPyramidClosed, _logClosePending, and the one
                // explicit HasShutdownStarted in LiveFft). If the window
                // closed during the flush, BeginInvoke throws
                // OperationCanceledException into a task nobody observes, and
                // the seal message -- the one that names the .enflog path --
                // is lost. The user closes the scope, the file is sealed, and
                // nothing ever says where it went.
                //
                // The seal itself still completes; only the UI hand-back is
                // skipped, and the path goes to the log instead.
                if (Dispatcher.HasShutdownStarted)
                {
                    Log.Info("Scope log sealed after the window closed: " + session.Path
                        + " — " + message);
                    return;
                }
                try
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_fileZoomPyramidClosed) return;   // the window's own close guard
                        if (!_logConverting) LogConvertSourcePath.Text = session.Path;
                        FinishScopeLogUi(message);
                    }));
                }
                catch (Exception ex)
                {
                    // A dispatcher that shut down between the check and the
                    // post: the window is gone, the seal is not.
                    Log.Info("Scope log sealed, hand-back skipped (" + ex.GetType().Name
                        + "): " + session.Path + " — " + message);
                }
            });
        }
        private void FinishScopeLogUi(string message)
        {
            _logFinalizing = false;
            if (LogStatus != null) LogStatus.Text = message;
            LogToggle.Content = "Start recording";
            LogToggle.IsEnabled = true;
            LogPath.IsEnabled = true;
            SetLogSelectionEnabled(true);
            CloseAfterScopeJobs();
        }
        internal void ServiceScopeLoggerTick()
        {
            if (_scopeLogTimerActive)
                OnScopeLogTick(this, EventArgs.Empty);
        }

        private void OnScopeLogTick(object sender, EventArgs args)
        {
            var log = _scopeLog;
            if (log == null) return;
            if (log.Error != null) { StopScopeLogger(); return; }
            if (IsPlanarIngressReadoutStalled()) return;
            for (int ch = 0; ch < 2; ch++)
            {
                if ((ch == 0 ? Ch1Enable.IsChecked != true : Ch2Enable.IsChecked != true)) continue;
                if (!HasLogMetrics(ch) || _measurements == null || ch >= _measurements.Length) continue;
                Enf.OcsFFT.Core.Acquisition.PlanarMeasurementSnapshot fastSnap;
                double[] values;
                if (TryGetFastMetricSnapshot(ch, out fastSnap))
                {
                    if (fastSnap.ConditionedWindowUnavailable) continue;
                    double observedFrequency = fastSnap.FrequencyHz;
                    double observedDuty = fastSnap.DutyCyclePercent;
                    values = new double[] { fastSnap.ValidSamples, fastSnap.Vpp, fastSnap.Min, fastSnap.Max, fastSnap.Mean, fastSnap.Rms,
                        observedFrequency > 0.0 ? observedFrequency : double.NaN,
                        observedFrequency > 0.0 && observedDuty > 0.0 ? observedDuty : double.NaN,
                        fastSnap.RiseTimeSeconds, fastSnap.FallTimeSeconds };
                }
                else
                {
                    if (IsFastMetricsReadoutOwned()) continue;
                    var m = _measurements[ch];
                    if (m == null || m.Count == 0) continue;
                    double hz = MeasurementRateHz();
                    double observedFrequency = m.FrequencyHz(hz);
                    double observedDuty = m.Duty;
                    // Zero is the meter's unavailable-period sentinel; omit
                    // both frequency and duty rows instead of recording zeros.
                    values = new double[] { m.Count, m.Vpp, m.Min, m.Max, m.Mean, m.Rms,
                        observedFrequency > 0.0 ? observedFrequency : double.NaN,
                        observedFrequency > 0.0 && observedDuty > 0.0 ? observedDuty * 100.0 : double.NaN,
                        m.RiseSeconds(hz), m.FallSeconds(hz) };
                }
                long ticks = DateTime.UtcNow.Ticks;
                string u = ChannelUnit(ch);
                for (int i = 0; i < values.Length; i++)
                {
                    if (!_logMetrics[ch, i] || double.IsNaN(values[i]) || double.IsInfinity(values[i])) continue;
                    string unit = i == 0 ? "count" : i == 6 ? "Hz" : i == 7 ? "%" : i >= 8 ? "s" : u;
                    log.TryAdd(ScopeLogKind.Measurement, ch, new[] { values[i] }, -1, 1, unit, LogMetricNames[i], ticks);
                }
            }
            LogStatus.Text = "Recording · " + (log.WrittenValues == long.MaxValue ? "≥" : "")
                + log.WrittenValues.ToString("N0", CultureInfo.InvariantCulture)
                + " values · backlog " + (log.QueuedBytes / 1048576.0).ToString("F1", CultureInfo.InvariantCulture)
                + " MiB · refused " + (log.RefusedValues == long.MaxValue ? "≥" : "")
                + log.RefusedValues.ToString("N0", CultureInfo.InvariantCulture)
                + (log.Error == null ? "" : " · WRITER ERROR: " + log.Error);
        }
        private void LogAcquiredStream(int ch, double[] values, long index, double rate, long gap, string provenance)
        {
            var log = _scopeLog;
            if (log == null || ch < 0 || ch >= _logWave.Length || !_logWave[ch] || values.Length == 0) return;
            long ticks = DateTime.UtcNow.Ticks;
            string unit = ChannelUnit(ch);
            if (gap > 0) log.NoteGap(ch, gap, index, rate, unit, ticks);
            LogBlocks(log, ScopeLogKind.Waveform, ch, values, index, rate, unit, provenance, ticks);
        }
        private void LogScopeInput(int ch, double[] values, double rate)
        {
            var log = _scopeLog;
            if (log == null || ch < 0 || ch >= _logInput.Length || !_logInput[ch] || values.Length == 0) return;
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
                snap.SpectrumDb, snap.BinWidthHz, snap.Unit, snap.Window.ToString(), DateTime.UtcNow.Ticks);
        }
        private void OnLogBrowseFull(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Native scope session (*.enflog)|*.enflog" };
            if (dialog.ShowDialog(this) != true) return;
            new ScopeSessionBrowserWindow(dialog.FileName, _profile) { Owner = this }.Show();
        }
        private void OnLogOpen(object sender, RoutedEventArgs e)
        {
            if (_scopeLog != null || _logFinalizing) return;
            // The modal file chooser pumps a nested dispatcher: retire an
            // older preview BEFORE showing it, not after the user picks.
            int generation = ++_logPreviewGeneration;
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "ENF session (*.enflog)|*.enflog" };
            if (d.ShowDialog(this) != true) return;
            // Modal dialogs pump the dispatcher: Run, a new recording, close,
            // or another file owner may have superseded this request while
            // the chooser was open. Do not even queue a stale file scan.
            if (generation != _logPreviewGeneration || _scopeLog != null
                || _logFinalizing || _logClosePending || _fileZoomPyramidClosed) return;
            string path = d.FileName;
            if (!_logConverting) LogConvertSourcePath.Text = path;
            int choice = LogReplayChannel.SelectedIndex;
            LogStatus.Text = "Verifying file and preparing bounded channel preview on background worker…";
            Task.Run(() =>
            {
                try
                {
                    ScopeSessionPreview preview = ScopeSessionPreview.Read(path, choice != 1, choice != 0);
                    ScopeSessionInspection audit = ScopeSessionFormat.Inspect(path);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (generation != _logPreviewGeneration || _fileZoomPyramidClosed || _logClosePending) return;
                        ShowScopeSessionPreview(path, preview, audit);
                    }));
                }
                catch (Exception ex)
                {
                    string error = ex.Message;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (generation != _logPreviewGeneration || _fileZoomPyramidClosed || _logClosePending) return;
                        LogStatus.Text = "Cannot read session: " + error;
                    }));
                }
            });
        }
        // A valid file record does not guarantee a drawable floating-point
        // axis. Check the entire proposed view before stopping acquisition or
        // replacing the previous glass: SetXRange silently rejects infinity.
        internal static bool TrySessionPreviewAxis(ScopeSessionPreview preview,
            out double[] starts, out double span)
        {
            starts = new double[2];
            span = 0;
            if (preview == null || preview.Samples == null || preview.Rates == null
                || preview.FirstIndices == null || preview.Samples.Length < 2
                || preview.Rates.Length < 2 || preview.FirstIndices.Length < 2) return false;
            long first = preview.TimeAligned
                ? Math.Min(preview.FirstIndices[0], preview.FirstIndices[1]) : 0;
            bool any = false;
            for (int ch = 0; ch < 2; ch++)
            {
                double[] samples = preview.Samples[ch];
                if (samples == null) return false;
                if (samples.Length == 0) continue;
                double rate = preview.Rates[ch];
                if (!(rate > 0) || double.IsNaN(rate) || double.IsInfinity(rate)) return false;
                double step = 1.0 / rate;
                if (preview.TimeAligned && (first < 0 || preview.FirstIndices[ch] < first)) return false;
                // Subtract *before* conversion: casting two indices above
                // 2^53 first can erase a real one-sample separation.
                double start = preview.TimeAligned
                    ? (double)(preview.FirstIndices[ch] - first) / rate : 0.0;
                // The last SAMPLE sits at (length-1)*step, not at length*step.
                // Using the exclusive end as the view overstates every short
                // file's span by one sample, and the visible right edge then
                // disagrees with the same window's own sample times.
                double end = start + (samples.Length - 1) * step;
                if (!(step > 0) || double.IsInfinity(step) || double.IsNaN(start)
                    || double.IsInfinity(start) || double.IsNaN(end) || double.IsInfinity(end)
                    || (samples.Length > 1 && !(end > start))
                    || (samples.Length > 1 && !(start + step > start))) return false;
                starts[ch] = start;
                span = Math.Max(span, end);
                any = true;
            }
            return any && span > 0 && !double.IsInfinity(span);
        }

        private void ShowScopeSessionPreview(string path, ScopeSessionPreview preview, ScopeSessionInspection audit)
        {
            int count = preview.Samples[0].Length + preview.Samples[1].Length;
            string integrity = audit.Complete ? (audit.Recovered ? "RECOVERED PREFIX" : "complete")
                : "INTERRUPTED/CORRUPT: only checksum-verified prefix; " + audit.Warning;
            if (audit.Legacy) integrity = "LEGACY UNCHECKSUMMED v1: " + audit.Warning;
            if (count == 0) { LogStatus.Text = "No selected-channel waveform in verified prefix. " + integrity; return; }
            double[] starts;
            double span;
            if (!TrySessionPreviewAxis(preview, out starts, out span))
            {
                LogStatus.Text = "Session preview refused: the selected channel time axis is not finite or resolvable. Previous display preserved.";
                return;
            }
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
            for (int ch = 0; ch < 2; ch++)
            {
                double[] samples = preview.Samples[ch];
                if (samples.Length == 0) continue;
                ScopeChart.SetLineData(ch, Transform(ch, samples), preview.Rates[ch], starts[ch],
                    _profile.ScopeMaxPointsPerRender);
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
            if (_scopeLog != null || _logFinalizing || _logClosePending) return;
            // A nested chooser must not resurrect an old request after a
            // run, preview, second recovery, or close has taken ownership.
            int generation = ++_logPreviewGeneration;
            var source = new Microsoft.Win32.OpenFileDialog { Filter = "ENF session (*.enflog)|*.enflog" };
            if (source.ShowDialog(this) != true) return;
            if (generation != _logPreviewGeneration || _scopeLog != null
                || _logFinalizing || _logClosePending || _fileZoomPyramidClosed) return;
            var target = new Microsoft.Win32.SaveFileDialog { Filter = "ENF session (*.enflog)|*.enflog",
                FileName = System.IO.Path.GetFileNameWithoutExtension(source.FileName) + ".recovered.enflog" };
            if (target.ShowDialog(this) != true) return;
            if (generation != _logPreviewGeneration || _scopeLog != null
                || _logFinalizing || _logClosePending || _fileZoomPyramidClosed) return;
            string from = source.FileName, to = target.FileName;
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
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (!_logConverting) LogConvertSourcePath.Text = to;
                        FinishScopeLogUi("Recovered " + original.Records
                            + " checksum-verified frames to " + to + ". Unknown tail NOT reconstructed. "
                            + (original.Warning ?? "") + " · convert separately below if desired.");
                    }));
                }
                catch (Exception ex)
                {
                    string message = ex.Message;
                    Dispatcher.BeginInvoke(new Action(() => FinishScopeLogUi("Recovery failed: " + message
                        + ". Original remains unchanged: " + from)));
                }
            });
        }
        private static ScopeSessionOutputFormat SelectedLogConvertFormat(int selectedIndex)
        {
            switch (selectedIndex)
            {
                case 0: return ScopeSessionOutputFormat.CsvPreview;
                case 1: return ScopeSessionOutputFormat.ExcelPreview;
                case 2: return ScopeSessionOutputFormat.Csv;
                case 3: return ScopeSessionOutputFormat.Excel;
                case 4: return ScopeSessionOutputFormat.Mat;
                case 5: return ScopeSessionOutputFormat.CsvGzip;
                default: throw new ArgumentOutOfRangeException("selectedIndex");
            }
        }
        private void OnLogConvertBrowseSource(object sender, RoutedEventArgs e)
        {
            if (_logConverting) return;
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Native session (*.enflog)|*.enflog" };
            if (dialog.ShowDialog(this) == true) LogConvertSourcePath.Text = dialog.FileName;
        }
        private void OnLogConvertBrowseDestination(object sender, RoutedEventArgs e)
        {
            if (_logConverting) return;
            ScopeSessionOutputFormat format = SelectedLogConvertFormat(LogConvertFormat.SelectedIndex);
            string extension = ScopeSessionConversion.Extension(format);
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = format == ScopeSessionOutputFormat.Csv || format == ScopeSessionOutputFormat.CsvPreview
                    ? "Text CSV (*.csv)|*.csv"
                    : format == ScopeSessionOutputFormat.CsvGzip
                    ? "Compressed full CSV (*.csv.gz)|*.csv.gz"
                    : format == ScopeSessionOutputFormat.Excel || format == ScopeSessionOutputFormat.ExcelPreview
                    ? "Excel workbook (*.xlsx)|*.xlsx" : "MATLAB file (*.mat)|*.mat",
                DefaultExt = extension, AddExtension = true, OverwritePrompt = false,
                FileName = (string.IsNullOrWhiteSpace(LogConvertSourcePath.Text) ? "scope"
                    : System.IO.Path.GetFileNameWithoutExtension(LogConvertSourcePath.Text.Trim()))
                    + (format == ScopeSessionOutputFormat.CsvPreview || format == ScopeSessionOutputFormat.ExcelPreview
                        ? "-view" : "-full") + extension
            };
            if (dialog.ShowDialog(this) == true) LogConvertDestinationPath.Text = dialog.FileName;
        }
        private void OnLogConvertToggle(object sender, RoutedEventArgs e)
        {
            if (_logConverting)
            {
                if (_logConvertCancellation != null) _logConvertCancellation.Cancel();
                LogConvertToggle.IsEnabled = false;
                LogConvertStatus.Text = "Cancelling conversion; incomplete output will be removed. Native source is untouched…";
                return;
            }
            string source = LogConvertSourcePath.Text.Trim(), destination = LogConvertDestinationPath.Text.Trim();
            ScopeSessionOutputFormat format;
            try { format = SelectedLogConvertFormat(LogConvertFormat.SelectedIndex); }
            catch (Exception ex) { LogConvertStatus.Text = ex.Message; return; }
            if (source.Length == 0 || destination.Length == 0)
            { LogConvertStatus.Text = "Select both the native input and a NEW destination path."; return; }
            long sourceBytes = 0;
            try { if (System.IO.File.Exists(source)) sourceBytes = new System.IO.FileInfo(source).Length; }
            catch (IOException ex) { LogConvertStatus.Text = ex.Message; return; }
            catch (UnauthorizedAccessException ex) { LogConvertStatus.Text = ex.Message; return; }
            if (format == ScopeSessionOutputFormat.Excel && sourceBytes > 8L * 1024 * 1024
                && MessageBox.Show(this,
                    "Full XLSX writes one row for EVERY sample. Large recordings can take minutes to convert "
                    + "and Excel may not open the result. Excel-friendly view preserves min/max and gaps "
                    + "in a bounded workbook; full CSV/MAT or .enflog preserve every sample. Continue anyway?",
                    "Full-resolution Excel warning", MessageBoxButton.YesNo, MessageBoxImage.Warning)
                    != MessageBoxResult.Yes) return;
            _logConverting = true;
            var cancellation = new CancellationTokenSource();
            _logConvertCancellation = cancellation;
            LogConvertSourcePath.IsEnabled = false;
            LogConvertBrowseSource.IsEnabled = false;
            LogConvertDestinationPath.IsEnabled = false;
            LogConvertBrowseDestination.IsEnabled = false;
            LogConvertFormat.IsEnabled = false;
            LogConvertToggle.Content = "Cancel conversion";
            LogConvertStatus.Text = "Checking completed native session; conversion runs independently in background…";
            Task.Run(() =>
            {
                string message;
                try
                {
                    ScopeSessionInspection inspected = ScopeSessionConversion.Convert(source, destination, format,
                        cancellation.Token, (done, total) =>
                        {
                            string stage = format == ScopeSessionOutputFormat.Mat && done < 0
                                ? "MAT metadata frames " + (-done).ToString("N0", CultureInfo.InvariantCulture)
                                : (format == ScopeSessionOutputFormat.Mat ? "MAT values "
                                    : format == ScopeSessionOutputFormat.Csv || format == ScopeSessionOutputFormat.CsvPreview
                                        || format == ScopeSessionOutputFormat.CsvGzip
                                        ? "CSV rows " : "Excel rows ")
                                    + done.ToString("N0", CultureInfo.InvariantCulture);
                            ReportLogConvertProgress(stage + " · conversion continues; native source untouched");
                        });
                    message = "Converted to ONE " + ScopeSessionConversion.Extension(format) + " file: "
                        + destination + ". Source .enflog retained. "
                        + (format == ScopeSessionOutputFormat.CsvPreview || format == ScopeSessionOutputFormat.ExcelPreview
                            ? "EXCEL-FRIENDLY VIEW: min/max per interval, not all samples; offsets and gaps retained. " : "")
                        + (inspected.Recovered ? "RECOVERED PREFIX; unknown tail NOT reconstructed. " : "")
                        + (inspected.Legacy ? "Legacy ENFLOG1: source is unchecksummed." : "");
                }
                catch (OperationCanceledException)
                { message = "Conversion cancelled; incomplete output removed. Native source retained: " + source; }
                catch (Exception ex)
                { message = "Conversion refused/failed: " + ex.Message + ". Native source retained: " + source; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _logConverting = false;
                    if (ReferenceEquals(_logConvertCancellation, cancellation)) _logConvertCancellation = null;
                    cancellation.Dispose();
                    LogConvertStatus.Text = message;
                    LogConvertToggle.Content = "Start conversion";
                    LogConvertToggle.IsEnabled = true;
                    LogConvertSourcePath.IsEnabled = true;
                    LogConvertBrowseSource.IsEnabled = true;
                    LogConvertDestinationPath.IsEnabled = true;
                    LogConvertBrowseDestination.IsEnabled = true;
                    LogConvertFormat.IsEnabled = true;
                    CloseAfterScopeJobs();
                }));
            });
        }
        private long _logConvertLastProgress;
        private void ReportLogConvertProgress(string text)
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            if (now - _logConvertLastProgress < System.Diagnostics.Stopwatch.Frequency / 2) return;
            _logConvertLastProgress = now;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_logConverting && _logConvertCancellation != null
                    && !_logConvertCancellation.IsCancellationRequested) LogConvertStatus.Text = text;
            }));
        }
    }
}
