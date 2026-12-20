// =====================================================================
// ENF OcsFFT — App / Controls / PowerLabScopePopupView.cs
// ---------------------------------------------------------------------------
// Round-29 (the owner's popup brief): the PowerLab scope POPUP chart —
// a no-settings mirror of the three probe channels floating over the
// schematic sheet. The PowerLab feed appends the SAME chunk the bench
// ring takes (one writer, two readers); this element owns three rolling
// circular buffers and draws them: dark scope screen, grid, shared
// 1-2-5 autoscale, 50 ms window, CH1/CH2/CH3 palette traces. No knobs,
// no axes editing, no coupling — exactly what he asked for: "just a
// mirror of the data on the main scope screen."
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Enf.OcsFFT.App.Controls
{
    /// <summary>The rolling three-channel mirror the floating popup
    /// draws. Appends ride the feed's UI thread; rendering rides the
    /// dispatcher — no locks, no allocation on the append path beyond
    /// the first capacity sizing.</summary>
    public sealed class PowerLabScopePopupView : FrameworkElement
    {
        private const int ChannelCount = 3;

        /// <summary>The visible window: the last 50 ms of the stream.
        /// At 20 kS/s that is 1000 points — a readable trace; at
        /// 1 MS/s the draw stride keeps it under ~2 points per pixel.</summary>
        private const double WindowSeconds = 0.05;

        /// <summary>Buffer = 60 ms of scrollback (window + one feed
        /// tick of slack), clamped so a 1 MS/s session stays at
        /// ~512 KB per channel instead of unbounded.</summary>
        private const int MinCapacity = 4096;
        private const int MaxCapacity = 65536;

        private readonly double[][] _buf = new double[ChannelCount][];
        private readonly int[] _write = new int[ChannelCount];
        private readonly int[] _count = new int[ChannelCount];
        private int _capacity;
        private double _rateHz = 20000.0;

        // Scope palette: CH1 gold, CH2 cyan, CH3 magenta — the colors
        // every operator reads as channels 1/2/3 without a legend.
        private static readonly Pen[] TracePens;
        private static readonly Pen GridPen;
        private static readonly Pen ZeroPen;
        private static readonly Brush EmptyBrush;
        private static readonly Typeface UiTypeface = new Typeface("Segoe UI");
        private static readonly Typeface MonoTypeface = new Typeface("Consolas");

        static PowerLabScopePopupView()
        {
            TracePens = new Pen[ChannelCount];
            Color[] colors =
            {
                Color.FromRgb(0xFF, 0xC9, 0x4A),
                Color.FromRgb(0x4A, 0xD9, 0xFF),
                Color.FromRgb(0xFF, 0x5A, 0xD9),
            };
            for (int i = 0; i < ChannelCount; i++)
            {
                var b = new SolidColorBrush(colors[i]);
                b.Freeze();
                var p = new Pen(b, 1.4)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                };
                p.Freeze();
                TracePens[i] = p;
            }
            var grid = new SolidColorBrush(Color.FromRgb(0x27, 0x30, 0x41));
            grid.Freeze();
            GridPen = new Pen(grid, 1.0);
            GridPen.Freeze();
            var zero = new SolidColorBrush(Color.FromRgb(0x3D, 0x4A, 0x5F));
            zero.Freeze();
            ZeroPen = new Pen(zero, 1.0);
            ZeroPen.Freeze();
            var empty = new SolidColorBrush(Color.FromRgb(0x6A, 0x76, 0x88));
            empty.Freeze();
            EmptyBrush = empty;
        }

        /// <summary>One feed chunk of one channel, appended on the
        /// feed's UI thread. A session-rate change re-sizes the
        /// buffers (history from the old grid is dropped — the rate
        /// change already broke continuity, and the popup must not
        /// pretend otherwise).</summary>
        public void Append(int channel, double[] chunk, double rateHz)
        {
            if (channel < 0 || channel >= ChannelCount
                || chunk == null || chunk.Length == 0) return;
            if (rateHz <= 0) rateHz = _rateHz > 0 ? _rateHz : 20000.0;
            int cap = (int)(rateHz * (WindowSeconds + 0.01));
            if (cap < MinCapacity) cap = MinCapacity;
            if (cap > MaxCapacity) cap = MaxCapacity;
            if (_buf[channel] == null || cap != _capacity)
                EnsureCapacity(cap);
            _rateHz = rateHz;
            double[] buf = _buf[channel];
            int w = _write[channel];
            int n = _count[channel];
            for (int i = 0; i < chunk.Length; i++)
            {
                buf[w] = chunk[i];
                w = w + 1 >= _capacity ? 0 : w + 1;
                if (n < _capacity) n++;
            }
            _write[channel] = w;
            _count[channel] = n;
            InvalidateVisual();
        }

        private void EnsureCapacity(int cap)
        {
            for (int i = 0; i < ChannelCount; i++)
            {
                _buf[i] = new double[cap];
                _write[i] = 0;
                _count[i] = 0;
            }
            _capacity = cap;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 24 || h < 24) return;

            // The screen itself: a dedicated dark scope face — no
            // theme resources, so the mirror reads as an instrument
            // in any theme.
            dc.DrawRectangle(
                new SolidColorBrush(Color.FromRgb(0x10, 0x14, 0x18)),
                null, new Rect(0, 0, w, h));

            const double padL = 6, padR = 6, padT = 19, padB = 6;
            var plot = new Rect(padL, padT,
                Math.Max(8, w - padL - padR),
                Math.Max(8, h - padT - padB));

            // 10 x 8 graticule.
            for (int i = 1; i < 10; i++)
            {
                double x = plot.X + plot.Width * i / 10.0;
                dc.DrawLine(GridPen, new Point(x, plot.Y),
                    new Point(x, plot.Bottom));
            }
            for (int j = 1; j < 8; j++)
            {
                double y = plot.Y + plot.Height * j / 8.0;
                dc.DrawLine(GridPen, new Point(plot.X, y),
                    new Point(plot.Right, y));
            }

            double midY = plot.Y + plot.Height * 0.5;
            dc.DrawLine(ZeroPen, new Point(plot.X, midY),
                new Point(plot.Right, midY));

            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            int winN = (int)Math.Round(_rateHz * WindowSeconds);
            if (winN < 2) winN = 2;

            // Shared autoscale: the peak of ALL channels maps to three
            // divisions (a mirror cannot have per-channel V/div — it
            // has no settings by design).
            double peak = 0;
            int maxCount = 0;
            for (int ch = 0; ch < ChannelCount; ch++)
            {
                int n = Math.Min(winN, _count[ch]);
                if (n > maxCount) maxCount = n;
                if (n < 2 || _buf[ch] == null) continue;
                int cap = _capacity;
                int start = ((_write[ch] - n) % cap + cap) % cap;
                int stride = n > 4096 ? n / 4096 : 1;
                for (int i = 0; i < n; i += stride)
                {
                    double a = Math.Abs(_buf[ch][(start + i) % cap]);
                    if (a > peak) peak = a;
                }
            }
            double vdiv = NiceStep(peak / 3.0);
            double vRange = vdiv * 3.0;

            if (maxCount < 2)
            {
                var none = new FormattedText(
                    "NO DATA — run the simulation",
                    CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    UiTypeface, 11, EmptyBrush, dpi);
                dc.DrawText(none, new Point(
                    (w - none.Width) * 0.5, (h - none.Height) * 0.5));
                DrawLegend(dc, vdiv, w, dpi, true);
                return;
            }

            // Traces — stride-capped so a 1 MS/s session draws the
            // same smooth line as a 20 kS/s one.
            int maxPts = (int)(plot.Width * 2);
            if (maxPts < 16) maxPts = 16;
            for (int ch = 0; ch < ChannelCount; ch++)
            {
                int n = Math.Min(winN, _count[ch]);
                if (n < 2 || _buf[ch] == null) continue;
                int cap = _capacity;
                int start = ((_write[ch] - n) % cap + cap) % cap;
                int stride = n > maxPts
                    ? (n + maxPts - 1) / maxPts : 1;
                var geo = new StreamGeometry();
                using (StreamGeometryContext ctx = geo.Open())
                {
                    bool first = true;
                    int lastDrawn = -1;
                    for (int i = 0; i < n; i += stride)
                    {
                        double v = _buf[ch][(start + i) % cap];
                        double x = plot.X
                            + plot.Width * i / (n - 1);
                        double y = midY
                            - (v / vRange) * (plot.Height * 0.5);
                        var pt = new Point(x, y);
                        if (first)
                        {
                            ctx.BeginFigure(pt, false, false);
                            first = false;
                        }
                        else ctx.LineTo(pt, true, false);
                        lastDrawn = i;
                    }
                    if (!first && lastDrawn != n - 1)
                    {
                        double v = _buf[ch][(start + n - 1) % cap];
                        ctx.LineTo(new Point(
                            plot.Right,
                            midY - (v / vRange) * (plot.Height * 0.5)),
                            true, false);
                    }
                }
                geo.Freeze();
                dc.DrawGeometry(null, TracePens[ch], geo);
            }

            DrawLegend(dc, vdiv, w, dpi, false);
        }

        private void DrawLegend(DrawingContext dc, double vdiv,
            double w, double dpi, bool empty)
        {
            double lx = 7;
            for (int ch = 0; ch < ChannelCount; ch++)
            {
                dc.DrawRectangle(TracePens[ch].Brush, null,
                    new Rect(lx, 5, 9, 9));
                var t = new FormattedText(
                    "CH" + (ch + 1).ToString(CultureInfo.InvariantCulture),
                    CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    UiTypeface, 9.5, TracePens[ch].Brush, dpi);
                dc.DrawText(t, new Point(lx + 12, 3));
                lx += 12 + t.Width + 12;
            }
            var scale = new FormattedText(
                empty ? "" : FormatVdiv(vdiv),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                MonoTypeface, 9.5, EmptyBrush, dpi);
            var win = new FormattedText(
                "50 ms",
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                MonoTypeface, 9.5, EmptyBrush, dpi);
            dc.DrawText(win, new Point(w - win.Width - 7, 3));
            dc.DrawText(scale, new Point(
                w - win.Width - scale.Width - 17, 3));
        }

        /// <summary>The 1-2-5 decade ladder — a division value an
        /// operator would actually dial on a real scope.</summary>
        private static double NiceStep(double raw)
        {
            if (!(raw > 0)) return 1.0;
            double mag = Math.Pow(10.0, Math.Floor(Math.Log10(raw)));
            double norm = raw / mag;
            double nice = norm <= 1.0 ? 1.0
                : norm <= 2.0 ? 2.0
                : norm <= 5.0 ? 5.0 : 10.0;
            return nice * mag;
        }

        private static string FormatVdiv(double v)
        {
            CultureInfo ic = CultureInfo.InvariantCulture;
            if (v >= 1.0) return v.ToString("0.###", ic) + " V/div";
            if (v >= 0.001)
                return (v * 1000.0).ToString("0.###", ic) + " mV/div";
            return (v * 1e6).ToString("0.###", ic) + " µV/div";
        }
    }
}
