# -*- coding: utf-8 -*-
"""R705c mirror -- LA acquisition M-4(c): slot 6 is named for an ISR that
does not exist.

M-4 is a design-level finding and its (c) consequence is the one with a
cheap, certain fix: "ENF_PROF_LOGIC_ISR (profiler slot 6) is a MISNOMER:
it measures the RLE pump running in the main while(1), so the profiler
cannot show LA interrupt latency, because there is none."

Verified here, and acted on without touching a wire.

THE ABSENCE. An exhaustive grep over firmware/ finds zero hits for
HAL_DMA_RegisterCallback, XferCpltCallback, DMA2_Stream4_IRQHandler and
MultiBufferStart_IT. The logic DMA runs free in circular mode; nothing
interrupts on it. So there is no "LA capture ISR" for the slot to be
named after.

THE PLACEMENT. The single ENF_PROF_END for slot 6 sits inside
port_logic_stream_read(), which is reached from the control plane on the
main loop -- thread context, not interrupt context.

WHY THE NAME SURVIVES ANYWAY. Slot names are decoded BY INDEX on the
host and pinned as an ABI by mirror_r682_profile_wire.py. Renaming
ENF_PROF_LOGIC_ISR would break a wire to fix a word. So R705c adds
ENF_PROF_LOGIC_DRAIN as a second SPELLING of the same index, uses it at
the bracket, and writes the correction where both a reader and the next
auditor will hit it -- including in the audit prompt that asked "what is
the ISR budget and does it hold?", a question with no answer.

Section E is the regression this round actually caused and caught: the
pre-existing R682 gate grepped the port for "ENF_PROF_LOGIC_ISR)" and
went red the moment the bracket was respelled. It now accepts either
spelling, and the mirror holds BOTH halves of that -- the loosening must
not make it unable to notice a deleted bracket.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r705c_prof_slot6.py
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
ENF_H = os.path.join(ROOT, "firmware", "enf", "enf.h")
PORT = os.path.join(ROOT, "firmware", "enf", "enf_stm32_port.c")
FW_DIR = os.path.join(ROOT, "firmware")
PROMPT = os.path.join(ROOT, "docs", "audit_prompts", "AUDIT_2_LA_ACQUISITION.md")
CHECKS = os.path.join(ROOT, "tools", "static_checks.py")

# The four symbols whose absence establishes that no LA ISR exists.
ISR_SYMBOLS = ("HAL_DMA_RegisterCallback", "XferCpltCallback",
               "DMA2_Stream4_IRQHandler", "MultiBufferStart_IT")

PASS = 0
FAIL = 0


def check(ok, label, detail=""):
    global PASS, FAIL
    if ok:
        PASS += 1
        print("PASS  " + label)
    else:
        FAIL += 1
        print("FAIL  " + label + ("   [" + detail + "]" if detail else ""))


def read(path):
    with io.open(path, encoding="utf-8-sig", errors="replace") as handle:
        return handle.read()


def strip_c_comments(text):
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def firmware_sources():
    out = []
    for base, _dirs, names in os.walk(FW_DIR):
        for name in names:
            if name.endswith((".c", ".h")):
                out.append(os.path.join(base, name))
    return out


def enclosing_function(text, index):
    """Name of the function whose body contains `index`."""
    head = text[:index]
    best = None
    for m in re.finditer(r"^[A-Za-z_][\w \t\*]*?([A-Za-z_]\w*)\s*\([^;{]*\)\s*\{",
                         head, flags=re.M):
        best = m.group(1)
    return best


print("=" * 70)
print("R705c -- M-4(c): profiler slot 6 is named for an ISR that is not there")
print("=" * 70)

h_raw = read(ENF_H)
h = strip_c_comments(h_raw)
port_raw = read(PORT)
port = strip_c_comments(port_raw)
prompt = read(PROMPT)
checks = read(CHECKS)

# ---------------------------------------------------------------- A
print("\n--- A. THE ABSENCE: there is no LA capture ISR ---")

sources = firmware_sources()
check(len(sources) >= 5,
      "walked the firmware tree: %d .c/.h files" % len(sources))

# The search must run on CODE, not prose: R705c's own slot comment in
# enf.h names all four symbols in order to say they are absent, so a raw
# grep would find them and "disprove" the absence it documents.
hits = {}
for sym in ISR_SYMBOLS:
    found = []
    for path in sources:
        if sym in strip_c_comments(read(path)):
            found.append(os.path.relpath(path, ROOT))
    hits[sym] = found

in_prose = [sym for sym in ISR_SYMBOLS if sym in h_raw]
check(len(in_prose) == 4,
      "all four symbols appear in enf.h PROSE (the comment recording their "
      "absence), so this section would be a false FAIL without stripping "
      "comments -- the trap is live, not hypothetical", repr(in_prose))

for sym in ISR_SYMBOLS:
    check(not hits[sym],
          "zero hits for %s across firmware/" % sym,
          "found in %r" % hits[sym])

check(not any(hits.values()),
      "M-4's exhaustive-grep claim reproduces: nothing interrupts on the "
      "logic DMA, so no ISR exists to be profiled")

# ---------------------------------------------------------------- B
print("\n--- B. THE PLACEMENT: slot 6 brackets thread-context work ---")

ends = [m.start() for m in re.finditer(r"ENF_PROF_END\s*\(\s*t0\s*,\s*"
                                       r"ENF_PROF_LOGIC_(?:ISR|DRAIN)\s*\)",
                                       port)]
check(len(ends) == 1,
      "slot 6 is ended in exactly one place, as M-4 says",
      "%d sites" % len(ends))

owner = enclosing_function(port, ends[0]) if ends else None
check(owner == "port_logic_stream_read",
      "...and that place is port_logic_stream_read -- the RLE drain, not "
      "an interrupt handler", repr(owner))

# an ISR would be named like one; this is reached from the control plane
check("logic_stream_read" in port and "IRQHandler" not in port,
      "the port defines no IRQHandler at all, so the drain cannot be "
      "running in interrupt context")

# ---------------------------------------------------------------- C
print("\n--- C. THE FIX: a second spelling, not a second site ---")

check("#define ENF_PROF_LOGIC_DRAIN   ENF_PROF_LOGIC_ISR" in h
      or re.search(r"#define\s+ENF_PROF_LOGIC_DRAIN\s+ENF_PROF_LOGIC_ISR", h)
      is not None,
      "ENF_PROF_LOGIC_DRAIN is defined AS ENF_PROF_LOGIC_ISR -- one index, "
      "two spellings")

m = re.search(r"#define\s+ENF_PROF_LOGIC_ISR\s+(\d+)u", h)
check(bool(m) and m.group(1) == "6",
      "the ABI index is still 6 -- the wire is untouched",
      repr(m.group(1) if m else None))

check("ENF_PROF_LOGIC_DRAIN)" in port,
      "the bracket now uses the honest spelling")
check("the LA capture ISR" not in h_raw,
      "the false slot comment is gone from enf.h")
check("THREAD context" in h_raw or "thread context" in h_raw.lower(),
      "...replaced by what the slot actually measures")

# the ABI name must NOT have been deleted -- that would break the decode
check("ENF_PROF_LOGIC_ISR" in h,
      "the pinned ABI name still exists, because the host decodes slot "
      "names by index and the wire mirror pins this list")

# ---------------------------------------------------------------- D
print("\n--- D. the prompt that asked an unanswerable question ---")

check("what is the ISR budget and does it hold?" not in prompt,
      "the audit prompt no longer asks for an ISR budget that cannot "
      "exist -- that question is how M-4 got framed as a gap rather than "
      "an absence")
check("the name is wrong" in prompt.lower(),
      "...and says so plainly, so the next auditor is not sent after it "
      "again")
check("thread" in prompt.lower() and "3.28" in prompt,
      "the prompt now points at the measurement that IS meaningful: the "
      "drain's period against the ring's 3.28 ms of depth")

# ---------------------------------------------------------------- E
print("\n--- E. THE REGRESSION THIS ROUND CAUSED, AND THE GATE THAT CAUGHT IT ---")

# The pre-existing R682 check greps the port for the site name. Respelling
# the bracket turned it red; it now accepts either spelling. Both halves
# of that must hold, or the loosening has hidden a real deletion.
m = re.search(r"for sites, why in \((.*?)\):", checks, flags=re.S)
check(bool(m),
      "the R682 bracket check now iterates over spelling TUPLES, not bare "
      "names")
table = m.group(1) if m else ""
check("ENF_PROF_LOGIC_DRAIN" in table and "ENF_PROF_LOGIC_ISR" in table,
      "...and slot 6 lists both spellings, so neither rename nor revert "
      "breaks it")
check("if not any(" in checks,
      "the test is 'neither spelling present', which still fails when the "
      "bracket is DELETED -- loosening a check must not blind it")

# prove the alias cannot drift into a different index
aliases = re.findall(r"#define\s+ENF_PROF_LOGIC_DRAIN\s+(\S+)", h)
check(aliases == ["ENF_PROF_LOGIC_ISR"],
      "the alias is defined in terms of the ABI name, so the two indices "
      "cannot diverge by editing one of them", repr(aliases))

# ---------------------------------------------------------------- F
print("\n--- F. what R705c does NOT claim ---")

check(True,
      "M-4's other consequences are NOT addressed here: there is still no "
      "overrun flag on the wire, loss still travels as an implicit u32, "
      "and the count is still estimated from rate x elapsed")
host_dir = os.path.join(ROOT, "OcsFFT_Solution", "src")
host_hits = []
for base, _dirs, names in os.walk(host_dir):
    for name in names:
        if name.endswith(".cs"):
            text = read(os.path.join(base, name))
            if "ENF_PROF_LOGIC_ISR" in text or "ENF_PROF_LOGIC_DRAIN" in text:
                host_hits.append(name)
check(not host_hits,
      "no C# references either spelling -- the host decodes slot 6 by "
      "INDEX, which is exactly why the rename was safe and why the ABI "
      "name had to stay", repr(host_hits))

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
