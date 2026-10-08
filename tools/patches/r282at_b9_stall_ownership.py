#!/usr/bin/env python3
# R282at-B9 — THE STALL-OWNERSHIP ROUND (audit-only, zero behavior change).
# The B8 bench's verdicts this round answers:
# (1) THE SWALLOW: the t=34 freeze (2052 ms, real — the watchdog's beat
#     gap 57.13->59.18) never appeared in ANY census fmax= (the rows read
#     60/52 ms) — FpsMeter publishes its window only on the NEXT Frame(),
#     so a freeze's mega-gap lands in a window no census samples. fgap=
#     latches the run's worst inter-frame gap FOREVER (per run): the
#     biggest event can never be swallowed again.
# (2) THE OWNERLESS STALLS: seven stalls 0.2-2.4 s in run 1 + the pre-run
#     zoom (2.17 s) with EVERY census counter healthy through them —
#     pmax/dmax/utk/rmax are maxima of COMPLETED passes; a pass that
#     never completes is invisible. The freeze-1 signature (the
#     "View: frozen" log at 03.559 INSIDE the 02.30->04.47 beat gap)
#     says one long handler ran with the dispatcher starved inside it.
#     THE STAMP TRAIL: every top-level UI-thread entry point marks a
#     preallocated ring; the freeze WARN dumps it — the stall names its
#     street.
# (3) THE FFT LIVE TAX: fft=1 -> fps median 32 / gN median 5; fft=0 ->
#     44 / 0 (119 rows, both ladders) — for a 4096-point block at 250 ms.
#     fftms= numbers the tick's own RunAnalysis cost; the trail bounds
#     the rest.
# Event Viewer (the user's check): NO Display 4101 / GPU events at the
# freeze times — the TDR hypothesis is dead; the hcmon/e1dexpress/NDIS
# warnings sit at app start/end, unrelated.
import io

def bom_crlf(path, text):
    assert not text.startswith("\ufeff")
    io.open(path, "w", encoding="utf-8-sig", newline="").write(text)

# ======================================================================
# (A) UiStallTrail — Core, the stamp ring
# ======================================================================
TRAIL = """// =====================================================================
// ENF OcsFFT — Core / UiStallTrail.cs
// ---------------------------------------------------------------------------
// R282at-B9: the UI thread's stamp trail. The B8 bench left seven stalls
// (0.2-2.4 s) that NO census counter owned — pmax/dmax/utk/rmax measure
// COMPLETED passes, and a pass that never completes is invisible. This
// trail is the cheap omniscient witness: every top-level UI-thread entry
// point marks a preallocated ring (a lock and two writes, ~20 ns — the
// R253-c law: the instrument must not disturb the timing it measures),
// and when the freeze watchdog fires, the WARN dumps the tail — the
// stall names its street.
//
// The B8 freeze-1 signature the trail is built to read: the
// "View: frozen (user zoom/pan)" log landed at 18:20:03.559 INSIDE the
// heartbeat gap 18:20:02.304->18:20:04.470 — one long handler ran with
// the whole dispatcher starved inside it. The trail's last mark before
// such a gap is the handler; the marks that resume after it are the
// recovery. A trail that keeps flowing through a "freeze" (frames and
// beats interleaved) would instead name the dispatcher-priority class —
// the B6 starvation law one level up. Either way: the street, by number.
// =====================================================================

using System;
using System.Diagnostics;
using System.Text;

namespace Enf.OcsFFT.Core
{
    /// <summary>The UI thread's stamped trail — a ring of the last entry
    /// points, dumped on a freeze WARN.</summary>
    public static class UiStallTrail
    {
        private const int Capacity = 32;   // ~4 s of marks at the busiest cadence
        private static readonly object _gate = new object();
        private static readonly string[] _labels = new string[Capacity];
        private static readonly double[] _timesMs = new double[Capacity];
        private static readonly double _t0 = Stopwatch.GetTimestamp();
        private static int _next;
        private static int _count;

        private static double NowMs()
        {
            return 1000.0 * (Stopwatch.GetTimestamp() - _t0) / Stopwatch.Frequency;
        }

        /// <summary>Stamp the trail (UI thread; ~20 ns, zero alloc — the
        /// labels are interned constants).</summary>
        public static void Mark(string label)
        {
            double now = NowMs();
            lock (_gate)
            {
                _labels[_next] = label;
                _timesMs[_next] = now;
                _next = (_next + 1) % Capacity;
                if (_count < Capacity) _count++;
            }
        }

        /// <summary>The tail of the trail (cold path — the freeze WARN).
        /// Format: "label@ms -> label@ms ...", oldest first, the LAST
        /// entry being the final mark before the dump — where the UI
        /// thread was last seen alive.</summary>
        public static string LastMarks()
        {
            lock (_gate)
            {
                if (_count == 0) return "empty (no marks yet)";
                int take = Math.Min(8, _count);
                var sb = new StringBuilder(take * 24);
                int idx = (_next - take + Capacity) % Capacity;
                for (int i = 0; i < take; i++)
                {
                    if (i > 0) sb.Append(" -> ");
                    sb.Append(_labels[idx]).Append('@')
                      .Append(_timesMs[idx].ToString("F0", System.Globalization.CultureInfo.InvariantCulture))
                      .Append("ms");
                    idx = (idx + 1) % Capacity;
                }
                return sb.ToString();
            }
        }
    }
}
"""
bom_crlf("OcsFFT_Solution/src/OcsFFT.Core/UiStallTrail.cs", TRAIL)
print("UiStallTrail.cs written")

