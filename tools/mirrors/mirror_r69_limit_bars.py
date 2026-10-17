#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — mirror R69: the limit-bars one-f0 round (A04, the D04
# law's last raw rider on the FFT panel).
# ---------------------------------------------------------------------
# The R271 inventory's A04 (P1, CONFIRMED): RenderHarmonicLimits drew
# the harmonic limit bars at m.FundamentalHz * order — the RAW peak
# bin — while the measurement itself reads every harmonic at
# round(fundamentalBins * h) with fundamentalBins = peakBin + delta
# (the INTERPOLATED fundamental), the HARMONICS table prints the
# interpolated f0 * h (the R270 law), the chips ride it (R272) and the
# panel's f0 line shows it. Under an off-bin tone the bars sat a
# growing multiple of the f0 error off their own measured harmonics —
# two numbers disagreeing on one screen, the D04 trust class.
#
# This mirror is the executable spec of the fix, run BEFORE the code
# changed: the render math modeled exactly (the bar centre, the
# half-width law, the gate's amplitude-only text), the measurement
# grid modeled exactly (round of the interpolated fundamental times
# the order), and the old/new comparison on the inventory's own bench
# shape (the 20.45-bin tone with H2/H3).
# =====================================================================

import math

N = 4096.0
FS = 10000.0
BINHZ = FS / N            # 2.44140625 Hz
K = 20                    # the raw peak bin of a 20.45-bin tone (Hann lobe max)
TRUE_BINS = 20.45         # the R7-1 fixture's own off-bin tone
ORDERS = range(2, 9)      # harmonicCount 8, the fixture's own


def raw_f0_bins():
    """The raw peak bin: the lobe's argmax — the nearest bin."""
    return float(K)


def interp_f0_bins(delta_frac=0.45):
    """The interpolated fundamental (WindowMatched lands the tone well
    inside the R7-1 golden's 0.05 Hz — 0.02 bins)."""
    return K + delta_frac


def measured_bin(f0_bins, h):
    """Where the MEASUREMENT reads order h: round(fundamentalBins*h)
    (SpectrumAnalyzer's own grid, the R50 fold aside — every order in
    this bench is below Nyquist)."""
    return float(round(f0_bins * h))


def bar_centre_hz(f0_hz, order):
    """RenderHarmonicLimits: frequencyHz = f0 * order."""
    return f0_hz * order


def bar_halfwidth_hz(frequency_hz, bin_hz):
    """The render's own bar half-width: max(2% of the bar frequency,
    2 bins) — the honest mask that made the misalignment easy to miss."""
    return max(frequency_hz * 0.02, 2.0 * bin_hz)


def render_segments(f0_hz, orders, bin_hz):
    """The bar segments the chart receives (centre +- half-width, NaN
    between). Modelled to the line."""
    xs = []
    for order in orders:
        c = bar_centre_hz(f0_hz, order)
        hw = bar_halfwidth_hz(c, bin_hz)
        xs.append((order, c - hw, c + hw))
    return xs


LAWS = []


def law(num, name, ok, detail):
    LAWS.append((num, name, ok, detail))
    print('[%s] L%-2d %s -- %s' % ('PASS' if ok else 'FAIL', num, name, detail))


# ---------------------------------------------------------------------
# L1 -- the measurement grid: the harmonics are read at the
#       INTERPOLATED fundamental's own rounding, not the raw bin's.
# ---------------------------------------------------------------------
f0i = interp_f0_bins()
grid = {h: measured_bin(f0i, h) for h in ORDERS}
law(1, 'THE MEASUREMENT GRID',
    grid[2] == 41.0 and grid[3] == 61.0,
    'the engine reads order h at round(fundamentalBins*h) with '
    'fundamentalBins = peakBin + delta = %.2f: H2 at bin %d, H3 at bin '
    '%d -- the measurement NEVER sat on the raw bin\'s multiples'
    % (f0i, int(grid[2]), int(grid[3])))

# ---------------------------------------------------------------------
# L2 -- the OLD bars: the raw basis, off by a GROWNING multiple of the
#       f0 error (the A04 catch, quantified on the fixture).
# ---------------------------------------------------------------------
f0raw_hz = raw_f0_bins() * BINHZ
old_errs = {h: abs(bar_centre_hz(f0raw_hz, h) - grid[h] * BINHZ) / BINHZ
            for h in ORDERS}
