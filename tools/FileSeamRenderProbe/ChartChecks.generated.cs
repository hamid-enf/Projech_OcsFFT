// GENERATED from chart source; fake types, NOT WPF or SciChart.
// Minimal fake chart/series around source-extracted methods; not WPF or SciChart.
using System;
using System.Collections.Generic;
using System.Globalization;
using Core = Enf.OcsFFT.Core;
using SciChart.Charting.Model.DataSeries;
using SciChart.Charting.Visuals.RenderableSeries;

namespace SciChart.Data.Numerics
{
    public enum ResamplingMode { Auto, None, MinMax, Mid }
}
namespace SciChart.Charting.Visuals.RenderableSeries
{
    public enum LineDrawMode { ClosedLines, Gaps }
    public sealed class FakeLine
    {
        public SciChart.Data.Numerics.ResamplingMode ResamplingMode = SciChart.Data.Numerics.ResamplingMode.Auto;
        public LineDrawMode DrawNaNAs = LineDrawMode.ClosedLines;
        public object DataSeries;
    }
}
namespace SciChart.Charting.Model.DataSeries
{
    public sealed class UserDefinedDistributionCalculator<TX, TY>
    {
        public bool IsSortedAscending, IsEvenlySpaced, ContainsNaN;
    }
    public sealed class XyDataSeries<TX, TY>
    {
        public double[] X, Y;
        public bool AcceptsUnsortedData;
        public int FifoCapacity;
        public object DataDistributionCalculator;
        public void Append(double[] x, double[] y) { X = (double[])x.Clone(); Y = (double[])y.Clone(); }
        public void Clear() { X = new double[0]; Y = new double[0]; }
        public IDisposable SuspendUpdates() { return new FakeSuspension(); }
        private sealed class FakeSuspension : IDisposable { public void Dispose() { } }
    }
}

namespace FileSeamRenderProbe
{
    internal sealed class FakeChart
    {
        private const int LineCount = 2, RenderFifoMaxCapacity = 2100000, StreamMirrorCapacity = 8192;
        private static int MaxAppendPoints;
        private static readonly object _capWitnessGate = new object();
        private static readonly HashSet<string> _capWitnesses = new HashSet<string>();
        private readonly FakeLine[] _lines = { new FakeLine(), new FakeLine() };
        private readonly long[] _streamPosition = new long[LineCount];
        private readonly bool[] _captureTraceMode = new bool[LineCount];
        private readonly SciChart.Data.Numerics.ResamplingMode[] _captureTraceSavedResampling =
            new SciChart.Data.Numerics.ResamplingMode[LineCount];
        private readonly LineDrawMode[] _captureTraceSavedNaNMode = new LineDrawMode[LineCount];
        private XyDataSeries<double, double>[] _parametricSeries;
        private readonly object[] _mirrorGates = { new object(), new object() };
        private readonly bool[] _gridUniform = new bool[LineCount], _gridLinear = new bool[LineCount];
        private readonly long[] _gridTotal = new long[LineCount], _gridFifoCap = new long[LineCount], _mirrorStart = new long[LineCount];
        private readonly int[] _mirrorCount = new int[LineCount], _mirrorHead = new int[LineCount];
        private readonly double[][] _mirrorY = new double[LineCount][];
        private readonly List<int>[] _mirrorEpochs = new List<int>[LineCount];
        private int _renderFifoSeed = 100, _invalidations;
        private bool _streaming;
        private string _maskOverlaySignature;
        private void CheckLine(int line) { if (line < 0 || line >= LineCount) throw new ArgumentOutOfRangeException("line"); }
        private void InvalidateMirror(int line) { _invalidations++; _gridUniform[line] = false; _gridLinear[line] = false; }
        private void UpdateNavRegion() { }
        private void MirrorStatic(int line, double[] y, double x0, double dx) { _gridUniform[line] = true; _gridLinear[line] = true; }

