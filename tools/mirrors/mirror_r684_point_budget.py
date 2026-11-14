#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R684 mirror - the width-derived point budget, and the claim that it
cannot lose a feature.

THE CHANGE. SimpleLineChart.PointBudget replaces a flat 16384 with
2 buckets per device-independent pixel, clamped to [512, 16384].
SetLineData then decimates to that budget with a MIN/MAX envelope.

THE TWO THINGS THAT HAVE TO BE TRUE, and neither is obvious enough to
assert by reading:

  1. NO FEATURE IS LOST. Decimation here is min/max, not sampling, so a
     one-bin spike must still reach the chart at its full height no
     matter how small the budget gets. This is the whole justification
     for cutting the budget, and it is a property of the envelope that
     would be silently destroyed if anyone ever "optimised" the fold
     into a stride sample. So the mirror plants spikes in the worst
     places it can think of - the first bin, the last bin, one bin
     before a bucket boundary, one after - and demands the envelope
     carry every one of them.

  2. THE BUDGET IS A CEILING, NEVER EXCEEDED. The output is 2 points
     per bucket, and the arithmetic that derives the bucket count from
     the budget has a ceiling division in it, which is exactly where
     an off-by-one would put the payload over the limit and back onto
     the Large Object Heap this round exists to clear.

AND THE POINT OF THE EXERCISE: the payload has to actually get smaller,
and specifically it has to cross BELOW the 85000-byte Large Object Heap
threshold at the sizes the analyzer really runs. A change that is
correct but does not move the number is not worth the risk, so the
threshold is asserted rather than described.
"""
from __future__ import print_function

import sys

# --- the C# constants, transliterated ------------------------------
BUCKETS_PER_PIXEL = 2.0
DEFAULT_POINT_BUDGET = 16384
MIN_POINT_BUDGET = 512
LOH_THRESHOLD_BYTES = 85000
BYTES_PER_DOUBLE = 8


def point_budget(actual_width):
    """SimpleLineChart.PointBudget."""
    w = actual_width if actual_width > 50 else 0.0
    if not w > 0.0:
        return DEFAULT_POINT_BUDGET
    budget = int(w * BUCKETS_PER_PIXEL)
    if budget < MIN_POINT_BUDGET:
        budget = MIN_POINT_BUDGET
    if budget > DEFAULT_POINT_BUDGET:
        budget = DEFAULT_POINT_BUDGET
    return budget


def decimate(samples, max_points):
    """SetLineData's envelope decimation. Returns (points, stride)."""
    import math
    n = len(samples)
    stride = max(1, int(math.ceil(float(n) / max(1, max_points))))
    drawn = (n + stride - 1) // stride
    if stride == 1:
        return list(samples), stride
    out = []
    for b in range(drawn):
        start = b * stride
        end = min(start + stride, n)
        lo = min(samples[start:end])
        hi = max(samples[start:end])
        out.append(lo)
        out.append(hi)
    return out, stride


