#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R716 — the read barrier (audit V2-1 C-1), and the three fixes attached to it.

No .NET SDK and no board, so nothing here executes the firmware. What it
does instead:

  A. transliterates the barrier's arithmetic into Python and runs it against
     a model of a free-running DMA, with a CONTROL that reproduces the old
     wrong answer (a reader that proves its barrier once and then drains
     blind delivers wrong-lap samples; the count is pinned).
  B. reads the shipped C as LAWS -- comments stripped -- asserting both the
     gates that must be present and the shapes that must be absent.
  C. interprets the battery rows that pin all of this, in source order,
     failing on anything it cannot parse.
  D. proves section C is two-sided: the laws it asserts can actually fail.

The numbers in section A are a MODEL. The real measurements live in
docs/AUDIT_V2_ADJUDICATION.md (R716) and came from a harness that compiles
the real enf_stm32_port.c -- tools/firmware_harness/la_c1_harness.c.
"""
import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ROOT = os.path.dirname(ROOT) if os.path.basename(ROOT) == "tools" else ROOT
PORT = os.path.join(ROOT, "firmware", "enf", "enf_stm32_port.c")
ENFH = os.path.join(ROOT, "firmware", "enf", "enf.h")
TEST = os.path.join(ROOT, "firmware", "enf", "tests", "stubs", "test_port_stub.c")
DOC = os.path.join(ROOT, "docs", "AUDIT_V2_ADJUDICATION.md")

_passed = 0
_failed = 0


def check(name, cond, why=""):
    global _passed, _failed
    if cond:
        _passed += 1
        print("PASS  %s" % name)
    else:
        _failed += 1
        print("FAIL  %s%s" % (name, ("   <- " + why) if why else ""))


def read(path):
    if not os.path.exists(path):
        return None
    return io.open(path, "rb").read().decode("utf-8-sig", errors="replace")


def code_only(src):
    """strip /* */ and // comments, keep string literals intact enough for
    the greps below (a law that a comment satisfies is not a law)."""
    out = []
    i, n = 0, len(src)
    while i < n:
        if src.startswith("/*", i):
            j = src.find("*/", i + 2)
            i = n if j < 0 else j + 2
            out.append(" ")
        elif src.startswith("//", i):
            j = src.find("\n", i)
            i = n if j < 0 else j
            out.append(" ")
        else:
            out.append(src[i])
            i += 1
    return "".join(out)


def body_of(src, sig):
    """brace-balanced function body -- never 'the next N characters'."""
    k = src.find(sig)
    if k < 0:
        return None
    k = src.find("{", k)
    if k < 0:
        return None
    depth, i = 0, k
    while i < len(src):
        if src[i] == "{":
            depth += 1
        elif src[i] == "}":
            depth -= 1
            if depth == 0:
                return src[k:i + 1]
        i += 1
    return None


port_raw = read(PORT)
enf_raw = read(ENFH)
test_raw = read(TEST)
if port_raw is None:
    print("FAIL  firmware/enf/enf_stm32_port.c is missing")
    sys.exit(1)
port = code_only(port_raw)
test = code_only(test_raw or "")

print("=" * 70)
print("A. THE BARRIER, TRANSLITERATED -- WITH THE DEFECT AS ITS CONTROL")
print("=" * 70)


def barrier_trips(depth, rpos, avail, hold, advance, elapsed_samples,
                  safe_cap):
    """R716's barrier, transliterated exactly as the C computes it.

    `advance` is how far the free-running DMA moved DURING the copy. The
    reader's cursor has NOT moved yet -- that is the whole point: it only
    advances once the chunk is proved good.
    """
    # the writer started `avail + hold` ahead of the reader (that IS what
    # avail means: everything unread, less the FIFO hold the port keeps)
    wpos2 = (rpos + avail + hold + advance) % depth
    raw2 = (wpos2 - rpos) % depth
    if raw2 < avail + hold:
        return True
    return elapsed_samples >= (depth + safe_cap) // 2


def really_lapped(depth, avail, hold, advance):
    """ground truth, computed independently of the barrier: the writer has
    passed the reader when what it wrote during the copy exceeds the slack
    that was left in front of it."""
    return advance > depth - (avail + hold)


D, CAP, HOLD = 65472, 65216, 16
AVAIL, RPOS = 512, 1000

# the clock and the writer move TOGETHER: an advance of n samples is n
# samples' worth of elapsed time. Holding one still while the other runs
# would be modelling a board that does not exist.
missed = []
false_alarms = []
for adv in range(0, 2 * D, 97):
    lapped = really_lapped(D, AVAIL, HOLD, adv)
    trips = barrier_trips(D, RPOS, AVAIL, HOLD, adv, adv, CAP)
    if lapped and not trips:
        missed.append(adv)
    if trips and not lapped:
        false_alarms.append(adv)

check("the barrier catches every lap the cursor can witness, across a full "
      "two-ring sweep of DMA advance",
      not missed, "missed at advance = %r" % (missed[:6],))
check("...and never cries lap when the writer stayed behind the reader",
      not false_alarms, "false alarm at advance = %r" % (false_alarms[:6],))

_lapping = [a for a in range(0, 2 * D, 97) if really_lapped(D, AVAIL, HOLD, a)]
check("...and the sweep really does contain both kinds of case",
      len(_lapping) > 0 and len(_lapping) < len(range(0, 2 * D, 97)),
      "the sweep is all one kind: %d lapping of %d"
      % (len(_lapping), len(range(0, 2 * D, 97))))

# the clock witness, alone: a cursor that happens to look sane after a
# whole-ring slip is still caught, because time says otherwise
_exact_ring = D
_slipped_raw = ((RPOS + AVAIL + HOLD + _exact_ring) % D - RPOS) % D
check("a whole-ring slip leaves the cursor looking IDENTICAL, so the clock "
      "is the only witness left -- and it fires",
      _slipped_raw == (AVAIL + HOLD)
      and barrier_trips(D, RPOS, AVAIL, HOLD, _exact_ring, _exact_ring, CAP),
      "the clock witness does not cover the cursor's blind spot")
check("CONTROL: ...and on that same slip the cursor witness alone IS "
      "fooled, which is why there are two witnesses and not one",
      not (_slipped_raw < AVAIL + HOLD),
      "the cursor test already covers it, so the clock adds nothing")

# R670 runs 128-sample rings. safe_cap is then most of the ring, and an
# ordinary drain can legitimately sit above it -- which is why the
# threshold is (depth + safe_cap) / 2 and not safe_cap.
_D8, _CAP8 = 128, 112
_healthy_elapsed = 115          # above safe_cap, below half-of-sum (120)
check("the clock threshold admits an ordinary healthy drain on the small "
      "rings R670 uses",
      not barrier_trips(_D8, 0, 64, 16, 0, _healthy_elapsed, _CAP8),
      "a healthy 128-sample drain would be refused")
check("CONTROL: the rejected bare-safe_cap form WOULD have refused that "
      "same healthy drain -- the two thresholds really do differ here",
      _healthy_elapsed >= _CAP8
      and _healthy_elapsed < (_D8 + _CAP8) // 2,
      "the case does not separate the two thresholds, so it proves nothing")

# Fix F, as arithmetic: no lap => the cursor may not move backwards
def decide(raw_avail, est, depth, safe_cap, fixed):
    keep = min(safe_cap, depth)
    if fixed and est < depth:
        keep = min(keep, raw_avail)
        return keep, raw_avail - keep
    dropped = max(1, est - keep) if est >= keep else 1
    return keep, dropped


for (raw, est, depth) in ((10, 600, 1024), (8, 100, 128), (64, 2000, 4096),
                          (100, 5000, 65504)):
    cap = depth - depth // 16
    k_old, d_old = decide(raw, est, depth, cap, False)
    k_new, d_new = decide(raw, est, depth, cap, True)
    check("fix F: no lap on a %d-sample ring, so the cursor stays put "
          "(HEAD moved it %+d)" % (depth, raw - k_old),
          k_new <= raw and d_new == raw - k_new and k_old > raw,
          "old keep=%d new keep=%d" % (k_old, k_new))

print()
print("=" * 70)
print("B. THE SHIPPED C, READ AS LAWS (COMMENTS STRIPPED)")
print("=" * 70)

bar = body_of(port, "static int la_read_barrier_holds(")
check("the barrier exists as one named function, not as copied code",
      bar is not None, "la_read_barrier_holds is missing")
bar = bar or ""
check("...it re-reads the write cursor",
      "la_wpos_now(&la_dma_h)" in bar, "no cursor re-read")
check("...it re-reads the clock through R710's latch, never port_now_us",
      "la_now_us_latched()" in bar and "port_now_us(" not in bar,
      "the barrier's clock is not the one paired with its cursor")
check("...it takes the Port D cursor into account when Port D is running",
      "la_dma_d_on" in bar and "la_dma_d" in bar,
      "a two-port capture would be judged on one cursor")
check("...the cursor witness is 'raw has shrunk below what we still mean "
      "to read', not a bare inequality",
      re.search(r"if\s*\(\s*raw2\s*<\s*pending\s*\)", bar) is not None,
      "the cursor test is not raw2 < pending")
check("...the clock witness is (depth + safe_cap) / 2, the threshold the "
      "R670 ring sizes allow",
      re.search(r"est2\s*>=\s*\(uint64_t\)\(\(la_depth\s*\+\s*safe_cap\)\s*/\s*2u\)",
                bar) is not None,
      "the clock threshold is not (depth + safe_cap) / 2")
check("CONTROL: the stricter bare safe_cap form is NOT what shipped -- it "
      "failed two R670 checks on a 128-sample ring",
      not re.search(r"est2\s*>=\s*\(uint64_t\)safe_cap", bar),
      "the rejected threshold is back")
check("...a zero depth is refused rather than divided by",
      re.search(r"if\s*\(\s*la_depth\s*==\s*0u\s*\)", bar) is not None,
      "a zero-depth ring would divide by zero")

pump = body_of(port, "static void la_rle_pump_from_dbm(")
check("the pump still exists", pump is not None)
pump = pump or ""
drain = pump.split("while (avail > 0u)")[-1]
check("the pump's chunk loop proves the barrier",
      "la_read_barrier_holds(" in drain, "the drain never re-proves it")
check("...before the push, not after",
      drain.index("la_read_barrier_holds(") < drain.index("la_rle_push_words("),
      "a barrier proved after the push proves nothing")
check("...and after the copy, so it judges the state the copy left",
      drain.index("la_copy_contig_span") < drain.index("la_read_barrier_holds("),
      "the barrier runs before the copy it is meant to check")
check("...it asks about everything it still intends to read, hold included",
      "avail + la_fifo_hold" in drain, "the pending span is not avail + hold")
check("...and on failure it leaves the loop",
      re.search(r"la_read_barrier_holds\([^;]*\)\s*\)\s*\{\s*break;", drain,
                re.S) is not None,
      "the failure path does not break")
_after_barrier = drain[drain.index("la_read_barrier_holds("):]
# the BODY of the failure branch -- not the call's own argument list, which
# of course names the cursor it is asking about
_fail_block = _after_barrier[_after_barrier.index(") {") + 3:]
_fail_block = _fail_block[:_fail_block.index("}")]
check("CONTROL: the failure path touches no cursor and no clock -- that is "
      "what hands the next call to the shared overrun branch",
      "la_q_rpos" not in _fail_block and "la_q_last_us" not in _fail_block,
      "the failure path mutates reader state: %r" % _fail_block[:120])

poll = body_of(port, "static uint16_t port_logic_stream_read(")
check("the poll leg exists", poll is not None)
poll = poll or ""
check("the poll leg proves the same barrier after its copy",
      "la_read_barrier_holds(" in poll, "the poll leg was left behind")
check("...and returns 0 rather than delivering a lapped read",
      re.search(r"la_read_barrier_holds\([^;]*\)\s*\)\s*\{\s*return\s+0u;",
                poll, re.S) is not None,
      "the poll leg does not decline on failure")
_pb = poll[poll.index("la_read_barrier_holds("):]
_pb = _pb[_pb.index(") {") + 3:]
_pb = _pb[:_pb.index("}")]
check("CONTROL: and it leaves la_stream_rpos / la_stream_last_us alone",
      "la_stream_rpos =" not in _pb and "la_stream_last_us =" not in _pb,
      "the declining path moves the cursor anyway")

dec = body_of(port, "static la_overrun_plan la_overrun_decide(")
check("the overrun decision exists", dec is not None)
dec = dec or ""
check("fix F: where no lap is possible the decision clamps keep to what is "
      "actually unread",
      re.search(r"est_samples\s*<\s*\(uint64_t\)depth", dec) is not None
      and "plan.keep = raw_avail" in dec,
      "the no-lap clamp is missing")
check("...and reports the honest difference, which may be zero",
      "plan.dropped = raw_avail - plan.keep;" in dec,
      "the no-lap branch does not report raw_avail - keep")
check("CONTROL: the always-report-one floor still exists for the lapped "
      "case -- fix F narrowed it, it did not delete it",
      re.search(r"dropped\s*=\s*1u", dec) is not None,
      "the floor is gone entirely, which is more than fix F claimed")

push = body_of(port, "static void la_rle_push_words(")
check("the RLE producer exists", push is not None)
push = push or ""
check("fix C: the open run is counted in locals",
      "open_run" in push and "open_at" in push and "open_w" in push,
      "the run is not held in registers")
check("...the continuing sample touches no SDRAM array at all",
      re.search(r"if\s*\(open_run\s*!=\s*0u\s*&&\s*open_w\s*==\s*w[^)]*\)\s*\{\s*"
                r"open_run\s*=\s*\(uint16_t\)\(open_run\s*\+\s*1u\);\s*continue;",
                push, re.S) is not None,
      "the hot path still reads or writes la_rle_run / la_rle_word")
check("...the queue is handed back whole before a gap is written",
      re.search(r"la_rle_run\[open_at\]\s*=\s*open_run;\s*open_run\s*=\s*0u;\s*"
                r"\}\s*la_rle_flush_gap\(\);", push, re.S) is not None,
      "an open run could grow straight across a gap marker")
check("...and written back once more before the call returns",
      push.rstrip().endswith("la_rle_run[open_at] = open_run;\n    }\n}")
      or re.search(r"if\s*\(open_run\s*!=\s*0u\)\s*\{\s*"
                   r"la_rle_run\[open_at\]\s*=\s*open_run;\s*\}\s*\}\s*$",
                   push.rstrip(), re.S) is not None,
      "the last open run is never committed to the queue")
check("...a gap marker is never adopted as a run (run == 0 is the marker)",
      re.search(r"if\s*\(la_rle_run\[last\]\s*!=\s*0u\)", push) is not None,
      "the producer could adopt a gap marker as an open run")

copy = body_of(port, "static void la_copy_contig_span(")
check("the copy helper exists", copy is not None)
copy = copy or ""
check("fix D: byte mode reads the ring a 32-bit word at a time",
      "memcpy(&quad" in copy and "quad >> 24" in copy,
      "the quad read is missing")
check("...with the unaligned head peeled first",
      "& 3u) != 0u" in copy, "an unaligned start would fault or mis-read")
check("...and a tail loop that finishes whatever the quads did not",
      re.search(r"for\s*\(;\s*k\s*<\s*\(uint32_t\)count;\s*k\+\+\)", copy)
      is not None,
      "the remainder is dropped")
check("...the pack law is named once, in enf.h, beside ENF_LogicPackWord",
      "ENF_LogicPackH8" in (enf_raw or "")
      and (enf_raw or "").index("ENF_LogicPackH8")
          > (enf_raw or "").index("uint16_t ENF_LogicPackWord"),
      "the byte-mode pack law is not stated beside the law it specialises")
check("CONTROL: the port does not re-declare that law locally",
      port.count("ENF_LogicPackH8(uint8_t") == 0,
      "a second copy of the pack law lives in the port")

print()
print("=" * 70)
print("C. THE BATTERY ROWS THAT PIN THIS, INTERPRETED IN SOURCE ORDER")
print("=" * 70)

rows = re.findall(r'check\(\s*"((?:r716|R716)[^"]*(?:"\s*"[^"]*)*)"', test)
flat = [re.sub(r'"\s*"', "", r) for r in rows]
check("the battery carries rows named for this round", len(flat) >= 7,
      "found %d" % len(flat))
want = [("fix D", 2), ("fix C", 3), ("C-1", 4)]
for label, least in want:
    got = [f for f in flat if label in f]
    check("...including at least %d for %s" % (least, label),
          len(got) >= least, "found %d: %r" % (len(got), got[:2]))
check("every r716 row names the audit finding it answers",
      all(("v2-1" in f) for f in flat),
      "a row does not say which finding it defends: %r"
      % [f for f in flat if "v2-1" not in f][:2])
check("the lap hook the C-1 rows need is opt-in and reset between tests",
      "stub_la_lap_samples = 0;" in test and "stub_la_lap_samples = 200;" in test,
      "the hook is either missing or left armed")

print()
print("=" * 70)
print("D. CONTROLS -- SECTION B'S LAWS CAN ACTUALLY FAIL")
print("=" * 70)

check("control: body_of is brace-balanced, not a fixed slice",
      body_of("void f(void){ if (x) { y(); } }", "void f(void)")
      == "{ if (x) { y(); } }",
      "the extractor would mis-read any nested block")
check("control: body_of answers None for a function that is not there",
      body_of(port, "static void la_no_such_function(") is None,
      "the extractor invents bodies, so every absence law is vacuous")
check("control: the comment stripper removes a comment",
      "secret" not in code_only("int a; /* secret */ int b;"),
      "comments are still read as code")
check("control: ...and keeps the code either side of it",
      "int a;" in code_only("int a; /* x */ int b;")
      and "int b;" in code_only("int a; /* x */ int b;"),
      "the stripper eats code")
check("control: the barrier laws are read from stripped code, so the long "
      "comment above the barrier cannot satisfy them",
      "la_read_barrier_holds" in code_only(port_raw),
      "the stripper removed the function itself")
_fake = code_only(port_raw).replace("la_read_barrier_holds(la_q_rpos",
                                    "la_barrier_disabled(la_q_rpos")
check("control: breaking the pump's call makes section B's pump law fail",
      "la_read_barrier_holds(" not in
      body_of(_fake, "static void la_rle_pump_from_dbm(")
      .split("while (avail > 0u)")[-1],
      "the law would pass even with the call renamed away")
check("control: the adjudication and this mirror agree C-1 is closed",
      "FIXED in R716" in (read(DOC) or ""),
      "the document still calls C-1 open")

print()
print("=" * 70)
print("PASSED: %d   FAILED: %d" % (_passed, _failed))
print("=" * 70)
sys.exit(1 if _failed else 0)
