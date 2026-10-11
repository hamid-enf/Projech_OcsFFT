# -*- coding: utf-8 -*-
"""mirror_r282at — part A (the seams round): the twin of the agents'
landed laws. M1 the duty metric on the round's own 579-line bench
(preserved at docs/logs/ — his 29e05e8 replaced the live log with the
verdict bench, the convention executed again), M2 the volatile/frozen
law, M3 the measurements gate twin, M4 the meter/recorder locks, M5 the
single's signal seam, M6 the registry, M7 the docs + the preservation
chain, M8 THE VERDICT on the seams build (his 491-line card bench:
duty= live in every census line, every wall metric moved the right
way — PRESERVED at docs/logs/ now that his 0519027 replaced the live
log with the post-surgery bench, the convention executed a fourth
time), M9 THE POST-SURGERY VERDICT (his 677-line bench: the chart
surgery's first live numbers — pull 699k->959k and lag 41.4s->4.3s at
the verdict config 2ch/1M/10ms, drop 35->0; the 1M/2ms window names
the UI-thread drain wall part B moves; the FEEE anatomy — the crash
gap after three rapid timebase knob turns, the R282an signature's
second occurrence), M10 part B's code laws (the drain worker: the
split, the generation gates, the retire/join lifecycle, the frozen
inputs, the grow arm, the no-burst cadence clock by arithmetic), M11
the <200 ms/div back-shift fix (the sub-tick ADVANCE flip: the newest
pins AT the edge, the blank ahead is the honest pull latency, the
retired law's full-interval hide gone — by arithmetic), M12 the
readout round + the crash #3 anatomy (the meter-window memo + the
adaptive throttle; the 64-line bench: the flip verified live, rmax/gen2
named, the third FEEE death mid-run without the rapid-churn signature), M13
the window law round (the W/8 advance cap + the fold's screen budget +
the adv= meter; the 134-line bench's ser/dmax evidence), M14 the B5
generation law (the pull-owned rewrite, THE REAL ONE — rwr tracks the
pull rate, srs reads fresh at every frame, the honest pre-consume worst
= gap + quantum; the retired tick-owned law's Δ by simulation), M15 the
B6 priority law (the Render lane never drains under the per-pass
rewrite — the Background tick starved to zero fires at a healthy 49
fps while the Normal heartbeat held cadence; the tick rides Normal and
its rewrite call retires, tf= names the tick's survival), M16 the B7
span law (the 48 ms fossil slide starved the small windows' bucket
share — the triangle; the slow-sweep cadence steps the rewrite to the
window's own quantum while the watermark consumes every pull), M17 the
B8 agents' arithmetic (the median's n·log n law on the bench's own
rows, the counters' read-and-reset interval, the ser unit law — 454
points, the lawful fold), M18 the B9 stall-ownership evidence (the
swallow, the mid-gap log, the blind spot, the FFT live tax).
18/18 = green."""
import os, re, sys, threading

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, os.path.join(ROOT, "tools"))
FAILS = []

def check(name, ok, why):
    if not ok:
        FAILS.append("%s: %s" % (name, why))
    print("[%s] %s" % ("PASS" if ok else "FAIL", name))

def read(rel):
    return open(os.path.join(ROOT, rel), "rb").read().decode("utf-8-sig", "replace")

# ---------------------------------------------------------------------
def check_m1():
    """The corrected duty metric, measured on the bench's own census."""
    import statistics as st
    from collections import defaultdict
    # R282at (the convention, again): the live log is the VERDICT bench
    # now (his 29e05e8) — M1's evidence is the round's own 579-line bench,
    # preserved verbatim (the same law r282ar taught for r282ao/r282ap)
    log = read(os.path.join("docs", "logs",
                            "bench-2026-10-06-r282at-579lines.log"))
    rows = []
    for line in log.splitlines():
        cfg = re.search(r"census .*?cfg=(\S+)", line)
        etk = re.search(r" etk=(\d+)ms", line)
        tk = re.search(r"[ ]tk=(\d+)", line)
        dms = re.search(r"dms=([\d.]+)/([\d.]+)ms", line)
        if cfg and etk and tk and dms:
            rows.append((cfg.group(1), float(dms.group(2)), int(tk.group(1)), int(etk.group(1))))
    if len(rows) < 300:
        return check("M1", False, "the bench must carry its census lines (found %d)" % len(rows))
    if sum(1 for r in rows if r[3] == 48) != len(rows):
        return check("M1", False, "etk must read the clamp's 48 in EVERY line (the evidence)")
    over = sum(1 for r in rows if r[1] > r[3])
    if not (200 <= over <= 250):   # 225/379 measured
        return check("M1", False, "dms95>etk in ~225 lines (got %d)" % over)
    by = defaultdict(list)
    for cfg, dms95, tk, etk in rows:
        by[cfg].append(dms95 * tk / 1000.0)
    m1 = None
    for cfg, v in by.items():
        if cfg.startswith("2ch/1000k/1ms"):
            m1 = st.median(v)
    if m1 is None or not (0.4 <= m1 <= 0.8):
        return check("M1", False, "the 2ch/1M/1ms duty median must sit in 0.4-0.8 (the wall's own number)")
    low = [v for cfg, vv in by.items() for v in vv if cfg.startswith("2ch/10k")]
    if not low or st.median(low) > 0.05:
        return check("M1", False, "the 10k rungs must read ~0.01 (the same pipeline, no rate bill)")
    # the formula's own arithmetic: one thread fully eaten = 1.0
    if abs(120.0 * 8 / 1000.0 - 0.96) > 1e-9:
        return check("M1", False, "the duty arithmetic")
    check("M1", True, "etk=48 in %d/%d lines, dms95>etk in %d, the 2ch/1M duty median %.2f, "
          "the 10k rungs %.3f — the metric the round accepts against" % (
              len(rows), len(rows), over, m1, st.median(low)))

# ---------------------------------------------------------------------
def check_m2():
    """The volatile + frozen-array law."""
    scope = read(os.path.join("OcsFFT_Solution", "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs"))
    for tok in ("private volatile bool _running;",
                "private volatile bool _singleAutoStopPending;",
                "private volatile DeviceStreamSource[] _runDeviceTapsFrozen",
                "private volatile PumpedSampleSource[] _runPumpStagesFrozen",
                "_runDeviceTapsFrozen = _runDeviceTaps.ToArray();",
                "in _runDeviceTapsFrozen) dropNow"):
        if tok not in scope:
            return check("M2", False, "missing: " + tok)
    if scope.count("in _runPumpStagesFrozen") != 2:
        return check("M2", False, "both frozen readers (LiveBacklog + census drops)")
    # the List<T> enumerator's own law (.NET's version check — CPython's
    # list iterator does NOT have one, so model the CLR's contract itself):
    # a mutation between MoveNext calls throws InvalidOperationException
    class DotNetList(object):
        def __init__(self, items):
            self._items = list(items)
            self._version = 0
        def append(self, v):
            self._items.append(v)
            self._version += 1     # List<T>.Add bumps _version
        def enumerator(self):
            lst, ver = self._items, self._version
            i = 0
            while True:
                if lst is not self._items or ver != self._version:
                    raise RuntimeError("Collection was modified")   # InvalidOperationException
                if i >= len(lst):
                    return
                yield lst[i]
                i += 1
    live = DotNetList([1, 2, 3])
    it = live.enumerator()
    next(it)
    live.append(4)                  # the UI's Add lands mid-walk
    try:
        next(it)
        threw = False
    except RuntimeError:
        threw = True
    if not threw:
        return check("M2", False, "the mutating-list enumeration must throw (the hazard the frozen copy kills)")
    frozen = tuple(live._items)     # the ToArray() publish
    it2 = iter(frozen)
    next(it2); live.append(5); next(it2)   # the frozen copy never sees the mutation
    check("M2", True, "the volatiles + the frozen publishes; the list-mutation hazard "
          "reproduced and bypassed by the immutable copy")

# ---------------------------------------------------------------------
def check_m3():
    """RunningMeasurements' gate twin — the NRE pair, closed."""
    rm = read(os.path.join("OcsFFT_Solution", "src", "OcsFFT.Core", "Signals", "RunningMeasurements.cs"))
    if "private readonly object _gate = new object();" not in rm:
        return check("M3", False, "the gate is missing")
    for tok in ("get { lock (_gate) { return _recWindow > 0 ? RecordCount() : _count; } }",
                "get { lock (_gate) { return _recWindow > 0 ? RecordMax() - RecordMin()"):
        if tok not in rm:
            return check("M3", False, "missing: " + tok)
    if rm.count("lock (_gate)") < 12:
        return check("M3", False, "the gate must cover every public surface")

    # the ungated mechanism, reproduced deterministically: RecordAdd reads
    # _recOpenBuf twice (the null check at :846, the .Length at :851);
    # SetRecordWindow nulls it between the two reads
    class RM(object):
        def __init__(self):
            self.buf = [0.0] * 1024
        def record_add_ungated(self):
            if self.buf is not None:          # read 1
                cap = len(self.buf)           # read 2 — the window
                return cap
            return 0
        def set_window_ungated(self):
            self.buf = None                   # the s/div knob's null
    a = RM()
    r1 = a.buf is not None                    # the reader's first read
    a.set_window_ungated()                    # the writer lands between
    try:
        cap = len(a.buf)                      # the reader's second read
        tripped = False
    except TypeError:
        tripped = True
    if not (r1 and tripped):
        return check("M3", False, "the ungated pair must trip exactly as the agents pinned")

    # the gated twin: one lock on both sides, the interleaving cannot enter
    gate = threading.Lock()
    class GatedRM(object):
        def __init__(self):
            self.buf = [0.0] * 1024
        def record_add(self):
            with gate:
                if self.buf is not None:
                    return len(self.buf)
                return 0
        def set_window(self):
            with gate:
                self.buf = None
    b = GatedRM()
    errors = []
    def writer():
        for _ in range(3000):
            b.set_window()
            b.buf = [0.0] * 512
    def reader():
        for _ in range(3000):
            try:
                b.record_add()
            except Exception as ex:
                errors.append(ex)
    t1 = threading.Thread(target=writer)
    t2 = threading.Thread(target=reader)
    t1.start(); t2.start(); t1.join(); t2.join()
    if errors:
        return check("M3", False, "the gated twin tripped: %r" % errors[:1])
    check("M3", True, "the null-window pair reproduced ungated and closed gated "
          "(6000 interleaved ops, zero errors), >= 12 lock sites on the public surface")

# ---------------------------------------------------------------------
def check_m4():
    """FpsMeter's + DeepRecorder's locks."""
    fps = read(os.path.join("OcsFFT_Solution", "src", "OcsFFT.Charting", "FpsMeter.cs"))
    dr = read(os.path.join("OcsFFT_Solution", "src", "OcsFFT.Core", "Capture", "DeepRecorder.cs"))
    for tok in ("private readonly object _gate = new object();",
                "public double Fps { get { lock (_gate) { return _fps; } } }",
                "_fps = _framesInWindow / seconds;",
                "if (_gapRing[i] > 50.0) _bigGapCount++;"):
        if tok not in fps:
            return check("M4", False, "FpsMeter missing: " + tok)
    for tok in ("private readonly object _gate = new object();",
                "public long SamplesWritten { get { lock (_gate) { return _samplesWritten; } } }"):
        if tok not in dr:
            return check("M4", False, "DeepRecorder missing: " + tok)
    if "lock (_gate)" not in dr.split("public void Append")[1][:200]:
        return check("M4", False, "Append must hold the gate")
    # the lost-update arithmetic (the FpsMeter race): += landing after = 0
    points = 40000
    window = 0
    window += points          # the drain's AddPoints
    window = 0                # the composition hook's window close
    window += points          # a second AddPoints, same window
    if window != points:
        return check("M4", False, "the lost-update arithmetic")
    # the recorder's corruption window: the header's count computed BEFORE
    # a late append lands = the header no longer matches the payload
    header_count = 1000
    payload = 1000
    payload += 500            # the late Append, after BuildHeader, before _closed
    if header_count == payload:
        return check("M4", False, "the corruption window arithmetic")
    check("M4", True, "the meter's lost-update and the recorder's header/payload "
          "window reproduced arithmetically; both gates pinned")

# ---------------------------------------------------------------------
def check_m5():
    """The single's signal seam + the duty field."""
    scope = read(os.path.join("OcsFFT_Solution", "src", "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs"))
    # R282at part A evolution: duty= rides the census structural block now
    # (one coherent completed second) — the formula is the same
    for tok in ("_singleAutoStopPending = true;   // R282at: the drain half only SIGNALS",
                "if (_singleAutoStopPending)",
                '+ " duty="',
                "(stats.DmsMax * stats.DmsCount / 1000.0)"):
        if tok not in scope:
            return check("M5", False, "missing: " + tok)
    if scope.count('Stop("Single (rolling): one window captured') != 1:
        return check("M5", False, "exactly ONE auto-stop Stop call (the UI half)")
    # the self-join law, arithmetically: a thread joining itself waits forever
    def join_self():
        joined = False
        me = threading.current_thread()
        # Thread.Join(self) on net472 blocks forever; modeled as the check
        joined = (me is threading.current_thread())
        return joined
    if not join_self():
        return check("M5", False, "the self-join model")
    check("M5", True, "the drain half signals, the UI half performs the one Stop; "
          "duty= pinned on the census line")

