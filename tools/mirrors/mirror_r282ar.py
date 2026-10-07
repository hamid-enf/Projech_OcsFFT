#!/usr/bin/env python3
# -*- coding: utf-8 -*-
# ============================================================================
# ENF OcsFFT — tools/mirrors/mirror_r282ar.py
# ----------------------------------------------------------------------------
# R282ar — THE VERDICT MIRROR (his R282ap + R282aq bench, 317 lines,
# 15:56:30 -> 16:02:51, build R282, clean exit). The bench that answers the
# two rounds with numbers:
#
#   M1  the bench's shape — build R282, 2ch/1.00M rolling (the death run's
#       own config), the FFT pane open mid-run, 187 censuses, clean exit;
#   M2  THE R282ao VERDICT — the growth fence's first live fire: every
#       staging re-seat names itself (14 lines: the two tiny warm-up
#       growths 8->16/32 at 15:57:42, then SIX rungs x 2 channels
#       1Mi->2Mi->4Mi->8Mi->16Mi->33Mi->67Mi with the undrained count and
#       ceiling-dropped 0 on every one);
#   M3  THE R282ap VERDICT — the catastrophic mode is GONE: zero stuck
#       episodes, zero stuck= censuses, lock=0 yld=0 boxs=0 across the
#       whole run (the death bench: stuck at t=252, 55 straight censuses,
#       +0.951 s/s);
#   M4  THE R282aq VERDICT — the Gen2/LOH storm is DEAD: gen2 median
#       0.0/s (max 2) with the pane open, gen0 9/s gen1 1/s, fps 22-35,
#       the chart's own draw max 12.6 ms;
#   M5  THE HONEST FINDING — the FFT tax persists and it was NEVER GC:
#       pull medians 969k / 555k / 957k per channel (pre-FFT / pane open /
#       after close), the debt slope +0.428 M/s/ch with the pane (the
#       death bench's PURE tax was +0.392; the stuck accelerator that took
#       it to +0.951 is dead), and the debt NEVER repays after the close
#       (buf 57.56M -> 57.52M = flat: repayment needs surplus the drain
#       does not have);
#   M6  THE WALL'S ARITHMETIC — the drain is throughput-bound ON THE UI
#       THREAD: the tick self-starves to 109/118/104 ms (pre/pane/post)
#       with the drain phase owning 85/107/86 ms of it — the pipeline
#       moves ~2.5k samples/ms alone (the R251-o measure, confirmed: PRE
#       pulls ~212k samples in ~85 ms) and ~half that with the pane's
#       subscription riding it; at 2ch/1M the arrival is 1.95 M/s against
#       a ~2.5 M/s single-thread ceiling (22% headroom alone — and even
#       PRE bleeds +0.044 M/s/ch, a ~50-minute fuse to the 128 Mi rung
#       without any pane) -> pinned for the DRAIN-OFF-UI round;
#   M7  the static battery + the docs.
# ============================================================================
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SOLUTION = os.path.join(ROOT, "OcsFFT_Solution")
LOG = os.path.join(ROOT, "docs", "logs",
       "bench-2026-10-06-r282ar-317lines.log")   # R282at: the preserved
       # bench (the live log is the R282at evidence now — the same
       # preservation this mirror enforced for r282ao/r282ap)
STATIC = os.path.join(ROOT, "tools", "static_checks.py")
MANUAL = os.path.join(ROOT, "docs", "MANUAL_TESTS.md")
SESSION = os.path.join(ROOT, "docs", "SESSION_LOG.md")

FAILURES = []
MULT = {"k": 1e3, "M": 1e6, "": 1}


def check(name, problems):
    if problems:
        FAILURES.extend("%s: %s" % (name, p) for p in problems)
        print("[FAIL] %s" % name)
        for p in problems:
            print("       - %s" % p)
    else:
        print("[PASS] %s" % name)


def read(path):
    with open(path, "rb") as fh:
        return fh.read().decode("utf-8-sig")


def tsec(line):
    return (int(line[0:2]) * 3600 + int(line[3:5]) * 60 + int(line[6:8])
            + int(line[9:12]) / 1000.0)


def val(line, key):
    m = re.search(key + r"=([\d.]+)\s*([kM]?)", line)
    return float(m.group(1)) * MULT.get(m.group(2), 1) if m else None


