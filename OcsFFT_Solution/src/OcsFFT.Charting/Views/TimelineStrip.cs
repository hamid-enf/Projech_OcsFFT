// =====================================================================
// ENF OcsFFT — Charting / Views / TimelineStrip.cs
// ---------------------------------------------------------------------------
// R99 (Epoch 1.2): the EVENT TIMELINE — a thin strip under a chart that
// renders one EventDatabase over the chart's visible time window:
//   * density columns (the activity histogram — events that were culled
//     from drawing still show up here);
//   * span bars with labels when they fit (protocol frames, regions);
//   * point ticks (triggers, measurements, annotations);
//   * hover = vertical probe line + tooltip; click = the nearest event
//     (EventClicked, 12-px tolerance) — the window wires that to row
//     selection / zoom.
// All positioning math lives in Core (TimelineModel — self-tested with
// golden pixel values); this control only draws and hit-tests. Code-only
// FrameworkElement (no XAML), the FpsMeter pattern.
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Charting.Views
{
    /// <summary>The event timeline strip (renders an EventDatabase over a time window).</summary>
    public sealed class TimelineStrip : FrameworkElement
    {
        private const double HoverTolerancePx = 12.0;

        private static readonly Brush BackgroundBrush = MakeBrush(Color.FromRgb(0x23, 0x23, 0x29));
        private static readonly Brush BorderBrushColor = MakeBrush(Color.FromRgb(0x3A, 0x3A, 0x42));
        private static readonly Brush DensityBrush = MakeBrush(Color.FromArgb(0x66, 0x7F, 0x9B, 0xB3));
        private static readonly Brush HintBrush = MakeBrush(Color.FromRgb(0x8A, 0x8F, 0x98));
        private static readonly Brush ProbeBrush = MakeBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF));
        private static readonly Pen BorderPen = MakePen(BorderBrushColor);

        private static readonly Brush TriggerBrush = MakeBrush(Color.FromRgb(0xFF, 0xB8, 0x3D));
        private static readonly Brush DecodeBrush = MakeBrush(Color.FromRgb(0x7B, 0xD8, 0x8F));
        private static readonly Brush ErrorBrush = MakeBrush(Color.FromRgb(0xE0, 0x5A, 0x5A));
        private static readonly Brush MeasurementBrush = MakeBrush(Color.FromRgb(0xB4, 0x8C, 0xFF));
        private static readonly Brush AnnotationBrush = MakeBrush(Color.FromRgb(0x7F, 0x9B, 0xB3));
        private static readonly Brush UserBrush = MakeBrush(Color.FromRgb(0x4D, 0xC3, 0xFF));
        private static readonly Brush DefaultBrush = MakeBrush(Color.FromRgb(0x9A, 0xA0, 0xA6));

        private EventDatabase _database;
        private TimelinePrepared _prepared;
        private double _pixelsPerDip = 1.0;   // R102b: FormattedText needs it (per-monitor DPI)
        private double _fromSeconds = double.NaN;
        private double _toSeconds = double.NaN;
        private double _probeX = -1.0;

        /// <summary>Raised when the user clicks an event (nearest within tolerance).</summary>
        public event Action<CaptureEvent> EventClicked;

        public TimelineStrip()
        {
            Height = 52;
            MinHeight = 40;
            ClipToBounds = true;
            SnapsToDevicePixels = true;
        }

        /// <summary>The database to render (null clears the strip).</summary>
        public void SetEvents(EventDatabase database)
        {
            _database = database;
            Reprepare();
        }

        /// <summary>The visible time window (the chart's X range; re-prepares).</summary>
        public void SetWindow(double fromSeconds, double toSeconds)
        {
            _fromSeconds = fromSeconds;
            _toSeconds = toSeconds;
            Reprepare();
        }

        private void Reprepare()
        {
            _prepared = null;
            _probeX = -1.0;
            if (_database != null && !double.IsNaN(_fromSeconds) && !double.IsNaN(_toSeconds)
                && _toSeconds > _fromSeconds && ActualWidth > 0)
            {
                _prepared = TimelineModel.Prepare(_database, _fromSeconds, _toSeconds,
                    ActualWidth, TimelineModel.DefaultBinPx);
            }
            InvalidateVisual();
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            Reprepare();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double width = ActualWidth;
            double height = ActualHeight;
            if (width <= 0 || height <= 0) return;
            // R102b: refresh the DPI scalar every render (per-monitor DPI
            // moves are picked up; the 6-arg FormattedText ctor is obsolete).
            _pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            dc.DrawRectangle(BackgroundBrush, null, new Rect(0, 0, width, height));
            dc.DrawLine(BorderPen, new Point(0, 0.5), new Point(width, 0.5));

            if (_prepared == null)
            {
                string hint = _database == null
                    ? "no events — capture, then Decode"
                    : "no events in view";
                DrawHint(dc, hint, width, height);
                return;
            }

            // density columns: bottom band, 2 px floor so a lone event is visible
            double densityTop = height - 13;
            double densityHeight = 10;
            double binWidth = width / _prepared.Bins.Count;
            foreach (TimelineBin bin in _prepared.Bins)
            {
                if (bin.Count <= 0) continue;
                double columnHeight = 2.0 + bin.Height * (densityHeight - 2.0);
                double x = (bin.StartSeconds - _prepared.FromSeconds)
                           / (_prepared.ToSeconds - _prepared.FromSeconds) * width;
                dc.DrawRectangle(DensityBrush, null,
                    new Rect(x, densityTop + (densityHeight - columnHeight),
                             Math.Max(1.0, binWidth - 1.0), columnHeight));
            }
            dc.DrawLine(BorderPen, new Point(0, densityTop - 1.5), new Point(width, densityTop - 1.5));

            // span bars (top band) + point ticks (middle band)
            double spanTop = 7.0;
            double spanHeight = 11.0;
            double tickTop = 25.0;
            double tickBottom = height - 17.0;
            Typeface typeface = new Typeface("Consolas");
            foreach (TimelineMark mark in _prepared.Marks)
            {
                Brush brush = BrushForKind(mark.Kind);
                if (mark.IsSpan)
                {
                    dc.DrawRectangle(brush, null,
                        new Rect(mark.X0, spanTop, mark.X1 - mark.X0, spanHeight));
                    if (mark.ShowLabel)
                    {
                        var text = MakeText(TrimToWidth(mark.Label, (mark.X1 - mark.X0) - 6, typeface),
                            typeface, 9.5, HintBrush);
                        if (text.Width <= (mark.X1 - mark.X0) - 4)
                        {
                            dc.DrawText(text, new Point(mark.X0 + 3, spanTop - 1));
                        }
                    }
                }
                else
                {
                    dc.DrawLine(new Pen(brush, 2.0), new Point(mark.X, tickTop), new Point(mark.X, tickBottom));
                }
            }

            // hover probe line
            if (_probeX >= 0)
            {
                dc.DrawLine(new Pen(ProbeBrush, 1.0), new Point(_probeX, 2), new Point(_probeX, height - 2));
            }

            if (_prepared.Marks.Count == 0 && _prepared.Bins.TrueForAll(IsEmptyBin) && _prepared.TotalEvents == 0)
            {
                DrawHint(dc, "no events in view", width, height);
            }
        }

        private static bool IsEmptyBin(TimelineBin bin)
        {
            return bin.Count == 0;
        }

        // R102c: NOT static — it calls the instance MakeText (the R102b
        // refactor missed the caller's staticness; catch #10, 2 x CS0120
        // which took the whole Charting build down with it).
        private string TrimToWidth(string label, double maxWidth, Typeface typeface)
        {
            if (string.IsNullOrEmpty(label)) return "";
            var probe = MakeText(label, typeface, 9.5, HintBrush);
            if (probe.Width <= maxWidth || label.Length <= 4) return label;
            string trimmed = label;
            while (trimmed.Length > 4)
            {
                trimmed = trimmed.Substring(0, trimmed.Length - 1);
                probe = MakeText(trimmed + "…", typeface, 9.5, HintBrush);
                if (probe.Width <= maxWidth) return trimmed + "…";
            }
            return trimmed;
        }

        private void DrawHint(DrawingContext dc, string message, double width, double height)
        {
            var text = MakeText(message, new Typeface("Consolas"), 11.0, HintBrush);
            dc.DrawText(text, new Point((width - text.Width) / 2, (height - text.Height) / 2));
        }

        /// <summary>R102b: the ONLY FormattedText constructor — the 7-arg
        /// PixelsPerDip override (the 6-arg one is obsolete).</summary>
        private FormattedText MakeText(string text, Typeface typeface, double size, Brush brush)
        {
            return new FormattedText(text ?? "", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, typeface, size, brush, _pixelsPerDip);
        }

        private static Brush BrushForKind(string kind)
        {
            switch (kind)
            {
                case "trigger": return TriggerBrush;
                case "decode": return DecodeBrush;
                case "error": return ErrorBrush;
                case "measurement": return MeasurementBrush;
                case "annotation": return AnnotationBrush;
                case "user": return UserBrush;
                default: return DefaultBrush;
            }
        }

        // F-43: a span event matches the probe ANYWHERE inside its
        // [Start, End]; a point event keeps the 12 px start tolerance.
        private bool ProbeMatches(CaptureEvent entry, double x)
        {
            double span = _prepared.ToSeconds - _prepared.FromSeconds;
            if (span <= 0.0) return false;
            double eventX = (entry.TimeSeconds - _prepared.FromSeconds)
                            / span * _prepared.WidthPx;
            if (Math.Abs(eventX - x) <= HoverTolerancePx) return true;
            if (!entry.EndSeconds.HasValue) return false;
            double probeT = _prepared.FromSeconds + x / _prepared.WidthPx * span;
            return probeT >= entry.TimeSeconds && probeT <= entry.EndSeconds.Value;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_prepared == null || _database == null)
            {
                ToolTip = null;
                _probeX = -1.0;
                InvalidateVisual();
                return;
            }
            double x = e.GetPosition(this).X;
            _probeX = x;
            CaptureEvent entry = TimelineModel.HitTest(_database, _prepared, x);
            string tooltip = null;
            if (entry != null)
            {
                if (ProbeMatches(entry, x))
                {
                    tooltip = entry.Kind
                        + (string.IsNullOrEmpty(entry.Source) ? "" : " · " + entry.Source)
                        + " @ " + entry.TimeSeconds.ToString("0.######", CultureInfo.InvariantCulture) + " s"
                        + (entry.EndSeconds.HasValue
                            ? "…" + entry.EndSeconds.Value.ToString("0.######", CultureInfo.InvariantCulture) + " s"
                            : "")
                        + (string.IsNullOrEmpty(entry.Label) ? "" : "\n" + entry.Label);
                }
            }
            ToolTip = tooltip;
            InvalidateVisual();
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            _probeX = -1.0;
            ToolTip = null;
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (_prepared == null || _database == null) return;
            double x = e.GetPosition(this).X;
            CaptureEvent entry = TimelineModel.HitTest(_database, _prepared, x);
            if (entry == null) return;
            if (ProbeMatches(entry, x))
            {
                Action<CaptureEvent> handler = EventClicked;
                if (handler != null) handler(entry);
            }
        }

        private static Brush MakeBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static Pen MakePen(Brush brush)
        {
            var pen = new Pen(brush, 1.0);
            pen.Freeze();
            return pen;
        }
    }
}
