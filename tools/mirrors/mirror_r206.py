#!/usr/bin/env python3
"""mirror_r206.py — the Python twin of the R206 run-until campaign engine.

The automation epoch's first piece: the production-line RUN-UNTIL
policy over sequence verdicts (the SoundCheck "run until pass" face).
The engine is PURE POLICY - it judges verdicts, it never owns an
acquisition (the app feeds one verdict per sequence run; the honesty
rule from R197: a run-until needs the automation epoch, and this IS
that epoch's core).

Four modes, every parameter meaningful everywhere (the R202 no-op
lesson):
  PassCount        stop when TOTAL passes reach N
  FailCount        stop when TOTAL fails reach N
  ConsecutivePass  stop at N consecutive passes
  ConsecutiveFail  stop at N consecutive fails
MaxRuns is the hard budget of EVERY mode - a streak hunt cannot run
forever.  The GOAL beats the BUDGET when both complete on the same
run (the goal was met on the last allowed run - that is a pass, not
a budget-out).

The verdicts after a stop are refused: a late verdict would corrupt
the stats of a finished campaign.
"""

MODE_PASS_COUNT = 0
MODE_FAIL_COUNT = 1
MODE_CONSECUTIVE_PASS = 2
MODE_CONSECUTIVE_FAIL = 3
MODE_NAMES = ["passes", "fails", "consecutive passes",
              "consecutive fails"]

M_NULL = "The campaign configuration must not be null."
M_MODE = "The run-until mode is not one of the four."
M_N = "The target must be at least one run."
M_BUDGET = "The run budget must be at least one run."
M_BUDGET_N = "The run budget must be at least the target."
M_FINISHED = "The campaign is finished - no more verdicts."


class Config(object):
    def __init__(self, mode, n, max_runs):
        if not (0 <= int(mode) <= 3):
            raise ValueError(M_MODE)
        if not (n >= 1):
            raise ValueError(M_N)
        if not (max_runs >= 1):
            raise ValueError(M_BUDGET)
        if max_runs < n:
            raise ValueError(M_BUDGET_N)
        self.mode = int(mode)
        self.n = n
        self.max_runs = max_runs


