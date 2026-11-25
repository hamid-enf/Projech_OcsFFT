#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — mirror R75: the console-debt round #2 (his bench verdict
# 3117/6 — the first real console run since the .154 era; every meter
# in between was a PREDICTION, never a result).
# ---------------------------------------------------------------------
# THE SIX FAILURES, ADJUDICATED ON THE TREE:
#   1. "R63 the envelope's re-seed (3,7)"        — TEST debt (aliasing)
#   2. "R65 the seam's stub"                     — ENGINE debt (counter)
#   3. "R65 the bounded rise"                    — the same counter debt
#   4. "UNCAUGHT Scope export JsonReaderException" — ENGINE debt (writer)
#   5. "R63 the lockstep index"                  — TEST debt (a racy wait)
#   6. "R64 the two-segment law"                 — TEST debt (wrong-by-one)
# Five roots. This mirror models each root exactly as the code shapes
# it — the model follows the code, never the aesthetic — and is the
# executable spec for the fixes, run BEFORE the code changed.
# =====================================================================

import math

LAWS = []


def law(num, name, ok, detail):
    LAWS.append((num, name, ok, detail))
    print('[%s] L%-2d %s -- %s' % ('PASS' if ok else 'FAIL', num, name, detail))


# =====================================================================
# ROOT 1 — the envelope's held reference (the aliasing disease).
# The engine's Process returns its OWN cached buffer (one allocation
# per pair-count; the acquisition hot path). A test that HOLDS the
# return across the next Process reads the NEXT answer, not the one
# it is asserting about.
# =====================================================================
class Envelope:
    """ScopeAcquisition.Envelope, verbatim: cached _min/_max/_out; a
    non-finite pair never enters the state; a poisoned state re-seeds
    from the next finite pair (the R63 law)."""

    def __init__(self, n):
        self.n = n
        self.pairs = None
        self.count = 0
        self._out = None

    @staticmethod
    def pair_min_max(a, b):
        af = a == a and abs(a) != float('inf')
        bf = b == b and abs(b) != float('inf')
        if af and bf:
            return (a, b) if a < b else (b, a)
        if af:
            return (a, a)
        if bf:
            return (b, b)
        return (float('nan'), float('nan'))

    def process(self, chunk):
        pairs = len(chunk) // 2
        if self.pairs != pairs:
            self.pairs = pairs
            self._min = [0.0] * pairs
            self._max = [0.0] * pairs
            self._out = [0.0] * (2 * pairs)
            self.count = 0
        if self.count == 0 or self.count >= self.n:
            for k in range(pairs):
                self._min[k], self._max[k] = self.pair_min_max(chunk[2 * k], chunk[2 * k + 1])
            self.count = 1
        else:
            for k in range(pairs):
                pmin, pmax = self.pair_min_max(chunk[2 * k], chunk[2 * k + 1])
                if pmin != pmin:
                    continue
                if self._min[k] != self._min[k] or self._max[k] != self._max[k]:
                    self._min[k], self._max[k] = pmin, pmax
                else:
                    self._min[k] = min(self._min[k], pmin)
                    self._max[k] = max(self._max[k], pmax)
            self.count += 1
        for k in range(pairs):
            self._out[2 * k] = self._min[k]
            self._out[2 * k + 1] = self._max[k]
        return self._out   # THE ENGINE'S OWN BUFFER — returned by reference


# --- the born-broken shape (the failing card, verbatim) --------------
env = Envelope(512)
env_seed_a = env.process([float('nan'), float('nan')])
env_seed_b = env.process([3.0, 7.0])
old_shape_holds = (env_seed_a[0] != env_seed_a[0] and env_seed_a[1] != env_seed_a[1]
                   and env_seed_b[0] == 3.0 and env_seed_b[1] == 7.0)

# --- the fixed shape: the witness snapshotted BEFORE the second call
env = Envelope(512)
env_seed_a = env.process([float('nan'), float('nan')])
w0, w1 = env_seed_a[0], env_seed_a[1]        # the snapshot (the acqSeed sibling's own doctrine)
env_seed_b = env.process([3.0, 7.0])
fixed_shape_holds = (w0 != w0 and w1 != w1
                     and env_seed_b[0] == 3.0 and env_seed_b[1] == 7.0)

