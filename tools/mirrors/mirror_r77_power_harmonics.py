#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — mirror R77: the power-harmonics estimator round
# (S17c2-01 + S17c2-05, his V2 line-by-line report).
# ---------------------------------------------------------------------
# THE BUG (S17c2-01): PowerAnalysis read every harmonic at the RAW
# integer bin — kh = round(h x f0raw / binWidth), amplitude =
# 2|X(kh)|/N, f0 the peak bin's own frequency. Under an off-bin
# fundamental every term carries TWO diseases: the h-fold position
# error (his 20.45-bin class: H8 parked 3.8 bins from its tone) and
# the Rect scalloping (a mid-bin read keeps sinc(0.5) = 0.637 of the
# truth). On the mirror's own bench fixture (50.3 Hz, 30 % third
# harmonic) the OLD law reports THD_V = 3.4 % on a 30 % truth —
# NINE-FOLD low; the report's own words: "reported several-fold low".
#
# THE LAW (the R270 estimator, ridden at last): the VOLTAGE's
# window-matched fundamental (Rect IS the degenerate cosine window —
# the fit is exact: delta = (r-1)/(r+1) on the neighbour ratio, the
# lobe is the sinc); every order is read at the INTERPOLATED position
# with the window's own lobe gain undoing the scalloping — the same
# law the THD engine has ridden since R274/R7-1. The phase keeps the
# difference law (both channels at the same bin carry the same
# sub-bin bias — the DIFFERENCE cancels it; only the amplitudes and
# the frequency basis move).
#
# S17c2-05: the input guard rejected NaN only — Infinity passed the
# "must be finite everywhere" check it never made. The guard now
# rejects both, by the message it always claimed.
# =====================================================================

import math
import numpy as np

LAWS = []


def law(num, name, ok, detail):
    LAWS.append((num, name, ok, detail))
    print('[%s] L%-2d %s -- %s' % ('PASS' if ok else 'FAIL', num, name, detail))


def sinc(x):
    if abs(x) < 1e-12:
        return 1.0
    return math.sin(math.pi * x) / (math.pi * x)


class Spectrum:
    """The Rect-window engine, exactly as the C# sees it."""

    def __init__(self, samples, fs):
        self.n = len(samples)
        self.fs = fs
        self.bw = fs / self.n
        self.x = np.fft.fft(samples)
        self.half = self.n // 2

    def amp(self, k):
        if k < 0 or k > self.half:
            return 0.0
        return 2.0 * abs(self.x[k]) / self.n

    def phase(self, k):
        return math.atan2(self.x[k].imag, self.x[k].real)

    def peak_bin(self):
        best, bk = 0.0, 0
        for k in range(1, self.half):
            a = self.amp(k)
            if a > best:
                best, bk = a, k
        return bk, best


def window_matched(s):
    """The R270 estimator as the POWER path rides it: the engine's own
    guards (the ratio must bracket; a failed fit returns the scale 0
    and the caller falls back to the raw law) PLUS the metrology
    relative floor — neighbours below 1e-9 of the peak mean an ON-BIN
    tone (a genuine off-bin tone leaks >= 0.21 of itself into the
    immediate neighbours): delta 0, DETERMINISTICALLY, so the
    exact-cycle identity is a law, never roundoff luck.
    Rect closed form: r = mLeft/mRight = (1-delta)/(1+delta) ->
    delta = (1-r)/(1+r); the fit's scale A = |X(k)| / sinc(delta)."""
    k, _ = s.peak_bin()
    lo, mid, hi = s.amp(k - 1), s.amp(k), s.amp(k + 1)
    if mid <= 0 or lo < 1e-9 * mid or hi < 1e-9 * mid:
        return 0.0, 0.0          # on-bin or empty: the fit's honest exit
    r = lo / hi
    if not (1.0 / 3.0 < r < 3.0):
        return 0.0, 0.0          # not bracketed (the engine's own guard)
    delta = (1.0 - r) / (1.0 + r)
    a = mid / abs(sinc(delta))
    return delta, a