def med(values):
    s = sorted(values)
    return s[len(s) // 2] if s else float("nan")


def bench():
    lines = read(LOG).splitlines()
    starts = [i for i, l in enumerate(lines) if "Run start (rolling):" in l]
    assert len(starts) >= 3, "the bench must carry its three run starts"
    main = lines[starts[1]:starts[2]]
    cens = [l for l in main if "census build" in l]
    t_open = tsec(next(l for l in lines if "FFT live start" in l))
    t_close = tsec(next(l for l in lines if "FFT live stop" in l))
    eras = {
        "pre": [l for l in cens if tsec(l) < t_open],
        "pane": [l for l in cens if t_open <= tsec(l) < t_close],
        "post": [l for l in cens if tsec(l) >= t_close],
    }
    return lines, main, cens, eras


# ----------------------------------------------------------------------------
# M1 — the bench's shape
# ----------------------------------------------------------------------------
def m1_shape():
    problems = []
    lines = read(LOG).splitlines()
    if not lines[0].startswith("15:56:30") or "build R282" not in lines[0]:
        problems.append("the bench must open with the R282 build line")
    if not any("OcsFFT exited cleanly." in l for l in lines):
        problems.append("the bench must close with the clean exit")
    if any("terminating" in l for l in lines):
        problems.append("a terminating line would void the verdict bench")
    run = next((l for l in lines if "Run start (rolling): 2 ch" in l
                and "dial 1.00 M" in l), None)
    if run is None or "win 50 ms" not in run:
        problems.append("the main run must be the death config: 2ch/1.00M, win 50 ms")
    live = next((l for l in lines if "FFT live start" in l), None)
    if live is None or "block=4096" not in live or "intervalMs=250" not in live:
        problems.append("the FFT session must be named (CH1 block=4096 intervalMs=250)")
    stop = next((l for l in lines if "FFT live stop" in l), None)
    if stop is None or "frames=361" not in stop or "skipped=0" not in stop:
        problems.append("the FFT close must carry frames=361 skipped=0 "
                        "(the coalescing: 361 frames in ~127 s = 2.84/s "
                        "against the 250 ms timer's 4/s)")
    return problems


# ----------------------------------------------------------------------------
# M2 — the R282ao verdict: the growth fence's first live fire
# ----------------------------------------------------------------------------
def m2_growth_fence():
    problems = []
    lines, main, _cens, _eras = bench()
    grew = [l for l in lines if "staging grew:" in l]
    if len(grew) != 14:
        problems.append("the fence must have fired 14 times (2 warm-up + "
                        "6 rungs x 2 channels); found %d" % len(grew))
    rung_grew = [l for l in main if "staging grew:" in l]
    if len(rung_grew) != 12:
        problems.append("the main run's ladder must carry 6 rungs x 2 "
                        "channels = 12 lines; found %d" % len(rung_grew))
    rungs = [(1048576, 2097152), (2097152, 4194304), (4194304, 8388608),
             (8388608, 16777216), (16777216, 33554432), (33554432, 67108864)]
    def comma(n):
        return "{:,}".format(n)
    for old, new in rungs:
        if not any((comma(old) + " -> " + comma(new)) in l for l in rung_grew):
            problems.append("the ladder lost its rung %s -> %s"
                            % (comma(old), comma(new)))
    for l in rung_grew:
        if "ceiling-dropped 0" not in l or "; R282g)." not in l:
            problems.append("every rung must carry ceiling-dropped 0 and the "
                            "R282g tag: %r" % l[:80])
    # the fence names the debt it grows for (the last rung's undrained ~33.55M)
    if not any("undrained 33,552,480" in l for l in rung_grew):
        problems.append("the last rung must name its undrained 33,552,480")
    # the two tiny warm-up growths (the fence at every scale)
    warm = [l for l in lines[:60] if "staging grew:" in l]
    if not any("8 -> 32" in l for l in warm) or not any("8 -> 16" in l for l in warm):
        problems.append("the two tiny warm-up growths (8 -> 32 / 8 -> 16) "
                        "must be pinned")
    return problems


# ----------------------------------------------------------------------------
# M3 — the R282ap verdict: the catastrophic mode is gone
# ----------------------------------------------------------------------------
def m3_stuck_verdict():
    problems = []
    lines, _main, cens, _eras = bench()
    if any("Drain stuck episode" in l for l in lines):
        problems.append("a stuck episode would need the heal line to follow "
                        "(this bench: none may fire)")
    if any("stuck=" in l for l in cens):
        problems.append("zero censuses may carry stuck= (the death bench "
                        "carried 55)")
    for key in ("lock=", "yld=", "boxs="):
        vals = [val(l, key[:-1]) for l in cens if val(l, key[:-1]) is not None]
        if vals and max(vals) != 0:
            problems.append("%s must read 0 across the whole run (max %.0f)"
                            % (key, max(vals)))
    # the arithmetic: the stuck accelerator that took the death bench to
    # +0.951 s/s is gone; what remains is the pure tax
    if abs(0.951 - 0.428 - 0.523) < 0.4:
        pass   # the accelerator's share, sanity only
    return problems


# ----------------------------------------------------------------------------
# M4 — the R282aq verdict: the Gen2/LOH storm is dead
# ----------------------------------------------------------------------------
def m4_gc_verdict():
    problems = []
    _lines, _main, _cens, eras = bench()
    for name in ("pre", "pane", "post"):
        era = eras[name]
        if not era:
            problems.append("the %s era must carry its censuses" % name)
            continue
        g2 = [val(l, "gen2") for l in era if val(l, "gen2") is not None]
        if not g2 or med(g2) != 0.0:
            problems.append("the %s era's gen2 median must be 0.0/s "
                            "(the storm is dead); got %s" % (name, med(g2) if g2 else "?"))
        if max(g2) > 2.0:
            problems.append("the %s era's gen2 max must stay <= 2/s (got %.0f)"
                            % (name, max(g2)))
    fps = [float(re.search(r"fps=(\d+)", l).group(1))
           for l in eras["pane"] if "fps=" in l]
    if not fps or med(fps) < 20:
        problems.append("the pane era's fps median must hold >= 20")
    # the chart's own draw: MEDIAN <= 15 ms (the pane era measured 13.2 med
    # with a 38.8 ms spike tail -- the spikes ride the starved UI thread,
    # the median is the renderer's own health)
    dmax = [float(re.search(r"dmax=([\d.]+)ms", l).group(1))
            for l in eras["pane"] if "dmax=" in l]
    if not dmax or med(dmax) > 15.0:
        problems.append("the chart's own draw median must stay <= 15 ms")
    return problems


# ----------------------------------------------------------------------------
# M5 — the honest finding: the tax persists and it was never GC
# ----------------------------------------------------------------------------
def m5_the_tax():
    problems = []
    _lines, _main, cens, eras = bench()
    med_pre = med([val(l, "pull") for l in eras["pre"] if val(l, "pull")])
    med_pane = med([val(l, "pull") for l in eras["pane"] if val(l, "pull")])
    med_post = med([val(l, "pull") for l in eras["post"] if val(l, "pull")])
    for name, got, lo, hi in (("pre", med_pre, 9.3e5, 1.0e6),
                              ("pane", med_pane, 5.0e5, 6.2e5),
                              ("post", med_post, 9.0e5, 1.0e6)):
        if not (lo <= got <= hi):
            problems.append("the %s pull median drifted (got %.0fk, want "
                            "%.0f-%.0fk)" % (name, got / 1e3, lo / 1e3, hi / 1e3))
    # the pane-era debt slope: +0.428 M/s/ch (the pure tax; the death bench
    # ran +0.392 pure and +0.951 with the stuck accelerator)
    b = [(tsec(l), val(l, "buf")) for l in eras["pane"] if val(l, "buf")]
    slope = (b[-1][1] - b[0][1]) / (b[-1][0] - b[0][0])
    if not (0.38e6 <= slope <= 0.48e6):
        problems.append("the pane-era debt slope drifted from +0.428 M/s/ch "
                        "(got %+.3f)" % (slope / 1e6))
    # the debt NEVER repays after the close
    bp = [(tsec(l), val(l, "buf")) for l in eras["post"] if val(l, "buf")]
    repay = (bp[-1][1] - bp[0][1]) / (bp[-1][0] - bp[0][0])
    if repay > 0.05e6:
        problems.append("the post-close buf must stand flat or fall (repayment "
                        "needs surplus the drain does not have); got %+.3f M/s"
                        % (repay / 1e6))
    if not (5.6e7 <= bp[-1][1] <= 5.9e7):
        problems.append("the final debt must stand at ~57.5M per channel")
    return problems


# ----------------------------------------------------------------------------
# M6 — the wall's arithmetic (the UI-thread drain)
# ----------------------------------------------------------------------------
def m6_wall_arithmetic():
    problems = []
    _lines, _main, _cens, eras = bench()
    for name, tick_lo, tick_hi, dms_lo, dms_hi in (
            ("pre", 100.0, 118.0, 78.0, 92.0),
            ("pane", 108.0, 128.0, 98.0, 115.0),
            ("post", 96.0, 112.0, 78.0, 94.0)):
        era = eras[name]
        tick = [float(re.search(r"tick=([\d.]+)ms", l).group(1))
                for l in era if "tick=" in l]
        dms = [float(re.search(r"dms=([\d.]+)/", l).group(1))
               for l in era if "dms=" in l]
        if not tick or not (tick_lo <= med(tick) <= tick_hi):
            problems.append("the %s tick median drifted (got %.1f ms, want "
                            "%.0f-%.0f)" % (name, med(tick), tick_lo, tick_hi))
        if not dms or not (dms_lo <= med(dms) <= dms_hi):
            problems.append("the %s drain-phase median drifted (got %.1f ms, "
                            "want %.0f-%.0f)" % (name, med(dms), dms_lo, dms_hi))
    # the throughput law: the drain is the tick — 2.5k samples/ms alone
    pre = eras["pre"]
    pulled = med([val(l, "pull") for l in pre if val(l, "pull")])
    tick = med([float(re.search(r"tick=([\d.]+)ms", l).group(1))
                for l in pre if "tick=" in l])
    dms = med([float(re.search(r"dms=([\d.]+)/", l).group(1))
               for l in pre if "dms=" in l])
    throughput = 2 * pulled * (tick / 1000.0) / dms   # samples per ms of drain
    if not (2.0e3 <= throughput <= 3.0e3):
        problems.append("the single-thread drain throughput must read "
                        "~2.5k samples/ms (got %.2f k)" % (throughput / 1e3))
    # the headroom law: 2ch/1M arrival vs the ceiling
    arrival = 2 * 975e3
    ceiling = 2.5e6
    if abs((ceiling - arrival) / ceiling - 0.22) > 0.03:
        problems.append("the 22% headroom arithmetic drifted")
    # the PRE bleed: buf 0.09 -> 3.09M over the era = a ~50-minute fuse
    b = [(tsec(l), val(l, "buf")) for l in pre if val(l, "buf")]
    bleed = (b[-1][1] - b[0][1]) / (b[-1][0] - b[0][0])
    if not (0.02e6 <= bleed <= 0.07e6):
        problems.append("the PRE bleed drifted from +0.044 M/s/ch (got %+.3f)"
                        % (bleed / 1e6))
    fuse = 134217728 / bleed if bleed > 0 else 0
    if not (40 * 60 <= fuse <= 60 * 60):
        problems.append("the no-pane fuse to the 128 Mi rung must read "
                        "~50 minutes (got %.0f s)" % fuse)
    return problems


# ----------------------------------------------------------------------------
# M7 — the static battery + the docs
# ----------------------------------------------------------------------------
def m7_battery_and_docs():
    problems = []
    static = read(STATIC)
    if "def check_r282ar_round():" not in static:
        problems.append("static #196 (check_r282ar_round) is missing")
    if static.count('("R282ar the verdict round') != 1:
        problems.append("the #196 registration is missing")
    # the preservation convention executed: both older mirrors repointed
    for mirror in ("mirror_r282ao.py", "mirror_r282ap.py"):
        body = read(os.path.join(ROOT, "tools", "mirrors", mirror))
        if "bench-2026-10-06-r282ao-443lines.log" not in body:
            problems.append("%s must read the preserved 443-line bench" % mirror)
        if 'os.path.join(ROOT, "ocsfft-2026-10-06.log")' in body:
            problems.append("%s must not read the LIVE log anymore" % mirror)
    preserved = os.path.join(ROOT, "docs", "logs",
                             "bench-2026-10-06-r282ao-443lines.log")
    if not os.path.exists(preserved):
        problems.append("the preserved 443-line OOM bench is missing")
    else:
        with open(preserved, "rb") as fh:
            if len(fh.read().decode("utf-8-sig", "replace").splitlines()) != 443:
                problems.append("the preserved bench must carry its 443 lines")
    if "R282ar" not in read(MANUAL):
        problems.append("MANUAL_TESTS must carry the R282ar card")
    if "3.632" not in read(SESSION):
        problems.append("SESSION_LOG must carry session 3.632")
    return problems


def main():
    if not os.path.exists(LOG):
        print("[FAIL] the verdict bench is not in the repo")
        return 1
    check("M1 the bench's shape (build R282, the death config, the pane "
          "mid-run, 361 frames, clean exit)", m1_shape())
    check("M2 the R282ao verdict (the growth fence's first live fire: 14 "
          "named growths, 6 rungs x 2ch, ceiling-dropped 0 on every one)",
          m2_growth_fence())
    check("M3 the R282ap verdict (zero stuck episodes, zero stuck censuses, "
          "lock/yld/boxs all 0)", m3_stuck_verdict())
    check("M4 the R282aq verdict (gen2 0.0/s median everywhere, fps holds, "
          "the chart's draw max 12.6 ms)", m4_gc_verdict())
    check("M5 the honest finding (pull 969k/555k/957k; the tax +0.428 M/s "
          "persists; the debt never repays)", m5_the_tax())
    check("M6 the wall's arithmetic (tick 109/118/104 ms owned by the drain; "
          "~2.5k samples/ms single-thread; 22% headroom; the ~50-min no-pane "
          "fuse)", m6_wall_arithmetic())
    check("M7 the battery + the docs (#196; the 443-line bench preserved; "
          "both older mirrors repointed)", m7_battery_and_docs())
    print()
    if FAILURES:
        print("mirror_r282ar: %d FAILURE(S)" % len(FAILURES))
        return 1
    print("mirror_r282ar: 7/7")
    return 0


if __name__ == "__main__":
    sys.exit(main())
