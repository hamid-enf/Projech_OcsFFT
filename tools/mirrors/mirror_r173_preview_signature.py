#!/usr/bin/env python3
# =====================================================================
# mirror_r173_preview_signature.py — R173: the preview's signature sees
# the WHOLE pattern table (his "the calculations are fine, the DISPLAY
# is wrong").
# ---------------------------------------------------------------------
# Digital Output repaints the preview only when its signature changed.
# The old signature carried the table's LENGTH and its FIRST and LAST
# duty:
#
#     len : duties[0] : duties[len-1]
#
# and every PulseTrain table of a given length starts at 1 and ends at 0
# whatever `n` is — so n = 1 and n = 2 produced the SAME signature and the
# chart kept the previous design until a resize. His readings:
#
#     1 ≡ 2 · 4 = 2 lines · 8 = 2 lines · 16 = 4 lines
#
# This mirror reproduces the collision on the old spelling and proves the
# new one (FNV-1a over length + every duty's IEEE bits) separates them.
# =====================================================================
import struct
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


# ---- the generator's law (PwmPatterns.Generate, PulseTrain) -------------
def pulse_train(points, param, lo=0.0, hi=1.0):
    """The C# law, line for line — INCLUDING R173's clamp: a table of
    `points` samples can show points/2 pulses and not one more, because at
    pulses == points the phase i*n/points is exactly i and every fraction is
    0 (his n = 8 and 16 painted a FLAT HIGH lane)."""
    n = max(1, min(param, max(1, points // 2)))
    out = []
    for i in range(points):
        f = float(i) * n / points
        f -= int(f) if f >= 0 else int(f) - 1
        v = 1.0 if f < 0.5 else 0.0
        out.append(lo + (hi - lo) * v)
    return out


# ---- the OLD signature (what the gate carried) --------------------------
def old_signature(duties):
    if not duties:
        return "-"
    return "%d:%r:%r" % (len(duties), duties[0], duties[-1])


# ---- the NEW signature (PatternSignature.Of) ----------------------------
OFFSET = 2166136261
PRIME = 16777619
MASK32 = 0xFFFFFFFF


def mix(h, value):
    return ((h ^ (value & MASK32)) * PRIME) & MASK32


def signature(duties):
    if not duties:
        return 0
    h = OFFSET
    h = mix(h, len(duties))
    for duty in duties:
        bits = struct.unpack("<Q", struct.pack("<d", duty))[0]
        h = mix(h, bits & MASK32)
        h = mix(h, (bits >> 32) & MASK32)
    return 1 if h == 0 else h


# ---- 1. the collision he saw, on the old spelling ----------------------
POINTS = 64                      # a normal table; every length >= 32 collides
for points in (8, 16, 32, 64, 128, 256):
    olds = {old_signature(pulse_train(points, n)) for n in (1, 2, 4, 8, 16)}
    news = {signature(pulse_train(points, n)) for n in (1, 2, 4, 8, 16)}
    check("points = %d: the OLD gate collapses his four values" % points,
          len(olds) < 5, True)
    # what the table CAN hold: n beyond points/2 is the same design (the
    # clamp) — so two n that clamp to the same pulse count are one picture,
    # and that is honest, not a collision
    capacity = {min(n, max(1, points // 2)) for n in (1, 2, 4, 8, 16)}
    check("points = %d: the NEW signature separates every design the table holds" % points,
          len(news), len(capacity))

old_for_n = [old_signature(pulse_train(POINTS, n)) for n in range(1, 17)]
check("the OLD signature is ONE string for n = 1..16 (his 1 = 2)",
      len(set(old_for_n)), 1)
new_for_n = [signature(pulse_train(POINTS, n)) for n in range(1, 17)]
check("the NEW signature separates every n (1..16)", len(set(new_for_n)), 16)
check("no real table folds to the empty sentinel", 0 in new_for_n, False)
check("n = 4 and n = 8 are the same OLD design (the gate never repainted)",
      old_signature(pulse_train(POINTS, 4)) == old_signature(pulse_train(POINTS, 8)), True)
check("...and the new one separates them",
      signature(pulse_train(POINTS, 4)) != signature(pulse_train(POINTS, 8)), True)

# ---- 1b. the generator's own clamp (the flat-high lane) ----------------
flat = pulse_train(8, 16)
check("8 samples can hold 4 pulses, and n = 16 is clamped to it",
      flat, [1.0, 0.0, 1.0, 0.0, 1.0, 0.0, 1.0, 0.0])

def edges(table):
    return sum(1 for i in range(1, len(table)) if table[i] != table[i - 1])

check("a train always ALTERNATES (never a flat high line)",
      [edges(pulse_train(POINTS, n)) for n in (1, 2, 4, 8, 16)], [1, 3, 7, 15, 31])

# ---- 2. the hash's honesty ---------------------------------------------
def sine(points, cycles):
    return [0.5 - 0.5 * __import__("math").cos(2.0 * 3.141592653589793 * cycles * i / points)
            for i in range(points)]


a = sine(64, 2)
b = list(a)
check("the same table hashes the same", signature(a), signature(b))
c = list(a)
c[31] += 1e-9
check("ONE changed sample is a different signature", signature(a) != signature(c), True)
d = list(a)
d[3], d[4] = d[4], d[3]
check("two swapped samples are a different signature", signature(a) != signature(d), True)
check("length alone changes it", signature(a) != signature(a + [a[-1]]), True)
check("no table is the reserved 0", signature(None), 0)
check("an empty table is the reserved 0 too", signature([]), 0)

# ---- 3. the string form ------------------------------------------------
def text(duties):
    h = signature(duties)
    return "-" if h == 0 else "%08X" % h


check("no table reads '-' (the old spelling for 'no design')", text(None), "-")
check("a table is eight upper-case hex digits", len(text(a)), 8)
check("the text is stable", text(a), text(list(a)))

print("%d/%d" % (_pass, _pass + _fail))
sys.exit(0 if _fail == 0 else 1)