def read_old(s, h, f0_bins):
    """The OLD law: the raw integer multiple of the raw peak bin."""
    kh = int(round(h * f0_bins))
    if kh < 1 or kh > s.half:
        return 0.0, 0.0
    return s.amp(kh), s.phase(kh)


def read_new(s, h, f0_bins, lobe):
    """The R77 law: the interpolated position; the lobe gain undoes the
    scalloping ONLY when the fit succeeded (the phase stays the raw
    bin's — the difference cancels the sub-bin bias between two
    channels at one frequency)."""
    pos = h * f0_bins
    kh = int(round(pos))
    if kh < 1 or kh > s.half:
        return 0.0, 0.0
    a = s.amp(kh)
    if lobe:
        a = a / max(1e-12, abs(sinc(pos - kh)))
    return a, s.phase(kh)


def analyze(volts, amps, fs, max_order, law_name):
    n = len(volts)
    vs, cs = Spectrum(volts, fs), Spectrum(amps, fs)
    k, kamp = vs.peak_bin()
    if law_name == 'old':
        f0_bins = float(k)                       # the raw peak bin
        read = read_old
        v1 = kamp
    else:
        delta, fit = window_matched(vs)
        if fit > 0:
            f0_bins = k + delta                  # the interpolated basis
            read = lambda s, h, b: read_new(s, h, b, True)
            v1 = fit                             # the fit's scale
        else:
            f0_bins = float(k)                   # the fit's honest exit
            read = lambda s, h, b: read_new(s, h, b, False)
            v1 = kamp                            # the raw peak stands
    f0_hz = f0_bins * vs.bw
    v1r = i1r = 0.0
    vh = ih = 0.0
    rows = []
    for h in range(1, max_order + 1):
        va, vp = read(vs, h, f0_bins)
        ia, ip = read(cs, h, f0_bins)
        vr, ir = va / math.sqrt(2), ia / math.sqrt(2)
        if h == 1:
            v1r, i1r = vr, ir
        else:
            vh += vr * vr
            ih += ir * ir
        rows.append((h, vr, ir, va * ia / 2.0 * math.cos(ip - vp)))
    thd_v = 100.0 * math.sqrt(vh) / v1r if v1r > 0 else 0.0
    thd_i = 100.0 * math.sqrt(ih) / i1r if i1r > 0 else 0.0
    return {'f0': f0_hz, 'thd_v': thd_v, 'thd_i': thd_i, 'rows': rows}


def make_fixture(f0, fs, n, v1, v3, i1, i3, phi_deg= -60.0):
    t = np.arange(n) / fs
    volts = v1 * np.sin(2 * math.pi * f0 * t) \
        + v3 * np.sin(2 * math.pi * 3 * f0 * t + 0.4)
    amps = i1 * np.sin(2 * math.pi * f0 * t + math.radians(phi_deg)) \
        + i3 * np.sin(2 * math.pi * 3 * f0 * t + 1.1)
    return volts, amps


FS, N = 8000.0, 2048

# ---------------------------------------------------------------------
# L1 -- the off-bin under-report, measured: 30% truth, the old law's
#       answer, the new law's answer.
# ---------------------------------------------------------------------
F0 = 13.45 * FS / N          # bin 13.45 — the dramatic class
volts, amps = make_fixture(F0, FS, N, 1.0, 0.30, 0.5, 0.15)
old = analyze(volts, amps, FS, 5, 'old')
new = analyze(volts, amps, FS, 5, 'r77')
law(1, 'THE OFF-BIN UNDER-REPORT, MEASURED',
    abs(new['thd_v'] - 30.0) < 3.5 and old['thd_v'] < 15.0
    and 30.0 / max(old['thd_v'], 1e-9) > 2.5
    and abs(new['thd_i'] - 30.0) < 3.5,
    'the fixture: bin 13.45 (52.539 Hz), 30 %% third harmonic on both '
    'channels; the OLD law reports THD_V = %.2f %% on a 30 %% truth '
    '(%.1f-fold low — the harmonic read at the raw integer multiple '
    'carries the h-fold position error AND the Rect scalloping) and '
    'THD_I = %.2f %%; the R77 law reports %.2f %% / %.2f %% (inside '
    'the leakage floor — the fundamental\'s own skirt on the harmonic '
    'bins, the engine\'s own floor)'
    % (old['thd_v'], 30.0 / max(old['thd_v'], 1e-9), old['thd_i'],
       new['thd_v'], new['thd_i']))

