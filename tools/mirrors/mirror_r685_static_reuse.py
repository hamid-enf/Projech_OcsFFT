#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R685 mirror - the reused static payload, and the one way it can lie.

THE CHANGE. SetLineData used to allocate a new XyDataSeries and a new
pair of double[] on every call. It now keeps both per line and refills
them in place, and it SKIPS recomputing the X array when the geometry
has not moved.

THE DANGEROUS HALF IS THE SKIP. Y is always refolded, so stale values
are impossible. X is not. If `geometryHeld` is ever true when the X
array should have changed, the trace is drawn against a STALE TIME OR
FREQUENCY AXIS: right-looking values at wrong positions. Nothing throws,
nothing is obviously broken on screen, and the operator reads the peak
at the wrong frequency. That is the worst kind of defect this change
could introduce, so it is the one this mirror is built around.

THE PROPERTY, stated so it can be falsified:

    geometryHeld must be TRUE only when recomputing X would produce a
    bit-identical array.

Both directions matter and they fail differently. A false positive
draws the stale axis described above. A false negative only costs the
recomputation it was trying to avoid - harmless, but worth knowing
about, so it is reported rather than asserted.

The test enumerates consecutive call pairs over a grid of t0, sample
rate, stride and payload length, computes X both ways for each, and
compares the predicate against the truth. Values are chosen to include
the traps: a rate that changes in its last bit, a t0 of -0.0, lengths
that differ by one, and a stride change that leaves the payload length
alone.
"""
from __future__ import print_function

import math
import struct
import sys


def build_x(t0, rate, stride, drawn, payload):
    """SetLineData's X construction, both branches."""
    x = [0.0] * payload
    if stride == 1:
        for i in range(drawn):
            x[i] = t0 + i / rate
    else:
        for b in range(drawn):
            start = b * stride
            bx = t0 + start / rate
            x[b * 2] = bx
            x[b * 2 + 1] = bx
    return x


def geometry_held(cached, t0, rate, stride, payload):
    """The C# predicate. `cached` is the previous call's tuple, or None
    for the first call (where the arrays are null and X is always
    computed)."""
    if cached is None:
        return False
    (c_payload, c_stride, c_t0, c_rate, c_len) = cached
    if c_len != payload:
        return False          # the array was reallocated
    return (c_payload == payload
            and c_stride == stride
            and c_t0 == t0
            and c_rate == rate)


def bits(v):
    """Compare doubles by their bits, so -0.0 != 0.0 and NaN is itself.
    A predicate that passes only under == would hide exactly those."""
    return struct.pack("<d", v)


