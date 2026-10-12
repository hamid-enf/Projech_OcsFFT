#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_f01 — the GPT-F01 twin: the honest sample axis (the continuity ledger).

The C# law (EnfProtocol.EnfStreamParser + EnfDevice, this round):
  * THE SEQUENCE LEDGER (per SID, serial arithmetic, wrap-safe): a datagram
    exactly one ahead is contiguous; equal is a DUPLICATE (dropped whole —
    re-appending would double-land its samples); behind the head is
    OUT-OF-ORDER (dropped whole — its hole was already counted when the
    head passed it; committing it now would scramble the order); a forward
    jump's missing datagrams are counted ONCE, at the commit of the
    datagram that revealed the hole (a malformed datagram in the hole's
    place never double-counts).
  * THE CONTINUITY TRACKER (EnfDevice.ContinuityGapAxis): the PRIMARY law
    is the board's own timestamp (enf_stream.c: tstamp = t0_us + n*1e6/rate,
    the µs of the datagram's FIRST sample) — expected start of this
    datagram = the previous data datagram's timestamp + its REAL-sample
    grid advance at the echoed rate. It arbitrates BOTH directions a bare
    dseq counter cannot: a STATS-only loss (the axis is CONTIGUOUS — no
    fabricated hole) and a BOARD-side loss (dseq contiguous, samples
    skipped before packing — invisible to dseq). The µs-rounding tolerance
    (1µs + one sample) keeps integer timestamps from fabricating
    sub-sample gaps. THE FALLBACK (no usable timestamp): the dseq hole's
    datagrams are PRESUMED data (the steady packing law) — never sewn.
  * THE AXIS: FirstSampleIndex = emitted + gaps (the old shape used the
    delivered count alone — a lost datagram TIME-COMPRESSED the stream:
    0/16/32 instead of 0/16/48, and the downstream, which detects JUMPS
    not losses, never saw a thing).

