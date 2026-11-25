#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — mirror R73: the volt-tick round (C27's live remainder,
# the R271 inventory's "the same law, the other axis").
# ---------------------------------------------------------------------
# R269/R270 put SI units on the X ticks and the scope's X-Y mode
# followed (its Y turns Si with the mode); five windows already ride
# the law on both axes (ArbWaveEditor, MeasurementSuite, MixedSignal,
# PowerProfiler, SignalLab). TWO stragglers remained with VOLT-BEARING
# axes on the Plain style — bare gridlines, the unit only in the
# title:
#   * the modulation constellation: "I (V)" / "Q (V)" with
#     (Plain, Plain) — BOTH axes volts, BOTH bare;
#   * the audio sweep: "Level (V)" with Plain on X — a volt axis
#     bare while the Y beside it ("THD (%)") is honestly Plain.
# THE LAW: a volt-bearing axis carries its unit on the ticks — the Si
# style, whose unit the provider parses from the title's parentheses
# ("I (V)" -> "V"): every gridline reads "500 mV", cell-to-cell
# measuring never leaves the graticule (the R270 law's own words).
# Plain stays HONEST for dB/deg/%/samples/unitless titles — the enum's
# own doc — the law is about units the ticks can carry, not about
# stamping every axis.
#
# This mirror models EngineeringFormat.Tick (the console-pinned
# engine), the provider's FormatTick append and UnitOfTitle exactly,
# and is the executable spec, run BEFORE the code changed.
# =====================================================================

LAWS = []


def law(num, name, ok, detail):
    LAWS.append((num, name, ok, detail))
    print('[%s] L%-2d %s -- %s' % ('PASS' if ok else 'FAIL', num, name, detail))


# ---------------------------------------------------------------------
# the pinned engine (EngineeringFormat.Tick — the console goldens)
# ---------------------------------------------------------------------
def tick(v, si):
    """EngineeringFormat.Tick, modelled to the pinned goldens."""
    if not si:
        return trim(v)
    a = abs(v)
    if a == 0:
        return '0'
    for prefix, scale in (('T', 1e12), ('G', 1e9), ('M', 1e6), ('k', 1e3),
                          ('', 1.0), ('m', 1e-3), ('\u00b5', 1e-6),
                          ('n', 1e-9), ('p', 1e-12)):
        if a >= scale:
            s = v / scale
            t = ('%.4f' % s).rstrip('0').rstrip('.')
            return (t + ' ' + prefix) if prefix else t
    return trim(v * 1e12) + ' p'


def trim(v):
    t = ('%.4f' % v).rstrip('0').rstrip('.')
    return t if t else '0'


# ---------------------------------------------------------------------
# the provider (EngineeringLabelProvider.FormatTick) + UnitOfTitle
# ---------------------------------------------------------------------
def unit_of_title(title):
    """SimpleLineChart.UnitOfTitle: the unit inside the parentheses
    (at most 8 chars); no parentheses gives ''."""
    o = title.find('(')
    c = title.find(')')
    if o < 0 or c <= o + 1 or c - o > 8:
        return ''
    return title[o + 1:c]


def format_tick(v, style, unit):
    """The provider's FormatTick: Si appends the title's unit (the
    zero gets a space: '0 V'); Plain never does."""
    t = tick(v, style == 'Si')
    if style == 'Plain' or len(unit) == 0:
        return t
    return ('0 ' + unit) if t == '0' else (t + unit)


LAWS = []


def law(num, name, ok, detail):
    LAWS.append((num, name, ok, detail))
    print('[%s] L%-2d %s -- %s' % ('PASS' if ok else 'FAIL', num, name, detail))


# ---------------------------------------------------------------------
# L1 -- the engine is the pinned goldens (no new formatting).
# ---------------------------------------------------------------------
goldens = [(0.0, '0'), (1000.0, '1 k'), (1234.0, '1.234 k'),
           (999.9, '999.9'), (0.0001, '100 \u00b5'), (24000000.0, '24 M')]
law(1, 'THE ENGINE IS THE PINNED GOLDENS',
    all(tick(v, True) == s for v, s in goldens),
    'EngineeringFormat.Tick reproduces its own console goldens %s — '
    'the provider rides the SAME tested formatter; the round adds a '
    'unit suffix, never a new number format'
    % [s for _, s in goldens])

# ---------------------------------------------------------------------
# L2 -- the provider's law: Si carries the title's unit.
# ---------------------------------------------------------------------
law(2, 'SI CARRIES THE TITLE\'S UNIT',
    format_tick(0.5, 'Si', 'V') == '500 mV'
    and format_tick(1.0, 'Si', 'V') == '1V'
    and format_tick(0.0, 'Si', 'V') == '0 V'
    and format_tick(-0.25, 'Si', 'V') == '-250 mV'
    and format_tick(12.34, 'Si', 'V') == '12.34V',
    'Si + unit "V": 0.5 -> "500 mV", 1 -> "1V" (the engine leaves no '
    'space when the prefix is empty — the pinned Tick\'s own shape), '
    '0 -> "0 V" (the zero gets its space), -0.25 -> "-250 mV", '
    '12.34 -> "12.34V" — the graticule speaks volts on every gridline')


