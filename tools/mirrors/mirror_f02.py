#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_f02 — the GPT-F02/F-03 twin: the transactional parser + the EOS truth.

The C# law (EnfStreamParser.Feed, rewritten this round):
  * STAGING pass — every chunk decodes into LOCAL state; nothing shared
    is touched until the WHOLE datagram has passed. A broken tail, a
    wrong-length special chunk, an unknown chunk id: the datagram is
    rejected WHOLE (Garbage++ AND MalformedDatagrams++), zero commit.
  * COMMIT pass — only an accepted datagram lands: the staged lists, the
    samples, the sums, and the DSEQ accounting (only ACCEPTED datagrams
    advance _lastDseq; a reject's loss is counted exactly once, at the
    next accepted datagram).
  * GPT-F03 — END_OF_SESSION carries the FIRMWARE's shape:
    ENF_EmitEndOfSession (firmware/enf/enf_stream.c) writes chunk len 8
    = [u32 produced][u32 sent]; the SID rides the DATAGRAM HEADER, never
    the body. The old len==12 + SID-in-body shape was a host-side
    invention (the real device's EOS was counted garbage) and is now
    rejected.

Proofs:
  T1  atomicity — valid CTL + valid data + broken tail: NOTHING commits
      (the old shape half-committed its valid chunks).
  T2  wrong-length special chunks (STATS 15, CTL 2): reject whole.
  T3  the retired len-12 EOS shape is rejected; the firmware's len-8
      shape decodes (SID from the header).
  T4  the dseq policy — 5, malformed-6, 7: one gap AT THE ACCEPT; the
      OLD policy's counterfactual silently skipped the loss (0 gaps).
  T5  multi-chunk single commit — CTL + data + STATS + EOS in ONE
      datagram land together, exactly.
  T6  truncation fuzz (500 trials) — a truncated datagram either
      rejects with a ZERO-COMMIT state (any reject class) or commits
      exactly its intact CHUNK-PREFIX (a cut at a chunk boundary is a
      legal shorter datagram) — never a torn chunk, never a partial
      landing. The comparison rides the COMMITTED STATE only (the
      counters are diagnostics, not data).
  T7  the firmware EOS writer, byte-exact — the enf_stream.c layout
      (FF 08 00 + produced LE + sent LE) parses to the exact values.
"""

import random
import struct
import sys

CH_CTL = 0xFD
CH_STATS = 0xFE
CH_EOS = 0xFF
CH_EVENT = 0xFC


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


def data16(sid, dseq, samples, ch_id=0, tstamp=True):
    payload = b"".join(struct.pack("<h", s) for s in samples)
    return header(sid, 0x0001 if tstamp else 0x0000, dseq, 123456) + chunk(ch_id, payload)


class Parser(object):
    """The transactional twin (the C# state, one field per counterpart).

    _walk does header + staging + commit WITHOUT the dseq accounting, so
    the OLD-policy counterfactual (OldParser) can own its own sequence
    law without double counting."""

    def __init__(self):
        self.ctl = []          # CtlResponses
        self.stats = []        # Stats
        self.eos = None        # EndOfSession (the last one seen)
        self.samples = {}      # sid -> ch -> [i16]
        self.sums = []         # SumWindows
        self.sums_by_ch = {}   # SumWindowsByChannel
        self.garbage = 0
        self.dseq_gaps = 0
        self.data_datagrams = 0
        self.unknown = 0
        self.overflow = 0
        self.malformed = 0
        self._last_dseq = {}

    def committed(self):
        """The DATA state (what a consumer would see) — never the counters."""
        return (len(self.ctl), len(self.stats), self.eos,
                {s: {c: list(v) for c, v in ch.items()} for s, ch in self.samples.items()},
                list(self.sums))

    def _walk(self, dgram):
        """Header + staging + commit (no dseq accounting). Returns
        (ok, sid, dseq, has_data); header rejects carry sid=0/dseq=0."""
        if dgram is None or len(dgram) < 12:
            self.garbage += 1
            return False, 0, 0, False
        if dgram[0:5] != b"ENFS\x01":
            self.garbage += 1
            return False, 0, 0, False
        sid = dgram[5]
        flags = dgram[6] | (dgram[7] << 8)
        dseq = struct.unpack("<I", dgram[8:12])[0]
        off = 12
        if flags & 0x0001:
            if len(dgram) < 20:
                self.garbage += 1
                return False, sid, dseq, False
            off = 20
        fmt = (flags >> 1) & 0x07

        # ---- the STAGING pass: decode locally, touch nothing shared ----
        has_data = False
        malformed = False
        st_ctl, st_stats, st_eos = [], [], None
        st_channels, st_sums, st_sums_by_ch = {}, [], {}
        st_unknown = st_overflow = 0

        while off < len(dgram):
            if off + 3 > len(dgram):
                malformed = True
                break
            ch = dgram[off]
            ln = dgram[off + 1] | (dgram[off + 2] << 8)
            off += 3
            if off + ln > len(dgram):
                malformed = True
                break

            if ch == CH_CTL and ln >= 3:
                st_ctl.append((dgram[off], dgram[off + 1], dgram[off + 2],
                               bytes(dgram[off + 3:off + ln])))
            elif ch == CH_STATS and ln == 16:
                st_stats.append(struct.unpack("<IIII", dgram[off:off + 16]))
            elif ch == CH_EOS and ln == 8:
                st_eos = (sid,
                          struct.unpack("<I", dgram[off:off + 4])[0],
                          struct.unpack("<I", dgram[off + 4:off + 8])[0])
            elif ch <= 0xFB:
                has_data = True
                per = {0: 2, 1: 1, 2: 4, 3: 2, 5: 2, 6: 4}.get(fmt, 0)
                if per == 0 or ln % per != 0:
                    malformed = True
                    break
                vals = st_channels.setdefault(ch, [])
                if fmt == 0:
                    for i in range(0, ln, 2):
                        vals.append(struct.unpack("<h", dgram[off + i:off + i + 2])[0])
                elif fmt == 1:
                    for i in range(ln):
                        v = dgram[off + i]
                        vals.append(v - 256 if v >= 128 else v)
                elif fmt == 2:
                    for i in range(0, ln, 4):
                        vals.append(struct.unpack("<h", dgram[off + i:off + i + 2])[0])
                        vals.append(struct.unpack("<h", dgram[off + i + 2:off + i + 4])[0])
                elif fmt == 6:
                    for i in range(0, ln, 4):
                        sv = struct.unpack("<i", dgram[off + i:off + i + 4])[0]
                        st_sums.append(sv)
                        st_sums_by_ch.setdefault(ch, []).append(sv)
                else:
                    for i in range(0, ln, 2):
                        vals.append(struct.unpack("<h", dgram[off + i:off + i + 2])[0])
            elif ch == CH_EVENT and ln >= 1:
                ev = dgram[off]
                if ev == 0x01:
                    st_overflow += 1
                else:
                    st_unknown += 1
            else:
                malformed = True
                break
            off += ln

        if malformed:
            # GPT-F02: NOTHING commits — the staging dies with the datagram.
            self.garbage += 1
            self.malformed += 1
            return False, sid, dseq, has_data

        # ---- the COMMIT pass: one atomic landing ----------------------
        self.ctl.extend(st_ctl)
        self.stats.extend(st_stats)
        if st_eos is not None:
            self.eos = st_eos
        if st_channels:
            # (the C# guards this whole block on stChannels != null — an
            # accepted chunk-less datagram creates NO sid entry)
            chmap = self.samples.setdefault(sid, {})
            for c, vals in st_channels.items():
                chmap.setdefault(c, []).extend(vals)
        self.sums.extend(st_sums)
        for c, vals in st_sums_by_ch.items():
            self.sums_by_ch.setdefault(c, []).extend(vals)
        self.unknown += st_unknown
        self.overflow += st_overflow
        return True, sid, dseq, has_data

    def feed(self, dgram):
        ok, sid, dseq, has_data = self._walk(dgram)
        if ok and sid >= 1:
            # The DSEQ law rides the commit (GPT-F02): only an ACCEPTED
            # datagram advances the sequence.
            if sid in self._last_dseq and dseq != (self._last_dseq[sid] + 1) & 0xFFFFFFFF:
                self.dseq_gaps += 1
            self._last_dseq[sid] = dseq
            if has_data:
                self.data_datagrams += 1
        return ok


class OldParser(Parser):
    """The counterfactual: the PRE-round shape — the dseq accounting ran
    BEFORE the chunk walk, so a rejected datagram still advanced the
    sequence and its loss was invisible to the gap counter."""

    def feed(self, dgram):
        if dgram is None or len(dgram) < 12 or dgram[0:5] != b"ENFS\x01":
            return Parser._walk(self, dgram)[0]
        sid = dgram[5]
        flags = dgram[6] | (dgram[7] << 8)
        if flags & 0x0001 and len(dgram) < 20:
            self.garbage += 1
            return False
        if sid >= 1:
            dseq = struct.unpack("<I", dgram[8:12])[0]
            if sid in self._last_dseq and dseq != (self._last_dseq[sid] + 1) & 0xFFFFFFFF:
                self.dseq_gaps += 1
            self._last_dseq[sid] = dseq
        return Parser._walk(self, dgram)[0]


def check(proof, cond, detail=""):
    if cond:
        print("PASS  %s" % proof)
        return True
    print("FAIL  %s  %s" % (proof, detail))
    return False


def main():
    ok = True

    # T1: atomicity — valid CTL + valid data + a broken tail.
    good = (header(1, 0x0001, 0, 111)
            + chunk(CH_CTL, bytes([0x01, 0x07, 0x00]) + b"AB")
            + chunk(0x00, struct.pack("<hh", 1, 2)))
    broken = good + b"\x00\x20"          # a truncated chunk header
    p = Parser()
    r1 = p.feed(broken)
    ok &= check("T1a the broken tail rejects the datagram WHOLE",
                r1 is False and p.garbage == 1 and p.malformed == 1,
                "ret=%s garbage=%d malformed=%d" % (r1, p.garbage, p.malformed))
    ok &= check("T1b ZERO partial commit (no CTL, no samples, no EOS)",
                len(p.ctl) == 0 and p.samples == {} and p.eos is None and p.sums == [],
                "ctl=%d samples=%r eos=%r" % (len(p.ctl), p.samples, p.eos))
    r2 = p.feed(good)
    ok &= check("T1c the clean datagram commits fully (CTL + samples together)",
                r2 is True and len(p.ctl) == 1 and p.samples[1][0] == [1, 2],
                "ret=%s ctl=%d samples=%r" % (r2, len(p.ctl), p.samples))

    # T2: wrong-length special chunks reject whole.
    q = Parser()
    q.feed(header(1, 0, 0) + chunk(CH_STATS, bytes(15)))
    q.feed(header(1, 0, 1) + chunk(CH_CTL, bytes([0x01, 0x07])))
    ok &= check("T2 wrong-length specials (STATS 15, CTL 2) reject whole, commit nothing",
                q.malformed == 2 and q.garbage == 2 and len(q.stats) == 0 and len(q.ctl) == 0,
                "malformed=%d stats=%d ctl=%d" % (q.malformed, len(q.stats), len(q.ctl)))

    # T3: the retired len-12 EOS shape is rejected; the firmware's len-8 decodes.
    r = Parser()
    r.feed(header(3, 0, 0)
           + chunk(CH_EOS, struct.pack("<III", 3, 440000, 439000)))   # len 12, SID in body
    ok &= check("T3a the retired len-12/SID-in-body EOS shape is rejected",
                r.malformed == 1 and r.eos is None,
                "malformed=%d eos=%r" % (r.malformed, r.eos))
    f = Parser()
    f.feed(header(7, 0, 0) + chunk(CH_EOS, struct.pack("<II", 440000, 439000)))
    ok &= check("T3b the FIRMWARE's EOS (len 8) decodes — SID from the header",
                f.eos == (7, 440000, 439000) and f.malformed == 0,
                "eos=%r" % (f.eos,))

    # T4: the dseq policy — a reject never advances the sequence.
    def dg(d):
        return data16(1, d, [3, 4], tstamp=False)

    n = Parser()
    n.feed(dg(5))
    d6 = dg(6)
    n.feed(d6[:-1])            # broken tail
    n.feed(dg(7))
    ok &= check("T4a the NEW law: the loss is counted exactly once, at the next ACCEPT",
                n.dseq_gaps == 1 and n.malformed == 1 and n.data_datagrams == 2,
                "gaps=%d malformed=%d data=%d" % (n.dseq_gaps, n.malformed, n.data_datagrams))
    o = OldParser()
    o.feed(dg(5))
    o.feed(d6[:-1])
    o.feed(dg(7))
    ok &= check("T4b the OLD-policy counterfactual silently skipped the loss (0 gaps) — the change is real",
                o.dseq_gaps == 0,
                "old_gaps=%d" % o.dseq_gaps)

    # T5: multi-chunk single commit — CTL + data + STATS + EOS in ONE datagram.
    multi = (header(1, 0x0001, 9, 42)
             + chunk(CH_CTL, bytes([0x02, 0x01, 0x00]))
             + chunk(0x00, struct.pack("<hh", 5, 6))
             + chunk(CH_STATS, struct.pack("<IIII", 100, 90, 10, 1))
             + chunk(CH_EOS, struct.pack("<II", 100, 90)))
    m = Parser()
    rm = m.feed(multi)
    ok &= check("T5 all four chunk kinds land together in ONE commit",
                rm is True and len(m.ctl) == 1 and m.samples[1][0] == [5, 6]
                and m.stats == [(100, 90, 10, 1)] and m.eos == (1, 100, 90)
                and m.malformed == 0 and m.garbage == 0,
                "ctl=%d samples=%r stats=%r eos=%r" % (len(m.ctl), m.samples, m.stats, m.eos))

    # T6: truncation fuzz — never a torn chunk, never a partial landing.
    rng = random.Random(20261012)
    fresh_state = Parser().committed()
    bad = 0
    for _ in range(500):
        k = rng.randrange(1, len(multi))       # a truncation point
        cut = multi[:k]
        u = Parser()
        u.feed(cut)
        got = u.committed()
        if got == fresh_state:
            continue                            # rejected (any class) — ZERO commit
        # an accepted cut must be an EXACT chunk-prefix landing: rebuild
        # every chunk-prefix datagram and compare the committed state.
        matched = False
        off = 20                                # header(1, 0x0001, 9, 42) = 12 + 8
        while off < len(multi):
            ln = multi[off + 1] | (multi[off + 2] << 8)
            end = off + 3 + ln
            if end > len(multi):
                break
            if k == end:
                v = Parser()
                v.feed(multi[:end])
                if got == v.committed():
                    matched = True
                    break
            off = end
        if not matched:
            bad += 1
    ok &= check("T6 500-trial truncation fuzz: zero-commit or exact chunk-prefix — never torn",
                bad == 0, "%d bad trials" % bad)

    # T7: the firmware EOS writer, byte-exact (enf_stream.c's own layout).
    def enf_emit_eos(sid, dseq, produced, sent):
        # dgram_header(dev->sid, 0x0000u, dev->ses_dseq, 0, dev->dg);
        # dev->dg[h] = ENF_CH_END_OF_SESSION; wr16(dev->dg+h+1, 8);
        # wr32(+3, produced); wr32(+7, sent); len = h+11
        return header(sid, 0x0000, dseq) + chunk(CH_EOS,
                                                 struct.pack("<II", produced, sent))

    w = Parser()
    raw = enf_emit_eos(3, 7, 440000, 439000)
    rw = w.feed(raw)
    ok &= check("T7 the enf_stream.c writer's own bytes parse (len 8, sid 3 from the header)",
                rw is True and w.eos == (3, 440000, 439000) and len(raw) == 23
                and raw[12] == 0xFF and raw[13] == 8 and raw[14] == 0,
                "ret=%s eos=%r len=%d" % (rw, w.eos, len(raw)))

    print()
    if not ok:
        print("RESULT: mirror_f02 FAILED")
        return 1
    print("RESULT: mirror_f02 all proofs passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
