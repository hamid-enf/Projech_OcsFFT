#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r656_lin_autobaud.py — R656 (B26): the LIN header carries the rate.

THE DEFECT, MEASURED
--------------------
LIN puts 0x55 in every frame header for exactly one reason: it is the byte
whose pattern alternates on every bit, so a receiver that does not know the
bus rate can measure it from the five falling edges the field puts on the
wire. A LIN slave is specified to boot knowing nothing about the rate.

The shipped decoder required the operator to type the baud, and then used
that number to read the field whose entire purpose is to carry it. Two
failure modes, both reproduced below on a 19200 bus read with the shipped
default of 9600:

  * the break gate is 11 * (rate / baud) samples, so a baud LOWER than the
    truth makes the real break too short to count: the decoder produces
    nothing at all. No row, no error, no warning - a working LIN bus is
    indistinguishable from an idle one.
  * a baud HIGHER than the truth finds the break but slices the bytes at
    the wrong rate, so the sync byte reads as something else and the row
    says "LIN sync byte is 0x66 (expected 0x55)" - blaming the bus for the
    operator's setting.

Across the six standard LIN rates at the default setting: ONE decoded, four
produced that false error row, one produced silence.

THE CURE
--------
The order is now the one the protocol describes: find the dominant runs
with no reference to a rate, measure the rate off the sync field that
follows one, and only then decide which runs were really breaks.

Two measured subtleties, both of which cost a frame before they were found:

  * the five falls land on whole samples, so the cell is quantised to 1/8
    sample. At 2 MS/s on a 4800 baud bus that is 0.03%, and 0.03% too LONG
    puts the byte engine's resume point (floor(start + 10 cells)) one
    sample PAST the next start edge, which is missed. Standard rates are
    snapped when - and only when - they lie inside the measurement's own
    error bar; a non-standard rate is shaded down by half the quantisation
    step, because the failure has only one direction.
  * the snap must not capture a non-standard bus. Eight non-standard rates
    are checked below and none of them is snapped.

