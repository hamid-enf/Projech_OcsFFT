// GENERATED: run generate_scope_checks.py --write; synthetic, NOT WPF.
// Real handlers are inserted by generate_scope_checks.py. All controls,
// chart, dispatcher and timing below are synthetic; this is NOT WPF.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;

namespace Microsoft.Win32
{
    public sealed class OpenFileDialog
    {
        public static string NextFile;
        public string Filter, FileName;
        public bool? ShowDialog(object owner) { FileName = NextFile; return NextFile != null; }
    }
}

namespace FileTriggerProbe
{
    public sealed class RoutedEventArgs : EventArgs { }
    public enum Visibility { Visible, Collapsed }
    public sealed class FakeText { public string Text = ""; public Visibility Visibility; }
    public sealed class FakeButton { public object Content; public bool IsEnabled = true; }
    public sealed class FakeCombo { public int SelectedIndex; }
    public sealed class FakeCheck { public bool? IsChecked; }
    public sealed class FakeProfile { public int ScopeMaxPointsPerRender = 8; }
    public sealed class FakeMeasurement
    {
        public int Count;
        public void Reset() { Count = 0; }
        public void Add(double[] samples) { Count += samples.Length; }
    }
    public sealed class FakeChart
    {
        public double[] Markers = new double[0], MaskMarkers = new double[0], LastLine, ReferenceLine, ReferenceX, LastGapX, LastGapY;
        public bool RegionPresent, GuidePresent, CursorPresent;
        public int GapAwareDraws, LastGapLine = -1;
        public double LastT0, LastRate, ReferenceT0;
        public int ClearMarkersCalls;
        public void ClearAll() { LastLine = ReferenceLine = ReferenceX = null; Markers = new double[0]; }
        public void ClearLine(int line) { if (line == 4) ReferenceLine = ReferenceX = null; }
        public void ClearMarkers() { ClearMarkersCalls++; Markers = MaskMarkers = new double[0]; RegionPresent = GuidePresent = false; }
        public void ClearPointMarkers(string owner)
        {
            if (owner == "scope.search") Markers = new double[0];
            else if (owner == "scope.mask-fail") MaskMarkers = new double[0];
            else throw new ArgumentException("unexpected marker owner");
        }
        public void SetXRange(double start, double end) { }
        public void SetLineData(int line, double[] values, double rate, double t0, int max)
        {
            if (line == 4) { ReferenceLine = values; ReferenceT0 = t0; ReferenceX = null; }
            else { LastLine = values; LastT0 = t0; LastRate = rate; }
        }
        public int SetCaptureTraceData(int line, double[] values, double rate, double t0, int budget, int[] seams)
        {
            var points = CaptureTraceProjection.Create(values, seams, rate, t0,
                Math.Max(1, Math.Min(budget, CaptureTraceProjection.MaxBuckets)));
            GapAwareDraws++; LastGapLine = line; LastGapX = points.X; LastGapY = points.Y;
            if (line == 4) { ReferenceLine = values; ReferenceT0 = t0; ReferenceX = null; }
            else { LastLine = values; LastT0 = t0; LastRate = rate; }
            return points.HiddenBuckets;
        }
        public void SetParametricData(int line, double[] x, double[] y)
        { if (line == 4) { ReferenceX = x; ReferenceLine = y; } else LastLine = y; }
        public int CaptureSparseBucketBudget(int requested)
        { return Math.Min(requested, CaptureTraceProjection.MaxBuckets); }
        public void SetCaptureSparseData(int line, double[] x, double[] y)
        { SetParametricData(line, x, y); }
        public void SetPointMarkers(double[] times, string[] labels) { Markers = times; }
        public void SetPointMarkers(string owner, double[] times, string[] labels)
        {
            if (owner == "scope.search") Markers = times;
            else if (owner == "scope.mask-fail") MaskMarkers = times;
            else throw new ArgumentException("unexpected marker owner");
        }
    }
    public sealed class FakeDispatcher
    {
        private readonly Queue<Action> _pending = new Queue<Action>();
        private readonly AutoResetEvent _ready = new AutoResetEvent(false);
        public void BeginInvoke(Action action)
        {
            lock (_pending) _pending.Enqueue(action);
            _ready.Set();
        }
        public bool Take(out Action action, int timeoutMs)
        {
            long until = DateTime.UtcNow.Ticks + timeoutMs * TimeSpan.TicksPerMillisecond;
            for (;;)
            {
                lock (_pending)
                {
                    if (_pending.Count != 0) { action = _pending.Dequeue(); return true; }
                }
                int remaining = (int)Math.Max(0, (until - DateTime.UtcNow.Ticks) / TimeSpan.TicksPerMillisecond);
                if (remaining == 0 || !_ready.WaitOne(remaining)) { action = null; return false; }
            }
        }
    }

    internal sealed class SlowEdge : IStreamTrigger
    {
        private readonly EdgeStreamTrigger _inner = new EdgeStreamTrigger(0, TriggerEdge.Rising);
        public void Reset() { _inner.Reset(); }
        public long Feed(long index, double sample)
        {
            if ((index & 4095) == 0) Thread.Sleep(2);
            return _inner.Feed(index, sample);
        }
    }

    // Forward every file operation to the real Core API. The one-shot hook
    // deterministically models replacement between header and full load.
    internal static class CaptureFile
    {
        internal static Action<string> AfterNextHeader;
        public static string Magic { get { return Enf.OcsFFT.Core.Capture.CaptureFile.Magic; } }
        public sealed class CaptureHeaderInfo
        {
            public double SampleRateHz; public long SampleCount; public string SourceType;
            public bool Interrupted, GapsTruncated; public CaptureGap[] Gaps; public long GapsTotalMissing;
            internal Enf.OcsFFT.Core.Capture.CaptureFile.CaptureHeaderInfo Real;
        }
        public static CaptureHeaderInfo ReadHeader(string path)
        {
            var real = Enf.OcsFFT.Core.Capture.CaptureFile.ReadHeader(path);
            var result = new CaptureHeaderInfo { SampleRateHz = real.SampleRateHz, SampleCount = real.SampleCount,
                SourceType = real.SourceType, Interrupted = real.Interrupted, Gaps = real.Gaps,
                GapsTruncated = real.GapsTruncated, GapsTotalMissing = real.GapsTotalMissing, Real = real };
            Action<string> after = AfterNextHeader; AfterNextHeader = null;
            if (after != null) after(path);
            return result;
        }
        public static void Save(string path, CaptureData data) { Enf.OcsFFT.Core.Capture.CaptureFile.Save(path, data); }
        public static CaptureData Load(string path) { return Enf.OcsFFT.Core.Capture.CaptureFile.Load(path); }
        public static CaptureData LoadBounded(string path, long maxSamples)
        { return Enf.OcsFFT.Core.Capture.CaptureFile.LoadBounded(path, maxSamples); }
        public static CaptureData LoadBoundedChecked(string path, long maxSamples, CaptureHeaderInfo expected, CancellationToken token)
        { return Enf.OcsFFT.Core.Capture.CaptureFile.LoadBoundedChecked(path, maxSamples, expected == null ? null : expected.Real, token); }
        public static double[] LoadRange(string path, long start, long count)
        { return Enf.OcsFFT.Core.Capture.CaptureFile.LoadRange(path, start, count); }
        public static double[] LoadRangeChecked(string path, long start, long count, CaptureHeaderInfo expected)
        { return Enf.OcsFFT.Core.Capture.CaptureFile.LoadRangeChecked(path, start, count, expected == null ? null : expected.Real); }
        public sealed class CaptureRangeReader : IDisposable
        {
            private readonly Enf.OcsFFT.Core.Capture.CaptureFile.CaptureRangeReader _real;
            internal CaptureRangeReader(Enf.OcsFFT.Core.Capture.CaptureFile.CaptureRangeReader real) { _real = real; }
            public double[] ReadRange(long start, long count) { return _real.ReadRange(start, count); }
            public void Dispose() { _real.Dispose(); }
        }
        public static CaptureRangeReader OpenRangeReader(string path, CaptureHeaderInfo expected)
        { return new CaptureRangeReader(Enf.OcsFFT.Core.Capture.CaptureFile.OpenRangeReader(path, expected == null ? null : expected.Real)); }
        public static double[] LoadDecimatedStrided(string path, int maxPoints, out int stride)
        { return Enf.OcsFFT.Core.Capture.CaptureFile.LoadDecimatedStrided(path, maxPoints, out stride); }
        public static double[] LoadDecimatedStridedChecked(string path, int maxPoints, CaptureHeaderInfo expected, out int stride)
        { return Enf.OcsFFT.Core.Capture.CaptureFile.LoadDecimatedStridedChecked(path, maxPoints, expected == null ? null : expected.Real, out stride); }
        public static double[] LoadDecimatedChecked(string path, int maxPoints, CaptureHeaderInfo expected, CancellationToken token,
            out int stride, out long[] indices, out CaptureHeaderInfo info)
        {
            Enf.OcsFFT.Core.Capture.CaptureFile.CaptureHeaderInfo real;
            double[] values = Enf.OcsFFT.Core.Capture.CaptureFile.LoadDecimatedChecked(path, maxPoints,
                expected == null ? null : expected.Real, token, out stride, out indices, out real);
            info = new CaptureHeaderInfo { SampleRateHz = real.SampleRateHz, SampleCount = real.SampleCount,
                SourceType = real.SourceType, Interrupted = real.Interrupted, Gaps = real.Gaps,
                GapsTruncated = real.GapsTruncated, GapsTotalMissing = real.GapsTotalMissing, Real = real };
            return values;
        }
        public static double[] LoadGapAwareDecimatedChecked(string path, int maxBuckets, CaptureHeaderInfo expected,
            CancellationToken token, out int stride, out long[] indices, out CaptureHeaderInfo info,
            out int hiddenBuckets, out int edgeBreakBuckets)
        {
            Enf.OcsFFT.Core.Capture.CaptureFile.CaptureHeaderInfo real;
            double[] values = Enf.OcsFFT.Core.Capture.CaptureFile.LoadGapAwareDecimatedChecked(path, maxBuckets,
                expected == null ? null : expected.Real, token, out stride, out indices, out real,
                out hiddenBuckets, out edgeBreakBuckets);
            info = new CaptureHeaderInfo { SampleRateHz = real.SampleRateHz, SampleCount = real.SampleCount,
                SourceType = real.SourceType, Interrupted = real.Interrupted, Gaps = real.Gaps,
                GapsTruncated = real.GapsTruncated, GapsTotalMissing = real.GapsTotalMissing, Real = real };
            return values;
        }
        public static double[] LoadDecimated(string path, int maxPoints, out int stride, out long[] indices,
            out CaptureHeaderInfo info)
        {
            Enf.OcsFFT.Core.Capture.CaptureFile.CaptureHeaderInfo real;
            double[] values = Enf.OcsFFT.Core.Capture.CaptureFile.LoadDecimated(path, maxPoints, out stride, out indices, out real);
            info = new CaptureHeaderInfo { SampleRateHz = real.SampleRateHz, SampleCount = real.SampleCount,
                SourceType = real.SourceType, Interrupted = real.Interrupted, Gaps = real.Gaps,
                GapsTruncated = real.GapsTruncated, GapsTotalMissing = real.GapsTotalMissing, Real = real };
            return values;
        }
    }

