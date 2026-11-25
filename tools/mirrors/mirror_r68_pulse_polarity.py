#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — mirror R68: the pulse-width polarity round (S8-05's
# golden + S12-06's adjudication, and S7-06's transitively-closed
# certificate is the DESIGN note's own).
# ---------------------------------------------------------------------
# The V2 census suspected PulseWidthRule of an INVERTED edge->polarity
# map (Rising -> Negative, Falling -> Positive). The S12-06 half of the
# same census adjudicated the semantics: "Edge" in the pulse-width
# panel is the TERMINATING edge — the width is the half-pulse that
# ENDS on the selected edge, so a rising edge closes a LOW pulse
# (Negative) and a falling edge closes a HIGH pulse (Positive). The
# label/tooltip landed in R49; what never landed is the GOLDEN the
# census asked for: a pinned proof that the classic spec engine
# (PulseWidthTrigger, the tested reference) and the live UI door
# (PulseWidthRule's mapping into the unified WaveformRuleStream) name
# the SAME pulses and fire at the SAME indices. This mirror is that
# proof's executable spec, run BEFORE the console cards were written:
#
#   * the classic engine, modeled exactly (the prev-pair crossing
#     rule, the either-direction last edge, the raw-index fire);
#   * the rule engine's Width case, modeled exactly (the Schmitt
#     level machine at Hysteresis = 0, the R49 level-stamp — the
#     ceiling of the interpolated crossing, the opener-direction
#     polarity match, Inside/Outside, the seed that owns index 0);
#   * the UI's own mapping (Rising->Negative, Falling->Positive,
#     Both->Either; LessThan->Outside[t, inf], GreaterThan->
#     Outside[0, t], InRange->Inside, OutOfRange->Outside).
#
# The honest boundary: a sample sitting EXACTLY on the level diverges
# (the Schmitt machine closes at <= level, the classic pair rule needs
# strictly below) — named in L8, not papered over; the agreement class
# is at-level-free streams, which is every practical bench signal.
# =====================================================================

import math

FS = 1_000_000.0          # the census golden's own rate: 1 sample = 1 us
LEVEL = 0.0


# ---------------------------------------------------------------------
# the classic spec engine (AdvancedTrigger.cs, PulseWidthTrigger)
# ---------------------------------------------------------------------
class ClassicPulse(object):
    def __init__(self, level, edge, cond, threshold, wmin, wmax, fs):
        self.level = level
        self.edge = edge            # 'rising' | 'falling' | 'both'
        self.cond = cond            # 'lt' | 'gt' | 'in' | 'out'
        self.t = threshold
        self.wmin = wmin
        self.wmax = wmax
        self.fs = fs
        self.has_prev = False
        self.prev = 0.0
        self.has_last = False
        self.last_edge = 0

    def reset(self):
        self.__init__(self.level, self.edge, self.cond, self.t,
                      self.wmin, self.wmax, self.fs)

    def meets(self, w):
        if self.cond == 'lt':
            return w < self.t
        if self.cond == 'gt':
            return w > self.t
        if self.cond == 'in':
            return self.wmin <= w <= self.wmax
        return w < self.wmin or w > self.wmax   # 'out'

    def feed(self, i, s):
        r = -1
        if self.has_prev:
            rising = self.prev < self.level and s >= self.level
            falling = self.prev >= self.level and s < self.level
            if rising or falling:
                qualifies = ((self.edge == 'rising' and rising)
                             or (self.edge == 'falling' and falling)
                             or self.edge == 'both')
                if qualifies and self.has_last:
                    w = (i - self.last_edge) / self.fs
                    if self.meets(w):
                        r = i
                self.has_last = True
                self.last_edge = i
        self.prev = s
        self.has_prev = True
        return r


