// =====================================================================
// ENF OcsFFT — Core / Capture / TimelineModel.cs
// ---------------------------------------------------------------------------
// Epoch 1.2 (R99): the pure math behind the EVENT TIMELINE strip. An
// EventDatabase plus a visible window plus a pixel width becomes render
// primitives: density bins (the activity histogram), span bars and point
// ticks in PIXEL space, with label culling and a point budget. The UI
// control (Charting/Views/TimelineStrip) only draws what this returns —
// every number here is self-tested with golden pixel values.
//
// Mapping contract:
//   * x(t) = (t - from) / (to - from) * widthPx  — linear, no log axis;
//   * spans CLAMP to [0, widthPx] (a frame that starts before the view
//     still renders — the Intersecting semantics of the database);
//   * density is START-based with the LAST bin closed (EventDatabase
//     .Density) — an event exactly at the window end is counted;
//   * point events above PointBudget are culled to density-only (the
//     histogram still shows them — no silent data loss, only drawing
//     discipline); span events are never culled;
//   * ShowLabel gates on the SPAN's clamped pixel width vs
//     MinSpanLabelPx — the strip may still trim by text width.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>One density column of the timeline (start-based histogram).</summary>
    public sealed class TimelineBin
    {
        /// <summary>Bin start in seconds (bin i covers [start, start+width)).</summary>
        public double StartSeconds;
        /// <summary>Bin width in seconds.</summary>
        public double WidthSeconds;
        /// <summary>Event starts inside this bin.</summary>
        public int Count;
        /// <summary>Normalized height 0..1 (count / busiest bin; 0 when no events).</summary>
        public double Height;
    }

    /// <summary>One renderable event in pixel space.</summary>
    public sealed class TimelineMark
    {
        /// <summary>Point centre in px; spans: the clamped start.</summary>
        public double X;
        /// <summary>Span pixel range, clamped to [0, width]. Points: X0 == X1 == X.</summary>
        public double X0;
        public double X1;
        public bool IsSpan;
        public double TimeSeconds;
        /// <summary>Span end in seconds (== TimeSeconds for points).</summary>
        public double EndSeconds;
        public string Kind;
        public string Source;
        public string Label;
        public int Lane = -1;
        public int Channel = -1;
        /// <summary>Span wide enough (in px) to carry its label.</summary>
        public bool ShowLabel;
    }

    /// <summary>The prepared (pixel-space) timeline for one window.</summary>
    public sealed class TimelinePrepared
    {
        public double FromSeconds;
        public double ToSeconds;
        public double WidthPx;
        public double BinPx;
        public readonly List<TimelineBin> Bins = new List<TimelineBin>();
        /// <summary>Marks in time order (points culled above the budget).</summary>
        public readonly List<TimelineMark> Marks = new List<TimelineMark>();
        /// <summary>True when point events were culled to density-only.</summary>
        public bool PointsCulled;
        /// <summary>Events intersecting the window (spans + points, culled or not).</summary>
        public int TotalEvents;
        public int PointCount;
        public int SpanCount;
    }

    /// <summary>Pure database -> pixel-space mapping for the timeline strip.</summary>
    public static class TimelineModel
    {
        /// <summary>Density column width in px (a window narrower than this shows 1 bin).</summary>
        public const double DefaultBinPx = 12.0;

        /// <summary>A span must be at least this wide (px) to carry a label.</summary>
        public const double MinSpanLabelPx = 48.0;

        /// <summary>Point events above this count in one window cull to density-only.</summary>
        public const int PointBudget = 400;

        /// <summary>Hard bin ceiling (defensive: absurd widths must not allocate).</summary>
        public const int MaxBins = 4096;

        /// <summary>
        /// Map a database + window + pixel width to render primitives.
        /// Throws ArgumentException for a non-positive width or an
        /// empty/NaN window, ArgumentNullException for a null database.
        /// </summary>
        public static TimelinePrepared Prepare(EventDatabase database, double fromSeconds,
                                               double toSeconds, double widthPx, double binPx)
        {
            if (database == null) throw new ArgumentNullException("database");
            if (double.IsNaN(widthPx) || widthPx <= 0)
            {
                throw new ArgumentException("Timeline width must be positive pixels.");
            }
            if (double.IsNaN(fromSeconds) || double.IsNaN(toSeconds) || toSeconds <= fromSeconds)
            {
                throw new ArgumentException("The timeline window must be a positive time span.");
            }
            if (double.IsNaN(binPx) || binPx <= 0) binPx = DefaultBinPx;

            var prepared = new TimelinePrepared
            {
                FromSeconds = fromSeconds,
                ToSeconds = toSeconds,
                WidthPx = widthPx,
                BinPx = binPx
            };

            int binCount = (int)(widthPx / binPx);
            if (binCount < 1) binCount = 1;
            if (binCount > MaxBins) binCount = MaxBins;
            int[] counts = database.Density(fromSeconds, toSeconds, binCount);
            int busiest = 0;
            for (int i = 0; i < counts.Length; i++)
            {
                if (counts[i] > busiest) busiest = counts[i];
            }
            double binWidth = (toSeconds - fromSeconds) / binCount;
            for (int i = 0; i < binCount; i++)
            {
                prepared.Bins.Add(new TimelineBin
                {
                    StartSeconds = fromSeconds + i * binWidth,
                    WidthSeconds = binWidth,
                    Count = counts[i],
                    Height = busiest > 0 ? (double)counts[i] / busiest : 0.0
                });
            }

            double span = toSeconds - fromSeconds;
            List<CaptureEvent> intersecting = database.Intersecting(fromSeconds, toSeconds);
            prepared.TotalEvents = intersecting.Count;
            int points = 0;
            foreach (CaptureEvent entry in intersecting)
            {
                if (entry.EndSeconds.HasValue) prepared.SpanCount++; else points++;
            }
            prepared.PointCount = points;
            prepared.PointsCulled = points > PointBudget;

            foreach (CaptureEvent entry in intersecting)
            {
                if (!entry.EndSeconds.HasValue && prepared.PointsCulled) continue;
                var mark = new TimelineMark
                {
                    TimeSeconds = entry.TimeSeconds,
                    EndSeconds = entry.EndSeconds.HasValue ? entry.EndSeconds.Value : entry.TimeSeconds,
                    Kind = entry.Kind,
                    Source = entry.Source,
                    Label = entry.Label,
                    Lane = entry.Lane,
                    Channel = entry.Channel,
                    IsSpan = entry.EndSeconds.HasValue
                };
                if (mark.IsSpan)
                {
                    double x0 = (entry.TimeSeconds - fromSeconds) / span * widthPx;
                    double x1 = (entry.EndSeconds.Value - fromSeconds) / span * widthPx;
                    mark.X0 = Clamp(x0, 0.0, widthPx);
                    mark.X1 = Clamp(x1, 0.0, widthPx);
                    if (mark.X1 < mark.X0) { double t = mark.X0; mark.X0 = mark.X1; mark.X1 = t; }
                    if (mark.X1 - mark.X0 < 1.0) mark.X1 = mark.X0 + 1.0;   // a span always draws
                    mark.X = mark.X0;
                    mark.ShowLabel = (mark.X1 - mark.X0) >= MinSpanLabelPx
                                     && !string.IsNullOrEmpty(mark.Label);
                }
                else
                {
                    mark.X = (entry.TimeSeconds - fromSeconds) / span * widthPx;
                    mark.X0 = mark.X;
                    mark.X1 = mark.X;
                }
                prepared.Marks.Add(mark);
            }
            return prepared;
        }

        /// <summary>Inverse map: the time at a pixel (NOT clamped — caller decides).</summary>
        public static double TimeAt(TimelinePrepared prepared, double xPx)
        {
            if (prepared == null) throw new ArgumentNullException("prepared");
            double span = prepared.ToSeconds - prepared.FromSeconds;
            return prepared.FromSeconds + xPx / prepared.WidthPx * span;
        }

        /// <summary>The event nearest to a pixel (null outside [0, width]).</summary>
        public static CaptureEvent HitTest(EventDatabase database, TimelinePrepared prepared, double xPx)
        {
            if (database == null) throw new ArgumentNullException("database");
            if (prepared == null) throw new ArgumentNullException("prepared");
            if (xPx < 0.0 || xPx > prepared.WidthPx) return null;
            return database.NearestIncludingSpans(TimeAt(prepared, xPx));
        }

        private static double Clamp(double value, double minimum, double maximum)
        {
            if (value < minimum) return minimum;
            if (value > maximum) return maximum;
            return value;
        }
    }
}
