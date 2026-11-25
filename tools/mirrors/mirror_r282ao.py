#!/usr/bin/env python3
# -*- coding: utf-8 -*-
# ============================================================================
# ENF OcsFFT — tools/mirrors/mirror_r282ao.py
# ----------------------------------------------------------------------------
# R282ao — THE MEMORY-WALL MIRROR (his OOM bench, 443 lines, 13:22-13:32).
# The round is AUDIT + one log-only law (the staging-growth fence); this
# mirror pins, with arithmetic, everything the bench established:
#
#   M1  the staging-growth fence law — every re-seat of the ring names
#       itself, composed under the gate, fired OUTSIDE it on the pump
#       thread (a death at a growth step is never again left to inference);
#   M2  the death anatomy — the config SURVIVED (the R282an fence's first
#       proof under fire), the census ladder to 133.55 M, the terminating
#       OOM 0.75 s after the last census, and the wall's exact identity:
#       the next rung 268,435,456 x 8 B = EXACTLY 2 GiB in ONE object —
#       the .NET Framework 4.7.2 single-array ceiling, with 31.9 GB RAM
#       free (the wall is not memory, it is THE ONE ARRAY);
#   M3  the debt eras — the FFT tax (621k vs 994k median pull, +0.392 s/s),
#       the never-repaid flat era, the stuck collapse (+0.951 s/s);
#   M4  the collapse fired with NO logged user action between the t=251
#       and t=252 censuses — the second live specimen of the R282ag x
#       R282ac collision, this time self-triggered;
#   M5  the wire innocent to the last second — rx 3.75-4.21 MB/s, ovf=0
#       in every census, the refusals above the 2.0M board budget, and
#       the first run's honest finals;
#   M6  the mega-order arithmetic — his question's answer in numbers
#       (2x1M = the budget itself; MINMAX /4 puts 3x1M at 0.75M wire;
#       400 M samples = 3.2 GB as double vs 0.8 GB as 10-bit raw);
#   M7  the docs (card R282ao + session 3.629 + the preserved 618-line
#       bench the R282an mirror now reads).
# ============================================================================
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SOLUTION = os.path.join(ROOT, "OcsFFT_Solution")
SCOPE_PUMP = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Devices",
                          "StreamPump.cs")
APP_CSPROJ = os.path.join(SOLUTION, "src", "OcsFFT.App", "OcsFFT.App.csproj")
# PRESERVED BENCH (the R282ao convention, executed by R282ar): the 443-line
# OOM death bench this mirror pins lives on at docs/logs/ (byte-exact from
# git 7b5d667) — the LIVE root log belongs to the CURRENT round's mirror
# (mirror_r282ar, his R282ap+R282aq verdict bench).
LOG = os.path.join(ROOT, "docs", "logs",
                   "bench-2026-10-06-r282ao-443lines.log")
BENCH_AN = os.path.join(ROOT, "docs", "logs",
                        "bench-2026-10-06-r282an-618lines.log")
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


def census_rows(lines):
    return [l for l in lines if "census build" in l]


def t_of(line):
    return int(re.search(r"t=(\d+)s", line).group(1))


def num(line, key):
    m = re.search(key + r"=([\d.]+)\s*([kM]?)", line)
    return float(m.group(1)) * MULT.get(m.group(2), 1)


