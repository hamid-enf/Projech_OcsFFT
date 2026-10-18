#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R100 mirror — THE ONE-SESSION GATE'S THREE DEAD ENDS (his first day
driving the App: «بار اول که Run رو می‌زنم خوبه، ولی وقتی استاپش کردم
و دوباره Runش کردم، دیگه Run نمیشه … میگه the previous session is
still closing the board … the run restarts itself the moment it is
free — و دیگه نمی‌ذاره Run کنم، حتی با بستن و باز کردن»).

Written BEFORE any C# edit: the executable spec. The machine:

  * a teardown CHAIN: real (device attached: the wire STOP roundtrip x2
    + the 250 ms settle + finals + Close ~= 1.5 s) or a no-op (nothing
    live was detached: the walk itself ~= 1 ms) — and every fresh chain
    SERIALIZES after the current closer (GPT-F06's previous stage: the
    no-op completes only after the real chain it follows; a chain
    behind a FAULTED one parks with it).
  * THE SELF-RACE (the root, R62's own DNA): TryBuildSources calls
    StopRunDevice — which UNCONDITIONALLY replaces _deviceTeardown with
    a task born incomplete BY CONSTRUCTION — and then, as its very next
    statement, gates on that field's IsCompleted. The check runs at
    +delta; the newborn chain completes at +eps. r99's outcome depends
    on delta vs eps — a coin the gate must never flip: on his box every
    post-stop press had delta < eps (the pool was busy closing the real
    chain) and the start refused while the board was already closed.
  * THE TICKET MURDER: every direct start bumped _restartTicket at its
    head — so a SECOND Run press (the human's answer to a hint that
    promises "the run restarts itself") killed the queued restart the
    first press had armed. The promise lied by construction.
  * THE UNKEPT PROMISE: a busy refusal returned to the button and died
    — nobody re-queued, so the mid-run rebuild (the fresh chain now
    carries the real device) could never restart at all.

The R100 laws: the gate tests the closer that owned the board BEFORE
the call chained a new one (the fresh chain only when a live device was
detached INTO it); the head bumps are gone (a queued restart dies on a
newer QUEUE or a start that actually ran — never on a failed attempt);
every refusal re-asks the defer law (a BUSY closer re-queues and keeps
the promise; a CONFIG refusal finds the newborn complete and dies
honestly; the FAULTED arm never defers).
"""

FAILS = []


def law(n, title, ok, why):
    print("%s %s" % ("PASS" if ok else "FAIL", title))
    if not ok:
        FAILS.append(n)
        print("     %s" % why)


# ------------------------------------------------------------------
# the model

NOOP_WALK = 0.001     # s: a no-op chain's walk (schedule + the stages)
IO_DELTA = 0.002      # s: the refusal's own I/O (hint + Log.Warn) before the re-ask


class Chain:
    REAL_CLOSE = 1.5  # s: a real chain's close (wire roundtrips + settle)
    PREV_STAGE = 8.0  # s: the previous stage's bound — past it the chain FAULTS
    __slots__ = ("born", "prev", "real", "faulted")

    def __init__(self, born, prev, real, faulted=False):
        self.born = born
        self.prev = prev
        self.real = real
        self.faulted = faulted

    def done(self):
        # a faulted chain parks: it never completes (the honest hold)
        if self.faulted:
            return float("inf")
        base = self.born + (Chain.REAL_CLOSE if self.real else NOOP_WALK)
        if self.prev is not None:
            base = max(base, self.prev.done())   # GPT-F06: serialization
        return base

    def faulted_at(self, t):
        """FaultedStopping, matured: a chain is BORN unflagged; one parked
        behind a never-completing previous FAULTS at its previous stage's
        8 s bound (the parked state is the fault, the flag matures)."""
        if self.faulted:
            return True
        return (self.prev is not None and self.prev.done() == float("inf")
                and t >= self.born + Chain.PREV_STAGE)


class Machine:
    """shape: 'r99'  = the self-race gate + head bumps (the bench build)
               'r100' = the R100 gate + no head bumps + the re-ask"""

    def __init__(self, shape, delta=0.0, rate_ok=True):
        self.shape = shape
        self.delta = delta          # the check's own elapsed (the race's coin)
        self.rate_ok = rate_ok
        self.closer = None          # _deviceTeardown
        self.device = False         # _runDevice != null
        self.running = False
        self.ticket = 0
        self.armed = False          # _startDeferArmed
        self.queue = []             # (ticket, chain, fire_at, mode)
        self.hint = ""
        self.refusals = []          # every refusal's error, by name
        self.starts = []            # the times a run actually started

    # ---- StopRunDevice: ALWAYS replaces the closer with a newborn
    def stop_run_device(self, t):
        fresh = Chain(t, self.closer, self.device)
        if self.device:
            self.device = False     # the device rides the fresh chain now
        self.closer = fresh
        return fresh

    # ---- the one-session gate (TryBuildSources' head)
    def try_build(self, t, for_triggered):
        board_closer = self.closer                  # captured BEFORE the chain
        # R100: the DOOM ORACLE — read BEFORE this call's own spawn can
        # race the field: the newest chain that had STARTED is the closer's
        # own (an older read is CONSERVATIVE — its park dooms everything
        # behind it). A post-spawn read would always see the newborn,
        # unflagged for its 8 s previous-stage bound — and a fault hold
        # would re-queue on its own doomed newborns forever.
        doomed = board_closer is not None and board_closer.faulted_at(t)
        live_device = self.device
        fresh = self.stop_run_device(t)
        if self.shape == "r99":
            gate = fresh        # the self-race: the field it just replaced
        else:
            gate = fresh if live_device else board_closer
        check_at = t + self.delta
        if gate is not None and gate.done() > check_at:
            return "faulted" if doomed else "busy"
        if not self.rate_ok:
            return "config"     # the dial's own honest refusal
        self.device = True      # the run opens the board
        return "ok"

    # ---- DeferStartIfTeardownBusy
    def defer_start(self, t, single, rolling):
        chain = self.closer
        if chain is None or chain.done() <= t:
            return False
        if chain.faulted:
            return False        # the honest error, never a defer
        if self.armed:
            return False        # already queued (the arming bound)
        self.armed = True
        self.ticket += 1
        self.queue.append((self.ticket, chain, min(chain.done(), t + 10.0),
                           "rolling" if rolling else ("single" if single else "rearm")))
        self.hint = "the new run starts the moment it is free."
        return True

    # ---- StartRolling / StartTriggered
    def start(self, t, single=False, rolling=True):
        if self.shape == "r99":
            self.ticket += 1    # the R282l head bump (the murder weapon)
        if self.defer_start(t, single, rolling):
            return
        verdict = self.try_build(t, for_triggered=not rolling)
        if verdict == "ok":
            self.running = True
            self.starts.append(t)
            return
        err = {"busy": "still closing the board", "faulted": "stop is FAULTED",
               "config": "the dial's own refusal"}[verdict]
        self.refusals.append(err)
        self.hint = err
        if self.shape == "r100" and verdict == "busy":
            # R100: only a BUSY refusal re-asks the defer law (the promise
            # is 'restarts when FREE' — a fault hold is never free until
            # its borrower exits; re-queueing on a doomed newborn would
            # loop a 10 s lie forever). The doom oracle was read pre-spawn,
            # so the verdict itself is race-free; the one corner it cannot
            # see (a closer doomed < 8 s ago, still unflagged) costs at
            # most ONE deferred cycle — the next verdict sees it matured.
            self.defer_start(t + IO_DELTA, single, rolling)

    # ---- the dispatcher pump: fire queued restarts in time order
    def pump(self, horizon):
        while True:
            live = [q for q in self.queue if q[2] <= horizon]
            if not live:
                return
            live.sort(key=lambda q: q[2])
            ticket, chain, fire_at, mode = live[0]
            self.queue.remove((ticket, chain, fire_at, mode))
            if ticket != self.ticket:
                self.armed = False  # a newer intent owns the scope
                continue
            if self.running:
                self.armed = False  # someone started without us
                continue
            self.armed = False
            self.start(fire_at, single=(mode == "single"), rolling=(mode == "rolling"))


# ------------------------------------------------------------------
# L1 — THE SELF-RACE: a gate must never test a task its own call just
# created. delta is the race's coin; eps (the newborn's walk) is always
# positive. r99's verdict FLIPS on delta alone; r100's never does.

m = Machine("r99", delta=0.0)
m.start(10.0)                       # a fresh window: NOTHING to close at all
law(1, "THE SELF-RACE (r99, delta=0 — his post-stop presses): a start with "
       "NOTHING left to close is refused with 'still closing the board'",
    len(m.starts) == 0 and m.refusals == ["still closing the board"],
    "the fresh no-op completes at +eps; the check ran at +0 — the board was "
    "ALREADY closed and the start still refused")

m_fast = Machine("r99", delta=IO_DELTA)   # an idle pool: the newborn won the coin
m_fast.start(10.0)
law(1, "THE SAME r99 CODE, delta=+2 ms (his FIRST Run on a fresh window): the "
       "start goes through — identical code, the coin alone decides",
    len(m_fast.starts) == 1,
    "r99 is a photo-finish by construction: delta > eps starts, delta < eps "
    "refuses — the bench showed both faces on the same build")

coin_free = True
for d in (0.0, 0.0005, 0.002, 0.05):
    m100 = Machine("r100", delta=d)
    m100.start(10.0)
    if len(m100.starts) != 1:
        coin_free = False
        break
law(1, "THE R100 GATE IS COIN-INDEPENDENT: the closer was complete, the run "
       "starts at every delta (0, 0.5 ms, 2 ms, 50 ms)",
    coin_free,
    "the gate tests the chain that owned the board BEFORE the call — never "
    "the newborn; there is no race left to lose")

# ------------------------------------------------------------------
# L2 — STOP -> RUN (his exact sequence): the promise must keep itself.

for shape, want in (("r99", 0), ("r100", 1)):
    m = Machine(shape)
    m.device = True
    m.stop_run_device(0.0)          # Stop at 0: the real chain closes at 1.5
    m.start(0.5)                    # Run, half a second later
    m.pump(20.0)
    law(2, "STOP->RUN (%s): %s" % (shape,
       "DEAD — the deferred retry refused on its own newborn and the hint's "
       "promise ('restarts itself the moment it is free') lied"
       if want == 0 else
       "the run restarts itself at t=1.5 s, exactly when the board freed"),
        len(m.starts) == want,
        "r99: the retry's TryBuildSources chained a no-op behind the done "
        "real chain and gated on the NEWBORN; r100: the gate saw the real "
        "chain complete")

# ------------------------------------------------------------------
# L3 — THE TICKET MURDER (the double-press): isolate the head bump by
# giving BOTH machines the R100 gate — only the ticket law differs.

class BumpStill(Machine):
    """the R100 gate and re-ask, but the R282l head bump kept — the
    murder weapon isolated from the gate fix."""
    def start(self, t, single=False, rolling=True):
        self.ticket += 1            # the head bump survives
        saved = self.shape
        self.shape = "r100"
        try:
            super(BumpStill, self).start(t, single, rolling)
        finally:
            self.shape = saved

for label, m, want in (("R282l head bumps", BumpStill("r99"), 0),
                       ("R100 (bumps gone)", Machine("r100"), 1)):
    m.device = True
    m.stop_run_device(0.0)          # Stop: real chain, done at 1.5
    m.start(0.5)                    # Run #1 — the defer queues, the hint promises
    m.start(0.7)                    # Run #2 — the impatient human
    m.pump(20.0)
    law(3, "THE DOUBLE-PRESS (%s): %s" % (label,
       "both presses dead — the bump murdered the armed restart" if want == 0
       else "the armed restart survives the second press and fires at 1.5 s"),
        len(m.starts) == want,
        "the second press FAILED to start (the board was busy) — a failed "
        "attempt must not kill the restart the hint promised")

# ------------------------------------------------------------------
# L4 — THE MID-RUN REBUILD (the mode-switch row): the fresh chain now
# carries the REAL device — the gate must test IT, and the refusal must
# re-queue on it.

for shape, want in (("r99", 0), ("r100", 1)):
    m = Machine(shape)
    m.running = False               # the retire-first seam: every start path
    m.device = True                 # funnels through Stop — the old run is over,
                                    # but its DEVICE is still attached (the window
    m.starts.clear()                # between Stop and the close: the rebuild case)
    m.start(5.0, single=False, rolling=False)   # StartTriggered with the device still owned
    m.pump(20.0)
    law(4, "THE MID-RUN REBUILD (%s): %s" % (shape,
       "DEAD — refused on the newborn that carries the device, nobody re-queued"
       if want == 0 else
       "refused once, re-queued on the fresh REAL chain, running again at 6.5 s"),
        len(m.starts) == want,
        "a live device makes the fresh chain the board's real closer — the "
        "gate must test it AND the refusal must ride the defer law")

# ------------------------------------------------------------------
# L5 — THE FAULT ARM NEVER LOOPS: a faulted chain parks; the refusal is
# the honest hold, never a queue.

m = Machine("r100")
m.device = True
m.stop_run_device(0.0)
m.closer.faulted = True             # the chain parked at a stuck borrower
m.start(0.5)
m.pump(60.0)
law(5, "THE FAULT ARM: zero queues, zero retries, the FAULTED refusal stands",
    m.refusals == ["stop is FAULTED"] and len(m.queue) == 0 and len(m.starts) == 0,
    "the faulted chain never completes — deferring on it would loop forever; "
    "the honest hold names the borrower instead")

# ------------------------------------------------------------------
# L6 — THE CONFIG REFUSAL DIES HONESTLY: a user-fixable error (the dial)
# must not zombie-retry; the re-ask finds the newborn complete.

m = Machine("r100", rate_ok=False)
m.stop_run_device(0.0)              # done at 1.5... a no-op here: done at 0.001
m.pump(2.0)                         # let the close finish
m.start(5.0)                        # Run with a bad dial
m.pump(60.0)
law(6, "THE CONFIG REFUSAL: the gate passed (the closer was done), the dial "
       "refused, the re-ask found the newborn complete — 0 queues, the "
       "refusal is the dial's own",
    m.refusals == ["the dial's own refusal"] and len(m.queue) == 0,
    "a busy-only re-queue in practice: the hint + Log.Warn I/O (2 ms) "
    "outlives the no-op's walk (1 ms) — nothing arms, nothing loops")

# ------------------------------------------------------------------
# L7 — THE SLOW CLOSE (the re-arm law): a close past the 10 s bound
# re-arms once per expired wait — the promise survives, bounded by the
# chain's own completion; r99 died at the final gate.

for shape, want in (("r99", 0), ("r100", 1)):
    Chain.REAL_CLOSE = 12.0         # a pathologically slow (but healthy) close
    try:
        m = Machine(shape)
        m.device = True
        m.stop_run_device(0.0)
        m.start(0.5)
        m.pump(60.0)
        law(7, "THE SLOW CLOSE (%s): %s" % (shape,
           "DEAD — the armed retry fired at the 10 s bound, re-armed once, "
           "and died on the final self-race gate at 12 s" if want == 0 else
           "re-armed at 10.5 s, fired for real at 12 s — running"),
            len(m.starts) == want,
            "the R62 'ONE auto-retry' bound became the R100 re-arm law: every "
            "honest busy refusal re-queues; only the fault arm exits")
    finally:
        Chain.REAL_CLOSE = 1.5

print()
if FAILS:
    print("RESULT: FAIL (%d law(s): %s)" % (len(FAILS), ",".join(str(f) for f in FAILS)))
    raise SystemExit(1)
print("RESULT: PASS (7 laws)")
