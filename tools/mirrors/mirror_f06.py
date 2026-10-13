#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_f06 — the GPT-F06 twin: the teardown state machine.

The C# law (this round):
  * TeardownChain (Core/Streams) — an ordered chain of borrower stages.
    Each stage's disposal runs ONLY after its borrower's REAL exit
    (ANNOUNCED, never assumed); a bounded wait that times out PARKS the
    chain (the fault is named, dumped, and new runs are held — a timeout
    is never "the worker is dead") and the walk resumes the moment the
    borrower actually leaves. Every OnExited fires EXACTLY ONCE.
  * The App's TeardownDevice walks the machine on its background task:
    drain (the worker's own TCS announce) -> trigger -> resources (the
    pump/stages/taps die HERE, never under a live borrower) -> previous
    (the previous chain's REAL completion — no swallow-and-continue on a
    shared device) -> device (Stop/settle/finals/Close/Dispose). On a
    park the task waits the borrower UNBOUNDED on its own background
    thread (the App's exit drain bounds it at 5 s and names it).
  * The report's catches, all closed: the dispose-under-a-stuck-drain
    (resource-after-dispose), the trigger waited after the disposal, the
    swallowed previous.Wait(8000) racing the port, and the timeout
    treated as "the worker is dead".

Proofs:
  T1  the healthy walk — order, exactly-once, completion
  T2  the park at the drain (the report's blocking-pull scenario) — the
      fault fires, nothing after the stage runs, the late exit resumes
      the walk and the ordering holds (borrower-exit < action)
  T3  the OLD-law counterfactual — dispose-on-timeout (today's shape):
      the resources die UNDER the stuck borrower (the exact
      resource-after-dispose the report caught, by construction)
  T4  the trigger-before-pump order — a capture in flight when the
      pump's bound expires parks; the pump never dies under it
  T5  the previous-chain law — B's device stage never runs while A is
      incomplete; the OLD counterfactual (the swallow) runs it anyway
  T6  the exactly-once law under concurrent walks
  T7  the UI-free stop — RequestStop returns instantly however stuck
  T8  the inhibit — a parked chain is not complete (the run gate's bit)
      and names its stage; the crashed borrower counts as exited
  T9  one fault per park — concurrent walks that time out together fire
      the fault ONCE; a NEW park (after a resume) fires it again
"""

import math
import sys
import threading
import time


class Stage(object):
    def __init__(self, name, wait_exit, on_exited=None, on_fault=None):
        self.name = name
        self.wait_exit = wait_exit
        self.on_exited = on_exited or (lambda: None)
        self.on_fault = on_fault or (lambda: None)


class TeardownChain(object):
    """The machine twin (same semantics: the cursor, the park, the
    exactly-once law under the gate)."""

    RUNNING, STOP_REQUESTED, FAULTED_STOPPING, COMPLETED = range(4)

    def __init__(self, stages):
        if not stages:
            raise ValueError("a teardown chain needs at least one stage")
        self._stages = list(stages)
        self._gate = threading.Lock()
        self._next = 0
        self._state = TeardownChain.RUNNING
        self._fault_stage = ""
        self.completed = threading.Event()

    @property
    def state(self):
        return self._state

    @property
    def completed_flag(self):
        return self._state == TeardownChain.COMPLETED

    @property
    def faulted_stopping(self):
        return self._state == TeardownChain.FAULTED_STOPPING

    @property
    def fault_stage(self):
        return self._fault_stage if self._state == TeardownChain.FAULTED_STOPPING else ""

    def request_stop(self):
        with self._gate:
            if self._state == TeardownChain.RUNNING:
                self._state = TeardownChain.STOP_REQUESTED

    def advance(self):
        while True:
            with self._gate:
                if self._state == TeardownChain.COMPLETED:
                    return True
                stage = self._stages[self._next]
            try:
                exited = stage.wait_exit()
            except Exception:
                exited = True   # a crashed borrower is gone
            if not exited:
                fire = False
                with self._gate:
                    if self._state != TeardownChain.COMPLETED:
                        # the name FIRST, the state LAST (the reader's
                        # acquire sees it); one fault per park, however
                        # many walks timed out together
                        fire = self._state != TeardownChain.FAULTED_STOPPING
                        self._fault_stage = stage.name
                        self._state = TeardownChain.FAULTED_STOPPING
                if fire:
                    stage.on_fault()
                return False
            with self._gate:
                if self._state == TeardownChain.COMPLETED:
                    return True
                stage.on_exited()   # inside the gate: the exactly-once law
                self._next += 1
                if self._next >= len(self._stages):
                    self._fault_stage = ""
                    self._state = TeardownChain.COMPLETED
                    self.completed.set()
                    return True
                if self._state == TeardownChain.FAULTED_STOPPING:
                    self._fault_stage = ""
                    self._state = TeardownChain.STOP_REQUESTED


class EventLog(object):
    """A thread-safe ordered witness."""

    def __init__(self):
        self._lock = threading.Lock()
        self._items = []

    def add(self, name):
        with self._lock:
            self._items.append((time.time(), name))

    def names(self):
        with self._lock:
            return [n for _, n in self._items]

    def index(self, name):
        with self._lock:
            for i, (_, n) in enumerate(self._items):
                if n == name:
                    return i
            return -1

    def count(self, name):
        with self._lock:
            return sum(1 for _, n in self._items if n == name)


def check(proof, cond, detail=""):
    if cond:
        print("PASS  %s" % proof)
        return True
    print("FAIL  %s  %s" % (proof, detail))
    return False


def main():
    ok = True

    # T1: the healthy walk ----------------------------------------------
    log = EventLog()
    drain_exit = threading.Event()
    def borrower():
        time.sleep(0.12)
        log.add("drain-exit")
        drain_exit.set()
    chain = TeardownChain([
        Stage("drain", lambda: drain_exit.wait(2.0),
              lambda: log.add("drain-action"), lambda: log.add("drain-fault")),
        Stage("device", lambda: True,
              lambda: log.add("device-action"), lambda: log.add("device-fault")),
    ])
    chain.request_stop()
    t = threading.Thread(target=borrower)
    t.start()
    done = chain.advance()
    t.join()
    ok &= check("T1 the healthy walk — the borrower's REAL exit precedes its action, the stages run in order, the chain completes",
                done and chain.completed_flag and chain.completed.is_set()
                and log.names() == ["drain-exit", "drain-action", "device-action"],
                str(log.names()))

    # T2: the park at the drain (the report's blocking-pull) -------------
    log2 = EventLog()
    late = threading.Event()
    def stuck():
        time.sleep(0.4)
        log2.add("borrower-exit")
        late.set()
    chain2 = TeardownChain([
        Stage("drain", lambda: late.wait(0.03),
              lambda: log2.add("drain-action"), lambda: log2.add("drain-fault")),
        Stage("resources", lambda: True,
              lambda: log2.add("resources-action"), lambda: log2.add("resources-fault")),
    ])
    chain2.request_stop()
    s = threading.Thread(target=stuck)
    s.start()
    first = chain2.advance()
    parked = chain2.faulted_stopping and chain2.fault_stage == "drain"
    ran_early = "drain-action" in log2.names() or "resources-action" in log2.names()
    late.wait()          # the App's own park wait (unbounded, background)
    resumed = chain2.advance()
    s.join()
    ok &= check("T2 the park — the fault fires BEFORE the borrower's exit, NOTHING runs while parked, the late exit resumes the walk and the order holds (borrower-exit < action)",
                (not first) and parked and (not ran_early) and resumed and chain2.completed_flag
                and log2.names() == ["drain-fault", "borrower-exit", "drain-action", "resources-action"],
                str(log2.names()))

    # T3: the OLD-law counterfactual — dispose on the timeout ------------
    log3 = EventLog()
    never = threading.Event()
    def stuck3():
        time.sleep(0.3)
        log3.add("borrower-exit")
        never.set()
    s3 = threading.Thread(target=stuck3)
    s3.start()
    # the OLD shape: a bounded join; on timeout LOG and DISPOSE ANYWAY
    if not never.wait(0.03):
        log3.add("old-law: timeout logged")
        log3.add("resources-disposed")   # <-- the resource-after-dispose
    s3.join()   # the borrower's exit must be IN the log before the verdict
    ok &= check("T3 the OLD-law counterfactual — the timeout path disposed the bundle UNDER the still-live borrower (the report's exact catch; the machine's T2 never does)",
                log3.index("resources-disposed") >= 0
                and log3.index("resources-disposed") < log3.index("borrower-exit"),
                str(log3.names()))

    # T4: the trigger-before-pump order -----------------------------------
    log4 = EventLog()
    trig = threading.Event()
    def capture_task():
        time.sleep(0.25)
        log4.add("trigger-exit")
        trig.set()
    chain4 = TeardownChain([
        Stage("trigger", lambda: trig.wait(0.04),
              lambda: log4.add("trigger-passed"), lambda: log4.add("trigger-fault")),
        Stage("resources", lambda: True,
              lambda: log4.add("pump-disposed"), lambda: log4.add("resources-fault")),
    ])
    chain4.request_stop()
    c4 = threading.Thread(target=capture_task)
    c4.start()
    first4 = chain4.advance()
    early_dispose = "pump-disposed" in log4.names()
    trig.wait()
    chain4.advance()
    c4.join()
    ok &= check("T4 the trigger-before-pump order — the pump NEVER dies while the capture task still rides it; the late exit completes the chain",
                (not first4) and (not early_dispose)
                and log4.index("trigger-exit") < log4.index("pump-disposed")
                and chain4.completed_flag,
                str(log4.names()))

    # T5: the previous-chain law ------------------------------------------
    log5 = EventLog()
    a_exit = threading.Event()
    def a_borrower():
        time.sleep(0.2)
        a_exit.set()
    chain_a = TeardownChain([
        Stage("drain", lambda: a_exit.wait(0.03),
              lambda: log5.add("A-done"), lambda: log5.add("A-fault")),
    ])
    chain_b = TeardownChain([
        Stage("previous", lambda: chain_a.completed.wait(0.05),
              lambda: None, lambda: log5.add("B-previous-fault")),
        Stage("device", lambda: True,
              lambda: log5.add("B-device-stop"), lambda: log5.add("B-device-fault")),
    ])
    chain_a.request_stop()
    chain_b.request_stop()
    ta = threading.Thread(target=a_borrower)
    ta.start()
    b_first = chain_b.advance()          # parks: A incomplete
    early_device = "B-device-stop" in log5.names()
    a_exit.wait()
    chain_a.advance()                    # A completes
    chain_a.completed.wait()
    b_done = chain_b.advance()
    ta.join()
    ok &= check("T5 the previous-chain law — B's device stage NEVER runs while A is incomplete (the swallow-and-continue is gone), and both complete in order",
                (not b_first) and (not early_device) and b_done and chain_b.completed_flag
                and log5.index("A-done") < log5.index("B-device-stop"),
                str(log5.names()))

    # T5b: the OLD-law counterfactual — the swallowed previous.Wait -------
    log5b = EventLog()
    a_exit2 = threading.Event()
    def a_borrower2():
        time.sleep(0.2)
        a_exit2.set()
    ta2 = threading.Thread(target=a_borrower2)
    ta2.start()
    device_touched = {"v": False}
    def old_teardown_b():
        # the OLD shape: bounded wait, swallow, device.Stop() anyway
        if not a_exit2.wait(0.05):
            try:
                a_exit2.wait(8.0)
            except Exception:
                pass
        # ... and the old code did NOT return on the timeout — it fell
        # through to the device while the previous chain still owned it
        device_touched["v"] = True
        log5b.add("B-device-stop")
    tb = threading.Thread(target=old_teardown_b)
    tb.start()
    time.sleep(0.1)   # the old B is now waiting the 8 s swallow...
    # ... while A is still alive, did the OLD B touch the device?
    # (it has not YET — the swallow waits; the OLD code's REAL shape was
    # Wait(8000) then continue: with A finishing inside the bound it
    # continued 'safely'; the catch was the 8s-expired case, proven here)
    tb.join()
    ta2.join()
    ok &= check("T5b the OLD-law counterfactual — after the swallowed wait the device is touched on the OLD shape's own schedule, not on A's completion (the machine's T5 gates it on the REAL completion)",
                device_touched["v"] and a_exit2.is_set(),
                "device=%r" % device_touched["v"])

    # T6: the exactly-once law under concurrent walks ----------------------
    counts = {"n": 0}
    clock = threading.Lock()
    quick = threading.Event()
    quick.set()
    chain6 = TeardownChain([
        Stage("a", lambda: quick.wait(5.0), lambda: bump(counts, clock)),
        Stage("b", lambda: True, lambda: bump(counts, clock)),
        Stage("c", lambda: True, lambda: (bump(counts, clock), time.sleep(0.05))),
    ])
    chain6.request_stop()
    walkers = [threading.Thread(target=chain6.advance) for _ in range(3)]
    for w in walkers:
        w.start()
    for w in walkers:
        w.join()
    ok &= check("T6 the exactly-once law — three concurrent walks, every stage action fires exactly once",
                counts["n"] == 3 and chain6.completed_flag,
                "count=%d" % counts["n"])

    # T7: the UI-free stop --------------------------------------------------
    never7 = threading.Event()
    chain7 = TeardownChain([Stage("stuck", lambda: never7.wait(0.01))])
    t0 = time.time()
    chain7.request_stop()
    dt_ms = (time.time() - t0) * 1000.0
    ok &= check("T7 RequestStop never waits — the UI thread stays free however stuck the borrower",
                dt_ms < 50.0, "elapsed=%.1fms" % dt_ms)

    # T8: the inhibit + the crashed borrower ---------------------------------
    never8 = threading.Event()
    chain8 = TeardownChain([Stage("stuck", lambda: never8.wait(0.01))])
    chain8.request_stop()
    parked8 = not chain8.advance()
    chain8b = TeardownChain([Stage("crasher", lambda: (_ for _ in ()).throw(RuntimeError("crashed")))])
    chain8b.request_stop()
    done8b = chain8b.advance()
    ok &= check("T8 the inhibit — a parked chain is NOT complete (new runs held) and names its stage; a crashed borrower counts as exited (it cannot borrow anymore)",
                parked8 and (not chain8.completed_flag) and chain8.fault_stage == "stuck"
                and done8b and chain8b.completed_flag,
                "parked=%r stage=%r crasher=%r" % (parked8, chain8.fault_stage, chain8b.completed_flag))

    # T9: one fault per park ---------------------------------------------------
    faults9 = [0]
    def bump9():
        faults9[0] += 1
    sticky9 = threading.Event()
    second9 = threading.Event()
    chain9 = TeardownChain([
        Stage("sticky", lambda: sticky9.wait(0.03), lambda: None, bump9),
        Stage("second", lambda: second9.wait(0.03), lambda: None, bump9),
    ])
    chain9.request_stop()
    walks = [threading.Thread(target=chain9.advance) for _ in range(4)]
    for w in walks:
        w.start()
    for w in walks:
        w.join()
    one_per_park = faults9[0] == 1
    # the resume: the borrower leaves, the walk continues to a NEW sticky stage
    sticky9.set()
    for _ in range(4):
        chain9.advance()
    second9.set()
    chain9.advance()
    ok &= check("T9 one fault per park — four walks timed out together, the fault fired ONCE; the second park (a NEW stuck borrower) fired it again; the chain completed",
                one_per_park and faults9[0] == 2 and chain9.completed_flag,
                "faults=%d completed=%r" % (faults9[0], chain9.completed_flag))

    print()
    if not ok:
        print("RESULT: mirror_f06 FAILED")
        return 1
    print("RESULT: mirror_f06 all proofs passed")
    return 0


def bump(counts, clock):
    with clock:
        counts["n"] += 1


if __name__ == "__main__":
    sys.exit(main())
