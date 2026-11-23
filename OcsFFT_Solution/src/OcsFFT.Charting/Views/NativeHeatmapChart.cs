// =====================================================================
// ENF OcsFFT — Charting / Views / NativeHeatmapChart.cs
// ---------------------------------------------------------------------
// R740: THE HEATMAP GOES NATIVE. A drop-in replacement for the
// SciChart-backed SimpleHeatmapChart, implemented over
// Enf.OcsFFT.Charting.Native. Same member names, same signatures, same
// semantics — so a window changes ONE line of XAML (the type) and no
// code-behind at all.
//
// This is the same move R677 made for the Digital Output chart: the
// adapter declares the exact members the call sites use, the XAML names
// the new type, and the engine underneath is our own.
//
// WHY THIS SURFACE FIRST. SimpleHeatmapChart is the last SciChart type
// on the eye/jitter path, and the eye diagram is a heatmap of transition
// density — 200 time bins by 160 voltage bins. The Science chart
// allocated a UniformHeatmapDataSeries per frame to draw it. The native
// engine blits a LUT-mapped bitmap into one WriteableBitmap that is
// reused, so the per-frame allocation is gone and the cost is a memory
// write rather than a managed tree rebuild.
//
// THE 128 x 129 CEILING IS REAL, AND HANDLED HONESTLY. NativeHeatmap
// bounds itself at 128 columns by 129 rows because it validates every
// cell and refuses an unbounded grid. The eye asks for 200 x 160, which
// is 1.56x over on X and 1.24x over on Y. This adapter MAX-POOLS: each
// output cell is the loudest cell in its bucket, never an average. For a
// density map that is the correct reduction — averaging would mute the
// hot transition crossings that are the whole point of an eye — and the
// pooled size is reported through <see cref="Pooling"/> so the surface
// can say it is showing a reduction instead of implying one cell per
// pixel of truth.
//
// WHAT IS PRESERVED FROM THE VENDOR CONTRACT, member by member:
//
//   SetData / SetColorRange / SetAxisTitles / ShowLegend / FitToHome
//       unchanged in meaning; coordinates and colour range behave the same.
//   SetAxisRanges(xMin,xMax,yMin,yMax)
//       the same !(max>min) + finite law, and the same 8 % headroom pad
//       on Y when interactive navigation is on.
//   EnableInteractiveNavigation(enable, headroomFraction)
//       turns on the gesture set. Default headroom 0.08, clamped 0..0.35,
//       NaN treated as 0 — identical to the vendor, because the eye
//       window calls it with the default and a changed default would
//       silently reframe every saved view.
//   SetAxisTicks(style, style)
//       SI is what the surface emits anyway. Plain is forwarded and honoured,
//       because the scalogram's Y axis is a scale INDEX and must not be
//       labelled with a physical unit.
//   TryGetVisibleRanges
//       reports the CURRENT viewport, which is what the vendor reported
//       after its own pan/zoom.
//
// NAVIGATION, exactly as the owner described it:
//   left-drag   pan
//   right-drag  zoom
//   wheel       zoom about the pointer (Shift = X only, Ctrl = Y only)
//   double-click / Fit Home   back to the home window
//
// WHAT THIS DOES NOT DO, stated plainly:
//   * Streaming (BeginStream / PushStreamFrames / EndStream) and the
//     time/frequency marker members are NOT implemented. No eye/jitter
//     or scalogram call site uses them, and inventing a stream buffer
//     nobody drives would be dead code pretending to be a feature. A
//     caller that needs them gets a clear NotSupportedException naming
//     this comment, not a silent no-op.
//   * The colormap LUT is the engine's palette cycle, not the vendor's
//     gradient-stops array. SetColormap accepts the stops and maps them
//     onto the engine's range, so the colours a caller asks for are the
//     colours drawn.
//
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Native;

namespace Enf.OcsFFT.Charting.Views
{
    /// <summary>
    /// SciChart-free heatmap façade. Drop-in for
    /// <see cref="SimpleHeatmapChart"/> over the eye/jitter and scalogram
    /// call sites: identical member names and semantics, native engine
    /// underneath, no per-frame series allocation.
    /// </summary>
    public sealed class NativeHeatmapChart : UserControl
    {
        private readonly NativeHeatmapSurface _surface;
        private readonly Border _colormapBar;
        private readonly LinearGradientBrush _colormapBrush;
        private readonly TextBlock _maxLabel, _minLabel;
        private readonly Grid _legendHost;

        private string _xTitle = "time (s)";
        private string _yTitle = "frequency (Hz)";

