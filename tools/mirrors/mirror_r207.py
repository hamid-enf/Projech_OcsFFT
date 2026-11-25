#!/usr/bin/env python3
"""mirror_r207.py — the Python twin of the R207 mask run-until campaign.

The automation epoch's continuation: the R197 one-shot spectrum-mask
verdict becomes a CAMPAIGN — the run-until policy (the R206 engine,
reused verbatim) over mask verdicts, plus the production diagnostic:
the RECURRING FIRST-FAIL FREQUENCY (where does it break first, again
and again) and the WORST RUN (the most failing bins).

The engine is still PURE POLICY - it judges one verdict per
acquisition, it never owns one.  Per run it takes:
    passed       the mask verdict
    firstFailHz  the first failing bin's frequency (NaN on a pass)
    failCount    the failing-bin count (0 on a pass)
Input consistency is refused loudly (a passing run carrying a
first-fail, a failing run without one, a negative or zero fail count
on a fail).  A verdict after the stop is refused (the R206 message).
"""
import math

MODE_PASS_COUNT = 0
MODE_FAIL_COUNT = 1
MODE_CONSECUTIVE_PASS = 2
MODE_CONSECUTIVE_FAIL = 3

M_NULL = "The campaign configuration must not be null."
M_N = "The target must be at least one run."
M_BUDGET = "The run budget must be at least one run."
M_BUDGET_N = "The run budget must be at least the target."
M_PASS_WITH_FAIL = "A passing run carries no first-fail frequency."
M_FAIL_NEEDS_FAIL = "A failing run needs its first-fail frequency."
M_NEG = "The fail-bin count must not be negative."
M_ZERO = "A failing run needs at least one failing bin."
M_FINISHED = "The campaign is finished - no more verdicts."


class Config(object):
    def __init__(self, mode, n, max_runs):
        if not (n >= 1):
            raise ValueError(M_N)
        if not (max_runs >= 1):
            raise ValueError(M_BUDGET)
        if max_runs < n:
            raise ValueError(M_BUDGET_N)
        self.mode = mode
        self.n = n
        self.max_runs = max_runs


class Inner(object):
    """The R206 policy verbatim (the delegation pin)."""

    def __init__(self, config):
        self.config = config
        self.runs = 0
        self.passes = 0
        self.fails = 0
        self.streak_kind = None
        self.streak_len = 0
        self.best_pass_streak = 0
        self.best_fail_streak = 0
        self.stopped = False
        self.reason = ""

    def record(self, passed):
        if self.stopped:
            raise ValueError(M_FINISHED)
        self.runs += 1
        if passed:
            self.passes += 1
        else:
            self.fails += 1
        kind = "pass" if passed else "fail"
        if self.streak_kind == kind:
            self.streak_len += 1
        else:
            self.streak_kind = kind
            self.streak_len = 1
        if passed:
            self.best_pass_streak = max(self.best_pass_streak,
                                        self.streak_len)
        else:
            self.best_fail_streak = max(self.best_fail_streak,
                                        self.streak_len)
        cfg = self.config
        if cfg.mode == MODE_PASS_COUNT and self.passes >= cfg.n:
            self.stopped = True
            self.reason = ("goal met: " + str(cfg.n) + " passing runs.")
            return True
        if cfg.mode == MODE_FAIL_COUNT and self.fails >= cfg.n:
            self.stopped = True
            self.reason = ("goal met: " + str(cfg.n)
                           + (" failing run." if cfg.n == 1
                              else " failing runs."))
            return True
        if (cfg.mode == MODE_CONSECUTIVE_PASS and passed
                and self.streak_len >= cfg.n):
            self.stopped = True
            self.reason = ("goal met: " + str(cfg.n)
                           + " consecutive passes (runs "
                           + str(self.runs - cfg.n + 1) + "-"
                           + str(self.runs) + ").")
            return True
        if (cfg.mode == MODE_CONSECUTIVE_FAIL and not passed
                and self.streak_len >= cfg.n):
            self.stopped = True
            self.reason = ("goal met: " + str(cfg.n)
                           + " consecutive fails (runs "
                           + str(self.runs - cfg.n + 1) + "-"
                           + str(self.runs) + ").")
            return True
        if self.runs >= cfg.max_runs:
            self.stopped = True
            if cfg.mode == MODE_PASS_COUNT:
                tail = (str(self.passes) + " of " + str(cfg.n)
                        + " passes")
            elif cfg.mode == MODE_FAIL_COUNT:
                tail = (str(self.fails) + " of " + str(cfg.n)
                        + " fails")
            elif cfg.mode == MODE_CONSECUTIVE_PASS:
                tail = ("best streak " + str(self.best_pass_streak)
                        + " of " + str(cfg.n))
            else:
                tail = ("best fail streak " + str(self.best_fail_streak)
                        + " of " + str(cfg.n))
            self.reason = ("budget reached: " + str(cfg.max_runs)
                           + " runs - the goal unmet (" + tail + ").")
            return True
        return False

    def status_line(self):
        state = "stopped" if self.stopped else "running"
        streak = "0 -" if self.streak_kind is None else (
            str(self.streak_len) + " " + self.streak_kind)
        return ("run " + str(self.runs) + " · " + str(self.passes)
                + " pass · " + str(self.fails) + " fail · streak "
                + streak + " · " + state)