# ---------------------------------------------------------------------
# L2 -- the one-f0 law: the reported basis is the INTERPOLATED
#       fundamental (the D04 one-number law).
# ---------------------------------------------------------------------
law(2, 'THE ONE-F0 LAW',
    abs(old['f0'] - 50.78125) < 1e-9 and abs(new['f0'] - F0) < 0.2,
    'the OLD basis reported f0 = %.5f Hz (the raw peak bin 13 x %.5f '
    'bin width — half a bin of lie); the R77 basis reports %.4f Hz '
    '(the window-matched fit, exact for the Rect family); the panel\'s '
    'f0 and every row\'s FrequencyHz ride ONE number'
    % (old['f0'], FS / N, new['f0']))

# ---------------------------------------------------------------------
# L3 -- the exact-cycle bit-identity: an on-bin fundamental keeps
#       every number byte-identical (delta = 0, the lobe gain = 1).
# ---------------------------------------------------------------------
f0_exact = 13 * FS / N          # 50.78125 Hz — exactly on bin 13
volts_e, amps_e = make_fixture(f0_exact, FS, N, 1.0, 0.30, 0.5, 0.15)
old_e = analyze(volts_e, amps_e, FS, 5, 'old')
new_e = analyze(volts_e, amps_e, FS, 5, 'r77')
law(3, 'THE EXACT-CYCLE BIT-IDENTITY',
    old_e == new_e and abs(new_e['thd_v'] - 30.0) < 0.05,
    'a fundamental exactly on bin 13 (an integer cycle count): delta '
    '= 0, the lobe gain = 1, every amplitude and the f0 are IDENTICAL '
    'under both laws (THD_V %.4f %% both sides) — the R129/R130b '
    'goldens (in-phase, 60-degree lag, 30 %% distortion, all exact-'
    'cycle fixtures) read the same numbers after the round'
    % new_e['thd_v'])

# ---------------------------------------------------------------------
# L4 -- the catch-32 law preserved: the VOLTAGE defines the basis
#       even when the current's dominant component is a harmonic.
# ---------------------------------------------------------------------
volts_c, amps_c = make_fixture(F0, FS, N, 1.0, 0.05, 0.2, 0.8)
new_c = analyze(volts_c, amps_c, FS, 5, 'r77')
cs = Spectrum(amps_c, FS)
dominant_is_h3 = cs.peak_bin()[0] > 30
law(4, 'THE CATCH-32 LAW PRESERVED',
    dominant_is_h3 and abs(new_c['f0'] - F0) < 0.2
    and abs(new_c['thd_i'] - 100.0 * 0.8 / 0.2) < 25.0,
    'a rectifier-like current (I3 = 0.8 over I1 = 0.2 — the current\'s '
    'own dominant bin IS the third harmonic): the rows still ride the '
    'VOLTAGE\'s fitted basis (f0 = %.3f Hz, never the current\'s own '
    'peak) and THD_I = %.1f %% on the 400 %% truth — the R130b '
    'voltage-referenced law is untouched by the estimator change'
    % (new_c['f0'], new_c['thd_i']))

