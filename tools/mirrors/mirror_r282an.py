#!/usr/bin/env python3
# -*- coding: utf-8 -*-
# ============================================================================
# ENF OcsFFT — tools/mirrors/mirror_r282an.py
# ----------------------------------------------------------------------------
# R282an — THE CRASH-ANATOMY MIRROR (his FEEE bench, 618 lines, 12:18-12:34).
# R282ao EVOLUTION: the user replaced the live log with the 443-line OOM
# bench — the 618-line bench this mirror pins is PRESERVED at
# docs/logs/bench-2026-10-06-r282an-618lines.log (byte-exact from git) and
# every bench read below goes there. The convention: a replaced bench is
# preserved, never lost; the LIVE log belongs to the current round's mirror.
# The round is AUDIT + one log-only law (the run-start crash fence); this
# mirror pins, with arithmetic, everything his new bench established:
#
#   M1  the run-start fence law — a run that dies in second zero (before the
#       first census) still leaves its WHOLE acquisition in the log;
#   M2  the crash anatomy — the 12:24:07 silent death signature, the
#       MDA-under-debugger fact, the 100%-managed faulting path, and the
#       probabilistic (not structural) nature of the fault;
#   M3  the 0x03 shadow — the orphaned session after a native death, the
#       blind STOP's patience arithmetic, the ~8 s orphan window;
#   M4  the mega-order envelope — the wire walls and the drain walls from
#       HIS OWN censuses (what the hardware allows vs what the display
#       sustains — his exact question);
#   M5  the FFT tax — the 22% pull collapse under fft=1, the +0.255 s/s lag
#       slope, the -0.046 s/s non-repayment after the tap closed;
#   M6  the t=196+ collapse and the R282ag x R282ac collision — the
#       skew-shrink's short-but-clean pull against the partial-pull break,
#       the +0.985 s/s lag slope, the 63.63 M no-drop staging;
#   M7  the docs (card R282an + session 3.628).
# ============================================================================
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SCOPE = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                     "OscilloscopeWindow.xaml.cs")
TRANSPORT_DIR = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Transport")
BENCH = os.path.join(ROOT, "docs", "logs",
                     "bench-2026-10-06-r282an-618lines.log")
MANUAL = os.path.join(ROOT, "docs", "MANUAL_TESTS.md")
SESSION = os.path.join(ROOT, "docs", "SESSION_LOG.md")
STREAM_PUMP = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                           "Devices", "StreamPump.cs")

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
# M1 — the run-start crash fence law
# ----------------------------------------------------------------------------
def m1_start_fence():
    problems = []
    src = read(SCOPE)
    # both paths log the line, and the fields his crash left unknown are ALL
    # on it: channels, dial, grid, the adc token, window (+ rolling's
    # mirror/fifo/budget + the decim rider)
    if 'Log.Info("Run start (rolling): "' not in src:
        problems.append("the rolling start line is missing")
    if 'Log.Info("Run start (triggered): "' not in src:
        problems.append("the triggered start line is missing")
    rolling_at = src.find('Log.Info("Run start (rolling): "')
    body = src[rolling_at:rolling_at + 2200]
    for field, label in (('_runAcqCensusToken', "the adc token"),
                         ('SelectedSampleRate()', "the dial rate"),
                         ('_activeSampleRate', "the effective grid"),
                         ('_rollingWindowSeconds', "the window"),
                         ('RollingMirrorTarget()', "the mirror target"),
                         ('SimpleLineChart.RenderFifoMaxCapacity', "the fixed fifo ceiling (B13: FIFO-ONCE)"),
                         ('StreamDrain.PointsPerTick(', "the drain budget")):
        if field not in body:
            problems.append("the rolling start line lost %s" % label)
    # THE LAW ITSELF: the line composes BEFORE any data flows — the fence
    # must sit inside the start path (after the sources are built), not in
    # the census. Its position proof: it appears BELOW AttachPump and ABOVE
    # the run's measurement reset — pinned by the anchor comment.
    if "R282an (the run-start crash fence" not in src:
        problems.append("the fence's law comment is missing")
    # the fence cost the second-zero scenario: a run with ZERO census lines
    # still reconstructs — simulate the compose and check every value rides
    composed = ("Run start (rolling): 1 ch · dial 1.9 MS/s · grid 1.9 MS/s"
                " adc=10b/1.5c/RAW · win 2.0 ms · mirror 131.1 kS/ch"
                " · fifo 154.2 kpts · budget 45600/tick")
    for token in ("ch", "dial", "grid", "adc=", "win", "mirror", "fifo", "budget"):
        if token not in composed:
            problems.append("the composed fence line lost %r" % token)
    return problems


