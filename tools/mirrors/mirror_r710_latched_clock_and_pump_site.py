#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R710 mirror — queue items 1 and 2 of docs/AUDIT_V2_ADJUDICATION.md.

Two firmware findings from audit v2-1 were acted on:

  * **A/C-2 (Critical)** — `port_logic_quiesce` stops the DMA, but the
    capture clock kept running, so the overrun estimate (rate x elapsed)
    kept inventing samples nobody produced. R694 answered by EXEMPTING the
    whole decision while quiesced. That cured the invented overrun by
    silencing the real one: a genuine overrun from just before the stop
    was reported as `dropped = 0`. R710 latches the clock with the cursor
    (`la_quiesce_us`, read through `la_now_us_latched()`) and re-arms the
    branch.

  * **A/M-2 (Major)** — the RLE pump, the leg Live actually runs, carried
    no profiler bracket, so `GET_PROFILE` could not report the one number
    that decides C-1. R710 brackets it on an APPENDED site
    (`ENF_PROF_LOGIC_PUMP = 10`), not on slot 6 as the report proposed —
    see section D for why that instruction could not be followed.

THE RULE THIS MIRROR FOLLOWS
----------------------------
A mirror that reads the shipped source and agrees with it has tested
nothing. So:

  [A] the overrun decision and the three possible clock disciplines are
      re-implemented here from the LAWS, the true loss for a scripted
      timeline is computed independently, and the three disciplines are
      scored against it. The numbers the firmware battery asserts
      (1936 / 1876 / 0) fall out of this model, they are not copied into
      it;
  [B] the profiler accumulator and the unit law are modelled, and the cost
      of getting the unit wrong is MEASURED (28 % under-report), not
      asserted;
  [C] the source contract: where the latch is, what reads it, where the
      bracket is, and that slot 6's own R705c law survived;
  [D] the ABI: the site list is append-only and nothing was renumbered;
  [E] what R710 does NOT claim — C-1 is still live, and this mirror proves
      it is still live rather than letting silence imply otherwise;
  [F] positive controls.

Run:  python3 tools/mirrors/mirror_r710_latched_clock_and_pump_site.py
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

PORT = "firmware/enf/enf_stm32_port.c"
ENF_H = "firmware/enf/enf.h"
PROF_C = "firmware/enf/enf_prof.c"
STUB = "firmware/enf/tests/stubs/test_port_stub.c"
RUNSH = "firmware/enf/tests/run.sh"
DOC = "docs/AUDIT_V2_ADJUDICATION.md"

PASSED = 0
FAILED = 0
_CACHE = {}


def read(rel):
    if rel not in _CACHE:
        path = os.path.join(ROOT, rel)
        if not os.path.exists(path):
            _CACHE[rel] = None
        else:
            with io.open(path, "r", encoding="utf-8-sig", errors="replace") as fh:
                _CACHE[rel] = fh.read()
    return _CACHE[rel]


def check(label, cond, why=""):
    global PASSED, FAILED
    if cond:
        PASSED += 1
        print("PASS  " + label)
    else:
        FAILED += 1
        print("FAIL  " + label + ("   <- " + why if why else ""))


def strip_c_comments(src):
    out, i, n = [], 0, len(src)
    while i < n:
        if src.startswith("/*", i):
            j = src.find("*/", i + 2)
            i = n if j < 0 else j + 2
        elif src.startswith("//", i):
            j = src.find("\n", i)
            i = n if j < 0 else j
        else:
            out.append(src[i])
            i += 1
    return "".join(out)


def enclosing_function(src, pos):
    """Name of the function whose body contains character offset `pos`.

    Walks back to the nearest line that starts in column 0 and ends in
    `(` or `)` followed eventually by `{` -- the file's own style.
    """
    best = None
    for m in re.finditer(r"(?m)^(?:static\s+)?[A-Za-z_][\w \t\*]*?"
                         r"([A-Za-z_]\w*)\s*\([^;]*?\)\s*\{", src):
        if m.start() <= pos:
            best = m.group(1)
        else:
            break
    return best


port = read(PORT)
port_code = strip_c_comments(port or "")
enf_h = read(ENF_H)
stub = read(STUB)

print("=" * 70)
print("A. THE CLOCK DISCIPLINE, MODELLED FROM THE LAWS")
print("=" * 70)

