// =====================================================================
// ENF OcsFFT — Charting / Views / RecordNavigator.cs
// ---------------------------------------------------------------------------
// R157 (his order: «عمق رکورد دیتا رو داشته باشیم که چارت عقب رو کنیم
// ببینیم چه اتفاقاتی افتاده، کنترلش خیلی راحت باشه»).
//
// THE WHOLE RECORD, ALWAYS IN SIGHT. The chart shows a window; this strip
// shows the ENTIRE capture at once — a density profile (how many lane
// transitions happen per bucket) with the current view drawn on top as a
// draggable glass. So a 5 ms window inside a 10 s record is never "lost":
// he sees where he is, drags the glass back through the events, clicks a
// quiet spot, or wheels to zoom around the cursor.
//
// Industrial behaviour it copies (Saleae / sigrok PulseView):
//   * click        -> centre the view there (never scrolls off the record)
//   * drag window  -> pan (clamped to the record)
//   * drag an edge -> resize the window (a zoom that follows the mouse)
//   * wheel        -> zoom around the pointer
//   * double-click -> fit the whole record
// The control owns NO data beyond the density profile (n ints per bucket),
// so a deep record costs kilobytes, not megabytes.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Enf.OcsFFT.Charting.Views
{
    /// <summary>The whole-record navigator: a density profile + a live view window.</summary>
    public sealed class RecordNavigator : FrameworkElement
    {
        private double _totalSeconds;
        private int[] _buckets = new int[0];
        private double _viewFrom;
        private double _viewTo = 1.0;
        private int _peak;

        private DragKind _drag = DragKind.None;
        private double _dragAnchorSeconds;
        private double _dragFrom;
        private double _dragTo;

        private enum DragKind { None, Window, LeftEdge, RightEdge }

        private static readonly Brush Back = Frozen(Color.FromRgb(0x1B, 0x1B, 0x21));
        private static readonly Brush Bucket = Frozen(Color.FromRgb(0x3D, 0x6E, 0x8C));
        private static readonly Brush Glass = Frozen(Color.FromArgb(0x38, 0x8F, 0xD6, 0xFF));
        private static readonly Pen GlassPen = FrozenPen(Color.FromRgb(0x8F, 0xD6, 0xFF), 1.4);
        private static readonly Pen HandlePen = FrozenPen(Color.FromRgb(0xD8, 0xE6, 0xF2), 1.0);
        private static readonly Brush Label = Frozen(Color.FromRgb(0xC9, 0xD3, 0xDD));

        private static Brush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static Pen FrozenPen(Color color, double thickness)
        {
            var pen = new Pen(Frozen(color), thickness);
            pen.Freeze();
            return pen;
        }

        /// <summary>The user moved the glass (from, to in seconds) — the
        /// host applies it to the chart.</summary>
        public event Action<double, double> ViewRequested;

        public RecordNavigator()
        {
            Height = 46;
            MinHeight = 34;
            Cursor = Cursors.Hand;
            ToolTip = "The whole record: click to go there, drag the window to pan, drag its edges to zoom, wheel to zoom, double-click to fit.";
        }

        /// <summary>Set the record and its density profile. The profile is
        /// one count per horizontal bucket (the transition count inside
        /// it); a null/empty profile still draws the glass honestly.</summary>
        public void SetRecord(double totalSeconds, int[] transitionBuckets)
        {
            if (double.IsNaN(totalSeconds) || double.IsInfinity(totalSeconds) || totalSeconds <= 0)
            {
                _totalSeconds = 0.0;
                _buckets = new int[0];
                _peak = 0;
                InvalidateVisual();
                return;
            }
            _totalSeconds = totalSeconds;
            _buckets = transitionBuckets ?? new int[0];
            _peak = 0;
            foreach (int count in _buckets)
            {
                if (count > _peak) _peak = count;
            }
            InvalidateVisual();
        }

        /// <summary>The chart's current window (seconds).</summary>
        public void SetView(double fromSeconds, double toSeconds)
        {
            if (_totalSeconds <= 0) return;
            double a = Clamp(fromSeconds, 0, _totalSeconds);
            double b = Clamp(toSeconds, 0, _totalSeconds);
            if (b < a) { double t = a; a = b; b = t; }
            if (b - a < _totalSeconds * 1e-9) b = Math.Min(_totalSeconds, a + _totalSeconds * 1e-9);
            _viewFrom = a;
            _viewTo = b;
            InvalidateVisual();
        }

        private static double Clamp(double v, double lo, double hi)
        {
            if (double.IsNaN(v)) return lo;
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }

        /// <summary>The density profile from a bus-word capture: the number
        /// of lanes that CHANGE per bucket (a bucket = one pixel column at
        /// the control's width). One linear pass, no per-sample allocation.</summary>
        public static int[] DensityProfile(uint[] words, int laneCount, int bucketCount)
        {
            return DensityProfile(words, laneCount, bucketCount, 0, 0, null);
        }

        /// <summary>R182: seam-aware density profile — resets previous state on
        /// DMA burst boundaries so inter-burst phase jumps never draw fake
        /// high-density spikes on the RecordNavigator strip.</summary>
        public static int[] DensityProfile(
            uint[] words,
            int laneCount,
            int bucketCount,
            int segmentLength,
            int segmentOffset,
            int[] segmentStarts)
        {
            return DensityProfile(words, laneCount, bucketCount, segmentLength,
                segmentOffset, segmentStarts, uint.MaxValue);
        }

        /// <summary>Seam-aware density for only the selected lanes. The raw
        /// record stays untouched; a zero mask yields an empty profile.</summary>
        public static int[] DensityProfile(
            uint[] words, int laneCount, int bucketCount, int segmentLength,
            int segmentOffset, int[] segmentStarts, uint selectedMask)
        {
            if (words == null || words.Length == 0 || bucketCount < 1) return new int[0];
            var profile = new int[bucketCount];
            int n = words.Length;
            int lanes = laneCount < 1 ? 1 : laneCount;
            uint laneMask = (lanes >= 32 ? uint.MaxValue : ((1u << lanes) - 1u)) & selectedMask;
            int[] seams = BuildSeamIndices(n, segmentLength, segmentOffset, segmentStarts);
            int seamCur = 0;
            int lastBucket = -1;
            int bucket = 0;
            int bucketEnd = (int)((1L * n + bucketCount - 1) / bucketCount);
            uint previous = words[0] & laneMask;
            for (int i = 1; i < n; i++)
            {
                while (i >= bucketEnd && bucket + 1 < bucketCount)
                {
                    bucket++;
                    bucketEnd = (int)(((long)(bucket + 1) * n + bucketCount - 1) / bucketCount);
                }
                uint here = words[i] & laneMask;
                if (seamCur < seams.Length && i == seams[seamCur])
                {
                    seamCur++;
                    previous = here;
                    continue;
                }
                if (here != previous)
                {
                    // a bucket's bar counts the transitions that land in it
                    if (bucket != lastBucket && profile[bucket] == 0) profile[bucket] = 1;
                    else profile[bucket]++;
                    lastBucket = bucket;
                    previous = here;
                }
            }
            return profile;
        }

        private static int[] BuildSeamIndices(int totalSamples, int segmentLength, int segmentOffset, int[] segmentStarts)
        {
            if (totalSamples <= 1) return new int[0];
            if (segmentStarts != null)
            {
                if (segmentStarts.Length == 0) return new int[0];
                var valid = new List<int>(segmentStarts.Length);
                int last = 0;
                for (int i = 0; i < segmentStarts.Length; i++)
                {
                    int s = segmentStarts[i];
                    if (s <= 0 || s >= totalSamples) continue;
                    if (s > last)
                    {
                        valid.Add(s);
                        last = s;
                    }
                }
                return valid.ToArray();
            }
            if (segmentLength <= 1 || totalSamples <= segmentLength) return new int[0];
            int segOff = ((segmentOffset % segmentLength) + segmentLength) % segmentLength;
            int firstSeam = segOff == 0 ? segmentLength : (segmentLength - segOff);
            if (firstSeam >= totalSamples) return new int[0];
            int count = 1 + (totalSamples - 1 - firstSeam) / segmentLength;
            var seams = new int[count];
            int idx = 0;
            for (int s = firstSeam; s < totalSamples && idx < count; s += segmentLength)
            {
                seams[idx++] = s;
            }
            return seams;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth;
            double h = ActualHeight;
            if (w <= 2 || h <= 2) return;
            dc.DrawRectangle(Back, null, new Rect(0, 0, w, h));

            double plotH = Math.Max(4, h - 16);
            if (_totalSeconds > 0 && _buckets.Length > 0)
            {
                // logarithmic height: a 1000-transition bucket and a
                // 1-transition one are both visible (linear would hide the
                // whole quiet half of the record)
                double scale = Math.Log(1.0 + Math.Max(1, _peak));
                double barW = w / _buckets.Length;
                for (int i = 0; i < _buckets.Length; i++)
                {
                    if (_buckets[i] <= 0) continue;
                    double frac = Math.Log(1.0 + _buckets[i]) / scale;
                    double barH = Math.Max(1.5, frac * plotH);
                    var rect = new Rect(i * barW, plotH - barH, Math.Max(1.0, barW), barH);
                    dc.DrawRectangle(Bucket, null, rect);
                }
            }
            else if (_totalSeconds <= 0)
            {
                var text = Formatted("no record yet — capture to fill this strip", 11);
                dc.DrawText(text, new Point(8, (h - text.Height) / 2));
                return;
            }

            // the view glass
            if (_totalSeconds > 0)
            {
                double span = Math.Max(1e-12, _viewTo - _viewFrom);
                double x0 = Clamp(_viewFrom / _totalSeconds, 0, 1) * w;
                double x1 = Clamp(_viewTo / _totalSeconds, 0, 1) * w;
                if (x1 - x0 < 3) x1 = Math.Min(w, x0 + 3);
                var glass = new Rect(x0, 0, Math.Max(2, x1 - x0), plotH);
                dc.DrawRectangle(Glass, GlassPen, glass);
                // the edge handles: a 1-px line, a 3-px grab zone (the hit
                // test below uses the same numbers)
                dc.DrawLine(HandlePen, new Point(x0 + 0.5, 2), new Point(x0 + 0.5, plotH - 2));
                dc.DrawLine(HandlePen, new Point(x1 - 0.5, 2), new Point(x1 - 0.5, plotH - 2));

                string caption = "record " + SecondsText(_totalSeconds)
                    + "   ·   window " + SecondsText(span)
                    + "   ·   " + PercentText(span / _totalSeconds) + " of the record";
                dc.DrawText(Formatted(caption, 10), new Point(6, plotH + 3));
            }
        }

        private static string PercentText(double fraction)
        {
            if (fraction >= 0.999) return "all";
            if (fraction < 0.001) return "<0.1 %";
            return (fraction * 100.0).ToString("0.#", CultureInfo.InvariantCulture) + " %";
        }

        private static string SecondsText(double seconds)
        {
            if (seconds < 1e-6) return (seconds * 1e9).ToString("0.#", CultureInfo.InvariantCulture) + " ns";
            if (seconds < 1e-3) return (seconds * 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " µs";
            if (seconds < 1.0) return (seconds * 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " ms";
            return seconds.ToString("0.####", CultureInfo.InvariantCulture) + " s";
        }

        private static FormattedText Formatted(string text, double size)
        {
            return new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                size, Label, 1.0);
        }

        private double SecondsAt(double x)
        {
            if (_totalSeconds <= 0 || ActualWidth <= 0) return 0.0;
            return Clamp(x / ActualWidth, 0, 1) * _totalSeconds;
        }

        private const double HandleGrab = 4.0;

        private DragKind HitKind(Point p)
        {
            if (_totalSeconds <= 0) return DragKind.None;
            double x0 = Clamp(_viewFrom / _totalSeconds, 0, 1) * ActualWidth;
            double x1 = Clamp(_viewTo / _totalSeconds, 0, 1) * ActualWidth;
            if (Math.Abs(p.X - x0) <= HandleGrab) return DragKind.LeftEdge;
            if (Math.Abs(p.X - x1) <= HandleGrab) return DragKind.RightEdge;
            if (p.X > x0 && p.X < x1) return DragKind.Window;
            return DragKind.None;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (_totalSeconds <= 0) { base.OnMouseLeftButtonDown(e); return; }
            Point p = e.GetPosition(this);
            if (e.ClickCount == 2)
            {
                // double-click: the whole record
                if (ViewRequested != null) ViewRequested(0.0, _totalSeconds);
                e.Handled = true;
                return;
            }
            _drag = HitKind(p);
            if (_drag == DragKind.None)
            {
                // a click OUTSIDE the glass centres it there (the fastest
                // way to look at an event he just spotted in the profile)
                double span = Math.Max(1e-12, _viewTo - _viewFrom);
                double centre = SecondsAt(p.X);
                double from = Clamp(centre - span / 2.0, 0, Math.Max(0, _totalSeconds - span));
                if (ViewRequested != null) ViewRequested(from, from + span);
                e.Handled = true;
                return;
            }
            _dragAnchorSeconds = SecondsAt(p.X);
            _dragFrom = _viewFrom;
            _dragTo = _viewTo;
            CaptureMouse();
            Cursor = _drag == DragKind.Window ? Cursors.SizeAll : Cursors.SizeWE;
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_totalSeconds <= 0) { base.OnMouseMove(e); return; }
            Point p = e.GetPosition(this);
            if (_drag == DragKind.None)
            {
                DragKind hot = HitKind(p);
                Cursor = hot == DragKind.Window ? Cursors.SizeAll
                    : hot == DragKind.None ? Cursors.Hand : Cursors.SizeWE;
                base.OnMouseMove(e);
                return;
            }
            double span = Math.Max(1e-12, _dragTo - _dragFrom);
            if (_drag == DragKind.Window)
            {
                double delta = SecondsAt(p.X) - _dragAnchorSeconds;
                double from = Clamp(_dragFrom + delta, 0, Math.Max(0, _totalSeconds - span));
                if (ViewRequested != null) ViewRequested(from, from + span);
            }
            else if (_drag == DragKind.LeftEdge)
            {
                double from = Clamp(SecondsAt(p.X), 0, _dragTo - _totalSeconds * 1e-6);
                if (ViewRequested != null) ViewRequested(from, _dragTo);
            }
            else
            {
                double to = Clamp(SecondsAt(p.X), _dragFrom + _totalSeconds * 1e-6, _totalSeconds);
                if (ViewRequested != null) ViewRequested(_dragFrom, to);
            }
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (_drag != DragKind.None)
            {
                _drag = DragKind.None;
                ReleaseMouseCapture();
                Cursor = Cursors.Hand;
                e.Handled = true;
            }
            base.OnMouseLeftButtonUp(e);
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (_totalSeconds <= 0) { base.OnMouseWheel(e); return; }
            double at = SecondsAt(e.GetPosition(this).X);
            double span = Math.Max(1e-12, _viewTo - _viewFrom);
            double factor = e.Delta > 0 ? 0.5 : 2.0;      // wheel up = zoom IN
            double newSpan = Clamp(span * factor, _totalSeconds * 1e-6, _totalSeconds);
            double fraction = (at - _viewFrom) / span;
            double from = at - newSpan * fraction;
            if (from < 0) from = 0;
            if (from + newSpan > _totalSeconds) from = _totalSeconds - newSpan;
            if (ViewRequested != null) ViewRequested(from, from + newSpan);
            e.Handled = true;
        }
    }
}
