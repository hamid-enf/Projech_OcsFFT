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
        // Skip masks the published table/chart after ordinary decoding;
        // the gate scanner still matches against the original decoded stream.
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
        private string _gateSourceLabel;
        private uint _gateLaneMask;
        private bool _finiteGateArmed, _finiteGateRecord;
        private bool _finiteGateScanBusy;
        private int _finiteGateScanGeneration;
        private System.Threading.CancellationTokenSource _finiteGateScanCancellation;
        private DecodedValueIgnoreFilter _finitePreviousIgnore;
        private double? _finitePreviousFrom, _finitePreviousTo;
        private GateDecoderJob _finiteGateJob;
        private DecodedGateCondition _finiteGateStart, _finiteGateEnd;
        private string _finiteGateFile;
        // Selection for the decoded table/guides only. Raw waveform and
        // ordinary capture/export retain every sample. Times are relative to
        // the currently published raw window, unlike live absolute indices.
        private double? _displayGateFromSeconds, _displayGateToSeconds;

        private void RefreshGateInstanceChoices()
        {
            if (GateInstanceCombo == null || !GateInstanceCombo.IsEnabled) return;
            int prior = GateInstanceCombo.SelectedIndex;
            GateInstanceCombo.Items.Clear();
            for (int i = 0; i < _instances.Count; i++)
            {
                var item = new System.Windows.Controls.ComboBoxItem
                {
                    Content = "#" + (i + 1).ToString(CultureInfo.InvariantCulture)
                        + " " + InstanceTabTitle(_instances[i]),
                    ToolTip = InstanceTooltip(_instances[i])
                };
                GateInstanceCombo.Items.Add(item);
            }
            if (_instances.Count > 0)
                GateInstanceCombo.SelectedIndex = prior >= 0 && prior < _instances.Count
                    ? prior : Math.Max(0, Math.Min(_selectedInstance, _instances.Count - 1));
        }

        private GateDecoderJob SelectedGateJob(int index, int lanes, string prefix)
        {
            if (index < 0 || index >= _instances.Count)
                throw new ArgumentException("Choose one decoder instance for the display filter.");
            DecoderInstanceCfg inst = _instances[index];
            if (inst.DecoderIndex < 0 || inst.DecoderIndex >= _decoders.Length
                || _decoders[inst.DecoderIndex] is ActivityDecoder)
                throw new ArgumentException("Choose a configured protocol decoder, not Activity.");
            DecoderConfig config = SnapshotDecoderConfig(inst.Config);
            IDecoder decoder = _decoders[inst.DecoderIndex];
            uint mask = 0;
            foreach (DecoderPin pin in decoder.Pins)
            {
                int? lane = config.LaneOf(pin.Role);
                if (!lane.HasValue)
                {
                    if (pin.Required)
                        throw new ArgumentException("Selected " + decoder.Name + " requires pin " + pin.Role + ".");
                    continue;
                }
                if (lane.Value < 0 || lane.Value >= lanes || lane.Value >= _laneOn.Length
                    || !_laneOn[lane.Value])
                    throw new ArgumentException("Selected " + decoder.Name + " pin " + pin.Role
                        + " is not on an active capture lane.");
                mask |= 1u << lane.Value;
            }
            if (decoder is ParallelBusDecoder)
            {
                int? d0 = config.LaneOf(ParallelBusDecoder.D0Pin);
                int width;
                if (!d0.HasValue || !int.TryParse(config.Option(ParallelBusDecoder.WidthOption, "8"),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out width)
                    || width < 1 || width > 16 || d0.Value + width > lanes)
                    throw new ArgumentException("Parallel gate data width is outside active lanes.");
                for (int dataLane = d0.Value; dataLane < d0.Value + width; dataLane++)
                {
                    if (dataLane >= _laneOn.Length || !_laneOn[dataLane])
                        throw new ArgumentException("Parallel gate needs active data lane D" + dataLane + ".");
                    mask |= 1u << dataLane;
                }
            }
            if (mask == 0) throw new ArgumentException("Selected decoder has no active mapped lane.");
            _gateLaneMask = mask;
            _gateSourceLabel = "#" + (index + 1).ToString(CultureInfo.InvariantCulture)
                + " " + InstanceTabTitle(inst);
            return new GateDecoderJob { Decoder = decoder, Config = config,
                Scope = prefix + index.ToString(CultureInfo.InvariantCulture),
                AvailableLanes = LaneVisibility(), Parallel = decoder is ParallelBusDecoder };
        }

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
            _displayGateFromSeconds = _displayGateToSeconds = null;
            LaneChart.SetDecodedGateOverlay(null, null, 0, null);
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
                _gateJobs = new List<GateDecoderJob> { SelectedGateJob(
                    GateInstanceCombo.SelectedIndex, _liveLaneExtent, "gate-instance-") };
                // Ordinary decode may run for Skip masking before Start, but
                // its table/guides must stay empty until the first match.
                _displayGateFromSeconds = double.PositiveInfinity;
                _gateNext = 0;
                if (_autoDecodeTimer != null) _autoDecodeTimer.Stop();
                _gateRate = 0; // latch the board-reported rate with the first retained samples
                _gateRun++;
                GateStatusText.Text = "Watching " + _gateSourceLabel + " for decoded Start";
                DecodedGateCheck.IsEnabled = GateRecordCheck.IsEnabled = GateChooseFileButton.IsEnabled = false;
                GateInstanceCombo.IsEnabled = false;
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
            DecodedGateCheck.IsEnabled = GateRecordCheck.IsEnabled = GateInstanceCombo.IsEnabled = true;
            RefreshGateInstanceChoices();
            RefreshGateRecordChoice();
            GateStartBox.IsEnabled = GateEndBox.IsEnabled = GateIgnoreBox.IsEnabled = true;
            GateStartFormat.IsEnabled = GateEndFormat.IsEnabled = true;
            DecodeButton.IsEnabled = true;
        }

        private static int GateScanGuard(int rate, GateDecoderJob job)
        {
            int guard = DecodedGateRetention.ScanGuardSamples(rate);
            if (job == null || job.Config == null) return guard;

            // F-43 (DMX/NEC/1-Wire): no configurable baud — guard must carry
            // one whole worst-case frame whatever the capture rate.
            if (job.Decoder is DmxDecoder)
                return DecodedGateRetention.ScanTimeGuard(rate, 23000.0);
            if (job.Decoder is NecIrDecoder)
                return DecodedGateRetention.ScanTimeGuard(rate, 87000.0);
            if (job.Decoder is OneWireDecoder)
                return DecodedGateRetention.ScanTimeGuard(rate, 10000.0);

            // F-43 (CAN): 29-bit/extended + 8 data bytes + stuffing is
            // bounded well under 180 bit-times at the configured bitrate.
            if (job.Decoder is CanWireDecoder)
            {
                long canBaud;
                if (!long.TryParse(job.Config.Option("bitrate", "125000"), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out canBaud) || canBaud <= 0)
                    return guard; // the decoder itself will give the precise invalid-option error
                return DecodedGateRetention.ScanFrameGuard(rate, canBaud, 17, 10);
            }

            // F-43 (LIN): the "auto" default falls back to the same 9600 the
            // decoder falls back to; 12 bytes covers sync..checksum with
            // framing margin (break included in the byte budget).
            if (job.Decoder is LinDecoder)
            {
                string baudText = job.Config.Option(LinDecoder.BaudOption, LinDecoder.BaudAuto).Trim();
                long linBaud;
                if (string.Equals(baudText, LinDecoder.BaudAuto, StringComparison.OrdinalIgnoreCase)
                    || baudText.Length == 0)
                    linBaud = LinDecoder.BaudFallback;
                else if (!long.TryParse(baudText, NumberStyles.Integer, CultureInfo.InvariantCulture, out linBaud)
                    || linBaud <= 0)
                    return guard; // the decoder itself will give the precise invalid-option error
                return DecodedGateRetention.ScanFrameGuard(rate, linBaud, 12, 10);
            }

            int bytes = job.Decoder is ModbusRtuDecoder ? 256
                : job.Decoder is ModbusAsciiDecoder ? 515
                : job.Decoder is UartDecoder ? 1 : 0;
            if (bytes == 0) return guard;
            long baud;
            int dataBits, stopBits;
            if (!long.TryParse(job.Config.Option("baud", "9600"), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out baud) || baud <= 0
                || !int.TryParse(job.Config.Option("data-bits", "8"), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out dataBits) || dataBits < 5 || dataBits > 8
                || !int.TryParse(job.Config.Option("stop-bits", "1"), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out stopBits) || stopBits < 1 || stopBits > 2)
                return guard; // the decoder itself will give the precise invalid-option error
            int bits = 1 + dataBits + stopBits
                + (job.Config.Option("parity", "none") == "none" ? 0 : 1);
            return DecodedGateRetention.ScanFrameGuard(rate, baud, bytes, bits);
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
                try
                {
                    if (done.IsFaulted || done.IsCanceled)
                    {
                        Exception inner = null;
                        if (done.Exception != null) inner = done.Exception.InnerException;
                        throw inner ?? new InvalidOperationException("Decoder scan failed.");
                    }
                    ApplyGateBatch(done.Result);   // already completed — never blocks the UI thread
                }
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
            int guard = 0;
            try
            {
                if (_gateRate > 0 || _liveRate > 0)
                    guard = GateScanGuard(_gateRate > 0 ? _gateRate : _liveRate,
                        _gateJobs == null || _gateJobs.Count == 0 ? null : _gateJobs[0]);
            }
            catch (InvalidOperationException ex) { FailDecodedGate(ex.Message); return; }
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
                    // The Manchester decoder intentionally withholds verified
                    // bytes after a real seam. A stateless later slice could
                    // forget that seam and invent alignment. Fail closed for
                    // this gate rather than certify a post-gap pseudo-byte.
                    if (job.Decoder is ManchesterDecoder && seams.Length != 0)
                    {
                        batch.Failure = "Manchester alignment after a discontinuity is not certifiable by bounded gate slices.";
                        break;
                    }
                    DecoderResult result = job.Parallel
                        ? ((ParallelBusDecoder)job.Decoder).Decode(capture, job.Config, job.AvailableLanes)
                        : job.Decoder.Decode(capture, job.Config);
                    if (result == null || result.Error != null)
                    {
                        batch.Failure = job.Decoder.Name + ": " + (result == null ? "no decode result" : result.Error);
                        break;
                    }
                    SeamSafeRows.EnforceAndReport(capture, result);
                    if (job.Decoder is ModbusRtuDecoder)
                    {
                        long rtuBaud;
                        if (!long.TryParse(job.Config.Option("baud", "9600"),
                            NumberStyles.Integer, CultureInfo.InvariantCulture, out rtuBaud)
                            || rtuBaud <= 0)
                        {
                            batch.Failure = "RTU gate cannot certify an invalid baud.";
                            break;
                        }
                        foreach (DecoderRow row in result.Rows)
                        {
                            if (row.Kind != "rtu" && row.Kind != "rtu-tx") continue;
                            long startSample = (long)Math.Floor(row.StartSeconds * rate + 0.001) + from;
                            if (startSample < begin || startSample >= through) continue;
                            if (!DecodedGateCoverage.RtuTrailingIdleObserved(capture, row, rtuBaud))
                            {
                                batch.Failure = "RTU CRC-valid candidate lacks observed trailing t3.5 silence "
                                    + "inside this scan window; decoded gate cannot certify its frame boundary.";
                                break;
                            }
                        }
                        if (batch.Failure != null) break;
                    }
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
                        if (entry.EndSeconds.HasValue && entry.EndSeconds.Value * rate > from + words.Length + 1e-7)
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
                _displayGateFromSeconds = _gate.StartSample / (double)_gateRate;
                _displayGateToSeconds = _gate.Complete
                    ? (double?)(_gate.EndExclusiveSample / (double)_gateRate) : null;
                LaneChart.SetDecodedGateOverlay(_displayGateFromSeconds, _displayGateToSeconds,
                    _gateLaneMask, _gateSourceLabel);
                GateStatusText.Text = _gate.Complete ? "First interval complete · " + _gateSourceLabel
                    : "Start matched · " + _gateSourceLabel + " (region open)";
            }
            else
            {
                GateStatusText.Text = "Scanning " + _gateSourceLabel + " (" + _gateNext.ToString("N0", CultureInfo.InvariantCulture) + ")";
                DecodeCountText.Text = "Waiting for Start on " + _gateSourceLabel
                    + "; decoded rows remain hidden until the first match";
            }
        }

        private void FailDecodedGate(string reason)
        {
            _gateFailure = reason;
            GateStatusText.Text = "STOP: " + reason;
            if (_liveRunning) StopLive(true);
            // A matcher failure invalidates the selected interval, not the
            // real raw samples already received. Freeze them for inspection
            // and ordinary seam-aware decode; never save a gated .enfla.
            string recordNote = _gateRecord ? " No .enfla file was saved." : "";
            HintText.Text = "Decoded display gate stopped with warning: " + reason + recordNote;
            MessageBox.Show(this, reason + recordNote,
                "Decoded LA display gate stopped", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private void RestrictDecodedResultToGate(DecoderResult result)
        {
            if (result == null || !_displayGateFromSeconds.HasValue) return;
            double first = _displayGateFromSeconds.Value;
            double last = _displayGateToSeconds ?? double.PositiveInfinity;
            // Decimal seconds reconstructed from a sample boundary can differ
            // by a few ulps. Admit only a sub-sample rounding error, never an
            // actually preceding/following whole sample.
            double epsilon = _captureRate > 0 ? 1e-7 / _captureRate : 1e-12;
            result.Rows.RemoveAll(row => row == null || row.StartSeconds < first - epsilon
                || row.EndSeconds > last + epsilon);
            result.Annotations.RemoveAll(a => a == null || a.StartSeconds < first - epsilon
                || a.EndSeconds > last + epsilon);
            result.BitAnnotations.RemoveAll(a => a == null || a.StartSeconds < first - epsilon
                || a.EndSeconds > last + epsilon);
        }

        private void SaveGateInterval(string file, uint[] words, int[] seams,
            double rate, int lanes, long absoluteStart, bool complete)
        {
            var document = new LaSessionDocument
            {
                Name = Path.GetFileNameWithoutExtension(file),
                AppTag = Enf.OcsFFT.Core.BuildInfo.Tag,
                SampleRateHz = rate,
                LaneCount = lanes,
                Words = words,
                WordsAreUnfiltered = true,
                SegmentStarts = seams,
                Config = CollectSessionConfig()
            };
            document.Config["decoded_gate.start_sample"] = absoluteStart.ToString(CultureInfo.InvariantCulture);
            document.Config["decoded_gate.complete"] = complete ? "true" : "false";
            LaSessionFile.Save(file, document);
        }

        // Finite Capture/synthetic Capture: decide before the first publish,
        // not after a pre-match frame has already reached the chart.
        private async Task<bool> TryPublishFiniteGate(uint[] raw, string source, int lanes, double rate)
        {
            if (!_finiteGateArmed) return false;
            _finiteGateScanBusy = true;
            int generation = ++_finiteGateScanGeneration;
            var cancellation = new System.Threading.CancellationTokenSource();
            _finiteGateScanCancellation = cancellation;
            bool publishedRaw = false;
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
                if (_finiteGateJob == null)
                    throw new InvalidOperationException("No decoder instance was latched for this Capture.");
                foreach (KeyValuePair<string, int> pin in _finiteGateJob.Config.PinMap)
                    if (pin.Value >= lanes)
                        throw new InvalidOperationException("The selected decoder's mapped pin is outside this capture.");
                var jobs = new List<GateDecoderJob> { _finiteGateJob };
                var gate = new DecodedIntervalGate(start, end, rate);
                int[] allSeams = LogicFilter.BuildSeamIndexArray(raw.Length, _rawSegmentLength,
                    _rawSegmentOffset, _rawSegmentStarts);
                int[] filters = (int[])_laneMinSamples.Clone();
                int owned = Math.Min(262144, Math.Max(1024, (int)rate / 20));
                int guard = GateScanGuard((int)rate, _finiteGateJob);
                for (long cursor = 0; cursor < raw.Length && !gate.Complete; )
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    long through = Math.Min(raw.Length, cursor + owned);
                    long from = Math.Max(0, cursor - guard);
                    long after = Math.Min(raw.Length, through + guard);
                    uint[] slice = new uint[after - from];
                    Array.Copy(raw, from, slice, 0, slice.Length);
                    var localSeams = allSeams.Where(v => v > from && v < after)
                        .Select(v => (int)(v - from)).ToArray();
                    GateScanBatch batch = await Task.Run(() => DecodeGateBatch(slice, localSeams, from,
                        cursor, through, (int)rate, lanes, filters, jobs));
                    cancellation.Token.ThrowIfCancellationRequested();
                    if (_analyzerClosed || generation != _finiteGateScanGeneration) return true;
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
                    // No match means no decoded region, not no raw data.
                    _displayGateFromSeconds = double.PositiveInfinity;
                    _displayGateToSeconds = null;
                    PublishCapture(raw, raw.Length, "raw capture · no decoded Start matched " + _gateSourceLabel,
                        recordRateHz: rate, recordLanes: lanes);
                    publishedRaw = true;
                    LaneChart.SetDecodedGateOverlay(null, null, 0, null);
                    GateStatusText.Text = "No Start on " + _gateSourceLabel
                        + "; raw lanes remain visible. A frame longer than the bounded decoder window may be invisible; inspect the ordinary decoder rows.";
                    _finiteGateArmed = false;
                    return true;
                }
                long endSample = gate.Complete ? gate.EndExclusiveSample : raw.Length;
                if (endSample <= gate.StartSample || endSample > raw.Length)
                    throw new InvalidOperationException("The decoded interval fell outside the finite raw capture.");
                int length = (int)(endSample - gate.StartSample);
                bool save = record && gate.Complete;
                if (record && !gate.Complete)
                    save = MessageBox.Show(this, "No decoded end match was found. Save the incomplete finite interval?",
                        "Save incomplete decoded record?", MessageBoxButton.YesNo, MessageBoxImage.Question)
                        == MessageBoxResult.Yes;
                _displayGateFromSeconds = gate.StartSample / rate;
                _displayGateToSeconds = endSample / rate;
                // Publish the WHOLE raw capture. Only decoded results and the
                // optional .enfla file are interval-scoped; the chart gets a
                // named, lane-aware overlay rather than a destructive crop.
                PublishCapture(raw, raw.Length, "raw capture · decoded region on " + _gateSourceLabel,
                    recordRateHz: rate, recordLanes: lanes);
                publishedRaw = true;
                LaneChart.SetDecodedGateOverlay(_displayGateFromSeconds, _displayGateToSeconds,
                    _gateLaneMask, _gateSourceLabel);
                LaneChart.SetViewWindow(0, raw.Length / rate, false);
                if (save)
                {
                    var selected = new uint[length];
                    Array.Copy(raw, gate.StartSample, selected, 0, length);
                    int[] selectedSeams = allSeams.Where(v => v > gate.StartSample && v < endSample)
                        .Select(v => (int)(v - gate.StartSample)).ToArray();
                    SaveGateInterval(_finiteGateFile, selected, selectedSeams, rate, lanes,
                        gate.StartSample, gate.Complete);
                    GateStatusText.Text = "Saved selected interval · " + Path.GetFileName(_finiteGateFile);
                }
                else GateStatusText.Text = "Raw chart with framed decoded interval · " + _gateSourceLabel;
            }
            catch (OperationCanceledException)
            {
                if (!_analyzerClosed && generation == _finiteGateScanGeneration)
                {
                    RestorePreviousFiniteGateDisplay();
                    GateStatusText.Text = "Finite decoded scan cancelled; prior capture retained.";
                }
            }
            catch (Exception ex)
            {
                if (_analyzerClosed || generation != _finiteGateScanGeneration) return true;
                // Acquisition/decode failure is transactional: the prior raw
                // capture and chart are still the active document.
                if (!publishedRaw) RestorePreviousFiniteGateDisplay();
                GateStatusText.Text = "Finite decoded gate refused: " + ex.Message;
                HintText.Text = GateStatusText.Text;
                MessageBox.Show(this, ex.Message, "Finite decoded LA gate", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                if (object.ReferenceEquals(_finiteGateScanCancellation, cancellation))
                    _finiteGateScanCancellation = null;
                cancellation.Dispose();
                _finiteGateScanBusy = false;
                if (generation == _finiteGateScanGeneration) _finiteGateArmed = false;
            }
            return true;
        }

        private void RestorePreviousFiniteGateDisplay()
        {
            _finiteGateArmed = false;
            _displayIgnore = _finitePreviousIgnore;
            _displayGateFromSeconds = _finitePreviousFrom;
            _displayGateToSeconds = _finitePreviousTo;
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
                int guard = GateScanGuard(_gateRate,
                    _gateJobs == null || _gateJobs.Count == 0 ? null : _gateJobs[0]);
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
                // F-43: DecodeGateBatch ran on this thread's behalf through a
                // nested Task.Run whose result was consumed synchronously — the
                // UI thread blocked either way, so the hop added nothing but a
                // sync-over-async. Same pass, same thread, no Task at all.
                GateScanBatch batch = DecodeGateBatch(words, seams, from,
                    _gateNext, through, _gateRate, _liveLaneExtent,
                    _gateFilters, _gateJobs);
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
                    if (pending.Wait(10000))
                    {
                        if (pending.IsFaulted || pending.IsCanceled)
                        {
                            Exception inner = null;
                            if (pending.Exception != null) inner = pending.Exception.InnerException;
                            throw inner ?? new InvalidOperationException("Decoder scan failed.");
                        }
                        ApplyGateBatch(pending.Result);
                    }
                    else _gateFailure = "The pending decoder pass did not finish before Stop.";
                }
                catch (Exception ex) { _gateFailure = ex.Message; }
            }
            if (publish && _gateFailure == null)
            {
                if (_gate == null && _liveRecord != null && _liveRecord.Count > 0)
                {
                    // Stop may arrive before the first Live tick allocated
                    // the matcher. The now-frozen ingest still has real input.
                    _gateRate = _liveRate;
                    if (_gateRate > 0)
                        _gate = new DecodedIntervalGate(_gateStart, _gateEnd, _gateRate);
                    else _gateFailure = "No valid sample rate for the final decoded gate scan.";
                }
                if (System.Threading.Interlocked.Read(ref _liveIngestRefused) > 0)
                    _gateFailure = "Host ingest refused raw samples before Stop.";
                try { if (_gateFailure == null) DrainStoppedGate(); }
                catch (Exception ex) { _gateFailure = ex.Message; }
            }
            ReleaseDecodedGateControls();
            if (!publish || _gateFailure != null || _gate == null || !_gate.Started)
            {
                if (publish && _liveRecord != null && _liveRecord.Count > 1)
                {
                    // No Start: retain raw, but do not publish gated rows.
                    // Matcher failure: also retain raw, and allow ordinary
                    // seam-aware frozen decode for troubleshooting instead
                    // of leaving an apparently empty/un-decodable capture.
                    int[] noMatchSeams; long[] noMatchGaps;
                    uint[] noMatchWords;
                    long noMatchFirst;
                    lock (_liveGate)
                    {
                        long after = _liveRecord.NewestAbsoluteSampleExclusive;
                        noMatchFirst = Math.Max(_liveRecord.OldestAbsoluteSample,
                            after - _liveFreezeLimitSamples);
                        noMatchWords = _liveRecord.SliceAbsolute(noMatchFirst, after,
                            _liveFreezeLimitSamples, out noMatchSeams, out noMatchGaps);
                        _rawElapsedStartSample = _liveRecord.ElapsedSliceStartSample(noMatchWords.Length);
                    }
                    _rawSegmentLength = _rawSegmentOffset = 0;
                    _rawSegmentStarts = noMatchSeams; _rawSegmentGaps = noMatchGaps;
                    _rawStartSample = noMatchFirst;
                    _displayGateFromSeconds = _gateFailure == null
                        ? (double?)double.PositiveInfinity : null;
                    _displayGateToSeconds = null;
                    // Clear the matcher before PublishCapture can schedule a
                    // decode. Failed selection must not suppress raw rows.
                    _gateStart = null;
                    PublishCapture(noMatchWords, noMatchWords.Length,
                        _gateFailure == null ? "raw Live · no decoded Start matched"
                            : "raw Live · decoded matcher failed; ungated decode",
                        recordRateHz: _gateRate > 0 ? _gateRate : _liveRate,
                        recordLanes: _liveLaneExtent, preserveGateDisplay: _gateFailure == null);
                    LaneChart.SetDecodedGateOverlay(null, null, 0, null);
                }
                if (publish)
                    GateStatusText.Text = _gateFailure == null
                        ? "No decoded Start on " + _gateSourceLabel
                            + "; raw traces retained. Long frames may exceed the bounded scan window; inspect ordinary decoder rows."
                        : "Stopped: " + _gateFailure;
                _gateStart = null;
                return true;
            }
            bool save = _gateRecord && _gate.Complete;
            if (_gateRecord && !_gate.Complete)
                save = MessageBox.Show(this,
                    "The decoded interval has no end match. Save the incomplete range to the chosen .enfla file?",
                    "Save incomplete decoded record?", MessageBoxButton.YesNo, MessageBoxImage.Question)
                    == MessageBoxResult.Yes;
            long first;
            uint[] words;
            int[] seams;
            long[] gaps;
            uint[] selected = null;
            int[] selectedSeams = null;
            try
            {
                lock (_liveGate)
                {
                    long oldest = _liveRecord.OldestAbsoluteSample;
                    long after = _liveRecord.NewestAbsoluteSampleExclusive;
                    int maximum = _liveFreezeLimitSamples;
                    first = Math.Max(oldest, after - maximum);
                    words = _liveRecord.SliceAbsolute(first, after, maximum, out seams, out gaps);
                    _rawElapsedStartSample = _liveRecord.ElapsedSliceStartSample(words.Length);
                }
                _rawSegmentLength = _rawSegmentOffset = 0;
                _rawSegmentStarts = seams;
                _rawSegmentGaps = gaps;
                _rawStartSample = first;
                _captureRate = _gateRate;
                _displayGateFromSeconds = (_gate.StartSample - first) / (double)_gateRate;
                _displayGateToSeconds = _gate.Complete
                    ? (double?) ((_gate.EndExclusiveSample - first) / (double)_gateRate) : null;
                PublishCapture(words, words.Length, "raw Live · decoded region on " + _gateSourceLabel,
                    recordRateHz: _gateRate, recordLanes: _liveLaneExtent);
                LaneChart.SetDecodedGateOverlay(_displayGateFromSeconds, _displayGateToSeconds,
                    _gateLaneMask, _gateSourceLabel);
                LaneChart.SetViewWindow(0, words.Length / (double)_gateRate, false);
                if (save)
                {
                    // Extraction/file errors must not suppress the already
                    // verified raw publication. The producer is joined and
                    // the retained record no longer changes underneath us.
                    long selectedAfter = _gate.Complete ? _gate.EndExclusiveSample
                        : _liveRecord.NewestAbsoluteSampleExclusive;
                    lock (_liveGate)
                        selected = _liveRecord.SliceAbsolute(_gate.StartSample, selectedAfter,
                            (int)LaSessionFile.MaxLaWords, out selectedSeams, out _);
                    SaveGateInterval(_gateFile, selected, selectedSeams, _gateRate, _liveLaneExtent,
                        _gate.StartSample, _gate.Complete);
                    GateStatusText.Text = "Saved selected interval · " + Path.GetFileName(_gateFile);
                }
                else GateStatusText.Text = first > _gate.StartSample
                    ? "Raw retained tail shown; decoded Start predates retained samples (no Record)"
                    : "Raw chart with framed decoded interval · " + _gateSourceLabel;
            }
            catch (Exception ex)
            {
                // A file failure must not erase a successfully published
                // full raw chart or imply that a truncated file was saved.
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
