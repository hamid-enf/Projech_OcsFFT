// Normal Logic Analyzer decoded-data display/record gate. Separate from Trigger.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Signals.Decoders;

namespace Enf.OcsFFT.App.Views
{
    public partial class LogicAnalyzerWindow
    {
        private sealed class GateDecoderJob
        {
            public IDecoder Decoder;
            public DecoderConfig Config;
            public string Scope;
            public bool[] AvailableLanes;
            public bool Parallel;
        }
        private sealed class GateScanBatch
        {
            public long From;
            public long Through;
            public int[] Seams;
            public List<CaptureEvent> Events = new List<CaptureEvent>();
            public string Failure;
        }
        private DecodedGateCondition _gateStart, _gateEnd;
        // Only post-match presentation sees this filter. The gate scanner
        // always matches Start/End against the unfiltered decoded stream.
        private DecodedValueIgnoreFilter _displayIgnore = DecodedValueIgnoreFilter.Parse(null);
        private DecodedIntervalGate _gate;
        private List<GateDecoderJob> _gateJobs;
        private int[] _gateFilters;
        private Task<GateScanBatch> _gateTask;
        private long _gateNext;
        private int _gateRate;
        private int _gateRun;
        private string _gateFile;
        private bool _gateRecord;
        private string _gateFailure;
        private bool _finiteGateArmed, _finiteGateRecord;
        private DecodedGateCondition _finiteGateStart, _finiteGateEnd;
        private string _finiteGateFile;

        private void RefreshGateRecordChoice()
        {
            // Choosing a file is optional for a display-only gate. A stale
            // "No file selected" label beside a perfectly valid Live filter
            // makes the separate ring-retention failure look like a file error.
            if (GateFileText == null || GateChooseFileButton == null) return;
            bool record = GateRecordCheck != null && GateRecordCheck.IsChecked == true;
            GateChooseFileButton.IsEnabled = !_liveRunning && record;
            GateFileText.Text = !record ? "Display only — no file needed"
                : string.IsNullOrEmpty(_gateFile) ? "Choose .enfla file before Record"
                : Path.GetFileName(_gateFile);
            GateFileText.ToolTip = record ? _gateFile : null;
        }

        private void ChooseGateFile(object sender, RoutedEventArgs e)
        {
            if (_liveRunning || GateRecordCheck.IsChecked != true) return;
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Choose decoded LA record path before starting Live",
                Filter = "ENF LA session (*.enfla)|*.enfla",
                DefaultExt = ".enfla", AddExtension = true, FileName = "decoded-record.enfla"
            };
            if (dialog.ShowDialog(this) != true) return;
            _gateFile = dialog.FileName;
            RefreshGateRecordChoice();
        }

        private static string GateFormat(System.Windows.Controls.ComboBox combo)
        {
            return combo.SelectedIndex == 1 ? "Decimal" : combo.SelectedIndex == 2 ? "Hex" : "Text";
        }

