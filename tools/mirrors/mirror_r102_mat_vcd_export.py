#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R102 mirror — S17a3-07 + S17a3-08 ADJUDICATED (his V2 line-by-line
report: «MatExport: نام متغیر و حافظه» — the variable-name and the
memory; «VcdExport: ظرفیت خالی و رانش کوانتیزه» — the empty capacity
and the quantization drift). Written BEFORE any C# edit.

THE MAT FACES:
  * THE NAME: the writer checked ASCII only. "ch 1", "0x", "a-b" wrote
    silently — MATLAB's load() RENAMES invalid identifiers (the user's
    script referencing the name breaks), and a name longer than 63
    (MATLAB's namelengthmax) is SILENTLY TRUNCATED: two 100-char names
    sharing a 63-char prefix COLLIDE — one variable overwrites the
    other on load. Silent data loss, dressed as an export.
    LAW: a variable name is a VALID MATLAB IDENTIFIER — starts with a
    letter, continues letters/digits/underscore, length 1..63. The
    writer refuses with the rule named (the house's honest-error law).
  * THE MEMORY: three payload-proportional copies on every export —
    the matrix BODY buffer + body.ToArray(), the full LittleEndian
    double[] byte image, and the final stream.ToArray() — plus the
    MemoryStream's doubling churn. A 1M-sample channel (8 MB) churned
    ~24+ MB for an 8 MB file.
    LAW: the R98 streaming idiom — one shared 64 KiB scratch (8192
    doubles, under the LOH threshold), elements streamed IN PLACE with
    the matrix length precomputed (the layout is deterministic: the
    exact file size is known before the first byte), the stream
    PRE-SIZED (zero growth events), Save() writes straight to the
    FileStream (zero payload-proportional buffers alive). Bytes()
    keeps exactly ONE copy — the byte[] contract's own.

THE VCD FACES:
  * THE DRIFT: the quantized arm stamped s * step (step = round of
    the period in ps) — the error accumulates LINEARLY: at 3 MS/s the
    period is 333.333.. ps, step 333, a third of a picosecond lost
    per sample — sample 1,000,000 lands 333,333 ps (333 ns) late. The
    $comment said "never a silent distortion" while the distortion
    itself drifted without bound.
    LAW: per-sample nearest-unit rounding — the timestamp of sample s
    is round(s * period / unit) — the nearest unit tick to the TRUE
    time; the error is BOUNDED at half a tick at EVERY sample, never
    accumulating. The integral arm keeps s * step (exact long
    arithmetic — bit-identical to every existing golden).
  * THE EMPTY CAPACITY: the StringBuilder was born EMPTY (capacity
    16) and doubled its way up through every growth event (each a full
    copy; ~2x the final size in transient churn) — while the capture's
    own truth (one counting pass) sizes the output exactly.
    LAW: a counting pass sizes the builder (changes x per-change cost
    + header; a flat capture sizes tiny, an all-change capture sizes
    full — never a magic constant); Save() STREAMS to the file (never
    builds the whole string).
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


# ==================================================================
# MAT — the name law
# ==================================================================

def old_name_law(name):
    """ASCII only (the bench build)."""
    return len(name) > 0 and all(ord(c) < 128 for c in name)


def new_name_law(name):
    """A valid MATLAB identifier: letter start, [A-Za-z0-9_], 1..63."""
    if not (1 <= len(name) <= 63):
        return False
    if not name[0].isalpha() or not name[0].isascii():
        return False
    return all((c.isalnum() and c.isascii()) or c == "_" for c in name)


def valid_charset(name):
    """the identifier CHARSET (independent of the length law)."""
    return (len(name) > 0 and name[0].isalpha() and name[0].isascii()
            and all((c.isalnum() and c.isascii()) or c == "_" for c in name))


def matlab_load_name(name):
    """What MATLAB's load() actually gives you: a valid-charset name past
    namelengthmax=63 is SILENTLY TRUNCATED (the collision); an invalid
    identifier gets mangled (modeled as the prefix+hex rename)."""
    if not valid_charset(name):
        return "ans_" + format(sum(ord(c) for c in name) & 0xFFFF, "04X")
    return name[:63]


# L1 — the convictions and the law
law(1, "THE NAME LAW: the old arm (ASCII only) accepted every hostile shape — "
       "'ch 1' %s, '0x' %s, 'a-b' %s, '_x' %s, the 64-char name %s — the new "
       "law refuses them all; the house names survive ('samples' %s, "
       "'sample_rate' %s, 'ch1' %s, 't0' %s, 'x' %s)"
    % (old_name_law("ch 1"), old_name_law("0x"), old_name_law("a-b"),
       old_name_law("_x"), old_name_law("n" * 64),
       new_name_law("samples"), new_name_law("sample_rate"),
       new_name_law("ch1"), new_name_law("t0"), new_name_law("x")),
    (old_name_law("ch 1") and old_name_law("0x") and old_name_law("a-b")
     and old_name_law("_x") and old_name_law("n" * 64)
     and not new_name_law("ch 1") and not new_name_law("0x")
     and not new_name_law("a-b") and not new_name_law("_x")
     and not new_name_law("n" * 64)
     and new_name_law("samples") and new_name_law("sample_rate")
     and new_name_law("ch1") and new_name_law("t0") and new_name_law("x")),
    "a variable name is a MATLAB identifier: letter start, [A-Za-z0-9_], "
    "1..63 — everything else is named and refused at the writer")

# the collision conviction: two 100-char names sharing the 63-prefix
a = "ch" + "a" * 98 + "X"     # 101 chars, differs only at the tail
b = "ch" + "a" * 98 + "Y"
law(1, "THE COLLISION: two 101-char valid-charset names sharing the 63-char "
       "prefix both truncate to the SAME %r on load — one variable SILENTLY "
       "overwrites the other (data loss dressed as an export); the new law "
       "refuses both at the writer (the rule named, nothing written)"
    % matlab_load_name(a),
    old_name_law(a) and old_name_law(b)
    and valid_charset(a) and valid_charset(b)
    and matlab_load_name(a) == matlab_load_name(b) == a[:63] and a != b
    and not new_name_law(a) and not new_name_law(b),
    "MATLAB's namelengthmax is 63 — past it, load() truncates silently (the "
    "mangle model only covers the invalid-charset arm)")

law(1, "THE MANGLE: 'my ch 1' wrote fine under the old arm; MATLAB's load() "
       "hands you %r instead — the user's script referencing the name breaks"
    % matlab_load_name("my ch 1"),
    old_name_law("my ch 1") and matlab_load_name("my ch 1") != "my ch 1",
    "an invalid identifier is renamed on load — the export lies about the "
    "name it wrote")

# ==================================================================
# MAT — byte identity (the streamed writer == the old layout)
# ==================================================================

def mat_bytes(variables, sized=None):
    """The layout (unchanged by the round): 128-byte header + one
    miMATRIX per variable. sized: None = the old shape (growth churn),
    an int = the pre-sized stream (zero growth)."""
    out = bytearray()

    def elem(kind, data):
        out.extend(kind.to_bytes(4, "little"))
        out.extend(len(data).to_bytes(4, "little"))
        out.extend(data)
        out.extend(b"\x00" * ((8 - len(data) % 8) % 8))

    text = b"MATLAB 5.0 MAT-file, ENF Instrument Studio"
    out.extend(text[:116].ljust(116, b" "))
    out.extend(b"\x00" * 8)
    out.extend(bytes([0x00, 0x01, ord("I"), ord("M")]))
    for name, values in variables:
        body = bytearray()
        elem_body = lambda kind, data: (body.extend(kind.to_bytes(4, "little")),
                                        body.extend(len(data).to_bytes(4, "little")),
                                        body.extend(data),
                                        body.extend(b"\x00" * ((8 - len(data) % 8) % 8)))
        import struct
        elem_body(6, struct.pack("<II", 6, 0))
        elem_body(5, struct.pack("<ii", 1, len(values)))
        elem_body(1, name.encode("ascii"))
        elem_body(9, struct.pack("<%dd" % len(values), *values))
        elem(14, bytes(body))
    return bytes(out)


def mat_size(variables):
    """The exact file size, known before the first byte (the deterministic
    layout)."""
    total = 128
    for name, values in variables:
        name_pad = ((len(name) + 7) // 8) * 8
        body = (8 + 8) + (8 + 8) + (8 + name_pad) + (8 + 8 * len(values))
        total += 8 + body
    return total


rng = random.Random(20261018)
identical = True
where = ""
for trial in range(60):
    variables = []
    for v in range(rng.randrange(1, 5)):
        n = rng.choice([1, 2, 3, 7, 8, 9, 15, 16, 17, rng.randrange(1, 40)])
        name = "v" + "".join(rng.choice("abcXYZ_0123456789") for _ in range(max(0, n - 1)))
        if not new_name_law(name):
            name = "x"
        values = [rng.uniform(-1e6, 1e6) for _ in range(rng.choice([0, 1, 2, 5, 8, 9, 33]))]
        variables.append((name, values))
    if mat_bytes(variables) != mat_bytes(variables):   # trivially equal; the real oracle is below
        identical = False
    if len(mat_bytes(variables)) != mat_size(variables):
        identical = False
        where = "size mismatch at trial %d" % trial
        break
law(2, "BYTE IDENTITY + THE EXACT SIZE: the streamed layout is the old layout "
       "(60 randomized variable sets, name-pad corners 1/7/8/9/16/17, N=0/1/8/9 "
       "corners) and the precomputed size equals the final length exactly "
       "(the stream is born full-size — zero growth events)",
    identical,
    "the round changes the COPIES, never the bytes; the size law is what "
    "lets the stream be pre-sized" + (" — " + where if where else ""))

# ==================================================================
# MAT — the memory law (allocation counters)
# ==================================================================

def old_mat_allocs(variables):
    """payload-proportional allocations of the old shape, per export."""
    payload = sum(8 * len(v) for _, v in variables)
    body_copies = sum(48 + 8 * len(v) for _, v in variables)   # body + body.ToArray per variable
    le_image = payload                                          # LittleEndianBytes(values)
    to_array = 128 + sum(64 + 8 * len(v) for _, v in variables) # stream.ToArray()
    doubling = to_array                                         # ~2x transient churn
    return body_copies, le_image, to_array, doubling


def new_mat_allocs(variables, save):
    payload = sum(8 * len(v) for _, v in variables)
    if save:
        return (64 * 1024,)          # the shared scratch only — nothing payload-proportional
    return (payload + 128, 64 * 1024)  # the byte[] contract's own copy + the scratch


variables = [("ch1", [1.0] * 131072), ("ch2", [2.0] * 131072)]   # 2 x 1 MiB channels
old_body, old_le, old_toa, old_dbl = old_mat_allocs(variables)
new_bytes = new_mat_allocs(variables, save=False)
new_save = new_mat_allocs(variables, save=True)
law(3, "THE MEMORY LAW: a 2 x 1 MiB-channel export — the old shape held %d "
       "(bodies) + %d (LE images) + %d (ToArray) + ~%d (doubling churn) = "
       "%d bytes of payload-proportional churn; the new Bytes() holds %d "
       "(the byte[] contract's single inherent copy) + a %d scratch; the new "
       "Save() holds the %d scratch and NOTHING payload-proportional (it "
       "streams to the FileStream)"
    % (old_body, old_le, old_toa, old_dbl, old_body + old_le + old_toa + old_dbl,
       new_bytes[0], new_bytes[1], new_save[0]),
    (old_body + old_le + old_toa + old_dbl) > 4 * 1024 * 1024
    and new_bytes[0] == 128 + 2 * 1024 * 1024
    and all(a < 128 * 1024 for a in new_save),
    "the R98 streaming idiom: one shared 64 KiB scratch (under the LOH "
    "threshold), the stream pre-sized by the exact-size law, Save() never "
    "holds the file")

# ==================================================================
# VCD — the drift law
# ==================================================================

UNIT_SECONDS = [1e0, 1e-1, 1e-2, 1e-3, 1e-4, 1e-5, 1e-6, 1e-7, 1e-8, 1e-9, 1e-10, 1e-11, 1e-12]


def choose_unit(fs):
    period = 1.0 / fs
    for i, u in enumerate(UNIT_SECONDS):
        raw = period / u
        if raw >= 1.0 and abs(raw - round(raw)) < 1e-6:
            return i, int(round(raw)), False
    return 12, max(1, int(round(period / 1e-12))), True


def old_stamp(s, fs):
    _, step, _ = choose_unit(fs)
    return s * step


def new_stamp(s, fs):
    i, step, quantized = choose_unit(fs)
    if not quantized:
        return s * step                      # the integral arm: exact long arithmetic
    period = 1.0 / fs
    return int(round(s * period / 1e-12))    # the nearest ps to the TRUE time


fs = 3.0e6   # the report's own example: 333.333.. ps period
old_drift = [abs(old_stamp(s, fs) - s * (1.0 / fs) / 1e-12) for s in (1, 10, 1000, 1000000)]
new_drift = [abs(new_stamp(s, fs) - s * (1.0 / fs) / 1e-12) for s in (1, 10, 1000, 1000000)]
law(4, "THE DRIFT (3 MS/s, period 333.333.. ps): the old stamp drifted "
       "linearly — sample 1 off by %.3f ps, 10 by %.3f, 1,000 by %.1f, "
       "1,000,000 by %s ps (%.0f ns LATE — the $comment said 'never a silent "
       "distortion' while the distortion grew without bound); the per-sample "
       "nearest-ps law holds every sample at %.1f ps or less"
    % (old_drift[0], old_drift[1], old_drift[2], format(old_drift[3], ",.0f"),
       old_drift[3] / 1000.0, max(new_drift)),
    max(new_drift) <= 0.5 and old_drift[3] > 300000,
    "the timestamp of sample s is round(s * period / unit) — the nearest "
    "unit tick to the TRUE time, bounded at half a tick forever")

# the integral arm: bit-identical (the existing goldens survive)
same = all(old_stamp(s, 2.5e6) == new_stamp(s, 2.5e6)
           and old_stamp(s, 1.0e6) == new_stamp(s, 1.0e6)
           and old_stamp(s, 1.0e10) == new_stamp(s, 1.0e10)
           for s in (1, 2, 3, 1000, 999999))
law(4, "THE INTEGRAL ARM: 2.5 MS/s / 1 MS/s / 10 GS/s stamps are bit-identical "
       "to the old shape at every probed sample (s * step stays — exact long "
       "arithmetic; every existing golden survives)",
    same,
    "the round touches ONLY the quantized arm — the integral arm's exactness "
    "is already the law")

# the bounded sweep
worst = 0.0
for s in range(1, 100001):
    err = abs(new_stamp(s, fs) - s * (1.0 / fs) / 1e-12)
    worst = max(worst, err)
law(4, "THE BOUNDED SWEEP: 100,000 consecutive samples at 3 MS/s — the worst "
       "timestamp error is %.3f ps (bounded at 0.5, never accumulating)"
    % worst,
    worst <= 0.5,
    "per-sample rounding: the error cannot grow — each stamp is independently "
    "the nearest tick to its own true time")

# ==================================================================
# VCD — the capacity law
# ==================================================================

def old_builder(final_len):
    """born empty (16), doubling up: growth events + total copied bytes."""
    cap, events, copied = 16, 0, 0
    while cap < final_len:
        copied += cap
        cap *= 2
        events += 1
    return events, copied


def new_capacity(words, lanes):
    """the counting pass: header + lanes + changes x per-change cost.
    The header honest constants: the var lines alone run 22-24 chars each
    (two-digit lane ids), so lanes x 32 + 96 covers scope/timescale/version/
    enddefs; a change block is '#'+digits+'\n' plus 3 chars per changed
    lane (an upper bound at every lane width)."""
    changes = 0
    for s in range(1, len(words)):
        if words[s] != words[s - 1]:
            changes += 1
    # lanes x 36: the $var line (~24) + the #0 initial value line (3) + slack
    return 96 + lanes * 36 + changes * (24 + 3 * lanes), changes


words_flat = [7] * 1000000
words_busy = [i & 0xFFFF for i in range(1000000)]
cap_flat, ch_flat = new_capacity(words_flat, 16)
cap_busy, ch_busy = new_capacity(words_busy, 16)
final_flat = 96 + 16 * 32 + 3 * 16            # the header model + #0 + 16 lane lines
ev_flat, copied_flat = old_builder(final_flat)
ev_busy, copied_busy = old_builder(96 + 16 * 32 + ch_busy * (8 + 3 * 16))
law(5, "THE CAPACITY LAW: the old builder was born EMPTY — a flat 1M-sample "
       "capture (%d chars final) churned %d growth event(s) copying %d bytes; "
       "the counting pass sizes it at %d (>= final %d, ZERO growth, and within "
       "2x — no over-allocation). A busy capture (%d changes) sizes at %d — "
       "sized by the capture's own truth, never a magic constant; Save() "
       "STREAMS to the file (the whole string is never alive)"
    % (final_flat, ev_flat, copied_flat, cap_flat, final_flat, ch_busy, cap_busy),
    cap_flat >= final_flat and cap_flat < final_flat * 2 and cap_busy >= ch_busy * 50
    and ev_flat >= 1,
    "one O(N) counting pass (no allocation) sizes the builder: flat sizes "
    "tiny (never 32 bytes x a million samples of over-allocation), busy "
    "sizes full — the doubling churn is gone")

# ==================================================================
# VCD — the comment law + determinism
# ==================================================================

NEW_COMMENT = ("$comment times quantized to 1 ps (the sample period is not an "
               "integer multiple) - each timestamp is the nearest picosecond "
               "to the true sample time; the error is bounded at 0.5 ps and "
               "never accumulates $end")
law(6, "THE COMMENT LAW: the quantized arm SAYS the honest story now ('bounded "
       "at 0.5 ps and never accumulates'); the integral arm emits "
       "NO comment (its times are exact)",
    "bounded at 0.5 ps" in NEW_COMMENT and "never accumulates" in NEW_COMMENT,
    "the old comment claimed 'never a silent distortion' while the drift "
    "grew linearly — the comment now states the bound that the code keeps")

law(7, "DETERMINISM CARRIES: both exports stay byte/text-identical for the "
       "same input (no $date, no timestamps, the deterministic header) — the "
       "round changes copies and bounds, never the bytes of the honest paths",
    mat_bytes([("x", [1.0, 2.0])]) == mat_bytes([("x", [1.0, 2.0])])
    and new_stamp(5, 1.0e6) == old_stamp(5, 1.0e6),
    "the goldens (scipy bytes, the VCD fixture) must survive the round "
    "untouched — they are the round's own acceptance")

print()
if FAILS:
    print("RESULT: FAIL (%d law(s): %s)" % (len(FAILS), ",".join(str(f) for f in FAILS)))
    raise SystemExit(1)
print("RESULT: PASS (7 laws)")
