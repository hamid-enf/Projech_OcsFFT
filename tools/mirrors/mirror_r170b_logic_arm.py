#!/usr/bin/env python3
# =====================================================================
# mirror_r170b_logic_arm.py — R170b: why ARM says what it says
# ---------------------------------------------------------------------
# His bench, after the R170 flash:
#
#     Capture -> "LOGIC_ARM refused: status 0x03 (bad parameter)"
#     Live    -> the same, and the chart stays empty
#
# The board is the latest build and the numbers (1 MS/s, 10,000 samples,
# both groups, ceiling 24,576) are all legal — so the refusal was never a
# PARAMETER. R170b gives the port its own codes and maps them to statuses:
#
#     ENF_LOGIC_ERR_CONFIG      -1  ->  ENF_ST_PARAM      (0x03)
#     ENF_LOGIC_ERR_TIMER_OWNED -2  ->  ENF_ST_ORDER      (0x04)
#     ENF_LOGIC_ERR_DMA_INIT    -3  ->  ENF_ST_OVERRUN    (0x06)
#     ENF_LOGIC_ERR_DMA_START   -4  ->  ENF_ST_OVERRUN    (0x06)
#     ENF_LOGIC_ERR_TIMER_INIT  -5  ->  ENF_ST_OVERRUN    (0x06)
#
# and the arm clears a DMA stream's EN bit before HAL_DMA_Init (an enabled
# stream makes that call answer HAL_ERROR — the wedge his second ARM would
# have inherited from the first).
#
# The arithmetic that must stay legal for his exact request is pinned too.
# =====================================================================
import sys

_pass = 0
_fail = 0


def check(name, got, want):
    global _pass, _fail
    if got == want:
        _pass += 1
    else:
        _fail += 1
        print("FAIL  %s\n        got  %r\n        want %r" % (name, got, want))


# ---- the refusal mapping ------------------------------------------------
ERR_CONFIG = -1
ERR_TIMER_OWNED = -2
ERR_DMA_INIT = -3
ERR_DMA_START = -4
ERR_TIMER_INIT = -5

ST_PARAM = 0x03
ST_ORDER = 0x04
ST_OVERRUN = 0x06


def status_for(code):
    if code == ERR_TIMER_OWNED:
        return ST_ORDER
    if code in (ERR_DMA_INIT, ERR_DMA_START, ERR_TIMER_INIT):
        return ST_OVERRUN
    return ST_PARAM


check("a config refusal is PARAM", status_for(ERR_CONFIG), ST_PARAM)
check("an owned pace timer is ORDER, not PARAM", status_for(ERR_TIMER_OWNED), ST_ORDER)
check("a stream that will not initialise is OVERRUN", status_for(ERR_DMA_INIT), ST_OVERRUN)
check("a stream that will not arm is OVERRUN", status_for(ERR_DMA_START), ST_OVERRUN)
check("a timer that will not initialise is OVERRUN", status_for(ERR_TIMER_INIT), ST_OVERRUN)
check("no code is silent", [status_for(c) for c in (ERR_CONFIG, ERR_TIMER_OWNED,
                                                    ERR_DMA_INIT, ERR_DMA_START,
                                                    ERR_TIMER_INIT)].count(ST_PARAM), 1)

# ---- his exact request must be legal (the config branch cannot be it) ---
TIM_CLK = 240000000
MIN_RATE, MAX_RATE = 1000, 10000000
POOL = 98304
CEIL_BOTH = POOL // 4
CEIL_ONE = POOL // 2


def arm_period_ok(rate):
    hz = TIM_CLK
    psc = 0
    if hz // rate > 65536:
        psc = (hz // rate) // 65536
        hz = hz // (psc + 1)
    arr = (hz // rate) - 1
    return 1 <= arr <= 65535, psc, arr


ok, psc, arr = arm_period_ok(1000000)
check("1 MS/s is inside the rate window", MIN_RATE <= 1000000 <= MAX_RATE, True)
check("10,000 samples fit the two-group ceiling", 16 <= 10000 <= CEIL_BOTH, True)
check("the two-group ceiling is 24,576", CEIL_BOTH, 24576)
check("the one-group ceiling is 49,152", CEIL_ONE, 49152)
check("1 MS/s gives a legal ARR", ok, True)
check("1 MS/s is PSC 0 / ARR 239", (psc, arr), (0, 239))

print("%d/%d" % (_pass, _pass + _fail))
sys.exit(0 if _fail == 0 else 1)
