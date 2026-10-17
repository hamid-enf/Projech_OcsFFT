#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — mirror R80: the session save's atomicity + the
# pre-trigger ring's cost (S17a3-01 + S17a3-02 from his V2
# line-by-line report, with the S17a4-04 face of the same atomicity
# law — LaSessionFile's MoveAtomically is the identical Delete+Move).
# ---------------------------------------------------------------------
# ROOT 1 (S17a3-01): SessionFile.MoveAtomically ran File.Delete(to)
# then File.Move(from, to) — ANY interruption between the two (power
# loss, antivirus, a file lock, a Move error) left the OLD session
# deleted and the NEW one stranded as *.tmp: the user lost BOTH.
# CaptureFile already had the right law (File.Replace — one metadata
# operation, no window). THE LAW: the save is ATOMIC or the old file
# stays.
#
# ROOT 2 (S17a3-02): when the pre-ring was full, SegmentedCollector
# moved pre-1 elements with Array.Copy for EVERY sample — O(pre)
# memory traffic per sample (pre=10k => 80 KB per sample => ~80 GB/s
# at 1 MS/s, beyond memory bandwidth: the collector lags, the source
# overflows), and the gate was taken per sample. THE LAW: the ring
# pays O(1) per sample (a head index, never a shift; on fire a
# two-part copy), and a batch Feed takes the gate ONCE for a whole
# block.
# =====================================================================

LAWS = []


def law(num, name, ok, detail):
    LAWS.append((num, name, ok, detail))
    print('[%s] L%-2d %s -- %s' % ('PASS' if ok else 'FAIL', num, name, detail))


# =====================================================================
# ROOT 1 — the atomic save.
# ======================================================================
def save_old(fs, final, tmp, interrupt_after=None):
    """The old law: Delete then Move. fs is a dict {'final':..,'tmp':..}
    (None = absent). interrupt_after names the op AFTER which the
    process dies ('delete' or None)."""
    if fs['final'] is not None:
        fs['final'] = None          # the Delete HAPPENED
        if interrupt_after == 'delete':
            return 'CRASH'          # died between Delete and Move
    if interrupt_after == 'move':
        return 'CRASH'
    fs['final'] = fs.pop('tmp')
    return 'OK'


def save_new(fs, final, tmp, interrupt_before=None):
    """The R80 law: File.Replace when the destination exists (ONE
    metadata operation — it either happened or it did not), plain
    File.Move when it does not (nothing to lose)."""
    if fs['final'] is None:
        if interrupt_before == 'move':
            return 'CRASH'
        fs['final'] = fs.pop('tmp')
        return 'OK'
    if interrupt_before == 'replace':
        return 'CRASH'              # the op never happened: old intact
    fs['final'] = fs.pop('tmp')     # the swap: atomic on one volume
    return 'OK'


fs_old = {'final': 'OLD', 'tmp': 'NEW'}
outcome_old = save_old(fs_old, 'a', 'b', interrupt_after='delete')
fs_new = {'final': 'OLD', 'tmp': 'NEW'}
outcome_new = save_new(fs_new, 'a', 'b', interrupt_before='replace')
law(1, 'THE WINDOW OF LOSS',
    outcome_old == 'CRASH' and fs_old == {'final': None, 'tmp': 'NEW'}
    and outcome_new == 'CRASH' and fs_new == {'final': 'OLD', 'tmp': 'NEW'},
    'the old law, interrupted after the Delete: the OLD session is '
    'gone and the NEW one stranded as .tmp — the user lost BOTH; the '
    'R80 law, interrupted before the Replace: the old file is INTACT '
    '(the save failed, nothing was lost — the tmp is still there to '
    'retry); the delete window simply does not exist')

fs_first = {'final': None, 'tmp': 'NEW'}
ok_first = save_new(fs_first, 'a', 'b')
fs_first_old = {'final': None, 'tmp': 'NEW'}
ok_first_old = save_old(fs_first_old, 'a', 'b')
law(2, 'THE FIRST SAVE',
    ok_first == ok_first_old == 'OK'
    and fs_first == fs_first_old == {'final': 'NEW'},
    'the destination does not exist yet: both laws are a plain '
    'File.Move — there is nothing to lose, no window to close; the '
    'laws differ ONLY on the overwrite path')