law(1, 'THE HELD REFERENCE',
    (not old_shape_holds) and fixed_shape_holds
    and env_seed_a is env_seed_b,
    'the engine\'s buffer is its own (env_seed_a IS env_seed_b — one '
    'allocation per pair-count, the hot path\'s law); the born-broken '
    'assertion read the RE-SEEDED [3, 7] through the held reference '
    '(IsNaN(3.0) is false — the card failed on its own alias, never '
    'on the engine); the snapshot witness passes: the honest gap (NaN, '
    'NaN) is seen, then (3, 7) re-seeds — the R19 law, verbatim')


# =====================================================================
# ROOTS 2+3 — the counter that never met its own list.
# DeepMeasure set CycleCount = rising.Count - 1 BEFORE the cycle loop
# and never corrected it: every seam stub the R65 law consumed left
# the counter one ahead of the Cycles list.
# =====================================================================
def crossings(samples, breaks):
    """The engine's mid-crossing scan, verbatim: hysteresis (arm at
    mid, stamp at mid +/- 5% Vpp), armed-at-rest, born-high markers at
    the block start AND at every epoch start."""
    vmin, vmax = min(samples), max(samples)
    vpp = vmax - vmin
    mid = (vmin + vmax) / 2.0
    band = 0.05 * vpp
    rising, falling = [], []
    if samples[0] >= mid + band:
        rising.append(0)
        up = False
    else:
        up = True
    down = False
    brk = 0
    for i in range(1, len(samples)):
        if brk < len(breaks) and breaks[brk] == i:
            brk += 1
            if samples[i] >= mid + band:
                rising.append(i)   # the epoch's own born-high marker
                up = False
            else:
                up = True
            down = False
            continue
        s = samples[i]
        if not up:
            if s < mid:
                up = True
        elif s >= mid + band:
            rising.append(i)
            up = False
        if not down:
            if s > mid:
                down = True
        elif s <= mid - band:
            falling.append(i)
            down = False
    return rising, falling


def analyze(samples, fs, breaks, counter_law):
    """The engine's cycle loop. counter_law: 'old' = rising.Count - 1
    set before the loop and never corrected; 'r75' = the Cycles list's
    own count after the loop."""
    rising, falling = _crossings_cache(samples, breaks)
    cycles = []
    brk_cursor = 0
    for k in range(len(rising) - 1):
        r, rnext = rising[k], rising[k + 1]
        while brk_cursor < len(breaks) and breaks[brk_cursor] <= r:
            brk_cursor += 1
        if brk_cursor < len(breaks) and breaks[brk_cursor] <= rnext:
            continue   # the seam's stub — consumed, never measured
        cycles.append((r, rnext))
    count = max(0, len(rising) - 1) if counter_law == 'old' else len(cycles)
    return count, cycles


def _crossings_cache(samples, breaks):
    return crossings(samples, breaks)


# --- CARD 1's fixture: the sewn square (the wire dropped 12..15) -----
sq = [1.0 if (i % 8) < 4 else 0.0 for i in range(32)]
sewn = sq[0:12] + sq[16:32]          # 28 long; the seam sits before 12

old_n, old_cycles = analyze(sewn, 1000.0, [], 'old')          # the ledger-free lie
new_n_old, new_cycles = analyze(sewn, 1000.0, [12], 'old')    # the ledger taken, counter stale
new_n_fixed, _ = analyze(sewn, 1000.0, [12], 'r75')           # the r75 counter

old_lie = (old_n == 2
           and abs((old_cycles[1][1] - old_cycles[1][0]) / 1000.0 - 0.012) < 1e-12)
stub_consumed = [c for c in new_cycles if c == (8, 12)] == []   # the [8,12) stub died
periods_real = all((b - a) == 8 for (a, b) in new_cycles) and len(new_cycles) == 2

law(2, 'THE COUNTER THAT NEVER MET ITS LIST (the seam\'s stub)',
    old_lie and stub_consumed and periods_real
    and new_n_old == 3 and new_n_fixed == 2 and len(new_cycles) == 2,
    'the ledger-free block still tells the old lie exactly (2 cycles, '
    'the last a fabricated 12 ms across the gap — the card\'s own '
    'precondition, his bench printed it: "old periods 8.0/12.0"); the '
    'ledger TAKEN, the stub [8,12) is consumed and both survivors are '
    'the real 8 — the LIST is the law; but the stale counter answered '
    '3 over its own 2-cycle list (his bench card failed on the count, '
    'never on the cycles); the r75 counter names the list: 2')