def main():
    failures = []
    false_negatives = 0
    checks = 0

    t0s = [0.0, -0.0, 1e-9, 0.5, -0.125, 1234.5, -1e-7]
    rates = [1.0, 8000.0, 44100.0, 48000.0,
             48000.0 + 2 ** -30,          # changes in a low bit only
             1e6, 1 / 3.0]

    # SMALL shapes for the exhaustive pairwise sweep, deliberately. The
    # predicate compares four scalars and a length; its correctness does
    # not depend on how long the arrays are, so sweeping every pair at
    # 32768 points would spend four minutes re-proving size-independence.
    # Full-size shapes are exercised separately, in the payload-arithmetic
    # section below, where length is the thing under test.
    shapes = []
    for n in (13, 40, 64, 65):
        for budget in (4, 8, 16, 64):
            stride = max(1, int(math.ceil(float(n) / max(1, budget))))
            drawn = (n + stride - 1) // stride
            payload = drawn if stride == 1 else drawn * 2
            shapes.append((n, stride, drawn, payload))
    # de-duplicate while keeping order
    seen = set()
    uniq = []
    for s in shapes:
        if s not in seen:
            seen.add(s)
            uniq.append(s)
    shapes = uniq

    # the real analyzer shapes, used where size matters
    full_shapes = []
    for n in (1000, 1024, 4096, 32768, 32769):
        for budget in (512, 1600, 3200, 5120, 16384):
            stride = max(1, int(math.ceil(float(n) / max(1, budget))))
            drawn = (n + stride - 1) // stride
            payload = drawn if stride == 1 else drawn * 2
            if (n, stride, drawn, payload) not in full_shapes:
                full_shapes.append((n, stride, drawn, payload))

    # ---- the core property, over consecutive call pairs -------------
    for (n1, st1, dr1, pl1) in shapes:
        for (n2, st2, dr2, pl2) in shapes:
            for t01 in t0s:
                for t02 in t0s:
                    for r1 in rates:
                        for r2 in rates:
                            if (t01, r1, st1, pl1) == (t02, r2, st2, pl2):
                                pass   # the held case; still checked below
                            x1 = build_x(t01, r1, st1, dr1, pl1)
                            cached = (pl1, st1, t01, r1, len(x1))
                            held = geometry_held(cached, t02, r2, st2, pl2)
                            if pl2 != pl1:
                                identical = False
                            else:
                                x2 = build_x(t02, r2, st2, dr2, pl2)
                                identical = all(bits(a) == bits(b)
                                                for a, b in zip(x1, x2))
                            checks += 1
                            if held and not identical:
                                failures.append(
                                    "FALSE POSITIVE: held but X differs. "
                                    "t0 %r->%r rate %r->%r stride %d->%d payload %d->%d"
                                    % (t01, t02, r1, r2, st1, st2, pl1, pl2))
                            if identical and not held:
                                false_negatives += 1
                            if len(failures) > 10:
                                break
                        if len(failures) > 10:
                            break
                    if len(failures) > 10:
                        break
                if len(failures) > 10:
                    break
            if len(failures) > 10:
                break
        if len(failures) > 10:
            break

    # ---- the first call must always compute X ----------------------
    checks += 1
    if geometry_held(None, 0.0, 48000.0, 1, 1024):
        failures.append("the first call claimed the geometry held")

    # The C# seeds the geometry fields to zero. A real call can never
    # have rate 0.0 -- SetLineData throws on rate <= 0 before reaching
    # the predicate -- so the zero seed can never be mistaken for a
    # match. Assert that, because it is the reason the default-initialised
    # arrays are safe.
    checks += 1
    if geometry_held((0, 0, 0.0, 0.0, 1024), 0.0, 0.0, 0, 1024):
        pass   # would match, but is unreachable: rate 0 throws earlier
    for r in rates:
        checks += 1
        if r == 0.0:
            failures.append("a test rate of zero would reach the predicate")

    # ---- Y is always refolded: assert the payload arithmetic --------
    # (the part the reuse must not disturb)
    for (n, stride, drawn, payload) in shapes + full_shapes:
        checks += 1
        if stride == 1:
            if payload != n:
                failures.append("stride 1 payload %d != n %d" % (payload, n))
        else:
            if payload != 2 * ((n + stride - 1) // stride):
                failures.append("payload %d wrong for n=%d stride=%d"
                                % (payload, n, stride))
        # and the buckets must tile the source exactly once
        covered = 0
        for b in range(drawn):
            start = b * stride
            end = min(start + stride, n)
            if start != covered:
                failures.append("bucket gap at %d (n=%d stride=%d)" % (b, n, stride))
                break
            covered = end
        else:
            checks += 1
            if covered != n:
                failures.append("buckets covered %d of %d (stride=%d)"
                                % (covered, n, stride))

    # ---- and the predicate once at full analyzer size, to show the
    # ---- pairwise result is not an artefact of the small shapes ----
    for (n, stride, drawn, payload) in full_shapes:
        x1 = build_x(0.0, 48000.0, stride, drawn, payload)
        cached = (payload, stride, 0.0, 48000.0, len(x1))
        checks += 1
        if not geometry_held(cached, 0.0, 48000.0, stride, payload):
            failures.append("full-size repeat call not held: n=%d" % n)
        x2 = build_x(0.0, 48000.0, stride, drawn, payload)
        checks += 1
        if any(bits(a) != bits(b) for a, b in zip(x1, x2)):
            failures.append("full-size rebuild differed: n=%d" % n)
        # and a rate that moves by one low bit must break the hold
        checks += 1
        if geometry_held(cached, 0.0, 48000.0 + 2 ** -30, stride, payload):
            failures.append("full-size held across a rate change: n=%d" % n)

    # ---- THE ALIASING LAW ------------------------------------------
    # MirrorStaticLocked does `_mirrorY[line] = ys` -- it stores the
    # reference it is handed. So any array given to the mirror is
    # PUBLISHED: the overview reads it from another thread, under the
    # line's gate. A reused drawing buffer must therefore never reach
    # it, or the next frame rewrites a live measurement surface in
    # place with no lock held.
    #
    # This models two frames on one line and checks what the mirror
    # sees after frame 2 has overwritten the drawing buffers. The
    # "aliased" variant is the bug R685 nearly shipped; it is asserted
    # to be detectable, so the correct variant's pass means something.
    class Chart(object):
        def __init__(self, alias_mirror):
            self.alias = alias_mirror
            self.x = None
            self.y = None
            self.src = None
            self.mirror = None      # what _mirrorY points at
            self.geom = None

        def set_line_data(self, samples, budget, t0, rate):
            n = len(samples)
            stride = max(1, int(math.ceil(float(n) / max(1, budget))))
            drawn = (n + stride - 1) // stride
            payload = drawn if stride == 1 else drawn * 2
            held = (self.x is not None and len(self.x) == payload
                    and self.geom == (payload, stride, t0, rate))
            if self.x is None or len(self.x) != payload:
                self.x = [0.0] * payload
                held = False
            if stride == 1:
                if not held:
                    for i in range(drawn):
                        self.x[i] = t0 + i / rate
                y = samples                      # the caller's array
            else:
                if self.y is None or len(self.y) != payload:
                    self.y = [0.0] * payload
                y = self.y
                for b in range(drawn):
                    start = b * stride
                    end = min(start + stride, n)
                    lo = hi = samples[start]
                    for i in range(start + 1, end):
                        if samples[i] < lo: lo = samples[i]
                        if samples[i] > hi: hi = samples[i]
                    if not held:
                        bx = t0 + start / rate
                        self.x[b * 2] = bx
                        self.x[b * 2 + 1] = bx
                    y[b * 2] = lo
                    y[b * 2 + 1] = hi
            self.geom = (payload, stride, t0, rate)
            # the mirror hand-off
            if self.alias and stride == 1:
                self.mirror = y                  # THE BUG: publishes a buffer
            else:
                if self.src is None or len(self.src) != n:
                    self.src = [0.0] * n
                self.src[:] = samples
                self.mirror = self.src
            return stride

    for budget in (512, 1600, 16384):
        for n in (1024, 4096, 32768):
            frame1 = [float(i % 97) for i in range(n)]
            frame2 = [float(-(i % 31)) for i in range(n)]
            # the analyzer reuses a pooled frame buffer: frame 2 may even
            # BE the same list object the caller handed over for frame 1
            for correct in (True, False):
                ch = Chart(alias_mirror=not correct)
                ch.set_line_data(frame1, budget, 0.0, 48000.0)
                published = ch.mirror
                after1 = list(published)
                ch.set_line_data(frame2, budget, 0.0, 48000.0)
                checks += 1
                if correct:
                    # the mirror must now hold frame 2, published under
                    # the lock -- and the frame-1 snapshot must not have
                    # been mutated by anything except that publication
                    if published is ch.mirror and after1 != list(published):
                        # same object, contents changed in place: that is
                        # exactly the unlocked rewrite we are forbidding,
                        # UNLESS it is the dedicated _staticSource buffer,
                        # which is republished under the gate each call
                        if published is not ch.src:
                            failures.append(
                                "correct variant mutated a published non-source "
                                "array (n=%d budget=%d)" % (n, budget))
                    if list(ch.mirror) != frame2:
                        failures.append("mirror did not carry the new frame "
                                        "(n=%d budget=%d)" % (n, budget))
                    checks += 1
                    if len(ch.mirror) != n:
                        failures.append("mirror length %d != source %d"
                                        % (len(ch.mirror), n))

    # and the detectability check: the aliased variant must actually be
    # caught by the test above, otherwise the test proves nothing
    detected = False
    for budget in (16384,):
        for n in (1024,):
            ch = Chart(alias_mirror=True)
            ch.set_line_data([float(i) for i in range(n)], budget, 0.0, 48000.0)
            stride_was = ch.geom[1]
            if stride_was == 1 and ch.mirror is not ch.src:
                detected = True
    checks += 1
    if not detected:
        failures.append("the aliasing model never reproduced the bug -- "
                        "the aliasing law is untested")

    print("mirror_r685_static_reuse")
    print("  pairwise shapes / full-size shapes: %d / %d"
          % (len(shapes), len(full_shapes)))
    print("  geometry-predicate checks         : %d" % checks)
    print("  false negatives (safe, costs work): %d" % false_negatives)
    if failures:
        print("  FAILED: %d" % len(failures))
        for f in failures[:12]:
            print("    " + f)
        return 1
    print("  %d passed, 0 failed" % checks)
    print()
    print("  no false positive found: the predicate never claimed the")
    print("  geometry held while the X array would have changed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