class MaskRunCampaign(object):
    def __init__(self, config):
        if config is None:
            raise ValueError(M_NULL)
        self.inner = Inner(config)
        self.first_fail_counts = {}
        self.total_fails = 0
        self.worst_run_index = 0        # 1-based; 0 = no fail yet
        self.worst_run_fails = 0

    def record(self, passed, first_fail_hz, fail_count):
        if passed and first_fail_hz == first_fail_hz:
            raise ValueError(M_PASS_WITH_FAIL)
        if not passed and first_fail_hz != first_fail_hz:
            raise ValueError(M_FAIL_NEEDS_FAIL)
        if fail_count < 0:
            raise ValueError(M_NEG)
        if not passed and fail_count == 0:
            raise ValueError(M_ZERO)
        stopped = self.inner.record(passed)
        if not passed:
            self.total_fails += 1
            key = first_fail_hz
            self.first_fail_counts[key] = (
                self.first_fail_counts.get(key, 0) + 1)
            if fail_count > self.worst_run_fails:
                self.worst_run_fails = fail_count
                self.worst_run_index = self.inner.runs
        return stopped

    @property
    def recurring_fail_hz(self):
        if not self.first_fail_counts:
            return float("nan")
        best = None
        for hz, cnt in self.first_fail_counts.items():
            if (best is None or cnt > best[1]
                    or (cnt == best[1] and hz < best[0])):
                best = (hz, cnt)
        return best[0]

    @property
    def recurring_fail_count(self):
        if not self.first_fail_counts:
            return 0
        return max(self.first_fail_counts.values())

    def status_line(self):
        line = self.inner.status_line()
        if self.worst_run_index > 0:
            line += (" · worst run " + str(self.worst_run_index)
                     + " (" + str(self.worst_run_fails) + " bins)")
        if self.first_fail_counts:
            hz = self.recurring_fail_hz
            line += (" · first-fail recurs @ "
                     + Trim(hz) + " Hz (" + str(self.recurring_fail_count)
                     + " of " + str(self.total_fails) + " fails)")
        return line


def Trim(x):
    s = repr(float(x))
    return s[:-2] if s.endswith(".0") else s


def throws(fn, message):
    try:
        fn()
    except ValueError as ex:
        return ex.args[0] == message
    return False


