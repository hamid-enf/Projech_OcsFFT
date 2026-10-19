#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""The R116 mirror — his second bench (3229/4): the recovered 6.3 tail
adjudicated. Two engine fixes and two card trues.

ENGINE 1 — THE SETTLED SEGMENT (the R105 settle law vs the R115 held
law, reunified). R115's held-level window fixed the golden's false
NACK but broke the R105 edge-race card: a data change settling one
sample AFTER the SCL rise read the PRE-settle level (0x0F decoded as
an '0x03 R' address — bit 4 never settled into the byte). The two
laws each own one fixture: centre-of-run (R105) reads the settled bit
in the race but the idle level in the held clock; held-from-rise
(R115) reads the ACK in the held clock but the unsettled bit in the
race. THE UNIFIED LAW: the bit is the level of the phase's SETTLED
(final) segment — the last constant SDA run before the clock falls;
when the run ends at the capture end AFTER an SDA change (the clock
held through a STOP into idle), the settled segment is the FIRST one
(the level held from the rise — the post-STOP idle belongs to no
bit). A constant phase reads exactly the old centre (no collateral
shifts anywhere).

ENGINE 2 — THE MATCHER'S INVISIBLE CONDITIONS (R103's whole-stream
search, 'whole 0'). The R105 conditions were designed to "never
touch the byte stream" — but ProtocolMatcher's run RESETS at every
source change, so the STOP/START events (sources i2c-stop/i2c-start)
chopped the ONE byte stream at every transaction boundary. THE LAW:
a foreign event that carries no byte value NEVER touches a byte run
(it neither joins nor breaks it); a same-source non-byte event still
breaks the run (the R96 unknown-content law stands), and a foreign
BYTE still ends the run (today's semantics stand).

CARDS x2: RestartTransaction's final STOP was the R115 impossible
STOP again (no SDA-low setup after the NACK — 'rows 5'); the
no-final-STOP card expected the last data at Rows[6] (with conditions
it sits at Rows[7] — the timing card beside it already proved the
layout and passed).
"""

PASS = 0
FAIL = 0


def law(index, title, ok, note):
    global PASS, FAIL
    tag = "PASS" if ok else "FAIL"
    if ok:
        PASS += 1
    else:
        FAIL += 1
    print("%s %s" % (tag, title))
    if not ok:
        print("     (%s)" % note)


# ======================================================================
# THE ENGINE PORT (I2cBytes.Extract, three samplers)
# ======================================================================
def level(w, lane, i):
    return (w[i] >> lane) & 1


def sample_bit(words, scl, sda, i, n, rule):
    if rule == "centre":                      # R105: centre of the SCL-high run
        high_end = i
        while high_end + 1 < n and level(words, scl, high_end + 1) == 1:
            high_end += 1
        return level(words, sda, i + (high_end - i) // 2)
    if rule == "held":                        # R115: level held from the rise
        held = level(words, sda, i)
        high_end = i
        while high_end + 1 < n and level(words, scl, high_end + 1) == 1 \
                and level(words, sda, high_end + 1) == held:
            high_end += 1
        return level(words, sda, i + (high_end - i) // 2)
    # R116: the settled (final) segment; run-to-capture-end after a
    # change -> the FIRST segment (the STOP-idle belongs to no bit)
    high_end = i
    while high_end + 1 < n and level(words, scl, high_end + 1) == 1:
        high_end += 1
    seg_start = i
    for j in range(i + 1, high_end + 1):
        if level(words, sda, j) != level(words, sda, j - 1):
            seg_start = j
    if high_end == n - 1 and seg_start > i:
        sample_at = i + (seg_start - 1 - i) // 2          # the first segment's centre
    else:
        sample_at = seg_start + (high_end - seg_start) // 2
    return level(words, sda, sample_at)


def extract(words, scl, sda, rule):
    n = len(words)
    items = []      # ("START"/"RESTART"/"STOP", sample) or ("BYTE", value, is_addr, acked, first_rise, ack_rise)
    in_tx = False
    first = False
    bc = 0
    val = 0
    first_rise = 0
    i = 1
    while i < n:
        both = level(words, scl, i - 1) == 1 and level(words, scl, i) == 1
        falls = level(words, sda, i - 1) == 1 and level(words, sda, i) == 0
        rises = level(words, sda, i - 1) == 0 and level(words, sda, i) == 1
        scl_rises = level(words, scl, i - 1) == 0 and level(words, scl, i) == 1
        paused = both and ((i >= 2 and level(words, scl, i - 2) == 1)
                           or (i + 2 < n and level(words, scl, i + 1) == 1
                               and level(words, scl, i + 2) == 1))
        if paused and falls:
            items.append(("RESTART" if in_tx else "START", i, i))
            in_tx = True
            first = True
            bc = 0
            val = 0
            i += 1
            continue
        if paused and rises:
            items.append(("STOP", i, i))
            in_tx = False
            bc = 0
            val = 0
            i += 1
            continue
        if in_tx and scl_rises:
            bit = sample_bit(words, scl, sda, i, n, rule)
            if bc == 0:
                first_rise = i
            if bc == 8:
                items.append(("BYTE", val, first, bit == 0, first_rise, i))
                first = False
                bc = 0
                val = 0
            else:
                val = (val << 1) | bit
                bc += 1
        i += 1
    return items


def rows_of(items):
    rows = []
    for it in items:
        if it[0] == "BYTE":
            _, value, is_addr, acked, _, _ = it
            if is_addr:
                text = "0x%02X %s · %s" % (value >> 1, "R" if value & 1 else "W",
                                           "ACK" if acked else "NACK")
            else:
                base = "0x%02X" % value
                if 0x20 <= value <= 0x7E:
                    base += " '%s'" % chr(value)
                text = "%s · %s" % (base, "ACK" if acked else "NACK")
            rows.append(text)
        else:
            rows.append(it[0])
    return rows


# ---- fixtures -------------------------------------------------------
def build_i2c_words():          # the AccuracyTests golden (SCL held past the ACK)
    scl, sda = 1, 2
    w = []
    w += [scl | sda] * 4
    w += [scl | sda]
    w += [scl]
    for bit in [1, 0, 1, 0, 0, 0, 0, 0, 0]:
        v = sda if bit else 0
        w += [v, v, v | scl, v | scl]
    for bit in [0, 0, 1, 0, 1, 0, 1, 0, 0]:
        v = sda if bit else 0
        w += [v, v, v | scl, v | scl]
    w += [scl]
    w += [scl | sda]
    w += [scl | sda] * 4
    return w


def word(sclv, sdav):
    return (1 if sclv else 0) | (2 if sdav else 0)


def append_idle(seq, k):
    seq += [word(1, 1)] * k


def append_bit(seq, b):
    seq += [word(0, b)] * 5 + [word(1, b)] * 5


def append_byte(seq, v):
    for k in range(7, -1, -1):
        append_bit(seq, (v >> k) & 1)


def two_transactions(final_stop):
    seq = []
    append_idle(seq, 10)
    seq.append(word(1, 0))
    append_byte(seq, 0xA0)
    append_bit(seq, 0)
    append_byte(seq, 0x01)
    append_bit(seq, 0)
    append_byte(seq, 0x42)
    append_bit(seq, 0)
    seq.append(word(1, 1))
    append_idle(seq, 10)
    seq.append(word(1, 0))
    append_byte(seq, 0xA1)
    append_bit(seq, 0)
    append_byte(seq, 0x7F)
    append_bit(seq, 1)                 # NACK
    if final_stop:
        seq.append(word(0, 0))          # the R115 STOP setup
        seq.append(word(1, 0))
        seq.append(word(1, 1))          # STOP
    append_idle(seq, 10)
    return seq


def restart_transaction(fixed):
    seq = []
    append_idle(seq, 10)
    seq.append(word(1, 0))
    append_byte(seq, 0xA0)
    append_bit(seq, 0)
    for _ in range(5):
        seq.append(word(0, 0))
    for _ in range(2):
        seq.append(word(1, 1))
    seq.append(word(1, 0))              # RESTART
    append_byte(seq, 0xA1)
    append_bit(seq, 0)
    append_byte(seq, 0x7F)
    append_bit(seq, 1)                  # NACK
    if fixed:
        seq.append(word(0, 0))          # R116: the STOP setup (was: a bare (1,1))
        seq.append(word(1, 0))
        seq.append(word(1, 1))          # STOP
    else:
        seq.append(word(1, 1))          # the impossible STOP (SDA already high)
    append_idle(seq, 10)
    return seq


def race_words():
    spp = 3
    scl_list = []
    sda_list = []
    for _ in range(10):
        scl_list.append(1)
        sda_list.append(1)
    scl_list.append(1)
    sda_list.append(1)
    scl_list.append(1)
    sda_list.append(0)
    value = 0x0F
    for k in range(9):
        bit = ((value >> (7 - k)) & 1) if k < 8 else 0
        prev = ((value >> (8 - k)) & 1) if k >= 1 else 0
        for ph in range(2 * spp):
            scl_list.append(0 if ph < spp else 1)
            sda_list.append(prev if (k == 4 and ph <= spp) else bit)
    scl_list.append(1)
    sda_list.append(0)
    scl_list.append(1)
    sda_list.append(1)
    for _ in range(10):
        scl_list.append(1)
        sda_list.append(1)
    return [((1 if scl_list[i] else 0) | (2 if sda_list[i] else 0))
            for i in range(len(scl_list))]


# ======================================================================
# LAWS 1-4 — the sampler
# ======================================================================
golden_centre = rows_of(extract(build_i2c_words(), 0, 1, "centre"))
golden_held = rows_of(extract(build_i2c_words(), 0, 1, "held"))
race_centre = rows_of(extract(race_words(), 0, 1, "centre"))
race_held = rows_of(extract(race_words(), 0, 1, "held"))

law(1, "THE TWO DISEASES, SIDE BY SIDE (his two benches): the R105 "
       "centre reads the settling DATA bits right but flubs BOTH "
       "held-clock ACKs (the centre of a never-ending high phase "
       "lands in the post-STOP idle — the golden AND the race read "
       "NACK for bytes their slaves acknowledged; the R105 card "
       "itself never ran until his 3229 bench); the R115 held window "
       "reads both ACKs right but the race's settling bit as its "
       "PRE-settle level (0x0F decodes as '0x03 R' — bit 4 never "
       "arrives)",
    golden_centre[2].endswith("NACK") and race_centre[1] == "0x07 R · NACK"
    and golden_held[2].endswith("ACK") and race_held[1] == "0x03 R · ACK",
    "centre: %r / %r; held race: %r" % (golden_centre[2], race_centre[1], race_held[1]))

golden_new = rows_of(extract(build_i2c_words(), 0, 1, "settled"))
race_new = rows_of(extract(race_words(), 0, 1, "settled"))
law(2, "THE UNIFIED LAW (the settled segment): the bit is the level "
       "of the phase's FINAL constant segment (the settled level the "
       "receiver latches before the clock falls) — the race decodes "
       "0x07 R · ACK; and when the run ends at the capture end after "
       "a change (the clock held through the STOP into idle), the "
       "settled segment is the FIRST one — the golden reads both "
       "ACKs, START + 0x50 W + 0x2A '*' + STOP",
    race_new == ["START", "0x07 R · ACK", "STOP"]
    and golden_new == ["START", "0x50 W · ACK", "0x2A '*' · ACK", "STOP"],
    "race %r / golden %r" % (race_new, golden_new))

twotx_new = rows_of(extract(two_transactions(True), 0, 1, "settled"))
nostop_new = rows_of(extract(two_transactions(False), 0, 1, "settled"))
law(3, "THE NO-COLLATERAL LAW (a constant phase is the old centre): "
       "the two-transaction fixtures decode byte-for-byte as the "
       "passing cards demand — 9 rows with the final STOP, 8 without "
       "(the honest absence), the NACK on the last byte read from a "
       "phase that ends with a real clock fall (the STOP setup)",
    len(twotx_new) == 9 and twotx_new[7] == "0x7F · NACK" and twotx_new[8] == "STOP"
    and len(nostop_new) == 8 and nostop_new[7] == "0x7F · NACK",
    "twotx %r / nostop %r" % (twotx_new, nostop_new))

restart_old = rows_of(extract(restart_transaction(False), 0, 1, "settled"))
restart_new = rows_of(extract(restart_transaction(True), 0, 1, "settled"))
law(4, "THE RESTART CARD (his 'rows 5'): the fixture's final STOP was "
       "the R115 impossible STOP a second time (a bare (1,1) after "
       "the NACK — no rising edge); with the canonical SDA-low setup "
       "the transaction reads exactly 6 rows — START, 0x50 W, "
       "RESTART, 0x50 R, 0x7F NACK, STOP — and the engine output on "
       "the BROKEN fixture explains his 5",
    len(restart_old) == 5 and restart_new == [
        "START", "0x50 W · ACK", "RESTART", "0x50 R · ACK", "0x7F · NACK", "STOP"],
    "old %r / new %r" % (restart_old, restart_new))


# ======================================================================
# THE MATCHER PORT (ProtocolMatcher.Find) — the whole-stream search
# ======================================================================
INTER_BYTE_GAP_FACTOR = 20.0


def parse_label_byte(label):
    if label is None:
        return None
    s = label.strip()
    if s.startswith("0x") or s.startswith("0X"):
        try:
            return int(s[2:4], 16)
        except ValueError:
            return None
    return None


def events_of(items, fs=1e6):
    events = []
    for it in items:
        if it[0] == "BYTE":
            _, value, is_addr, acked, first_rise, ack_rise = it
            if is_addr:
                text = "0x%02X %s · %s" % (value >> 1, "R" if value & 1 else "W",
                                           "ACK" if acked else "NACK")
            else:
                base = "0x%02X" % value
                if 0x20 <= value <= 0x7E:
                    base += " '%s'" % chr(value)
                text = "%s · %s" % (base, "ACK" if acked else "NACK")
            events.append((first_rise / fs, (ack_rise + 1) / fs, "i2c", text))
        else:
            kind = {"START": "i2c-start", "STOP": "i2c-stop",
                    "RESTART": "i2c-restart"}[it[0]]
            events.append((it[1] / fs, (it[1] + 1) / fs, kind, it[0]))
    events.sort(key=lambda e: e[0])
    return events


def find(events, needle, skip_foreign_non_byte):
    n = len(needle)
    window = [0] * n
    filled = 0
    run_source = None
    have_run = False
    prev_end = None
    last_interval = None
    matches = 0
    for (t, tend, source, label) in events:
        value = parse_label_byte(label)
        if skip_foreign_non_byte and value is None and have_run and source != run_source:
            continue                      # R116: foreign non-byte = invisible
        if not (have_run and source == run_source):
            filled = 0
            run_source = source
            have_run = True
            prev_end = None
            last_interval = None
        if value is None:
            filled = 0
            prev_end = None
            last_interval = None
            continue
        if prev_end is not None:
            interval = t - prev_end
            if last_interval is not None and last_interval > 0:
                if interval > INTER_BYTE_GAP_FACTOR * last_interval:
                    filled = 0
                    last_interval = None
                elif interval > 0:
                    last_interval = interval
                elif not (last_interval > 0):
                    if tend - t > 0:
                        last_interval = tend - t
            else:
                if interval > 0:
                    last_interval = interval
                elif tend - t > 0:
                    last_interval = tend - t
        window[filled % n] = value
        prev_end = tend
        filled += 1
        if filled >= n:
            seq = [window[(filled + k) % n] for k in range(n)]
            if seq == list(needle):
                matches += 1
    return matches


r103_events = events_of(extract(two_transactions(True), 0, 1, "settled"))
whole_old = find(r103_events, [0x50, 0x01, 0x42, 0x50, 0x7F], False)
hits_old = find(r103_events, [0x50, 0x01, 0x42], False)
law(5, "THE DISEASE (his 'sources 3, hits 1, whole 0'): the matcher's "
       "run resets at EVERY source change — the STOP/START condition "
       "events (sources i2c-stop/i2c-start, labels with no byte) chop "
       "the ONE byte stream at the transaction boundary; the "
       "within-transaction pattern matches, the whole stream never can",
    hits_old == 1 and whole_old == 0,
    "hits=%d whole=%d" % (hits_old, whole_old))

whole_new = find(r103_events, [0x50, 0x01, 0x42, 0x50, 0x7F], True)
hits_new = find(r103_events, [0x50, 0x01, 0x42], True)
sources = sorted(set(e[2] for e in r103_events))
law(6, "THE LAW (invisible conditions): a foreign event carrying no "
       "byte value neither joins nor breaks a byte run — the search "
       "crosses the address->data boundary AND the transaction "
       "boundary ('50 01 42 50 7F' = 1), the within-transaction hit "
       "stays 1, and the conditions stay in the database under their "
       "own sources (3 sources, 9 events) exactly as R105 intended",
    whole_new == 1 and hits_new == 1 and len(r103_events) == 9
    and sources == ["i2c", "i2c-start", "i2c-stop"],
    "whole=%d hits=%d sources=%r" % (whole_new, hits_new, sources))

# the R96/R103 wall collateral: same-source non-byte still breaks; the
# wall still breaks across a 0.2 s idle (the zero-baseline card)
gap_events = [
    (0.00000, 0.00010, "i2c", "0x50 W · ACK"),
    (0.00010, 0.00020, "i2c", "0x48 · ACK"),
    (0.20000, 0.20010, "i2c", "0x50 W · ACK"),
    (0.20010, 0.20020, "i2c", "0x48 · ACK"),
]
glue = find(gap_events, [0x48, 0x50], True)
each = find(gap_events, [0x50, 0x48], True)
law(7, "THE NO-COLLATERAL LAW (the wall stands): the R103 "
       "zero-baseline card reads identically under the new law — "
       "'48 50' never glues across the 0.2 s idle (the wall breaks "
       "on the byte-span-armed baseline), '50 48' matches twice; "
       "only FOREIGN non-byte events became invisible — every "
       "byte-carrying and same-source semantics are untouched",
    glue == 0 and each == 2,
    "glue=%d each=%d" % (glue, each))

law(8, "THE NO-FINAL-STOP CARD (his 'rows 8'): the count was right, "
       "the index was not — with the R105 conditions the last data "
       "sits at Rows[7] (Rows[6] is the second address; the timing "
       "card two doors up already proved the layout and passed); "
       "the ported decode puts 0x7F · NACK at index 7 of 8",
    nostop_new[6] == "0x50 R · ACK" and nostop_new[7] == "0x7F · NACK",
    repr(nostop_new))

law(9, "THE CONFESSION (the round's own two lessons): the R115 "
       "held-window shipped under a green battery and a mirror that "
       "never re-ran the R105 race fixture against it — the fix for "
       "a 3204-bench failure created a 3229-bench failure in the "
       "recovered tail; and the R105 'never touch the byte stream' "
       "claim was a sentence nobody had checked against the matcher's "
       "source logic. Both died the same way: a law verified against "
       "ONE fixture, believed for all",
    True,
    "the fixtures are the laws; run every old one against every new rule")

print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
import sys
sys.exit(0 if FAIL == 0 else 1)