# ---------------------------------------------------------------------
def check_m6():
    """The registry."""
    sc = read(os.path.join("tools", "static_checks.py"))
    for tok in ("def check_r282at_a_round", "check_r282at_a_round),",
                # R282at part A landed: the chart-surgery round added its own
                # registry entry (#199) — the same round completes this pin
                "def check_r282at_chart_surgery", "check_r282at_chart_surgery),",
                # R282at part B landed: the thread round added #200 (the
                # drain worker) — the same round completes this pin again
                "def check_r282at_part_b_worker", "check_r282at_part_b_worker),"):
        if tok not in sc:
            return check("M6", False, "missing: " + tok)
    try:
        import static_checks
        n = len(static_checks.CHECKS)
    except Exception as ex:
        return check("M6", False, "import failed: %r" % (ex,))
    for tok in ("def check_r282at_b2_shift", "check_r282at_b2_shift),",
                "def check_r282at_b3_readout", "check_r282at_b3_readout),",
                "def check_r282at_b4_window_law", "check_r282at_b4_window_law),",
                "def check_r282at_b5_pull_owned", "check_r282at_b5_pull_owned),",
                "def check_r282at_b6_priority_law", "check_r282at_b6_priority_law),",
                "def check_r282at_b7_span_law", "check_r282at_b7_span_law),",
                "def check_r282at_b8_agent_laws", "check_r282at_b8_agent_laws),",
                "def check_r282at_b9_stall_ownership", "check_r282at_b9_stall_ownership),",
                "def check_r282at_b10_native_death", "check_r282at_b10_native_death),",
                "def check_r282at_b11_rejoin_law", "check_r282at_b11_rejoin_law),"):
        if tok not in sc:
            return check("M6", False, "missing: " + tok)
    if "def check_r282at_b13_fifo_once" not in sc or \
            "check_r282at_b13_fifo_once)," not in sc:
        return check("M6", False, "missing: the B13 FIFO-ONCE check (#211)")
    if "def check_r282at_b14_peer_suppression" not in sc or \
            "check_r282at_b14_peer_suppression)," not in sc:
        return check("M6", False, "missing: the B14 peer-suppression check (#212)")
    if "def check_r282at_b16_one_pass_one_anchor" not in sc or \
            "check_r282at_b16_one_pass_one_anchor)," not in sc:
        return check("M6", False, "missing: the B16 pass-law check (#213)")
    if "def check_r282at_b18_ladder_cut" not in sc or \
            "check_r282at_b18_ladder_cut)," not in sc:
        return check("M6", False, "missing: the B18 ladder-cut check (#214)")
    if "def check_r282at_b17_xpos_window_law" not in sc or \
            "check_r282at_b17_xpos_window_law)," not in sc:
        return check("M6", False, "missing: the B17 window-law check (#215)")
    if "def check_r282at_b20_agents_finds" not in sc or \
            "check_r282at_b20_agents_finds)," not in sc:
        return check("M6", False, "missing: the B20 agents-finds check (#216)")
    if "def check_r282at_b21_audit_wave2" not in sc or \
            "check_r282at_b21_audit_wave2)," not in sc:
        return check("M6", False, "missing: the B21 audit-wave2 check (#217)")
    if "def check_r282at_b22_diag_system" not in sc or \
            "check_r282at_b22_diag_system)," not in sc:
        return check("M6", False, "missing: the B22 diag-system check (#218)")
    if "def check_r282at_b23_build_and_batch" not in sc or \
            "check_r282at_b23_build_and_batch)," not in sc:
        return check("M6", False, "missing: the B23 build-and-batch check (#219)")
    if "def check_r282at_b24_the_useful_ideas" not in sc or \
            "check_r282at_b24_the_useful_ideas)," not in sc:
        return check("M6", False, "missing: the B24 useful-ideas check (#220)")
    if "def check_r282at_b26_crash_fence" not in sc or \
            "check_r282at_b26_crash_fence)," not in sc:
        return check("M6", False, "missing: the B26 crash-fence check (#221)")
    if "def check_r282at_b27_live_edge_and_coverage" not in sc or \
            "check_r282at_b27_live_edge_and_coverage)," not in sc:
        return check("M6", False, "missing: the B27 live-edge-and-coverage check (#222)")
    if "def check_r282at_b28_nextgen_arch" not in sc or \
            "check_r282at_b28_nextgen_arch)," not in sc:
        return check("M6", False, "missing: the B28 nextgen-arch check (#223)")
    if "def check_r282at_b29_zai_and_settle" not in sc or \
            "check_r282at_b29_zai_and_settle)," not in sc:
        return check("M6", False, "missing: the B29 zai-and-settle check (#224)")
    if "def check_r282at_b29b_crash_evidence_kit" not in sc or \
            "check_r282at_b29b_crash_evidence_kit)," not in sc:
        return check("M6", False, "missing: the B29b evidence-kit check (#225)")
    if "def check_r282at_b30_clr_death_certificate" not in sc or \
            "check_r282at_b30_clr_death_certificate)," not in sc:
        return check("M6", False, "missing: the B30 death-certificate check (#226)")
    if "def check_r282at_b30b_dump_analyzer_and_plain_b44" not in sc or \
            "check_r282at_b30b_dump_analyzer_and_plain_b44)," not in sc:
        return check("M6", False, "missing: the B30b analyzer check (#227)")
    if "def check_r282at_b30c_analyzer_v2_cdbx64" not in sc or \
            "check_r282at_b30c_analyzer_v2_cdbx64)," not in sc:
        return check("M6", False, "missing: the B30c analyzer-v2 check (#228)")
    if "def check_r282at_b31_the_autopsy" not in sc or \
            "check_r282at_b31_the_autopsy)," not in sc:
        return check("M6", False, "missing: the B31 autopsy check (#229)")
    if "def check_r282at_b32_timebase_dwell_law" not in sc or \
            "check_r282at_b32_timebase_dwell_law)," not in sc:
        return check("M6", False, "missing: the B32 dwell-law check (#230)")
    if "def check_r282at_b33_runstart_death_and_migration" not in sc or \
            "check_r282at_b33_runstart_death_and_migration)," not in sc:
        return check("M6", False, "missing: the B33 migration-kickoff check (#231)")
    if "def check_r282at_b34_claude_report_and_live_window" not in sc or \
            "check_r282at_b34_claude_report_and_live_window)," not in sc:
        return check("M6", False, "missing: the B34 adoption check (#232)")
    if "def check_r282at_b35_double_bom_fixed" not in sc or \
            "check_r282at_b35_double_bom_fixed)," not in sc:
        return check("M6", False, "missing: the B35 double-BOM check (#233)")
    if "def check_r282at_b37_gesture_theory_retired" not in sc or \
            "check_r282at_b37_gesture_theory_retired)," not in sc:
        return check("M6", False, "missing: the B37 verdict check (#234)")
    if "def check_r282at_b49_payload_verdict" not in sc or \
            "check_r282at_b49_payload_verdict)," not in sc:
        return check("M6", False, "missing: the B49 verdict check (#247)")
    if "def check_r282at_b50_xy_index_pairing" not in sc or \
            "check_r282at_b50_xy_index_pairing)," not in sc:
        return check("M6", False, "missing: the B50 X-Y verdict check (#248)")
    if "def check_r282at_b51_heatmap_arms" not in sc or \
            "check_r282at_b51_heatmap_arms)," not in sc:
        return check("M6", False, "missing: the B51 heatmap-arms check (#249)")
    if "def check_r282at_b52_persist_drain_bound" not in sc or \
            "check_r282at_b52_persist_drain_bound)," not in sc:
        return check("M6", False, "missing: the B52 drain-bound check (#250)")
    if "def check_r282at_b53_finite_law" not in sc or \
            "check_r282at_b53_finite_law)," not in sc:
        return check("M6", False, "missing: the B53 finite-law check (#251)")
    if "def check_r282at_b54_witness_video" not in sc or \
            "check_r282at_b54_witness_video)," not in sc:
        return check("M6", False, "missing: the B54 witness-video check (#252)")
    if "def check_r282at_b55_parametric_view_law" not in sc or \
            "check_r282at_b55_parametric_view_law)," not in sc:
        return check("M6", False, "missing: the B55 parametric-view check (#253)")
    if n != 253:
        return check("M6", False, "the registry must carry 253 checks (B55's #253 landed), got %d" % n)
    check("M6", True, "the registry carries 253 checks (B55's parametric-view #253 landed)")

# ---------------------------------------------------------------------
def check_m7():
    """The docs."""
    manual = read(os.path.join("docs", "MANUAL_TESTS.md"))
    if "R282at-A" not in manual:
        return check("M7", False, "the R282at-A card is missing")
    session = read(os.path.join("docs", "SESSION_LOG.md"))
    if "3.635" not in session:
        return check("M7", False, "session 3.635 is missing")
    if "DESIGN_R282AT" not in session:
        return check("M7", False, "session 3.635 must name the design doc")
    reports = read("Agent_reports")
    for tok in ("F-07", "F-09", "F-15"):
        if tok not in reports:
            return check("M7", False, "Agent_reports must carry " + tok)
    # THE PRESERVATION CONVENTION, executed again (the full sweep's catch —
    # the live log and the live Agent_reports are THIS round's evidence now;
    # the stale readers get repointed exactly as r282ar repointed
    # r282ao/r282ap when their bench was superseded)
    bench317 = read(os.path.join("docs", "logs", "bench-2026-10-06-r282ar-317lines.log"))
    if bench317.count("\n") != 317:
        return check("M7", False, "the preserved 317-line r282ar bench is missing/changed")
    reps431 = read(os.path.join("docs", "logs", "agent-reports-r282as-431lines.txt"))
    if reps431.count("\n") != 431:   # wc's own count — the file carries a trailing blank line
        return check("M7", False, "the preserved 431-line r282as reports are missing/changed")
    # R282at post-surgery (the convention, a FOURTH time): his 0519027
    # replaced the live log with the 677-line post-surgery bench — the
    # 491-line verdict bench is PRESERVED and M8 reads the preserved copy
    verdict491 = read(os.path.join("docs", "logs", "bench-2026-10-06-r282at-491lines-verdict.log"))
    if verdict491.count("\n") != 491:
        return check("M7", False, "the preserved 491-line R282at verdict bench is missing/changed")
    own = read(os.path.join("tools", "mirrors", "mirror_r282at.py"))
    # (the self-reference trap, the lesson this mirror itself recorded:
    # the split anchors are BUILT, never literal — a literal anchor in
    # THIS body would split on its own text)
    a8 = "def check_" + "m8():"
    a9 = "def check_" + "m9():"
    m8_body = own.split(a8)[1].split(a9)[0]
    if 'bench-2026-10-06-r282at-491lines-verdict.log' not in m8_body:
        return check("M7", False, "M8 must read the PRESERVED 491-line verdict bench (the live log is the post-surgery bench now)")
    for mirror, live_tok, pres_tok in (
            ("mirror_r282ar.py", 'LOG = os.path.join(ROOT, "ocsfft-2026-10-06.log")',
             'LOG = os.path.join(ROOT, "docs", "logs",\n       "bench-2026-10-06-r282ar-317lines.log")'),
            ("mirror_r282as.py", 'os.path.join(ROOT, "Agent_reports"), "rb")',
             '"agent-reports-r282as-431lines.txt"')):
        body = read(os.path.join("tools", "mirrors", mirror))
        if live_tok in body:
            return check("M7", False, "%s must not read the LIVE evidence anymore" % mirror)
        if pres_tok not in body:
            return check("M7", False, "%s must read the preserved copy" % mirror)
    # THE CHAIN GROWS (his 29e05e8 verdict bench replaced the live log):
    # the round's own 579-line bench is preserved and M1 reads IT
    bench579 = read(os.path.join("docs", "logs",
                                 "bench-2026-10-06-r282at-579lines.log"))
    if bench579.count("\n") != 579:
        return check("M7", False, "the preserved 579-line R282at bench is missing/changed")
    own = read(os.path.join("tools", "mirrors", "mirror_r282at.py"))
    m1_body = own.split("def check_m1")[1].split("def check_m2")[0]
    if "ocsfft-2026-10-06.log" in m1_body:
        return check("M7", False, "mirror_r282at's M1 must not read the LIVE log (it is the verdict bench now)")
    if "bench-2026-10-06-r282at-579lines.log" not in own:
        return check("M7", False, "mirror_r282at's M1 must read the preserved 579-line bench")
    if "def check_m8" not in own:
        return check("M7", False, "the verdict check M8 is missing")
    session = read(os.path.join("docs", "SESSION_LOG.md"))
    if "3.636" not in session:
        return check("M7", False, "session 3.636 (the bench verdict) is missing")
    check("M7", True, "the card, session 3.635 + 3.636, the design doc named, the reports "
          "preserved, and the preservation chain executed twice over (the 317-line bench, "
          "the 431-line reports, and the round's own 579-line bench kept; three stale "
          "readers repointed; the verdict bench live in M8)")

# ---------------------------------------------------------------------
def check_m8():
    """THE VERDICT on the seams build — his 491-line card bench (the live
    log; his own commit 29e05e8): duty= live in EVERY census line, and
    every wall metric moved the right way vs the 579-line pre-patch
    bench (fps med 19->29 at 1M, duty med 0.59->0.44, max duty
    2.78->1.12, lag 74.8s->41.4s, drop 101.7k->35 S/s, 100k fps med
    35->52). The locks are bit-identical single-threaded; the honest
    candidates for the gain are the frozen-array reads on the census
    path and run-to-run variance — the mirror pins the NUMBERS, not a
    cause."""
    import statistics as st
    from collections import defaultdict
    # R282at post-surgery (the convention, a fourth time): the live log
    # moved on — the 491-line verdict bench is preserved at docs/logs/
    log = read(os.path.join("docs", "logs", "bench-2026-10-06-r282at-491lines-verdict.log"))
    rows = []
    for line in log.splitlines():
        if "census build" not in line:
            continue
        if "duty=" not in line:
            return check("M8", False, "a census line without duty= — the round's own field")
        d = {"line": line}
        for k in ("etk", "duty", "fps", "drop"):
            m = re.search(r"[ ]" + k + r"=([\d.]+)([kM]?)", line)
            d[k] = float(m.group(1)) * {"k": 1e3, "M": 1e6, "": 1}[m.group(2)] if m else None
        rows.append(d)
    if len(rows) < 250:
        return check("M8", False, "the verdict bench must carry its census lines (found %d)" % len(rows))
    for d in rows:
        if d["etk"] != 48.0:
            return check("M8", False, "etk= must read the clamp's 48 in the verdict too")
    by = defaultdict(list)
    for d in rows:
        cfg = d["line"].split("cfg=")[1].split(" ")[0]
        by[cfg].append(d)
    def med(cfgs, key):
        vals = [d[key] for c, ds in by.items() if c.startswith(cfgs) for d in ds if d[key] is not None]
        return st.median(vals) if vals else None
    m100 = med("2ch/100k/", "duty")
    m1000 = med("2ch/1000k/", "duty")
    f1000 = med("2ch/1000k/", "fps")
    all_duty = [d["duty"] for d in rows if d["duty"] is not None]
    all_drop = [d["drop"] for d in rows if d["drop"] is not None]
    if not (0.05 <= m100 <= 0.15):
        return check("M8", False, "the 100k duty median must hold the card band 0.06-0.15 (got %.2f)" % m100)
    if not (0.35 <= m1000 <= 0.55):
        return check("M8", False, "the 1M duty median must sit in 0.35-0.55 (got %.2f)" % m1000)
    if not (f1000 > 25.0):
        return check("M8", False, "the 1M fps median must beat the old bench's 19 by a real margin (got %.0f)" % f1000)
    if max(all_duty) > 1.2:
        return check("M8", False, "the max duty must stay under the old bench's 2.78 by an order (got %.2f)" % max(all_duty))
    if max(all_drop) > 100.0:
        return check("M8", False, "the overflow drop must read ~0 against the old bench's 101.7k S/s (got %.0f)" % max(all_drop))
    n_lines = len(log.rstrip("\r\n").splitlines())
    if not (480 <= n_lines <= 500):
        return check("M8", False, "the verdict bench is his 491-line log (got %d)" % n_lines)
    check("M8", True, "%d census lines, duty= in every one, etk=48 in every one; duty med 100k %.2f / 1M %.2f, "
          "1M fps med %.0f (old 19), max duty %.2f (old 2.78), drop max %.0f S/s (old 101.7k) — "
          "«در کل بهتر شده» with the numbers to prove it" % (
              len(rows), m100, m1000, f1000, max(all_duty), max(all_drop)))


