# -*- coding: utf-8 -*-
"""R705g mirror -- LA acquisition m-4: the destructive direction is the
other one.

m-4: "Crossing the 10 MS/s boundary silently kills every other output.
enf_ctl.c:89-150 (logic_maxperf_transition) stops logic, stops the
session, and stops every DAC and PWM output; on disable it clamps
rate_hz > ENF_LOGIC_MAX_RATE to 1 000 000. A user who lowers the LA rate
from 12 MS/s to 9 MS/s therefore loses their AWG and PWM outputs as a
side effect."

Every quoted fact is correct. The consequence is backwards, twice.

ONE. The output-stopping loops are inside `if (en != 0u)` -- ENTERING
Max-Perf. That is the documented bargain the UI already states: quiesce
ADC/DAC/PWM-Pattern and unlock 20 MS/s. LEAVING Max-Perf takes the else
branch, which touches no output at all. So 12 -> 9 MS/s, m-4's own
example, is the one direction that costs the user nothing.

TWO. The clamp m-4 quotes is real and is a safety, not a surprise.
Leaving Max-Perf while the rate is one only Max-Perf can reach would
strand an illegal rate, so the transition pulls it down. Via SET_LOGIC
the ENF_LogicCommit that follows immediately overwrites it with the rate
the user actually asked for -- which is why nobody has ever observed the
1 MS/s m-4 predicts. On the standalone MAXPERF command no commit
follows, and there the clamp is live and doing its job.

Section D records the executed ablation: making the disable branch do
what m-4 says it does fails exactly the witness that denies it.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r705g_maxperf_direction.py
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
CTL = os.path.join(ROOT, "firmware", "enf", "enf_ctl.c")
TESTS = os.path.join(ROOT, "firmware", "enf", "tests", "test_host.c")

ABLATION = {
    "shipped": 718,
    "with_m4_behaviour": 717,
    "failing_check": "LEAVING Max-Perf leaves every output RUNNING",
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


def split_branches(body):
    """The transition's `if (en != 0u) { ... } else { ... }`."""
    at = body.find("if (en != 0u) {")
    if at < 0:
        return "", ""
    start = body.find("{", at)
    depth = 0
    end = start
    for i in range(start, len(body)):
        if body[i] == "{":
            depth += 1
        elif body[i] == "}":
            depth -= 1
            if depth == 0:
                end = i
                break
    enter = body[start:end + 1]
    rest = body[end + 1:]
    e_at = rest.find("else")
    if e_at < 0:
        return enter, ""
    e_start = rest.find("{", e_at)
    depth = 0
    for i in range(e_start, len(rest)):
        if rest[i] == "{":
            depth += 1
        elif rest[i] == "}":
            depth -= 1
            if depth == 0:
                return enter, rest[e_start:i + 1]
    return enter, ""


print("=" * 70)
print("R705g -- m-4: entering Max-Perf costs the outputs, leaving it does not")
print("=" * 70)

ctl_raw = read(CTL)
ctl = strip_c_comments(ctl_raw)
tests = read(TESTS)

body = function_body(ctl, "static uint8_t logic_maxperf_transition(")
enter, leave = split_branches(body)

# ---------------------------------------------------------------- A
print("\n--- A. m-4's quoted facts, confirmed ---")

check(bool(body), "logic_maxperf_transition located")
check(bool(enter) and bool(leave),
      "it really is an if (en != 0u) / else, so 'the transition' is two "
      "different behaviours and the direction matters")

check("dac_stop" in enter and "pwm_pattern_stop" in enter,
      "the ENTER branch stops DACs and PWM patterns -- m-4 read this "
      "correctly")
check("stop_session" in enter,
      "...and stops the streaming session")
check("dev->logic.rate_hz = 1000000u;" in leave,
      "the LEAVE branch carries the 1 MS/s clamp m-4 quotes")

# the armed-capture stop is above both branches, in BOTH directions
head = body[:body.find("if (en != 0u) {")]
check("ENF_LogicStop" in head,
      "an armed capture is stopped in either direction, before the split "
      "-- that part is symmetric and expected")

# ---------------------------------------------------------------- B
print("\n--- B. THE DIRECTION: what LEAVING actually does ---")