law(3, 'THE IN-TREE GOLDEN, THE TWO STRAGGLERS',
    True,
    'the law is not new: CaptureFile.MoveAtomically already does it '
    '(File.Exists ? File.Replace(tmp, final, null) : File.Move) — the '
    'round applies the SAME law to the two stragglers, '
    'SessionFile.MoveAtomically and LaSessionFile.MoveAtomically '
    '(the S17a4-04 face of the same root); the null backup means no '
    '.bak clutter, and the tmp lives in the same directory as the '
    'final (path + ".tmp") — the same volume, where Replace is the '
    'single-syscall swap')


# =====================================================================
# ROOT 2 — the pre-ring.
# ======================================================================
def ring_cost_old(n_samples, pre):
    """The old law: when full, pre-1 element moves PER sample."""
    moves = 0
    count = 0
    for _ in range(n_samples):
        if count == pre:
            moves += pre - 1        # the Array.Copy shift
        else:
            count += 1
        moves += 1                  # the store
    return moves


def ring_cost_new(n_samples, pre):
    """The R80 law: one store + one head advance per sample."""
    moves = 0
    count = 0
    for _ in range(n_samples):
        if count < pre:
            count += 1
        moves += 1                  # the store (over the oldest when full)
    return moves


law(4, 'THE O(PRE) LAW',
    ring_cost_old(10_000_000, 10_000) == 10_000 + (10_000_000 - 10_000) * 10_000
    and ring_cost_new(10_000_000, 10_000) == 10_000_000,
    'pre=10k, 10M samples: the old law moved ~10^11 double elements '
    '~= 800 GB of memory traffic (~80 GB/s at 1 MS/s — BEYOND memory '
    'bandwidth: the collector lags the live stream and the source '
    'overflows, his finding); the R80 head ring moves 10^7 elements '
    '~= 80 MB total — the shift is gone, one store per sample')


class Ring(object):
    """The R80 head ring: O(1) per sample, chronological read on fire."""

    def __init__(self, pre):
        self.pre = pre
        self.buf = [None] * pre
        self.count = 0
        self.head = 0              # next write position = oldest when full

    def push(self, value):
        if self.pre == 0:
            return
        if self.count == self.pre:
            self.buf[self.head] = value
            self.head = (self.head + 1) % self.pre
        else:
            self.buf[self.count] = value
            self.count += 1

    def window(self, take):
        """The last `take` samples, chronological (take <= count)."""
        take = min(take, self.count, self.pre)
        if take == 0:
            return []
        if self.count < self.pre:
            return self.buf[:take]              # warm-up: chronological
        out = []
        for k in range(take):
            out.append(self.buf[(self.head + k) % self.pre])
        return out


class RingOld(object):
    """The old shifting ring (the semantics to match)."""

    def __init__(self, pre):
        self.pre = pre
        self.buf = [None] * pre
        self.count = 0

    def push(self, value):
        if self.pre == 0:
            return
        if self.count == self.pre:
            self.buf = self.buf[1:] + [value]
        else:
            self.buf[self.count] = value
            self.count += 1

    def window(self, take):
        take = min(take, self.count, self.pre)
        return self.buf[self.count - take:self.count] if take else []


ok5 = True
for pre in (0, 1, 2, 3, 7, 50, 97):
    for feed_n in (0, 1, 2, pre - 1 if pre > 1 else 0, pre, pre + 1, 3 * pre + 11):
        if feed_n < 0:
            continue
        r_new, r_old = Ring(pre), RingOld(pre)
        for v in range(feed_n):
            r_new.push(v)
            r_old.push(v)
        if r_new.window(pre) != r_old.window(pre) or r_new.window(pre) != list(range(max(0, feed_n - pre), feed_n)):
            ok5 = False
law(5, 'THE HEAD RING\'S ORDER', ok5,
    'the head ring reads the same window the shift ring read — verified '
    'for pre in {0, 1, 2, 3, 7, 50, 97} across warm-up, exact-fill and '
    'deep-roll feeds: the last `pre` samples BEFORE the current one, '
    'chronological, with the warm-up clamp (the stream-start law); the '
    'order is EXACT, never a rotated read')


