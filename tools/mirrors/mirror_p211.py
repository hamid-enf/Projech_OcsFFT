#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_p211 — THE REAL-FRAME ROUND (P2-11, the cloud+GPT audit's perf
item). The audit's anchor: «RealForward (FftEngine.cs:81) هیچ کالر
غیرتستی ندارد؛ STFT/FFT از Forward با im=0 استفاده می‌کنند
(StftAnalyzer.cs:180). مسیر real-FFT حدود ۲× محاسبه کمتر دارد (ریسک:
golden).»

THE FACTS, voted on the code before a line moved: the STFT frame is REAL
by construction, yet both frame loops (the batch StftAnalyzer and the
live StftStreamer.FeedCore) burned a FULL complex transform on it —
half the butterflies multiplied zeros. FftEngine.RealForward (the R241
packed real path: z[j] = x[2j] + i·x[2j+1], an N/2 complex FFT plus the
twiddle fixup) had NO non-test caller — verified dead perf.

THE LAW (the switch, drawn honestly):
  * Both STFT frame loops ride the PACKED core TOGETHER — the batch/live
    bit-parity contract is untouched (they share the same routine; there
    is still ONE frame loop per side, no second copy of the numerics).
  * The packing buffers are CALLER-OWNED, allocated once OUTSIDE the
    loops (FftEngine.RealForward's new 5-arg core) — the F-10 sink law's
    zero-allocation steady state survives the switch.
  * THE GOLDEN RISK, answered with measurements (this mirror): the
    packed rows are the SAME spectrum as the old complex rows — the
    drift is <= ~1e-7 dB on the cancellation-heavy adversarial family
    (a kV tone over uV noise), the two-tone golden gates hold with SIX
    orders of margin (~1e-15 vs the 1e-9 limit), silence stays
    BIT-EXACT at the floor, the tone phase drifts <= 1e-14 rad.
  * The honest compute claim: 1.65-1.76x fewer multiplies over the
    display sizes N=256..4096 (the audit's rounded "2x" is the
    asymptote — the fixup and the halved butterfly tree keep a slice).
  * The frozen surfaces stay frozen: SpectrumAnalyzer's transform is the
    editor's two-sided payload (the full arrays are inverse-transformed
    by SpectrumEditor), and CorrelationMath/JitterDecomposition feed
    complex cross-terms — none of them switched.

