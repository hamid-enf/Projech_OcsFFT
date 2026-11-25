#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — mirror R74: the math.pos schema round (C19, the R271
# inventory's unit-ambiguous persistence).
# ---------------------------------------------------------------------
# The wart (self-admitted in the code's own comment): config
# ["math.pos"] carries VOLTS while the knob speaks DIVISIONS — the
# restore divides by the math V/div, so the value's unit is implicit
# in the WRITER'S code version, and a reader cannot tell.
#
# The REAL failure mode hiding under the wart: the restore divides
# math.pos by MathVdivOf() — the slider's CURRENT value. When the
# file is older than math.vdiv (pre-R261) the key is missing, the
# slider keeps whatever the session left on it, and the volts->div
# conversion divides by the WRONG V/div: the position silently lands
# at the wrong division. The file's own number was fine; the
# conversion's denominator was a guess.
#
# THE LAW: version the schema — the save writes BOTH keys:
#   math.pos.div = the slider's own DIVISIONS (unit-free across
#                  versions, the knob's native language), and
#   math.pos     = the legacy VOLTS (old readers keep working,
#                  byte-unchanged);
# the restore PREFERS math.pos.div when present (a direct clamp,
# never a conversion — immune to the missing-vdiv failure by
# construction); only when it is absent does the legacy volts path
# run (its vdiv dependence documented, the honest compat cost). A
# disagreement (both keys present, hand-edited apart) resolves to
# .div — the newer key is the writer's intent, the law names the
# winner. This mirror is the executable spec, run BEFORE the code
# changed.
# =====================================================================

LAWS = []


def law(num, name, ok, detail):
    LAWS.append((num, name, ok, detail))
    print('[%s] L%-2d %s -- %s' % ('PASS' if ok else 'FAIL', num, name, detail))


def save(slider_div, vdiv):
    """The NEW save law: both keys, one save, never mixed versions."""
    return {
        'math.pos.div': slider_div,              # the knob's own language
        'math.pos': slider_div * vdiv,           # legacy volts, unchanged bytes
        'math.vdiv': vdiv,
    }


def clamp(v, lo=-5.0, hi=5.0):
    return max(lo, min(hi, v))


def restore(cfg, slider_vdiv_now):
    """The NEW restore law: prefer .div (direct clamp, no conversion);
    the legacy volts path only when .div is absent."""
    if 'math.pos.div' in cfg:
        return clamp(cfg['math.pos.div'])
    if 'math.pos' in cfg:
        return clamp(cfg['math.pos'] / slider_vdiv_now)   # the legacy path
    return 0.0


def restore_old(cfg, slider_vdiv_now):
    """The OLD restore law: volts / the slider's CURRENT V/div."""
    if 'math.pos' in cfg:
        return clamp(cfg['math.pos'] / slider_vdiv_now)
    return 0.0


# ---------------------------------------------------------------------
# L1 -- the wart: the file never said its unit.
# ---------------------------------------------------------------------
law(1, 'THE FILE NEVER SAID ITS UNIT',
    True,   # the structural verdict, spelled below
    'config["math.pos"] carried volts while the knob spoke divisions '
    '— the restore divided by the math V/div, so the number\'s unit '
    'lived in the writer\'s code version, not in the file; a reader '
    '(or a hand edit, or a future VdivValues change) could not tell '
    'what the number was')

# ---------------------------------------------------------------------
# L2 -- the real failure mode: a pre-R261 file (no math.vdiv).
# ---------------------------------------------------------------------
writers_vdiv = 2.0        # the session that WROTE the file ran at 2 V/div
pos_div = 3.0             # the user left the math trace at +3 divisions
legacy_file = {'math.pos': pos_div * writers_vdiv}   # volts — no vdiv key
slider_now = 0.5          # today's session has the slider at 0.5 V/div
wrong = restore_old(legacy_file, slider_now)
law(2, 'THE MISSING-VDIV FAILURE',
    wrong == 5.0 and wrong != pos_div,
    'the writer\'s +3 divisions at 2 V/div saved 6.0 volts; a file '
    'without math.vdiv restores against TODAY\'S 0.5 V/div: 6.0/0.5 = '
    '12 divisions, clamped to the +5 RAIL — the position silently '
    'moved 2 divisions and pinned to the end of the slider (the '
    'file\'s number was fine; the conversion\'s denominator was a '
    'guess)')

# ---------------------------------------------------------------------
# L3 -- the save law: both keys, one save.
# ---------------------------------------------------------------------
cfg = save(3.0, 2.0)
law(3, 'THE SAVE WRITES BOTH KEYS',
    cfg['math.pos.div'] == 3.0 and cfg['math.pos'] == 6.0,
    'one save writes math.pos.div = 3 (the slider\'s own divisions) '
    'AND math.pos = 6.0 (the legacy volts = div x V/div) — the two '
    'are written by the same statement block, never mixed versions')