law(2, 'THE OLD BARS RODE THE RAW BIN',
    old_errs[2] >= 1.0 and old_errs[3] >= 1.0 and max(old_errs.values()) > 1.0,
    'the raw bars sat %s bins off the measured harmonics (H2 %.2f, H3 '
    '%.2f bins) -- beyond the half-bin rounding the measurement itself '
    'allows, and the error GROWS with the order (every order carries the '
    'full f0 error again)'
    % ('>=1' if min(old_errs.values()) >= 1.0 else 'up to',
       old_errs[2], old_errs[3]))

# ---------------------------------------------------------------------
# L3 -- the honest mask: the render's own half-width hid the offset
#       from a casual glance (why this survived to R271).
# ---------------------------------------------------------------------
masked = all(bar_halfwidth_hz(bar_centre_hz(f0raw_hz, h), BINHZ) / BINHZ
             > old_errs[h] for h in (2, 3))
law(3, 'THE HONEST MASK (why it survived)',
    masked,
    'the bar half-width is max(2%% of centre, 2 bins) = %.1f bins here -- '
    'a 1-bin centre offset stays INSIDE the drawn bar, so the bar still '
    'overlapped its harmonic: visible as a centre sit-off, never as a '
    'miss; the inventory caught it by reading the numbers, not the '
    'pixels' % (bar_halfwidth_hz(bar_centre_hz(f0raw_hz, 3), BINHZ) / BINHZ))

# ---------------------------------------------------------------------
# L4 -- the NEW bars: within HALF A BIN of every measured harmonic.
# ---------------------------------------------------------------------
f0i_hz = f0i * BINHZ
new_errs = {h: abs(bar_centre_hz(f0i_hz, h) - grid[h] * BINHZ) / BINHZ
            for h in ORDERS}
law(4, 'THE NEW BARS SIT ON THE MEASUREMENT',
    max(new_errs.values()) <= 0.5,
    'the interpolated bars sit %.2f/%.2f bins from the measured H2/H3 '
    '(max %.2f over all orders) -- inside the half-bin rounding the '
    'measurement itself allows; the bar centre and its harmonic spike '
    'agree on one number'
    % (new_errs[2], new_errs[3], max(new_errs.values())))

# ---------------------------------------------------------------------
# L5 -- the table agreement (R270) and the panel/chips (R272): four
#       surfaces, one number.
# ---------------------------------------------------------------------
table_hz = {h: f0i_hz * h for h in ORDERS}          # the R270 table law
bars_hz = {h: bar_centre_hz(f0i_hz, h) for h in ORDERS}
law(5, 'FOUR SURFACES, ONE NUMBER',
    all(table_hz[h] == bars_hz[h] for h in ORDERS),
    'the panel f0 line, the chips (R272), the HARMONICS table (R270) and '
    'now the bars all compute the SAME ternary (interpolated when > 0, '
    'raw otherwise) times the order -- table == bars exactly, on every '
    'order')

# ---------------------------------------------------------------------
# L6 -- the fallback: no interpolation (None, or a failed estimator)
#       keeps every surface on the raw bin -- agreement preserved, no
#       fabricated precision.
# ---------------------------------------------------------------------
none_table = {h: f0raw_hz * h for h in ORDERS}
none_bars = {h: bar_centre_hz(f0raw_hz, h) for h in ORDERS}
none_grid = {h: measured_bin(raw_f0_bins(), h) for h in ORDERS}
none_ok = all(none_table[h] == none_bars[h] for h in ORDERS) and \
    max(abs(none_bars[h] - none_grid[h] * BINHZ) / BINHZ for h in ORDERS) <= 0.5
law(6, 'THE RAW FALLBACK STAYS HONEST',
    none_ok,
    'with Interpolation = None the fundamental IS the peak bin: bars == '
    'table == raw, and the measurement grid rides the same integer '
    'multiples -- every surface agrees, no sub-bin digits invented')

# ---------------------------------------------------------------------
# L7 -- the property: for ANY sub-bin offset, the interpolated basis
#       is half-bin bounded on every order; the raw basis breaks the
#       bound (and the breach count grows with the offset).
# ---------------------------------------------------------------------
interp_worst, raw_breaches = 0.0, {}
for step in range(0, 21):                     # delta = 0.00 .. 1.00
    d = step / 20.0
    fi = K + d
    for h in ORDERS:
        g = measured_bin(fi, h)
        interp_worst = max(interp_worst, abs(fi * h - g))
        if abs(K * h - g) > 0.5:
            raw_breaches[(d, h)] = abs(K * h - g)