def main():
    failures = []
    checks = 0

    # ---- 1. the budget's own arithmetic ---------------------------
    cases = [
        (0.0, DEFAULT_POINT_BUDGET, "unlaid-out chart falls back to the old constant"),
        (50.0, DEFAULT_POINT_BUDGET, "at the 50-DIP guard, still the fallback"),
        (51.0, MIN_POINT_BUDGET, "just past the guard, the floor holds"),
        (200.0, MIN_POINT_BUDGET, "a narrow pane is floored, not starved"),
        (256.0, MIN_POINT_BUDGET, "512 is exactly the floor here"),
        (800.0, 1600, "a 800-DIP chart"),
        (1600.0, 3200, "the common 1600-DIP chart"),
        (3840.0, 7680, "a 4K-wide chart"),
        (8192.0, DEFAULT_POINT_BUDGET, "the ceiling holds"),
        (100000.0, DEFAULT_POINT_BUDGET, "absurd width cannot exceed the old constant"),
    ]
    for (w, want, why) in cases:
        got = point_budget(w)
        checks += 1
        if got != want:
            failures.append("budget(%g) = %d, want %d  (%s)" % (w, got, want, why))

    # The ceiling must never be exceeded at ANY width. This is the one
    # that protects the promise "no chart can ask for more than it used
    # to", which is what makes the change safe to ship without a bench.
    w = 0.0
    while w <= 20000.0:
        checks += 1
        if point_budget(w) > DEFAULT_POINT_BUDGET:
            failures.append("budget(%g) exceeded the ceiling" % w)
        if point_budget(w) < MIN_POINT_BUDGET:
            failures.append("budget(%g) fell below the floor" % w)
        w += 7.5

    # ---- 2. NO FEATURE IS LOST ------------------------------------
    # A spectrum is a dB floor with narrow peaks. If decimation could
    # drop one, the whole change is wrong.
    for n in (1024, 4096, 16384, 32768, 32769):
        for width in (200.0, 800.0, 1600.0, 3840.0):
            budget = point_budget(width)
            import math
            stride = max(1, int(math.ceil(float(n) / budget)))
            spike_at = set()
            # worst placements: the ends, and either side of a bucket edge
            for pos in (0, 1, n - 2, n - 1, n // 2):
                spike_at.add(pos)
            for b in (1, 2, 7, 13):
                e = b * stride
                for d in (-1, 0, 1):
                    if 0 <= e + d < n:
                        spike_at.add(e + d)
            spike_at = sorted(x for x in spike_at if 0 <= x < n)

            floor_db = -120.0
            samples = [floor_db] * n
            for k, pos in enumerate(spike_at):
                samples[pos] = -10.0 - k   # each spike distinct

            out, st = decimate(samples, budget)
            checks += 1
            if len(out) > 2 * budget:
                failures.append("n=%d w=%g: payload %d exceeds 2*budget %d"
                                % (n, width, len(out), 2 * budget))
            drawn_max = max(out)
            true_max = max(samples)
            checks += 1
            if drawn_max != true_max:
                failures.append("n=%d w=%g: tallest peak %.1f drawn as %.1f"
                                % (n, width, true_max, drawn_max))
            # EVERY spike, not just the tallest: a bucket holds one max,
            # so two spikes in one bucket means the shorter is legitimately
            # covered by the taller. Check each spike is represented by a
            # drawn value at least as tall, in its own bucket.
            for pos in spike_at:
                b = pos // st if st > 1 else pos
                if st > 1:
                    bucket_hi = out[b * 2 + 1]
                    expect = max(samples[b * st:min((b + 1) * st, n)])
                else:
                    bucket_hi = out[pos]
                    expect = samples[pos]
                checks += 1
                if bucket_hi != expect:
                    failures.append("n=%d w=%g: spike at %d lost (bucket max %.1f != %.1f)"
                                    % (n, width, pos, bucket_hi, expect))
            # the floor must survive too -- a chart that draws only peaks
            # has lost the noise floor, which is a measurement
            checks += 1
            if min(out) != min(samples):
                failures.append("n=%d w=%g: noise floor lost" % (n, width))

    # ---- 3. the payload has to actually cross below the LOH line --
    print("mirror_r684_point_budget")
    print()
    print("  payload per line per frame, 32768-bin spectrum:")
    print("    width      budget   points     bytes   LOH?")
    n = 32768
    crossed = False
    for width in (0.0, 800.0, 1280.0, 1600.0, 1920.0, 2560.0, 3840.0):
        budget = point_budget(width)
        out, st = decimate([0.0] * n, budget)
        payload = len(out)
        # x[] and y[] are both allocated, so the per-line cost is two
        # arrays of this length
        by = payload * BYTES_PER_DOUBLE
        loh = by >= LOH_THRESHOLD_BYTES
        label = "unlaid" if width == 0 else "%.0f" % width
        print("    %-9s %6d  %7d  %8d   %s"
              % (label, budget, payload, by, "YES" if loh else "no"))
        if width == 1600.0:
            checks += 1
            if loh:
                failures.append("the common 1600-DIP case is still on the LOH (%d bytes)" % by)
            else:
                crossed = True
    checks += 1
    if not crossed:
        failures.append("the 1600-DIP case was never evaluated")

    # the old behaviour, for the comparison the claim rests on
    out_old, _ = decimate([0.0] * n, DEFAULT_POINT_BUDGET)
    old_bytes = len(out_old) * BYTES_PER_DOUBLE
    new_bytes = len(decimate([0.0] * n, point_budget(1600.0))[0]) * BYTES_PER_DOUBLE
    print()
    print("  before: %d points, %d bytes per array  (LOH)" % (len(out_old), old_bytes))
    print("  after : %d points, %d bytes per array  (gen0)"
          % (len(decimate([0.0] * n, point_budget(1600.0))[0]), new_bytes))
    print("  ratio : %.1fx fewer points at 1600 DIP" % (len(out_old) / float(
        len(decimate([0.0] * n, point_budget(1600.0))[0]))))
    print()

    if failures:
        print("  FAILED: %d of %d checks" % (len(failures), checks))
        for f in failures[:20]:
            print("    " + f)
        return 1
    print("  %d passed, 0 failed" % checks)
    return 0


if __name__ == "__main__":
    sys.exit(main())
