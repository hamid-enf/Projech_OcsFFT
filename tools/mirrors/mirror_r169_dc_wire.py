#!/usr/bin/env python3
# =====================================================================
# mirror_r169_dc_wire.py — R169: the DC wire's numbers, without a compiler
# ---------------------------------------------------------------------------
# His core self-test's one failure was a FIXTURE, and a fixture's numbers must
# be reproducible somewhere that does not need `dotnet`. This mirror replays
# the three laws the corrected card rides, with the same arithmetic the C#
# uses (round-half-up, not Python's banker's rounding):
#
#   DcLaw.DutyPercent(50, 8)            = 8 + 92 * 0.5 = 54 %
#   PwmClockSolver.Solve(240 MHz, 20 kHz) -> d = 12000 -> PSC 0, ARR 11999
#   MotorWire.CcrOfPercent(54, 11999)   = round(0.54 * 12000) = 6480
#   DIR full                            = round(1.0 * 12000)   = ARR + 1
#   MotorWire.DutyPercentOf(6480, 11999)= 54.0 %
#
# and the refusal laws he met: one pin, and two pins on two timers.
# =====================================================================
import math
import sys

PSC_MAX_PLUS_1 = 65536
SEARCH_RADIUS = 8192

_pass = 0
_fail = 0


def check(name, got, want):
    global _pass, _fail
    ok = got == want
    if isinstance(got, float) or isinstance(want, float):
        ok = abs(got - want) < 1e-9
    if ok:
        _pass += 1
    else:
        _fail += 1
        print("FAIL  %s\n        got  %r\n        want %r" % (name, got, want))


def round_half_up(x):
    """C#'s cast of (x + 0.5) — NOT Python's round()."""
    return int(math.floor(x + 0.5))


# ---- the laws, transcribed ------------------------------------------------

def dc_duty_percent(speed_percent, stiction_percent):
    s = abs(speed_percent)
    if s < 0.0001:
        return 0.0
    s = min(s, 100.0)
    stiction_percent = min(max(stiction_percent, 0.0), 60.0)
    duty = stiction_percent + (100.0 - stiction_percent) * (s / 100.0)
    return min(duty, 100.0)


def try_factor_max_arr(d, limit):
    if d < 1:
        return None
    lo = max((d + limit - 1) // limit, 1)
    for a in range(lo, PSC_MAX_PLUS_1 + 1):
        if d % a:
            continue
        b = d // a
        if b <= limit:
            return a, b
    return None


def solve(timer_clock_hz, target_hz, wide32=False):
    if timer_clock_hz <= 0 or target_hz <= 0:
        return None
    if target_hz > timer_clock_hz / 2.0:
        return None
    limit = 4294967296 if wide32 else 65536
    d0 = round_half_up(timer_clock_hz / target_hz)
    if d0 < 2:
        return None
    for delta in range(0, SEARCH_RADIUS + 1):
        best = None
        for side in range(1 if delta == 0 else 2):
            d = d0 + delta if side == 0 else d0 - delta
            if d < 2:
                continue
            factored = try_factor_max_arr(d, limit)
            if factored is None:
                continue
            psc1, arr1 = factored
            achieved = timer_clock_hz / d
            err = abs(achieved - target_hz)
            if best is None or err < abs(best["error"]) :
                best = {"psc": psc1 - 1, "arr": arr1 - 1, "divider": d,
                        "fout": achieved, "error": achieved - target_hz}
        if best is not None:
            return best
    return None


def ccr_of_percent(duty_percent, arr, is_negative=False):
    duty = min(max(duty_percent, 0.0), 100.0)
    period = arr + 1
    high = round_half_up(duty / 100.0 * period)
    high = min(max(high, 0), period)
    return period - high if is_negative else high


def duty_percent_of(ccr, arr, is_negative=False):
    period = arr + 1.0
    high = period - ccr if is_negative else ccr
    return high / period * 100.0


# ---- the refusal laws (his failure) ---------------------------------------

def dc_refusal(pin_timers):
    """The four guards of MotorWire.Dc, in order — returns (refusal, actions)."""
    if len(pin_timers) < 2:
        return ("A DC motor needs a PWM pin and a direction pin — "
                "this slot carries %d (MotorPlanner claims two outputs: PWM + DIR)."
                % len(pin_timers), None)
    if pin_timers[0] != pin_timers[1]:
        return ("A DC motor's DIR pin must share the PWM timer: the plan is TIM%d's, "
                "and a DIR line on TIM%d would be programmed with another timer's "
                "period." % (pin_timers[0], pin_timers[1]), None)
    return (None, 2)


def main():
    # ---- the corrected card's numbers
    duty = dc_duty_percent(50.0, 8.0)
    check("a 50 % DC command with 8 % stiction is 54 % duty", duty, 54.0)

    plan = solve(240000000.0, 20000.0, False)
    check("240 MHz / 20 kHz solves to a divider", plan is not None, True)
    check("its PSC is 0", plan["psc"], 0)
    check("its ARR is 11999", plan["arr"], 11999)
    check("its frequency is exact", plan["fout"], 20000.0)

    arr = plan["arr"]
    pwm_ccr = ccr_of_percent(duty, arr)
    dir_ccr = ccr_of_percent(100.0, arr)
    check("the PWM compare is 6480", pwm_ccr, 6480)
    check("the DIR line is full: CCR = ARR + 1", dir_ccr, arr + 1)
    check("reading the PWM compare back gives 54 %", duty_percent_of(pwm_ccr, arr), 54.0)
    check("reading the DIR compare back gives 100 %", duty_percent_of(dir_ccr, arr), 100.0)

    # ---- his failure, as a law
    refusal, actions = dc_refusal([1])
    check("ONE pin refuses", actions, None)
    check("and the message carries the count ('carries 1')",
          "this slot carries 1" in (refusal or ""), True)
    check("and it names what the motor needs",
          "PWM pin and a direction pin" in (refusal or ""), True)

    refusal, actions = dc_refusal([1, 17])
    check("two pins on two timers refuse", actions, None)
    check("and the message says the timers must match",
          "must share the PWM timer" in (refusal or ""), True)
    check("and it names BOTH timers", "TIM1" in (refusal or "") and "TIM17" in (refusal or ""), True)

    refusal, actions = dc_refusal([1, 1])
    check("two pins on ONE timer produce the two actions", actions, 2)
    check("with no refusal", refusal, None)

    # ---- the servo numbers the same block still asserts (R156)
    servo_plan = solve(240000000.0, 50.0, False)
    check("the servo frame solves on 240 MHz", servo_plan is not None, True)
    check("its ARR is 63999", servo_plan["arr"], 63999)
    check("90 deg (7.5 %) is CCR 4800", ccr_of_percent(7.5, servo_plan["arr"]), 4800)
    check("0 deg is 2.5 %", ccr_of_percent(2.5, servo_plan["arr"]), 1600)
    check("180 deg is 12.5 %", ccr_of_percent(12.5, servo_plan["arr"]), 8000)

    print()
    print("mirror_r169_dc_wire: %d/%d" % (_pass, _pass + _fail))
    return 0 if _fail == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
