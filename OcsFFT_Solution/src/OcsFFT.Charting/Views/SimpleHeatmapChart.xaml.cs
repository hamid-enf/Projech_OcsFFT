// =====================================================================
// ENF OcsFFT — Charting / Views / SimpleHeatmapChart.xaml.cs
// ---------------------------------------------------------------------------
// Heatmap façade for spectrograms. The app-side views call SetData with a
// 2D array [y][x] plus uniform axis steps, pin the color range and the
// axis ranges — nothing else. This file is one of the two places that
// touch SciChart (the boundary rule); the heatmap API surface is pinned
// to the members verified against the shipped v8 DLL metadata:
// UniformHeatmapDataSeries(TZ[,], xStart, xStep, yStart, yStep, metadata),
// FastUniformHeatmapRenderableSeries.ColorMap (HeatmapColorPalette with
// Minimum/Maximum/GradientStops), NumericAxis.VisibleRange.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Controls;
using SciChart.Charting.Visuals.Annotations;
using SciChart.Charting.Visuals.Axes;
using SciChart.Charting.Visuals.Events;
using SciChart.Charting.Visuals.RenderableSeries;

namespace Enf.OcsFFT.Charting.Views
{
    public partial class SimpleHeatmapChart : UserControl
    {
        // Stage 5.7: live-waterfall state. The stream owns ONE preallocated
        // array — S10b-03 (the V2 audit's shift item, R45): a 2x-capacity
        // RING (bin rows x 2 x frame columns). Writes APPEND at the
        // physical front; the compaction (copy the newest `capacity`
        // columns to the physical head) runs only when the front reaches
        // the ring's end — ONCE per `capacity` frames, amortized to ~bins
        // doubles per frame. The old law shifted the whole matrix left on
        // EVERY push (bins x capacity per push — 19 MB at 4096 x 600, and
        // the STFT live grid reaches 2049 x 4800 = 78 MB per push). The
        // resident memory doubles (the report's own trade); the visible
        // window stays the newest `capacity` frames. No per-frame
        // allocations (the R46 lesson).
        private double[,] _streamZ;
        private int _streamBins;
        private int _streamCapacity;   // S10b-03: the VISIBLE window's width (the ring is 2x)
        private int _streamFront;      // S10b-03: the physical write column, in [0, 2*capacity]
        private long _streamTotal;     // S10b-03: frames written since BeginStream/reset
        private int _streamFrames;
        private double _streamXStep;   // hop seconds
        private double _streamYStep;   // bin width Hz
        private VerticalLineAnnotation _timeMarker;
        private HorizontalLineAnnotation _freqMarker;

        /// <summary>Raised while/after the time marker is dragged (its X1 in seconds).</summary>
        public event Action<double> TimeMarkerMoved;
        /// <summary>Raised while/after the frequency marker is dragged (its Y1 in Hz).</summary>
        public event Action<double> FreqMarkerMoved;

        // Stage 5.7: the palette lives in Resources (shared with the legend);
        // resolved once so SetColorRange can still reach it. (The type is
        // SciChart.Charting.Visuals.RenderableSeries.HeatmapColorPalette —
        // short name: the file already imports that namespace.)
        // R82: NOT readonly — SetColormap swaps the palette instance (the
        // readonly assignment killed the R81 build: the Charting assembly
        // failed and every chart tag in the App XAMLs cascaded).
        private HeatmapColorPalette _palette;

        // R282at-B51 (his persistence «not responding» report): the heatmap
        // handoff is a SciChart ingestion path too — and it was the ONE the
        // bisect family forgot. SetData builds a FRESH
        // UniformHeatmapDataSeries and hands SciChart the WHOLE 2D payload
        // on EVERY call (the persistence display tick: 256x200 = 51,200
        // cells ~ 409 KB per tick, plus the per-call series churn — the
        // R282y disease and the B49 payload class, uncapped; the
        // spectrogram/scalogram/eye windows ride the same sink). The arms
        // now cover every heatmap handoff, mirroring the line path's
        // family: off cuts the handoff (the map still computes — only
        // SciChart is spared), slow hands it over at most once a second,
        // drop shows a 2x2 stub (visible, honest — the line path's
        // 2-point twin), budget:N max-pools the payload down to <= N
        // cells (the phosphor MAX law: a pooled cell keeps the brightest
        // of its cells — peaks never dim, the min/max fold's extremum
        // guarantee for grids).
        private static readonly string SinkMode =
            Environment.GetEnvironmentVariable("OCSFFT_CHART_SINK") ?? "";
        private static readonly bool SinkOff =
            string.Equals(SinkMode, "off", StringComparison.OrdinalIgnoreCase);
        private static readonly bool SinkSlow =
            string.Equals(SinkMode, "slow", StringComparison.OrdinalIgnoreCase);
        private static readonly bool SinkDrop =
            string.Equals(SinkMode, "drop", StringComparison.OrdinalIgnoreCase);
        private static readonly int SinkBudgetCap = ParseSinkBudgetCap(SinkMode);

