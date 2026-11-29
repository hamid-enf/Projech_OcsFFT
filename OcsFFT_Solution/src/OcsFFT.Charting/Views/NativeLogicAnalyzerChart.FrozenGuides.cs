// Post-Stop protocol boundaries for the LA's native, sample-accurate chart.
// Uses the encoder chrome's geometry/thresholds, never runs in Live mode.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Native;

namespace Enf.OcsFFT.Charting.Views
{
    public sealed partial class NativeLogicAnalyzerChart
    {
        private FrozenDecoderAtlas _frozenAtlas;
        private FrozenGuideView _frozenView;
        private double[] _frozenGapTimes;
        private readonly Dictionary<Color, Brush> _frozenTints = new Dictionary<Color, Brush>();
        private readonly Dictionary<Color, Brush> _frozenFaces = new Dictionary<Color, Brush>();
        private readonly Dictionary<Color, Brush> _frozenBrushes = new Dictionary<Color, Brush>();
        private readonly Dictionary<Color, Pen> _frozenPens = new Dictionary<Color, Pen>();
        private readonly Dictionary<Color, Pen> _frozenBannerPens = new Dictionary<Color, Pen>();
        private static readonly Pen FrozenBitGrid = MakeFrozenBitGrid();
        private static readonly Brush FrozenErrorFill = BrushOf(90, 22, 30);
        // Partial-class static initializer order across files is not a
        // contract. Build these pens from their own colours, not the base
        // file's Grid/Error fields, which may not be initialized yet.
        private static readonly Pen FrozenErrorOutline = PenOf(BrushOf(224, 83, 79), 1.6);
        private static readonly Brush FrozenBadgeText = BrushOf(238, 245, 251);
        private static readonly Typeface FrozenGuideTypeface = new Typeface("Consolas");
        private static readonly Brush FrozenZeroFill = FrozenShade(216, 13, 37, 56);
        private static readonly Brush FrozenZeroText = BrushOf(108, 198, 255);
        private static readonly Brush FrozenOneFill = FrozenShade(216, 14, 45, 31);
        private static readonly Brush FrozenOneText = BrushOf(86, 227, 159);
        private static readonly StreamGeometry FrozenErrorDiamond = MakeFrozenErrorDiamond();
        private double _frozenTextDpi;

        private static StreamGeometry MakeFrozenErrorDiamond()
        {
            var g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                ctx.BeginFigure(new Point(0, -5), true, true);
                ctx.LineTo(new Point(5, 0), true, false);
                ctx.LineTo(new Point(0, 5), true, false);
                ctx.LineTo(new Point(-5, 0), true, false);
            }
            g.Freeze();
            return g;
        }

        private static Brush FrozenShade(byte a, byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze(); return brush;
        }

        private sealed class FrozenOwnerBins
        {
            public int[] Starts, Errors, Coverage, ErrorCoverage;
            public Color Color;
        }

        private sealed class FrozenGuideView
        {
            public double From, To, Width;
            public int Scroll;
            public List<LaneBand>[] Items;
            public List<LaneBand> Unknown;
            public Dictionary<int, LaneBand> Owners = new Dictionary<int, LaneBand>();
            public int Count, Errors, GapRefusals;
        }