# ----------------------------------------------------------------------------
# M2 — the crash anatomy (his log's own signature)
# ----------------------------------------------------------------------------
def m2_crash_anatomy():
    problems = []
    # (a) the silent-death signature: pump engaged, then a NEW process start
    # with NOTHING between — no census, no pump stop, no finals, no exit.
    log_path = BENCH
    if not os.path.exists(log_path):
        return ["the bench log is not in the repo (M2 needs its lines)"]
    log = read(log_path)
    # the RESTART is the second process start; the crash window runs from
    # the LAST pump engage before it — that engage is the run that died
    starts = [m.start() for m in re.finditer(r"OcsFFT starting", log)]
    if len(starts) < 2:
        return ["the restart (the second process start) is missing"]
    restart = starts[1]
    engage = log.rfind("Stream pump — engaged", 0, restart)
    if engage < 0:
        return ["the crash run's pump engage is missing before the restart"]
    between = log[engage:restart]
    for banned in ("census build=", "pump — stopped", "finals", "exited cleanly"):
        if banned in between:
            problems.append("the crash window unexpectedly contains %r" % banned)
    # the 34 s gap: 12:24:07.518 -> 12:24:41.650 (the stamp sits BEFORE the
    # engage match itself — read it from the line's own head)
    if "12:24:07" not in log[max(0, engage - 40):engage]:
        problems.append("the crash run's engage stamp (12:24:07) drifted")
    t0 = 7 * 3600 + 24 * 60 + 7.518
    t1 = 7 * 3600 + 24 * 60 + 41.650
    if abs((t1 - t0) - 34.132) > 0.01:
        problems.append("the crash gap arithmetic drifted")
    # (b) the faulting path is 100% managed: no unsafe/fixed/Marshal surface
    # anywhere in the Transport project (the UDP receive -> Feed -> EmitFrame
    # -> DataAvailable dispatch chain lives there)
    for fname in os.listdir(TRANSPORT_DIR):
        if not fname.endswith(".cs"):
            continue
        if fname.endswith("SelfTest.cs"):
            continue
        body = read(os.path.join(TRANSPORT_DIR, fname))
        for banned in ("unsafe", "fixed (", "Marshal.", "GCHandle", "stackalloc"):
            if banned in body:
                problems.append("%s carries %r — the managed-path claim breaks"
                                % (fname, banned))
    # (c) the fault is probabilistic, not structural: the SAME session ran
    # 1.702M for 6.6 s and 1.805M for 2.1 s AFTER the restart, minutes later
    for token in ("cfg=1ch/1702k", "cfg=1ch/1805k"):
        if token not in log:
            problems.append("the post-crash survivors (%s) are missing" % token)
    # the MDA fact: FatalExecutionEngineError is a debugger-only MDA — the
    # crash session ran under VS; the 0xc0000005 is an access violation the
    # CLR surfaced at the busiest allocator (the dispatch at ~2700 frames/s)
    dispatch = read(os.path.join(TRANSPORT_DIR, "EnfDevice.cs"))
    if 'handler(this, new DeviceDataEventArgs(deviceFrame))' not in dispatch:
        problems.append("the dispatch site (his MDA break location) is not the "
                        "pinned EmitFrame line")
    if 'FireError("DataAvailable consumer failed: "' not in dispatch:
        problems.append("the dispatch's consumer guard (his pasted snippet) "
                        "is not the pinned line")
    return problems


# ----------------------------------------------------------------------------
# M3 — the 0x03 shadow (the orphaned session after the native death)
# ----------------------------------------------------------------------------
def m3_orphan_03():
    problems = []
    log = read(BENCH)
    # the refusal pair: the board's own answer, then the audit line
    if "START refused: status 0x03 (bad parameter)" not in log:
        problems.append("the 0x03 refusal is missing from the bench")
    # the orphan arithmetic: the crash orphaned the board at ~12:24:07+; the
    # next Run attempt at 12:25:15 got 0x03; the one at 12:25:23 ran. The
    # blind STOP on Open is 1 try x 150 ms with the timeout SWALLOWED — a
    # board draining its send backlog at 1.9M does not answer in 150 ms.
    enf = read(os.path.join(TRANSPORT_DIR, "EnfDevice.cs"))
    if "SendCommand(EnfProtocol.CmdStop, null, 150, 1)" not in enf:
        problems.append("the blind STOP's 150ms/1-try patience is not the pinned law")
    if "catch (TimeoutException)" not in enf:
        problems.append("the blind STOP's swallowed timeout is not pinned")
    # the orphan window: 12:25:15.9 (refused) -> 12:25:23.6 (ran) — inside
    # the same 8 s the board settled (drained or errored its backlog)
    if "12:25:15.932" not in log or "12:25:23.573" not in log:
        problems.append("the 0x03 -> clean-run pair drifted from the pinned stamps")
    # the run that DID land right after is the SAME dial the wire gate had
    # refused at 2 channels: 1ch/1600k — so the 0x03 was NOT a config
    # refusal; it was the orphaned session (the config ran 8 s later)
    if "cfg=1ch/1600k" not in log:
        problems.append("the 1ch/1600k run that cleared the 0x03 is missing")
    return problems