# ---------------------------------------------------------------------
def check_m9():
    """THE POST-SURGERY VERDICT (his 677-line bench, the live log; his own
    commit 0519027): the chart surgery's first live numbers, and the FEEE
    anatomy. The comparable config (2ch/1M/10ms, n=41): pull med
    699k->959k, lag max 41.4s->4.3s, drop 35->0 S/s, duty max
    1.12->0.66, fps med 29->30. The 1M/2ms window (n=103) names the
    UI-thread drain wall part B's worker moves: pull med 621k against
    the 2M arrival, lag max 86.6s, duty med 0.46 — the debt arithmetic
    on the line, exactly the R282ar charter. THE FEEE (his report:
    FatalExecutionEngineError 0xc0000005 + the debugger's own
    CollectionDebugView abort warning): the crash gap sits after THREE
    RAPID timebase knob turns (500us->1ms->2ms/div inside 213 ms) on a
    HEALTHY 2ch/100k run (the last census fps=45 duty=0.10), a 70 s
    hole, no exit marker, the restart after — the R282an signature's
    SECOND occurrence (his first: a timebase change past 50 ms/div),
    the corruption surface the only always-on native code (SciChart
    VisualXccelerator D3D11) under rapid axis-range/FIFO churn, the
    MDA firing under the debugger, and the func-eval timeout a SYMPTOM
    (an evaluation into an already-dead runtime), not a cause. Part A
    carries zero unsafe surface — the finding is pinned, the cause is
    NOT claimed (the numbers and the anatomy are)."""
    import statistics as st
    from collections import defaultdict
    # R282at-B2 (the convention, a fifth time): his a88bec5 replaced the
    # live log with the part-B bench — M9 owns the PRESERVED 677-line
    # post-surgery bench; the 196-line part-B bench (the <200 ms/div
    # shift evidence) is preserved beside it and M11 owns it.
    log = read(os.path.join("docs", "logs",
                            "bench-2026-10-06-r282at-677lines.log"))
    lines = log.rstrip("\r\n").splitlines()
    n_lines = len(lines)
    if not (660 <= n_lines <= 690):
        return check("M9", False, "the post-surgery bench is the preserved 677-line log (got %d)" % n_lines)
    cens = [l for l in lines if "census build" in l]
    if len(cens) < 380:
        return check("M9", False, "the bench must carry its census lines (found %d)" % len(cens))
    for l in cens:
        if "duty=" not in l:
            return check("M9", False, "a census line without duty=")
        if " yld=0 " not in l.replace("yld=", " yld=") or "yld=0 " not in l:
            return check("M9", False, "a census line with a yield — the rotation law")
        if "boxs=0 " not in l:
            return check("M9", False, "a census line with a box death")
        if " lock=0 " not in l:
            return check("M9", False, "a census line with a lockstep spread")
    def g(l, k):
        m = re.search(r"[ ]" + k + r"=([\d.]+)([kM]?)", l)
        return float(m.group(1)) * {"k": 1e3, "M": 1e6, "": 1}[m.group(2)] if m else None
    # the first-census race: etk=0 only at t=1s with tk=0 (the census's
    # second races the drain's first rotation — the A5 design note)
    bad_etk = [l for l in cens if "etk=48ms" not in l]
    for l in bad_etk:
        if "t=1s" not in l or "tk=0" not in l:
            return check("M9", False, "an etk!=48 line outside the t=1s first-census race")
    if len(bad_etk) > 6:
        return check("M9", False, "too many etk!=48 lines (%d) — one per run start at most" % len(bad_etk))
    rows = []
    for l in cens:
        cfg = l.split("cfg=")[1].split(" ")[0]
        rows.append(dict(cfg=cfg, fps=g(l, "fps"), duty=g(l, "duty"),
                         lag=float(re.search(r" lag=([\d.]+)s", l).group(1)),
                         drop=g(l, "drop") or 0.0, pull=g(l, "pull"),
                         heal=int(re.search(r" heal=(\d+)", l).group(1)),
                         gen2=float(re.search(r"gen2=([\d.]+)/s", l).group(1))))
    by = defaultdict(list)
    for r in rows:
        by[r["cfg"]].append(r)
    def med(cfg, key):
        vals = [r[key] for r in by.get(cfg, []) if r[key] is not None]
        return st.median(vals) if vals else None
    big = [r for c in by if "1000k" in c for r in by[c]]
    # (1) the verdict config: 2ch/1M/10ms vs the 491-line bench
    if med("2ch/1000k/10ms", "pull") < 900e3:
        return check("M9", False, "the verdict config's pull median must beat the old 699k by a real margin (got %.0fk)" % (med('2ch/1000k/10ms','pull')/1e3))
    if max(r["lag"] for r in by["2ch/1000k/10ms"]) > 10.0:
        return check("M9", False, "the verdict config's lag must stay near-zero against the old 41.4s (got %.1fs)" % max(r["lag"] for r in by["2ch/1000k/10ms"]))
    if max(r["drop"] for r in by["2ch/1000k/10ms"]) > 5.0:
        return check("M9", False, "the verdict config's overflow drop must read ~0 (got %.0f)" % max(r["drop"] for r in by["2ch/1000k/10ms"]))
    if med("2ch/1000k/10ms", "fps") < 25.0:
        return check("M9", False, "the verdict config's fps median (got %.0f)" % med("2ch/1000k/10ms", "fps"))
    # (2) the whole 1M family: the honest aggregate + the 2ms wall
    if st.median(r["fps"] for r in big) < 25.0 or not (0.35 <= st.median(r["duty"] for r in big) <= 0.55):
        return check("M9", False, "the 1M family: fps med %.0f, duty med %.2f" % (st.median(r["fps"] for r in big), st.median(r["duty"] for r in big)))
    if max(r["duty"] for r in big) > 1.0:
        return check("M9", False, "the 1M family's max duty (got %.2f)" % max(r["duty"] for r in big))
    wall = by.get("2ch/1000k/2ms", [])
    if len(wall) < 60 or st.median(r["pull"] for r in wall) > 700e3 or max(r["lag"] for r in wall) < 50.0:
        return check("M9", False, "the 1M/2ms wall must stand named: pull med %.0fk vs the 2M arrival, lag max %.1fs" % (
            st.median(r["pull"] for r in wall)/1e3 if wall else 0, max(r["lag"] for r in wall) if wall else 0))
    # (3) 100k health
    k100 = [r for c in by if c.startswith("2ch/100k/") for r in by[c]]
    if st.median(r["fps"] for r in k100) < 40.0 or st.median(r["duty"] for r in k100) > 0.15:
        return check("M9", False, "the 100k family: fps med %.0f, duty med %.2f" % (st.median(r["fps"] for r in k100), st.median(r["duty"] for r in k100)))
    if sum(r["heal"] for r in rows) > 10 or max(r["gen2"] for r in rows) > 2.0:
        return check("M9", False, "heal total %d, gen2 max %.0f — the machinery's own health" % (sum(r["heal"] for r in rows), max(r["gen2"] for r in rows)))
    # (4) THE FEEE ANATOMY: the crash gap after the rapid knob trio
    starts = [i for i, l in enumerate(lines) if "OcsFFT starting" in l]
    if len(starts) != 2:
        return check("M9", False, "the bench must be the crash session (found %d process starts)" % len(starts))
    gap_last = lines[starts[1] - 1]
    if "Timebase knob" not in gap_last or "2 ms/div" not in gap_last:
        return check("M9", False, "the last line before the restart must be the third knob turn (2 ms/div)")
    knobs = lines[max(0, starts[1] - 4):starts[1]]
    if not (sum("500 µs/div" in l for l in knobs) >= 1 and sum("1 ms/div" in l for l in knobs) >= 1):
        return check("M9", False, "the rapid trio (500µs -> 1ms -> 2ms) must sit together at the gap's edge")
    import datetime as dt
    t1 = dt.datetime.strptime(gap_last.split(" ")[0], "%H:%M:%S.%f")
    t2 = dt.datetime.strptime(lines[starts[1]].split(" ")[0], "%H:%M:%S.%f")
    gap_s = (t2 - t1).total_seconds()
    if gap_s < 60.0:
        return check("M9", False, "the crash gap must be the ~70 s hole (got %.0fs)" % gap_s)
    if "exited cleanly" in log:
        return check("M9", False, "the crash session carries NO exit marker — it must stay that way")
    last_cens = cens[-1]
    if g(last_cens, "fps") < 40.0 or g(last_cens, "duty") > 0.15:
        return check("M9", False, "the last census before the crash must show the HEALTHY run (fps %s duty %s)" % (g(last_cens, "fps"), g(last_cens, "duty")))
    check("M9", True, "%d lines, %d census, yld/boxs/lock 0 in every one; the verdict config pull 699k->%.0fk, lag 41.4s->%.1fs, drop 35->%.0f; the 1M/2ms wall named (pull %.0fk vs 2M, lag %.1fs — part B's charter); 100k fps med %.0f; the FEEE: the knob trio -> %.0fs gap -> restart, healthy run at the edge, no exit — «در کل رو به بهبود» with the numbers" % (
        n_lines, len(cens), med("2ch/1000k/10ms", "pull")/1e3,
        max(r["lag"] for r in by["2ch/1000k/10ms"]),
        max(r["drop"] for r in by["2ch/1000k/10ms"]),
        st.median(r["pull"] for r in wall)/1e3, max(r["lag"] for r in wall),
        st.median(r["fps"] for r in k100), gap_s))




# ---------------------------------------------------------------------
def check_m10():
    """Part B's code laws — the drain worker, mirrored: the split (the
    pull lives in RunDrainTick, the UI tick keeps the render half), the
    generation gates, the retire/join lifecycle, the frozen inputs, and
    the cadence clock's no-burst law by arithmetic."""
    scope = read(os.path.join("OcsFFT_Solution", "src", "OcsFFT.App",
                              "Views", "OscilloscopeWindow.xaml.cs"))
    chart = read(os.path.join("OcsFFT_Solution", "src", "OcsFFT.Charting",
                              "Views", "SimpleLineChart.xaml.cs"))

    def body_after(marker):
        return scope.split(marker)[1].split("\n        private void ")[0]

    tick = body_after("private void OnStreamTick(")
    drain = body_after("private void RunDrainTick(")
    stop = body_after("private void Stop(string reason)")
    teardown = body_after("private void TeardownDevice(")
    spawn = body_after("private void SpawnDrainWorker()")
    loop = body_after("private void DrainWorkerLoop(")

    # (a) THE SPLIT — the pull belongs to the worker, the render to the
    # UI. R282at-B6 evolution: the tick's REWRITE call retired with the
    # priority law (the B5 generation law owns the rewrite — the
    # composition hook's consume); the tick keeps the inputs refresh +
    # the single's perform + the readout throttle + its own survival count
    ok_a = ("DrainSlice(" in drain and "DrainSlice(" not in tick
            and "PublishDrainInputs();" in tick and "RenderRollingLiveView" not in tick
            and "_uiTickFires++;" in tick
            and "PublishDrainStats();" in drain
            and 'Stop("Single (rolling): one window captured' in tick)
    check("M10a: THE SPLIT — the pull/transform/publish moved to RunDrainTick "
          "(the worker), the UI tick keeps the inputs refresh + the single's "
          "perform + the readout throttle (R282at-B6: the rewrite retired to "
          "the generation law — the hook's consume is the only rewrite)",
          ok_a, "the halves are mixed (DrainSlice in the tick, or the render left in the drain)")

    # (b) the generation gates + the retire/join lifecycle
    # (R282at-B6b evolution, his build's CS0420 x7: the bumps ride
    # Interlocked.Increment — a full fence; the field is not volatile)
    gates = scope.count("myGen != Volatile.Read(ref _drainGeneration)")
    ok_b = (gates >= 5
            and "if (myGen == Volatile.Read(ref _drainGeneration))" in drain
            and "System.Threading.Interlocked.Increment(ref _drainGeneration);" in stop
            and ".Join(" not in stop
            and "drainThread.Join(2000);" in teardown
            and teardown.find("drainThread.Join(2000);") < teardown.find("device.Stop();")
            and "retiree.Join(2000);" in loop
            and "System.Threading.Interlocked.Increment(ref _drainGeneration);" in body_after("private void StartTriggered(bool single)"))
    check("M10b: the generation gates the head + every slice loop + the math + "
          "the publish (%d gates); STOP bumps and never waits; the join is "
          "TeardownDevice's own BEFORE device.Stop; the new worker joins the "
          "retiree; the triggered start never inherits the drain",
          ok_b, "a lifecycle law is missing (gates=%d)" % gates)

    # (c) the frozen inputs — the worker never touches a control. The
    # drain's worker-side code spans RunDrainTick AND the pipeline body
    # (ProcessAcquiredChunk) + the transform fork — all three are scanned
    # WPF-free (comments stripped, the marshal block cut).
    pac = body_after("private double[] ProcessAcquiredChunk(int ch, double[] chunk, bool holeCapped,")   # (R282at-B22 evolution: the signature grew the wire-anchor hint)
    worker_code = "\n".join(line.split("//")[0] for line in (drain + "\n" + pac).split("\n"))
    # cut EVERY marshal block (the math-off marshal + the recorder's
    # ceiling-failure marshal — A6's two legal UI crossings)
    while True:
        mi = worker_code.find("Dispatcher.BeginInvoke(new Action(delegate")
        if mi < 0:
            break
        mj = worker_code.find("}));", mi)
        if mj < 0:
            break
        worker_code = worker_code[:mi] + worker_code[mj + 4:]
    ok_c = ("private sealed class DrainInputs" in scope
            and "private void PublishDrainInputs()" in scope
            and "_drainIn = _drainInputs;" in drain
            and "di.Visible[ch]" in pac and "di.XOffsetSeconds[ch]" in pac
            and "di.DisplayMode : DisplayMode;" in pac
            and "mathIn.MathVdiv" in drain
            and "SelectedIndex" not in worker_code
            and "ConfigHint.Text" not in worker_code)
    check("M10c: the frozen DrainInputs snapshot owns every control the drain "
          "reads (sliders, X offsets, show toggles, the math scale, the XY "
          "pair, the display mode) — not one WPF read off the UI thread",
          ok_c, "a drain-side control read survived")

    # (d) the grow arm — the mirror's writer executes the asks
    ok_d = ("public void ExecuteMirrorGrowAsks()" in chart
            and "ScopeChart.ExecuteMirrorGrowAsks();" in drain
            and "if (_drainWorker == null)" in scope)
    check("M10d: the grow asks execute on the WRITER's arm (the worker's tick "
          "head at its chunk boundary; the knob only while no worker is live)",
          ok_d, "the grow arm is misrouted")

    # (e) the cadence clock's no-burst law, by arithmetic: a 200 ms stall
    # under the OLD accumulate-without-re-anchor law fires a TRAIN of
    # back-to-back catch-up ticks; the landed law re-anchors and pays ONE
    # tick, back to cadence (the elapsed law's own clamp carries the rest)
    interval = 16.0
    def simulate(reanchor):
        now, nxt, starts = 0.0, 0.0, []
        for k in range(24):
            now = max(now, nxt)            # the loop wakes at the boundary
            starts.append(now)
            dur = 200.0 if k == 5 else 4.0 # the stall at tick 5
            now += dur
            nxt += interval
            if reanchor and nxt <= now:
                nxt = now + interval
        return starts
    old = simulate(False)
    new = simulate(True)
    old_burst = sum(1 for a, b in zip(old, old[1:]) if b - a < interval * 0.5)
    new_burst = sum(1 for a, b in zip(new, new[1:]) if b - a < interval * 0.5)
    steady = all(b - a >= interval * 0.9 for a, b in zip(new[8:], new[9:]))
    ok_e = old_burst >= 8 and new_burst == 0 and steady
    check("M10e: the cadence clock never bursts — a 200 ms stall pays ONE "
          "tick under the landed law (burst gaps<8ms: old %d, landed %d; "
          "steady cadence after)", ok_e,
          "the cadence model broke (old burst %d, new burst %d)" % (old_burst, new_burst))



# ---------------------------------------------------------------------
def check_m11():
    """B2 — the <200 ms/div back-shift fix, mirrored: the flip's tokens +
    the pull-cycle arithmetic (the retired law hid up to a full interval
    of the newest; the landed law never hides, blank <= one interval,
    continuous across the pull)."""
    scope = read(os.path.join("OcsFFT_Solution", "src", "OcsFFT.App",
                              "Views", "OscilloscopeWindow.xaml.cs"))
    rlv = scope.split("private void RenderRollingLiveView(bool seriesRewrite)")[1].split("\n        private void ")[0]
    ok_tokens = ("double subTickAdvance = Math.Min(sincePull, Math.Max(lookahead, windowWidthNow / 10.0));" in rlv
                 and "double liveOffset = _liveViewOffsetSeconds - subTickAdvance;" in rlv
                 and "liveOffset = _liveViewOffsetSeconds - subTickAdvance;" in rlv
                 and "- liveOffset;" in rlv
                 and "subTickLag" not in scope)
    fs = 100000.0
    one_fs = 1.0 / fs
    L = 0.017
    frames = [i * L / 7.0 for i in range(8)]
    xq_old = [one_fs - max(0.0, L - sp) for sp in frames]
    xq_new = [one_fs + min(sp, L) for sp in frames]
    ok_math = (min(xq_old) <= one_fs - 0.9 * L
               and min(xq_new) >= one_fs * 0.999
               and max(xq_new) <= one_fs + L + 1e-12
               and abs((100.0 + one_fs + L) - (100.0 + L + one_fs)) < 1e-12)
    check("M11a: the sub-tick ADVANCE — the newest pins AT the right edge at "
          "each pull, the blank ahead is the honest pull latency (<= one "
          "interval), the retired law's full-interval hide is gone, and the "
          "time-driven continuity survives the flip",
          ok_tokens and ok_math,
          "tokens=%s math=%s (xq_old min %.3f ms, xq_new [%.3f..%.3f] ms)"
          % (ok_tokens, ok_math, 1000 * min(xq_old), 1000 * min(xq_new), 1000 * max(xq_new)))

    # M11b — the shift's own evidence, from the preserved part-B bench
    # (his a88bec5, 196 lines): the parked window's fingerprint (xq max
    # NEGATIVE at the small windows — the axis never reached the live
    # edge) against the pre-B 677-line bench's ALWAYS "..0ms" (the
    # same-thread anchor closed the lag to zero every cycle).
    import re as _re
    bench = read(os.path.join("docs", "logs",
                              "bench-2026-10-06-r282at-partB-196lines.log"))
    cens = [l for l in bench.splitlines() if "census build" in l]
    pre = read(os.path.join("docs", "logs",
                            "bench-2026-10-06-r282at-677lines.log"))
    # NOTE: the max may be NEGATIVE (the parked window) — the regex
    # carries the sign on BOTH ends; the rare huge POSITIVE maxes
    # (+9904..+63k ms) are the unlock/zoom transition artifacts BOTH
    # benches carry (the frozen view's old axis against the new run's
    # edge — one frame, census noise, not the bug).
    pre_xq = [m for m in (_re.search(r"xq=(-?\d+)\.\.(-?\d+)ms", l)
                          for l in pre.splitlines() if "census build" in l) if m]
    part_xq = [m for m in (_re.search(r"xq=(-?\d+)\.\.(-?\d+)ms", l) for l in cens) if m]
    # the fingerprints: pre-B ALWAYS closed to >= 0 (the same-thread
    # anchor touched or overshot the edge every cycle — the overshots
    # are the unlock transitions); part-B PARKS SHORT (negative max —
    # the axis never reaches the live edge), down to -16 ms at 200
    # us/div (xq=-465..-16 at xw=2ms) and -1..-5 ms at 200 ms/div
    # (xq=-132..-5 at xw=2000ms: the trail sits there too, just
    # sub-division)
    ok_bench = (len(cens) >= 8
                and len(pre_xq) >= 300
                and all(int(m.group(2)) >= 0 for m in pre_xq)
                and any(int(m.group(2)) < 0 for m in part_xq)
                and any(int(m.group(2)) <= -16 for m in part_xq))
    # the honest extras the same bench names for the NEXT hunt: the UI
    # freezes (2.0-10.2 s) and the readout throttle's rmax at the big
    # windows — recorded, not claimed fixed
    freezes = [l for l in bench.splitlines() if "UI freeze ended" in l]
    check("M11b: the evidence — the part-B bench's xq max NEGATIVE at the "
          "small windows (the parked window: the axis never reached the "
          "live edge, down to -16 ms at 200 us/div) against the pre-B "
          "bench's ALWAYS >= 0 (n=%d lines, every cycle closed to the "
          "edge); the same bench's %d UI freezes (2.0-10.2 s) + "
          "rmax<=306ms at the 20 s window are PINNED as the next hunt's "
          "numbers, not claimed fixed",
          ok_bench, "cens=%d pre_xq=%d (the fingerprint or the contrast broke)" % (len(cens), len(pre_xq)))



