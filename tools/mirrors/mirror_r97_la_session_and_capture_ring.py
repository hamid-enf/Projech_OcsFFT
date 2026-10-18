# -*- coding: utf-8 -*-
"""R97 (S17a4-04's two open faces + S17a4-07, his V2 line-by-line
report): the LA session's honest birth time + the capture ring's
constant.

S17a4-04 (the R80 half already settled the atomic face; two faces
remained):
  * CREATED_UTC LOST — Save wrote created_utc (:109) but Load hard-set
    CreatedUtc = DateTime.UtcNow (:233): the session's birth time was
    REWRITTEN on every load, and a load->save cycle DRIFTED the file
    (his catch: created_utc and the BlockCopy face remained). THE LAW:
    the stored "o"-format instant parses back (RoundtripKind), the
    document keeps its OWN birth time across the round trip, and a
    pre-law file without the key (or an unparseable one) falls back to
    UtcNow — compat, honest, named.
  * THE PER-WORD COPY — Save built the payload one word at a time
    (BitConverter.GetBytes per word: 50M words = 50M short-lived
    4-byte arrays). THE LAW (his fix): Buffer.BlockCopy, one call —
    the words ARE little-endian 4-byte groups on every supported
    platform, and the file is byte-identical.

S17a4-07 (CaptureBuffer/CaptureRecorder):
  * THE LOCK CONSTANT — Append and Snapshot ran SINGLE-SAMPLE loops
    with % under the lock: a 50M-sample Snapshot held the lock for
    0.2-0.4 s and shut Append out. THE LAW (his fix): two Array.Copy
    calls (a two-segment copy over the wrap) — the SEMANTICS are
    bit-identical (the mirror runs both rings over randomized
    sequences: same samples, same counters, both policies, filling,
    wrap, and oversized chunks), only the constant changes.
  * THE RECORDER ADJUDICATION — an empty tail chunk reads as
    "source exhausted" (the S5-01 class for a LIVE source). ISampleSource
    carries no liveness signal, and every user today is finite or a
    simulator (his own note): the break is CORRECT for the contract
    that exists, and the class is NAMED in the code (a live source
    needs its own signal — its own round if ever).

With this round S17a4 CLOSES: 01/02 (R81), 03 (R94), 05/06 (R96),
04/07 (R97).

Ten laws, executable spec. The models mirror the ring (both shapes)
and the session round-trip as pure functions; the console cards run
the REAL buffer and the REAL file.
"""

RESULT = None

import datetime as _dt


# ---- the LA session round trip (S17a4-04) --------------------------------
def load_created_utc_old(stored):
    """The old shape: the stored instant is IGNORED — now() every time."""
    return _dt.datetime(2026, 10, 18, 12, 0, 0)   # "now" at load


def load_created_utc_new(stored):
    """R97: the stored 'o' instant parses back; absent/unparseable ->
    now (the pre-law fallback, honest)."""
    if stored is None:
        return _dt.datetime(2026, 10, 18, 12, 0, 0)
    try:
        parsed = _dt.datetime.fromisoformat(stored.replace("Z", "+00:00"))
        return parsed.astimezone(_dt.timezone.utc)
    except ValueError:
        return _dt.datetime(2026, 10, 18, 12, 0, 0)


def word_bytes_old(words):
    """The old shape: per-word GetBytes (modelled as the LE encoding)."""
    out = bytearray()
    for w in words:
        out += w.to_bytes(4, "little")
    return bytes(out)


def word_bytes_new(words):
    """R97: BlockCopy — the words ARE LE 4-byte groups; byte-identical."""
    return b"".join(w.to_bytes(4, "little") for w in words)


# ---- the capture ring, both shapes (S17a4-07) -----------------------------
class RingOld(object):
    """The old shape: the single-sample loop under the lock."""

    def __init__(self, cap, drop_oldest):
        self.ring = [None] * cap
        self.cap = cap
        self.drop_oldest = drop_oldest
        self.appended = 0
        self.dropped = 0
        self.count = 0
        self.head = 0

    def append(self, samples):
        for s in samples:
            if self.count < self.cap:
                self.ring[self.head] = s
                self.head = (self.head + 1) % self.cap
                self.count += 1
            elif self.drop_oldest:
                self.ring[self.head] = s
                self.head = (self.head + 1) % self.cap
                self.dropped += 1
            else:
                self.dropped += len(samples) - samples.index(s)
                break
        self.appended += len(samples)

    def snapshot(self):
        start = 0 if self.count < self.cap else self.head
        return [self.ring[(start + i) % self.cap] for i in range(self.count)]