class Campaign(object):
    def __init__(self, config):
        if config is None:
            raise ValueError(M_NULL)
        self.config = config
        self.runs = 0
        self.passes = 0
        self.fails = 0
        self.streak_kind = None      # None / "pass" / "fail"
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

        goal = False
        reason = ""
        cfg = self.config
        if cfg.mode == MODE_PASS_COUNT and self.passes >= cfg.n:
            goal = True
            unit = "passing run" if cfg.n == 1 else "passing runs"
            reason = "goal met: " + str(cfg.n) + " " + unit + "."
        elif cfg.mode == MODE_FAIL_COUNT and self.fails >= cfg.n:
            goal = True
            unit = "failing run" if cfg.n == 1 else "failing runs"
            reason = "goal met: " + str(cfg.n) + " " + unit + "."
        elif (cfg.mode == MODE_CONSECUTIVE_PASS and passed
              and self.streak_len >= cfg.n):
            goal = True
            reason = ("goal met: " + str(cfg.n)
                      + " consecutive passes (runs "
                      + str(self.runs - cfg.n + 1) + "-" + str(self.runs)
                      + ").")
        elif (cfg.mode == MODE_CONSECUTIVE_FAIL and not passed
              and self.streak_len >= cfg.n):
            goal = True
            reason = ("goal met: " + str(cfg.n)
                      + " consecutive fails (runs "
                      + str(self.runs - cfg.n + 1) + "-" + str(self.runs)
                      + ").")

        if goal:
            self.stopped = True
            self.reason = reason
            return True
        if self.runs >= cfg.max_runs:
            self.stopped = True
            if cfg.mode == MODE_PASS_COUNT:
                tail = str(self.passes) + " of " + str(cfg.n) + " passes"
            elif cfg.mode == MODE_FAIL_COUNT:
                tail = str(self.fails) + " of " + str(cfg.n) + " fails"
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
        streak = "0" if self.streak_kind is None else str(self.streak_len)
        streak += " " + (self.streak_kind or "-")
        return ("run " + str(self.runs) + " · " + str(self.passes)
                + " pass · " + str(self.fails) + " fail · streak "
                + streak + " · " + state)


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

    def play(cfg, verdicts):
        c = Campaign(cfg)
        for v in verdicts:
            if c.record(v):
                break
        return c

    # 1) PassCount: stop when total passes reach N
    c = play(Config(MODE_PASS_COUNT, 3, 10), [True, True, False, True])
    print("      pass-count: %r" % c.reason)
    check(c.stopped and c.runs == 4 and c.passes == 3 and c.fails == 1
          and c.reason == "goal met: 3 passing runs.",
          "PassCount: stops the run TOTAL passes reach N "
          "(T T F T -> run 4)")

    # 2) FailCount N=1: the first fail
    c = play(Config(MODE_FAIL_COUNT, 1, 10), [True, True, False])
    print("      first-fail: %r" % c.reason)
    check(c.stopped and c.runs == 3 and c.reason
          == "goal met: 1 failing run.",
          "FailCount N=1: the first failing run stops the campaign")

    # 3) ConsecutivePass with a reset: T T F T T T
    c = play(Config(MODE_CONSECUTIVE_PASS, 3, 10),
              [True, True, False, True, True, True])
    print("      consec-pass: %r" % c.reason)
    check(c.stopped and c.runs == 6 and c.reason
          == "goal met: 3 consecutive passes (runs 4-6)."
          and c.best_pass_streak == 3,
          "ConsecutivePass: the opposite verdict RESETS the streak "
          "(T T F T T T -> runs 4-6)")

    # 4) the goal beats the budget
    c = play(Config(MODE_CONSECUTIVE_PASS, 3, 3), [True, True, True])
    print("      goal-vs-budget: %r" % c.reason)
    check(c.stopped and c.reason.startswith("goal met:"),
          "the GOAL beats the BUDGET when both complete on the same run")

    # 5) the budget unmet (with the mode's own tail)
    c = play(Config(MODE_CONSECUTIVE_FAIL, 3, 5),
              [True, False, True, False, True])
    print("      budget: %r" % c.reason)
    check(c.stopped and c.runs == 5 and c.reason
          == "budget reached: 5 runs - the goal unmet "
          "(best fail streak 1 of 3).",
          "the budget tail names the miss in the mode's own units "
          "(best fail streak 1 of 3)")

    # 6) the budget tails of the other modes (budget >= target always)
    c = play(Config(MODE_PASS_COUNT, 5, 5), [True, True, False, True, False])
    print("      pass-count budget: %r" % c.reason)
    check(c.reason == "budget reached: 5 runs - the goal unmet "
          "(3 of 5 passes).",
          "the PassCount budget tail: (3 of 5 passes)")
    c = play(Config(MODE_FAIL_COUNT, 3, 4), [True, False, True, True])
    print("      fail-count budget: %r" % c.reason)
    check(c.reason == "budget reached: 4 runs - the goal unmet "
          "(1 of 3 fails).",
          "the FailCount budget tail: (1 of 3 fails)")
    c = play(Config(MODE_CONSECUTIVE_PASS, 4, 6),
              [True, True, True, False, True, True])
    print("      consec budget: %r" % c.reason)
    check(c.reason == "budget reached: 6 runs - the goal unmet "
          "(best streak 3 of 4).",
          "the ConsecutivePass budget tail: (best streak 3 of 4)")

    # 7) the status line, mid-campaign and stopped
    c = play(Config(MODE_CONSECUTIVE_PASS, 4, 10),
              [True, True, False, True])
    line = c.status_line()
    print("      status mid: %r" % line)
    check(line == "run 4 · 3 pass · 1 fail · streak 1 pass · running",
          "the status line mid-campaign: run 4 · 3 pass · 1 fail · "
          "streak 1 pass · running (T T F T - the F broke the T T "
          "streak, the current streak is the LAST run alone)")
    c2 = play(Config(MODE_CONSECUTIVE_PASS, 3, 10), [True, True, True])
    line2 = c2.status_line()
    print("      status stopped: %r" % line2)
    check(line2 == "run 3 · 3 pass · 0 fail · streak 3 pass · stopped",
          "the status line stopped: run 3 · 3 pass · 0 fail · "
          "streak 3 pass · stopped")

    # 8) the finished guard: a late verdict is refused
    check(throws(lambda: c2.record(True), M_FINISHED),
          "refusal: a verdict after the stop would corrupt the stats")

    # 9) the config refusals
    check(throws(lambda: Campaign(None), M_NULL),
          "refusal: the null configuration")
    check(throws(lambda: Config(4, 1, 1), M_MODE)
          and throws(lambda: Config(-1, 1, 1), M_MODE),
          "refusal: the mode must be one of the four")
    check(throws(lambda: Config(MODE_PASS_COUNT, 0, 5), M_N),
          "refusal: the target must be at least one run")
    check(throws(lambda: Config(MODE_PASS_COUNT, 3, 0), M_BUDGET),
          "refusal: the run budget must be at least one run")
    check(throws(lambda: Config(MODE_PASS_COUNT, 5, 3), M_BUDGET_N),
          "refusal: the run budget must be at least the target")

    print("\n%d/%d" % (passed, passed + failed))
    return failed


if __name__ == "__main__":
    raise SystemExit(main())