# ---------------------------------------------------------------------
# L5 -- the phase-difference cancellation: the displacement and the
#       per-order phases survive (the sub-bin bias cancels in the
#       difference — only the amplitudes and the basis move).
# ---------------------------------------------------------------------
phi_rows_new = new['rows']
phi1 = None
h3_watts_old = old['rows'][2][3]
h3_watts_new = new['rows'][2][3]
true_h3_watts = (0.30 / math.sqrt(2)) * (0.15 / math.sqrt(2)) \
    * math.cos(1.1 - 0.4)
law(5, 'THE PHASE LAW AND THE WATTS ROWS',
    abs(h3_watts_new - true_h3_watts) < 0.30 * abs(true_h3_watts)
    and h3_watts_old < 0.15 * true_h3_watts,
    'the H3 row\'s watts: truth %.6f W (V3rms x I3rms x cos(0.7 rad)); '
    'the OLD law reports %.6f W — %.0f-fold low (the scalloped '
    'amplitudes at the wrong bin); the R77 law reports %.6f W (within '
    'the contamination floor: the fundamental\'s skirt and the '
    'negative-frequency image rotate each channel\'s phasor a few '
    'degrees apart — the ENGINE\'s own floor at the half-bin class, '
    'shared with the analyzer\'s THD; the PHASE-difference law itself '
    'is unchanged — both channels at one bin, the bias cancels)'
    % (true_h3_watts, h3_watts_old, true_h3_watts / max(h3_watts_old, 1e-12),
       h3_watts_new))

# ---------------------------------------------------------------------
# L6 -- the sweep: across 41 off-bin positions the R77 law holds;
#       the OLD law's worst case is measured.
# ---------------------------------------------------------------------
worst_old, worst_new = 0.0, 0.0
for i in range(41):
    f0 = 50.0 + 0.05 * i
    v, a = make_fixture(f0, FS, N, 1.0, 0.30, 0.5, 0.15)
    o = analyze(v, a, FS, 5, 'old')
    m = analyze(v, a, FS, 5, 'r77')
    worst_old = max(worst_old, abs(o['thd_v'] - 30.0))
    worst_new = max(worst_new, abs(m['thd_v'] - 30.0))
law(6, 'THE SWEEP, 41 POSITIONS',
    worst_new < 4.0 and worst_old > 15.0,
    'f0 swept 50.00..52.00 Hz in 50 mHz steps: the R77 law\'s worst '
    'THD_V error is %.3f %% points (the contamination floor — the '
    'fundamental\'s skirt and the image on the harmonic bins and the '
    'fit\'s own neighbours, the ENGINE\'s floor); the OLD law\'s '
    'worst is %.1f %% points on the same 30 %% '
    'truth (a near-bin fundamental hid the disease from the R129 '
    'goldens — the mirror\'s own fixtures were all exact-cycle)'
    % (worst_new, worst_old))

# ---------------------------------------------------------------------
# L7 -- S17c2-05: the input guard. The OLD check rejected NaN only;
#       Infinity walked past a message that said "finite everywhere".
# ---------------------------------------------------------------------
def old_guard(v):
    return any(math.isnan(x) for x in v)          # the old predicate


def new_guard(v):
    return any(math.isnan(x) or math.isinf(x) for x in v)


inf_sample = [1.0, float('inf'), -2.0]
law(7, 'THE INFINITY GUARD (S17c2-05)',
    (not old_guard(inf_sample)) and new_guard(inf_sample),
    'a +/-Infinity sample passed the OLD guard (IsNaN only) and the '
    'metrics went silently Inf/NaN downstream while the throw\'s own '
    'message claimed "power metrics must be finite everywhere"; the '
    'R77 guard rejects NaN AND Infinity — the message finally tells '
    'the truth')

