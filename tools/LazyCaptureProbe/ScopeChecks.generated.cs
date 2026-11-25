// GENERATED: run generate_scope_checks.py --write; synthetic, NOT WPF.
// Synthetic stand-ins, NOT WPF. The marked methods are copied from
// OscilloscopeWindow by generate_scope_checks.py; all UI/dispatcher types here
// are test doubles. A single-threaded queued dispatcher controls delivery.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Streams;

namespace LazyCaptureProbe
{
    public sealed class RoutedEventArgs : EventArgs { }
    public enum Visibility { Visible, Collapsed }
    public sealed class FakeText { public string Text = ""; public Visibility Visibility; }
    public sealed class FakeButton { public object Content; public bool IsEnabled = true; }
    public sealed class FakePanel { public Visibility Visibility; }
    public sealed class FakeCheck { public bool? IsChecked; }
    public sealed class FakeSlider { public double Value; }
    public sealed class FakeProfile { public int ScopeMaxPointsPerRender = 2; }
    public sealed class FakeCombo { public int SelectedIndex; }
    public sealed class FakeList { public object ItemsSource; }
    public sealed class FakeRing
    {
        private double[] _values = new double[0];
        public int Count { get { return _values.Length; } }
        public double[] ToArray() { return (double[])_values.Clone(); }
        public Action<int> OnSet;
        public void Set(params double[] values) { _values = values; if (OnSet != null) OnSet(values.Length); }
        public int CopyTail(double[] dest)
        {
            int n = Math.Min(dest.Length, _values.Length);
            Array.Copy(_values, _values.Length - n, dest, 0, n);
            return n;
        }
        public int CopyTail(double[] dest, int skipTail, int count)
        { Array.Copy(_values, _values.Length - skipTail - count, dest, 0, count); return count; }
    }
    public sealed class FakeChart
    {
        public int Draws, Clears, LineDraws, GapAwareDraws, SparseDraws, SparseBudgetCap, Clear0Count, Clear4Count, LastGapLine = -1, LastSparseLine = -1;
        public bool RejectSparse;
        public double[] LastX, LastY, LastLine, LastGapX, LastGapY;
        public int[] LastGapSeams;
        public double LastLineT0, LastLineFs, XStart, XEnd;
        private double _cursorA, _cursorB, _cursorC, _cursorD;
        public bool TryGetVisibleXRange(out double min, out double max)
        { min = XStart; max = XEnd; return max > min; }
        public void SetCursors(bool vertical, bool horizontal, double a, double b, double c, double d)
        { _cursorA = a; _cursorB = b; _cursorC = c; _cursorD = d; }
        public void GetCursorPositions(out double a, out double b, out double c, out double d)
        { a = _cursorA; b = _cursorB; c = _cursorC; d = _cursorD; }
        public void SetFakeCursors(double a, double b) { _cursorA = a; _cursorB = b; }
        public void ClearAll() { Clears++; LastX = LastY = LastLine = LastGapX = LastGapY = null; LastGapLine = -1; }
        public void ClearLine(int line)
        {
            if (line == 0) { LastLine = null; LastGapLine = -1; Clear0Count++; }
            else if (line == 4) Clear4Count++; // reference clear must not erase CH1
        }
        public void SetXRange(double start, double end) { XStart = start; XEnd = end; }
        public void SetLineVisible(int line, bool visible) { }
        public void ClearPointMarkers(string owner) { }
        public void SetParametricData(int line, double[] x, double[] y) { Draws++; LastX = x; LastY = y; }
        public int CaptureSparseBucketBudget(int requested)
        {
            if (requested < 1) throw new ArgumentOutOfRangeException("requested");
            int n = Math.Min(requested, CaptureTraceProjection.MaxBuckets);
            return SparseBudgetCap > 0 ? Math.Min(n, SparseBudgetCap / 2) : n;
        }
        public void SetCaptureSparseData(int line, double[] x, double[] y)
        {
            if (RejectSparse) throw new ArgumentException("fake sparse chart refusal");
            if (x == null || y == null || x.Length != y.Length || (SparseBudgetCap > 0 && x.Length > SparseBudgetCap))
                throw new ArgumentException("bad fake sparse points");
            double previous = double.NegativeInfinity;
            foreach (double v in x) { if (double.IsNaN(v) || double.IsInfinity(v) || v < previous) throw new ArgumentException("bad fake X"); previous = v; }
            Draws++; SparseDraws++; LastSparseLine = line; LastX = x; LastY = y;
        }
        public void SetLineData(int line, double[] samples, double rate, double t0, int budget)
        { LineDraws++; LastLine = samples; LastLineFs = rate; LastLineT0 = t0; }
        public int SetCaptureTraceData(int line, double[] samples, double rate, double t0, int budget, int[] seams)
        {
            int buckets = Math.Max(1, Math.Min(budget, CaptureTraceProjection.MaxBuckets));
            if (SparseBudgetCap > 0) buckets = Math.Min(buckets, SparseBudgetCap / CaptureTraceProjection.PointsPerBucket);
            var points = CaptureTraceProjection.Create(samples, seams, rate, t0, buckets);
            GapAwareDraws++; LastGapLine = line; LastGapX = points.X; LastGapY = points.Y;
            LastGapSeams = seams; LastLine = samples; LastLineFs = rate; LastLineT0 = t0;
            return points.HiddenBuckets;
        }
    }
    public sealed class FakeMeasurement
    {
        public int Count;
        public void Reset() { Count = 0; }
        public void Add(double[] data) { Count += data.Length; }
    }
    public sealed class FakeDispatcher
    {
        private readonly Queue<Action> _queue = new Queue<Action>();
        private readonly AutoResetEvent _ready = new AutoResetEvent(false);
        public void BeginInvoke(Action action) { lock (_queue) _queue.Enqueue(action); _ready.Set(); }
        public bool TryTake(out Action action)
        {
            for (;;)
            {
                lock (_queue)
                {
                    if (_queue.Count > 0) { action = _queue.Dequeue(); return true; }
                }
                if (!_ready.WaitOne(10000)) { action = null; return false; }
            }
        }
        public Action Take()
        {
            Action action;
            if (!TryTake(out action)) throw new TimeoutException("Synthetic dispatcher did not receive a callback.");
            return action;
        }
    }
}

namespace Microsoft.Win32
{
    public sealed class OpenFileDialog
    {
        public static string NextFile;
        public static bool Accept = true;
        public string Filter;
        public string FileName;
        public bool? ShowDialog(object owner) { FileName = NextFile; return Accept; }
    }
}