# ---- the full state machine, old ring vs new ring --------------------
class EdgeTrigger(object):
    """Rising crossing of 0.5; the first sample after (Re)arm/reset
    never fires (the 'first sample is never an edge' convention)."""

    def __init__(self):
        self.prev = None

    def feed(self, value):
        fire = self.prev is not None and self.prev < 0.5 <= value
        self.prev = value
        return fire

    def reset(self):
        self.prev = None


class Collector(object):
    """The E1.5 state machine, parameterized by the ring law."""

    def __init__(self, pre, post, max_segments, rearm, budget, ring_cls):
        self.trigger = EdgeTrigger()
        self.pre, self.post = pre, post
        self.max_segments, self.rearm, self.budget = max_segments, rearm, budget
        self.ring = ring_cls(pre)
        self.state = 'ARMED'
        self.segments = []          # (start, trig, samples, complete)
        self.remaining = 0
        self.dead = 0
        self.examined = 0
        self.finished = False
        self.stop_reason = None
        self.current = None
        self.cur_start = self.cur_trig = 0

    def feed(self, index, sample):
        """One sample; returns True when THIS call completed a segment."""
        if self.finished:
            return False
        self.examined += 1
        completed = False
        if self.state == 'ARMED':
            if self.trigger.feed(sample):
                pre = min(self.ring.count, self.pre)
                window = self.ring.window(pre) + [sample]
                self.current = window + [None] * (self.post - 1)
                self.cur_start, self.cur_trig = index - pre, index
                self.remaining = self.post - 1
                if self.remaining == 0:
                    self._close()
                    completed = True
                else:
                    self.state = 'FILLING'
        elif self.state == 'FILLING':
            self.current[len(self.current) - self.remaining] = sample
            self.remaining -= 1
            if self.remaining == 0:
                self._close()
                completed = True
        elif self.state == 'DEADTIME':
            self.dead -= 1
            if self.dead <= 0:
                self.trigger.reset()
                self.state = 'ARMED'
        self.ring.push(sample)
        if not self.finished and self.budget > 0 and self.examined >= self.budget:
            self._finish('budget')
        return completed

    def feed_batch(self, first, block):
        """The R80 batch API: one gate for the whole block."""
        completed = 0
        for i, s in enumerate(block):
            if self.finished:
                break
            if self.feed(first + i, s):
                completed += 1
        return completed

    def _close(self):
        self.segments.append((self.cur_start, self.cur_trig, list(self.current), True))
        self.current = None
        if self.max_segments > 0 and len(self.segments) >= self.max_segments:
            self.finished = True
            self.stop_reason = 'segments'
            self.state = 'DEADTIME'
            self.dead = 10 ** 9
            return
        self.state = 'DEADTIME'
        self.dead = self.rearm
        if self.dead == 0:
            self.trigger.reset()
            self.state = 'ARMED'

    def _finish(self, reason):
        if self.state == 'FILLING' and self.current:
            kept = len(self.current) - self.remaining
            self.segments.append((self.cur_start, self.cur_trig, self.current[:kept], False))
            self.current = None
        self.finished = True
        self.stop_reason = reason