        private static Pen MakeFrozenBitGrid()
        {
            var pen = new Pen(BrushOf(52, 63, 80), NativeEncoderChrome.GridThickness);
            pen.DashStyle = new DashStyle(new[] { NativeEncoderChrome.GridDashOn,
                NativeEncoderChrome.GridDashOff }, 0);
            pen.Freeze(); return pen;
        }
        private Brush FrozenBrush(Color color)
        {
            Brush brush;
            if (!_frozenBrushes.TryGetValue(color, out brush))
            {
                var created = new SolidColorBrush(Color.FromArgb(205, color.R, color.G, color.B));
                created.Freeze(); brush = created; _frozenBrushes.Add(color, brush);
            }
            return brush;
        }
        // The trace stays visible through the cycle tint. The stronger face
        // belongs only to the badge/banner, never to the entire frame span.
        private Brush FrozenTint(Color color, bool face)
        {
            var cache = face ? _frozenFaces : _frozenTints;
            Brush brush;
            if (!cache.TryGetValue(color, out brush))
            {
                var created = new SolidColorBrush(Color.FromArgb(face ? (byte)222 : (byte)22,
                    face ? (byte)(color.R / 5) : color.R,
                    face ? (byte)(color.G / 5) : color.G,
                    face ? (byte)(color.B / 5) : color.B));
                created.Freeze(); brush = created; cache.Add(color, brush);
            }
            return brush;
        }
        private Pen FrozenPen(Color color)
        {
            Pen pen;
            if (!_frozenPens.TryGetValue(color, out pen))
            {
                pen = PenOf(FrozenBrush(color), NativeEncoderChrome.BoundaryThickness);
                _frozenPens.Add(color, pen);
            }
            return pen;
        }

        private Pen FrozenBannerPen(Color color)
        {
            Pen pen;
            if (!_frozenBannerPens.TryGetValue(color, out pen))
            {
                pen = PenOf(FrozenBrush(color), NativeEncoderChrome.CommandLineThickness);
                _frozenBannerPens.Add(color, pen);
            }
            return pen;
        }

        /// <summary>Attach evidence only after a capture has stopped. This
        /// index is immutable and remains stable through zoom, pan and hover;
        /// callers clear it before a new Live run or a new capture.</summary>
        public void SetFrozenDecoderBands(IList<LaneBand> explicitEvidence)
        {
            _frozenAtlas = new FrozenDecoderAtlas(explicitEvidence);
            _frozenView = null;
            _frozenGapTimes = null;
            BandsOffered = _frozenAtlas.Count;
            InvalidateScene();
        }
        public bool HasFrozenDecoderBands { get { return _frozenAtlas != null; } }
        public event Action<int, int, double, string> FrozenDecoderClicked;

        private FrozenGuideView FrozenViewport(Rect plot, int[] rows)
        {
            if (_frozenView != null && _frozenView.From == _from && _frozenView.To == _to
                && _frozenView.Width == plot.Width && _frozenView.Scroll == _laneScroll)
                return _frozenView;
            if (_frozenGapTimes == null) _frozenGapTimes = GapTimes();
            var view = new FrozenGuideView { From = _from, To = _to, Width = plot.Width,
                Scroll = _laneScroll, Items = new List<LaneBand>[LaneCount] };
            foreach (int lane in rows)
            {
                if (!_visible[lane]) continue;
                List<LaneBand> found = _frozenAtlas.Between(lane, _from, _to);
                var accepted = new List<LaneBand>(found.Count);
                foreach (LaneBand band in found)
                {
                    if (!DecoderBandPolicy.ShowBand(band, _options, _gridOn, _valuesOn, _wordsOn)) continue;
                    if (DecoderBandPolicy.CrossesGap(band.StartSeconds, band.EndSeconds, _frozenGapTimes))
                    { view.GapRefusals++; continue; }
                    accepted.Add(band);
                    LaneBand ownerBand;
                    if (!view.Owners.TryGetValue(band.DecoderInstance, out ownerBand)
                        || (ownerBand.IsError && !band.IsError))
                        view.Owners[band.DecoderInstance] = band;
                    view.Count++;
                    if (band.IsError) view.Errors++;
                }
                view.Items[lane] = accepted;
            }
            view.Unknown = new List<LaneBand>();
            foreach (LaneBand band in _frozenAtlas.Between(-1, _from, _to))
            {
                if (!band.IsEventMarker) continue;
                view.Unknown.Add(band); view.Count++; view.Errors++;
                if (!view.Owners.ContainsKey(band.DecoderInstance)) view.Owners[band.DecoderInstance] = band;
            }
            _frozenView = view;
            return view;
        }