namespace LazyCaptureProbe
{
    internal sealed class FakeScope
    {
        internal string _maskOverlaySignature = "";
        private const long BigFileLazySamples = 4000000;
        private const long MaxWindowSamples = 2000000;
        internal readonly FakeDispatcher Dispatcher = new FakeDispatcher();
        internal readonly FakeProfile _profile = new FakeProfile();
        internal readonly FakeText ConfigHint = new FakeText(), CaptureTraceHint = new FakeText(), SearchStatusText = new FakeText();
        private bool _searchHasDisplayedResult;
        internal readonly FakeButton RefButton = new FakeButton(), ZoomButton = new FakeButton();
        internal readonly FakePanel ZoomPanel = new FakePanel();
        internal readonly FakeText DisplayHint = new FakeText();
        internal double[] _refSamples; internal long[] _refIndices; internal int[] _refSeams; internal string _refTriggerNote;
        internal bool _refSparseProtected; internal int _refSparseHiddenBuckets, _refSparseEdgeBreakBuckets;
        internal string _fileTraceNote, _zoomTraceNote, _mathTraceNote, _refDisplayNote;
        internal double _refFs; internal string _refName; internal int _refReadGeneration, TriggerBuilds;
        internal bool _refReadPending;
        internal CancellationTokenSource _refReadCts;
        internal readonly object _refReadCtsGate = new object();
        internal Action BeforeReferenceRead, BeforeReferenceDispose, BeforeReferenceCancelLock;
        internal Action<string> AfterNextReferenceHeader;
        private CaptureFile.CaptureHeaderInfo ReadHeaderForReferenceTest(string path)
        {
            CaptureFile.CaptureHeaderInfo header = CaptureFile.ReadHeader(path);
            Action<string> after = AfterNextReferenceHeader; AfterNextReferenceHeader = null;
            if (after != null) after(path);
            return header;
        }
        private void ResetDisplayBuffers() { }
        internal double FakeVdiv = 1, FakePosition = 0;
        private double VdivOf(int ch) { return FakeVdiv; }
        private double PositionOf(int ch) { return FakePosition; }
        internal readonly FakeText GoSampleBox = new FakeText();
        internal readonly FakeText DeepMeasureSummary = new FakeText();
        internal readonly FakeList DeepMeasureList = new FakeList();
        internal readonly FakeCombo DeepChannelCombo = new FakeCombo();
        internal readonly FakeRing[] _deepBuffer = { new FakeRing(), new FakeRing() };
        private readonly object _deepContinuityGate = new object();
        internal long[] _deepFedTotalR65 = new long[2], _deepDroppedSeamR65 = { -1, -1 };
        internal Queue<long>[] _deepSeamsR65 = { new Queue<long>(), new Queue<long>() };
        internal bool _quickPhaseVerifiedWirePair;
        internal double _frozenRecordRateHz;
        public FakeScope()
        {
            for (int ch = 0; ch < _deepBuffer.Length; ch++)
            {
                int index = ch;
                _deepBuffer[ch].OnSet = delegate(int n) { _deepFedTotalR65[index] = n; };
            }
        }
        internal DeepMeasureResult LastDeepResult;
        internal string LastDeepSource;
        internal int LastDeepSamples, LastDeepChannel;
        internal readonly FakeCombo ModeCombo = new FakeCombo();
        internal readonly FakeChart ScopeChart = new FakeChart();
        internal readonly FakeChart ScopeZoomChart = new FakeChart();
        internal readonly FakeCheck[] _enable = { new FakeCheck(), new FakeCheck() };
        // Product's real FirstEnabledChannel reads acquisition sources, not
        // these display checkboxes. File tests begin with no acquisition.
        internal readonly object[] _sources = new object[2];
        internal readonly bool[] _chanVisible = new bool[2];
        internal int DisplayMode;
        internal readonly FakeSlider[] _vdiv = { new FakeSlider(), new FakeSlider() };
        internal readonly FakeSlider[] _position = { new FakeSlider(), new FakeSlider() };
        internal readonly FakeCheck CursorsVerticalCheck = new FakeCheck(), CursorsHorizontalCheck = new FakeCheck();
        internal readonly FakeText CursorReadoutText = new FakeText();
        internal static readonly double[] VdivValues = { 1, 10, 100, 1000 };
        internal double[] _statsTail = new double[4096], _zoomScratch;
        internal bool _zoomOn, _cursorOffsetsValid, _verticalWasOn, _slidingCursors, _cursorUserPlaced;
        internal CapturePyramidSlot _fileZoomPyramid = new CapturePyramidSlot();
        internal bool _fileZoomPyramidClosed;
        internal Action BeforePyramidAttempt, BeforePyramidPublish; // deterministic test-only boundaries
        internal readonly FakeCheck ZoomPyramidPreviewCheck = new FakeCheck();
        internal int _cursorLastUserMove;
        internal double _lastWindowSpanSeconds, _cursorOffsetA, _cursorOffsetB;
        internal double _cursorTimeA, _cursorTimeB, _cursorVoltC, _cursorVoltD;
        internal readonly FakeMeasurement[] _measurements = { new FakeMeasurement(), new FakeMeasurement() };
        internal readonly double[][] _deepWindow = new double[2][];
        internal readonly int[] _frozenPre = new int[2], _frozenDrawnStart = new int[2];
        internal double[] _chanSkew = new double[2];
        internal double _displayGroupCenterSeconds;
        internal bool _maskHasTriggerOrigin;
        private double XPosSeconds(int ch) { return 0; }
        internal readonly double[][] _frozenRecord = new double[2][];
        internal bool _deepWindowFullRate, _triggerMode;
        internal double[] _deepWindowFileSamples; internal double _deepWindowFileRate;
        internal long _deepWindowFileStart = -1;
        internal double _activeSampleRate, _lastWindowT0;
        internal string _lastTriggerStatus;
        internal bool IsLoaded = true;
        internal bool _running, _lazyDisplayFailed, SimulateRemovalDuringOpen, SimulateScanOnDisplay;
        internal bool GoControlsVisible = true;
        internal Action<string> AfterNextOpenHeader;
        private CaptureFile.CaptureHeaderInfo ReadHeaderForTest(string path)
        {
            CaptureFile.CaptureHeaderInfo header = CaptureFile.ReadHeader(path);
            Action<string> after = AfterNextOpenHeader; AfterNextOpenHeader = null;
            if (after != null) after(path);
            return header;
        }
        internal int GraticuleCount;
        internal CaptureData _loadedCapture;
        internal string _loadedBigPath;
        internal long _loadedBigCount;
        internal CaptureFile.CaptureHeaderInfo _loadedBigHeader;
        internal string _loadedFileName;
        internal int _lazyScanGeneration;
        internal CancellationTokenSource _lazyScanCts;
        internal string _lazyScanRunPath, _lazyScanRunFingerprint, _lazyScanPath, _lazyScanFingerprint, _lazyScanFailure;
        internal long _lazyScanRunCount, _lazyScanCount, _lazyScanHit;
        internal int _deepEnvGeneration, _deepEnvRunMaxPoints, _deepEnvMaxPoints, _deepEnvStride, _deepEnvFailMaxPoints;
        internal int _deepEnvHiddenBuckets, _deepEnvEdgeBreakBuckets;
        internal CancellationTokenSource _deepEnvCts;
        internal readonly object _deepEnvCtsGate = new object();
        internal Action BeforeEnvelopeCancel, BeforeEnvelopeDispose;
        private void CancelEnvelopeTokenForTest(CancellationTokenSource cts)
        { if (BeforeEnvelopeCancel != null) BeforeEnvelopeCancel(); cts.Cancel(); }
        private void DisposeEnvelopeTokenForTest(CancellationTokenSource cts)
        { if (BeforeEnvelopeDispose != null) BeforeEnvelopeDispose(); cts.Dispose(); }
        internal string _deepEnvRunPath, _deepEnvPath, _deepEnvFailPath, _deepEnvFailMessage;
        internal double[] _deepEnvValues;
        internal long[] _deepEnvIndices;
        internal int _deepGeneration;
        internal int RedrawCount;
        internal long FakeWindowSamples = 4;
        internal double[] MathInput;
        private bool IsLazyFileCapture { get { return _loadedBigPath != null && _loadedCapture != null && _loadedCapture.Samples == null; } }
        private void Stop(string reason) { _running = false; }
        private void ShowGoControls(bool visible) { GoControlsVisible = visible; }
        private void DisplayLazyCapture()
        {
            RedrawCount++;
            if (SimulateRemovalDuringOpen) File.Delete(_loadedBigPath); // after ReadHeader, before preview
            ActualDisplayLazyCapture();
        }
        private IStreamTrigger BuildFileTrigger(double fs, ref string error)
        { TriggerBuilds++; return new EdgeStreamTrigger(0, TriggerEdge.Rising); }
        private int FirstEnabledChannel()
        {
            for (int ch = 0; ch < _sources.Length; ch++)
            {
                if (_sources[ch] != null) return ch;
            }
            return -1;
        }
        private void ApplyGraticule() { GraticuleCount++; }
        private void UpdateStatus() { }
        private void UpdateCursorReadout() { }
        private void DrawMath() { MathInput = _deepWindow[0]; }
        private long WindowSamples(double rate) { return FakeWindowSamples; }
        private static string FormatRate(double value) { return value.ToString(CultureInfo.InvariantCulture); }
        private static double[] Transform(int channel, double[] values) { return values; }
        private string FileTriggerFingerprint() { return "fake"; }
        private void StartLazyTriggerScan(string fingerprint, double rate, long count)
        {
            if (!SimulateScanOnDisplay) return;
            RetireLazyScan();
            _lazyScanRunPath = _loadedBigPath; _lazyScanRunCount = count;
            _lazyScanRunFingerprint = fingerprint; _lazyScanCts = new CancellationTokenSource();
        }
        private string LazyScanNote(bool cache, bool running) { return ""; }
        private string alignedStatus(bool running) { return "fake status"; }
        private double MeasurementRateHz() { return _activeSampleRate; }
        private void ShowDeepResult(DeepMeasureResult result, int channel, string source, int samples)
        {
            LastDeepResult = result; LastDeepChannel = channel; LastDeepSource = source; LastDeepSamples = samples;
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
        private void InvalidateSearchForNewWindow()
        {
            _searchGeneration++;   // R665: an in-flight scan of the OLD window never lands
            if (!_searchHasDisplayedResult) return;
            _searchHasDisplayedResult = false;
            _searchCriteria = null;
            if (ScopeChart != null) ScopeChart.ClearPointMarkers("scope.search");
            if (SearchStatusText != null) SearchStatusText.Text = "Search cleared: the shown window changed; mark again.";
        }
        private void SetFileMeasurementWindow(double[] view, long retainedStart)
        {
            // A file view is a new owner; do not inherit a previous live
            // trigger flag. This format does not prove a trigger origin.
            _maskHasTriggerOrigin = false;
            _rollingFrozenTraceNote = null;
            _displayGroupCenterSeconds = 0; // an .enfcap is not the last live decimation group
            RetireDeepMeasureForNewOwner();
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
            if (_deepWindowFullRate)
            {
                try
                {
                    ValidateFileMathWindow(_loadedCapture, view, _deepWindowFileSamples,
                        _deepWindowFileStart, _deepWindowFileRate, IsLazyFileCapture);
                    _measurements[0].Add(view);
                }
                catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is OverflowException)
                {
                    // Do not create periods across declared missing file data.
                    // The primary trace notice explains the withheld meter.
                }
            }
        }
        private void ValidateFileMathWindow(CaptureData owner, double[] window, double[] source,
            long start, double rate, bool lazy)
        {
            if (_running || !object.ReferenceEquals(owner, _loadedCapture)
                || !object.ReferenceEquals(window, _deepWindow[0]) || window == null
                || !_deepWindowFullRate || start < 0 || _deepWindowFileStart != start
                || !object.ReferenceEquals(source, _deepWindowFileSamples)
                || IsLazyFileCapture != lazy || owner.SampleRateHz != rate
                || _deepWindowFileRate != rate || _activeSampleRate != rate
                || (!lazy && !object.ReferenceEquals(source, owner.Samples)))
                throw new InvalidDataException("The file window changed; choose it again before Math.");
            long count = lazy ? _loadedBigCount : (source == null ? 0 : source.LongLength);
            int[] seams = CaptureGapBoundaries.ForWindow(owner, count, start, window.Length);
            if (seams.Length != 0)
                throw new InvalidDataException("The file window crosses a declared gap; choose a continuous window.");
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
                    + " coarse bucket(s) hidden; cursor readout unavailable for this line; X-Y/persistence are not seam-aware; Math and meter are withheld across declared gaps.";
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is OverflowException)
            {
                ScopeChart.ClearLine(0);
                _fileTraceNote = "Primary file trace unavailable: " + ex.Message
                    + " X-Y/persistence are not seam-aware; Math and meter are withheld across declared gaps.";
            }
            finally { UpdateTraceNotices(); }
        }
        private void UpdateTraceNotices()
        {
            if (CaptureTraceHint == null) return;
            string text = _fileTraceNote ?? "";
            if (_rollingFrozenTraceNote != null)
                text += (text.Length == 0 ? "" : "  ·  ") + _rollingFrozenTraceNote;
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
                _maskOverlaySignature = ""; // ClearAll also retires the mask geometry.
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
                IStreamTrigger fileTrigger = BuildMonoFileTrigger(fs, ref parseError);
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
            _maskOverlaySignature = ""; // ClearAll also retires the mask geometry.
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
        private void OnZoomToggle(object sender, RoutedEventArgs e)
        {
            _zoomOn = !_zoomOn;
            if (ZoomButton != null) ZoomButton.Content = _zoomOn ? "Zoom A–B ✓" : "Zoom A–B";
            if (ZoomPanel != null) ZoomPanel.Visibility = _zoomOn ? Visibility.Visible : Visibility.Collapsed;
            if (DisplayHint != null)
            {
                DisplayHint.Text = _zoomOn
                    ? "Zoom A-B: cursor span or centred source window; long traces may be decimated. File Zoom uses the current full-rate file window."
                    : "Zoom off.";
            }
            if (_zoomOn) DrawZoom();
            else
            {
                _fileZoomPyramid.Retire();
                if (ScopeZoomChart != null) ScopeZoomChart.ClearAll();
                // Zoom is hidden: its direct-view copy no longer needs to
                // keep a potentially 2M-sample array alive in this window.
                _zoomScratch = null;
                _zoomTraceNote = null;
                UpdateTraceNotices();
            }
        }
        private void DrawZoom()
        {
            if (DisplayMode != 0)
            {
                ScopeZoomChart.ClearAll();
                _zoomTraceNote = "Zoom A–B is available in Y-T mode only.";
                UpdateTraceNotices();
                return;
            }
            bool fileOwner = !_running && _loadedCapture != null;
            if (fileOwner)
            {
                // The file is CH1 regardless of which live sources were
                // previously acquired (or whether Run was ever pressed).
                // Its display checkbox, not _sources, owns visibility.
                int fileChannel = _enable != null && _enable.Length > 0 && _enable[0] != null
                    && _enable[0].IsChecked == true ? 0 : -1;
                DrawFileZoom(fileChannel);
                return;
            }
            int ch = FirstEnabledChannel();
            if (_zoomTraceNote != null)
            {
                _zoomTraceNote = null;
                UpdateTraceNotices();
            }
            if (ch < 0 || _activeSampleRate <= 0)
            {
                ScopeZoomChart.ClearAll();
                return;
            }
            // R261 (the «دیگه کار نمی‌کنن درسته» report on Zoom A–B): the
            // zoom used to read ONLY the rolling deep buffer — in TRIGGERED
            // mode (and on a stopped scope) the panel opened EMPTY, so the
            // button "stopped working". The zoom now follows DeepMeasure's
            // data law: the loaded file, the last triggered window, or the
            // rolling buffer.
            double fs = StaticWindowRateHz();
            double[] data = null;   // the flat source (file / triggered window)
            int count = 0;
            var ring = _deepBuffer != null ? _deepBuffer[ch] : null;
            bool fromRing = false;
            if (_triggerMode && _deepWindow[ch] != null && _deepWindow[ch].Length >= 2)
            {
                data = _deepWindow[ch];   // the current window (post front-end, R260)
                count = data.Length;
            }
            else if (!_triggerMode && ring != null && ring.Count >= 2)
            {
                fromRing = true;
                count = ring.Count;
                // R19/V2 S7-01: the deep ring holds the ACQUIRED (reshaped)
                // stream — HighRes halves it, Average/Envelope reshape it —
                // so its grid is MeasurementRateHz() (the acquired stream's
                // own clock), not the wire rate. The file branch above
                // carries the file's header; the triggered-window branch
                // keeps the wire rate (those windows ride the RAW grid —
                // the R282as law).
                fs = MeasurementRateHz();
            }
            else
            {
                ScopeZoomChart.ClearAll();
                _zoomTraceNote = "Zoom A–B: no current window for the selected channel.";
                UpdateTraceNotices();
                return;
            }
            int span = 0;
            int fromEnd = 0;
            bool zoomPicked = false;
            bool zoomCursorsOn = CursorsVerticalCheck != null && CursorsVerticalCheck.IsChecked == true;
            // R663 (the option-audit round): ZOOM A–B DID NOT USE A–B IN
            // TRIGGERED MODE. The window below rides _cursorOffsetA/B,
            // which only become valid inside SlideRollingCursors — and
            // that ride returns immediately when _triggerMode is set. So
            // a triggered zoom silently drew the centred eighth:
            // measured, cursors asking for samples [200..300] of a
            // 1000-sample window got [438..562] — ZERO samples in common
            // — with nothing on the panel saying the cursors had been
            // ignored. A triggered window has absolute times, so the
            // cursors map onto it through the SAME gate the statistics
            // and the DMM already read (one gate law, three panels).
            if (zoomCursorsOn && !fromRing)
            {
                // The selected channel, not the union axis or a prior
                // rolling cursor offset, owns the static sample-zero time.
                double zoomWinT0 = -((double)_frozenPre[ch] - _frozenDrawnStart[ch]) / fs
                    + XPosSeconds(ch) + _displayGroupCenterSeconds
                    + (_chanSkew != null && ch < _chanSkew.Length ? _chanSkew[ch] : 0.0);
                double zoomWinSpan = count / fs;
                double zoomA, zoomB;
                if (TryGetGateSeconds(zoomWinT0, zoomWinSpan, out zoomA, out zoomB))
                {
                    try
                    {
                        int zoomI0, zoomI1;
                        MeasurementMath.GateWindow(fs, count,
                            zoomA - zoomWinT0, zoomB - zoomWinT0, out zoomI0, out zoomI1);
                        span = zoomI1 - zoomI0 + 1;
                        fromEnd = count - zoomI0;
                        zoomPicked = true;
                    }
                    catch (ArgumentException)
                    {
                        // the gate falls between two samples — fall through
                    }
                }
                if (!zoomPicked)
                {
                    _zoomTraceNote = "Zoom A–B: the cursors do not overlap this window — the centred window is shown instead.";
                    UpdateTraceNotices();
                }
            }
            if (!zoomPicked && fromRing && zoomCursorsOn && _cursorOffsetsValid)
            {
                double older = Math.Max(_cursorOffsetA, _cursorOffsetB);
                double newer = Math.Min(_cursorOffsetA, _cursorOffsetB);
                span = (int)Math.Round((older - newer) * fs);
                fromEnd = (int)Math.Round(older * fs);
                zoomPicked = true;
            }
            if (!zoomPicked)
            {
                span = Math.Min(count, Math.Max(32, count / 8));
                fromEnd = count - (count - span) / 2;
            }
            if (span < 2) { ScopeZoomChart.ClearAll(); return; }
            if (fromEnd > count) fromEnd = count;
            if (fromEnd < span) span = fromEnd;
            if (span < 2) { ScopeZoomChart.ClearAll(); return; }
            if (span > MaxWindowSamples)
            {
                ScopeZoomChart.ClearAll();
                _zoomTraceNote = "Zoom A–B: select at most " + MaxWindowSamples.ToString(CultureInfo.InvariantCulture) + " samples.";
                UpdateTraceNotices();
                return;
            }
            if (_zoomScratch == null || _zoomScratch.Length != span) _zoomScratch = new double[span];
            int start = count - fromEnd;
            if (fromRing)
            {
                // R25/V2 S5-04: the bulk tail copy — R257's primitive (ONE
                // lock, two memcpys, no per-sample modulo) instead of span
                // locking-indexer reads. The window [start, start+span)
                // ENDS (fromEnd - span) samples before the newest, which
                // is exactly CopyTail's skipTail. The old loop took the
                // ring's gate per sample: 125k locks per tick at the
                // default span (~7.5M locks/s on the UI thread at 60 fps).
                lock (_deepContinuityGate)
                {
                    if (!object.ReferenceEquals(ring, _deepBuffer[ch]) || ring.Count != count
                        || !MeterTailIsContinuous(ch, fromEnd)
                        || ring.CopyTail(_zoomScratch, fromEnd - span, span) != span)
                    {
                        ScopeZoomChart.ClearAll();
                        _zoomTraceNote = "Zoom A–B: the rolling window changed or crosses a known gap; retry on a continuous window.";
                        UpdateTraceNotices();
                        return;
                    }
                }
            }
            else
            {
                Array.Copy(data, start, _zoomScratch, 0, span);
            }
            double[] view = Transform(ch, _zoomScratch);
            ScopeZoomChart.SetLineData(0, view, fs, 0, 250000);   // FULL rate — no decimation
        }
        private bool MeterTailIsContinuous(int ch, int want)
        {
            long end = _deepFedTotalR65[ch];
            long start = end - want;
            if (start < 0 || _deepDroppedSeamR65[ch] > start) return false;
            foreach (long seam in _deepSeamsR65[ch])
                if (seam > start && seam < end) return false;
            return true;
        }
        private void DrawFileZoom(int ch)
        {
            if (DisplayMode != 0)
            {
                RefuseFileZoom("Switch to the Y-T display for file Zoom.");
                return;
            }
            if (ch != 0)
            {
                RefuseFileZoom("Enable CH1; a capture file has no other analog channel.");
                return;
            }
            if (!_deepWindowFullRate || _deepWindowFileStart < 0 || _deepWindow[0] == null)
            {
                RefuseFileZoom("Choose a full-rate file window (Go for a sparse preview).");
                return;
            }
            double[] data = _deepWindow[0];
            CaptureData windowOwner = _loadedCapture;
            if (windowOwner == null) { RefuseFileZoom("The file window no longer has an owner."); return; }
            long windowFileStart = _deepWindowFileStart;
            double[] windowSource = _deepWindowFileSamples;
            bool windowIsLazy = IsLazyFileCapture;
            double fs = windowOwner.SampleRateHz;
            if (fs != _deepWindowFileRate || (!windowIsLazy
                && !object.ReferenceEquals(windowSource, windowOwner.Samples)))
            {
                RefuseFileZoom("The file window's sample source or rate changed; choose the window again or reopen the file.");
                return;
            }
            int start, length;
            string refusal;
            bool cursors = CursorsVerticalCheck != null && CursorsVerticalCheck.IsChecked == true;
            if (!CaptureZoomRange.TrySelect(data.Length, fs, _lastWindowT0, cursors,
                _cursorTimeA, _cursorTimeB, out start, out length, out refusal))
            {
                RefuseFileZoom(refusal);
                return;
            }
            // Existing window ceiling: enforce BEFORE the two potentially
            // large scratch arrays. This is not a total-RAM or latency cap.
            if (length > MaxWindowSamples)
            {
                RefuseFileZoom("Select at most " + MaxWindowSamples.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples between the cursors.");
                return;
            }
            try
            {
                long fileCount = windowIsLazy ? _loadedBigCount
                    : (windowSource == null ? 0 : windowSource.LongLength);
                if (windowFileStart > fileCount || data.LongLength > fileCount - windowFileStart)
                    throw new InvalidDataException("The current file window is outside its capture.");
                long selectedFileStart = checked(windowFileStart + start);
                int[] seams = CaptureGapBoundaries.ForWindow(windowOwner, fileCount, selectedFileStart, length);
                Action beforeAttempt = BeforePyramidAttempt; BeforePyramidAttempt = null;
                if (beforeAttempt != null) beforeAttempt();
                string pyramidNote;
                if (TryDrawFileZoomPyramid(windowOwner, data, windowSource, windowFileStart,
                    selectedFileStart, length, fs, seams, out pyramidNote)) return;
                // A replacement detected during the preview attempt makes
                // the direct window stale too: clear instead of drawing it.
                if (!object.ReferenceEquals(_loadedCapture, windowOwner) || !object.ReferenceEquals(_deepWindow[0], data)
                    || !_deepWindowFullRate || _deepWindowFileStart != windowFileStart || IsLazyFileCapture != windowIsLazy
                    || !object.ReferenceEquals(_deepWindowFileSamples, windowSource) || windowOwner.SampleRateHz != fs
                    || _deepWindowFileRate != fs || (!windowIsLazy && !object.ReferenceEquals(windowSource, windowOwner.Samples)))
                {
                    RefuseFileZoom("The file window changed; choose the window again or reopen the file.");
                    return;
                }
                if (_zoomScratch == null || _zoomScratch.Length != length) _zoomScratch = new double[length];
                Array.Copy(data, start, _zoomScratch, 0, length);
                double[] view = Transform(0, _zoomScratch);
                if (seams.Length == 0 && !CaptureTraceProjection.ContainsNonFinite(view))
                {
                    ScopeZoomChart.SetLineData(0, view, fs, 0, 250000);
                    _zoomTraceNote = "File Zoom uses the current window; only declared gaps are known, not physical continuity.";
                }
                else
                {
                    int hidden = ScopeZoomChart.SetCaptureTraceData(0, view, fs, 0,
                        CaptureTraceProjection.MaxBuckets, seams);
                    _zoomTraceNote = "File Zoom: gap-aware preview; " + hidden.ToString(CultureInfo.InvariantCulture)
                        + " coarse bucket(s) hidden; only declared gaps are known.";
                }
                if (windowOwner.Interrupted) _zoomTraceNote += "  ·  Interrupted prefix; later samples may be missing.";
                if (pyramidNote != null) _zoomTraceNote += "  ·  " + pyramidNote;
                UpdateTraceNotices();
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is OverflowException)
            {
                RefuseFileZoom(ex.Message);
            }
        }
        private void OnPyramidZoomPreviewChanged(object sender, RoutedEventArgs e)
        {
            if (ZoomPyramidPreviewCheck == null || ScopeZoomChart == null || _fileZoomPyramidClosed) return;
            if (ZoomPyramidPreviewCheck.IsChecked != true) _fileZoomPyramid.Retire();
            RefreshFileZoom();
        }
        private void QueuePyramidZoomRefresh()
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_fileZoomPyramidClosed || !IsLoaded || !_zoomOn || _running || _loadedCapture == null
                    || ZoomPyramidPreviewCheck == null || ZoomPyramidPreviewCheck.IsChecked != true) return;
                DrawZoom();
            }));
        }
        private bool TryDrawFileZoomPyramid(CaptureData owner, double[] window, double[] windowSource,
            long windowFileStart, long selectedFileStart, int length, double fs, int[] seams, out string note)
        {
            note = null;
            if (ZoomPyramidPreviewCheck == null || ZoomPyramidPreviewCheck.IsChecked != true) return false;
            if (_fileZoomPyramidClosed || IsLazyFileCapture || owner == null || owner.Samples == null)
            {
                note = "Pyramid preview needs a fully loaded file; using the current direct view.";
                return false;
            }
            // Bind the already-validated ledger and selection to the exact
            // owner/window/source/rate the caller observed, not new fields
            // that could have changed between validation and this attempt.
            if (!object.ReferenceEquals(_loadedCapture, owner) || !object.ReferenceEquals(_deepWindow[0], window)
                || !_deepWindowFullRate || _deepWindowFileStart != windowFileStart
                || !object.ReferenceEquals(_deepWindowFileSamples, windowSource)
                || !object.ReferenceEquals(owner.Samples, windowSource) || owner.SampleRateHz != fs || _deepWindowFileRate != fs)
            {
                note = "Pyramid preview window changed; using the current direct view.";
                return false;
            }
            if (windowSource == null || selectedFileStart < 0 || selectedFileStart > windowSource.LongLength
                || length > windowSource.LongLength - selectedFileStart)
            {
                note = "Pyramid preview window is outside its owner; using the current direct view.";
                return false;
            }
            CapturePyramidSlot.Lease lease = null;
            try
            {
                // Refuse an unusable chart cap before admitting a whole-file
                // build. Each pyramid bucket needs four exact points.
                int pointCap = ScopeZoomChart.CaptureSparseBucketBudget(CaptureTraceProjection.MaxBuckets) * 2;
                int budget = CapturePyramidView.LimitBucketsForPoints(CaptureTraceProjection.MaxBuckets, pointCap);
                string detail;
                CapturePyramidSlotState state = _fileZoomPyramid.Request(owner, QueuePyramidZoomRefresh, out detail);
                if (state != CapturePyramidSlotState.Ready || !_fileZoomPyramid.TryAcquire(owner, out lease))
                {
                    note = state == CapturePyramidSlotState.Building
                        ? "Pyramid preview is building; using the current direct view."
                        : "Pyramid preview unavailable: " + (detail ?? "the index was retired") + " Using the current direct view.";
                    return false;
                }
                int start = checked((int)selectedFileStart);
                int end = checked(start + length);
                // ForWindow has validated the ENTIRE current ledger. Only
                // publish if its selected seams match the owned snapshot.
                if (!lease.MatchesWindowSeams(start, length, seams))
                {
                    _fileZoomPyramid.Retire();
                    note = "Pyramid preview seams changed; using the current direct view.";
                    return false;
                }
                var scratch = new EnvelopeBucket[budget];
                var x = new double[budget * CaptureTraceProjection.PointsPerBucket];
                var y = new double[x.Length];
                int hidden, edge;
                int points = lease.FillTrace(start, end, budget, fs, 0, PositionOf(0), VdivOf(0),
                    scratch, x, y, out hidden, out edge);
                Action beforePublish = BeforePyramidPublish; BeforePyramidPublish = null;
                if (beforePublish != null) beforePublish();
                if (lease.IsRetired || !object.ReferenceEquals(_loadedCapture, owner)
                    || !object.ReferenceEquals(_deepWindow[0], window) || !_deepWindowFullRate || _deepWindowFileStart != windowFileStart
                    || !object.ReferenceEquals(_deepWindowFileSamples, windowSource) || !object.ReferenceEquals(owner.Samples, windowSource)
                    || owner.SampleRateHz != fs || _deepWindowFileRate != fs || !_zoomOn || _running
                    || ZoomPyramidPreviewCheck.IsChecked != true)
                {
                    note = "Pyramid preview owner changed; using the current direct view.";
                    return false;
                }
                Array.Resize(ref x, points); Array.Resize(ref y, points);
                ScopeZoomChart.SetCaptureSparseData(0, x, y);
                // The ready pyramid replaces the direct-copy fallback. The
                // chart owns its sparse data; the old direct copy is idle.
                _zoomScratch = null;
                _zoomTraceNote = "File Zoom: pyramid preview (display only; no uniform cursor/overview mirror); "
                    + hidden.ToString(CultureInfo.InvariantCulture) + " coarse bucket(s) hidden; "
                    + edge.ToString(CultureInfo.InvariantCulture) + " edge break(s); "
                    + ((lease.Interrupted || owner.Interrupted) ? "interrupted prefix; " : "") + "only declared gaps are known.";
                UpdateTraceNotices();
                return true;
            }
            catch (Exception ex) when (ex is OperationCanceledException || ex is InvalidDataException
                || ex is ArgumentException || ex is OverflowException || ex is InvalidOperationException)
            {
                _fileZoomPyramid.Retire();
                note = "Pyramid preview unavailable: " + ex.Message + " Using the current direct view.";
                return false;
            }
            finally { if (lease != null) lease.Dispose(); }
        }
        private void RefuseFileZoom(string reason)
        {
            _fileZoomPyramid.Retire();
            ScopeZoomChart.ClearAll();
            _zoomScratch = null;
            _zoomTraceNote = "File Zoom unavailable: " + reason;
            UpdateTraceNotices();
        }
        private void RefreshFileZoom()
        {
            if (_zoomOn && !_running && _loadedCapture != null) DrawZoom();
        }

        private void OnEnableToggled(object sender, RoutedEventArgs e)
        {
            OnQuickPhaseSettingChanged(sender, e);
            if (_enable == null || _chanVisible == null) return;   // ctor/config-load order guard
            SyncChannelVisibility();
            RefreshFileZoom();
            UpdateSampleTimeHint();
            if (!_running) return;

            int enabled = CountEnabledChannels();
            if (enabled == 0)
            {
                if (_idleZeroChannelRun)
                {
                    ConfigHint.Text = "Running (0 channels enabled — no data collected or streamed). Tick CH1 and/or CH2 to start acquisition.";
                }
                else
                {
                    StopForZeroChannelIdle();
                }
                return;
            }

            // Active run with >=1 enabled channel: reconfigure MCU + PC stream to match checkboxes.
            if (!_idleZeroChannelRun)
            {
                Stop("Reconfiguring active channels…");
            }
            _idleZeroChannelRun = false;
            int modeSel = Math.Max(0, ModeCombo.SelectedIndex);
            if (modeSel == 1 || modeSel == 2)
            {
                StartTriggered(false);
            }
            else
            {
                StartRolling();
            }
        }
        private void SyncChannelVisibility()
        {
            if (_enable == null || _chanVisible == null) return;
            for (int ch = 0; ch < _chanVisible.Length && ch < _enable.Length; ch++)
            {
                _chanVisible[ch] = _enable[ch].IsChecked == true;
                ScopeChart.SetLineVisible(ch, _chanVisible[ch]);
            }
        }
        private void OnCursorsChanged(object sender, RoutedEventArgs e)
        {
            if (CursorReadoutText == null) return; // during InitializeComponent

            bool verticalOn = CursorsVerticalCheck.IsChecked == true;
            if (verticalOn && !_verticalWasOn)
            {
                PlaceCursorsInDefaultPositions();
            }
            _verticalWasOn = verticalOn;
            ApplyCursors();
            RefreshFileZoom();
        }
        private void PlaceCursorsInDefaultPositions()
        {
            double min, max;
            if (ScopeChart.TryGetVisibleXRange(out min, out max))
            {
                double span = max - min;
                _cursorTimeA = min + 0.4 * span;
                _cursorTimeB = min + 0.6 * span;
            }
            _cursorOffsetsValid = false;
        }
        private void ApplyCursors()
        {
            bool vertical = CursorsVerticalCheck.IsChecked == true;
            bool horizontal = CursorsHorizontalCheck.IsChecked == true;
            ScopeChart.SetCursors(vertical, horizontal,
                _cursorTimeA, _cursorTimeB, _cursorVoltC, _cursorVoltD);
            UpdateCursorReadout();
        }
        private void OnChartCursorMoved(object sender, EventArgs e)
        {
            double a, b, c, d;
            ScopeChart.GetCursorPositions(out a, out b, out c, out d);
            bool userMove = !_slidingCursors
                && (a != _cursorTimeA || b != _cursorTimeB
                    || c != _cursorVoltC || d != _cursorVoltD);
            _cursorTimeA = a;
            _cursorTimeB = b;
            _cursorVoltC = c;
            _cursorVoltD = d;
            if (userMove)
            {
                // A user drag (or its release): pause the rolling slide,
                // re-anchor the offsets from wherever the cursor now rests.
                _cursorLastUserMoveTicks = MonoClock.Ticks;
                _cursorOffsetsValid = false;
                _cursorUserPlaced = true;   // R282: this placement is the user's word
            }
            UpdateCursorReadout();
            if (userMove) RefreshFileZoom();
        }
        private void OnAutoSet(object sender, RoutedEventArgs e)
        {
            if (!_running && IsLazyFileCapture && !_deepWindowFullRate)
            {
                ConfigHint.Text = "Auto-set: choose Go to sample for a full-rate file window; the sparse preview is not a measurement window.";
                return;
            }
            bool any = false;
            bool sawData = false;
            bool scaleFallback = false;
            int rescued = 0;
            int rescaled = 0;
            int thinAfter = 0;
            string thinNote = null;
            for (int ch = 0; ch < _enable.Length; ch++)
            {
                if (_enable[ch].IsChecked != true) continue;

                double min = double.NaN, max = double.NaN;
                double[] scan = null;
                int scan0 = 0, scan1 = -1;
                double dummyRate;
                double baseFs = _activeSampleRate > 0 ? _activeSampleRate
                    : (_sources[ch] != null ? _sources[ch].SampleRateHz : 1.0);
                ReadAutoSetScan(ch, _running && !_triggerMode, baseFs, false, out scan, out scan0, out scan1, out dummyRate);
                if (scan != null && scan1 >= scan0)
                {
                    int finiteScan = 0;
                    for (int i = scan0; i <= scan1 && finiteScan < 2; i++)
                    {
                        double v = scan[i];
                        if (!double.IsNaN(v) && !double.IsInfinity(v)) finiteScan++;
                    }
                    if (finiteScan >= 2)
                    {
                        MeasurementMath.TopBase(scan, scan0, scan1, out max, out min);
                    }
                }
                if (double.IsNaN(min) || double.IsNaN(max)) continue;

                int cur = (int)_vdiv[ch].Value;
                if (cur < 0 || cur >= VdivValues.Length) cur = VdivValues.Length - 1;
                double posDiv = _position[ch].Value;
                double minDiv = min / VdivValues[cur];
                double maxDiv = max / VdivValues[cur];
                double onLow = minDiv - posDiv;
                double onHigh = maxDiv - posDiv;
                double spanDiv = maxDiv - minDiv;
                bool visible = onHigh >= -GraticuleHalfDivisions + AutoSetEdgeToleranceDiv
                    && onLow <= GraticuleHalfDivisions - AutoSetEdgeToleranceDiv;
                bool clipped = onHigh > GraticuleHalfDivisions + 0.15
                    || onLow < -GraticuleHalfDivisions - 0.15;

                // Keep user's vertical Position untouched; adjust V/div only when clipped,
                // off-graticule, or too small to read comfortably.
                if (!clipped && visible && (spanDiv >= 0.8 || spanDiv <= 0.0))
                {
                    sawData = true;
                    continue;
                }

                int best = ChooseVdivIndexKeepingPosition(min, max, posDiv);
                double achievedDiv = (max - min) / VdivValues[best];
                bool moved = best != cur;
                _vdiv[ch].Value = best;
                sawData = true;
                if (moved)
                {
                    any = true;
                    if (clipped || !visible) { rescued++; scaleFallback = true; }
                    else rescaled++;
                }
                if (achievedDiv > 0.0 && achievedDiv < 0.5)
                {
                    thinAfter++;
                    if (thinNote == null)
                    {
                        thinNote = "CH" + (ch + 1).ToString(CultureInfo.InvariantCulture)
                            + " spans " + achievedDiv.ToString("0.####", CultureInfo.InvariantCulture)
                            + " div at current offset — adjust Position or AC-couple the channel to zoom in";
                    }
                }
            }

            if (sawData)
            {
                if (_trigType > 0 && _trigType < _userEditedTrigFamily.Length && !_userEditedTrigFamily[_trigType])
                {
                    int tch = Math.Max(0, Math.Min(_deepWindow.Length - 1, _trigChannel));
                    FitTriggerParametersForFamily(_trigType, tch, false);
                    UpdateTriggerControls();
                    if (_running && _triggerMode) ApplyTriggerOptionsLive();
                }
                _viewLocked = false;
                ScopeChart.SetYRange(-GraticuleHalfDivisions, GraticuleHalfDivisions);
                ApplyGraticule();
                UpdateVerticalReadouts();
                UpdateTriggerLevelMarker();
                UpdateTriggerSignalStats();
                if (!_running)
                {
                    RedrawFrozenRecord();
                }
                else if (_triggerMode)
                {
                    RedrawTriggeredVertical();
                }
                else if (DisplayMode == 0)
                {
                    PublishDrainInputs();
                    _pullSpanOffsetSeconds = double.NaN;
                    RenderRollingLiveView(true);
                }
                DrawMath();
                UpdateViewBadge();
                UpdateStatus();
            }

            // R282w: the stream restart is GONE. It existed for a V/div
            // change (the FIFO held old-scaled points); with the
            // position-first law the slider's own handler re-places each
            // rolling line's window (the R282at-B17 law), and the rare
            // scale fallback restarts through the V/div slider's own
            // handler. Auto-set no longer buys its tidiness with a view
            // reset — his «اتو ست زدم دوباره چنل یک افتاد عقب» linked the
            // restart to the very offset it was curing.
            // R664: the sentence may not claim a readability the arithmetic
            // did not reach, and "nothing touched" must mean the traces are
            // inside the +/-4 graticule, not merely inside +/-4.5.
            ConfigHint.Text = !sawData
                ? "Auto-set: no channel data yet — Run first."
                : !any
                    ? "Auto-set: every trace is already inside the graticule and readable — nothing touched."
                      + (thinAfter > 0 && thinNote != null ? "  ·  " + thinNote + "." : "")
                    : "Auto-set: " + (rescued + rescaled).ToString(CultureInfo.InvariantCulture)
                        + " trace(s) adjusted — " + rescaled.ToString(CultureInfo.InvariantCulture)
                        + " rescaled, " + rescued.ToString(CultureInfo.InvariantCulture)
                        + " rescued into view (useful traces untouched)"
                      + (scaleFallback ? " — one span forced a V/div change" : "")
                      + (thinAfter > 0 && thinNote != null ? "  ·  " + thinNote + "." : "");
        }
        private void OnOpenCapture(object sender, RoutedEventArgs e)
        {
            if (_displayHold)
            {
                ConfigHint.Text = "Release HOLD before opening a capture.";
                return;
            }
            if (DisplayMode != 0)
            {
                ConfigHint.Text = "Select Y-T before opening a capture file.";
                return;
            }
            // A file dialog also pumps dispatcher callbacks; retire the
            // older preview before opening it, not only after a selection.
            _logPreviewGeneration++;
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
                CaptureFile.CaptureHeaderInfo header = ReadHeaderForTest(dialog.FileName);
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
        private void RetireFileViewJobs()
        {
            // A new file/log preview or run can leave _deepWindow holding a
            // previous verified triggered pair. The preview's two static
            // lines (and their equal lengths) cannot inherit its wire proof
            // or an in-flight Quick Phase result from that previous owner.
            _quickPhaseVerifiedWirePair = false;
            _quickPhaseEpoch++;
            _quickPhaseHasValue = false;
            _stopHoldRefreshPending = false; // a new file/live/clear owner has its own view
            // The bounded .enflog preview also runs on a worker. A retired
            // screen owner must never be stopped/replaced by its late post.
            _logPreviewGeneration++;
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
                    try { CancelEnvelopeTokenForTest(_deepEnvCts); } catch (ObjectDisposedException) { }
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
            RetireDeepMeasureForNewOwner();   // pending AND completed answers belong to the old view
        }
        private void BeginLiveView()
        {
            _rollingFrozenTraceNote = null;
            RetireFileViewJobs();
            _loadedCapture = null;
            _fileTraceNote = null;
            _zoomTraceNote = null;
            _mathTraceNote = null;
            if (ScopeZoomChart != null) ScopeZoomChart.ClearAll();
            _refDisplayNote = null; // the previous file/reference lines have left the live view
            UpdateTraceNotices();
            _loadedFileName = null;
            _loadedBigPath = null;
            _loadedBigCount = 0;
            _loadedBigHeader = null;
            _deepWindowFileStart = -1;
            _deepWindowFileSamples = null; _deepWindowFileRate = 0;
            _lazyDisplayFailed = false;
            ShowGoControls(false);
        }
        private void StartDeepEnvelope(double fs, long count)
        {
            if (_deepEnvRunPath == _loadedBigPath
                && _deepEnvRunMaxPoints == _profile.ScopeMaxPointsPerRender)
            {
                return;   // the in-flight pass already owns this identity
            }
            // A new budget supersedes the previous walk, not just its
            // eventual callback. The worker disposes its own token source.
            if (_deepEnvCts != null)
            {
                lock (_deepEnvCtsGate)
                {
                    try { CancelEnvelopeTokenForTest(_deepEnvCts); } catch (ObjectDisposedException) { }
                }
            }
            _deepEnvRunPath = _loadedBigPath;
            _deepEnvRunMaxPoints = _profile.ScopeMaxPointsPerRender;
            _deepEnvGeneration++;
            int generation = _deepEnvGeneration;
            string path = _loadedBigPath;
            int maxPoints = _profile.ScopeMaxPointsPerRender;
            int maxBuckets = ScopeChart.CaptureSparseBucketBudget(maxPoints);
            CaptureFile.CaptureHeaderInfo expectedHeader = _loadedBigHeader;
            var cts = new CancellationTokenSource();
            _deepEnvCts = cts;
            CancellationToken token = cts.Token;
            System.Threading.Tasks.Task.Run(delegate
            {
                double[] values = null;
                long[] indices = null;
                int strideRead = 1, hiddenBuckets = 0, edgeBreakBuckets = 0;
                string failure = null;
                try
                {
                    CaptureFile.CaptureHeaderInfo readHeader;
                    values = CaptureFile.LoadGapAwareDecimatedChecked(path, maxBuckets, expectedHeader,
                        token, out strideRead, out indices, out readHeader, out hiddenBuckets, out edgeBreakBuckets);
                }
                catch (Exception ex)
                {
                    values = null;
                    indices = null;
                    strideRead = 1;
                    failure = string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message;
                }
                bool cancelled;
                lock (_deepEnvCtsGate)
                {
                    cancelled = token.IsCancellationRequested;
                    DisposeEnvelopeTokenForTest(cts);   // the worker owns disposal, even after retirement
                }
                if (cancelled) return;
                string failText = failure;
                double[] landedValues = values;
                long[] landedIndices = indices;
                int landedStride = strideRead;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (generation != _deepEnvGeneration || !IsLoaded)
                    {
                        return;   // a newer render owns the screen — drop
                    }
                    if (_deepEnvCts == cts) _deepEnvCts = null;
                    _deepEnvRunPath = null;
                    _deepEnvRunMaxPoints = 0;
                    if (_running || !IsLazyFileCapture || _loadedBigPath != path
                        || _profile.ScopeMaxPointsPerRender != maxPoints)
                        return;   // a live run, another file or another render budget owns the screen
                    if (failText != null)
                    {
                        _deepEnvPath = null;
                        _deepEnvValues = null;
                        _deepEnvIndices = null;
                        _deepEnvHiddenBuckets = _deepEnvEdgeBreakBuckets = 0;
                        _deepEnvFailPath = path;
                        _deepEnvFailMaxPoints = maxPoints;
                        _deepEnvFailMessage = failText;
                        // Do not re-read the file to repaint a failure: it
                        // may have disappeared since the preview was drawn.
                        if (!_deepWindowFullRate)
                            ConfigHint.Text = "File (deep): " + _loadedFileName
                                + "  ·  envelope unavailable: " + failText
                                + "; unverified preview remains"
                                + (_refTriggerNote == null ? "" : "  ·  " + _refTriggerNote);
                        return;
                    }
                    _deepEnvPath = path;
                    _deepEnvMaxPoints = maxPoints;
                    _deepEnvValues = landedValues;
                    _deepEnvIndices = landedIndices;
                    _deepEnvStride = landedStride;
                    _deepEnvHiddenBuckets = hiddenBuckets;
                    _deepEnvEdgeBreakBuckets = edgeBreakBuckets;
                    _deepEnvFailPath = null;
                    _deepEnvFailMessage = null;
                    // the screen may still own this file — redraw with the truth
                    if (_loadedBigPath == path && !_deepWindowFullRate)
                    {
                        DisplayLazyCapture();
                    }
                }));
            });
        }
        private void ActualDisplayLazyCapture()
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
                _maskOverlaySignature = ""; // ClearAll also retires the mask geometry.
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
        private string FileExportRefusal(long fileCount, long start, int length)
        {
            try
            {
                if (CaptureGapBoundaries.ForWindow(_loadedCapture, fileCount, start, length).Length > 0)
                    return "Export refused: the selected file span crosses a recorded gap. Choose a window wholly on one side; these formats do not preserve gap metadata.";
                return null;
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException)
            {
                return "Export refused: " + ex.Message;
            }
        }
        private bool TrySnapshotDeep(int ch, out double[] data, out int[] breaks)
        {
            lock (_deepContinuityGate)
            {
                data = _deepBuffer[ch].ToArray();
                breaks = new int[0];
                long end = _deepFedTotalR65[ch];
                long floor = end - data.Length;
                if (floor < 0 || _deepDroppedSeamR65[ch] > floor) return false;
                var found = new List<int>();
                foreach (long seam in _deepSeamsR65[ch])
                {
                    long index = seam - floor;
                    if (index > 0 && index < data.Length) found.Add((int)index);
                }
                breaks = found.ToArray();
                return true;
            }
        }
        internal static bool AutoExportPairIsUnverified(string status, int channelCount)
        {
            return channelCount > 1 && string.Equals(status, "AUTO (free-run)", StringComparison.Ordinal);
        }
        internal static bool TriggeredExportPairNeedsIndexProof(int channelCount, bool verifiedWirePair)
        {
            // Equal trigger offsets and array lengths are geometry, not
            // evidence that the rows came from the same ADC indices.
            return channelCount > 1 && !verifiedWirePair;
        }
        internal static bool RollingExportPairNeedsIndexProof(int channelCount)
        {
            // The deep rings store received samples but no per-sample wire
            // coordinates; equal array lengths cannot make a shared row.
            return channelCount > 1;
        }
        internal static double RetainedTriggeredGridRate(double frozenRate, double activeRate)
        {
            return frozenRate > 0 && !double.IsNaN(frozenRate) && !double.IsInfinity(frozenRate)
                ? frozenRate : activeRate;
        }
        private double[][] CollectExportChannels(out string[] names, out double fs,
            out double t0, out string source, out string refusal)
        {
            fs = _activeSampleRate;
            t0 = 0.0;
            source = "";
            refusal = null;
            if (!_running && _stopHoldRefreshPending)
            {
                names = new string[0];
                refusal = "Export: stopped HOLD is refreshing the retained window — export after the redraw.";
                return new double[0][];
            }
            if (!_running && _loadedCapture != null && !IsLazyFileCapture)
            {
                if (_loadedCapture.Samples == null || _loadedCapture.Samples.Length == 0)
                {
                    names = new string[0];
                    refusal = "Export: the opened file has no samples.";
                    return new double[0][];
                }
                refusal = FileExportRefusal(_loadedCapture.Samples.Length, 0, _loadedCapture.Samples.Length);
                if (refusal != null) { names = new string[0]; return new double[0][]; }
                names = new[] { "CH1" };
                fs = _loadedCapture.SampleRateHz;
                source = "file (payload checksum verified when loaded" + (_loadedCapture.Interrupted ? "; interrupted prefix" : "") + ") " + _loadedFileName;
                return new double[][] { _loadedCapture.Samples };
            }
            if (!_running && IsLazyFileCapture)
            {
                if (!_deepWindowFullRate || _deepWindow[0] == null || _deepWindow[0].Length == 0)
                {
                    names = new string[0];
                    source = "sparse file preview — choose Go to sample for a full-rate window";
                    refusal = "Export: choose Go to sample for a full-rate file window; the sparse preview cannot be exported as raw samples.";
                    return new double[0][];
                }
                refusal = FileExportRefusal(_loadedBigCount, _deepWindowFileStart, _deepWindow[0].Length);
                if (refusal != null) { names = new string[0]; return new double[0][]; }
                names = new[] { "CH1" };
                fs = _loadedCapture.SampleRateHz;
                t0 = _lastWindowT0;
                source = "file (deep; payload checksum not verified" + (_loadedCapture.Interrupted ? "; interrupted prefix" : "") + ") shown window " + _loadedFileName;
                return new double[][] { _deepWindow[0] };
            }
            var channels = new List<double[]>();
            var labels = new List<string>();
            bool anyWindow = false;
            for (int ch = 0; ch < _deepWindow.Length; ch++)
            {
                if (_deepWindow[ch] != null && _deepWindow[ch].Length > 0) anyWindow = true;
            }
            if (anyWindow && _triggerMode)
            {
                // Last triggered/AUTO record: the frozen output grid, not
                // the raw ADC grid (HighRes has half as many samples/sec).
                fs = RetainedTriggeredGridRate(_frozenRecordRateHz, _activeSampleRate);
                int firstPreOut = 0;
                for (int ch = 0; ch < _deepWindow.Length; ch++)
                {
                    double[] window = _deepWindow[ch];
                    if (window == null || window.Length == 0) continue;
                    int preOut = _frozenPre[ch] - _frozenDrawnStart[ch];
                    if (channels.Count > 0 && (window.Length != channels[0].Length || preOut != firstPreOut))
                    {
                        // A short triggered sibling can have fewer POST
                        // samples (source exhausted). A stopped zoom can
                        // also slice equal lengths from different starts.
                        // The writers end-align, but the trigger origin
                        // belongs to each window's START: neither case is
                        // a shared row clock for CSV/JSON/MAT/WAV.
                        names = new string[0];
                        refusal = "Export refused: triggered channels have different lengths or trigger origins; end-aligning would mislabel sample times. Acquire a complete paired capture or disable one channel for a new capture.";
                        return new double[0][];
                    }
                    if (channels.Count == 0) firstPreOut = preOut;
                    channels.Add(window);
                    labels.Add("CH" + (ch + 1));
                }
                bool autoTail = string.Equals(_lastTriggerStatus, "AUTO (free-run)", StringComparison.Ordinal);
                if (AutoExportPairIsUnverified(_lastTriggerStatus, channels.Count))
                {
                    // AUTO's channels were independently pulled. Even
                    // equal length and pre-offset do NOT establish shared
                    // wire indices. CSV/JSON/MAT/WAV row alignment would
                    // silently invent simultaneous samples.
                    names = new string[0];
                    refusal = "Export refused: AUTO free-run channels have no verified common wire index. Export a single enabled channel or acquire a verified paired capture.";
                    return new double[0][];
                }
                if (TriggeredExportPairNeedsIndexProof(channels.Count, _quickPhaseVerifiedWirePair))
                {
                    // Segmented queues, synthetic/file replay and history
                    // restoration do not carry a verified shared raw grid.
                    // A shared trigger offset cannot make CSV rows physical.
                    names = new string[0];
                    refusal = "Export refused: these triggered channels have no verified paired device wire index. Export one channel or acquire a verified two-channel trigger record.";
                    return new double[0][];
                }
                t0 = _lastWindowT0;
                source = autoTail ? "AUTO free-run window (single channel)" : "last triggered window";
            }
            else
            {
                if (_triggerMode)
                {
                    // A previous AUTO/trigger record can remain in the
                    // deep ring after its current window was retired. It
                    // is not a rolling run or the capture now on screen.
                    names = new string[0];
                    refusal = "Export refused: no current triggered/AUTO window is available.";
                    return new double[0][];
                }
                // Count and copy all channels in one ledger generation;
                // otherwise a second channel can appear after the pair gate.
                fs = MeasurementRateHz();
                lock (_deepContinuityGate)
                {
                    int populated = 0;
                    for (int ch = 0; ch < _deepBuffer.Length; ch++)
                        if (_deepBuffer[ch].Count > 0) populated++;
                    if (RollingExportPairNeedsIndexProof(populated))
                    {
                        // The rolling deep rings have values but NO wire-index
                        // ledger. The indexed chart mirror is display-scaled,
                        // so it cannot silently replace these raw export rows.
                        names = new string[0];
                        refusal = "Export refused: rolling channels have no verified common wire-index rows in the raw deep buffers. Acquire one channel per export or use an indexed paired capture.";
                        return new double[0][];
                    }
                    for (int ch = 0; ch < _deepBuffer.Length; ch++)
                    {
                        if (_deepBuffer[ch].Count == 0) continue;
                        double[] deepSnapshot;
                        int[] deepBreaks;
                        if (!TrySnapshotDeep(ch, out deepSnapshot, out deepBreaks)
                            || deepBreaks.Length != 0)
                        {
                            names = new string[0];
                            refusal = "Export refused: the rolling buffer crosses a known gap or its seam ledger is incomplete; a uniform file would invent sample times.";
                            return new double[0][];
                        }
                        if (deepSnapshot.Length == 0) continue;
                        channels.Add(deepSnapshot);
                        labels.Add("CH" + (ch + 1));
                    }
                }
                source = "rolling buffer (since Run)";
            }
            names = labels.ToArray();
            return channels.ToArray();
        }
        private void OnDeepMeasure(object sender, RoutedEventArgs e)
        {
            // Even a REFUSED request supersedes a pending one. In particular,
            // a no-data click must not be overwritten by its previous worker.
            _deepGeneration++;
            _deepResultOwned = false;
            if (!_running && _stopHoldRefreshPending)
            {
                DeepMeasureSummary.Text = "DeepMeasure: stopped HOLD is refreshing the retained window — measure after the redraw.";
                DeepMeasureList.ItemsSource = null;
                return;
            }
            int ch = Math.Max(0, Math.Min(_deepBuffer.Length - 1,   // R253: the two-channel law — the clamp rides the arrays, not a hard-coded 4
                DeepChannelCombo.SelectedIndex));
            if (_running && _displayHold)
            {
                // Acquired buffers continue to advance behind HOLD, but
                // the chart does not. Analysing them as the frozen trace
                // would assign a real result to the WRONG displayed data.
                DeepMeasureSummary.Text = "DeepMeasure: HOLD freezes the display while acquisition continues; release Hold and wait for a new window before measuring.";
                DeepMeasureList.ItemsSource = null;
                return;
            }
            if (!_running && IsLazyFileCapture && !_deepWindowFullRate)
            {
                DeepMeasureSummary.Text = "DeepMeasure: the sparse file preview is not a full-rate window — use Go to sample first.";
                DeepMeasureList.ItemsSource = null;
                return;
            }

            double[] data;
            double fs = _activeSampleRate;
            string source;
            int[] epochBreaksR65 = null;   // known seams mapped into this snapshot's coordinates
            if (!_running && _loadedCapture != null)
            {
                if (ch != 0)
                {
                    DeepMeasureSummary.Text = "DeepMeasure: an analog .enfcap file contains CH1 only.";
                    DeepMeasureList.ItemsSource = null;
                    return;
                }
                long fileStart;
                long fileCount;
                if (IsLazyFileCapture)
                {
                    if (!_deepWindowFullRate || _deepWindowFileStart < 0
                        || _deepWindow[0] == null || _deepWindow[0].Length == 0)
                    {
                        DeepMeasureSummary.Text = "DeepMeasure: choose Go to sample for a full-rate file window.";
                        DeepMeasureList.ItemsSource = null;
                        return;
                    }
                    data = _deepWindow[0];
                    fileStart = _deepWindowFileStart;
                    fileCount = _loadedBigCount;
                    source = "file window (CH1; payload checksum not verified)";
                }
                else
                {
                    data = _loadedCapture.Samples;
                    if (data == null || data.Length == 0)
                    {
                        DeepMeasureSummary.Text = "DeepMeasure: this file has no samples.";
                        DeepMeasureList.ItemsSource = null;
                        return;
                    }
                    fileStart = 0;
                    fileCount = data.Length;
                    source = "file (CH1; payload checksum verified when loaded)";
                }
                fs = _loadedCapture.SampleRateHz;
                if (_loadedCapture.Interrupted) source += " · interrupted prefix";
                try
                {
                    epochBreaksR65 = CaptureGapBoundaries.ForWindow(_loadedCapture, fileCount, fileStart, data.Length);
                }
                catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException)
                {
                    DeepMeasureSummary.Text = "DeepMeasure refused: " + ex.Message;
                    DeepMeasureList.ItemsSource = null;
                    return;
                }
            }
            else if (_triggerMode)
            {
                // AUTO may have filled the deep ring before the latest
                // triggered capture lost this channel. That older ring is
                // not the channel/window currently shown on the glass.
                if (_deepWindow[ch] == null || _deepWindow[ch].Length == 0)
                {
                    DeepMeasureSummary.Text = "DeepMeasure: this channel has no samples in the current triggered window.";
                    DeepMeasureList.ItemsSource = null;
                    return;
                }
                data = _deepWindow[ch];
                fs = StaticWindowRateHz();
                source = "triggered window snapshot at click (later captures may advance the screen)";
            }
            else if (_deepBuffer[ch].Count > 1)
            {
                if (!TrySnapshotDeep(ch, out data, out epochBreaksR65))
                {
                    DeepMeasureSummary.Text = "DeepMeasure refused: the retained seam ledger is incomplete.";
                    DeepMeasureList.ItemsSource = null;
                    return;
                }
                if (data.Length < 2)
                {
                    DeepMeasureSummary.Text = "DeepMeasure: no rolling samples remain in the snapshot.";
                    DeepMeasureList.ItemsSource = null;
                    return;
                }
                source = "rolling buffer snapshot at click (since Run; not a live readout)";
                fs = MeasurementRateHz();
            }
            else
            {
                DeepMeasureSummary.Text = "no data — Run, trigger, or open a .enfcap first";
                DeepMeasureList.ItemsSource = null;
                return;
            }

            // R282i (his CH2 freeze): the old 2M-sample worker gate NEVER
            // fired for a rolling run — the deep ring caps at 1M, so the
            // analysis always ran SYNCHRONOUSLY ON THE UI THREAD (and the
            // engine's crossing search was quadratic in the cycle count —
            // CH2's higher frequency froze the app for seconds, then
            // worse). EVERY analysis rides the worker now; the UI thread
            // only renders. Worker + generation guard (the established
            // pattern); the picked arrays are stable snapshots (copies or
            // per-capture windows), safe to read off-thread.
            {
                int generation = _deepGeneration;
                _deepResultOwned = true;
                DeepMeasureSummary.Text = "analysing " + data.Length.ToString("N0", CultureInfo.InvariantCulture) + " samples…";
                DeepMeasureList.ItemsSource = null;
                double[] snapshot = data;
                double rate = fs;
                int channel = ch;
                string label = source;
                // The analog file format is volts; live/retained channels
                // use their selected quantity at the time of this request.
                string unit = !_running && _loadedCapture != null ? "V" : ChannelUnit(ch);
                System.Threading.Tasks.Task.Run(delegate
                {
                    DeepMeasureResult result = null;
                    Exception failure = null;
                    try { result = DeepMeasure.Analyze(snapshot, rate, epochBreaksR65); }
                    catch (Exception ex) { failure = ex; }
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (generation != _deepGeneration) return;   // a newer request owns the panel
                        if (failure != null)
                        {
                            DeepMeasureSummary.Text = "DeepMeasure failed: " + failure.Message;
                            return;
                        }
                        ShowDeepResult(result, channel, label, snapshot.Length, unit);
                    }));
                });
            }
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
            _maskOverlaySignature = ""; // ClearAll also retires the mask geometry.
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
            _maskOverlaySignature = ""; // ClearAll also retires the mask geometry.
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
                string fingerprint = FileTriggerFingerprint();
                if (!object.ReferenceEquals(_refAlignSamples, _refSamples)
                    || !object.ReferenceEquals(_refAlignSeams, _refSeams)
                    || _refAlignFs != _refFs || _refAlignFingerprint != fingerprint
                    || (!_refAlignReady && !_refAlignPending))
                    StartReferenceAlignment(_refSamples, _refSeams, _refFs, fingerprint);
                if (_refAlignPending)
                {
                    // A pending question cannot be drawn at t=0 as if it
                    // were an unaligned answer. Re-renders await ONE worker.
                    ScopeChart.ClearLine(4);
                    _refDisplayNote = "Reference: scanning full-rate trigger in the background; overlay pending.";
                    UpdateTraceNotices();
                    return;
                }
                if (_refAlignFailure != null)
                    _refTriggerNote = "Reference trigger scan refused: " + _refAlignFailure;
                long t = _refAlignHit;
                if (t < 0 && _refTriggerNote == null)
                    _refTriggerNote = "Reference trigger not found; no aligned overlay is available.";
                if (t >= 0 && _refTriggerNote == null)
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
                    else _refTriggerNote = "Reference trigger window is too short to align.";
                }
            }
            else if (_refAlignPending) RetireReferenceAlignment();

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
                        + " coarse bucket(s) hidden; cursor readout unavailable for this line.";
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is OverflowException)
            {
                ScopeChart.ClearLine(4);
                _refDisplayNote = "Reference trace unavailable: " + ex.Message;
            }
            UpdateTraceNotices();
        }
        private void RetireReferenceRead()
        {
            RetireReferenceAlignment();
            _refAlignSamples = null;
            _refAlignSeams = null;
            _refAlignReady = false;
            _refReadGeneration++;
            _refReadPending = false;
            if (BeforeReferenceCancelLock != null) BeforeReferenceCancelLock();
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
                    CaptureFile.CaptureHeaderInfo header = ReadHeaderForReferenceTest(refPath);
                    if (BeforeReferenceRead != null) BeforeReferenceRead();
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
                        if (BeforeReferenceDispose != null) BeforeReferenceDispose();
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
        private void OnClear(object sender, RoutedEventArgs e)
        {
            Stop(null);
            _liveSearchActive = false;
            UpdateSearchLiveBadge();
            _searchHasDisplayedResult = false;
            _searchCriteria = null;
            ScopeChart.ClearAll();
            _maskOverlaySignature = ""; // ClearAll also retires the mask geometry.
            ResetDisplayBuffers();
            ResetAcquisitionMeters();
            for (int ch = 0; ch < _measurements.Length; ch++)
            {
                _measurements[ch].Reset();
            }
            // Clear retires both reference owners, not only the file-backed
            // line. Otherwise a later capture can resurrect an old Ref A.
            _refA = null;
            _refAState = 0;
            _refAExpired = false;
            if (RefAButton != null) RefAButton.Content = "Ref A";
            _loadedCapture = null;
            _rollingFrozenTraceNote = null;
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

        internal void Reference(string path)
        {
            Microsoft.Win32.OpenFileDialog.NextFile = path;
            Microsoft.Win32.OpenFileDialog.Accept = true;
            OnReferenceFile(null, new RoutedEventArgs());
        }
        internal void CloseReference() { RetireReferenceRead(); }
        internal void Clear() { OnClear(null, new RoutedEventArgs()); }
        internal void Display() { DisplayLazyCapture(); }
        internal void DisplayFull() { DisplayLoadedCapture(); }
        internal void RedrawReference() { DrawReference(); }
        internal void Zoom() { DrawZoom(); }
        internal void ToggleZoom() { OnZoomToggle(null, new RoutedEventArgs()); }
        internal void SetPyramidPreview(bool enabled)
        { ZoomPyramidPreviewCheck.IsChecked = enabled; OnPyramidZoomPreviewChanged(null, new RoutedEventArgs()); }
        internal void ClosePyramidPreview()
        { _fileZoomPyramidClosed = true; RetireFileViewJobs(); _fileZoomPyramid.Dispose(); }
        internal void SetEnabled(int channel, bool enabled)
        { _enable[channel].IsChecked = enabled; OnEnableToggled(_enable[channel], new RoutedEventArgs()); }
        // The production mode event's call to RefreshFileZoom is independently
        // source-guarded; this double changes the mode and invokes that call.
        internal void SetModeForZoom(int mode) { DisplayMode = mode; RefreshFileZoom(); }
        internal void ToggleTimeCursors(bool enabled)
        { CursorsVerticalCheck.IsChecked = enabled; OnCursorsChanged(null, new RoutedEventArgs()); }
        internal void MoveTimeCursors(double a, double b)
        { ScopeChart.SetFakeCursors(a, b); OnChartCursorMoved(null, EventArgs.Empty); }
        internal void AutoSet() { OnAutoSet(null, new RoutedEventArgs()); }
        internal void Go(string index) { GoSampleBox.Text = index; OnGoSample(null, new RoutedEventArgs()); }
        internal bool ApplyTrigger(long index) { return ApplyLazyTriggerWindow(index, _loadedCapture.SampleRateHz, _loadedBigCount); }
        internal void Measure() { OnDeepMeasure(null, new RoutedEventArgs()); }
        internal void BeginLive() { BeginLiveView(); }
        internal double[][] Export(out string[] names, out double fs, out double t0, out string source)
        { string refusal; return CollectExportChannels(out names, out fs, out t0, out source, out refusal); }
        internal double[][] ExportChecked(out string[] names, out double fs, out double t0, out string source, out string refusal)
        { return CollectExportChannels(out names, out fs, out t0, out source, out refusal); }
        internal void Open(string path, bool accept = true)
        {
            Microsoft.Win32.OpenFileDialog.NextFile = path;
            Microsoft.Win32.OpenFileDialog.Accept = accept;
            OnOpenCapture(null, new RoutedEventArgs());
        }
        internal void Start() { StartDeepEnvelope(_loadedCapture.SampleRateHz, _loadedBigCount); }
        internal void Retire() { RetireFileViewJobs(); }
        internal void AsLazy(string path, int count)
        {
            _loadedBigPath = path;
            _loadedBigCount = count;
            _loadedBigHeader = File.Exists(path) ? CaptureFile.ReadHeader(path) : null;
            _loadedFileName = Path.GetFileName(path);
            _loadedCapture = new CaptureData { Samples = null, SampleRateHz = 10, SourceType = "synthetic" };
        }
    }

    internal static class ScopeChecks
    {
        private static int _passed, _failed;
        internal static readonly int[] SnapshotPins = new int[8];
        internal static readonly int[] ReferencePins = new int[8];
        internal static readonly int[] TracePins = new int[8];
        internal static readonly int[] ZoomPins = new int[8];
        internal static readonly int[] SparsePins = new int[3];
        private static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "  [PASS] " : "  [FAIL] ") + what);
            if (ok)
            {
                _passed++;
                for (int i = 0; i < SnapshotPins.Length; i++)
                    if (what.StartsWith("CAP-D" + (46 + i).ToString(CultureInfo.InvariantCulture) + ":", StringComparison.Ordinal))
                        SnapshotPins[i]++;
                for (int i = 0; i < ReferencePins.Length; i++)
                    if (what.StartsWith("CAP-D" + (54 + i).ToString(CultureInfo.InvariantCulture) + ":", StringComparison.Ordinal))
                        ReferencePins[i]++;
                for (int i = 0; i < TracePins.Length; i++)
                    if (what.StartsWith("CAP-D" + (62 + i).ToString(CultureInfo.InvariantCulture) + ":", StringComparison.Ordinal))
                        TracePins[i]++;
                for (int i = 0; i < ZoomPins.Length; i++)
                    if (what.StartsWith("CAP-D" + (70 + i).ToString(CultureInfo.InvariantCulture) + ":", StringComparison.Ordinal))
                        ZoomPins[i]++;
                for (int i = 0; i < SparsePins.Length; i++)
                    if (what.StartsWith("CAP-D" + (82 + i).ToString(CultureInfo.InvariantCulture) + ":", StringComparison.Ordinal))
                        SparsePins[i]++;
            }
            else _failed++;
        }
        private static void Save(string path, params double[] samples)
        {
            CaptureFile.Save(path, new CaptureData { Samples = samples, SampleRateHz = 10,
                SourceType = "synthetic/cache", CreatedUtc = DateTime.UtcNow });
        }
        private static void MakeSparseLargeHeader(string path)
        {
            // Only a structurally valid header and the declared byte length
            // are needed: this fixture is removed before any payload read.
            Save(path, 1, 2);
            byte[] original = File.ReadAllBytes(path);
            int offset = CaptureFile.Magic.Length + 4;
            int length = BitConverter.ToInt32(original, CaptureFile.Magic.Length);
            var header = (Dictionary<string, object>)Json.Read(System.Text.Encoding.UTF8.GetString(original, offset, length));
            header["sample_count"] = 4000001L;
            header["sample_rate"] = 40.0; // distinguish this pending owner from the prior 10 Hz fixture
            byte[] json = System.Text.Encoding.UTF8.GetBytes(Json.Write(header));
            using (var file = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                byte[] magic = System.Text.Encoding.ASCII.GetBytes(CaptureFile.Magic);
                byte[] size = BitConverter.GetBytes(json.Length);
                file.Write(magic, 0, magic.Length); file.Write(size, 0, size.Length); file.Write(json, 0, json.Length);
                file.SetLength(magic.Length + 4L + json.Length + 4000001L * 8);
            }
        }
        private static void ChangeChecksumFunction(string path)
        {
            byte[] file = File.ReadAllBytes(path);
            int offset = CaptureFile.Magic.Length + 4;
            int length = BitConverter.ToInt32(file, CaptureFile.Magic.Length);
            string header = System.Text.Encoding.UTF8.GetString(file, offset, length);
            if (!header.Contains("fnv1a64")) throw new InvalidOperationException("Missing checksum fixture field.");
            byte[] changed = System.Text.Encoding.UTF8.GetBytes(header.Replace("fnv1a64", "badxxxx"));
            if (changed.Length != length) throw new InvalidOperationException("Header length changed.");
            Buffer.BlockCopy(changed, 0, file, offset, length);
            File.WriteAllBytes(path, file);
        }
        // Source-extracted handler and synthetic controls; no WPF or board.
        internal static int RunReferenceLifecycleCases(string directory, out int failed)
        {
            _passed = _failed = 0;
            Array.Clear(ReferencePins, 0, ReferencePins.Length);
            string small = Path.Combine(directory, "ref-life-small.enfcap");
            string second = Path.Combine(directory, "ref-life-second.enfcap");
            string large = Path.Combine(directory, "ref-life-large.enfcap");
            Action<string, double, double[]> saveRate = delegate(string path, double rate, double[] data)
            {
                CaptureFile.Save(path, new CaptureData { Samples = data, SampleRateHz = rate,
                    SourceType = "reference/lifecycle-fake", CreatedUtc = DateTime.UtcNow });
            };
            saveRate(small, 10, new[] { -1.0, -1, 1, 1 });
            saveRate(second, 20, new[] { 9.0, 8, 7, 6 });
            MakeSparseLargeHeader(large);

            // Pause after the worker's header, before either kind of payload.
            // The UI handler must have returned and remain usable.
            var full = new FakeScope(); full.ModeCombo.SelectedIndex = 1; full._triggerMode = true;
            using (var started = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            {
                int caller = Thread.CurrentThread.ManagedThreadId, reader = caller;
                full.BeforeReferenceRead = delegate { reader = Thread.CurrentThread.ManagedThreadId; started.Set(); release.WaitOne(10000); };
                full.Reference(small);
                bool paused = started.WaitOne(10000);
                Check(paused && reader != caller && full._refReadPending && full._refSamples == null,
                    "CAP-D57: even a small reference reads on a worker without publishing early");
                Check(full.RefButton.IsEnabled && (string)full.RefButton.Content == "Cancel ref"
                    && full.ConfigHint.Text.Contains("verifying payload checksum"),
                    "CAP-D57: the pending full read exposes Cancel and reports verification as pending");
                release.Set(); full.Dispatcher.Take()();
                Check(!full._refReadPending && full._refSamples != null && full._refSamples.Length == 4
                    && full._refIndices == null && full._refFs == 10 && full.TriggerBuilds == 1,
                    "CAP-D57: full-rate delivery retains its own rate and trigger path");
                Check((string)full.RefButton.Content == "Ref ×" && full.RefButton.IsEnabled,
                    "CAP-D57: a completed reference restores the remove button");
            }

            var cancel = new FakeScope();
            using (var started = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            {
                cancel.BeforeReferenceRead = delegate { started.Set(); release.WaitOne(10000); };
                cancel.Reference(small); bool paused = started.WaitOne(10000);
                CancellationToken token = CancellationToken.None;
                lock (cancel._refReadCtsGate) { if (cancel._refReadCts != null) token = cancel._refReadCts.Token; }
                cancel.Reference(small); // a second click cancels, it does not open a dialog
                string hint = cancel.ConfigHint.Text;
                Check(paused && token.IsCancellationRequested && !cancel._refReadPending
                    && (string)cancel.RefButton.Content == "Ref…" && hint.Contains("cancelled"),
                    "CAP-D58: the reference button actively cancels a pending full read");
                release.Set(); cancel.Dispatcher.Take()();
                Check(cancel._refSamples == null && cancel.ConfigHint.Text == hint && cancel.RefButton.IsEnabled,
                    "CAP-D58: a cancelled full read cannot overwrite its cancellation state");
            }
            var cancelBig = new FakeScope();
            using (var started = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            {
                cancelBig.BeforeReferenceRead = delegate { started.Set(); release.WaitOne(10000); };
                cancelBig.Reference(large); bool paused = started.WaitOne(10000);
                CancellationToken token = CancellationToken.None;
                lock (cancelBig._refReadCtsGate) { if (cancelBig._refReadCts != null) token = cancelBig._refReadCts.Token; }
                cancelBig.Reference(large);
                Check(paused && token.IsCancellationRequested && cancelBig._refSamples == null,
                    "CAP-D58: the reference button also cancels a pending sparse read");
                release.Set(); cancelBig.Dispatcher.Take()();
                Check(cancelBig._refSamples == null && cancelBig._refIndices == null
                    && cancelBig.ConfigHint.Text.Contains("cancelled"),
                    "CAP-D58: a cancelled sparse callback cannot publish indices or samples");
            }

            var cleared = new FakeScope();
            using (var started = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            {
                cleared.BeforeReferenceRead = delegate { started.Set(); release.WaitOne(10000); };
                cleared.Reference(large); bool paused = started.WaitOne(10000);
                CancellationToken token = CancellationToken.None;
                lock (cleared._refReadCtsGate) { if (cleared._refReadCts != null) token = cleared._refReadCts.Token; }
                cleared.Clear();
                Check(paused && token.IsCancellationRequested && !cleared._refReadPending && cleared.RefButton.IsEnabled,
                    "CAP-D59: Clear cancels the in-flight sparse reference and retires ownership");
                release.Set(); cleared.Dispatcher.Take()();
                Check(cleared._refSamples == null && cleared.ConfigHint.Text == "",
                    "CAP-D59: a callback after Clear cannot resurrect the reference or status");
            }
            var closed = new FakeScope();
            using (var started = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            {
                closed.BeforeReferenceRead = delegate { started.Set(); release.WaitOne(10000); };
                closed.Reference(small); bool paused = started.WaitOne(10000);
                CancellationToken token = CancellationToken.None;
                lock (closed._refReadCtsGate) { if (closed._refReadCts != null) token = closed._refReadCts.Token; }
                closed.CloseReference(); closed.ConfigHint.Text = "closed sentinel";
                Check(paused && token.IsCancellationRequested && !closed._refReadPending,
                    "CAP-D59: the close retirement helper cancels the active reference");
                release.Set(); closed.Dispatcher.Take()();
                Check(closed._refSamples == null && closed.ConfigHint.Text == "closed sentinel",
                    "CAP-D59: a callback after close retirement cannot update the fake window");
            }

            // The worker disposes inside the real extracted gate. Clear on
            // another thread must not enter the gate until disposal finishes.
            var coordinated = new FakeScope();
            using (var disposing = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            using (var attempting = new ManualResetEvent(false))
            {
                coordinated.BeforeReferenceDispose = delegate { disposing.Set(); release.WaitOne(10000); };
                coordinated.BeforeReferenceCancelLock = delegate { attempting.Set(); };
                coordinated.Reference(small); bool paused = disposing.WaitOne(10000);
                System.Threading.Tasks.Task retire = null; bool attempted = false, overlapped = true, finished = false;
                try
                {
                    if (paused)
                    {
                        retire = System.Threading.Tasks.Task.Run(delegate { coordinated.Clear(); });
                        attempted = attempting.WaitOne(10000);
                        if (attempted) overlapped = retire.Wait(100);
                    }
                }
                finally { release.Set(); }
                if (retire != null) finished = retire.Wait(10000);
                coordinated.Dispatcher.Take()();
                Check(paused && attempted && !overlapped && finished && coordinated._refSamples == null,
                    "CAP-D60: cancellation and worker disposal are serialized by the same gate");
            }
            var stale = new FakeScope(); stale.Reference(small);
            Action oldSuccess = stale.Dispatcher.Take(); // finished, disposed, delivery not run
            stale.Reference(small); // cancel a queued delivery after worker disposal
            stale.Reference(second); Action newSuccess = stale.Dispatcher.Take(); newSuccess();
            string newHint = stale.ConfigHint.Text; double[] newOwner = stale._refSamples;
            oldSuccess();
            Check(newOwner != null && newOwner[0] == 9 && stale._refFs == 20
                && object.ReferenceEquals(stale._refSamples, newOwner) && stale.ConfigHint.Text == newHint,
                "CAP-D60: a queued old success cannot replace a newer successful reference");
            stale.Reference(second); // remove current
            ChangeChecksumFunction(small); stale.Reference(small); Action oldError = stale.Dispatcher.Take();
            stale.Reference(small); stale.Reference(second); stale.Dispatcher.Take()();
            newHint = stale.ConfigHint.Text; newOwner = stale._refSamples; oldError();
            Check(newOwner != null && object.ReferenceEquals(stale._refSamples, newOwner) && stale.ConfigHint.Text == newHint,
                "CAP-D60: a stale failure cannot erase the newer owner or its status");

            // Replace immediately after the observed header. Each successful
            // save changes the header or length; checked readers must refuse.
            saveRate(small, 10, new[] { 1.0, 2, 3, 4 });
            var changed = new FakeScope();
            changed.AfterNextReferenceHeader = delegate(string p) { saveRate(p, 20, new[] { 9.0, 8, 7, 6 }); };
            changed.Reference(small); changed.Dispatcher.Take()();
            Check(changed._refSamples == null && changed.ConfigHint.Text.Contains("header changed"),
                "CAP-D61: a small-to-small observable replacement is refused");
            saveRate(small, 10, new[] { 1.0, 2, 3, 4 });
            var grown = new FakeScope(); grown.AfterNextReferenceHeader = delegate(string p) { MakeSparseLargeHeader(p); };
            grown.Reference(small); grown.Dispatcher.Take()();
            Check(grown._refSamples == null && grown.ConfigHint.Text.Contains("header changed"),
                "CAP-D61: a small-to-large replacement cannot bypass the full-read bound");
            MakeSparseLargeHeader(large); var shrunk = new FakeScope();
            shrunk.AfterNextReferenceHeader = delegate(string p) { saveRate(p, 20, new[] { 9.0, 8, 7, 6 }); };
            shrunk.Reference(large); shrunk.Dispatcher.Take()();
            Check(shrunk._refSamples == null && shrunk.ConfigHint.Text.Contains("header changed"),
                "CAP-D61: a large-to-small replacement cannot be accepted as the old sparse reference");
            saveRate(small, 10, new[] { 1.0, 2, 3, 4 }); var damaged = new FakeScope();
            damaged.AfterNextReferenceHeader = delegate(string p)
            {
                using (var f = new FileStream(p, FileMode.Open, FileAccess.ReadWrite))
                { f.Position = f.Length - 1; int old = f.ReadByte(); f.Position = f.Length - 1; f.WriteByte((byte)(old ^ 1)); }
            };
            damaged.Reference(small); damaged.Dispatcher.Take()();
            Check(damaged._refSamples == null && damaged.ConfigHint.Text.Contains("checksum mismatch")
                && (string)damaged.RefButton.Content == "Ref…",
                "CAP-D61: a same-header payload change is refused by checksum and leaves the button usable");
            // A real, valid >4M-sample reference still draws its true source indices.
            var samples = new double[4000001]; samples[42] = 9; samples[2000003] = -8;
            saveRate(large, 10, samples); samples = null;
            var sparse = new FakeScope(); sparse.ModeCombo.SelectedIndex = 1; sparse._triggerMode = true;
            sparse.Reference(large); sparse.Dispatcher.Take()();
            Check(sparse._refSamples != null && sparse._refIndices != null && sparse._refIndices.Length == 2
                && sparse._refIndices[0] == 42 && sparse._refIndices[1] == 2000003
                && sparse._refFs == 10 && sparse.TriggerBuilds == 0,
                "CAP-D61: a valid large reference keeps verified extrema at true indices without triggering");
            Check(sparse.ConfigHint.Text.Contains("checksum verified when read")
                && sparse.ConfigHint.Text.Contains("no trigger alignment"),
                "CAP-D61: the completed sparse reference states its verification and alignment limits");
            failed = _failed;
            return _passed;
        }

        // Source-extracted handlers plus synthetic chart/dispatcher; never WPF.
        internal static int RunSparseCases(string directory, out int failed)
        {
            _passed = _failed = 0;
            Array.Clear(SparsePins, 0, SparsePins.Length);
            string small = Path.Combine(directory, "sparse-primary.enfcap");
            CaptureFile.Save(small, new CaptureData { Samples = new[] { 1.0, double.NaN, 3, 4, 5, 6, 7, 8 },
                SampleRateHz = 10, SourceType = "sparse/fake", CreatedUtc = DateTime.UtcNow,
                Gaps = new[] { new CaptureGap(4, 2) }, GapsTotalMissing = 2 });
            var main = new FakeScope(); main.AsLazy(small, 8); main._profile.ScopeMaxPointsPerRender = 4;
            main.Display();
            Check(main.ScopeChart.SparseDraws == 0 && main.ScopeChart.Draws == 1
                && main.CaptureTraceHint.Text.Contains("Sparse preview may bridge")
                && main.ConfigHint.Text.Contains("aliased"),
                "CAP-D82: the immediate strided preview remains explicitly unverified and may bridge");
            main.Dispatcher.Take()();
            Check(main.ScopeChart.SparseDraws == 1 && main.ScopeChart.LastSparseLine == 0
                && main._deepEnvHiddenBuckets == 1 && main._deepEnvEdgeBreakBuckets == 1
                && CountNaN(main.ScopeChart.LastY) == 2 && NoFiniteBridge(main.ScopeChart.LastX, main.ScopeChart.LastY, 10, 4)
                && main.ScopeChart.LastX.Length == 5 && Math.Abs(main.ScopeChart.LastX[1] - 0.3) < 1e-12
                && Math.Abs(main.ScopeChart.LastX[2] - 0.4) < 1e-12 && Math.Abs(main.ScopeChart.LastX[3] - 0.5) < 1e-12,
                "CAP-D82: the checked background delivery draws the actual gap-aware main envelope at source times");
            Check(main.CaptureTraceHint.Text.Contains("1 mixed buckets hidden")
                && main.CaptureTraceHint.Text.Contains("Unreported gaps remain unknown")
                && main.ConfigHint.Text.Contains("checksum verified when read"),
                "CAP-D82: the persistent notice describes hidden data and the unreported-gap limit");
            Check(main._deepWindow[0] == null && main._measurements[0].Count == 0,
                "CAP-D82: sparse points cannot become a full-rate measurement window");
            int generation = main._deepEnvGeneration, draws = main.ScopeChart.SparseDraws;
            main.Display();
            Check(main.ScopeChart.SparseDraws == draws + 1 && main._deepEnvGeneration == generation
                && main._deepEnvRunPath == null, "CAP-D82: a redraw reuses the protected owner without a new scan");
            var budget = new FakeScope(); budget.AsLazy(small, 8);
            budget._profile.ScopeMaxPointsPerRender = 100; budget.ScopeChart.SparseBudgetCap = 4;
            budget.Display(); budget.Dispatcher.Take()();
            Check(budget._deepEnvValues != null && budget._deepEnvValues.Length <= 4
                && budget._deepEnvStride == 4 && budget.ScopeChart.SparseDraws == 1,
                "CAP-D82: the chart budget limits the worker before any break can be refolded");

            string large = Path.Combine(directory, "sparse-reference.enfcap");
            var largeValues = new double[4000001];
            largeValues[10] = double.NaN; largeValues[1000043] = 4;
            largeValues[2000044] = -9; largeValues[3000045] = 8;
            CaptureFile.Save(large, new CaptureData { Samples = largeValues, SampleRateHz = 10,
                SourceType = "sparse/ref", CreatedUtc = DateTime.UtcNow,
                Gaps = new[] { new CaptureGap(2000002, 3) }, GapsTotalMissing = 3 });
            var reference = new FakeScope(); reference.ModeCombo.SelectedIndex = 1; reference._triggerMode = true;
            reference._profile.ScopeMaxPointsPerRender = 4; reference.Reference(large); reference.Dispatcher.Take()();
            Check(reference._refSparseProtected && reference._refSparseHiddenBuckets == 1
                && reference._refSparseEdgeBreakBuckets == 1 && reference.ScopeChart.LastSparseLine == 4
                && reference.ScopeChart.SparseDraws == 1 && reference.TriggerBuilds == 0,
                "CAP-D83: a real large reference installs the protected projection on line four without triggering");
            Check(CountNaN(reference.ScopeChart.LastY) == 2
                && NoFiniteBridge(reference.ScopeChart.LastX, reference.ScopeChart.LastY, 10, 2000002),
                "CAP-D83: its own declared edge and internal non-finite cannot be joined");
            Check(reference.ScopeChart.LastX.Length == 5
                && Math.Abs(reference.ScopeChart.LastX[2] - 200000.2) < 1e-8
                && Math.Abs(reference.ScopeChart.LastX[3] - 200004.4) < 1e-8
                && Math.Abs(reference.ScopeChart.LastX[4] - 300004.5) < 1e-8,
                "CAP-D83: the chart receives source-index times, including the actual edge and representative");
            Check(reference._refIndices[reference._refIndices.Length - 1] == 3000045
                && reference.CaptureTraceHint.Text.Contains("Unreported gaps remain unknown")
                && reference.ConfigHint.Text.Contains("no trigger alignment"),
                "CAP-D83: source positions and reference-specific disclosure survive delivery");
            reference.Reference(large); // remove
            Check(!reference._refSparseProtected && reference._refIndices == null
                && reference._refSparseHiddenBuckets == 0 && reference._refDisplayNote == null,
                "CAP-D83: removing a sparse reference retires its protection state and warning");
            reference.Reference(small); reference.Dispatcher.Take()();
            Check(!reference._refSparseProtected && reference._refIndices == null && reference._refSeams != null,
                "CAP-D83: a later full-rate reference cannot inherit the sparse mode");
            reference.Reference(small); // remove again
            CaptureFile.Save(large, new CaptureData { Samples = largeValues, SampleRateHz = 10,
                SourceType = "sparse/truncated", CreatedUtc = DateTime.UtcNow, GapsTruncated = true });
            largeValues = null;
            reference.Reference(large); reference.Dispatcher.Take()();
            Check(reference._refSamples == null && !reference._refSparseProtected
                && reference.ConfigHint.Text.Contains("truncated") && reference.RefButton.IsEnabled,
                "CAP-D83: an incomplete reference ledger is refused, not silently presented as safe");

            string truncated = Path.Combine(directory, "sparse-incomplete.enfcap");
            CaptureFile.Save(truncated, new CaptureData { Samples = new[] { 1.0, 2, 3, 4 }, SampleRateHz = 10,
                SourceType = "sparse/truncated", CreatedUtc = DateTime.UtcNow, GapsTruncated = true });
            var incomplete = new FakeScope(); incomplete.AsLazy(truncated, 4); incomplete._profile.ScopeMaxPointsPerRender = 2;
            incomplete.Display(); incomplete.Dispatcher.Take()();
            Check(incomplete._deepEnvValues == null && incomplete._deepEnvFailMessage.Contains("truncated")
                && incomplete.ConfigHint.Text.Contains("unverified preview remains")
                && incomplete.CaptureTraceHint.Text.Contains("Sparse preview may bridge"),
                "CAP-D84: an incomplete main ledger leaves only the honestly warned placeholder");
            var refusal = new FakeScope(); refusal.AsLazy(small, 8); refusal._profile.ScopeMaxPointsPerRender = 4;
            refusal.Display(); refusal.ScopeChart.RejectSparse = true;
            // Simulate analysis state from a prior full window immediately
            // before the queued chart delivery refuses its replacement.
            refusal._deepWindow[0] = new[] { 22.0, 23 }; refusal._deepWindowFullRate = true;
            refusal._measurements[0].Add(refusal._deepWindow[0]); int oldDeepGeneration = refusal._deepGeneration;
            // The product normally avoids repainting over an active full
            // window; force the source-extracted display directly here to
            // probe the refusal branch and its cleanup independently.
            Action failedDelivery = refusal.Dispatcher.Take();
            refusal._deepWindowFullRate = false; failedDelivery();
            Check(refusal.ScopeChart.Clear0Count > 0 && refusal._fileTraceNote.Contains("unavailable")
                && refusal.ConfigHint.Text.Contains("fake sparse chart refusal")
                && refusal._deepWindow[0] == null && refusal._measurements[0].Count == 0
                && refusal._deepGeneration > oldDeepGeneration,
                "CAP-D84: a chart refusal clears the line and stale analysis and reports the cause");
            var stale = new FakeScope(); stale.AsLazy(small, 8); stale._profile.ScopeMaxPointsPerRender = 4;
            stale.Start(); Action oldDelivery = stale.Dispatcher.Take(); stale.Retire();
            stale.ConfigHint.Text = "new owner"; oldDelivery();
            Check(stale._deepEnvValues == null && stale._deepEnvHiddenBuckets == 0
                && stale._deepEnvEdgeBreakBuckets == 0 && stale.ConfigHint.Text == "new owner",
                "CAP-D84: a retired sparse worker cannot publish data or stale protection statistics");
            var changed = new FakeScope(); changed.AsLazy(small, 8); changed._profile.ScopeMaxPointsPerRender = 4;
            changed.Start(); Action oldBudget = changed.Dispatcher.Take(); changed._profile.ScopeMaxPointsPerRender = 2; oldBudget();
            Check(changed._deepEnvValues == null && changed._deepEnvPath == null,
                "CAP-D84: a changed render budget rejects the previous protected delivery");
            var badX = new FakeScope(); badX._refSamples = new[] { 1.0, 2 }; badX._refIndices = new long[] { 1, 2 };
            badX._refFs = double.Epsilon; badX._refSparseProtected = true; badX.RedrawReference();
            Check(badX.ScopeChart.Clear4Count > 0 && badX._refDisplayNote.Contains("unavailable"),
                "CAP-D84: overflowing sparse reference times clear the line instead of escaping");
            var badTime = new FakeScope(); badTime.AsLazy(small, 8); badTime._profile.ScopeMaxPointsPerRender = 4;
            badTime._loadedCapture.SampleRateHz = double.Epsilon; badTime.Display();
            Check(badTime._lazyDisplayFailed && badTime.ScopeChart.Draws == 0
                && badTime.ConfigHint.Text.Contains("time range is not finite"),
                "CAP-D84: an overflowing preview time range is refused before changing the chart");
            main.Clear();
            Check(main._deepEnvValues == null && main._deepEnvHiddenBuckets == 0 && main._deepEnvEdgeBreakBuckets == 0,
                "CAP-D84: Clear retires both the envelope and its protection statistics");
            failed = _failed;
            return _passed;
        }

        // The new snapshot-specific fake-UI tests are runnable separately.
        // They use actual extracted handlers, but the chart/dispatcher are
        // synthetic and do not prove WPF rendering or physical continuity.
        internal static int RunSnapshotCases(string directory, out int failed)
        {
            _passed = _failed = 0;
            Array.Clear(SnapshotPins, 0, SnapshotPins.Length);
            string path = Path.Combine(directory, "snapshot-owner.enfcap");
            Action<double> saveRate = delegate(double rate)
            {
                CaptureFile.Save(path, new CaptureData { Samples = new[] { 1.0, 2, 3, 4 },
                    SampleRateHz = rate, SourceType = "synthetic/owner", CreatedUtc = DateTime.UtcNow });
            };
            saveRate(10); var preview = new FakeScope(); preview.AsLazy(path, 4);
            saveRate(20); preview.Display();
            Check(preview._lazyDisplayFailed && preview.ScopeChart.Draws == 0
                && preview.ConfigHint.Text.Contains("header changed"),
                "CAP-D51: a replacement header refuses the sparse preview before painting");

            saveRate(10); var malformed = new FakeScope(); malformed.AsLazy(path, 4);
            using (var edit = new FileStream(path, FileMode.Open, FileAccess.Write))
            { edit.Position = CaptureFile.Magic.Length + 4; edit.WriteByte((byte)'!'); }
            malformed.Display();
            Check(malformed._lazyDisplayFailed && malformed.ScopeChart.Draws == 0
                && malformed.ConfigHint.Text.Contains("preview unavailable"),
                "CAP-D51: malformed replacement JSON is displayed as a read failure, not an escaped exception");

            saveRate(10); var go = new FakeScope(); go.AsLazy(path, 4);
            saveRate(20); go.Go("0");
            Check(go.ScopeChart.LineDraws == 0 && go.ConfigHint.Text.Contains("header changed")
                && go._deepWindow[0] == null,
                "CAP-D53: a replacement header refuses a Go window before measurement ownership");

            saveRate(10); var trigger = new FakeScope(); trigger.AsLazy(path, 4);
            saveRate(20); bool aligned = trigger.ApplyTrigger(2);
            Check(!aligned && trigger.ScopeChart.LineDraws == 0 && trigger.ConfigHint.Text.Contains("header changed"),
                "CAP-D53: a replacement header refuses a trigger-aligned window");

            saveRate(10); var envelope = new FakeScope(); envelope.AsLazy(path, 4);
            saveRate(20); envelope.Start();
            envelope.Dispatcher.Take()();
            Check(envelope._deepEnvValues == null && envelope._deepEnvPath == null
                && envelope._deepEnvFailMessage != null && envelope._deepEnvFailMessage.Contains("header changed"),
                "CAP-D52: a replacement header cannot publish an envelope under the previous owner");
            // Exercise retirement independently of disk timing; the worker
            // that owns a real source disposes it after observing cancellation.
            var retire = new FakeScope();
            var pending = new CancellationTokenSource();
            CancellationToken pendingToken = pending.Token;
            retire._deepEnvCts = pending; retire._deepEnvRunPath = path;
            retire.Retire();
            Check(pendingToken.IsCancellationRequested && retire._deepEnvCts == null && retire._deepEnvRunPath == null,
                "CAP-D52: retiring a file owner cancels the main envelope token and clears ownership");
            pending.Dispose();

            saveRate(10); var stale = new FakeScope(); stale.AsLazy(path, 4); stale.Start();
            Action staleDelivery = stale.Dispatcher.Take();
            stale.Retire(); stale.ConfigHint.Text = "new owner"; staleDelivery();
            Check(stale._deepEnvValues == null && stale._deepEnvPath == null && stale.ConfigHint.Text == "new owner",
                "CAP-D52: a completed callback cannot publish after retirement even when the path is unchanged");

            saveRate(10); var budget = new FakeScope(); budget.AsLazy(path, 4);
            var oldBudgetCts = new CancellationTokenSource(); CancellationToken oldBudgetToken = oldBudgetCts.Token;
            budget._deepEnvCts = oldBudgetCts; budget._deepEnvRunPath = path;
            budget._deepEnvRunMaxPoints = budget._profile.ScopeMaxPointsPerRender + 1;
            budget.Start();
            Check(oldBudgetToken.IsCancellationRequested && !ReferenceEquals(budget._deepEnvCts, oldBudgetCts),
                "CAP-D52: starting a changed render budget cancels the superseded envelope walk");
            oldBudgetCts.Dispose(); budget.Dispatcher.Take()(); budget.Retire();

            // Force the worker to pause inside Dispose while another thread
            // retires the owner. The hook is inside the source's actual lock;
            // cancellation must not enter its hook until disposal is released.
            saveRate(10); var coordinated = new FakeScope(); coordinated.AsLazy(path, 4);
            using (var disposing = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            using (var retireStarted = new ManualResetEvent(false))
            using (var cancelEntered = new ManualResetEvent(false))
            {
                coordinated.BeforeEnvelopeDispose = delegate { disposing.Set(); release.WaitOne(10000); };
                coordinated.BeforeEnvelopeCancel = delegate { cancelEntered.Set(); };
                coordinated.Start();
                bool workerPaused = disposing.WaitOne(10000);
                bool started = false, overlapped = true, finished = false, cancelReached = false;
                System.Threading.Tasks.Task retirement = null;
                try
                {
                    if (workerPaused)
                    {
                        retirement = System.Threading.Tasks.Task.Run(delegate { retireStarted.Set(); coordinated.Retire(); });
                        started = retireStarted.WaitOne(10000);
                        if (started) overlapped = cancelEntered.WaitOne(100);
                    }
                }
                finally { release.Set(); }
                if (retirement != null) finished = retirement.Wait(10000);
                if (finished) cancelReached = cancelEntered.WaitOne(10000);
                Check(workerPaused && started && !overlapped && finished && cancelReached,
                    "CAP-D52: cancellation and worker disposal cannot overlap across the shared gate");
            }

            saveRate(10); var previous = new FakeScope(); previous.AsLazy(path, 4);
            var previousHeader = previous._loadedBigHeader;
            string doomed = Path.Combine(directory, "snapshot-failed-open.enfcap");
            MakeSparseLargeHeader(doomed); previous.SimulateRemovalDuringOpen = true;
            previous.Open(doomed); previous.SimulateRemovalDuringOpen = false;
            Check(previous._lazyDisplayFailed && previous._loadedBigPath == path
                && ReferenceEquals(previous._loadedBigHeader, previousHeader)
                && previous.ConfigHint.Text.Contains("preview unavailable"),
                "CAP-D51: a failed large open restores the previous owner's header and path");

            // The initial small header selects the full-load path. Replace
            // the path immediately afterward with a large sparse header;
            // the full reader must enforce its own allocation bound.
            string oldSmall = Path.Combine(directory, "snapshot-previous-small.enfcap");
            Save(oldSmall, 42, 43); saveRate(10);
            var bounded = new FakeScope(); bounded.Open(oldSmall);
            CaptureData previousData = bounded._loadedCapture;
            int previousDraws = bounded.ScopeChart.LineDraws;
            bounded.AfterNextOpenHeader = delegate(string p) { MakeSparseLargeHeader(p); };
            bounded.Open(path);
            Check(ReferenceEquals(bounded._loadedCapture, previousData)
                && bounded.ScopeChart.LineDraws == previousDraws
                && bounded.ConfigHint.Text.Contains("sample limit"),
                "CAP-D51: small-to-large replacement is refused before full allocation and preserves the owner");

            // Real worker + callback: replacement is rejected, then reopening
            // the changed file creates a fresh owner that can read it.
            saveRate(20); var newOwner = new FakeScope(); newOwner.AsLazy(path, 4);
            newOwner._loadedCapture.SampleRateHz = 20; newOwner.Start();
            newOwner.Dispatcher.Take()();
            Check(newOwner._deepEnvValues != null && newOwner._deepEnvValues.Length == 2
                && newOwner._deepEnvFailMessage == null,
                "CAP-D52: an explicitly reopened owner accepts the current header and data");
            failed = _failed;
            return _passed;
        }

        // Real extracted file-Zoom/cursor handlers with a fake chart and
        // controlled file views. These cases do not execute WPF or SciChart.
        internal static int RunZoomCases(string directory, out int failed)
        {
            _passed = _failed = 0;
            Array.Clear(ZoomPins, 0, ZoomPins.Length);
            string fullPath = ZoomFile(directory, "zoom-full", 128, 64);
            var full = new FakeScope(); full.ModeCombo.SelectedIndex = 0;
            full._enable[0].IsChecked = true; full._zoomOn = true; full.Open(fullPath);
            Check(full.ScopeZoomChart.LastGapLine == 0 && full.ScopeZoomChart.LastGapSeams != null && full.ScopeZoomChart.LastGapSeams.Length == 1
                && AtSeam(full.ScopeZoomChart.LastGapSeams, 0, 16) && HasNaN(full.ScopeZoomChart.LastGapY)
                && NoFiniteBridge(full.ScopeZoomChart.LastGapX, full.ScopeZoomChart.LastGapY, 10, 16),
                "CAP-D72: the full-file Zoom breaks at the selected file seam");
            Check(full.ScopeZoomChart.LastLine != null && full.ScopeZoomChart.LastLine.Length == 32 && At(full.ScopeZoomChart.LastLine, 0, 48)
                && At(full.ScopeZoomChart.LastLine, 31, 79)
                && full.CaptureTraceHint.Text.Contains("File Zoom: gap-aware preview"),
                "CAP-D72: the Zoom note and samples describe the centred current full view");
            full.FakeWindowSamples = 8; full.Go("100");
            Check(full._deepWindowFileStart == 100 && full.ScopeZoomChart.LastLine != null && full.ScopeZoomChart.LastLine.Length == 8
                && At(full.ScopeZoomChart.LastLine, 0, 100) && At(full.ScopeZoomChart.LastLine, 7, 107)
                && full.CaptureTraceHint.Text.Contains("File Zoom uses the current window"),
                "CAP-D72: a short Go window never zooms earlier samples from the full capture");
            full.FakeWindowSamples = 64; full.Go("32");
            Check(full._deepWindowFileStart == 32 && At(full.ScopeZoomChart.LastLine, 0, 48)
                && full.ScopeZoomChart.LastGapLine == 0 && AtSeam(full.ScopeZoomChart.LastGapSeams, 0, 16),
                "CAP-D72: a larger Go window maps its own global seam into Zoom");
            var triggerValues = new double[128];
            for (int i = 0; i < triggerValues.Length; i++) triggerValues[i] = i < 80 ? -i - 1 : i + 1;
            string triggerPath = Path.Combine(directory, "zoom-trigger.enfcap");
            CaptureFile.Save(triggerPath, new CaptureData { Samples = triggerValues, SampleRateHz = 10,
                SourceType = "zoom-trigger", Gaps = new[] { new CaptureGap(72, 3) }, GapsTotalMissing = 3 });
            var triggered = new FakeScope(); triggered.ModeCombo.SelectedIndex = 1;
            triggered.FakeWindowSamples = 64; triggered._enable[0].IsChecked = true;
            triggered._zoomOn = true; triggered.Open(triggerPath);
            Check(triggered._deepWindowFileStart == 48 && Math.Abs(triggered._lastWindowT0 + 3.2) < 1e-12
                && At(triggered.ScopeZoomChart.LastLine, 0, -65) && AtSeam(triggered.ScopeZoomChart.LastGapSeams, 0, 8),
                "CAP-D72: full-file trigger alignment zooms its selected view and its own seam");
            triggered.ToggleTimeCursors(true); triggered.MoveTimeCursors(-1.6, -0.6);
            Check(triggered.ScopeZoomChart.LastLine != null && triggered.ScopeZoomChart.LastLine.Length == 11 && At(triggered.ScopeZoomChart.LastLine, 0, -65)
                && AtSeam(triggered.ScopeZoomChart.LastGapSeams, 0, 8),
                "CAP-D72: full-file trigger cursor times map through the negative view origin");
            string shortPath = Path.Combine(directory, "zoom-short.enfcap"); Save(shortPath, 1, 2, 3, 4);
            var shortFile = new FakeScope(); shortFile.ModeCombo.SelectedIndex = 0;
            shortFile._enable[0].IsChecked = true; shortFile._zoomOn = true; shortFile.Open(shortPath);
            Check(shortFile.ScopeZoomChart.LastLine != null && shortFile.ScopeZoomChart.LastLine.Length == 4
                && At(shortFile.ScopeZoomChart.LastLine, 0, 1) && At(shortFile.ScopeZoomChart.LastLine, 3, 4),
                "CAP-D72: a small file shows its own valid two-or-more-sample Zoom");

            string lazyPath = ZoomFile(directory, "zoom-lazy", 128, 96);
            var lazy = new FakeScope(); lazy.AsLazy(lazyPath, 128);
            lazy._loadedCapture.Gaps = new[] { new CaptureGap(96, 3) }; lazy._loadedCapture.GapsTotalMissing = 3;
            lazy._activeSampleRate = 10; lazy._enable[0].IsChecked = true; lazy._zoomOn = true;
            lazy.FakeWindowSamples = 64; lazy.Go("64");
            Check(lazy._deepWindowFileStart == 64 && At(lazy.ScopeZoomChart.LastLine, 0, 80)
                && AtSeam(lazy.ScopeZoomChart.LastGapSeams, 0, 16)
                && lazy.ConfigHint.Text.Contains("checksum not verified"),
                "CAP-D73: lazy Go maps the selected window's global seam and retains the checksum caveat");
            Check(lazy.ApplyTrigger(96) && lazy._deepWindowFileStart == 64
                && Math.Abs(lazy._lastWindowT0 + 3.2) < 1e-12
                && At(lazy.ScopeZoomChart.LastLine, 0, 80) && AtSeam(lazy.ScopeZoomChart.LastGapSeams, 0, 16),
                "CAP-D73: lazy trigger Zoom uses the triggered window's origin and ledger");
            lazy._deepWindowFullRate = false; lazy._deepBuffer[0].Set(Values(64)); lazy.Zoom();
            Check(lazy.ScopeZoomChart.LastLine == null && lazy.CaptureTraceHint.Text.Contains("Go for a sparse preview"),
                "CAP-D73: a sparse preview cannot reuse the earlier live ring or Zoom plot");
            lazy._deepWindowFullRate = true; lazy._loadedCapture.GapsTruncated = true; lazy.Zoom();
            Check(lazy.ScopeZoomChart.LastLine == null && lazy.CaptureTraceHint.Text.Contains("truncated"),
                "CAP-D73: an incomplete lazy ledger refuses and clears Zoom with a persistent reason");
            lazy._loadedCapture.GapsTruncated = false; lazy._loadedCapture.Recovered = true; lazy.Zoom();
            Check(lazy.ScopeZoomChart.LastLine == null && lazy.CaptureTraceHint.Text.Contains("checksum-unverified"),
                "CAP-D73: a recovered ledger cannot silently draw a file Zoom");
            lazy._loadedCapture.Recovered = false; lazy._deepWindowFileStart = 100; lazy.Zoom();
            Check(lazy.ScopeZoomChart.LastLine == null && lazy.CaptureTraceHint.Text.Contains("outside its capture"),
                "CAP-D73: a stale file-window extent is refused before plotting");

            var nanValues = Values(64); nanValues[32] = double.NaN;
            string nanPath = Path.Combine(directory, "zoom-nan.enfcap"); Save(nanPath, nanValues);
            var nan = new FakeScope(); nan.ModeCombo.SelectedIndex = 0;
            nan._enable[0].IsChecked = true; nan._zoomOn = true; nan.Open(nanPath);
            Check(nan.ScopeZoomChart.LastGapLine == 0 && HasNaN(nan.ScopeZoomChart.LastGapY)
                && NoFiniteBridge(nan.ScopeZoomChart.LastGapX, nan.ScopeZoomChart.LastGapY, 10, 16),
                "CAP-D74: a non-finite source value breaks file Zoom even with an empty ledger");
            var infValues = Values(64); infValues[29] = double.PositiveInfinity; infValues[31] = double.NegativeInfinity;
            string infPath = Path.Combine(directory, "zoom-infinity.enfcap"); Save(infPath, infValues);
            var inf = new FakeScope(); inf.ModeCombo.SelectedIndex = 0;
            inf._enable[0].IsChecked = true; inf._zoomOn = true; inf.Open(infPath);
            Check(inf.ScopeZoomChart.LastGapLine == 0 && CountNaN(inf.ScopeZoomChart.LastGapY) >= 8
                && !HasInfinity(inf.ScopeZoomChart.LastGapY),
                "CAP-D74: both signs of infinity become chart gaps, never finite bridging points");
            string edgePath = ZoomFile(directory, "zoom-edge", 64, 16);
            var edge = new FakeScope(); edge.ModeCombo.SelectedIndex = 0;
            edge._enable[0].IsChecked = true; edge._zoomOn = true; edge.Open(edgePath);
            Check(edge.ScopeZoomChart.GapAwareDraws == 0 && At(edge.ScopeZoomChart.LastLine, 0, 16),
                "CAP-D74: a seam at the selected first sample is not an internal seam");
            string coarsePath = ZoomFile(directory, "zoom-coarse", 65536, 28675);
            var coarse = new FakeScope(); coarse.ModeCombo.SelectedIndex = 0;
            coarse._enable[0].IsChecked = true; coarse._zoomOn = true; coarse.Open(coarsePath);
            Check(coarse.ScopeZoomChart.LastGapY != null && coarse.ScopeZoomChart.LastGapY.Length <= 16384
                && coarse.CaptureTraceHint.Text.Contains("1 coarse bucket(s) hidden")
                && NoFiniteBridge(coarse.ScopeZoomChart.LastGapX, coarse.ScopeZoomChart.LastGapY, 10, 3),
                "CAP-D74: an internal coarse-bucket seam is hidden under the bounded chart handoff");
            Check(coarse.ScopeZoomChart.LastLine != null && coarse.ScopeZoomChart.LastLine.Length == 8192 && At(coarse.ScopeZoomChart.LastLine, 0, 28672),
                "CAP-D74: projection does not replace the selected source samples");

            var largeData = Values(2000001);
            var limit = new FakeScope(); limit._enable[0].IsChecked = true; limit._zoomOn = true;
            limit._loadedCapture = new CaptureData { Samples = largeData, SampleRateHz = 10, SourceType = "large-zoom" };
            limit._deepWindow[0] = largeData; limit._deepWindowFullRate = true; limit._deepWindowFileStart = 0;
            limit._deepWindowFileSamples = largeData; limit._deepWindowFileRate = 10;
            limit._activeSampleRate = 10; limit._lastWindowT0 = 0;
            limit.CursorsVerticalCheck.IsChecked = true; limit._cursorTimeA = 0; limit._cursorTimeB = 200000;
            double[] sentinel = { 123 }; limit._zoomScratch = sentinel; limit.ScopeZoomChart.LastLine = new[] { 999.0 };
            limit.Zoom();
            Check(limit._zoomScratch == null && limit.ScopeZoomChart.LastLine == null
                && limit.CaptureTraceHint.Text.Contains("Select at most 2,000,000"),
                "CAP-D75: over-limit file Zoom refuses without allocation and releases stale scratch and plot");
            limit._cursorTimeB = 199999.9; limit.Zoom();
            Check(limit._zoomScratch.Length == 2000000 && limit.ScopeZoomChart.LastLine != null && limit.ScopeZoomChart.LastLine.Length == 2000000
                && At(limit.ScopeZoomChart.LastLine, 1999999, 1999999),
                "CAP-D75: the existing two-million-sample file-window ceiling remains usable");
            limit._loadedCapture.GapsTruncated = true; limit._zoomScratch = sentinel; limit.Zoom();
            Check(limit._zoomScratch == null && limit.ScopeZoomChart.LastLine == null
                && limit.CaptureTraceHint.Text.Contains("truncated"),
                "CAP-D75: invalid ledger refuses before allocation and releases stale scratch");
            limit._loadedCapture.GapsTruncated = false; limit._cursorTimeA = double.NaN; limit._zoomScratch = sentinel; limit.Zoom();
            Check(limit._zoomScratch == null && limit.ScopeZoomChart.LastLine == null
                && limit.CaptureTraceHint.Text.Contains("Cursor times must be finite"),
                "CAP-D75: a malformed cursor refuses before allocation or unchecked conversion and releases scratch");

            string cleanPath = ZoomFile(directory, "zoom-clean", 128, -1);
            var controls = new FakeScope(); controls.ModeCombo.SelectedIndex = 0;
            controls._enable[0].IsChecked = true; controls.Open(cleanPath);
            Check(controls.ScopeZoomChart.LastLine == null, "CAP-D76: disabled Zoom has no file plot");
            controls.ToggleZoom();
            Check(controls.ScopeZoomChart.LastLine != null && At(controls.ScopeZoomChart.LastLine, 0, 48)
                && controls.CaptureTraceHint.Text.Contains("current window"),
                "CAP-D76: enabling Zoom on a stopped file draws immediately");
            controls.ToggleTimeCursors(true); controls.MoveTimeCursors(4, 5);
            Check(controls.ScopeZoomChart.LastLine != null && controls.ScopeZoomChart.LastLine.Length == 11 && At(controls.ScopeZoomChart.LastLine, 0, 40)
                && At(controls.ScopeZoomChart.LastLine, 10, 50),
                "CAP-D76: moving file A/B immediately redraws exactly the selected sample span");
            controls.MoveTimeCursors(4, 4);
            Check(controls.ScopeZoomChart.LastLine == null && controls.CaptureTraceHint.Text.Contains("fewer than two"),
                "CAP-D76: coincident cursors clear the stale file Zoom and name the reason");
            controls.MoveTimeCursors(4, 5);
            Check(controls.ScopeZoomChart.LastLine != null && At(controls.ScopeZoomChart.LastLine, 0, 40),
                "CAP-D76: a later valid cursor move recovers from refusal");
            controls.ToggleTimeCursors(false);
            Check(controls.ScopeZoomChart.LastLine != null && controls.ScopeZoomChart.LastLine.Length == 32 && At(controls.ScopeZoomChart.LastLine, 0, 48),
                "CAP-D76: disabling time cursors immediately restores the centred file selection");
            controls.ToggleZoom();
            Check(controls.ScopeZoomChart.LastLine == null && controls._zoomTraceNote == null
                && !controls.CaptureTraceHint.Text.Contains("File Zoom"),
                "CAP-D76: disabling Zoom detaches its line and retires only its warning");
            controls.ToggleZoom();
            controls._sources[0] = new object(); // stopped, previously acquired CH1
            controls.SetEnabled(0, false);
            Check(controls.ScopeZoomChart.LastLine == null && controls.CaptureTraceHint.Text.Contains("Enable CH1"),
                "CAP-D76: hiding the file channel immediately clears its Zoom with a reason");
            controls.SetEnabled(0, true);
            Check(controls.ScopeZoomChart.LastLine != null && At(controls.ScopeZoomChart.LastLine, 0, 48),
                "CAP-D76: enabling the file channel restores its current Zoom");
            controls.SetModeForZoom(1);
            Check(controls.ScopeZoomChart.LastLine == null && controls.CaptureTraceHint.Text.Contains("Y-T"),
                "CAP-D76: an X-Y display cannot retain or reinterpret a Y-T file Zoom");
            controls.SetModeForZoom(0);
            Check(controls.ScopeZoomChart.LastLine != null && At(controls.ScopeZoomChart.LastLine, 0, 48),
                "CAP-D76: returning to Y-T can redraw the retained file window");
            controls.Clear();
            Check(controls.ScopeZoomChart.LastLine == null && controls._zoomTraceNote == null
                && controls.CaptureTraceHint.Text == "",
                "CAP-D76: Clear retires a visible file Zoom and its warning");

            var cold = new FakeScope(); cold.ModeCombo.SelectedIndex = 0;
            cold._enable[0].IsChecked = true; cold._zoomOn = true; cold.Open(fullPath);
            Check(cold._sources[0] == null && cold._sources[1] == null
                && At(cold.ScopeZoomChart.LastLine, 0, 48) && cold.ScopeZoomChart.LastGapLine == 0,
                "CAP-D77: a file opened before any acquisition does not need a live source");
            var staleChannel = new FakeScope(); staleChannel.ModeCombo.SelectedIndex = 0;
            staleChannel._sources[1] = new object(); staleChannel._enable[0].IsChecked = true;
            staleChannel._zoomOn = true; staleChannel.Open(fullPath);
            Check(At(staleChannel.ScopeZoomChart.LastLine, 0, 48) && staleChannel.ScopeZoomChart.LastGapLine == 0,
                "CAP-D77: a previously acquired CH2 cannot steal a new CH1 file Zoom");
            var keeper = new FakeScope(); keeper.ModeCombo.SelectedIndex = 0;
            keeper._enable[0].IsChecked = true; keeper._zoomOn = true; keeper.Open(fullPath);
            double[] oldLine = keeper.ScopeZoomChart.LastLine; string oldNote = keeper._zoomTraceNote;
            keeper.Open(Path.Combine(directory, "missing-owner.enfcap"));
            Check(object.ReferenceEquals(keeper.ScopeZoomChart.LastLine, oldLine) && keeper._zoomTraceNote == oldNote
                && keeper.ConfigHint.Text.Contains("Could not open capture"),
                "CAP-D77: a failed new file open preserves the previous Zoom and its own note");
            keeper.BeginLive();
            Check(keeper._loadedCapture == null && keeper._zoomTraceNote == null && keeper.ScopeZoomChart.LastLine == null,
                "CAP-D77: a successful live owner clears the former file Zoom");
            var live = new FakeScope(); live._running = true; live._activeSampleRate = 10;
            live._enable[1].IsChecked = true; live._sources[1] = new object();
            live._deepBuffer[1].Set(Values(64)); live.ToggleZoom();
            Check(live.ScopeZoomChart.LastLine != null && At(live.ScopeZoomChart.LastLine, 0, 16)
                && live._zoomTraceNote == null,
                "CAP-D77: live Zoom still uses its enabled channel's rolling buffer");
            live._enable[0].IsChecked = true; live._enable[1].IsChecked = false; live.Zoom();
            Check(At(live.ScopeZoomChart.LastLine, 0, 16) && live._zoomTraceNote == null,
                "CAP-D77: live channel selection still follows acquired sources, not file checkboxes");
            var ab = new FakeScope(); ab.AsLazy(lazyPath, 128); ab._activeSampleRate = 10;
            ab._loadedCapture.Gaps = new[] { new CaptureGap(96, 3) }; ab._loadedCapture.GapsTotalMissing = 3;
            ab._enable[0].IsChecked = true; ab._zoomOn = true; ab.FakeWindowSamples = 64;
            bool aligned = ab.ApplyTrigger(96); ab.ToggleTimeCursors(true); ab.MoveTimeCursors(-1.6, -0.6);
            Check(aligned && ab.ScopeZoomChart.LastLine != null && ab.ScopeZoomChart.LastLine.Length == 11 && At(ab.ScopeZoomChart.LastLine, 0, 80)
                && At(ab.ScopeZoomChart.LastLine, 10, 90),
                "CAP-D77: cursor times on a negative triggered axis select the same retained-file indices");
            var bounded = new FakeScope(); bounded.ModeCombo.SelectedIndex = 0;
            bounded._enable[0].IsChecked = true; bounded._zoomOn = true; bounded.Open(fullPath);
            bounded._loadedCapture.GapsTruncated = true; bounded.Zoom();
            Check(bounded.ScopeZoomChart.LastLine == null && bounded.CaptureTraceHint.Text.Contains("Primary file Y-T trace")
                && bounded.CaptureTraceHint.Text.Contains("File Zoom unavailable"),
                "CAP-D77: Zoom refusal cannot erase the independently visible main-trace warning");
            failed = _failed;
            return _passed;
        }

        private static string ZoomFile(string directory, string name, int count, int seam)
        {
            string path = Path.Combine(directory, name + ".enfcap");
            var data = new CaptureData { Samples = Values(count), SampleRateHz = 10,
                SourceType = "synthetic-zoom", CreatedUtc = DateTime.UtcNow };
            if (seam > 0) { data.Gaps = new[] { new CaptureGap(seam, 3) }; data.GapsTotalMissing = 3; }
            CaptureFile.Save(path, data);
            return path;
        }
        private static double[] Values(int count)
        { var values = new double[count]; for (int i = 0; i < count; i++) values[i] = i; return values; }
        private static bool At(double[] values, int index, double expected)
        { return values != null && index >= 0 && index < values.Length && values[index] == expected; }
        private static bool AtSeam(int[] values, int index, int expected)
        { return values != null && index >= 0 && index < values.Length && values[index] == expected; }
        private static int CountNaN(double[] values)
        { int n = 0; if (values != null) foreach (double x in values) if (double.IsNaN(x)) n++; return n; }
        private static bool HasInfinity(double[] values)
        { if (values == null) return false; foreach (double x in values) if (double.IsInfinity(x)) return true; return false; }
        private static bool NoFiniteBridge(double[] x, double[] y, double fs, int seam)
        {
            if (x == null || y == null || x.Length != y.Length) return false;
            bool have = false; double previous = 0, cut = seam / fs;
            for (int i = 0; i < x.Length; i++)
            {
                if (double.IsNaN(y[i])) { have = false; continue; }
                if (double.IsInfinity(y[i]) || double.IsNaN(x[i]) || double.IsInfinity(x[i])) return false;
                if (have && previous < cut && x[i] >= cut) return false;
                previous = x[i]; have = true;
            }
            return true;
        }

        // File and control doubles around the actual extracted handlers.
        internal static int RunTraceCases(string directory, out int failed)
        {
            _passed = _failed = 0;
            Array.Clear(TracePins, 0, TracePins.Length);
            string file = Path.Combine(directory, "trace-seamed.enfcap");
            CaptureFile.Save(file, new CaptureData { Samples = new[] { 0.0, 1, 2, 3, 4, 5, 6, 7 },
                SampleRateHz = 10, SourceType = "trace-fixture", CreatedUtc = DateTime.UtcNow,
                Gaps = new[] { new CaptureGap(4, 3) }, GapsTotalMissing = 3 });
            var scope = new FakeScope(); scope.ModeCombo.SelectedIndex = 0; scope.Open(file);
            Check(scope.ScopeChart.LastGapLine == 0 && scope.ScopeChart.LastGapSeams.Length == 1
                && scope.ScopeChart.LastGapSeams[0] == 4 && HasNaN(scope.ScopeChart.LastGapY),
                "CAP-D67: full file display passes its declared seam to the bounded chart projection");
            Check(scope.CaptureTraceHint.Text.Contains("gap-aware preview") && scope.CaptureTraceHint.Text.Contains("cursor readout unavailable")
                && scope.CaptureTraceHint.Text.Contains("X-Y/persistence, Math and meter are not seam-aware"),
                "CAP-D67: the dedicated warning retains display and analysis limitations after open");
            Check(scope._deepWindowFullRate && scope._deepWindowFileStart == 0 && scope._deepWindow[0].Length == 8
                && scope._deepWindow[0][4] == 4 && scope.MathInput == scope._deepWindow[0],
                "CAP-D67: gap projection never replaces the full-rate measurement or math input");

            string clean = Path.Combine(directory, "trace-clean.enfcap");
            Save(clean, 1, 2, 3, 4);
            var cleanScope = new FakeScope(); cleanScope.ModeCombo.SelectedIndex = 0; cleanScope.Open(clean);
            Check(cleanScope.ScopeChart.LineDraws == 1 && cleanScope.ScopeChart.GapAwareDraws == 0
                && cleanScope._fileTraceNote == null && cleanScope.ScopeChart.LastLine[1] == 2,
                "CAP-D67: finite unseamed file views retain the previous static chart path");
            string hole = Path.Combine(directory, "trace-nonfinite.enfcap");
            Save(hole, 1, double.NaN, 3, 4);
            var nonfinite = new FakeScope(); nonfinite.ModeCombo.SelectedIndex = 0; nonfinite.Open(hole);
            Check(nonfinite.ScopeChart.LastGapLine == 0 && HasNaN(nonfinite.ScopeChart.LastGapY)
                && nonfinite.CaptureTraceHint.Text.Contains("gap-aware preview"),
                "CAP-D67: an unseamed file containing a non-finite sample still takes the gap-aware path");
            var truncated = new FakeScope(); truncated.ModeCombo.SelectedIndex = 0;
            truncated._loadedCapture = new CaptureData { Samples = new[] { 1.0, 2, 3 }, SampleRateHz = 10,
                SourceType = "truncated", GapsTruncated = true, GapsTotalMissing = 1 };
            truncated._loadedFileName = "truncated"; truncated.DisplayFull();
            Check(truncated.ScopeChart.Clear0Count > 0 && truncated.ScopeChart.LastLine == null
                && truncated.CaptureTraceHint.Text.Contains("Primary file trace unavailable")
                && truncated.CaptureTraceHint.Text.Contains("truncated"),
                "CAP-D67: incomplete ledger refuses the primary line instead of drawing a continuous trace");

            scope.Go("not-a-number");
            Check(scope.ConfigHint.Text.Contains("enter an index") && scope.ScopeChart.LastGapLine == 0
                && scope.CaptureTraceHint.Visibility == Visibility.Visible
                && scope.CaptureTraceHint.Text.Contains("gap-aware preview"),
                "CAP-D68: invalid Go keeps the old gap trace and its independent warning");
            scope.Open(Path.Combine(directory, "missing-file.enfcap"));
            Check(scope.ConfigHint.Text.Contains("Could not open capture") && scope.ScopeChart.LastGapLine == 0
                && scope.CaptureTraceHint.Text.Contains("gap-aware preview"),
                "CAP-D68: a failed new open preserves the previous owner and its warning");
            scope.FakeWindowSamples = 4; scope.Go("2");
            Check(scope.ScopeChart.LastGapLine == 0 && scope.ScopeChart.LastGapSeams.Length == 1
                && scope.ScopeChart.LastGapSeams[0] == 2 && scope.ScopeChart.LastLineT0 == 0
                && HasNaN(scope.ScopeChart.LastGapY),
                "CAP-D68: Go maps a file seam into the local zero-origin window");
            Check(scope._deepWindowFileStart == 2 && scope._deepWindow[0][0] == 2
                && scope.CaptureTraceHint.Text.Contains("gap-aware preview"),
                "CAP-D68: Go keeps retained origin, raw samples and warning after projection");
            int previousSafeDraws = scope.ScopeChart.GapAwareDraws;
            scope.Go("4");
            Check(scope.ScopeChart.GapAwareDraws == previousSafeDraws && scope.ScopeChart.LastLine[0] == 4
                && scope._fileTraceNote == null && !scope.CaptureTraceHint.Text.Contains("gap-aware preview"),
                "CAP-D68: a seam at the first sample is not incorrectly internal and the old notice is retired");
            var lazy = new FakeScope(); lazy.AsLazy(file, 8); lazy._loadedCapture.Gaps = new[] { new CaptureGap(4, 3) };
            lazy._loadedCapture.GapsTotalMissing = 3; lazy.FakeWindowSamples = 4;
            bool landed = lazy.ApplyTrigger(4);
            Check(landed && lazy.ScopeChart.LastGapLine == 0 && lazy.ScopeChart.LastGapSeams[0] == 2
                && Math.Abs(lazy.ScopeChart.LastLineT0 + 0.2) < 1e-12,
                "CAP-D68: lazy trigger-window rendering maps its seam and keeps the trigger-centered origin");
            Check(lazy._deepWindowFileStart == 2 && lazy.ConfigHint.Text.Contains("checksum not verified")
                && lazy.CaptureTraceHint.Text.Contains("gap-aware preview"),
                "CAP-D68: the lazy trigger window remains checksum-unverified and names its display limit");
            double[] previousWindow = lazy._deepWindow[0];
            lazy._loadedBigPath = Path.Combine(directory, "missing-lazy.enfcap");
            lazy.Go("2");
            Check(lazy.ConfigHint.Text.Contains("Go to sample failed") && object.ReferenceEquals(lazy._deepWindow[0], previousWindow)
                && lazy.CaptureTraceHint.Text.Contains("gap-aware preview"),
                "CAP-D68: failed lazy Go retains the old window and persistent trace warning");
            bool missingTrigger = lazy.ApplyTrigger(4);
            Check(!missingTrigger && lazy.ConfigHint.Text.Contains("Trigger window unavailable")
                && object.ReferenceEquals(lazy._deepWindow[0], previousWindow)
                && lazy.CaptureTraceHint.Text.Contains("gap-aware preview"),
                "CAP-D68: failed lazy trigger read retains the old window and warning");
            lazy._loadedBigPath = file;
            lazy._loadedCapture.GapsTruncated = true; lazy.Go("2");
            Check(lazy.ScopeChart.Clear0Count > 0 && lazy.CaptureTraceHint.Text.Contains("Primary file trace unavailable")
                && lazy.CaptureTraceHint.Text.Contains("truncated"),
                "CAP-D68: a lazy Go with an incomplete ledger refuses to draw a false continuous line");
            string zoomFile = Path.Combine(directory, "trace-zoom.enfcap");
            var zoomSamples = new double[64]; for (int i = 0; i < 64; i++) zoomSamples[i] = i;
            CaptureFile.Save(zoomFile, new CaptureData { Samples = zoomSamples, SampleRateHz = 64,
                SourceType = "zoom-fixture", CreatedUtc = DateTime.UtcNow,
                Gaps = new[] { new CaptureGap(32, 3) }, GapsTotalMissing = 3 });
            var zoomScope = new FakeScope(); zoomScope.ModeCombo.SelectedIndex = 0;
            zoomScope._enable[0].IsChecked = true; zoomScope.Open(zoomFile); zoomScope.FakeWindowSamples = 4;
            zoomScope.Go("40");
            Check(zoomScope._fileTraceNote == null && zoomScope.CaptureTraceHint.Text == "",
                "CAP-D68: a clean Go window without Zoom does not claim an internal seam");
            zoomScope.ToggleZoom();
            Check(zoomScope.ScopeZoomChart.LastLine != null && zoomScope.ScopeZoomChart.LastLine.Length == 4
                && zoomScope.ScopeZoomChart.LastLine[0] == 40
                && zoomScope.CaptureTraceHint.Text.Contains("File Zoom uses the current window")
                && zoomScope.CaptureTraceHint.Visibility == Visibility.Visible,
                "CAP-D68: Zoom stays in the clean Go window and names its declared-gap limit");
            zoomScope.ToggleZoom();
            Check(zoomScope.CaptureTraceHint.Text == "" && zoomScope.CaptureTraceHint.Visibility == Visibility.Collapsed,
                "CAP-D68: disabling Zoom removes only its no-longer-applicable warning");
            scope.BeginLive();
            Check(scope._fileTraceNote == null && scope._loadedCapture == null,
                "CAP-D68: a successful live owner clears the previous file-display note");

            var reference = new FakeScope(); reference.ModeCombo.SelectedIndex = 0; reference.Reference(file);
            reference.Dispatcher.Take()();
            Check(reference.ScopeChart.LastGapLine == 4 && reference.ScopeChart.LastGapSeams.Length == 1
                && reference.ScopeChart.LastGapSeams[0] == 4 && HasNaN(reference.ScopeChart.LastGapY),
                "CAP-D69: the full-rate reference uses its own seam ledger for line four");
            Check(reference._refDisplayNote != null && reference.CaptureTraceHint.Text.Contains("Reference Y-T: gap-aware preview")
                && reference._refSeams[0] == 4,
                "CAP-D69: reference display limitations survive the asynchronous delivery");
            string alignedFile = Path.Combine(directory, "trace-aligned-ref.enfcap");
            CaptureFile.Save(alignedFile, new CaptureData { Samples = new[] { -1.0, -1, -1, -1, 1, 2, 3, 4 },
                SampleRateHz = 10, SourceType = "reference", CreatedUtc = DateTime.UtcNow,
                Gaps = new[] { new CaptureGap(5, 2) }, GapsTotalMissing = 2 });
            var aligned = new FakeScope(); aligned.ModeCombo.SelectedIndex = 1; aligned._triggerMode = true;
            aligned.FakeWindowSamples = 4; aligned.Reference(alignedFile); aligned.Dispatcher.Take()();
            Check(aligned.TriggerBuilds == 1 && aligned.ScopeChart.LastGapLine == 4
                && aligned.ScopeChart.LastGapSeams.Length == 1 && aligned.ScopeChart.LastGapSeams[0] == 3
                && Math.Abs(aligned.ScopeChart.LastLineT0 + 0.2) < 1e-12,
                "CAP-D69: trigger-aligned reference slices map their own seam and local time origin");
            var sparse = new FakeScope(); sparse.ModeCombo.SelectedIndex = 1;
            sparse._refSamples = new[] { 1.0, 3 }; sparse._refIndices = new long[] { 2, 7 }; sparse._refFs = 10;
            sparse.RedrawReference();
            Check(sparse.TriggerBuilds == 0 && sparse.ScopeChart.LastX[0] == 0.2 && sparse.ScopeChart.LastX[1] == 0.7
                && sparse.CaptureTraceHint.Text.Contains("Sparse reference may bridge"),
                "CAP-D69: sparse references stay unaligned and explicitly disclose unprotected gaps");
            aligned.ModeCombo.SelectedIndex = 0; aligned._refSeams = new[] { 5, 3 }; aligned.RedrawReference();
            Check(aligned.ScopeChart.Clear4Count > 0 && aligned._refDisplayNote != null
                && aligned._refDisplayNote.Contains("unavailable"),
                "CAP-D69: an invalid reference seam list clears the line with a reason");
            var both = new FakeScope(); both.ModeCombo.SelectedIndex = 0; both.Open(file); both.Reference(file);
            both.Dispatcher.Take()();
            Check(both.CaptureTraceHint.Text.Contains("Primary file Y-T trace:")
                && both.CaptureTraceHint.Text.Contains("Reference Y-T: gap-aware preview"),
                "CAP-D69: simultaneous file and reference limitations appear together");
            var emptied = new FakeScope(); emptied.ModeCombo.SelectedIndex = 0; emptied.Open(file); emptied.Reference(file);
            emptied.Dispatcher.Take()();
            string emptyFile = Path.Combine(directory, "trace-empty.enfcap"); Save(emptyFile);
            emptied.Open(emptyFile);
            Check(emptied._refSamples != null && emptied._refDisplayNote == null && emptied._fileTraceNote == null
                && emptied.CaptureTraceHint.Text == "" && emptied.CaptureTraceHint.Visibility == Visibility.Collapsed,
                "CAP-D69: opening an empty capture clears warnings for both detached lines");
            both.Reference(file);
            Check(both.CaptureTraceHint.Text.Contains("Primary file Y-T trace:")
                && !both.CaptureTraceHint.Text.Contains("Reference Y-T: gap-aware preview")
                && both.CaptureTraceHint.Visibility == Visibility.Visible,
                "CAP-D69: removing the reference keeps the still-visible primary warning");
            both.Clear();
            Check(both.CaptureTraceHint.Text == "" && both.CaptureTraceHint.Visibility == Visibility.Collapsed,
                "CAP-D69: Clear hides the independent warning only after both owners are retired");
            reference.Reference(file); // a second click removes this reference
            Check(reference._refDisplayNote == null && reference._refSamples == null,
                "CAP-D69: removing a reference clears its display warning");
            sparse.Clear();
            Check(sparse._refDisplayNote == null && sparse._fileTraceNote == null,
                "CAP-D69: Clear retires file and reference display notes");
            failed = _failed;
            return _passed;
        }

        private static bool HasNaN(double[] values)
        {
            if (values == null) return false;
            foreach (double value in values) if (double.IsNaN(value)) return true;
            return false;
        }

        internal static int Run(string directory, out int failed)
        {
            _passed = _failed = 0;
            string path = Path.Combine(directory, "scope-same-path.enfcap");
            Save(path, 1, 2, 3, 4);
            var scope = new FakeScope();
            scope.AsLazy(path, 4);
            scope._lazyScanPath = path; scope._lazyScanCount = 4; scope._lazyScanFingerprint = "old";
            scope._lazyScanRunPath = path; scope._lazyScanRunCount = 4; scope._lazyScanRunFingerprint = "old";
            scope._lazyScanCts = new CancellationTokenSource();
            scope._deepEnvPath = path; scope._deepEnvValues = new[] { 123.0 }; scope._deepEnvIndices = new long[] { 0 };
            scope._deepEnvFailPath = path; scope._deepEnvRunPath = path;
            int oldEnvGeneration = scope._deepEnvGeneration;
            int oldScanGeneration = scope._lazyScanGeneration;
            int oldDeepGeneration = scope._deepGeneration;
            scope.Open(path);
            Check(scope._loadedCapture != null && scope._loadedCapture.Samples.Length == 4,
                "CAP-D23: the same-path open installs the newly read capture");
            Check(scope._lazyScanPath == null && scope._lazyScanRunPath == null && scope._lazyScanCts == null
                && scope._lazyScanGeneration == oldScanGeneration + 1,
                "CAP-D23: open retires the old trigger cache and in-flight scan");
            Check(scope._deepEnvPath == null && scope._deepEnvValues == null && scope._deepEnvIndices == null
                && scope._deepEnvFailPath == null && scope._deepEnvRunPath == null
                && scope._deepEnvGeneration == oldEnvGeneration + 1,
                "CAP-D23: same-path reopen retires envelope, failure and worker ownership");
            Check(scope._deepGeneration == oldDeepGeneration + 1,
                "CAP-D23: old asynchronous DeepMeasure delivery becomes stale");
            scope._deepEnvPath = path;
            scope.Open(path, false);
            Check(scope._deepEnvPath == path, "CAP-D23: cancelling the dialog leaves the current owner intact");
            scope.Open(Path.Combine(directory, "not-present.enfcap"));
            Check(scope._deepEnvPath == path && scope.ConfigHint.Text.Contains("Could not open"),
                "CAP-D23: a failed open does not invalidate the current owner");
            scope.Retire();
            scope.AsLazy(path, 4);
            scope.Start();
            Action oldDelivery = scope.Dispatcher.Take();
            Save(path, 9, 8, 7, 6); // same name, changed content before the old callback runs
            scope.Open(path);
            oldDelivery();
            Check(scope._deepEnvValues == null && scope._deepEnvPath == null && scope.RedrawCount == 0,
                "CAP-D23: delayed work from before reopen cannot install or draw its old snapshot");
            scope.AsLazy(path, 4);
            scope._deepWindowFullRate = false; // this helper simulates entering a fresh lazy preview
            scope.Start();
            scope.Dispatcher.Take()();
            Check(scope._deepEnvPath == path && scope._deepEnvValues != null && scope._deepEnvValues[0] == 9
                && scope.RedrawCount == 1,
                "CAP-D23: the current owner's checksum-checked pass can land");
            Check(scope.ConfigHint.Text.Contains("largest |sample| per bucket")
                && scope.ConfigHint.Text.Contains("verified when read") && !scope.ConfigHint.Text.Contains("true extremes"),
                "CAP-D24: the displayed envelope describes one maximum-absolute sample per bucket");
            scope.Retire();
            scope.AsLazy(path, 4);
            scope.Start();
            Action liveDelivery = scope.Dispatcher.Take();
            scope._running = true;
            liveDelivery();
            Check(scope._deepEnvPath == null && scope._deepEnvRunPath == null && scope.RedrawCount == 1,
                "CAP-D23: a late file delivery cannot redraw over a live run");
            scope._running = false;
            scope.Retire();
            scope.AsLazy(path, 4);
            scope.Start();
            Action oldBudget = scope.Dispatcher.Take();
            scope._profile.ScopeMaxPointsPerRender = 4;
            oldBudget();
            Check(scope._deepEnvPath == null && scope._deepEnvRunPath == null && scope.RedrawCount == 1,
                "CAP-D23: a changed render budget rejects the old delivery without leaving it running");

            scope.Retire();
            Save(path, 1, 2, 3, 4);
            ChangeChecksumFunction(path);
            scope.AsLazy(path, 4); scope._profile.ScopeMaxPointsPerRender = 2;
            scope.Display();
            Check(scope.ConfigHint.Text.Contains("aliased") && scope.ScopeChart.Draws > 0,
                "CAP-D24: a structurally readable placeholder is explicitly aliased");
            scope._refTriggerNote = "synthetic reference refusal"; // another reference failed while the worker ran
            scope.Dispatcher.Take()();
            Check(scope.ConfigHint.Text.Contains("unknown checksum function")
                && scope.ConfigHint.Text.Contains("unverified preview")
                && !scope.ConfigHint.Text.Contains("checksum mismatch"),
                "CAP-D24: the completed failure immediately names the actual algorithm error");
            Check(scope.ConfigHint.Text.Contains("synthetic reference refusal"),
                "CAP-D36: a failed envelope callback preserves the current reference warning");
            scope._refTriggerNote = null;
            Check(scope._deepEnvFailPath == path && scope._deepEnvFailMessage != null && scope._deepEnvFailMessage.Contains("badxxxx"),
                "CAP-D24: the actual reason is cached with this open and budget");
            scope.Display();
            Check(scope.ConfigHint.Text.Contains("unknown checksum function")
                && !scope.ConfigHint.Text.Contains("checksum mismatch") && scope._deepEnvRunPath == null,
                "CAP-D24: a later redraw reports the same cause without restarting the pass");
            scope.Retire();
            Check(scope._deepEnvFailMessage == null && scope._deepEnvFailPath == null,
                "CAP-D24: retiring the file also retires its failure reason");
            Save(path, 1, 2, 3, 4);
            using (var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite))
            {
                file.Seek(-1, SeekOrigin.End);
                int original = file.ReadByte();
                file.Seek(-1, SeekOrigin.End);
                file.WriteByte((byte)(original ^ 1));
            }
            scope.AsLazy(path, 4);
            scope.Display();
            scope.Dispatcher.Take()();
            Check(scope.ConfigHint.Text.Contains("payload checksum mismatch")
                && scope.ConfigHint.Text.Contains("unverified preview"),
                "CAP-D24: a real checksum mismatch is still named accurately");
            scope.Retire();
            Save(path, 1, 2, 3, 4); ChangeChecksumFunction(path);
            scope.AsLazy(path, 4); scope.Start();
            Action staleFailure = scope.Dispatcher.Take();
            Save(path, 4, 3, 2, 1); scope.Open(path);
            string reopenedHint = scope.ConfigHint.Text;
            staleFailure();
            Check(scope._deepEnvFailPath == null && scope.ConfigHint.Text == reopenedHint,
                "CAP-D24: stale failures cannot overwrite a reopened capture's status");

            scope.Retire(); Save(path, 0, 2, 0, 4, 0, 8, 0, 16); scope.AsLazy(path, 8);
            scope._profile.ScopeMaxPointsPerRender = 2;
            scope._deepWindow[1] = new[] { 99.0 }; // stale other-channel data
            scope._deepBuffer[0].Set(10, 20, 30, 40); // stale rolling data must not become a file measurement
            scope.Display();
            Check(scope.ScopeChart.LastY != null && scope.ScopeChart.LastY.Length == 2
                && scope._deepWindow[0] == null && scope._deepWindow[1] == null
                && scope._measurements[0].Count == 0 && !scope._deepWindowFullRate,
                "CAP-D25: the sparse placeholder is drawn, but not installed in measurement windows");
            scope.Dispatcher.Take()();
            Check(scope.ScopeChart.LastY != null && scope.ScopeChart.LastY.Length == 2 && scope._deepWindow[0] == null
                && scope._measurements[0].Count == 0 && scope.ConfigHint.Text.Contains("Go to sample"),
                "CAP-D25: the checksum-checked envelope remains display-only too");
            string[] names; double rate, origin; string source;
            double[][] exported = scope.Export(out names, out rate, out origin, out source);
            Check(exported.Length == 0 && names.Length == 0 && source.Contains("sparse"),
                "CAP-D25: sparse points are not exported as a uniform raw waveform");
            int previousGeneration = scope._deepGeneration;
            scope.Measure();
            Check(scope.DeepMeasureSummary.Text.Contains("sparse file preview")
                && scope._deepGeneration == previousGeneration + 1 && scope.LastDeepResult == null,
                "CAP-D25: DeepMeasure refuses the preview rather than analyzing it or an old ring");
            scope._deepWindow[0] = new[] { 0.0, 1, 0, 1, 0, 1 };
            scope._deepWindowFullRate = true; scope._deepWindowFileStart = 0; scope._triggerMode = true;
            scope.Measure();
            Action previousAnalysis = scope.Dispatcher.Take();
            scope.Display(); // switch back to the cached sparse view before its completion lands
            previousAnalysis();
            Check(scope.LastDeepResult == null && !scope._deepWindowFullRate,
                "CAP-D25: a prior full-window analysis cannot repaint a later sparse preview");
            scope._deepWindow[0] = new[] { 0.0, 1, 0, 1, 0, 1 };
            scope._deepWindowFullRate = true; scope._deepWindowFileStart = 0; scope._triggerMode = true;
            exported = scope.Export(out names, out rate, out origin, out source);
            Check(exported.Length == 1 && exported[0].Length == 6 && rate == 10 && names[0] == "CH1",
                "CAP-D25: an explicitly selected full-rate file window remains exportable");
            scope.Measure(); scope.Dispatcher.Take()();
            Check(scope.LastDeepResult != null && scope.LastDeepSamples == 6,
                "CAP-D25: an explicitly selected full-rate window remains analyzable");
            scope._running = true; scope._triggerMode = false; scope._deepWindowFullRate = false;
            scope.LastDeepResult = null; scope.Measure();
            Action liveMeasurement;
            bool liveDelivered = scope.Dispatcher.TryTake(out liveMeasurement);
            if (liveDelivered) liveMeasurement();
            Check(liveDelivered && scope.LastDeepResult != null && scope.LastDeepSource.Contains("rolling buffer"),
                "CAP-D25: a live rolling buffer is not blocked by a previous lazy-file preview");
            scope._running = false;

            double[] seamSamples = { -1, 1, 1, -1, -1, 1, 1, -1, -1, 1, 1, -1 };
            var seamed = new CaptureData { Samples = seamSamples, SampleRateHz = 10,
                CreatedUtc = DateTime.UtcNow, Gaps = new[] { new CaptureGap(5, 3) }, GapsTotalMissing = 3 };
            scope.Retire(); CaptureFile.Save(path, seamed); scope.Open(path);
            scope.DeepChannelCombo.SelectedIndex = 0; scope.LastDeepResult = null;
            scope.Measure(); scope.Dispatcher.Take()();
            Check(scope.LastDeepResult != null && scope.LastDeepResult.CycleCount == 1
                && scope.LastDeepResult.SeamCount == 1 && scope.LastDeepSource.Contains("checksum verified"),
                "CAP-D26: full-file DeepMeasure maps the retained seam and names checksum status");
            scope.DeepChannelCombo.SelectedIndex = 1; scope.LastDeepResult = null; scope.Measure();
            Check(scope.DeepMeasureSummary.Text.Contains("CH1 only") && scope.LastDeepResult == null,
                "CAP-D26: a single-channel file cannot masquerade as CH2");
            scope.DeepChannelCombo.SelectedIndex = 0;
            scope.Measure(); Action staleAnalysis = scope.Dispatcher.Take();
            scope._loadedCapture.GapsTruncated = true;
            scope.Measure(); staleAnalysis();
            Check(scope.DeepMeasureSummary.Text.Contains("truncated") && scope.LastDeepResult == null,
                "CAP-D26: a truncated ledger refuses analysis and retires earlier results");
            scope._loadedCapture.GapsTruncated = false; scope._loadedCapture.Recovered = true;
            scope.Measure();
            Check(scope.DeepMeasureSummary.Text.Contains("Recovered") && scope.LastDeepResult == null,
                "CAP-D26: recovered unverified samples are refused");
            scope._loadedCapture.Recovered = false;
            scope._loadedCapture.Interrupted = true; scope.Measure(); scope.Dispatcher.Take()();
            Check(scope.LastDeepSource != null && scope.LastDeepSource.Contains("interrupted prefix"),
                "CAP-D26: a declared interrupted prefix remains named in the analysis");
            scope.Retire(); scope.AsLazy(path, 12);
            scope._loadedCapture.Gaps = new[] { new CaptureGap(3, 2), new CaptureGap(5, 3), new CaptureGap(9, 4) };
            scope._loadedCapture.GapsTotalMissing = 9;
            scope._deepWindow[0] = new[] { -1.0, -1, 1, 1, -1, -1 };
            scope._deepWindowFullRate = true; scope._deepWindowFileStart = 3;
            scope.LastDeepResult = null; scope.Measure(); scope.Dispatcher.Take()();
            Check(scope.LastDeepResult != null && scope.LastDeepResult.SeamCount == 1
                && scope.LastDeepSource.Contains("checksum not verified"),
                "CAP-D26: lazy-window seams are relative to its retained start, with unverified status");
            scope._deepWindowFileStart = -1; scope.LastDeepResult = null; scope.Measure();
            Check(scope.DeepMeasureSummary.Text.Contains("choose Go") && scope.LastDeepResult == null,
                "CAP-D26: a lazy window without a known file-grid start is refused");
            scope.Retire(); scope._loadedBigPath = null;
            scope._loadedCapture = new CaptureData { Samples = new double[0], SampleRateHz = 10 };
            scope.LastDeepResult = null; scope.Measure();
            Check(scope.DeepMeasureSummary.Text.Contains("no samples") && scope.LastDeepResult == null,
                "CAP-D26: an empty opened file does not fall back to an old rolling buffer");

            // A mutant may schedule callbacks that the preceding refusal
            // intentionally would not schedule. Isolate the export/Go tests
            // from that old dispatcher rather than accepting the wrong work.
            scope = new FakeScope(); scope._deepBuffer[0].Set(10, 20, 30, 40);
            CaptureFile.Save(path, seamed); scope.Open(path);
            string refusal;
            exported = scope.ExportChecked(out names, out rate, out origin, out source, out refusal);
            Check(exported.Length == 0 && refusal != null && refusal.Contains("crosses a recorded gap"),
                "CAP-D27: a full file with an interior seam is not exported on a false uniform grid");
            scope._loadedCapture.GapsTruncated = true;
            exported = scope.ExportChecked(out names, out rate, out origin, out source, out refusal);
            Check(exported.Length == 0 && refusal != null && refusal.Contains("truncated"),
                "CAP-D27: an incomplete ledger is refused, even before checking a selected seam");
            scope._loadedCapture.GapsTruncated = false; scope._loadedCapture.Recovered = true;
            exported = scope.ExportChecked(out names, out rate, out origin, out source, out refusal);
            Check(exported.Length == 0 && refusal != null && refusal.Contains("Recovered"),
                "CAP-D27: recovered checksum-unverified captures are refused");
            scope._loadedCapture.Recovered = false;
            scope._loadedCapture.Gaps = new[] { new CaptureGap(0, 2), new CaptureGap(12, 3) };
            scope._loadedCapture.GapsTotalMissing = 5; scope._loadedCapture.Interrupted = true;
            exported = scope.ExportChecked(out names, out rate, out origin, out source, out refusal);
            Check(exported.Length == 1 && refusal == null && source.Contains("interrupted prefix")
                && source.Contains("verified when loaded"),
                "CAP-D27: edge-only gaps have no interior pair and an interrupted prefix is named");
            scope.Retire(); scope.AsLazy(path, 12);
            scope._loadedCapture.Gaps = new[] { new CaptureGap(5, 3) }; scope._loadedCapture.GapsTotalMissing = 3;
            scope._deepWindow[0] = new[] { -1.0, -1, 1, 1 };
            scope._deepWindowFullRate = true; scope._deepWindowFileStart = 3;
            exported = scope.ExportChecked(out names, out rate, out origin, out source, out refusal);
            Check(exported.Length == 0 && refusal != null && refusal.Contains("crosses a recorded gap"),
                "CAP-D27: a lazy window crossing a known seam is refused");
            scope._deepWindowFileStart = 5; scope._lastWindowT0 = 0;
            exported = scope.ExportChecked(out names, out rate, out origin, out source, out refusal);
            Check(exported.Length == 1 && refusal == null && source.Contains("checksum not verified") && origin == 0,
                "CAP-D27: a seam at the first sample permits a local, explicitly unverified window");
            string cleanCsv = exported.Length == 1 ? ScopeExport.ToCsv(exported, names, rate, origin) : "";
            Check(cleanCsv.StartsWith("time_s,CH1_V") && cleanCsv.Contains("0.1,"),
                "CAP-D27: an allowed synthetic window still exports ordinary local sample times");
            scope._deepWindowFileStart = -1;
            exported = scope.ExportChecked(out names, out rate, out origin, out source, out refusal);
            Check(exported.Length == 0 && refusal != null,
                "CAP-D27: a lazy window without its retained start is refused");
            scope._running = true; scope._triggerMode = false;
            exported = scope.ExportChecked(out names, out rate, out origin, out source, out refusal);
            Check(exported.Length == 1 && refusal == null && source.Contains("rolling buffer"),
                "CAP-D27: live export uses the live ring, not a previously opened file");
            scope._running = false; scope._loadedBigPath = null;
            scope._loadedCapture = new CaptureData { Samples = new double[0], SampleRateHz = 10 };
            exported = scope.ExportChecked(out names, out rate, out origin, out source, out refusal);
            Check(exported.Length == 0 && refusal != null && refusal.Contains("no samples"),
                "CAP-D27: an empty file cannot export a previous rolling capture");

            scope.Retire(); Save(path, 0, 1, 2, 3, 4, 5, 6, 7); scope.AsLazy(path, 8);
            scope._deepWindow[0] = new[] { 99.0 }; scope.FakeWindowSamples = 4;
            scope.Go("4");
            Check(scope.ScopeChart.LastLine.Length == 4 && scope.ScopeChart.LastLine[0] == 4
                && scope.ScopeChart.LastLineT0 == 0 && scope.ScopeChart.XStart == 0 && scope._deepWindowFileStart == 4,
                "CAP-D28: the requested Go sample is the local zero and the retained index is kept");
            Check(Object.ReferenceEquals(scope.MathInput, scope._deepWindow[0]) && scope.MathInput[0] == 4,
                "CAP-D28: math receives the newly loaded window, not the previous one");
            Check(scope.ConfigHint.Text.Contains("checksum not verified"),
                "CAP-D28: the partial disk window is explicitly unverified");
            scope.Go("invalid");
            Check(scope.ConfigHint.Text.Contains("enter an index") && scope.ScopeChart.LastLine[0] == 4,
                "CAP-D28: a bad index is rejected without replacing the window");
            scope.Go("999");
            Check(scope.ScopeChart.LastLineT0 == 0 && scope.ScopeChart.LastLine[0] == 6
                && scope.ScopeChart.LastLine.Length == 2 && scope._deepWindowFileStart == 6,
                "CAP-D28: an oversized index clamps to the final two samples");
            string absent = Path.Combine(directory, "file-removed.enfcap");
            scope.AsLazy(absent, 8); int oldClearCount = scope.ScopeChart.Clears;
            scope.Go("1");
            Check(scope.ConfigHint.Text.Contains("Go to sample failed") && scope.ScopeChart.Clears == oldClearCount,
                "CAP-D28: a missing file reports the Go failure and keeps the previous chart");
            scope.Display();
            Check(scope.ConfigHint.Text.Contains("preview unavailable") && scope.ScopeChart.Clears == oldClearCount,
                "CAP-D28: a missing file reports the preview failure before clearing the chart");
            Check(!scope.ApplyTrigger(4) && scope.ConfigHint.Text.Contains("Trigger window unavailable")
                && scope.ScopeChart.Clears == oldClearCount,
                "CAP-D28: a missing trigger window is reported without clearing the chart");
            scope.AsLazy(path, 8); int deepGeneration = scope._deepGeneration;
            Check(scope.ApplyTrigger(4) && scope.ScopeChart.LastLine[0] == 2 && scope.ScopeChart.LastLineT0 == -0.2
                && scope._deepWindowFileStart == 2 && scope._deepGeneration == deepGeneration + 1
                && scope.ConfigHint.Text.Contains("checksum not verified"),
                "CAP-D28: trigger alignment keeps its own zero, source index and unverified label");
            scope.Retire(); scope.AsLazy(path, 8); scope._profile.ScopeMaxPointsPerRender = 2; scope.Start();
            Action pendingEnvelope = scope.Dispatcher.Take();
            int redrawBeforeGo = scope.RedrawCount;
            scope.Go("4"); pendingEnvelope();
            Check(scope.ScopeChart.LastLine[0] == 4 && scope.RedrawCount == redrawBeforeGo
                && scope._deepEnvPath == null && scope._deepEnvRunPath == null,
                "CAP-D28: Go retires a pending envelope before it can cache or overwrite the window");
            scope.Retire(); scope.AsLazy(path, 8); scope.Start();
            Action triggerEnvelope = scope.Dispatcher.Take();
            scope.ApplyTrigger(4); string triggerStatus = scope.ConfigHint.Text; int triggerRedraws = scope.RedrawCount;
            triggerEnvelope();
            Check(scope.ConfigHint.Text == triggerStatus && scope.RedrawCount == triggerRedraws && scope._deepEnvPath == path,
                "CAP-D28: a completed envelope may cache but cannot redraw over a trigger window");
            scope.Retire(); Save(path, 0, 1, 2, 3, 4, 5, 6, 7); ChangeChecksumFunction(path);
            scope.AsLazy(path, 8); scope.Start(); Action triggerFailure = scope.Dispatcher.Take();
            scope.ApplyTrigger(4); triggerStatus = scope.ConfigHint.Text; triggerFailure();
            Check(scope.ConfigHint.Text == triggerStatus && scope._deepEnvFailMessage != null && scope._deepEnvFailMessage.Contains("unknown checksum"),
                "CAP-D28: an envelope failure cannot overwrite an already selected trigger window");
            string disappearing = Path.Combine(directory, "large-disappears.enfcap");
            MakeSparseLargeHeader(disappearing);
            scope.SimulateRemovalDuringOpen = true; scope.Open(disappearing); scope.SimulateRemovalDuringOpen = false;
            Check(scope._lazyDisplayFailed && scope.ConfigHint.Text.Contains("preview unavailable")
                && !scope.ConfigHint.Text.Contains("Opened the recording header only"),
                "CAP-D28: open does not overwrite a controlled post-header preview failure with success");

            scope.Retire(); Save(path, 11, 12, 13, 14); scope.Open(path);
            scope._deepBuffer[0].Set(40, 50, 60, 70); scope._triggerMode = false;
            scope._lazyScanPath = path; scope._deepEnvPath = path; scope._deepWindowFileStart = 9;
            int ownerGeneration = scope._deepEnvGeneration;
            scope.BeginLive(); scope._running = true;
            Check(scope._loadedCapture == null && scope._loadedBigPath == null && scope._loadedFileName == null
                && scope._loadedBigCount == 0 && scope._deepWindowFileStart == -1 && !scope.GoControlsVisible,
                "CAP-D29: a successful live owner retires the previous file and its Go controls");
            Check(scope._lazyScanPath == null && scope._deepEnvPath == null && scope._deepEnvGeneration == ownerGeneration + 1,
                "CAP-D29: live ownership also invalidates old file jobs and caches");
            exported = scope.ExportChecked(out names, out rate, out origin, out source, out refusal);
            Check(exported.Length == 1 && exported[0][0] == 40 && source.Contains("rolling buffer"),
                "CAP-D29: a live run exports the current ring");
            scope._running = false;
            exported = scope.ExportChecked(out names, out rate, out origin, out source, out refusal);
            Check(exported.Length == 1 && exported[0][0] == 40 && source.Contains("rolling buffer"),
                "CAP-D29: stopping the run does not resurrect the old file for export");
            scope.LastDeepResult = null; scope.DeepChannelCombo.SelectedIndex = 0; scope._activeSampleRate = 10;
            scope.Measure(); scope.Dispatcher.Take()();
            Check(scope.LastDeepResult != null && scope.LastDeepSource.Contains("rolling buffer"),
                "CAP-D29: stopped live DeepMeasure does not resurrect the old file");
            scope._deepWindow[0] = new[] { 0.0, 1, 0, 1 }; scope._deepWindowFullRate = true; scope._triggerMode = true;
            scope.LastDeepResult = null; scope.Measure(); scope.Dispatcher.Take()();
            Check(scope.LastDeepResult != null && scope.LastDeepSource.Contains("last triggered window"),
                "CAP-D29: a stopped triggered window remains analyzable after live ownership");
            Save(path, 1, 2, 3, 4); scope.AsLazy(path, 4); scope._profile.ScopeMaxPointsPerRender = 2;
            scope.Start(); Action abandonedEnvelope = scope.Dispatcher.Take();
            int redrawBeforeLive = scope.RedrawCount; scope.BeginLive(); scope._running = true; abandonedEnvelope();
            Check(scope._deepEnvPath == null && scope._loadedCapture == null && scope.RedrawCount == redrawBeforeLive,
                "CAP-D29: an abandoned lazy-file completion cannot return after a live start");
            scope._running = false; scope.AsLazy(path, 4); scope.Go("1");
            Check(scope._loadedCapture != null && scope._loadedBigPath == path && scope._deepWindowFileStart == 1,
                "CAP-D29: selecting a file window retires jobs without abandoning the file owner");

            // Controlled race: a new lazy file disappears after ReadHeader.
            // Its failed preview must not take ownership of an older window.
            Save(path, 0, 1, 2, 3, 4, 5, 6, 7);
            var priorLazy = new FakeScope(); priorLazy.AsLazy(path, 8);
            priorLazy._activeSampleRate = 10; // as after a successful display of this file
            priorLazy.Go("4");
            CaptureData previousCapture = priorLazy._loadedCapture;
            double[] previousWindow = priorLazy._deepWindow[0];
            int previousClears = priorLazy.ScopeChart.Clears, previousGraticules = priorLazy.GraticuleCount;
            string pending = Path.Combine(directory, "pending-owner.enfcap"); MakeSparseLargeHeader(pending);
            priorLazy.SimulateRemovalDuringOpen = true; priorLazy.Open(pending);
            Check(Object.ReferenceEquals(priorLazy._loadedCapture, previousCapture)
                && priorLazy._loadedBigPath == path && priorLazy._loadedBigCount == 8
                && priorLazy._loadedFileName == Path.GetFileName(path),
                "CAP-D30: a failed lazy open restores the prior file owner and header");
            Check(Object.ReferenceEquals(priorLazy._deepWindow[0], previousWindow)
                && priorLazy._deepWindowFileStart == 4 && priorLazy._activeSampleRate == 10
                && priorLazy.ScopeChart.Clears == previousClears && priorLazy.GraticuleCount == previousGraticules,
                "CAP-D30: the prior window, rate, chart and view state survive a failed preview");
            exported = priorLazy.ExportChecked(out names, out rate, out origin, out source, out refusal);
            Check(exported.Length == 1 && exported[0][0] == 4 && rate == 10
                && source.Contains(Path.GetFileName(path)) && !source.Contains(Path.GetFileName(pending)),
                "CAP-D30: a prior window cannot be exported under the failed new file's identity");

            var noOwner = new FakeScope(); noOwner.GoControlsVisible = false;
            noOwner._activeSampleRate = 7; noOwner._triggerMode = false; noOwner.ModeCombo.SelectedIndex = 1;
            noOwner.SimulateScanOnDisplay = true; noOwner.SimulateRemovalDuringOpen = true;
            string absentOwner = Path.Combine(directory, "no-owner-pending.enfcap"); MakeSparseLargeHeader(absentOwner);
            noOwner.Open(absentOwner);
            Check(noOwner._loadedCapture == null && noOwner._loadedBigPath == null && !noOwner.GoControlsVisible,
                "CAP-D30: a failed initial open does not create a file owner or reveal Go controls");
            Check(noOwner._activeSampleRate == 7 && !noOwner._triggerMode && noOwner.GraticuleCount == 0,
                "CAP-D30: a failed initial preview leaves the earlier rate and view mode intact");
            Check(noOwner._lazyScanRunPath == null && noOwner._lazyScanCts == null,
                "CAP-D30: a trigger scan started by the failed preview is retired");
            Check(noOwner.ConfigHint.Text.Contains("preview unavailable"),
                "CAP-D30: the actual preview failure remains visible after rollback");

            var priorFull = new FakeScope(); priorFull.Open(path);
            CaptureData previousFull = priorFull._loadedCapture;
            string pendingAfterFull = Path.Combine(directory, "full-owner-pending.enfcap"); MakeSparseLargeHeader(pendingAfterFull);
            priorFull.SimulateRemovalDuringOpen = true; priorFull.Open(pendingAfterFull);
            exported = priorFull.ExportChecked(out names, out rate, out origin, out source, out refusal);
            Check(Object.ReferenceEquals(priorFull._loadedCapture, previousFull) && priorFull._loadedBigPath == null
                && exported.Length == 1 && exported[0][0] == 0 && source.Contains(Path.GetFileName(path)),
                "CAP-D30: a failed lazy open preserves a prior fully loaded file too");
            // These controls are fake, but the full-file display, zoom and
            // AutoSet implementations are extracted from the real window.
            // A file is single-channel even after a two-channel live run.
            var mixed = new FakeScope();
            mixed._deepWindow[0] = new[] { 55.0 }; mixed._deepWindow[1] = new[] { 99.0 };
            mixed._frozenRecord[1] = new[] { 99.0 }; mixed._measurements[1].Add(new[] { 99.0 });
            mixed._lastWindowSpanSeconds = 99;
            Save(path, 1, 2, 3, 4); mixed.Open(path);
            Check(mixed._deepWindow[1] == null && mixed._frozenRecord[1] == null && mixed._measurements[1].Count == 0
                && mixed._measurements[0].Count == 4,
                "CAP-D30: a full single-channel file retires previous CH2 and measures its own CH1");
            Check(Object.ReferenceEquals(mixed.MathInput, mixed._deepWindow[0]) && mixed.MathInput[0] == 1,
                "CAP-D30: a full-file open draws Math from the new file, not the prior window");
            Check(Math.Abs(mixed._lastWindowSpanSeconds - 0.4) < 1e-12,
                "CAP-D30: a full-file open updates the measurement window span");
            double[] sixtyFour = new double[64];
            for (int i = 0; i < sixtyFour.Length; i++) sixtyFour[i] = 100 + i;
            mixed._deepBuffer[1].Set(sixtyFour); mixed._deepWindow[1] = null;
            mixed._enable[0].IsChecked = false; mixed._enable[1].IsChecked = true;
            mixed.AutoSet();
            Check(mixed.ConfigHint.Text.Contains("no channel data") && mixed._vdiv[1].Value == 0,
                "CAP-D30: AutoSet cannot use a prior live CH2 ring while a file owns the screen");
            Save(path, sixtyFour); mixed._zoomOn = true; mixed._enable[0].IsChecked = true; mixed._enable[1].IsChecked = false;
            mixed.Open(path);
            Check(mixed.ScopeZoomChart.LastLine != null && mixed.ScopeZoomChart.LastLine.Length == 32
                && mixed.ScopeZoomChart.LastLine[0] == 116,
                "CAP-D30: opening a new file refreshes enabled zoom with that file's CH1");
            mixed._enable[0].IsChecked = false; mixed._enable[1].IsChecked = true;
            int zoomClears = mixed.ScopeZoomChart.Clears, zoomDraws = mixed.ScopeZoomChart.LineDraws;
            mixed.Zoom();
            Check(mixed.ScopeZoomChart.Clears > zoomClears && mixed.ScopeZoomChart.LineDraws == zoomDraws
                && mixed.ScopeZoomChart.LastLine == null,
                "CAP-D30: file CH1 is never shown as CH2 in zoom");
            mixed._enable[0].IsChecked = true; mixed._enable[1].IsChecked = false;
            mixed.CursorsVerticalCheck.IsChecked = true; mixed._cursorOffsetsValid = true;
            mixed._cursorOffsetA = mixed._cursorOffsetB = 0.2;
            zoomClears = mixed.ScopeZoomChart.Clears; zoomDraws = mixed.ScopeZoomChart.LineDraws;
            mixed.Zoom();
            Check(mixed.ScopeZoomChart.Clears > zoomClears && mixed.ScopeZoomChart.LineDraws == zoomDraws,
                "CAP-D30: a cursor span too short for zoom clears the previous plot");
            mixed.CursorsVerticalCheck.IsChecked = false; mixed._cursorOffsetsValid = false;
            string emptyPath = Path.Combine(directory, "empty-owner.enfcap"); Save(emptyPath);
            mixed._deepBuffer[0].Set(sixtyFour); mixed.GoControlsVisible = true;
            mixed.ScopeZoomChart.LastLine = new[] { 999.0 }; // visible stale zoom before the empty open
            int clearsBeforeEmpty = mixed.ScopeChart.Clears;
            mixed.Open(emptyPath);
            Check(mixed._deepWindow[0] == null && mixed._deepWindow[1] == null
                && !mixed._deepWindowFullRate && mixed._deepWindowFileStart == -1 && mixed._lastWindowSpanSeconds == 0
                && mixed.ScopeChart.Clears > clearsBeforeEmpty && mixed.ScopeZoomChart.LastLine == null && !mixed.GoControlsVisible
                && mixed.ConfigHint.Text.Contains("no samples") && mixed.MathInput == null,
                "CAP-D30: an empty file clears the prior graph, measurement windows and Go controls");
            zoomClears = mixed.ScopeZoomChart.Clears; zoomDraws = mixed.ScopeZoomChart.LineDraws; mixed.Zoom();
            Check(mixed.ScopeZoomChart.Clears > zoomClears && mixed.ScopeZoomChart.LineDraws == zoomDraws,
                "CAP-D30: an empty file cannot zoom a prior live ring");
            mixed.AutoSet();
            Check(mixed.ConfigHint.Text.Contains("no channel data") && mixed._vdiv[0].Value == 0,
                "CAP-D30: an empty file cannot auto-scale from a prior live ring");
            Save(path, 1, 2, 3, 4); mixed.Open(path);
            Check(mixed.ScopeZoomChart.LastLine != null && mixed.ScopeZoomChart.LastLine.Length == 4
                && mixed.ScopeZoomChart.LastLine[0] == 1,
                "CAP-D30: a short file zooms its own samples, never the old ring plot");

            double[] eighty = new double[80];
            for (int i = 0; i < eighty.Length; i++) eighty[i] = 100 + i;
            Save(path, eighty);
            var lazyZoom = new FakeScope(); lazyZoom.AsLazy(path, 80);
            lazyZoom._zoomOn = true; lazyZoom._enable[0].IsChecked = true;
            lazyZoom.ScopeZoomChart.LastLine = new[] { 999.0 }; lazyZoom._deepBuffer[0].Set(eighty);
            lazyZoom.Display();
            Check(lazyZoom.ScopeZoomChart.LastLine == null && lazyZoom.ScopeZoomChart.Clears > 0,
                "CAP-D30: the sparse lazy preview clears an earlier zoom instead of using the ring");
            lazyZoom.Dispatcher.Take()(); // finish the controlled envelope before selecting Go
            lazyZoom.FakeWindowSamples = 64; lazyZoom._deepWindow[1] = new[] { 99.0 };
            lazyZoom._frozenRecord[1] = new[] { 99.0 }; lazyZoom.Go("4");
            Check(lazyZoom._deepWindow[1] == null && lazyZoom._frozenRecord[1] == null
                && lazyZoom.ScopeZoomChart.LastLine != null && lazyZoom.ScopeZoomChart.LastLine[0] == 120
                && Math.Abs(lazyZoom._lastWindowSpanSeconds - 6.4) < 1e-12,
                "CAP-D30: Go installs only the file channel and refreshes zoom and span");
            lazyZoom._deepWindow[1] = new[] { 99.0 }; lazyZoom._frozenRecord[1] = new[] { 99.0 };
            lazyZoom._lastWindowSpanSeconds = 999; // prove the trigger refreshes it, not Go's old span
            Check(lazyZoom.ApplyTrigger(40) && lazyZoom._deepWindow[1] == null && lazyZoom._frozenRecord[1] == null
                && lazyZoom.ScopeZoomChart.LastLine != null && lazyZoom.ScopeZoomChart.LastLine[0] == 124
                && Math.Abs(lazyZoom._lastWindowSpanSeconds - 6.4) < 1e-12,
                "CAP-D30: a trigger window also replaces all prior channels and refreshes zoom");

            var liveZoom = new FakeScope(); liveZoom._running = true; liveZoom._activeSampleRate = 10;
            liveZoom._enable[1].IsChecked = true; liveZoom._sources[1] = new object(); liveZoom._deepBuffer[1].Set(sixtyFour);
            liveZoom.Zoom();
            Check(liveZoom.ScopeZoomChart.LastLine != null && liveZoom.ScopeZoomChart.LastLine[0] == 116,
                "CAP-D30: live zoom may still use the current ring");
            liveZoom.AutoSet();
            Check(!liveZoom.ConfigHint.Text.Contains("no channel data"),
                "CAP-D30: live AutoSet may still use the current ring");
            liveZoom._running = false; liveZoom.Zoom();
            Check(liveZoom.ScopeZoomChart.LastLine != null,
                "CAP-D30: stopping a live run without a file retains its ring zoom");
            // A reference envelope's maxima can be anywhere in their buckets.
            // The nonzero sample positions are deliberately not bucket starts.
            string refPath = Path.Combine(directory, "large-reference.enfcap");
            var refSamples = new double[4000001]; refSamples[42] = 9; refSamples[2000003] = -8;
            Save(refPath, refSamples); refSamples = null;
            var reference = new FakeScope(); reference.ModeCombo.SelectedIndex = 1; reference._triggerMode = true;
            reference.Reference(refPath);
            Check(reference.ConfigHint.Text.Contains("verifying payload checksum")
                && !reference.ConfigHint.Text.Contains("checksum-verified") && reference.RefButton.IsEnabled
                && (string)reference.RefButton.Content == "Cancel ref",
                "CAP-D24 REFERENCE: loading is described as verification in progress, not already verified");
            reference.Dispatcher.Take()();
            Check(reference.ScopeChart.LastX != null && reference.ScopeChart.LastX.Length == 2
                && Math.Abs(reference.ScopeChart.LastX[0] - 4.2) < 1e-9
                && Math.Abs(reference.ScopeChart.LastX[1] - 200000.3) < 1e-9,
                "CAP-D24 REFERENCE: sparse reference maxima use their actual source sample indices");
            Check(reference.TriggerBuilds == 0,
                "CAP-D24 REFERENCE: sparse bucket maxima are not fed as uniformly sampled trigger data");
            Check(reference.ConfigHint.Text.Contains("checksum verified when read")
                && reference.ConfigHint.Text.Contains("no trigger alignment"),
                "CAP-D24 REFERENCE: completed preview names verification and missing alignment");
            reference.Clear();
            Check(reference._refSamples == null && reference._refIndices == null && reference.RefButton.IsEnabled,
                "CAP-D24 REFERENCE: Clear removes the reference and leaves its button usable");
            reference.Reference(refPath); Action abandonedReference = reference.Dispatcher.Take();
            reference.Clear();
            Check(reference._refSamples == null && reference.RefButton.IsEnabled,
                "CAP-D24 REFERENCE: Clear retires an in-flight read and re-enables the button");
            abandonedReference();
            Check(reference._refSamples == null && reference.RefButton.IsEnabled,
                "CAP-D24 REFERENCE: a delivery after Clear cannot resurrect a reference");
            reference.Clear(); // isolate the next race even when a regression resurrected the reference
            reference.Reference(refPath); Action oldReference = reference.Dispatcher.Take();
            reference.Clear(); reference.Reference(refPath);
            oldReference();
            Check(reference._refSamples == null && reference.RefButton.IsEnabled
                && (string)reference.RefButton.Content == "Cancel ref",
                "CAP-D24 REFERENCE: old delivery cannot install data or change a newer read's button");
            reference.Dispatcher.Take()();
            Check(reference._refSamples != null && reference.RefButton.IsEnabled,
                "CAP-D24 REFERENCE: the newer read can land after a stale delivery");
            reference.Clear(); ChangeChecksumFunction(refPath); reference.Reference(refPath); reference.Dispatcher.Take()();
            Check(reference._refSamples == null && reference.RefButton.IsEnabled
                && reference.ConfigHint.Text.Contains("Could not load reference")
                && reference.ConfigHint.Text.Contains("unknown checksum function")
                && !reference.ConfigHint.Text.Contains("checksum verified when read"),
                "CAP-D24 REFERENCE: failure exposes its cause and never claims successful verification");
            string smallRef = Path.Combine(directory, "small-reference.enfcap"); Save(smallRef, 1, 2, 3, 4);
            int oldBuilds = reference.TriggerBuilds; reference.Reference(smallRef); reference.Dispatcher.Take()();
            Check(reference.ScopeChart.LastLine != null && reference.ScopeChart.LastLine.Length == 4
                && reference.ScopeChart.LastLineFs == 10 && reference.TriggerBuilds == oldBuilds + 1,
                "CAP-D24 REFERENCE: a verified full-rate small reference retains its trigger path");
            failed = _failed;
            return _passed;
        }
    }
}