The proofs: F1 the packing is a real FFT (vs numpy's rfft), F2 the
switch bound on the adversarial family + the two-tone golden gates, F3
the butterfly-count law, F4 the silence floor law (bit-exact), F5 the
phase law, F6 the batch/live parity through the packed core."""

import math
import sys

import numpy as np

DB_FLOOR = -240.0
FAILURES = []
COUNT = [0]


def check(name, cond, detail=""):
    COUNT[0] += 1
    tag = "PASS" if cond else "FAIL"
    print("[%s] %s%s" % (tag, name, (" — " + detail) if detail else ""))
    if not cond:
        FAILURES.append(name)


# ---------------------------------------------------------------------------
# The C# engine, mirrored: iterative radix-2 Cooley-Tukey with the twiddle
# RECURRENCE (not per-bucket cos/sin) — the exact arithmetic order of
# FftEngine.Transform, so the mirror's bounds speak about the real path.
# ---------------------------------------------------------------------------
def transform(re, im, sign):
    n = len(re)
    j = 0
    for i in range(1, n):
        bit = n >> 1
        while (j & bit) != 0:
            j ^= bit
            bit >>= 1
        j ^= bit
        if i < j:
            re[i], re[j] = re[j], re[i]
            im[i], im[j] = im[j], im[i]
    ln = 2
    while ln <= n:
        ang = sign * 2.0 * np.pi / ln
        wr = np.cos(ang)
        wi = np.sin(ang)
        half = ln >> 1
        for i in range(0, n, ln):
            cr, ci = 1.0, 0.0
            for k in range(half):
                a = i + k
                b = a + half
                tr = re[b] * cr - im[b] * ci
                ti = re[b] * ci + im[b] * cr
                re[b] = re[a] - tr
                im[b] = im[a] - ti
                re[a] += tr
                im[a] += ti
                ncr = cr * wr - ci * wi
                ci = cr * wi + ci * wr
                cr = ncr
        ln <<= 1


def real_forward(x, re, im, zr, zi):
    """FftEngine.RealForward's 5-arg core, mirrored (the packing + the
    N/2 transform + the twiddle fixup). The buffers are caller-owned —
    exactly the shape the frame loops now use."""
    n = len(x)
    half = n // 2
    for j in range(half):
        zr[j] = x[2 * j]
        zi[j] = x[2 * j + 1]
    transform(zr, zi, -1.0)
    for k in range(half + 1):
        kk = k % half
        km = (half - k) % half
        c = np.cos(2.0 * np.pi * k / n)
        s = -np.sin(2.0 * np.pi * k / n)
        ar = 0.5 * (zr[kk] + zr[km])       # the even part
        ai = 0.5 * (zi[kk] - zi[km])
        dr = 0.5 * (zr[kk] - zr[km])       # the odd part
        di = 0.5 * (zi[kk] + zi[km])
        re[k] = ar + s * dr + c * di
        im[k] = ai + s * di - c * dr


def row_law(re, im, n, cg):
    """The STFT row law (both analyzers share it): magnitude, the
    one-sided scale, the CG compensation, the dB floor clamp."""
    bins = n // 2 + 1
    row = np.empty(bins)
    for k in range(bins):
        mag = np.sqrt(re[k] * re[k] + im[k] * im[k])
        scale = (1.0 / n) if (k == 0 or k == bins - 1) else (2.0 / n)
        amp = mag * scale / cg
        db = 20.0 * np.log10(amp) if amp > 0 else DB_FLOOR
        if db < DB_FLOOR:
            db = DB_FLOOR
        row[k] = db
    return row


def hann(n):
    return np.array([0.5 - 0.5 * np.cos(2.0 * np.pi * i / n) for i in range(n)])


def batch_rows(sig, n, hop, packed, cg=0.5):
    """The STFT row grid — the OLD path (packed=False: the full complex
    transform over a zero im) and the NEW one (packed=True)."""
    w = hann(n)
    frames = 1 + (len(sig) - n) // hop
    bins = n // 2 + 1
    re = np.empty(bins if packed else n)
    im = np.empty(bins if packed else n)
    zr = np.empty(n // 2)
    zi = np.empty(n // 2)
    out = []
    for f in range(frames):
        s = f * hop
        if packed:
            frame = np.array([sig[s + i] * w[i] for i in range(n)])
            real_forward(frame, re, im, zr, zi)
        else:
            for i in range(n):
                re[i] = sig[s + i] * w[i]
                im[i] = 0.0
            transform(re, im, -1.0)
        out.append(row_law(re, im, n, cg).copy())
    return out


class Streamer:
    """The live twin: the staging buffer + the hop scheduler (the
    mirror_f10 law), now feeding the SAME packed core."""

    def __init__(self, n, hop):
        self.n = n
        self.hop = hop
        self.buf = np.zeros(n)
        self.count = 0
        self.bins = n // 2 + 1
        self.re = np.empty(self.bins)
        self.im = np.empty(self.bins)
        self.zr = np.empty(n // 2)
        self.zi = np.empty(n // 2)

    def feed(self, samples):
        rows = []
        taken = 0
        total = len(samples)
        while True:
            need = self.n - self.count
            if need > 0 and taken < total:
                take = min(need, total - taken)
                self.buf[self.count:self.count + take] = samples[taken:taken + take]
                self.count += take
                taken += take
            if self.count < self.n:
                break
            frame = self.buf * hann(self.n)      # the same window law
            real_forward(frame, self.re, self.im, self.zr, self.zi)
            rows.append(row_law(self.re, self.im, self.n, 0.5).copy())
            keep = self.count - self.hop
            if keep > 0:
                self.buf[:keep] = self.buf[self.hop:self.hop + keep]
            self.count = keep
        return rows


def main():
    # the C# self-test's own adversarial signal (the kV tone over uV
    # noise plus an off-bin rider — the cancellation-heavy case)
    adv = np.array([3000.0 * np.sin(2 * np.pi * 17.0 * i / 512.0)
                    + 0.00003 * np.sin(2 * np.pi * 93.7 * i / 512.0)
                    + 0.5 * np.sin(2 * np.pi * 32.3 * i / 256.0)
                    for i in range(2048)])

    # ------------------------------------------------------------------
    # F1 — the packing is a real FFT: the mirrored core vs numpy's rfft.
    # ------------------------------------------------------------------
    n = 512
    rng = np.random.default_rng(211)
    noise = rng.normal(0, 1.0, n)
    re = np.empty(n // 2 + 1)
    im = np.empty(n // 2 + 1)
    zr = np.empty(n // 2)
    zi = np.empty(n // 2)
    real_forward(noise, re, im, zr, zi)
    ref = np.fft.rfft(noise)
    rel = np.max(np.abs((re + 1j * im) - ref) / np.maximum(np.abs(ref), 1e-12))
    check("F1 the packing is a real FFT: the mirrored packed core matches numpy's rfft",
          rel < 1e-9, "max rel err %.2e (the R241 class)" % rel)

    # ------------------------------------------------------------------
    # F2 — THE SWITCH BOUND: the new (packed) rows vs the old (complex)
    # reference rows. The golden risk, answered with numbers.
    # ------------------------------------------------------------------
    old = batch_rows(adv, 256, 64, False)
    new = batch_rows(adv, 256, 64, True)
    worst = max(abs(old[f][k] - new[f][k])
                for f in range(len(old)) for k in range(129))
    check("F2 the switch bound: the packed rows are the SAME spectrum as the old complex rows",
          worst < 1e-6, "worst |delta dB| = %.2e on the kV+uV+off-bin family (bound 1e-6)" % worst)

    # the two-tone golden gates (the existing 1e-9 self-test, replicated)
    two = np.array([0.7 * np.sin(2 * np.pi * 32 * i / 256)
                    + 0.3 * np.sin(2 * np.pi * 96 * i / 256) for i in range(1000)])
    nt = batch_rows(two, 256, 64, True)
    w32 = max(abs(10 ** (r[32] / 20) - 0.7) for r in nt)
    w96 = max(abs(10 ** (r[96] / 20) - 0.3) for r in nt)
    check("F2b the two-tone golden gates survive the switch (the 1e-9 limits)",
          w32 < 1e-9 and w96 < 1e-9,
          "worst32 %.2e / worst96 %.2e (was 1.4e-15 / 2.1e-15 on the complex path)" % (w32, w96))

    # ------------------------------------------------------------------
    # F3 — the butterfly-count law: the honest compute claim.
    # ------------------------------------------------------------------
    def mults(m):
        return (m // 2) * int(round(math.log2(m))) * 6   # 6 mults per butterfly

    ratios = []
    for nn in (256, 4096):
        cplx = mults(nn)
        packed = mults(nn // 2) + (nn // 2 + 1) * 8       # + the fixup
        ratios.append(cplx / packed)
    check("F3 the half-law: the packed frame costs 1.65-1.76x fewer multiplies over the display sizes (the audit's ~2x is the asymptote, honestly)",
          all(1.6 <= r <= 1.85 for r in ratios),
          "ratios " + " / ".join("%.2fx" % r for r in ratios)
          + " (2*logN/(logN+1) -> 2x as N grows; the fixup keeps a slice)")

    # ------------------------------------------------------------------
    # F4 — the silence floor law: zeros pack to zeros, BIT-EXACT.
    # ------------------------------------------------------------------
    sil = np.zeros(1000)
    o = batch_rows(sil, 256, 64, False)
    nw = batch_rows(sil, 256, 64, True)
    check("F4 the floor law: a silent block's rows stay BIT-EXACT at the floor through the packed path",
          all((r == DB_FLOOR).all() for r in o) and all((r == DB_FLOOR).all() for r in nw),
          "zeros pack to zeros — no fabricated noise")

    # ------------------------------------------------------------------
    # F5 — the phase law: the tone's phase through the packed bins.
    # ------------------------------------------------------------------
    def phase_rows(sig, packed):
        w = hann(256)
        frames = 1 + (len(sig) - 256) // 64
        re = np.empty(129 if packed else 256)
        im = np.empty(129 if packed else 256)
        zr = np.empty(128)
        zi = np.empty(128)
        out = []
        for f in range(frames):
            if packed:
                frame = np.array([sig[f * 64 + i] * w[i] for i in range(256)])
                real_forward(frame, re, im, zr, zi)
            else:
                for i in range(256):
                    re[i] = sig[f * 64 + i] * w[i]
                    im[i] = 0.0
                transform(re, im, -1.0)
            out.append(np.array([np.arctan2(im[k], re[k]) for k in (32, 96)]))
        return out

    po = phase_rows(two, False)
    pn = phase_rows(two, True)
    pd = max(abs(np.angle(np.exp(1j * (pn[f][b] - po[f][b]))))
             for f in range(len(po)) for b in (0, 1))
    check("F5 the phase law: the tone's phase through the packed bins",
          pd < 1e-14, "worst |delta| = %.2e rad" % pd)

    # ------------------------------------------------------------------
    # F6 — the parity law: the live twin (chunked feeds, the SAME packed
    # core) is bit-identical to the batch rows on the adversarial signal.
    # ------------------------------------------------------------------
    batch = batch_rows(adv, 256, 64, True)
    for chunk in (2048, 300, 1):
        s = Streamer(256, 64)
        rows = []
        for off in range(0, len(adv), chunk):
            rows.extend(s.feed(adv[off:off + chunk]))
        same = len(rows) == len(batch) and all(
            np.array_equal(rows[f], batch[f]) for f in range(len(batch)))
        check("F6 the parity law: the live streamer stays BIT-IDENTICAL to the batch analyzer through the packed core (chunk=%d)"
              % chunk, same, "%d rows" % len(rows))

    print()
    if FAILURES:
        print("FAILED: %d of %d" % (len(FAILURES), COUNT[0]))
        for f in FAILURES:
            print("  - " + f)
        return 1
    print("ALL %d PROOFS PASS" % COUNT[0])
    return 0


if __name__ == "__main__":
    sys.exit(main())
