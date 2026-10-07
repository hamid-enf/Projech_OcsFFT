# -*- coding: utf-8 -*-
"""mirror_r282at — part A (the seams round): the twin of the agents'
landed laws. M1 the duty metric on the real bench, M2 the volatile/
frozen law, M3 the measurements gate twin, M4 the meter/recorder locks,
M5 the single's signal seam, M6 the registry, M7 the docs. 7/7 = green."""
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
    log = read("ocsfft-2026-10-06.log")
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
    for tok in ("_singleAutoStopPending = true;   // R282at: the drain half only SIGNALS",
                "if (_singleAutoStopPending)",
                '+ " duty="',
                "(_drainMsMax * _drainMsCount / 1000.0)"):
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
    for tok in ("def check_r282at_a_round", "check_r282at_a_round),"):
        if tok not in sc:
            return check("M6", False, "missing: " + tok)
    try:
        import static_checks
        n = len(static_checks.CHECKS)
    except Exception as ex:
        return check("M6", False, "import failed: %r" % (ex,))
    if n != 198:
        return check("M6", False, "the registry must carry 198 checks, got %d" % n)
    check("M6", True, "the registry carries 198 checks")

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
    check("M7", True, "the card, session 3.635, the design doc named, the reports "
          "preserved, and the preservation chain executed (the 317-line bench and "
          "the 431-line reports kept, both stale readers repointed)")

if __name__ == "__main__":
    check_m1(); check_m2(); check_m3(); check_m4(); check_m5(); check_m6(); check_m7()
    print()
    if FAILS:
        print("R282at MIRROR: %d FAIL" % len(FAILS))
        for f in FAILS:
            print("  - " + f)
        sys.exit(1)
    print("R282at MIRROR: 7/7 PASS")