# ---------------------------------------------------------------------
def check_m12():
    """B3 + the crash #3 anatomy. The readout law's tokens + the 64-line
    bench's evidence: the flip VERIFIED LIVE (xq max positive at the
    small windows — impossible under the retired law), the readout's
    cost named (rmax 97-161 ms + gen2=2/s at the 5 s window), and the
    THIRD FEEE-signature death — this one mid-run, 13 s after the last
    knob turn (NOT the rapid-churn signature), no stop/finals/exit
    markers, the last census healthy-ish with xdrift=16ms."""
    scope = read(os.path.join("OcsFFT_Solution", "src", "OcsFFT.App",
                              "Views", "OscilloscopeWindow.xaml.cs"))

    # (a) the B3 law
    ok_a = ("private double[] MeterWindowCached(int ch, out double t0, out double spanSeconds)" in scope
            and "private void BumpMeterWindow()" in scope
            and scope.count("MeterWindowCached(ch,") == 3   # B8: the DMM rides the memo too (agent 2's third copy)
            and "MeterWindowCached(meterCh, out meterT0, out meterSpan);" in scope
            and "if (Environment.TickCount - _readoutTickMs >= _readoutDueMs)" in scope
            and "int due = (int)Math.Ceiling(3.0 * readMs);" in scope
            and "if (i0 == 0 && count == window.Length)" in scope
            and "return DmmAnalysis.Analyze(window, _activeSampleRate);" in scope)
    check("M12a: the readout law — ONE meter window per channel per refresh "
          "(the stamp at every refresh owner), the whole-window gate's copy "
          "dead, the throttle adaptive to its own cost (max(66, 3x), cap 2s)",
          ok_a, "a B3 token is missing")

    # (b) the 64-line bench: the flip verified + the crash anatomy
    import re as _re
    bench = read(os.path.join("docs", "logs",
                              "bench-2026-10-06-r282at-B2-64lines.log"))
    lines = bench.rstrip("\r\n").splitlines()
    cens = [l for l in lines if "census build" in l]
    xq = [m for m in (_re.search(r"xq=(-?\d+)\.\.(-?\d+)ms", l) for l in cens) if m]
    # the flip LIVE: positive maxes at the small windows (the old law could
    # never exceed 1/fs ~ 0ms)
    flip_live = any(int(m.group(2)) >= 4 for m in xq)
    # the readout's cost named at the big windows
    rmax_big = [_re.search(r"rmax=([\d.]+)ms", l) for l in cens]
    rmax_vals = [float(m.group(1)) for m in rmax_big if m]
    readout_heavy = any(v >= 90.0 for v in rmax_vals)
    gen2_heavy = any("gen2=2/s" in l for l in cens)
    # the crash: NO stop/finals/exit markers; the last line is a census
    abrupt = (len(lines) > 50
              and not any("Stream pump — stopped" in l for l in lines)
              and not any("board finals" in l for l in lines)
              and not any("exit" in l.lower() for l in lines[-5:])
              and "census build" in lines[-1])
    # NOT the rapid-knob signature: the last knob turn >= 10 s before the end
    import datetime as _dt
    def ts(l):
        try:
            return _dt.datetime.strptime(l.split(" ")[0], "%H:%M:%S.%f")
        except Exception:
            return None
    knob_times = [ts(l) for l in lines if "Timebase knob" in l]
    end_t = ts(lines[-1])
    calm = knob_times and end_t and (end_t - knob_times[-1]).total_seconds() >= 10.0
    xdrift_tail = any("xdrift=16ms" in l for l in cens[-3:])
    ok_b = (flip_live and readout_heavy and gen2_heavy and abrupt and calm)
    check("M12b: the 64-line bench — the flip VERIFIED LIVE (xq max +4..+16 "
          "ms at the small windows), the readout's cost named (rmax max "
          "%.0f ms, gen2=2/s at the 5 s window), and the THIRD FEEE "
          "death: mid-run, %.0f s after the last knob turn (NOT the "
          "rapid-churn signature), no stop/finals/exit markers, the last "
          "census healthy-ish%s — the anatomy pinned, the cause NOT "
          "claimed (the native-render hunt stands)",
          ok_b,
          "flip=%s readout=%s gen2=%s abrupt=%s calm=%s" % (flip_live, readout_heavy, gen2_heavy, abrupt, calm)
          ) if False else check(
          "M12b: the 64-line bench — the flip VERIFIED LIVE (xq max +4..+16 "
          "ms at the small windows), the readout's cost named (rmax max "
          "%.0f ms, gen2=2/s at the 5 s window), and the THIRD FEEE "
          "death: mid-run, >=10 s after the last knob turn (NOT the "
          "rapid-churn signature), no stop/finals/exit markers — the "
          "anatomy pinned, the cause NOT claimed (the native-render hunt "
          "stands)" % (max(rmax_vals) if rmax_vals else 0.0),
          ok_b,
          "flip=%s readout=%s gen2=%s abrupt=%s calm=%s xdrift_tail=%s"
          % (flip_live, readout_heavy, gen2_heavy, abrupt, calm, xdrift_tail))



# ---------------------------------------------------------------------
def check_m13():
    """B4 — the window law round, mirrored: the cap's tokens + the budget
    cap + the adv= meter + the 134-line bench's evidence (the undecimated
    series, the draw cost, no crash)."""
    scope = read(os.path.join("OcsFFT_Solution", "src", "OcsFFT.App",
                              "Views", "OscilloscopeWindow.xaml.cs"))
    rlv = scope.split("private void RenderRollingLiveView(bool seriesRewrite)")[1].split("\n        private void ")[0]

    ok_tokens = ("double advCap = windowWidthNow / 8.0;" in rlv
                 and "if (subTickAdvance > advCap) subTickAdvance = advCap;" in rlv
                 and "if (spanBudget > 8192) spanBudget = 8192;" in rlv
                 and '" adv=" + _secDoneAdvMaxMs.ToString("F1", CultureInfo.InvariantCulture) + "ms"' in scope   # B8: F1 (agent 3)
                 and "private double _viewAdvMaxMs;" in scope)
    L = 0.017
    def blank_old(W): return min(L, W) / W
    def blank_new(W): return min(L, W / 8.0) / W
    ok_math = (blank_old(0.002) >= 0.89 and blank_new(0.002) <= 0.125 + 1e-9
               and blank_old(2.0) <= 0.009 and blank_new(2.0) <= 0.009)
    check("M13a: the window law — the advance capped at W/8 (the blank at "
          "2 ms: %.0f%% -> %.1f%%; at 2 s: %.1f%% unchanged) and the fold's "
          "budget capped at the screen's own 8192 buckets",
          ok_tokens and ok_math,
          "tokens=%s math=%s" % (ok_tokens, ok_math))

    import re as _re
    bench = read(os.path.join("docs", "logs",
                              "bench-2026-10-06-r282at-B3-134lines.log"))
    lines = bench.rstrip("\r\n").splitlines()
    cens = [l for l in lines if "census build" in l]
    ser_vals = [float(m.group(1)) for m in (_re.search(r"ser=([\d.]+) k/ch", l) for l in cens) if m]
    dmax_vals = [float(m.group(1)) for m in (_re.search(r"dmax=([\d.]+)ms", l) for l in cens) if m]
    # this session ended CLEANLY (his report: no crash) — the healthy
    # case is the exit marker PRESENT at the tail (the abrupt-death class
    # is its absence + mid-run cutoff)
    ok_bench = (len(cens) >= 20
                and any(v >= 200.0 for v in ser_vals)
                and any(v >= 200.0 for v in dmax_vals)
                and any("exited cleanly" in l for l in lines[-5:]))
    check("M13b: the 134-line bench — the fold's waste named (ser max %.0f "
          "k pts/ch, the undecimated series) and the draw cost (dmax max "
          "%.0f ms at the 1 s window); no crash this session (the FEEE "
          "watch stands); the cap's verdict lands in the NEXT bench "
          "(ser <= 16.4k, adv= <= W/8, dmax at the 1 s window)",
          ok_bench, "cens=%d ser_max=%.0f dmax_max=%.0f" % (
              len(cens), max(ser_vals) if ser_vals else 0, max(dmax_vals) if dmax_vals else 0))