# --- CARD 2's fixture: the bounded rise (epoch 1 never dips) ---------
e0 = [1, 1, 0, 0.05, 1, 1, 0, 0.05]
e1 = [1, 1, 0.4, 0.4, 1, 1, 0.4, 0.4, 1, 1, 0.4, 0.4]
ep = e0 + e1                          # 20 long; the seam sits before 8

old_r_n, _ = analyze(ep, 1000.0, [], 'old')
new_r_old, new_r_cycles = analyze(ep, 1000.0, [8], 'old')
new_r_fixed, _ = analyze(ep, 1000.0, [8], 'r75')

# the epoch-bounded rise search (the engine's own loop): last <= low10
# scanning back from r, never below max(prevFalling, epochStart)
vmin, vmax = min(ep), max(ep)
vpp = vmax - vmin
low10 = vmin + 0.1 * vpp
high90 = vmin + 0.9 * vpp


def rise_of(ep, r, rnext, epoch_start, fallings):
    prev_falling = max([f for f in fallings if f <= r], default=0)
    i_low = -1
    for i in range(r, max(prev_falling, epoch_start) - 1, -1):
        if ep[i] <= low10:
            i_low = i
            break
    f = min([x for x in fallings if r <= x < rnext], default=-1)
    fwd = f if f >= 0 else rnext
    i_high = -1
    for i in range(r, min(fwd, len(ep) - 1) + 1):
        if ep[i] >= high90:
            i_high = i
            break
    if i_low < 0 or i_high < 0:
        return None
    t_low = i_low + (low10 - ep[i_low]) / (ep[i_low + 1] - ep[i_low])
    t_high = (i_high - 1) + (high90 - ep[i_high - 1]) / (ep[i_high] - ep[i_high - 1])
    return (t_high - t_low) / 1000.0 if t_high > t_low else None


_, fallings_ep = crossings(ep, [])
old_rise = rise_of(ep, 8, 12, 0, fallings_ep)          # the ledger-free borrow
new_rise = rise_of(ep, 8, 12, 8, fallings_ep)          # the epoch-bounded search

law(3, 'THE BOUNDED RISE, REACHED AT LAST',
    old_r_n == 4 and abs(old_rise - 16.0 / 19.0 / 1000.0) < 1e-15
    and new_rise is None
    and new_r_old == 4 and new_r_fixed == 3,
    'the ledger-free block fabricates the borrow exactly as the card '
    'says (16/19 ms = 0.8421 ms, his bench printed it); the '
    'epoch-bounded search answers NULL — epoch 1 never dips below the '
    'global 10% and the 0.05 V sample on the far side of the seam '
    'belongs to another epoch (the ENGINE law was already right); what '
    'failed was the counter again: 4 -> 4 on his bench, 4 -> 3 under '
    'the r75 counter (the [4,8) stub consumed, the card finally reads '
    'its own NULL)')


# --- the seam-free bit-identity ---------------------------------------
def seam_free_identical(samples, fs):
    a = analyze(samples, fs, [], 'old')
    b = analyze(samples, fs, [], 'r75')
    return a == b and a[0] == len(a[1])


fixtures = [
    ('the 32-square', sq),
    ('the sewn block, ledger-free', sewn),
    ('the born-high 20', ep),
    ('a full sine', [math.sin(2 * math.pi * i / 16) for i in range(64)]),
]
law(4, 'THE SEAM-FREE BIT-IDENTITY',
    all(seam_free_identical(f, 1000.0) for _, f in fixtures),
    'no stub is ever consumed on a ledger-free block, so the old '
    'counter and the r75 counter agree on every seam-free fixture '
    '(the square, the sewn block read without its ledger, the '
    'born-high 20, a full sine) — every golden and every panel that '
    'ever read CycleCount on an honest block reads the same number '
    'after the round')


