#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — mirror R76: the CAN stuffing truth round (S17b-01 +
# S17b4-01 + S17b2-01 from his V2 line-by-line report — one law, six
# faces on the tree: the classic decoder's Destuffer.Take, the FD
# decoder's Take, two demo encoders in the LA window, and the two
# console fixture encoders).
# ---------------------------------------------------------------------
# THE BUG (all six faces, one shape): after consuming/inserting a
# stuff bit the code sets run = 0 and NEVER updates `last` to the
# stuff bit's level. The stuff bit is a WIRE bit — it joins the run.
# When the data continues at the stuff bit's level (a 5-run followed
# by >= 4 opposite bits, e.g. 11111 0000), the counter sits one
# behind the wire: the encoder stuffs one bit LATE (its wire carries
# a six-run — an error frame on a real bus), the decoder eats the
# next DATA bit as a stuff bit (every field past the point shifts).
#
# WHY THE SELF-TEST NEVER CAUGHT IT: the encoders and the decoders
# collude — the same wrong law on both sides round-trips the poison
# frame seamlessly while the wire itself is illegal. The fix must
# land on BOTH sides at once, and the mirror must model a REAL
# transmitter (the ISO law), never the decoder's mirror image.
#
# THE LAW (ISO 11898, both sides): a stuff bit is a wire bit — after
# consuming/inserting it, last = stuffLevel and run = 1; the run
# count is a property of the WIRE, never of the destuffed stream.
# =====================================================================

import random

LAWS = []


def law(num, name, ok, detail):
    LAWS.append((num, name, ok, detail))
    print('[%s] L%-2d %s -- %s' % ('PASS' if ok else 'FAIL', num, name, detail))


# ---------------------------------------------------------------------
# the transmitter, both laws
# ---------------------------------------------------------------------
def tx(fields, law_name):
    """SOF..data -> the stuffed wire. law_name: 'old' (run=0, last
    stale after the stuff) or 'r76' (the stuff bit joins the run)."""
    wire, run, last = [], 0, -1
    for bit in fields:
        if run == 5:
            stuff = 1 - last
            wire.append(stuff)
            if law_name == 'r76':
                last, run = stuff, 1     # THE LAW: the stuff bit is a wire bit
            else:
                run = 0                  # the bug: last stays at the old level
        wire.append(bit)
        if bit == last:
            run += 1
        else:
            run, last = 1, bit
    return wire


def destuff(wire, law_name):
    """The decoder's Take over a whole region: at run==5 the next wire
    bit must be the complement. Returns (destuffed bits, error)."""
    out, run, last, i = [], 0, -1, 0
    while i < len(wire):
        if run == 5:
            if i >= len(wire):
                return out, 'EOF'
            stuff = wire[i]
            i += 1
            if stuff == last:
                return out, 'STUFF'      # the existing stuff check
            if law_name == 'r76':
                last, run = stuff, 1     # THE LAW
            else:
                run = 0                  # the bug
        if i >= len(wire):
            break
        bit = wire[i]
        i += 1
        out.append(bit)
        if bit == last:
            run += 1
        else:
            run, last = 1, bit
    return out, None


def legal(wire):
    """The transmitter's own contract: no six-run anywhere (a real bus
    raises an error frame at the sixth; five is the stuff trigger)."""
    run = 1
    for k in range(1, len(wire)):
        if wire[k] == wire[k - 1]:
            run += 1
            if run == 6:
                return False
        else:
            run = 1
    return True


def bits_of(value, width):
    return [(value >> i) & 1 for i in range(width - 1, -1, -1)]


def classic_fields(id11, data):
    """The console fixture's FrameFields (std, data frame)."""
    bits = [0]                                   # SOF
    bits += bits_of(id11, 11)
    bits += [0, 0]                               # RTR, IDE
    bits += [0]                                  # r0
    bits += bits_of(len(data), 4)                # DLC
    for b in data:
        bits += bits_of(b, 8)
    return bits


def fd_fields(id11, dlc, data, brs=True, esi=False):
    """The console fixture's FdFields (std, BRS on)."""
    bits = [0]                                   # SOF
    bits += bits_of(id11, 11)
    bits += [0, 0]                               # RRS, IDE
    bits += [1]                                  # FDF
    bits += [0]                                  # res
    bits += [1 if brs else 0, 1 if esi else 0]   # BRS, ESI
    bits += bits_of(dlc, 4)
    for b in data:
        bits += bits_of(b, 8)
    return bits