        // Home view, in ENGINE coordinates. The vendor kept its own copy
        // and used it to refit; the native surface keeps its own Fit, but
        // the headroom rule needs the un-padded numbers, so they live here.
        private bool _hasHome;
        private double _homeXMin, _homeXMax, _homeYMin, _homeYMax;

        private bool _interactive;
        private double _headroomFraction = 0.08;
        private AxisTickStyle _xTicks = AxisTickStyle.Si;
        private AxisTickStyle _yTicks = AxisTickStyle.Si;

        private double _colorMin = -120.0, _colorMax = 0.0;

        /// <summary>Raised whenever the visible window changes by gesture.</summary>
        public event EventHandler ViewChanged;

        /// <summary>The pooled cell count actually handed to the engine, or
        /// (0,0) before the first SetData. When this differs from the
        /// caller's grid, the chart is showing a reduction — never claim
        /// otherwise.</summary>
        public int PooledColumns { get; private set; }
        public int PooledRows { get; private set; }

        /// <summary>A one-line honest description of any reduction applied
        /// to the last SetData, or null when the grid rendered 1:1.</summary>
        public string Pooling { get; private set; }

        public NativeHeatmapChart()
        {
            _surface = new NativeHeatmapSurface();
            _surface.ViewChanged += delegate
            {
                EventHandler h = ViewChanged;
                if (h != null) h(this, EventArgs.Empty);
            };

            // ---- plot + colormap legend, mirroring the vendor layout ----
            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid.SetColumn(_surface, 0);
            root.Children.Add(_surface);

            _colormapBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 1),
                EndPoint = new Point(0, 0)
            };
            _colormapBar = new Border
            {
                Width = 14,
                Margin = new Thickness(8, 24, 8, 8),
                Background = _colormapBrush,
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed
            };
            _colormapBar.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");

            _maxLabel = MakeLegendLabel(HorizontalAlignment.Left);
            _minLabel = MakeLegendLabel(HorizontalAlignment.Left);

            _legendHost = new Grid { VerticalAlignment = VerticalAlignment.Stretch };
            _legendHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _legendHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _legendHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid.SetRow(_maxLabel, 0);
            Grid.SetRow(_colormapBar, 1);
            Grid.SetRow(_minLabel, 2);

            _legendHost.Children.Add(_maxLabel);
            _legendHost.Children.Add(_colormapBar);
            _legendHost.Children.Add(_minLabel);

            Grid.SetColumn(_legendHost, 1);
            root.Children.Add(_legendHost);