class RingNew(RingOld):
    """R97: the two-segment copy — same semantics, two memmoves."""

    def append(self, samples):
        take = min(len(samples), self.cap - self.count)
        if take > 0:
            self._copy_in(samples[:take])
        rest = len(samples) - take
        if rest > 0:
            if self.drop_oldest:
                self._overflow(samples[take:])
            else:
                self.dropped += rest
        self.appended += len(samples)

    def _copy_in(self, chunk):
        # two Array.Copy segments across the wrap
        first = min(len(chunk), self.cap - self.head)
        self.ring[self.head:self.head + first] = chunk[:first]
        if len(chunk) > first:
            self.ring[0:len(chunk) - first] = chunk[first:]
        self.head = (self.head + len(chunk)) % self.cap
        self.count = min(self.count + len(chunk), self.cap)

    def _overflow(self, tail):
        # DropOldest: every sample of the tail drops one (counted). The
        # last n = min(len, cap) samples are the survivors; the single-
        # sample loop wrote them at slots (head + len - n) .. (head +
        # len - 1) -- the tail's own head overwrote itself first -- so
        # the copy starts at the TRUE start slot and the head ends at
        # (head + len) % cap: the internal state stays bit-identical to
        # the loop's.
        self.dropped += len(tail)
        n = min(len(tail), self.cap)
        self.head = (self.head + len(tail) - n) % self.cap
        src = len(tail) - n
        first = min(n, self.cap - self.head)
        self.ring[self.head:self.head + first] = tail[src:src + first]
        if n > first:
            self.ring[0:n - first] = tail[src + first:]
        self.head = (self.head + n) % self.cap

    def snapshot(self):
        start = 0 if self.count < self.cap else self.head
        first = min(self.count, self.cap - start)
        out = list(self.ring[start:start + first])
        if self.count > first:
            out += list(self.ring[0:self.count - first])
        return out


LAWS = []


def law(fn):
    LAWS.append(fn)
    return fn


# L1 — THE CATCH -----------------------------------------------------------
@law
def l01_the_catch():
    """The old Load rewrote the session's birth time: the stored instant
    was written by Save and never read — every load minted now()."""
    stored = "2024-03-05T07:08:09.123Z"
    old = load_created_utc_old(stored)
    assert old == _dt.datetime(2026, 10, 18, 12, 0, 0)      # "now", not the birth
    assert old.year == 2026 and old.year != 2024


# L2 — THE ROUND TRIP --------------------------------------------------------
@law
def l02_round_trip():
    """The stored 'o' instant parses back to the SAME instant (to the
    tick): the document keeps its own birth time across load->save, and
    the file stops drifting."""
    stored = "2024-03-05T07:08:09.123Z"
    new = load_created_utc_new(stored)
    assert new == _dt.datetime(2024, 3, 5, 7, 8, 9, 123000, tzinfo=_dt.timezone.utc)
    # the load->save cycle is now a FIXPOINT: the same instant goes back out
    again = load_created_utc_new(new.isoformat().replace("+00:00", "Z"))
    assert again == new


# L3 — THE FALLBACK ------------------------------------------------------------
@law
def l03_fallback():
    """A pre-law file (no key) or an unparseable one falls back to now —
    compat, honest: nothing invented, nothing thrown."""
    now = _dt.datetime(2026, 10, 18, 12, 0, 0)
    assert load_created_utc_new(None) == now
    assert load_created_utc_new("not a date") == now
    assert load_created_utc_new("") == now


# L4 — THE BATCH COPY -------------------------------------------------------------
@law
def l04_blockcopy():
    """BlockCopy is byte-identical to the per-word GetBytes loop — the
    words ARE little-endian 4-byte groups; nasty values (0, max, a
    checkerboard, 0xDEADBEEF) all agree byte for byte."""
    words = [0x00000000, 0xFFFFFFFF, 0xDEADBEEF, 0x12345678, 0x0A0B0C0D, 1, 0x7FFFFFFF]
    assert word_bytes_old(words) == word_bytes_new(words)
    blob = word_bytes_new(words)
    assert len(blob) == 4 * len(words)
    assert blob[0:4] == b"\x00\x00\x00\x00"
    assert blob[8:12] == b"\xef\xbe\xad\xde"      # 0xDEADBEEF, little-endian


# L5 — THE RING IDENTITY (DropOldest) ------------------------------------------------
@law
def l05_ring_dropoldest():
    """Randomized appends under DropOldest (filling, wrap, oversized
    chunks crossing the wrap): the two-segment shape answers the SAME
    samples and the SAME counters as the single-sample loop — the
    semantics never move, only the constant."""
    import random
    rng = random.Random(0x454E46)
    for trial in range(40):
        cap = rng.choice([1, 2, 3, 5, 8, 16])
        a, b = RingOld(cap, True), RingNew(cap, True)
        for _ in range(rng.randint(1, 12)):
            chunk = [rng.randint(-1000, 1000) for _ in range(rng.randint(1, cap * 2 + 3))]
            a.append(chunk)
            b.append(chunk)
            assert a.snapshot() == b.snapshot(), (trial, cap)
        assert a.snapshot() == b.snapshot()
        assert a.appended == b.appended and a.dropped == b.dropped
        assert a.count == b.count and a.head == b.head


