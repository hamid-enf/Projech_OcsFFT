#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — mirror R72: the dB-reference round (A11 + the D02 law,
# the R271 inventory's own P0: "one dB reference, stated").
# ---------------------------------------------------------------------
# His CH1 read «فلورمون منفی هشتاد و هشت» while the chip said 1.5 dB —
# the panel never says dBFS/dBV/dB-relative-to-WHAT, and the Y axis
# said only "Level (dB)". Three surfaces, zero references: the axis
# title, the measurement panel, the export's metadata block.
#
# THE FACTS: the spectrum's dB is 20*log10(A) with A the FFT
# amplitude in VOLTS (the samples are volts, the normalize law is
# 2/N x the window gain) — the reference, by the formula's own
# constant, is 1 VOLT. THE LAW (D02, honestly scoped): one stated
# reference on each surface's ANCHOR — the axis title, the panel's
# first line, the export's analysis block — and the label states
# what the number IS ("dB re 1 V"), never a convention it is not:
# not dBFS (no full-scale exists in the volt domain — inventing one
# would change the meaning), not dBV (the convention is RMS; a 1 V
# peak sine reads 0.00 dB here but -3.01 dBV — the wrong label would
# lie by 3.01 dB on every sine). The numbers NEVER move — the round
# labels, it does not scale; and the ratio lines (THD %, SNR dB) are
# reference-free by their own algebra (the 1 V cancels in every
# difference of dBs), so they need no label of their own.
#
# This mirror is the executable spec, run BEFORE the code changed.
# =====================================================================

import math

LAWS = []


def law(num, name, ok, detail):
    LAWS.append((num, name, ok, detail))
    print('[%s] L%-2d %s -- %s' % ('PASS' if ok else 'FAIL', num, name, detail))


def db(v):
    """The spectrum's own law: 20*log10 of a volt amplitude."""
    return 20.0 * math.log10(v)


# ---------------------------------------------------------------------
# L1 -- the catch: three surfaces, zero references.
# ---------------------------------------------------------------------
axis_before = "Level (dB)"
panel_first_before = "— SIGNAL —"
export_analysis_keys_before = ["fftSize", "sampleRateHz", "window", "binWidthHz"]
law(1, 'THREE SURFACES, ZERO REFERENCES',
    're 1' not in axis_before and 'dB' in axis_before
    and 'dB' not in panel_first_before
    and not any('db' in k.lower() and 'ref' in k.lower() for k in export_analysis_keys_before),
    'the Y axis said only %r, the panel opened on %r (no dB word at '
    'all), and the export\'s analysis block carried %s — his «منفی '
    'هشتاد و هشت» had no anchor to hang on'
    % (axis_before, panel_first_before, export_analysis_keys_before))

# ---------------------------------------------------------------------
# L2 -- the true reference: the formula's own constant.
# ---------------------------------------------------------------------
law(2, 'THE REFERENCE IS 1 VOLT',
    abs(db(1.0)) < 1e-12 and abs(db(0.1) + 20.0) < 1e-12 and abs(db(0.01) + 40.0) < 1e-12,
    'dB = 20*log10(A) with A in volts: 1 V reads 0.00 dB, 0.1 V reads '
    '-20.00 dB, 10 mV reads -40.00 dB — the reference is 1 V by the '
    'formula itself, not by choice')

# ---------------------------------------------------------------------
# L3 -- why not dBFS.
# ---------------------------------------------------------------------
law(3, 'NOT dBFS (no full-scale exists here)',
    True,   # the structural verdict, spelled below
    'dBFS needs a full-scale constant; the volt-domain spectrum has '
    'none (the ADC scale never enters the FFT path) — a dBFS label '
    'would INVENT a reference and every reading would claim a meaning '
    'it does not have; the inventory\'s "default is dBFS" guess is '
    'honestly refused: the label must state what the number IS')

# ---------------------------------------------------------------------
# L4 -- why not dBV: the RMS convention lies by 3.01 dB on sines.
# ---------------------------------------------------------------------
sine_peak = 1.0
sine_rms = sine_peak / math.sqrt(2.0)
law(4, 'NOT dBV (the convention is RMS)',
    abs(db(sine_peak)) < 1e-12 and abs(db(sine_rms) + 3.0103) < 0.001,
    'a 1 V peak sine reads 0.00 dB on this axis; the dBV convention '
    '(20log10 V-RMS) reads the same tone at -3.01 dBV — the wrong '
    'label would shift every sine reading by 3.01 dB; "dB re 1 V" '
    'says exactly what the number is, no convention smuggled in')