        // Encoder-like labelled chrome, but tied to the OWNERS actually
        // visible in this viewport. Compute the owner map once per viewport;
        // a mouse hover must not rewalk hundreds of thousands of bands.
        private void DrawFrozenGuideKey(DrawingContext dc, Rect plot)
        {
            FrozenGuideView view = _frozenView;
            if (view == null || view.Owners.Count == 0 || plot.Width < 75) return;
            var ids = new List<int>(view.Owners.Keys);
            ids.Sort();
            double x = plot.Left;
            int shown = 0;
            foreach (int id in ids)
            {
                LaneBand band = view.Owners[id];
                string label = string.IsNullOrEmpty(band.Source) ? "Decoder #" + (id + 1) : band.Source;
                FormattedText text = F(label, 9, FrozenBadgeText);
                double width = Math.Max(55, Math.Min(118, text.Width + 17));
                if (x + width > plot.Right - 48) break;
                dc.DrawRoundedRectangle(FrozenBrush(band.Color), FrozenPen(band.Color),
                    new Rect(x, plot.Top - 14, width - 3, 12), 2, 2);
                text.MaxTextWidth = Math.Max(1, width - 14);
                text.Trimming = TextTrimming.CharacterEllipsis;
                dc.DrawText(text, new Point(x + 5, plot.Top - 14));
                x += width; shown++;
            }
            if (shown < ids.Count)
                dc.DrawText(F("+" + (ids.Count - shown).ToString(CultureInfo.InvariantCulture)
                    + " owners", 9, Dim), new Point(Math.Min(x, plot.Right - 47), plot.Top - 14));
        }