# ---------------------------------------------------------------------
# the unified rule engine's Width case (TriggerCombo.cs,
# WaveformRuleStream, Hysteresis = 0, holdoff = 0)
# ---------------------------------------------------------------------
class RulePulse(object):
    def __init__(self, level, polarity, mode, wmin, wmax, fs):
        self.level = level
        self.pol = polarity         # 'positive' | 'negative' | 'either'
        self.mode = mode            # 'inside' | 'outside'
        self.wmin = wmin
        self.wmax = wmax
        self.fs = fs
        self.seeded = False
        self.high = False
        self.has_last = False
        self.last_ix = 0
        self.last_rising = False
        self.has_below = False
        self.below_ix = 0
        self.below_v = 0.0
        self.has_above = False
        self.above_ix = 0
        self.above_v = 0.0

    def reset(self):
        self.__init__(self.level, self.pol, self.mode, self.wmin,
                      self.wmax, self.fs)

    def stamp(self, i, s, rising):
        # StampAtLevel: the ceiling of the interpolated level crossing
        # between the tracker entry (strictly on the start side) and the
        # current sample; the old law's index when no tracker entry.
        if rising:
            if not self.has_below:
                return i
            px, pv = self.below_ix, self.below_v
            if not (pv < self.level and s >= self.level):
                return i
            denom = s - pv
        else:
            if not self.has_above:
                return i
            px, pv = self.above_ix, self.above_v
            if not (pv > self.level and s <= self.level):
                return i
            denom = pv - s
        if denom <= 0:
            return i
        frac = ((self.level - pv) / denom) if rising else ((pv - self.level) / denom)
        if frac < 0.0:
            frac = 0.0
        if frac > 1.0:
            frac = 1.0
        pos = px + frac
        st = long_ceil(pos)
        if st < px + 1:
            st = px + 1
        if st > i:
            st = i
        return st

    def track(self, i, s):
        # TrackStampRefs, AFTER the machine, every sample
        if s < self.level:
            self.has_below = True
            self.below_ix = i
            self.below_v = s
        elif s > self.level:
            self.has_above = True
            self.above_ix = i
            self.above_v = s

    def feed(self, i, s):
        if not self.seeded:
            # the seed owns index 0: the level machine starts, the first
            # sample never crosses, never fires
            self.seeded = True
            self.high = s >= self.level
            self.track(i, s)
            return -1
        rising = (not self.high) and s >= self.level
        falling = self.high and s <= self.level
        if rising:
            self.high = True
        elif falling:
            self.high = False
        else:
            self.track(i, s)
            return -1
        st = self.stamp(i, s, rising)
        fire = -1
        if self.has_last:
            fm = (self.pol == 'either'
                  or (self.pol == 'positive' and self.last_rising)
                  or (self.pol == 'negative' and not self.last_rising))
            if fm:
                w = (st - self.last_ix) / self.fs
                if self.mode == 'inside':
                    hit = self.wmin <= w <= self.wmax
                else:
                    hit = w < self.wmin or w > self.wmax
                if hit:
                    fire = st
        self.has_last = True
        self.last_ix = st
        self.last_rising = rising
        self.track(i, s)
        return fire


def long_ceil(x):
    c = int(math.ceil(x))
    return c


# ---------------------------------------------------------------------
# the UI's own mapping (OscilloscopeWindow, PulseWidthRule)
# ---------------------------------------------------------------------
def ui_map(edge, cond, t, wmin, wmax):
    """PulseWidthRule: edge -> polarity, condition -> Inside/Outside."""
    pol = {'rising': 'negative', 'falling': 'positive', 'both': 'either'}[edge]
    if cond == 'lt':
        return pol, 'outside', t, float('inf')
    if cond == 'gt':
        return pol, 'outside', 0.0, t
    if cond == 'out':
        return pol, 'outside', wmin, wmax
    return pol, 'inside', wmin, wmax       # 'in'


def classic(edge, cond, t=100e-6, wmin=0.0, wmax=0.0):
    return ClassicPulse(LEVEL, edge, cond, t, wmin, wmax, FS)


def rule_for(edge, cond, t=100e-6, wmin=0.0, wmax=0.0):
    pol, mode, mn, mx = ui_map(edge, cond, t, wmin, wmax)
    return RulePulse(LEVEL, pol, mode, mn, mx, FS)


def run(eng, x):
    return [f for f in (eng.feed(i, s) for i, s in enumerate(x)) if f >= 0]


# ---------------------------------------------------------------------
# vectors
# ---------------------------------------------------------------------
def train(high_us, low_us, periods, start='low', lo=-1.0, hi=1.0):
    """A rectangular train; at-level-free when lo < 0 < hi."""
    x = []
    if start == 'low':
        first, second = low_us, high_us
        a, b = lo, hi
    else:
        first, second = high_us, low_us
        a, b = hi, lo
    for _ in range(periods):
        x.extend([a] * first)
        x.extend([b] * second)
    return x


def sloped(periods=6):
    """A triangle wave (40 us down / 40 us up) — the crossing sits
    BETWEEN samples with frac != 0.5 (the interpolation's own math)."""
    x = []
    for _ in range(periods):
        for k in range(40):                 # +1.0 -> -1.0
            x.append(1.0 - 2.0 * (k + 0.5) / 40.0)
        for k in range(40):                 # -1.0 -> +1.0
            x.append(-1.0 + 2.0 * (k + 0.5) / 40.0)
    return x


# the census's own golden: 50 us positive pulses, 50 us gaps, 1 MHz
CENSUS = train(50, 50, 10, start='low')     # rising at 50, 150, ..., 950
LOW120 = train(50, 120, 6, start='low')     # the LOW side is 120 us
HIGH120 = train(120, 50, 6, start='low')    # the HIGH side is 120 us
SLOPED = sloped()