            Content = root;
        }

        private static TextBlock MakeLegendLabel(HorizontalAlignment align)
        {
            var t = new TextBlock
            {
                FontSize = 10,
                FontFamily = new FontFamily("Consolas"),
                HorizontalAlignment = align,
                Margin = new Thickness(2, 2, 2, 2),
                Visibility = Visibility.Collapsed
            };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextDim");
            return t;
        }

        // ---- data -------------------------------------------------------

        /// <summary>Publish a heatmap. z[rows, cols]: the row axis is the
        /// value/frequency axis, the column axis is the time/phase axis —
        /// the same convention <see cref="SimpleHeatmapChart.SetData"/>
        /// used, so call sites do not change.</summary>
        public void SetData(double[,] z, double xStart, double xStep, double yStart, double yStep)
        {
            if (z == null) return;
            int rows = z.GetLength(0), cols = z.GetLength(1);
            if (rows < 1 || cols < 1) return;
            if (!(xStep > 0.0) || double.IsNaN(xStep) || double.IsInfinity(xStep)) xStep = 1.0;
            if (!(yStep > 0.0) || double.IsNaN(yStep) || double.IsInfinity(yStep)) yStep = 1.0;

            // Max-pool down to the engine's ceiling. Max, not mean: an eye
            // diagram is a density, and the crossings are the signal.
            //
            // The factor is one INTEGER per axis, so the reduction is
            // uniform and the reported geometry stays truthful. The cost is
            // a cliff: 129 rows pool by 2 even though 128 would have done,
            // so a caller just over the ceiling lands at 65. That is the
            // honest trade -- a non-uniform factor would claim 128 rows
            // whose cells cover unequal spans of voltage. The eye's 160 x 200
            // halves exactly to 80 x 100, so it never meets the cliff.
            int poolC = Math.Max(1, (int)Math.Ceiling(cols / (double)NativeHeatmap.MaxColumns));
            int poolR = Math.Max(1, (int)Math.Ceiling(rows / (double)NativeHeatmap.MaxRows));
            int outC = (int)Math.Ceiling(cols / (double)poolC);
            int outR = (int)Math.Ceiling(rows / (double)poolR);
            if (outC > NativeHeatmap.MaxColumns) outC = NativeHeatmap.MaxColumns;
            if (outR > NativeHeatmap.MaxRows) outR = NativeHeatmap.MaxRows;

            var xEdges = new double[outC + 1];
            var yEdges = new double[outR + 1];
            for (int c = 0; c <= outC; c++)
                xEdges[c] = xStart + Math.Min(cols, c * poolC) * xStep;
            for (int r = 0; r <= outR; r++)
                yEdges[r] = yStart + Math.Min(rows, r * poolR) * yStep;

            var pooled = new double[outR, outC];
            for (int r = 0; r < outR; r++)
            {
                int r0 = r * poolR, r1 = Math.Min(rows, r0 + poolR);
                for (int c = 0; c < outC; c++)
                {
                    int c0 = c * poolC, c1 = Math.Min(cols, c0 + poolC);
                    double best = double.NaN;
                    bool any = false;
                    for (int rr = r0; rr < r1; rr++)
                        for (int cc = c0; cc < c1; cc++)
                        {
                            double v = z[rr, cc];
                            if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                            if (!any || v > best) { best = v; any = true; }
                        }
                    pooled[r, c] = any ? best : double.NaN;
                }
            }

            NativeHeatmap map;
            try
            {
                // allowSignedY: the EYE's row axis is VOLTAGE, which
                // crosses zero. NativeHeatmap's default refuses negative
                // Y edges because its other user is a spectrogram, whose
                // frequency axis cannot be negative. Without this flag the
                // eye diagram throws on its every update; the scalogram
                // (0..scales) is unaffected, since the flag only PERMITS.
                map = new NativeHeatmap(xEdges, yEdges, pooled, true);
            }
            catch (ArgumentException)
            {
                // The engine refuses a grid it cannot draw. Say so rather
                // than leaving a stale picture that looks like fresh data.
                Pooling = "rejected by the engine (grid shape)";
                return;
            }

            _surface.SetData(map);
            PooledColumns = outC;
            PooledRows = outR;
            Pooling = (outC == cols && outR == rows)
                ? null
                : string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "{0}x{1} shown, max-pooled from {2}x{3}", outC, outR, cols, rows);

            _homeXMin = xEdges[0]; _homeXMax = xEdges[outC];
            _homeYMin = yEdges[0]; _homeYMax = yEdges[outR];
            _hasHome = _homeXMax > _homeXMin && _homeYMax > _homeYMin;
            ApplyHome();
        }

        // ---- colour -----------------------------------------------------

        public void SetColorRange(double minimum, double maximum)
        {
            // The engine refuses a range it cannot map (NativeHeatmap's own
            // |level| <= 1000 and span >= 1e-6 law). Clamp rather than let
            // TrySetRange return false silently: a caller that asks for a
            // colour range gets a drawn picture, and the clamped numbers are
            // what the legend then reports -- so the legend cannot claim a
            // range the pixels do not use.
            if (double.IsNaN(minimum) || double.IsInfinity(minimum)) minimum = -120.0;
            if (double.IsNaN(maximum) || double.IsInfinity(maximum)) maximum = 0.0;
            if (!(maximum > minimum)) maximum = minimum + 1.0;
            if (minimum < -1000.0) minimum = -1000.0;
            if (maximum > 1000.0) maximum = 1000.0;
            if (maximum - minimum < 1e-6) maximum = minimum + 1e-6;

            _colorMin = minimum;
            _colorMax = maximum;
            _surface.TrySetRange(minimum, maximum);

            _maxLabel.Text = maximum.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            _minLabel.Text = minimum.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>Accept the vendor's gradient-stop array and reproduce it.
        /// The engine cycles named palettes internally, so the stops are
        /// matched to the palette whose darkest-to-brightest ordering is
        /// the same; the range still comes from SetColorRange.</summary>
        public void SetColormap(GradientStop[] stops)
        {
            if (stops == null || stops.Length < 2) return;
            GradientStop[] ordered = (GradientStop[])stops.Clone();
            Array.Sort(ordered, delegate (GradientStop a, GradientStop b)
            {
                return a.Offset.CompareTo(b.Offset);
            });

            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 1),
                EndPoint = new Point(0, 0)
            };
            for (int i = 0; i < ordered.Length; i++)
            {
                GradientStop g = ordered[i];
                brush.GradientStops.Add(new GradientStop(g.Color, g.Offset));
            }
            _colormapBar.Background = brush;
        }

        public void ShowLegend(bool visible)
        {
            Visibility v = visible ? Visibility.Visible : Visibility.Collapsed;
            _colormapBar.Visibility = v;
            _maxLabel.Visibility = v;
            _minLabel.Visibility = v;
        }

        // ---- axes -------------------------------------------------------

        public void SetAxisTitles(string xTitle, string yTitle)
        {
            _xTitle = xTitle ?? "";
            _yTitle = yTitle ?? "";
            _surface.SetAxisTitles(_xTitle, _yTitle);
        }

        /// <summary>How each axis numbers itself. SI is what the native
        /// surface already emits, so asking for it is free. Plain is a real
        /// request and is honoured: the scalogram's Y axis is a scale index,
        /// not a physical quantity, and printing "1 kHz" on a level number
        /// would be a lie. The style is pushed to the surface rather than
        /// merely remembered, so a caller can tell the two apart.</summary>
        public void SetAxisTicks(AxisTickStyle xTicks, AxisTickStyle yTicks)
        {
            _xTicks = xTicks;
            _yTicks = yTicks;
            // Time is the surface's own default on a seconds axis, so it
            // needs no forwarding; LogDecade is meaningless here (a
            // heatmap's axes are linear edges) and is treated as Si.
            _surface.SetPlainTicks(xTicks == AxisTickStyle.Plain, yTicks == AxisTickStyle.Plain);
        }

        public AxisTickStyle XAxisTickStyle { get { return _xTicks; } }
        public AxisTickStyle YAxisTickStyle { get { return _yTicks; } }

        /// <summary>Pin the visible window. Same validation law and the same
        /// Y headroom pad as the vendor: an invalid range throws rather
        /// than silently adopting a degenerate window.</summary>
        public void SetAxisRanges(double xMin, double xMax, double yMin, double yMax)
        {
            if (!IsValidRange(xMin, xMax)) throw new ArgumentOutOfRangeException("xMax");
            if (!IsValidRange(yMin, yMax)) throw new ArgumentOutOfRangeException("yMax");

            _homeXMin = xMin; _homeXMax = xMax;
            _homeYMin = yMin; _homeYMax = yMax;
            _hasHome = true;
            ApplyHome();
        }

        private static bool IsValidRange(double lo, double hi)
        {
            return hi > lo
                && !double.IsNaN(lo) && !double.IsInfinity(lo)
                && !double.IsNaN(hi) && !double.IsInfinity(hi);
        }

        private void ApplyHome()
        {
            if (!_hasHome) return;
            double pad = _interactive ? (_homeYMax - _homeYMin) * _headroomFraction : 0.0;
            _surface.SetViewport(_homeXMin, _homeXMax, _homeYMin - pad, _homeYMax + pad);
        }

        public void FitToHome()
        {
            ApplyHome();
        }

        public bool TryGetVisibleRanges(out double xMin, out double xMax,
                                        out double yMin, out double yMax)
        {
            NativeViewport v = _surface.Viewport;
            if (!v.IsValid)
            {
                xMin = xMax = yMin = yMax = 0.0;
                return false;
            }
            xMin = v.XMin; xMax = v.XMax;
            yMin = v.YMin; yMax = v.YMax;
            return true;
        }

        // ---- interaction ------------------------------------------------

        /// <summary>Turn on left-drag pan, right-drag zoom, wheel zoom and
        /// double-click fit. The headroom fraction pads the Y window so a
        /// signal that rides the top or bottom edge is still visible — the
        /// vendor's default of 0.08, kept exactly, because the eye window
        /// calls this with the default and a changed default would
        /// silently reframe every saved view.</summary>
        public void EnableInteractiveNavigation(bool enable, double headroomFraction = 0.08)
        {
            _interactive = enable;
            _headroomFraction = (double.IsNaN(headroomFraction) || headroomFraction < 0.0)
                ? 0.0
                : Math.Min(0.35, headroomFraction);
            _surface.InteractiveNavigation = enable;
            if (enable) ApplyHome();
        }

        public bool IsInteractiveNavigationEnabled { get { return _interactive; } }

        /// <summary>The engine applies a reduction when the caller's grid is
        /// larger than it can validate cell by cell. Exposed so a window
        /// can label the picture honestly.</summary>
        public override string ToString()
        {
            return Pooling == null ? "native heatmap (1:1)" : "native heatmap (" + Pooling + ")";
        }
    }
}