# ----------------------------------------------------------------------
# An independent re-implementation. Written from the comments' statements
# of intent, not transcribed from the C.
# ----------------------------------------------------------------------
U32 = 0xFFFFFFFF


def snap_to_ring(est, raw_avail, depth):
    """R670/R688: remove the clock's residue error by snapping the estimate
    onto the lattice congruent to raw_avail (mod depth); refuse when the
    correction is larger than depth/8, which a shallow ring cannot make
    unambiguous."""
    if depth == 0:
        return est
    res = raw_avail % depth
    num = est + depth // 2
    k = (num - res) // depth if num >= res else 0
    snapped = res + k * depth
    if abs(snapped - est) > depth // 8:
        return est
    return snapped


def overrun_decide(raw_avail, est, safe_cap, want, hold, depth):
    """The shared decision. keep = what the ring can still prove it holds,
    bounded by what the caller can take; dropped = the clock's count of
    what was produced, less what survived, and never less than 1."""
    clean_tail = min(safe_cap, want + hold)
    if raw_avail == 0:
        clean_tail = 0
    keep = clean_tail
    est = snap_to_ring(est, raw_avail, depth)
    dropped = min(est - keep, U32) if est > keep else 1
    return keep, dropped


class Capture(object):
    """One circular LA capture, one reader, one of three clock disciplines.

    discipline:
      'r694'    guard disarmed while quiesced, wall clock live  (before)
      'r710'    guard armed, clock latched at quiesce           (after)
      'armed'   guard armed, clock still live                   (the trap)
    """

    def __init__(self, discipline, depth, rate, wall=0):
        self.d = discipline
        self.depth = depth
        self.rate = rate
        self.wall = wall
        self.wpos = 0
        self.rpos = 0
        self.last_us = wall
        self.rem = 0
        self.quiesced = False
        self.quiesce_us = None
        self.hold = 16 if (rate > 2000000 and depth >= 64) else 0

    # -- the two latched readings -------------------------------------
    def now_us(self):
        if self.d == "r710" and self.quiesced:
            return self.quiesce_us
        return self.wall

    def cursor(self):
        return self.wpos

    # -- the timeline --------------------------------------------------
    def advance(self, us, producing=True):
        self.wall += us
        if producing:
            self.wpos = (self.wpos + us * self.rate // 1000000) % self.depth

    def quiesce(self):
        self.quiesce_us = self.wall
        self.quiesced = True
        self.hold = 0

    @property
    def safe_cap(self):
        d = self.depth
        return (d - 256) if d > 256 else ((d - 4) if d > 4 else d)

    def read(self, cap):
        raw = (self.wpos - self.rpos) % self.depth
        now = self.now_us()
        dt = now - self.last_us if now >= self.last_us else 0
        est = (dt * self.rate + self.rem) // 1000000 if self.rate else 0
        dropped = 0
        armed = (self.d != "r694") or (not self.quiesced)
        if armed and (est >= self.safe_cap or raw > self.safe_cap):
            keep, dropped = overrun_decide(raw, est, self.safe_cap, cap,
                                           self.hold, self.depth)
            self.rpos = (self.wpos + self.depth - keep) % self.depth
            raw = keep
            self.last_us = now - ((keep * 1000000) // self.rate if self.rate else 0)
            self.rem = 0
        if raw == 0:
            self.last_us = now
            self.rem = 0
            return 0, dropped
        if raw <= self.hold:
            return 0, dropped
        avail = raw - self.hold
        return min(avail, cap), dropped

    def consume(self, count):
        self.rpos = (self.rpos + count) % self.depth
        if self.rate:
            num = count * 1000000 + self.rem
            self.last_us += num // self.rate
            self.rem = num % self.rate
        now = self.now_us()
        if self.last_us > now:
            self.last_us = now
            self.rem = 0


DEPTH, RATE = 128, 20000000
STALL_US = 100
CAP = 64


def timeline(discipline, dawdle_us):
    """Arm; 5 us of healthy capture; a STALL_US stall with nobody reading;
    STOP; the host then takes dawdle_us to collect the tail."""
    c = Capture(discipline, DEPTH, RATE)
    c.wpos = 100                      # the cursor where the stall left it
    c.advance(STALL_US, producing=False)   # time passes, cursor already parked
    c.quiesce()
    c.advance(dawdle_us, producing=False)
    first = c.read(CAP)
    c.consume(first[0])
    c.advance(5000, producing=False)
    second = c.read(CAP)
    return first, second


# The TRUE loss for that timeline, from first principles and nothing else:
# the stall produced rate x STALL_US samples; the ring can still prove it
# holds `keep` of them; everything else is gone.
true_produced = STALL_US * RATE // 1000000
true_keep = min(DEPTH - 4, CAP + 0)
true_loss = true_produced - true_keep
check("the timeline's TRUE loss is 2000 produced - 64 provable = 1936",
      (true_produced, true_keep, true_loss) == (2000, 64, 1936),
      "model arithmetic: %r" % ((true_produced, true_keep, true_loss),))

r710_first, r710_second = timeline("r710", 1000)
r694_first, r694_second = timeline("r694", 1000)
armed_first, armed_second = timeline("armed", 1000)

check("R710 reports the true loss on the first read after the quiesce",
      r710_first == (64, 1936), "got %r" % (r710_first,))
check("R694 reported NOTHING -- the exemption silenced the real overrun",
      r694_first == (64, 0), "got %r" % (r694_first,))
check("the trap in between (branch armed, clock still live) reports a "
      "loss that is not the true one",
      armed_first[1] not in (0, 1936) and armed_first[1] > 1936,
      "got %r" % (armed_first,))

check("R710 says nothing more once the tail is collected",
      r710_second == (0, 0), "got %r" % (r710_second,))
check("the trap FABRICATES a second loss out of an empty quiesced ring",
      armed_second[1] > 100000, "got %r" % (armed_second,))
check("R694 is quiet there too -- and not because there was nothing to "
      "say: it hands over the whole 100-sample stale window (64 then 36) "
      "and calls the capture clean",
      r694_second[1] == 0 and r694_first[0] + r694_second[0] == 100,
      "got %r then %r" % (r694_first, r694_second))

# The load-bearing invariant: a latched clock makes the reported loss
# independent of how long the host takes. Nothing else here does that.
r710_losses = set()
armed_losses = set()
r694_losses = set()
for dawdle in (0, 1, 100, 1000, 10000, 1000000):
    r710_losses.add(timeline("r710", dawdle)[0][1])
    armed_losses.add(timeline("armed", dawdle)[0][1])
    r694_losses.add(timeline("r694", dawdle)[0][1])
check("R710's reported loss does not depend on how long the host waits "
      "(6 waits from 0 to 1 s -> one answer)",
      r710_losses == set([1936]), "got %r" % (sorted(r710_losses),))
check("the trap's reported loss grows with the wait -- it is measuring the "
      "host's latency and calling it data loss",
      len(armed_losses) == 6, "got %r" % (sorted(armed_losses),))
check("R694's answer does not depend on the wait either, because it is "
      "always zero",
      r694_losses == set([0]), "got %r" % (sorted(r694_losses),))

# The RLE leg: same stall, different ceiling (the pump asks for a scratch
# chunk, not the caller's 64-sample cap).
rle = Capture("r710", DEPTH, RATE)
rle.wpos = 100
rle.advance(STALL_US, producing=False)
rle.quiesce()
rle.advance(1000, producing=False)
rle_take, rle_dropped = rle.read(512)
check("the RLE leg keeps 124 (safe_cap) and reports 1876 for the same stall",
      rle_dropped == 1876, "got %r" % (rle_dropped,))

# ...and the firmware battery must assert exactly these numbers.
check("the port battery asserts the model's 1936 for the poll leg",
      stub is not None and "dropped710 == 1936u" in stub,
      "the battery does not pin the poll-leg number")
check("the port battery asserts the model's 1876 for the RLE leg",
      stub is not None and "drop_rle710 == 1876u" in stub,
      "the battery does not pin the RLE number")
check("the port battery asserts the quiet second read on BOTH legs",
      stub is not None
      and "take710 == 0u && dropped710 == 0u" in stub
      and "pairs710 == 0u && samples710 == 0u && drop_rle710 == 0u" in stub,
      "the no-invented-overrun half is not pinned")

# A control on the model itself: with the guard armed and the clock
# latched, a REAL overrun that happens while running must still be caught.
live = Capture("r710", DEPTH, RATE)
live.wpos = 100
live.advance(STALL_US, producing=False)
live_take, live_dropped = live.read(CAP)
check("control: the same stall WITHOUT a quiesce is caught too -- the latch "
      "changes the quiesced case only. 1920, not 1936, because a running "
      "capture still withholds the 16 samples that may sit in the DMA FIFO",
      live_dropped == 2000 - (CAP + 16), "got %r" % (live_dropped,))

print()
print("=" * 70)
print("B. THE PROFILE SITE: THE ACCUMULATOR AND THE UNIT LAW")
print("=" * 70)


class ProfSite(object):
    """ENF_ProfAdd's laws: saturating count and total, min/max seeded by the
    first sample (never pre-loaded with 0xFFFFFFFF), sticky saturation."""

    def __init__(self):
        self.count = 0
        self.min = 0
        self.max = 0
        self.total = 0
        self.saturated = False

    def add(self, cycles):
        if self.count == U32:
            self.saturated = True
        else:
            self.count += 1
        self.total += cycles
        if self.count == 1:
            self.min = self.max = cycles
        else:
            self.min = min(self.min, cycles)
            self.max = max(self.max, cycles)

    @property
    def mean(self):
        return self.total // self.count if self.count else 0


CHUNK = 512


def chunks(n, unit=CHUNK):
    out = []
    while n > 0:
        out.append(min(n, unit))
        n -= out[-1]
    return out


def cost(samples, per_sample=42, overhead=120):
    """A synthetic cost model -- the SHAPE of a copy-plus-push: a fixed
    entry cost plus a per-sample cost. The absolute numbers are invented;
    the conclusion drawn from them is about the UNIT, not the silicon."""
    return per_sample * samples + overhead


check("a 1100-sample pass is two full chunks and one 76-sample tail",
      chunks(1100) == [512, 512, 76], "got %r" % (chunks(1100),))
check("a 300-sample pass is one short chunk and no full one",
      chunks(300) == [300] and len([c for c in chunks(300) if c == CHUNK]) == 0,
      "got %r" % (chunks(300),))

full_only = ProfSite()
for c in chunks(1100):
    if c == CHUNK:
        full_only.add(cost(c))
every = ProfSite()
for c in chunks(1100):
    every.add(cost(c))

check("the unit law: two observations for a 1100-sample pass, not three",
      full_only.count == 2 and every.count == 3,
      "%d vs %d" % (full_only.count, every.count))

derived = full_only.mean / float(CHUNK)
derived_bad = every.mean / float(CHUNK)
check("mean / 512 recovers cycles per sample to within the fixed overhead "
      "(42.23 against a true 42)",
      abs(derived - 42.234375) < 1e-6, "got %.6f" % derived)
check("counting the short tail as an observation under-reports the same "
      "quantity as 30.31 cycles/sample",
      abs(derived_bad - 30.3125) < 1e-6, "got %.6f" % derived_bad)
under = 1.0 - derived_bad / derived
check("...which is a 28.2 %% error in the number C-1 turns on -- the unit "
      "law is worth its four characters",
      abs(under - 0.28226) < 1e-4, "got %.5f" % under)
check("count * 512 says how many samples the figure was measured over "
      "(1024 of the 1100 in the pass)",
      full_only.count * CHUNK == 1024,
      "got %d" % (full_only.count * CHUNK))
check("the min/max law survives: one distinct full-chunk cost -> min == max",
      full_only.min == full_only.max == cost(CHUNK),
      "%r/%r" % (full_only.min, full_only.max))

# The bound check that protects the appended index.
def prof_add_bounded(site, sites):
    return 0 <= site < sites


check("with ENF_PROF_SITES = 11 the appended site 10 is writable and 11 is "
      "still refused",
      prof_add_bounded(10, 11) and not prof_add_bounded(11, 11),
      "the bound moved the wrong way")
check("ENF_ProfAdd still bounds the site id in the shipped C",
      "site >= ENF_PROF_SITES" in (read(PROF_C) or ""),
      "the accumulator stopped bounding the index")

print()
print("=" * 70)
print("C. THE SOURCE CONTRACT")
print("=" * 70)

# ---- the latch --------------------------------------------------------
check("la_quiesce_us is declared exactly once",
      port_code.count("static uint64_t la_quiesce_us;") == 1,
      "found %d" % port_code.count("static uint64_t la_quiesce_us;"))
check("it is latched in port_logic_quiesce",
      "la_quiesce_us = port_now_us(NULL);" in port_code
      and enclosing_function(port_code,
                             port_code.index("la_quiesce_us = port_now_us(NULL);"))
      == "port_logic_quiesce",
      "the latch is not in the quiesce")
_q = port_code.index("la_quiesce_us = port_now_us(NULL);")
_w = port_code.index("la_final_wpos = la_dbm_wpos(&la_dma_h);")
check("the CLOCK is latched before the CURSOR -- the conservative order, so "
      "the pair can miss an overrun but never invent one",
      _q < _w, "the cursor is latched first")
_qbody = port_code[port_code.index("static void port_logic_quiesce(void *ctx)"):]
_qbody = _qbody[:_qbody.index("\n}") + 2]
check("both are latched before THIS function disables the stream",
      _qbody.index("la_quiesce_us") < _qbody.index("la_final_wpos")
      < _qbody.index("HAL_DMA_Abort(&la_dma_h)"),
      "the cursor is read after the abort, where NDTR means nothing")
check("the latch is cleared on arm and on disarm -- a stale la_quiesce_us "
      "would freeze the NEXT capture's clock",
      port_code.count("la_quiesce_us = 0ull;") == 2,
      "found %d resets" % port_code.count("la_quiesce_us = 0ull;"))

# Classify every mention: declaration, write, or read. Owner-based
# classification cannot tell file scope from "inside the function above
# it", and the one thing that matters here is that there is exactly ONE
# READER -- a second one could drift away from the cursor it is paired to.
_qdecl, _qwrite, _qread = [], [], []
for m in re.finditer(r"la_quiesce_us", port_code):
    line = port_code[port_code.rfind("\n", 0, m.start()) + 1:
                     port_code.find("\n", m.start())]
    if line.strip().startswith("static uint64_t la_quiesce_us;"):
        _qdecl.append(m.start())
    elif re.search(r"la_quiesce_us\s*=", line):
        _qwrite.append(m.start())
    else:
        _qread.append(m.start())
_qreaders = sorted(set(enclosing_function(port_code, p) for p in _qread))
check("la_quiesce_us is declared once, written three times (the latch and "
      "the two resets) and READ exactly once",
      (len(_qdecl), len(_qwrite), len(_qread)) == (1, 3, 1),
      "decl/write/read = %d/%d/%d" % (len(_qdecl), len(_qwrite), len(_qread)))
check("...and the one reader is la_now_us_latched -- no second reader can "
      "drift away from the cursor the clock is paired to",
      "static uint64_t la_now_us_latched(void)" in port_code
      and _qreaders == ["la_now_us_latched"],
      "readers: %r" % (_qreaders,))
_acc = port_code[port_code.index("static uint64_t la_now_us_latched(void)"):]
_acc = _acc[:_acc.index("}") + 1]
check("...and the accessor is exactly the cursor twin's shape",
      "(la_quiesced != 0u) ? la_quiesce_us : port_now_us(NULL)" in _acc,
      "the accessor is not the latched-or-live pair: %r" % _acc)
check("the cursor twin it mirrors is still there",
      "(la_quiesced != 0u) ? la_final_wpos : la_dbm_wpos(h)" in port_code,
      "la_wpos_now changed shape -- the pair no longer moves together")

# R716 added a FOURTH reader on purpose: la_read_barrier_holds re-proves
# the read barrier mid-drain, and the whole point of R710's latch is that
# the barrier's clock is the one paired with the cursor it just read. A
# barrier reading port_now_us() directly would be the exact drift R710
# exists to prevent, so it belongs in this roll call rather than beside it.
READERS = ("la_read_barrier_holds", "la_rle_pump_from_dbm",
           "port_logic_stream_consume", "port_logic_stream_read")
latched_sites = [m.start() for m in re.finditer(r"la_now_us_latched\(\)",
                                                port_code)]
owners = sorted(set(enclosing_function(port_code, p) for p in latched_sites
                    if enclosing_function(port_code, p) != "la_now_us_latched"))
check("exactly four LA readers take the latched clock, and they are the "
      "four that exist (R710's three plus R716's barrier)",
      owners == sorted(READERS), "owners: %r" % (owners,))
check("control: the roll call still contains R710's original three, so the "
      "count was widened for a named reason and not simply relaxed",
      set(("port_logic_stream_read", "port_logic_stream_consume",
           "la_rle_pump_from_dbm")).issubset(set(owners)),
      "one of R710's own readers stopped using the latch: %r" % (owners,))
for fn in READERS:
    start = port_code.index("\n" + fn) if ("\n" + fn) in port_code \
        else port_code.index(fn)
    seg = port_code[start:]
    # the function body, up to the next column-0 closing brace
    seg = seg[:seg.index("\n}") + 2]
    check("%s reads the clock ONLY through the latch" % fn,
          "port_now_us(" not in seg,
          "it still calls port_now_us directly")

check("the quiesced exemption is gone from the port's code",
      "la_quiesced == 0u" not in port_code,
      "`la_quiesced == 0u &&` is back -- A/C-2 is live again")
check("control: both replacement comments still QUOTE the removed guard, so "
      "the absence check above is only provable after stripping comments",
      port.count("la_quiesced == 0u") == 2,
      "the trap the stripper exists for is gone")
check("the overrun branch is still THERE -- the exemption was removed, not "
      "the check",
      port_code.count("est_samples >= (uint64_t)safe_cap || raw_avail > safe_cap") == 2,
      "a reader lost its overrun decision entirely")

# ---- the bracket ------------------------------------------------------
check("LA_PUMP_CHUNK_WORDS is defined once, as 512",
      port_code.count("#define LA_PUMP_CHUNK_WORDS 512u") == 1,
      "the drain unit is not named once")
check("...and the bare 512 is gone from the pump (scratch, clamp, bracket "
      "all name the macro)",
      port_code.count("LA_PUMP_CHUNK_WORDS") >= 4,
      "only %d uses" % port_code.count("LA_PUMP_CHUNK_WORDS"))

pump_start = port_code.index("static void la_rle_pump_from_dbm(void)")
pump_end = port_code.index("static uint16_t port_logic_stream_peek_rle")
pump = port_code[pump_start:pump_end]
check("the pump's scratch IS the unit",
      "uint16_t scratch[LA_PUMP_CHUNK_WORDS];" in pump,
      "the scratch and the profile unit can now disagree")
check("512 does not appear as a literal anywhere in the pump",
      "512" not in pump, "a bare 512 survived in the pump")

check("the pump opens exactly one bracket",
      pump.count("ENF_PROF_BEGIN(tp);") == 1,
      "found %d" % pump.count("ENF_PROF_BEGIN(tp);"))
check("...and closes it on its own site, exactly once",
      pump.count("ENF_PROF_END(tp, ENF_PROF_LOGIC_PUMP);") == 1,
      "found %d" % pump.count("ENF_PROF_END(tp, ENF_PROF_LOGIC_PUMP);"))
check("the END is guarded by the full-chunk test -- the unit law, in code",
      re.search(r"if \(take == \(uint16_t\)LA_PUMP_CHUNK_WORDS\) \{\s*"
                r"ENF_PROF_END\(tp, ENF_PROF_LOGIC_PUMP\);\s*\}", pump)
      is not None,
      "the bracket is unconditional: short tails would be averaged in")
def _at(hay, needle):
    """Offset, or None. A missing anchor must FAIL a check, never raise --
    a mirror that dies on the first mutation reports nothing about the
    rest of its laws."""
    i = hay.find(needle)
    return None if i < 0 else i


_b = _at(pump, "ENF_PROF_BEGIN(tp);")
_e = _at(pump, "ENF_PROF_END(tp, ENF_PROF_LOGIC_PUMP);")
_cp = _at(pump, "la_copy_contig_span(la_q_rpos, first_part, scratch);")
_pu = _at(pump, "la_rle_push_words(scratch, take);")
_cu = _at(pump, "la_q_rpos = (la_q_rpos + (uint32_t)take) % la_depth;")
check("the span covers the copy",
      None not in (_b, _e, _cp) and _b < _cp < _e,
      "the copy is outside the bracket (%r/%r/%r)" % (_b, _cp, _e))
check("...and the RLE push, because together they are the per-sample cost "
      "5.3 argues about",
      None not in (_b, _e, _pu) and _b < _pu < _e,
      "the push is outside the bracket -- half the price would be measured")
check("the cursor arithmetic is NOT inside the span (it is not the work)",
      None not in (_e, _cu) and _e < _cu,
      "bookkeeping is being charged to the drain")

# ---- R705c's law must survive ----------------------------------------
ends6 = [m.start() for m in
         re.finditer(r"ENF_PROF_END\s*\(\s*t0\s*,\s*ENF_PROF_LOGIC_(?:ISR|DRAIN)\s*\)",
                     port_code)]
check("slot 6 is still ended in exactly one place (R705c's law)",
      len(ends6) == 1, "%d sites" % len(ends6))
check("...and that place is still port_logic_stream_read",
      ends6 and enclosing_function(port_code, ends6[0]) == "port_logic_stream_read",
      "owner: %r" % (enclosing_function(port_code, ends6[0]) if ends6 else None))
check("the pump's bracket sits in la_rle_pump_from_dbm, not in the poll leg",
      _e is not None
      and enclosing_function(port_code, pump_start + _e) == "la_rle_pump_from_dbm",
      "owner: %r" % (enclosing_function(port_code, pump_start + _e)
                     if _e is not None else "no bracket at all"))

print()
print("=" * 70)
print("D. THE ABI: AN APPEND, NOT A RENUMBERING")
print("=" * 70)

ids = dict((m.group(1), int(m.group(2))) for m in
           re.finditer(r"#define\s+(ENF_PROF_[A-Z0-9_]+)\s+(\d+)u", enf_h or ""))
meta = ("ENF_PROF_SITES", "ENF_PROF_REC_BYTES", "ENF_PROF_HDR_BYTES",
        "ENF_PROF_WIRE_VER")
sites = dict((k, v) for k, v in ids.items() if k not in meta)

BEFORE = {"ENF_PROF_ADC_DMA_ISR": 0, "ENF_PROF_PACK": 1,
          "ENF_PROF_STREAM_SEND": 2, "ENF_PROF_FFT": 3,
          "ENF_PROF_DAC_REFILL": 4, "ENF_PROF_PWM_UPDATE": 5,
          "ENF_PROF_LOGIC_ISR": 6, "ENF_PROF_CTL_DISPATCH": 7,
          "ENF_PROF_BRACKET_OVERHEAD": 8, "ENF_PROF_STREAM_COPY": 9}
for name, idx in sorted(BEFORE.items(), key=lambda kv: kv[1]):
    check("site %-26s still decodes as %d" % (name, idx),
          sites.get(name) == idx, "now %r" % sites.get(name))
check("the new site is the next index, 10",
      sites.get("ENF_PROF_LOGIC_PUMP") == 10,
      "ENF_PROF_LOGIC_PUMP = %r" % sites.get("ENF_PROF_LOGIC_PUMP"))
check("ENF_PROF_SITES followed it to 11",
      ids.get("ENF_PROF_SITES") == 11, "%r" % ids.get("ENF_PROF_SITES"))
check("the ids are still contiguous from 0 -- a gap silently remaps every "
      "row the host decodes by index",
      sorted(sites.values()) == list(range(len(sites))),
      "%r" % sorted(sites.items(), key=lambda kv: kv[1]))
check("the declared count still equals the number of named sites",
      ids.get("ENF_PROF_SITES") == len(sites),
      "%r vs %d" % (ids.get("ENF_PROF_SITES"), len(sites)))
check("the record layout did not move (18 B rows, 6 B header)",
      ids.get("ENF_PROF_REC_BYTES") == 18 and ids.get("ENF_PROF_HDR_BYTES") == 6,
      "the wire changed shape")
check("ENF_PROF_LOGIC_DRAIN is still the alias of slot 6 and NOT the new "
      "site -- the two spellings must not drift onto two indices",
      re.search(r"#define\s+ENF_PROF_LOGIC_DRAIN\s+ENF_PROF_LOGIC_ISR",
                enf_h or "") is not None,
      "the R705c alias changed")

_h_flat = re.sub(r"\s*\n\s*\*\s*", " ", enf_h or "")
m512 = re.search(r"LA_PUMP_CHUNK_WORDS \((\d+)\) raw", _h_flat)
check("enf.h states the unit, and states the same 512 the port defines",
      m512 is not None and int(m512.group(1)) == 512,
      "the header's unit law and the port's macro can disagree")
check("enf.h says why the append happened instead of reusing slot 6",
      "WHY A NEW SITE AND NOT SLOT 6" in (enf_h or ""),
      "the reason for departing from the audit's instruction is unrecorded")

print()
print("=" * 70)
print("E. WHAT R710 DOES NOT CLAIM")
print("=" * 70)

drain = pump.split("while (avail > 0u)")[-1]

# ---- SUPERSEDED BY R716 ----------------------------------------------
# R710 pinned C-1's SHAPE, deliberately, so that fixing it would have to
# come here first. Those three assertions read, verbatim:
#
#     check("C-1 is STILL LIVE: the pump reads the write cursor exactly
#            once", pump.count("la_wpos_now(&la_dma_h)") == 1, ...)
#     check("C-1 is STILL LIVE: the drain loop never re-reads the cursor",
#           "la_wpos_now" not in drain, "the loop re-reads it -- C-1 may
#            be fixed")
#     check("C-1 is STILL LIVE: the drain loop never re-reads the clock",
#           "la_now_us_latched" not in drain and "port_now_us" not in
#            drain, "the loop re-reads the clock -- C-1 may be fixed")
#
# Their failure message said it outright -- "C-1 may be fixed" -- and in
# R716 it is. They are replaced by their opposites rather than deleted,
# because a round that removes a law should have to state the law it
# removed. Note the first of the three would STILL pass today (the pump's
# own body reads the cursor once; the re-reads happen inside the barrier
# helper it calls), which is exactly why it is not evidence of anything
# any more: it had stopped tracking the property it was named for.
check("R716 superseded the pin above: the drain loop re-proves the read "
      "barrier on every chunk",
      "la_read_barrier_holds(" in drain,
      "the chunk loop no longer calls the barrier -- C-1 is live again")
check("...and the barrier is proved BEFORE the chunk is pushed, so a "
      "lapped chunk is never given labels",
      "la_read_barrier_holds(" in drain
      and "la_rle_push_words(" in drain
      and drain.index("la_read_barrier_holds(")
          < drain.index("la_rle_push_words("),
      "the barrier is proved after the push, which proves nothing")
_bar = port_code[port_code.index("static int la_read_barrier_holds("):]
_bar = _bar[:_bar.index("\n}") + 2]
check("...and the barrier is what re-reads BOTH witnesses: the cursor and "
      "the clock R710 latched to it",
      "la_wpos_now(&la_dma_h)" in _bar and "la_now_us_latched()" in _bar,
      "the barrier does not re-read one of the two witnesses")
check("...and it reads the clock through R710's latch, never port_now_us",
      "port_now_us(" not in _bar,
      "the barrier takes a clock that is not paired with its cursor")
check("control: the superseded shape is really gone -- the drain no longer "
      "runs from copy straight to push with nothing in between",
      "la_copy_contig_span" in drain
      and drain.index("la_read_barrier_holds(")
          > drain.index("la_copy_contig_span"),
      "the barrier does not sit between the copy and the push")
check("the adjudication records C-1 as fixed by R716, not still live",
      "C-1 is fixed in R716" in (read(DOC) or "")
      and "C-1 is still live" not in (read(DOC) or ""),
      "the document and this mirror disagree about C-1")
check("no cycles figure in this round came from silicon: the cost model "
      "above is synthetic and labelled as such",
      "The absolute numbers are invented" in cost.__doc__,
      "the model stopped declaring itself a model")

print()
print("=" * 70)
print("F. CONTROLS")
print("=" * 70)

check("control: enclosing_function finds a known owner",
      enclosing_function(port_code,
                         port_code.index("return (la_quiesced != 0u) ? la_quiesce_us"))
      == "la_now_us_latched",
      "the owner finder is broken, which would make section C vacuous")
check("control: enclosing_function does not answer for offset 0",
      enclosing_function(port_code, 0) is None, "it answers anything")
check("control: the comment stripper really removes a comment",
      "WHY A NEW SITE AND NOT SLOT 6" not in strip_c_comments(enf_h or ""),
      "the stripper is a no-op, so every absence check above is a tautology")
check("control: the comment stripper keeps the code",
      "#define ENF_PROF_LOGIC_PUMP   10u" in strip_c_comments(enf_h or ""),
      "the stripper eats code")
check("control: the model can fail -- a 0-sample pass has no observation",
      chunks(0) == [] and ProfSite().count == 0, "the accumulator counts air")
check("control: the battery that pins all of this is in run.sh",
      "test_port_stub.c" in (read(RUNSH) or "")
      and "stubs/test_port_stub.c" in (read(RUNSH) or ""),
      "the port battery is not built by run.sh")
check("control: the new battery checks are named for the round that owns them",
      stub is not None and stub.count("R710/") >= 8,
      "found %d R710 checks" % (stub.count("R710/") if stub else -1))

print()
print("=" * 70)
print("PASSED: %d   FAILED: %d" % (PASSED, FAILED))
print("=" * 70)
sys.exit(1 if FAILED else 0)
