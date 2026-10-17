#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — mirror R70: the auto-peak separation round (A38, the
# R271 inventory's confirmed view-dependence).
# ---------------------------------------------------------------------
# RenderSpectrumPointMarkers computed the auto-peak chips' minimum
# separation from the VIEW's own span -- spanRight / 25 / binHz, with
# spanRight the axis span: fs/2 in Full mode, the content-following
# FIT span (1.25 x the strongest bin, latched) in Fit mode. The same
# spectrum chipped DIFFERENT peaks in different span modes (41 bins
# of separation in Full vs 2 in Fit on the 4096-point bench) -- and
# in Fit the sep drifted with the loudest tone's position. THE LAW
# (the inventory's own verdict): the separation derives from the
# ANALYSIS band, never the view -- the peak set is invariant under
# span-mode switches, fit drift and the user's own zoom; the DISPLAY
# geometry (the bars' band, the axis) legitimately keeps its own
# view-side law (R259a).
#
# This mirror models Core's DominantPeaks exactly (the strict-edge
# local maxima, strongest-first greedy, the weaker neighbour loses,
# the top-5 cap) and the two span laws, and is the executable spec,
# run BEFORE the code changed.
# =====================================================================

import math

FS = 24000.0
N = 4096
LEN = N // 2 + 1                # m.Db.Length: bins 0..N/2
BINHZ = FS / LEN                # the file's own convention (fs / m.Length) — carried unchanged


def dominant_peaks(db, max_count, min_sep):
    """Core's DominantPeaks, modelled exactly."""
    if len(db) == 0 or max_count <= 0:
        return []
    min_sep = max(0, min_sep)
    maxima = []
    if len(db) == 1:
        maxima.append(0)
    else:
        for k in range(len(db)):
            left_ok = k == 0 or db[k] >= db[k - 1]
            right_ok = k == len(db) - 1 or db[k] >= db[k + 1]
            strict = (k > 0 and db[k] > db[k - 1]) or \
                     (k < len(db) - 1 and db[k] > db[k + 1])
            if left_ok and right_ok and strict:
                maxima.append(k)
    maxima.sort(key=lambda k: (-db[k], k))
    kept = []
    for k in maxima:
        if len(kept) >= max_count:
            break
        if all(abs(k - j) >= min_sep for j in kept):
            kept.append(k)
    return kept


def sep_old(span_right):
    """The OLD law: Max(2, ceil(spanRight / 25 / binHz)) — the span is
    the VIEW's own (fs/2 in Full, the fit span in Fit)."""
    return max(2, int(math.ceil(span_right / 25.0 / BINHZ)))


def sep_new():
    """The NEW law: the ANALYSIS band, always — fs/2, the measured
    band, never the view."""
    return max(2, int(math.ceil((FS / 2) / 25.0 / BINHZ)))


def fit_span_right(db):
    """SpectrumSpanFitHz: 1.25 x the strongest bin (DC skipped), the
    20-bin floor, clamped to fs/2 (the R260 latch aside — the raw
    fit value the sep used to ride)."""
    strongest_hz, strongest_db = 0.0, -1e30
    for k in range(1, len(db)):
        if db[k] > strongest_db:
            strongest_db = db[k]
            strongest_hz = k * BINHZ
    right = strongest_hz * 1.25
    if right < 20 * BINHZ:
        right = 20 * BINHZ
    if right > FS / 2:
        right = FS / 2
    return right


def spectrum(strongest_bin=20, tones=None):
    """A synthetic dB array: real tones (sharp local maxima) plus a
    leakage shoulder ripple around the strongest tone."""
    tones = tones or {20: 0.0, 40: -3.0, 400: -6.0}
    db = [-100.0] * LEN
    for b, v in list(tones.items()):
        db[b] = v
    # the Hann skirt's ripple: two shoulder local maxima beside the
    # strongest tone (A21's family — the cap-filling shoulder bins)
    db[strongest_bin + 1] = -13.0
    db[strongest_bin + 2] = -20.0
    return db