        // S10b-01 (the V2 audit's heatmap item): the DEFAULT cell budget.
        // The arms above were env-only — an un-instrumented bench handed
        // SciChart the WHOLE bins x capacity grid per call (the STFT live
        // grid reaches 2049 x 4800 = 9.8M cells; the scalogram's one-shot
        // SetData 96 x 32768 = 3.1M). The default caps the payload at
        // 1,000,000 cells, max-pooled with the axis steps SCALED by the
        // pooling factors — the pooled span is EXACT (each pooled cell
        // spans a whole block of original cells; the env arm's old shape
        // kept the original steps and compressed the display into the
        // top-left corner). The common displays are identity: the
        // persistence grid (256x200 = 51,200) and the STFT's default
        // (513x300 = 154k) sit far under it. The report's own recommendation
        // (a push-rate throttle + series reuse via UpdateZValues) needs
        // bench experimentation — deferred with named prerequisites.
        private const int DefaultCellBudget = 1000 * 1000;

        /// <summary>S10b-01: the EFFECTIVE cell budget — the env arm's
        /// budget:N when armed, the default when not.</summary>
        private int CellCap
        {
            get { return SinkBudgetCap > 0 ? SinkBudgetCap : DefaultCellBudget; }
        }
        private int _lastSinkMs;               // the slow arm's 1/s gate
        private double[,] _poolScratch;        // the budget arm's pooled grid (reused)

        private static readonly double[,] SinkDropStub = { { 0.0, 1.0 }, { 1.0, 2.0 } };

        private static int ParseSinkBudgetCap(string mode)
        {
            if (string.IsNullOrEmpty(mode)) return 0;
            mode = mode.Trim();
            if (!mode.StartsWith("budget:", StringComparison.OrdinalIgnoreCase)) return 0;
            int cap;
            if (int.TryParse(mode.Substring(7).Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out cap) && cap > 0)
            {
                return cap;
            }
            return 0;
        }

        /// <summary>R282at-B51: the budget arm's heatmap half — max-pool
        /// the grid down to at most SinkBudgetCap cells. Identity when the
        /// grid already fits. The scratch is reused (zero steady-state
        /// allocation).</summary>
        private double[,] PoolGrid(double[,] z)
        {
            return PoolGrid(z, CellCap);
        }

        private double[,] PoolGrid(double[,] z, int cap)
        {
            int yBins = z.GetLength(0);
            int xBins = z.GetLength(1);
            int cells = yBins * xBins;
            if (cells <= cap) return z;
            double scale = Math.Sqrt((double)cap / cells);
            int py = Math.Max(1, (int)Math.Floor(yBins * scale));
            int px = Math.Max(1, (int)Math.Floor(xBins * scale));
            if (_poolScratch == null || _poolScratch.GetLength(0) != py
                || _poolScratch.GetLength(1) != px)
            {
                _poolScratch = new double[py, px];
            }
            for (int dy = 0; dy < py; dy++)
            {
                int y0 = dy * yBins / py;      // integer block edges — the last block absorbs the remainder
                int y1 = Math.Max(y0 + 1, (dy + 1) * yBins / py);
                for (int dx = 0; dx < px; dx++)
                {
                    int x0 = dx * xBins / px;
                    int x1 = Math.Max(x0 + 1, (dx + 1) * xBins / px);
                    double m = z[y0, x0];
                    for (int y = y0; y < y1; y++)
                    {
                        for (int x = x0; x < x1; x++)
                        {
                            double v = z[y, x];
                            if (v > m) m = v;
                        }
                    }
                    _poolScratch[dy, dx] = m;
                }
            }
            return _poolScratch;
        }

        /// <summary>R81 (stage 7.5): a visible axis range changed (user zoom or
        /// programmatic) — zoom-linked views (the spectrum slice) follow.</summary>
        public event EventHandler ViewChanged;

        public SimpleHeatmapChart()
        {
            Enf.OcsFFT.Charting.ChartingBoot.EnsureInitialized();
            InitializeComponent();
            _palette = (HeatmapColorPalette)FindResource("SpectroPalette");
            Core.Log.Info("Chart sink: the HEATMAP handoffs carry a DEFAULT cell budget of "
                + DefaultCellBudget.ToString("N0", CultureInfo.InvariantCulture)
                + " cells (S10b-01, axis-exact max-pooling — peaks kept, the span exact).");
            if (SinkOff || SinkSlow || SinkDrop || SinkBudgetCap > 0)
            {
                Core.Log.Info("Chart sink arms cover the HEATMAP handoffs (R282at-B51): off cuts the SciChart handoff, slow hands it over at most 1x/s, drop shows a 2x2 stub, budget:N max-pools the payload to at most N cells (peaks kept) — every SetData caller (persistence, spectrogram, scalogram, eye).");
            }
            // R81: zoom-linked axes — both axes announce every visible-range
            // change (the echo of our own SetAxisRanges included; listeners
            // that care suppress it themselves).
            ((NumericAxis)Chart.XAxis).VisibleRangeChanged += OnAxisViewChanged;
            ((NumericAxis)Chart.YAxis).VisibleRangeChanged += OnAxisViewChanged;
        }