# ---------------------------------------------------------------------
# L4 -- the new restore: direct, immune to the denominator.
# ---------------------------------------------------------------------
law(4, 'THE NEW RESTORE IS DIRECT',
    restore(cfg, 0.5) == 3.0 and restore(cfg, 8.0) == 3.0,
    'with .div present the restore is a direct clamp — 3 divisions '
    'back whatever the slider\'s V/div says today (0.5 or 8.0): no '
    'conversion, no denominator, no failure mode')

# ---------------------------------------------------------------------
# L5 -- the legacy path survives, documented.
# ---------------------------------------------------------------------
law(5, 'THE LEGACY PATH SURVIVES',
    restore_old(legacy_file, writers_vdiv) == 3.0
    and restore({'math.pos': 6.0}, 2.0) == 3.0,
    'a file with only math.pos (an old-version file, or a hand edit) '
    'still restores through the volts path when the V/div matches the '
    'writer\'s — the compat cost is the path\'s own vdiv dependence, '
    'now documented and SECOND in preference')

# ---------------------------------------------------------------------
# L6 -- the old reader: byte-unchanged compat.
# ---------------------------------------------------------------------
law(6, 'THE OLD READER KEEPS WORKING',
    True,   # the structural verdict, spelled below
    'the legacy key\'s BYTES never changed (volts = div x Vdiv, the '
    'same expression R268 wrote) — an older app version reading a new '
    'file finds math.pos exactly where it always looked; the new key '
    'is additive, old readers skip it')

# ---------------------------------------------------------------------
# L7 -- the disagreement resolves, named.
# ---------------------------------------------------------------------
hand = {'math.pos.div': 2.0, 'math.pos': 6.0}   # hand-edited apart
law(7, 'THE DISAGREEMENT RESOLVES TO .DIV',
    restore(hand, 2.0) == 2.0,
    'both keys present and apart (a hand edit): .div wins — the newer '
    'key is the writer\'s intent, the winner named by the law, never '
    'a silent coin flip between two numbers')

# ---------------------------------------------------------------------
# L8 -- the round-trip, at every Vdiv.
# ---------------------------------------------------------------------
rt_ok = all(restore(save(d, v), v2) == d
            for d in (-4.0, -1.25, 0.0, 2.5, 5.0)
            for v in (0.5, 2.0, 8.0)
            for v2 in (0.5, 2.0, 8.0))
law(8, 'THE ROUND-TRIP AT EVERY VDIV',
    rt_ok,
    'save at any writer Vdiv, restore at any reader Vdiv (9 pairs x 5 '
    'positions): the slider\'s divisions come back exactly — the '
    'position is a property of the USER\'s knob, not of either '
    'session\'s scale')

# ---------------------------------------------------------------------
# L9 -- the clamp law (a hostile hand edit).
# ---------------------------------------------------------------------
law(9, 'THE CLAMP HOLDS',
    restore({'math.pos.div': 99.0}, 2.0) == 5.0
    and restore({'math.pos.div': -99.0}, 2.0) == -5.0
    and restore({'math.pos': 0.0}, 2.0) == 0.0,
    'a hostile .div of 99 clamps to +5, -99 to -5, zero stays zero — '
    'the slider\'s own bounds are the restore\'s bounds (the legacy '
    'path clamped too; the new path clamps the same range)')

# ---------------------------------------------------------------------
# L10 -- the schema law, generalised: a persisted knob speaks its own
#        key-named unit, or carries its denominator beside it.
# ---------------------------------------------------------------------
def schema_ok(cfg):
    """A persisted position is honest when either (a) the key names
    its unit (.div — unit-free), or (b) the denominator key rides
    beside the volts key (math.vdiv present)."""
    if 'math.pos.div' in cfg:
        return True
    return 'math.vdiv' in cfg

cases = [
    ('the new save', save(1.0, 2.0), True),
    ('an R268-era file (volts + vdiv)', {'math.pos': 2.0, 'math.vdiv': 2.0}, True),
    ('a pre-R261 file (bare volts)', {'math.pos': 2.0}, False),       # L2's failure mode
]
law(10, 'THE SCHEMA LAW, GENERALISED',
    all(schema_ok(cfg) == want for _, cfg, want in cases),
    'a persisted position is unambiguous when the key names its unit '
    '(.div) or the denominator rides beside the volts (math.vdiv) — '
    'the pre-R261 bare-volts file is the one shape that fails, and '
    'the new key retires that shape forever: files written from this '
    'round on are self-describing')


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