# ======================================================================
# (B) FpsMeter — the per-run latch (fgap=)
# ======================================================================
p = "OcsFFT_Solution/src/OcsFFT.Charting/FpsMeter.cs"
s = io.open(p, encoding="utf-8-sig").read()
def rep_f(old, new, count=1):
    global s
    assert s.count(old) == count, "FpsMeter: %r -> %d" % (old[:60], s.count(old))
    s = s.replace(old, new)

rep_f("""        private long _windowStartTicks;
        private int _framesInWindow;
        private long _pointsInWindow;
        private long _lastFrameTicks;
        private double _maxGapMs;""",
"""        private long _windowStartTicks;
        private int _framesInWindow;
        private long _pointsInWindow;
        private long _lastFrameTicks;
        private double _maxGapMs;
        // R282at-B9 (the swallow fix): the run's worst gap EVER, latched.
        // The B8 bench's t=34 freeze (2052 ms, real) never showed in any
        // census fmax= — the stalled window publishes only on the next
        // Frame(), and no census sampled it (rows read 60/52 ms). The
        // biggest event must never be invisible again: fgap= carries it
        // for the whole run.
        private double _maxGapEverMs;""")

rep_f("""        public double MaxGapMs { get { lock (_gate) { return _maxGapMsPub; } } }""",
"""        public double MaxGapMs { get { lock (_gate) { return _maxGapMsPub; } } }

        /// <summary>R282at-B9: the run's worst inter-frame gap EVER, ms —
        /// latched across windows (see _maxGapEverMs). The census prints
        /// it as fgap=; a real freeze can no longer land in a window no
        /// census samples.</summary>
        public double MaxGapEverMs { get { lock (_gate) { return _maxGapEverMs; } } }""")

rep_f("""                if (gapMs > _maxGapMs) _maxGapMs = gapMs;""",
"""                if (gapMs > _maxGapMs) _maxGapMs = gapMs;
                if (gapMs > _maxGapEverMs) _maxGapEverMs = gapMs;   // R282at-B9: the latch""")

rep_f("""                _lastFrameTicks = 0;
                _maxGapMs = 0;""",
"""                _lastFrameTicks = 0;
                _maxGapMs = 0;
                _maxGapEverMs = 0;   // R282at-B9: the latch re-arms with the run""")

io.open(p, "w", encoding="utf-8-sig", newline="").write(s)
print("FpsMeter OK: MaxGapEverMs latched")

# ======================================================================
# (C) App — the beat mark + the trail on the freeze WARN
# ======================================================================
p = "OcsFFT_Solution/src/OcsFFT.App/App.xaml.cs"
s = io.open(p, encoding="utf-8-sig").read()
def rep_a(old, new, count=1):
    global s
    assert s.count(old) == count, "App: %r -> %d" % (old[:60], s.count(old))
    s = s.replace(old, new)

rep_a("""        private void OnUiHeartbeatTick(object sender, EventArgs e)
        {
            _freezeWatchdog.Heartbeat();
        }""",
"""        private void OnUiHeartbeatTick(object sender, EventArgs e)
        {
            _freezeWatchdog.Heartbeat();
            // R282at-B9: the dispatcher's own liveness rides the trail —
            // a "freeze" with beats missing but frames flowing names the
            // dispatcher-priority class, not a block.
            Enf.OcsFFT.Core.UiStallTrail.Mark("beat");
        }""")

rep_a("""            Log.Warn("UI freeze detected — no UI heartbeat for "
                + e.DurationMs.ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + " ms.");""",
"""            Log.Warn("UI freeze detected — no UI heartbeat for "
                + e.DurationMs.ToString("F0", System.Globalization.CultureInfo.InvariantCulture)
                + " ms. trail: " + Enf.OcsFFT.Core.UiStallTrail.LastMarks());   // R282at-B9: the stall names its street""")