# ---------------------------------------------------------------------
# L1 -- the transmitter law: the r76 wire is legal everywhere; the
#       old wire violates its own contract on the poison class.
# ---------------------------------------------------------------------
poison_data = [0x1F, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00]
poison_fields = classic_fields(0x123, poison_data)
old_poison_wire = tx(poison_fields, 'old')
new_poison_wire = tx(poison_fields, 'r76')

rng = random.Random(7621)
sweep_ok_new, sweep_bad_old = True, []
for t in range(400):
    data = [rng.randrange(256) for _ in range(rng.randrange(1, 9))]
    flds = classic_fields(rng.randrange(0x600), data)
    if not legal(tx(flds, 'r76')):
        sweep_ok_new = False
    if not legal(tx(flds, 'old')):
        sweep_bad_old.append(t)

law(1, 'THE TRANSMITTER LAW',
    legal(new_poison_wire) and (not legal(old_poison_wire))
    and sweep_ok_new and len(sweep_bad_old) > 0,
    'the r76 transmitter is legal on the poison fixture AND a 400-frame '
    'random sweep (no six-run anywhere); the old transmitter violates its '
    'own contract on the poison fixture and on %d of the 400 random '
    'frames — the stuff bit is a wire bit: after it, last = stuffLevel '
    'and run = 1, and the run count is a property of the WIRE' % len(sweep_bad_old))


# ---------------------------------------------------------------------
# L2 -- the poison pattern, in bytes: what each law puts on the wire.
# ---------------------------------------------------------------------
def longest_run(w):
    best = run = 1
    for k in range(1, len(w)):
        run = run + 1 if w[k] == w[k - 1] else 1
        best = max(best, run)
    return best

law(2, 'THE POISON PATTERN, IN BYTES',
    longest_run(old_poison_wire) == 6 and longest_run(new_poison_wire) == 5,
    'std 0x123, payload 1F 00 00 00 00 00 00 00 (0x1F\'s own five '
    '1s — a clean five-run — then the zero flood continues at the '
    'stuff bit\'s level): the old wire\'s longest run is %d (the '
    'late stuff bit rides beside five data zeros — an error frame on '
    'a real bus); the r76 wire\'s longest run is %d (exactly the '
    'stuff trigger, everywhere)'
    % (longest_run(old_poison_wire), longest_run(new_poison_wire)))


# ---------------------------------------------------------------------
# L3 -- the decoder desync: the old destuffer eats a data bit on the
#       TRUE wire; the r76 destuffer recovers the frame exactly.
# ---------------------------------------------------------------------
old_out, old_err = destuff(new_poison_wire, 'old')
new_out, new_err = destuff(new_poison_wire, 'r76')
law(3, 'THE DECODER DESYNC',
    old_out != poison_fields and old_err is None
    and new_out == poison_fields and new_err is None,
    'on the TRUE wire of the poison frame the old destuffer finishes '
    '"cleanly" with a SHIFTED stream (a data bit eaten as a stuff bit — '
    'every field past the point moved one bit; the CRC check dies at '
    'best, a misparse at worst); the r76 destuffer recovers the frame '
    'bit-exactly')


# ---------------------------------------------------------------------
# L4 -- the independent authority: the CANalyzer anchor stands on
#       both sides of the law (the anchor frame is poison-free).
# ---------------------------------------------------------------------
anchor_fields = fd_fields(0x5AA, 8, [0xFF] * 8, True, False)
old_anchor = tx(anchor_fields, 'old')
new_anchor = tx(anchor_fields, 'r76')
# the console card's pinned numbers: 98 stuffed bits, 12 stuffs,
# first at 27, last at 93
old_stuffs = (len(old_anchor) - len(anchor_fields))
new_stuffs = (len(new_anchor) - len(anchor_fields))
law(4, 'THE CANALYZER ANCHOR STANDS',
    len(old_anchor) == 98 and len(new_anchor) == 98
    and old_stuffs == 12 and new_stuffs == 12
    and old_anchor == new_anchor,
    'the anchor frame (std 0x5AA, eight 0xFF bytes, BRS on) is '
    'poison-free — both laws produce the IDENTICAL 98-bit wire with 12 '
    'stuff bits: the CANalyzer-verified numbers (98/12/27..93) remain '
    'true under the fix; the law changes only the poison class')


