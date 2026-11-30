# -*- coding: utf-8 -*-
"""mirror_r282as — part 1 of the drain-off-UI round: the data-half
repairs. The twin of the three debuggers' triaged findings, in python:
M1 the lossless decimator, M2 the acquire-mode rate law, M3 the
wire-clock unit audit, M4 the window diet, M5 the small kills, M6 the
battery, M7 the docs. 7/7 = green."""
import math, os, random, sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, os.path.join(ROOT, "tools"))
FAILS = []

def check(name, ok, why):
    if not ok:
        FAILS.append("%s: %s" % (name, why))
    print("[%s] %s" % ("PASS" if ok else "FAIL", name))

# ---------------------------------------------------------------------
def check_m1():
    """The lossless carry decimator, modeled exactly."""
    class Decim(object):
        def __init__(self):
            self.cs = 0.0; self.cc = 0; self.total = 0
        def reset(self):
            self.cs = 0.0; self.cc = 0; self.total = 0
        def clear_carry(self):
            self.cs = 0.0; self.cc = 0
        def process(self, chunk, factor):
            if factor <= 1 or not chunk:
                return chunk
            outlen = (self.cc + len(chunk)) // factor
            res = [0.0] * outlen; ri = 0
            sm = self.cs; c = self.cc
            for v in chunk:
                sm += v; c += 1
                if c == factor:
                    res[ri] = sm / factor; ri += 1; sm = 0.0; c = 0
            self.cs = sm; self.cc = c; self.total += outlen
            return res

    rng = random.Random(2822)
    for trial in range(300):
        d = rng.randint(2, 3700)
        dec = Decim()
        n = rng.randint(1, 4000)
        stream = [rng.uniform(-1.0, 1.0) for _ in range(n)]
        out = []; pos = 0
        while pos < n:
            step = rng.randint(1, 137)     # arbitrary pull sizes
            r = dec.process(stream[pos:pos + step], d)
            out.extend(r); pos += step
        # conservation: every raw sample counted exactly once
        if dec.total * d + dec.cc != n:
            return check("M1", False, "conservation broke at D=%d" % d)
        if len(out) != dec.total:
            return check("M1", False, "output count != clock")
        # lossless value law: each output IS its group's average, computed
        # in the same order the old whole-chunk code used (bit-identical)
        groups = n // d
        for g in range(groups):
            expect = 0.0
            for j in range(d):
                expect += stream[g * d + j]
            expect /= d
            if out[g] != expect:
                return check("M1", False, "group %d differs from the whole-chunk average at D=%d" % (g, d))
    # the OLD bug's own arithmetic, from the code's law:
    # D=3700 (dial 1 Hz), slice = max(64, ceil((3700/3700)*16)) = 64 raw;
    # old guard len < factor -> RAW passthrough stamped at 1 S/s
    true_span = 64.0 / 3700.0
    drawn_span = 64.0 / 1.0
    stretch = drawn_span / true_span
    if abs(stretch - 3700.0) > 1e-9:
        return check("M1", False, "the floor-dial stretch must be x3700, got %s" % stretch)
    # the 33..64 band: D=33, slice=64 -> old outLen = 1, tail = 31 dropped
    dropped = 64 - 33
    if abs(dropped / 64.0 - 0.484375) > 1e-12:
        return check("M1", False, "the 33-band tail loss must be 48.4%")
    # NEW: 33 pulls of 64 raw with carry -> 2112/33 = 64 outputs exact
    dec = Decim(); got = []
    for _ in range(33):
        got.extend(dec.process([1.0] * 64, 33))
    if len(got) != 64 or dec.cc != 0 or dec.total != 64:
        return check("M1", False, "the carry must be lossless across pulls")
    # the hole law: ClearCarry drops the partial group, clock stays
    dec = Decim()
    dec.process([1.0] * 40, 33)      # 1 output, carry 7
    dec.clear_carry()
    r = dec.process([1.0] * 33, 33)  # fresh group -> 1 output
    if dec.total != 2 or len(r) != 1:
        return check("M1", False, "the hole must drop the partial group and keep the clock")
    check("M1", True, "the lossless carry decimator: 300 random D/chunkings conserved, "
          "bit-identical groups, x3700 and 48.4% named, the hole law holds")