        private void DrawFrozenDecoderGuides(DrawingContext dc, int[] rows, Rect plot)
        {
            _frozenTextDpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            FrozenGuideView view = FrozenViewport(plot, rows);
            double h = rows.Length == 0 ? 0 : plot.Height / rows.Length;
            // A deep record remains responsive: count every visible start,
            // project to pixel cells instead of painting millions of badges.
            // Pixel-aware budget: 500k retained marks are searchable, not
            // 500k WPF draw calls in a single paint. The threshold depends
            // on visible pixels, not on how far the user has panned.
            bool dense = view.Count > Math.Min(MaxBoxes,
                Math.Max(1024, (int)Math.Min(100000, plot.Width * rows.Length * 4)));
            int drawn = 0, starts = 0, errors = 0;
            for (int row = 0; row < rows.Length; row++)
            {
                int lane = rows[row];
                List<LaneBand> items = view.Items[lane];
                if (items == null || items.Count == 0) continue;
                double top = plot.Top + row * h;
                if (dense)
                {
                    // A generic cyan/red cell erased WHICH decoder produced
                    // the error. Allocate a stripe per owner, then reduce the
                    // number of horizontal bins to fit the same paint budget.
                    var ownerColors = new Dictionary<int, Color>();
                    foreach (LaneBand band in items)
                        if (!ownerColors.ContainsKey(band.DecoderInstance) || !band.IsError)
                            ownerColors[band.DecoderInstance] = band.Color;
                    var owners = new List<int>(ownerColors.Keys);
                    owners.Sort();
                    int bins = Math.Max(1, Math.Min((int)plot.Width,
                        MaxBoxes / Math.Max(1, rows.Length * owners.Count)));
                    var byOwner = new Dictionary<int, FrozenOwnerBins>();
                    foreach (int owner in owners)
                        byOwner.Add(owner, new FrozenOwnerBins { Starts = new int[bins],
                            Errors = new int[bins], Coverage = new int[bins + 1],
                            ErrorCoverage = new int[bins + 1], Color = ownerColors[owner] });
                    foreach (LaneBand band in items)
                    {
                        // Difference arrays mark the whole observed interval
                        // in O(bands + bins); a frame entering from the left
                        // must not disappear merely because its start is offscreen.
                        int first = Math.Min(bins - 1, Math.Max(0,
                            (int)((Math.Max(_from, band.StartSeconds) - _from) / (_to - _from) * bins)));
                        int after = Math.Min(bins, Math.Max(first + 1,
                            (int)Math.Ceiling((Math.Min(_to, band.EndSeconds) - _from)
                                / (_to - _from) * bins)));
                        FrozenOwnerBins cells = byOwner[band.DecoderInstance];
                        cells.Coverage[first]++; cells.Coverage[after]--;
                        if (band.IsError) { cells.ErrorCoverage[first]++; cells.ErrorCoverage[after]--; }
                        if (band.StartSeconds >= _from && band.StartSeconds <= _to)
                        {
                            cells.Starts[first]++;
                            starts++; if (band.IsError) { cells.Errors[first]++; errors++; }
                        }
                    }
                    double stripe = Math.Max(.6, Math.Min(5, h * .28 / owners.Count));
                    for (int oi = 0; oi < owners.Count; oi++)
                    {
                        FrozenOwnerBins cells = byOwner[owners[oi]];
                        int active = 0, errorActive = 0;
                        for (int b = 0; b < bins; b++)
                        {
                            active += cells.Coverage[b]; errorActive += cells.ErrorCoverage[b];
                            if (active == 0) continue;
                            double x0 = plot.Left + plot.Width * b / bins;
                            double x1 = plot.Left + plot.Width * (b + 1) / bins;
                            dc.DrawRoundedRectangle(errorActive > 0 ? Error : FrozenBrush(cells.Color), null,
                                new Rect(x0, top + 2 + oi * stripe,
                                    Math.Max(1, x1 - x0 - 1), stripe), 1, 1);
                            drawn++;
                        }
                    }
                    continue;
                }
                // Do not let one owner's header or bit value drift into
                // another lane when the chart is resized. Full encoder-size
                // chrome is possible only when each owner has 58 px; in a
                // shorter row fall back to a compact, truthful owner strip.
                var tracks = new List<int>();
                var uniqueTracks = new HashSet<int>();
                foreach (LaneBand band in items)
                    if (uniqueTracks.Add(band.DecoderInstance)) tracks.Add(band.DecoderInstance);
                tracks.Sort();
                var trackIndex = new Dictionary<int, int>(tracks.Count);
                for (int i = 0; i < tracks.Count; i++) trackIndex.Add(tracks[i], i);
                double trackHeight = h / tracks.Count;
                bool fullChrome = trackHeight >= 58;
                dc.PushClip(new RectangleGeometry(new Rect(plot.Left, top, plot.Width, h)));
                if (fullChrome)
                {
                    // Draw backgrounds before all foreground marks, even if
                    // the atlas contains interleaved banner/word/bit events.
                    foreach (LaneBand band in items)
                    {
                        if (band.IsBitCell || band.IsEventMarker) continue;
                        double left = Math.Max(plot.Left, X(band.StartSeconds));
                        double right = Math.Min(plot.Right, X(band.EndSeconds));
                        double ownerTop = top + trackIndex[band.DecoderInstance] * trackHeight;
                        double tintTop = ownerTop + NativeEncoderChrome.GridTopInset;
                        if (right > left && ownerTop + trackHeight > tintTop)
                            dc.DrawRectangle(FrozenTint(band.Color, false), null,
                                new Rect(left, tintTop, right - left, ownerTop + trackHeight - tintTop));
                    }
                }
                foreach (LaneBand band in items)
                {
                    double ownerTop = top + trackIndex[band.DecoderInstance] * trackHeight;
                    double x0 = Math.Max(plot.Left, X(band.StartSeconds));
                    double x1 = Math.Min(plot.Right, X(band.EndSeconds));
                    if (x1 < x0) continue;
                    if (band.IsEventMarker)
                    {
                        DrawFrozenError(dc, band, x0, ownerTop + 2, ownerTop, trackHeight, plot);
                        drawn++; errors++; starts++; continue;
                    }
                    if (!fullChrome)
                    {
                        // A narrow row cannot carry a legible 18+16+14.5px
                        // header. Preserve time and owner, not fake text.
                        if (trackHeight < 4)
                        {
                            dc.DrawLine(FrozenPen(band.Color),
                                new Point(x0, ownerTop + trackHeight * .5),
                                new Point(Math.Max(x0 + 1, x1), ownerTop + trackHeight * .5));
                            drawn++; starts++; continue;
                        }
                        if (band.IsBitCell)
                        {
                            if (DecoderBandPolicy.ShowBitGrid(band, _options, _gridOn)
                                && band.StartSeconds >= _from && trackHeight >= 8)
                                dc.DrawLine(FrozenBitGrid, new Point(x0, ownerTop + 2),
                                    new Point(x0, ownerTop + trackHeight));
                            if (DecoderBandPolicy.ShowBitValue(band, _options, _valuesOn)
                                && x1 - x0 >= NativeEncoderChrome.PillMinVisiblePx
                                && trackHeight >= NativeEncoderChrome.PillHeight + 3)
                            {
                                Brush bitFill = band.Label == "0" ? FrozenZeroFill
                                    : band.Label == "1" ? FrozenOneFill : FrozenTint(band.Color, true);
                                var bitRect = new Rect(x0 + 1, ownerTop + 2,
                                    Math.Max(1, Math.Min(x1 - x0 - 2,
                                        NativeEncoderChrome.PillWidth(x1 - x0, band.Label.Length))),
                                    NativeEncoderChrome.PillHeight);
                                dc.DrawRoundedRectangle(bitFill, FrozenPen(band.Color), bitRect,
                                    NativeEncoderChrome.PillCornerRadius, NativeEncoderChrome.PillCornerRadius);
                                DrawFrozenText(dc, band.Label, bitRect, 2, 9,
                                    band.Label == "0" ? FrozenZeroText : band.Label == "1"
                                    ? FrozenOneText : FrozenBadgeText);
                            }
                        }
                        else if (x1 > x0)
                        {
                            double height = Math.Max(1, Math.Min(trackHeight - 3,
                                band.IsFrameBanner ? 7 : 4));
                            var strip = new Rect(x0, ownerTop + 2, Math.Max(1, x1 - x0), height);
                            dc.DrawRectangle(FrozenBrush(band.Color), null, strip);
                            if (height >= 7 && x1 - x0 >= NativeEncoderChrome.BadgeMinSpanPx)
                                DrawFrozenText(dc, band.Label, strip, 2, 9, FrozenBadgeText);
                        }
                        drawn++; starts++; continue;
                    }
                    if (band.IsBitCell)
                        DrawFrozenBit(dc, band, x0, x1, ownerTop, trackHeight, plot);
                    else if (band.IsFrameBanner)
                        DrawFrozenBanner(dc, band, x0, x1, ownerTop, trackHeight, plot);
                    else
                        DrawFrozenFrame(dc, band, x0, x1, ownerTop, trackHeight, plot);
                    drawn++; starts++;
                }
                dc.Pop();
            }
            // A decoder row without a sourced lane belongs to its DECODER,
            // not to an arbitrary physical pin. Draw on the header ribbon.
            foreach (LaneBand unknown in view.Unknown)
            {
                double x = X(unknown.StartSeconds);
                if (x < plot.Left || x > plot.Right) continue;
                dc.DrawLine(FrozenErrorOutline, new Point(x, plot.Top + 2), new Point(x, plot.Top + 18));
                if (!dense && x + 75 < plot.Right)
                    dc.DrawText(F("? " + unknown.Source, 9, Error), new Point(x + 2, plot.Top + 2));
                drawn++; starts++; errors++;
            }
            if (BandDensityActive != dense || BandsDrawn != drawn || BandDensityStarts != (dense ? starts : 0)
                || BandDensityErrors != (dense ? errors : 0) || BandDensityGapRefusals != view.GapRefusals)
            {
                BandDensityActive = dense; BandsDrawn = drawn;
                BandDensityStarts = dense ? starts : 0; BandDensityErrors = dense ? errors : 0;
                BandDensityGapRefusals = view.GapRefusals; QueueStatus();
            }
        }