    internal sealed class FakeScope
    {
        private const long BigFileLazySamples = 4000000;
        internal readonly FakeDispatcher Dispatcher = new FakeDispatcher();
        internal readonly FakeChart ScopeChart = new FakeChart(), ScopeZoomChart = new FakeChart();
        internal readonly FakeText ConfigHint = new FakeText(), CaptureTraceHint = new FakeText(), SearchStatusText = new FakeText();
        internal readonly FakeButton RefButton = new FakeButton();
        internal double[] _refSamples;
        internal long[] _refIndices;
        internal bool _refSparseProtected; internal int _refSparseHiddenBuckets, _refSparseEdgeBreakBuckets;
        internal int[] _refSeams;
        internal string _refTriggerNote;
        internal string _fileTraceNote, _zoomTraceNote, _mathTraceNote, _refDisplayNote;
        internal double[] _zoomScratch;
        internal double _refFs;
        internal string _refName;
        internal int _refReadGeneration;
        internal bool _refReadPending;
        internal CancellationTokenSource _refReadCts;
        internal readonly object _refReadCtsGate = new object();
        internal readonly FakeText GoSampleBox = new FakeText();
        internal readonly FakeText ZoneStartBox = new FakeText(), ZoneEndBox = new FakeText();
        internal readonly FakeText ZoneMinBox = new FakeText(), ZoneMaxBox = new FakeText();
        internal readonly FakeCombo ModeCombo = new FakeCombo(), TrigChannelCombo = new FakeCombo();
        internal readonly FakeCombo TrigTypeCombo = new FakeCombo(), ZoneCondCombo = new FakeCombo();
        internal readonly FakeCheck ZoneQualifyCheck = new FakeCheck();
        internal readonly FakeProfile _profile = new FakeProfile();
        internal readonly FakeMeasurement[] _measurements = { new FakeMeasurement(), new FakeMeasurement() };
        internal readonly double[][] _deepWindow = new double[2][], _frozenRecord = new double[2][];
        internal bool _deepWindowFullRate, _running, _triggerMode, _zoomOn, _lazyDisplayFailed;
        private bool _searchHasDisplayedResult;
        private readonly CapturePyramidSlot _fileZoomPyramid = new CapturePyramidSlot();
        internal double[] _deepWindowFileSamples; internal double _deepWindowFileRate;
        internal long _deepWindowFileStart = -1, _captureCount;
        internal double _activeSampleRate, _lastWindowT0, _lastWindowSpanSeconds;
        internal string _lastTriggerStatus;
        internal CaptureData _loadedCapture;
        internal string _loadedBigPath, _loadedFileName;
        internal long _loadedBigCount;
        internal CaptureFile.CaptureHeaderInfo _loadedBigHeader;
        internal int _deepGeneration;
        internal int _lazyScanGeneration, TriggerBuilds;
        internal CancellationTokenSource _lazyScanCts;
        internal string _lazyScanRunPath, _lazyScanRunFingerprint, _lazyScanPath, _lazyScanFingerprint, _lazyScanFailure;
        internal long _lazyScanRunCount, _lazyScanCount, _lazyScanHit;
        internal int _deepEnvGeneration, _deepEnvRunMaxPoints, _deepEnvMaxPoints, _deepEnvStride, _deepEnvFailMaxPoints;
        internal int _deepEnvHiddenBuckets, _deepEnvEdgeBreakBuckets;
        internal CancellationTokenSource _deepEnvCts;
        internal readonly object _deepEnvCtsGate = new object();
        internal string _deepEnvRunPath, _deepEnvPath, _deepEnvFailPath, _deepEnvFailMessage;
        internal double[] _deepEnvValues;
        internal long[] _deepEnvIndices;
        internal long TestWindow = 4;
        internal int DisplayMode;
        internal Func<IStreamTrigger> TriggerFactory = delegate { return new EdgeStreamTrigger(0, TriggerEdge.Rising); };
        private bool IsLazyFileCapture { get { return _loadedBigPath != null && _loadedCapture != null && _loadedCapture.Samples == null; } }
        private IStreamTrigger BuildFileTrigger(double fs, ref string error) { TriggerBuilds++; return TriggerFactory(); }
        private string FileTriggerFingerprint() { return "synthetic trigger settings"; }
        private void StartDeepEnvelope(double fs, long count) { } // not under test
        private void ApplyGraticule() { }
        private void ShowGoControls(bool visible) { }
        private void ResetDisplayBuffers() { }
        private void Stop(string reason) { _running = false; }
        private void UpdateStatus() { }
        private void UpdateCursorReadout() { }
        private double VdivOf(int channel) { return 1; }
        private double PositionOf(int channel) { return 0; }
        private void DrawMath() { }
        private void DrawZoom() { }
        private void RestoreMaskCursors() { }
        private static double[] Transform(int ch, double[] values) { return values; }
        private long WindowSamples(double fs) { return TestWindow; }
        private static string FormatRate(double value) { return value.ToString(CultureInfo.InvariantCulture); }
        private static string TriggerFamilyName(int type) { return "synthetic edge"; }
        private static string SearchEmptyWhy(double fs, double[] view, int ch) { return " (synthetic empty diagnostic)"; }
        private static double Parse(string text, double fallback, ref string error, string label)
        {
            double value;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            { error = label + " is invalid"; return fallback; }
            return value;
        }