        private static void AppendCapped(XyDataSeries<double, double> series,
            double[] x, double[] y, bool unsorted, string mode)
        {
            int cap = MaxAppendPoints;
            if (cap > 0 && x != null && x.Length > cap)
            {
                double[] fx;
                double[] fy;
                if (unsorted)
                {
                    Enf.OcsFFT.Core.Streams.AppendPointCap.StrideSample(x, y, cap, out fx, out fy);
                }
                else
                {
                    Enf.OcsFFT.Core.Streams.AppendPointCap.FoldEnvelope(x, y, cap, out fx, out fy);
                }
                lock (_capWitnessGate)
                {
                    if (!_capWitnesses.Contains(mode))
                    {
                        _capWitnesses.Add(mode);
                        Core.Log.Info("GPT-F13 append cap (" + mode + "): the handoff exceeded the budget — requested cap="
                            + cap.ToString(CultureInfo.InvariantCulture) + " pts, actual="
                            + x.Length.ToString(CultureInfo.InvariantCulture) + " pts, handed="
                            + fx.Length.ToString(CultureInfo.InvariantCulture)
                            + " pts (the min/max re-fold keeps every extremum visible; the X-Y path stride-samples its pairs).");
                    }
                }
                x = fx;
                y = fy;
            }
            series.Append(x, y);   // the ONE handoff (R4-3's exact-length law rides the wrapper's own arrays)
        }
        private static void ApplyStreamDistributionLaw(XyDataSeries<double, double> series)
        {
            series.DataDistributionCalculator = new UserDefinedDistributionCalculator<double, double>
            {
                IsSortedAscending = true,   // proven by construction (the anti-backward law)
                IsEvenlySpaced = false,     // honest: the min/max pairs are not uniform
                ContainsNaN = true          // R282at-B13 (agent 1's F-12, fix-today): the empty buckets write REAL NaN pairs (the honest hole) — the declaration must not lie to the engine's kernel selection (the native side ships separate NaN and non-NaN paths)
            };
        }
        public void SetLineData(int line, double[] samples, double sampleRateHz, double t0Seconds, int maxPoints)
        {
            CheckLine(line);
            if (samples == null) throw new ArgumentNullException("samples");
            // GPT-F10: NaN passed '<= 0' and +Inf passed everything — the LOCAL finite gate (the layering ask: no Core dependency for one condition)
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
            {
                throw new ArgumentOutOfRangeException("sampleRateHz");
            }

            RestoreCaptureTraceMode(line);
            int stride = Math.Max(1, (int)Math.Ceiling((double)samples.Length / Math.Max(1, maxPoints)));
            int drawn = (samples.Length + stride - 1) / stride;

            var series = new XyDataSeries<double, double>();
            double[] x;
            double[] y;
            if (stride == 1)
            {
                // Exact: every sample is a point.
                x = new double[drawn];
                y = new double[drawn];
                for (int i = 0; i < drawn; i++)
                {
                    x[i] = t0Seconds + i / sampleRateHz;
                    y[i] = samples[i];
                }
            }
            else
            {
                // R71: MIN/MAX ENVELOPE decimation. The old stride sampling
                // took ONE sample per bucket, so a narrow spike between
                // strides vanished (a single high spectrum bin, a glitch).
                // Two points per bucket (min, max at the bucket's x) can
                // never hide anything: any excursion becomes a vertical
                // line — the honest scope display. Cost: <= 2*maxPoints.
                x = new double[drawn * 2];
                y = new double[drawn * 2];
                for (int b = 0; b < drawn; b++)
                {
                    int start = b * stride;
                    int end = Math.Min(start + stride, samples.Length);
                    double lo = samples[start];
                    double hi = lo;
                    for (int i = start + 1; i < end; i++)
                    {
                        if (samples[i] < lo) lo = samples[i];
                        if (samples[i] > hi) hi = samples[i];
                    }
                    double bx = t0Seconds + start / sampleRateHz;
                    x[b * 2] = bx;
                    x[b * 2 + 1] = bx;
                    y[b * 2] = lo;
                    y[b * 2 + 1] = hi;
                }
            }
            AppendCapped(series, x, y, false, "static");   // GPT-F13: the boundary (the envelope re-fold keeps every extremum)
            _lines[line].DataSeries = series;
            // S10-02 (the V2 audit's static-mirror item): the stride>1
            // handoff above is a (min,max) PAIR per bucket — TWO grid
            // elements per stride — so the mirror's dx is HALF the bucket
            // width, not the bucket width. The full-width dx doubled the
            // static record's time axis (_gridTotal = 2*drawn at
            // stride/fs): JumpEnd landed at twice the true end, the nav
            // region and the overview envelope rode the doubled span (the
            // right half of the nav was empty). stride == 1 is the raw
            // array — dx = 1/fs, exact.
            MirrorStatic(line, y, t0Seconds,
                stride > 1 ? stride / (2.0 * sampleRateHz) : 1.0 / sampleRateHz);
            UpdateNavRegion();
        }
        public int SetCaptureTraceData(int line, double[] samples, double sampleRateHz,
            double t0Seconds, int maxBuckets, int[] seams)
        {
            CheckLine(line);
            int bucketBudget = Math.Max(1, Math.Min(maxBuckets,
                Enf.OcsFFT.Core.Capture.CaptureTraceProjection.MaxBuckets));
            if (MaxAppendPoints > 0)
                bucketBudget = Math.Min(bucketBudget, MaxAppendPoints / Enf.OcsFFT.Core.Capture.CaptureTraceProjection.PointsPerBucket);
            var points = Enf.OcsFFT.Core.Capture.CaptureTraceProjection.Create(
                samples, seams, sampleRateHz, t0Seconds, bucketBudget);
            var series = new XyDataSeries<double, double>();
            ApplyStreamDistributionLaw(series); // sorted, uneven and explicitly NaN-aware
            // The points already fit MaxAppendPoints; the common wrapper is
            // identity here and cannot discard a break through a second fold.
            AppendCapped(series, points.X, points.Y, false, "capture-gap");
            ArmCaptureTraceMode(line);
            _lines[line].DataSeries = series;
            _streaming = false;
            InvalidateMirror(line);
            _streamPosition[line] = 0;
            UpdateNavRegion();
            return points.HiddenBuckets;
        }
        public int CaptureSparseBucketBudget(int requested)
        {
            if (requested < 1) throw new ArgumentOutOfRangeException("requested");
            int buckets = Math.Min(requested, Enf.OcsFFT.Core.Capture.CaptureTraceProjection.MaxBuckets);
            if (MaxAppendPoints > 0) buckets = Math.Min(buckets, MaxAppendPoints / 2);
            if (buckets < 1) throw new InvalidOperationException("The chart point cap cannot hold a sparse bucket.");
            return buckets;
        }
        public void SetCaptureSparseData(int line, double[] xs, double[] ys)
        {
            CheckLine(line);
            if (xs == null) throw new ArgumentNullException("xs");
            if (ys == null) throw new ArgumentNullException("ys");
            if (xs.Length != ys.Length) throw new ArgumentException("Sparse point arrays must have equal lengths.");
            int maximum = Enf.OcsFFT.Core.Capture.CaptureTraceProjection.MaxBuckets * 2;
            if (xs.Length > maximum || (MaxAppendPoints > 0 && xs.Length > MaxAppendPoints))
                throw new ArgumentException("Sparse points exceed the safe chart budget.");
            double[] safeY = ys;
            double previous = double.NegativeInfinity;
            for (int i = 0; i < xs.Length; i++)
            {
                if (double.IsNaN(xs[i]) || double.IsInfinity(xs[i]) || xs[i] < previous)
                    throw new ArgumentException("Sparse X coordinates must be finite and sorted.");
                previous = xs[i];
                if (double.IsInfinity(ys[i]))
                {
                    if (object.ReferenceEquals(safeY, ys)) safeY = (double[])ys.Clone();
                    safeY[i] = double.NaN; // a scale overflow is a break, never a drawable value
                }
            }
            var series = new XyDataSeries<double, double>();
            ApplyStreamDistributionLaw(series);
            // Guaranteed to fit; never refold a sequence containing breaks.
            AppendCapped(series, xs, safeY, false, "capture-sparse");
            ArmCaptureTraceMode(line);
            _lines[line].DataSeries = series;
            _streaming = false;
            InvalidateMirror(line);
            _streamPosition[line] = 0;
            UpdateNavRegion();
        }
        private void ArmCaptureTraceMode(int line)
        {
            if (!_captureTraceMode[line])
            {
                _captureTraceSavedResampling[line] = _lines[line].ResamplingMode;
                _captureTraceSavedNaNMode[line] = _lines[line].DrawNaNAs;
                _captureTraceMode[line] = true;
            }
            _lines[line].ResamplingMode = SciChart.Data.Numerics.ResamplingMode.None;
            _lines[line].DrawNaNAs = LineDrawMode.Gaps;
        }
        private void RestoreCaptureTraceMode(int line)
        {
            if (!_captureTraceMode[line]) return;
            // Detach first: if a later replacement fails, the old NaN
            // series must not remain attached under a gap-erasing mode.
            _lines[line].DataSeries = null;
            _lines[line].ResamplingMode = _captureTraceSavedResampling[line];
            _lines[line].DrawNaNAs = _captureTraceSavedNaNMode[line];
            _captureTraceMode[line] = false;
        }
        public void SetParametricData(int line, double[] xs, double[] ys)
        {
            CheckLine(line);
            if (xs == null) throw new ArgumentNullException("xs");
            if (ys == null) throw new ArgumentNullException("ys");
            if (xs.Length != ys.Length)
            {
                throw new ArgumentException("X-Y arrays must have equal length.");
            }
            RestoreCaptureTraceMode(line);
            // R234 (the industrial-perf law): ONE series per line, REUSED —
            // Clear + Append refills SciChart's own capacity instead of
            // building a new series (and garbage-collecting the old one)
            // on every call.
            if (_parametricSeries == null)
            {
                _parametricSeries = new XyDataSeries<double, double>[LineCount];
            }
            var series = _parametricSeries[line];
            if (series == null)
            {
                series = new XyDataSeries<double, double>
                {
                    // X-Y (Lissajous) pairs are inherently UNSORTED in X — the
                    // x value oscillates with the X channel. Without this flag
                    // SciChart rejects the append outright (the R48 hands-on
                    // error). Verified API: DataSeries.AcceptsUnsortedData
                    // (shipped v8 XML docs). Point counts here are decimated
                    // (XyFrame), so the unsorted penalty is bounded.
                    AcceptsUnsortedData = true
                };
                _parametricSeries[line] = series;
            }
            if (!ReferenceEquals(_lines[line].DataSeries, series))
            {
                _lines[line].DataSeries = series;   // reattach if another mode stole the line
            }
            // S9-04 (the V2 audit's static X-Y item): only NaN was seamed
            // on this path — ±Inf reached SciChart raw and broke
            // AcceptsUnsortedData's auto-ranging. Any non-finite member of
            // a pair seams BOTH sides to NaN (the honest hole — the same
            // law as TrySnapshotXyPair below). The copy is made ONLY when
            // a non-finite value exists (zero cost on clean data).
            double[] sx = xs, sy = ys;
            for (int i = 0; i < xs.Length; i++)
            {
                if (double.IsNaN(xs[i]) || double.IsInfinity(xs[i])
                    || double.IsNaN(ys[i]) || double.IsInfinity(ys[i]))
                {
                    if (ReferenceEquals(sx, xs))
                    {
                        sx = (double[])xs.Clone();
                        sy = (double[])ys.Clone();
                    }
                    sx[i] = double.NaN;
                    sy[i] = double.NaN;
                }
            }
            using (series.SuspendUpdates())   // R282at-B23: the batch law, uniformly (the parametric pair lands as ONE update)
            {
                series.Clear();
                if (sx.Length > 0)
                {
                    AppendCapped(series, sx, sy, true, "parametric");   // GPT-F13: unsorted — the stride-sample, never a fold
                }
            }
            _streaming = false;
            // R282at-B55 (the frozen pair, convicted by the armed census —
            // his 14:00 bench, three X-Y entries in three, plus the 1 M
            // re-run): the parametric handoff is a VIEW over the data,
            // never its owner. The old law invalidated the line's mirror
            // here unconditionally — but in the scope's X-Y the parametric
            // lives on line 0 WHILE line 0's mirror is the X channel's
            // live stream ring: the first successful pair killed it, the
            // next feed restarted it at total=0, and the pair's common
            // span died forever (xyg=32, xyt=X/Y with a frozen gap, the
            // knob-dead Lissajous — the gap reopened only when a window
            // shrink let ONE draw through, then jumped to the new Y total:
            // 12.8k -> 492.8k -> 1.5M on his bench). A live STREAM grid
            // (uniform, not linear — the drain's own truth ring) now
            // SURVIVES the handoff; everything else (a static mirror, a
            // dead grid) keeps the old invalidation law (the cursor-
            // readout contract: lookups read "—" on parametric lines).
            // _streamPosition rides the same gate: a surviving stream
            // grid keeps its wire clock (zeroing it would make the next
            // no-hint feed land backward and drop).
            bool streamGridLive;
            lock (_mirrorGates[line])
            {
                streamGridLive = _gridUniform[line] && !_gridLinear[line];
            }
            if (!streamGridLive)
            {
                InvalidateMirror(line);   // the old law — a static/dead grid dies with the handoff
                _streamPosition[line] = 0;
            }
        }
        public void BeginStream(int fifoCapacity, int renderFifoCapacity)
        {
            if (fifoCapacity < 100) fifoCapacity = 100;
            if (renderFifoCapacity < 100) renderFifoCapacity = 100;
            _renderFifoSeed = renderFifoCapacity;
            for (int i = 0; i < LineCount; i++)
            {
                RestoreCaptureTraceMode(i);
                _streamPosition[i] = 0;
                var series = new XyDataSeries<double, double>
                {
                    FifoCapacity = renderFifoCapacity
                };
                ApplyStreamDistributionLaw(series);
                _lines[i].DataSeries = series;
                // R282at A2: the lifecycle reset rides the line's leaf gate
                // (the series construction above is SciChart/UI — never
                // under a gate). Part B orders BeginStream before the
                // worker's spawn; the gate costs nothing and keeps the
                // law uniform.
                lock (_mirrorGates[i])
                {
                    _gridUniform[i] = false;   // grid starts at the first AppendStream
                    _gridLinear[i] = false;
                    _gridTotal[i] = 0;
                    _gridFifoCap[i] = Math.Max(fifoCapacity,
                        _mirrorY[i] != null ? _mirrorY[i].Length : 0);   // R282aj: the horizon is the ring's OWN truth (a grown ring keeps its depth across runs)
                    _mirrorCount[i] = 0;
                    _mirrorHead[i] = 0;
                    _mirrorStart[i] = 0;
                    if (_mirrorEpochs[i] != null) _mirrorEpochs[i].Clear();   // R282ac: fresh epoch table
                }
            }
            _streaming = true;
            if (Core.ScopeDiag.Enabled) Core.ScopeDiag.Mark(
                Core.ScopeDiag.SiteStreamStart, fifoCapacity, renderFifoCapacity, 0);   // R282at-B22: fresh series (the construction law)
            UpdateNavRegion();
        }
        private XyDataSeries<double, double> EnsureStreamSeries(int line)
        {
            // A caller can append without first calling BeginStream. Never
            // append live data into a prior file projection or retain its
            // no-resampling mode on the live series.
            if (_captureTraceMode[line])
            {
                RestoreCaptureTraceMode(line);
                _lines[line].DataSeries = null;
            }
            var series = _lines[line].DataSeries as XyDataSeries<double, double>;
            if (series == null)
            {
                // R282at-B13 (FIFO-ONCE): the mid-run retarget swap is GONE
                // — the R104c armor once swapped THIS line's series at the
                // rewrite's own moment, but the whole retarget class died
                // with the fixed ceiling (a run never swaps a series
                // mid-run); this branch is now the plain per-line fallback
                // (the rewrite that called us repopulates it from the
                // mirror, so no scrollback is lost).
                // R104c (catch #12): a PER-LINE FIFO. The old fallback called
                // BeginStream, which swapped EVERY line's series mid-stream —
                // the channels lost their FIFOs and scrollback, and SciChart's
                // in-flight render pass saw the six-series swap and threw
                // (the one-shot "first Apply" error). R251f: the SERIES rides
                // the render law's cap, while the grid bookkeeping (the nav/
                // overview history depth) stays at the MIRROR depth — the
                // scrollback the user pans through is the mirror's, not the
                // render series'.
                series = new XyDataSeries<double, double> { FifoCapacity = _renderFifoSeed };
                ApplyStreamDistributionLaw(series);
                _lines[line].DataSeries = series;
                _gridFifoCap[line] = _mirrorY[line] != null
                    ? _mirrorY[line].Length : StreamMirrorCapacity;   // R282aj: the horizon is the ring's own truth
            }
            return series;
        }
        public void RestartStreamKeepingSeries(int fifoCapacity)
        {
            if (fifoCapacity < 100) fifoCapacity = 100;
            _renderFifoSeed = RenderFifoMaxCapacity;
            for (int i = 0; i < LineCount; i++)
            {
                RestoreCaptureTraceMode(i);
                _streamPosition[i] = 0;
                var series = _lines[i].DataSeries as XyDataSeries<double, double>;
                if (series != null && series.FifoCapacity == RenderFifoMaxCapacity)
                {
                    using (series.SuspendUpdates())   // R282at-B23: the batch law, uniformly
                    {
                        series.Clear();   // the points die; the FIFO object stays — no swap, no native-side state to outlive anything
                    }
                }
                else
                {
                    series = new XyDataSeries<double, double>
                    {
                        FifoCapacity = RenderFifoMaxCapacity
                    };
                    ApplyStreamDistributionLaw(series);
                    _lines[i].DataSeries = series;
                }
                lock (_mirrorGates[i])
                {
                    _gridUniform[i] = false;   // the grid restarts at the next feed
                    _gridLinear[i] = false;
                    _gridTotal[i] = 0;
                    _gridFifoCap[i] = Math.Max(fifoCapacity,
                        _mirrorY[i] != null ? _mirrorY[i].Length : 0);   // the R282aj law, same as BeginStream: a grown ring keeps its depth
                    _mirrorCount[i] = 0;
                    _mirrorHead[i] = 0;
                    _mirrorStart[i] = 0;
                    if (_mirrorEpochs[i] != null) _mirrorEpochs[i].Clear();
                }
            }
            _streaming = true;
            if (Core.ScopeDiag.Enabled) Core.ScopeDiag.Mark(
                Core.ScopeDiag.SiteStreamStart, fifoCapacity, RenderFifoMaxCapacity, 1);   // R282at-B22: the series-KEEPING restart (c=1)
            UpdateNavRegion();
        }
        public void ClearLine(int line)
        {
            CheckLine(line);
            RestoreCaptureTraceMode(line);
            if (_parametricSeries != null) _parametricSeries[line] = null;   // R234
            _lines[line].DataSeries = null;
            InvalidateMirror(line);
            UpdateNavRegion();
        }
        public void ClearAll()
        {
            for (int i = 0; i < LineCount; i++)
            {
                RestoreCaptureTraceMode(i);
                if (_parametricSeries != null) _parametricSeries[i] = null;  // R234
                _lines[i].DataSeries = null;
                _streamPosition[i] = 0;
                InvalidateMirror(i);
            }
            _streaming = false;
            UpdateNavRegion();
        }

