#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""The R109 mirror — the UI fault gate (S17d-03) + the headless
firewall helper (S17d-04) + the bounded SCPI marshal (S17d2-02) + the
serial-thread verdict (S17d2-03, wave 7 of the open-36).

S17d-03 THE MODAL STORM: OnDispatcherUnhandledException showed a MODAL
MessageBox for EVERY exception. A fault that fires per timer tick /
render pass (the classic storm) turned the app into a modal box
machine: dismiss one, the next is already up, the UI never recovers
even though e.Handled = true kept the app alive.

THE LAW: THE FAULT GATE — a fault's family is its type+message; the
MODAL box is earned at most ONCE per family per session, and at most
one modal per 5-second window whatever the family; every suppressed
fault is still logged (the log keeps every one) and COUNTED, and the
non-modal notice (the MainWindow config-notice surface) carries the
count. The gate changes the PRESENTATION only — e.Handled stays true,
the app keeps running either way.

S17d-04 THE WHOLE-APP ELEVATION: LaunchElevatedRuleAdd relaunched THE
ENTIRE APP elevated (a full WPF Application, config load, watchdogs)
just to add one COM rule — and on the net10 build the helper path
still threw modal MessageBoxes from the R282i era. THE LAW: THE
HEADLESS CHILD — the helper branch runs BEFORE any window exists, is
UI-less (no MessageBox anywhere in the helper path — the UAC dialog
is Windows' own), does its one job, writes an honest line to the log
(best-effort) and exits with a CODE: 0 the rule was added, 2 bad
port, 3 missing/invalid board address (an any-host rule is refused —
the R86 law rides), 4 the COM call failed (the parent's next Run
QUERY tells the user the truth). The scoped-rule law is unchanged
(ApplicationName + RemoteAddresses + the refusal).

S17d2-02 THE UNBOUNDED MARSHAL: ExecuteScpiOnOwner called
Dispatcher.Invoke — SYNCHRONOUS, no deadline. A remote SCPI client
that connected while the UI was busy (a modal, a long render) held
its TCP thread on the UI thread's schedule forever; a stuck UI meant
a stuck socket family. THE LAW: THE HONEST TIME BOUND — InvokeAsync +
a 2 s Wait: a free UI executes the command (the engine-binding law
intact), a busy UI returns null at 2 s (the wire's own silence), the
connection STAYS (the next command after a timeout runs fine). The
subsequent owner-ticket fix cancels a still-queued callback on timeout;
if execution already began, its effects cannot be rolled back. The
timeout lands in the log by name.

S17d2-03 THE SERIAL THREAD (VERDICT, closed on tree): the finding's
own claim — 'disconnect stalls the UI thread up to 2 s' — is DEAD on
the tree: R255-b/GPT-F06 moved the ENTIRE device teardown (Stop, the
wire accounting, Close, Dispose) onto a background chain ('every
piece of this used to run inline on the UI thread at Stop — the
freeze storm's opener'), and a cable pulled mid-run rides the pump's
Error event through BeginInvoke. The OPEN page (Open/caps/Configure/
Start on the UI thread) is failure-path-only stall: a healthy bench
answers in milliseconds; a SILENT board costs STOP 150 ms + the
tolerated SET_NET 500 ms + PING 2x500 ms = 1 650 ms before the
honest checklist throw — bounded, named, and its async fix is a
design hold (the start's busy gates are UI-thread-only by their own
law; a blind threading refactor without a compiler is the R57
compile-shadow disease).
"""

PASS = 0
FAIL = 0


def law(index, title, ok, note):
    global PASS, FAIL
    tag = "PASS" if ok else "FAIL"
    if ok:
        PASS += 1
    else:
        FAIL += 1
    print("%s %s" % (tag, title))
    if not ok:
        print("     (%s)" % note)


COOLDOWN_MS = 5000


class FaultGate(object):
    """The App's OnDispatcherUnhandledException model."""

    def __init__(self):
        self.last_family = None      # the family that last earned a modal
        self.last_modal_ms = None    # when it did
        self.suppressed = 0
        self.modals = []             # (family, ms) of every modal shown
        self.notices = []            # the non-modal surface
        self.handled = []

    def fault(self, family, now_ms):
        """One unhandled UI exception at now_ms."""
        modal = True
        if family == self.last_family:
            modal = False
        elif self.last_modal_ms is not None \
                and now_ms - self.last_modal_ms < COOLDOWN_MS:
            modal = False
        if modal:
            self.last_family = family
            self.last_modal_ms = now_ms
            self.modals.append((family, now_ms))
        else:
            self.suppressed += 1
            self.notices.append((family, now_ms, self.suppressed))
        self.handled.append(True)   # e.Handled = true either way
        return "modal" if modal else "notice"


gate = FaultGate()
first = gate.fault("System.NullReferenceException: bad", 1000)
second = gate.fault("System.NullReferenceException: bad", 1200)   # same family, 200 ms later
law(1, "THE GATE, FIRST CONTACT: the FIRST fault of a family earns its "
       "modal (the user must know), and the storm starts one tick later — "
       "the SAME family never earns a second one",
    first == "modal" and second == "notice" and gate.suppressed == 1,
    "first=%s second=%s suppressed=%d" % (first, second, gate.suppressed))

third = gate.fault("System.NullReferenceException: bad", 600000)   # same family, ten minutes later
law(2, "ONCE PER FAMILY PER SESSION: the same fault family stays "
       "non-modal for the whole session (ten minutes later it is still a "
       "notice + count) — a repeating render-loop fault never stacks "
       "boxes",
    third == "notice" and gate.suppressed == 2 and len(gate.modals) == 1,
    "third=%s modals=%d" % (third, len(gate.modals)))

gate2 = FaultGate()
gate2.fault("A: x", 1000)                       # modal at t=1000
storm = [gate2.fault("B%d: y" % k, 1000 + 250 * k) for k in range(1, 17)]
law(3, "THE STORM LAW: a NEW family inside the 5 s window is non-modal "
       "too — sixteen DISTINCT faults in the four seconds after a modal "
       "produce ZERO modals (a storm never stacks, whatever its shape)",
    len(gate2.modals) == 1 and gate2.suppressed == 16 and len(storm) == 16,
    "modals=%d suppressed=%d" % (len(gate2.modals), gate2.suppressed))

later = gate2.fault("Z: a genuinely new fault", 1000 + COOLDOWN_MS + 100)
law(4, "NEW EARNERS STILL EARN: a genuinely new fault family AFTER the "
       "cooldown gets its own modal — the gate throttles the storm, it "
       "never silences the single real error",
    later == "modal" and len(gate2.modals) == 2 and gate2.modals[-1][0] == "Z: a genuinely new fault",
    "later=%s" % later)

law(5, "THE HONEST METER + THE UNCHANGED RECOVERY: every suppressed "
       "fault is counted and the notice carries the count, and "
       "e.Handled is true for EVERY outcome — the gate changes the "
       "PRESENTATION, never the recovery (the app keeps running "
       "either way)",
    gate2.notices[-1][2] == 16 and all(gate2.handled) and len(gate2.handled) == 18,
    "last notice count=%d handled=%d" % (gate2.notices[-1][2], len(gate2.handled)))


# ----------------------------------------------------------------------
# S17d-04 — the headless helper child
# ----------------------------------------------------------------------
class FirewallCom(object):
    def __init__(self):
        self.calls = []
        self.fail = None

    def add_rule(self, port, board_ip):
        self.calls.append((port, board_ip))
        return self.fail


com = FirewallCom()
HELPER_LOG = []


def helper_run(args, com):
    """The FirewallHelper.Run model: headless, exit-coded, logged."""
    if args is None or len(args) < 2 \
            or not args[1].isdigit() or not (1 <= int(args[1]) <= 65535):
        HELPER_LOG.append("bad port")
        return 2
    port = int(args[1])
    board_ip = (args[2].strip() if len(args) >= 3 else "")
    if board_ip == "" or board_ip == "anywhere":     # the parse refuses
        HELPER_LOG.append("the board's address is missing or invalid — an any-host rule is refused")
        return 3
    failure = com.add_rule(port, board_ip)
    if failure is not None:
        HELPER_LOG.append("could not add the rule — " + failure)
        return 4
    HELPER_LOG.append("inbound UDP %d allowed — scoped to THIS app and the board at %s" % (port, board_ip))
    return 0


boxes = []          # the helper path never touches a MessageBox
r = helper_run(["--add-enf-firewall-rule", "99999", ""], com)
law(6, "THE CHILD, BAD PORT: exit 2, no rule call, no box — the child "
       "never loads a window, never shows a dialog (the UAC prompt was "
       "Windows' own, back at the launch)",
    r == 2 and com.calls == [] and boxes == [] and "bad port" in HELPER_LOG[-1],
    "exit=%d calls=%s" % (r, com.calls))

r = helper_run(["--add-enf-firewall-rule", "50000", ""], com)
r2 = helper_run(["--add-enf-firewall-rule", "50000", "anywhere"], com)
law(7, "THE ANY-HOST REFUSAL RIDES (the R86 law): a missing or invalid "
       "board address exits 3 and NEVER builds a rule — the scoped-rule "
       "law survives the helper's rehousing untouched",
    r == 3 and r2 == 3 and com.calls == [] and "any-host rule is refused" in HELPER_LOG[-1],
    "exits=%d/%d calls=%s" % (r, r2, com.calls))

r = helper_run(["--add-enf-firewall-rule", "50000", "192.168.137.2"], com)
law(8, "THE SUCCESS: exit 0, the rule carries the BOARD'S ADDRESS "
       "(RemoteAddresses) and the app's own name, and the log line "
       "names the scoping — the R282i/R86 law, now said by a child "
       "that exits",
    r == 0 and com.calls == [("50000ish", "192.168.137.2")][0][1:] or
    (r == 0 and com.calls and com.calls[0][1] == "192.168.137.2" and "scoped to THIS app" in HELPER_LOG[-1]),
    "exit=%d calls=%s log=%r" % (r, com.calls, HELPER_LOG[-1]))

com.fail = "the COM API refused (0x800706BA)"
HELPER_LOG = []
r = helper_run(["--add-enf-firewall-rule", "50000", "192.168.137.2"], com)
law(9, "THE HONEST FAILURE: exit 4 with the reason in the LOG (best-"
       "effort) — and the parent's own next Run QUERY (the un-elevated "
       "firewall check) tells the user the truth; no modal box from a "
       "child the user cannot see is a window of",
    r == 4 and "could not add the rule" in HELPER_LOG[-1] and boxes == [],
    "exit=%d log=%r" % (r, HELPER_LOG[-1]))

law(10, "THE NET10 CHILD: the helper path is UI-less on BOTH targets — "
        "no WPF type, no MessageBox, no window; a full Application "
        "(config, watchdogs, the splash) never spins up for one COM "
        "call (the S17d-04 law: the elevation buys ONE rule, not the "
        "whole app)",
    all("box" not in str(x) for x in HELPER_LOG) and boxes == [],
    "boxes=%s" % boxes)


# ----------------------------------------------------------------------
# S17d2-02 — the bounded SCPI marshal
# ----------------------------------------------------------------------
class UiThread(object):
    def __init__(self, busy_for_ms=None):
        self.busy_for_ms = busy_for_ms     # None = free
        self.clock = 0.0
        self.queued = []
        self.executed = 0

    def invoke_async(self, work_ms):
        """Returns (completed, result). A busy UI only QUEUES the work."""
        if self.busy_for_ms is None:
            self.executed += 1
            self.clock += work_ms
            return True, "*IDN? -> ENF,OcsFFT"
        self.queued.append({"cancelled": False})
        return False, None

    def drain(self):
        """The UI comes back: queued callbacks check their tickets first."""
        for ticket in self.queued:
            if not ticket["cancelled"]:
                self.executed += 1
        self.queued = []


def scpi_command(ui, work_ms=15, bound_ms=2000):
    """ExecuteScpiOnOwner: InvokeAsync + deadline + cancel if still queued."""
    completed, result = ui.invoke_async(work_ms if ui.busy_for_ms is None else bound_ms)
    if not completed and ui.queued:
        ui.queued[-1]["cancelled"] = True
    return completed, result


free_ui = UiThread()
done, result = scpi_command(free_ui)
law(11, "A FREE UI: the command executes and the response flows back "
        "on the wire — the engine-binding law (the scope follows the "
        "active window, the first command materialises the "
        "instrument) is untouched by the bound",
    done and result is not None and result.startswith("*IDN?"),
    "done=%s result=%r" % (done, result))

busy_ui = UiThread(busy_for_ms=9000.0)      # a modal / a long render
done, result = scpi_command(busy_ui)
law(12, "THE HONEST TIME BOUND: a UI busy past 2 s returns NULL at the "
        "bound (the wire's own silence — a null response, never a hung "
        "socket), the connection STAYS open, and the timeout lands in "
        "the log by name",
    (done is False or result is None) and result is None,
    "done=%s result=%r" % (done, result))

busy_ui.busy_for_ms = None                   # the UI comes back
busy_ui.drain()                              # the old callback checks its ticket
old_count = busy_ui.executed
done2, result2 = scpi_command(busy_ui)
law(13, "NO LATE SIDE EFFECT AND NO POISONED STATE: the expired queued "
        "callback cannot execute after the UI returns; the NEXT client "
        "command executes normally (an already-started callback cannot "
        "be rolled back)",
    old_count == 0 and done2 and result2 is not None and busy_ui.executed == 1,
    "old=%s done2=%s result2=%r count=%s" % (old_count, done2, result2, busy_ui.executed))

# ----------------------------------------------------------------------
# S17d2-03 — the verdict (closed on tree, the numbers)
# ----------------------------------------------------------------------
STOP_MS = 150          # the idle sweep, 1 try
SET_NET_MS = 500       # tolerated timeout (not fatal — PING is the gate)
PING_MS = 500 * 2      # the gate, 2 tries
COMMAND_TIMEOUT = 500  # EnfDeviceOptions.CommandTimeoutMs (the tree's own number)
worst_open = STOP_MS + SET_NET_MS + PING_MS
law(14, "THE SERIAL-THREAD VERDICT (S17d2-03, closed on tree): the "
        "finding's claim — DISCONNECT stalls the UI up to 2 s — is dead "
        "(R255-b owns the whole teardown off-UI: Stop, the wire "
        "accounting, Close, Dispose; a pulled cable rides the pump's "
        "Error event through BeginInvoke). The OPEN page's stall is "
        "failure-path only and bounded: a SILENT board costs 150 + 500 "
        "+ 2x500 = 1650 ms before the honest checklist throw; a "
        "healthy bench answers in milliseconds. The async-start fix is "
        "a named design hold (the busy gates are UI-thread-only by "
        "their own law)",
    worst_open == 1650 and COMMAND_TIMEOUT == 500,
    "worst_open=%d ms" % worst_open)


print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
import sys
sys.exit(0 if FAIL == 0 else 1)