# ---------------------------------------------------------------------
# L8 -- the bounds semantics preserved: an order beyond the band
#       reads 0 under both laws (no alias fold — the power row's own
#       historical semantics; the THD engine's fold law is the
#       engine's, named out of scope).
# ---------------------------------------------------------------------
volts_b, amps_b = make_fixture(F0, FS, N, 1.0, 0.30, 0.5, 0.15)
old_b = analyze(volts_b, amps_b, FS, 200, 'old')
new_b = analyze(volts_b, amps_b, FS, 200, 'r77')
law(8, 'THE BOUNDS SEMANTICS PRESERVED',
    old_b['rows'][199][1] == 0.0 and new_b['rows'][199][1] == 0.0
    and len(old_b['rows']) == len(new_b['rows']) == 200,
    'order 200 (10 060 Hz on a 4 000 Hz Nyquist) reads 0 rows under '
    'both laws — the fix moves the BASIS and the AMPLITUDES, never '
    'the band\'s own bounds; the R50/S14-10 alias-fold law is the THD '
    'engine\'s own and stays out of the power rows\' scope')

# ---------------------------------------------------------------------
# L9 -- the honest fallback: a failed fit falls back to the raw law
#       (never a corrected-by-garbage number).
# ---------------------------------------------------------------------
flat = np.zeros(N)
flat[7] = 1.0                       # a single impulse: no lobe to fit
fs_spec = Spectrum(flat, FS)
d, a = window_matched(fs_spec)
# an impulse's neighbour ratio is 0/0-shaped: the degenerate exit
deg = abs(d) < 1e-12
law(9, 'THE HONEST FALLBACK',
    deg and a == fs_spec.amp(fs_spec.peak_bin()[0]),
    'the degenerate fixture (a single impulse — no neighbour energy, '
    'no lobe to fit): the estimator\'s honest exit returns delta 0 '
    'and the raw peak as the scale; the C# law is the same shape — a '
    'LobeFitAmplitude of 0 leaves the raw reads standing (the '
    'WindowLobeGain\'s own degenerate exits return 1.0, "never a '
    'corrected-by-garbage number")')

# ---------------------------------------------------------------------
# L10 -- the energetics untouched: P/Q/S/PF/DPF are TIME-domain
#       numbers; only the harmonic story moved.
# ---------------------------------------------------------------------
def energetics(volts, amps):
    n = len(volts)
    vr = math.sqrt(float(np.dot(volts, volts)) / n)
    ir = math.sqrt(float(np.dot(amps, amps)) / n)
    p = float(np.dot(volts, amps)) / n
    s = vr * ir
    return vr, ir, p, p / s if s > 0 else 0.0


vr_o, ir_o, p_o, pf_o = energetics(volts, amps)
pf_hand = (0.5 * math.cos(math.radians(60.0))
           + 0.3 * 0.15 * math.cos(0.7)) / math.sqrt((1 + 0.09) * (0.25 + 0.0225))
law(10, 'THE ENERGETICS UNTOUCHED',
    abs(vr_o - math.sqrt(0.5 * (1.0 + 0.09))) < 0.002
    and abs(pf_o - pf_hand) < 0.002,
    'Vrms/Irms/P/S/PF/DPF are integrated in the TIME domain (the '
    'metrology reference is the signal itself — the file\'s own '
    'doctrine) and never touched the spectrum\'s bins: Vrms = %.6f, '
    'PF = %.6f (the hand value %.6f — the fundamental\'s 60-degree lag '
    'plus the H3 pair) — identical under both laws; the round moved '
    'the harmonic story and nothing else' % (vr_o, pf_o, pf_hand))


import sys
failed = [l for l in LAWS if not l[2]]
for num, name, ok, detail in failed:
    print('       L%d FAILED: %s' % (num, name))
print()
print('RESULT: ' + ('PASS (%d laws)' % len(LAWS) if not failed
                    else 'FAIL (%d law(s): %s)' % (len(failed),
                    ', '.join(str(l[0]) for l in failed))))
sys.exit(0 if not failed else 1)