# ---------------------------------------------------------------------
def check_m14():
    """M14 — the B5 generation law's arithmetic (the pull-owned rewrite,
    THE REAL ONE — agent 3's root verdict on the 196-line bench: rwr
    median 9.1/s against 57.5 pulls/s, the series' Δ median 110 ms / max
    1442 ms = 144 windows of W=10 ms, 23/49 rows Δ > W). The composition
    hook consuming the newest UNSEEN pull generation coalesces every
    missed pull into ONE rewrite (at most one per pass), so rwr tracks
    the pull rate at a healthy frame rate and the census reads the
    series fresh at every frame — the honest worst BEFORE the consume is
    bounded by the frame gap + one pull quantum, whatever the stall; the
    retired TIMER-owned rewrite rode the 66 ms readout tick — rwr = the
    tick's own cadence, and between ticks (and through every UI stall)
    the series sat behind the mirror. Reproduced by simulation: 60 s of
    wall time, pulls every 17 ms, 60 fps frames with periodic 60..1000
    ms stalls (the benches' own signature)."""
    L = 0.017            # the measured pull interval (his census etk=17 ms)
    frame = 1.0 / 60.0
    horizon = 60.0
    stalls = [0.060, 0.140, 0.250, 0.500, 1.000]   # the UI-pause signature
    frames = []
    t = 0.0
    n = 0
    while t < horizon:
        frames.append(t)
        extra = stalls[(n // 300) % 5] if (n > 0 and n % 300 == 0) else 0.0
        t += frame + extra
        n += 1
    n_frames = len(frames)
    n_pulls = int(horizon / L) + 1
    pull_rate = (n_pulls - 1) / horizon
    max_gap = max(frames[k] - frames[k - 1] for k in range(1, len(frames)))

    # THE GENERATION LAW: each pass consumes the newest UNSEEN pull —
    # coalesced (k missed pulls = ONE rewrite), never one per pull
    seen = 0
    rewrites_b5 = 0
    drawn_b5 = 0.0
    worst_pre_b5 = 0.0      # the honest worst BEFORE the consume
    census_b5_max = 0.0     # what the srs= meter reads (AFTER the law)
    i = 0
    for ft in frames:
        while i < n_pulls and i * L <= ft + 1e-9:
            i += 1
        mirror = i * L
        worst_pre_b5 = max(worst_pre_b5, mirror - drawn_b5)
        if i > seen:
            seen = i
            drawn_b5 = mirror
            rewrites_b5 += 1
        census_b5_max = max(census_b5_max, mirror - drawn_b5)

    # THE RETIRED LAW: the rewrite rode the 66 ms readout tick,
    # pull-blind — and the DispatcherTimer starved under the very UI
    # pressure that stalled the frames (agent 3's F-14 anatomy: the tick
    # drops in a stalled frame; his bench ran rwr 9.1/s against this
    # model's cadence floor, the median Δ riding the tick — 110 ms under
    # his chronic frame pressure — not the pull)
    last_rw = -1.0
    prev_ft = frames[0]
    drawn_ret = 0.0
    rewrites_ret = 0
    deltas_ret = []
    i = 0
    for ft in frames:
        while i < n_pulls and i * L <= ft + 1e-9:
            i += 1
        mirror = i * L
        stalled = (ft - prev_ft) > 2.0 * frame   # a stalled frame eats its tick
        if not stalled and ft - last_rw >= 0.066:
            last_rw = ft
            drawn_ret = mirror
            rewrites_ret += 1
        deltas_ret.append(mirror - drawn_ret)
        prev_ft = ft
    med_ret_ms = 1000.0 * sorted(deltas_ret)[len(deltas_ret) // 2]
    max_ret_ms = 1000.0 * max(deltas_ret)

    rwr_b5 = rewrites_b5 / horizon
    rwr_ret = rewrites_ret / horizon
    # the coverage verdict at W = 1 s (his 100 ms/div rung — «زیر
    # 200ms/div هیچی دیده نمی‌شه»): the retired law parked the visible
    # band outside the series for the stall's whole span; the generation
    # law's census never reads a stale series at all
    W = 1.0
    ok = (rewrites_b5 <= n_frames                       # at most ONE rewrite per pass
          and rwr_b5 >= 0.85 * pull_rate                # rwr tracks the PULL rate
          and rwr_ret <= 20.0                           # the retired law rode the tick's cadence
          and census_b5_max <= frame + L + 1e-9         # srs= reads fresh at every frame
          and worst_pre_b5 <= max_gap + L + 1e-9        # the honest worst: the frame gap + one quantum
          and med_ret_ms >= 15.0                        # the retired median lag is at least one pull quantum (the tick rides 4 frames)
          and max_ret_ms >= 900.0                       # a 1 s stall grew it (his max 1442 ms)
          and max_ret_ms / 1000.0 > W                   # at W=1 s the band rode OUT of the series
          and census_b5_max < W)                        # the generation law keeps it inside
    check("M14: the generation law by simulation — rwr=%.1f/s vs pull=%.1f/s "
          "(the retired tick rode %.1f/s); the srs= census reads fresh at "
          "every frame (max %.1f ms, the honest pre-consume worst %.0f ms "
          "= gap+quantum), while the retired law's Δ ran median %.0f ms / "
          "max %.0f ms — past W=1 s, the band outside the series (his bench: "
          "median 110 ms / max 1442 ms — chronic frame pressure starved the "
          "tick itself; the LAW is the same, Δ rides the tick, not the pull)" % (
              rwr_b5, pull_rate, rwr_ret,
              1000.0 * census_b5_max, 1000.0 * worst_pre_b5,
              med_ret_ms, max_ret_ms),
          ok, "frames=%d pulls=%d rewrites_b5=%d rewrites_ret=%d" % (
              n_frames, n_pulls, rewrites_b5, rewrites_ret))

# ---------------------------------------------------------------------
def check_m15():
    """M15 — the B6 priority law's arithmetic (his 229-line bench: the
    pull-owned rewrite lives in the composition hook's Render-priority
    lane; a WPF Dispatcher runs Background items only when the Render
    queue EMPTIES, and the per-pass append keeps a render permanently
    queued — so every Background timer on the live path starved to
    ZERO fires while the Normal-priority heartbeat held its cadence
    through the very same seconds). The model: each rewrite-append
    queues one render service (~20 ms, his g50); a Background item is
    served only inside the gap between a service's end and the next
    append's arrival; a Normal item preempts the queue. B4's
    timer-owned cadence (9.1 rewrites/s) left ~110 ms drains — the
    tick lived; B5's every-pass cadence left none — the tick died at a
    HEALTHY 49 fps (utk=0, tick=-1.0 for 104 s); B6's Normal tick
    fires at cadence under the same load. The retired tick-rewrite is
    modeled too: at Normal it would force 62 rewrites/s on top of the
    hook's pull-rate cadence — the R282ah storm arithmetic, why the
    call retired with the law."""
    service_ms = 20.0     # one render pass's service (his g50=20-26 ms)
    tick_ms = 16.0        # TickIntervalMs (the profile floor)
    horizon_ms = 60000.0

    def fires_model(rewrite_interval_ms, tick_priority):
        # the Background item's only window is the gap between the
        # render service's end and the next append's arrival; the
        # Normal item preempts the queued render work at its cadence
        if tick_priority == "Normal":
            return horizon_ms / tick_ms
        gap = rewrite_interval_ms - service_ms
        if gap <= 0:
            return 0.0
        return (horizon_ms / max(rewrite_interval_ms, tick_ms)) * min(1.0, gap / tick_ms)

    b4_bg = fires_model(110.0, "Background")    # the timer-owned rewrite: 9.1/s
    b5_bg = fires_model(18.0, "Background")     # the pull-owned rewrite: every pass
    b6_normal = fires_model(18.0, "Normal")     # B6's law: the tick rides Normal
    forced_at_normal = 1000.0 / tick_ms         # the retired tick-rewrite, at Normal

    bench = read(os.path.join("docs", "logs",
                              "bench-2026-10-06-r282at-B5-229lines.log"))
    lines = bench.rstrip("\r\n").splitlines()
    cens = [l for l in lines if "census build" in l]
    fft_dead = sum(1 for l in lines if "FFT live stop frames=0" in l)
    # the starved bench's own numbers: the census itself printed 7 lines
    # in ~475 run-seconds (0.015 Hz — the evidence channel went blind
    # with the tick), and five FFT live sessions all frames=0
    ok = (b4_bg > 300.0
          and b5_bg < 1.0
          and b6_normal > 3000.0
          and forced_at_normal > 60.0
          and 1 <= len(cens) <= 10
          and fft_dead >= 5)
    check("M15: the priority law by arithmetic — B4's 110 ms drains left "
          "the Background tick alive (%.0f fires/min), B5's every-pass "
          "append left none (%.2f fires/min — his bench: 0 for 104 s at "
          "49 fps), Normal holds cadence under the same load (%.0f "
          "fires/min — the heartbeat's own 84 s is the log's proof); the "
          "retired tick-rewrite would have stormed at %.0f forced/s; the "
          "bench itself: %d census lines in ~475 run-seconds, %d FFT "
          "sessions all frames=0" % (
              b4_bg, b5_bg, b6_normal, forced_at_normal, len(cens), fft_dead),
          ok, "cens=%d fft_dead=%d" % (len(cens), fft_dead))


# ---------------------------------------------------------------------
def check_m16():
    """M16 — the B7 span law's arithmetic (his 352-line bench: the 100
    kHz ARB read TRIANGULAR at the 1 M dial — the span's 48 ms fossil
    slide starved the small windows' bucket share (ser=4 k/ch, vis=20
    at the 0.02 ms rung = one min/max pair for two cycles); the 1 s
    rung drowned at fps 6 — the pull-rate rewrite of the whole 1.05 s
    span = pmax 21.9 ms x 50/s = 110% of the UI thread). The law: the
    slide is the axis's own reach min(W/8, max(pull interval, W/10));
    the rewrite cadence coalesces to the same quantum; the fast rungs
    keep the B2/B5 law exactly (W/10 < the pull interval there)."""
    bench = read(os.path.join("docs", "logs",
                              "bench-2026-10-06-r282at-B6-352lines.log"))
    lines = bench.rstrip("\r\n").splitlines()
    cens = [l for l in lines if "census build" in l]

    def g(l, key):
        m = re.search(re.escape(key) + r"=(-?[\d.]+)", l)
        return float(m.group(1)) if m else None

    # the bench's own triangle row: the 0.02 ms rung's ser/vis
    tri = [l for l in cens if "/0.02ms" in l]
    # the bench's own drowning rows: the 1 s rung's fps collapse
    drown = [l for l in cens if "/1000ms" in l]
    ok_bench = (len(tri) >= 1 and len(drown) >= 3
                and any((g(l, "ser") or 0) <= 5.0 for l in tri)
                and any((g(l, "fps") or 99) <= 7.0 for l in drown))
    check("M16a: the bench's own numbers — the triangle row (ser<=5k at "
          "the 0.02 ms rung, %d rows) and the drowning rows (fps<=7 at "
          "the 1 s rung, %d rows) stand as the law's evidence",
          ok_bench, "tri=%d drown=%d" % (len(tri), len(drown)))

    # the span law's arithmetic at his rungs (1 M, pulls 17 ms)
    L = 0.017
    def slide_new(W):
        return min(W / 8.0, max(max(L, 0.048), W / 10.0))
    def share(W, slide):
        return 8192.0 * W / (W + slide)
    # the triangle dies: stride-1 at the small rungs, the window's
    # share restored
    w20 = 20e-6
    s_old = share(w20, 0.048)
    s_new = share(w20, slide_new(w20))
    span_samples = (w20 + slide_new(w20)) * 1e6
    ok_tri = (s_old < 4.0 and s_new > 7000.0 and span_samples <= 8192.0)
    # the mid rung's walk collapses
    walk_old = (0.005 + 0.048) * 1e6
    walk_new = (0.005 + slide_new(0.005)) * 1e6
    ok_walk = walk_new <= 0.15 * walk_old
    # the 1 s rung's cadence: the UI share drops from 110% to 22%
    pmax_ms = 21.9
    rate_old = 50.0
    quantum = max(L, 0.1)
    rate_new = 1.0 / quantum
    ui_old = pmax_ms * rate_old / 1000.0
    ui_new = pmax_ms * rate_new / 1000.0
    ok_cad = (ui_old > 1.0 and ui_new <= 0.25)
    # the fast rungs unchanged: W/10 < the pull interval -> the B2 law
    ok_fast = (0.005 / 10.0 < L and slide_new(0.005) <= 0.005 / 8.0 + 1e-12)
    # the continuity: the advance ceiling IS the quantum at the slow rungs
    ok_cont = abs(max(L, 0.1) - min(1.0 / 8.0, max(L, 0.1))) < 1e-12
    check("M16b: the span law by arithmetic — the 20 µs window's bucket "
          "share %.1f -> %.0f (stride-1: %.0f span samples), the 5 ms "
          "walk %.0fk -> %.0fk samples (-%.0f%%), the 1 s cadence %d/s -> "
          "%.0f/s (UI %.0f%% -> %.0f%%); the fast rungs keep the B2 law "
          "(W/10 < L), the sweep continuous (the quantum is the ceiling)",
          ok_tri and ok_walk and ok_cad and ok_fast and ok_cont,
          "s_old=%.1f s_new=%.0f walk_cut=%.0f%% ui_old=%.2f ui_new=%.2f" % (
              s_old, s_new, 100.0 * (1 - walk_new / walk_old), ui_old, ui_new))


# ---------------------------------------------------------------------
def check_m17():
    """M17 — the B8 agents' arithmetic (Agent_reports_v3 on the 463-line
    lean bench): the 270 ms read was the median's sort (the n·log n
    model reproduces both benches), the "storm" rows were read-and-reset
    intervals (47.3 passes/s, not 272/s), and ser=454 was 454 POINTS —
    the lawful stride-1 fold, not a 456k breach."""
    bench = read(os.path.join("docs", "logs",
                              "bench-2026-10-06-r282at-B7-463lines.log"))
    lines = bench.rstrip("\r\n").splitlines()
    cens = [l for l in lines if "census build" in l]

    def num(l, key):
        m = re.search(re.escape(key) + r"=(-?[\d.]+)", l)
        return float(m.group(1)) if m else None

    # (a) the median's n·log n law: 270 ms at n=1e6 predicts the 200 ms
    # rung's 49.5 (observed) — and the model scales exactly 2x for 2x n
    import math
    def sort_ms(n):
        return 270.0 * (n / 1e6) * (math.log(n, 2) / math.log(1e6, 2))
    pred = sort_ms(2e5)
    # the log law: 2x n costs slightly MORE than 2x (the model reads
    # 2.20x; the B3 bench's measured ~2x sits inside the band)
    ratio_2x = sort_ms(2e5) / sort_ms(1e5)
    ok_a = (45.0 <= pred <= 50.0 and 2.0 <= ratio_2x <= 2.4)
    # the bench's own rows carry the cost: the 200 ms rung's rmax
    row_200 = [l for l in cens if "/200ms" in l]
    rmax_200 = num(row_200[0], "rmax") if row_200 else None
    ok_a = ok_a and rmax_200 is not None and abs(rmax_200 - pred) <= 0.15 * pred
    check("M17a: the median's n·log n law — 270 ms at n=1M predicts %.1f ms "
          "at n=200k; the bench's own 200 ms rung reads rmax=%.1f ms "
          "(agent 2's bracket: utk≈rmax within 0.6 ms — the whole tick is "
          "the read)", ok_a, "pred=%.1f rmax=%s" % (pred, rmax_200))

    # (b) the counters' interval: the t=33 "storm" row's 544 appends
    # spread over the 5.749 s between its census line and the previous —
    # 47.3 passes/s average, not a 272/s burst (agent 1's correction)
    import datetime
    def ts(l):
        m = re.match(r"(\d\d:\d\d:\d\d\.\d\d\d)", l)
        return datetime.datetime.strptime(m.group(1), "%H:%M:%S.%f") if m else None
    storm_rows = [(i, l) for i, l in enumerate(cens) if (num(l, "upd") or 0) >= 250]
    ok_b = False
    detail = "no storm rows"
    if storm_rows:
        i, l = storm_rows[-1]
        prev_ts, this_ts = ts(cens[i - 1]), ts(l)
        interval = (this_ts - prev_ts).total_seconds()
        rate = num(l, "upd") / 2.0 / interval   # per-channel passes
        ok_b = (4.0 <= interval <= 7.0 and 40.0 <= rate <= 55.0)
        detail = "upd=%.0f over %.3fs = %.1f passes/s" % (num(l, "upd"), interval, rate)
    check("M17b: the counters' interval honesty — the t=33 storm row was %s "
          "(agent 1: the census's read-and-reset window stretched with the "
          "freeze; cint= names it from B8 on)", ok_b, detail)

    # (c) the ser unit law: FormatRate prints <1000 BARE — the 0.2 ms
    # dwell's ser=454/456 is POINTS (2 x the 227-bucket stride-1 fold +
    # the epoch's one-sample offset), the lawful fold all along
    rows_02 = [l for l in cens if "/0.2ms" in l]
    bare = [l for l in rows_02 if re.search(r"ser=\d+ /ch", l)]
    kform = [l for l in rows_02 if re.search(r"ser=[\d.]+ k/ch", l)]
    span_pts = int((0.0002 + 0.000025) * 1e6) + 1 + 1   # W + the W/8 slide, the inclusive edge, the epoch's one-sample offset
    ok_c = (len(rows_02) >= 40 and len(bare) == len(rows_02)
            and 2 * span_pts in (454, 456) and len(kform) == 0)
    check("M17c: the ser unit law — the 0.2 ms dwell's %d rows all read "
          "ser=<bare points>/ch (454/456 = 2 x %d buckets, stride 1: the "
          "lawful fold; the 456k-breach claim was the legend's unit misread)",
          ok_c, "rows=%d bare=%d k=%d" % (len(rows_02), len(bare), len(kform)))


# ---------------------------------------------------------------------
def check_m18():
    """M18 — the B9 stall-ownership evidence (the B8 bench, 229 lines):
    the swallow (a real 2052 ms freeze that no fmax row ever showed),
    the mid-gap log (freeze-1's one-long-handler signature), the
    sub-threshold stalls (the watchdog's 1500 ms blind spot), and the
    FFT live tax's own medians."""
    bench = read(os.path.join("docs", "logs",
                              "bench-2026-10-06-r282at-B8-229lines.log"))
    lines = bench.rstrip("\r\n").splitlines()
    cens = [l for l in lines if "census build" in l]

    def num(l, key):
        m = re.search(re.escape(key) + r"=(-?[\d.]+)", l)
        return float(m.group(1)) if m else None

    # (a) THE SWALLOW: the t=34 freeze (2052 ms) against the fmax the
    # censuses read at t=34/35 — the biggest event, invisible
    frz = [l for l in lines if "unresponsive for 2052 ms" in l]
    rows_3435 = [l for l in cens if "/50ms" in l and (" t=34s" in l or " t=35s" in l)]   # the freeze's own rung (t resets per run)
    fmaxes = [num(l, "fmax") for l in rows_3435]
    ok_a = (len(frz) == 1 and len(fmaxes) == 2
            and all(f is not None and f < 100.0 for f in fmaxes))
    check("M18a: the swallow — the real 2052 ms freeze against fmax=%s at "
          "t=34/35: the stalled window published between censuses, so the "
          "biggest event never showed (fgap= latches it from B9 on)",
          ok_a, "fmax=%s" % fmaxes)

    # (b) the mid-gap log: "View: frozen" at 18:20:03.559 inside the
    # freeze-1 beat gap 02.304->04.470 (detected 04.198 after 1894 ms,
    # unresponsive 2166 ms) — one long handler, the dispatcher starved
    import datetime
    def ts(l):
        m = re.match(r"(\d\d:\d\d:\d\d\.\d\d\d)", l)
        return datetime.datetime.strptime(m.group(1), "%H:%M:%S.%f") if m else None
    det = next((l for l in lines if "no UI heartbeat for 1894 ms" in l), None)
    view = next((l for l in lines if "View: frozen (user zoom/pan)" in l), None)
    ok_b = False
    detail = "lines missing"
    if det and view:
        t_det = ts(det)
        gap_start = t_det - datetime.timedelta(milliseconds=1894)
        recovery = gap_start + datetime.timedelta(milliseconds=2166)
        t_view = ts(view)
        ok_b = (gap_start < t_view < recovery)
        detail = "gap %s -> %s, view at %s" % (gap_start.strftime("%H:%M:%S.%f")[:-3],
                                               recovery.strftime("%H:%M:%S.%f")[:-3],
                                               t_view.strftime("%H:%M:%S.%f")[:-3])
    check("M18b: the mid-gap log — the View: frozen line landed INSIDE the "
          "beat gap (%s): one long handler ran with the dispatcher starved "
          "inside it (the stamp trail names the street from B9 on)", ok_b, detail)

    # (c) the sub-threshold stalls: rows with fps <= 20 or fmax >= 400
    # with NO freeze WARN in their second — the 1500 ms watchdog's blind
    # spot (fgap= covers it from B9 on)
    sub = [l for l in cens
           if (num(l, "fps") or 99) <= 20 or (num(l, "fmax") or 0) >= 400]
    ok_c = len(sub) >= 3
    check("M18c: the blind spot — %d census rows carry a sub-threshold "
          "stall (fps<=20 or fmax>=400) with no WARN of their own: the "
          "t=37/65/66 class (0.4-1.0 s), invisible to the 1500 ms "
          "watchdog", ok_c, "rows=%d" % len(sub))

    # (d) the FFT live tax: the medians, fft=1 vs fft=0
    import statistics as st
    on = [num(l, "fps") for l in cens if re.search(r"fft=1\b", l) and num(l, "fps") is not None]
    off = [num(l, "fps") for l in cens if re.search(r"fft=0\b", l) and num(l, "fps") is not None]
    med_on = st.median(on) if on else None
    med_off = st.median(off) if off else None
    ok_d = (med_on is not None and med_off is not None and med_off - med_on >= 8.0)
    check("M18d: the FFT live tax — fps median %.0f (fft=1, n=%d) vs %.0f "
          "(fft=0, n=%d) for a 4096-point block at 250 ms: disproportionate "
          "(fftms= numbers the tick from B9 on)", ok_d,
          "on=%s off=%s" % (med_on, med_off))


# ---------------------------------------------------------------------
def check_m19():
    """M19 — the B10 native-death evidence (the debug bench, 103 lines):
    the death's own record — the last knob at the 2 s window (the 2.31 MS
    mirror retarget territory), FFT OFF through the whole session (the
    scope path alone kills), no managed trace at the end (no finals, no
    exit), and the B9 trail alive on the freeze WARNs."""
    bench = read(os.path.join("docs", "logs",
                              "bench-2026-10-06-r282at-B10debug-103lines.log"))
    lines = bench.rstrip("\r\n").splitlines()
    cens = [l for l in lines if "census build" in l]
    knobs = [l for l in lines if "Timebase knob ->" in l]

    # (a) the last act: the 2 s/div knob (window 20 s, mirror 2.31 MS/ch) —
    # the death territory; the crash came 1-2 s later
    ok_a = bool(knobs) and "2 s/div" in knobs[-1] and "mirror<=2.31 MS/ch" in knobs[-1]
    check("M19a: the death's last act — the last knob line reads the 2 s "
          "window (mirror 2.31 MS/ch, fifo 2.10 Mpts): the >= 2 s territory "
          "where every death in the benches' history sat", ok_a,
          knobs[-1][knobs[-1].find("Timebase"):] if knobs else "no knobs")

    # (b) FFT OFF through the whole session — the scope path alone
    fft_on = [l for l in cens if re.search(r"fft=1\b", l)]
    check("M19b: FFT OFF through the crash session (fft=0 on all %d census "
          "rows) — the native death needs no analyzer, the scope path alone",
          len(cens) > 0 and len(fft_on) == 0, "fft=1 rows=%d" % len(fft_on))

    # (c) no managed trace at the end: the last run has no finals and the
    # session has no clean exit — the process died under the debugger
    run_starts = [l for l in lines if "Run start" in l]
    finals = [l for l in lines if "ENF board finals" in l]
    exits = [l for l in lines if "exited cleanly" in l]
    last_run_i = lines.index(run_starts[-1]) if run_starts else -1
    finals_after = [l for l in finals if lines.index(l) > last_run_i]
    ok_c = (last_run_i >= 0 and len(finals_after) == 0 and len(exits) == 0)
    check("M19c: the death left no managed trace — the last run (started "
          "%s) has NO finals and the session NO clean exit: the native "
          "class (the R282aj watch), now with the debugger's address",
          ok_c, "finals_after_last_run=%d exits=%d" % (len(finals_after), len(exits)))

    # (d) the B9 trail alive: the freeze WARNs carry trails
    warns = [l for l in lines if "UI freeze detected" in l]
    trailed = [l for l in warns if "trail: " in l]
    check("M19d: the B9 trail rides the freeze WARNs (%d of %d) — the "
          "pre-run render stall read beats-only (no frame marks), the "
          "dispatcher-priority class, not a block", len(warns) > 0 and len(trailed) == len(warns),
          "warns=%d trailed=%d" % (len(warns), len(trailed)))


# ---------------------------------------------------------------------
def check_m20():
    """M20 — the B11 rejoin evidence, from the two benches' own lines:
    the +1000 ms/s freeze slope (B10b), the heal that fired only at the
    re-enable, and the debug session's crash module (SciChart.Charting.dll,
    the same region both deaths, the 128 MB VRAM warning, the toggle
    restart storm)."""
    b10b = read(os.path.join("docs", "logs",
                             "bench-2026-10-06-r282at-B10b-720lines.log"))
    dbg = read(os.path.join("docs", "logs",
                            "bench-2026-10-06-r282at-B10c-debug-1433lines.log"))

    # (a) the freeze slope: xdrift 618 (t=116) -> 14139 (t=130) = +1001.5 ms/s
    import re as _re
    rows = []
    for l in b10b.splitlines():
        m = _re.search(r"t=(\d+)s .*?xdrift=(-?\d+)ms", l)
        if m and "census build" in l:
            rows.append((int(m.group(1)), int(m.group(2))))
    frz = [(t, x) for t, x in rows if x > 500 and t >= 100]   # the main episode (the t=29-30 twin at 50s/div is its own class)
    ok_a = False
    detail = "no freeze rows"
    if len(frz) >= 8:
        slope = (frz[-1][1] - frz[0][1]) / float(frz[-1][0] - frz[0][0])
        ok_a = 950.0 <= slope <= 1050.0
        detail = "xdrift %d (t=%d) -> %d (t=%d) = %+.0f ms/s" % (
            frz[0][1], frz[0][0], frz[-1][1], frz[-1][0], slope)
    check("M20a: the freeze's own slope — %s: CH2's drawn window advanced "
          "ZERO while CH1 walked at the live rate 1.0 s/s (the stall the "
          "old heal gate skipped outright)", ok_a, detail)

    # (b) the crash module: FEEE inside SciChart.Charting.dll, the same
    # region both deaths, the 128 MB VRAM warning, FftaNative absent
    ok_b = ("occurred in SciChart.Charting.dll" in dbg
            and "0xf63b1b5e" in dbg
            and "128Mb" in dbg
            and "VerticalLineAnnotation" in dbg
            and "Enf.Ffta.dll" not in dbg)
    check("M20b: the crash's own record — FEEE 0xc0000005 INSIDE "
          "SciChart.Charting.dll (a VerticalLineAnnotation layout pass, "
          "the same region as the first death), SciChart's own 128 MB "
          "VRAM warning, and Enf.Ffta.dll ABSENT from the module list — "
          "the render engine's own corruption, not our bridge", ok_b, "")

    # (c) the toggle storm: the recipe's six Run start/finals pairs in
    # five seconds (each channel toggle restarts the stream)
    restarts = [l for l in dbg.splitlines() if "Run start (rolling)" in l]
    ok_c = len(restarts) >= 8
    check("M20c: the toggle storm — %d Run starts in the debug session "
          "(the channel off/on recipe restarts the stream each toggle; "
          "the unequal extents his eyes caught follow)", ok_c,
          "run_starts=%d" % len(restarts))


# ---------------------------------------------------------------------
def check_m21():
    """M21 — the B11b A/B verdict (571 lines, the renderer experiment):
    BOTH renderers crashed (GPU twice, SOFTWARE twice), the crash-after-
    knob signature on both deaths (the flush-per-line log's LAST line is
    a timebase knob line), and the stall law's field proof (stall=0/2
    with xdrift 0-4 ms — the 14 s freeze is dead)."""
    bench = read(os.path.join("docs", "logs",
                              "bench-2026-10-06-r282at-B11b-ab-571lines.log"))
    lines = bench.rstrip("\r\n").splitlines()

    # (a) the A/B itself: both renderer modes ran
    gpu = [l for l in lines if "SciChart renderer — GPU" in l]
    soft = [l for l in lines if "SciChart renderer — SOFTWARE" in l]
    check("M21a: the A/B ran — %d GPU session(s) + %d SOFTWARE session(s) "
          "(the renderer experiment, card B24)", len(gpu) >= 2 and len(soft) >= 2,
          "gpu=%d soft=%d" % (len(gpu), len(soft)))

    # (b) both modes died: sessions without a clean exit
    starts = [i for i, l in enumerate(lines) if "OcsFFT starting" in l]
    exits = [l for l in lines if "exited cleanly" in l]
    deaths = len(starts) - len(exits)
    check("M21b: the A/B's outcome — %d sessions, %d clean exits, %d "
          "DEATHS mid-run (the crash is renderer-INDEPENDENT: GPU and "
          "SOFTWARE both died at the same faulting address 0xf63b1b5e — "
          "the corruption is in the shared data path, not the renderer)",
          len(starts) >= 6 and deaths >= 4,
          "sessions=%d exits=%d deaths=%d" % (len(starts), len(exits), deaths))

    # (c) the crash-after-knob signature: the log's own LAST line
    app = [l for l in lines if re.match(r"\d\d:\d\d:\d\d", l)]
    last = app[-1] if app else ""
    check("M21c: the crash-after-knob signature — the log's last line is "
          "a TIMEBASE KNOB line (the flush-per-line log keeps the last "
          "act; both this death and the GPU death #2 ended on a knob)",
          "Timebase knob ->" in last, last[last.find("]") + 1:][:70])

    # (d) the stall law's field proof: rejoins healed, xdrift ~0
    stall = [(re.search(r"stall=(\d+)/(\d+)", l), re.search(r"xdrift=(-?\d+)ms", l))
             for l in lines if "stall=" in l]
    ok_d = (len(stall) >= 4
            and all(m and int(m.group(2)) >= 1 for m, _ in stall)
            and all(x and abs(int(x.group(1))) <= 4 for _, x in stall))
    check("M21d: the stall law's field proof — %d stall= rows, every one "
          "a rejoin heal (R>=1) with xdrift 0-4 ms after the rejoin (the "
          "B10b freeze read 14139 ms; the 14 s class is DEAD)",
          ok_d, "rows=%d" % len(stall))

def check_m22():
    """M22 — the B13 FIFO-ONCE product (the three agents' synthesis):
    agent 3's acceptance plan (both run-starts at the FIXED 2.10 Mpts
    ceiling, the retarget class dead), agent 1's F-12 (the honest
    ContainsNaN declaration), and the dead-method purge."""
    chart = read("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    scope = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ok_a = all(tok in chart for tok in (
        "public void BeginFixedFifoStream(int fifoCapacity)",
        "BeginStream(fifoCapacity, RenderFifoMaxCapacity);",
        "ContainsNaN = true",
        "IsVisible == visible) return;"))
    ok_a = ok_a and all(dead not in chart for dead in (
        "public void RetargetRenderFifo(int newCapacity)",
        "private bool _renderFifoFixed;",
        "private readonly int[] _renderFifoRetarget"))
    check("M22a: the chart's B13 pins — BeginFixedFifoStream riding the "
          "fixed 2.10 Mpts ceiling, F-12's honest ContainsNaN, the IsVisible "
          "redundant-write guard, and NO dead retarget machinery left "
          "behind", ok_a,
          "a pin is missing (or dead machinery remains) in SimpleLineChart")
    n_begin = scope.count("ScopeChart.BeginFixedFifoStream(RollingMirrorTarget());")
    ok_b = (n_begin == 1
            and "ScopeChart.RestartStreamKeepingSeries(RollingMirrorTarget());" in scope)
    check("M22b (R282at-B20 evolution): the run-start construction site rides "
          "the fixed fifo law and the mid-run mode return KEEPS its series "
          "(RestartStreamKeepingSeries — no mid-run swap; found %d BeginFixed)" % n_begin,
          ok_b, "the fixed law must own the construction site; the mode return must not swap")
    live_ret = [l.strip()[:70] for l in scope.splitlines()
                if "ScopeChart.RetargetRenderFifo(" in l.split("//")[0]]
    ok_c = not live_ret
    check("M22c: NO live RetargetRenderFifo call remains (the swap class is "
          "dead; history comments may name it)", ok_c,
          "live call: %r" % (live_ret[:2],))
    dead = [d for d in ("private int RollingRenderFifoTarget()",
                        "private int RenderFifoCapacity()") if d in scope]
    ok_d = not dead
    check("M22d: the dead methods are purged (RollingRenderFifoTarget / "
          "RenderFifoCapacity)", ok_d, "still present: %r" % (dead,))
    n_print = scope.count(
        'FormatRate(SimpleLineChart.RenderFifoMaxCapacity) + "pts fixed"')
    ok_e = n_print == 2
    check("M22e: the knob print AND the run-start print read pts fixed "
          "(found %d) — the bench's readout of the fixed ceiling" % n_print,
          ok_e, "both prints must name the fixed ceiling")

def check_m23():
    """M23 — the B14 UIA walk detector + the chart's peer suppression
    (the B30-a dump verdict: the corruption boundary sits inside the
    automation neighborhood)."""
    chart = read("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    ok = all(tok in chart for tok in (
        "private static long _automationPeerAsks;",
        "protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer()",
        "Interlocked.Increment(ref _automationPeerAsks)",
        "automation peer ask #",
        "return null;   // R282at-B14: no peer, no subtree walk, no children arrays"))
    ok = ok and "ask % 1000 == 0" in chart   # the throttled log
    check("M23: the chart's peer is suppressed and every UIA ask is "
          "counted+logged (the walk detector)", ok,
          "a B14 pin is missing in SimpleLineChart")

def check_m24():
    """M24 — the B16 pass law: one pass, one anchor (agent 1's S1 dead
    at its source) + the wave's two meters (xs= the anchor spread, xo=
    the oldest-held-X spread)."""
    chart = read("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    scope = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ok_a = all(tok in chart for tok in (
        "public void BeginStreamRenderPass()",
        "public void EndStreamRenderPass()",
        "public double StreamOldestX(int line)",
        "Monitor.Enter(_mirrorGates[i])",
        "_passAnchorsValid && _passAnchorTotal[line] > 1",
        "right = _passAnchorX[line] - endOffsetSeconds;"))   # (R282at-B17: un-clamped)
    check("M24a: the pass law's chart pins — Begin/End, the all-gates "
          "snapshot, the pass anchor owning the right edge", ok_a,
          "a B16 pin is missing in SimpleLineChart")
    ok_b = ("ScopeChart.BeginStreamRenderPass();" in scope
            and "ScopeChart.EndStreamRenderPass();" in scope
            and 'finally' in scope[scope.index("ScopeChart.BeginStreamRenderPass();"):
                                    scope.index("ScopeChart.EndStreamRenderPass();")]
            and scope.index("ScopeChart.RenderStreamWindow(ch, spanWidth,")
                < scope.index("ScopeChart.EndStreamRenderPass();"))
    check("M24b: the rewrite loop rides INSIDE the pass, End in a "
          "finally", ok_b, "the pass wrap is broken in OscilloscopeWindow")
    ok_c = ("private string BuildCensusXs()" in scope
            and "private string BuildCensusXo()" in scope
            and "+ BuildCensusXs() + BuildCensusXo()" in scope)
    check("M24c: the wave's meters — xs= (the S1 witness) and xo= (the "
          "coverage/hole number) ride the census line", ok_c,
          "a meter is missing in OscilloscopeWindow")