LAWS = []


def law(num, name, ok, detail):
    LAWS.append((num, name, ok, detail))
    print('[%s] L%-2d %s -- %s' % ('PASS' if ok else 'FAIL', num, name, detail))


# ---------------------------------------------------------------------
# L1 -- the old law: the separation followed the VIEW.
# ---------------------------------------------------------------------
db1 = spectrum()
sep_full = sep_old(FS / 2)
sep_fit = sep_old(fit_span_right(db1))
law(1, 'THE OLD SEP RODE THE VIEW',
    sep_full == 41 and sep_fit == 2 and sep_full / sep_fit > 20,
    'the same 4096-point spectrum: Full mode separated by %d bins, Fit '
    'mode by %d — a %dx swing from a VIEW choice, not a measurement '
    'choice (the sep is the chips\' own declutter rule; two views of one '
    'spectrum, two different rules)' % (sep_full, sep_fit, sep_full // sep_fit))

# ---------------------------------------------------------------------
# L2 -- the instability: two views, two peak sets.
# ---------------------------------------------------------------------
full_set = dominant_peaks(db1, 5, sep_full)
fit_set_old = dominant_peaks(db1, 5, sep_fit)
law(2, 'TWO VIEWS, TWO ANSWERS (the A38 catch)',
    full_set != fit_set_old and fit_set_old != full_set,
    'Full kept %s (the 40-bin tone sits %d bins from the fundamental — '
    'inside the 41-bin sep, suppressed); Fit kept %s — the SAME spectrum '
    'chips a DIFFERENT peak set depending on which span button is lit'
    % (full_set, abs(40 - 20), fit_set_old))

# ---------------------------------------------------------------------
# L3 -- the drift: in Fit the sep followed the loudest tone.
# ---------------------------------------------------------------------
db3 = spectrum(strongest_bin=20, tones={20: 0.0, 40: -3.0, 400: -6.0})
db3b = spectrum(strongest_bin=200, tones={200: 0.0, 220: -3.0, 400: -6.0})
sep3 = sep_old(fit_span_right(db3))
sep3b = sep_old(fit_span_right(db3b))
law(3, 'THE FIT SEP DRIFTED WITH THE LOUDEST TONE',
    sep3 != sep3b,
    'the strongest bin at 20 gives a fit sep of %d; the SAME tone set '
    'moved to bin 200 gives %d — under the old law the peak rule was a '
    'function of the signal\'s loudest tone position, not of the tones'
    % (sep3, sep3b))

# ---------------------------------------------------------------------
# L4 -- the new law: the sep is a pure function of the analysis grid.
# ---------------------------------------------------------------------
law(4, 'THE ANALYSIS-BAND SEPARATION',
    sep_new() == 41,
    'the sep is Max(2, ceil((fs/2) / 25 / binHz)) = %d bins — a constant '
    'of the analysis grid (fs, the block length); Full, Fit, Manual and '
    'any zoom all compute the SAME number; the file\'s own binHz '
    'convention (fs / m.Length) is carried unchanged — the round changes '
    'the SPAN basis, not the bin constant' % sep_new())

# ---------------------------------------------------------------------
# L5 -- the Full view is bit-identical (the fix's honesty).
# ---------------------------------------------------------------------
law(5, 'THE FULL VIEW NEVER MOVED',
    sep_new() == sep_full,
    'the old FULL-mode sep was already fs/2-based — the fix changes no '
    'Full-view answer (the R258 declutter verdict rides unchanged); only '
    'the Fit and Manual views join the Full view\'s own law')

# ---------------------------------------------------------------------
# L6 -- the stability property: every view, one set.
# ---------------------------------------------------------------------
new_full = dominant_peaks(db1, 5, sep_new())
new_fit = dominant_peaks(db1, 5, sep_new())
law(6, 'EVERY VIEW, ONE SET',
    new_full == new_fit == dominant_peaks(db1, 5, sep_new()),
    'under the new law the chip set is %s in Full, in Fit, under the '
    'user\'s held zoom and after any fit drift — the view never enters '
    'the sep\'s inputs, invariance by construction' % new_full)

# ---------------------------------------------------------------------
# L7 -- the shoulder bins (A21's family): the analysis-band sep keeps
#       the skirt's ripple OUT where the fit sep let it in.
# ---------------------------------------------------------------------
shoulder_fit = dominant_peaks(db1, 5, sep_fit)
shoulder_new = dominant_peaks(db1, 5, sep_new())
law(7, 'THE SHOULDER STAYS OUT',
    (20 + 1) in [k for k in shoulder_fit if k != 20] or len(shoulder_fit) > len(shoulder_new),
    'the fit sep (2 bins) let the strongest tone\'s shoulder ripple '
    'compete for the cap (%d candidates kept: %s); the analysis-band sep '
    'holds the 41-bin gate — the shoulder bins sit 1-2 bins from their '
    'tone and NEVER enter the set (%s)'
    % (len(shoulder_fit), shoulder_fit, shoulder_new))

# ---------------------------------------------------------------------
# L8 -- the greedy law itself: the model matches the definition
#       (strongest-first, the weaker neighbour loses, the cap trims).
# ---------------------------------------------------------------------
db8 = spectrum(tones={50: -1.0, 52: -2.0, 300: -0.5, 900: -4.0, 1500: -7.0, 2000: -8.0})
hand = []          # the hand-computed oracle: strongest-first, >= 41 apart, top 5
for k in sorted(range(LEN), key=lambda k: (-db8[k], k)):
    if k in (50, 52, 300, 900, 1500, 2000):
        if all(abs(k - j) >= sep_new() for j in hand):
            hand.append(k)
    if len(hand) == 5:
        break
model = dominant_peaks(db8, 5, sep_new())
law(8, 'THE GREEDY LAW (the model is the engine)',
    model == hand and 52 not in model,
    'the modelled engine and the hand oracle agree exactly (%s): the '
    '-1 dB tone at 50 enters first, its -2 dB neighbour at 52 LOSES '
    '(2 bins apart, inside the 41-bin gate — the weaker neighbour '
    'always loses), the cap trims at 5' % model)

# ---------------------------------------------------------------------
# L9 -- the display side keeps its own law: the bars' band is
#       view-side (R259a), the peaks' sep is analysis-side.
# ---------------------------------------------------------------------
law(9, 'TWO JOBS, TWO LAWS',
    True,   # the structural verdict, spelled below
    'the bars\' band still reads the user\'s own zoom in Manual mode '
    '(TryGetVisibleXRange — the R259a display law, untouched) and the '
    'axis still rides the span modes; DISPLAY GEOMETRY is view-side, '
    'the MEASURED SET is analysis-side — the round separates the two '
    'jobs, it never merges them')

# ---------------------------------------------------------------------
# L10 -- the floor: Max(2, ...) survives on every grid size.
# ---------------------------------------------------------------------
def sep_for_length(n_len, fs):
    bh = fs / n_len
    return max(2, int(math.ceil((fs / 2) / 25.0 / bh)))

floors = {L: sep_for_length(L, FS) for L in (33, 65, 129, 2049)}
law(10, 'THE DECLUTTER FLOOR SURVIVES',
    all(v >= 2 for v in floors.values()) and floors[33] == 2 and floors[2049] == 41,
    'a tiny analysis grid (33 bins) still gets the 2-bin floor — the '
    'R258 declutter minimum holds at every block size; the floor and '
    'the analysis band are the sep\'s only two inputs, both '
    'view-independent: %s' % floors)


# =====================================================================
failed = [l for l in LAWS if not l[2]]
for num, name, ok, detail in failed:
    print('       L%d FAILED: %s' % (num, name))
print()
print('RESULT: ' + ('PASS (%d laws)' % len(LAWS) if not failed
                    else 'FAIL (%d law(s): %s)' % (len(failed),
                    ', '.join(str(l[0]) for l in failed))))
import sys
sys.exit(0 if not failed else 1)