        private void OnAxisViewChanged(object sender, VisibleRangeChangedEventArgs e)
        {
            var handler = ViewChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        /// <summary>R81: the currently visible axis ranges (false until both axes carry a range).</summary>
        public bool TryGetVisibleRanges(out double xMin, out double xMax,
            out double yMin, out double yMax)
        {
            xMin = 0.0; xMax = 0.0; yMin = 0.0; yMax = 0.0;
            try
            {
                var xAxis = Chart.XAxis;
                var yAxis = Chart.YAxis;
                if (xAxis == null || yAxis == null
                    || xAxis.VisibleRange == null || yAxis.VisibleRange == null)
                {
                    return false;
                }
                xMin = Convert.ToDouble(xAxis.VisibleRange.Min);
                xMax = Convert.ToDouble(xAxis.VisibleRange.Max);
                yMin = Convert.ToDouble(yAxis.VisibleRange.Min);
                yMax = Convert.ToDouble(yAxis.VisibleRange.Max);
                return xMax > xMin && yMax > yMin;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// R81 (stage 7.5): swap the colormap — the series palette AND the
        /// legend gradient move together, the dB range is preserved. Stops
        /// run offset 0..1, low (minimum dB) to high.
        /// </summary>
        /// <summary>R198 (wave 2): route both axes' ticks through the
        /// mirror-pinned EngineeringFormat (Si = "1 k", "100 µ"; Plain =
        /// rows/indices). The titles stay with SetAxisTitles.</summary>
        public void SetAxisTicks(AxisTickStyle xTicks, AxisTickStyle yTicks)
        {
            ((NumericAxis)Chart.XAxis).LabelProvider =
                new EngineeringLabelProvider(xTicks);
            ((NumericAxis)Chart.YAxis).LabelProvider =
                new EngineeringLabelProvider(yTicks);
        }

        public void SetColormap(System.Windows.Media.GradientStop[] stops)
        {
            if (stops == null || stops.Length < 2) throw new ArgumentNullException("stops");
            var palette = new HeatmapColorPalette();
            palette.Minimum = _palette.Minimum;
            palette.Maximum = _palette.Maximum;
            foreach (System.Windows.Media.GradientStop stop in stops)
            {
                palette.GradientStops.Add(
                    new System.Windows.Media.GradientStop(stop.Color, stop.Offset));
            }
            Heatmap.ColorMap = palette;
            _palette = palette;

            var brush = new System.Windows.Media.LinearGradientBrush();
            brush.StartPoint = new System.Windows.Point(0, 1);   // vertical: bottom = minimum
            brush.EndPoint = new System.Windows.Point(0, 0);
            foreach (System.Windows.Media.GradientStop stop in stops)
            {
                brush.GradientStops.Add(
                    new System.Windows.Media.GradientStop(stop.Color, stop.Offset));
            }
            brush.Freeze();
            Legend.ColorMap = brush;
        }

        /// <summary>
        /// Replace the heatmap: z[y, x] with uniform cell steps — the cell
        /// [y, x] spans [yStart + y·yStep, +yStep) × [xStart + x·xStep, +xStep).
        /// Pass the full 2D array (the data series is static per analysis).
        /// </summary>
        public void SetData(double[,] z, double xStart, double xStep, double yStart, double yStep)
        {
            if (z == null) throw new ArgumentNullException("z");
            // R282at-B51: the bisect family guards the handoff — the whole
            // payload-and-churn path stops at this gate (the map, the decay
            // and the drain keep running in every mode; only what SciChart
            // ingests changes).
            if (SinkOff) return;
            if (SinkDrop)
            {
                z = SinkDropStub;   // the visible 2x2 stub — the line path's 2-point twin
            }
            else if (SinkSlow)
            {
                int nowMs = Environment.TickCount;
                if (_lastSinkMs != 0 && nowMs - _lastSinkMs < 1000) return;
                _lastSinkMs = nowMs;
            }
            else
            {
                // S10b-01: the budget is the DEFAULT now (the env arm only
                // overrode it). The pooled steps SCALE with the pooling
                // factors so the pooled span is EXACT — the old env shape
                // kept the original steps and the pooled display covered
                // only px/xBins of the axis span.
                int yBins0 = z.GetLength(0);
                int xBins0 = z.GetLength(1);
                z = PoolGrid(z);
                if (z.GetLength(0) != yBins0 || z.GetLength(1) != xBins0)
                {
                    yStep = yStep * yBins0 / z.GetLength(0);
                    xStep = xStep * xBins0 / z.GetLength(1);
                }
            }
            var series = new SciChart.Charting.Model.DataSeries.Heatmap2DArrayDataSeries
                .UniformHeatmapDataSeries<double, double, double>(z, xStart, xStep, yStart, yStep, null);
            Heatmap.DataSeries = series;
        }

        /// <summary>Color scale range (dB for spectrograms) — palette AND legend stay in sync (one instance).</summary>
        public void SetColorRange(double minimum, double maximum)
        {
            // S10b-02 (the V2 audit's range item): maximum <= minimum is
            // FALSE for NaN — a NaN range reached the palette and every
            // cell rendered against NaN. The positive form refuses NaN,
            // ±Inf-equal and backwards ranges alike.
            if (!(maximum > minimum)) throw new ArgumentOutOfRangeException("maximum");
            _palette.Minimum = minimum;
            _palette.Maximum = maximum;
            Legend.Minimum = minimum;   // stage 5.7: the legend's label range
            Legend.Maximum = maximum;   // (its ColorMap is a static Brush)
        }

        /// <summary>Show/hide the colormap legend (stage 5.7).</summary>
        public void ShowLegend(bool visible)
        {
            Legend.Visibility = visible ? System.Windows.Visibility.Visible
                                        : System.Windows.Visibility.Collapsed;
        }

        // ------------------------------------------------------------------
        // Stage 5.7: live waterfall (streaming rows) + draggable markers.
        // ------------------------------------------------------------------
        /// <summary>
        /// Start the live waterfall: capacity frames x bins cells, X = frame
        /// start time with the given step (hop seconds), Y = frequency with
        /// the given step (bin width Hz). The chart starts blank; feed frames
        /// with <see cref="PushStreamFrames"/>.
        /// </summary>
        public void BeginStream(int frameCapacity, int bins,
            double xStepSeconds, double yStepHz)
        {
            if (frameCapacity < 1) throw new ArgumentOutOfRangeException("frameCapacity");
            if (bins < 1) throw new ArgumentOutOfRangeException("bins");
            if (xStepSeconds <= 0) throw new ArgumentOutOfRangeException("xStepSeconds");
            if (yStepHz <= 0) throw new ArgumentOutOfRangeException("yStepHz");
            _streamZ = new double[bins, 2 * frameCapacity];   // S10b-03: the 2x ring
            // R83: unwritten cells read as BELOW any display floor (-240 dB
            // = SpectrumAnalyzer.DbFloor) so they render in the DARKEST
            // color. The zero-initialized array painted every not-yet-written
            // cell as 0 dB = the TOP of the palette (yellow/orange) whenever
            // the view showed them (zoom-out; the pre-R83 ring bug).
            for (int b = 0; b < bins; b++)
            {
                for (int c = 0; c < _streamZ.GetLength(1); c++)
                {
                    _streamZ[b, c] = -240.0;
                }
            }
            _streamBins = bins;
            _streamCapacity = frameCapacity;   // S10b-03: the window; the ring carries 2x
            _streamFront = 0;
            _streamTotal = 0;
            _streamFrames = 0;   // frames currently valid in the window
            _streamXStep = xStepSeconds;
            _streamYStep = yStepHz;
            Heatmap.DataSeries = null;
        }

        /// <summary>
        /// Append frames (oldest first). The VISIBLE window keeps the newest
        /// frameCapacity frames of the 2x-capacity ring (S10b-03, R45: no
        /// per-push shift — the compaction runs once per capacity frames);
        /// the series is rebound over the ring (or the pooled window) with
        /// the visible span mapping to the frames' own times, the OLDEST
        /// visible frame at <paramref name="firstFrameTimeSeconds"/>. No
        /// per-frame allocations after the initial BeginStream.
        /// </summary>
        public void PushStreamFrames(List<double[]> framesOldestFirst, double firstFrameTimeSeconds)
        {
            if (_streamZ == null) throw new InvalidOperationException("Call BeginStream first.");
            if (framesOldestFirst == null) throw new ArgumentNullException("framesOldestFirst");
            if (framesOldestFirst.Count == 0) return;   // honest no-op
            int capacity = _streamCapacity;
            int ringWidth = _streamZ.GetLength(1);   // S10b-03: 2 x capacity
            int add = Math.Min(framesOldestFirst.Count, capacity);   // the newest `capacity` of the batch

            // R83: CORRECT window semantics — the visible count GROWS to
            // capacity and only the OVERFLOW falls off the left. The 5.7
            // code shifted left by `add` on EVERY push, so the count never
            // exceeded one batch: each tick erased the previous frames, the
            // never-written cells stayed 0 dB (= the color CEILING) and
            // ~94% of the window filled with yellow while the axis scrolled
            // on (the "first moment fine, then it breaks" live-mode
            // report). S10b-03 (R45): the WINDOW is now the newest columns
            // of the 2x ring — no per-push shift at all.

            // S10b-02 (the V2 audit's finite-guard item): -Inf (log10(0),
            // a zero-power dB) and NaN reached the colour texture raw. The
            // palette's own range is the law: anything not strictly inside
            // clamps to the nearest edge — visually identical to the
            // palette's own clamping, the texture stays finite.
            double guardFloor = _palette.Minimum;
            double guardCeiling = _palette.Maximum;

            // S10b-03 (the V2 audit's shift item — the report's own
            // design, R45): append the newest frames at the physical
            // front; CompactRing runs only when the front reaches the
            // ring's end (once per `capacity` frames — amortized ~bins
            // doubles per frame; the old law moved bins x capacity per
            // push). A mid-batch compaction loses nothing: the frames
            // written so far this batch are the newest, and the newest
            // `capacity` columns are exactly what the compaction keeps.
            for (int i = framesOldestFirst.Count - add; i < framesOldestFirst.Count; i++)
            {
                double[] row = framesOldestFirst[i];
                if (row == null || row.Length < _streamBins)
                {
                    throw new ArgumentException("Frame " + i + " carries fewer than " + _streamBins + " bins.");
                }
                if (_streamFront == ringWidth)
                {
                    CompactRing();
                }
                int col = _streamFront;
                for (int b = 0; b < _streamBins; b++)
                {
                    double v = row[b];
                    if (!(v > guardFloor)) v = guardFloor;
                    else if (!(v < guardCeiling)) v = guardCeiling;
                    _streamZ[b, col] = v;
                }
                _streamFront++;
                _streamTotal++;
            }
            _streamFrames = (int)Math.Min(_streamTotal, capacity);

            // S10b-01: the STREAM handoff rides the sink family at last —
            // the B51 arms covered SetData only, and the live waterfall
            // built a fresh series on the WHOLE bins x capacity array
            // every push (the STFT live grid reaches 9.8M cells), with no
            // off/slow arm at all. The matrix stays current in every mode
            // (the ring law above); only what SciChart ingests changes.
            if (SinkOff) return;
            if (SinkSlow)
            {
                int nowMs = Environment.TickCount;
                if (_lastSinkMs != 0 && nowMs - _lastSinkMs < 1000) return;
                _lastSinkMs = nowMs;
            }
            double[,] handoff;
            double useXStep = _streamXStep;
            double useYStep = _streamYStep;
            double xStart;
            if (SinkDrop)
            {
                handoff = SinkDropStub;   // the visible 2x2 stub
                xStart = firstFrameTimeSeconds;
            }
            else
            {
                int visible = _streamFrames;
                int lo = _streamFront - visible;   // the window's first physical column
                long ringCells = (long)_streamBins * ringWidth;
                if (ringCells <= CellCap)
                {
                    // S10b-03: the ring fits the budget — hand it WHOLE.
                    // The series starts at the PHYSICAL column 0's time;
                    // the caller's pinned axis shows exactly the visible
                    // span (a manual zoom-out may reveal the ring's older
                    // half — real data at true times, never ghosts). The
                    // per-push shift is gone entirely on this path.
                    handoff = _streamZ;
                    xStart = firstFrameTimeSeconds - lo * _streamXStep;
                }
                else
                {
                    // S10b-03 + S10b-01: the ring exceeds the cell budget —
                    // hand the pooled WINDOW (identity when it fits: a
                    // plain window copy, never worse than the old shift;
                    // pooled with scaled steps otherwise — the span stays
                    // EXACT over the visible frames).
                    int binsFull = _streamBins;
                    int colsFull = visible;
                    double[,] pooled = PoolWindowColumns(_streamZ, lo, visible, CellCap);
                    handoff = pooled;
                    useYStep = _streamYStep * binsFull / pooled.GetLength(0);
                    useXStep = _streamXStep * colsFull / pooled.GetLength(1);
                    xStart = firstFrameTimeSeconds;
                }
            }
            var series = new SciChart.Charting.Model.DataSeries.Heatmap2DArrayDataSeries
                .UniformHeatmapDataSeries<double, double, double>(
                    handoff, xStart, useXStep, 0.0, useYStep, null);
            Heatmap.DataSeries = series;
        }

        /// <summary>S10b-03 (R45): the amortized compaction — copy the
        /// newest `capacity` columns to the physical head. Runs when the
        /// write front reaches the ring's end, i.e. once per `capacity`
        /// frames: the steady-state cost is ~bins doubles per frame (the
        /// old law shifted bins x capacity on EVERY push — 19 MB at
        /// 4096 x 600, 78 MB at the STFT live grid's 2049 x 4800).
        /// UI-thread only (the push arm's own helper).</summary>
        private void CompactRing()
        {
            int width = _streamZ.GetLength(1);
            for (int b = 0; b < _streamBins; b++)
            {
                Array.Copy(_streamZ, b * width + _streamCapacity,
                    _streamZ, b * width, _streamCapacity);
            }
            _streamFront = _streamCapacity;
        }

        /// <summary>S10b-03 (R45): pool the ring's VISIBLE WINDOW
        /// [colLo, colLo + colCount) down to at most cap cells — IDENTITY
        /// (a plain window copy) when the window already fits, pooled with
        /// axis-exact scaled steps otherwise (the PoolGrid law over a
        /// column slice). The scratch is reused (zero steady-state
        /// allocation).</summary>
        private double[,] PoolWindowColumns(double[,] z, int colLo, int colCount, int cap)
        {
            int yBins = z.GetLength(0);
            int xBins = colCount;
            int cells = yBins * xBins;
            int py, px;
            if (cells <= cap)
            {
                py = yBins;
                px = xBins;
            }
            else
            {
                double scale = Math.Sqrt((double)cap / cells);
                py = Math.Max(1, (int)Math.Floor(yBins * scale));
                px = Math.Max(1, (int)Math.Floor(xBins * scale));
            }
            if (_poolScratch == null || _poolScratch.GetLength(0) != py
                || _poolScratch.GetLength(1) != px)
            {
                _poolScratch = new double[py, px];
            }
            int width = z.GetLength(1);
            for (int dy = 0; dy < py; dy++)
            {
                int y0 = dy * yBins / py;      // integer block edges — the last block absorbs the remainder
                int y1 = Math.Max(y0 + 1, (dy + 1) * yBins / py);
                for (int dx = 0; dx < px; dx++)
                {
                    int x0 = colLo + dx * xBins / px;
                    int x1 = Math.Max(x0 + 1, colLo + (dx + 1) * xBins / px);
                    double m = z[y0, x0];
                    for (int y = y0; y < y1; y++)
                    {
                        for (int x = x0; x < x1; x++)
                        {
                            double v = z[y, x];
                            if (v > m) m = v;
                        }
                    }
                    _poolScratch[dy, dx] = m;
                }
            }
            return _poolScratch;
        }

        /// <summary>GPT-F08 (the external audit's heatmap item): the
        /// SEGMENT RESET — a monster hole killed the view list
        /// (ClearFirst); the chart's own matrix must die with it. The old
        /// shape cleared only the window's _liveRows while this matrix
        /// kept the pre-hole columns: the next PushStreamFrames appended
        /// the new rows into the OLD matrix and rebound the series at the
        /// NEW origin — the dead segment's cells rendered at the new
        /// times (a time-shifted ghost of data that never existed there).
        /// THE LAW: the matrix dies with the view list — the reset
        /// restores the BeginStream blank (the R83 -240 dB sentinel: 0 dB
        /// is a VALID strong signal value, never the empty marker), the
        /// valid count returns to zero, and the series rebinds at the new
        /// origin so the next push lands from column 0. One series
        /// allocation per segment reset — the monster-hole path is rare,
        /// the steady-state push law (R83 ring, zero per-frame
        /// allocations) is untouched.</summary>
        public void ResetStreamSegment(double firstFrameTimeSeconds)
        {
            if (_streamZ == null) throw new InvalidOperationException("Call BeginStream first.");
            int bins = _streamBins;
            int ringWidth = _streamZ.GetLength(1);   // S10b-03: the WHOLE ring dies, not just the window
            for (int b = 0; b < bins; b++)
            {
                for (int c = 0; c < ringWidth; c++)
                {
                    _streamZ[b, c] = -240.0;   // GPT-F08: the R83 blank — 0 dB is a VALID signal value, never the sentinel
                }
            }
            _streamFront = 0;    // S10b-03: the ring cursors die with the segment
            _streamTotal = 0;
            _streamFrames = 0;   // GPT-F08: the segment starts empty — the next push lands at column 0
            var series = new SciChart.Charting.Model.DataSeries.Heatmap2DArrayDataSeries
                .UniformHeatmapDataSeries<double, double, double>(
                    _streamZ, firstFrameTimeSeconds, _streamXStep, 0.0, _streamYStep, null);
            Heatmap.DataSeries = series;   // the old columns die NOW, at the new origin — not when the next push arrives
        }

        /// <summary>Leave live mode (the chart goes blank).</summary>
        public void EndStream()
        {
            _streamZ = null;
            _streamFrames = 0;
            Heatmap.DataSeries = null;
        }

        /// <summary>
        /// Add a DRAGGABLE time marker (vertical line on the X/time axis,
        /// X-only dragging). Live position via <see cref="TimeMarkerMoved"/>.
        /// Replaces any existing one.
        /// </summary>
        public void AddTimeMarker(double timeSeconds)
        {
            RemoveTimeMarker();
            _timeMarker = new VerticalLineAnnotation
            {
                X1 = timeSeconds,
                IsEditable = true,
                DragDirections = SciChart.Charting.XyDirection.XDirection,
                Stroke = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(0xFF, 0xB8, 0x3D)),
                StrokeThickness = 1
            };
            WireMarker(_timeMarker, OnTimeMarkerMoved);
            Chart.Annotations.Add(_timeMarker);
        }

        /// <summary>
        /// Add a DRAGGABLE frequency marker (horizontal line on the Y/frequency
        /// axis, Y-only dragging). Live position via <see cref="FreqMarkerMoved"/>.
        /// Replaces any existing one.
        /// </summary>
        public void AddFreqMarker(double frequencyHz)
        {
            RemoveFreqMarker();
            _freqMarker = new HorizontalLineAnnotation
            {
                Y1 = frequencyHz,
                IsEditable = true,
                DragDirections = SciChart.Charting.XyDirection.YDirection,
                Stroke = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(0x4D, 0xC3, 0xFF)),
                StrokeThickness = 1
            };
            WireMarker(_freqMarker, OnFreqMarkerMoved);
            Chart.Annotations.Add(_freqMarker);
        }

        /// <summary>The time marker's current position (seconds), null when absent.</summary>
        public double? TimeMarkerPosition
        {
            get
            {
                if (_timeMarker == null) return null;
                try { return Convert.ToDouble(_timeMarker.X1); }
                catch (Exception) { return null; }
            }
        }

        /// <summary>The frequency marker's current position (Hz), null when absent.</summary>
        public double? FreqMarkerPosition
        {
            get
            {
                if (_freqMarker == null) return null;
                try { return Convert.ToDouble(_freqMarker.Y1); }
                catch (Exception) { return null; }
            }
        }

        public void RemoveTimeMarker()
        {
            if (_timeMarker != null)
            {
                Chart.Annotations.Remove(_timeMarker);
                _timeMarker = null;
            }
        }

        public void RemoveFreqMarker()
        {
            if (_freqMarker != null)
            {
                Chart.Annotations.Remove(_freqMarker);
                _freqMarker = null;
            }
        }

        /// <summary>Remove both markers.</summary>
        public void RemoveMarkers()
        {
            RemoveTimeMarker();
            RemoveFreqMarker();
        }

        private static void WireMarker(AnnotationBase marker, System.Action onChanged)
        {
            // Live preview while dragging + the final position on release.
            // Anonymous methods adapt to SciChart's typed EventHandler<T>
            // signatures (DragDelta: AnnotationDragDeltaEventArgs).
            marker.DragDelta += delegate { onChanged(); };
            marker.DragEnded += delegate { onChanged(); };
        }

        private void OnTimeMarkerMoved()
        {
            if (_timeMarker != null)
            {
                double t;
                try { t = Convert.ToDouble(_timeMarker.X1); }
                catch (Exception) { return; }
                var h = TimeMarkerMoved;
                if (h != null) h(t);
            }
        }

        private void OnFreqMarkerMoved()
        {
            if (_freqMarker != null)
            {
                double f;
                try { f = Convert.ToDouble(_freqMarker.Y1); }
                catch (Exception) { return; }
                var h = FreqMarkerMoved;
                if (h != null) h(f);
            }
        }

        /// <summary>R261 (ENF's ask: «توی پنجرهٔ STFT هم نمایشی فرکانس رو
        /// محدود کنیم، مثل FFT — از صفر تا چه فرکانسی»): pin ONLY the
        /// frequency (Y) axis — the span boxes' law. The time axis keeps
        /// doing whatever it was doing (auto-scroll or the user's zoom).</summary>
        public void SetFreqRange(double fMin, double fMax)
        {
            // S10b-04 (the V2 audit's axis item): `<=` is FALSE for NaN — a
            // NaN range reached the axis. The positive form (the
            // SetColorRange law, R41) refuses NaN, ±Inf and backwards.
            if (!(fMax > fMin) || double.IsNaN(fMin) || double.IsInfinity(fMin)
                || double.IsNaN(fMax) || double.IsInfinity(fMax))
                throw new ArgumentOutOfRangeException("fMax");
            ((NumericAxis)Chart.YAxis).VisibleRange = new SciChart.Data.Model.DoubleRange(fMin, fMax);
        }

        /// <summary>Pin both axes to fixed ranges.</summary>
        public void SetAxisRanges(double xMin, double xMax, double yMin, double yMax)
        {
            // S10b-04: the same !(max > min) + finite law on both axes
            if (!(xMax > xMin) || double.IsNaN(xMin) || double.IsInfinity(xMin)
                || double.IsNaN(xMax) || double.IsInfinity(xMax))
                throw new ArgumentOutOfRangeException("xMax");
            if (!(yMax > yMin) || double.IsNaN(yMin) || double.IsInfinity(yMin)
                || double.IsNaN(yMax) || double.IsInfinity(yMax))
                throw new ArgumentOutOfRangeException("yMax");
            _homeXMin = xMin;
            _homeXMax = xMax;
            _homeYMin = yMin;
            _homeYMax = yMax;
            _hasHomeBounds = true;
            double padY = _interactiveEnabled ? (yMax - yMin) * _headroomFraction : 0.0;
            ((NumericAxis)Chart.XAxis).VisibleRange = new SciChart.Data.Model.DoubleRange(xMin, xMax);
            ((NumericAxis)Chart.YAxis).VisibleRange = new SciChart.Data.Model.DoubleRange(yMin - padY, yMax + padY);
        }

        // ---- R185: Unified Interactive Mouse Navigation (Left-Pan / Right-Zoom + Headroom) ----
        private bool _interactiveEnabled;
        private bool _interactiveWired;
        private double _headroomFraction = 0.08;
        private bool _hasHomeBounds;
        private double _homeXMin, _homeXMax = 2.0, _homeYMin = -1.0, _homeYMax = 1.0;
        private int _dragMode; // 0 = none, 1 = left-pan, 2 = right-zoom
        private System.Windows.Point _dragOriginPx;
        private double _dragStartXMin, _dragStartXMax, _dragStartYMin, _dragStartYMax;

        public void EnableInteractiveNavigation(bool enable, double headroomFraction = 0.08)
        {
            _interactiveEnabled = enable;
            _headroomFraction = (double.IsNaN(headroomFraction) || headroomFraction < 0.0) ? 0.0 : Math.Min(0.35, headroomFraction);
            if (enable && !_interactiveWired)
            {
                _interactiveWired = true;
                Chart.PreviewMouseLeftButtonDown += OnHeatmapMouseLeftDown;
                Chart.PreviewMouseRightButtonDown += OnHeatmapMouseRightDown;
                Chart.PreviewMouseMove += OnHeatmapMouseMove;
                Chart.PreviewMouseLeftButtonUp += OnHeatmapMouseUp;
                Chart.PreviewMouseRightButtonUp += OnHeatmapMouseUp;
                Chart.PreviewMouseWheel += OnHeatmapMouseWheel;
            }
        }

        public void FitToHome()
        {
            if (!_hasHomeBounds || !(_homeXMax > _homeXMin) || !(_homeYMax > _homeYMin)) return;
            double padY = _interactiveEnabled ? (_homeYMax - _homeYMin) * _headroomFraction : 0.0;
            ((NumericAxis)Chart.XAxis).VisibleRange = new SciChart.Data.Model.DoubleRange(_homeXMin, _homeXMax);
            ((NumericAxis)Chart.YAxis).VisibleRange = new SciChart.Data.Model.DoubleRange(_homeYMin - padY, _homeYMax + padY);
        }

        private void OnHeatmapMouseLeftDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (!_interactiveEnabled) return;
            if (e.ClickCount >= 2)
            {
                FitToHome();
                e.Handled = true;
                return;
            }
            if (!TryGetVisibleRanges(out _dragStartXMin, out _dragStartXMax, out _dragStartYMin, out _dragStartYMax))
                return;
            _dragOriginPx = e.GetPosition(Chart);
            _dragMode = 1;
            Chart.CaptureMouse();
            e.Handled = true;
        }

        private void OnHeatmapMouseRightDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (!_interactiveEnabled) return;
            if (!TryGetVisibleRanges(out _dragStartXMin, out _dragStartXMax, out _dragStartYMin, out _dragStartYMax))
                return;
            _dragOriginPx = e.GetPosition(Chart);
            _dragMode = 2;
            Chart.CaptureMouse();
            e.Handled = true;
        }

        private void OnHeatmapMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (!_interactiveEnabled || _dragMode == 0) return;
            double w = Math.Max(40.0, Chart.ActualWidth);
            double h = Math.Max(40.0, Chart.ActualHeight);
            System.Windows.Point cur = e.GetPosition(Chart);
            double dx = cur.X - _dragOriginPx.X;
            double dy = cur.Y - _dragOriginPx.Y;
            double spanX = _dragStartXMax - _dragStartXMin;
            double spanY = _dragStartYMax - _dragStartYMin;
            if (!(spanX > 1e-18) || !(spanY > 1e-18)) return;

            if (_dragMode == 1)
            {
                double shiftX = -(dx / w) * spanX;
                double shiftY = +(dy / h) * spanY;
                ((NumericAxis)Chart.XAxis).VisibleRange = new SciChart.Data.Model.DoubleRange(_dragStartXMin + shiftX, _dragStartXMax + shiftX);
                ((NumericAxis)Chart.YAxis).VisibleRange = new SciChart.Data.Model.DoubleRange(_dragStartYMin + shiftY, _dragStartYMax + shiftY);
            }
            else if (_dragMode == 2)
            {
                double zoomX = Math.Exp(-dx * 0.008);
                double zoomY = Math.Exp(+dy * 0.008);
                zoomX = Math.Max(0.02, Math.Min(25.0, zoomX));
                zoomY = Math.Max(0.02, Math.Min(25.0, zoomY));
                double cx = 0.5 * (_dragStartXMin + _dragStartXMax);
                double cy = 0.5 * (_dragStartYMin + _dragStartYMax);
                double hx = 0.5 * spanX * zoomX;
                double hy = 0.5 * spanY * zoomY;
                ((NumericAxis)Chart.XAxis).VisibleRange = new SciChart.Data.Model.DoubleRange(cx - hx, cx + hx);
                ((NumericAxis)Chart.YAxis).VisibleRange = new SciChart.Data.Model.DoubleRange(cy - hy, cy + hy);
            }
            e.Handled = true;
        }

        private void OnHeatmapMouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (_dragMode == 0) return;
            _dragMode = 0;
            if (Chart.IsMouseCaptured) Chart.ReleaseMouseCapture();
            e.Handled = true;
        }

        private void OnHeatmapMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            if (!_interactiveEnabled) return;
            double x0, x1, y0, y1;
            if (!TryGetVisibleRanges(out x0, out x1, out y0, out y1)) return;
            double factor = e.Delta > 0 ? 0.84 : 1.19;
            double cx = 0.5 * (x0 + x1);
            double cy = 0.5 * (y0 + y1);
            double hx = Math.Max(1e-12, 0.5 * (x1 - x0) * factor);
            double hy = Math.Max(1e-12, 0.5 * (y1 - y0) * factor);
            ((NumericAxis)Chart.XAxis).VisibleRange = new SciChart.Data.Model.DoubleRange(cx - hx, cx + hx);
            ((NumericAxis)Chart.YAxis).VisibleRange = new SciChart.Data.Model.DoubleRange(cy - hy, cy + hy);
            e.Handled = true;
        }

        /// <summary>
        /// Set the axis titles (spectrograms: time/frequency; scope
        /// persistence: time/voltage). AxisTitle is the same property the
        /// XAML of this very control sets — proven against the shipped v8
        /// DLL by the existing compiled attribute.
        /// </summary>
        public void SetAxisTitles(string xAxis, string yAxis)
        {
            if (xAxis == null || yAxis == null) throw new ArgumentNullException("xAxis");
            ((NumericAxis)Chart.XAxis).AxisTitle = xAxis;
            ((NumericAxis)Chart.YAxis).AxisTitle = yAxis;
        }

        /// <summary>Detach the data (chart goes blank); also ends live mode and removes the markers.</summary>
        public void ClearAll()
        {
            EndStream();
            RemoveMarkers();
            Heatmap.DataSeries = null;
        }
    }
}