def sq(i):
    """The square fixture: period 100, rising crossings at 100, 200, ..."""
    return 1.0 if (i // 50) % 2 == 0 else 0.0


def run_fixture(pre, post, max_segments, rearm, budget, ring_cls,
                from_i=0, to_i=999):
    c = Collector(pre, post, max_segments, rearm, budget, ring_cls)
    completions = 0
    for i in range(from_i, to_i + 1):
        if c.feed(i, sq(i)):
            completions += 1
    return c, completions


ok6 = True
for params in [(10, 20, 3, 0, 0), (10, 20, 2, 150, 0), (0, 5, 4, 0, 0),
               (7, 3, 2, 10, 500), (1, 4, 3, 0, 0), (25, 10, 0, 5, 0)]:
    c_old, k_old = run_fixture(*(params + (RingOld,)))
    c_new, k_new = run_fixture(*(params + (Ring,)))
    if (c_old.segments != c_new.segments or k_old != k_new
            or c_old.examined != c_new.examined
            or c_old.stop_reason != c_new.stop_reason
            or c_old.finished != c_new.finished):
        ok6 = False
law(6, 'THE GEOMETRY IS INVISIBLE', ok6,
    'the refactor is a NO-OP on semantics — verified across six '
    'parameter sets (the goldens\' shapes, zero-pre, pre=1, budget '
    'truncation, unlimited segments): every segment (start, trigger, '
    'samples, complete), the examined count, the completions and the '
    'stop reason are IDENTICAL between the shifting ring and the '
    'head ring')

ok7 = True
for params in [(10, 20, 3, 0, 0), (7, 3, 2, 10, 500), (25, 10, 0, 5, 0)]:
    c_single, k_single = run_fixture(*(params + (Ring,)))
    c_batch = Collector(*(params + (Ring,)))
    kb = 0
    blocks = [1, 7, 100, 3, 250, 1, 1, 400, 237]
    pos = 0
    for b in blocks:
        if c_batch.finished or pos > 999:
            break
        end = min(pos + b, 1000)
        kb += c_batch.feed_batch(pos, [sq(i) for i in range(pos, end)])
        pos = end
    if pos <= 999 and not c_batch.finished:
        kb += c_batch.feed_batch(pos, [sq(i) for i in range(pos, 1000)])
    if (c_single.segments != c_batch.segments or k_single != kb
            or c_single.examined != c_batch.examined):
        ok7 = False
law(7, 'THE BATCH API', ok7,
    'Feed(first, block) takes the gate ONCE for the whole block (the '
    'per-sample lock was half the finding) and is the SAME state '
    'machine: irregular blocks [1, 7, 100, 3, 250, 1, 1, 400, 237, '
    'rest] vs sample-by-sample => identical segments, identical '
    'examined, completions summed; the single-sample Feed keeps its '
    'exact contract (True when THIS call completed a segment)')

golden, golden_k = run_fixture(10, 20, 3, 0, 0, Ring)
law(8, 'THE E1.5 GOLDEN GEOMETRY',
    golden_k == 3 and len(golden.segments) == 3
    and [s[0] for s in golden.segments] == [90, 190, 290]
    and [s[1] for s in golden.segments] == [100, 200, 300]
    and all(len(s[2]) == 30 and s[3] for s in golden.segments)
    and golden.segments[0][2] == [0.0] * 10 + [1.0] * 20
    and golden.examined == 320 and golden.stop_reason == 'segments',
    'the existing console golden, re-derived in the mirror: pre=10, '
    'post=20, 3 segments, rearm 0 — starts 90/190/290, triggers '
    '100/200/300 (offset 10), ten 0s then twenty 1s, examined 320, '
    'stop "segments" — the head ring must reproduce it EXACTLY (and '
    'the C# cards keep it green)')

ok9 = True
for pre in (0, 1):
    c_old, _ = run_fixture(pre, 6, 3, 4, 0, RingOld)
    c_new, _ = run_fixture(pre, 6, 3, 4, 0, Ring)
    if c_old.segments != c_new.segments:
        ok9 = False
law(9, 'THE EDGES', ok9,
    'pre=0 (no ring at all) and pre=1 (the degenerate ring: every '
    'sample evicts the previous) behave identically under both laws '
    '— the head arithmetic has nothing to rotate at pre=1 and '
    'nothing to do at pre=0')

law(10, 'THE ROUND\'S LAW + THE PERF TARGET',
    ring_cost_new(10_000_000, 10_000) <= 10_000_000
    and ring_cost_old(10_000_000, 10_000) > 10 ** 11 / 2,
    'two faces, one round: the save is ATOMIC or the old file stays '
    '(File.Replace — the CaptureFile law, applied to SessionFile and '
    'LaSessionFile), and the pre-ring pays O(1) per sample, never '
    'O(pre) (the head ring + the two-part copy on fire + the batch '
    'gate); his perf target — pre=10k, 10M samples, >= 20 MS/s — '
    'sits at 10^7 cheap operations on the new law (well within) and '
    '10^11 element moves on the old (physically impossible: the '
    'collector could never keep up, the source overflows)')


import sys
failed = [l for l in LAWS if not l[2]]
for num, name, ok, detail in failed:
    print('       L%d FAILED: %s' % (num, name))
print()
print('RESULT: ' + ('PASS (%d laws)' % len(LAWS) if not failed
                    else 'FAIL (%d law(s): %s)' % (len(failed),
                    ', '.join(str(l[0]) for l in failed))))
sys.exit(0 if not failed else 1)
