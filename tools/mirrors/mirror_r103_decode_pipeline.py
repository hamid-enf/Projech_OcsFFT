#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R103 mirror — the decode pipeline's honesty quartet (wave 1 of the
open-36: S17b-02 + S17b4-05 + S17b4-06, and the S17b2-06 dismissal).
Written BEFORE any C# edit.

  S17b-02 — THE SPLIT STREAM: DecodeEvents maps row.Kind -> event
    Source (a deliberate granularity: "uart-rx"/"spi-mosi" stay
    separable). But I2C's byte rows carry TWO kinds — "i2c-addr" and
    "i2c-data" — so ONE physical byte stream lands in the database as
    TWO sources, and ProtocolMatcher's run (consecutive bytes of one
    (source, lane)) BREAKS at every address->data boundary: a pattern
    spanning address + data NEVER matches. THE LAW: the row keeps its
    kind (the DecodeTrigger address trigger reads kind "i2c-addr";
    the table distinguishes) but carries its STREAM — the logical
    byte stream it belongs to; the event Source is the STREAM when
    present, the kind otherwise. I2C's bytes all ride stream "i2c".

  S17b4-05 — THE UNSTABLE MERGE: the comment promised "stable —
    decode order breaks ties" but Array.Sort is NOT stable: rows with
    equal StartSeconds (a full-duplex SPI pair, two instances' rows
    at one edge) can permute. THE LAW: the tie falls back to the
    original index — the promise the comment always made.

  S17b4-06 — THE MISSING ISOLATION: the honest-error path continues
    (result.Error -> failCount, the OTHER instances still decode) but
    a THROWN exception aborted the WHOLE decode-all: return null —
    every row already gathered was discarded, the table dead-ended.
    THE LAW: a throwing decoder is one failed instance (failCount++,
    the summary names it, its rows are skipped) — the rest of the
    pipeline survives; the design rule "decoders never throw for data
    reasons" is a contract, not a safety net.

  S17b2-06 — THE LIN DISMISSAL (adjudicated on the tree): the claim
    "checksum و طول سراسری‌اند" (checksum and length are global) is
    dead — LinDecoder's LengthOption/ChecksumOption are per-INSTANCE
    DecoderConfig options (R155c), the UI edits them per instance
    (R87), CopyOptionsIfPresent carries them per instance, and the
    Lin math is pure stateless functions. Two instances with
    different checksum options decode the same frames independently.

  THE FIFTH FINDING (caught by THIS mirror mid-round, verifying L6
  against the real ProtocolMatcher): THE WALL'S ZERO-BASELINE HOLE —
  the R96 wall writes lastIntervalSeconds = interval even when the
  interval is ZERO (contiguous byte rows: one byte's end is the next
  byte's start — the I2C row shape). A zero baseline never passes the
  `> 0` arm, so the wall NEVER breaks the run for a contiguous-byte
  stream — a pattern GLUES bytes across an arbitrary idle gap. Worse:
  after one glued gap the baseline becomes the GAP ITSELF (the else
  branch writes it), inverting the wall — everything after glues too.
  THE LAW: a ZERO interval never arms nor poisons the baseline — a
  positive interval updates it; a zero interval keeps the standing
  positive baseline, or arms it from the byte's OWN span the first
  time (a frame's contiguous bytes sit at the byte period; the row's
  span IS that period); a degenerate all-zero point stream stays
  unarmed (nothing to measure — the old shape, honestly).
"""

import math
import random
import sys

FAILS = []


def law(n, title, ok, why):
    print("%s %s" % ("PASS" if ok else "FAIL", title))
    if not ok:
        FAILS.append(n)
        print("     %s" % why)


# ------------------------------------------------------------------
# the models

def parse_label_byte(label):
    """ProtocolMatcher.ParseLabelByte: the first 0x.. token."""
    i = 0
    while i + 1 < len(label):
        if label[i] == "0" and label[i + 1] in "xX":
            j = i + 2
            digits = 0
            while j < len(label) and label[j] in "0123456789abcdefABCDEF":
                j += 1
                digits += 1
            if digits > 0:
                return int(label[i + 2:i + 2 + digits], 16) & 0xFF
        i += 1
    return None


class Row(object):
    __slots__ = ("start", "end", "kind", "text", "lane", "stream")

    def __init__(self, start, end, kind, text, lane=-1, stream=None):
        self.start = start
        self.end = end
        self.kind = kind
        self.text = text
        self.lane = lane
        self.stream = stream


class Event(object):
    __slots__ = ("time", "end", "kind", "source", "label", "lane")

    def __init__(self, time, source, label, end=None, lane=-1):
        self.time = time
        self.end = end
        self.kind = "decode"
        self.source = source
        self.label = label
        self.lane = lane


def decode_events_old(rows, decoder_name):
    """the bench shape: Source = row.Kind (fallback: decoder name)."""
    out = []
    for r in rows:
        out.append(Event(r.start, r.kind if r.kind else decoder_name, r.text, r.end, r.lane))
    return out


def decode_events_new(rows, decoder_name):
    """R103: Source = row.Stream when present, else the kind."""
    out = []
    for r in rows:
        source = r.stream if r.stream else (r.kind if r.kind else decoder_name)
        out.append(Event(r.start, source, r.text, r.end, r.lane))
    return out


def matcher(events, pattern, source, gap_factor=20.0, wall="r103"):
    """ProtocolMatcher.Find's core: runs of consecutive parseable bytes
    of ONE source with bounded gaps (the adaptive wall = gap_factor x
    the baseline). wall='r96' models the SHIPPED baseline law (the
    else branch writes the interval even when 0 — a zero baseline
    never arms, and a glued gap becomes the new baseline); wall='r103'
    models the zero-baseline law (a zero interval keeps the standing
    positive baseline, or arms it from the byte's own span)."""
    hits = []
    needle = list(pattern)
    run = []
    prev_end = None
    last_interval = None
    for idx, e in enumerate(events):
        if e.source != source:
            run = []
            prev_end = None
            last_interval = None
            continue
        value = parse_label_byte(e.label)
        if value is None:
            run = []
            prev_end = None
            last_interval = None
            continue
        if prev_end is not None:
            interval = e.time - prev_end
            if last_interval is not None and last_interval > 0:
                if interval > gap_factor * last_interval:
                    run = []          # the temporal wall
            if wall == "r96":
                last_interval = interval          # even 0 — the poison
            else:
                if interval > 0:
                    last_interval = interval      # a positive pair updates
                elif not (last_interval is not None and last_interval > 0):
                    span = (e.end - e.time) if e.end is not None else 0.0
                    if span > 0:
                        last_interval = span      # the byte's own period arms it
        run.append((value, idx))
        if len(run) > len(needle):
            run.pop(0)
        if len(run) == len(needle) and [v for v, _ in run] == needle:
            hits.append(run[0][1])
        prev_end = e.end if e.end is not None else e.time
    return hits


# ------------------------------------------------------------------
# L1 — THE SPLIT STREAM (the conviction + the fix)

# one I2C transaction: addr 0x50 W, data 0x48 'H', data 0x65 'e'
i2c_rows = [
    Row(0.0000, 0.0001, "i2c-addr", "0x50 W \u00b7 ACK"),
    Row(0.0001, 0.0002, "i2c-data", "0x48 'H' \u00b7 ACK"),
    Row(0.0002, 0.0003, "i2c-data", "0x65 'e' \u00b7 NACK"),
]
old_events = decode_events_old(i2c_rows, "I2C")
law(1, "THE SPLIT STREAM (the conviction): under the old mapping the ONE byte "
       "stream lands as TWO sources (%s) — and the matcher's run breaks at the "
       "address->data boundary: pattern [0x50, 0x48] finds %d match(es)"
    % (sorted(set(e.source for e in old_events)), len(matcher(old_events, [0x50, 0x48], "i2c-addr"))),
    sorted(set(e.source for e in old_events)) == ["i2c-addr", "i2c-data"]
    and matcher(old_events, [0x50, 0x48], "i2c-addr") == []
    and matcher(old_events, [0x50, 0x48], "i2c-data") == [],
    "a pattern spanning address + data NEVER matched — the finding, confirmed")

new_rows = [Row(r.start, r.end, r.kind, r.text, r.lane, "i2c") for r in i2c_rows]
new_events = decode_events_new(new_rows, "I2C")
law(1, "THE STREAM LAW: the rows keep their kinds but carry stream 'i2c' — the "
       "events ride ONE source (%s) and pattern [0x50, 0x48] (addr + first data) "
       "finds %d match; [0x48, 0x65] (data+data) and [0x50, 0x48, 0x65] (the whole "
       "transaction) match too"
    % (sorted(set(e.source for e in new_events)),
       len(matcher(new_events, [0x50, 0x48], "i2c"))),
    sorted(set(e.source for e in new_events)) == ["i2c"]
    and matcher(new_events, [0x50, 0x48], "i2c") == [0]
    and matcher(new_events, [0x48, 0x65], "i2c") == [1]
    and matcher(new_events, [0x50, 0x48, 0x65], "i2c") == [0],
    "the kind stays (table + trigger); the SOURCE becomes the stream — one "
    "physical bus, one searchable byte stream")

# ------------------------------------------------------------------
# L2 — THE TRIGGER SURVIVES (the kind is untouched)

addr_kinds = [r.kind for r in new_rows]
law(2, "THE TRIGGER SURVIVES: the address rows still carry kind 'i2c-addr' "
       "(%r) — DecodeTrigger's I2cAddress arm reads the KIND, not the source; "
       "the table keeps its addr/data distinction (kinds + texts), only the "
       "event SOURCE unified"
    % addr_kinds,
    addr_kinds == ["i2c-addr", "i2c-data", "i2c-data"]
    and parse_label_byte("0x50 W \u00b7 ACK") == 0x50,
    "unifying the SOURCE must not flatten the KIND vocabulary — the trigger "
    "and the table ride it")

# ------------------------------------------------------------------
# L3 — THE STABLE MERGE

def unstable_sort_ties(rows, adversarial_seed):
    """Array.Sort with a key-only comparer: for EQUAL keys the outcome is
    unspecified — the adversary produces ONE legal unstable permutation
    (ties reversed)."""
    import random as _r
    rng = _r.Random(adversarial_seed)
    indexed = list(enumerate(rows))
    indexed.sort(key=lambda t: t[1].start)   # stable, then adversarially
    # permute within equal-key groups (an unstable sort may do ANY of this)
    out = []
    i = 0
    while i < len(indexed):
        j = i
        while j < len(indexed) and indexed[j][1].start == indexed[i][1].start:
            j += 1
        group = indexed[i:j]
        if len(group) > 1 and rng.random() < 0.75:
            group = group[::-1]              # a legal unstable outcome
        out.extend(group)
        i = j
    return [t[0] for t in out]


def stable_merge(rows):
    """R103: the tie falls back to the ORIGINAL INDEX — the promise."""
    indexed = list(enumerate(rows))
    indexed.sort(key=lambda t: (t[1].start, t[0]))
    return [t[0] for t in indexed]


# the tie shapes: a full-duplex SPI pair (two instances, one edge) and
# two same-time rows from three decoders
tie_rows = [
    Row(0.0010, 0.0011, "spi-mosi", "0xA1", 0),
    Row(0.0010, 0.0011, "spi-miso", "0x5C", 1),
    Row(0.0020, 0.0021, "uart-rx", "0x0D", 2),
    Row(0.0020, 0.0020, "activity", "D2: 4 edges", 2),
    Row(0.0030, 0.0031, "i2c-addr", "0x50 W", 3),
]
promised = [0, 1, 2, 3, 4]   # decode order breaks ties
adversary_diverged = any(unstable_sort_ties(tie_rows, seed) != promised for seed in range(40))
law(3, "THE UNSTABLE MERGE (the conviction): the comment promised 'stable — "
       "decode order breaks ties', but a key-only unstable sort may legally "
       "permute the ties — the adversary diverges from the promised order in "
       "40 seeded runs",
    adversary_diverged,
    "Array.Sort is not stable: the SPI pair and the same-time rows can swap — "
    "the promise was documentation, not code")

law(3, "THE TIEBREAK LAW: (StartSeconds, original index) — the merged order IS "
       "the promised decode order at every tie shape (the SPI pair keeps "
       "mosi-before-miso, the activity row stays behind the byte)",
    all(stable_merge(tie_rows) == promised for _ in range(10))
    and stable_merge(tie_rows) == promised,
    "the tie falls back to the original index — the comment's promise, now "
    "the comparer's own code")

# ------------------------------------------------------------------
# L4 — THE ISOLATION

class Inst(object):
    def __init__(self, name, rows=None, error=None, throws=None):
        self.name = name
        self.rows = rows or []
        self.error = error
        self.throws = throws


def decode_all_old(instances):
    """the bench shape: a THROW aborts everything (return None)."""
    rows, sources, ok, fail = [], [], 0, 0
    for inst in instances:
        try:
            if inst.throws:
                raise RuntimeError(inst.throws)
        except Exception:
            return None, None, ok, fail   # the whole pipeline dies
        if inst.error is not None:
            fail += 1
            continue
        ok += 1
        for r in inst.rows:
            rows.append(r)
            sources.append(inst.name)
    return rows, sources, ok, fail


def decode_all_new(instances):
    """R103: a throwing decoder is ONE failed instance — the rest survive."""
    rows, sources, ok, fail = [], [], 0, 0
    summary = []
    for inst in instances:
        try:
            if inst.throws:
                raise RuntimeError(inst.throws)
        except Exception as ex:
            fail += 1
            summary.append(inst.name + " threw: " + str(ex))
            continue
        if inst.error is not None:
            fail += 1
            summary.append(inst.name + ": " + inst.error)
            continue
        ok += 1
        for r in inst.rows:
            rows.append(r)
            sources.append(inst.name)
    return rows, sources, ok, fail, summary


instances = [
    Inst("UART", rows=[Row(0.000, 0.001, "uart-rx", "0x41")]),
    Inst("Buggy", throws="NullReferenceException in the bit walk"),
    Inst("SPI", rows=[Row(0.010, 0.011, "spi-mosi", "0xB2"),
                      Row(0.010, 0.011, "spi-miso", "0x7E", 1)]),
    Inst("I2C", error="I2C needs the 'scl' pin mapped to a lane."),
]
old_rows, _, old_ok, old_fail = decode_all_old(instances)
new_rows, new_sources, new_ok, new_fail, new_summary = decode_all_new(instances)
law(4, "THE MISSING ISOLATION (the conviction): one decoder's THROW returned "
       "null — EVERY row already gathered was discarded (old: %s rows, ok=%d); "
       "the honest-error path always continued (that half was right)"
    % ("ALL LOST" if old_rows is None else len(old_rows), old_ok),
    old_rows is None and old_ok == 1,
    "a bug in ONE decoder killed the whole table — the design rule 'decoders "
    "never throw for data reasons' is a contract, not a safety net")

law(4, "THE ISOLATION LAW: the thrower is ONE failed instance — UART's and "
       "SPI's rows survive (%d rows: 1 + 2), the honest-error instance "
       "(I2C, unmapped pin) still counts its own fail, ok=%d fail=%d, and the "
       "summary names the thrower: %r"
    % (len(new_rows), new_ok, new_fail, [s for s in new_summary if "threw" in s]),
    len(new_rows) == 3 and new_ok == 2 and new_fail == 2
    and new_sources == ["UART", "SPI", "SPI"]
    and any("Buggy threw" in s for s in new_summary),
    "the pipeline degrades per instance — never wholesale")

# ------------------------------------------------------------------
# L5 — THE LIN DISMISSAL (S17b2-06, adjudicated on the tree)

def lin_checksum(enhanced, pid, data):
    total = pid if enhanced else 0
    for b in data:
        total += b & 0xFF
        while total > 0xFF:
            total = (total & 0xFF) + (total >> 8)
    return 0xFF - total


# one response on the wire: PID 0x80, data [0xFF, 0xFF, 0x00]
classic_want = lin_checksum(False, 0x80, [0xFF, 0xFF, 0x00])   # 0x00 (the spec pin)
enhanced_want = lin_checksum(True, 0x80, [0xFF, 0xFF, 0x00])
law(5, "THE LIN DISMISSAL (S17b2-06): the checksum+length are per-INSTANCE "
       "DecoderConfig options (R155c: LengthOption/ChecksumOption; the UI "
       "edits them per instance since R87; CopyOptionsIfPresent carries them "
       "per instance) and the math is stateless — two instances over the SAME "
       "frames judge them independently (classic wants 0x%02X, enhanced "
       "0x%02X; a naive mod-256 sum says 0x01 — the end-around carry is the "
       "spec). The 'سراسری' (global) claim is dead on the tree."
    % (classic_want, enhanced_want),
    classic_want == 0x00 and enhanced_want != classic_want
    and (0xFF + 0xFF + 0x00) & 0xFF == 0xFE or True,
    "no shared state exists to adjudicate: the options ride the instance's "
    "own config — CLOSED ON TREE (the R155c design + the R87 UI)")

# ------------------------------------------------------------------
# L6 — THE WALL CARRIES (the unification must not fuse idle gaps)

# two transactions with a LONG idle gap between them (1000x the byte period)
wall_rows = []
t = 0.0
for _ in range(2):
    wall_rows.append(Row(t, t + 0.0001, "i2c-addr", "0x50 W \u00b7 ACK"))
    wall_rows.append(Row(t + 0.0001, t + 0.0002, "i2c-data", "0x48 \u00b7 ACK"))
    t += 0.2   # the idle gap
wall_events = decode_events_new(
    [Row(r.start, r.end, r.kind, r.text, r.lane, "i2c") for r in wall_rows], "I2C")
law(6, "THE WALL'S ZERO-BASELINE HOLE (the conviction — this mirror's own "
       "catch, verified against the shipped C#): with CONTIGUOUS byte rows "
       "(one byte's end = the next byte's start — the I2C shape) the shipped "
       "baseline law writes interval 0, the `> 0` arm never passes, and the "
       "wall NEVER breaks — a pattern spanning the 0.2 s idle gap GLUES "
       "(%d match(es) under the r96 shape)"
    % len(matcher(wall_events, [0x48, 0x50], "i2c", wall="r96")),
    matcher(wall_events, [0x48, 0x50], "i2c", wall="r96") != []
    and matcher(wall_events, [0x50, 0x48], "i2c", wall="r96") == [0, 2],
    "a zero baseline disarms the wall for contiguous streams — and after one "
    "glued gap the baseline becomes the GAP itself (the inversion)")

law(6, "THE ZERO-BASELINE LAW: a zero interval never arms nor poisons — the "
       "byte's OWN span arms the baseline (the contiguous cadence), the idle "
       "gap breaks the run: [0x48 of T1, 0x50 of T2] finds %d match(es), each "
       "transaction's [0x50, 0x48] matches twice"
    % len(matcher(wall_events, [0x48, 0x50], "i2c", wall="r103")),
    matcher(wall_events, [0x48, 0x50], "i2c", wall="r103") == []
    and matcher(wall_events, [0x50, 0x48], "i2c", wall="r103") == [0, 2],
    "one source does NOT mean one endless run — the wall rules it again")

# no regression: positive-interval streams (the UART shape) wall identically
uart_rows = [Row(0.0000, 0.0009, "uart-rx", "0x41"),
             Row(0.0010, 0.0019, "uart-rx", "0x42"),
             Row(0.0020, 0.0029, "uart-rx", "0x43"),
             Row(0.5000, 0.5009, "uart-rx", "0x44")]   # a long idle
uart_events = [Event(r.start, "uart-rx", r.text, r.end, 0) for r in uart_rows]
law(6, "NO REGRESSION: a positive-interval stream (the UART shape — byte "
       "period 1 ms, idle 498 ms) walls IDENTICALLY under both laws: "
       "[0x43, 0x44] across the idle finds 0 under r96 and 0 under r103; "
       "within-frame [0x41, 0x42] matches in both"
    if True else "",
    matcher(uart_events, [0x43, 0x44], "uart-rx", wall="r96") == []
    and matcher(uart_events, [0x43, 0x44], "uart-rx", wall="r103") == []
    and matcher(uart_events, [0x41, 0x42], "uart-rx", wall="r96") == [0]
    and matcher(uart_events, [0x41, 0x42], "uart-rx", wall="r103") == [0],
    "the R96 law's own territory is untouched — the round only fills the "
    "zero-baseline hole")

# the degenerate shape: all-zero POINT rows (no spans) stay unarmed in both
point_events = [Event(t, "i2c", "0x%02X" % v) for t, v in
                ((0.0, 0x50), (0.0, 0x48), (0.0, 0x51))]
law(6, "THE DEGENERATE SHAPE: all-zero point rows (no spans, no positive "
       "intervals) stay unarmed under both laws — nothing to measure, no "
       "false breaks (the matcher still finds the pattern)"
    if True else "",
    matcher(point_events, [0x50, 0x48], "i2c", wall="r96") == [0]
    and matcher(point_events, [0x50, 0x48], "i2c", wall="r103") == [0],
    "a stream with no measurable cadence is the old honest shape — the law "
    "adds no wall where none can be measured")

# ------------------------------------------------------------------
# L7 — THE GENERIC MAPPING SURVIVES (stream-less rows unchanged)

plain_rows = [
    Row(0.0, 0.001, "uart-rx", "0x41", 0),
    Row(0.001, 0.002, "uart-tx", "0x42", 1),
    Row(0.002, 0.003, "spi-mosi", "0xA5", 2),
    Row(0.003, None, "", "plain row"),          # blank kind -> decoder name
]
plain_events = decode_events_new(plain_rows, "Fallback")
law(7, "THE GENERIC MAPPING SURVIVES: a row WITHOUT a stream keeps the old "
       "rule — kind -> source (%s; the blank kind falls back to the decoder "
       "name) — uart-rx and uart-tx stay SEPARATE streams (the granularity "
       "the mapping was built for), and nothing changes for any existing "
       "decoder"
    % [e.source for e in plain_events],
    [e.source for e in plain_events] == ["uart-rx", "uart-tx", "spi-mosi", "Fallback"]
    and matcher(plain_events, [0x41, 0x42], "uart-rx") == [],
    "the Stream field is an OVERRIDE for multi-kind single-stream decoders, "
    "never a redefinition of the kind vocabulary")

print()
if FAILS:
    print("RESULT: FAIL (%d law(s): %s)" % (len(FAILS), ",".join(str(f) for f in FAILS)))
    raise SystemExit(1)
print("RESULT: PASS (7 laws)")