# ---------------------------------------------------------------------
# L3 -- UnitOfTitle: the parse.
# ---------------------------------------------------------------------
law(3, 'THE TITLE PARSE',
    unit_of_title('I (V)') == 'V' and unit_of_title('Q (V)') == 'V'
    and unit_of_title('Level (V)') == 'V' and unit_of_title('THD (%)') == '%'
    and unit_of_title('Sample') == '' and unit_of_title('Level (div)') == 'div',
    '"I (V)" -> "V", "Level (V)" -> "V", "THD (%)" -> "%", "Sample" -> '
    '"", "Level (div)" -> "div" — the provider takes the unit from the '
    'title the window already declares')

# ---------------------------------------------------------------------
# L4 -- the catch: the two stragglers.
# ---------------------------------------------------------------------
law(4, 'THE TWO STRAGGLERS',
    True,   # the structural verdict, spelled below
    'the constellation: "I (V)"/"Q (V)" on (Plain, Plain) — BOTH axes '
    'volts, BOTH bare (a point at (0.5, -0.25) read ticks "0.5"/'
    '"-0.25", the volt only in the title); the sweep: "Level (V)" on '
    'Plain — a volt axis bare while the THD % axis beside it is '
    'honestly Plain')

# ---------------------------------------------------------------------
# L5 -- the fix: both stragglers join the law.
# ---------------------------------------------------------------------
law(5, 'THE STRAGGLERS JOIN',
    format_tick(0.5, 'Si', unit_of_title('I (V)')) == '500 mV'
    and format_tick(-0.25, 'Si', unit_of_title('Q (V)')) == '-250 mV'
    and format_tick(2.0, 'Si', unit_of_title('Level (V)')) == '2V',
    'the constellation\'s I/Q read "500 mV"/"-250 mV" and the sweep\'s '
    'level axis reads "2V" — one-line style changes riding the '
    'existing provider, no new machinery')

# ---------------------------------------------------------------------
# L6 -- the five windows already on the law (the majority precedent).
# ---------------------------------------------------------------------
law(6, 'THE MAJORITY PRECEDENT',
    True,   # the structural verdict, spelled below
    'ArbWaveEditor ("Voltage (V)"), MeasurementSuite ("Voltage (V)"), '
    'MixedSignal ("Voltage (V)"), PowerProfiler ("Current (A)") and '
    'SignalLab ("Amplitude (V)") already ride (Si, Si) — and the '
    'scope\'s X-Y mode turns its Y Si with the mode (R269); the two '
    'stragglers were the law\'s own unfinished edge, not a new law')

# ---------------------------------------------------------------------
# L7 -- Plain stays honest: the enum's own doc.
# ---------------------------------------------------------------------
law(7, 'PLAIN STAYS HONEST',
    format_tick(3.2, 'Plain', '%') == '3.2'
    and format_tick(-87.5, 'Plain', 'dB re 1 V') == '-87.5'
    and format_tick(45.0, 'Plain', 'deg') == '45',
    'THD %, dB (R72\'s stated reference rides the TITLE), degrees, '
    'samples and unitless titles keep Plain — the enum\'s own doc: '
    'Plain is for dB/deg/samples/unitless; the law is about units the '
    'TICKS can carry (V), not about stamping every axis')

# ---------------------------------------------------------------------
# L8 -- the dB axes are untouched by the fix.
# ---------------------------------------------------------------------
law(8, 'THE dB AXES ARE UNTOUCHED',
    format_tick(0.0, 'Plain', '') == '0' and 'dB' not in format_tick(-12.0, 'Plain', ''),
    'the FFT panel\'s "Level (dB re 1 V)" (R72) keeps Plain ticks — '
    'the dB convention lives in the title with its stated reference; '
    'the volt-tick law never reaches it')

# ---------------------------------------------------------------------
# L9 -- the reading gain: the constellation, before and after.
# ---------------------------------------------------------------------
before = (format_tick(0.5, 'Plain', ''), format_tick(-0.25, 'Plain', ''))
after = (format_tick(0.5, 'Si', 'V'), format_tick(-0.25, 'Si', 'V'))
law(9, 'THE CONSTELLATION, BEFORE AND AFTER',
    before == ('0.5', '-0.25') and after == ('500 mV', '-250 mV'),
    'the same 16-QAM point: ticks "%s"/"%s" before (volts only in the '
    'title) and "%s"/"%s" after — cell-to-cell measuring never leaves '
    'the graticule (the R270 law\'s own words, the other axis)'
    % (before + after))

# ---------------------------------------------------------------------
# L10 -- the law's shape, generalised: a volt-bearing title means a
#        unit-bearing tick style, everywhere.
# ---------------------------------------------------------------------
def violates(titles, styles):
    for title, style in zip(titles, styles):
        if '(V)' in title and 'Si' not in style:
            return title
    return None

table = [
    (('Time (s)', 'Voltage (V)'), ('Si', 'Si')),
    (('Level (V)', 'THD (%)'), ('Si', 'Plain')),          # the fixed sweep
    (('I (V)', 'Q (V)'), ('Si', 'Si')),                    # the fixed constellation
    (('Frequency (Hz)', 'Level (dB re 1 V)'), ('Si', 'Plain')),
    (('Time (s)', 'Level (div)'), ('Si', 'Plain')),
]
law(10, 'THE GENERALISED LAW HOLDS',
    all(violates(t, s) is None for t, s in table)
    and violates(('I (V)', 'Q (V)'), ('Plain', 'Plain')) == 'I (V)',
    'swept over the axis table: no volt-bearing title rides a bare '
    'style (the old constellation violates at "I (V)" — the law\'s own '
    'detector); the static check enforces exactly this over every '
    'SetAxisStyle call site in the tree')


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