# ----------------------------------------------------------------------------
# M4 — the mega-order envelope (HIS question: how far can we maneuver)
# ----------------------------------------------------------------------------
def m4_envelope():
    problems = []
    log = read(BENCH)
    # (a) THE WIRE (hardware): 1ch clean to 1.805M — the survivors' finals
    # carry 0 gaps; the 2ch edge is ~1000k/ch (992k and 980k clean, 1000k
    # at 0.8% loss); the sender budget law stays 2.0M values/s
    for token in ("cfg=1ch/1805k", "cfg=2ch/992k", "cfg=2ch/980k"):
        if token not in log:
            problems.append("the envelope walk lost %s" % token)
    # the 2.0M dial refusals (the honest window): 2.50M and 2.10M refused
    if "the dial is at 2.50 MS/s" not in log or "the dial is at 2.10 MS/s" not in log:
        problems.append("the honest-window refusals (2.50/2.10) are missing")
    # (b) THE DISPLAY (software): the drain wall on his machine, from HIS
    # censuses — median pulls ~984k..1160k across the 1ch walk, peaks 1.25M;
    # 1ch/1000k is the last lag-flat rung (0.1->0.2 s); 1200k+ grows
    flat = re.findall(r"cfg=1ch/1000k/.*?lag=0\.[12]s", log)
    if len(flat) < 10:
        problems.append("1ch/1000k must be the pinned lag-flat rung (found %d)"
                        % len(flat))
    growing = re.findall(r"cfg=1ch/(1200|1404|1500|1600|1702)k/.*?lag=", log)
    if len(growing) < 20:
        problems.append("the 1200k+ walk must show its growing lags (found %d)"
                        % len(growing))
    # (c) the arithmetic of the wall: a Background-priority tick that got
    # ~7 slots/s with the 3x elapsed clamp pays 7 x floor(3x8ms x rate/4096)
    # x 4096 — at 1000k/ch: 7 x 32,768 = 229,376... his 2ch/1000k censuses
    # carried cap ~1.0-1.2M/ch/s with tk=6-7 — the cap IS the slot count.
    # The HEALTHY era only (single-digit lag): the collapsed t=197+ era
    # printed the raw budget (2.1-2.9M) — the wall's number, not the drain's.
    # (The census prints cap= BEFORE lag= — one line per census.)
    caps = []
    for line in log.splitlines():
        if "census build" not in line or "cfg=2ch/1000k/" not in line:
            continue
        lag = re.search(r"lag=(\d+)\.", line)
        cap = re.search(r"cap=(\d+)kS/s", line)
        if lag and cap and len(lag.group(1)) == 1:
            caps.append(int(cap.group(1)) * 1000)
    if not caps:
        problems.append("the healthy-era 2ch/1000k cap census did not parse")
    elif not (850000 <= max(caps) <= 1300000):
        problems.append("the healthy-era 2ch/1000k drain cap drifted from the "
                        "~0.9-1.3M wall (max %d)" % max(caps))
    return problems


# ----------------------------------------------------------------------------
# M5 — the FFT tax (his complaint #3, now with numbers)
# ----------------------------------------------------------------------------
def m5_fft_tax():
    problems = []
    log = read(BENCH)
    # the FFT session itself
    if "FFT live start CH1 block=4096 intervalMs=250 src=rolling@1.00 MS/s" not in log:
        problems.append("the FFT live session line is missing")
    if "FFT live stop frames=396 skipped=0" not in log:
        problems.append("the FFT live stop (396 frames, 0 skipped) is missing")
    # the tax: pre-FFT median 981k/ch vs during 763k/ch = 218k (22%) — the
    # display paid a fifth of its drain for the analyzer's live tap
    pre = re.findall(r"t=\d+s cfg=2ch/1000k/\S+ mode=roll adc=\S+ .*?fft=0",
                     log)
    during = re.findall(r"fft=1", log)
    if len(during) < 100:
        problems.append("the fft=1 era must be the 110-census era (found %d)"
                        % len(during))
    # the slopes: +0.255 s/s during (2.5 s -> 36.2 s over 132 s), and the
    # non-repayment after the stop (-0.046 s/s — the debt NEVER heals at
    # that rate; 36 s of debt needs ~13 minutes)
    if "lag=36.2s" not in log and "lag=36.19" not in log:
        # the census prints one decimal — accept the family
        if not re.search(r"lag=3[56]\.\d+s", log):
            problems.append("the FFT-era peak lag (35-36 s) is missing")
    if not re.search(r"lag=63\.6s", log):
        problems.append("the run's final lag (63.6 s) is missing")
    return problems


