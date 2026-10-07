#!/usr/bin/env python3
# -*- coding: utf-8 -*-
# ============================================================================
# ENF OcsFFT — tools/mirrors/mirror_r282ap.py
# ----------------------------------------------------------------------------
# R282ap — THE STUCK-HEAL MIRROR (the >1 MS/s round, part 1). His OOM bench's
# death run: at t=252, with NO logged user action between the t=251 and t=252
# censuses, the drain pull collapsed to 26k/ch = 2.6% of wire and stuck=1
# stood for 55 straight censuses (+0.951 s/s for 59 s — the debt that filled
# the 128 Mi staging rung and died on the 2 GiB one at 13:32:49.111).
#
#   M1  the heal law, fair pass — the guard names the WANT, the defensive
#       break processes + counts what left the ring BEFORE it breaks;
#   M2  the heal law, round pass — the twin, want-named, bookkeeping first,
#       the denied channel still leads the next tick;
#   M3  the episode fences — the stuck episode's START and HEAL name
#       themselves in the log, once per episode, with numbers;
#   M4  the bench arithmetic — the stuck era's numbers and the 396-want
#       story that explains them (the mechanism the heal closes);
#   M5  the untouched laws — the skew-shrink, the dry parachutes, the
#       census's own stuck=, the R282g growth ladder, the segment pulls;
#   M6  the static battery — #194 registered, the R282an collision pins
#       evolved deliberately (never silently);
#   M7  the docs (card R282ap + session 3.630).
# ============================================================================
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SOLUTION = os.path.join(ROOT, "OcsFFT_Solution")
SCOPE = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                     "OscilloscopeWindow.xaml.cs")
PUMP = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Devices",
                    "StreamPump.cs")
# PRESERVED BENCH (the R282ao convention, executed by R282ar): the 443-line
# OOM death bench this mirror pins lives on at docs/logs/ (byte-exact from
# git 7b5d667) — the LIVE root log belongs to the CURRENT round's mirror
# (mirror_r282ar, his R282ap+R282aq verdict bench).
LOG = os.path.join(ROOT, "docs", "logs",
                   "bench-2026-10-06-r282ao-443lines.log")
STATIC = os.path.join(ROOT, "tools", "static_checks.py")
MANUAL = os.path.join(ROOT, "docs", "MANUAL_TESTS.md")
SESSION = os.path.join(ROOT, "docs", "SESSION_LOG.md")

FAILURES = []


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


# ----------------------------------------------------------------------------
# M1 — the heal law, fair pass
# ----------------------------------------------------------------------------
def m1_fair_heal():
    problems = []
    src = read(SCOPE)
    if src.count("if (fairGot != fairWant && !fairHole)") != 1:
        problems.append("the fair-pass guard must name the WANT exactly once")
    if src.count("fairGot == fairWant") != 1:
        problems.append("the fair-pass ternary must name the want "
                        "(a shrunk want's full pull is CLEAN, zero-alloc)")
    g = src.find("if (fairGot != fairWant && !fairHole)")
    p = src.find("ProcessAcquiredChunk(fairCh,", g)
    b = src.find("_chanPulledTotal[fairCh] += fairGot;", g)
    k = src.find("break;", g)
    if not (0 <= g < p < b < k):
        problems.append("the fair-pass break must sit AFTER process + count "
                        "(no pulled sample dies uncounted)")
    if "R282ap (the stuck-heal — his death run's t=252)" not in src:
        problems.append("the fair-pass heal comment (the round's own witness) is missing")
    # the OLD wrong comparison is gone
    if "if (fairGot != _drainRoundSliceLen && !fairHole) break;" in src:
        problems.append("the old full-slice comparison (the stuck's cause) must be gone")
    return problems


