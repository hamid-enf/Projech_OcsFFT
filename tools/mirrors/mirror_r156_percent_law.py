#!/usr/bin/env python3
"""R156 mirror — the percent law, the cyclic pulse count, the left dock.

HIS LOG (the "Lock meter" block):
    [FAIL] R154: a 90-degree servo command lands at 7.5 % duty — duty=100.000000
    [FAIL] R154: a 1 kHz step rate on a 16 kHz carrier is 64 pulses — pulses=63
    [FAIL] R154: a duty past the frame clamps to the end stop
and his screen: every panel read PSC 74 ARR 63999 CCR 64000 (100 %).

This mirror reproduces both faults from the laws as they stood, then pins
the fixed laws (transcribed from the C#):
  MotorMath.cs   ServoLaw.PulseUs / DutyPercent / AngleFromDuty / FrameMs
                 StepperLaw.StepTable / PulsesInTable
  MotorWire.cs   CcrOfPercent / DutyPercentOf / Describe
  PwmClockSolver Arr from the 240 MHz timer clock at 50 Hz
"""
import sys

passed = 0
failed = 0


def law(n, title, ok, why=""):
    global passed, failed
    if ok:
        passed += 1
        print("PASS  %s" % title)
    else:
        failed += 1
        print("FAIL  %s%s" % (title, ("  [" + why + "]") if why else ""))


FRAME_MS = 20.0
MIN_US = 500.0
MAX_US = 2500.0
TIMER_HZ = 240000000.0


def pulse_us(angle):
    a = min(180.0, max(0.0, angle))
    return MIN_US + (MAX_US - MIN_US) * (a / 180.0)


def duty_percent(angle):
    return pulse_us(angle) / (FRAME_MS * 1000.0) * 100.0


def angle_from_duty(duty_pct):
    if duty_pct != duty_pct:
        duty_pct = 0.0
    us = duty_pct / 100.0 * FRAME_MS * 1000.0
    t = (us - MIN_US) / (MAX_US - MIN_US)
    t = min(1.0, max(0.0, t))
    return t * 180.0


def arr_for(hz, timer_hz=TIMER_HZ):
    """The solver's integer plan: the smallest error over the divider."""
    best = None
    for psc in range(0, 65536):
        arr = round(timer_hz / (hz * (psc + 1))) - 1
        if arr < 1 or arr > 65535:
            continue
        fout = timer_hz / ((psc + 1) * (arr + 1))
        err = abs(fout - hz)
        if best is None or err < best[0]:
            best = (err, psc, arr)
        if err == 0:
            break
    return best[1], best[2]


def ccr_percent_fixed(duty_pct, arr, negative=False):
    """R156's CcrOfPercent: percent -> fraction -> the solver's clamp."""
    duty_pct = 0.0 if duty_pct != duty_pct else min(100.0, max(0.0, duty_pct))
    period = arr + 1
    high = int(duty_pct / 100.0 * period + 0.5)
    high = max(0, min(period, high))
    return period - high if negative else high


def ccr_percent_old(duty_pct, arr):
    """R155's CcrOf (the bug): percent passed where a fraction was wanted."""
    period = arr + 1
    high = int(duty_pct * period + 0.5)
    return max(0, min(period, high))


def duty_of_ccr(ccr, arr):
    return ccr / (arr + 1.0) * 100.0