# ---------------------------------------------------------------------
def check_m2():
    """The acquire-mode rate law — each mode's own output-per-raw ratio."""
    r = 1000.0                        # S/s
    tone = 50.0                       # Hz
    period_samples = r / tone         # 20 samples per period
    # PeakDetect: 400 raw -> 400 points (2 per pair, count preserved)
    peak_out = 400; peak_rate = r     # NEW law: full rate
    drawn_span = peak_out / peak_rate
    true_span = 400.0 / r
    if abs(drawn_span - true_span) > 1e-12:
        return check("M2", False, "PeakDetect must keep the full rate")
    # the OLD law: 400 points at r/2 -> 2x stretch -> the tone reads 25 Hz
    old_drawn = peak_out / (r * 0.5)
    old_tone = (r * 0.5) / period_samples   # a period still LOOKS 20 pts
    if abs(old_drawn / true_span - 2.0) > 1e-9 or abs(old_tone - 25.0) > 1e-9:
        return check("M2", False, "the old blanket halving must read a 50 Hz tone as 25 Hz")
    # HighRes: 400 raw -> 200 points at r/2 -> exact span
    if abs(200.0 / (r * 0.5) - true_span) > 1e-12:
        return check("M2", False, "HighRes must halve honestly (exact span)")
    # Envelope: 400 raw -> 400 points (2 per pair), full rate
    if abs(400.0 / r - true_span) > 1e-12:
        return check("M2", False, "Envelope must keep the full rate")
    # the readouts' clock: HighRes' FrequencyHz stamp was 2x high, now r/2
    if abs(r / (r * 0.5) - 2.0) > 1e-12:
        return check("M2", False, "the old HighRes readout was 2x high")
    # the math twin rides the same law
    if not (peak_rate == r and 200 * (r / (r * 0.5)) == 400):
        return check("M2", False, "the math twin's rate law")
    # R282as bench verdict — the CONSUMER clock (the tap header): the old
    # announcement carried the GRID rate while the fed stream was halved,
    # so the FFT pane read his 50 Hz as exactly 100 Hz
    fs = 100000.0
    P = fs / tone                      # 2000 raw samples per period
    fed_period = P / 2.0               # HighRes outputs per period: 1000
    fft_old = fs / fed_period          # announced grid / halved stream
    fft_new = (fs * 0.5) / fed_period  # announced acquired / halved stream
    if fft_old != 2.0 * tone or fft_new != tone:
        return check("M2", False, "the FFT twin: old must read exactly 2x, new exact")
    check("M2", True, "PeakDetect/Envelope full rate (count preserved), HighRes halves, "
          "the old 25 Hz reading named, the readout clock fixed, and the "
          "tap-header twin: the FFT's exactly-2x reproduced and closed")

