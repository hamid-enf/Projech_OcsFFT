#!/usr/bin/env python3
# =====================================================================
# R589 mirror — DeepRing loss accounting (Signals/ScopeAcquisition.cs)
# ---------------------------------------------------------------------
# HIS QUESTION (R587/R588): "does the ADC path keep every sample?"
# The R588 audit answered it for the logic analyzer. For the scope the
# answer is: NO, and worse, ONE OF THE TWO LOSS SITES IS SILENT.
#
#   * ScopeTapChannel caps at 1<<19 samples/channel and DOES count what
#     it loses (overflowDropped, GapSeq, WireGapMark) -- honest.
#   * ScopeAcquisition.DeepRing just WRAPS. AddRange overwrites the
#     oldest samples with NO DroppedSamples, NO TotalAppended, no flag.
#     It backs _deepBuffer, _persistRings, _xyRings, _trendRing and
#     ScopeTapHub's own ring, so a scope that silently forgot half its
#     deep history looked exactly like one that had not.
#
# LiveRecord (the LA's ring) has counted its evictions since R170. This
# round gives DeepRing the same honesty. BEHAVIOUR IS UNCHANGED -- the
# ring still wraps, still keeps the newest, still never shifts. The only
# difference is that it can now TELL you what it dropped.
#
# This mirror models the proposed semantics and EXECUTES them, so the
# C# battery's expected values are measured rather than guessed (the
# R588 discipline; see mirror_r588_live_ingest.py for why).
#
# Run:  python3 tools/mirrors/mirror_r589_deepring_loss.py
# Exit: 0 when every invariant holds.
# =====================================================================

import random
import sys


class DeepRing(object):
    """Faithful model of ScopeAcquisition.DeepRing + the R589 counters."""

    def __init__(self, capacity):
        if capacity < 1:
            raise ValueError("capacity")
        self._capacity = capacity
        self._buffer = [0.0] * capacity
        self._head = 0
        self._count = 0
        self._appended = 0      # R589
        self._dropped = 0       # R589

    # --- unchanged shape -------------------------------------------
    @property
    def count(self):
        return self._count

    @property
    def capacity(self):
        return self._capacity

    # --- R589 additions --------------------------------------------
    @property
    def total_appended(self):
        return self._appended

    @property
    def dropped_samples(self):
        return self._dropped

    @property
    def overflowed(self):
        return self._dropped > 0

    # ---------------------------------------------------------------
    def add_range(self, chunk):
        if not chunk:
            return
        n = len(chunk)
        self._appended += n
        if n >= self._capacity:
            # keep only the chunk's own tail: everything held is evicted,
            # and the chunk's head never lands at all.
            self._dropped += self._count + (n - self._capacity)
            self._buffer[0:self._capacity] = chunk[n - self._capacity:]
            self._head = 0
            self._count = self._capacity
            return
        overflow = self._count + n - self._capacity
        if overflow > 0:
            self._dropped += overflow
        first = min(n, self._capacity - self._head)
        self._buffer[self._head:self._head + first] = chunk[:first]
        if first < n:
            self._buffer[0:n - first] = chunk[first:]
        self._head = (self._head + n) % self._capacity
        if self._count > self._capacity - n:
            self._count = self._capacity
        else:
            self._count += n

    def add(self, value):
        self._appended += 1
        if self._count == self._capacity:
            self._dropped += 1          # the oldest is overwritten
        self._buffer[self._head] = value
        self._head = (self._head + 1) % self._capacity
        if self._count < self._capacity:
            self._count += 1

    def remove_head(self, count):
        """An INTENTIONAL drain by the consumer -- never counted as loss."""
        if count < 0:
            raise ValueError("count")
        if count >= self._count:
            self._count = 0
            return
        self._count -= count

    def to_array(self):
        out = []
        start = (self._head - self._count + self._capacity) % self._capacity
        for i in range(self._count):
            out.append(self._buffer[(start + i) % self._capacity])
        return out

    def clear(self):
        self._head = 0
        self._count = 0
        self._appended = 0
        self._dropped = 0


# ---------------------------------------------------------------------
FAILED = []