        // Full-size decoder chrome follows the encoder's fixed header rows.
        // Here "plot top" is the owner's subtrack top: independent instances
        // cannot claim the same header. Nothing asserts a CS deassertion or
        // extrapolates an unobserved endpoint beyond the decoded interval.
        private void DrawFrozenBanner(DrawingContext dc, LaneBand band, double x0, double x1,
            double top, double h, Rect plot)
        {
            if (!NativeEncoderChrome.CommandDrawable(x1 - x0)) return;
            Pen fence = FrozenBannerPen(band.Color);
            double y = NativeEncoderChrome.BannerTop(top);
            if (band.StartSeconds >= _from)
                dc.DrawLine(fence, new Point(x0, y), new Point(x0, top + h));
            if (band.EndSeconds <= _to)
                dc.DrawLine(fence, new Point(x1, y), new Point(x1, top + h));
            if (!NativeEncoderChrome.BannerFits(x1 - x0)) return;
            double width = Math.Min(x1 - x0 - 2, NativeEncoderChrome.BannerWidth(x1 - x0));
            var rect = new Rect(x0 + 1, y, width, NativeEncoderChrome.BannerHeight);
            dc.DrawRoundedRectangle(FrozenTint(band.Color, true), fence, rect,
                NativeEncoderChrome.BannerCornerRadius, NativeEncoderChrome.BannerCornerRadius);
            DrawFrozenText(dc, band.Source + " · " + band.Label, rect,
                NativeEncoderChrome.BannerPadX, 10, FrozenBadgeText);
        }