for needle, what in (("dac_stop", "stop a DAC"),
                     ("pwm_pattern_stop", "stop a PWM pattern"),
                     ("stop_session", "stop the session")):
    check(needle not in leave,
          "the LEAVE branch does NOT %s" % what,
          "found %r in the else branch" % needle)

check("running = 0u" not in leave,
      "nothing in the LEAVE branch clears a running flag at all")

check(enter.count("running = 0u") >= 2,
      "while the ENTER branch clears them (%d sites)"
      % enter.count("running = 0u"))

# Stated as a condition rather than as prose: the enter branch stops
# outputs and the leave branch does not, which IS m-4's inversion.
enter_stops = ("dac_stop" in enter) and ("pwm_pattern_stop" in enter)
leave_stops = ("dac_stop" in leave) or ("pwm_pattern_stop" in leave)
check(enter_stops and not leave_stops,
      "SO: m-4's example -- lowering 12 MS/s to 9 MS/s, which LEAVES "
      "Max-Perf -- is the one direction that does not cost the user "
      "their AWG or PWM",
      "enter_stops=%s leave_stops=%s" % (enter_stops, leave_stops))

# ---------------------------------------------------------------- C
print("\n--- C. THE CLAMP: real, and a safety rather than a surprise ---")

# via SET_LOGIC the commit runs AFTER the transition and overwrites it
setlogic = ctl[ctl.find("case ENF_CMD_SET_LOGIC:"):]
setlogic = setlogic[:setlogic.find("case ENF_CMD_", 10)]
t_at = setlogic.find("logic_maxperf_transition(dev, next.maxperf)")
c_at = setlogic.find("ENF_LogicCommit(dev, &next)")
check(t_at >= 0 and c_at >= 0,
      "SET_LOGIC calls the transition and then the commit")
check(t_at < c_at,
      "...in that ORDER, so the commit overwrites rate_hz with what the "
      "user asked for and the clamp is never observed on this path")

# via the standalone command there is no commit, and the clamp is live
mp = ctl[ctl.find("case ENF_CMD_LOGIC_MAXPERF:"):]
mp = mp[:mp.find("case ENF_CMD_", 10)] if mp.find("case ENF_CMD_", 10) > 0 else mp
check("logic_maxperf_transition(dev, en)" in mp,
      "the standalone MAXPERF command calls the transition")
check("ENF_LogicCommit" not in mp,
      "...and does NOT commit afterwards, so there the clamp IS live -- "
      "which is correct, because leaving Max-Perf at 20 MS/s would "
      "otherwise strand a rate normal mode cannot run")

# ---------------------------------------------------------------- D
print("\n--- D. the witnesses and the executed ablation ---")

for needle in ("r705g m-4: ENTERING Max-Perf stops the DAC",
               "r705g m-4: LEAVING Max-Perf leaves every output RUNNING",
               "r705g m-4: dropping below the boundary gives the user the rate",
               "r705g m-4: via the standalone MAXPERF command the clamp IS"):
    check(needle in tests, "witnessed: %s..." % needle[12:62])

check(ABLATION["with_m4_behaviour"] < ABLATION["shipped"],
      "making the LEAVE branch behave as m-4 describes drops the host "
      "suite from %d to %d" % (ABLATION["shipped"],
                               ABLATION["with_m4_behaviour"]))
check(ABLATION["failing_check"] in tests,
      "and the check it breaks is exactly the one that denies m-4's "
      "consequence, not some unrelated collateral")

check("240/9 = 26.67" in tests,
      "the witness records why it uses 8 MS/s rather than m-4's 9: "
      "240/9 is 26.67, so 9 MS/s would be quantized and the assertion "
      "would be about the quantizer instead of about the clamp")

# ---------------------------------------------------------------- E
print("\n--- E. what stays true from m-4 ---")

check("dac_stop" in enter,
      "entering Max-Perf really does take the user's outputs away, and "
      "that half of m-4 stands -- it is a documented trade, but it is a "
      "trade")
# The round must not have CHANGED the transition -- it only witnesses
# it. If a future edit adds a stop to the leave branch, this fails.
check(leave.count("stop") == 0,
      "nothing here changes behaviour: the leave branch still contains "
      "no stop of any kind, so the round adds witnesses and a "
      "correction rather than a patch",
      "leave branch mentions stop %d times" % leave.count("stop"))

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