def step_table(step_hz, carrier_hz, points):
    cycles = step_hz / carrier_hz * points
    if cycles < 1.0 or abs(cycles - round(cycles)) > 1e-6:
        raise ValueError("the step rate does not fit the carrier as whole pulses")
    pulses = int(round(cycles))
    half = max(1, points // (pulses * 2))
    return [1.0 if (i // half) % 2 == 0 else 0.0 for i in range(points)]


def pulses_cyclic(table):
    n = len(table)
    return sum(1 for i in range(n)
               if table[i] > 0.5 and table[(i + n - 1) % n] < 0.5)


def pulses_old(table):
    return sum(1 for i in range(1, len(table))
               if table[i] > 0.5 and table[i - 1] < 0.5)


print("R156 — the percent law, the pulse count, the dock\n")

# ---- 1. HIS SCREEN: the servo at 50 Hz on the 240 MHz clock --------------
psc, arr = arr_for(50.0)
law(1, "the servo frame solves to PSC 74 / ARR 63999 on the 240 MHz timer (his screen)",
    (psc, arr) == (74, 63999), "psc=%d arr=%d" % (psc, arr))

old_ccr = ccr_percent_old(duty_percent(90), arr)
law(2, "THE BUG REPRODUCED: passing the percent straight through clamps to CCR 64000 = 100 %",
    old_ccr == 64000 and abs(duty_of_ccr(old_ccr, arr) - 100.0) < 1e-9,
    "ccr=%d duty=%.6f" % (old_ccr, duty_of_ccr(old_ccr, arr)))

new_ccr = ccr_percent_fixed(duty_percent(90), arr)
law(3, "THE FIX: 90 deg -> 7.5 % -> CCR 4800 (the pulse is 1.5 ms of a 20 ms frame)",
    new_ccr == 4800 and abs(duty_of_ccr(new_ccr, arr) - 7.5) < 1e-9,
    "ccr=%d duty=%.6f" % (new_ccr, duty_of_ccr(new_ccr, arr)))
law(4, "0 deg -> 2.5 % (CCR 1600) and 180 deg -> 12.5 % (CCR 8000)",
    ccr_percent_fixed(2.5, arr) == 1600 and ccr_percent_fixed(12.5, arr) == 8000,
    "%d / %d" % (ccr_percent_fixed(2.5, arr), ccr_percent_fixed(12.5, arr)))
law(5, "100 % is still 100 % (a bench duty request is NOT broken by the conversion)",
    ccr_percent_fixed(100.0, arr) == arr + 1)
law(6, "a negative channel's 7.5 % is (period - CCR) — the silicon inverts the reference",
    ccr_percent_fixed(7.5, arr, True) == (arr + 1) - 4800)

# the DC panel: stiction 8 %, 50 % speed -> 54 %
dc = 8.0 + (100.0 - 8.0) * 0.5
law(7, "the DC law: 50 %% speed at 8 %% stiction is 54 % duty (not 100)",
    abs(dc - 54.0) < 1e-12 and ccr_percent_fixed(dc, arr) == 34560,
    "%d" % ccr_percent_fixed(dc, arr))

# ---- 2. HIS "pulses=63" -------------------------------------------------
tbl = step_table(1000.0, 16000.0, 1024)
law(8, "the 1 kHz step table on a 16 kHz carrier holds 64 pulses (his card's number)",
    pulses_cyclic(tbl) == 64, str(pulses_cyclic(tbl)))
law(9, "THE BUG REPRODUCED: the rising-edge scan misses the first pulse — 63",
    pulses_old(tbl) == 63, str(pulses_old(tbl)))
law(10, "the table's shape: 8 high / 8 low, half the points high",
    tbl[:8] == [1.0] * 8 and tbl[8:16] == [0.0] * 8 and sum(tbl) == 512)
law(11, "a 500 Hz rate on the same carrier is 32 pulses (the law, not a special case)",
    pulses_cyclic(step_table(500.0, 16000.0, 1024)) == 32)

# ---- 3. THE END-STOP CARD his log caught ---------------------------------
law(12, "a duty past the frame clamps to the FAR end stop: AngleFromDuty(100) = 180",
    abs(angle_from_duty(100.0) - 180.0) < 1e-12,
    "%.6f" % angle_from_duty(100.0))
law(13, "and below zero clamps to 0 — neither end runs away",
    abs(angle_from_duty(-5.0)) < 1e-12)

# ---- 4. ROUND TRIP through the frame (angle -> duty -> angle) ------------
worst = max(abs(angle_from_duty(duty_percent(a)) - a) for a in range(0, 181))
law(14, "angle -> duty -> angle round-trips over the whole 0..180 travel",
    worst < 1e-9, "worst=%.3g" % worst)

print("\n%d passed, %d failed" % (passed, failed))
sys.exit(0 if failed == 0 else 1)
