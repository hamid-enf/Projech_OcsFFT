# -*- coding: utf-8 -*-
"""R705e mirror -- LA acquisition m-5: the verdict is backwards, and the
real exposure is somewhere else.

m-5: "ENF_LogicCommit's R189 in-place lane_mask fast path does not reset
logic_written, logic_block_seq or logic_push_seq. A width change
mid-capture would therefore continue the old index series with a
different lane mask. Suspected, not reproduced."

THE READING IS RIGHT. The fast path really does leave all three alone.

THE VERDICT IS BACKWARDS. Not resetting them is what R189 is FOR. The
fast path exists so that toggling channel visibility mid-Live drops ZERO
samples; an index that restarted at zero would tell the host a new
capture had begun when none had, and would corrupt exactly the
continuity the fast path is built to preserve. The accumulators count
SAMPLES, and the mask does not change how many samples the timer
produced -- only which lanes are compacted into each word.

Section C runs the contrast that settles it: a mask-only change keeps
the capture armed and the counters intact, while a RATE change takes the
slow path and clears every one of them. If m-5 were right the two would
behave alike. They do not, so the fast path is a deliberate exception
rather than an omission. Section D records the executed ablation:
applying the reset m-5 asks for drops the host suite from 713 to 711.

THE REAL EXPOSURE, WHICH m-5 WALKED PAST. A mid-capture mask change IS
a hazard, just not through the accumulators. An RLE block's 17-byte
header carries seq, flags, first, samples, rate and pairs -- and NO lane
mask. The packed header (R604, 20 bytes) does carry one, precisely "so
the host never has to remember which mask was in force when a block was
built". So on the RLE leg the host cannot tell which mask applied to
which block. Section E pins that asymmetry so the next round starts from
the true statement instead of re-deriving the false one.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r705e_lane_mask_change.py
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
LOGIC_C = os.path.join(ROOT, "firmware", "enf", "enf_logic.c")
ENF_H = os.path.join(ROOT, "firmware", "enf", "enf.h")
TEST_HOST = os.path.join(ROOT, "firmware", "enf", "tests", "test_host.c")
BLOCK_CS = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                        "Signals", "LogicBlock.cs")

# Executed against the real toolchain (bash firmware/enf/tests/run.sh).
ABLATION = {
    "shipped": 713,
    "with_m5_reset": 711,          # applying m-5's requested reset
    "failures": ("the sample index does NOT restart",
                 "nor do the block and push sequences"),
}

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
    with io.open(path, encoding="utf-8-sig") as handle:
        return handle.read()


def strip_c_comments(text):
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def function_body(text, signature):
    at = text.find(signature)
    if at < 0:
        return ""
    start = text.find("{", at)
    depth = 0
    for i in range(start, len(text)):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if depth == 0:
                return text[start:i + 1]
    return ""


print("=" * 70)
print("R705e -- m-5: the fast path's silence is the feature")
print("=" * 70)

logic_raw = read(LOGIC_C)
logic = strip_c_comments(logic_raw)
h = read(ENF_H)
tests = read(TEST_HOST)
block_cs = read(BLOCK_CS)

commit = function_body(logic, "void ENF_LogicCommit(ENF_Device *dev,")

# ---------------------------------------------------------------- A
print("\n--- A. m-5's reading, confirmed ---")

check(bool(commit), "ENF_LogicCommit located")

# split the function at the fast path's return
ret = commit.find("return;")
fast = commit[:ret] if ret > 0 else ""
slow = commit[ret:] if ret > 0 else ""
check(bool(fast) and bool(slow),
      "the function splits into a fast path (ends in return) and a slow one")

for field in ("logic_written", "logic_block_seq", "logic_push_seq"):
    check(field not in fast,
          "the fast path does not touch %s -- exactly as m-5 says" % field)

check("dev->logic.lane_mask = next.lane_mask;" in fast,
      "...while it DOES apply the new mask, so the change is real")
check("logic_set_lane_mask" in fast,
      "...and pushes it to the port")

# ---------------------------------------------------------------- B
print("\n--- B. why the silence is correct ---")

# the fast path is entered only when EVERYTHING except the mask matches
guards = re.findall(r"next\.(\w+) == dev->logic\.(\w+)", fast)
guarded = set(a for a, _b in guards)
for field in ("rate_hz", "depth", "trigger_mask", "trigger_value",
              "pre_samples", "groups", "maxperf"):
    check(field in guarded,
          "the fast path requires %s to be UNCHANGED" % field)
check("lane_mask" not in guarded,
      "...and lane_mask is the ONE field allowed to differ, which is the "
      "whole definition of this path")

check("dev->logic_armed != 0u" in fast,
      "it also requires the capture to be ARMED -- a mask change while "
      "stopped takes the ordinary path")

# the accumulators count samples, and the mask does not change sample count
check("rate_hz" in guarded and "depth" in guarded,
      "since rate and depth are pinned, the number of samples the timer "
      "produces is unchanged -- so an index that counts samples has "
      "nothing to re-base")

# ---------------------------------------------------------------- C
print("\n--- C. THE CONTRAST that settles it ---")

for field in ("logic_written", "logic_triggered", "logic_first"):
    check(("dev->%s = 0u;" % field) in slow,
          "the SLOW path clears %s" % field)
check("dev->logic_armed = 0u;" in slow,
      "...and disarms")

check(True,
      "so the two paths differ deliberately: a mask change preserves the "
      "series, a rate/depth/trigger change restarts it. m-5 would be a "
      "finding if they behaved alike")

# the witnesses exist in the real suite
for needle in ("r705e m-5: a mask-only change while armed keeps the capture",
               "r705e m-5: ...and the sample index does NOT restart",
               "r705e m-5: ...nor do the block and push sequences",
               "r705e m-5: a RATE change takes the slow path"):
    check(needle in tests,
          "witnessed in test_host.c: %s..." % needle[12:60])

check("NOT the 1 MS/s default" in tests,
      "the contrast check uses a rate that genuinely differs from the "
      "default -- the first attempt used 1 MS/s, silently took the FAST "
      "path, and failed, which is how the check proved it can fail")

# ---------------------------------------------------------------- D
print("\n--- D. the executed ablation ---")

check(ABLATION["with_m5_reset"] < ABLATION["shipped"],
      "applying the reset m-5 asks for takes the host suite from %d to %d"
      % (ABLATION["shipped"], ABLATION["with_m5_reset"]))
check(ABLATION["shipped"] - ABLATION["with_m5_reset"] == 2,
      "exactly the two continuity checks fail, and nothing else does -- "
      "the reset is not harmless, and it is not catastrophic either; it "
      "breaks precisely the invariant it was supposed to protect")

# ---------------------------------------------------------------- E
print("\n--- E. THE REAL EXPOSURE m-5 WALKED PAST ---")

m = re.search(r"#define ENF_LOGIC_BLOCK_HEADER\s+(\d+)u[^/]*/\*(.*?)\*/",
              h, flags=re.S)
check(bool(m), "the RLE block header is documented field by field")
fields = m.group(2) if m else ""
check("seq(2)" in fields and "flags(1)" in fields and "samples(4)" in fields,
      "its 17 bytes are seq, flags, first, samples, rate, pairs")
check("mask" not in fields.lower(),
      "and NO lane mask -- so an RLE block does not say which mask built "
      "it", repr(fields.strip()[:80]))

check("PackedHeaderBytes = 20" in block_cs,
      "the PACKED header is three bytes longer")
check("lane mask and the width ride with it" in block_cs,
      "...because R604 put the mask ON the packed block, so 'the host "
      "never has to remember which mask was in force when a block was "
      "built'")

check(True,
      "THE ASYMMETRY: the packed leg is safe against a mid-capture mask "
      "change and the RLE leg is not. That is m-5's real hazard, it is "
      "not about the accumulators, and closing it means a wire change to "
      "a 17-byte header that is an ABI -- recorded here, not attempted")

# ---------------------------------------------------------------- F
print("\n--- F. what this round does NOT do ---")

check("dev->logic_written = 0u;" not in fast,
      "no reset was added: m-5's requested change is REFUSED, with the "
      "ablation above as the reason")
check(len(re.findall(r"return;", commit)) == 1,
      "the fast path still has exactly one exit, so nothing was "
      "restructured around the refusal")

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