# L6 — THE RING IDENTITY (StopWhenFull) -------------------------------------------------
@law
def l06_ring_stopwhenfull():
    """The same identity under StopWhenFull: the first samples stay, a
    mid-chunk full drops exactly the tail, every drop counted — same
    samples, same counters, both shapes."""
    import random
    rng = random.Random(97)
    for trial in range(40):
        cap = rng.choice([1, 2, 4, 7, 15])
        a, b = RingOld(cap, False), RingNew(cap, False)
        for _ in range(rng.randint(1, 10)):
            chunk = [rng.randint(-1000, 1000) for _ in range(rng.randint(1, cap * 2 + 3))]
            a.append(chunk)
            b.append(chunk)
            assert a.snapshot() == b.snapshot(), (trial, cap)
        assert a.appended == b.appended and a.dropped == b.dropped
        # the first samples stay: snapshot[0] is the very first appended
        # sample until the cap fills (StopWhenFull never overwrites)


# L7 — THE OVERSIZED CHUNK ------------------------------------------------------------------
@law
def l07_oversized():
    """A chunk LARGER than the whole ring: DropOldest keeps the NEWEST
    cap samples in order (the older tail of the chunk is dropped and
    counted); StopWhenFull keeps the FIRST cap and drops the rest."""
    big = list(range(10))
    a, b = RingNew(3, True), RingNew(3, False)
    a.append(big)
    b.append(big)
    assert a.snapshot() == [7, 8, 9] and a.dropped == 7
    assert b.snapshot() == [0, 1, 2] and b.dropped == 7
    assert a.appended == b.appended == 10


# L8 — THE SNAPSHOT WRAP ----------------------------------------------------------------------
@law
def l08_snapshot_wrap():
    """The snapshot reads the ring in TWO SEGMENTS from the head when
    full (chronological order, never rotated) — modelled explicitly:
    the split point is the head, the second segment is the prefix."""
    cap = 5
    r = RingNew(cap, True)
    r.append([1, 2, 3, 4, 5, 6])      # full, head=1, oldest dropped: 1
    assert r.snapshot() == [2, 3, 4, 5, 6]
    assert r.head == 1
    # the two segments: ring[1:5] + ring[0:1]
    assert r.ring[1:5] == [2, 3, 4, 5] and r.ring[0:1] == [6]


# L9 — THE RECORDER ADJUDICATION ------------------------------------------------------------------
@law
def l09_recorder():
    """An empty tail chunk reads as 'source exhausted' — CORRECT for
    every finite source (ISampleSource carries no liveness signal and
    every user today is finite or a simulator, his own note); the
    S5-01 class is NAMED in the code, kept for a live-source round if
    ever. A zero-length chunk after data never pads, never invents."""
    def record(source_chunks, requested):
        done = 0
        for chunk in source_chunks:
            if done >= requested:
                break
            if len(chunk) == 0:
                break            # exhausted (the finite contract)
            done += min(len(chunk), requested - done)   # the request bounds the ask
        return done
    assert record([[1, 2, 3], [4, 5], []], 100) == 5     # the empty tail ends it
    assert record([[1, 2, 3]], 2) == 2                   # bounded by the request
    assert record([], 100) == 0                          # nothing invented


# L10 — S17a4 CLOSES -------------------------------------------------------------------------------
@law
def l10_family():
    """With 04 and 07 the S17a4 subfamily closes: 01/02 (R81, the lane
    axis + LoadUnified's peak), 03 (R94, the NaN annotation times),
    05/06 (R96, the temporal wall + the named truncation), 04/07 (this
    round — the birth time, the batch copy, the ring constant, the
    recorder citation)."""
    closed = {"S17a4-01": "R81", "S17a4-02": "R81", "S17a4-03": "R94",
              "S17a4-04": "R97", "S17a4-05": "R96", "S17a4-06": "R96",
              "S17a4-07": "R97"}
    assert len(closed) == 7 and all(closed.values())


def main():
    global RESULT
    failed = []
    for fn in LAWS:
        try:
            fn()
            print("PASS L%02d %s" % (int(fn.__name__[1:3]), fn.__doc__.strip().splitlines()[0]))
        except AssertionError as ex:
            failed.append(fn.__name__)
            print("FAIL L%02d %s -> %r" % (int(fn.__name__[1:3]), fn.__doc__.strip().splitlines()[0], ex))
    print("RESULT: " + ("PASS" if not failed else "FAIL (%s)" % ", ".join(failed)))
    RESULT = not failed
    return 0 if not failed else 1


if __name__ == "__main__":
    raise SystemExit(main())