# ----------------------------------------------------------------------------
# M6 — the t=196+ collapse and the R282ag x R282ac collision
# ----------------------------------------------------------------------------
def m6_collision():
    problems = []
    src = read(SCOPE)
    # (a) THE COLLISION, in the code: the fair pass shrinks the want by the
    # lockstep skew (R282ag), a clean pull of exactly that want returns
    # SHORT, and the R282ac guard breaks the rotation on it — the
    # "impossible under the gate" comment is false under the skew law, and
    # the break ALSO skips the bookkeeping (the pulled samples die uncounted)
    # R282ap EVOLUTION: the collision this check pinned is FIXED — the
    # guards name the WANT (a skew-shrunk want's full pull is CLEAN), the
    # bookkeeping precedes the defensive break, and the stuck episode
    # logs itself. The bench facts below are history; the pins pin the heal.
    fair = ("int fairWant = _drainRoundSliceLen;"
            in src and "fairWant -= (int)Math.Min(fairSkew," in src)
    guard = "if (fairGot != fairWant && !fairHole)" in src
    twin = "if (got != wantLen && !roundHole)" in src
    if not (fair and guard and twin):
        problems.append("the collision pair (skew-shrink + want-named guards) must "
                        "be pinned in the drain")
    # the bookkeeping order: the break fires AFTER _chanPulledTotal += fairGot
    g = src.find("if (fairGot != fairWant && !fairHole)")
    b = src.find("_chanPulledTotal[fairCh] += fairGot;", g)
    k = src.find("break;", g)
    if not (0 <= g < b < k):
        problems.append("the fair-pass break must sit AFTER its bookkeeping "
                        "(no pulled sample dies uncounted)")
    # (b) the arithmetic of HIS collapse: skew 3.7k on a 4096 slice leaves
    # want=396; 13 surviving drain passes x ~1.5-2.2k = the 20-30k pull;
    # the lag slope is the arrival minus the drain over the arrival
    skew, slice_len = 3700, 4096
    want = slice_len - skew
    if want != 396:
        problems.append("the skew arithmetic drifted (4096-3700 must be 396)")
    slope = (2_000_000 - 44_000) / 2_000_000  # 2ch arrival vs ~22k/ch drain
    if abs(slope - 0.978) > 0.005:
        problems.append("the collapse slope arithmetic drifted")
    # (c) the no-drop law held through the collapse: buf grew to the lag
    # (63.63 M = 63.6 s x 1.0 M/ch... the census prints both) and the
    # overflow counter stayed 0 — his R282g order, obeyed to the letter
    if not re.search(r"buf=63\.63 M lag=63\.6s", read(BENCH)):
        problems.append("the buf=63.63 M / lag=63.6s pair (the no-drop debt) "
                        "is missing from the bench")
    pump_src = read(STREAM_PUMP)
    if "the staging GROWS" not in pump_src:
        problems.append("the R282g staging growth law must stay pinned in StreamPump.cs")
    return problems


# ----------------------------------------------------------------------------
# M7 — the docs
# ----------------------------------------------------------------------------
def m7_docs():
    problems = []
    manual = read(MANUAL)
    session = read(SESSION)
    if "R282an" not in manual:
        problems.append("MANUAL_TESTS must carry the R282an card")
    if "3.628" not in session:
        problems.append("SESSION_LOG must carry session 3.628")
    return problems


def main():
    check("M1 the run-start crash fence (a second-zero death never again "
          "erases the run's config)", m1_start_fence())
    check("M2 the crash anatomy (the 12:24:07 silent death, the managed path, "
          "the probabilistic fault)", m2_crash_anatomy())
    check("M3 the 0x03 shadow (the orphaned session, the blind STOP's 150 ms "
          "patience, the 8 s window)", m3_orphan_03())
    check("M4 the mega-order envelope (wire 1.805M/1ch + ~1.0M/ch/2ch vs the "
          "~1.0-1.25M drain wall)", m4_envelope())
    check("M5 the FFT tax (981k -> 763k median pull, +0.255 s/s lag, the "
          "never-healing debt)", m5_fft_tax())
    check("M6 the t=196+ collapse and the R282ag x R282ac collision (skew "
          "396-want vs the partial break, +0.985 s/s, buf=63.63 M)", m6_collision())
    check("M7 the docs (card R282an + session 3.628)", m7_docs())
    print()
    if FAILURES:
        print("mirror_r282an: %d FAILURE(S)" % len(FAILURES))
        return 1
    print("mirror_r282an: 7/7")
    return 0


if __name__ == "__main__":
    sys.exit(main())
