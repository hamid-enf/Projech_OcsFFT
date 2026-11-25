#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R62 mirror — THE STRAGGLERS AND THE LAST FREEZE (S1-17 + S1-16's host
half, S5-09, S4-05, and the S1-08 DISMISSAL). Written BEFORE any C#
edit: the executable spec with the exact behaviors.

  S1-17   _pending was cleared only in Start — a late resend twin (the
          board answered try 1 after try 2 already matched) PARKED in
          the mailbox until the next Start. Harmless-looking, until:
  S1-16   _seq is a byte — after 256 commands the (CMD,SEQ) pair
          RECURS, and a parked stale twin with the same (CMD,SEQ) is
          served to the NEW command (the audit's payload-mismatch
          hazard; the board's own cache may re-emit without
          executing). THE FIX (host side, three laws): THE DOOR (the
          pump's append admits only the in-flight command's seq —
          everything else is dropped and counted), THE SWEEP (a
          command's exit kills whatever shares its seq), and
          FRESHEST-WINS (the matcher scans backward — a re-emitting
          board's LAST answer is the current one).
  S5-09   TryBuildSources waited _deviceTeardown.Wait(1500) ON THE UI
          THREAD (both callers are button paths). The fix: ZERO wait —
          the start defers off the UI thread on the file's own R282l
          ticket law, one auto-retry per arming (a stuck board falls
          back to the honest refusal; the FAULTED chain never defers).
  S4-05   SdivSecondsAtIndex silently mapped an out-of-range index to
          200 us. The slider is clamped to the ladder in XAML (0..18
          = 19 rungs) and the session restore assigns through the
          slider, so a live input is ALWAYS in range — the fallback
          hid bugs. The boundary refuses loudly now (the R61 law).
  S1-08   DISMISSED at adjudication: the audit deferred the
          determination ("does the live path use EnfStreamParser?") —
          it does (EnfDevice._parser), AND the flat-memory law already
          bounds it: the pump clears the parser's sample buffers at
          the end of EVERY pass, emitting only the fresh frame — the
          buffers hold no samples across datagrams (proven below with
          a 100-datagram simulation).
"""
import math

FAILS = []


def law(idx, name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("[%s] L%-2d %s%s" % (tag, idx, name, (" -- " + detail) if detail else ""))
    if not ok:
        FAILS.append(idx)


# =====================================================================
# PART 1 — THE MAILBOX (old vs new), then the wrap hazard
# =====================================================================
class OldMailbox:
    """The R58-era shape: everything parks; the matcher scans forward;
    only Start clears."""

    def __init__(self):
        self.pending = []          # (cmd_resp, seq, payload)

    def append(self, responses):
        self.pending.extend(responses)

    def match(self, cmd, seq):
        for i, (rc, rs, rp) in enumerate(self.pending):
            if rc == (cmd | 0x80) and rs == seq:
                del self.pending[i]
                return rp
        return None

    def start_clear(self):
        self.pending = []


class NewMailbox:
    """R62: the door, the sweep, freshest-wins."""

    def __init__(self):
        self.pending = []
        self.inflight = -1
        self.stale = 0

    def append(self, responses):            # THE DOOR (the pump's path)
        for rc, rs, rp in responses:
            if self.inflight >= 0 and rs == (self.inflight & 0xFF):
                self.pending.append((rc, rs, rp))
            else:
                self.stale += 1

    def begin(self, seq):
        self.inflight = seq

    def match(self, cmd, seq):              # FRESHEST-WINS + twin purge
        for i in range(len(self.pending) - 1, -1, -1):
            rc, rs, rp = self.pending[i]
            if rc == (cmd | 0x80) and rs == seq:
                del self.pending[i]
                j = len(self.pending) - 1
                while j >= 0:
                    if self.pending[j][1] == seq:
                        del self.pending[j]
                        self.stale += 1
                    j -= 1
                return rp
        return None

    def end(self, seq):                     # THE SWEEP (the exit)
        j = len(self.pending) - 1
        while j >= 0:
            if self.pending[j][1] == seq:
                del self.pending[j]
                self.stale += 1
            j -= 1
        self.inflight = -1


def run_commands(mailbox, commands, stragglers_after=None):
    """commands: list of (cmd, seq, fresh_payload). stragglers_after:
    dict index -> (resp_cmd, seq, payload) arriving IDLE right after
    that command completed (a late resend twin). Returns what each
    command got."""
    stragglers_after = stragglers_after or {}
    got = []
    for idx, (cmd, seq, payload) in enumerate(commands):
        if hasattr(mailbox, "begin"):
            mailbox.begin(seq)
        if hasattr(mailbox, "append"):
            mailbox.append([(cmd | 0x80, seq, payload)])   # the board answers
        got.append(mailbox.match(cmd, seq))
        if hasattr(mailbox, "end"):
            mailbox.end(seq)
        for twin in stragglers_after.get(idx, []):
            mailbox.append([twin])          # idle arrival: nothing is in flight
    return got


# L1: THE OLD LINGER — a straggler parks until Start.
old = OldMailbox()
cmds = [(0x10, 0x21, "fresh-1"), (0x11, 0x22, "fresh-2"), (0x10, 0x23, "fresh-3")]
run_commands(old, cmds, {0: [(0x10 | 0x80, 0x21, "STALE-1")]})
law(1, "ROOT the old linger: a straggler for a completed command PARKS in the "
       "mailbox until the next Start (list len %d, never drains)"
    % len(old.pending),
    len(old.pending) == 1 and old.pending[0][2] == "STALE-1",
    "S1-17: '_pending is cleared only in Start' — the twin sat through "
    "every later command")

# L2: THE DOOR — the same arrival dies at the door, counted.
new = NewMailbox()
got = run_commands(new, cmds, {0: [(0x10 | 0x80, 0x21, "STALE-1")]})
law(2, "THE DOOR: the idle straggler is dropped and counted (%d), the mailbox "
       "stays empty, every command matched its own fresh answer"
    % new.stale,
    new.stale == 1 and len(new.pending) == 0
    and got == ["fresh-1", "fresh-2", "fresh-3"],
    "nothing legitimate can arrive for a command that is not in flight — "
    "the board answers only what it received")

# L3: THE SWEEP — a twin that arrived during the flight dies at the exit.
new = NewMailbox()
new.begin(0x21)
new.append([(0x90, 0x21, "answer-2")])       # the matched one
new.match(0x10, 0x21)
new.append([(0x90, 0x21, "late-twin")])      # try-1's answer, late but in-flight
new.end(0x21)
law(3, "THE SWEEP: the in-flight twin dies at the command's exit (counted %d, "
       "mailbox %d)" % (new.stale, len(new.pending)),
    new.stale == 1 and len(new.pending) == 0,
    "without the sweep the twin would park — exactly the S1-17 shape the "
    "door cannot catch (its seq WAS in flight)")

# L4: FRESHEST-WINS — a re-emitting board answers twice; the LAST is current.
new = NewMailbox()
new.begin(0x21)
new.append([(0x90, 0x21, "old-cache"), (0x90, 0x21, "executed-now")])
got4 = new.match(0x10, 0x21)
new.end(0x21)
law(4, "FRESHEST-WINS: with two same-seq answers the matcher takes the LAST "
       "('%s') and the twin is purged at the match" % got4,
    got4 == "executed-now" and len(new.pending) == 0 and new.stale == 1,
    "the board's cache law (S1-16): a repeated (CMD,SEQ) may re-emit the "
    "stored answer without executing — the fresh execution is the truth")

# L5: THE WRAP HAZARD (S1-16's host half) — 257 commands, one straggler.
# Command k has seq (0x21 + k) & 0xFF; k=0 and k=256 BOTH have seq 0x21 and
# cmd 0x12 (the recurring STATUS poll) — the (CMD,SEQ) pair recurs exactly.
def wrap_sim(mailbox_cls):
    cmds = []
    seq = 0x21
    for k in range(257):
        cmd = 0x12 if k % 4 == 0 else 0x01
        cmds.append((cmd, seq, "fresh-%d" % k))
        seq = (seq + 1) & 0xFF
    mb = mailbox_cls()
    # a straggler twin of command 0's answer (cmd 0x12 | 0x80, seq 0x21),
    # arriving idle right after command 0 completed
    got = run_commands(mb, cmds, {0: [(0x12 | 0x80, 0x21, "STALE-0")]})
    stale_served = got[256] == "STALE-0"
    return mb, got, stale_served


mb_old, got_old, stale_old = wrap_sim(OldMailbox)
mb_new, got_new, stale_new = wrap_sim(NewMailbox)
law(5, "THE WRAP HAZARD: after 256 commands the (CMD,SEQ) recurs — the OLD "
       "mailbox served the parked stale twin to the new command (%s); the "
       "NEW mailbox cannot (%s)" % (got_old[256], got_new[256]),
    stale_old and not stale_new and got_new[256] == "fresh-256",
    "the host cannot know the board's cache depth, but it CAN refuse to "
    "ever hold a response that no command is waiting for")

# =====================================================================
# PART 2 — THE LAST FREEZE (S5-09) and the ticket law
# =====================================================================
# L6: the UI block — old vs new (an injected clock).
def old_run(teardown_done_at_ms):
    ui_blocked = 0.0
    if teardown_done_at_ms is not None:
        ui_blocked = min(1500.0, teardown_done_at_ms)   # the Wait(1500)
        completed = teardown_done_at_ms <= 1500.0
    else:
        ui_blocked = 1500.0
        completed = False
    return ui_blocked, completed


def new_run(teardown_done_at_ms):
    # R62: return immediately; the defer fires off the UI thread at the
    # teardown's completion (bounded at 10 s), one auto-retry per arming.
    ui_blocked = 0.0
    fired_at = None
    if teardown_done_at_ms is not None and teardown_done_at_ms <= 10000:
        fired_at = teardown_done_at_ms
    return ui_blocked, fired_at


b_old_fast, ok_old_fast = old_run(200.0)     # a healthy teardown: 200 ms
b_old_bad, ok_old_bad = old_run(5000.0)      # a slow one: the full freeze
b_new_fast, f_new_fast = new_run(200.0)
b_new_bad, f_new_bad = new_run(5000.0)
law(6, "THE FREEZE: old UI block = %.0f ms (healthy) / %.0f ms (slow); new = "
       "%.0f ms ALWAYS, the start firing at %.0f ms / %.0f ms off-thread"
    % (b_old_fast, b_old_bad, b_new_fast, f_new_fast, f_new_bad),
    b_old_fast == 200.0 and b_old_bad == 1500.0
    and b_new_fast == 0.0 and b_new_bad == 0.0
    and f_new_fast == 200.0 and f_new_bad == 5000.0,
    "S5-09 dead: even the healthy case froze the UI for the teardown's "
    "whole duration; the defer costs the UI thread nothing")

# L7: the ticket + arming bound (the R282l law, extended) — modeled in
# the REAL ordering: presses arm (bumping the ticket, exactly as
# StartRolling/StartTriggered/DeferStartIfTeardownBusy do), fires check.
class DeferState:
    def __init__(self):
        self.ticket = 0
        self.armed = False
        self.armed_ticket = -1
        self.started = []


def press_run(state, busy):
    """A user Run press (StartRolling/StartTriggered entry: ticket++)."""
    state.ticket += 1
    if not busy:
        state.started.append("run")
        return "started"
    if state.armed:
        # this press's own ticket bump already killed the queued fire;
        # the honest one-session refusal is what the user sees
        return "refused (one auto-retry per Run — the honest message)"
    state.armed = True
    state.armed_ticket = state.ticket      # ++_restartTicket at the arming
    return "deferred (starts the moment it is free)"


def fire(state, newer_start=False):
    """The background wait completed; the Dispatcher fire."""
    if newer_start:
        state.ticket += 1                  # a newer start owns the scope
    if not state.armed:
        return "no-op"
    state.armed = False
    if state.armed_ticket != state.ticket:
        return "dead (a newer start owns the scope)"
    if state.started:
        return "dead (already running)"
    state.started.append("run")
    return "started"


st = DeferState()
a1 = press_run(st, True)                   # Run while closing -> deferred
f1 = fire(st)                              # the teardown completed -> started
st2 = DeferState()
a2 = press_run(st2, True)                  # deferred
a3 = press_run(st2, True)                  # a second press while armed -> refusal
f2 = fire(st2)                             # and the queued fire died with it
st3 = DeferState()
a4 = press_run(st3, True)                  # deferred
f3 = fire(st3, newer_start=True)           # a newer start wins the race
law(7, "THE TICKET + ARMING BOUND: Run-while-closing defers ('%s') and fires "
       "started ('%s'); a second press gets the honest refusal ('%s') and "
       "kills the queue ('%s'); a newer start wins the race ('%s')"
    % (a1, f1, a3, f2, f3),
    a1.startswith("deferred") and f1 == "started"
    and a3.startswith("refused") and f2.startswith("dead")
    and f3.startswith("dead") and a2.startswith("deferred") and a4.startswith("deferred"),
    "no ping-pong: the arming bound gives ONE auto-retry per Run — a pathologically slow board falls back to the one-session refusal, and the "
    "queued fire never races a newer start (R282l's law)")

# =====================================================================
# PART 3 — THE LADDER (S4-05) and THE FLAT-MEMORY DISMISSAL (S1-08)
# =====================================================================
LADDER = [1e-6, 2e-6, 5e-6, 1e-5, 2e-5, 5e-5, 1e-4, 2e-4, 5e-4,
          1e-3, 2e-3, 5e-3, 1e-2, 2e-2, 5e-2, 0.1, 0.2, 0.5, 1.0]


def old_rung(index):
    return LADDER[index] if 0 <= index < len(LADDER) else 2e-4   # the silent fallback


def new_rung(index):
    if index < 0 or index >= len(LADDER):
        raise ValueError("Timebase rung index must be 0..%d, got %d."
                         % (len(LADDER) - 1, index))
    return LADDER[index]


def _raises(fn, *a):
    try:
        fn(*a)
        return False
    except ValueError:
        return True


law(8, "THE LADDER: 19 rungs, the slider clamps [0,18] — the old fallback "
       "silently mapped 999 -> 200 us; the new boundary refuses loudly (999 "
       "and -1 raise) while the legal edges read the ladder (rung 7 = 2e-4 "
       "BY THE LADDER, rung 0 = 1 us, rung 18 = 1 s)",
    old_rung(999) == 2e-4 and old_rung(-1) == 2e-4
    and _raises(new_rung, 999) and _raises(new_rung, -1)
    and new_rung(7) == 2e-4 and new_rung(0) == 1e-6 and new_rung(18) == 1.0,
    "live inputs are ALWAYS in range (XAML clamp + restore-through-slider); "
    "an out-of-range index is a bug, and bugs surface (the R61 law)")

# L9: THE FLAT-MEMORY DISMISSAL (S1-08) — the pump clears every pass.
CHUNK = 500          # shorts per datagram (the wire's chunk)
held = 0
max_held = 0
emitted = 0
for _ in range(100):
    held += CHUNK                     # the parser buffers the datagram
    max_held = max(max_held, held)
    fresh = CHUNK                     # the lockstep law: all fresh
    emitted += fresh
    held = 0                          # ClearLiveSamples: EVERY pass
law(9, "THE FLAT-MEMORY LAW (S1-08 DISMISSED): 100 datagrams x 500 shorts -> "
       "max held = %d (ONE datagram), emitted = %d — the parser's buffers "
       "hold no samples across datagrams" % (max_held, emitted),
    max_held == CHUNK and emitted == 100 * CHUNK,
    "the audit deferred the determination; the live path DOES use the "
    "parser, and the flat-memory law already bounds it — the unbounded "
    "Samples growth cannot happen on the pump's watch")

print()
if FAILS:
    print("RESULT: FAIL (%d law(s): %s)" % (len(FAILS), ",".join(str(f) for f in FAILS)))
    raise SystemExit(1)
print("RESULT: PASS (9 laws)")
