#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282z — THE FIRST-EDGE FIX ROUND. His console caught the R282x
port's one structural hole (2859/1: the R241 gap golden read 12.5 Hz for
a true 50):

  THE ROOT: every edge law before the asymmetric port armed IMPLICITLY
  (_aboveBand/_aboveMid rested "not above" = the next rise stamps), so a
  run born on a LOW phase stamped its FIRST rise the moment the
  reference span opened. The whole first low phase has refMin == refMax —
  the edge guard is CLOSED there, so the R282x port's EXPLICIT _upArmed
  could never have fired; at the first high sample the arm test sees a
  HIGH sample and fails. Every run's first up-crossing was lost:
  invisible in the long-stream goldens (the 64-crossing ring evicts it;
  the five R282x sims all passed) and fatal in the three-crossing gap
  golden — the within-window span never existed, the 4000-sample gap
  decided the median (12.5 Hz).

  THE LAW: the UP detector rests ARMED (_upArmed = true at construction,
  at Reset and at the rebuild — the R276 "re-arm" semantics). A born-low
  run stamps its first rise; a born-high run stamps sample 0 as its
  born-high marker (the old laws' own behavior); everything after the
  first stamp is bit-identical to the R282x law.

  THE EVIDENCE (this mirror RUNS the twin, pure stdlib — the house rule):
  fd flips 12.5 -> 50.0000 EXACT; every other golden (fc, the bit-exact
  noisy 50, square/asym duty at 1e-4, sine, the R282w composite, the
  ramped startup, DC) is BIT-IDENTICAL between the two inits; the
  chunk-independence law holds.
"""
import math
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

CHECKS = []


def check(name, ok, detail=""):
    CHECKS.append((bool(ok), name, detail))


def read(path):
    b = open(path, "rb").read()
    if b.startswith(b"\xef\xbb\xbf"):
        b = b[3:]
    return b.decode("utf-8", errors="replace")


# ------------------------------------------------------------------
# the bit-exact .NET Random + Box-Muller replication (verify_freq_round6's
# own law: the console's noisy golden is reproducible offline)
# ------------------------------------------------------------------
MBIG = 2147483647


class NetRandom(object):
    def __init__(self, seed):
        MSEED = 161803398
        self.sa = [0] * 56
        sub = 2147483647 if seed == -2147483648 else abs(seed)
        mj = MSEED - sub
        self.sa[55] = mj
        mk = 1
        for i in range(1, 55):
            ii = (21 * i) % 55
            self.sa[ii] = mk
            mk = mj - mk
            if mk < 0:
                mk += MBIG
            mj = self.sa[ii]
        for _k in range(1, 5):
            for i in range(1, 56):
                self.sa[i] -= self.sa[1 + (i + 30) % 55]
                if self.sa[i] < 0:
                    self.sa[i] += MBIG
        self.inext = 0
        self.inextp = 21

    def _internal(self):
        self.inext += 1
        if self.inext >= 56:
            self.inext = 1
        self.inextp += 1
        if self.inextp >= 56:
            self.inextp = 1
        ret = self.sa[self.inext] - self.sa[self.inextp]
        if ret == MBIG:
            ret -= 1
        if ret < 0:
            ret += MBIG
        self.sa[self.inext] = ret
        return ret

    def next_double(self):
        return self._internal() * (1.0 / MBIG)


class Gaussian(object):
    def __init__(self, rng):
        self.rng = rng
        self.pending = False
        self.spare = 0.0

    def next(self):
        if self.pending:
            self.pending = False
            return self.spare
        while True:
            u1 = 2.0 * self.rng.next_double() - 1.0
            u2 = 2.0 * self.rng.next_double() - 1.0
            s = u1 * u1 + u2 * u2
            if 0 < s < 1:
                break
        factor = math.sqrt(-2.0 * math.log(s) / s)
        self.spare = u2 * factor
        self.pending = True
        return u1 * factor


def noisy_50hz(n, fs, rms, seed):
    rng = NetRandom(seed)
    g = Gaussian(rng)
    out = []
    for i in range(n):
        out.append(math.sin(2.0 * math.pi * 50.0 * i / fs) + g.next() * rms)
    return out


def pwm(fs, f, duty, n):
    return [1.0 if ((i * f / fs) - math.floor(i * f / fs)) < duty else 0.0
            for i in range(n)]


def sine(fs, f, a, n):
    return [a * math.sin(2 * math.pi * f * i / fs) for i in range(n)]


def comp(fs, n):
    return [math.sin(2 * math.pi * 1000 * i / fs)
            + 0.2 * math.sin(2 * math.pi * 2000 * i / fs) for i in range(n)]


def ramped(n):
    w = []
    for i in range(n):
        v = 2.3 if (i % 100) < 50 else -2.3
        if i < 800:
            v = -3.0 + 5.3 * i / 800.0
        w.append(v)
    return w


class RM(object):
    """The current asymmetric-law twin (R282x stamps/arms), arm-init switchable."""
    RING = 64

    def __init__(self, armed_at_rest):
        self.refMin = self.refMax = None
        self.upArmed = armed_at_rest
        self.downArmed = False
        self.absIndex = 0
        self.windowSerial = 0
        self.crossings = []
        self.crossWin = []
        self.downs = []
        self.samplesSinceUp = 0

    def add_window(self, samples, start):
        self.windowSerial += 1
        if start > self.absIndex:
            self.absIndex = start
        for s in samples:
            self.add_sample(s)

    def add(self, samples):
        for s in samples:
            self.add_sample(s)

    def add_sample(self, sample):
        self.samplesSinceUp += 1
        if self.refMin is None:
            self.refMin = self.refMax = sample
        else:
            if sample < self.refMin:
                self.refMin = sample
            if sample > self.refMax:
                self.refMax = sample
        mid = 0.5 * (self.refMin + self.refMax)
        if self.refMax > self.refMin:
            band = 0.05 * (self.refMax - self.refMin)
            if not self.upArmed:
                if sample < mid:
                    self.upArmed = True
            elif sample >= mid + band:
                self.upArmed = False
                self.samplesSinceUp = 0
                self.crossings.append(self.absIndex)
                self.crossWin.append(self.windowSerial)
                if len(self.crossings) > self.RING:
                    del self.crossings[0]
                    del self.crossWin[0]
            if not self.downArmed:
                if sample > mid:
                    self.downArmed = True
            elif sample <= mid - band:
                self.downArmed = False
                self.downs.append(self.absIndex)
                if len(self.downs) > self.RING:
                    del self.downs[0]
        self.absIndex += 1

    def median_up(self):
        st, wn = self.crossings, self.crossWin
        if len(st) < 2:
            return 0.0
        inw = [b - a for i, (a, b) in enumerate(zip(st, st[1:]))
               if wn[i] == wn[i + 1] and b > a]
        alll = [b - a for a, b in zip(st, st[1:]) if b > a]
        for arr in (inw, alll):
            if arr:
                arr = sorted(arr)
                return arr[len(arr) // 2] if len(arr) % 2 == 1 \
                    else 0.5 * (arr[len(arr) // 2 - 1] + arr[len(arr) // 2])
        return 0.0

    def freq(self, fs):
        med = self.median_up()
        if med <= 0:
            return 0.0
        if self.samplesSinceUp > 3.0 * med:
            return 0.0
        return fs / med

    def duty(self):
        st, dn = self.crossings, self.downs
        if self.refMax == self.refMin:
            return 1.0
        if len(st) < 2 or len(dn) < 1:
            return 0.0
        live = self.median_up()
        if live > 0 and self.samplesSinceUp > 3.0 * live:
            return 0.0
        duties = []
        dc = 0
        for k in range(len(st) - 1):
            up, nxt = st[k], st[k + 1]
            while dc < len(dn) and dn[dc] <= up:
                dc += 1
            if dc >= len(dn):
                break
            d = dn[dc]
            if d < nxt and nxt > up:
                duties.append((d - up) / (nxt - up))
        if not duties:
            return 0.0
        duties.sort()
        return duties[len(duties) // 2] if len(duties) % 2 == 1 \
            else 0.5 * (duties[len(duties) // 2 - 1] + duties[len(duties) // 2])


def fx_fd(rm):
    rm.add_window([-1.0] * 500 + [1.0] * 500 + [-1.0] * 500 + [1.0] * 500, 0)
    rm.add_window([-1.0] * 500 + [1.0] * 500, 5000)


def fx_fc(rm):
    rm.add_window([-1.0] * 500 + [1.0] * 500, 0)
    rm.add_window([-1.0] * 426 + [1.0] * 574, 1074)
    rm.add_window([-1.0] * 352 + [1.0] * 648, 2148)


def main():
    rm_src = read(os.path.join(SRC, "OcsFFT.Core", "Signals",
                               "RunningMeasurements.cs"))

    # ---- A. the armed-at-rest law, at all three sites ----
    ok_a1 = "private bool _upArmed = true;" in rm_src \
        and "private bool _downArmed;" in rm_src
    check("A1: the UP detector rests ARMED (_upArmed = true at the field) "
          "while the DOWN detector does not (a down stamps only after an "
          "up stamp armed it — the old laws' own asymmetry)",
          ok_a1)

    # four sites: the field init, Reset(), RebuildEdgeReference() and the
    # arm step inside AddSample itself
    ok_a2 = rm_src.count("_upArmed = true;") == 4 \
        and "_upArmed = true;    // R282z: armed-at-rest" in rm_src \
        and "_upArmed = true;    // R282z: \"re-arm\" = ready to stamp the next rise" in rm_src
    check("A2: all three rebirths re-arm — the field, Reset() and "
          "RebuildEdgeReference() (the R276 rebuild's own word: re-arm = "
          "ready to stamp the next rise); the fourth site is the arm step "
          "inside AddSample",
          ok_a2)

    ok_a3 = "R282z" in rm_src and "rests ARMED" in rm_src
    check("A3: the law's own comment stands at the field (the first-edge "
          "hole, the born-high marker, the bit-identical tail)",
          ok_a3)

    # the R282x asymmetric rails themselves are UNCHANGED (regression pin)
    ok_a4 = ("if (sample < mid) _upArmed = true;" in rm_src
             and "else if (sample >= mid + band)" in rm_src
             and "else if (sample <= mid - band)" in rm_src)
    check("A4: the asymmetric rails stand untouched — arm at mid, stamp at "
          "mid+band (the noisy and the composite benches ride on them; "
          "only the REST state changed)",
          ok_a4)

    # ---- B. the computed evidence: the twin over the console goldens ----
    noisy = noisy_50hz(1000000, 1000000, 0.015, 1)
    cases = [
        ("fd", fx_fd, 50000.0),
        ("fc", fx_fc, 50000.0),
        ("noisy-50 (bit-exact)", lambda rm: rm.add(noisy), 1000000.0),
        ("squareStats duty .25", lambda rm: rm.add(pwm(100000, 1000, 0.25, 100000)), 100000.0),
        ("asymStats duty .70", lambda rm: rm.add(pwm(100000, 1000, 0.7, 100000)), 100000.0),
        ("sineStats", lambda rm: rm.add(sine(100000, 1000, 1.0, 100000)), 100000.0),
        ("compStats (R282w)", lambda rm: rm.add(comp(100000, 100000)), 100000.0),
        ("ramped startup", lambda rm: rm.add(ramped(100000)), 100000.0),
        ("dcStats", lambda rm: rm.add([2.5] * 1000), 1000.0),
    ]
    results = {}
    for name, fx, fs in cases:
        old = RM(False)
        fx(old)
        new = RM(True)
        fx(new)
        results[name] = (old.freq(fs), new.freq(fs), old.duty(), new.duty())

    # B1: the failing row itself — the bug's own number, then the exact fix
    fd_old, fd_new = results["fd"][0], results["fd"][1]
    ok_b1 = abs(fd_old - 12.5) < 1e-9 and abs(fd_new - 50.0) < 1e-9
    check("B1: the R241 gap golden — the R282x law read %.4f Hz (the "
          "4000-sample gap decided the median), the armed-at-rest law "
          "reads %.4f Hz EXACT (the within-window span exists again)"
          % (fd_old, fd_new),
          ok_b1)

    # B2: every other console golden's ASSERTED reading is bit-identical
    # between the two inits. fc/the noisy/the composite/the ramped assert
    # FREQUENCY only; the duty-asserted set is square/asym (1e-4) and the
    # sine (0.5 +- 0.02); DC asserts both.
    duty_asserted = {"squareStats duty .25", "asymStats duty .70",
                     "sineStats", "dcStats"}
    drifting = []
    for n, (of, nf, od, nd) in results.items():
        if n == "fd":
            continue
        if of != nf:
            drifting.append(n + " (freq)")
        if n in duty_asserted and od != nd:
            drifting.append(n + " (duty)")
    check("B2: every other console golden's ASSERTED reading is "
          "BIT-IDENTICAL between the two inits (fc/the noisy/the "
          "composite/the ramped assert frequency only; square/asym/sine/DC "
          "assert duty too) — the fix cannot flip any green row",
          not drifting,
          "drifted: " + ", ".join(drifting) if drifting else "")

    # B3: the readings themselves stand inside the console's own gates
    gates = [
        ("fc", results["fc"][1], 50.0, 1e-9),
        ("noisy-50 (bit-exact)", results["noisy-50 (bit-exact)"][1], 50.0, 0.1),
        ("squareStats", results["squareStats duty .25"][1], 1000.0, 2.0),
        ("sineStats", results["sineStats"][1], 1000.0, 2.0),
        ("compStats (R282w)", results["compStats (R282w)"][1], 1000.0, 2.0),
        ("dcStats", results["dcStats"][1], 0.0, 0.0),
    ]
    bad = [(n, v) for n, v, want, tol in gates if not (abs(v - want) <= tol)]
    duty_bad = [n for n in ("squareStats duty .25", "asymStats duty .70")
                if not (abs(results[n][3] - (0.25 if n.startswith("square") else 0.7)) <= 1e-4)]
    check("B3: the twin's own readings sit inside the console gates "
          "(fc exact 50, noisy within 0.1, square/sine/composite within 2, "
          "DC 0, the duty pair within 1e-4)",
          not bad and not duty_bad,
          ("freq: %r duty: %r" % (bad, duty_bad)) if (bad or duty_bad) else "")

    # B4: the chunk-independence law survives the rest state
    stream = comp(48000, 50000)
    w = RM(True)
    w.add(stream)
    p = RM(True)
    off = 0
    for size in (1, 7, 113, 2048, 3, 999, 46829):
        p.add(stream[off:off + size])
        off += size
    check("B4: chunk independence under the new law — whole vs pieced "
          "reads identically (the arm state is a pure function of the "
          "sample sequence)",
          w.freq(48000) == p.freq(48000) and w.duty() == p.duty())

    # ---- verdict ----
    failed = [c for c in CHECKS if not c[0]]
    for ok, name, detail in CHECKS:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if (detail and not ok) else ""))
    print()
    if failed:
        print("RESULT: %d of %d checks FAILED" % (len(failed), len(CHECKS)))
        return 1
    print("RESULT: all %d checks passed" % len(CHECKS))
    return 0


if __name__ == "__main__":
    sys.exit(main())