        // Call only after all ordinary Live admission checks and before arming.
        private bool ArmDecodedGate()
        {
            _gate = null;
            _gateStart = null;
            _gateEnd = null;
            _gateTask = null;
            _gateFailure = null;
            if (DecodedGateCheck.IsChecked != true)
            {
                _displayIgnore = DecodedValueIgnoreFilter.Parse(null);
                if (GateRecordCheck.IsChecked == true)
                {
                    HintText.Text = "Select Decoded display gate to enable Record.";
                    return false;
                }
                return true;
            }
            if (TriggerCheck.IsChecked == true)
            {
                HintText.Text = "Decoded display filter is a normal-LA mode; disable hardware Trigger for this run. Its settings are preserved.";
                return false;
            }
            try
            {
                _gateStart = DecodedGateCondition.Parse(GateStartBox.Text, GateFormat(GateStartFormat));
                _gateEnd = string.IsNullOrWhiteSpace(GateEndBox.Text) ? null
                    : DecodedGateCondition.Parse(GateEndBox.Text, GateFormat(GateEndFormat));
                _displayIgnore = DecodedValueIgnoreFilter.Parse(GateIgnoreBox.Text);
                _gateRecord = GateRecordCheck.IsChecked == true;
                if (_gateRecord && (string.IsNullOrEmpty(_gateFile)
                    || !string.Equals(Path.GetExtension(_gateFile), ".enfla", StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException("Choose an .enfla destination before starting Record.");
                HarvestEditor();
                _gateFilters = (int[])_laneMinSamples.Clone();
                _gateJobs = new List<GateDecoderJob>();
                for (int i = 0; i < _instances.Count; i++)
                {
                    DecoderInstanceCfg inst = _instances[i];
                    if (inst.DecoderIndex < 0 || inst.DecoderIndex >= _decoders.Length
                        || _decoders[inst.DecoderIndex] is ActivityDecoder) continue;
                    DecoderConfig config = SnapshotDecoderConfig(inst.Config);
                    bool pinsOff = false;
                    foreach (KeyValuePair<string, int> pin in config.PinMap)
                        if (pin.Value < 0 || pin.Value >= _liveLaneExtent
                            || pin.Value >= _laneOn.Length || !_laneOn[pin.Value]) pinsOff = true;
                    if (pinsOff) continue;
                    _gateJobs.Add(new GateDecoderJob { Decoder = _decoders[inst.DecoderIndex],
                        Config = config, Scope = "gate-instance-" + i.ToString(CultureInfo.InvariantCulture),
                        AvailableLanes = LaneVisibility(),
                        Parallel = _decoders[inst.DecoderIndex] is ParallelBusDecoder });
                }
                if (_gateJobs.Count == 0) throw new ArgumentException("Enable at least one configured protocol decoder with active pins.");
                _gateNext = 0;
                if (_autoDecodeTimer != null) _autoDecodeTimer.Stop();
                _gateRate = 0; // latch the board-reported rate with the first retained samples
                _gateRun++;
                GateStatusText.Text = "Waiting for decoded start";
                DecodedGateCheck.IsEnabled = GateRecordCheck.IsEnabled = GateChooseFileButton.IsEnabled = false;
                GateStartBox.IsEnabled = GateEndBox.IsEnabled = GateIgnoreBox.IsEnabled = false;
                GateStartFormat.IsEnabled = GateEndFormat.IsEnabled = false;
                DecodeButton.IsEnabled = false;
                return true;
            }
            catch (Exception ex)
            {
                HintText.Text = "Decoded gate refused: " + ex.Message;
                return false;
            }
        }

        private void ReleaseDecodedGateControls()
        {
            DecodedGateCheck.IsEnabled = GateRecordCheck.IsEnabled = true;
            RefreshGateRecordChoice();
            GateStartBox.IsEnabled = GateEndBox.IsEnabled = GateIgnoreBox.IsEnabled = true;
            GateStartFormat.IsEnabled = GateEndFormat.IsEnabled = true;
            DecodeButton.IsEnabled = true;
        }

        private void AdvanceDecodedGate()
        {
            if (_gateStart == null || !_liveRunning || _gateFailure != null || _liveRecord == null) return;
            if (System.Threading.Interlocked.Read(ref _liveIngestRefused) > 0)
            {
                FailDecodedGate("The host ingest buffer refused raw samples; the missing interval has no reliable decoded match.");
                return;
            }
            if (_gateTask != null)
            {
                if (!_gateTask.IsCompleted) return;
                Task<GateScanBatch> done = _gateTask;
                _gateTask = null;
                try { ApplyGateBatch(done.GetAwaiter().GetResult()); }
                catch (Exception ex) { FailDecodedGate("Decoder scan failed: " + ex.Message); }
                if (!_liveRunning || _gateFailure != null) return;
                if (_gate != null && _gate.Complete) { StopLive(true); return; }
            }
            long oldest, newest;
            lock (_liveGate)
            {
                oldest = _liveRecord.OldestAbsoluteSample;
                newest = oldest + _liveRecord.Count;
            }
            if (_gate != null && _gate.Started && !_gate.RequiresEnd)
            {
                if (DecodedGateRetention.RecordLost(_gateRecord, _gate.StartSample,
                    oldest, newest, LaSessionFile.MaxLaWords))
                    FailDecodedGate("The complete decoded Record was evicted or exceeded the 50M-word file limit.");
                else if (_liveRate != _gateRate)
                    FailDecodedGate("Board sample rate changed during the decoded interval.");
                return;
            }
            int guard = _gateRate > 0 ? DecodedGateRetention.ScanGuardSamples(_gateRate) : 0;
            if (oldest > _gateNext || (_gateNext > 0 && oldest > Math.Max(0, _gateNext - guard)))
            {
                FailDecodedGate("Decoded " + (_gate != null && _gate.Started ? "End" : "Start")
                    + " cannot be certified: the live ring rotated past unscanned raw input or its decoder context. "
                    + "Oldest retained=" + oldest.ToString("N0", CultureInfo.InvariantCulture)
                    + ", next to scan=" + _gateNext.ToString("N0", CultureInfo.InvariantCulture)
                    + ", context=" + guard.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples. Lower the capture rate or increase Live memory for temporary backlog "
                    + "(memory cannot fix a persistently slower decoder). Record requires an unbroken interval.");
                return;
            }
            if (_gate != null && _gate.Started && DecodedGateRetention.RecordLost(
                _gateRecord, _gate.StartSample, oldest, newest, LaSessionFile.MaxLaWords))
            {
                FailDecodedGate("The complete decoded Record was evicted or exceeded the 50M-word file limit.");
                return;
            }
            if (_gateRate != 0 && _liveRate != _gateRate)
            {
                FailDecodedGate("Board sample rate changed during the decoded interval.");
                return;
            }
            if (_gateRate == 0 && newest > _gateNext)
            {
                _gateRate = _liveRate;
                if (_gateRate <= 0) { FailDecodedGate("No valid board sample rate."); return; }
                _gate = new DecodedIntervalGate(_gateStart, _gateEnd, _gateRate);
            }
            if (_gate == null) return;
            int owned = DecodedGateRetention.ScanOwnedSamples(_gateRate);
            if (newest - _gateNext < owned + guard) return;
            long from = Math.Max(oldest, _gateNext - guard);
            long through = _gateNext + owned + guard;
            uint[] words;
            int[] seams;
            long[] gaps;
            try
            {
                lock (_liveGate)
                    words = _liveRecord.SliceAbsolute(from, through, owned + guard * 2,
                        out seams, out gaps);
            }
            catch (InvalidOperationException ex) { FailDecodedGate(ex.Message); return; }
            int rate = _gateRate;
            int lanes = _liveLaneExtent;
            int[] filters = _gateFilters;
            List<GateDecoderJob> jobs = _gateJobs;
            long begin = _gateNext;
            _gateTask = Task.Run(() => DecodeGateBatch(words, seams, from, begin,
                begin + owned, rate, lanes, filters, jobs));
        }

        private static GateScanBatch DecodeGateBatch(uint[] words, int[] seams, long from,
            long begin, long through, int rate, int lanes, int[] filters, List<GateDecoderJob> jobs)
        {
            var batch = new GateScanBatch { From = begin, Through = through,
                Seams = seams.Where(s => from + s >= begin && from + s < through)
                    .Select(s => (int)(from + s - begin)).ToArray() };
            try
            {
                int suppressed;
                uint[] shown = LogicFilter.Apply(words, Enf.OcsFFT.Core.Channels.ChannelCatalog.DigitalInputCount,
                    filters, 0, 0, seams, out suppressed);
                var capture = new LogicCapture(shown, rate, lanes) { SegmentStarts = seams };
                for (int i = 0; i < jobs.Count; i++)
                {
                    GateDecoderJob job = jobs[i];
                    DecoderResult result = job.Parallel
                        ? ((ParallelBusDecoder)job.Decoder).Decode(capture, job.Config, job.AvailableLanes)
                        : job.Decoder.Decode(capture, job.Config);
                    if (result == null || result.Error != null)
                    {
                        batch.Failure = job.Decoder.Name + ": " + (result == null ? "no decode result" : result.Error);
                        break;
                    }
                    SeamSafeRows.EnforceAndReport(capture, result);
                    // Visual bit-cell caps do not lose byte rows and cannot
                    // invalidate a text display gate. A true ROW cap does:
                    // report its exact warning so the user can distinguish it.
                    string lostRows = DecodedGateCoverage.FirstBlockingWarning(result.Warnings);
                    if (lostRows != null)
                    {
                        batch.Failure = job.Decoder.Name + ": " + lostRows
                            + " The first decoded match cannot be certified; use a shorter decode window.";
                        break;
                    }
                    DecoderResult shifted = OffsetDecoderResult(result, from / (double)rate);
                    foreach (CaptureEvent entry in DecodeEvents.FromDecoderResult(job.Decoder.Name, shifted, job.Scope))
                    {
                        long sample = (long)Math.Floor(entry.TimeSeconds * rate + 0.001);
                        if (sample < begin || sample >= through) continue;
                        // Never accept a possibly unfinished row at the look-ahead edge.
                        if (entry.EndSeconds.HasValue && entry.EndSeconds.Value * rate >= from + words.Length)
                            continue;
                        if (entry.FrameGroup == null) entry.FrameGroup = job.Scope;
                        batch.Events.Add(entry);
                    }
                }
                batch.Events.Sort((a, b) => a.TimeSeconds.CompareTo(b.TimeSeconds));
            }
            catch (Exception ex) { batch.Failure = ex.Message; }
            return batch;
        }

        private void ApplyGateBatch(GateScanBatch batch)
        {
            if (batch.Failure != null) { FailDecodedGate(batch.Failure); return; }
            bool wasWaiting = !_gate.Started;
            int si = 0;
            foreach (CaptureEvent entry in batch.Events)
            {
                long sample = (long)Math.Floor(entry.TimeSeconds * _gateRate + 0.001);
                while (si < batch.Seams.Length && batch.From + batch.Seams[si] <= sample)
                { _gate.Gap(); si++; }
                if (_gate.Feed(entry)) break;
            }
            while (si++ < batch.Seams.Length) _gate.Gap();
            _gateNext = batch.Through;
            if (_gate.Started)
            {
                if (wasWaiting) _liveFollow = true;
                _liveDirty = true;
                GateStatusText.Text = _gate.Complete ? "First interval complete" : "Displaying from first decoded match";
            }
            else GateStatusText.Text = "Scanning decoded raw input (" + _gateNext.ToString("N0", CultureInfo.InvariantCulture) + ")";
        }

        private void FailDecodedGate(string reason)
        {
            _gateFailure = reason;
            GateStatusText.Text = "STOP: " + reason;
            if (_liveRunning) StopLive(false);
            // Preserve the last verified display when a display-only scan
            // fails; erasing it makes a transient refusal look like data loss.
            if (_gateRecord || _gate == null || !_gate.Started) LaneChart.ClearAll();
            string recordNote = _gateRecord ? " No .enfla file was saved." : "";
            HintText.Text = "Decoded display gate stopped with warning: " + reason + recordNote;
            MessageBox.Show(this, reason + recordNote,
                "Decoded LA display gate stopped", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        // Finite Capture/synthetic Capture: decide before the first publish,
        // not after a pre-match frame has already reached the chart.
        private bool TryPublishFiniteGate(uint[] raw, string source, int lanes, double rate)
        {
            if (!_finiteGateArmed) return false;
            try
            {
                DecodedGateCondition start = _finiteGateStart;
                DecodedGateCondition end = _finiteGateEnd;
                bool record = _finiteGateRecord;
                if (record && (string.IsNullOrEmpty(_finiteGateFile)
                    || !string.Equals(Path.GetExtension(_finiteGateFile), ".enfla", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Choose an .enfla destination before Capture.");
                if (raw == null || raw.Length < 2 || raw.Length > LaSessionFile.MaxLaWords)
                    throw new InvalidOperationException("Finite decoded input is empty or over the .enfla 50M-word ceiling.");
                HarvestEditor();
                ReadLaneSetup((int)rate);
                var jobs = new List<GateDecoderJob>();
                for (int i = 0; i < _instances.Count; i++)
                {
                    DecoderInstanceCfg inst = _instances[i];
                    if (inst.DecoderIndex < 0 || inst.DecoderIndex >= _decoders.Length
                        || _decoders[inst.DecoderIndex] is ActivityDecoder) continue;
                    DecoderConfig config = SnapshotDecoderConfig(inst.Config);
                    bool pinsOff = false;
                    foreach (KeyValuePair<string, int> pin in config.PinMap)
                        if (pin.Value < 0 || pin.Value >= lanes || pin.Value >= _laneOn.Length
                            || !_laneOn[pin.Value]) pinsOff = true;
                    if (pinsOff) continue;
                    jobs.Add(new GateDecoderJob { Decoder = _decoders[inst.DecoderIndex], Config = config,
                        Scope = "finite-instance-" + i.ToString(CultureInfo.InvariantCulture),
                        AvailableLanes = LaneVisibility(), Parallel = _decoders[inst.DecoderIndex] is ParallelBusDecoder });
                }
                if (jobs.Count == 0) throw new InvalidOperationException("Enable at least one configured protocol decoder with active pins.");
                var gate = new DecodedIntervalGate(start, end, rate);
                int[] allSeams = LogicFilter.BuildSeamIndexArray(raw.Length, _rawSegmentLength,
                    _rawSegmentOffset, _rawSegmentStarts);
                int[] filters = (int[])_laneMinSamples.Clone();
                int owned = Math.Min(262144, Math.Max(1024, (int)rate / 20));
                int guard = Math.Min(65536, Math.Max(128, (int)rate / 100));
                for (long cursor = 0; cursor < raw.Length && !gate.Complete; )
                {
                    long through = Math.Min(raw.Length, cursor + owned);
                    long from = Math.Max(0, cursor - guard);
                    long after = Math.Min(raw.Length, through + guard);
                    uint[] slice = new uint[after - from];
                    Array.Copy(raw, from, slice, 0, slice.Length);
                    var localSeams = allSeams.Where(v => v > from && v < after)
                        .Select(v => (int)(v - from)).ToArray();
                    GateScanBatch batch = Task.Run(() => DecodeGateBatch(slice, localSeams, from,
                        cursor, through, (int)rate, lanes, filters, jobs)).GetAwaiter().GetResult();
                    if (batch.Failure != null) throw new InvalidOperationException(batch.Failure);
                    int si = 0;
                    foreach (CaptureEvent entry in batch.Events)
                    {
                        long sample = (long)Math.Floor(entry.TimeSeconds * rate + 0.001);
                        while (si < batch.Seams.Length && batch.From + batch.Seams[si] <= sample)
                        { gate.Gap(); si++; }
                        if (gate.Feed(entry)) break;
                    }
                    while (si++ < batch.Seams.Length) gate.Gap();
                    cursor = through;
                }
                if (!gate.Started)
                {
                    LaneChart.ClearAll();
                    _capture = null;
                    GateStatusText.Text = "No decoded start match in finite capture";
                    HintText.Text = GateStatusText.Text;
                    _finiteGateArmed = false;
                    return true;
                }
                long endSample = gate.Complete ? gate.EndExclusiveSample : raw.Length;
                if (endSample <= gate.StartSample || endSample > raw.Length)
                    throw new InvalidOperationException("The decoded interval fell outside the finite raw capture.");
                int length = (int)(endSample - gate.StartSample);
                var selected = new uint[length];
                Array.Copy(raw, gate.StartSample, selected, 0, length);
                int[] selectedSeams = allSeams.Where(v => v > gate.StartSample && v < endSample)
                    .Select(v => (int)(v - gate.StartSample)).ToArray();
                bool save = record && gate.Complete;
                if (record && !gate.Complete)
                    save = MessageBox.Show(this, "No decoded end match was found. Save the incomplete finite interval?",
                        "Save incomplete decoded record?", MessageBoxButton.YesNo, MessageBoxImage.Question)
                        == MessageBoxResult.Yes;
                _rawSegmentLength = 0;
                _rawSegmentOffset = 0;
                _rawSegmentStarts = selectedSeams;
                _rawSegmentGaps = null; // .enfla stores known boundaries; finite gaps have no measured durations here
                _rawStartSample = gate.StartSample;
                PublishCapture(selected, selected.Length, "decoded interval · " + source,
                    recordRateHz: rate, recordLanes: lanes);
                LaneChart.SetViewWindow(0, selected.Length / rate, false);
                if (save)
                {
                    LaSessionDocument document = BuildLaSessionDocument(Path.GetFileNameWithoutExtension(_finiteGateFile));
                    document.Config["decoded_gate.start_sample"] = gate.StartSample.ToString(CultureInfo.InvariantCulture);
                    document.Config["decoded_gate.complete"] = gate.Complete ? "true" : "false";
                    LaSessionFile.Save(_finiteGateFile, document);
                    GateStatusText.Text = "Saved " + Path.GetFileName(_finiteGateFile);
                }
                else GateStatusText.Text = "First decoded interval displayed";
            }
            catch (Exception ex)
            {
                _capture = null;
                LaneChart.ClearAll();
                GateStatusText.Text = "Finite decoded gate refused: " + ex.Message;
                HintText.Text = GateStatusText.Text;
                MessageBox.Show(this, ex.Message, "Finite decoded LA gate", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            _finiteGateArmed = false;
            return true;
        }

        private void DrainStoppedGate()
        {
            if (_gate == null || _gateFailure != null) return;
            if (_gate.Started && !_gate.RequiresEnd)
            {
                // No End to look for: the already-open interval runs to Stop.
                // Capacity still bounds what can honestly be published.
                long oldest, newest;
                lock (_liveGate)
                { oldest = _liveRecord.OldestAbsoluteSample; newest = oldest + _liveRecord.Count; }
                if (DecodedGateRetention.RecordLost(_gateRecord, _gate.StartSample,
                    oldest, newest, LaSessionFile.MaxLaWords))
                    _gateFailure = "Complete decoded Record was evicted or exceeded the 50M-word file limit before Stop.";
                return;
            }
            while (!_gate.Complete)
            {
                long oldest, newest;
                uint[] words;
                int[] seams;
                long[] gaps;
                int owned = DecodedGateRetention.ScanOwnedSamples(_gateRate);
                int guard = DecodedGateRetention.ScanGuardSamples(_gateRate);
                long through, from, end;
                lock (_liveGate)
                {
                    oldest = _liveRecord.OldestAbsoluteSample;
                    newest = oldest + _liveRecord.Count;
                    if (_gateNext >= newest) break;
                    if (oldest > _gateNext || (_gate.Started && DecodedGateRetention.RecordLost(
                        _gateRecord, _gate.StartSample, oldest, newest, LaSessionFile.MaxLaWords)))
                    { _gateFailure = "Unscanned End input was evicted, or the complete Record exceeded capacity before Stop."; break; }
                    through = Math.Min(newest, _gateNext + owned);
                    from = Math.Max(oldest, _gateNext - guard);
                    end = Math.Min(newest, through + guard);
                    if (end - from < 2) break;
                    words = _liveRecord.SliceAbsolute(from, end, owned + guard * 2,
                        out seams, out gaps);
                }
                GateScanBatch batch = Task.Run(() => DecodeGateBatch(words, seams, from,
                    _gateNext, through, _gateRate, _liveLaneExtent,
                    _gateFilters, _gateJobs)).GetAwaiter().GetResult();
                ApplyGateBatch(batch);
                if (_gateFailure != null) break;
            }
        }

        // Called after the capture worker has been stopped and staged input drained.
        // Return true when the normal (ungated) Stop snapshot must be suppressed.
        private bool FinishDecodedGate(bool publish)
        {
            if (_gateStart == null) return false;
            Task<GateScanBatch> pending = _gateTask;
            _gateTask = null;
            if (pending != null && publish && _gateFailure == null)
            {
                try
                {
                    if (pending.Wait(10000)) ApplyGateBatch(pending.GetAwaiter().GetResult());
                    else _gateFailure = "The pending decoder pass did not finish before Stop.";
                }
                catch (Exception ex) { _gateFailure = ex.Message; }
            }
            if (publish && _gateFailure == null)
            {
                if (System.Threading.Interlocked.Read(ref _liveIngestRefused) > 0)
                    _gateFailure = "Host ingest refused raw samples before Stop.";
                try { if (_gateFailure == null) DrainStoppedGate(); }
                catch (Exception ex) { _gateFailure = ex.Message; }
            }
            ReleaseDecodedGateControls();
            if (!publish || _gateFailure != null || _gate == null || !_gate.Started)
            {
                if (publish)
                {
                    if (_gateRecord || _gate == null || !_gate.Started) LaneChart.ClearAll();
                    GateStatusText.Text = _gateFailure == null
                        ? "Stopped without a decoded start match" : "Stopped: " + _gateFailure;
                }
                _gateStart = null;
                return true;
            }
            bool save = _gateRecord && _gate.Complete;
            if (_gateRecord && !_gate.Complete)
                save = MessageBox.Show(this,
                    "The decoded interval has no end match. Save the incomplete range to the chosen .enfla file?",
                    "Save incomplete decoded record?", MessageBoxButton.YesNo, MessageBoxImage.Question)
                    == MessageBoxResult.Yes;
            long first = _gate.StartSample;
            bool clipped = false;
            uint[] words;
            int[] seams;
            long[] gaps;
            try
            {
                lock (_liveGate)
                {
                    long oldest = _liveRecord.OldestAbsoluteSample;
                    long after = _gate.Complete ? _gate.EndExclusiveSample
                        : oldest + _liveRecord.Count;
                    int maximum = _gateRecord ? (int)LaSessionFile.MaxLaWords : _liveFreezeLimitSamples;
                    first = DecodedGateRetention.FirstVisible(_gateRecord, _gate.StartSample,
                        oldest, after, maximum);
                    clipped = first > _gate.StartSample;
                    words = _liveRecord.SliceAbsolute(first, after, maximum, out seams, out gaps);
                }
                _rawSegmentLength = 0;
                _rawSegmentOffset = 0;
                _rawSegmentStarts = seams;
                _rawSegmentGaps = gaps;
                _rawStartSample = first;
                _captureRate = _gateRate;
                PublishCapture(words, words.Length, "decoded LA display interval", recordRateHz: _gateRate,
                    recordLanes: _liveLaneExtent);
                LaneChart.SetViewWindow(0, words.Length / (double)_gateRate, false);
                if (save)
                {
                    LaSessionDocument document = BuildLaSessionDocument(Path.GetFileNameWithoutExtension(_gateFile));
                    document.Config["decoded_gate.start_sample"] = first.ToString(CultureInfo.InvariantCulture);
                    document.Config["decoded_gate.complete"] = _gate.Complete ? "true" : "false";
                    LaSessionFile.Save(_gateFile, document);
                    GateStatusText.Text = "Saved " + Path.GetFileName(_gateFile);
                }
                else GateStatusText.Text = clipped
                    ? "Displayed retained tail of decoded interval; older samples were not kept (no Record)"
                    : "First decoded interval displayed";
            }
            catch (Exception ex)
            {
                if (_gateRecord) LaneChart.ClearAll();
                string action = save ? "Decoded record could not be saved: "
                    : "Decoded display interval could not be published: ";
                GateStatusText.Text = action + ex.Message;
                HintText.Text = GateStatusText.Text;
                MessageBox.Show(this, ex.Message, save ? "Decoded LA record not saved"
                    : "Decoded LA display failed", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            _gateStart = null;
            return true;
        }
    }
}