Proofs:
  L1 the u32 wrap (FFFFFFFE->FFFFFFFF->0->1) is contiguous
  L2 a duplicate (the head replayed) drops whole — nothing re-lands
  L3 a late datagram (behind the head) drops whole — the hole stays
  L4 the missing count lands ONCE at the accept (a malformed in the hole
     never double-counts)
  T1 the measured wire hole: 0/16/48 (the report's own acceptance number)
  T2 the STATS-only loss: contiguous (0/16/32, gap 0, dseq still counted)
  T3 the BOARD-side loss (dseq contiguous, timestamp jumped): 0/32, gap 16
  T4 the fallback presumption (no usable timestamp): 0/16/48, estimated
  T5 the µs tolerance: +1µs at 1 MS/s fabricates nothing
  T6 the axis conversion: MINMAX K=4 doubles its windows (64 real -> 32
     axis), AVG K=8 (64 real -> 8 axis)
  T7 the grid advance per format (i16/i8/minmax/avg/sum byte lengths)
  T8 the first datagram is unarmed — no fabricated gap at session start
  C1 the OLD-law counterfactual: the same 0,1,3 series sews to 0/16/32
     (time compression) — the proof the change is real
"""

import struct
import sys

FMT_I16, FMT_I8, FMT_MINMAX, FMT_AVG, FMT_RMS, FMT_SUM = 0, 1, 2, 3, 5, 6
CH_CTL, CH_STATS, CH_EOS, CH_EVENT = 0xFD, 0xFE, 0xFF, 0xFC


def header(sid, flags, dseq, tstamp=None):
    d = bytearray(b"ENFS\x01")
    d.append(sid)
    d += struct.pack("<H", flags)
    d += struct.pack("<I", dseq & 0xFFFFFFFF)
    if flags & 0x0001:
        d += struct.pack("<Q", tstamp or 0)
    return bytes(d)


def chunk(ch, payload):
    return bytes([ch]) + struct.pack("<H", len(payload)) + payload


def data_dg(sid, dseq, samples, fmt=FMT_I16, tstamp=None):
    """One data datagram; tstamp=None -> flags 0 (absent), 0 -> present but
    zero (unusable), >0 -> usable."""
    if fmt == FMT_I8:
        payload = bytes((s & 0xFF) for s in samples)
    elif fmt == FMT_MINMAX:
        payload = b"".join(struct.pack("<hh", s, s + 1) for s in samples)
    elif fmt == FMT_AVG or fmt == FMT_RMS:
        payload = b"".join(struct.pack("<h", s) for s in samples)
    elif fmt == FMT_SUM:
        payload = b"".join(struct.pack("<i", s) for s in samples)
    else:
        payload = b"".join(struct.pack("<h", s) for s in samples)
    if tstamp is None:
        flags = 0x0000
    else:
        flags = 0x0001
    return header(sid, flags, dseq, tstamp) + chunk(0x00, payload)


class Ledger(object):
    """The per-SID sequence ledger (the C# EnfSidLedger twin)."""

    def __init__(self):
        self.has_last = False
        self.last = 0
        self.missing = 0
        self.duplicates = 0
        self.out_of_order = 0
        self.missing_since_data = 0

    def pre_class(self, dseq):
        """Returns 'accept' (with the forward diff) or the reject class."""
        if not self.has_last:
            return "accept", 0
        diff = (dseq - self.last) & 0xFFFFFFFF
        if diff == 0:
            self.duplicates += 1
            return "duplicate", 0
        if diff > 0x80000000:
            self.out_of_order += 1
            return "out_of_order", 0
        return "accept", diff

    def commit(self, dseq, diff, has_data):
        if self.has_last and diff > 1:
            miss = diff - 1
            self.missing += miss
            self.missing_since_data += miss
        self.last = dseq
        self.has_last = True
        hole = 0
        if has_data:
            hole = self.missing_since_data
            self.missing_since_data = 0
        return hole


class Tracker(object):
    """The EnfDevice continuity twin (GridRealSamples + ContinuityGapAxis)."""

    def __init__(self, board_rate_hz, decim_k=1):
        self.fs = float(board_rate_hz)
        self.k = int(decim_k)
        self.prev_t = None
        self.prev_grid = 0

    def grid_real(self, fmt, chunk_len):
        if chunk_len <= 0:
            return 0
        k = self.k if self.k > 0 else 1
        if fmt == FMT_I16:
            return chunk_len // 2
        if fmt == FMT_I8:
            return chunk_len
        if fmt == FMT_MINMAX:
            return (chunk_len // 4) * k
        if fmt in (FMT_AVG, FMT_RMS):
            return (chunk_len // 2) * k
        if fmt == FMT_SUM:
            return (chunk_len // 4) * k
        return 0

    def gap_axis(self, fmt, chunk_len, tstamp, hole_before_data):
        """Returns (gap_axis, measured). The C# law, line for line."""
        grid = self.grid_real(fmt, chunk_len)
        gap_real = -1
        measured = False
        if tstamp is not None and tstamp > 0 and self.prev_t is not None \
                and tstamp > self.prev_t and self.fs > 0:
            expected = self.prev_t + self.prev_grid * 1e6 / self.fs
            du = tstamp - expected
            tol = 1.0 + 1e6 / self.fs
            if du > tol:
                gap_real = int(round(du * self.fs / 1e6))
                measured = True
            elif du >= -tol:
                gap_real = 0
                measured = True
            # du < -tol: the clock went backward — the fallback speaks
        if not measured:
            gap_real = hole_before_data * grid
        if fmt in (FMT_I16, FMT_I8):
            gap_axis_val = gap_real
        else:
            k = self.k if self.k > 0 else 1
            gap_axis_val = gap_real * (2 if fmt == FMT_MINMAX else 1) // k
        if tstamp is not None and tstamp > 0:
            self.prev_t = tstamp
        self.prev_grid = grid
        return (gap_axis_val if gap_axis_val > 0 else 0, measured)


class Session(object):
    """The device twin: the ledger + the tracker + the honest axis."""

    def __init__(self, rate, decim_k=1):
        self.ledger = Ledger()
        self.tracker = Tracker(rate, decim_k)
        self.emitted = 0
        self.wire_index = 0
        self.wire_gap = 0
        self.frames = []          # (FirstSampleIndex, count)
        self.dseq_missing = 0     # the parser's aggregate DseqGaps twin
        self.duplicates = 0
        self.out_of_order = 0

    def feed(self, dgram, malformed=False):
        """Feed one datagram (malformed=True: a valid-header reject)."""
        sid = dgram[5]
        flags = dgram[6] | (dgram[7] << 8)
        dseq = struct.unpack("<I", dgram[8:12])[0]
        tstamp = struct.unpack("<Q", dgram[12:20])[0] if (flags & 1) else None
        fmt = (flags >> 1) & 0x07
        has_data = any(b <= 0xFB for b in dgram[12 + (8 if flags & 1 else 0):][:1]) \
            or (len(dgram) > (20 if flags & 1 else 12) and dgram[20 if flags & 1 else 12] <= 0xFB)
        verdict, diff = self.ledger.pre_class(dseq)
        if verdict != "accept":
            self.duplicates = self.ledger.duplicates
            self.out_of_order = self.ledger.out_of_order
            return False
        if malformed:
            return False   # the transactional reject: nothing commits
        hole = self.ledger.commit(dseq, diff, has_data)
        self.dseq_missing = self.ledger.missing
        self.duplicates = self.ledger.duplicates
        self.out_of_order = self.ledger.out_of_order
        if has_data:
            # the chunk length of the first data chunk (the one-grid law)
            off = 20 if (flags & 1) else 12
            chunk_len = 0
            if off < len(dgram) and dgram[off] <= 0xFB:
                chunk_len = dgram[off + 1] | (dgram[off + 2] << 8)
            gap, _meas = self.tracker.gap_axis(fmt, chunk_len, tstamp, hole)
            if gap > 0:
                self.wire_index += gap
                self.wire_gap += gap
            # the lockstep frame: raw i16/i8 count samples; the aggregates
            # ride their axis units (the twin keeps the raw path + windows)
            if fmt == FMT_I16:
                count = chunk_len // 2
            elif fmt == FMT_I8:
                count = chunk_len
            else:
                count = chunk_len // 4 if fmt in (FMT_MINMAX, FMT_SUM) else chunk_len // 2
                if fmt == FMT_MINMAX:
                    count *= 2
            self.frames.append((self.wire_index, count))
            self.wire_index += count
            self.emitted += count
        return True


class OldSession(Session):
    """The counterfactual: the PRE-round axis — FirstSampleIndex = the
    delivered count alone (the sewn shape)."""

    def feed(self, dgram, malformed=False):
        sid = dgram[5]
        flags = dgram[6] | (dgram[7] << 8)
        dseq = struct.unpack("<I", dgram[8:12])[0]
        fmt = (flags >> 1) & 0x07
        verdict, diff = self.ledger.pre_class(dseq)
        if verdict != "accept":
            return False
        if malformed:
            return False
        has_data = len(dgram) > (20 if flags & 1 else 12) and dgram[20 if flags & 1 else 12] <= 0xFB
        self.ledger.commit(dseq, diff, has_data)
        if has_data:
            off = 20 if (flags & 1) else 12
            chunk_len = dgram[off + 1] | (dgram[off + 2] << 8)
            count = chunk_len // 2 if fmt == FMT_I16 else chunk_len
            self.frames.append((self.emitted, count))   # THE SEWN SHAPE: delivered alone
            self.emitted += count
        return True


def check(proof, cond, detail=""):
    if cond:
        print("PASS  %s" % proof)
        return True
    print("FAIL  %s  %s" % (proof, detail))
    return False


def main():
    ok = True
    S16 = [1000 + i for i in range(16)]

    # ---- the ledger ----------------------------------------------------
    led = Ledger()
    for d in (0xFFFFFFFE, 0xFFFFFFFF, 0, 1):
        v, diff = led.pre_class(d)
        assert v == "accept"
        led.commit(d, diff, True)
    ok &= check("L1 the u32 wrap (FFFFFFFE->FFFFFFFF->0->1) is contiguous",
                led.missing == 0 and led.duplicates == 0 and led.out_of_order == 0)

    v, _ = led.pre_class(1)
    ok &= check("L2 a duplicate (the head replayed) is rejected — never re-landed",
                v == "duplicate" and led.duplicates == 1)

    v, _ = led.pre_class(5)
    assert v == "accept"
    hole = led.commit(5, 4, True)
    v, _ = led.pre_class(4)
    ok &= check("L3 a late datagram (behind the head) is rejected — the hole stays",
                v == "out_of_order" and led.out_of_order == 1 and led.missing == 3)

    led2 = Ledger()
    _, d0 = led2.pre_class(5)
    led2.commit(5, d0, True)
    led2.pre_class(6)   # the malformed in the hole's place: pre-class ok, walk fails
    v, diff = led2.pre_class(7)
    hole = led2.commit(7, diff, True)
    ok &= check("L4 the missing count lands ONCE at the accept (a malformed in the hole never double-counts)",
                led2.missing == 1 and hole == 1)

    # ---- the tracker: the raw 1 MS/s scenarios (the C# self-tests) ------
    s = Session(1_000_000)
    s.feed(data_dg(1, 0, S16, tstamp=1_000_000))
    s.feed(data_dg(1, 1, S16, tstamp=1_000_016))
    s.feed(data_dg(1, 3, S16, tstamp=1_000_048))   # [dseq 2 lost — data]
    ok &= check("T1 the measured wire hole: 0/16/48 (the report's own acceptance number)",
                [f[0] for f in s.frames] == [0, 16, 48] and s.wire_gap == 16,
                "frames=%r gap=%d" % ([f[0] for f in s.frames], s.wire_gap))

    s2 = Session(1_000_000)
    s2.feed(data_dg(1, 0, S16, tstamp=2_000_000))
    s2.feed(data_dg(1, 1, S16, tstamp=2_000_016))
    s2.feed(data_dg(1, 3, S16, tstamp=2_000_032))  # [dseq 2 lost — STATS only]
    ok &= check("T2 the STATS-only loss: contiguous (0/16/32, gap 0, the dseq loss still counted)",
                [f[0] for f in s2.frames] == [0, 16, 32] and s2.wire_gap == 0
                and s2.dseq_missing == 1,
                "frames=%r gap=%d dseq=%d" % ([f[0] for f in s2.frames], s2.wire_gap, s2.dseq_missing))

    s3 = Session(1_000_000)
    s3.feed(data_dg(1, 0, S16, tstamp=3_000_000))
    s3.feed(data_dg(1, 1, S16, tstamp=3_000_032))  # dseq contiguous, the board skipped 16
    ok &= check("T3 the BOARD-side loss (dseq contiguous, timestamp jumped): 0/32, gap 16",
                [f[0] for f in s3.frames] == [0, 32] and s3.wire_gap == 16,
                "frames=%r gap=%d" % ([f[0] for f in s3.frames], s3.wire_gap))

    s4 = Session(1_000_000)
    s4.feed(data_dg(1, 0, S16, tstamp=0))          # zero timestamp = unusable
    s4.feed(data_dg(1, 1, S16, tstamp=0))
    s4.feed(data_dg(1, 3, S16, tstamp=0))          # the dseq hole, no arbitrator
    ok &= check("T4 the fallback presumption (no usable timestamp): 0/16/48, estimated",
                [f[0] for f in s4.frames] == [0, 16, 48] and s4.wire_gap == 16,
                "frames=%r gap=%d" % ([f[0] for f in s4.frames], s4.wire_gap))

    s5 = Session(1_000_000)
    s5.feed(data_dg(1, 0, S16, tstamp=5_000_000))
    s5.feed(data_dg(1, 1, S16, tstamp=5_000_017))  # +1µs: the integer-µs rounding
    ok &= check("T5 the µs tolerance: +1µs at 1 MS/s fabricates nothing (16/16, gap 0)",
                [f[0] for f in s5.frames] == [0, 16] and s5.wire_gap == 0,
                "frames=%r gap=%d" % ([f[0] for f in s5.frames], s5.wire_gap))

    # ---- the axis conversion + the grid advance ------------------------
    t6b = Tracker(1_000_000, decim_k=4)
    t6b.gap_axis(FMT_MINMAX, 16, 7_000_000, 0)              # arm: 16 bytes = 4 windows = 16 real samples
    g2, _ = t6b.gap_axis(FMT_MINMAX, 16, 7_000_080, 0)      # expected start 7000016; +64µs = 64 real missing
    ok &= check("T6a MINMAX K=4: 64 real samples -> 32 axis shorts (the envelope doubles)",
                g2 == 32, "gap=%d" % g2)
    t6c = Tracker(1_000_000, decim_k=8)
    t6c.gap_axis(FMT_AVG, 8, 8_000_000, 0)                  # 8 bytes = 4 windows = 32 real
    g3, _ = t6c.gap_axis(FMT_AVG, 8, 8_000_096, 0)          # +96µs = 96 real; gap 64 real
    ok &= check("T6b AVG K=8: 64 real samples -> 8 axis points",
                g3 == 8, "gap=%d" % g3)

    t7 = Tracker(1_000_000, decim_k=4)
    grid = [t7.grid_real(FMT_I16, 32), t7.grid_real(FMT_I8, 20),
            t7.grid_real(FMT_MINMAX, 16), t7.grid_real(FMT_AVG, 4),
            t7.grid_real(FMT_SUM, 8)]
    ok &= check("T7 the grid advance per format (i16 32B->16, i8 20B->20, minmax 16B->16, avg 4B->8, sum 8B->8)",
                grid == [16, 20, 16, 8, 8], "grid=%r" % grid)

    s8 = Session(1_000_000)
    s8.feed(data_dg(1, 5, S16, tstamp=9_000_000))   # the session's FIRST datagram
    ok &= check("T8 the first datagram is unarmed — no fabricated gap at session start",
                [f[0] for f in s8.frames] == [0] and s8.wire_gap == 0)

    # ---- the counterfactual: the OLD sewn axis --------------------------
    old = OldSession(1_000_000)
    old.feed(data_dg(1, 0, S16, tstamp=1_000_000))
    old.feed(data_dg(1, 1, S16, tstamp=1_000_016))
    old.feed(data_dg(1, 3, S16, tstamp=1_000_048))
    ok &= check("C1 the OLD-law counterfactual: the same series sews to 0/16/32 (time compression) — the change is real",
                [f[0] for f in old.frames] == [0, 16, 32],
                "old frames=%r" % [f[0] for f in old.frames])

    print()
    if not ok:
        print("RESULT: mirror_f01 FAILED")
        return 1
    print("RESULT: mirror_f01 all proofs passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