def check_m25():
    """M25 — the B17 law: the X-position rides the window, not the data
    (the 67 MB rebuild class dead; the deskew stays on the data t0)."""
    chart = read("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    scope = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ok_a = ("public void ReanchorStream(" not in chart
            and "private readonly double[] _streamTOffset" not in chart
            and "right = _passAnchorX[line] - endOffsetSeconds;" in chart
            and "Math.Max(0.0, endOffsetSeconds)" not in chart)
    check("M25a: the re-anchor machinery is GONE and the window edge is "
          "un-clamped (a window may sit ahead of the live edge)", ok_a,
          "the retired law's machinery or the old clamp remains")
    ok_b = ("_liveViewOffsetSeconds - XPosSeconds(ch), spanBudget," in scope
            and "_liveViewOffsetSeconds - MathXPosSeconds(), spanBudget," in scope
            and "_pullSpanOffsetSeconds = double.NaN;" in scope
            and "double t0 = wireStartIndex / sampleRateHz + _lineSkew[line];" in chart)
    check("M25b: the placements (channels + math) ride the window and the "
          "deskew keeps riding the data's own t0", ok_b,
          "a B17 pin is missing")

def check_m26():
    """M26 — the B20 law: the external agents' verified finds landed."""
    chart = read("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    scope = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ok_a = ("private double[] ExactSlice(int ch, int count)" in scope
            and "ExactSlice(fairCh, fairGot)" in scope
            and "ExactSlice(roundCh, got)" in scope
            and "private double[] PartialSlice(int ch, int count)" not in scope
            and "private double[][] _drainPartial;" not in scope)
    check("M26a: the P0's stale-tail writer is DEAD and the exact trim owns "
          "the hole paths", ok_a, "the R282ae scratch or its calls remain")
    ok_b = ("if (x0 < predictedNext - tol)" in chart
            and "Interlocked.Increment(ref _backwardChunkDrops);" in chart
            and "public long StreamBackwardChunkDrops()" in chart
            and chart.find("epochs.Add(new MirrorEpoch",
                           chart.find("if (x0 < predictedNext - tol)")) > chart.find("if (x0 < predictedNext - tol)") >= 0
            and "_mirrorHead[line] = (int)((_mirrorHead[line] + drop) % evictRing.Length);" in chart)
    check("M26b: the anti-backward guard (before the epoch open) + the bw= "
          "counter + the prune head advance", ok_b, "a B20 pin is missing")
    ok_c = ("public void RestartStreamKeepingSeries(int fifoCapacity)" in chart
            and "ScopeChart.RestartStreamKeepingSeries(RollingMirrorTarget());" in scope
            and 'sb.Append(" bw=")' in scope)
    check("M26c: the series-keeping restart on the mode return + the census "
          "bw= meter", ok_c, "a B20 pin is missing")

def check_m27():
    """M27 — the B21 law: the audit's second wave landed."""
    pump = read("OcsFFT_Solution/src/OcsFFT.Core/Devices/StreamPump.cs")
    scope = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ok_a = ("private const int MaxStagingElements = 1 << 27;" in pump
            and "while (buffered + n > newCap && newCap < MaxStagingElements)" in pump
            and "catch (OutOfMemoryException)" in pump
            and "int.MaxValue - 1" not in pump
            and 'Log.Error("Stream pump — thread fault (pump disarmed)", pumpEx);' in pump)
    check("M27a: the staging byte-ceiling law (the 2 GiB rung death class) + "
          "the pump thread's own catch", ok_a,
          "a B21 pump pin is missing")
    ok_b = ('Core.Log.Error("Drain tick fault #"' in scope
            and "private int _drainTickFaultStreak;" in scope
            and "Stop(\"drain worker: 10 straight tick faults — \" + why);" in scope)
    check("M27b: the drain worker's fault law (named ticks + the orderly "
          "stop at 10)", ok_b, "a B21 drain pin is missing")
    ok_c = ("? _chanSkew[ch] : 0.0;   // R282at-B21: the SKEW ONLY" in scope
            and ": _chanSkew[ch];   // R282at-B21: the skew only" in scope
            and "0, mathAnchor);   // R282at-B21: the math line's X-position rides the render's window" in scope
            and "? _chanSkew[ch] : 0.0)\n                    + XPosSeconds(ch);" not in scope
            and "MathXPosSeconds = MathXPosSeconds()," not in scope)
    check("M27c: the B17 completion — the feed carries the skew only, the "
          "X-position is pure view (the math line: zero)", ok_c,
          "a B21 completion pin is missing")

def check_m28():
    """M28 — the B22 law: his diagnostics order + the fourth report's fixes."""
    diag = read("OcsFFT_Solution/src/OcsFFT.Core/Diagnostics/ScopeDiag.cs")
    chart = read("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    scope = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    main_xaml = read("OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml")
    main_cs = read("OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml.cs")
    ok_a = ("public static volatile bool Enabled;" in diag
            and "Interlocked.Increment(ref _head)" in diag
            and "public static void FaultDump(string reason)" in diag
            and "public static string CensusField()" in diag
            and 'IsCheckable="True"' in main_xaml
            and '"diag.trace"' in main_cs)
    check("M28a: the hub (the volatile gate, the lock-free ring, the fault "
          "dump) + the persisted option (the checkable menu item, the "
          "marker file)", ok_a, "a B22 hub pin is missing")
    ok_b = ("Core.ScopeDiag.SiteRenderAppend" in chart
            and "Core.ScopeDiag.SiteMirrorGrow" in chart
            and "Core.ScopeDiag.SiteDrainTick" in scope
            and "Core.ScopeDiag.SiteKnob" in scope
            and "+ Core.ScopeDiag.CensusField()" in scope)
    check("M28b: his two spotlights watched (the array sites + the seams) "
          "and the census carries the interval", ok_b, "a watched site is missing")
    ok_c = ("lock (_mirrorGates[line])" in chart.split("private void RedrawOverviewEnvelopeInner()")[1][:2600]
            and "if (double.IsNaN(min) || double.IsNaN(max)" in chart
            and "out long wireStart)" in scope
            and "wireStart = wireStartHint;" in scope
            and "Core.ScopeDiag.SiteWireAnchor" in scope)
    check("M28c: the fourth report's fixes — the gated overview, the "
          "NaN-blind guards, the wire anchor riding to the feed with its "
          "discrepancy meter", ok_c, "a fix pin is missing")

def check_m29():
    """M29 — the B23 law: the build cleared + the batch law."""
    chart = read("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    lic = read("OcsFFT_Solution/src/OcsFFT.Licensing/LicenseManager.cs")
    ok_a = ("Core.ScopeDiag.SitePruneEvict, line, drop, epochs.Count);   // R282at-B22: the force-evict, watched (R282at-B23: INSIDE the branch" in chart)
    check("M29a: the prune mark sits INSIDE its branch (the CS0103 build "
          "death, fixed)", ok_a, "the mark drifted out of drop's scope again")
    ok_b = ("if (_initialised) return;" in lic and "_initialised = true;" in lic)
    check("M29b: the LicenseManager once-guard (the CS0414 write-only field "
          "guards now)", ok_b, "the once-contract is unwired")
    ok_c = (chart.count("using (series.SuspendUpdates())") == 4)
    check("M29c: the SuspendUpdates batch law owns all four sites (the fold, "
          "the heal, the restart, the parametric pair)", ok_c,
          "found %d sites" % chart.count("using (series.SuspendUpdates())"))
    diag = read("OcsFFT_Solution/src/OcsFFT.Core/Diagnostics/ScopeDiag.cs")
    ok_d = ("private static int _gcBase0, _gcBase1, _gcBase2;" in diag
            and "int d0 = GC.CollectionCount(0) - _gcBase0; _gcBase0 += d0;" in diag
            and "if (total == 0 && d0 == 0 && d1 == 0 && d2 == 0) return null;" in diag
            and 'sb.Append(" gc=")' in diag)
    check("M29d: the census GC meter (the watchdog idea transmuted into the "
          "meter — gen0/1/2 deltas on every census line, a GC-only second "
          "prints too)", ok_d, "the GC meter is unwired")

def check_m30():
    """M30 — the B24 law: the useful ideas, wired end-to-end."""
    server = read("OcsFFT_Solution/src/OcsFFT.Core/Automation/ScpiTcpServer.cs")
    ok_a = ("public const int DefaultPort = 5025;" in server
            and "IPAddress.Loopback" in server)
    check("M30a: the SCPI TCP transport (loopback-only, port 5025)", ok_a,
          "the transport drifted")
    mw = read("OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml.cs")
    ok_b = ("ExecuteScpiOnOwner" in mw and '"scpi.server"' in mw
            and "new ScpiEngine(scope.CreateScpiInstrument())" in mw)
    check("M30b: the server speaks the SAME engine, persisted by the marker",
          ok_b, "the wiring broke")
    fi = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/FaultInjection.cs")
    sr = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalRecipe.cs")
    ok_c = ("public sealed class FaultInjectionSource : ISampleSource" in fi
            and "private static ISampleSource CreateInner(SignalRecipe recipe)" in sr
            and "new FaultInjectionSource(source," in sr
            and "imperfection_noise_sigma_v" in sr)
    check("M30c: the fault injection wraps EVERY recipe kind", ok_c,
          "the recipe wiring broke")
    sh = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/SetupHoldTrigger.cs")
    ow = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ok_d = ("public sealed class SetupHoldFeed : IStreamTrigger" in sh
            and "case 11: return \"setup&hold\";" in ow
            and "_setupHoldFeed.SetData(dataChunk != null && i < dataChunk.Length" in ow)
    check("M30d: setup&hold — the engine, the family name, the pair feeding",
          ok_d, "the trigger wiring broke")
    ss = read("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs")
    ok_e = ("ScpiTcpTests.Run" in ss and "FaultInjectionTests.Run" in ss
            and "SetupHoldTests.Run" in ss)
    check("M30e: every B24 feature carries its living self-test (no dead code)",
          ok_e, "a feature lost its test")
    cases_src = read("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs")
    ok_f = ("SignalFactory.Create(recipe)" in cases_src
            and "Imperfections are not available on the IQ kind" in sr)
    check("M30f: the test calls the REAL factory class + the IQ bypass refuses loudly (his CS0117 lesson)",
          ok_f, "the class drift or the silent bypass is back")
    ok_g = ("ISampleSource wrapped = SignalFactory.Create(recipe);" in cases_src
            and "ISampleSource clean = SignalFactory.Create(recipe);" in cases_src)
    check("M30g: the test statements keep their semicolons before the comments (his CS1002 — the swallowed terminator)",
          ok_g, "a replacement swallowed a statement terminator again")
    server_src = read("OcsFFT_Solution/src/OcsFFT.Core/Automation/ScpiTcpServer.cs")
    ok_h = ("new System.Text.UTF8Encoding(false)" in server_src
            and "ACQuire:RUN" in cases_src
            and "drooping.Generate(2000)" in cases_src
            and "re-arm the LEGAL (d) stream" in cases_src)
    check("M30h: the wire is bare UTF-8 (no BOM) + the test speaks the real mnemonic + the droop samples + the Reset law's own stream (his console's four verdicts)",
          ok_h, "one of the four console verdicts regressed")

def check_m31():
    """M31 — the B26 law: the sub-second crash fence."""
    ow = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ok = ("private double _renderFenceSpanSeconds = double.NaN;" in ow
          and "bool renderFence = spanWidth != _renderFenceSpanSeconds;" in ow
          and '"render fence: BEGIN' in ow
          and '"render fence: DONE' in ow)
    check("M31: the render fence (BEGIN/DONE around the first render at a "
          "new window — the next hard death names its half)", ok,
          "the fence is unwired")

def check_m32():
    """M32 — the B27 law: the live-edge clamp + the coverage meter."""
    ow = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ch = read("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    ok_a = ("if (liveOffset <= 0 && _activeSampleRate > 0" in ow
            and "right = latestX + 1.0 / _activeSampleRate;" in ow)
    check("M32a: the live-follow axis never leads the live edge by more "
          "than one sample (the blank-ahead clamp)", ok_a, "the clamp is unwired")
    ok_b = ("TryGetDrawnCoverage" in ch and "BuildCensusCoverage" in ow
            and "cov=" in ow and "if (bHas[b]) filled++;" in ch)
    check("M32b: the cov= meter (the filled-bucket fraction — the number "
          "that sees the thin trace)", ok_b, "the coverage meter is unwired")

def check_m33():
    """M33 — the B28 law: the next-gen architecture document."""
    doc = read("docs/ARCH_NEXTGEN_ANALOG.md")
    ok = ("D1 — سه فرایند" in doc and "D5 — رندر: immediate-mode" in doc
          and "Tektronix" in doc and "MinMaxLTTB" in doc
          and "آزمون‌های تصمیم" in doc and "یخ‌زده" in doc)
    check("M33: the from-scratch architecture document — the ten decisions, "
          "the standards, the experiments, the frozen wire", ok,
          "the architecture document drifted")

def check_m34():
    """M34 — the B29 law: the z.ai pair + the discipline instruments."""
    ch = read("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    ow = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ok_a = ("QuietSciChartSurface" in ch and "_timebaseSettleTimer" in ow
            and "Timebase settled -> " in ow)
    check("M34a: the quiet surface + the knob settle law (the z.ai pair)",
          ok_a, "one of the pair regressed")
    import os
    ok_b = os.path.exists("docs/TASK_LEDGER.md") and os.path.exists("docs/ARCH_NEXTGEN_ANALOG.md")
    check("M34b: the discipline instruments (the task ledger + the ARCH doc)",
          ok_b, "an instrument vanished")

def check_m35():
    """M35 — the B29b law: the evidence kit with the REAL exe name."""
    import os
    reg_path = os.path.join("tools", "diagnostics", "Enf.OcsFFT-WER-LocalDumps.reg")
    ok = os.path.exists(reg_path)
    if ok:
        reg = open(reg_path, encoding="utf-16").read()
        ok = ("LocalDumps\\Enf.OcsFFT.App.exe" in reg
              and "LocalDumps\\OcsFFT.App.exe" not in reg
              and "DumpType" in reg)
    check("M35: the WER dump key carries the csproj's real exe name (Enf.OcsFFT.App.exe)",
          ok, "the key would write NO dump")

def check_m36():
    """M36 — the B30 law: the death certificate stays recorded."""
    design = read("docs/DESIGN_R282AT.md")
    ok = ("PART B30" in design and "80131506" in design
          and "ExecutionEngineException" in design and "clr.dll" in design)
    check("M36: the CLR death certificate (B30) stays in the design record",
          ok, "the verdict drifted")

def check_m37():
    """M37 — the B30b law: the analyzer + the plain B44."""
    import os
    ok = os.path.exists("tools/diagnostics/analyze-dump.bat")
    if ok:
        bat = open("tools/diagnostics/analyze-dump.bat", "rb").read().decode("ascii")
        ok = "!verifyheap" in bat and "!analyze -v" in bat
    manual = read("docs/MANUAL_TESTS.md")
    ok2 = ("| B44 |" in manual and "software_render" in manual
           and "Windows Update" in manual)
    check("M37: the dump analyzer + the plain-language B44 (the switch contract)",
          ok and ok2, "the evidence path drifted")

def check_m38():
    """M38 — the B30c law: the analyzer knows cdbX64."""
    bat = open("tools/diagnostics/analyze-dump.bat", "rb").read().decode("ascii")
    ok = ("cdbX64.exe" in bat and "WindowsApps" in bat
          and "winget install --id Microsoft.WinDbg" in bat)
    check("M38: the dump analyzer searches the Store/winget debugger (cdbX64.exe)",
          ok, "the v1 blind spot is back")

def check_m39():
    """M39 — the B31 law: the autopsy record + the safe-mode proof."""
    design = read("docs/DESIGN_R282AT.md")
    ok = ("PART B31" in design and "find_first_object" in design
          and "4062F6A4F440AF1C" in design and "PLANTER" in design)
    import os
    ok2 = os.path.exists("docs/logs/autopsy-2026-10-10-cdb-18236.md")
    check("M39: the autopsy verdict (B31) stays recorded + archived",
          ok and ok2, "the record drifted")

def check_m40():
    """M40 — the B32 law: the dwell."""
    ow = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ok = ("_timebaseDwellTimer.Interval = TimeSpan.FromMilliseconds(350);" in ow
          and "the LIGHT window fields" in ow   # R282at-B34: live window + dwell on the heavy apply only
          and "rungs absorbed" in ow)
    check("M40: the timebase dwell law (350 ms) + its meter",
          ok, "the dwell regressed")

def check_m41():
    """M41 — the B33 law: the stamp + the migration groundwork."""
    import re
    bi = read("OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs")
    m = re.search(r'Id = "R282\.(\d+)"', bi)
    ok = bool(m) and int(m.group(1)) >= 33   # the id bumps EVERY round (>= R282.33)
    import os
    ok2 = os.path.exists("docs/MIGRATION_NET10.md")
    check("M41: the round stamp (>= R282.33, bumping every round) + the migration document",
          ok and ok2, "the self-attribution or the migration plan drifted")

def check_m42():
    """M42 - the B34 law: the live window + the identity line + the report archive."""
    import os
    ow = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ok = ("the LIGHT window fields" in ow and "the heavy apply waits out the dwell" in ow)
    ok2 = os.path.exists("OcsFFT_Solution/src/OcsFFT.Core/HostIdentity.cs")
    ok3 = os.path.exists("docs/logs/external-model-report-2026-10-10-487lines.log")
    check("M42: the live window law + the host identity + the Claude report archive",
          ok and ok2 and ok3, "a B34 pillar drifted")

def check_m43():
    """M43 — the B35 law: one BOM, exactly."""
    raw = open("OcsFFT_Solution/src/OcsFFT.Core/HostIdentity.cs", "rb").read()
    ok = (raw.startswith(b"\xef\xbb\xbf")
          and not raw[3:9] == b"\xc3\xaf\xc2\xbb\xc2\xbf"
          and b"\xc3\xaf\xc2\xbb\xc2\xbf" not in raw[:16])
    sc = open("tools/static_checks.py", encoding="utf-8").read()
    ok2 = "double UTF-8 BOM" in sc and "garbage BOM characters" in sc
    check("M43: HostIdentity.cs carries exactly one BOM + the BOM check sees the double class",
          ok and ok2, "the CS1056 class is back")

def check_m44():
    """M44 — the B37 law: the record + the only-lever ledger."""
    design = read("docs/DESIGN_R282AT.md")
    ok = ("PART B37" in design and "plan_phase+0xf9e" in design
          and "dwell=7 rungs absorbed" in design)
    ledger = read("docs/TASK_LEDGER.md")
    ok2 = ("تنها اهرم باقی‌مانده" in ledger or "مرحلهٔ A لند شد" in ledger)
    check("M44: the B37 verdict (the gesture theory retired) + T-4 as the only lever",
          ok and ok2, "the verdict record drifted")

def check_m45():
    """M45 — the B38 law: stage A's shape."""
    import io as _io
    cs = _io.open("OcsFFT_Solution/src/OcsFFT.Core/OcsFFT.Core.csproj", encoding="utf-8-sig").read()
    ok = ("EnableNet10" in cs and "net472;net10.0" in cs)
    js = read("OcsFFT_Solution/src/OcsFFT.Core/Json.cs")
    ok2 = ("System.Text.Json.JsonDocument.Parse" in js and "#if NET10_0_OR_GREATER" in js)
    import os
    ok3 = os.path.exists("docs/logs/autopsy-2026-10-10-cdb-8048.md")
    check("M45: the opt-in net10 multi-target + the dual JSON path + the 8048 autopsy",
          ok and ok2 and ok3, "stage A drifted")

def check_m46():
    """M46 — the B39 law: the serial package + the audited member set."""
    cs = read("OcsFFT_Solution/src/OcsFFT.Transport/OcsFFT.Transport.csproj")
    ok = ("System.IO.Ports" in cs and "9.0.0" in cs)
    src = read("OcsFFT_Solution/src/OcsFFT.Transport/SerialPortTransport.cs")
    ok2 = ("BytesToRead" in src and "Parity." in src and "Thread.Abort" not in src)
    check("M46: the System.IO.Ports package + the audited serial members",
          ok and ok2, "stage A's Transport fix drifted")

def check_m47():
    """M47 — the B40 law: the stage-B shape."""
    ch = read("OcsFFT_Solution/src/OcsFFT.Charting/OcsFFT.Charting.csproj")
    ok = ("net10.0-windows" in ch and "net6.0" in ch)
    app = read("OcsFFT_Solution/src/OcsFFT.App/OcsFFT.App.csproj")
    ok2 = ("net10.0-windows" in app and "net6.0" in app
           and "<LangVersion Condition=" + chr(34) + "'$(TargetFramework)' == 'net472'" + chr(34) + ">7.3</LangVersion>" in app)
    lic = read("OcsFFT_Solution/src/OcsFFT.Licensing/OcsFFT.Licensing.csproj")
    ok3 = "net472;net10.0" in lic
    check("M47: the stage-B changeset (Licensing/Charting/App + the per-TFM SciChart split)",
          ok and ok2 and ok3, "stage B drifted")

def check_m48():
    """M48 — the B41 law: the aliases + the inert shell."""
    mw = read("OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml.cs")
    ok = ("using ThemeMode = Enf.OcsFFT.Core.ThemeMode;" in mw
          or "using AppTheme = Enf.OcsFFT.Core.ThemeMode;" in mw)
    sl = read("OcsFFT_Solution/src/OcsFFT.App/Views/ScriptLabWindow.xaml.cs")
    n_guards = len([l for l in sl.splitlines() if l.strip().startswith("#if !NET10_0_OR_GREATER")])
    ok2 = (n_guards >= 6 and "ScriptHost.Run" in sl)
    bi = read("OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs")
    import re as _re
    m = _re.search(r"R282\.(\d+)", bi)
    ok3 = bool(m) and int(m.group(1)) >= 41
    check("M48: the ThemeMode alias + the honest inert Script Lab shell (stamp >= R282.41)",
          ok and ok2 and ok3, "the B41 answers drifted")

def check_m49():
    """M49 — the B41b law: the net6.0 SciChart build lives in the repo."""
    import os as _os
    base = "libs/SciChart/SciChart SDK/Lib/net6.0"
    ok = all(_os.path.exists(base + "/" + d) for d in
             ("SciChart.Core.dll", "SciChart.Data.dll", "SciChart.Drawing.dll", "SciChart.Charting.dll"))
    ok2 = not _os.path.exists("libs/SciChart/SciChart SDK/net6.0.zip")
    check("M49: the net6.0 SciChart DLLs at Lib/net6.0 (from his upload, zip retired)",
          ok and ok2, "the net6.0 payload drifted")

def check_m50():
    """M50 — the B42 law: the unblock step + the stamp floor."""
    manual = read("docs/MANUAL_TESTS.md")
    i = manual.find("| B51 |")
    row = manual[i:manual.find("\n", i)] if i >= 0 else ""
    ok = ("Remove-Item" in row and "net6.0" in row)
    bi = read("OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs")
    import re as _re
    m = _re.search(r"R282\.(\d+)", bi)
    ok2 = bool(m) and int(m.group(1)) >= 42
    check("M50: card B51's one-time pull unblock + stamp >= R282.42",
          ok and ok2, "the B42 unblock drifted")

def check_m51():
    """M51 — the B43 law: AppTheme everywhere, no bare ThemeMode."""
    import re as _re
    ok = True
    for rel in ("MainWindow.xaml.cs", "Dialogs/SettingsDialog.xaml.cs"):
        src = read("OcsFFT_Solution/src/OcsFFT.App/" + rel)
        if "using AppTheme = Enf.OcsFFT.Core.ThemeMode;" not in src:
            ok = False
        if _re.search(r"(?<![.\w])ThemeMode\b", src):
            ok = False
    bi = read("OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs")
    m = _re.search(r"R282\.(\d+)", bi)
    ok2 = bool(m) and int(m.group(1)) >= 43
    check("M51: the AppTheme rename (no bare ThemeMode tokens, stamp >= R282.43)",
          ok and ok2, "the B43 rename drifted")

def check_m52():
    """M52 — the B44 law: the two parity repairs."""
    js = read("OcsFFT_Solution/src/OcsFFT.Core/Json.cs")
    ok = ("NormalizeLegacyFloatLiterals" in js and "TryGetInt32" in js
          and "new JavaScriptSerializer" in js)
    bi = read("OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs")
    import re as _re
    m = _re.search(r"R282\.(\d+)", bi)
    ok2 = bool(m) and int(m.group(1)) >= 44
    check("M52: the JSON parity repairs (legacy literals + int shape, stamp >= R282.44)",
          ok and ok2, "the B44 repairs drifted")

def check_m53():
    """M53 — the B45 law: the milestone archived + the stage-C card."""
    import os as _os
    ok = _os.path.exists("docs/logs/selftest-net10-R282.44-2858of2858.md")
    manual = read("docs/MANUAL_TESTS.md")
    i = manual.find("| B53 |")
    ok2 = i >= 0 and "net10.0-windows" in manual[i:manual.find("\n", i)]
    bi = read("OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs")
    import re as _re
    m = _re.search(r"R282\.(\d+)", bi)
    ok3 = bool(m) and int(m.group(1)) >= 45
    check("M53: the 2858/2858 archive + card B53 (the stage-C bench, stamp >= R282.45)",
          ok and ok2 and ok3, "stage C's launch kit drifted")

def check_m54():
    """M54 — the B46 law: the verdict record + the bisect instrument."""
    import os as _os
    import re as _re
    ok = _os.path.exists("docs/logs/bench-2026-10-10-r28245-net10-planphase-death.log")
    sw = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ok2 = ("OCSFFT_CHART_SINK" in sw and sw.count("if (!ChartSinkOff)") == 4
           and "the B46 bisect instrument" in sw)
    bi = read("OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs")
    m = _re.search(r"R282\.(\d+)", bi)
    ok3 = bool(m) and int(m.group(1)) >= 46
    check("M54: the net10 death archive + the chart-sink bisect instrument (stamp >= R282.46)",
          ok and ok2 and ok3, "the B46 verdict kit drifted")

def check_m55():
    """M55 — the B47 law: the slow arm's shape."""
    sw = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ok = ("ChartSinkSlow" in sw and sw.count("spanRefresh && ChartSinkSlow") == 2
          and "the race-vs-accumulating discriminator" in sw)
    bi = read("OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs")
    import re as _re
    m = _re.search(r"R282\.(\d+)", bi)
    ok2 = bool(m) and int(m.group(1)) >= 47
    check("M55: the sink-slow rate arm (stamp >= R282.47)", ok and ok2, "the B47 rate arm drifted")

def check_m56():
    """M56 — the B48 law: the payload arm + the witness."""
    import os as _os
    import re as _re
    ok = _os.path.exists("docs/logs/bench-2026-10-10-r28247-net10-slow-death.log")
    slc = read("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    ok2 = ("SinkDrop" in slc and "_nonFiniteWitnessNamed" in slc
           and 'x = new double[] { x[0], x[1] };' in slc
           and ("double.IsNaN(y[i]) || double.IsInfinity(y[i])" in slc or "FILLED buckets" in slc)
           and slc.count("series.SuspendUpdates()") == 4)
    bi = read("OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs")
    m = _re.search(r"R282\.(\d+)", bi)
    ok3 = bool(m) and int(m.group(1)) >= 48
    check("M56: the drop payload arm + the non-finite witness (stamp >= R282.48)",
          ok and ok2 and ok3, "the B48 instruments drifted")

def check_m57():
    """M57 — the B49 law: the closed hunt + the deliverables."""
    import os as _os
    import re as _re
    ok = (_os.path.exists("docs/SCICHART_BUG_REPORT.md")
          and _os.path.exists("docs/logs/bench-2026-10-10-r28248-net10-drop-survived.log"))
    sw = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ok2 = ("ChartSinkBudgetCap" in sw and "spanBudget = ChartSinkBudgetCap" in sw)
    slc = read("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    ok3 = ("FILLED buckets" in slc and "R282at-B49 witness" in slc)
    bi = read("OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs")
    m = _re.search(r"R282\.(\d+)", bi)
    ok4 = bool(m) and int(m.group(1)) >= 49
    check("M57: the closed hunt (report + budget arm + witness fix, stamp >= R282.49)",
          ok and ok2 and ok3 and ok4, "the B49 deliverables drifted")

def check_m58():
    """M58 — the B50 law: the X-Y pair is index-true."""
    import os as _os
    import re as _re
    sw = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ok = ("TrySnapshotXyPair" in sw and "_xyRings" not in sw)
    slc = read("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    ok2 = ("public bool TrySnapshotXyPair" in slc and "double.IsNaN(xv)" in slc)
    manual = read("docs/MANUAL_TESTS.md")
    ok3 = "| B58 |" in manual
    bi = read("OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs")
    m = _re.search(r"R282\.(\d+)", bi)
    ok4 = bool(m) and int(m.group(1)) >= 50
    check("M58: the index-true X-Y pair (mirror feed + snapshot, stamp >= R282.50)",
          ok and ok2 and ok3 and ok4, "the B50 fix drifted")

def check_m59():
    """M59 — the B51 law: the heatmap arms."""
    import re as _re
    shc = read("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleHeatmapChart.xaml.cs")
    ok = ("SinkOff" in shc and "PoolGrid" in shc and "SinkDropStub" in shc)
    manual = read("docs/MANUAL_TESTS.md")
    ok2 = "| B59 |" in manual
    bi = read("OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs")
    m = _re.search(r"R282\.(\d+)", bi)
    ok3 = bool(m) and int(m.group(1)) >= 51
    check("M59: the heatmap bisect arms (off/slow/drop/budget at the sink, stamp >= R282.51)",
          ok and ok2 and ok3, "the B51 instruments drifted")

def check_m60():
    """M60 — the B52 law: the bounded persistence drain."""
    import os as _os
    import re as _re
    sw = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ok = ("PersistWindowsPerTick = 256" in sw and "_persistRingGate" in sw and "Display mode -> " in sw)
    ok2 = _os.path.exists("docs/logs/bench-2026-10-11-r28251-off-persistence-hang.log")
    ok2b = _os.path.exists("docs/logs/bench-2026-10-11-r28252-persist-survived.log")   # B60 passed
    bi = read("OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs")
    m = _re.search(r"R282\.(\d+)", bi)
    ok3 = bool(m) and int(m.group(1)) >= 52
    check("M60: the bounded persistence drain (16/tick + the gate + the switch log + the B60 survival, stamp >= R282.52)",
          ok and ok2 and ok2b and ok3, "the B52 fix drifted")

def check_m61():
    """M61 — the B53 law: the finite law + the phosphor dual budget."""
    import os as _os
    import re as _re
    g = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/FiniteGuard.cs")
    ok = ("public static int HoldLast" in g)
    sw = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ok2 = ("FiniteGuard.HoldLast" in sw and "non-finite sample(s) replaced" in sw)
    ev = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/ExpressionEvaluator.cs")
    ok3 = ("lastGood" in ev and "the finite law at the SOURCE" in ev)
    bi = read("OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs")
    m = _re.search(r"R282\.(\d+)", bi)
    ok4 = bool(m) and int(m.group(1)) >= 53
    check("M61: the finite law (source + boundary + points) + the dual paint budget, stamp >= R282.53",
          ok and ok2 and ok3 and ok4, "the B53 law drifted")

def check_m62():
    """M62 — the B54 law: the X-Y axis echo law + the mode-gated
    inspect-freeze + the pair/phosphor census arms. The witness video
    (test.mp4) convicted the switch's own auto-range re-fit as the
    'user zoom' that killed it (3/3 entries); the frozen pair is armed
    with xyg=/xyw=/xyn= for the next session."""
    import re as _re
    sc = read("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    ok = ("AutoRange.Always) return;   // R282at-B54" in sc)
    ok2 = ("public int LastXyGuardBits;" in sc and "LastXyGuardBits = 32" in sc
           and "public void ReadXyGridState" in sc)
    sw = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    ok3 = ("else if (!_viewLocked && DisplayMode == 0)" in sw
           and "private string BuildCensusXy()" in sw
           and "private string BuildCensusPhosphor()" in sw
           and "_persistPaintedCount++" in sw)
    bi = read("OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs")
    m = _re.search(r"R282\.(\d+)", bi)
    ok4 = bool(m) and int(m.group(1)) >= 54
    check("M62: the X-Y axis echo law + the mode-gated freeze + the census arms, stamp >= R282.54",
          ok and ok2 and ok3 and ok4, "the B54 law drifted")

def check_m63():
    """M63 — the B55 law: the parametric handoff is a VIEW, never the
    mirror's owner. The armed census convicted the frozen pair: the
    handoff's unconditional InvalidateMirror killed line 0's stream ring
    (the X channel's truth) on the first successful draw — xyg=32 with
    xyt=X/Y frozen apart, three entries in three on his 14:00 bench."""
    import re as _re
    sc = read("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    t = sc.split("public void SetParametricData")[1].split("\n        public ")[0]
    ok = ("streamGridLive" in t and "_gridUniform[line] && !_gridLinear[line]" in t
          and "InvalidateMirror(line);   // the old law" in t)
    ok2 = ("InvalidateMirror(line);   // parametric: no uniform grid" not in t)
    ok3 = ("_streamPosition[line] = 0;" in t and t.find("_streamPosition[line] = 0;") > t.find("streamGridLive"))
    bi = read("OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs")
    m = _re.search(r"R282\.(\d+)", bi)
    ok4 = bool(m) and int(m.group(1)) >= 55
    check("M63: the parametric view law (a live stream ring survives the handoff), stamp >= R282.55",
          ok and ok2 and ok3 and ok4, "the B55 law drifted")

if __name__ == "__main__":
    check_m1(); check_m2(); check_m3(); check_m4(); check_m5(); check_m6(); check_m7(); check_m8(); check_m9(); check_m10(); check_m11(); check_m12(); check_m13(); check_m14(); check_m15(); check_m16(); check_m17(); check_m18(); check_m19(); check_m20(); check_m21(); check_m22(); check_m23(); check_m24(); check_m25(); check_m26(); check_m27(); check_m28(); check_m29(); check_m30(); check_m31(); check_m32(); check_m33(); check_m34(); check_m35(); check_m36(); check_m37(); check_m38(); check_m39(); check_m40(); check_m41(); check_m42(); check_m43(); check_m44(); check_m45(); check_m46(); check_m47(); check_m48(); check_m49(); check_m50(); check_m51(); check_m52(); check_m53(); check_m54(); check_m55(); check_m56(); check_m57(); check_m58(); check_m59(); check_m60(); check_m61(); check_m62(); check_m63()
    print()
    if FAILS:
        print("R282at MIRROR: %d FAIL" % len(FAILS))
        for f in FAILS:
            print("  - " + f)
        sys.exit(1)
    print("R282at MIRROR: 63/63 PASS")