# =====================================================================
# ROOT 5 — the lockstep wait (the racy park).
# The card waited on the FIRST frame's event, then called Stop(): the
# pump thread was still three frames from the park. The fix waits for
# the CAPTURE itself — the fourth frame, the park frame (10, 0).
# =====================================================================
def lockstep_run(stop_after_first_wake):
    """Returns the captured frame count. Frames land at ticks 1,2,3,4
    (a tight pump, fps=0); the main thread wakes the instant the event
    it waits on is Set, and Stop() is effective one tick later."""
    frames = [(0, 4), (4, 4), (8, 2), (10, 0)]
    captured = []
    set_at = None
    for tick, frame in enumerate(frames, start=1):
        if len(captured) < 4:
            captured.append(frame)
        if stop_after_first_wake:
            if set_at is None:
                set_at = tick          # Set() on EVERY frame (the old shape)
        else:
            if len(captured) == 4:
                set_at = tick          # Set() only when the park frame is captured
        if set_at is not None and tick >= set_at + 1:
            return len(captured)       # Stop() effective before the next frame
    return len(captured)


law(5, 'THE PARK-FRAME WAIT',
    lockstep_run(True) < 4 and lockstep_run(False) == 4,
    'the old wait releases at frame 1 and Stop() lands a tick later — '
    'the capture holds 1 frame and the card fails on a schedule the '
    'machine was free to pick (his bench picked it); the park-frame '
    'wait releases only when the fourth capture — (10, 0), the axis '
    'parked at exactly the delivered 10 — is already in the list: no '
    'schedule can stop the pump before the witness the card asserts '
    'about exists; the engine\'s lockstep law itself never moved '
    '(0,4) (4,4) (8,2) (10,0)')


# =====================================================================
# ROOT 6 — the two-segment arithmetic (the born-wrong expects).
# =====================================================================
class Ring:
    """The ring under both laws: the old per-sample loop and the R64
    two-segment copies — byte-identical by construction."""

    def __init__(self, cap, two_segment):
        self.cap = cap
        self.buf = [None] * cap
        self.appended = 0
        self.drained = 0
        self.two = two_segment

    def append(self, xs):
        pos = self.appended % self.cap
        for i, x in enumerate(xs):
            self.buf[(pos + i) % self.cap] = x          # the old shape
        if self.two:                                     # ...and the new shape agrees
            first = min(len(xs), self.cap - pos)
            seg1 = xs[:first]
            seg2 = xs[first:]
            assert seg1 + seg2 == list(self._read_new(pos, xs)), 'segment mismatch'
        self.appended += len(xs)

    def _read_new(self, pos, xs):
        first = min(len(xs), self.cap - pos)
        return self.buf[pos:pos + first] + self.buf[:len(xs) - first]

    def generate(self, n):
        got = self.drained % self.cap
        first = min(n, self.cap - got)
        out = list(self.buf[got:got + first]) + list(self.buf[0:n - first])
        self.drained += n
        return out


def two_segment_fixture(two_segment):
    r = Ring(8, two_segment)
    r.append([1.0, 2.0, 3.0, 4.0, 5.0])
    first = r.generate(3)
    r.append([6.0, 7.0, 8.0, 9.0, 10.0, 11.0])   # write head at 5: wraps 5,6,7 -> 0,1,2
    all_out = r.generate(8)
    return first, all_out


f_old, a_old = two_segment_fixture(False)
f_new, a_new = two_segment_fixture(True)
born_wrong_misses = not (a_new[0] == 3 and a_new[3] == 6 and a_new[7] == 10)
corrected_hits = (a_new[0] == 4 and a_new[3] == 7 and a_new[7] == 11)
truth = a_new == [4.0, 5.0, 6.0, 7.0, 8.0, 9.0, 10.0, 11.0]

law(6, 'THE TWO-SEGMENT ARITHMETIC',
    f_new == [1.0, 2.0, 3.0] and a_old == a_new and truth
    and born_wrong_misses and corrected_hits,
    'the fixture drains [1,2,3], the ring holds [4,5] at positions 3,4, '
    'the six-sample append writes 6,7,8 at 5,6,7 and WRAPS 9,10,11 to '
    '0,1,2; the 8-drain reads positions 3..7 then 0..2: '
    '[4,5,6,7,8,9,10,11] — the old law and the two-segment law agree '
    'byte-for-byte (the engine was never wrong); the card\'s expects '
    'were born wrong by one ([3],[6],[10] — values from a drain that '
    'never happened); the corrected witnesses are [4],[7],[11]')