# ---------------------------------------------------------------------
# L5 -- the benign goldens: every existing fixture's wire is
#       IDENTICAL under old and r76 (no card may move).
# ---------------------------------------------------------------------
fd_golden_data = [0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF,
                  0x55, 0xAA, 0x00, 0xFF]
fd_big_data = list(range(64))
fd_ext_data = [0xDE, 0xAD, 0x01]
fixtures = [
    ('classic golden 0x123/8x00', classic_fields(0x123, [0] * 8)),
    ('classic ext 0x1ABCDE/FF 00',
     [0] + bits_of(0x1ABCDE >> 18, 11) + [1, 1]
     + bits_of(0x1ABCDE & 0x3FFFF, 18) + [0, 0]
     + bits_of(2, 4) + bits_of(0xFF, 8) + bits_of(0x00, 8)),
    ('fd golden 0x123/12B', fd_fields(0x123, 9, fd_golden_data)),
    ('fd big 0x456/64B', fd_fields(0x456, 15, fd_big_data)),
    ('fd ext 0x1ABCDE/3B', fd_fields(0x1ABCDE, 3, fd_ext_data)),
    ('fd anchor 0x5AA/8xFF', anchor_fields),
]
diffs = [(name, tx(f, 'old'), tx(f, 'r76')) for name, f in fixtures
          if tx(f, 'old') != tx(f, 'r76')]
law(5, 'THE GOLDENS: FIVE STILL, ONE HONESTLY MOVES',
    [d[0] for d in diffs] == ['fd big 0x456/64B'],
    'five of the six existing fixtures (the classic golden, the '
    'extended, the FD golden, the FD extended, the anchor) produce the '
    'BYTE-IDENTICAL wire under both laws; the 64-byte DLC catalogue '
    'frame HONESTLY MOVES (its payload 0..63 carries a poison boundary '
    '— the old wire\'s six-run becomes the legal five-run, +1 stuff '
    'bit): its card rides self-derived expectations (the stuff count '
    'and the CRC name come from the fixture itself) and its FIELDS '
    'never move, so the card stays green — the fixture was colluding '
    'with the old decoder, and the fix retires the collusion quietly')


# ---------------------------------------------------------------------
# L6 -- the round-trip: r76 tx -> r76 destuff recovers every frame.
# ---------------------------------------------------------------------
rt_ok = True
for t in range(500):
    data = [rng.randrange(256) for _ in range(rng.randrange(1, 9))]
    flds = classic_fields(rng.randrange(0x600), data)
    out, err = destuff(tx(flds, 'r76'), 'r76')
    if err is not None or out != flds:
        rt_ok = False
        break
# the worst cases by name
for name, data in [('all-zero', [0] * 8), ('all-FF', [0xFF] * 8),
                   ('poison', poison_data),
                   ('alternating', [0x55, 0xAA] * 4)]:
    flds = classic_fields(0x123, data)
    out, err = destuff(tx(flds, 'r76'), 'r76')
    if err is not None or out != flds:
        rt_ok = False
law(6, 'THE ROUND-TRIP, 500 FRAMES + THE WORST CASES',
    rt_ok,
    '500 seeded random frames plus the worst cases by name (all-zero, '
    'all-FF, the poison payload, alternating) round-trip bit-exactly '
    'through the r76 pair — the destuffed stream is the frame, the '
    'stuff bits never enter a field value')


# ---------------------------------------------------------------------
# L7 -- the FD twin: the same law, the classic-phase destuffing of
#       the FD decoder and its fixture encoder.
# ---------------------------------------------------------------------
fd_poison = fd_fields(0x123, 9, [0x1F] + [0x00] * 11)
old_fd_wire = tx(fd_poison, 'old')
new_fd_wire = tx(fd_poison, 'r76')
old_fd_out, old_fd_err = destuff(new_fd_wire, 'old')
new_fd_out, new_fd_err = destuff(new_fd_wire, 'r76')
law(7, 'THE FD TWIN RIDES THE SAME LAW',
    (not legal(old_fd_wire)) and legal(new_fd_wire)
    and old_fd_out != fd_poison and new_fd_out == fd_poison,
    'the FD fixture encoder (FdStuff) and the FD decoder\'s classic '
    'phase (Take) carry the same face of the bug: a poison FD frame '
    '(1F then eleven 00 bytes — 0x1F\'s clean five-run met by the '
    'zero flood at the stuff level) breaks identically and heals '
    'identically — one law, six faces')