def check(cond, name, detail=""):
    if cond:
        print("[ok]   %s%s" % (name, (" — " + detail) if detail else ""))
    else:
        FAILED.append(name)
        print("[FAIL] %s%s" % (name, (" — " + detail) if detail else ""))


def witness(label, value):
    print("   >> %-46s = %s" % (label, value))


def scenario_no_loss():
    print("\n--- 1. inside the capacity nothing is lost ----------------")
    r = DeepRing(8)
    r.add_range([1.0, 2.0, 3.0])
    witness("Count", r.count)
    witness("TotalAppended", r.total_appended)
    witness("DroppedSamples", r.dropped_samples)
    check(r.count == 3 and r.total_appended == 3 and r.dropped_samples == 0,
          "a partial fill drops nothing")
    check(not r.overflowed, "Overflowed stays false")
    check(r.to_array() == [1.0, 2.0, 3.0], "contents are the samples themselves")


def scenario_exact_fill():
    print("\n--- 2. exactly full is still not a loss -------------------")
    r = DeepRing(4)
    r.add_range([1.0, 2.0, 3.0, 4.0])
    witness("Count", r.count)
    witness("DroppedSamples", r.dropped_samples)
    check(r.count == 4 and r.dropped_samples == 0, "filling to the brim drops nothing")
    check(r.to_array() == [1.0, 2.0, 3.0, 4.0], "every sample is retained")


def scenario_wrap():
    print("\n--- 3. the wrap is counted --------------------------------")
    r = DeepRing(4)
    r.add_range([1.0, 2.0, 3.0, 4.0])
    r.add_range([5.0, 6.0])
    witness("Count", r.count)
    witness("TotalAppended", r.total_appended)
    witness("DroppedSamples", r.dropped_samples)
    witness("contents", r.to_array())
    check(r.dropped_samples == 2, "two oldest samples were evicted and counted")
    check(r.total_appended == 6, "TotalAppended is the honest lifetime input")
    check(r.count == 4, "the ring stays at capacity")
    check(r.to_array() == [3.0, 4.0, 5.0, 6.0], "the NEWEST survive (behaviour unchanged)")
    check(r.overflowed, "Overflowed is raised")
    check(r.total_appended - r.dropped_samples == r.count,
          "appended - dropped == held, with no RemoveHead in play")


def scenario_oversized_chunk():
    print("\n--- 4. a chunk larger than the ring -----------------------")
    r = DeepRing(4)
    r.add_range([1.0, 2.0])                     # 2 held
    r.add_range([10.0, 20.0, 30.0, 40.0, 50.0, 60.0])   # 6 > capacity 4
    witness("Count", r.count)
    witness("TotalAppended", r.total_appended)
    witness("DroppedSamples", r.dropped_samples)
    witness("contents", r.to_array())
    # the 2 held are evicted, and 6-4 = 2 of the chunk never land
    check(r.dropped_samples == 4, "both the held samples and the chunk's own head are counted")
    check(r.total_appended == 8, "TotalAppended counts what was OFFERED")
    check(r.to_array() == [30.0, 40.0, 50.0, 60.0], "only the chunk's tail survives")


def scenario_single_add():
    print("\n--- 5. the one-sample Add (the Vpp trend ring) ------------")
    r = DeepRing(3)
    for v in (1.0, 2.0, 3.0):
        r.add(v)
    witness("DroppedSamples after filling", r.dropped_samples)
    check(r.dropped_samples == 0, "filling by Add drops nothing")
    r.add(4.0)
    witness("DroppedSamples after one overwrite", r.dropped_samples)
    witness("contents", r.to_array())
    check(r.dropped_samples == 1, "an Add onto a full ring evicts exactly one")
    check(r.to_array() == [2.0, 3.0, 4.0], "the newest three survive")