        private void DrawFrozenFrame(DrawingContext dc, LaneBand band, double x0, double x1,
            double top, double h, Rect plot)
        {
            Pen pen = FrozenPen(band.Color);
            double y = NativeEncoderChrome.BadgeTop(top);
            double boundaryTop = NativeEncoderChrome.BoundaryTop(top);
            // Only observed endpoints get a vertical fence; viewport cuts
            // are never presented as decoded frame boundaries.
            if (band.StartSeconds >= _from)
                dc.DrawLine(pen, new Point(x0, boundaryTop), new Point(x0, top + h));
            if (band.EndSeconds <= _to)
                dc.DrawLine(pen, new Point(x1, boundaryTop), new Point(x1, top + h));
            double spanPx = (band.EndSeconds - band.StartSeconds) / (_to - _from) * plot.Width;
            if (!NativeEncoderChrome.BadgeFits(spanPx, x1 - x0)) return;
            double width = Math.Min(x1 - x0 - 2, NativeEncoderChrome.BadgeWidth(x1 - x0));
            var rect = new Rect(x0 + 1, y, width, NativeEncoderChrome.BadgeHeight);
            dc.DrawRoundedRectangle(FrozenTint(band.Color, true), pen, rect,
                NativeEncoderChrome.BadgeCornerRadius, NativeEncoderChrome.BadgeCornerRadius);
            string label = band.Source + " · " + band.Label;
            if (NativeEncoderChrome.BadgeLabelNeedsTrim(x1 - x0, label.Length))
            {
                int cut = label.IndexOf(' ');
                if (cut >= 0 && cut + 5 < label.Length) label = label.Substring(0, cut + 5);
            }
            DrawFrozenText(dc, label, rect, NativeEncoderChrome.BadgePadX, 9.5, FrozenBadgeText);
        }