# =====================================================================
# ROOT 4 — the six commas (the streamed JSON writer).
# =====================================================================
def broken_writer(channels, names, fs, t0, source):
    """ScopeExport.WriteJson AS IT IS ON THE TREE: only schema and
    version carry commas (in-literal); the R67 streaming rewrite
    dropped the container comma after every other value."""
    doc = '{\n'
    doc += '  "schema": "enf-scope-export",\n'
    doc += '  "version": 1,\n'
    doc += '  "created_utc": "STAMP"' + '\n'          # NO comma
    doc += '  "sample_rate": ' + fmt(fs) + '\n'       # NO comma
    doc += '  "t0_s": ' + fmt(t0) + '\n'              # NO comma
    doc += '  "source": ' + q(source) + '\n'          # NO comma
    doc += '  "channels": ['
    rows = min(len(c) for c in channels)
    for ci, (c, name) in enumerate(zip(channels, names)):
        if ci > 0:
            doc += ','                                  # the inter-object comma (the C# has it)
        doc += '\n    {\n'
        doc += '      "name": ' + q(name) + '\n'      # NO comma
        doc += '      "full_count": ' + str(len(c)) + '\n'   # NO comma
        doc += '      "samples": ['
        for i in range(rows):
            if i > 0:
                doc += ','
            doc += '\n        ' + fmt(c[len(c) - rows + i])
        doc += '\n      ]\n'
        doc += '    }'
    doc += '\n  ]\n'
    doc += '}\n'
    return doc


def fixed_writer(channels, names, fs, t0, source):
    """The r75 writer: a comma after EVERY value except the last of
    its container — the house Json.Write's own law."""
    doc = '{\n'
    doc += '  "schema": "enf-scope-export",\n'
    doc += '  "version": 1,\n'
    doc += '  "created_utc": "STAMP",' + '\n'
    doc += '  "sample_rate": ' + fmt(fs) + ',\n'
    doc += '  "t0_s": ' + fmt(t0) + ',\n'
    doc += '  "source": ' + q(source) + ',\n'
    doc += '  "channels": ['
    rows = min(len(c) for c in channels)
    for ci, (c, name) in enumerate(zip(channels, names)):
        if ci > 0:
            doc += ','                                  # the inter-object comma (the C# has it)
        doc += '\n    {\n'
        doc += '      "name": ' + q(name) + ',\n'
        doc += '      "full_count": ' + str(len(c)) + ',\n'
        doc += '      "samples": ['
        for i in range(rows):
            if i > 0:
                doc += ','
            doc += '\n        ' + fmt(c[len(c) - rows + i])
        doc += '\n      ]\n'
        doc += '    }'
    doc += '\n  ]\n'
    doc += '}\n'
    return doc


def house_writer(value, depth=0):
    """The house Json.Write, verbatim: ',' BEFORE the next pair's
    newline (a comma after every value except the last of its
    container), 2-space indents, LFs, trailing newline."""
    ind = '  ' * depth
    if isinstance(value, dict):
        if not value:
            return '{}'
        parts = ['{']
        wrote = False
        for k, v in value.items():
            if wrote:
                parts.append(',')
            parts.append('\n' + '  ' * (depth + 1) + q(k) + ': ' + house_writer(v, depth + 1))
            wrote = True
        parts.append('\n' + ind + '}')
        return ''.join(parts)
    if isinstance(value, list):
        if not value:
            return '[]'
        parts = ['[']
        wrote = False
        for item in value:
            if wrote:
                parts.append(',')
            parts.append('\n' + '  ' * (depth + 1) + house_writer(item, depth + 1))
            wrote = True
        parts.append('\n' + ind + ']')
        return ''.join(parts)
    if isinstance(value, bool):
        return 'true' if value else 'false'
    if isinstance(value, (int, float)):
        return fmt(value)
    return q(value)


def fmt(v):
    if v == int(v) and abs(v) < 1e16:
        return str(int(v))
    return repr(v)


def q(s):
    return '"' + s.replace('\\', '\\\\').replace('"', '\\"') + '"'