        internal static void Budget(int points) { MaxAppendPoints = points; }
        internal FakeLine Line(int line) { return _lines[line]; }
        internal XyDataSeries<double, double> Series(int line) { return (XyDataSeries<double, double>)_lines[line].DataSeries; }
        internal bool InGapMode(int line) { return _captureTraceMode[line]; }
        internal bool HasUniformMirror(int line) { return _gridUniform[line]; }
        internal int Invalidations { get { return _invalidations; } }
        internal XyDataSeries<double, double> Ensure(int line) { return EnsureStreamSeries(line); }
    }

    internal static class ChartChecks
    {
        internal static int Passed, Failed;
        private static void Check(bool ok, string name)
        {
            Console.WriteLine((ok ? "  [PASS] CAP-D66: " : "  [FAIL] CAP-D66: ") + name);
            if (ok) Passed++; else Failed++;
        }
        private static bool HasNaN(double[] y)
        {
            if (y == null) return false;
            foreach (double value in y) if (double.IsNaN(value)) return true;
            return false;
        }
        private static bool Same(double[] left, double[] right)
        {
            if (left == null || right == null || left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++)
                if (left[i] != right[i] && !(double.IsNaN(left[i]) && double.IsNaN(right[i]))) return false;
            return true;
        }
        internal static int SparsePassed, SparseFailed;
        private static void SparseCheck(bool ok, string name)
        {
            Console.WriteLine((ok ? "  [PASS] CAP-D81: " : "  [FAIL] CAP-D81: ") + name);
            if (ok) SparsePassed++; else SparseFailed++;
        }
        internal static int RunSparseCases(out int failed)
        {
            SparsePassed = SparseFailed = 0;
            var chart = new FakeChart();
            chart.Line(0).ResamplingMode = SciChart.Data.Numerics.ResamplingMode.Mid;
            chart.Line(0).DrawNaNAs = LineDrawMode.ClosedLines;
            chart.Line(1).ResamplingMode = SciChart.Data.Numerics.ResamplingMode.MinMax;
            FakeChart.Budget(4);
            SparseCheck(chart.CaptureSparseBucketBudget(100) == 2,
                "a small Append cap is divided before the worker reads its buckets");
            FakeChart.Budget(0);
            SparseCheck(chart.CaptureSparseBucketBudget(200000) == 4096 && chart.CaptureSparseBucketBudget(3) == 3,
                "the unarmed cap still obeys the 4096 bucket ceiling and a smaller request");
            bool rejected = false;
            try { chart.CaptureSparseBucketBudget(0); } catch (ArgumentOutOfRangeException) { rejected = true; }
            SparseCheck(rejected, "an invalid worker budget is rejected");
            FakeChart.Budget(6);
            var x = new[] { 0.0, 1, 2, 2, 3 };
            var y = new[] { 1.0, double.NaN, 4, double.NaN, 5 };
            chart.SetCaptureSparseData(0, x, y);
            var series = chart.Series(0);
            SparseCheck(Same(series.X, x) && Same(series.Y, y),
                "breaks and duplicate-index edge representatives cross Append unchanged");
            SparseCheck(chart.Line(0).ResamplingMode == SciChart.Data.Numerics.ResamplingMode.None
                && chart.Line(0).DrawNaNAs == LineDrawMode.Gaps && chart.InGapMode(0),
                "the sparse line requests gap mode without native resampling");
            var law = series.DataDistributionCalculator as UserDefinedDistributionCalculator<double, double>;
            SparseCheck(law != null && law.IsSortedAscending && !law.IsEvenlySpaced && law.ContainsNaN
                && !chart.HasUniformMirror(0), "the sparse distribution and cursor mirror do not claim a uniform grid");
            SparseCheck(chart.Line(1).ResamplingMode == SciChart.Data.Numerics.ResamplingMode.MinMax && !chart.InGapMode(1),
                "another line does not inherit the protected mode");
            var input = new[] { double.PositiveInfinity, 2.0, double.NegativeInfinity };
            chart.SetCaptureSparseData(0, new[] { 0.0, 1, 2 }, input);
            SparseCheck(double.IsNaN(chart.Series(0).Y[0]) && double.IsNaN(chart.Series(0).Y[2])
                && double.IsPositiveInfinity(input[0]) && double.IsNegativeInfinity(input[2]),
                "transform overflow becomes breaks without mutating the caller's array");
            series = chart.Series(0); rejected = false;
            try { chart.SetCaptureSparseData(0, new[] { 0.0, double.NaN }, new[] { 1.0, 2 }); }
            catch (ArgumentException) { rejected = true; }
            SparseCheck(rejected && object.ReferenceEquals(series, chart.Series(0)) && chart.InGapMode(0),
                "non-finite X is refused before replacing the safe old series");
            rejected = false;
            try { chart.SetCaptureSparseData(0, new[] { 2.0, 1 }, new[] { 1.0, 2 }); }
            catch (ArgumentException) { rejected = true; }
            SparseCheck(rejected && object.ReferenceEquals(series, chart.Series(0)),
                "unsorted coordinates are refused before the old series is touched");
            rejected = false;
            try { chart.SetCaptureSparseData(0, new double[7], new double[7]); }
            catch (ArgumentException) { rejected = true; }
            SparseCheck(rejected && object.ReferenceEquals(series, chart.Series(0)),
                "over-budget data are refused rather than refolded across NaNs");
            rejected = false;
            try { chart.SetCaptureSparseData(0, new double[1], new double[2]); }
            catch (ArgumentException) { rejected = true; }
            SparseCheck(rejected && object.ReferenceEquals(series, chart.Series(0)),
                "mismatched arrays cannot replace a safe chart series");
            chart.SetParametricData(0, new[] { 1.0, 2 }, new[] { 3.0, 4 });
            SparseCheck(!chart.InGapMode(0) && chart.Line(0).ResamplingMode == SciChart.Data.Numerics.ResamplingMode.Mid
                && chart.Line(0).DrawNaNAs == LineDrawMode.ClosedLines,
                "a later ordinary X-Y view restores the original line policy");
            FakeChart.Budget(0);
            failed = SparseFailed;
            return SparsePassed;
        }