def main():
    passed = 0
    failed = 0

    def check(ok, label):
        nonlocal passed, failed
        if ok:
            passed += 1
            print("PASS  " + label)
        else:
            failed += 1
            print("FAIL  " + label)

    def verdicts(seq):
        return [(p, f, c) for p, f, c in seq]

    # 1) the policy delegation: stop on the first FAIL (fail at run 3)
    c = MaskRunCampaign(Config(MODE_FAIL_COUNT, 1, 10))
    stopped = False
    for p, f, cnt in verdicts([(True, float("nan"), 0),
                               (True, float("nan"), 0),
                               (False, 1000.0, 3)]):
        stopped = c.record(p, f, cnt)
    print("      delegate: %r" % c.inner.reason)
    check(stopped and c.inner.runs == 3 and c.inner.reason
          == "goal met: 1 failing run.",
          "the policy delegates to the R206 engine verbatim "
          "(stop on the first FAIL -> run 3)")

    # 2) the streak reset over mask verdicts (P P F P P P)
    c = MaskRunCampaign(Config(MODE_CONSECUTIVE_PASS, 3, 10))
    stopped = False
    for p, f, cnt in verdicts([(True, float("nan"), 0),
                               (True, float("nan"), 0),
                               (False, 2000.0, 1),
                               (True, float("nan"), 0),
                               (True, float("nan"), 0),
                               (True, float("nan"), 0)]):
        stopped = c.record(p, f, cnt)
    check(stopped and c.inner.runs == 6 and c.inner.reason
          == "goal met: 3 consecutive passes (runs 4-6).",
          "the streak reset rides the mask verdicts (P P F P P P)")

    # 3) the recurring first-fail frequency
    c = MaskRunCampaign(Config(MODE_FAIL_COUNT, 3, 10))
    for p, f, cnt in verdicts([(False, 1000.0, 2),
                               (False, 1000.0, 1),
                               (False, 2000.0, 5)]):
        c.record(p, f, cnt)
    print("      recurring: %r %r" % (c.recurring_fail_hz,
                                      c.recurring_fail_count))
    check(c.recurring_fail_hz == 1000.0 and c.recurring_fail_count == 2
          and c.total_fails == 3,
          "the recurring first-fail: 1000 Hz (2 of 3 fails)")

    # 4) the recurring tie -> the LOWEST frequency
    c = MaskRunCampaign(Config(MODE_FAIL_COUNT, 4, 10))
    for p, f, cnt in verdicts([(False, 2000.0, 1),
                               (False, 1000.0, 1),
                               (False, 2000.0, 1),
                               (False, 1000.0, 1)]):
        c.record(p, f, cnt)
    check(c.recurring_fail_hz == 1000.0,
          "the recurring tie resolves to the LOWEST frequency")

    # 5) the worst run (and the earliest on a tie)
    c = MaskRunCampaign(Config(MODE_FAIL_COUNT, 4, 10))
    for p, f, cnt in verdicts([(False, 1000.0, 5),
                               (False, 1000.0, 9),
                               (False, 3000.0, 2),
                               (False, 1000.0, 9)]):
        c.record(p, f, cnt)
    check(c.worst_run_fails == 9 and c.worst_run_index == 2,
          "the worst run: the most failing bins (9 @ run 2), the "
          "EARLIEST run on a tie")

    # 6) the status line, one composite pin
    c = MaskRunCampaign(Config(MODE_FAIL_COUNT, 3, 10))
    for p, f, cnt in verdicts([(True, float("nan"), 0),
                               (False, 1000.0, 2),
                               (False, 1000.0, 4)]):
        c.record(p, f, cnt)
    line = c.status_line()
    print("      status: %r" % line)
    check(line == "run 3 · 1 pass · 2 fail · streak 2 fail · running"
          " · worst run 3 (4 bins) · first-fail recurs @ 1000 Hz"
          " (2 of 2 fails)",
          "the status line: the policy line + the worst run + the "
          "recurring first-fail")

    # 7) a pass-only campaign carries no diagnostics
    c = MaskRunCampaign(Config(MODE_CONSECUTIVE_PASS, 2, 10))
    c.record(True, float("nan"), 0)
    c.record(True, float("nan"), 0)
    check(c.status_line()
          == "run 2 · 2 pass · 0 fail · streak 2 pass · stopped",
          "a pass-only campaign: the diagnostics stay silent")

    # 8) the refusals
    c = MaskRunCampaign(Config(MODE_FAIL_COUNT, 5, 10))
    check(throws(lambda: c.record(True, 1000.0, 0), M_PASS_WITH_FAIL),
          "refusal: a passing run carries no first-fail frequency")
    check(throws(lambda: c.record(False, float("nan"), 3),
                 M_FAIL_NEEDS_FAIL),
          "refusal: a failing run needs its first-fail frequency")
    check(throws(lambda: c.record(False, -1000.0, -1), M_NEG),
          "refusal: the fail-bin count must not be negative")
    check(throws(lambda: c.record(False, 1000.0, 0), M_ZERO),
          "refusal: a failing run needs at least one failing bin")

    # 9) the after-stop guard (the R206 message) + the null config
    c2 = MaskRunCampaign(Config(MODE_FAIL_COUNT, 1, 5))
    c2.record(False, 1000.0, 1)
    check(throws(lambda: c2.record(True, float("nan"), 0), M_FINISHED)
          and throws(lambda: MaskRunCampaign(None), M_NULL),
          "the after-stop guard (the R206 message) + the null config")

    # 10) the config refusals are inherited
    check(throws(lambda: Config(MODE_PASS_COUNT, 0, 5), M_N)
          and throws(lambda: Config(MODE_PASS_COUNT, 3, 0), M_BUDGET)
          and throws(lambda: Config(MODE_PASS_COUNT, 5, 3), M_BUDGET_N),
          "the config refusals are inherited from the R206 contract")

    print("\n%d/%d" % (passed, passed + failed))
    return failed


if __name__ == "__main__":
    raise SystemExit(main())