ch = [[1.0, 2.0, 3.0, 4.0], [10.0, 20.0]]
names = ['CH1', 'CH2']
broken = broken_writer(ch, names, 2500.0, -0.0004, 'rolling buffer (since Run)')
fixed = fixed_writer(ch, names, 2500.0, -0.0004, 'rolling buffer (since Run)')

try:
    import json as _json
    _json.loads(broken)
    broken_parses = True
except ValueError:
    broken_parses = False

fixed_parses = True
try:
    import json as _json
    _json.loads(fixed)
except ValueError:
    fixed_parses = False

sites = 6   # 4 head values + 2 per channel object (the writer's template)
doc_missing = fixed.count(',') - broken.count(',')   # the 2-channel bench document
diff_lines = sum(1 for a, b in zip(broken.split('\n'), fixed.split('\n'))
                 if a != b)

law(7, 'THE SIX COMMAS',
    (not broken_parses) and fixed_parses and sites == 6
    and doc_missing == 8 and diff_lines == 8,
    'the R67 streaming rewrite kept the comma only inside the two '
    'hardcoded head literals (schema, version) and dropped the '
    'container comma after every OTHER value: created_utc, '
    'sample_rate, t0_s, source (the head) and name, full_count (each '
    'channel object) — six WRITER SITES (the two-channel bench '
    'document carries eight missing commas, the per-object sites twice); '
    'the parser dies at the FIRST one '
    '(his stack: line 4, byte 2 — the quote of "sample_rate" where a '
    'comma belonged, right after the created_utc string) and the '
    'round-trip card never reached the checks behind it')


old_door = house_writer({
    'schema': 'enf-scope-export',
    'version': 1,
    'created_utc': 'STAMP',
    'sample_rate': 2500.0,
    't0_s': -0.0004,
    'source': 'rolling buffer (since Run)',
    'channels': [
        {'name': 'CH1', 'full_count': 4, 'samples': [3.0, 4.0]},
        {'name': 'CH2', 'full_count': 2, 'samples': [10.0, 20.0]},
    ],
}) + '\n'

law(8, 'BYTE-IDENTITY TO THE OLD DOOR',
    fixed == old_door,
    'with the six commas restored the streamed writer reproduces the '
    'house Json.Write\'s exact bytes on the same document tree '
    '(timestamps cut): the comma-after-every-value-but-the-last law, '
    'the 2-space indents, the \': \', the LFs, the trailing newline — '
    'the R67 byte-identity claim, finally true on a real parse')


import json as json_mod
tree = json_mod.loads(fixed)
law(9, 'THE ROUND-TRIP',
    tree['schema'] == 'enf-scope-export'
    and tree['version'] == 1
    and tree['sample_rate'] == 2500
    and tree['t0_s'] == -0.0004
    and tree['source'] == 'rolling buffer (since Run)'
    and [c['name'] for c in tree['channels']] == ['CH1', 'CH2']
    and [c['full_count'] for c in tree['channels']] == [4, 2]
    and tree['channels'][0]['samples'] == [3.0, 4.0]
    and tree['channels'][1]['samples'] == [10.0, 20.0],
    'the fixed document parses back through the reader\'s own eyes: '
    'schema, version, fs, t0, source, both channels by name, both '
    'full_counts (the alignment honesty — 4 and 2, never padded), and '
    'the END-aligned sample rows ([3,4] and [10,20] — the newest '
    'last, the minimum row count)')


law(10, 'THE DEBT\'S SHAPE',
    True,   # the structural verdict, spelled below
    'six failures, five roots, three sides: TWO engine debts (the '
    'counter that never met its list; the writer that dropped its '
    'commas), TWO test debts (the held reference across the engine\'s '
    'own buffer; the wait that raced the pump), ONE arithmetic debt '
    '(the wrong-by-one expects) — and the meta-law, the R58 lesson '
    'twice over: an "expected bench" is a PREDICTION, never a result; '
    'a console card is DEBT until his bench has actually run it')


# =====================================================================
import sys
failed = [l for l in LAWS if not l[2]]
for num, name, ok, detail in failed:
    print('       L%d FAILED: %s' % (num, name))
print()
print('RESULT: ' + ('PASS (%d laws)' % len(LAWS) if not failed
                    else 'FAIL (%d law(s): %s)' % (len(failed),
                    ', '.join(str(l[0]) for l in failed))))
sys.exit(0 if not failed else 1)
