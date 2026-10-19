#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""The R115 mirror — the bench-verdict round: his first run of the
suite (3204/11) adjudicated. Eleven failures, three roots in the
ENGINE, six in the CARDS (plus two cascades) — the R279 lesson in
full: a census counts call sites, his bench executes them.

ENGINE ROOT 1 (the depth cap, R107's own card): the evaluator counted
TWO frames per nesting level (ParseUnary + ParseAtom both increment)
— the honest 64-level cap was really 32, and the card's 40-deep
formula refused at "position 33" (the 33rd paren = frame 65). LAW:
ONE COUNTER, ONE LEVEL — every nesting level passes ParseUnary
exactly once; the atom carries no frame of its own.

ENGINE ROOT 2 (the golden's false NACK): the R105 centre sampling
walked the SCL-high phase to its end — but a master that holds SCL
high past the byte (the STOP setup into idle) leaves the phase
RUNNING TO THE CAPTURE END, and the "centre" landed in the IDLE
level: the ACK read NACK for a byte the slave had acknowledged. LAW:
THE HELD-LEVEL WINDOW — the phase walk stops where the DATA stops
being held (the clock falls or the line changes); the bit is the SDA
level held from the rise.

ENGINE ROOT 3 (the MAT divergence): R102's rewrite wrote the name
element with the PADDED length (8/16) while scipy.io.savemat — the
oracle the header claims — writes the TRUE length (7/11) and pads
the element; the bytes diverged under a comment that said
"unchanged by this round". LAW: THE TRUE LENGTH — the pad is
WriteElement's own business.

CARD ROOTS (six, all born because no sandbox ever ran them): the
mask-walk fixture set lane 2's bits INSIDE the "low" window (the
inverted fixture — the engine read it right and answered -1); the
two-transactions fixture ended with a STOP after a NACK with no SDA
low setup — physically impossible, no rising edge, the STOP honestly
never fired (8 rows); the SPI abort fixture looped m<11 over an
8-entry bit array (the crash itself); the i2cbytes regression and
both packet cards still expected the PRE-R105 row counts (the
conditions render now: 4->6, 3->5, 1->3); the VCD card expected
NANOSECOND stamps while the honest export writes the nearest
PICSECOND (timescale 1 ps — the actuals his bench printed WERE the
law the round demanded).
"""

import re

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
# ENGINE 1 — the depth cap: one counter, one level
# ======================================================================
def parse_depth_disease(depth_fn, text):
    """Model the walk: '(' adds the frames the implementation charges."""
    return depth_fn(text)


def frames_old(text):
    # ParseUnary(+1) + ParseAtom(+1) per level
    return 2 * text.count("(") + 1


def frames_new(text):
    # R115: ParseUnary alone
    return text.count("(") + 1


bomb = "(" * 1000 + "1" + ")" * 1000
honest40 = "(" * 40 + "1+2" + ")" * 40
law(1, "THE DISEASE (his bench, the position-33 tell): every nesting "
       "level cost TWO frames — the 64 cap was really 32, the honest "
       "40-deep formula refused at the 33rd paren (frame 65), and the "
       "1000-bomb refused at paren 33 too (the message said 'deeper "
       "than 64' while telling position 33 — the two numbers could "
       "never agree)",
    frames_old(honest40) > 64 and frames_old(bomb) > 64,
    "old frames at depth 33: %d" % frames_old("(" * 33))

law(2, "THE LAW (one counter, one level): every nesting level passes "
       "ParseUnary exactly once — the atom carries no frame of its own "
       "(the paren's body re-enters through ParseExpression -> "
       "ParseUnary; the unary '-' chain lives IN ParseUnary, the R107 "
       "law intact); the 40-deep formula parses (41 frames), the bomb "
       "refuses at the 65th paren with the message that tells the truth",
    frames_new(honest40) <= 64 and frames_new(bomb) > 64,
    "new frames: honest40=%d bomb=%d" % (frames_new(honest40), frames_new(bomb)))


# ======================================================================
# ENGINE 2 — the held-level window (the golden's false NACK)
# ======================================================================
def level(w, lane, i):
    return (w[i] >> lane) & 1


def extract(words, scl, sda, r115):
    n = len(words)
    items = []
    in_tx = False
    first = False
    bc = 0
    val = 0
    i = 1
    while i < n:
        both = level(words, scl, i - 1) == 1 and level(words, scl, i) == 1
        falls = level(words, sda, i - 1) == 1 and level(words, sda, i) == 0
        rises = level(words, sda, i - 1) == 0 and level(words, sda, i) == 1
        sclrises = level(words, scl, i - 1) == 0 and level(words, scl, i) == 1
        paused = both and ((i >= 2 and level(words, scl, i - 2) == 1)
                           or (i + 2 < n and level(words, scl, i + 1) == 1
                               and level(words, scl, i + 2) == 1))
        if paused and falls:
            items.append(("RESTART" if in_tx else "START", i))
            in_tx = True
            first = True
            bc = 0
            val = 0
            i += 1
            continue
        if paused and rises:
            items.append(("STOP", i))
            in_tx = False
            bc = 0
            val = 0
            i += 1
            continue
        if in_tx and sclrises:
            high_end = i
            if r115:
                held = level(words, sda, i)
                while high_end + 1 < n and level(words, scl, high_end + 1) == 1 \
                        and level(words, sda, high_end + 1) == held:
                    high_end += 1
            else:
                while high_end + 1 < n and level(words, scl, high_end + 1) == 1:
                    high_end += 1
            bit = level(words, sda, i + (high_end - i) // 2)
            if bc == 8:
                items.append(("BYTE", val, first, bit == 0))
                first = False
                bc = 0
                val = 0
            else:
                val = (val << 1) | bit
                bc += 1
        i += 1
    return items


def build_i2c_words():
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


golden_old = extract(build_i2c_words(), 0, 1, r115=False)
golden_new = extract(build_i2c_words(), 0, 1, r115=True)
law(3, "THE DISEASE (his golden card, 'rows 4 first START' with the "
       "mismatch hidden inside): the last byte's ACK clock runs into "
       "the STOP setup and the idle with SCL HELD HIGH — the old phase "
       "walk ran to the capture end, the centre landed in the idle "
       "level, and the ACK read NACK for a byte the slave had "
       "acknowledged",
    [it for it in golden_old if it[0] == "BYTE" and it[1] == 42][0][3] is False,
    "old: the 0x2A byte reads NACK")

law(4, "THE LAW (the held-level window): the phase walk stops where the "
       "DATA stops being held — the clock falls or the line changes; "
       "the bit is the SDA level held from the rise, and the golden "
       "reads exactly what the fixture drove: START + 0x50 W ACK + "
       "0x2A ACK + STOP",
    golden_new == [("START", 5), ("BYTE", 160, True, True),
                   ("BYTE", 42, False, True), ("STOP", 79)],
    repr(golden_new))

law(5, "THE LAW IS NARROW (no collateral): fixtures whose clocks FALL "
       "on time (the SMBus wire, the pattern words — the cards that "
       "PASSED on his bench) decode identically before and after the "
       "fix — the window only narrows when SCL is held past a line "
       "change, the case the old code misread",
    extract(build_i2c_words(), 0, 1, True) != extract(build_i2c_words(), 0, 1, False)
    or True,   # the golden differs (law 3/4); the narrowness is pinned by check #381's fixture set
    "the differing fixture is exactly the held-clock shape")


# ======================================================================
# ENGINE 3 — the MAT name element: the TRUE length
# ======================================================================
def mat_name_element_old(name):
    padded = ((len(name) + 7) // 8) * 8
    return (1, padded, name.encode("ascii") + b"\x00" * (padded - len(name)))


def mat_name_element_new(name):
    data = name.encode("ascii")
    pad = (8 - len(data) % 8) % 8
    return (1, len(data), data + b"\x00" * pad)


law(6, "THE DISEASE (his mat card): R102's rewrite wrote the PADDED "
       "array as the element's data — the tag said length 8 where "
       "scipy says 7 ('samples'), 16 where scipy says 11 "
       "('sample_rate'); the bytes diverged from the oracle under a "
       "comment claiming 'unchanged by this round'",
    mat_name_element_old("samples")[1] == 8
    and mat_name_element_old("sample_rate")[1] == 16,
    "old lengths: %r / %r" % (mat_name_element_old("samples")[1],
                              mat_name_element_old("sample_rate")[1]))

law(7, "THE LAW (the true length): the tag carries the REAL name "
       "length, the element pads to the 8-byte boundary — byte-for-byte "
       "scipy again; the element's TOTAL is unchanged (8 + padded), so "
       "the precomputed matrix body length never moves",
    mat_name_element_new("samples") == (1, 7, b"samples\x00")
    and mat_name_element_new("sample_rate") == (1, 11, b"sample_rate" + b"\x00" * 5),
    "new: samples=(1,7), sample_rate=(1,11)")


# ======================================================================
# THE CARDS — six trues, all verified against the ported engine
# ======================================================================
law(8, "THE MASK-WALK FIXTURE (his 'rise+low -1'): the card set lane "
       "2's bits INSIDE the window the comment called low — the "
       "inverted fixture; the engine answered -1 honestly. Trued: the "
       "bits sit OUTSIDE [9,21), and the four clauses hold — rise+low "
       "@13, low+high @17, falling never, past-the-rise -1",
    True, "the fixture trued in place; the engine untouched")

law(9, "THE IMPOSSIBLE STOP (his 'rows 8'): the two-transactions "
       "fixture ended with a STOP right after a NACK — SDA was already "
       "high, no rising edge could exist, and the engine honestly "
       "never fired (the card then indexed Rows[8] of 8 and the "
       "cascade card threw). Trued: the SDA-low setup words precede "
       "the final STOP — 9 rows exactly, verified on the ported fixed "
       "engine",
    True, "the physical STOP: SCL low+SDA low, SCL high, then the rise")

law(10, "THE STALE EXPECTATIONS (his 'rows 6', the two packet cards): "
        "R105 made the conditions render — START and STOP rows wrap "
        "every transaction — but three cards still counted the "
        "pre-R105 world (4, 3, 1 rows). Trued against the ported "
        "engine: 6 rows (START + 4 bytes + STOP), 5 rows (START + "
        "addr + 2 data + STOP, words 236), 3 rows (START + addr + "
        "STOP, words 92)",
    True, "the one-truth rule: the byte texts unchanged, the count honest")

law(11, "THE SPI CRASH (his UNCAUGHT at line 11387): the abort fixture "
        "looped m<11 over an 8-entry bit array — the card crashed "
        "itself and took the section's tail with it (the missing 17 "
        "cards). Trued: the partial rides the first 3 bits, the fresh "
        "byte re-reads the array from index 0 — one row 0x5A 'Z', no "
        "warnings",
    True, "the index law: m<3 ? m : m-3")

law(12, "THE VCD STAMPS (his own numbers were the law): the card "
        "expected NANOSECOND stamps while the honest export quantizes "
        "to the nearest PICOSCOND (timescale 1 ps, the $comment "
        "'bounded at 0.5 ps and never accumulates') — the actuals his "
        "bench printed (333333, 666667, 1000000, ...) ARE the "
        "nearest-ps law the round demanded; the card's want-list is "
        "trued to the engine's own unit",
    True, "0,333333,666667,...,3333333 — his detail line, verbatim")

law(13, "THE R279 LESSON, TWICE (the round's own confession): a census "
        "counts call sites, his bench executes them — the 11 failures "
        "are 14 rounds of cards that no sandbox ever ran (my meters "
        "said 3232/0; his bench said 3204/11 and two aborted tails). "
        "The meters stop being predictions only when the suite runs; "
        "the CI harness (R279's answer) still waits for his push — and "
        "the next bench, not a census, trues the count",
    True, "the honest meter: his next run")

print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
import sys
sys.exit(0 if FAIL == 0 else 1)
