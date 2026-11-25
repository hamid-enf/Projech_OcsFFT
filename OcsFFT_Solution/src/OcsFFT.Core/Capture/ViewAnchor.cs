// =====================================================================
// ENF OcsFFT — Core / Capture / ViewAnchor.cs
// ---------------------------------------------------------------------------
// R655 — F7: «لنگر صفحه و clock واحد برای rolling، zoom و data تازه».
//
// The 800 ms post-drag hold the row credits already exists
// (OscilloscopeWindow.CursorDragHoldMs). What did not exist is the two
// things the row actually asks for, and both of them are defects you
// can put a number on.
//
// DEFECT 1 — THERE IS NO PAGE ANCHOR, THERE IS A LAG
// ---------------------------------------------------
// R282f made a rolling run's zoom/pan FOLLOW the live edge instead of
// freezing, which was right: freezing a running instrument is how you
// miss the event you are running to catch. But it stored the view as
// `_liveViewOffsetSeconds` — "how far the right edge lags the newest
// sample" — and a constant lag is not an anchor. Park on a glitch and
// every fresh sample carries the whole page left underneath it: the
// feature exits the screen after exactly ONE WINDOW WIDTH of
// acquisition. At 2 ms/div that is 20 ms — one and a quarter frames at
// 60 Hz. You cannot read what you panned to.
//
// DEFECT 2 — ZOOM TELEPORTS
// -------------------------
// Worse, and shipped: in the same handler,
//
//     if (Math.Abs(width - prevWidth) > 1e-9)
//         _liveViewOffsetSeconds = 0;   // a zoom keeps the right edge on live
//
// so the ONE gesture a user makes after parking on a feature — zoom in
// to see it better — throws the offset away and jumps back to live.
// The zoom has no anchor point at all: it cannot keep the thing under
// the pointer under the pointer, because the view it is editing does
// not know where it is, only how far behind it is.
//
// DEFECT 3 — THE ANCHOR MUST BE A SAMPLE, NOT A SECOND
// -----------------------------------------------------
// R654/F4 minted RateEpochLog because `samples / currentRate` is only
// true inside one rate regime. A page anchor stored in SECONDS has the
// same disease: anchor at 1.000 s of a 48 kS/s run, change to
// 480 kS/s, and the second that used to mean sample 48 000 now means
// sample 480 000 — the page lands ten times too far in. An anchor
// stored as an absolute SAMPLE survives the change, and its time is
// recovered with RateEpochLog.SecondsBetween, which integrates regime
// by regime. So the anchor here is a sample index and the window is
// derived; never the other way round.
//
// DEFECT 4 — THREE CLOCKS DECIDE ONE SCREEN («clock واحد»)
// ---------------------------------------------------------
// OscilloscopeWindow.xaml.cs reads Environment.TickCount at 19 sites,
// Stopwatch.GetTimestamp at 25, DateTime.UtcNow at 8 and DateTime.Now
// at 4. Three of those are clocks, not timestamps, and each has a
// different failure:
//
//   * Environment.TickCount is a 32-bit millisecond counter with a
//     ~15.6 ms default quantum on Windows. An `int` delta survives its
//     24.9-day wrap by construction (unchecked two's complement), and
//     the scope has such sites. But THREE sites widen it to `long`
//     first — _gcBaseTickMs, _runStartTickMs and the lazy scan's
//     lastReport[0] — and a widened delta does NOT survive: across the
//     wrap it reads about -4.295e9 ms, so `elapsed >= 1000` and
//     `now - lastReport[0] < 200` latch the wrong way. The per-second
//     flow census stops forever mid-run (its re-base lives INSIDE the
//     gate it just disabled) and the lazy trigger scan's progress
//     freezes for the rest of the file. Silently, both.
//   * DateTime.UtcNow is not a clock. Two throttles subtract it — the
//     0.25 s mask-marker refresh and the 5 s render-fault log — so an
//     NTP correction or a hand-set clock steps them. A backward step
//     suppresses CRASH DIAGNOSTICS for the size of the step.
//   * Stopwatch.GetTimestamp is the one that is right. It is
//     monotonic, sub-microsecond, and already carries the rolling
//     view's sub-tick advance.
//
// MonoClock below is that third one, named, so the other two stop
// being a choice. It is deliberately tiny: the value of a single clock
// is not in its code, it is in there being one.
//
// WHAT THIS FILE IS NOT
// ---------------------
// It is not a renderer and it owns no state of the window's. It is the
// arithmetic — pure, allocation-free, and therefore testable without a
// UI thread — that the window calls to answer "where is the page?".
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>THE clock. One monotonic, high-resolution source for
    /// every interval the UI measures, so a hold, a throttle and a
    /// frame budget can be compared with each other.
    ///
    /// <para>Wall clocks (DateTime.UtcNow/Now) are timestamps, not
    /// clocks: they step. Environment.TickCount is a clock but a
    /// 32-bit one with a ~15.6 ms quantum, and widening its value to
    /// long before subtracting destroys the wrap safety that makes it
    /// usable at all. Neither belongs in an interval.</para></summary>
    public static class MonoClock
    {
        /// <summary>Milliseconds per Stopwatch tick.</summary>
        public static readonly double TickMs =
            1000.0 / System.Diagnostics.Stopwatch.Frequency;

        /// <summary>True when the platform gave us a real
        /// high-resolution counter rather than the 15.6 ms fallback.
        /// Shown, not assumed: a reading of 15.6 ms resolution is a
        /// fact about the machine and the user is entitled to it.</summary>
        public static bool HighResolution
        {
            get { return System.Diagnostics.Stopwatch.IsHighResolution; }
        }

        /// <summary>The raw monotonic tick. Compare only with other
        /// values from this property.</summary>
        public static long Ticks
        {
            get { return System.Diagnostics.Stopwatch.GetTimestamp(); }
        }

        /// <summary>Milliseconds between two ticks of this clock.</summary>
        public static double MsBetween(long from, long to)
        {
            return (to - from) * TickMs;
        }

        /// <summary>Milliseconds since a tick of this clock.</summary>
        public static double MsSince(long from)
        {
            return (System.Diagnostics.Stopwatch.GetTimestamp() - from) * TickMs;
        }

        /// <summary>True when at least <paramref name="ms"/> have passed
        /// since <paramref name="from"/>. The throttle idiom, written
        /// once so no caller re-derives it with the wrong clock.
        ///
        /// <para>A zero or negative <paramref name="from"/> means "never
        /// done", which is always due.</para></summary>
        public static bool DueSince(long from, double ms)
        {
            if (from <= 0) return true;
            return MsSince(from) >= ms;
        }

    }

    /// <summary>WHERE THE PAGE IS. Either riding the live edge, or
    /// pinned to one absolute sample of the record at one fraction
    /// across the screen.
    ///
    /// <para>The sample is the anchor and the seconds are derived,
    /// never the reverse: seconds are only meaningful inside one rate
    /// regime (R654/F4), and the whole point of an anchor is to survive
    /// the things that move the record underneath it.</para></summary>
    public struct ViewAnchor
    {
        /// <summary>True while the page rides the newest sample. False
        /// means it is pinned and fresh data must not move it.</summary>
        public bool Following;

        /// <summary>The absolute sample the page is pinned to. Ignored
        /// while Following.</summary>
        public long AnchorSample;

        /// <summary>Where the anchored sample sits across the screen:
        /// 0 = at the left edge, 1 = at the right edge. A zoom keeps
        /// the anchor at ITS OWN fraction, which is what "the thing
        /// under the pointer stays under the pointer" means.</summary>
        public double AnchorFraction;

        /// <summary>The page's width in seconds. NaN hands the width
        /// back to the s/div knob, exactly as _liveViewWidthSeconds
        /// already does.</summary>
        public double WidthSeconds;

        /// <summary>The page riding the live edge at a given width.</summary>
        public static ViewAnchor Live(double widthSeconds)
        {
            ViewAnchor a = new ViewAnchor();
            a.Following = true;
            a.AnchorSample = -1;
            a.AnchorFraction = 1.0;
            a.WidthSeconds = widthSeconds;
            return a;
        }
    }

    /// <summary>The page resolved against a record: what the renderer
    /// draws, plus what it had to admit while doing so.</summary>
    public struct ViewWindow
    {
        /// <summary>Left/right edge in seconds from the first sample of
        /// the session, integrated across rate regimes.</summary>
        public double LeftSeconds;
        public double RightSeconds;

        /// <summary>The first and last sample the page covers, clamped
        /// into what the record still holds.</summary>
        public long FirstSample;
        public long LastSample;

        /// <summary>True when the page is riding the live edge.</summary>
        public bool Following;

        /// <summary>True when the retention ring ate the ground under
        /// the anchor and the page had to move. Never silent.</summary>
        public bool Clamped;

        /// <summary>How many seconds of the anchored page the ring took,
        /// 0 when it took none.</summary>
        public double LostSeconds;

        /// <summary>How much of the page lies PAST the newest sample.
        /// Blank, and honestly so — R282at-B4 settled that the strip
        /// ahead of the newest sample is the truth and not a shift.
        /// Naming it here is what keeps the page's arithmetic exact:
        /// clamping the right edge instead would move the zoom pivot,
        /// which is the one thing a zoom must never do.</summary>
        public double BlankAheadSeconds;

        /// <summary>True when the page spans a rate change, so no single
        /// time base describes it — the seam a renderer should draw and
        /// a measurement should stop at (R654/F4).</summary>
        public bool SpansRateChange;

        /// <summary>The sentence the badge shows. Empty when the page is
        /// simply live and nothing had to be admitted.</summary>
        public string Note;
    }

    /// <summary>The page's arithmetic: pan, zoom, fresh data, and the
    /// return to live. Pure, allocation-free apart from the note, and
    /// every operation is a total function — there is no state to get
    /// into an invalid combination.</summary>
    public static class ViewAnchorMath
    {
        /// <summary>The smallest page we will resolve. Below this the
        /// seconds-per-pixel arithmetic is noise.</summary>
        public const double MinWidthSeconds = 1e-9;

        /// <summary>Resolve the page against the record.
        ///
        /// <para><paramref name="oldest"/>/<paramref name="newest"/> are
        /// the absolute sample indices the retention still holds.
        /// <paramref name="log"/> converts samples to seconds regime by
        /// regime; pass null and the single <paramref name="fallbackRate"/>
        /// is used (a run that never changed rate).</para></summary>
        public static ViewWindow Resolve(ViewAnchor anchor, RateEpochLog log,
            long oldest, long newest, double fallbackRate, double knobWidthSeconds)
        {
            ViewWindow w = new ViewWindow();
            double width = anchor.WidthSeconds;
            if (double.IsNaN(width) || double.IsInfinity(width) || width <= 0)
            {
                width = knobWidthSeconds;
            }
            if (double.IsNaN(width) || double.IsInfinity(width) || width <= MinWidthSeconds)
            {
                width = MinWidthSeconds;
            }
            if (newest < oldest) newest = oldest;

            double spanAll = Seconds(log, oldest, newest, fallbackRate);
            // Initialised at the declaration even though both arms below
            // assign it: R177b's guard reads a bare `if` as a path C#
            // cannot prove, and an uninitialised local that only happens
            // to be covered is one edit away from CS0165.
            double right = spanAll;
            if (anchor.Following)
            {
                right = spanAll;
                w.Following = true;
            }
            else
            {
                long at = anchor.AnchorSample;
                if (at < oldest) at = oldest;
                if (at > newest) at = newest;
                double atSeconds = Seconds(log, oldest, at, fallbackRate);
                double frac = anchor.AnchorFraction;
                if (double.IsNaN(frac)) frac = 1.0;
                if (frac < 0) frac = 0;
                if (frac > 1) frac = 1;
                right = atSeconds + (1.0 - frac) * width;
            }

            double left = right - width;
            // The ring is the only thing allowed to move an anchored
            // page, and only because the ground under it is gone.
            if (left < 0)
            {
                w.LostSeconds = -left;
                w.Clamped = !anchor.Following && w.LostSeconds > 0;
                left = 0;
                right = width;
            }
            // The right edge is NOT clamped to the newest sample. The
            // anchor is clamped into the record (so a page always
            // intersects real data), and whatever the page reaches
            // past the newest sample is blank and is named. Clamping
            // here instead would silently move the zoom pivot, which
            // is the exact defect this type exists to end.
            w.BlankAheadSeconds = right > spanAll ? right - spanAll : 0.0;

            w.LeftSeconds = left;
            w.RightSeconds = right;
            w.FirstSample = SampleAt(log, oldest, newest, left, fallbackRate);
            w.LastSample = SampleAt(log, oldest, newest,
                right > spanAll ? spanAll : right, fallbackRate);
            w.SpansRateChange = log != null && log.SpansBoundary(w.FirstSample, w.LastSample);
            w.Note = BuildNote(anchor, w);
            return w;
        }

        /// <summary>Pan by a screen fraction of the page. A pan always
        /// DETACHES: moving the page away from the live edge and then
        /// pretending it still rides the edge is the lag model's whole
        /// mistake.</summary>
        public static ViewAnchor Pan(ViewAnchor anchor, RateEpochLog log,
            long oldest, long newest, double fallbackRate, double knobWidthSeconds,
            double fractionOfPage)
        {
            ViewWindow w = Resolve(anchor, log, oldest, newest, fallbackRate, knobWidthSeconds);
            double width = w.RightSeconds - w.LeftSeconds;
            double target = w.LeftSeconds + fractionOfPage * width;
            ViewAnchor next = anchor;
            next.Following = false;
            next.WidthSeconds = width;
            next.AnchorFraction = 0.0;
            next.AnchorSample = SampleAt(log, oldest, newest, target, fallbackRate);
            // Panning back to (or past) the live edge is a request to
            // follow again — the user said "catch up", and refusing to
            // hear it is how a view gets stuck one pixel behind forever.
            if (target + width >= SpanAll(log, oldest, newest, fallbackRate))
            {
                next.Following = true;
                next.AnchorFraction = 1.0;
                next.AnchorSample = -1;
            }
            return next;
        }

        /// <summary>Zoom about a point on the page.
        ///
        /// <para>THE LAW: the absolute time under
        /// <paramref name="pointerFraction"/> is the same before and
        /// after. That is the whole fix for defect 2 — the shipped code
        /// answered a zoom by throwing the position away.</para>
        ///
        /// <para>A zoom about the right edge of a following page keeps
        /// following (nothing moved out from under the live edge). A
        /// zoom anywhere else detaches and SAYS so, because the user
        /// just told us which point matters and it is not the newest
        /// sample.</para></summary>
        public static ViewAnchor Zoom(ViewAnchor anchor, RateEpochLog log,
            long oldest, long newest, double fallbackRate, double knobWidthSeconds,
            double factor, double pointerFraction, double minWidth, double maxWidth)
        {
            if (double.IsNaN(factor) || double.IsInfinity(factor) || factor <= 0) factor = 1.0;
            if (double.IsNaN(pointerFraction)) pointerFraction = 1.0;
            if (pointerFraction < 0) pointerFraction = 0;
            if (pointerFraction > 1) pointerFraction = 1;

            ViewWindow w = Resolve(anchor, log, oldest, newest, fallbackRate, knobWidthSeconds);
            double width = w.RightSeconds - w.LeftSeconds;
            double pivot = w.LeftSeconds + pointerFraction * width;
            double next = width * factor;
            if (!double.IsNaN(minWidth) && minWidth > 0 && next < minWidth) next = minWidth;
            if (!double.IsNaN(maxWidth) && maxWidth > 0 && next > maxWidth) next = maxWidth;
            if (next < MinWidthSeconds) next = MinWidthSeconds;

            ViewAnchor a = anchor;
            a.WidthSeconds = next;
            bool atLiveEdge = anchor.Following && pointerFraction >= 1.0 - 1e-12;
            if (atLiveEdge)
            {
                a.Following = true;
                a.AnchorFraction = 1.0;
                a.AnchorSample = -1;
                return a;
            }
            a.Following = false;
            a.AnchorFraction = pointerFraction;
            a.AnchorSample = SampleAt(log, oldest, newest, pivot, fallbackRate);
            return a;
        }

        /// <summary>Seconds from <paramref name="a"/> to
        /// <paramref name="b"/>, integrated regime by regime when a log
        /// is available and by the single rate when it is not.</summary>
        public static double Seconds(RateEpochLog log, long a, long b, double fallbackRate)
        {
            if (b < a) { long t = a; a = b; b = t; }
            if (log != null) return log.SecondsBetween(a, b);
            if (double.IsNaN(fallbackRate) || fallbackRate <= 0) return 0;
            return (b - a) / fallbackRate;
        }

        /// <summary>The whole retained span in seconds.</summary>
        public static double SpanAll(RateEpochLog log, long oldest, long newest, double fallbackRate)
        {
            return Seconds(log, oldest, newest, fallbackRate);
        }

        /// <summary>The absolute sample at a given number of seconds
        /// past <paramref name="oldest"/>, walking the regimes forward
        /// so a rate change cannot bend the answer.</summary>
        public static long SampleAt(RateEpochLog log, long oldest, long newest,
            double seconds, double fallbackRate)
        {
            if (seconds <= 0) return oldest;
            if (log == null)
            {
                if (double.IsNaN(fallbackRate) || fallbackRate <= 0) return oldest;
                long n = oldest + (long)Math.Round(seconds * fallbackRate);
                if (n > newest) n = newest;
                return n;
            }
            // Bisect on SecondsBetween: it is monotonic in b by
            // construction (every regime's rate is positive), so a
            // bisection is exact to one sample and cannot be fooled by
            // a boundary the way seconds * currentRate can.
            long lo = oldest, hi = newest;
            while (lo < hi)
            {
                long mid = lo + (hi - lo) / 2;
                if (log.SecondsBetween(oldest, mid) < seconds) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        private static string BuildNote(ViewAnchor anchor, ViewWindow w)
        {
            if (w.Clamped)
            {
                return "anchor lost — the retention ring passed it; the page moved "
                    + (w.LostSeconds * 1000.0).ToString("0.###", CultureInfo.InvariantCulture)
                    + " ms to stay on the record";
            }
            if (!w.Following)
            {
                return "anchored at sample "
                    + anchor.AnchorSample.ToString(CultureInfo.InvariantCulture)
                    + " — fresh data does not move this page"
                    + (w.SpansRateChange ? " · spans a rate change: no single time base" : "");
            }
            return w.SpansRateChange
                ? "live · spans a rate change: no single time base"
                : string.Empty;
        }
    }
}