io.open(p, "w", encoding="utf-8-sig", newline="").write(s)
print("App OK: beat mark + the WARN carries the trail")

# ======================================================================
# (D) ScopeTapHub — the FFT live tick's cost meter
# ======================================================================
p = "OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs"
s = io.open(p, encoding="utf-8-sig").read()
def rep_h(old, new, count=1):
    global s
    assert s.count(old) == count, "Hub: %r -> %d" % (old[:60], s.count(old))
    s = s.replace(old, new)

rep_h("""        /// <summary>True while at least one window holds a Tap — the scope's
        /// feed gate (no takers, no copies, the hot path untouched).</summary>
        public static bool HasSubscribers
        {
            get { return Volatile.Read(ref _subscribers) > 0; }
        }""",
"""        /// <summary>True while at least one window holds a Tap — the scope's
        /// feed gate (no takers, no copies, the hot path untouched).</summary>
        public static bool HasSubscribers
        {
            get { return Volatile.Read(ref _subscribers) > 0; }
        }

        private static long _liveTickMaxMs;

        /// <summary>R282at-B9: the FFT live tick's own cost ceiling — the
        /// B8 bench's tax was NUMBERED, not owned: fft=1 read fps median
        /// 32 / gN median 5 against 44 / 0 with it off (119 rows, both
        /// ladders), for a 4096-point block at 250 ms. RecordLiveTickMs
        /// carries the tick's RunAnalysis cost; the scope's census prints
        /// it as fftms=. Arms at a live session start.</summary>
        public static void RecordLiveTickMs(double ms)
        {
            long val = (long)ms;
            long cur;
            do
            {
                cur = _liveTickMaxMs;
                if (val <= cur) return;
            }
            while (System.Threading.Interlocked.CompareExchange(ref _liveTickMaxMs, val, cur) != cur);
        }

        /// <summary>The live tick's worst cost, ms, since the live start.</summary>
        public static double LiveTickMaxMs
        {
            get { return Volatile.Read(ref _liveTickMaxMs); }
        }

        /// <summary>Arms the meter at a live session start.</summary>
        public static void ResetLiveTickMax()
        {
            Volatile.Write(ref _liveTickMaxMs, 0);
        }""")

io.open(p, "w", encoding="utf-8-sig", newline="").write(s)
print("ScopeTapHub OK: the live-tick meter")

# ======================================================================
# (E) FftAnalyzerWindow — mark + time the tick, arm at start, log at stop
# ======================================================================
p = "OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs"
s = io.open(p, encoding="utf-8-sig").read()
def rep_w(old, new, count=1):
    global s
    assert s.count(old) == count, "FftWin: %r -> %d" % (old[:60], s.count(old))
    s = s.replace(old, new)

rep_w("""        private void OnLiveTick(object sender, EventArgs e)
        {
            if (!_liveRunning) return;""",
"""        private void OnLiveTick(object sender, EventArgs e)
        {
            Enf.OcsFFT.Core.UiStallTrail.Mark("fft");   // R282at-B9: the FFT tick's street, on the trail
            if (!_liveRunning) return;""")

rep_w("""                RunAnalysis();
            }
        }

        private string _liveStateKey = "";""",
"""                // R282at-B9: the tick's own cost, numbered — the B8 tax
                // (fps 44->32 with fft=1) gets its owner or its alibi
                long ra0 = System.Diagnostics.Stopwatch.GetTimestamp();
                RunAnalysis();
                ScopeTapHub.RecordLiveTickMs(1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - ra0)
                    / System.Diagnostics.Stopwatch.Frequency);
            }
            Enf.OcsFFT.Core.UiStallTrail.Mark("fft-end");   // R282at-B9
        }

        private string _liveStateKey = "";""")

rep_w("""                + " src=" + (header.Mode ?? "?") + "@" + FormatRate(header.SampleRateHz) + "S/s");""",
"""                + " src=" + (header.Mode ?? "?") + "@" + FormatRate(header.SampleRateHz) + "S/s");
            ScopeTapHub.ResetLiveTickMax();   // R282at-B9: the cost meter arms with the session""")

io.open(p, "w", encoding="utf-8-sig", newline="").write(s)
# the stop line: append tickmax
import re as _re
m = _re.search(r'Log\.Info\("FFT live stop frames=" [^\n]*\n[^\n]*\);', s)
assert m, "FFT live stop site not found"
print("stop line today:", m.group(0)[:160])