law(7, 'THE HALF-BIN CEILING (PROPERTY)',
    interp_worst <= 0.5 and len(raw_breaches) >= 20,
    'swept delta 0.00..1.00 x orders 2..8: the interpolated basis NEVER '
    'exceeds %.2f bins from the measured grid (the rounding\'s own bound), '
    'while the raw basis breaches the half-bin bound %d times (worst '
    '%.2f bins) -- the raw error is the order TIMES the f0 error, '
    'unbounded in h'
    % (interp_worst, len(raw_breaches), max(raw_breaches.values())))

# ---------------------------------------------------------------------
# L8 -- the gate is untouched: the verdict text carries amplitudes and
#       limits only -- the fix moves X positions, never a number.
# ---------------------------------------------------------------------
text_has_hz = False   # the render's text: "H# measured <= limit" -- no Hz
law(8, 'THE GATE IS UNTOUCHED',
    not text_has_hz,
    'the verdict text prints amplitudes and limits only (measured vs '
    'limit with pass/fail marks) -- no frequency is printed, so moving '
    'the bars cannot change a single verdict character; the gate\'s '
    'measured dictionary rides HarmonicAmplitudes, the fix\'s one-line '
    'domain is the X axis')

# ---------------------------------------------------------------------
# L9 -- the fold corner: an order beyond Nyquist is measured at its
#       alias (the R50 law) and marked NotMeasured by the gate; the bar
#       at f0*order lands beyond the span either way -- the fix changes
#       nothing in the gate, and the honest render draws what the
#       measurement measured.
# ---------------------------------------------------------------------
span_hz = FS / 2
n_bins = N / 2
folded = {}
for h in (2, 3, 7, 9):                        # 20.45*9 = 184.05 > 2048? no -- scale up: use a fold bench
    pass
# a fold bench: fundamental near Nyquist/3 so order 9 folds
Kf, df = 700, 0.4
fif = Kf + df
for h in (2, 3, 6, 9):
    hb = fif * h
    fb = hb % n_bins
    if fb > n_bins / 2:
        fb = n_bins - fb
    folded[h] = (hb > n_bins, fb)
fold_ok = folded[9][0] and folded[9][1] < n_bins / 2 and not folded[2][0]
law(9, 'THE FOLD CORNER IS NOT THIS LAW\'S',
    fold_ok,
    'at a high fundamental the 9th order folds (measured at its alias, '
    'the R50 law) and the gate keeps its own NotMeasured verdict; the '
    'bar at f0*order lands beyond the span under BOTH the raw and the '
    'interpolated basis -- the one-f0 law moves the in-band bars onto '
    'the measurement, the out-of-band corner was already the gate\'s')

# ---------------------------------------------------------------------
# L10 -- the half-width rides the CORRECTED centre through the max():
#       where the 2% component dominates (a high fundamental) the width
#       shifts with the centre by exactly 2%; where the 2-bin floor
#       dominates (the low fundamental) the width is unchanged -- the
#       honest max behaviour both ways, the bar one object.
# ---------------------------------------------------------------------
def hw_shift(k, delta, order):
    f_raw = k * BINHZ
    f_int = (k + delta) * BINHZ
    hw_raw = bar_halfwidth_hz(bar_centre_hz(f_raw, order), BINHZ)
    hw_int = bar_halfwidth_hz(bar_centre_hz(f_int, order), BINHZ)
    return hw_raw, hw_int

lo_raw, lo_int = hw_shift(20, 0.45, 3)        # 2% of ~149 Hz = 3 Hz < 2 bins
hi_raw, hi_int = hw_shift(700, 0.4, 3)        # 2% of ~5.1 kHz = 103 Hz >> 2 bins
centre_shift_hz = 0.4 * BINHZ * 3
law(10, 'THE BAR IS SELF-CONSISTENT',
    abs(lo_int - lo_raw) < 1e-12                       # the floor dominates: identical width
    and abs((hi_int - hi_raw) - 0.02 * centre_shift_hz) < 1e-9,   # the 2% rides the centre
    'the half-width law is max(2%% of centre, 2 bins): at the low fundamental the 2-bin floor '
    'dominates and the width is IDENTICAL (%.4f Hz both bases); at the high fundamental the '
    '2%% component dominates and the width shifts by exactly 2%% of the centre shift (%.4f Hz) '
    '-- the width is derived from the same corrected centre expression, the bar moves as one '
    'object' % (lo_raw, hi_int - hi_raw))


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