        private static string RecordingHolesSentence(CaptureGap[] gaps, long totalMissing, bool truncated)
        {
            if (gaps == null || gaps.Length == 0)
            {
                if (!truncated && totalMissing == 0) return "";
                return " Gap ledger incomplete — " + totalMissing.ToString("N0", CultureInfo.InvariantCulture)
                    + (totalMissing == 1 ? " sample" : " samples")
                    + " reported missing; no gap positions retained" + (truncated ? "; ledger truncated." : ".");
            }
            string sentence = " Recorded with "
                + gaps.Length.ToString("N0", CultureInfo.InvariantCulture)
                + (truncated ? "+" : "")
                + " hole" + (gaps.Length == 1 && !truncated ? "" : "s") + " — "
                + totalMissing.ToString("N0", CultureInfo.InvariantCulture)
                + " sample" + (totalMissing == 1 ? "" : "s") + " missing (marked in the header";
            if (truncated)
            {
                sentence += "; first " + gaps.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " marked, ledger truncated, totals exact";
            }
            return sentence + ").";
        }
        private void OnOpenCapture(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;

            if (_running)
            {
                Stop(null);
            }

            try
            {
                CaptureFile.CaptureHeaderInfo header = CaptureFile.ReadHeader(dialog.FileName);
                if (header.SampleCount > BigFileLazySamples)
                {
                    // Keep the current owner until the new preview has
                    // actually been read. A file can disappear between the
                    // header and the bounded preview, even on the same path.
                    CaptureData previousCapture = _loadedCapture;
                    string previousBigPath = _loadedBigPath;
                    long previousBigCount = _loadedBigCount;
                    CaptureFile.CaptureHeaderInfo previousBigHeader = _loadedBigHeader;
                    string previousFileName = _loadedFileName;
                    // A new open invalidates cached or in-flight jobs even
                    // when its path is the same: the file may have changed.
                    RetireFileViewJobs();
                    // Deep memory: header-only open — the payload is NEVER
                    // fully loaded; views read slices straight from disk.
                    _loadedCapture = new CaptureData
                    {
                        SampleRateHz = header.SampleRateHz,
                        Samples = null,
                        SourceType = header.SourceType,
                        SourceParams = new Dictionary<string, object>(),
                        SchemaVersion = 1,
                        Interrupted = header.Interrupted,
                        Gaps = header.Gaps,
                        GapsTotalMissing = header.GapsTotalMissing,
                        GapsTruncated = header.GapsTruncated
                    };
                    _loadedBigPath = dialog.FileName;
                    _loadedBigCount = header.SampleCount;
                    _loadedBigHeader = header;
                    _loadedFileName = Path.GetFileName(dialog.FileName);
                    DisplayLoadedCapture();
                    if (_lazyDisplayFailed)
                    {
                        // The previous chart/window still owns its data.
                        // Never label or export that window as the failed
                        // new file. Its old caches/jobs stay retired.
                        _loadedCapture = previousCapture;
                        _loadedBigPath = previousBigPath;
                        _loadedBigCount = previousBigCount;
                        _loadedBigHeader = previousBigHeader;
                        _loadedFileName = previousFileName;
                        return;   // keep the actual preview failure visible
                    }
                    string lazyTriggerNotice = _lastTriggerStatus == "FILE trigger scan refused"
                        ? ConfigHint.Text : null;
                    // R27/V2 S6-01: the holes sentence — the header's own
                    // ledger, one line. The sparse preview can still
                    // bridge seams; its status explicitly names that limit.
                    string bigHoles = RecordingHolesSentence(
                        header.Gaps, header.GapsTotalMissing, header.GapsTruncated);
                    if (header.Interrupted)
                    {
                        // ReadHeader validates structure, not the payload
                        // checksum. Interruption can also mark an explicitly
                        // stopped prefix, not necessarily a checkpoint crash.
                        ConfigHint.Text = "Opened an INTERRUPTED recording — "
                            + header.SampleCount.ToString("N0", CultureInfo.InvariantCulture)
                            + " samples declared in header; payload checksum not verified. Later samples may be missing."
                            + bigHoles;
                    }
                    else
                    {
                        ConfigHint.Text = "Opened the recording header only; payload checksum not verified." + bigHoles;
                    }
                    if (lazyTriggerNotice != null) ConfigHint.Text += "  ·  " + lazyTriggerNotice;
                    if (_refTriggerNote != null && !(ConfigHint.Text ?? "").Contains(_refTriggerNote))
                        ConfigHint.Text += "  ·  " + _refTriggerNote;
                    return;
                }
            }
            catch (Exception ex)
            {
                ConfigHint.Text = "Could not open capture: " + ex.Message;
                return;
            }

            CaptureData loaded;
            try
            {
                // The first header only chose full vs lazy. The path can be
                // replaced before this load, so enforce the full-view cap
                // again in the reader before allocating its samples.
                loaded = CaptureFile.LoadBounded(dialog.FileName, BigFileLazySamples);
            }
            catch (Exception ex)
            {
                ConfigHint.Text = "Could not open capture: " + ex.Message;
                return;
            }

            RetireFileViewJobs();   // a successful full open is a new owner, even at the same path
            _loadedCapture = loaded;
            _loadedBigPath = null;
            _loadedBigCount = 0;
            _loadedBigHeader = null;
            _loadedFileName = Path.GetFileName(dialog.FileName);
            DisplayLoadedCapture();
            string fullTriggerNotice = _lastTriggerStatus == "FILE trigger scan refused"
                ? ConfigHint.Text : null;
            // R27/V2 S6-01: the holes sentence (the same ledger, the full
            // load's own parse — one law, both paths).
            string holes = RecordingHolesSentence(loaded.Gaps, loaded.GapsTotalMissing, loaded.GapsTruncated);
            if (loaded.Interrupted)
            {
                // Load verified the stored payload, but interruption alone
                // does not prove how or exactly when the remaining run ended.
                ConfigHint.Text = "Opened an INTERRUPTED recording — "
                    + loaded.Samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " stored samples (payload checksum verified); later samples may be missing."
                    + holes;
            }
            else if (holes.Length > 0)
            {
                ConfigHint.Text = "Opened the recording." + holes;
            }
            if (fullTriggerNotice != null && ConfigHint.Text != fullTriggerNotice)
                ConfigHint.Text += "  ·  " + fullTriggerNotice;
            if (_refTriggerNote != null && !(ConfigHint.Text ?? "").Contains(_refTriggerNote))
                ConfigHint.Text += "  ·  " + _refTriggerNote;
        }
        private void SetFileMeasurementWindow(double[] view, long retainedStart)
        {
            InvalidateSearchForNewWindow();
            for (int ch = 0; ch < _deepWindow.Length; ch++)
            {
                _deepWindow[ch] = null;
                _frozenRecord[ch] = null;
                _frozenDrawnStart[ch] = 0;   // R665
            }
            _deepWindow[0] = view;
            _deepWindowFullRate = view != null && view.Length > 0;
            _deepWindowFileStart = _deepWindowFullRate ? retainedStart : -1;
            _deepWindowFileSamples = _deepWindowFullRate && _loadedCapture != null ? _loadedCapture.Samples : null;
            _deepWindowFileRate = _deepWindowFullRate && _loadedCapture != null ? _loadedCapture.SampleRateHz : 0;
            for (int ch = 0; ch < _measurements.Length; ch++) _measurements[ch].Reset();
            if (_deepWindowFullRate) _measurements[0].Add(view);
        }
        private void DrawFileWindowTrace(double[] view, long retainedStart, double fs, double t0)
        {
            _fileTraceNote = null;
            try
            {
                long fileCount = IsLazyFileCapture ? _loadedBigCount : _loadedCapture.Samples.LongLength;
                int[] seams = CaptureGapBoundaries.ForWindow(_loadedCapture, fileCount, retainedStart, view.Length);
                double[] transformed = Transform(0, view);
                if (seams.Length == 0 && !CaptureTraceProjection.ContainsNonFinite(transformed))
                {
                    ScopeChart.SetLineData(0, transformed, fs, t0, _profile.ScopeMaxPointsPerRender);
                    return;
                }
                int hidden = ScopeChart.SetCaptureTraceData(0, transformed, fs, t0,
                    _profile.ScopeMaxPointsPerRender, seams);
                _fileTraceNote = "Primary file Y-T trace: gap-aware preview; " + hidden.ToString(CultureInfo.InvariantCulture)
                    + " coarse bucket(s) hidden; cursor/overview unavailable for this line; X-Y/persistence, Math and meter are not seam-aware.";
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is OverflowException)
            {
                ScopeChart.ClearLine(0);
                _fileTraceNote = "Primary file trace unavailable: " + ex.Message
                    + " X-Y/persistence, Math and meter are not seam-aware.";
            }
            finally { UpdateTraceNotices(); }
        }
        private void UpdateTraceNotices()
        {
            if (CaptureTraceHint == null) return;
            string text = _fileTraceNote ?? "";
            if (_refDisplayNote != null)
                text += (text.Length == 0 ? "" : "  ·  ") + _refDisplayNote;
            if (_zoomOn && _zoomTraceNote != null)
                text += (text.Length == 0 ? "" : "  ·  ") + _zoomTraceNote;
            if (_mathTraceNote != null)
                text += (text.Length == 0 ? "" : "  ·  ") + _mathTraceNote;
            if (_autoScaleTraceNote != null)
                text += (text.Length == 0 ? "" : "  ·  ") + _autoScaleTraceNote;   // R664 row "Auto-scale Y"
            if (_trigLevelTraceNote != null)
                text += (text.Length == 0 ? "" : "  ·  ") + _trigLevelTraceNote;   // R664 row "Trigger channel"
            CaptureTraceHint.Text = text;
            CaptureTraceHint.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        private void DisplayLoadedCapture()
        {
            if (_loadedCapture == null) return;
            if (IsLazyFileCapture)
            {
                DisplayLazyCapture();
                if (!_lazyDisplayFailed) ShowGoControls(true);
                return;
            }
            if (_loadedCapture.Samples == null || _loadedCapture.Samples.Length == 0)
            {
                // An empty file is still a new owner, not the old graph.
                SetFileMeasurementWindow(null, -1);
                _fileTraceNote = null;
                _zoomTraceNote = null;
                _mathTraceNote = null;
                _refDisplayNote = null; // ClearAll also detaches a previously drawn reference
                UpdateTraceNotices();
                _activeSampleRate = _loadedCapture.SampleRateHz;
                _lastWindowT0 = 0;
                _lastWindowSpanSeconds = 0;
                _triggerMode = true;
                ScopeChart.ClearAll();
                if (ScopeZoomChart != null) ScopeZoomChart.ClearAll();
                ShowGoControls(false);
                ConfigHint.Text = "File: " + _loadedFileName + " — no samples.";
                _lastTriggerStatus = "FILE empty";
                UpdateStatus();
                UpdateCursorReadout();
                DrawMath();
                return;
            }
            ShowGoControls(true);

            double[] samples = _loadedCapture.Samples;
            double fs = _loadedCapture.SampleRateHz;
            _activeSampleRate = fs;

            // In Triggered mode, align the view on the first edge found in
            // the FILE with the current trigger settings.
            double[] view = samples;
            int viewStart = 0;
            int pre = 0;
            bool aligned = false;
            string triggerNote = null;
            if (ModeCombo.SelectedIndex == 1 && samples.Length > 1)
            {
                // Replay the file through the stateful trigger (settings
                // parsed from the boxes; identical semantics to the live
                // path — edge uses EdgeStreamTrigger, proven equal to
                // EdgeTrigger.Find by the self-test).
                string parseError = null;
                int t = -1;
                IStreamTrigger fileTrigger = BuildFileTrigger(fs, ref parseError);
                if (fileTrigger != null && parseError == null)
                {
                    try
                    {
                        int[] seams = CaptureGapBoundaries.ForWindow(_loadedCapture, samples.Length, 0, samples.Length);
                        var segmented = new SegmentedTrigger(fileTrigger, samples.Length, seams);
                        for (int i = 0; i < samples.Length && t < 0; i++)
                        {
                            // Delayed candidates report their observed start,
                            // but must never borrow state across a file seam.
                            long hit = segmented.Feed(i, samples[i]);
                            if (hit >= 0) t = (int)hit;
                        }
                    }
                    catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is InvalidOperationException)
                    {
                        t = -1;
                        triggerNote = "trigger scan refused: " + ex.Message;
                    }
                }
                else triggerNote = "trigger scan refused: "
                    + (parseError ?? "The current trigger family could not be built.");
                if (t >= 0)
                {
                    long window = WindowSamples(fs);
                    int wPre = (int)(window / 2);
                    int start = Math.Max(0, t - wPre);
                    int length = (int)Math.Min(samples.Length - start, window);
                    if (length >= 2)
                    {
                        view = new double[length];
                        Array.Copy(samples, start, view, 0, length);
                        viewStart = start;
                        pre = t - start;
                        aligned = true;
                    }
                }
            }

            _triggerMode = true; // static view semantics (fixed X window)
            ApplyGraticule();
            ScopeChart.ClearAll();
            double t0 = -pre / fs;
            _lastWindowT0 = t0;   // stage 4.9
            _lastWindowSpanSeconds = view.Length / fs;
            ScopeChart.SetXRange(t0, t0 + _lastWindowSpanSeconds);
            DrawFileWindowTrace(view, viewStart, fs, t0);
            SetFileMeasurementWindow(view, viewStart);   // retained-file index for later searches
            DrawReference();
            DrawMath();

            ConfigHint.Text = "File: " + _loadedFileName
                + "  ·  " + samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ " + FormatRate(fs) + "S/s"
                + "  ·  " + _loadedCapture.SourceType
                + (aligned ? "  ·  trigger-aligned view" : "  ·  full capture (decimated)")
                + (triggerNote == null ? "" : "  ·  " + triggerNote)
                + (_refTriggerNote == null ? "" : "  ·  " + _refTriggerNote);
            _lastTriggerStatus = triggerNote != null ? "FILE trigger scan refused"
                : aligned ? "FILE TRIGGER-ALIGNED" : "FILE full view";
            UpdateStatus();
            UpdateCursorReadout();   // stage 4.4: fresh window under the cursors
            if (_zoomOn) DrawZoom();
        }
        private void InvalidateSearchForNewWindow()
        {
            _searchGeneration++;   // R665: an in-flight scan of the OLD window never lands
            if (!_searchHasDisplayedResult) return;
            _searchHasDisplayedResult = false;
            _searchCriteria = null;
            if (ScopeChart != null) ScopeChart.ClearPointMarkers("scope.search");
            if (SearchStatusText != null) SearchStatusText.Text = "Search cleared: the shown window changed; mark again.";
        }
        private void RefuseTriggerSearch(string reason)
        {
            // A refusal must not leave earlier marks looking like a result
            // for the current file, trigger or zone.
            _searchHasDisplayedResult = false;
            ScopeChart.ClearPointMarkers("scope.search");
            SearchStatusText.Text = "Search: refused.";
            ConfigHint.Text = "Search refused: " + reason;
        }
        private void OnSearchMarkAll(object sender, RoutedEventArgs e)
        {
            if (_running && !_triggerMode)
            {
                RefuseTriggerSearch("Rolling has no fixed window to search - stop it, or switch to trigger mode (its window is stable while it runs).");
                return;
            }
            if (DisplayMode != 0)
            {
                RefuseTriggerSearch("Search needs the YT (time) display.");
                return;
            }
            // R282j (his evaluation item «NTH/RISETIME/FALLTIME/A&B
            // مارک نمی‌کنن»): the search fed CH1's window UNCONDITIONALLY
            // while the trigger rides its own channel combo — a CH2
            // trigger searched CH1's trace with CH2's rule (wrong marks,
            // or none). The window is the TRIGGER channel's now.
            int searchChannel = TrigChannelCombo == null ? 0
                : Math.Max(0, TrigChannelCombo.SelectedIndex);
            if (searchChannel >= _deepWindow.Length) searchChannel = 0;
            double[] view = _deepWindow[searchChannel];
            if (view == null || view.Length < 2)
            {
                RefuseTriggerSearch("Nothing to search yet - take a triggered window (Single) or load a capture first.");
                return;
            }
            if (!_deepWindowFullRate)
            {
                RefuseTriggerSearch("The decimated full view is not searchable - jump to a sample (Go) or use the trigger-aligned view first.");
                return;
            }
            // R665 (B12 'full domain'): SEARCH THE RECORD, NOT THE
            // VIEWPORT. The search's domain was `view` — the DRAWN slice —
            // while R278's frozen record is strictly longer whenever the
            // s/div knob is turned in on a stopped scope
            // (RedrawFrozenRecord's `window < record.Length` branch). So
            // "Mark all" answered "all of what you can see", and zooming
            // in to LOOK at a fire deleted the fires on either side of it:
            // the operator searching a 5 M-sample single for a rare glitch
            // was shown 0 fires by the very act of magnifying. The scan
            // now rides the whole record, the marks are drawn where the
            // chart can show them, and the ones outside the viewport are
            // COUNTED AND REPORTED rather than silently dropped. Files
            // keep the view domain exactly as before: SetFileMeasurementWindow
            // nulls _frozenRecord, so the seam/retained-index arithmetic
            // below is untouched.
            double[] scan = view;
            int scanOffset = 0;           // index in `scan` of the drawn window's first sample
            double[] record = searchChannel < _frozenRecord.Length ? _frozenRecord[searchChannel] : null;
            if (record != null && record.Length > view.Length)
            {
                int start = searchChannel < _frozenDrawnStart.Length ? _frozenDrawnStart[searchChannel] : 0;
                if (start >= 0 && start + view.Length <= record.Length)
                {
                    scan = record;
                    scanOffset = start;
                }
            }
            double fs = _activeSampleRate;
            string parseError = null;
            IStreamTrigger trigger = BuildFileTrigger(fs, ref parseError);
            if (trigger == null || parseError != null)
            {
                RefuseTriggerSearch(parseError ?? "The current trigger family could not be built.");
                return;
            }
            int[] seams = new int[0];
            try
            {
                if (!_running && _loadedCapture != null)
                {
                    if (searchChannel != 0 || _deepWindowFileStart < 0)
                        throw new InvalidDataException("the shown file window has no retained-file index for this channel.");
                    long fileCount = IsLazyFileCapture ? _loadedBigCount
                        : (_loadedCapture.Samples == null ? 0 : _loadedCapture.Samples.LongLength);
                    seams = CaptureGapBoundaries.ForWindow(_loadedCapture, fileCount,
                        _deepWindowFileStart, view.Length);
                }
                trigger = new SegmentedTrigger(trigger, scan.Length, seams);
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is InvalidOperationException)
            {
                RefuseTriggerSearch(ex.Message);
                return;
            }
            var segmented = (SegmentedTrigger)trigger;

            bool zoneOn = ZoneQualifyCheck.IsChecked == true;
            double zs = 0, ze = 0.001, zmin = 0, zmax = 10;
            ZoneCondition condition = ZoneCondition.MustEnter;
            if (zoneOn)
            {
                string zoneError = null;
                zs = Parse(ZoneStartBox.Text, 0, ref zoneError, "zone start");
                ze = Parse(ZoneEndBox.Text, 0.001, ref zoneError, "zone end");
                zmin = Parse(ZoneMinBox.Text, 0, ref zoneError, "zone min");
                zmax = Parse(ZoneMaxBox.Text, 10, ref zoneError, "zone max");
                // Validate before iterating candidates: a missing hit or a
                // seam-incomplete zone must not hide invalid input bounds.
                if (zoneError == null && (double.IsNaN(zs) || double.IsInfinity(zs)
                    || double.IsNaN(ze) || double.IsInfinity(ze) || ze <= zs
                    || double.IsNaN(zmin) || double.IsInfinity(zmin)
                    || double.IsNaN(zmax) || double.IsInfinity(zmax) || zmax < zmin
                    || double.IsNaN(fs) || double.IsInfinity(fs) || fs <= 0
                    || double.IsInfinity(zs * fs) || double.IsInfinity(ze * fs)))
                    zoneError = "bounds and sample offsets must be finite, sample rate positive, end after start, and max >= min.";
                if (zoneError != null)
                {
                    RefuseTriggerSearch("Zone: " + zoneError);
                    return;
                }
                condition = ZoneCondCombo.SelectedIndex == 1
                    ? ZoneCondition.MustNotEnter
                    : ZoneCondition.MustEnter;
            }
            // R665 (B12 'worker'): THE SCAN LEAVES THE UI THREAD. This
            // loop walked up to the whole record sample-by-sample inside
            // the Click handler, with the zone pass behind it. The memory
            // ladder offers 100 k / 1 M / 5 M, so the button could freeze
            // the window for seconds on the depth the scope ships with —
            // the identical fault R282i cured for Deep measure
            // (OnDeepMeasure moved to Task.Run after its 2 M gate never
            // fired) and the one LazyTriggerScan already avoids for big
            // files. The search was the last UI-thread walker. The
            // generation guard is R282i's: a second click supersedes the
            // first, and a window/criteria change that lands mid-scan
            // retires the delivery instead of drawing marks for a trace
            // that is no longer on screen.
            int generation = ++_searchGeneration;
            long scanned = scan.LongLength;
            double t0 = _lastWindowT0;
            int viewLength = view.Length;
            // R664's zone-in-VOLTS law, unchanged, now evaluated on the
            // worker: `scan` is the coupled display volts every other
            // consumer judges (ApplyChannelFrontEnd ran in place at
            // capture time, the R260 law), NOT Transform()'s divisions.
            double[] displayView = scan;
            SearchStatusText.Text = "Search: scanning "
                + scanned.ToString("N0", CultureInfo.InvariantCulture) + " sample(s)\u2026";
            Task.Run(() =>
            {
                var result = new SearchScanResult();
                try
                {
                    var fires = new List<long>();
                    for (long i = 0; i < scanned; i++)
                    {
                        // R182: the REPORTED position, not the confirming sample.
                        long hit = segmented.Feed(i, displayView[(int)i]);
                        if (hit >= 0) fires.Add(hit);
                    }
                    var times = new List<double>();
                    if (zoneOn)
                    {
                        var zones = new List<MaskSegment>();
                        zones.Add(new MaskSegment
                        {
                            StartSeconds = zs,
                            EndSeconds = ze,
                            MinValue = zmin,
                            MaxValue = zmax
                        });
                        foreach (long fire in fires)
                        {
                            int first, last;
                            segmented.BoundsAt((int)fire, out first, out last);
                            if (!segmented.ZoneWithinSegment((int)fire, zs, ze, fs))
                            {
                                // Both zone modes are indeterminate when the
                                // requested span crosses a declared gap.
                                result.IncompleteZones++;
                                continue;
                            }
                            if (ZoneTrigger.Qualifies(displayView, fs, zones, condition,
                                    (int)fire, first, last))
                                times.Add(t0 + (fire - scanOffset) / fs);
                            else
                                result.Vetoed++;
                        }
                    }
                    else
                    {
                        foreach (long fire in fires)
                        {
                            times.Add(t0 + (fire - scanOffset) / fs);
                        }
                        result.Vetoed = 0;
                    }
                    // The viewport split: a record-domain scan finds fires
                    // the chart has no X for. They are reported, never
                    // dropped and never drawn at a wrong time.
                    double tFirst = t0 - 0.5 / fs;
                    double tLast = t0 + (viewLength - 0.5) / fs;
                    var onScreen = new List<double>();
                    foreach (double t in times)
                    {
                        if (t >= tFirst && t <= tLast) onScreen.Add(t);
                        else result.OffScreen++;
                    }
                    result.Times = onScreen.ToArray();
                    result.Total = times.Count;
                }
                catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException)
                {
                    result.Error = ex.Message;
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (generation != _searchGeneration) return;   // superseded
                    ApplySearchResult(result, fs, scan, searchChannel, seams.Length, scanned, viewLength);
                }));
            });
        }
        private void OnSearchClearMarks(object sender, RoutedEventArgs e)
        {
            _searchGeneration++;   // R665: Clear also cancels a scan still running
            _searchHasDisplayedResult = false;
            _searchCriteria = null;
            ScopeChart.ClearPointMarkers("scope.search");
            SearchStatusText.Text = "";
        }
        private void DisplayLazyCapture()
        {
            _lazyDisplayFailed = false;
            double fs = _loadedCapture.SampleRateHz;
            long count = _loadedBigCount;

            // ---- the scan decision (R22): who serves this render? ----
            bool wantScan = ModeCombo.SelectedIndex == 1 && count > 1;
            string fingerprint = null;
            bool matchesCache = false;
            bool matchesInFlight = false;
            if (wantScan)
            {
                fingerprint = FileTriggerFingerprint();
                matchesCache = _lazyScanPath != null
                    && _loadedBigPath == _lazyScanPath && count == _lazyScanCount
                    && fingerprint == _lazyScanFingerprint;
                matchesInFlight = _lazyScanRunPath != null
                    && _loadedBigPath == _lazyScanRunPath && count == _lazyScanRunCount
                    && fingerprint == _lazyScanRunFingerprint;
            }
            if (wantScan && !matchesCache && !matchesInFlight)
            {
                // a NEW scan must own the screen (StartLazyTriggerScan
                // retires any older job itself); a parse failure leaves
                // the honest full view — the old law
                StartLazyTriggerScan(fingerprint, fs, count);
                matchesInFlight = _lazyScanRunPath != null;
                // A failed preflight is cached synchronously, so the
                // preview must report it on this same render.
                matchesCache = _lazyScanPath != null && _loadedBigPath == _lazyScanPath
                    && count == _lazyScanCount && fingerprint == _lazyScanFingerprint;
            }
            else if (!wantScan || matchesCache)
            {
                // no scan wanted, or the cached hit already serves this
                // render: any in-flight job for another identity is retired
                RetireLazyScan();
            }
            // (matchesInFlight: the running job keeps the screen's upgrade
            // path — a re-render never restarts a walk it can simply await)

            if (wantScan && matchesCache && _lazyScanHit >= 0
                && ApplyLazyTriggerWindow(_lazyScanHit, fs, count))
            {
                // the cached scan already placed the window — a bounded
                // reload of exactly that window, no payload walk
                return;
            }

            // R108 (S17a-04): the synchronous full view — the instant
            // ALIASED placeholder (bounded strided reads; the UI thread
            // never walks the payload — the R22 law) unless the cached
            // envelope already serves this identity; the truth pass (the
            // envelope: per-bucket extremes at their true indices, payload
            // checksum verified en route) runs in the background and lands
            // through the generation gate — also the honest placeholder
            // while a background scan runs
            double[] view = null;
            int stride = 1;
            long[] envIndices = null;
            string tierNote;
            bool envCached = _deepEnvPath != null
                && _loadedBigPath == _deepEnvPath
                && _profile.ScopeMaxPointsPerRender == _deepEnvMaxPoints
                && _deepEnvValues != null && _deepEnvIndices != null
                && _deepEnvValues.Length == _deepEnvIndices.Length;
            if (envCached)
            {
                view = _deepEnvValues;
                envIndices = _deepEnvIndices;
                stride = _deepEnvStride;
                tierNote = "full view: largest |sample| per bucket (clean buckets only; payload checksum verified when read)";
            }
            else
            {
                try
                {
                    view = CaptureFile.LoadDecimatedStridedChecked(_loadedBigPath,
                        _profile.ScopeMaxPointsPerRender, _loadedBigHeader, out stride);
                }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException
                    || ex is ArgumentException || ex is NotSupportedException || ex is System.Security.SecurityException)
                {
                    // A trigger scan may already have started for this
                    // failed owner. Retire it before restoring/retaining a
                    // prior view, so its late delivery cannot take over.
                    RetireFileViewJobs();
                    _lazyDisplayFailed = true;
                    ConfigHint.Text = "File preview unavailable: " + ex.Message;
                    return;   // keep the previous chart; no samples were installed
                }
                tierNote = "preview: 1 of every " + stride + " (aliased)";
                if (_deepEnvFailPath == _loadedBigPath
                    && _deepEnvFailMaxPoints == _profile.ScopeMaxPointsPerRender)
                {
                    tierNote += " — envelope unavailable: " + _deepEnvFailMessage + "; unverified preview stays";
                }
                else
                {
                    StartDeepEnvelope(fs, count);
                }
            }
            double xEnd = (double)count / fs;
            if (double.IsNaN(xEnd) || double.IsInfinity(xEnd))
            {
                RetireFileViewJobs();
                _lazyDisplayFailed = true;
                ConfigHint.Text = "File preview unavailable: the time range is not finite.";
                return;
            }
            {
                // Commit the view state only after the read succeeds. A
                // failed preview must not change the old chart's rate,
                // mode or graticule while preserving its pixels.
                _activeSampleRate = fs;
                _triggerMode = true;
                ApplyGraticule();
                ScopeChart.ClearAll();
                // Drawn samples at their TRUE positions (the envelope) or
                // stride apart (the placeholder) — parametric X grid.
                double[] xs = new double[view.Length];
                for (int i = 0; i < view.Length; i++)
                {
                    xs[i] = (envIndices != null
                        ? (double)envIndices[i] : (double)(i * stride)) / fs;
                }
                ScopeChart.SetXRange(0, xEnd);
                if (envCached)
                {
                    try { ScopeChart.SetCaptureSparseData(0, xs, Transform(0, view)); }
                    catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
                    {
                        ScopeChart.ClearLine(0);
                        // ClearAll has retired the displayed trace: stale
                        // full-rate analysis and Zoom must not survive it.
                        _deepGeneration++;
                        SetFileMeasurementWindow(null, -1);
                        _fileTraceNote = "Protected sparse view unavailable: " + ex.Message;
                        DrawReference();
                        DrawMath();
                        if (_zoomOn) DrawZoom();
                        ConfigHint.Text = _fileTraceNote;
                        UpdateTraceNotices();
                        return;
                    }
                    _fileTraceNote = "Verified sparse display: " + _deepEnvHiddenBuckets
                        + " mixed buckets hidden, " + _deepEnvEdgeBreakBuckets + " declared edge breaks. "
                        + "Unreported gaps remain unknown; use Go for a full-rate window.";
                }
                else
                {
                    ScopeChart.SetParametricData(0, xs, Transform(0, view));
                    _fileTraceNote = "Sparse preview may bridge declared gaps or hide non-finite samples; use Go for a full-rate window.";
                }
                UpdateTraceNotices();
            }

            // The chart owns these sparse, possibly irregularly-spaced
            // points. They are not a uniformly sampled analysis window:
            // do not feed them to the meters, math or export as raw data.
            _deepGeneration++;   // a previous full-window analysis cannot repaint this preview
            SetFileMeasurementWindow(null, -1);
            tierNote += " — choose Go to sample for a full-rate window";

            ConfigHint.Text = "File (deep): " + _loadedFileName
                + "  ·  " + count.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ " + FormatRate(fs) + "S/s"
                + "  ·  " + _loadedCapture.SourceType
                + "  ·  " + tierNote
                + LazyScanNote(matchesCache, matchesInFlight);
            _lastTriggerStatus = matchesCache && _lazyScanHit == -4
                ? "FILE trigger scan refused" : alignedStatus(matchesInFlight);
            UpdateStatus();
            UpdateCursorReadout();
            DrawReference();   // stage 4.9
            DrawMath();        // R104
            if (_zoomOn) DrawZoom();
        }
        private string LazyScanNote(bool matchesCache, bool matchesInFlight)
        {
            if (matchesInFlight) return "  ·  scanning for trigger… (Esc cancels)";
            if (matchesCache)
            {
                if (_lazyScanHit == -1) return "  ·  no trigger found (whole file scanned)";
                if (_lazyScanHit == -2) return "  ·  scan cancelled — change a trigger box to rescan";
                if (_lazyScanHit == -3) return "  ·  scan incomplete: readable payload did not match the requested range";
                if (_lazyScanHit == -4) return "  ·  trigger scan refused: " + _lazyScanFailure;
            }
            return "";
        }
        private string alignedStatus(bool matchesInFlight)
        {
            return matchesInFlight ? "FILE (deep) scanning for trigger…" : "FILE (deep) decimated view";
        }
        private void RetireFileViewJobs()
        {
            _fileZoomPyramid.Retire();
            // A new owner, clear, live start or close must not retain the old
            // file Zoom's direct-copy buffer after its view has been retired.
            _zoomScratch = null;
            RetireLazyScan();
            _lazyScanPath = null;
            _lazyScanCount = 0;
            _lazyScanFingerprint = null;
            _lazyScanHit = 0;
            _lazyScanFailure = null;
            _deepEnvGeneration++;
            if (_deepEnvCts != null)
            {
                lock (_deepEnvCtsGate)
                {
                    try { _deepEnvCts.Cancel(); } catch (ObjectDisposedException) { }
                }
                _deepEnvCts = null;   // the worker disposes its own source
            }
            _deepEnvRunPath = null;
            _deepEnvRunMaxPoints = 0;
            _deepEnvPath = null;
            _deepEnvMaxPoints = 0;
            _deepEnvValues = null;
            _deepEnvIndices = null;
            _deepEnvStride = 0;
            _deepEnvHiddenBuckets = _deepEnvEdgeBreakBuckets = 0;
            _deepEnvFailPath = null;
            _deepEnvFailMaxPoints = 0;
            _deepEnvFailMessage = null;
            _deepGeneration++;   // a previous asynchronous analysis cannot repaint the new owner
        }
        private void RetireLazyScan()
        {
            _lazyScanGeneration++;
            _lazyScanRunPath = null;
            _lazyScanRunCount = 0;
            _lazyScanRunFingerprint = null;
            if (_lazyScanCts != null)
            {
                try { _lazyScanCts.Cancel(); }
                catch (ObjectDisposedException) { }
                try { _lazyScanCts.Dispose(); }
                catch (ObjectDisposedException) { }
                _lazyScanCts = null;
            }
        }
        private void StartLazyTriggerScan(string fingerprint, double fs, long count)
        {
            RetireLazyScan();   // any older job is stale now
            string path = _loadedBigPath;
            CaptureFile.CaptureHeaderInfo expectedHeader = _loadedBigHeader;
            string parseError = null;
            IStreamTrigger fileTrigger = BuildFileTrigger(fs, ref parseError);
            try
            {
                if (fileTrigger == null || parseError != null)
                    throw new ArgumentException(parseError ?? "The current trigger family could not be built.");
                if (count > int.MaxValue) throw new ArgumentOutOfRangeException("count");
                // The typed ledger is snapshotted on the UI thread, before
                // the worker takes ownership. Unknown/truncated ledgers are
                // refused, not silently interpreted as uninterrupted input.
                int[] seams = CaptureGapBoundaries.ForWindow(_loadedCapture, count, 0, (int)count);
                fileTrigger = new SegmentedTrigger(fileTrigger, count, seams);
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is InvalidOperationException)
            {
                _lazyScanPath = path;
                _lazyScanCount = count;
                _lazyScanFingerprint = fingerprint;
                _lazyScanHit = -4;
                _lazyScanFailure = ex.Message;
                return;
            }
            _lazyScanFailure = null;
            int generation = _lazyScanGeneration;   // this job owns the screen from here
            _lazyScanRunPath = path;
            _lazyScanRunCount = count;
            _lazyScanRunFingerprint = fingerprint;
            var cts = new CancellationTokenSource();
            _lazyScanCts = cts;
            CancellationToken token = cts.Token;
            // R655 (F7): was { Environment.TickCount } -- a long holding a
            // 32-bit counter, so a scan running across the wrap compared
            // a negative `now` against a large positive base, the 200 ms
            // gate never opened again, and the progress line froze for
            // the rest of the file with no error anywhere.
            long[] lastReport = { MonoClock.Ticks };   // the 200 ms progress throttle
            System.Threading.Tasks.Task.Run(delegate
            {
                long result;
                string failure = null;
                try
                {
                    // Keep one open stream for the whole scan so separate
                    // chunks cannot silently switch to a replacement path.
                    using (CaptureFile.CaptureRangeReader reader = CaptureFile.OpenRangeReader(path, expectedHeader))
                    {
                        result = LazyTriggerScan.Run(
                            delegate(long start, int take) { return reader.ReadRange(start, take); },
                            fileTrigger, count, token,
                            delegate(long scanned, long total)
                            {
                                long now = MonoClock.Ticks;
                                if (MonoClock.MsBetween(lastReport[0], now) < 200) return;
                                lastReport[0] = now;
                                long done = scanned;
                                Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    if (generation != _lazyScanGeneration || !IsLazyFileCapture
                                        || _lazyScanCts != cts || _lazyScanRunPath != path) return;
                                    ConfigHint.Text = LazyScanProgressLine(done, count, fs)
                                        + (_refTriggerNote == null ? "" : "  ·  " + _refTriggerNote);
                                }));
                            });
                    }
                }
                catch (Exception ex)
                {
                    result = -4;
                    failure = string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message;
                }
                if (token.IsCancellationRequested) return;   // retired before delivery
                long completed = result;
                string completedFailure = failure;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (generation != _lazyScanGeneration || !IsLazyFileCapture || _running) return;
                    _lazyScanRunPath = null;
                    _lazyScanRunCount = 0;
                    _lazyScanRunFingerprint = null;
                    _lazyScanPath = path;
                    _lazyScanCount = count;
                    _lazyScanFingerprint = fingerprint;
                    _lazyScanHit = completed;
                    _lazyScanFailure = completedFailure;
                    if (_lazyScanCts == cts)
                    {
                        try { cts.Dispose(); } catch (ObjectDisposedException) { }
                        _lazyScanCts = null;
                    }
                    if (completed >= 0)
                    {
                        ApplyLazyTriggerWindow(completed, fs, count);
                        return;
                    }
                    _lastTriggerStatus = completed == -4 ? "FILE trigger scan refused"
                        : completed == -3 ? "FILE (deep) scan incomplete"
                        : "FILE (deep) decimated view (no trigger found)";
                    ConfigHint.Text = "File (deep): " + _loadedFileName
                        + "  ·  " + count.ToString("N0", CultureInfo.InvariantCulture)
                        + " samples @ " + FormatRate(fs) + "S/s"
                        + "  ·  " + _loadedCapture.SourceType
                        + "  ·  payload checksum not verified"
                        + LazyScanNote(true, false)
                        + (_refTriggerNote == null ? "" : "  ·  " + _refTriggerNote);
                    UpdateStatus();
                }));
            });
        }
        private string LazyScanProgressLine(long scanned, long count, double fs)
        {
            int pct = count > 0 ? (int)(100L * scanned / count) : 0;
            return "File (deep): " + _loadedFileName
                + "  ·  " + count.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ " + FormatRate(fs) + "S/s"
                + "  ·  " + _loadedCapture.SourceType
                + "  ·  scanning for trigger… " + pct.ToString(CultureInfo.InvariantCulture) + "% (Esc cancels)";
        }
        private bool ApplyLazyTriggerWindow(long t, double fs, long count)
        {
            long window = WindowSamples(fs);
            long wPre = window / 2;
            long start = Math.Max(0, t - wPre);
            long length = Math.Min(count - start, window);
            if (length < 2) return false;
            double[] view;
            try { view = CaptureFile.LoadRangeChecked(_loadedBigPath, start, length, _loadedBigHeader); }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException
                || ex is ArgumentException || ex is NotSupportedException || ex is System.Security.SecurityException)
            {
                ConfigHint.Text = "Trigger window unavailable: " + ex.Message;
                return false;
            }
            if (view == null || view.Length < 2) return false;
            _activeSampleRate = fs;   // only a successfully read window changes the view's clock
            _deepGeneration++;   // a previous window's analysis cannot repaint this window
            int pre = (int)(t - start);
            _triggerMode = true; // static view semantics (fixed X window)
            ApplyGraticule();
            ScopeChart.ClearAll();
            double t0 = -pre / fs;
            _lastWindowT0 = t0;   // stage 4.9
            _lastWindowSpanSeconds = view.Length / fs;
            ScopeChart.SetXRange(t0, t0 + _lastWindowSpanSeconds);
            DrawFileWindowTrace(view, start, fs, t0);
            SetFileMeasurementWindow(view, start);   // full-rate file window
            ConfigHint.Text = "File (deep): " + _loadedFileName
                + "  ·  " + count.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ " + FormatRate(fs) + "S/s"
                + "  ·  " + _loadedCapture.SourceType
                + "  ·  trigger-aligned window (loaded from disk; payload checksum not verified)";
            _lastTriggerStatus = "FILE (deep) TRIGGER-ALIGNED";
            UpdateStatus();
            UpdateCursorReadout();
            DrawReference();   // stage 4.9
            DrawMath();        // R104
            if (_zoomOn) DrawZoom();
            return true;
        }
        private void OnGoSample(object sender, RoutedEventArgs e)
        {
            if (_loadedCapture == null) return;
            double fs = _loadedCapture.SampleRateHz;
            long count = IsLazyFileCapture ? _loadedBigCount : _loadedCapture.Samples.Length;
            if (count < 2) return;

            long start;
            if (!long.TryParse((GoSampleBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out start))
            {
                ConfigHint.Text = "Go to sample: enter an index 0.." + (count - 1).ToString("N0", CultureInfo.InvariantCulture) + ".";
                return;
            }
            // R665 (audit row "Go-to-sample"): THE CLAMP SAYS SO NOW. An
            // index past the end (or a negative one) was silently moved
            // to the last window, and the only trace of it was that the
            // resulting "Go: samples [a .. b)" line held different
            // numbers from the ones just typed -- which reads as the
            // scope having obeyed. A request outside the recording is an
            // answer about a DIFFERENT part of the file, so it is named.
            long requested = start;
            start = Math.Max(0, Math.Min(count - 2, start));
            string clampNote = start == requested ? ""
                : "  (requested " + requested.ToString("N0", CultureInfo.InvariantCulture)
                  + ", clamped to the recording's 0.." + (count - 1).ToString("N0", CultureInfo.InvariantCulture) + ")";
            long window = Math.Min(WindowSamples(fs), count - start);
            if (window < 2) return;
            if (IsLazyFileCapture)
            {
                // An explicit window owns the screen, not a pending scan
                // or full-view envelope that could later redraw over it.
                RetireFileViewJobs();
            }

            double[] view;
            try
            {
                if (IsLazyFileCapture)
                {
                    view = CaptureFile.LoadRangeChecked(_loadedBigPath, start, window, _loadedBigHeader);
                }
                else
                {
                    view = new double[window];
                    Array.Copy(_loadedCapture.Samples, start, view, 0, window);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException
                || ex is ArgumentException || ex is NotSupportedException || ex is System.Security.SecurityException)
            {
                ConfigHint.Text = "Go to sample failed: " + ex.Message;
                return;   // keep the previous view instead of installing missing samples
            }

            _deepGeneration++;   // a previous window's analysis cannot repaint this one
            _triggerMode = true;
            ApplyGraticule();
            ScopeChart.ClearAll();
            double t0 = 0.0;   // view[0] is the requested sample, the local window origin
            _lastWindowT0 = t0;   // stage 4.9
            _lastWindowSpanSeconds = view.Length / fs;
            ScopeChart.SetXRange(t0, t0 + _lastWindowSpanSeconds);
            DrawFileWindowTrace(view, start, fs, t0);

            SetFileMeasurementWindow(view, start);
            DrawReference();
            DrawMath();   // the math input is the new window, not the one Go replaced

            ConfigHint.Text = "Go: samples [" + start.ToString("N0", CultureInfo.InvariantCulture)
                + " .. " + (start + view.Length).ToString("N0", CultureInfo.InvariantCulture)
                + ") of " + count.ToString("N0", CultureInfo.InvariantCulture)
                + (IsLazyFileCapture ? " (loaded from disk; payload checksum not verified)" : "")
                + clampNote   // R665
                + (_refTriggerNote == null ? "" : "  ·  " + _refTriggerNote);
            _lastTriggerStatus = "FILE window @" + start.ToString("N0", CultureInfo.InvariantCulture);
            UpdateStatus();
            UpdateCursorReadout();
            if (_zoomOn) DrawZoom();
        }
        private void RetireReferenceRead()
        {
            _refReadGeneration++;
            _refReadPending = false;
            lock (_refReadCtsGate)
            {
                var old = _refReadCts;
                _refReadCts = null;
                if (old != null) old.Cancel();
            }
        }
        private void OnReferenceFile(object sender, RoutedEventArgs e)
        {
            if (_refReadPending)
            {
                RetireReferenceRead();
                RefButton.Content = "Ref…";
                RefButton.IsEnabled = true;
                ConfigHint.Text = "Reference read cancelled.";
                return;
            }
            if (_refSamples != null)
            {
                _refSamples = null;
                _refIndices = null;
                _refSparseProtected = false;
                _refSparseHiddenBuckets = _refSparseEdgeBreakBuckets = 0;
                _refSeams = null;
                _refTriggerNote = null;
                _refDisplayNote = null;
                UpdateTraceNotices();
                _refFs = 0;
                _refName = null;
                RetireReferenceRead();
                RefButton.Content = "Ref…";
                ScopeChart.ClearLine(4);
                ConfigHint.Text = "Reference removed.";
                return;
            }

            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;

            string refPath = dialog.FileName;
            int maxPoints = _profile.ScopeMaxPointsPerRender;
            int maxBuckets = ScopeChart.CaptureSparseBucketBudget(maxPoints);
            int generation = ++_refReadGeneration;
            var cts = new System.Threading.CancellationTokenSource();
            var token = cts.Token;
            _refReadPending = true;
            lock (_refReadCtsGate) { _refReadCts = cts; }
            RefButton.Content = "Cancel ref";
            RefButton.IsEnabled = true;
            ConfigHint.Text = "Reference: reading " + System.IO.Path.GetFileName(refPath)
                + " (verifying payload checksum)…";

            System.Threading.Tasks.Task.Run(delegate
            {
                CaptureData loaded = null;
                int[] refSeams = null;
                double[] values = null;
                long[] indices = null;
                int envStride = 1, hiddenBuckets = 0, edgeBreakBuckets = 0;
                CaptureFile.CaptureHeaderInfo envelopeHeader = null;
                bool sparse = false;
                bool cancelled = false;
                string error = null;
                try
                {
                    token.ThrowIfCancellationRequested();
                    CaptureFile.CaptureHeaderInfo header = CaptureFile.ReadHeader(refPath);
                    token.ThrowIfCancellationRequested();
                    if (header.SampleCount > BigFileLazySamples)
                    {
                        sparse = true;
                        values = CaptureFile.LoadGapAwareDecimatedChecked(refPath, maxBuckets, header, token,
                            out envStride, out indices, out envelopeHeader, out hiddenBuckets, out edgeBreakBuckets);
                    }
                    else
                    {
                        loaded = CaptureFile.LoadBoundedChecked(refPath, BigFileLazySamples, header, token);
                        if (loaded.Samples == null) throw new InvalidDataException("Reference samples are missing.");
                        // The reference owns its own hole ledger, not the
                        // main capture's, for full-rate trigger alignment.
                        refSeams = CaptureGapBoundaries.ForWindow(loaded, loaded.Samples.LongLength, 0, loaded.Samples.Length);
                    }
                    token.ThrowIfCancellationRequested();
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                }
                catch (Exception ex)
                {
                    error = string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message;
                }
                finally
                {
                    // A newer job may already own the slot. Never clear its
                    // source, and never dispose concurrently with Cancel.
                    lock (_refReadCtsGate)
                    {
                        if (object.ReferenceEquals(_refReadCts, cts)) _refReadCts = null;
                        cts.Dispose();
                    }
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (generation != _refReadGeneration)
                    {
                        return;   // a newer click owns the ref slot — drop without touching its button
                    }
                    _refReadPending = false;
                    RefButton.IsEnabled = true;
                    if (cancelled || error != null)
                    {
                        _refSamples = null;
                        _refIndices = null;
                        _refSparseProtected = false;
                        _refSparseHiddenBuckets = _refSparseEdgeBreakBuckets = 0;
                        _refSeams = null;
                        _refTriggerNote = null;
                        _refDisplayNote = null;
                        UpdateTraceNotices();
                        _refFs = 0;
                        _refName = null;
                        RefButton.Content = "Ref…";
                        ConfigHint.Text = cancelled ? "Reference read cancelled." : "Could not load reference: " + error;
                        return;
                    }
                    if (sparse)
                    {
                        _refSamples = values;
                        _refIndices = indices;
                        _refSparseProtected = true;
                        _refSparseHiddenBuckets = hiddenBuckets;
                        _refSparseEdgeBreakBuckets = edgeBreakBuckets;
                        _refSeams = null;   // sparse preview cannot be fed to a trigger
                        _refTriggerNote = null;
                        _refDisplayNote = null;
                        _refFs = envelopeHeader.SampleRateHz;
                    }
                    else
                    {
                        _refSamples = loaded.Samples;
                        _refIndices = null;   // this reference is full-rate
                        _refSparseProtected = false;
                        _refSparseHiddenBuckets = _refSparseEdgeBreakBuckets = 0;
                        _refSeams = refSeams;
                        _refTriggerNote = null;
                        _refDisplayNote = null;
                        _refFs = loaded.SampleRateHz;
                    }
                    UpdateTraceNotices();
                    _refName = System.IO.Path.GetFileName(refPath);
                    RefButton.Content = "Ref ×";
                    ConfigHint.Text = sparse
                        ? "Reference: " + _refName
                            + " (sparse largest |sample| per clean bucket; source indices; payload checksum verified when read; no trigger alignment)"
                        : "Reference: " + _refName
                            + (_triggerMode ? "" : " (drawn from t=0; switch to Triggered for trigger alignment)");
                    if (_running && !_triggerMode) ConfigHint.Text += " — hidden while Rolling runs";
                    if (_triggerMode || !_running)
                    {
                        DrawReference();
                        DrawMath();   // R104: math shares CH1's V/div
                    }
                }));
            });
        }
        private void DrawReference()
        {
            _refTriggerNote = null;
            _refDisplayNote = null;
            UpdateTraceNotices();
            if (_refSamples == null || _refSamples.Length == 0)
            {
                ScopeChart.ClearLine(4);
                return;
            }

            if (_refIndices != null)
            {
                // A bucket maximum can be anywhere inside its bucket. Draw
                // its true source time, and never feed this sparse sequence
                // to a trigger as though it were a uniform sampled trace.
                if (_refIndices.Length != _refSamples.Length || _refFs <= 0
                    || double.IsNaN(_refFs) || double.IsInfinity(_refFs))
                {
                    ScopeChart.ClearLine(4);
                    _refDisplayNote = "Sparse reference unavailable: invalid indices or sample rate.";
                    UpdateTraceNotices();
                    return;
                }
                var xs = new double[_refSamples.Length];
                var ys = new double[_refSamples.Length];
                double scale = VdivOf(0);
                double offset = PositionOf(0);
                for (int i = 0; i < _refSamples.Length; i++)
                {
                    xs[i] = _refIndices[i] / _refFs;
                    ys[i] = (_refSamples[i] - offset) / scale;
                }
                if (_refSparseProtected)
                {
                    try { ScopeChart.SetCaptureSparseData(4, xs, ys); }
                    catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
                    {
                        ScopeChart.ClearLine(4);
                        _refDisplayNote = "Protected sparse reference unavailable: " + ex.Message;
                        UpdateTraceNotices();
                        return;
                    }
                    _refDisplayNote = "Verified sparse reference: " + _refSparseHiddenBuckets
                        + " mixed buckets hidden, " + _refSparseEdgeBreakBuckets + " declared edge breaks. "
                        + "Unreported gaps remain unknown; no trigger alignment.";
                }
                else
                {
                    ScopeChart.SetParametricData(4, xs, ys);
                    _refDisplayNote = "Sparse reference may bridge declared gaps or hide non-finite samples.";
                }
                UpdateTraceNotices();
                return;
            }

            double[] view = _refSamples;
            int viewStart = 0;
            double t0 = 0.0;
            if (ModeCombo.SelectedIndex == 1 && _refSamples.Length > 1)
            {
                string parseError = null;
                IStreamTrigger trigger = BuildFileTrigger(_refFs, ref parseError);
                long t = -1;
                if (trigger != null && parseError == null)
                {
                    try
                    {
                        // Never carry trigger state across this reference's
                        // declared seams; a delayed rule reports its own
                        // crossing position, not this confirmation index.
                        var segmented = new SegmentedTrigger(trigger, _refSamples.Length, _refSeams);
                        for (int i = 0; i < _refSamples.Length && t < 0; i++)
                        {
                            long hit = segmented.Feed(i, _refSamples[i]);
                            if (hit >= 0) t = hit;
                        }
                    }
                    catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
                    {
                        t = -1;
                        _refTriggerNote = "Reference trigger scan refused: " + ex.Message;
                    }
                }
                else _refTriggerNote = "Reference trigger scan refused: "
                    + (parseError ?? "The current trigger family could not be built.");
                if (t >= 0)
                {
                    long window = WindowSamples(_refFs);
                    long wPre = window / 2;
                    long start = Math.Max(0, t - wPre);
                    long length = Math.Min(_refSamples.Length - start, window);
                    if (length >= 2)
                    {
                        var slice = new double[length];
                        Array.Copy(_refSamples, start, slice, 0, length);
                        view = slice;
                        viewStart = (int)start;
                        t0 = -(t - start) / _refFs;
                    }
                }
            }

            // A refused alignment is not a zero-time reference. Do not hand
            // an observed non-finite value to the chart or leave an old line.
            if (_refTriggerNote != null)
            {
                ScopeChart.ClearLine(4);
                if (!(ConfigHint.Text ?? "").Contains(_refTriggerNote))
                    ConfigHint.Text = (ConfigHint.Text ?? "") + "  ·  " + _refTriggerNote;
                return;
            }

            // The reference is patched through CH1's current V/div + Position
            // (a DSO reference behaves like a signal patched into the input).
            double vdiv = VdivOf(0);
            double position = PositionOf(0);
            var transformed = new double[view.Length];
            for (int i = 0; i < view.Length; i++)
            {
                transformed[i] = (view[i] - position) / vdiv;
            }
            try
            {
                int[] viewSeams = CaptureTraceProjection.SliceSeams(_refSeams, _refSamples.Length, viewStart, view.Length);
                if (viewSeams.Length == 0 && !CaptureTraceProjection.ContainsNonFinite(transformed))
                    ScopeChart.SetLineData(4, transformed, _refFs, t0, _profile.ScopeMaxPointsPerRender);
                else
                {
                    int hidden = ScopeChart.SetCaptureTraceData(4, transformed, _refFs, t0,
                        _profile.ScopeMaxPointsPerRender, viewSeams);
                    _refDisplayNote = "Reference Y-T: gap-aware preview; " + hidden.ToString(CultureInfo.InvariantCulture)
                        + " coarse bucket(s) hidden; cursor/overview unavailable for this line.";
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is OverflowException)
            {
                ScopeChart.ClearLine(4);
                _refDisplayNote = "Reference trace unavailable: " + ex.Message;
            }
            UpdateTraceNotices();
        }
        private void OnClear(object sender, RoutedEventArgs e)
        {
            Stop(null);
            ScopeChart.ClearAll();
            ResetDisplayBuffers();
            for (int ch = 0; ch < _measurements.Length; ch++)
            {
                _measurements[ch].Reset();
            }
            _loadedCapture = null;
            _fileTraceNote = null;
            _zoomTraceNote = null;
            _mathTraceNote = null;
            if (ScopeZoomChart != null) ScopeZoomChart.ClearAll();
            _loadedFileName = null;
            _loadedBigPath = null;
            _loadedBigCount = 0;
            _loadedBigHeader = null;
            RetireFileViewJobs();   // the cleared view owns no file jobs or cached results
            RetireReferenceRead();   // cancel I/O and retire any pending delivery
            _refSamples = null;
            _refIndices = null;
            _refSparseProtected = false;
            _refSparseHiddenBuckets = _refSparseEdgeBreakBuckets = 0;
            _refSeams = null;
            _refTriggerNote = null;
            _refDisplayNote = null;
            UpdateTraceNotices();
            _refFs = 0;
            _refName = null;
            if (RefButton != null) { RefButton.Content = "Ref…"; RefButton.IsEnabled = true; }
            ShowGoControls(false);
            _lastTriggerStatus = "";
            ConfigHint.Text = "";
            UpdateStatus();
        }

        internal void Display() { DisplayLoadedCapture(); }
        internal void Open(string path) { Microsoft.Win32.OpenFileDialog.NextFile = path; OnOpenCapture(this, new RoutedEventArgs()); }
        internal void OpenReference(string path) { Microsoft.Win32.OpenFileDialog.NextFile = path; OnReferenceFile(this, new RoutedEventArgs()); }
        // Other tests exercise trigger semantics, so explicitly drain the
        // asynchronous reference completion before those assertions.
        internal void OpenReferenceAndWait(string path)
        {
            OpenReference(path);
            if (_refReadPending)
            {
                Action completion;
                if (!Dispatcher.Take(out completion, 10000)) throw new TimeoutException("reference completion");
                completion();
            }
        }
        internal void RefreshReference() { DrawReference(); }
        internal void Clear() { OnClear(this, new RoutedEventArgs()); }
        internal void Search() { OnSearchMarkAll(this, new RoutedEventArgs()); }
        internal void SearchClear() { OnSearchClearMarks(this, new RoutedEventArgs()); }
        internal void SimulateNewWindow() { InvalidateSearchForNewWindow(); }
        internal void Go(long start) { GoSampleBox.Text = start.ToString(CultureInfo.InvariantCulture); OnGoSample(this, new RoutedEventArgs()); }
        internal void StartScan(long count) { StartLazyTriggerScan(FileTriggerFingerprint(), _loadedCapture.SampleRateHz, count); }
        internal void Retire() { RetireFileViewJobs(); }
    }

    internal static class ScopeChecks
    {
        private static int _passed, _failed;
        private static void Check(bool ok, string description)
        {
            if (ok) { _passed++; Console.WriteLine("  [PASS] " + description); }
            else { _failed++; Console.WriteLine("  [FAIL] " + description); }
        }
        private static bool Near(double a, double b) { return Math.Abs(a - b) < 1e-9; }
        private static CaptureData Capture(double[] values, int seam, bool truncated)
        {
            return new CaptureData
            {
                Samples = values, SampleRateHz = 10, SourceType = "synthetic",
                CreatedUtc = DateTime.UtcNow, Gaps = seam < 0 ? new CaptureGap[0] : new[] { new CaptureGap(seam, 3) },
                GapsTotalMissing = seam < 0 ? 0 : 3, GapsTruncated = truncated
            };
        }
        // Header-only lazy-open fixture: the advertised 4,000,001-sample
        // zero payload is extended without allocating a matching double[].
        // Its seed checksum is deliberately NOT the large payload's hash;
        // the header/preview path must explicitly stay unverified.
        private static void MakeHeaderOnlyBig(string path, bool truncated = true)
        {
            CaptureFile.Save(path, Capture(new[] { -1.0, -1, 1, 1 }, 2, truncated));
            byte[] seed = File.ReadAllBytes(path);
            int offset = CaptureFile.Magic.Length + 4;
            int size = BitConverter.ToInt32(seed, CaptureFile.Magic.Length);
            string header = Encoding.UTF8.GetString(seed, offset, size);
            string needle = "\"sample_count\": 4";
            if (!header.Contains(needle)) throw new InvalidOperationException("Unexpected synthetic seed header.");
            header = header.Replace(needle, "\"sample_count\": 4000001");
            byte[] encoded = Encoding.UTF8.GetBytes(header);
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                byte[] magic = Encoding.ASCII.GetBytes(CaptureFile.Magic);
                stream.Write(magic, 0, magic.Length);
                byte[] length = BitConverter.GetBytes(encoded.Length);
                stream.Write(length, 0, length.Length);
                stream.Write(encoded, 0, encoded.Length);
                stream.SetLength(stream.Position + 4000001L * 8);
            }
        }
        private static FakeScope Full(double[] values, int seam, bool truncated)
        {
            var scope = new FakeScope();
            scope._loadedCapture = Capture(values, seam, truncated);
            scope._loadedFileName = "synthetic.enfcap";
            scope._activeSampleRate = 10;
            scope.ModeCombo.SelectedIndex = 1;
            return scope;
        }
        private static FakeScope Lazy(string path, long count, int seam, bool truncated)
        {
            var scope = new FakeScope();
            scope._loadedCapture = Capture(null, seam, truncated);
            scope._loadedBigPath = path;
            scope._loadedBigCount = count;
            scope._loadedBigHeader = File.Exists(path) ? CaptureFile.ReadHeader(path) : null;
            scope._loadedFileName = Path.GetFileName(path);
            scope._activeSampleRate = 10;
            scope.ModeCombo.SelectedIndex = 1;
            return scope;
        }
        private static void SetZone(FakeScope scope, bool mustNotEnter, double start, double end)
        {
            scope.ZoneQualifyCheck.IsChecked = true;
            scope.ZoneCondCombo.SelectedIndex = mustNotEnter ? 1 : 0;
            scope.ZoneStartBox.Text = start.ToString("R", CultureInfo.InvariantCulture);
            scope.ZoneEndBox.Text = end.ToString("R", CultureInfo.InvariantCulture);
            scope.ZoneMinBox.Text = "0.9";
            scope.ZoneMaxBox.Text = "1.1";
        }
        private static Action Await(FakeScope scope, string name, int timeout = 5000)
        {
            Action a;
            if (scope.Dispatcher.Take(out a, timeout)) return a;
            Check(false, name + " delivered a completion callback");
            return null;
        }
        private static void Group(string label, Action action)
        {
            try { action(); }
            catch (Exception ex) { Check(false, label + " threw " + ex.GetType().Name + ": " + ex.Message); }
        }
        internal static int Run(string dir, out int failed)
        {
            _passed = _failed = 0;
            Group("full file", delegate
            {
                var full = Full(new[] { -1.0, -1, 1, 1, -1, 1 }, 2, false);
                full.Display();
                Check(full._lastTriggerStatus == "FILE TRIGGER-ALIGNED" && full._deepWindowFileStart == 3
                    && full._deepWindow[0].Length == 3 && Near(full._deepWindow[0][0], 1),
                    "CAP-D33: full file skips the phantom seam edge and aligns to the real later edge");
                full.Search();
                Check(full.ScopeChart.Markers.Length == 1 && Near(full.ScopeChart.Markers[0], 0),
                    "CAP-D33: an aligned full-file slice keeps its retained index for a later search");
                var onlySeam = Full(new[] { -1.0, -1, 1, 1 }, 2, false);
                onlySeam.Display();
                Check(onlySeam._lastTriggerStatus == "FILE full view" && onlySeam._deepWindowFileStart == 0,
                    "CAP-D33: no trigger is claimed when the only crossing is a declared seam");
                var clean = Full(new[] { -1.0, -1, 1, 1 }, -1, false);
                clean.Display();
                Check(clean._lastTriggerStatus == "FILE TRIGGER-ALIGNED", "CAP-D33: ordinary unbroken file triggering stays available");
                var invalid = Full(new[] { -1.0, -1, 1, 1 }, 2, true);
                invalid.Display();
                Check(invalid._lastTriggerStatus == "FILE trigger scan refused" && invalid.ConfigHint.Text.Contains("truncated")
                    && invalid._deepWindowFileStart == 0, "CAP-D33: a truncated ledger refuses trigger alignment and explains why");
                var unavailable = Full(new[] { -1.0, -1, 1, 1 }, -1, false);
                unavailable.TriggerFactory = delegate { return null; }; unavailable.Display();
                Check(unavailable._lastTriggerStatus == "FILE trigger scan refused" && unavailable.ConfigHint.Text.Contains("could not be built"),
                    "CAP-D33: a missing trigger rule is reported as a refusal, not a full scan");
                var recovered = Full(new[] { -1.0, -1, 1, 1 }, -1, false);
                recovered._loadedCapture.Recovered = true;
                recovered.Display();
                Check(recovered._lastTriggerStatus == "FILE trigger scan refused" && recovered.ConfigHint.Text.Contains("unverified"),
                    "CAP-D33: a recovered file does not silently trigger as verified input");
            });
            Group("reference file trigger", delegate
            {
                string seamPath = Path.Combine(dir, "reference-seam.enfcap");
                CaptureFile.Save(seamPath, Capture(new[] { -1.0, -1, 1, 1, -1, 1 }, 2, false));
                var scope = new FakeScope(); scope.ModeCombo.SelectedIndex = 1; scope._triggerMode = true;
                scope.OpenReferenceAndWait(seamPath);
                Check(scope.ScopeChart.ReferenceLine != null && scope.ScopeChart.ReferenceLine.Length == 3
                    && Near(scope.ScopeChart.ReferenceLine[0], 1) && Near(scope.ScopeChart.ReferenceT0, -.2),
                    "CAP-D36: full reference skips a false seam edge and aligns to the later local edge");
                var independent = new FakeScope(); independent.ModeCombo.SelectedIndex = 1; independent._triggerMode = true;
                independent._loadedCapture = Capture(new[] { -1.0, -1, 1, 1, -1, 1 }, 4, false);
                independent.OpenReferenceAndWait(seamPath);
                Check(independent.ScopeChart.ReferenceLine != null && independent.ScopeChart.ReferenceLine.Length == 3
                    && Near(independent.ScopeChart.ReferenceLine[0], 1),
                    "CAP-D36: a reference uses its own seam ledger, not the main file's ledger");
                string replacedPath = Path.Combine(dir, "reference-replaced.enfcap");
                CaptureFile.Save(replacedPath, Capture(new[] { -1.0, -1, 1, 1, -1, 1 }, -1, false));
                CaptureFile.AfterNextHeader = delegate(string path)
                {
                    CaptureData newer = Capture(new[] { -1.0, -1, 1, 1, -1, 1 }, 2, false);
                    newer.SampleRateHz = 20; CaptureFile.Save(path, newer);
                };
                var replaced = new FakeScope(); replaced.ModeCombo.SelectedIndex = 1; replaced._triggerMode = true;
                replaced.OpenReferenceAndWait(replacedPath);
                Check(replaced._refSamples == null && replaced.ScopeChart.ReferenceLine == null
                    && replaced.ConfigHint.Text.Contains("header changed"),
                    "CAP-D37: a replaced full reference refuses the changed observed header");
                string grownPath = Path.Combine(dir, "reference-grown.enfcap");
                CaptureFile.Save(grownPath, Capture(new[] { -1.0, -1, 1, 1 }, -1, false));
                CaptureFile.AfterNextHeader = delegate(string path) { MakeHeaderOnlyBig(path, false); };
                var grown = new FakeScope(); grown.ModeCombo.SelectedIndex = 1; grown._triggerMode = true;
                grown.OpenReferenceAndWait(grownPath);
                Check(grown._refSamples == null && grown.ConfigHint.Text.Contains("header changed"),
                    "CAP-D37: a full reference that changes to a big file is refused before allocation");
                string changedBigPath = Path.Combine(dir, "reference-replaced-sparse.enfcap");
                MakeHeaderOnlyBig(changedBigPath, false);
                CaptureFile.AfterNextHeader = delegate(string path)
                {
                    CaptureData newer = Capture(new[] { -1.0, -1, 1, 1, -1, 1 }, -1, false);
                    newer.SampleRateHz = 20; CaptureFile.Save(path, newer);
                };
                var sparseChanged = new FakeScope(); sparseChanged.ModeCombo.SelectedIndex = 1; sparseChanged._triggerMode = true;
                sparseChanged.OpenReferenceAndWait(changedBigPath);
                Check(sparseChanged._refSamples == null && sparseChanged.ScopeChart.ReferenceX == null
                    && sparseChanged.ConfigHint.Text.Contains("header changed"),
                    "CAP-D37: a replaced sparse reference refuses the changed observed header");
                independent.Clear();
                Check(independent._refSamples == null && independent._refSeams == null,
                    "CAP-D36: clearing the scope also retires reference seam ownership");
                string seamOnlyPath = Path.Combine(dir, "reference-only-seam.enfcap");
                CaptureFile.Save(seamOnlyPath, Capture(new[] { -1.0, -1, 1, 1 }, 2, false));
                var seamOnly = new FakeScope(); seamOnly.ModeCombo.SelectedIndex = 1; seamOnly._triggerMode = true;
                seamOnly.OpenReferenceAndWait(seamOnlyPath);
                Check(seamOnly.ScopeChart.ReferenceLine != null && Near(seamOnly.ScopeChart.ReferenceT0, 0),
                    "CAP-D36: a reference with only a seam transition is not trigger-aligned");
                string delayedPath = Path.Combine(dir, "reference-delayed.enfcap");
                CaptureFile.Save(delayedPath, Capture(new[] { -1.0, -1, 1, 1 }, -1, false));
                var delayed = new FakeScope(); delayed.ModeCombo.SelectedIndex = 1; delayed._triggerMode = true;
                delayed.TriggerFactory = delegate { return new EdgeStreamTrigger(0, TriggerEdge.Rising, TriggerCoupling.HfReject, .05, 2, 10); };
                delayed.OpenReferenceAndWait(delayedPath);
                Check(delayed.ScopeChart.ReferenceLine != null && delayed.ScopeChart.ReferenceLine.Length == 4
                    && Near(delayed.ScopeChart.ReferenceLine[1], -1) && Near(delayed.ScopeChart.ReferenceT0, -.2),
                    "CAP-D36: full reference uses the delayed trigger's reported crossing, not confirmation");
                string truncatedPath = Path.Combine(dir, "reference-truncated.enfcap");
                CaptureFile.Save(truncatedPath, Capture(new[] { -1.0, -1, 1, 1 }, 2, true));
                var bad = new FakeScope(); bad.ModeCombo.SelectedIndex = 1; bad._triggerMode = true;
                bad.OpenReferenceAndWait(truncatedPath);
                Check(bad._refSamples == null && bad._refSeams == null && bad.ConfigHint.Text.Contains("truncated"),
                    "CAP-D36: truncated reference ledger is refused with its actual reason");
                scope.OpenReferenceAndWait(seamPath); // the button removes the old reference
                Check(scope._refSamples == null && scope._refSeams == null,
                    "CAP-D36: removing a reference clears its owned seam snapshot");
                scope.OpenReferenceAndWait(delayedPath);
                Check(scope.ScopeChart.ReferenceLine != null && Near(scope.ScopeChart.ReferenceT0, -.2)
                    && scope._refSeams != null && scope._refSeams.Length == 0,
                    "CAP-D36: a new reference cannot inherit the previous file's seams");
                string nonFinitePath = Path.Combine(dir, "reference-nan.enfcap");
                CaptureFile.Save(nonFinitePath, Capture(new[] { -1.0, double.NaN, 1, 1 }, -1, false));
                var nonFiniteRef = new FakeScope(); nonFiniteRef.ModeCombo.SelectedIndex = 1; nonFiniteRef._triggerMode = true;
                nonFiniteRef.OpenReferenceAndWait(nonFinitePath);
                Check(nonFiniteRef.ScopeChart.ReferenceLine == null
                    && nonFiniteRef.ConfigHint.Text.Contains("non-finite"),
                    "CAP-D36: an observed non-finite reference refuses alignment and clears its line");
                nonFiniteRef.ScopeChart.ReferenceLine = new[] { 123.0 }; nonFiniteRef.RefreshReference();
                Check(nonFiniteRef.ScopeChart.ReferenceLine == null,
                    "CAP-D36: a refused redraw removes an earlier reference line");
                nonFiniteRef.Open(seamPath); // this capture's gap banner replaces the usual file banner
                Check(nonFiniteRef.ConfigHint.Text.Contains("Reference trigger scan refused")
                    && nonFiniteRef.ConfigHint.Text.Contains("non-finite"),
                    "CAP-D36: a full capture open keeps the reference refusal visible");
                nonFiniteRef.Display();
                Check(nonFiniteRef.ConfigHint.Text.Contains("Reference trigger scan refused")
                    && nonFiniteRef.ConfigHint.Text.Contains("non-finite"),
                    "CAP-D36: the full capture display keeps the reference refusal visible");
                nonFiniteRef.Go(0);
                Check(nonFiniteRef.ConfigHint.Text.Contains("Reference trigger scan refused")
                    && nonFiniteRef.ConfigHint.Text.Contains("non-finite"),
                    "CAP-D36: Go keeps the reference refusal visible");
                string cleanBigPath = Path.Combine(dir, "reference-warning-clean-big.enfcap");
                MakeHeaderOnlyBig(cleanBigPath, false); nonFiniteRef.Open(cleanBigPath);
                Check(nonFiniteRef.ConfigHint.Text.Contains("Reference trigger scan refused")
                    && nonFiniteRef.ConfigHint.Text.Contains("non-finite")
                    && nonFiniteRef.ConfigHint.Text.Contains("checksum not verified")
                    && nonFiniteRef._lastTriggerStatus != "FILE trigger scan refused",
                    "CAP-D36: a deep open preserves a reference refusal even without a main-file refusal");
                nonFiniteRef.Retire();
                string bigPath = Path.Combine(dir, "reference-warning-big.enfcap");
                MakeHeaderOnlyBig(bigPath); nonFiniteRef.Open(bigPath);
                Check(nonFiniteRef.ConfigHint.Text.Contains("Reference trigger scan refused")
                    && nonFiniteRef.ConfigHint.Text.Contains("non-finite")
                    && nonFiniteRef.ConfigHint.Text.Contains("checksum not verified")
                    && nonFiniteRef.ConfigHint.Text.Contains("truncated")
                    && nonFiniteRef.ConfigHint.Text.IndexOf("Reference trigger scan refused", StringComparison.Ordinal)
                        == nonFiniteRef.ConfigHint.Text.LastIndexOf("Reference trigger scan refused", StringComparison.Ordinal),
                    "CAP-D36: a deep open preserves all warnings without duplicating the reference refusal");
                nonFiniteRef.OpenReferenceAndWait(nonFinitePath);
                Check(nonFiniteRef._refTriggerNote == null && nonFiniteRef._refSeams == null
                    && nonFiniteRef.ConfigHint.Text.Contains("Reference removed"),
                    "CAP-D36: removing a failed reference also clears its warning");
                nonFiniteRef.Retire();
                string flatForRef = Path.Combine(dir, "reference-lazy-no-hit.enfcap");
                CaptureFile.Save(flatForRef, Capture(new[] { -1.0, -1, -1, -1 }, -1, false));
                var lazyWithRef = Lazy(flatForRef, 4, -1, false); lazyWithRef._triggerMode = true;
                lazyWithRef.OpenReferenceAndWait(nonFinitePath); lazyWithRef.StartScan(4);
                Action noHit = Await(lazyWithRef, "CAP-D36 no-hit with reference");
                if (noHit != null) noHit();
                Check(noHit != null && lazyWithRef._lazyScanHit == -1
                    && lazyWithRef.ConfigHint.Text.Contains("Reference trigger scan refused")
                    && lazyWithRef.ConfigHint.Text.Contains("non-finite"),
                    "CAP-D36: lazy no-hit completion preserves the reference refusal");
                lazyWithRef.Retire();
                var unavailableRef = new FakeScope(); unavailableRef.ModeCombo.SelectedIndex = 1; unavailableRef._triggerMode = true;
                unavailableRef.TriggerFactory = delegate { return null; }; unavailableRef.OpenReferenceAndWait(delayedPath);
                Check(unavailableRef.ScopeChart.ReferenceLine == null
                    && unavailableRef.ConfigHint.Text.Contains("could not be built"),
                    "CAP-D36: an unavailable reference trigger is visible as a refusal");
            });
            Group("search and Go", delegate
            {
                var scope = Full(new[] { -1.0, -1, 1, 1, -1, 1 }, 2, false);
                scope.ModeCombo.SelectedIndex = 0; scope.Display(); scope.Search();
                Check(scope.ScopeChart.Markers.Length == 1 && Near(scope.ScopeChart.Markers[0], 0.5),
                    "CAP-D34: search marks only the real edge after the file seam");
                Check(scope.SearchStatusText.Text.Contains("declared seams") && scope.SearchStatusText.Text.Contains("missing time not reconstructed"),
                    "CAP-D34: search names declared resets and does not invent missing time");
                scope.ScopeChart.MaskMarkers = new[] { 7.0 }; scope.ScopeChart.RegionPresent = true;
                scope.ScopeChart.GuidePresent = true; scope.ScopeChart.CursorPresent = true;
                scope.Go(2);
                Check(scope.ScopeChart.Markers.Length == 0 && scope.SearchStatusText.Text.Contains("window changed")
                    && scope.ScopeChart.MaskMarkers.Length == 1 && scope.ScopeChart.RegionPresent
                    && scope.ScopeChart.GuidePresent && scope.ScopeChart.CursorPresent,
                    "R442: a new file window retires only search marks and names the reason");
                scope.Search();
                Check(scope._deepWindowFileStart == 2 && scope.ScopeChart.Markers.Length == 1 && Near(scope.ScopeChart.Markers[0], 0.3),
                    "CAP-D34: Go preserves the full-file start; a seam on the window edge does not block a local edge");
                Check(scope.ScopeChart.MaskMarkers.Length == 1 && scope.ScopeChart.RegionPresent,
                    "successful search replaces its own points without clearing mask failures or regions");
                var interior = Full(new[] { 1.0, 1, -1, -1, 1, 1, -1, 1 }, 4, false);
                interior.ModeCombo.SelectedIndex = 0; interior.Display(); interior.Go(2); interior.Search();
                Check(interior._deepWindowFileStart == 2 && interior.ScopeChart.Markers.Length == 0,
                    "CAP-D34: a seam strictly inside a full-file Go window cannot become a local edge");
                var flat = Full(new[] { -1.0, -1, -1, -1 }, -1, false);
                flat.ModeCombo.SelectedIndex = 0; flat.Display(); flat.Search();
                Check(!interior.SearchStatusText.Text.Contains("synthetic empty diagnostic")
                    && flat.SearchStatusText.Text.Contains("synthetic empty diagnostic"),
                    "CAP-D34: zero-fire diagnostic runs only when there are no declared seams");
                var nonFinite = Full(new[] { -1.0, double.NaN, 1, -1, 1 }, -1, false);
                nonFinite.ModeCombo.SelectedIndex = 0; nonFinite.Display(); nonFinite.ScopeChart.Markers = new[] { 123.0 };
                nonFinite.ScopeChart.MaskMarkers = new[] { 456.0 }; nonFinite.ScopeChart.RegionPresent = true;
                nonFinite.ScopeChart.GuidePresent = true; nonFinite.ScopeChart.CursorPresent = true; nonFinite.Search();
                Check(nonFinite.ScopeChart.Markers.Length == 0 && nonFinite.ConfigHint.Text.Contains("non-finite"),
                    "CAP-D34: a non-finite sample refuses the search and clears stale marks");
                Check(nonFinite.ScopeChart.MaskMarkers.Length == 1 && nonFinite.ScopeChart.RegionPresent
                    && nonFinite.ScopeChart.GuidePresent && nonFinite.ScopeChart.CursorPresent,
                    "search refusal preserves unrelated mask, region, guide and cursor markers");
                var bad = Full(new[] { -1.0, -1, 1, 1 }, 2, true);
                bad.ModeCombo.SelectedIndex = 0; bad.Display(); bad.ScopeChart.Markers = new[] { 123.0 }; bad.Search();
                Check(bad.ScopeChart.Markers.Length == 0 && bad.ConfigHint.Text.Contains("Search refused")
                    && bad.ConfigHint.Text.Contains("truncated"), "CAP-D34: refusing an incomplete ledger clears stale marks");
                var invalidRule = Full(new[] { -1.0, 1, -1, 1 }, -1, false);
                invalidRule.ModeCombo.SelectedIndex = 0; invalidRule.Display();
                invalidRule.ScopeChart.Markers = new[] { 123.0 }; invalidRule.TriggerFactory = delegate { return null; }; invalidRule.Search();
                Check(invalidRule.ScopeChart.Markers.Length == 0 && invalidRule.ConfigHint.Text.Contains("Search refused"),
                    "CAP-D34: an unbuildable trigger clears prior search marks");
                var live = new FakeScope { _running = true, _triggerMode = true, _activeSampleRate = 10, _deepWindowFullRate = true };
                live._deepWindow[0] = new[] { -1.0, -1, 1, 1, -1, 1 }; live.Search();
                Check(live.ScopeChart.Markers.Length == 2 && Near(live.ScopeChart.Markers[0], .2)
                    && Near(live.ScopeChart.Markers[1], .5), "CAP-D34: the existing live trigger search is unchanged");
                Check(live.SearchStatusText.Text.Contains("marks clear on the next window"),
                    "R442: live search states the lifetime of its marks");
                live.ScopeChart.MaskMarkers = new[] { 8.0 }; live.ScopeChart.CursorPresent = true;
                live.SimulateNewWindow();
                Check(live.ScopeChart.Markers.Length == 0 && live.ScopeChart.MaskMarkers.Length == 1
                    && live.ScopeChart.CursorPresent && live.SearchStatusText.Text.Contains("window changed"),
                    "R442: a new triggered window clears only the old search owner");
                live.Search(); live.SearchClear(); live.SearchStatusText.Text = "manual clear"; live.SimulateNewWindow();
                Check(live.SearchStatusText.Text == "manual clear" && live.ScopeChart.MaskMarkers.Length == 1,
                    "R442: a manual clear makes later invalidation a no-op");
                var zone = Full(new[] { -1.0, 1, 1, 1, 1, 1 }, 3, false);
                zone.ModeCombo.SelectedIndex = 0; zone.Display(); SetZone(zone, false, .2, .4); zone.Search();
                Check(zone.ScopeChart.Markers.Length == 0 && zone.SearchStatusText.Text.Contains("incomplete"),
                    "CAP-D34: MustEnter is not certified from values beyond a gap");
                SetZone(zone, true, .2, .4);
                zone.ZoneMinBox.Text = "2"; zone.ZoneMaxBox.Text = "3";
                zone.Search();
                Check(zone.ScopeChart.Markers.Length == 0 && zone.SearchStatusText.Text.Contains("incomplete"),
                    "CAP-D34: MustNotEnter is also indeterminate across a gap");
                var invalidZone = Full(new[] { -1.0, 1, 1, 1, 1, 1 }, 3, false);
                invalidZone.ModeCombo.SelectedIndex = 0; invalidZone.Display(); SetZone(invalidZone, false, .2, .4);
                invalidZone.ZoneMinBox.Text = "3"; invalidZone.ZoneMaxBox.Text = "2";
                invalidZone.ScopeChart.Markers = new[] { 123.0 }; invalidZone.Search();
                Check(invalidZone.ScopeChart.Markers.Length == 0 && invalidZone.ConfigHint.Text.Contains("Zone:"),
                    "CAP-D34: invalid voltage bounds are refused even when a zone crosses a seam");
                var emptyZone = Full(new[] { 1.0, 1, 1, 1 }, -1, false);
                emptyZone.ModeCombo.SelectedIndex = 0; emptyZone.Display(); SetZone(emptyZone, false, 0, .1);
                emptyZone.ZoneStartBox.Text = "NaN"; emptyZone.ScopeChart.Markers = new[] { 123.0 }; emptyZone.Search();
                Check(emptyZone.ScopeChart.Markers.Length == 0 && emptyZone.ConfigHint.Text.Contains("Zone:"),
                    "CAP-D34: non-finite zone times are refused even without a trigger hit");
                var overflowZone = Full(new[] { -1.0, 1, 1, 1 }, -1, false);
                overflowZone.ModeCombo.SelectedIndex = 0; overflowZone.Display();
                SetZone(overflowZone, true, -1e308, 1e308);
                overflowZone.ScopeChart.Markers = new[] { 123.0 }; overflowZone.Search();
                Check(overflowZone.ScopeChart.Markers.Length == 0 && overflowZone.ConfigHint.Text.Contains("sample offsets"),
                    "CAP-D34: overflowing sample offsets refuse MustNotEnter instead of a false mark");
                var emptyOverflow = Full(new[] { 1.0, 1, 1, 1 }, -1, false);
                emptyOverflow.ModeCombo.SelectedIndex = 0; emptyOverflow.Display();
                SetZone(emptyOverflow, true, -1e308, 1e308);
                emptyOverflow.ScopeChart.Markers = new[] { 123.0 }; emptyOverflow.Search();
                Check(emptyOverflow.ScopeChart.Markers.Length == 0 && emptyOverflow.ConfigHint.Text.Contains("sample offsets"),
                    "CAP-D34: overflowing sample offsets are refused even without a hit");
                var within = Full(new[] { -1.0, 1, 1, 1, -1, 1, 1, 1 }, 4, false);
                within.ModeCombo.SelectedIndex = 0; within.Display(); SetZone(within, false, 0, .1); within.Search();
                Check(within.ScopeChart.Markers.Length == 2 && Near(within.ScopeChart.Markers[0], .1)
                    && Near(within.ScopeChart.Markers[1], .5), "CAP-D34: zones wholly on each side retain valid marks");
            });
            Group("open status", delegate
            {
                string path = Path.Combine(dir, "truncated-full.enfcap");
                CaptureFile.Save(path, Capture(new[] { -1.0, -1, 1, 1 }, 2, true));
                var scope = new FakeScope(); scope.ModeCombo.SelectedIndex = 1; scope.Open(path);
                Check(scope._lastTriggerStatus == "FILE trigger scan refused" && scope.ConfigHint.Text.Contains("trigger scan refused")
                    && scope.ConfigHint.Text.Contains("truncated"), "CAP-D33: opening a file preserves the trigger-refusal reason after the open banner");
                string big = Path.Combine(dir, "truncated-big.enfcap");
                MakeHeaderOnlyBig(big);
                var deep = new FakeScope(); deep.ModeCombo.SelectedIndex = 1; deep.Open(big);
                Check(deep._loadedCapture != null && deep._loadedCapture.Samples == null && deep._loadedBigCount == 4000001
                    && deep._lazyScanHit == -4 && deep.ConfigHint.Text.Contains("trigger scan refused")
                    && deep.ConfigHint.Text.Contains("truncated") && deep.ConfigHint.Text.Contains("checksum not verified"),
                    "CAP-D32: a large header-only open preserves refusal and unverified-payload warnings");
                deep.Retire();
            });
            Group("lazy seam and preflight", delegate
            {
                string path = Path.Combine(dir, "lazy.enfcap");
                CaptureFile.Save(path, Capture(new[] { -1.0, -1, 1, 1, -1, 1 }, 2, false));
                var scope = Lazy(path, 6, 2, false); scope.StartScan(6);
                Action callback = Await(scope, "CAP-D32 seam scan");
                if (callback != null) callback();
                Check(callback != null && scope._lazyScanHit == 5 && scope._deepWindowFileStart == 3
                    && scope._lastTriggerStatus == "FILE (deep) TRIGGER-ALIGNED", "CAP-D32: lazy scan aligns to the real edge, not the seam");
                scope.Retire();
                var bad = Lazy(path, 6, 2, true); bad.Display();
                Check(bad._lazyScanHit == -4 && bad._lazyScanCts == null && bad._lazyScanRunPath == null
                    && bad._lastTriggerStatus == "FILE trigger scan refused" && bad.ConfigHint.Text.Contains("truncated"),
                    "CAP-D32: incomplete ledger is refused before the lazy worker and named on the preview");
                int builds = bad.TriggerBuilds; bad.Display();
                Check(bad.TriggerBuilds == builds && bad.ConfigHint.Text.Contains("truncated"),
                    "CAP-D32: the refusal is cached for the same owner and trigger settings");
                bad.Retire();
            });
            Group("lazy failures and ownership", delegate
            {
                string missing = Path.Combine(dir, "missing.enfcap");
                var failedScan = Lazy(missing, 6, -1, false); failedScan.StartScan(6);
                Action done = Await(failedScan, "CAP-D35 read failure", 1500);
                if (done != null) done();
                Check(done != null && failedScan._lazyScanRunPath == null && failedScan._lazyScanCts == null
                    && failedScan._lazyScanHit == -4 && failedScan.ConfigHint.Text.Contains("trigger scan refused"),
                    "CAP-D35: a read exception retires the worker, records its failure and does not say no trigger");
                failedScan.Retire();
                string flatPath = Path.Combine(dir, "short-claim.enfcap");
                CaptureFile.Save(flatPath, Capture(new[] { -1.0, -1, -1, -1 }, -1, false));
                var shortScan = Lazy(flatPath, 6, -1, false); shortScan.StartScan(6);
                Action shortDone = Await(shortScan, "CAP-D35 incomplete chunk");
                if (shortDone != null) shortDone();
                Check(shortDone != null && shortScan._lazyScanHit == -3 && shortScan._lazyScanCts == null
                    && shortScan.ConfigHint.Text.Contains("scan incomplete") && !shortScan.ConfigHint.Text.Contains("no trigger found"),
                    "CAP-D35: incomplete readable range is not labelled a complete no-trigger scan");
                shortScan.Retire();
                string safePath = Path.Combine(dir, "stale.enfcap");
                CaptureFile.Save(safePath, Capture(new[] { -1.0, -1, 1, 1 }, -1, false));
                var stale = Lazy(safePath, 4, -1, false); stale.StartScan(4);
                Action old = Await(stale, "CAP-D32 stale delivery");
                stale.Retire(); stale.ConfigHint.Text = "new owner";
                if (old != null) old();
                Check(old != null && stale.ConfigHint.Text == "new owner" && stale._lazyScanPath == null,
                    "CAP-D32: a retired worker cannot take over the new owner");
                string progressPath = Path.Combine(dir, "progress.enfcap");
                int boundary = (int)LazyTriggerScan.ChunkSamples;
                var longValues = new double[boundary + 4];
                for (int i = 0; i < longValues.Length; i++) longValues[i] = -1;
                longValues[boundary + 2] = longValues[boundary + 3] = 1;
                CaptureFile.Save(progressPath, Capture(longValues, -1, false));
                var progressScope = Lazy(progressPath, longValues.Length, -1, false);
                progressScope.TriggerFactory = delegate { return new SlowEdge(); }; progressScope._triggerMode = true;
                progressScope.OpenReferenceAndWait(Path.Combine(dir, "reference-nan.enfcap"));
                progressScope.StartScan(longValues.Length);
                Action progress = Await(progressScope, "CAP-D35 progress");
                Action completion = Await(progressScope, "CAP-D35 completion");
                if (progress != null) progress();
                Check(progress != null && progressScope.ConfigHint.Text.Contains("scanning for trigger")
                    && progressScope.ConfigHint.Text.Contains("Reference trigger scan refused")
                    && progressScope.ConfigHint.Text.Contains("non-finite"),
                    "CAP-D36: lazy scan progress preserves the reference refusal");
                if (completion != null) completion();
                string afterCompletion = progressScope.ConfigHint.Text;
                if (progress != null) progress();
                Check(progress != null && completion != null && afterCompletion.Contains("trigger-aligned window")
                    && progressScope.ConfigHint.Text == afterCompletion,
                    "CAP-D35: late progress cannot overwrite a completed result");
                progressScope.Retire();
            });
            Group("snapshot scan ownership", delegate
            {
                string changedPath = Path.Combine(dir, "scan-owner-changed.enfcap");
                CaptureFile.Save(changedPath, Capture(new[] { -1.0, -1, 1, 1 }, -1, false));
                var scan = Lazy(changedPath, 4, -1, false);
                var replacement = Capture(new[] { -1.0, -1, 1, 1 }, -1, false);
                replacement.SampleRateHz = 20;
                CaptureFile.Save(changedPath, replacement);
                scan.StartScan(4);
                Action done = Await(scan, "CAP-D53 changed-header scan");
                if (done != null) done();
                Check(done != null && scan._lazyScanHit == -4 && scan._deepWindow[0] == null
                    && scan.ConfigHint.Text.Contains("header changed"),
                    "CAP-D53: a changed scan header is refused before feeding trigger samples");
                scan.Retire();
                var reopened = Lazy(changedPath, 4, -1, false);
                reopened._loadedCapture.SampleRateHz = 20;
                reopened.StartScan(4); Action fresh = Await(reopened, "CAP-D53 reopened scan");
                if (fresh != null) fresh();
                Check(fresh != null && reopened._lazyScanHit == 2 && reopened._deepWindow[0] != null,
                    "CAP-D53: a newly opened scan owner can process the current file");
                reopened.Retire();
            });
            failed = _failed;
            Console.WriteLine("Source-extracted fake Scope: " + _passed + " passed / " + _failed + " failed.");
            return _passed;
        }
    }
}
