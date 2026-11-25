# -*- coding: utf-8 -*-
# mirror_r36_s1001.py — the S10-01 low-rate anchor simulation (V2 audit)
# =============================================================================
# The audit's finding, adjudicated on the R282.131 tree: the R26/R282as
# anchor law (output-end continuity, raw-grid gap verdict, ceil(missing/D))
# is correct — but the drain's early return for an EMPTY DECIMATED SLICE
# sits BEFORE the anchor block. At fs=50 (D = ceil(3700/50) = 74 > the 64-
# sample slice floor) a slice can hold a partial group and emit NOTHING:
# the raw end freezes, and the next non-empty slice reads the frozen end
# as a REAL RAW HOLE — a false NoteGap on the tap (the FFT's ReadNew cut),
# a false recorder gap and a false mirror epoch. The audit's disease in
# its surviving low-rate form.
#
# This mirror simulates the drain slice loop (S raw samples), the carry
# decimator, the anchor law, and the mirror's epoch predictor, at several
# ladder rates. Two shapes:
#   RED   — the current early return (the anchor skipped on empty slices)
#   GREEN — the R36 fix (the anchor advances on EVERY slice)
#
# The GREEN law must read: zero false gaps and zero false epochs at every
# rate (one epoch total), while a REAL hole (an injected 64-sample drop at
# fs=100) still opens exactly ONE gap and ONE epoch — the fix must not
# blind the honest verdict. No numpy; plain python3.
# =============================================================================
import math
import sys

SLICE = 64          # the drain's slice floor (raw samples)
LADDER = [1, 20, 50, 100, 200, 1000]


def decimate(carry_state, raws, d):
    """The carry decimator: (carry_count, acc) state, returns (outputs, new_state)."""
    carry, acc = carry_state
    out = []
    for x in raws:
        acc += x
        carry += 1
        if carry == d:
            out.append(acc / d)
            acc = 0.0
            carry = 0
    return out, (carry, acc)


def run(fs, slices=2000, fix=True, hole_at=None):
    """One channel's drain: the slice loop + the anchor + the mirror predictor.

    Returns (false_gaps, epochs, drops, real_gaps). The predictor works in
    OUTPUT units (x0 integer): the epoch law is |x0 - predicted| > 0.5.
    """
    d = int(math.ceil(3700.0 / fs))          # D = ceil(3700/fs), the R270 ladder
    dx_out = 1.0                             # one output unit per output sample
    carry = (0, 0.0)
    raw_end = None       # _tapRawWireEnd (None = never set)
    out_end = None       # _tapWireEnd
    rate_set = False     # the rebase latch (rate/ratio change or first)
    gaps = 0             # NoteGap fires (real + false — separated below)
    real_gaps = 0
    epochs = 0
    drops = 0
    last_x0 = None
    last_count = 0
    raw_pos = 0

    for k in range(slices):
        raws = list(range(raw_pos, raw_pos + SLICE))
        slice_raw_start = raw_pos
        raw_pos += SLICE
        if hole_at is not None and k == hole_at:
            # a REAL wire hole: the slice's raws never arrive; the stream
            # jumps a full slice (the segment ledger's honest jump)
            raws = []
            slice_raw_start = raw_pos  # the pull lands PAST the hole
        outputs, carry = decimate(carry, raws, d)

        if not outputs and not fix:
            # RED: the early return — the anchor never runs for this slice
            continue

        if not rate_set or raw_end is None:
            # the rebase: a new grid's first anchor is its floor point
            out_start = slice_raw_start // d
            rate_set = True
        elif slice_raw_start > raw_end:
            missing = slice_raw_start - raw_end
            gap_out = (missing + d - 1) // d
            gaps += 1
            if hole_at is not None and k >= hole_at:
                real_gaps += 1
            out_start = out_end + gap_out
        else:
            out_start = out_end
        raw_end = slice_raw_start + len(raws)
        out_end = out_start + len(outputs)

        if not outputs:
            continue   # nothing to feed the mirror (the anchor advanced)

        # the mirror predictor (output units; |x0 - predicted| > 0.5)
        if last_x0 is None:
            epochs += 1
        else:
            predicted = last_x0 + last_count
            if abs(out_start - predicted) > 0.5 * dx_out:
                epochs += 1
                if out_start < predicted - 0.5:
                    drops += 1
        last_x0 = out_start
        last_count = len(outputs)

    false_gaps = gaps - real_gaps
    return false_gaps, epochs, drops, real_gaps


def main():
    ok = True
    print("S10-01 low-rate anchor — RED (the early return skips the anchor):")
    for fs in LADDER:
        fg, ep, dr, rg = run(fs, fix=False)
        print("  fs=%-5d D=%-4d false_gaps=%-5d epochs=%-5d drops=%-3d real_gaps=%d"
              % (fs, int(math.ceil(3700.0 / fs)), fg, ep, dr, rg))
        if fs in (1, 20, 50) and fg == 0:
            ok = False
            print("    !! the RED shape was expected to fabricate holes at fs=%d" % fs)
    print("GREEN (the R36 fix — the anchor advances on EVERY slice):")
    for fs in LADDER:
        fg, ep, dr, rg = run(fs, fix=True)
        print("  fs=%-5d D=%-4d false_gaps=%-5d epochs=%-5d drops=%-3d real_gaps=%d"
              % (fs, int(math.ceil(3700.0 / fs)), fg, ep, dr, rg))
        if fg != 0 or ep != 1 or dr != 0:
            ok = False
            print("    !! the GREEN law must read 0/1/0 at every rate")
    # the honest verdict survives: a REAL 64-sample hole at fs=100 opens
    # exactly ONE gap and ONE epoch (the fix must not blind the mirror)
    fg, ep, dr, rg = run(100, fix=True, hole_at=500)
    print("REAL HOLE (an injected 64-sample drop at fs=100, GREEN law):")
    print("  false_gaps=%d epochs=%d drops=%d real_gaps=%d" % (fg, ep, dr, rg))
    if rg != 1 or ep != 2 or fg != 0:
        ok = False
        print("    !! a real hole must open exactly one gap and one epoch")
    print("RESULT: %s" % ("PASS" if ok else "FAIL"))
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
