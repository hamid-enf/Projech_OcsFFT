// =====================================================================
// ENF OcsFFT — App / Controls / NativeSpectrogramChart.cs
// ---------------------------------------------------------------------
// 100% SciChart-free native STFT waterfall / spectrogram chart control
// for SpectrogramWindow.
//
// Rendering optimizations:
//  * WriteableBitmap (Bgra32) backed by a 256-entry precomputed color LUT
//    and a reused int[] pixel buffer (zero per-frame managed heap churn).
//  * Vertical max-pooling to <= MaxBitmapRows (512 px) during column
//    ingestion so N=4096 (2049 bins) x 4800 frames updates at 60 FPS with
//    exact peak preservation and minimal memory bandwidth.
//  * Split surfaces: PlotSurface renders the cached bitmap + grid/axes;
//    OverlaySurface renders draggable time/frequency markers and legend
//    without touching or rebuilding the heatmap bitmap.
//  * Standard native interaction via NativeGestureMath: Left-drag on
//    marker drags the marker; Left-drag on canvas pans 2D; Right-drag
//    or MouseWheel zooms exponentially around anchor; Double-click fits.
//
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Enf.OcsFFT.Charting.Native;

namespace Enf.OcsFFT.App.Controls
{
    public sealed class NativeSpectrogramChart : Grid
    {
        private sealed class PlotSurface : FrameworkElement
        {
            private readonly NativeSpectrogramChart _owner;
            public PlotSurface(NativeSpectrogramChart owner)
            {
                _owner = owner;
                ClipToBounds = true;
                Focusable = true;
            }
            protected override void OnRender(DrawingContext dc)
            {
                _owner.RenderPlot(dc, ActualWidth, ActualHeight);
            }
        }

        private sealed class OverlaySurface : FrameworkElement
        {
            private readonly NativeSpectrogramChart _owner;
            public OverlaySurface(NativeSpectrogramChart owner)
            {
                _owner = owner;
                ClipToBounds = true;
                IsHitTestVisible = false;
            }
            protected override void OnRender(DrawingContext dc)
            {
                _owner.RenderOverlay(dc, ActualWidth, ActualHeight);
            }
        }

        private const int LutSize = 256;
        private const int MaxBitmapRows = 512;
        private const int MaxStreamBitmapCols = 1200;
        private const int MaxStaticBitmapCols = 1400;

        private const double MarginLeft = 68.0;
        private const double MarginTop = 14.0;
        private const double MarginBottom = 38.0;
        private const double MarginRightWithLegend = 66.0;
        private const double MarginRightNoLegend = 16.0;