def edges(x, kind):
    """The raw crossing indices (the classic's pair rule)."""
    out = []
    for i in range(1, len(x)):
        rising = x[i - 1] < LEVEL and x[i] >= LEVEL
        falling = x[i - 1] >= LEVEL and x[i] < LEVEL
        if (kind == 'rising' and rising) or (kind == 'falling' and falling) \
                or (kind == 'both' and (rising or falling)):
            out.append(i)
    return out


# =====================================================================
# the laws
# =====================================================================
LAWS = []


def law(num, name, ok, detail):
    LAWS.append((num, name, ok, detail))
    tag = 'PASS' if ok else 'FAIL'
    print('[%s] L%-2d %s -- %s' % (tag, num, name, detail))


# L1 -- the terminating edge, rising half
f_low = run(classic('rising', 'lt'), LOW120)
f_high = run(classic('rising', 'lt'), HIGH120)
law(1, 'THE TERMINATING EDGE (rising)',
    len(f_low) == 0 and len(f_high) > 0,
    'Edge=Rising measures the LOW half-pulse (the pulse that ENDS on the '
    'rising edge): the 120us-LOW train never fires at <100us (%d fires), '
    'the 50us-LOW train does (%d fires) -- the width follows the LOW side '
    'alone' % (len(f_low), len(f_high)))

# L2 -- the falling twin
g_low = run(classic('falling', 'lt'), LOW120)
g_high = run(classic('falling', 'lt'), HIGH120)
law(2, 'THE FALLING TWIN',
    len(g_low) > 0 and len(g_high) == 0,
    'Edge=Falling measures the HIGH half-pulse: the same two trains, '
    'mirrored -- %d fires on the 50us-HIGH train, 0 on the 120us-HIGH '
    'train' % len(g_low))

# L3 -- the census's own golden
cf = run(classic('rising', 'lt'), CENSUS)
ris = edges(CENSUS, 'rising')
fal = edges(CENSUS, 'falling')
law(3, 'THE CENSUS GOLDEN',
    cf == [i for i in ris if i > ris[0]]
    and not set(cf) & set(fal)
    and len(cf) == 9,
    'the 50us positive train, Rising, <100us: fires at the RISING edges '
    '150..950 (9 fires; the first rising has no observed opener), never at '
    'a falling edge -- the measured pulse is the NEGATIVE one, exactly the '
    'ends-on-the-selected-edge convention the S12-06 adjudication named')

# L4 -- the UI mapping is the closing-edge NAMES, not an inversion
mism = []
for edge in ('rising', 'falling', 'both'):
    pol, _, _, _ = ui_map(edge, 'lt', 100e-6, 0, 0)
    want = {'rising': 'negative', 'falling': 'positive', 'both': 'either'}[edge]
    if pol != want:
        mism.append(edge)
law(4, 'THE UI MAPPING IS THE CLOSING-EDGE NAMES',
    not mism,
    'PulseWidthRule maps Rising->Negative, Falling->Positive, Both->Either: '
    'the polarity NAMES the pulse that ends on the selected edge -- the '
    '"inversion" the census suspected is the terminating-edge convention '
    '(proved the same names measure the same pulses by L5)')

# L5 -- the two-door agreement (the round's own heart)
agree = []
cases = [(e, c) for e in ('rising', 'falling', 'both')
         for c in ('lt', 'gt', 'in', 'out')]
for name, x in (('census', CENSUS), ('low120', LOW120),
                ('high120', HIGH120), ('sloped', SLOPED)):
    for e, c in cases:
        a = run(classic(e, c, 100e-6, 40e-6, 150e-6), x)
        b = run(rule_for(e, c, 100e-6, 40e-6, 150e-6), x)
        if a != b:
            agree.append((name, e, c, a[:4], b[:4]))
law(5, 'THE TWO-DOOR AGREEMENT',
    not agree,
    'the classic spec engine and the live UI door (the mapped unified rule '
    'engine, Hysteresis=0) fire at IDENTICAL indices: %d vectors x %d '
    'engine configs, zero disagreements (at-level-free streams -- the '
    'boundary is L8\'s own)' % (4, len(cases)))

# L6 -- the stamp IS the raw index (per-sample feeding)
a = run(classic('rising', 'in', 0, 30e-6, 60e-6), SLOPED)
b = run(rule_for('rising', 'in', 0, 30e-6, 60e-6), SLOPED)
law(6, 'THE STAMP IS THE RAW INDEX',
    a == b and len(a) > 0,
    'on the sloped train (the level crossing between samples, frac != 0.5) '
    'the R49 level-stamp (the ceiling of the interpolated crossing) equals '
    'the classic\'s raw crossing index on every fire (%d fires, identical '
    'lists)' % len(a))

