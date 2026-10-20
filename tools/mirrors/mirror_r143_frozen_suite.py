# R143 mirror -- the frozen-suite repair, proven as a discrete-event
# simulation before the fix. The bench report: "the self-test never
# completes; it stops somewhere different each time." Root cause
# (App host, SelfTestWindow): the 120 ms flush timer is started once
# in OnRun and STOPS ITSELF the first time a tick finds the queue
# empty -- any >120 ms silent compute stretch freezes the view for
# the rest of the run while the suite keeps running unseen (timing-
# dependent position: a different place each time). The cure: the
# timer may stop only when no run is active. The console host's twin
# freeze (Windows QuickEdit: a click into the console blocks
# Console.Write indefinitely at whatever line) is disarmed in
# Program.cs. Laws: the simulation pins old-freezes/new-flows; the
# shape laws pin the code.
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
fails = []


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


def read(rel):
    with open(os.path.join(ROOT, rel), encoding="utf-8-sig") as f:
        return f.read()


# ---- the simulation -------------------------------------------------------------
def simulate(stop_when_empty):
    """Bursts at t=0 (10 lines), t=500 (5), t=2000 (3); ticks every
    120 ms; the run completes at t=3000 and the completion callback
    flushes the remainder. Returns (delivered_before_completion, total)."""
    queue = 0
    delivered = 0
    timer_on = True
    total = 18
    events = [(0, 10), (500, 5), (2000, 3)]
    produced = 0
    for t in range(0, 3001, 10):
        for et, n in events:
            if et == t:
                queue += n
                produced += n
        if timer_on and t > 0 and t % 120 == 0:
            delivered += queue
            queue = 0
            if stop_when_empty and queue == 0:
                timer_on = False   # the old law: stops, never restarts
    return delivered, total, produced


old_delivered, total, produced = simulate(stop_when_empty=True)
new_delivered, _, _ = simulate(stop_when_empty=False)
check("OLD policy freezes mid-run: only %d of %d lines delivered before completion"
      % (old_delivered, total), old_delivered == 10 and total == 18 and produced == 18)
check("NEW policy streams: all %d lines delivered during the run" % total,
      new_delivered == 18)

# ---- the code shape ------------------------------------------------------------------
win = read("OcsFFT_Solution/src/OcsFFT.App/Dialogs/SelfTestWindow.xaml.cs")
check("the frozen shape is gone: no unguarded stop-on-empty remains",
      "if (_pending.Count == 0) _flushTimer.Stop();" not in win)
check("a _running flag guards the timer's life (set at run start, cleared at completion)",
      "private bool _running;" in win
      and "_running = true;" in win
      and "_running = false;" in win)
check("the flush tick stops the timer only when idle (!running && queue empty)",
      "if (!_running && _pending.Count == 0) _flushTimer.Stop();" in win)

prog = read("OcsFFT_Solution/tests/OcsFFT.Core.Tests/Program.cs")
check("the console host disarms QuickEdit (kernel32 console mode, guarded)",
      "GetStdHandle" in prog and "SetConsoleMode" in prog
      and "ENABLE_QUICK_EDIT_MODE" in prog)
check("QuickEdit is disarmed before RunAll runs",
      "DisableConsoleQuickEdit();" in prog
      and prog.index("DisableConsoleQuickEdit();") < prog.index("SelfTest.RunAll"))

print()
print("R143 MIRROR: " + ("ALL PASS" if not fails else "FAILURES: %s" % fails))
sys.exit(1 if fails else 0)