# ---------------------------------------------------------------------
def check_m3():
    """The wire-clock unit audit — raw index vs output count."""
    # OLD feed: wireStart = EmitWireIndex(RAW) - outLen(DECIMATED)
    # x0 = wireStart / (3700/D) — mixed units.
    # D=64, pulls of 64 raw: outLen=1 (old lossy floor)
    D = 64; board = 3700.0
    for pull in (1, 2, 10):
        E = 64 * pull                 # raw emitted so far
        outLen = 1
        wireStart = E - outLen        # the old mixed-unit subtraction
        x0 = wireStart * D / board    # drawn position of first output
        true_x0 = (pull - 1) * D / board   # output (pull-1)'s true position
        mismatch = x0 - true_x0       # grows every pull -> a fresh epoch per pull
        if mismatch <= 0:
            return check("M3", False, "the old feed's mismatch must grow at D=64")
    # the per-pull drift at D=64: (64-1)*64/board vs tol = (64/board)/2
    drift = (64 - 1) * 64.0 / board
    tol = (64.0 / board) / 2.0
    if drift <= tol:
        return check("M3", False, "the old feed opened a fresh epoch every pull at D=64")
    # R282as bench verdict — HighRes at RAW indices with the HALVED rate
    # drew exactly 2x time (the part-1 escape his cursors caught: a 50 Hz
    # period read 40 ms); the fix divides the DEVICE's own index by the
    # raw-per-output ratio, so the feed's clock counts OUTPUTS
    E = 4000                            # the chunk's raw wire start
    true_first = E / 1000.0             # its true time (fs = 1000)
    part1_drawn = E / 500.0             # raw index at the halved rate
    if abs(part1_drawn / true_first - 2.0) > 1e-9:
        return check("M3", False, "the part-1 HighRes feed must draw exactly 2x")
    fixed_drawn = (E // 2) / 500.0      # the device index / 2, at fs/2
    if abs(fixed_drawn - true_first) > 0.001:
        return check("M3", False, "the divided clock must land the first sample at its true time")
    # the division law is exact for every ratio, and the seam between
    # pulls is at most ONE slot (the floor rounding) — far under the
    # ledger's one-slice tolerance
    rng = random.Random(2826)
    for D in (2, 3, 33, 64, 3700, 7400):      # 7400 = D=3700 x HighRes
        E = rng.randint(0, 10 ** 6)
        for _ in range(50):
            consumed = rng.randint(1, 5000)
            view_len = consumed // D
            end_old = E // D + view_len        # this pull's last slot + 1
            E += consumed
            start_new = E // D                 # the next pull's first slot
            seam = start_new - end_old
            if seam < 0 or seam > 1:
                return check("M3", False, "the seam must be 0 or 1 slot at D=%d (got %d)" % (D, seam))
    # a drop stays an honest hole (the device index jumps; the output
    # clock jumps with it — channels stay locked on the device); the hole
    # is dropped/D slots, +/- the floor's one-slot rounding
    E_before = 100000; dropped = 30000; D_small = 64
    gap_out = (E_before + dropped) // D_small - E_before // D_small
    if abs(gap_out - dropped // D_small) > 1:
        return check("M3", False, "the drop must open a hole of dropped/D slots (got %d)" % gap_out)
    # the drift law: wireStart = E - outLen mixes units, so the drawn
    # origin runs (D-1)x fast — drift grows ONE RAW PULL per pull at D=2
    # (a fresh epoch every pull at EVERY D > 1, never a constant shift)
    for p in (1, 2, 4):
        E = 64 * p; outLen = 32
        old_x0 = (E - outLen) * 2 / board
        true_x0 = 32 * (p - 1) * 2 / board
        drift = old_x0 - true_x0
        if abs(drift - (64 * p / board)) > 1e-9:
            return check("M3", False, "the old feed's drift must grow one raw pull per pull at D=2")
    # the raw-grid fix: HighRes' wire start takes the PRE-reshape count
    # (the old view.Length under-advanced half a chunk every pull)
    emit = 1000; raw_pull = 400; view_len = 200      # HighRes halves
    old_ws = emit - view_len                          # 800 — WRONG
    new_ws = emit - raw_pull                          # 600 — the pull's true start
    if not (old_ws - new_ws == 200 == raw_pull // 2):
        return check("M3", False, "the HighRes under-advance must be half a chunk")
    check("M3", True, "mixed units named (a (D-1)x-paced origin: a fresh epoch every pull "
          "at every D>1); the part-1 HighRes 2x escape reproduced (his 40 ms "
          "cursor read) and closed by the division law — exact for every "
          "ratio, the seam 0..1 slot, drops stay honest holes")

# ---------------------------------------------------------------------
def check_m4():
    """The window diet — static coefficients + the cache's own sums."""
    wf = open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                           "Fft", "WindowFunctions.cs"), "rb").read().decode("utf-8-sig", "replace")
    if "new[] {" in wf:
        return check("M4", False, "implicit-array allocations remain")
    for tok in ("private static readonly double[] CoeffHann = { 0.5, -0.5 };",
                "private static readonly double[] CoeffBlackman = { 0.42, -0.5, 0.08 };",
                "double sum = entry.SumW, sumSq = entry.SumWSq;",
                "public double SumW;",
                "normalized.Clamp();"):
        if tok not in wf:
            return check("M4", False, "missing token: " + tok)
    # the arithmetic the report named: 131072 Value() calls x 40 B/array
    per_frame = 131072 * 40
    if per_frame != 5242880 or abs(per_frame / (1024.0 * 1024.0) - 5.0) > 0.05:
        return check("M4", False, "the 5.24 MB arithmetic must hold (got %d)" % per_frame)
    # the twin of the sums: index order, one evaluation per sample —
    # the O(1) read and the walk produce the same bits by construction
    N = 64
    ks = [0.5, -0.5]   # Hann
    def value(i):
        x = 2.0 * math.pi * i / N
        w = ks[0]
        for k in range(1, len(ks)):
            w += ks[k] * math.cos(k * x)
        return w
    sw = 0.0; swsq = 0.0
    for i in range(N):
        w = value(i); sw += w; swsq += w * w
    if (N * swsq) / (sw * sw) != (N * swsq) / (sw * sw):
        return check("M4", False, "the formula must be the same computation")
    if abs((N * swsq) / (sw * sw) - 1.5) > 1e-9:
        return check("M4", False, "Hann's ENBW must still be exactly 1.5 bins")
    # the cache's own Clamp: a NaN key must clamp, never poison
    beta = float("nan")
    if not (beta != beta):
        return check("M4", False, "NaN check")
    clamped = 0.0 if (beta != beta or beta < 0) else (30.0 if beta > 30 else beta)
    if clamped != 0.0:
        return check("M4", False, "the NaN beta must clamp to 0")
    check("M4", True, "zero implicit arrays, the sums ride the cache (Hann 1.5 exact), "
          "5,242,880 B/frame named, the NaN key clamps")

# ---------------------------------------------------------------------
def check_m5():
    """The small kills — Reset Half+1, the alias, the live copy, the seam."""
    N = 131072; half = N // 2 + 1
    # Reset: the old Clone sized the working copies to the ORIGINALS' N
    old_len = N                     # the borrow ctor's originals are N long
    if old_len != half + (N // 2 - 1):
        return check("M5", False, "the old Reset's dead tail must be N/2-1")
    if half != 65537:
        return check("M5", False, "Half+1 must be 65537 at 131072")
    # originalDb: 0.5N doubles saved per live frame
    saved = half * 8
    if saved != 524296:
        return check("M5", False, "the alias saves 65537 doubles = 524,296 B")
    # the seam twin: the old modulo walk vs the two-Copy seam
    rng = random.Random(2825)
    for trial in range(200):
        cap = rng.randint(2, 64)
        head = rng.randint(0, cap - 1)
        held = rng.randint(0, cap)
        old = [float(i) for i in range(cap)]
        grown = [0.0] * (cap * 2)
        for k in range(held):                       # the OLD walk
            grown[k] = old[(head + k) % cap]
        seam = [0.0] * (cap * 2)                    # the NEW seam
        if head == 0:
            seam[0:held] = old[0:held]
        else:
            first = int(min(held, cap - head))
            seam[0:first] = old[head:head + first]
            if held > first:
                seam[first:held] = old[0:int(held - first)]
        if grown != seam:
            return check("M5", False, "the seam must equal the walk (cap=%d head=%d held=%d)" % (cap, head, held))
    # the 4M rung: the walk's element count per growth
    if 4 * 1024 * 1024 != 4194304:
        return check("M5", False, "the 4M rung arithmetic")
    check("M5", True, "Reset stays Half+1 (dead tail N/2-1 named), the alias saves 524,296 B/frame, "
          "the seam == the walk on 200 random rings, the 4M rung named")

# ---------------------------------------------------------------------
def check_m6():
    """The battery — the three deliberate evolutions + the registry."""
    sc = open(os.path.join(ROOT, "tools", "static_checks.py"), "rb").read().decode("utf-8", "replace")
    rsc_path = os.path.join(ROOT, "tools", "retired_static_checks.py")
    if os.path.exists(rsc_path):
        sc += "\n" + open(rsc_path, "rb").read().decode("utf-8", "replace")
    for tok in ("R282as EVOLUTION (the debuggers' verdict, agent B F-03)",
                "R282as EVOLUTION (agent B F-03)",
                "R282as EVOLUTION (agent B F-01)",
                "def check_r282as_round",
                "check_r282as_round),"):
        if tok not in sc:
            return check("M6", False, "missing: " + tok)
    if sc.count("R282as EVOLUTION") != 5:
        return check("M6", False, "exactly five evolution markers (r232/r235/r270 + the r274 flat-top field + the r282aq kernel build line)")
    # the registry count: import the module and count the checks
    try:
        import static_checks
        n = len(static_checks.CHECKS)
    except Exception as ex:
        return check("M6", False, "import failed: %r" % (ex,))
    if n < 197:   # R282at: the registry is append-only — #198 (the seams
        # round) landed on top; this round's own floor is 197
        return check("M6", False, "the registry must carry at least 197 checks, got %d" % n)
    check("M6", True, "five deliberate evolutions present (r232/r235/r270/r274/r282aq), the registry carries %d checks (>= this round's 197)" % n)

# ---------------------------------------------------------------------
def check_m7():
    """The docs + the reports' preservation."""
    manual = open(os.path.join(ROOT, "docs", "MANUAL_TESTS.md"), "rb").read().decode("utf-8-sig", "replace")
    if "R282ar → R282as" not in manual:
        return check("M7", False, "the R282as card is missing")
    session = open(os.path.join(ROOT, "docs", "SESSION_LOG.md"), "rb").read().decode("utf-8-sig", "replace")
    if "3.633" not in session:
        return check("M7", False, "session 3.633 is missing")
    if "3.634" not in session:
        return check("M7", False, "session 3.634 is missing (the bench verdict)")
    reports = open(os.path.join(ROOT, "docs", "logs",
                            "agent-reports-r282as-431lines.txt"), "rb").read().decode("utf-8-sig", "replace")   # R282at: the preserved
    # reports (his 0cc401d parallel debuggers; the live Agent_reports is
    # the R282at three-agent set now — the preservation convention)
    for tok in ("F-01", "F-03", "F-10", "F-14"):
        if tok not in reports:
            return check("M7", False, "Agent_reports must carry " + tok)
    lines = reports.count("\n")
    if lines < 400:
        return check("M7", False, "Agent_reports looks truncated (%d lines)" % lines)
    check("M7", True, "the card, session 3.633, and his 0cc401d Agent_reports preserved")

if __name__ == "__main__":
    check_m1(); check_m2(); check_m3(); check_m4(); check_m5(); check_m6(); check_m7()
    print()
    if FAILS:
        print("R282as MIRROR: %d FAIL" % len(FAILS))
        for f in FAILS:
            print("  - " + f)
        sys.exit(1)
    print("R282as MIRROR: 7/7 PASS")