def scenario_remove_head_is_not_loss():
    print("\n--- 6. RemoveHead is a drain, NOT a loss ------------------")
    r = DeepRing(8)
    r.add_range([1.0, 2.0, 3.0, 4.0, 5.0])
    r.remove_head(3)
    witness("Count", r.count)
    witness("DroppedSamples", r.dropped_samples)
    witness("contents", r.to_array())
    check(r.dropped_samples == 0,
          "a consumer that intentionally drains is not losing data")
    check(r.count == 2 and r.to_array() == [4.0, 5.0], "the drain removes the oldest")

    # ... and the freed slots take new data without a phantom drop
    r.add_range([6.0, 7.0, 8.0])
    witness("DroppedSamples after refill", r.dropped_samples)
    check(r.dropped_samples == 0, "the freed slots are reused with no phantom loss")


def scenario_clear():
    print("\n--- 7. Clear resets the accounting ------------------------")
    r = DeepRing(2)
    r.add_range([1.0, 2.0, 3.0])
    witness("DroppedSamples before Clear", r.dropped_samples)
    r.clear()
    witness("Count after Clear", r.count)
    witness("TotalAppended after Clear", r.total_appended)
    witness("DroppedSamples after Clear", r.dropped_samples)
    check(r.count == 0 and r.total_appended == 0 and r.dropped_samples == 0,
          "Clear is a fresh start for the counters too")
    check(not r.overflowed, "Overflowed clears with it")


def scenario_the_real_numbers():
    print("\n--- 8. what his scope actually loses ----------------------")
    # ScopeTapChannel.RingCapacity = 1 << 19 samples per channel.
    cap = 1 << 19
    witness("ScopeTapChannel.RingCapacity (samples)", cap)
    for rate, label in ((3.58e6, "single ADC"),
                        (7.06e6, "dual interleaved"),
                        (10.43e6, "tri-phased")):
        seconds = cap / rate
        witness("  seconds of history at %-18s" % label, "%.4f s" % seconds)
    held = cap / 3.58e6
    check(held < 0.2,
          "at the single-ADC ceiling the tap holds under 0.2 s of history",
          "%.4f s" % held)

    # DeepBufferCap is the deep window the measurements read.
    r = DeepRing(1 << 20)
    chunk = [0.0] * 65536
    for _ in range(20):                      # 1.31 M samples through a 1.05 M ring
        r.add_range(chunk)
    witness("after 20 x 64 Ki into a 1 Mi ring: TotalAppended", r.total_appended)
    witness("                                   DroppedSamples", r.dropped_samples)
    witness("                                   Count", r.count)
    check(r.dropped_samples == r.total_appended - r.count,
          "every sample is accounted for: appended = held + dropped")
    check(r.dropped_samples > 0,
          "a deep buffer under sustained streaming DOES lose samples -- "
          "and until R589 it said nothing")


def scenario_fuzz():
    print("\n--- 9. accounting fuzz ------------------------------------")
    rng = random.Random(589)
    r = DeepRing(97)
    drained = 0
    for _ in range(3000):
        roll = rng.random()
        if roll < 0.75:
            n = rng.randint(1, 40)
            r.add_range([float(i) for i in range(n)])
        elif roll < 0.9:
            r.add(rng.random())
        else:
            k = rng.randint(0, 20)
            before = r.count
            r.remove_head(k)
            drained += before - r.count
    witness("TotalAppended", r.total_appended)
    witness("DroppedSamples", r.dropped_samples)
    witness("drained by RemoveHead", drained)
    witness("Count", r.count)
    check(r.total_appended - r.dropped_samples - drained == r.count,
          "the books balance: appended - dropped - drained == held",
          "%d - %d - %d = %d" % (r.total_appended, r.dropped_samples,
                                 drained, r.count))
    check(r.count <= r.capacity, "the ring never exceeds its capacity")


def main():
    print("=" * 66)
    print("R589 mirror — DeepRing loss accounting")
    print("=" * 66)
    scenario_no_loss()
    scenario_exact_fill()
    scenario_wrap()
    scenario_oversized_chunk()
    scenario_single_add()
    scenario_remove_head_is_not_loss()
    scenario_clear()
    scenario_the_real_numbers()
    scenario_fuzz()

    print("\n" + "=" * 66)
    if FAILED:
        print("FAILED (%d): %s" % (len(FAILED), "; ".join(FAILED)))
        return 1
    print("mirror_r589_deepring_loss: all invariants hold")
    print("=" * 66)
    return 0


if __name__ == "__main__":
    sys.exit(main())
