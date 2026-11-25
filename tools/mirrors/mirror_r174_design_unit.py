#!/usr/bin/env python3
# =====================================================================
# mirror_r174_design_unit.py — R174: the repeats control multiplies the
# DESIGN, not whatever the LCM happened to be.
# ---------------------------------------------------------------------
# His bench: «پریودها رو ×۲ کنم چیزی تغییر نمی‌کنه» — set the repeats to 2
# and nothing changed; 1 and 2 were the same picture, and 4 / 8 / 16 drew
# 2 / 2 / 4 loops.
#
# The old window:
#
#     window = LCM(carrier periods) * periods        (the carriers only)
#     window = pattern loop length * ceil(window / loop length)   <- the
#              R152 "stretch to a whole number of loops" MULTIPLIED it
#              behind the control's back
#
# So for a 64-point pattern on a fast carrier, periods 1 and 2 both landed
# on ONE loop. The new law:
#
#     unit   = LCM(pattern loops)  then LCM with every carrier period
#     window = unit * periods
#
# and the drawn loop marks come from the same unit, so the number on the
# control and the marks on the chart can never disagree.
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


def gcd(a, b):
    a, b = abs(a), abs(b)
    while b:
        a, b = b, a % b
    return a


def lcm(a, b):
    if a <= 0 or b <= 0:
        return 0
    return a // gcd(a, b) * b


# ---- the OLD window (carriers only, then the stretch) ------------------
def old_window(carriers, loops, periods):
    unit = 0
    for c in carriers:
        unit = c if unit == 0 else lcm(unit, c)
    window = unit * periods
    for loop in loops:
        if loop <= 0 or window <= 0:
            continue
        import math
        window = loop * math.ceil(window / loop)
    return window


# ---- the NEW window ----------------------------------------------------
CEILING = 4000000


def design_unit(loops, carriers, ceiling=CEILING):
    unit = 0
    for one in loops:
        if one <= 0:
            continue
        unit = one if unit == 0 else lcm(unit, one)
        if unit <= 0 or unit > ceiling:
            return 0, False
    for c in carriers:
        if c <= 0:
            continue
        if unit == 0:
            unit = c
            continue
        unit = lcm(unit, c)
        if unit <= 0 or unit > ceiling:
            return 0, False
    if unit <= 0:
        return 0, False
    return unit, True


# his case: carrier 100 ticks, a 64-entry table at 200 ticks per entry
CARRIER = 100
LOOP = 200 * 64                      # 12,800 ticks — one full table
check("the OLD window gives periods 1 and 2 the SAME picture",
      old_window([CARRIER], [LOOP], 1) == old_window([CARRIER], [LOOP], 2), True)
# the stretch rounds UP to whole loops, so the count the chart drew was
# ceil(carrier * periods / loop) — NOT the number on the control
check("...and the drawn loop count is the ceil, not the control",
      [old_window([CARRIER], [LOOP], n) // LOOP for n in (1, 2, 4, 8, 16)],
      [1, 1, 1, 1, 1])
check("the OLD 4 and 8 are the same picture too",
      old_window([CARRIER], [LOOP], 4) == old_window([CARRIER], [LOOP], 8), True)

unit, whole = design_unit([LOOP], [CARRIER])
check("the NEW unit is the pattern's own loop", (unit, whole), (LOOP, True))
check("periods 1 / 2 / 4 are three different windows",
      len({unit * p for p in (1, 2, 4)}), 3)
check("and the loops in view ARE the number on the control",
      [unit * p // LOOP for p in (1, 2, 4, 8, 16)], [1, 2, 4, 8, 16])

# ---- without a pattern: the carriers' LCM ------------------------------
check("no pattern: unit = LCM(240k, 160k)", design_unit([0], [240000, 160000]),
      (480000, True))
check("a static design still multiplies", design_unit([0], [240000])[0] * 4,
      960000)

# ---- several loops: the LCM, not the biggest one -----------------------
check("two loops LCM together (200, 300 -> 600)", design_unit([200, 300], [100]),
      (600, True))
check("a loop that is a multiple of the carrier keeps it whole",
      design_unit([600], [100])[0] % 100, 0)

# ---- the ceiling -------------------------------------------------------
check("a unit past the ceiling is refused, never drawn",
      design_unit([5000000], [1]), (0, False))
check("the ceiling itself is allowed",
      design_unit([4000000], [4000000])[1], True)

print("%d/%d" % (_pass, _pass + _fail))
sys.exit(0 if _fail == 0 else 1)