        private void DrawFrozenText(DrawingContext dc, string label, Rect rect,
            double padding, double size, Brush color)
        {
            if (string.IsNullOrEmpty(label) || rect.Width <= padding * 2) return;
            double dpi = _frozenTextDpi > 0 ? _frozenTextDpi : (_frozenTextDpi = VisualTreeHelper.GetDpi(this).PixelsPerDip);
            FormattedText text = new FormattedText(label, CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, FrozenGuideTypeface, size, color, dpi);
            if (text.Height > rect.Height) return;
            text.MaxTextWidth = rect.Width - padding * 2;
            text.MaxLineCount = 1;
            text.Trimming = TextTrimming.CharacterEllipsis;
            dc.DrawText(text, new Point(NativeEncoderChrome.CentredTextLeft(rect.Left,
                rect.Width, text.Width, padding), rect.Top + (rect.Height - text.Height) * .5));
        }

        private void DrawFrozenBit(DrawingContext dc, LaneBand band, double x0, double x1,
            double top, double h, Rect plot)
        {
            double spanPx = (band.EndSeconds - band.StartSeconds) / (_to - _from) * plot.Width;
            if (!NativeEncoderChrome.CellDrawable(spanPx)) return;
            if (DecoderBandPolicy.ShowBitGrid(band, _options, _gridOn))
            {
                double lineTop = NativeEncoderChrome.GridTop(top, top);
                if (band.StartSeconds >= _from)
                    dc.DrawLine(FrozenBitGrid, new Point(x0, lineTop), new Point(x0, top + h));
                if (band.EndSeconds <= _to && NativeEncoderChrome.GridLineSeparated(x1, x0))
                    dc.DrawLine(FrozenBitGrid, new Point(x1, lineTop), new Point(x1, top + h));
            }
            if (!DecoderBandPolicy.ShowBitValue(band, _options, _valuesOn)
                || !NativeEncoderChrome.PillFits(spanPx, x1 - x0)
                || band.Label.Length == 0) return;
            double width = NativeEncoderChrome.PillWidth(x1 - x0, band.Label.Length);
            double left = NativeEncoderChrome.PillLeft(x0, x1 - x0, width);
            double y = NativeEncoderChrome.PillTop(
                NativeEncoderChrome.PillAnchor(top, h), top, top + h);
            if (y + NativeEncoderChrome.PillHeight > top + h) return;
            Brush fill = band.Label == "0" ? FrozenZeroFill : band.Label == "1"
                ? FrozenOneFill : FrozenTint(band.Color, true);
            Brush text = band.Label == "0" ? FrozenZeroText : band.Label == "1"
                ? FrozenOneText : FrozenBadgeText;
            var rect = new Rect(left, y, width, NativeEncoderChrome.PillHeight);
            dc.DrawRoundedRectangle(fill, FrozenPen(band.Color), rect,
                NativeEncoderChrome.PillCornerRadius, NativeEncoderChrome.PillCornerRadius);
            DrawFrozenText(dc, band.Label, rect, 2, 9, text);
        }

        private void DrawFrozenError(DrawingContext dc, LaneBand band, double x,
            double y, double top, double h, Rect plot)
        {
            if (h < 12)
            {
                dc.DrawLine(FrozenErrorOutline, new Point(x, top + 1),
                    new Point(x, top + Math.Max(2, h - 1)));
                return;
            }
            double cy = Math.Min(top + h - 6, Math.Max(y + 4, top + 6));
            dc.PushTransform(new TranslateTransform(x, cy));
            dc.DrawGeometry(FrozenErrorFill, FrozenErrorOutline, FrozenErrorDiamond);
            dc.Pop();
            if (x + 55 < plot.Right && h >= 25)
                dc.DrawText(F(band.Source + " !", 9, Error), new Point(x + 7, cy - 6));
        }

