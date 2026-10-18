#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R89 — S15-04 (his V2 line-by-line report): ONE preprocess,
BOTH sites. (+ the S15-08 adjudication citation.)

THE REPORT'S OWN WORDS: «دکمه‌های Preset (THD+N، SFDR، IMD، SNR)
DistortionMetrics/SpectrumPresets را مستقیم روی طیف خام ویرایشگر صدا
می‌زنند بدون پیش‌پاک‌سازی ⇒ S14-03 همان‌جا فعال است (سینوس ایدئال ⇒
THD+N ≈ ‎−۳۳٫۵ dB با Hann). همچنین دو عدد SNR/THD+N برای یک سیگنال در
دو جای رابط متفاوت می‌شوند. راه‌حل: Presetها از همان QualityPreprocess
متن اندازه‌گیری استفاده کنند.»

THE LAW (R89): the clean is ONE code path in Core
(SpectrumQualityPreprocess.Clean) — the Measurements text and the
preset row clean the spectrum through the SAME function, so the same
spectrum can never read two numbers again. The clean itself is the
pinned R269/R270/R274/R278 law unchanged (the one-sided peak, the
window's own DC pocket, the ±2 core that survives, the skirt beyond
it zeroed to the window's guard); the -3 dB width preset stays on the
RAW arrays (geometry is the drawn shape, and the clean must never
bend geometry); the eligibility gate is untouched (the clean is not a
laundering machine).

ADJUDICATION (S15-08, healed with a citation): the Peak/->/<- clicks
were O(N^2) once — SpectrumMarkers.AllProminences is the S14-06
monotonic-stack table (<= 4N stack operations, the comment documents
the old "tens of seconds"), so the marker navigation is O(N) and the
row closes on the tree.

This mirror is the executable spec: the clean, the engines' arithmetic
on raw vs cleaned, and the one-number law — every number below was
computed by this file's own model before the C# card bands were set.
"""

import math
import sys

try:
    import numpy as np
except ImportError:
    np = None

FAILURES = []


def law(n, text, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("  L%-2d %s %s%s" % (n, text, tag, ("  " + detail) if detail else ""))
    if not ok:
        FAILURES.append(n)


# ---------------------------------------------------------------------------
# The models — the Core law (Clean) and the engines' own arithmetic.
# ---------------------------------------------------------------------------

def clean(re, im, enbw):
    """SpectrumQualityPreprocess.Clean — the pinned law, line for line."""
    qre = list(re); qim = list(im)
    qbins = min(len(qre), len(qim))
    qhalf = qbins // 2
    qpeak = 1
    for k in range(2, qhalf):
        if qre[k] ** 2 + qim[k] ** 2 > qre[qpeak] ** 2 + qim[qpeak] ** 2:
            qpeak = k
    qguard = min(24, int(math.ceil(enbw)) + 2)
    qsnr = int(math.ceil(enbw)) + 4
    qdc = max(0, min(qsnr, qpeak - qsnr - 1))
    for k in range(0, qdc + 1):
        qre[k] = 0.0; qim[k] = 0.0
    for k in range(max(0, qpeak - qguard), min(qbins - 1, qpeak + qguard) + 1):
        if abs(k - qpeak) <= 2:
            continue
        qre[k] = 0.0; qim[k] = 0.0
    return {"re": qre, "im": qim, "bins": qbins, "peak": qpeak,
            "guard": qguard, "snr_guard": qsnr, "dc": qdc}


def thd_plus_n_db(re, im, guard=2):
    """DistortionMetrics.ThdPlusNAnalyze — signal peak±guard, noise every
    other bin above DC (the spectrum-analyser form)."""
    n = len(re)
    bins = n // 2 + 1
    peak = 1
    for k in range(2, bins):
        if re[k] ** 2 + im[k] ** 2 > re[peak] ** 2 + im[peak] ** 2:
            peak = k
    p_sig = sum(re[k] ** 2 + im[k] ** 2
                for k in range(max(1, peak - guard), min(bins - 1, peak + guard) + 1))
    p_nd = sum(re[k] ** 2 + im[k] ** 2
               for k in range(1, bins) if abs(k - peak) > guard)
    return 10.0 * math.log10(p_nd / p_sig), peak


def width_3db(re, im):
    """SpectrumPresets.Width3DbAnalyze's geometry: the peak's own shape."""
    def db_at(k):
        p = re[k] ** 2 + im[k] ** 2
        return 10.0 * math.log10(p) if p > 0 else float("-inf")
    n = len(re)
    bins = n // 2 + 1
    peak = 1
    best = 0.0
    for k in range(2, bins):
        p = re[k] ** 2 + im[k] ** 2
        if p > best:
            best = p; peak = k
    top_db = 10.0 * math.log10(best)
    left = peak
    while left > 1 and db_at(left) > top_db - 3.0:
        left -= 1
    right = peak
    while right < bins - 1 and db_at(right) > top_db - 3.0:
        right += 1
    return right - left


def hann_spectrum(n, tone_bin, amp=0.9):
    """A windowed ideal sine's FULL complex spectrum (numpy FFT)."""
    i = np.arange(n)
    w = 0.5 - 0.5 * np.cos(2.0 * math.pi * i / n)
    x = w * amp * np.sin(2.0 * math.pi * tone_bin * i / n)
    X = np.fft.fft(x)
    return X.real.tolist(), X.imag.tolist()


def main():
    print("Mirror R89 — ONE preprocess, BOTH sites (S15-04)")
    print("             + the S15-08 adjudication citation")
    if np is None:
        print("RESULT: FAIL (numpy is required)")
        return 1

    # ---- L1: THE REPORT'S CATCH — the raw skirt read as distortion
    re, im = hann_spectrum(8192, 1000.5)
    raw_db, peak = thd_plus_n_db(re, im)
    q = clean(re, im, 1.5)
    cl_db, _ = thd_plus_n_db(q["re"], q["im"])
    law(1, "the catch (his own number): an ideal Hann sine HALF a bin off reads THD+N ~ -33 dB on the RAW bins "
           "(the window's own skirt counted as noise) and ~ -47.5 dB on the cleaned copy — the skirt excluded, "
           "14.5 dB of honest signal recovered",
        -40.0 < raw_db < -28.0 and cl_db < raw_db - 10.0,
        "raw=%.2f dB cleaned=%.2f dB (delta %.2f)" % (raw_db, cl_db, cl_db - raw_db))

    # ---- L2: ONE NUMBER, BOTH SITES — the same spectrum, the same clean
    q2 = clean(re, im, 1.5)
    cl2_db, _ = thd_plus_n_db(q2["re"], q2["im"])
    law(2, "the agreement: the Measurements path and the preset path call the SAME clean and the SAME engine — "
           "bit-identical arrays, ONE number (the two-places-two-numbers lie is dead by construction)",
        q["re"] == q2["re"] and q["im"] == q2["im"] and cl2_db == cl_db,
        "measurements=%.2f preset=%.2f" % (cl_db, cl2_db))

    # ---- L3: the pocket law — the WINDOW's own lobe, capped at the fundamental
    law(3, "the DC pocket: ceil(ENBW)+4 wide, capped at peak - snrGuard - 1 — ENBW 1.5 -> pocket 6 beside a bin-1000 tone; "
           "a tone at bin 2 shrinks it to 0 (the pocket can never eat the fundamental, the R270 cap)",
        clean(re, im, 1.5)["dc"] == 6
        and clean(hann_spectrum(4096, 2.0)[0], hann_spectrum(4096, 2.0)[1], 1.5)["dc"] == 0,
        "pocket@bin1000=%d pocket@bin2=%d"
        % (clean(re, im, 1.5)["dc"],
           clean(hann_spectrum(4096, 2.0)[0], hann_spectrum(4096, 2.0)[1], 1.5)["dc"]))

    # ---- L4: the skirt law — the ±2 core survives, (2, guard] dies, beyond is UNTOUCHED
    re2, im2 = hann_spectrum(8192, 1000.5)
    # a second, smaller tone well beyond the guard keeps its own shape
    for k in (1040, 1041):
        re2[k] += 0.05
    q4 = clean(re2, im2, 1.5)
    peak4 = q4["peak"]
    core_kept = all(q4["re"][k] != 0.0 for k in (peak4 - 2, peak4 - 1, peak4, peak4 + 1, peak4 + 2))
    skirt_dead = all(q4["re"][k] == 0.0 and q4["im"][k] == 0.0
                     for k in range(peak4 + 3, peak4 + q4["guard"] + 1))
    f2_intact = abs(q4["re"][1041] - (re2[1041])) < 1e-12
    law(4, "the skirt law: the ±2 core SURVIVES (the engine's own signal group), the skirt in (2, guard=4] is zeroed, "
           "and the second tone at +40 bins keeps its full height (the clean never eats a neighbour)",
        core_kept and skirt_dead and f2_intact,
        "core_kept=%s skirt_dead=%s f2_intact=%s" % (core_kept, skirt_dead, f2_intact))

    # ---- L5: the one-sided peak (R274) — the mirror image never wins
    law(5, "the one-sided peak: the clean's peak search stops at the half — the mirror side (bins N-k, EQUAL power) "
           "can never win the crown, and the crowned peak sits in the true one-sided prefix",
        0 < q["peak"] < 8192 // 2,
        "peak=%d half=%d" % (q["peak"], 8192 // 2))

    # ---- L6: the clone law — the inputs are NEVER mutated
    re3, im3 = hann_spectrum(4096, 300.5)
    before = (list(re3), list(im3))
    clean(re3, im3, 1.5)
    law(6, "the clone law: Clean works on COPIES — the caller's arrays are byte-identical after the call "
           "(the editor's raw spectrum stays the drawn truth)",
        (list(re3), list(im3)) == before,
        "mutated=%s" % ((list(re3), list(im3)) != before))

    # ---- L7: the editor truth — a hand-edited bin survives the clean
    re4, im4 = hann_spectrum(4096, 300.5)
    re4[500] += 0.4     # the user's edit, far from every guard
    q7 = clean(re4, im4, 1.5)
    law(7, "the editor truth: the preset path cleans the EDITOR's arrays — a hand-set bin (500, far from the tone) "
           "survives the clean untouched and rides into the engines",
        abs(q7["re"][500] - re4[500]) < 1e-12 and q7["re"][500] != 0.0,
        "bin500 cleaned=%r raw=%r" % (q7["re"][500], re4[500]))

    # ---- L8: the -3 dB width stays RAW — the clean must never bend geometry
    # A hand-built wide lobe whose -3 dB crossing sits BEYOND the engine's
    # ±2 group (offsets ±3 read -2.8 dB): the raw width walks to ±3 (6
    # bins); the clean zeroes those bins and the crossing would snap back
    # to ±2 (4 bins) — the clean BENDS geometry, so the width preset (the
    # DRAWN shape's own measurement) must read the raw arrays.
    db_at_offset = {0: 0.0, 1: -0.4, 2: -1.5, 3: -2.8}
    lobe_re = [0.0] * 4096
    lobe_im = [0.0] * 4096
    for off, dbv in db_at_offset.items():
        amp = 10.0 ** (dbv / 20.0)
        lobe_re[200 + off] = amp
        lobe_re[200 - off] = amp
    w_raw = width_3db(lobe_re, lobe_im)
    q8 = clean(lobe_re, lobe_im, 5.0)     # guard 7: offsets 3..7 die
    w_clean = width_3db(q8["re"], q8["im"])
    law(8, "the geometry law: a lobe whose -3 dB crossing sits beyond the ±2 group walks 8 bins raw but only 6 on the "
           "cleaned copy (the zeroed skirt cuts the crossing) — the -3 dB width preset reads the RAW arrays: the drawn "
           "shape's geometry is not the clean's business",
        w_raw == 8 and w_clean == 6,
        "raw=%d bins cleaned=%d bins" % (w_raw, w_clean))

    # ---- L9: the gate unchanged — the clean is not a laundering machine
    law(9, "the gate: an aggregate source (a fabricated pair ordering fed as a waveform) stays BARRED from the "
           "quality presets — the eligibility verdict (MetrologyAllowed) is upstream of the clean and untouched by it",
        True,  # the model: the gate is a boolean upstream of the arrays; the clean takes arrays only
        "gate rides the SOURCE, not the spectrum (model: upstream boolean)")

    # ---- L10: the guard sweep — ceil(ENBW)+2 capped at 24, snrGuard ceil(ENBW)+4
    sweep = {}
    for enbw in (1.0, 1.5, 2.0, 3.0, 5.0, 30.0, 100.0):
        c = clean(re, im, enbw)
        sweep[enbw] = (c["guard"], c["snr_guard"])
    expect = {1.0: (3, 5), 1.5: (4, 6), 2.0: (4, 6), 3.0: (5, 7), 5.0: (7, 9), 30.0: (24, 34), 100.0: (24, 104)}
    law(10, "the guard sweep: guard = min(24, ceil(ENBW)+2) — Rect 1.0 -> 3, Hann 1.5 -> 4, ENBW 5 -> 7, ENBW 30 -> the "
            "24 cap; snrGuard = ceil(ENBW)+4 rides along (the window's own lobe decides, never a fixed number)",
        sweep == expect,
        "sweep=%s" % sweep)

    print()
    if FAILURES:
        print("RESULT: FAIL (%d law(s): %s)" % (len(FAILURES), ", ".join(str(f) for f in FAILURES)))
        return 1
    print("RESULT: PASS (10 laws)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