        internal static int Run(out int failed)
        {
            Passed = Failed = 0;
            var samples = new[] { 0.0, 1, 2, 3, 4, 5, 6, 7 };
            var seams = new[] { 4 };
            var chart = new FakeChart();
            chart.Line(0).ResamplingMode = SciChart.Data.Numerics.ResamplingMode.Mid;
            chart.Line(0).DrawNaNAs = LineDrawMode.ClosedLines;
            chart.Line(1).ResamplingMode = SciChart.Data.Numerics.ResamplingMode.MinMax;
            FakeChart.Budget(8);
            int hidden = chart.SetCaptureTraceData(0, samples, 1, 0, 100, seams);
            var output = chart.Series(0);
            var expected = Core.Capture.CaptureTraceProjection.Create(samples, seams, 1, 0, 2);
            Check(hidden == 0 && output.X.Length == 8 && Same(output.X, expected.X) && Same(output.Y, expected.Y)
                && HasNaN(output.Y), "the chart handoff respects the final point cap without refolding away a break");
            Check(chart.Line(0).ResamplingMode == SciChart.Data.Numerics.ResamplingMode.None
                && chart.Line(0).DrawNaNAs == LineDrawMode.Gaps,
                "gap mode requests no downstream resampling and treats NaNs as gaps");
            var distribution = output.DataDistributionCalculator as UserDefinedDistributionCalculator<double, double>;
            Check(distribution != null && distribution.IsSortedAscending && !distribution.IsEvenlySpaced && distribution.ContainsNaN,
                "the chart series declares sorted uneven data and the presence of NaN breaks");
            Check(chart.Line(1).ResamplingMode == SciChart.Data.Numerics.ResamplingMode.MinMax
                && !chart.InGapMode(1), "the override is per line, not global");
            Check(!chart.HasUniformMirror(0) && chart.Invalidations > 0,
                "the irregular projection invalidates the uniform cursor/overview mirror");
            chart.SetCaptureTraceData(0, samples, 1, 0, 2, seams);
            FakeChart.Budget(0);
            chart.SetLineData(0, samples, 1, 0, 2);
            Check(!chart.InGapMode(0) && chart.Line(0).ResamplingMode == SciChart.Data.Numerics.ResamplingMode.Mid
                && chart.Line(0).DrawNaNAs == LineDrawMode.ClosedLines && chart.HasUniformMirror(0),
                "multiple gap redraws restore the original settings and static mirror on a normal view");
            chart.SetCaptureTraceData(0, samples, 1, 0, 2, seams);
            bool threw = false;
            try { chart.SetLineData(0, samples, double.NaN, 0, 2); } catch (ArgumentOutOfRangeException) { threw = true; }
            Check(threw && chart.InGapMode(0) && chart.Line(0).ResamplingMode == SciChart.Data.Numerics.ResamplingMode.None
                && HasNaN(chart.Series(0).Y), "a refused replacement leaves the old gap trace in a safe mode");
            chart.SetParametricData(0, new[] { 1.0, 2 }, new[] { 3.0, 4 });
            Check(!chart.InGapMode(0) && chart.Line(0).ResamplingMode == SciChart.Data.Numerics.ResamplingMode.Mid
                && chart.Series(0).AcceptsUnsortedData, "parametric replacement restores settings before installing its own series");
            chart.SetCaptureTraceData(0, samples, 1, 0, 2, seams);
            chart.BeginStream(200, 200);
            Check(!chart.InGapMode(0) && chart.Line(0).ResamplingMode == SciChart.Data.Numerics.ResamplingMode.Mid
                && chart.Series(0).FifoCapacity == 200, "BeginStream restores the line and creates its own FIFO");
            chart.SetCaptureTraceData(0, samples, 1, 0, 2, seams);
            chart.RestartStreamKeepingSeries(200);
            Check(!chart.InGapMode(0) && chart.Line(0).ResamplingMode == SciChart.Data.Numerics.ResamplingMode.Mid
                && chart.Series(0).FifoCapacity == 2100000, "the fixed-FIFO restart cannot reuse a gap trace or its policy");
            chart.SetCaptureTraceData(0, samples, 1, 0, 2, seams);
            var gapSeries = chart.Series(0);
            var liveSeries = chart.Ensure(0);
            Check(!chart.InGapMode(0) && !object.ReferenceEquals(gapSeries, liveSeries)
                && chart.Line(0).ResamplingMode == SciChart.Data.Numerics.ResamplingMode.Mid,
                "direct stream append cannot reuse a file series or leave no-resampling armed");
            chart.SetCaptureTraceData(0, samples, 1, 0, 2, seams);
            chart.ClearLine(0);
            Check(!chart.InGapMode(0) && chart.Line(0).DataSeries == null
                && chart.Line(0).ResamplingMode == SciChart.Data.Numerics.ResamplingMode.Mid,
                "ClearLine detaches the gap series and restores the prior settings");
            chart.SetCaptureTraceData(0, samples, 1, 0, 2, seams);
            chart.SetCaptureTraceData(1, samples, 1, 0, 2, seams);
            chart.ClearAll();
            Check(!chart.InGapMode(0) && !chart.InGapMode(1) && chart.Line(0).DataSeries == null
                && chart.Line(1).ResamplingMode == SciChart.Data.Numerics.ResamplingMode.MinMax,
                "ClearAll restores each line's own policy");
            chart.SetCaptureTraceData(0, samples, 1, 0, 2, seams);
            var before = chart.Series(0); threw = false;
            try { chart.SetCaptureTraceData(0, samples, 1, 0, 2, new[] { 4, 3 }); } catch (ArgumentException) { threw = true; }
            Check(threw && chart.InGapMode(0) && object.ReferenceEquals(before, chart.Series(0))
                && chart.Line(0).DrawNaNAs == LineDrawMode.Gaps,
                "invalid replacement input leaves the previous safe trace intact");
            FakeChart.Budget(4);
            hidden = chart.SetCaptureTraceData(0, samples, 1, 0, 100, seams);
            Check(chart.Series(0).Y.Length == 4 && hidden == 1 && HasNaN(chart.Series(0).Y),
                "at the minimum armed cap an unrepresentable internal seam is hidden, not joined");
            FakeChart.Budget(0);
            failed = Failed;
            return Passed;
        }
    }
}