        private static readonly Brush BgBrush = Freeze(new SolidColorBrush(Color.FromRgb(13, 18, 26)));
        private static readonly Brush SurfaceBrush = Freeze(new SolidColorBrush(Color.FromRgb(19, 19, 38)));
        private static readonly Pen BorderPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(64, 78, 96))), 1.0));
        private static readonly Pen GridPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(44, 140, 170, 205))), 1.0));
        private static readonly Brush TextBrush = Freeze(new SolidColorBrush(Color.FromRgb(196, 208, 224)));
        private static readonly Brush DimBrush = Freeze(new SolidColorBrush(Color.FromRgb(136, 150, 170)));
        private static readonly Pen TimeMarkerPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(255, 184, 61))), 1.5));
        private static readonly Pen FreqMarkerPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(77, 195, 255))), 1.5));
        private static readonly Brush TimeMarkerBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 184, 61)));
        private static readonly Brush FreqMarkerBrush = Freeze(new SolidColorBrush(Color.FromRgb(77, 195, 255)));
        private static readonly Typeface UiFont = new Typeface("Segoe UI");
        private static readonly Typeface MonoFont = new Typeface("Consolas");

        private readonly PlotSurface _plotSurface;
        private readonly OverlaySurface _overlaySurface;

        private GradientStop[] _colormapStops;
        private readonly int[] _bgraLut = new int[LutSize];
        private double _colorMin = -110.0;
        private double _colorMax = 0.0;
        private bool _showLegend = true;

        private string _xTitle = "Time (s)";
        private string _yTitle = "Frequency (Hz)";
        private Enf.OcsFFT.Charting.Views.AxisTickStyle _xTicks = Enf.OcsFFT.Charting.Views.AxisTickStyle.Si;
        private Enf.OcsFFT.Charting.Views.AxisTickStyle _yTicks = Enf.OcsFFT.Charting.Views.AxisTickStyle.Si;

        // Data bounds & visible viewport
        private double _dataXMin, _dataXMax = 1.0;
        private double _dataYMin, _dataYMax = 1000.0;
        private double _viewXMin, _viewXMax = 1.0;
        private double _viewYMin, _viewYMax = 1000.0;
        private bool _hasData;
        private bool _hasExplicitView;

        // Pooled dB grid stored row-major [row * cols + col] for fast LUT re-colorization
        private bool _isStreaming;
        private double[] _pooledDb;      // [bmpRows * bmpCols]
        private int _bmpRows;
        private int _bmpCols;
        private int[] _pixelBuffer;
        private WriteableBitmap _bitmap;
        private LinearGradientBrush _legendBrush;

        // Streaming state (row-major rings of [bmpRows * capacity] so column pushes do O(newCols) LUT
        // lookups and O(bmpRows) native Array.Copy unwraps into the WriteableBitmap pixel buffer).
        private int _streamCapacity;
        private int _streamBins;
        private double _streamXStep;
        private double _streamYStep;
        private double _streamFirstTime;
        private int _streamHead;         // next ring write index [0..capacity-1]
        private int _streamCount;        // valid columns in ring [0..capacity]
        private double[] _streamDbRing;  // [bmpRows * capacity]
        private int[] _streamPxRing;     // [bmpRows * capacity]

        // Batch update suppression so multi-property changes (color range + frames + axis range)
        // coalesce into a single reblit/CommitPixels/InvalidateVisual pass.
        private int _updateDepth;
        private bool _pendingReblit;
        private bool _pendingPlotInvalidate;
        private bool _pendingOverlayInvalidate;

        // Cached static text objects for Y ticks & legend labels so live waterfall ticks
        // do not allocate FormattedText objects on every frame when range/DPI are unchanged.
        private double _cachedTextDpi = double.NaN;
        private double _cachedYTickMin = double.NaN;
        private double _cachedYTickMax = double.NaN;
        private Enf.OcsFFT.Charting.Views.AxisTickStyle _cachedYTickStyle;
        private FormattedText[] _cachedYTickTexts;
        private double _cachedLegendMin = double.NaN;
        private double _cachedLegendMax = double.NaN;
        private FormattedText _cachedLegMaxFt;
        private FormattedText _cachedLegMidFt;
        private FormattedText _cachedLegMinFt;
        private Rect _cachedClipRect;
        private RectangleGeometry _cachedClipGeo;

        // Markers
        private bool _hasTimeMarker;
        private double _timeMarkerVal;
        private bool _hasFreqMarker;
        private double _freqMarkerVal;

        // Interaction state
        private enum DragMode { None, TimeMarker, FreqMarker, Pan, Zoom }
        private DragMode _dragMode;
        private Point _dragStart;
        private Point _lastPt;
        private double _dragStartXMin, _dragStartXMax, _dragStartYMin, _dragStartYMax;

        public event Action<double> TimeMarkerMoved;
        public event Action<double> FreqMarkerMoved;
        public event EventHandler ViewChanged;

        public NativeSpectrogramChart()
        {
            _colormapStops = DefaultEnfStops();
            RebuildLutAndLegend();

            _plotSurface = new PlotSurface(this);
            _overlaySurface = new OverlaySurface(this);
            Children.Add(_plotSurface);
            Children.Add(_overlaySurface);

            _plotSurface.MouseLeftButtonDown += OnMouseLeftDown;
            _plotSurface.MouseRightButtonDown += OnMouseRightDown;
            _plotSurface.MouseMove += OnMouseMoveHandler;
            _plotSurface.MouseLeftButtonUp += OnMouseUpHandler;
            _plotSurface.MouseRightButtonUp += OnMouseUpHandler;
            _plotSurface.MouseWheel += OnMouseWheelHandler;
        }

        private static GradientStop[] DefaultEnfStops()
        {
            return new GradientStop[]
            {
                new GradientStop(Color.FromRgb(0x13, 0x13, 0x26), 0.0),
                new GradientStop(Color.FromRgb(0x1B, 0x3A, 0x6B), 0.2),
                new GradientStop(Color.FromRgb(0x1F, 0x7A, 0x8C), 0.45),
                new GradientStop(Color.FromRgb(0x3F, 0xA3, 0x4D), 0.7),
                new GradientStop(Color.FromRgb(0xE8, 0xC5, 0x16), 0.85),
                new GradientStop(Color.FromRgb(0xFF, 0x7A, 0x00), 1.0)
            };
        }

        public void BeginUpdate()
        {
            _updateDepth++;
        }

        public void EndUpdate()
        {
            if (_updateDepth <= 0)
            {
                _updateDepth = 0;
                return;
            }
            _updateDepth--;
            if (_updateDepth != 0) return;

            if (_pendingReblit)
            {
                _pendingReblit = false;
                ReblitFromCachedDb();
            }
            if (_pendingPlotInvalidate)
            {
                _pendingPlotInvalidate = false;
                _plotSurface.InvalidateVisual();
            }
            if (_pendingOverlayInvalidate)
            {
                _pendingOverlayInvalidate = false;
                _overlaySurface.InvalidateVisual();
            }
        }

        private void RequestPlotInvalidate()
        {
            if (_updateDepth > 0) _pendingPlotInvalidate = true;
            else _plotSurface.InvalidateVisual();
        }

        private void RequestOverlayInvalidate()
        {
            if (_updateDepth > 0) _pendingOverlayInvalidate = true;
            else _overlaySurface.InvalidateVisual();
        }

        public void SetAxisTicks(Enf.OcsFFT.Charting.Views.AxisTickStyle xTicks, Enf.OcsFFT.Charting.Views.AxisTickStyle yTicks)
        {
            if (_xTicks == xTicks && _yTicks == yTicks) return;
            _xTicks = xTicks;
            _yTicks = yTicks;
            _cachedYTickTexts = null;
            RequestPlotInvalidate();
        }

        public void SetAxisTitles(string xAxis, string yAxis)
        {
            if (xAxis == null || yAxis == null) throw new ArgumentNullException("xAxis");
            if (_xTitle == xAxis && _yTitle == yAxis) return;
            _xTitle = xAxis;
            _yTitle = yAxis;
            RequestPlotInvalidate();
        }

        public void ShowLegend(bool show)
        {
            if (_showLegend == show) return;
            _showLegend = show;
            RequestPlotInvalidate();
            RequestOverlayInvalidate();
        }

        public void SetColormap(GradientStop[] stops)
        {
            if (stops == null || stops.Length < 2) throw new ArgumentNullException("stops");
            _colormapStops = stops;
            RebuildLutAndLegend();
            if (_updateDepth > 0) _pendingReblit = true;
            else ReblitFromCachedDb();
            RequestPlotInvalidate();
            RequestOverlayInvalidate();
        }

        public void SetColorRange(double minimum, double maximum)
        {
            if (double.IsNaN(minimum) || double.IsInfinity(minimum)) minimum = -120.0;
            if (double.IsNaN(maximum) || double.IsInfinity(maximum) || maximum <= minimum) maximum = minimum + 1.0;
            if (Math.Abs(_colorMin - minimum) < 1e-9 && Math.Abs(_colorMax - maximum) < 1e-9) return;
            _colorMin = minimum;
            _colorMax = maximum;
            if (!(_isStreaming && _streamCount == 0))
            {
                if (_updateDepth > 0) _pendingReblit = true;
                else ReblitFromCachedDb();
            }
            RequestPlotInvalidate();
            RequestOverlayInvalidate();
        }

        public void SetAxisRanges(double xMin, double xMax, double yMin, double yMax)
        {
            if (!(xMax > xMin) || !(yMax > yMin)) return;
            if (double.IsNaN(xMin) || double.IsInfinity(xMin) || double.IsNaN(xMax) || double.IsInfinity(xMax)) return;
            if (double.IsNaN(yMin) || double.IsInfinity(yMin) || double.IsNaN(yMax) || double.IsInfinity(yMax)) return;
            _viewXMin = xMin;
            _viewXMax = xMax;
            _viewYMin = yMin;
            _viewYMax = yMax;
            _hasExplicitView = true;
            RequestPlotInvalidate();
            RequestOverlayInvalidate();
        }

        public void SetFreqRange(double yMin, double yMax)
        {
            if (!(yMax > yMin) || double.IsNaN(yMin) || double.IsInfinity(yMin) || double.IsNaN(yMax) || double.IsInfinity(yMax)) return;
            _viewYMin = yMin;
            _viewYMax = yMax;
            _hasExplicitView = true;
            RequestPlotInvalidate();
            RequestOverlayInvalidate();
        }

        public bool TryGetVisibleRanges(out double xMin, out double xMax, out double yMin, out double yMax)
        {
            xMin = _viewXMin;
            xMax = _viewXMax;
            yMin = _viewYMin;
            yMax = _viewYMax;
            return (_hasData || _hasExplicitView) && xMax > xMin && yMax > yMin;
        }

        public void SetData(double[,] z, double xStart, double xStep, double yStart, double yStep)
        {
            if (z == null) throw new ArgumentNullException("z");
            int rows = z.GetLength(0);
            int cols = z.GetLength(1);
            if (rows <= 0 || cols <= 0) return;

            _isStreaming = false;
            _dataXMin = xStart;
            _dataXMax = xStart + cols * xStep;
            _dataYMin = yStart;
            _dataYMax = yStart + rows * yStep;
            _hasData = true;
            if (!_hasExplicitView)
            {
                _viewXMin = _dataXMin;
                _viewXMax = _dataXMax;
                _viewYMin = _dataYMin;
                _viewYMax = _dataYMax;
            }

            int py = Math.Min(rows, MaxBitmapRows);
            int px = Math.Min(cols, MaxStaticBitmapCols);
            EnsureBitmapBuffers(py, px);

            for (int dy = 0; dy < py; dy++)
            {
                int y0 = dy * rows / py;
                int y1 = Math.Max(y0 + 1, (dy + 1) * rows / py);
                int rowOff = dy * px;
                for (int dx = 0; dx < px; dx++)
                {
                    int x0 = dx * cols / px;
                    int x1 = Math.Max(x0 + 1, (dx + 1) * cols / px);
                    double mx = double.NegativeInfinity;
                    for (int y = y0; y < y1; y++)
                    {
                        for (int x = x0; x < x1; x++)
                        {
                            double v = z[y, x];
                            if (!double.IsNaN(v) && v > mx) mx = v;
                        }
                    }
                    _pooledDb[rowOff + dx] = double.IsNegativeInfinity(mx) ? double.NaN : mx;
                }
            }

            ReblitFromCachedDb();
            _plotSurface.InvalidateVisual();
            _overlaySurface.InvalidateVisual();
        }

        public void BeginStream(int capacityFrames, int bins, double xStepSeconds, double yStepHz,
            int maxBitmapRows = MaxBitmapRows)
        {
            if (capacityFrames < 1) capacityFrames = 1;
            if (bins < 1) bins = 1;
            int rowCap = Math.Max(16, Math.Min(MaxBitmapRows, maxBitmapRows));
            _isStreaming = true;
            _streamCapacity = capacityFrames;
            _streamBins = bins;
            _streamXStep = xStepSeconds > 0 ? xStepSeconds : 0.001;
            _streamYStep = yStepHz > 0 ? yStepHz : 1.0;
            _streamFirstTime = 0.0;
            _streamHead = 0;
            _streamCount = 0;

            int py = Math.Min(bins, rowCap);
            int px = Math.Min(capacityFrames, MaxStreamBitmapCols);
            EnsureBitmapBuffers(py, px);
            int ringLen = capacityFrames * py;
            if (_streamDbRing == null || _streamDbRing.Length != ringLen)
                _streamDbRing = new double[ringLen];
            if (_streamPxRing == null || _streamPxRing.Length != ringLen)
                _streamPxRing = new int[ringLen];
            int emptyPixel = _bgraLut[0];
            for (int i = 0; i < ringLen; i++)
            {
                _streamDbRing[i] = -240.0;
                _streamPxRing[i] = emptyPixel;
            }
            for (int i = 0; i < _pooledDb.Length; i++)
            {
                _pooledDb[i] = -240.0;
                _pixelBuffer[i] = emptyPixel;
            }

            _dataXMin = 0.0;
            _dataXMax = capacityFrames * _streamXStep;
            _dataYMin = 0.0;
            _dataYMax = bins * _streamYStep;
            _hasData = true;
            if (!_hasExplicitView)
            {
                _viewXMin = _dataXMin;
                _viewXMax = _dataXMax;
                _viewYMin = _dataYMin;
                _viewYMax = _dataYMax;
            }

            CommitPixels();
            RequestPlotInvalidate();
            RequestOverlayInvalidate();
        }

        public void ResetStreamSegment(double firstFrameTimeSeconds)
        {
            if (!_isStreaming || _streamDbRing == null) return;
            _streamFirstTime = firstFrameTimeSeconds;
            _streamHead = 0;
            _streamCount = 0;
            int emptyPixel = _bgraLut[0];
            for (int i = 0; i < _streamDbRing.Length; i++)
            {
                _streamDbRing[i] = -240.0;
                _streamPxRing[i] = emptyPixel;
            }
            for (int i = 0; i < _pixelBuffer.Length; i++)
            {
                _pooledDb[i] = -240.0;
                _pixelBuffer[i] = emptyPixel;
            }
            _dataXMin = firstFrameTimeSeconds;
            _dataXMax = firstFrameTimeSeconds + _streamCapacity * _streamXStep;
            CommitPixels();
            RequestPlotInvalidate();
            RequestOverlayInvalidate();
        }

        public void PushStreamFrames(IList<double[]> rows, double firstFrameTimeSeconds)
        {
            PushStreamFrames(rows, firstFrameTimeSeconds, false);
        }

        public void PushStreamFrames(IList<double[]> rows, double firstFrameTimeSeconds, bool replacePrevious)
        {
            if (!_isStreaming || rows == null || rows.Count == 0 || _streamDbRing == null) return;

            int py = _bmpRows;
            int cap = _streamCapacity;
            int bins = _streamBins;
            double invSpan = _colorMax > _colorMin ? 1.0 / (_colorMax - _colorMin) : 1.0;
            int emptyPixel = _bgraLut[0];

            if (replacePrevious)
            {
                _streamHead = 0;
                _streamCount = 0;
                for (int i = 0; i < _streamDbRing.Length; i++)
                {
                    _streamDbRing[i] = -240.0;
                    _streamPxRing[i] = emptyPixel;
                }
                for (int i = 0; i < _pixelBuffer.Length; i++)
                    _pixelBuffer[i] = emptyPixel;
            }

            // If a caller pushed a bulk batch >= capacity, only process the newest `cap` columns.
            int startIdx = rows.Count > cap ? rows.Count - cap : 0;
            for (int i = startIdx; i < rows.Count; i++)
            {
                double[] frame = rows[i];
                int col = _streamHead;
                if (frame == null || frame.Length == 0)
                {
                    for (int dy = 0; dy < py; dy++)
                    {
                        int idx = dy * cap + col;
                        _streamDbRing[idx] = -240.0;
                        _streamPxRing[idx] = emptyPixel;
                    }
                }
                else if (py == bins && frame.Length == bins)
                {
                    for (int dy = 0; dy < py; dy++)
                    {
                        double v = frame[dy];
                        int idx = dy * cap + col;
                        _streamDbRing[idx] = v;
                        _streamPxRing[idx] = MapDbToBgra(v, invSpan, emptyPixel);
                    }
                }
                else
                {
                    int fLen = frame.Length;
                    for (int dy = 0; dy < py; dy++)
                    {
                        int y0 = dy * bins / py;
                        int y1 = Math.Max(y0 + 1, (dy + 1) * bins / py);
                        int idx = dy * cap + col;
                        if (y0 >= fLen)
                        {
                            _streamDbRing[idx] = -240.0;
                            _streamPxRing[idx] = emptyPixel;
                            continue;
                        }
                        if (y1 > fLen) y1 = fLen;
                        double mx = double.NegativeInfinity;
                        for (int y = y0; y < y1; y++)
                        {
                            double v = frame[y];
                            if (!double.IsNaN(v) && v > mx) mx = v;
                        }
                        double val = double.IsNegativeInfinity(mx) ? double.NaN : mx;
                        _streamDbRing[idx] = val;
                        _streamPxRing[idx] = MapDbToBgra(val, invSpan, emptyPixel);
                    }
                }
                _streamHead = (_streamHead + 1) % cap;
                if (_streamCount < cap) _streamCount++;
            }

            _streamFirstTime = firstFrameTimeSeconds;
            _dataXMin = firstFrameTimeSeconds;
            _dataXMax = firstFrameTimeSeconds + Math.Max(1, _streamCount) * _streamXStep;

            _pendingReblit = false;
            UnwrapStreamPixelsToBuffer();
            CommitPixels();
            RequestPlotInvalidate();
            RequestOverlayInvalidate();
        }

        private void UnwrapStreamPixelsToBuffer()
        {
            if (_streamPxRing == null || _pixelBuffer == null) return;
            int py = _bmpRows;
            int cap = _streamCapacity;
            int px = _bmpCols;
            int oldestCol = (_streamCount < cap) ? 0 : _streamHead;
            if (px == cap)
            {
                for (int r = 0; r < py; r++)
                {
                    int srcRow = r * cap;
                    int dstRow = (py - 1 - r) * cap;
                    if (_streamCount < cap)
                    {
                        if (_streamCount > 0)
                            Array.Copy(_streamPxRing, srcRow, _pixelBuffer, dstRow, _streamCount);
                    }
                    else if (oldestCol == 0)
                    {
                        Array.Copy(_streamPxRing, srcRow, _pixelBuffer, dstRow, cap);
                    }
                    else
                    {
                        int len1 = cap - oldestCol;
                        Array.Copy(_streamPxRing, srcRow + oldestCol, _pixelBuffer, dstRow, len1);
                        Array.Copy(_streamPxRing, srcRow, _pixelBuffer, dstRow + len1, oldestCol);
                    }
                }
                return;
            }

            // Downsample horizontally when streamCapacity exceeds MaxStreamBitmapCols (e.g. Depth=2400/4800)
            // using max-dB pooling per column bucket so WritePixels stays bounded and narrow peaks survive.
            double invSpan = _colorMax > _colorMin ? 1.0 / (_colorMax - _colorMin) : 1.0;
            int emptyPixel = _bgraLut[0];
            int validCols = _streamCount;
            for (int r = 0; r < py; r++)
            {
                int srcRow = r * cap;
                int dstRow = (py - 1 - r) * px;
                for (int dx = 0; dx < px; dx++)
                {
                    int c0 = dx * cap / px;
                    int c1 = Math.Max(c0 + 1, (dx + 1) * cap / px);
                    if (c0 >= validCols)
                    {
                        _pixelBuffer[dstRow + dx] = emptyPixel;
                        continue;
                    }
                    if (c1 > validCols) c1 = validCols;
                    double mx = double.NegativeInfinity;
                    for (int c = c0; c < c1; c++)
                    {
                        int ringCol = (oldestCol + c) % cap;
                        double v = _streamDbRing[srcRow + ringCol];
                        if (!double.IsNaN(v) && v > mx) mx = v;
                    }
                    _pixelBuffer[dstRow + dx] = double.IsNegativeInfinity(mx)
                        ? emptyPixel
                        : MapDbToBgra(mx, invSpan, emptyPixel);
                }
            }
        }

        public void EndStream()
        {
            _isStreaming = false;
            _hasData = false;
            _streamCount = 0;
            if (_pixelBuffer != null && _bitmap != null)
            {
                int emptyPixel = _bgraLut[0];
                for (int i = 0; i < _pixelBuffer.Length; i++) _pixelBuffer[i] = emptyPixel;
                CommitPixels();
            }
            RequestPlotInvalidate();
            RequestOverlayInvalidate();
        }

        public void AddTimeMarker(double timeSeconds)
        {
            if (_hasTimeMarker && Math.Abs(_timeMarkerVal - timeSeconds) < 1e-12) return;
            _hasTimeMarker = true;
            _timeMarkerVal = timeSeconds;
            RequestOverlayInvalidate();
        }

        public void AddFreqMarker(double frequencyHz)
        {
            if (_hasFreqMarker && Math.Abs(_freqMarkerVal - frequencyHz) < 1e-12) return;
            _hasFreqMarker = true;
            _freqMarkerVal = frequencyHz;
            RequestOverlayInvalidate();
        }

        public void RemoveMarkers()
        {
            if (!_hasTimeMarker && !_hasFreqMarker) return;
            _hasTimeMarker = false;
            _hasFreqMarker = false;
            RequestOverlayInvalidate();
        }

        public double? TimeMarkerPosition
        {
            get { return _hasTimeMarker ? (double?)_timeMarkerVal : null; }
        }

        public double? FreqMarkerPosition
        {
            get { return _hasFreqMarker ? (double?)_freqMarkerVal : null; }
        }

        private void EnsureBitmapBuffers(int rows, int cols)
        {
            if (_bitmap != null && _bmpRows == rows && _bmpCols == cols) return;
            _bmpRows = rows;
            _bmpCols = cols;
            _pooledDb = new double[rows * cols];
            _pixelBuffer = new int[rows * cols];
            _bitmap = new WriteableBitmap(cols, rows, 96, 96, PixelFormats.Bgra32, null);
        }

        private void ReblitFromCachedDb()
        {
            if (_pixelBuffer == null || _bitmap == null) return;
            double invSpan = _colorMax > _colorMin ? 1.0 / (_colorMax - _colorMin) : 1.0;
            int emptyPixel = _bgraLut[0];
            if (_isStreaming && _streamDbRing != null && _streamPxRing != null)
            {
                for (int i = 0; i < _streamDbRing.Length; i++)
                    _streamPxRing[i] = MapDbToBgra(_streamDbRing[i], invSpan, emptyPixel);
                for (int i = 0; i < _pixelBuffer.Length; i++)
                    _pixelBuffer[i] = emptyPixel;
                UnwrapStreamPixelsToBuffer();
                CommitPixels();
                return;
            }
            if (_pooledDb == null) return;
            int py = _bmpRows;
            int px = _bmpCols;
            for (int r = 0; r < py; r++)
            {
                int srcRow = r * px;
                int dstRow = (py - 1 - r) * px;
                for (int c = 0; c < px; c++)
                {
                    _pixelBuffer[dstRow + c] = MapDbToBgra(_pooledDb[srcRow + c], invSpan, emptyPixel);
                }
            }
            CommitPixels();
        }

        private void CommitPixels()
        {
            if (_bitmap == null || _pixelBuffer == null) return;
            _bitmap.WritePixels(new Int32Rect(0, 0, _bmpCols, _bmpRows), _pixelBuffer, _bmpCols * 4, 0);
        }

        private int MapDbToBgra(double v, double invSpan, int emptyPixel)
        {
            if (double.IsNaN(v) || v <= _colorMin) return emptyPixel;
            double t = (v - _colorMin) * invSpan;
            if (t >= 1.0) return _bgraLut[LutSize - 1];
            int idx = (int)(t * (LutSize - 1) + 0.5);
            if (idx < 0) idx = 0;
            else if (idx >= LutSize) idx = LutSize - 1;
            return _bgraLut[idx];
        }

        private void RebuildLutAndLegend()
        {
            var sorted = new List<GradientStop>(_colormapStops);
            sorted.Sort(delegate(GradientStop a, GradientStop b) { return a.Offset.CompareTo(b.Offset); });
            for (int i = 0; i < LutSize; i++)
            {
                double t = i / (double)(LutSize - 1);
                Color c = SampleStops(sorted, t);
                _bgraLut[i] = (255 << 24) | (c.R << 16) | (c.G << 8) | c.B;
            }
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 1), EndPoint = new Point(0, 0) };
            for (int i = 0; i < sorted.Count; i++)
                brush.GradientStops.Add(new GradientStop(sorted[i].Color, sorted[i].Offset));
            brush.Freeze();
            _legendBrush = brush;
        }

        private static Color SampleStops(List<GradientStop> stops, double t)
        {
            if (t <= stops[0].Offset) return stops[0].Color;
            int last = stops.Count - 1;
            if (t >= stops[last].Offset) return stops[last].Color;
            for (int i = 0; i < last; i++)
            {
                if (t >= stops[i].Offset && t <= stops[i + 1].Offset)
                {
                    double span = Math.Max(1e-9, stops[i + 1].Offset - stops[i].Offset);
                    double f = (t - stops[i].Offset) / span;
                    Color a = stops[i].Color;
                    Color b = stops[i + 1].Color;
                    byte r = (byte)Math.Round(a.R + (b.R - a.R) * f);
                    byte g = (byte)Math.Round(a.G + (b.G - a.G) * f);
                    byte bl = (byte)Math.Round(a.B + (b.B - a.B) * f);
                    return Color.FromRgb(r, g, bl);
                }
            }
            return stops[last].Color;
        }

        private Rect GetPlotRect(double width, double height)
        {
            double right = _showLegend ? MarginRightWithLegend : MarginRightNoLegend;
            double pw = Math.Max(40.0, width - MarginLeft - right);
            double ph = Math.Max(40.0, height - MarginTop - MarginBottom);
            return new Rect(MarginLeft, MarginTop, pw, ph);
        }

        private double XToScreen(double x, Rect plot)
        {
            double span = _viewXMax - _viewXMin;
            return span > 0 ? plot.Left + (x - _viewXMin) / span * plot.Width : plot.Left;
        }

        private double YToScreen(double y, Rect plot)
        {
            double span = _viewYMax - _viewYMin;
            return span > 0 ? plot.Bottom - (y - _viewYMin) / span * plot.Height : plot.Bottom;
        }

        private double ScreenToX(double sx, Rect plot)
        {
            return _viewXMin + (sx - plot.Left) / Math.Max(1.0, plot.Width) * (_viewXMax - _viewXMin);
        }

        private double ScreenToY(double sy, Rect plot)
        {
            return _viewYMin + (plot.Bottom - sy) / Math.Max(1.0, plot.Height) * (_viewYMax - _viewYMin);
        }

        private void RenderPlot(DrawingContext dc, double width, double height)
        {
            if (width <= 8 || height <= 8) return;
            dc.DrawRectangle(BgBrush, null, new Rect(0, 0, width, height));
            Rect plot = GetPlotRect(width, height);
            dc.DrawRectangle(SurfaceBrush, BorderPen, plot);

            if (_hasData && _bitmap != null && _viewXMax > _viewXMin && _viewYMax > _viewYMin
                && _dataXMax > _dataXMin && _dataYMax > _dataYMin)
            {
                if (_cachedClipGeo == null || _cachedClipRect != plot)
                {
                    _cachedClipRect = plot;
                    var cg = new RectangleGeometry(plot);
                    if (cg.CanFreeze) cg.Freeze();
                    _cachedClipGeo = cg;
                }
                dc.PushClip(_cachedClipGeo);
                double dataEndX = _isStreaming
                    ? (_dataXMin + _streamCapacity * _streamXStep)
                    : _dataXMax;
                double left = XToScreen(_dataXMin, plot);
                double right = XToScreen(dataEndX, plot);
                double top = YToScreen(_dataYMax, plot);
                double bottom = YToScreen(_dataYMin, plot);
                if (right > left && bottom > top)
                {
                    dc.DrawImage(_bitmap, new Rect(left, top, right - left, bottom - top));
                }
                dc.Pop();
            }

            // Grid & ticks
            const int xDivs = 6;
            const int yDivs = 5;
            double xSpan = Math.Max(1e-12, _viewXMax - _viewXMin);
            double ySpan = Math.Max(1e-12, _viewYMax - _viewYMin);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (Math.Abs(_cachedTextDpi - dpi) > 1e-6)
            {
                _cachedTextDpi = dpi;
                _cachedYTickTexts = null;
                _cachedLegMaxFt = null;
            }
            if (_cachedYTickTexts == null || Math.Abs(_cachedYTickMin - _viewYMin) > 1e-9
                || Math.Abs(_cachedYTickMax - _viewYMax) > 1e-9 || _cachedYTickStyle != _yTicks)
            {
                _cachedYTickMin = _viewYMin;
                _cachedYTickMax = _viewYMax;
                _cachedYTickStyle = _yTicks;
                _cachedYTickTexts = new FormattedText[yDivs + 1];
                for (int j = 0; j <= yDivs; j++)
                {
                    double frac = j / (double)yDivs;
                    double val = _viewYMin + frac * ySpan;
                    _cachedYTickTexts[j] = MakeText(FormatTick(val, _yTicks), 10.0, DimBrush, true);
                }
            }
            for (int i = 0; i <= xDivs; i++)
            {
                double frac = i / (double)xDivs;
                double gx = plot.Left + frac * plot.Width;
                if (i > 0 && i < xDivs)
                    dc.DrawLine(GridPen, new Point(gx, plot.Top), new Point(gx, plot.Bottom));
                double val = _viewXMin + frac * xSpan;
                var ft = MakeText(FormatTick(val, _xTicks), 10.0, DimBrush, true);
                double tx = Math.Max(plot.Left, Math.Min(plot.Right - ft.Width, gx - ft.Width * 0.5));
                dc.DrawText(ft, new Point(tx, plot.Bottom + 3));
            }
            for (int j = 0; j <= yDivs; j++)
            {
                double frac = j / (double)yDivs;
                double gy = plot.Bottom - frac * plot.Height;
                if (j > 0 && j < yDivs)
                    dc.DrawLine(GridPen, new Point(plot.Left, gy), new Point(plot.Right, gy));
                var ft = _cachedYTickTexts[j];
                dc.DrawText(ft, new Point(Math.Max(2, plot.Left - ft.Width - 5), gy - ft.Height * 0.5));
            }

            if (!string.IsNullOrEmpty(_xTitle))
            {
                var xt = MakeText(_xTitle, 11.0, TextBrush, false);
                dc.DrawText(xt, new Point(plot.Left + (plot.Width - xt.Width) * 0.5, plot.Bottom + 18));
            }
            if (!string.IsNullOrEmpty(_yTitle))
            {
                var yt = MakeText(_yTitle, 11.0, TextBrush, false);
                dc.PushTransform(new RotateTransform(-90.0));
                dc.DrawText(yt, new Point(-(plot.Top + (plot.Height + yt.Width) * 0.5), 4));
                dc.Pop();
            }

            if (_showLegend)
            {
                Rect legRect = new Rect(plot.Right + 10, plot.Top, 14, plot.Height);
                dc.DrawRectangle(_legendBrush, BorderPen, legRect);
                if (_cachedLegMaxFt == null || Math.Abs(_cachedLegendMin - _colorMin) > 1e-9
                    || Math.Abs(_cachedLegendMax - _colorMax) > 1e-9)
                {
                    _cachedLegendMin = _colorMin;
                    _cachedLegendMax = _colorMax;
                    _cachedLegMaxFt = MakeText(_colorMax.ToString("0.#", CultureInfo.InvariantCulture) + " dB", 9.5, TextBrush, true);
                    _cachedLegMidFt = MakeText((0.5 * (_colorMin + _colorMax)).ToString("0.#", CultureInfo.InvariantCulture), 9.5, DimBrush, true);
                    _cachedLegMinFt = MakeText(_colorMin.ToString("0.#", CultureInfo.InvariantCulture) + " dB", 9.5, TextBrush, true);
                }
                dc.DrawText(_cachedLegMaxFt, new Point(legRect.Right + 4, legRect.Top - 2));
                dc.DrawText(_cachedLegMidFt, new Point(legRect.Right + 4, legRect.Top + legRect.Height * 0.5 - _cachedLegMidFt.Height * 0.5));
                dc.DrawText(_cachedLegMinFt, new Point(legRect.Right + 4, legRect.Bottom - _cachedLegMinFt.Height + 2));
            }
        }

        private void RenderOverlay(DrawingContext dc, double width, double height)
        {
            if (width <= 8 || height <= 8) return;
            Rect plot = GetPlotRect(width, height);
            dc.PushClip(new RectangleGeometry(plot));

            if (_hasTimeMarker && _viewXMax > _viewXMin)
            {
                double mx = XToScreen(_timeMarkerVal, plot);
                if (mx >= plot.Left - 2 && mx <= plot.Right + 2)
                {
                    dc.DrawLine(TimeMarkerPen, new Point(mx, plot.Top), new Point(mx, plot.Bottom));
                    var lbl = MakeText(FormatTick(_timeMarkerVal, _xTicks) + "s", 9.5, TimeMarkerBrush, true);
                    double tx = mx + lbl.Width + 6 <= plot.Right ? mx + 4 : mx - lbl.Width - 4;
                    dc.DrawText(lbl, new Point(tx, plot.Top + 3));
                }
            }
            if (_hasFreqMarker && _viewYMax > _viewYMin)
            {
                double my = YToScreen(_freqMarkerVal, plot);
                if (my >= plot.Top - 2 && my <= plot.Bottom + 2)
                {
                    dc.DrawLine(FreqMarkerPen, new Point(plot.Left, my), new Point(plot.Right, my));
                    var lbl = MakeText(FormatTick(_freqMarkerVal, _yTicks) + "Hz", 9.5, FreqMarkerBrush, true);
                    double ty = my - lbl.Height - 2 >= plot.Top ? my - lbl.Height - 2 : my + 2;
                    dc.DrawText(lbl, new Point(plot.Left + 6, ty));
                }
            }

            dc.Pop();
        }

        private void OnMouseLeftDown(object sender, MouseButtonEventArgs e)
        {
            _plotSurface.Focus();
            Rect plot = GetPlotRect(_plotSurface.ActualWidth, _plotSurface.ActualHeight);
            Point pt = e.GetPosition(_plotSurface);
            if (!plot.Contains(pt)) return;

            if (e.ClickCount == 2)
            {
                if (_hasData)
                {
                    _hasExplicitView = false;
                    _viewXMin = _dataXMin;
                    _viewXMax = Math.Max(_dataXMin + 1e-6, _dataXMax);
                    _viewYMin = _dataYMin;
                    _viewYMax = Math.Max(_dataYMin + 1e-6, _dataYMax);
                    _plotSurface.InvalidateVisual();
                    _overlaySurface.InvalidateVisual();
                    RaiseViewChanged();
                }
                e.Handled = true;
                return;
            }

            // Check hit near draggable markers first (within 7 px)
            double tDist = _hasTimeMarker ? Math.Abs(pt.X - XToScreen(_timeMarkerVal, plot)) : double.PositiveInfinity;
            double fDist = _hasFreqMarker ? Math.Abs(pt.Y - YToScreen(_freqMarkerVal, plot)) : double.PositiveInfinity;
            if (tDist <= 7.0 && tDist <= fDist)
            {
                _dragMode = DragMode.TimeMarker;
                _plotSurface.Cursor = Cursors.SizeWE;
                _plotSurface.CaptureMouse();
                e.Handled = true;
                return;
            }
            if (fDist <= 7.0)
            {
                _dragMode = DragMode.FreqMarker;
                _plotSurface.Cursor = Cursors.SizeNS;
                _plotSurface.CaptureMouse();
                e.Handled = true;
                return;
            }

            _dragMode = DragMode.Pan;
            _dragStart = pt;
            _lastPt = pt;
            _dragStartXMin = _viewXMin;
            _dragStartXMax = _viewXMax;
            _dragStartYMin = _viewYMin;
            _dragStartYMax = _viewYMax;
            _plotSurface.Cursor = Cursors.Hand;
            _plotSurface.CaptureMouse();
            e.Handled = true;
        }

        private void OnMouseRightDown(object sender, MouseButtonEventArgs e)
        {
            _plotSurface.Focus();
            Rect plot = GetPlotRect(_plotSurface.ActualWidth, _plotSurface.ActualHeight);
            Point pt = e.GetPosition(_plotSurface);
            if (!plot.Contains(pt)) return;
            _dragMode = DragMode.Zoom;
            _dragStart = pt;
            _lastPt = pt;
            _dragStartXMin = _viewXMin;
            _dragStartXMax = _viewXMax;
            _dragStartYMin = _viewYMin;
            _dragStartYMax = _viewYMax;
            _plotSurface.Cursor = Cursors.SizeAll;
            _plotSurface.CaptureMouse();
            e.Handled = true;
        }

        private void OnMouseMoveHandler(object sender, MouseEventArgs e)
        {
            Rect plot = GetPlotRect(_plotSurface.ActualWidth, _plotSurface.ActualHeight);
            Point pt = e.GetPosition(_plotSurface);

            if (_dragMode == DragMode.None)
            {
                double tDist = _hasTimeMarker ? Math.Abs(pt.X - XToScreen(_timeMarkerVal, plot)) : double.PositiveInfinity;
                double fDist = _hasFreqMarker ? Math.Abs(pt.Y - YToScreen(_freqMarkerVal, plot)) : double.PositiveInfinity;
                if (plot.Contains(pt) && tDist <= 7.0 && tDist <= fDist)
                    _plotSurface.Cursor = Cursors.SizeWE;
                else if (plot.Contains(pt) && fDist <= 7.0)
                    _plotSurface.Cursor = Cursors.SizeNS;
                else
                    _plotSurface.Cursor = Cursors.Arrow;
                return;
            }

            if (_dragMode == DragMode.TimeMarker)
            {
                double clampedX = Math.Max(plot.Left, Math.Min(plot.Right, pt.X));
                double nextT = ScreenToX(clampedX, plot);
                if (!double.IsNaN(nextT) && !double.IsInfinity(nextT))
                {
                    _timeMarkerVal = nextT;
                    _overlaySurface.InvalidateVisual();
                    var h = TimeMarkerMoved;
                    if (h != null) h(nextT);
                }
                return;
            }
            if (_dragMode == DragMode.FreqMarker)
            {
                double clampedY = Math.Max(plot.Top, Math.Min(plot.Bottom, pt.Y));
                double nextF = ScreenToY(clampedY, plot);
                if (!double.IsNaN(nextF) && !double.IsInfinity(nextF))
                {
                    _freqMarkerVal = Math.Max(0.0, nextF);
                    _overlaySurface.InvalidateVisual();
                    var h = FreqMarkerMoved;
                    if (h != null) h(_freqMarkerVal);
                }
                return;
            }

            if (_dragMode == DragMode.Pan)
            {
                double xSpan = _dragStartXMax - _dragStartXMin;
                double ySpan = _dragStartYMax - _dragStartYMin;
                double dxData = -(pt.X - _dragStart.X) / Math.Max(1.0, plot.Width) * xSpan;
                double dyData = (pt.Y - _dragStart.Y) / Math.Max(1.0, plot.Height) * ySpan;
                _viewXMin = _dragStartXMin + dxData;
                _viewXMax = _dragStartXMax + dxData;
                _viewYMin = _dragStartYMin + dyData;
                _viewYMax = _dragStartYMax + dyData;
                _hasExplicitView = true;
                _plotSurface.InvalidateVisual();
                _overlaySurface.InvalidateVisual();
                RaiseViewChanged();
            }
            else if (_dragMode == DragMode.Zoom)
            {
                double dx = pt.X - _dragStart.X;
                double dy = pt.Y - _dragStart.Y;
                double axFrac = Math.Max(0.0, Math.Min(1.0, (_dragStart.X - plot.Left) / Math.Max(1.0, plot.Width)));
                double ayFrac = Math.Max(0.0, Math.Min(1.0, (plot.Bottom - _dragStart.Y) / Math.Max(1.0, plot.Height)));
                double fx = Math.Exp(-dx * 0.008);
                double fy = Math.Exp(dy * 0.008);
                NativeViewport startVp, fitVp, nextVp;
                if (NativeViewport.TryCreate(_dragStartXMin, _dragStartXMax, _dragStartYMin, _dragStartYMax, out startVp)
                    && NativeViewport.TryCreate(
                        Math.Min(_dataXMin, _dragStartXMin),
                        Math.Max(Math.Max(_dataXMax, _dragStartXMax), Math.Min(_dataXMin, _dragStartXMin) + 1e-6),
                        Math.Min(_dataYMin, _dragStartYMin),
                        Math.Max(Math.Max(_dataYMax, _dragStartYMax), Math.Min(_dataYMin, _dragStartYMin) + 1e-6),
                        out fitVp)
                    && NativeGestureMath.TryZoom(startVp, fitVp, axFrac, ayFrac, fx, fy, out nextVp))
                {
                    _viewXMin = nextVp.XMin; _viewXMax = nextVp.XMax;
                    _viewYMin = nextVp.YMin; _viewYMax = nextVp.YMax;
                    _hasExplicitView = true;
                    _plotSurface.InvalidateVisual();
                    _overlaySurface.InvalidateVisual();
                    RaiseViewChanged();
                }
            }
            _lastPt = pt;
        }

        private void OnMouseUpHandler(object sender, MouseButtonEventArgs e)
        {
            if (_dragMode != DragMode.None)
            {
                _dragMode = DragMode.None;
                _plotSurface.Cursor = Cursors.Arrow;
                _plotSurface.ReleaseMouseCapture();
                e.Handled = true;
            }
        }

        private void OnMouseWheelHandler(object sender, MouseWheelEventArgs e)
        {
            Rect plot = GetPlotRect(_plotSurface.ActualWidth, _plotSurface.ActualHeight);
            Point pt = e.GetPosition(_plotSurface);
            if (!plot.Contains(pt)) return;
            double factor = e.Delta > 0 ? 0.85 : 1.0 / 0.85;
            double ax = ScreenToX(pt.X, plot);
            double ay = ScreenToY(pt.Y, plot);
            double nx0 = ax - (ax - _viewXMin) * factor;
            double nx1 = ax + (_viewXMax - ax) * factor;
            double ny0 = ay - (ay - _viewYMin) * factor;
            double ny1 = ay + (_viewYMax - ay) * factor;
            if (nx1 > nx0 && ny1 > ny0)
            {
                _viewXMin = nx0; _viewXMax = nx1;
                _viewYMin = ny0; _viewYMax = ny1;
                _hasExplicitView = true;
                _plotSurface.InvalidateVisual();
                _overlaySurface.InvalidateVisual();
                RaiseViewChanged();
            }
            e.Handled = true;
        }

        private void RaiseViewChanged()
        {
            var h = ViewChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private FormattedText MakeText(string text, double size, Brush brush, bool mono)
        {
            return new FormattedText(
                text ?? "",
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                mono ? MonoFont : UiFont,
                size,
                brush,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }

        private static string FormatTick(double value, Enf.OcsFFT.Charting.Views.AxisTickStyle style)
        {
            if (Math.Abs(value) < 1e-14) return "0";
            if (style == Enf.OcsFFT.Charting.Views.AxisTickStyle.Si)
            {
                return Enf.OcsFFT.Core.Ui.KnobFormat.Engineering(value, "").Trim();
            }
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static Brush Freeze(SolidColorBrush b) { b.Freeze(); return b; }
        private static Pen FreezePen(Pen p) { p.Freeze(); return p; }
    }
}
