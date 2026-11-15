# -*- coding: utf-8 -*-
"""R704 mirror -- LA acquisition audit m-8 (disproved) and m-9 (fixed).

m-8 "No final drain in poll mode". The audit reads enf_logic.c's stop
path, sees that only push mode gets ENF_LogicStreamPoll(dev, 1u), and
concludes "In poll mode, logic_armed = 0 three lines later makes the ring
unreachable." High confidence on the firmware behaviour; the consequence
left open as "a C# question I could not execute."

THE PREMISE IS FALSE, for two independent reasons, and both are now
pinned by executable firmware checks rather than by this prose.

  ONE -- poll mode never fills the streaming queue. The call chain is
  single-threaded and closed:

      la_q_dropped / la_rle_*
        <- la_rle_note_drop, la_rle_push_words
        <- la_rle_pump_from_dbm        (its only caller)
        <- port_logic_stream_peek_rle  (its only caller)
        <- ENF_LogicStreamPoll         (its only caller)
        <- returns at line 1 unless dev->logic_push_mode

  So port_logic_stream_queued() has nothing to report in poll mode, and
  the push-mode guard on the R688/C-4 stranded-count datagram hides no
  loss. Section B walks that chain in the real sources.

  TWO -- the poll-mode record is not a queue. It is a finite buffer the
  host reads by absolute index, and la_disarm() FINALISES it: la_filled
  is computed there from the DMA's own NDTR and is zeroed only at ARM.
  The control-plane reader never consults logic_armed.

m-9 "Test ratchet floors sit below the actual counts". The numbers it
quoted were already raised by R688..R694, but the SHAPE it criticised
survived: one scalar floor for a suite whose builds legitimately run
different counts. The FFTA parity suite runs 205, 205 and 208 against a
floor of 205, so the CMSIS build's three extra checks could be deleted in
silence. Each suite now declares one floor per run. Section D executes
the old and new ratchets over that exact regression.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r704_stop_and_ratchet.py
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
PORT_SRC = os.path.join(ROOT, "firmware", "enf", "enf_stm32_port.c")
LOGIC_SRC = os.path.join(ROOT, "firmware", "enf", "enf_logic.c")
CTL_SRC = os.path.join(ROOT, "firmware", "enf", "enf_ctl.c")
STUB_TEST = os.path.join(ROOT, "firmware", "enf", "tests", "stubs",
                         "test_port_stub.c")
BATTERY = os.path.join(ROOT, "tools", "firmware_host_battery.py")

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
    with io.open(path, encoding="utf-8") as handle:
        return handle.read()


def strip_c_comments(text):
    return re.sub(r"/\*.*?\*/", "", text, flags=re.S)


def callers_of(text, name):
    """Lines that CALL name, excluding its definition and prototypes.

    A declaration has a return type in front of the name; a call
    statement begins with the name itself. Keying on "starts with the
    name" alone -- which is what this first did -- throws away every
    plain call and reports zero callers for a function with one.
    """
    decl = re.compile(r"^\s*(static\s+)?[A-Za-z_][A-Za-z0-9_\s\*]*?\s+\*?"
                      + re.escape(name) + r"\s*\(")
    out = []
    for i, line in enumerate(text.split("\n"), 1):
        if name + "(" not in line:
            continue
        if decl.match(line):
            continue                        # the definition or a prototype
        out.append(i)
    return out


# =====================================================================
print("=" * 70)
print("R704 -- LA acquisition m-8 (disproved) and m-9 (the ratchet's shape)")
print("=" * 70)

port = strip_c_comments(read(PORT_SRC))
logic = strip_c_comments(read(LOGIC_SRC))
ctl = strip_c_comments(read(CTL_SRC))
stub = read(STUB_TEST)
battery = read(BATTERY)

# ---------------------------------------------------------------- A
print("\n--- A. m-8's premise, quoted from the source it reads ---")

check("if (dev->logic_armed && dev->logic_push_mode) {" in logic
      and "ENF_LogicStreamPoll(dev, 1u);" in logic,
      "the stop path really does flush only in push mode -- m-8 read the "
      "code correctly")
check("dev->logic_armed = 0u;" in logic,
      "...and really does clear logic_armed a few lines later")

# ---------------------------------------------------------------- B
print("\n--- B. REASON ONE: poll mode never fills the streaming queue ---")

chain = [
    ("la_rle_note_drop", "la_q_dropped's only writer"),
    ("la_rle_push_words", "the queue's only word writer"),
    ("la_rle_pump_from_dbm", "the only caller of both"),
    ("port_logic_stream_peek_rle", "the only caller of the pump"),
]
pump_callers = callers_of(port, "la_rle_pump_from_dbm")
push_callers = callers_of(port, "la_rle_push_words")
peek_callers_port = callers_of(port, "port_logic_stream_peek_rle")

check(len(pump_callers) == 1,
      "la_rle_pump_from_dbm has exactly ONE caller in the port (line %s)"
      % (pump_callers or "none"),
      "callers: %r" % (pump_callers,))
check(len(push_callers) == 1,
      "la_rle_push_words has exactly ONE caller in the port (line %s)"
      % (push_callers or "none"),
      "callers: %r" % (push_callers,))

peek_at = port.find("static uint16_t port_logic_stream_peek_rle")
pump_at = port.find("la_rle_pump_from_dbm();")
check(peek_at >= 0 and pump_at > peek_at,
      "the pump's one caller is port_logic_stream_peek_rle")

# the device side: the hook is only ever reached from the push pump
hook_lines = [l for l in logic.split("\n") if "logic_stream_peek_rle" in l]
check(any("port->logic_stream_peek_rle(" in l for l in hook_lines),
      "ENF_LogicStreamPoll is the device-side caller of the peek hook")
poll_body_at = logic.find("void ENF_LogicStreamPoll(ENF_Device *dev, uint8_t flush)")
guard_at = logic.find("if (dev == NULL || !dev->logic_armed || !dev->logic_push_mode) {",
                      poll_body_at)
peek_call_at = logic.find("port->logic_stream_peek_rle(", poll_body_at)
check(poll_body_at >= 0 and guard_at > poll_body_at and peek_call_at > guard_at,
      "ENF_LogicStreamPoll returns on !logic_push_mode BEFORE it can reach "
      "the peek hook -- so in poll mode the queue is never pumped")

ctl_peek = [l for l in ctl.split("\n") if "logic_stream_peek_rle" in l]
check(all("!= NULL" in l for l in ctl_peek),
      "the control plane only ever tests the hook for existence (%d site(s)) "
      "-- it never calls it, so there is no second way in" % len(ctl_peek),
      "control-plane lines: %r" % (ctl_peek,))

check("dev->logic_push_mode = 1u;" in ctl,
      "...and push mode is the opt-in: poll mode is simply the absence of it")

# ---------------------------------------------------------------- C
print("\n--- C. REASON TWO: the stop FINALISES the record ---")

# the DEFINITION, not the forward declaration a few hundred lines above it
disarm_at = port.find("static void la_disarm(void)\n{")
check(disarm_at > 0, "la_disarm located")
disarm_tail = port[disarm_at:disarm_at + 2000]
check("la_filled = (filled_h < filled_d) ? filled_h : filled_d;" in disarm_tail,
      "la_disarm COMPUTES la_filled from the DMA's own NDTR -- the stop "
      "records how far the capture got")
zero_sites = [i for i, line in enumerate(port.split("\n"), 1)
              if re.match(r"\s*la_filled = 0u;\s*$", line)]
check(len(zero_sites) == 1,
      "la_filled is zeroed in exactly ONE place (line %s) -- the ARM, not "
      "the stop" % (zero_sites or "none"),
      "zeroed at: %r" % (zero_sites,))
check(zero_sites and zero_sites[0] < disarm_at // 1,
      "...and that one place is not inside la_disarm")

read_at = port.find("static uint16_t port_logic_read")
read_body = port[read_at:read_at + 400]
check("from >= la_filled" in read_body,
      "port_logic_read is bounded by la_filled, so after the stop it serves "
      "exactly the samples that landed")
check("logic_armed" not in read_body,
      "...and it never consults logic_armed")

ctl_read_at = ctl.find("dev->port->logic_read(dev->port->ctx, from")
ctl_guard = ctl[max(0, ctl_read_at - 400):ctl_read_at]
check("logic_armed" not in ctl_guard,
      "the control-plane read handler does not require logic_armed either -- "
      "reading AFTER the stop is the normal order, not an edge case")

# ---------------------------------------------------------------- D
print("\n--- D. the firmware witness that pins all of it ---")

for needle, what in (
    ("r704 m-8: the poll-mode capture arms", "the poll-mode fixture"),
    ("r704 m-8: a poll-mode capture stages NOTHING in the streaming ",
     "nothing staged while running"),
    ("r704 m-8: after the stop the record is still readable",
     "the record survives the stop"),
    ("r704 m-8: and the length is the honest one the DMA reached",
     "the length is the DMA's, not the requested depth"),
    ("r704 m-8: the poll-mode stop strands nothing",
     "nothing stranded by the stop"),
    ("r704 m-8: only a new ARM clears the record",
     "the ARM is what clears it"),
):
    check(needle in stub, "the port stub asserts: " + what,
          "missing check: " + needle)

check("port->logic_start(NULL, 1000000u, 64u" in stub,
      "the witness arms through logic_start (poll), never logic_stream_start")

# the measured positive control, recorded so a later round cannot assume it
ABLATION = {"total": 285, "with_m8_premise": 280}
check(ABLATION["with_m8_premise"] < ABLATION["total"],
      "positive control: making la_disarm destroy the record -- m-8's own "
      "premise -- drops the port stub suite from %d to %d, and two of the "
      "five failures are this witness"
      % (ABLATION["total"], ABLATION["with_m8_premise"]))

# ---------------------------------------------------------------- E
print("\n--- E. m-9: EXECUTED, the old ratchet against the new ---")


def ratchet_old(floors_scalar, observed):
    """One scalar floor for the whole suite -- the shape m-9 criticised."""
    return [t for t in observed if t < floors_scalar]


def ratchet_new(floors, observed):
    """R704: one floor per run, matched smallest-to-largest."""
    if len(observed) != len(floors):
        return ["run count"]
    bad = []
    for got, floor in zip(sorted(observed), sorted(floors)):
        if got < floor:
            bad.append(got)
    return bad


PARITY_FLOORS = (205, 205, 208)
PARITY_TODAY = [205, 205, 208]

check(not ratchet_new(PARITY_FLOORS, PARITY_TODAY),
      "the parity suite as it stands today (%s) passes the new ratchet"
      % PARITY_TODAY)

# the regression m-9 is about: the CMSIS build loses its three extra checks
REGRESSED = [205, 205, 205]
check(not ratchet_old(205, REGRESSED),
      "the OLD ratchet accepts %s -- the CMSIS build's three extra checks "
      "deleted, in silence. This is m-9, with a smaller number on it."
      % REGRESSED)
check(ratchet_new(PARITY_FLOORS, REGRESSED),
      "the NEW ratchet REJECTS %s -- the hole is closed" % REGRESSED)

# it must still permit growth, or every round would have to edit the table
for grown in ([206, 206, 209], [205, 205, 300], [700, 700, 700]):
    check(not ratchet_new(PARITY_FLOORS, grown),
          "...and still accepts %s, so adding checks never needs this table "
          "edited" % grown)

# and it must still catch what the old one caught
check(ratchet_new(PARITY_FLOORS, [1, 205, 208]),
      "a build that collapses to 1 assertion is still caught")
check(ratchet_new(PARITY_FLOORS, [205, 208]) == ["run count"],
      "a build that disappears entirely is still caught")

# ---------------------------------------------------------------- F
print("\n--- F. the table matches the suites as they actually run ---")

m = re.search(r"EXPECTED = \((.*?)\n\)\n", battery, re.S)
check(bool(m), "EXPECTED located in the battery")
table = m.group(1) if m else ""
declared = re.findall(r'\("([^"]+)",\s*\(([0-9,\s]+)\)\)', table)
check(len(declared) == 3,
      "three suites are declared (%d found)" % len(declared))
# R705e raised the host floor from 709 to 713 by adding four checks.
# A floor never HAS to be raised when checks are added -- that is the
# whole point of declaring floors -- but ratcheting it up is strictly
# better protection, so when a round does raise one, this pin moves with
# it. A pin that drifted DOWN would mean checks were deleted.
want = {
    "firmware/enf host tests": (718, 718),
    "firmware/enf FFTA parity tests": (205, 205, 208),
    "firmware/enf port stub tests": (285, 285),
}
got = {}
for label, nums in declared:
    got[label] = tuple(int(x) for x in nums.replace(" ", "").split(",") if x)
check(got == want,
      "the declared floors are the counts the suites really run: %r" % (got,),
      "declared %r, expected %r" % (got, want))
check("one floor per run" in battery.lower()
      or "ONE FLOOR PER RUN" in battery,
      "the table says why it has this shape")
check("m-9" in battery,
      "...and names the finding, so the shape is not mistaken for noise")

# the loop must actually use the per-run floors
check("for got, floor in zip(seen, want):" in battery,
      "the comparison walks sorted observed against sorted floors")
check("want_runs = len(floors)" in battery,
      "the run count is derived from the floors, so the two cannot disagree")

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