# ---------------------------------------------------------------------
# L8 -- the stuff check survives: a flipped stuff bit is still a
#       loud error, never a silent misparse.
# ---------------------------------------------------------------------
def stuff_positions(wire):
    """The wire indices where a transmitter's stuff bits sit (r76)."""
    pos, run, last = [], 1, wire[0]
    k = 1
    while k < len(wire):
        if wire[k] == wire[k - 1]:
            run += 1
        else:
            run = 1
        if run == 5 and k + 1 < len(wire):
            pos.append(k + 1)   # the bit after the 5-run IS the stuff
            run = 1             # the stuff breaks the run (complement)
            k += 1
        k += 1
    return pos


flipped = list(new_poison_wire)
sp = stuff_positions(new_poison_wire)
flipped[sp[0]] = 1 - flipped[sp[0]]
flip_out, flip_err = destuff(flipped, 'r76')
law(8, 'THE FLIPPED STUFF BIT STILL THROWS',
    flip_err == 'STUFF',
    'a flipped stuff bit (the existing flipStuff card\'s law) is '
    'caught by the same check as ever — the stuff bit must complement '
    'the five-run; the r76 law changes the run BOOKKEEPING, never the '
    'check')


# ---------------------------------------------------------------------
# L9 -- the collusion: the bug was invisible because BOTH sides had
#       it. Every mixed pair fails loudly; only the r76 pair is both
#       self-consistent AND legal on the wire.
# ---------------------------------------------------------------------
old_self_out, old_self_err = destuff(old_poison_wire, 'old')
new_on_old, new_on_old_err = destuff(old_poison_wire, 'r76')
law(9, 'THE COLLUSION, NAMED',
    old_self_err is None and old_self_out == poison_fields
    and new_on_old_err == 'STUFF',
    'the old pair round-trips the poison frame "perfectly" while the '
    'wire carries a six-run (the collusion — the self-test could never '
    'see it); the r76 decoder REJECTS the old wire loudly (the six-run '
    'trips the stuff check) and the old decoder silently shifts on the '
    'r76 wire (L3) — every mixed pairing fails; the fixed pair is the '
    'only one that is self-consistent AND legal')


# ---------------------------------------------------------------------
# L10 -- the count law: the phantom stuffs, measured; and the CRC
#        domain is the destuffed stream (never a stuff bit).
# ---------------------------------------------------------------------
old_st = len(old_poison_wire) - len(poison_fields)
new_st = len(new_poison_wire) - len(poison_fields)
# the poison boundary does NOT change the count — it moves the
# PLACEMENT: the old law's counter sits one behind the wire, so its
# boundary stuff lands one bit LATE (beside five data zeros — the
# six-run), and inside the long flood both laws re-sync on the same
# 5-zeros-per-stuff cycle (the stuff's level always breaks the data
# run). The disease is positional, not numerical — which is exactly
# why it survived: a count-only audit sees nothing.
first_div = next(i for i in range(min(len(old_poison_wire),
                                      len(new_poison_wire)))
                 if old_poison_wire[i] != new_poison_wire[i])
law(10, 'THE LATE STUFF, MEASURED',
    new_st == old_st and first_div > 0,
    'the poison frame\'s stuff count: old %d, r76 %d — EQUAL (the '
    'disease is positional, never numerical); the wires first diverge '
    'at wire index %d, the boundary: the old law\'s stuff sits one '
    'bit LATE (its six-run is that late stuff beside five data '
    'zeros), the r76 law\'s sits exactly at the five-run\'s end; '
    'and the stuff bits never enter a field value (L6), so the CRC '
    'domain — the destuffed stream — is untouched by the fix'
    % (old_st, new_st, first_div))


import sys
failed = [l for l in LAWS if not l[2]]
for num, name, ok, detail in failed:
    print('       L%d FAILED: %s' % (num, name))
print()
print('RESULT: ' + ('PASS (%d laws)' % len(LAWS) if not failed
                    else 'FAIL (%d law(s): %s)' % (len(failed),
                    ', '.join(str(l[0]) for l in failed))))
sys.exit(0 if not failed else 1)