# ----------------------------------------------------------------------------
# M2 — the heal law, round pass
# ----------------------------------------------------------------------------
def m2_round_heal():
    problems = []
    src = read(SCOPE)
    if src.count("if (got != wantLen && !roundHole)") != 1:
        problems.append("the round-pass guard must name the WANT exactly once")
    if src.count("got == wantLen") != 1:
        problems.append("the round-pass ternary must name the want")
    g = src.find("if (got != wantLen && !roundHole)")
    p = src.find("ProcessAcquiredChunk(roundCh,", g)
    b = src.find("_chanPulledTotal[roundCh] += got;", g)
    h = src.find("_drainRoundHead = r;", g)
    k = src.find("break;", g)
    if not (0 <= g < p < b < h < k):
        problems.append("the round-pass break must sit AFTER process + count, "
                        "with the denied channel still leading the next tick")
    if "R282ap (the stuck-heal's twin)" not in src:
        problems.append("the round-pass heal comment is missing")
    if "if (got != _drainRoundSliceLen && !roundHole)" in src:
        problems.append("the old full-slice twin must be gone")
    return problems


# ----------------------------------------------------------------------------
# M3 — the episode fences
# ----------------------------------------------------------------------------
def m3_episode_fences():
    problems = []
    src = read(SCOPE)
    if src.count('Log.Info("Drain stuck episode — CH"') != 1:
        problems.append("the episode's start line is missing")
    if src.count('Log.Info("Drain stuck healed — CH"') != 1:
        problems.append("the episode's heal line is missing")
    if src.count("if (_drainStuckTicks[stuckCh] == 0)") != 1:
        problems.append("the start must fire once per episode")
    if src.count("if (_drainStuckTicks[stuckCh] > 0)") != 1:
        problems.append("the heal must fire only after a real episode")
    for token in ('BufferedCount.ToString("N0", CultureInfo.InvariantCulture)',
                  "LockstepMinPulled().ToString(\"N0\", CultureInfo.InvariantCulture)"
                  .replace('\\"', '"')):
        if token not in src:
            problems.append("the episode line lost a number (missing %r)" % token)
    return problems


# ----------------------------------------------------------------------------
# M4 — the bench arithmetic (the stuck era + the mechanism)
# ----------------------------------------------------------------------------
def m4_bench_arithmetic():
    problems = []
    # the 396-want story: skew 3.7k on a 4096 slice shrinks the want to 396;
    # the OLD guard compared that clean 396 pull against 4096 and broke
    slice_len, skew = 4096, 3700
    want = slice_len - skew
    if want != 396:
        problems.append("the skew arithmetic drifted (4096-3700=396)")
    # the stuck era's shape, from the death run: 55 censuses stuck, median
    # pull 26k/ch against a 975k/ch arrival
    arrivals, pulls = 975_000, 26_000
    if round(pulls / arrivals, 2) != 0.03:
        problems.append("the stuck pull share arithmetic drifted (~2.6-3% of wire)")
    if not (0.90 <= (2 * 1_000_000 - 2 * pulls) / (2 * 1_000_000) <= 0.98):
        problems.append("the +0.95 s/s debt-slope arithmetic drifted")
    # the bench carries the stuck era itself (the fix's own evidence)
    log = read(LOG)
    engages = [m.start() for m in re.finditer("Stream pump — engaged", log)]
    if not engages:
        problems.append("the bench's death run is missing")
        return problems
    death = log[engages[-1]:]
    censuses = [l for l in death.splitlines() if "census build" in l]
    stuck = [l for l in censuses if "stuck=1" in l]
    if len(stuck) < 50:
        problems.append("the death run's stuck era must stay pinned in the bench "
                        "(found %d)" % len(stuck))
    # nothing logged itself between t=251 and t=252 (the silent trigger)
    lines = death.splitlines()
    idx = [i for i, l in enumerate(lines) if "census build" in l]
    pair = [(a, b) for a, b in zip(idx, idx[1:])
            if "t=251s" in lines[a] and "t=252s" in lines[b]]
    if not pair or pair[0][1] != pair[0][0] + 1:
        problems.append("the t=251 -> t=252 silence must stay pinned (the "
                        "self-triggered collapse)")
    return problems