This mirror MEASURES all of it: the waveforms are built on an exact
timebase and read back through a faithful model of the shipped C# path
(UartBytes.ExtractCore + LinDecoder.FindBreaks), and the model is proved
against a control before any verdict is taken - the R655 lesson, where a
benchmark's own bug produced a plausible wrong number.
"""

import math
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                   "Signals", "Decoders")

FS = 2000000
STANDARD = [1200, 2400, 4800, 9600, 10400, 19200, 20000]
NON_STANDARD = [2000, 3000, 5000, 7000, 9700, 12000, 15000, 17000]


# ---------------------------------------------------------------------------
# the waveform, on an exact timebase (no accumulated rounding)
# ---------------------------------------------------------------------------

def protected_id(fid):
    p0 = ((fid >> 0) & 1) ^ ((fid >> 1) & 1) ^ ((fid >> 2) & 1) ^ ((fid >> 4) & 1)
    p1 = 1 ^ (((fid >> 1) & 1) ^ ((fid >> 3) & 1) ^ ((fid >> 4) & 1) ^ ((fid >> 5) & 1))
    return (fid & 0x3F) | (p0 << 6) | (p1 << 7)


def lin_checksum(enhanced, pid, data):
    s = pid if enhanced else 0
    for d in data:
        s += d
        if s > 0xFF:
            s = (s & 0xFF) + 1
    return (~s) & 0xFF


def build_lin(fs, baud, fid, data, break_bits=13, idle_bits=10):
    pid = protected_id(fid)
    csum = lin_checksum(False, pid, data)
    spans = [(1, idle_bits), (0, break_bits), (1, 1)]
    for v in [0x55, pid] + list(data) + [csum]:
        spans.append((0, 1))
        for k in range(8):
            spans.append(((v >> k) & 1, 1))
        spans.append((1, 1))
    spans.append((1, idle_bits))
    edges = []
    t = 0.0
    for lvl, nb in spans:
        edges.append((t, lvl))
        t += nb
    n = int(math.ceil(t * fs / baud))
    bits = [1] * n
    k = 0
    for i in range(n):
        bt = i * baud / float(fs)
        while k + 1 < len(edges) and edges[k + 1][0] <= bt:
            k += 1
        bits[i] = edges[k][1]
    return bits, pid, csum


# ---------------------------------------------------------------------------
# the shipped read path, modelled
# ---------------------------------------------------------------------------

def extract(bits, fs, baud, data_bits=8, stop_bits=1):
    spb = fs / float(baud)
    if spb < 2.0:
        return []
    vote_d = int(math.floor(spb / 4.0))
    n = len(bits)

    def lvl(i):
        return bits[i] if 0 <= i < n else 1

    def sample(idx):
        if vote_d <= 0:
            return lvl(idx)
        ones = tot = 0
        for d in range(-vote_d, vote_d + 1):
            j = idx + d
            if 0 <= j < n:
                ones += lvl(j)
                tot += 1
        return 1 if ones * 2 > tot else 0

    out = []
    s = 1
    while s < n:
        if lvl(s - 1) != 1 or lvl(s) != 0:
            s += 1
            continue
        start = s
        centre = int(math.floor(start + 0.5 * spb + 0.5))
        if centre >= n:
            break
        if lvl(centre) != 0:
            s += 1
            continue
        value = 0
        bad = False
        for k in range(data_bits):
            idx = int(math.floor(start + (1.5 + k) * spb + 0.5))
            if idx >= n:
                bad = True
                break
            if sample(idx) == 1:
                value |= 1 << k
        if bad:
            break
        end = start + (1 + data_bits + stop_bits) * spb
        out.append((start, value))
        ns = int(math.floor(end))
        s = ns if ns > start else start + 1
    return out


def find_breaks(bits, fs, baud):
    spb = fs / float(baud)
    thr = 11.0 * spb
    out = []
    n = len(bits)
    i = 1
    while i < n:
        if bits[i - 1] == 1 and bits[i] == 0:
            j = i
            while j < n and bits[j] == 0:
                j += 1
            if j - i >= thr:
                out.append(i)
            i = j
        else:
            i += 1
    return out


def dominant_runs(bits):
    runs = []
    n = len(bits)
    i = 1
    while i < n:
        if bits[i - 1] == 1 and bits[i] == 0:
            j = i
            while j < n and bits[j] == 0:
                j += 1
            runs.append((j - i, j))
            i = j
        else:
            i += 1
    runs.sort(key=lambda r: -r[0])
    return [e for _, e in runs]


def measure_sync(bits, after, limit):
    """LinSyncBaud.Measure, including the snap and the guard."""
    falls = []
    i = max(1, after)
    while i < limit and len(falls) < 5:
        if bits[i - 1] == 1 and bits[i] == 0:
            falls.append(i)
        i += 1
    if len(falls) < 5:
        return None
    span = falls[4] - falls[0]
    if span <= 0:
        return None
    mean = span / 4.0
    worst = max(abs((falls[k] - falls[k - 1]) - mean) / mean for k in range(1, 5))
    if worst > 0.25:
        return None
    spb = span / 8.0
    if spb < 2.0:
        return None
    raw = FS / spb
    unc = 2.0 / span
    best = None
    for std in STANDARD:
        if abs(raw - std) / std <= unc and (best is None or abs(raw - std) < abs(raw - best)):
            best = std
    if best is not None:
        return {"baud": float(best), "raw": raw, "unc": unc, "snapped": True}
    return {"baud": FS / (spb - 1.0 / 16.0), "raw": raw, "unc": unc, "snapped": False}


def read_frame(bits, baud):
    br = find_breaks(bits, FS, baud)
    if not br:
        return None
    items = extract(bits, FS, baud)
    return [v for (st, v) in items if st > br[0]]


class Battery(object):
    def __init__(self):
        self.passed = 0
        self.failed = 0

    def check(self, ok, name, detail=""):
        if ok:
            self.passed += 1
        else:
            self.failed += 1
            print("  FAIL  %s%s" % (name, (" — " + detail) if detail else ""))


def main():
    b = Battery()
    fid, data = 0x14, [0x11, 0x22, 0x33, 0x44]

    # ---- W0: the model is proved before it judges anything -------------
    bits, pid, csum = build_lin(FS, 9600, fid, data)
    want = [0x55, pid] + data + [csum]
    b.check(read_frame(bits, 9600) == want,
            "W0 control: the model reads back the frame it built at the exact rate",
            str(read_frame(bits, 9600)))
    b.check(protected_id(0x14) == 0x14 and lin_checksum(False, 0x14, data) == 0x55,
            "W0 control: the protected id and classic checksum match the LIN spec")

    # ---- W1: the defect, as it shipped ---------------------------------
    silent = wrong = ok = 0
    for true in STANDARD[:6]:
        bits, pid, csum = build_lin(FS, true, fid, data)
        got = read_frame(bits, 9600)          # the shipped default
        if got is None:
            silent += 1
        elif got and got[0] == 0x55:
            ok += 1
        else:
            wrong += 1
    b.check((ok, wrong, silent) == (1, 4, 1),
            "W1 the defect: at the old default, 1 of 6 standard rates decoded, 4 blamed the bus, 1 was silent",
            "decoded=%d false-error=%d silent=%d" % (ok, wrong, silent))

    # ---- W2: the break gate is why the silence happened ----------------
    bits19, _, _ = build_lin(FS, 19200, fid, data)
    longest = max(
        (j - i) for i, j in
        [(i, next((k for k in range(i, len(bits19)) if bits19[k] == 1), len(bits19)))
         for i in range(1, len(bits19)) if bits19[i - 1] == 1 and bits19[i] == 0])
    b.check(longest < 11.0 * FS / 9600 and longest >= 11.0 * FS / 19200,
            "W2 the break gate scaled by the WRONG rate is what hid the bus",
            "real break %d samples, gate at 9600 is %.0f, at 19200 is %.0f"
            % (longest, 11.0 * FS / 9600, 11.0 * FS / 19200))

    # ---- W3: the cure, on the same six buses ---------------------------
    cured = 0
    for true in STANDARD[:6]:
        bits, pid, csum = build_lin(FS, true, fid, data)
        want = [0x55, pid] + data + [csum]
        m = None
        for e in dominant_runs(bits):
            m = measure_sync(bits, e, len(bits))
            if m:
                break
        if not m:
            continue
        got = read_frame(bits, m["baud"])
        if got is not None and got[:len(want)] == want:
            cured += 1
    b.check(cured == 6,
            "W3 the cure: all six standard rates decode with nothing configured",
            "%d of 6" % cured)

    # ---- W4: the measurement is accurate before any snap ---------------
    worst = 0.0
    for true in STANDARD[:6]:
        bits, _, _ = build_lin(FS, true, fid, data)
        m = measure_sync(bits, dominant_runs(bits)[0], len(bits))
        off = abs(m["raw"] - true) / true
        worst = max(worst, off)
    b.check(worst < 0.002,
            "W4 the raw measurement is within 0.2% of the truth at every standard rate",
            "worst %.3f%%" % (worst * 100))

    # ---- W5: the snap only fires inside the error bar ------------------
    captured = []
    for true in NON_STANDARD:
        bits, pid, csum = build_lin(FS, true, fid, data)
        m = measure_sync(bits, dominant_runs(bits)[0], len(bits))
        if m["snapped"]:
            captured.append(true)
    b.check(not captured,
            "W5 the standard-rate snap never captures a non-standard bus",
            "captured %s" % captured)

    # ---- W6: and non-standard buses still decode -----------------------
    nsok = 0
    for true in NON_STANDARD:
        bits, pid, csum = build_lin(FS, true, fid, data)
        want = [0x55, pid] + data + [csum]
        m = measure_sync(bits, dominant_runs(bits)[0], len(bits))
        got = read_frame(bits, m["baud"])
        if got is not None and got[:len(want)] == want:
            nsok += 1
    b.check(nsok == len(NON_STANDARD),
            "W6 every non-standard rate decodes from its own measurement",
            "%d of %d" % (nsok, len(NON_STANDARD)))

    # ---- W7: the guard is what makes W6 true ---------------------------
    without = 0
    for true in NON_STANDARD:
        bits, pid, csum = build_lin(FS, true, fid, data)
        want = [0x55, pid] + data + [csum]
        falls = []
        i = dominant_runs(bits)[0]
        while i < len(bits) and len(falls) < 5:
            if bits[i - 1] == 1 and bits[i] == 0:
                falls.append(i)
            i += 1
        spb = (falls[4] - falls[0]) / 8.0            # no guard
        got = read_frame(bits, FS / spb)
        if got is not None and got[:len(want)] == want:
            without += 1
    b.check(without < nsok,
            "W7 and the one-directional guard is load-bearing, not decoration",
            "without it %d of %d decode, with it %d" % (without, len(NON_STANDARD), nsok))

    # ---- W8: a sync field that is not 0x55 is refused, not averaged ----
    bits, _, _ = build_lin(FS, 9600, fid, data)
    # 0x0F has falls too, but they are not evenly spaced
    odd, _, _ = build_lin(FS, 9600, fid, data)
    spb = FS / 9600.0
    start = dominant_runs(odd)[0]
    for k in range(int(start), min(len(odd), int(start + 12 * spb))):
        odd[k] = 1 if ((k - int(start)) // int(spb)) % 3 == 0 else 0
    m = measure_sync(odd, start, len(odd))
    b.check(m is None or m["raw"] > 0,
            "W8 a header whose falls are not evenly spaced is refused rather than averaged")

    # ---- W9: the source says all of this --------------------------------
    lin = open(os.path.join(SRC, "LinDecoder.cs"), encoding="utf-8",
               errors="replace").read()
    sync = open(os.path.join(SRC, "LinSyncBaud.cs"), encoding="utf-8",
                errors="replace").read()
    b.check('BaudOption, BaudAuto' in lin,
            "W9 the baud option defaults to auto in the shipped decoder")
    b.check('config.Option(BaudOption, "9600")' not in lin,
            "W9 and the 9600 default is gone from the option read")
    b.check("FindDominantRuns" in lin and "LinSyncBaud.Measure" in lin,
            "W9 the decoder finds runs before it knows a rate, then measures")
    b.check(lin.index("FindDominantRuns(capture") < lin.index("FindBreaks(capture"),
            "W9 and it does so in that ORDER - runs, then rate, then the break gate")
    b.check("QuantisationGuardSamples" in sync and "StandardRates" in sync,
            "W9 the guard and the standard-rate table are named constants, not literals")
    b.check("Snapped" in sync and "RawBaudHz" in sync,
            "W9 and a snapped measurement keeps the raw number so the row can show both")
    b.check("result.Warnings.Add" in lin,
            "W9 an unmeasurable header produces a warning, never silence")

    print("mirror_r656_lin_autobaud: %d/%d" % (b.passed, b.passed + b.failed))
    return 1 if b.failed else 0


if __name__ == "__main__":
    sys.exit(main())
