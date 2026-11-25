# -*- coding: utf-8 -*-
"""R705b mirror -- LA acquisition m-6: four numbers for one limit.

m-6: "Firmware hard-codes pairs_wanted = 236u twice (enf_ctl.c:1106,
:1124) while ENF_LOGIC_STREAM_MAX_PAIRS is 340 and
ENF_LOGIC_BLOCK_MAX_PAIRS is 240; the host clamps to 238
(EnfDevice.Logic.cs:792) and parses with the 240 default. No correctness
impact -- measured poll-leg blocks never exceed 236 pairs / 600 samples
-- but three numbers for one limit invites a future off-by-two."

The finding is right, and it undercounts: with the host's 238 there were
FOUR. It is also right that nothing is corrupt today, because the
firmware clamps whatever it is asked for. So the fix is not a new
behaviour, it is removing the room for the off-by-two:

  * ENF_LOGIC_STREAM_READ_MAX_PAIRS = 236u is the single firmware name,
    used at both sites that used to spell 236.
  * EnfDevice.StreamReadMaxPairs = 236 is the single host name, and the
    clamp now agrees with the board instead of sitting two above it.
  * Three ENF_STATIC_ASSERTs tie the ceiling to the things that actually
    bound it -- the response buffer, the framed reply, and the idx/wrd
    arrays at the call site -- so raising it past any of them fails to
    COMPILE.

Section D executes the budget arithmetic those asserts encode, and
section E is the recorded compile-time positive control: both ablations
were run against the real toolchain, not modelled here.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r705b_pair_ceiling.py
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
ENF_H = os.path.join(ROOT, "firmware", "enf", "enf.h")
ENF_CTL = os.path.join(ROOT, "firmware", "enf", "enf_ctl.c")
HOST = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Transport",
                    "EnfDevice.Logic.cs")

# Recorded compile-time positive controls. Both were run with the real
# firmware toolchain (bash firmware/enf/tests/run.sh), not simulated.
ABLATION = {
    # ceiling -> the static asserts that fired
    300: ["fit_resp", "fit_frame", "fit_arrays"],
    250: ["fit_arrays"],          # fits both buffers, overruns idx/wrd
    236: [],                      # shipped: compiles, 709/205/208/285 green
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


def define_value(text, name):
    m = re.search(r"#define\s+" + re.escape(name) + r"\s+(\d+)u?\b", text)
    return int(m.group(1)) if m else None


print("=" * 70)
print("R705b -- LA acquisition m-6: one name for the STREAM_READ ceiling")
print("=" * 70)

h_raw = read(ENF_H)
h = strip_c_comments(h_raw)
ctl_raw = read(ENF_CTL)
ctl = strip_c_comments(ctl_raw)
host_raw = read(HOST)
host = re.sub(r"//[^\n]*", "", read(HOST))

# ---------------------------------------------------------------- A
print("\n--- A. the finding's own numbers, read from the sources ---")

block_max = define_value(h, "ENF_LOGIC_BLOCK_MAX_PAIRS")
stream_max = define_value(h, "ENF_LOGIC_STREAM_MAX_PAIRS")
read_max = define_value(h, "ENF_LOGIC_STREAM_READ_MAX_PAIRS")
scan_max = define_value(h, "ENF_LOGIC_BLOCK_SCAN_MAX")
header = define_value(h, "ENF_LOGIC_BLOCK_HEADER")
resp_buf = define_value(h, "ENF_RESP_BUF")
cache_buf = define_value(h, "ENF_CACHE_BUF")

check(block_max == 240, "ENF_LOGIC_BLOCK_MAX_PAIRS is 240, as m-6 says",
      repr(block_max))
check(stream_max == 340, "ENF_LOGIC_STREAM_MAX_PAIRS is 340, as m-6 says",
      repr(stream_max))
check(read_max == 236,
      "the STREAM_READ ceiling is still 236 -- this round RENAMES, it does "
      "not re-tune a wire", repr(read_max))
check(header == 17 and resp_buf == 1024 and cache_buf == 1024,
      "the budget's other terms: header %r, resp %r, cache %r"
      % (header, resp_buf, cache_buf))

# ---------------------------------------------------------------- B
print("\n--- B. the bare numbers are gone ---")

m = re.search(r"case ENF_CMD_LOGIC_STREAM_READ:.*?\n    }\n", ctl, flags=re.S)
case_body = m.group(0) if m else ""
check(bool(case_body), "the STREAM_READ case located in enf_ctl.c")
check("236" not in case_body,
      "no bare 236 anywhere in the case -- m-6's two hard-coded sites",
      "still present: %r" % re.findall(r"\b236\w*", case_body))
check(case_body.count("ENF_LOGIC_STREAM_READ_MAX_PAIRS") >= 3,
      "both the default and the clamp now use the one name (%d uses)"
      % case_body.count("ENF_LOGIC_STREAM_READ_MAX_PAIRS"))
check("236" not in strip_c_comments(ctl),
      "and no bare 236 is left anywhere in enf_ctl.c")

check("public const int StreamReadMaxPairs = 236;" in host,
      "the host has one name too")
clamp = re.search(r"if \(maxPairs > ([A-Za-z0-9_]+)\) maxPairs = ([A-Za-z0-9_]+);",
                  host)
check(bool(clamp) and clamp.group(1) == "StreamReadMaxPairs"
      and clamp.group(2) == "StreamReadMaxPairs",
      "the host clamp uses it instead of the bare 238 m-6 counted",
      repr(clamp.groups() if clamp else None))

# ---------------------------------------------------------------- C
print("\n--- C. host and board now agree ---")

host_ceiling = int(re.search(r"StreamReadMaxPairs = (\d+);", host).group(1))
check(host_ceiling == read_max,
      "host %d == firmware %d -- there is no longer a value the host can "
      "ask for that the board silently clamps" % (host_ceiling, read_max))

# the old behaviour is genuinely unchanged: the firmware clamped 237/238
def firmware_clamp(wanted, ceiling):
    if wanted == 0 or wanted > ceiling:
        return ceiling
    return wanted


changed = []
for wanted in range(1, 400):
    old_host = min(max(wanted, 1), 238)
    new_host = min(max(wanted, 1), 236)
    if firmware_clamp(old_host, 236) != firmware_clamp(new_host, 236):
        changed.append(wanted)
check(not changed,
      "EXECUTED: over every request 1..399, the pairs the board actually "
      "uses are identical before and after -- the host clamp moved, the "
      "behaviour did not",
      "differs at %r" % (changed[:5],))

# ---------------------------------------------------------------- D
print("\n--- D. the budget the static asserts encode ---")

DROPPED = 4      # the u32 dropped-sample count written before the block
FRAME = 3        # cache_buf framing around the body


def reply_bytes(pairs):
    return DROPPED + header + pairs * 4


check(reply_bytes(read_max) <= resp_buf,
      "the reply fits the response buffer: 4 + %d + %d*4 = %d <= %d"
      % (header, read_max, reply_bytes(read_max), resp_buf))
check(FRAME + reply_bytes(read_max) <= cache_buf,
      "the framed reply fits the cache buffer: 3 + %d = %d <= %d"
      % (reply_bytes(read_max), FRAME + reply_bytes(read_max), cache_buf))
check(read_max <= block_max,
      "and the ceiling cannot exceed the idx/wrd arrays, which the call site "
      "sizes ENF_LOGIC_BLOCK_MAX_PAIRS = %d" % block_max)

# the asserts exist, and name the right things
for needle, what in (
    ("logic_stream_read_pairs_fit_resp", "response buffer"),
    ("logic_stream_read_pairs_fit_frame", "framed reply"),
    ("logic_stream_read_pairs_fit_arrays", "idx/wrd arrays"),
):
    check(needle in h_raw,
          "ENF_STATIC_ASSERT guards the %s" % what)

# the arrays bound really is the tightest -- that is why 250 trips only it
tightest = min(
    ("resp", (resp_buf - DROPPED - header) // 4),
    ("frame", (cache_buf - FRAME - DROPPED - header) // 4),
    ("arrays", block_max),
    key=lambda pair: pair[1])
check(tightest[0] == "arrays" and tightest[1] == 240,
      "the binding constraint is the arrays at %d pairs (buffers allow %d "
      "and %d) -- so the three asserts are not redundant"
      % (tightest[1],
         (resp_buf - DROPPED - header) // 4,
         (cache_buf - FRAME - DROPPED - header) // 4))

# ---------------------------------------------------------------- E
print("\n--- E. RECORDED COMPILE-TIME POSITIVE CONTROLS ---")


def predict(ceiling):
    fired = []
    if reply_bytes(ceiling) > resp_buf:
        fired.append("fit_resp")
    if FRAME + reply_bytes(ceiling) > cache_buf:
        fired.append("fit_frame")
    if ceiling > block_max:
        fired.append("fit_arrays")
    return fired


for ceiling, observed in sorted(ABLATION.items()):
    predicted = predict(ceiling)
    check(predicted == observed,
          "ceiling %d: run.sh fired %s, and the budget arithmetic predicts "
          "exactly that" % (ceiling, observed or "nothing"),
          "predicted %r, observed %r" % (predicted, observed))

check(ABLATION[300] and ABLATION[250] and not ABLATION[236],
      "the controls span all three outcomes: everything fires, only the "
      "tightest fires, nothing fires -- a guard that can never fail would "
      "show the same green as one that always passes")
check(len(ABLATION[250]) == 1,
      "250 is the discriminating case: it FITS both buffers (%d <= %d) and "
      "still fails, which is the overrun the bare 236 never explained"
      % (reply_bytes(250), resp_buf))

# ---------------------------------------------------------------- F
print("\n--- F. what this does NOT claim ---")

check("340" in h_raw and stream_max == 340,
      "the UDP stream's 340 is a DIFFERENT path with a different MTU budget "
      "and is left alone -- m-6 lists it as a third number, but one limit "
      "per wire is correct")
check(scan_max == 8192,
      "the poll scan ceiling (%d words) is also untouched: it bounds how "
      "much is SCANNED, not how many pairs a reply carries" % scan_max)
check("m-6" in h_raw and "m-6" in host_raw,
      "the reason is written on both sides, so the next reader finds the "
      "derivation rather than another bare number")

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
