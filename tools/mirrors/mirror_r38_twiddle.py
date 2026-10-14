# -*- coding: utf-8 -*-
# mirror_r38_twiddle.py — the S13-01 twiddle-cache law (V2 audit)
# =============================================================================
# The audit's finding: RealForward's fixup loop evaluated Math.Cos(2*pi*k/n)
# and -Math.Sin(2*pi*k/n) for EVERY k on EVERY transform — ~N trig calls per
# frame on the STFT's throughput path (~1953 frames/s at hop 512, 1 MS/s).
#
# THE LAW (R38): one table build per N — the IDENTICAL expressions, so the
# engine's outputs are bit-identical by construction — served from a 4-slot
# ring under a lock. Transform's recursive twiddle is deliberately untouched
# (documented-harmless drift, frozen numerics).
#
# This mirror models the trig-call economics and the ring under the live
# pattern (the STFT at one N and the analyzer at another, alternating) and
# the eviction round-trip. No numpy.
# =============================================================================
import math
import sys

SLOTS = 4


class TwiddleRing:
    """The engine's 4-slot ring: FIFO victims, immutable published arrays."""

    def __init__(self):
        self.n = [0] * SLOTS
        self.cos = [None] * SLOTS
        self.sin = [None] * SLOTS
        self.victim = 0
        self.builds = 0
        self.trig_calls = 0

    def table(self, n):
        slot = -1
        for i in range(SLOTS):
            if self.n[i] == n and self.cos[i] is not None:
                slot = i
                break
        if slot < 0:
            slot = self.victim
            self.victim = (self.victim + 1) % SLOTS
            half = n // 2
            c = [0.0] * (half + 1)
            s = [0.0] * (half + 1)
            for k in range(half + 1):
                c[k] = math.cos(2.0 * math.pi * k / n)
                s[k] = -math.sin(2.0 * math.pi * k / n)
                self.trig_calls += 2          # the build pays the trig ONCE per N
            self.builds += 1
            self.n[slot] = n
            self.cos[slot] = c
            self.sin[slot] = s
        return self.cos[slot], self.sin[slot]


def old_trig_calls(n, frames):
    """The uncached engine: 2 trig calls per bin per frame (k = 0..n/2)."""
    return frames * 2 * (n // 2 + 1)


def main():
    ok = True

    # (1) the steady state: one STFT stream at N=4096, 1953 frames
    ring = TwiddleRing()
    frames = 1953
    for _ in range(frames):
        ring.table(4096)
    saved = old_trig_calls(4096, frames) - ring.trig_calls
    if ring.builds != 1 or ring.trig_calls != 2 * (4096 // 2 + 1):
        ok = False
        print("!! the steady state must build ONCE (builds=%d)" % ring.builds)
    print("steady state N=4096 x%d frames: old=%d trig, new=%d trig (saved %d, %.1f%%)"
          % (frames, old_trig_calls(4096, frames), ring.trig_calls, saved,
             100.0 * saved / old_trig_calls(4096, frames)))

    # (2) the live pattern: the STFT (4096) and the analyzer (131072)
    # alternate for an hour at 10 analyses/s — neither ever rebuilds
    ring2 = TwiddleRing()
    for t in range(3600):
        for _ in range(19):                   # ~19 STFT frames per analysis tick
            ring2.table(4096)
        ring2.table(131072)
    if ring2.builds != 2:
        ok = False
        print("!! the alternating pair must build exactly twice (builds=%d)" % ring2.builds)
    print("the live pair (4096 + 131072, 1 h): builds=%d, trig=%d vs old=%d"
          % (ring2.builds, ring2.trig_calls,
             old_trig_calls(4096, 3600 * 19) + old_trig_calls(131072, 3600)))

    # (3) the eviction round-trip: five distinct Ns overflow the ring; the
    # rebuilt table's VALUES are identical (Math.Cos is deterministic — the
    # bit-identity is by construction, not by luck)
    ring3 = TwiddleRing()
    first = ring3.table(4096)
    for n in (8192, 16384, 32768, 65536):     # fills the ring; 4096 still held
        ring3.table(n)
    held = ring3.table(4096)
    if held[0] is first[0]:
        pass                                   # still cached: identity trivially
    ring3.table(131072)                         # evicts 4096 (the FIFO victim)
    rebuilt = ring3.table(4096)
    if rebuilt[0] is first[0]:
        ok = False
        print("!! the fifth N must have evicted the first slot")
    for k in range(4096 // 2 + 1):
        if rebuilt[0][k] != first[0][k] or rebuilt[1][k] != first[1][k]:
            ok = False
            print("!! the rebuilt table differs at k=%d — the build is not the identical expression" % k)
            break
    print("eviction round-trip: the rebuilt table is VALUE-identical (bit-identity by construction)")

    # (4) the sign law: the table stores the NEGATED sin so the pinned
    # butterfly lines keep their meaning (s = -sin(2*pi*k/n))
    t = TwiddleRing().table(1024)
    if t[1][1] != -math.sin(2.0 * math.pi * 1 / 1024):
        ok = False
        print("!! the sin table lost its negation")
    print("sign law: sinTable[k] == -sin(2*pi*k/n)")

    print("RESULT: %s" % ("PASS" if ok else "FAIL"))
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