# L7 -- the honest head (no observed opener, on either door)
head = []
for name, x in (('born-low', [-1.0] * 30 + [1.0] * 30 + [-1.0] * 30),
                ('born-high', [1.0] * 30 + [-1.0] * 30 + [1.0] * 30),
                ('at-level-head', [0.0] + [1.0] * 30 + [-1.0] * 30 + [1.0] * 30)):
    for e in ('rising', 'falling'):
        ca = run(classic(e, 'lt', 1.0, 0, 0), x)   # < 1 s: everything fires
        rb = run(rule_for(e, 'lt', 1.0, 0, 0), x)
        if ca != rb:
            head.append((name, e, ca, rb))
law(7, 'THE HONEST HEAD',
    not head,
    'a pulse whose OPENING edge was never observed never fires, on either '
    'door -- the classic has no last edge, the rule engine\'s seed owns '
    'index 0 and the first crossing only opens: born-low, born-high and '
    'the at-level head all agree')

# L8 -- the at-level boundary (the named difference)
x_at = [0.8, 0.0, 0.0, 0.8, 0.8, -0.2, 0.8]   # a sample exactly ON the level
ca = run(classic('falling', 'lt', 1.0, 0, 0), x_at)
rb = run(rule_for('falling', 'lt', 1.0, 0, 0), x_at)
law(8, 'THE AT-LEVEL BOUNDARY (named, not papered)',
    ca != rb,
    'a sample sitting EXACTLY on the level diverges: the Schmitt machine '
    'closes at <= level (fires at the dip), the classic\'s pair rule needs '
    'strictly below (sees no edge) -- classic %r vs rule %r; both '
    'deterministic, the agreement class of L5 is at-level-free streams'
    % (ca, rb))

# L9 -- the condition table (strict/inclusive, both doors)
def two_pulse(w_us):
    """low 20 us, HIGH w_us, low 20 us, HIGH 20 us -- the falling at the
    end of the first HIGH pulse measures w_us."""
    return [-1.0] * 20 + [1.0] * w_us + [-1.0] * 20 + [1.0] * 20 + [-1.0] * 20

tbl_bad = []
for w in (60, 100, 150):                      # us, the measured pulse
    x = two_pulse(w)
    first_fall = 20 + w                       # the falling that closes the w-us pulse
    verdicts = {}
    for c in ('lt', 'gt', 'in', 'out'):
        a = run(classic('falling', c, 100e-6, 100e-6, 150e-6), x)
        b = run(rule_for('falling', c, 100e-6, 100e-6, 150e-6), x)
        if a != b:
            tbl_bad.append(('doors', w, c))
        verdicts[c] = first_fall in a         # THIS pulse's own verdict
    # the table itself: strict <, strict >, inclusive in, strict out
    want = {'lt': w < 100, 'gt': w > 100,
            'in': 100 <= w <= 150, 'out': w < 100 or w > 150}
    for c in verdicts:
        if verdicts[c] != want[c]:
            tbl_bad.append(('table', w, c, verdicts[c], want[c]))
law(9, 'THE CONDITION TABLE',
    not tbl_bad,
    'LessThan(t) is strict, GreaterThan(t) strict, InRange inclusive, '
    'OutOfRange the strict complement -- and the UI\'s Inside/Outside '
    'mapping reproduces the classic table exactly: the boundary widths '
    '60/100/150us refuse and fire per strictness on BOTH doors (%d '
    'disagreements)' % len(tbl_bad))

# L10 -- Both/Either is the union, and Reset replays identically
x = train(50, 90, 5, start='low')
u_r = run(classic('rising', 'lt'), x)
u_f = run(classic('falling', 'lt'), x)
u_b = run(classic('both', 'lt'), x)
e_r = run(rule_for('rising', 'lt'), x)
e_b = run(rule_for('both', 'lt'), x)
ce = classic('both', 'lt'); re_ = rule_for('both', 'lt')
run(ce, x); run(re_, x)
ce.reset(); re_.reset()
replay_same = (run(ce, x) == u_b and run(re_, x) == u_b)
law(10, 'BOTH/ETHER IS THE UNION, RESET REPLAYS',
    sorted(set(u_r) | set(u_f)) == sorted(u_b)
    and e_b == u_b and replay_same,
    'Edge=Both fires on either closing edge = the union of the directed '
    'fire sets (%d+%d -> %d), the Either-polarity rule agrees, and Reset '
    'returns both engines to the initial state -- the replay is identical'
    % (len(u_r), len(u_f), len(u_b)))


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