def median(values):
    s = sorted(values)
    return s[len(s) // 2]


def rx_bytes(line):
    """rx=5617dg/4.14 MB/s — the link's own MB/s field."""
    m = re.search(r"rx=\d+dg/([\d.]+)\s*([kM]?)B/s", line)
    return float(m.group(1)) * MULT.get(m.group(2), 1) if m else 0.0


def death_run():
    """The lines from the LAST pump engage to the end — the run that died."""
    lines = read(LOG).splitlines()
    engages = [i for i, l in enumerate(lines) if "Stream pump — engaged" in l]
    assert engages, "no pump engage in the bench"
    return lines[engages[-1]:]


# ----------------------------------------------------------------------------
# M1 — the staging-growth fence law
# ----------------------------------------------------------------------------
def m1_growth_fence():
    problems = []
    pump = read(SCOPE_PUMP)
    # the notice composes exactly once, inside the growth branch, with the
    # rung being left, the rung being built, the debt, and the ceiling's
    # own tail-loss (0 until the absolute cap)
    if pump.count('_growthNotice = "Stream pump — staging grew: "') != 1:
        problems.append("the growth notice must compose exactly once in AppendCore")
    for token in ('int oldCap = _staging.Length;',
                  'long ceilingDropped = 0;',
                  'ceilingDropped = drop;',
                  'oldCap.ToString("#,0", CultureInfo.InvariantCulture)',
                  'newCap.ToString("#,0", CultureInfo.InvariantCulture)',
                  'buffered.ToString("#,0", CultureInfo.InvariantCulture)',
                  'ceilingDropped.ToString("#,0", CultureInfo.InvariantCulture)',
                  '"; R282g).";'):
        if token not in pump:
            problems.append("the growth notice lost a field (missing %r)" % token)
    # the fire sits OUTSIDE the gate — the three-line anchor: AppendCore
    # closes inside the lock, the brace closes, THEN the fence fires
    fire_anchor = ("AppendCore(_pumpSlice, got);\n"
                   "                }\n"
                   "                // R282ao: the growth notice fires OUTSIDE the gate")
    if pump.count(fire_anchor) != 1:
        problems.append("the fence must fire outside the gate (AppendCore -> "
                        "brace -> fire)")
    if pump.count("Log.Info(notice);   // R282ao: the growth fence — fired "
                  "outside the gate") != 1:
        problems.append("the fence's Log.Info fire line is missing")
    # the growth law itself stays (the memory round evolves it deliberately)
    for token in ('while (buffered + n > newCap',   # (R282at-B21 evolution: the byte-ceiling ladder)
                  'while (buffered + n > newCap && newCap < MaxStagingElements)',
                  'private const int MaxStagingElements = 1 << 27;',
                  'long drop = buffered + n - newCap;'):
        if token not in pump:
            problems.append("the R282g growth law lost a pinned token (%r)" % token)
    return problems


# ----------------------------------------------------------------------------
# M2 — the death anatomy (the wall's exact identity)
# ----------------------------------------------------------------------------
def m2_death_anatomy():
    problems = []
    lines = death_run()
    # (a) the config SURVIVED the death — the R282an fence's first proof
    # under fire (unlike the FEEE death, this run's whole acquisition is
    # in the log at second zero)
    starts = [i for i, l in enumerate(lines) if "Run start (rolling):" in l]
    if not starts:
        return ["the death run's Run start line is missing (the R282an fence)"]
    start_line = lines[starts[0]]
    for token in ("Run start (rolling): 2 ch", "dial 1.00 M", "adc=10b/1.5c/RAW",
                  "win 500", "mirror 131.1 kS/ch", "budget 48000/tick"):
        if token not in start_line:
            problems.append("the death run's config lost %r" % token)
    if "13:27:37" not in lines[starts[0] - 1 if starts[0] else 0][:11]:
        problems.append("the death run's start stamp drifted from 13:27:37")
    # (b) the census ladder: buf 491k at t=1 -> 133.55M at t=311, lag with it
    cens = census_rows(lines)
    if len(cens) < 250:
        problems.append("the death run must carry its ~265 censuses (found %d)"
                        % len(cens))
    first, last = cens[0], cens[-1]
    if not (4.0e5 <= num(first, "buf") <= 6.0e5):
        problems.append("the ladder's first rung drifted (buf t=1 = %.0f)"
                        % num(first, "buf"))
    if not (1.33e8 <= num(last, "buf") <= 1.34e8):
        problems.append("the ladder's last rung drifted (buf t=%d = %.3fM)"
                        % (t_of(last), num(last, "buf") / 1e6))
    if not (130.0 <= num(last, "lag") <= 136.0):
        problems.append("the final lag drifted (lag = %.1f)" % num(last, "lag"))
    # (c) the terminating line, 0.75 s after the last census
    oom = [l for l in lines if "terminating: True" in l]
    if not oom:
        return problems + ["the terminating OOM line is missing"]
    if "OutOfMemoryException: Array dimensions exceeded supported range." not in oom[0]:
        problems.append("the terminating exception must be the array-ceiling OOM")
    if not oom[0].startswith("13:32:49"):
        problems.append("the death stamp drifted from 13:32:49")
    if not last.startswith("13:32:48"):
        problems.append("the last census stamp drifted from 13:32:48")
    # (d) THE WALL'S IDENTITY, with arithmetic: the staging ladder's rung
    # was 2^27 = 134,217,728 samples (1 GiB as double[]); the debt filled
    # it to >= 99.3%; the next rung is 2^28 x 8 B = EXACTLY 2 GiB in ONE
    # object — .NET Framework 4.7.2's single-array ceiling
    rung = 134217728
    if rung != 2 ** 27:
        problems.append("the rung arithmetic drifted (2^27)")
    if 268435456 * 8 != 2 ** 31:
        problems.append("the fatal rung arithmetic drifted (2^28 x 8 = 2^31)")
    if num(last, "buf") / rung < 0.993:
        problems.append("the last census must show the ring >= 99.3% full")
    # the machine was NOT out of memory — the log's own hardware line
    log_all = read(LOG)
    if "31.9 GB RAM" not in log_all:
        problems.append("the bench's RAM line (31.9 GB free of the wall) is missing")
    # the platform pin: net472 without gcAllowVeryLargeObjects
    csproj = read(APP_CSPROJ)
    if "<TargetFramework>net472</TargetFramework>" not in csproj:
        problems.append("the App must stay pinned at net472 (the 2 GiB "
                        "single-array wall's home) until the memory round")
    for root, _dirs, files in os.walk(SOLUTION):
        for fname in files:
            if fname.endswith(".csproj") or fname.endswith(".config"):
                if "gcAllowVeryLargeObjects" in read(os.path.join(root, fname)):
                    problems.append("%s carries gcAllowVeryLargeObjects — the "
                                    "memory round's palliative, not this round's"
                                    % fname)
    return problems


# ----------------------------------------------------------------------------
# M3 — the debt eras (the FFT tax, the flat never-repaid era, the stuck fall)
# ----------------------------------------------------------------------------
def m3_debt_eras():
    problems = []
    cens = census_rows(death_run())
    fft1 = [l for l in cens if "fft=1" in l]
    rec = [l for l in cens if "fft=0" in l and "stuck=1" not in l]
    stuck = [l for l in cens if "stuck=1" in l]
    if len(fft1) < 140 or len(rec) < 40 or len(stuck) < 50:
        problems.append("the three eras must carry their censuses "
                        "(fft=1: %d, recovered: %d, stuck: %d)"
                        % (len(fft1), len(rec), len(stuck)))
        return problems
    # the FFT tax: median pull 621k/ch under fft=1 (early censuses included),
    # 994k/ch recovered after the 13:30:41 stop — and the FFT session's own
    # stop line names its 821 frames
    med_fft, med_rec, med_stuck = (median([num(l, "pull") for l in era])
                                   for era in (fft1, rec, stuck))
    if not (5.8e5 <= med_fft <= 6.6e5):
        problems.append("the fft=1 median pull drifted from 621k (%.0f)" % med_fft)
    if not (9.4e5 <= med_rec <= 1.05e6):
        problems.append("the recovered median pull drifted from 994k (%.0f)" % med_rec)
    if not (1.5e4 <= med_stuck <= 4.0e4):
        problems.append("the stuck median pull drifted from 26k (%.0f)" % med_stuck)
    if "FFT live stop frames=821 skipped=0" not in read(LOG):
        problems.append("the FFT live stop (821 frames) is missing")
    # the slopes: +0.392 s/s during fft=1 (t=2 -> t=183), flat 72-77 s in
    # the recovered era (never repaid), +0.951 s/s in the stuck era
    l_fft = [(t_of(l), num(l, "lag")) for l in fft1]
    l_stuck = [(t_of(l), num(l, "lag")) for l in stuck]
    slope_fft = (l_fft[-1][1] - l_fft[1][1]) / (l_fft[-1][0] - l_fft[1][0])
    slope_stuck = (l_stuck[-1][1] - l_stuck[0][1]) / (l_stuck[-1][0] - l_stuck[0][0])
    if not (0.35 <= slope_fft <= 0.43):
        problems.append("the fft=1 lag slope drifted from +0.392 (%.3f)" % slope_fft)
    if not (0.90 <= slope_stuck <= 1.00):
        problems.append("the stuck lag slope drifted from +0.951 (%.3f)" % slope_stuck)
    flat = [num(l, "lag") for l in rec if 205 <= t_of(l) <= 251]
    if not flat or not (70.0 <= min(flat) and max(flat) <= 78.0):
        problems.append("the recovered era must stand flat at 72-77 s (never repaid)")
    # the buf slope in the stuck era: 77.40M -> 133.55M in 59 s = 0.952 M/ch/s
    b_stuck = [(t_of(l), num(l, "buf")) for l in stuck]
    slope_buf = (b_stuck[-1][1] - b_stuck[0][1]) / (b_stuck[-1][0] - b_stuck[0][0])
    if not (0.90e6 <= slope_buf <= 1.00e6):
        problems.append("the stuck buf slope drifted from 0.952 M/s (%.3f)"
                        % (slope_buf / 1e6))
    return problems


# ----------------------------------------------------------------------------
# M4 — the collapse fired with NO logged user action
# ----------------------------------------------------------------------------
def m4_silent_collapse():
    problems = []
    lines = death_run()
    cens_idx = [i for i, l in enumerate(lines) if "census build" in l]
    pair = None
    for a, b in zip(cens_idx, cens_idx[1:]):
        if t_of(lines[a]) == 251 and t_of(lines[b]) == 252:
            pair = (a, b)
            break
    if pair is None:
        return ["the t=251 -> t=252 census pair is missing"]
    a, b = pair
    if b != a + 1:
        problems.append("something logged itself between t=251 and t=252 — the "
                        "collapse's trigger must have been named (lines %d..%d)"
                        % (a, b))
    trig = lines[b]
    if "stuck=1" not in trig:
        problems.append("the t=252 census must carry stuck=1 (the lockstep fall)")
    if "lock=" not in trig:
        problems.append("the t=252 census must carry the lockstep skew (lock=)")
    # the stuck state stands to the death (55 straight censuses)
    stuck_count = sum(1 for l in census_rows(lines) if "stuck=1" in l)
    if stuck_count < 50:
        problems.append("the stuck state must stand to the death (found %d)"
                        % stuck_count)
    return problems


# ----------------------------------------------------------------------------
# M5 — the wire innocent to the last second
# ----------------------------------------------------------------------------
def m5_wire_innocent():
    problems = []
    log = read(LOG)
    cens = census_rows(death_run())
    # (a) the link carried 3.75-4.21 MB/s for the whole death run, and the
    # staging never dropped (ovf=0 in EVERY census — his no-drop order
    # obeyed to the letter, to the death)
    rxs = [rx_bytes(l) for l in cens if t_of(l) >= 3 and rx_bytes(l) > 0]
    if not rxs or not (3.5e6 <= min(rxs) and max(rxs) <= 4.3e6):
        problems.append("the wire rate must hold 3.5-4.3 MB/s to the death "
                        "(%.2f..%.2f)" % (min(rxs) / 1e6 if rxs else 0,
                                          max(rxs) / 1e6 if rxs else 0))
    if not all("ovf=0" in l for l in cens):
        problems.append("ovf=0 must hold in every census of the death run")
    # (b) the refusals above the board's own 2.0M sender budget — both with
    # log lines (the R282am laws live), both suggesting the MINMAX escape
    for token in ("2 channel(s) at 1.70 MS/s in RAW = 3.40 MS/s",
                  "2 channel(s) at 1.20 MS/s in RAW = 2.40 MS/s",
                  "XFER MINMAX ÷4 packs 4 samples per window"):
        if token not in log:
            problems.append("the bench lost the refusal line %r" % token)
    # (c) the first run's honest finals and the pump's own stop account
    for token in ("produced 78939726, sent 78939726, dropped 0",
                  "71 dseq gap(s), 1 garbage datagram(s), 0 overflow event(s), "
                  "714560 sample(s) unaccounted, 78225166 sample(s) emitted",
                  "moved 156,354,672 sample(s), 29,157,488 staged undrained, "
                  "0 overflow-dropped."):
        if token not in log:
            problems.append("the bench lost the account line %r" % token)
    # the conservation arithmetic: staged undrained 29.16M = 2 x ~14.58M/ch
    # against the census's own buf=14.41M at t=78 — the census watched the
    # debt the whole time
    if 29157488 / 2.0 < 14.0e6 or 29157488 / 2.0 > 15.0e6:
        problems.append("the staged-undrained arithmetic drifted")
    # the short clean rungs below the budget (100k/320k/470k): 0-gap finals
    if "wire: 0 dseq gap(s)" not in log:
        problems.append("the clean rungs' 0-gap finals are missing")
    return problems


# ----------------------------------------------------------------------------
# M6 — the mega-order arithmetic (his question's answer, in numbers)
# ----------------------------------------------------------------------------
def m6_mega_arithmetic():
    problems = []
    # 2ch @ 1M IS the board's own budget — the run today was AT the ceiling,
    # not above it; the refusal family starts one rung up (2x1.20M = 2.40M)
    if 2 * 1000000 != 2000000:
        problems.append("the budget arithmetic drifted")
    # MINMAX /4 packs 4 samples per window: 3ch @ 1M costs 0.75M wire
    # values/s — ALLOWED (the RAW refusal is the sender's budget, not
    # Ethernet's; the link itself carried ~34 Mbit/s of the 4.21 MB/s)
    if 3 * 1000000 // 4 != 750000 or not (750000 <= 2000000):
        problems.append("the MINMAX escape arithmetic drifted")
    # the storage law for the memory round: 400M samples per channel cost
    # 3.2 GB as double but 0.8 GB as the 10-bit raw (ushort) it really is
    if 400_000_000 * 8 != 3_200_000_000 or 400_000_000 * 2 != 800_000_000:
        problems.append("the storage-class arithmetic drifted")
    # the wall today: the flat double[] tops at 2 GiB per object = 256 Mi
    # samples per channel; segmented blocks + a long ledger (already long)
    # remove it; gcAllowVeryLargeObjects moves it to 2^31-1 samples
    if 2 ** 31 // 8 != 268435456:
        problems.append("the 2 GiB-per-object arithmetic drifted")
    if (2 ** 31 - 1) * 8 // (1024 ** 3) != 15:
        problems.append("the int.MaxValue-per-object arithmetic drifted")
    return problems


# ----------------------------------------------------------------------------
# M7 — the docs + the preserved bench
# ----------------------------------------------------------------------------
def m7_docs():
    problems = []
    manual = read(MANUAL)
    session = read(SESSION)
    if "R282ao" not in manual:
        problems.append("MANUAL_TESTS must carry the R282ao card")
    if "3.629" not in session:
        problems.append("SESSION_LOG must carry session 3.629")
    if not os.path.exists(BENCH_AN):
        problems.append("the preserved 618-line bench is missing at docs/logs/")
    else:
        with open(BENCH_AN, "rb") as fh:
            if len(fh.read().decode("utf-8-sig", "replace").splitlines()) != 618:
                problems.append("the preserved bench must carry its 618 lines")
        mirror_an = read(os.path.join(ROOT, "tools", "mirrors",
                                      "mirror_r282an.py"))
        if "bench-2026-10-06-r282an-618lines.log" not in mirror_an:
            problems.append("mirror_r282an must read the preserved bench")
    return problems


def main():
    if not os.path.exists(LOG):
        print("[FAIL] the bench log is not in the repo")
        return 1
    check("M1 the staging-growth fence (every re-seat names itself, fired "
          "outside the gate)", m1_growth_fence())
    check("M2 the death anatomy (the config survived, the ladder to 133.55 M, "
          "the 2 GiB-in-ONE-object wall with 31.9 GB RAM free)",
          m2_death_anatomy())
    check("M3 the debt eras (the FFT tax 621k vs 994k, +0.392 s/s, the flat "
          "never-repaid 72-77 s, the stuck +0.951 s/s)", m3_debt_eras())
    check("M4 the silent collapse (t=251 -> t=252 with NOTHING between, "
          "stuck=1 standing to the death)", m4_silent_collapse())
    check("M5 the wire innocent (3.75-4.21 MB/s, ovf=0 everywhere, the "
          "refusals above the 2.0M budget, the honest finals)",
          m5_wire_innocent())
    check("M6 the mega-order arithmetic (2x1M = the budget, MINMAX /4 puts "
          "3x1M at 0.75M, 400M = 3.2 GB double vs 0.8 GB raw)",
          m6_mega_arithmetic())
    check("M7 the docs (card R282ao + session 3.629 + the preserved bench)",
          m7_docs())
    print()
    if FAILURES:
        print("mirror_r282ao: %d FAILURE(S)" % len(FAILURES))
        return 1
    print("mirror_r282ao: 7/7")
    return 0


if __name__ == "__main__":
    sys.exit(main())
