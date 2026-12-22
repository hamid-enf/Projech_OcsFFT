// =====================================================================
// ENF OcsFFT — App / Controls / PowerLabScopePopupView.cs
// ---------------------------------------------------------------------------
// Round-29 (the owner's popup brief): the PowerLab scope POPUP chart —
// a no-settings mirror of the three probe channels floating over the
// schematic sheet. The PowerLab feed appends the SAME chunk the bench
// ring takes (one writer, two readers); this element owns three rolling
// circular buffers and draws them: dark scope screen, grid, shared
// 1-2-5 autoscale, CH1/CH2/CH3 palette traces. No knobs, no axes
// editing — exactly what he asked for: "just a mirror of the data on
// the main scope screen." Round-34 (Task-C): the mirror inherits the
// main scope's per-channel coupling (_chanCfg[ch].Coupling via the
// shared latch — the SAME software HPF, AcCornerHz), the window is
// SMART auto (~4 periods on the 1-2-5 ladder, 1..50 ms — no slider,
// no selector), and renders are throttled to ~60 Hz.
// =====================================================================

using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Enf.OcsFFT.Core.Signals;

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

        // Round-34 (Task-C): the SMART auto window — ~4 periods of the
        // dominant waveform snapped up the 1-2-5 ladder inside
        // [1 ms, WindowSeconds]; DC/low-crossing data keeps the
        // default. No slider, no selector: the popup has no knobs.
        private const double MinWindowSeconds = 0.001;
        private static readonly double[] WindowLadder =
            { 0.001, 0.002, 0.005, 0.01, 0.02, 0.05 };
        private double _windowSeconds = 0.05;
        private double _pendingWindowSeconds = -1.0;
        private int _pendingWindowHits;
        private long _lastWindowSwitchTicks;

        // Round-34: ~60 Hz render throttle — appends arrive at feed
        // pace (3 channels × tick rate); buffering always happens,
        // InvalidateVisual is coalesced to one per ~16.7 ms with a
        // single trailing render so the last data always shows.
        private long _lastInvalidateTicks;
        private bool _invalidateQueued;

        // Round-34: the inherited front end per channel (AC/DC/GND
        // straight from the main scope's _chanCfg through the latch).
        private readonly ScopeChannel[] _frontEnds =
            new ScopeChannel[ChannelCount];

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
        public void Append(int channel, double[] chunk, double rateHz,
            ChannelCoupling coupling)
        {
            if (channel < 0 || channel >= ChannelCount
                || chunk == null || chunk.Length == 0) return;
            if (rateHz <= 0) rateHz = _rateHz > 0 ? _rateHz : 20000.0;
            // Round-34 (Task-C): inherit the main scope's front end —
            // the popup mirrors THAT screen, so the coupling arrives
            // from _chanCfg[ch].Coupling (shared latch, AC default)
            // and the SAME software HPF conditions the trace here.
            // The chunk is this tick's fresh array (both earlier
            // readers — hub CopyInStamped, the bench ring — already
            // copied it), so conditioning in place is safe.
            ScopeChannel front = _frontEnds[channel];
            if (front == null)
            {
                front = new ScopeChannel();
                _frontEnds[channel] = front;
            }
            front.SetSampleRate(rateHz);
            front.Configure(1.0, coupling, false, false);
            front.Process(chunk);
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
            RequestRender();
        }

        /// <summary>Round-34: ~60 Hz render throttle. Buffering
        /// always happens; InvalidateVisual fires at most once per
        /// ~16.7 ms, and a burst that hits the gate queues ONE
        /// trailing render (Background priority — after the current
        /// frame) so the last appended data is never left undrawn.</summary>
        private void RequestRender()
        {
            long now = Stopwatch.GetTimestamp();
            long interval = Stopwatch.Frequency / 60;
            if (interval < 1) interval = 1;
            if (now - _lastInvalidateTicks >= interval)
            {
                _lastInvalidateTicks = now;
                InvalidateVisual();
            }
            else if (!_invalidateQueued)
            {
                _invalidateQueued = true;
                Dispatcher.BeginInvoke(DispatcherPriority.Background,
                    new Action(() =>
                    {
                        _invalidateQueued = false;
                        _lastInvalidateTicks = Stopwatch.GetTimestamp();
                        InvalidateVisual();
                    }));
            }
        }

        /// <summary>Round-34: the SMART auto window — count zero
        /// crossings of the first channel that has them (16 k samples
        /// max, no stride — stride would alias the period), take
        /// ~4 periods, snap UP the 1-2-5 ladder to [1 ms, 50 ms].
        /// Two consecutive agrees plus a 500 ms dwell keep a noisy
        /// edge from flickering the legend. No crossings (DC or
        /// sub-window period) keeps the current window.</summary>
        private void UpdateAutoWindow()
        {
            if (_rateHz <= 0) return;
            double target = -1.0;
            for (int ch = 0; ch < ChannelCount && target < 0; ch++)
            {
                int n = _count[ch];
                if (n < 8 || _buf[ch] == null) continue;
                if (n > 16384) n = 16384;
                int cap = _capacity;
                int start = ((_write[ch] - n) % cap + cap) % cap;
                int crossings = 0;
                double prev = _buf[ch][start];
                if (double.IsNaN(prev)) prev = 0.0;
                for (int i = 1; i < n; i++)
                {
                    double v = _buf[ch][(start + i) % cap];
                    if (double.IsNaN(v)) continue;
                    if ((prev <= 0.0 && v > 0.0)
                        || (prev >= 0.0 && v < 0.0)) crossings++;
                    prev = v;
                }
                if (crossings < 2) continue;
                double span = n / _rateHz;
                double period = 2.0 * span / crossings;
                if (!(period > 0.0) || double.IsInfinity(period)) continue;
                target = 4.0 * period;
            }
            if (target < 0.0) target = _windowSeconds;   // no evidence: keep
            if (target < MinWindowSeconds) target = MinWindowSeconds;
            if (target > WindowSeconds) target = WindowSeconds;
            double snapped = LadderCeil(target);
            if (Math.Abs(snapped - _windowSeconds) < 1e-12)
            {
                _pendingWindowSeconds = -1.0;
                _pendingWindowHits = 0;
                return;
            }
            if (_pendingWindowSeconds != snapped)
            {
                _pendingWindowSeconds = snapped;
                _pendingWindowHits = 1;
                return;
            }
            _pendingWindowHits++;
            if (_pendingWindowHits < 2) return;
            long now = Stopwatch.GetTimestamp();
            if (_lastWindowSwitchTicks != 0
                && now - _lastWindowSwitchTicks
                    < Stopwatch.Frequency / 2) return;
            _lastWindowSwitchTicks = now;
            _pendingWindowSeconds = -1.0;
            _pendingWindowHits = 0;
            _windowSeconds = snapped;
        }

        private static double LadderCeil(double v)
        {
            for (int i = 0; i < WindowLadder.Length; i++)
                if (WindowLadder[i] >= v) return WindowLadder[i];
            return WindowSeconds;
        }

        private static string FormatWindow(double seconds)
        {
            double ms = seconds * 1000.0;
            if (ms >= 1.0)
                return ms.ToString("0.###", CultureInfo.InvariantCulture)
                    + " ms";
            return (seconds * 1e6).ToString("0.###",
                CultureInfo.InvariantCulture) + " µs";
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
            UpdateAutoWindow();   // round-34: smart auto window
            int winN = (int)Math.Round(_rateHz * _windowSeconds);
            if (winN < 2) winN = 2;

            // Shared autoscale: the peak of ALL channels maps to three
            // divisions (a mirror cannot have per-channel V/div — it
            // has no settings by design).
            // Round-43 (the owner's sampling-quality report): the
            // OLD stride polyline took every Nth sample — at a
            // 1 MS/s session over a 100 ms window that is ~20 kS/s
            // EFFECTIVE (his estimate exactly: n/maxPts), and a
            // strided square meets each cycle at a random phase:
            // uneven peaks and triangular edges, worse at 10/100
            // MS/s where the stride changes. The main chart already
            // draws per-column EXTREMA — the popup now does too:
            // one bucket pass per channel gives every column's true
            // min AND max, so any session rate renders the same
            // shape and no narrow spike is ever skipped.
            int maxPts = (int)(plot.Width * 2);
            if (maxPts < 16) maxPts = 16;
            EnsureBuckets(maxPts);
            double peak = 0;
            int maxCount = 0;
            for (int ch = 0; ch < ChannelCount; ch++)
            {
                int n = Math.Min(winN, _count[ch]);
                if (n > maxCount) maxCount = n;
                if (n < 2 || _buf[ch] == null) continue;
                int cap = _capacity;
                int start = ((_write[ch] - n) % cap + cap) % cap;
                int cols = Math.Min(maxPts, n);
                double[] bmin = _bMin[ch];
                double[] bmax = _bMax[ch];
                for (int c = 0; c < cols; c++)
                {
                    bmin[c] = double.PositiveInfinity;
                    bmax[c] = double.NegativeInfinity;
                }
                double inv = cols / (double)n;
                for (int i = 0; i < n; i++)
                {
                    int c = (int)(i * inv);
                    if (c >= cols) c = cols - 1;
                    double v = _buf[ch][(start + i) % cap];
                    if (v < bmin[c]) bmin[c] = v;
                    if (v > bmax[c]) bmax[c] = v;
                }
                for (int c = 0; c < cols; c++)
                {
                    if (double.IsPositiveInfinity(bmin[c])) continue;
                    double a = Math.Abs(bmin[c]);
                    double b = Math.Abs(bmax[c]);
                    if (b > a) a = b;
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

            for (int ch = 0; ch < ChannelCount; ch++)
            {
                int n = Math.Min(winN, _count[ch]);
                if (n < 2 || _buf[ch] == null) continue;
                int cols = Math.Min(maxPts, n);
                double[] bmin = _bMin[ch];
                double[] bmax = _bMax[ch];
                var geo = new StreamGeometry();
                using (StreamGeometryContext ctx = geo.Open())
                {
                    bool first = true;
                    double dx = plot.Width / Math.Max(1, cols - 1);
                    for (int c = 0; c < cols; c++)
                    {
                        if (double.IsPositiveInfinity(bmin[c]))
                            continue;
                        double x = plot.X + c * dx;
                        double y1 = midY
                            - (bmin[c] / vRange) * (plot.Height * 0.5);
                        double y2 = midY
                            - (bmax[c] / vRange) * (plot.Height * 0.5);
                        if (first)
                        {
                            ctx.BeginFigure(new Point(x, y1),
                                false, false);
                            first = false;
                        }
                        else ctx.LineTo(new Point(x, y1), true, false);
                        ctx.LineTo(new Point(x, y2), true, false);
                    }
                }
                geo.Freeze();
                dc.DrawGeometry(null, TracePens[ch], geo);
            }

            DrawLegend(dc, vdiv, w, dpi, false);
        }

        // Round-43: per-column min/max scratch (one bucket pass
        // feeds both autoscale and the envelope draw).
        private double[][] _bMin;
        private double[][] _bMax;

        private void EnsureBuckets(int maxPts)
        {
            if (_bMin != null && _bMin.Length >= ChannelCount
                && _bMin[0].Length >= maxPts) return;
            _bMin = new double[ChannelCount][];
            _bMax = new double[ChannelCount][];
            for (int ch = 0; ch < ChannelCount; ch++)
            {
                _bMin[ch] = new double[maxPts];
                _bMax[ch] = new double[maxPts];
            }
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
                FormatWindow(_windowSeconds),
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