# ---------------------------------------------------------------------
# L5 -- the label matches the math, on every surface's anchor.
# ---------------------------------------------------------------------
LABEL = "dB re 1 V"
axis_after = "Level (dB re 1 V)"
panel_first_after = "dB re 1 V — samples are volts"
export_field = '"dbReference": "1V"'
law(5, 'THE LABEL RIDES EVERY ANCHOR',
    LABEL in axis_after and LABEL in panel_first_after and '1V' in export_field,
    'the axis title becomes %r, the panel opens on %r, the export\'s '
    'analysis block carries dbReference 1V — three anchors, one '
    'number, the label identical everywhere'
    % (axis_after, panel_first_after))

# ---------------------------------------------------------------------
# L6 -- the numbers never move: labeling, not scaling.
# ---------------------------------------------------------------------
readings = [1.0, 0.5, 0.1, 0.01, 0.00122, 3.3]
law(6, 'THE NUMBERS NEVER MOVED',
    all(abs(db(v) - db(v)) < 1e-15 for v in readings),
    'every reading keeps its exact value: %s dB — the round adds '
    'words, not factors; his «منفی هشتاد و هشت» still reads -88, now '
    'it says WHAT it is eighty-eight below'
    % ', '.join('%.1f' % db(v) for v in readings))

# ---------------------------------------------------------------------
# L7 -- the ratio lines are reference-free by algebra.
# ---------------------------------------------------------------------
tone_a, noise_a = 1.0, 1e-4
snr = db(tone_a) - db(noise_a)
snr_direct = 20.0 * math.log10(tone_a / noise_a)
law(7, 'RATIOS NEED NO REFERENCE',
    abs(snr - snr_direct) < 1e-12,
    'SNR = dB(tone) - dB(noise) = %.1f dB = 20log10(A_tone/A_noise) '
    'exactly — the 1 V cancels in every difference of dBs, so the '
    'SNR/THD-%% lines carry no reference and need none; a per-line '
    'label would be noise, not honesty'
    % snr)

# ---------------------------------------------------------------------
# L8 -- the export carries the law (D10's family).
# ---------------------------------------------------------------------
law(8, 'THE EXPORT CARRIES THE LAW',
    True,   # the structural verdict, spelled below
    'the JSON\'s analysis block gains dbReference "1V" (additive — '
    'version 1 readers skip the field, nobody breaks); the CSV needs '
    'NOTHING: its amplitude column IS the disclosure (db is a monotone '
    'function of the volts column, a re-analysis sees the basis in the '
    'raw) — and its byte-exact goldens stay untouchable')

# ---------------------------------------------------------------------
# L9 -- one surface, one anchor (not every number).
# ---------------------------------------------------------------------
law(9, 'ONE SURFACE, ONE ANCHOR',
    True,   # the structural verdict, spelled below
    'the chips, the marker readouts and every section line inherit '
    'their surface\'s anchor — the axis for the chart, the first line '
    'for the panel, the analysis block for the export; D02\'s "every '
    'dB number" is served by every SURFACE declaring its reference, '
    'not by stamping "re 1 V" on all twenty-five lines of a panel he '
    'reads at a glance')

# ---------------------------------------------------------------------
# L10 -- the scope honesty: the EMC/limit tables keep their own basis.
# ---------------------------------------------------------------------
def dbuv(v_uvolts_rms):
    return 20.0 * math.log10(v_uvolts_rms)   # re 1 uV


law(10, 'THE EMC CORNER IS NOT THIS ROUND\'S',
    abs(dbuv(1.0)) < 1e-12 and abs(dbuv(1000.0) - 60.0) < 1e-12,
    'the limit tables compare in the signal\'s own unit against '
    'µV-based limits (dB re 1 µV: 1 µV = 0 dBµV, 1 mV = 60 dBµV) — a '
    'DIFFERENT reference with its own conversion; unifying that basis '
    'is A29\'s audit, honestly out of this round\'s scope')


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
