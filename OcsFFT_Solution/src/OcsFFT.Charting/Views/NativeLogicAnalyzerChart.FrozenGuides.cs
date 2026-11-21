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
        private readonly Dictionary<Color, Brush> _frozenBrushes = new Dictionary<Color, Brush>();
        private readonly Dictionary<Color, Pen> _frozenPens = new Dictionary<Color, Pen>();
        private static readonly Pen FrozenBitGrid = MakeFrozenBitGrid();
        private static readonly Brush FrozenErrorFill = BrushOf(90, 22, 30);
        // Partial-class static initializer order across files is not a
        // contract. Build these pens from their own colours, not the base
        // file's Grid/Error fields, which may not be initialized yet.
        private static readonly Pen FrozenErrorOutline = PenOf(BrushOf(224, 83, 79), 1.6);
        private static readonly Brush FrozenBadgeText = BrushOf(238, 245, 251);

        private sealed class FrozenGuideView
        {
            public double From, To, Width;
            public int Scroll;
            public List<LaneBand>[] Items;
            public List<LaneBand> Unknown;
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

        /// <summary>Attach evidence only after a capture has stopped. This
        /// index is immutable and remains stable through zoom, pan and hover;
        /// callers clear it before a new Live run or a new capture.</summary>
        public void SetFrozenDecoderBands(IList<LaneBand> explicitEvidence)
        {
            _frozenAtlas = new FrozenDecoderAtlas(explicitEvidence);
            _frozenView = null;
            _frozenGapTimes = null;
            BandsOffered = _frozenAtlas.Count;
            InvalidateVisual();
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
            }
            _frozenView = view;
            return view;
        }

        private void DrawFrozenDecoderGuides(DrawingContext dc, int[] rows, Rect plot)
        {
            FrozenGuideView view = FrozenViewport(plot, rows);
            double h = rows.Length == 0 ? 0 : plot.Height / rows.Length;
            // A deep record remains responsive: count every visible start,
            // project to pixel cells instead of painting millions of badges.
            bool dense = view.Count > MaxBoxes;
            int drawn = 0, starts = 0, errors = 0;
            for (int row = 0; row < rows.Length; row++)
            {
                int lane = rows[row];
                List<LaneBand> items = view.Items[lane];
                if (items == null || items.Count == 0) continue;
                double top = plot.Top + row * h;
                if (dense)
                {
                    int bins = Math.Max(1, Math.Min((int)plot.Width, Math.Max(12, MaxBoxes / Math.Max(1, rows.Length))));
                    var counts = new int[bins]; var bad = new int[bins];
                    foreach (LaneBand band in items)
                    {
                        if (band.StartSeconds < _from || band.StartSeconds > _to) continue;
                        int bin = Math.Min(bins - 1, Math.Max(0, (int)((band.StartSeconds - _from) / (_to - _from) * bins)));
                        counts[bin]++; if (band.IsError) bad[bin]++;
                        starts++; if (band.IsError) errors++;
                    }
                    for (int b = 0; b < bins; b++)
                    {
                        if (counts[b] == 0) continue;
                        double x0 = plot.Left + plot.Width * b / bins;
                        double x1 = plot.Left + plot.Width * (b + 1) / bins;
                        dc.DrawRoundedRectangle(bad[b] > 0 ? Error : MarkerB, null,
                            new Rect(x0, top + 2, Math.Max(1, x1 - x0 - 1), Math.Max(2, h * .13)), 1.5, 1.5);
                        drawn++;
                    }
                    continue;
                }
                // Each active decoder instance gets its own subtrack; neither
                // overlapping decoders nor simultaneous errors get conflated.
                var tracks = new List<int>();
                foreach (LaneBand band in items)
                    if (!tracks.Contains(band.DecoderInstance)) tracks.Add(band.DecoderInstance);
                tracks.Sort();
                double badgeHeight = Math.Min(NativeEncoderChrome.BadgeHeight,
                    Math.Max(2, h * .32 / Math.Max(1, tracks.Count)));
                foreach (LaneBand band in items)
                {
                    int track = tracks.IndexOf(band.DecoderInstance);
                    double y = top + 2 + track * badgeHeight;
                    double x0 = Math.Max(plot.Left, X(band.StartSeconds));
                    double x1 = Math.Min(plot.Right, X(band.EndSeconds));
                    if (x1 < x0) continue;
                    if (band.IsEventMarker)
                    {
                        DrawFrozenError(dc, band, x0, y, top, h, plot);
                        drawn++; errors++; starts++; continue;
                    }
                    if (band.IsBitCell)
                    {
                        DrawFrozenBit(dc, band, x0, x1, y, top, h, plot);
                        drawn++; starts++; continue;
                    }
                    DrawFrozenFrame(dc, band, x0, x1, y, top, h, badgeHeight, plot);
                    drawn++; starts++;
                }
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

        private void DrawFrozenFrame(DrawingContext dc, LaneBand band, double x0, double x1,
            double y, double top, double h, double badgeHeight, Rect plot)
        {
            Pen pen = FrozenPen(band.Color);
            Brush fill = FrozenBrush(band.Color);
            double bottom = Math.Min(top + h - 2, y + badgeHeight);
            if (x1 - x0 < 1) x1 = x0 + 1;
            // The end caps are source endpoints, not viewport cuts.
            double boundaryBottom = Math.Min(top + h - 2, Math.Max(bottom + 2, top + h * .7));
            if (band.StartSeconds >= _from && band.StartSeconds <= _to)
                dc.DrawLine(pen, new Point(x0, y), new Point(x0, boundaryBottom));
            if (band.EndSeconds >= _from && band.EndSeconds <= _to)
                dc.DrawLine(pen, new Point(x1, y), new Point(x1, boundaryBottom));
            if (x1 - x0 < NativeEncoderChrome.BadgeMinVisiblePx || badgeHeight < 8) return;
            double width = Math.Min(x1 - x0 - 1, Math.Max(NativeEncoderChrome.BadgeMinWidthPx, x1 - x0 - 2));
            dc.DrawRoundedRectangle(fill, pen, new Rect(x0 + .5, y, width, badgeHeight),
                NativeEncoderChrome.BadgeCornerRadius, NativeEncoderChrome.BadgeCornerRadius);
            if (x1 - x0 >= NativeEncoderChrome.BadgeMinSpanPx && badgeHeight >= 12)
            {
                string label = band.Source + " · " + band.Label;
                FormattedText text = F(label, 9, FrozenBadgeText);
                text.MaxTextWidth = Math.Max(1, width - NativeEncoderChrome.BadgePadX * 2);
                text.Trimming = TextTrimming.CharacterEllipsis;
                dc.DrawText(text, new Point(x0 + NativeEncoderChrome.BadgePadX, y));
            }
        }

        private void DrawFrozenBit(DrawingContext dc, LaneBand band, double x0, double x1,
            double y, double top, double h, Rect plot)
        {
            if (x1 - x0 < NativeEncoderChrome.MinCellPx) return;
            if (DecoderBandPolicy.ShowBitGrid(band, _options, _gridOn))
            {
                double lineTop = Math.Max(top + NativeEncoderChrome.GridLaneInset, y + 2);
                if (band.StartSeconds >= _from) dc.DrawLine(FrozenBitGrid,
                    new Point(x0, lineTop), new Point(x0, top + h - 2));
                if (band.EndSeconds <= _to && x1 - x0 >= NativeEncoderChrome.MinGridGapPx)
                    dc.DrawLine(FrozenBitGrid, new Point(x1, lineTop), new Point(x1, top + h - 2));
            }
            if (!DecoderBandPolicy.ShowBitValue(band, _options, _valuesOn)
                || x1 - x0 < NativeEncoderChrome.PillMinCellPx || h < 30) return;
            double w = Math.Min(x1 - x0 - 2, NativeEncoderChrome.PillWidth(x1 - x0, Math.Min(6, band.Label.Length)));
            if (w < NativeEncoderChrome.PillMinVisiblePx) return;
            double cy = top + h * .55;
            var rect = new Rect(x0 + (x1 - x0 - w) / 2, cy, w, NativeEncoderChrome.PillHeight);
            dc.DrawRoundedRectangle(FrozenBrush(band.Color), FrozenPen(band.Color), rect,
                NativeEncoderChrome.PillCornerRadius, NativeEncoderChrome.PillCornerRadius);
            FormattedText text = F(band.Label, 9, FrozenBadgeText);
            text.MaxTextWidth = Math.Max(1, w - 4); text.Trimming = TextTrimming.CharacterEllipsis;
            dc.DrawText(text, new Point(rect.Left + 2, rect.Top));
        }

        private void DrawFrozenError(DrawingContext dc, LaneBand band, double x,
            double y, double top, double h, Rect plot)
        {
            double cy = Math.Min(top + h - 6, Math.Max(y + 4, top + 6));
            var geometry = new StreamGeometry();
            using (StreamGeometryContext g = geometry.Open())
            {
                g.BeginFigure(new Point(x, cy - 5), true, true);
                g.LineTo(new Point(x + 5, cy), true, false);
                g.LineTo(new Point(x, cy + 5), true, false);
                g.LineTo(new Point(x - 5, cy), true, false);
            }
            geometry.Freeze();
            dc.DrawGeometry(FrozenErrorFill, FrozenErrorOutline, geometry);
            if (x + 55 < plot.Right && h >= 25)
                dc.DrawText(F(band.Source + " !", 9, Error), new Point(x + 7, cy - 6));
        }

        private string FrozenDecoderReadout(int lane, double time)
        {
            double radius = Math.Max(1.0 / Math.Max(1, _rate), 7 * (_to - _from) / Math.Max(1, Plot.Width));
            var hits = new List<LaneBand>();
            hits.AddRange(_frozenAtlas.Between(lane, time - radius, time + radius));
            hits.AddRange(_frozenAtlas.Between(-1, time - radius, time + radius));
            string answer = ""; int shown = 0;
            foreach (LaneBand item in hits)
            {
                if (DecoderBandPolicy.CrossesGap(item.StartSeconds, item.EndSeconds,
                    _frozenGapTimes ?? (_frozenGapTimes = GapTimes()))) continue;
                if (item.IsEventMarker ? Math.Abs(item.StartSeconds - time) > radius
                    : item.StartSeconds > time || item.EndSeconds < time) continue;
                if (++shown > 5) continue;
                answer += "\n" + (item.IsError ? "ERROR " : item.IsBitCell ? "BIT " : "FRAME ")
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