        private string FrozenDecoderReadout(int lane, double time)
        {
            double radius = Math.Max(1.0 / Math.Max(1, _rate), 7 * (_to - _from) / Math.Max(1, Plot.Width));
            var hits = new List<LaneBand>();
            hits.AddRange(_frozenAtlas.Between(lane, time - radius, time + radius));
            hits.AddRange(_frozenAtlas.Between(-1, time - radius, time + radius));
            // The hover panel is short: surface owned errors before a stack
            // of innocuous bit cells, instead of letting list insertion order
            // decide which decoder's error becomes invisible.
            hits.Sort((a, b) => a.IsError == b.IsError
                ? a.DecoderInstance.CompareTo(b.DecoderInstance) : a.IsError ? -1 : 1);
            string answer = ""; int shown = 0;
            foreach (LaneBand item in hits)
            {
                if (DecoderBandPolicy.CrossesGap(item.StartSeconds, item.EndSeconds,
                    _frozenGapTimes ?? (_frozenGapTimes = GapTimes()))) continue;
                if (item.IsEventMarker ? Math.Abs(item.StartSeconds - time) > radius
                    : item.StartSeconds > time || item.EndSeconds < time) continue;
                if (++shown > 5) continue;
                answer += "\n" + (item.IsError ? "ERROR " : item.IsFrameBanner ? "CS SPAN "
                    : item.IsBitCell ? "BIT " : "WORD ")
                    + item.Source + (item.Lane < 0 ? " · lane unknown" : " · D" + item.Lane)
                    + ": " + item.Label;
            }
            if (shown > 5) answer += "\n+" + (shown - 5).ToString(CultureInfo.InvariantCulture) + " overlapping guides";
            return answer;
        }

        private void ClickFrozenDecoder(Point at)
        {
            if (_frozenAtlas == null || !_hasView) return;
            int[] rows = VisibleRows();
            if (rows.Length == 0) return;
            int row = Math.Max(0, Math.Min(rows.Length - 1,
                (int)((at.Y - Plot.Top) / Math.Max(1, Plot.Height) * rows.Length)));
            int lane = rows[row]; double time = T(at.X);
            double radius = Math.Max(1.0 / Math.Max(1, _rate), 6 * (_to - _from) / Math.Max(1, Plot.Width));
            if (at.Y <= Plot.Top + 18)
            {
                foreach (LaneBand unknown in _frozenAtlas.Between(-1, time - radius, time + radius))
                {
                    if (!unknown.IsEventMarker || Math.Abs(time - unknown.StartSeconds) > radius) continue;
                    Action<int, int, double, string> unknownHandler = FrozenDecoderClicked;
                    if (unknownHandler != null) unknownHandler(-1, unknown.DecoderInstance,
                        unknown.StartSeconds, unknown.Source);
                    return;
                }
            }
            LaneBand chosen = null; double distance = double.PositiveInfinity;
            foreach (LaneBand band in _frozenAtlas.Between(lane, time - radius, time + radius))
            {
                if (DecoderBandPolicy.CrossesGap(band.StartSeconds, band.EndSeconds,
                    _frozenGapTimes ?? (_frozenGapTimes = GapTimes()))) continue;
                double d = band.IsEventMarker ? Math.Abs(time - band.StartSeconds)
                    : time >= band.StartSeconds && time <= band.EndSeconds ? 0 : Math.Min(
                        Math.Abs(time - band.StartSeconds), Math.Abs(time - band.EndSeconds));
                if (d < distance || (d == distance && band.IsError && chosen != null && !chosen.IsError))
                { chosen = band; distance = d; }
            }
            if (chosen == null) return;
            Action<int, int, double, string> handler = FrozenDecoderClicked;
            if (handler != null) handler(chosen.Lane, chosen.DecoderInstance, chosen.StartSeconds, chosen.Source);
        }
    }
}