# ----------------------------------------------------------------------------
# M5 — the untouched laws (the heal serves them, it must not eat them)
# ----------------------------------------------------------------------------
def m5_untouched_laws():
    problems = []
    src = read(SCOPE)
    if src.count("fairWant -= (int)Math.Min(fairSkew,") != 1:
        problems.append("the R282ag skew-shrink must stay (the law the heal serves)")
    if src.count("if (fairGot <= 0) break;") != 1:
        problems.append("the fair-pass dry parachute must stay")
    if "_drainRoundHead = r;   // paranoia — same courtesy" not in src:
        problems.append("the round-pass dry parachute must stay")
    if "stuckMax > 0" not in src or '" stuck="' not in src:
        problems.append("the census's own stuck= readout must stay")
    if "if (_drainRoundProgress[stuckCh] || !_drainRoundHadData[stuckCh]" not in src:
        problems.append("the stuck counter's own law must stay")
    pump = read(PUMP)
    for token in ("while (buffered + n > newCap)",
                  "the staging GROWS instead of dropping",
                  "GenerateIntoSegments(_pumpSlice,",
                  'Log.Info(notice);   // R282ao: the growth fence — fired outside the gate'):
        if token not in pump:
            problems.append("the pump lost a pinned law (missing %r)" % token)
    return problems


# ----------------------------------------------------------------------------
# M6 — the static battery
# ----------------------------------------------------------------------------
def m6_static_battery():
    problems = []
    static = read(STATIC)
    if "def check_r282ap_round():" not in static:
        problems.append("static #194 (check_r282ap_round) is missing")
    if static.count('("R282ap the stuck-heal round') != 1:
        problems.append("the #194 registration is missing")
    # the R282an collision pins were EVOLVED, deliberately
    if 'THE COLLISION, EVOLVED BY R282ap' not in static:
        problems.append("the R282an collision-pin evolution must be named in "
                        "static_checks (deliberate, never silent)")
    if 'if (fairGot != fairWant && !fairHole)' not in static:
        problems.append("the evolved pins must carry the want-named guards")
    mirror_an = read(os.path.join(ROOT, "tools", "mirrors",
                                  "mirror_r282an.py"))
    if "R282ap EVOLUTION" not in mirror_an:
        problems.append("mirror_r282an's M6 must name its R282ap evolution")
    return problems


# ----------------------------------------------------------------------------
# M7 — the docs
# ----------------------------------------------------------------------------
def m7_docs():
    problems = []
    if "R282ap" not in read(MANUAL):
        problems.append("MANUAL_TESTS must carry the R282ap card")
    if "3.630" not in read(SESSION):
        problems.append("SESSION_LOG must carry session 3.630")
    return problems


def main():
    check("M1 the heal law, fair pass (the guard names the WANT; process + "
          "count before the break)", m1_fair_heal())
    check("M2 the heal law, round pass (the twin; the denied channel still "
          "leads)", m2_round_heal())
    check("M3 the episode fences (the stuck episode's start and heal name "
          "themselves, once per episode, with numbers)", m3_episode_fences())
    check("M4 the bench arithmetic (the 396-want mechanism, the 55-census "
          "stuck era, the t=251 -> t=252 silence)", m4_bench_arithmetic())
    check("M5 the untouched laws (the skew-shrink, the parachutes, the "
          "census stuck=, the growth ladder, the segment pulls)",
          m5_untouched_laws())
    check("M6 the static battery (#194 registered; the R282an pins evolved "
          "deliberately)", m6_static_battery())
    check("M7 the docs (card R282ap + session 3.630)", m7_docs())
    print()
    if FAILURES:
        print("mirror_r282ap: %d FAILURE(S)" % len(FAILURES))
        return 1
    print("mirror_r282ap: 7/7")
    return 0


if __name__ == "__main__":
    sys.exit(main())
