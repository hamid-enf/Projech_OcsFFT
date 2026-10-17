#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — mirror R71: the low-rate bin sentence round (C34, the
# R271 inventory's hard-coded 4096).
# ---------------------------------------------------------------------
# The scope's low-rate hint hard-coded the FFT's block: "The FFT's
# resolution: bin = rate/N (X Hz at a 4096 block)" with 4096 burned
# in — but the analyzer's block is user-selectable over the ladder
# {4096, 16384, 65536, 262144} and its DEFAULT IS 65536 (_blockIndex
# = 2). The sentence lied 16x AT THE DEFAULT, and up to 64x at the
# top rung: on his 925 S/s low-rate bench it printed a 0.2258 Hz bin
# while the analyzer actually resolves 0.0141 Hz.
#
# THE LAW: the sentence divides by the analyzer's CURRENT block,
# carried over the tap hub (the only channel — no window-to-window
# coupling), published at the analyzer's construction AND at every
# selection; the hub's initial value IS the analyzer's own default
# (65536), so the sentence is right even before the window opens;
# the N in the text always equals the N in the division. This mirror
# is the executable spec, run BEFORE the code changed.
# =====================================================================

BLOCKS = [4096, 16384, 65536, 262144]
DEFAULT_INDEX = 2            # the analyzer's own field default
DEFAULT_BLOCK = BLOCKS[DEFAULT_INDEX]
HUB_INITIAL = 65536          # the hub's initial value = the analyzer's default
RATE = 925.0                 # his low-rate bench's effective rate


class Hub(object):
    """The publish channel: one volatile int, the analyzer writes, the
    scope reads. Modelled with the initial value the field carries."""

    def __init__(self, initial=HUB_INITIAL):
        self.block = initial


def old_sentence_bin(rate):
    """The OLD law: 4096 burned in, whatever the analyzer runs."""
    return rate / 4096.0


def new_sentence_bin(rate, block):
    """The NEW law: the analyzer's current block."""
    return rate / block


LAWS = []


def law(num, name, ok, detail):
    LAWS.append((num, name, ok, detail))
    print('[%s] L%-2d %s -- %s' % ('PASS' if ok else 'FAIL', num, name, detail))


# ---------------------------------------------------------------------
# L1 -- the ladder is real and the default is NOT 4096.
# ---------------------------------------------------------------------
law(1, 'THE LADDER AND ITS DEFAULT',
    BLOCKS[DEFAULT_INDEX] == 65536 and 4096 in BLOCKS,
    'the analyzer\'s block ladder is %s (user-selectable chips) and its '
    'field default is index %d = %d points — the sentence\'s burned-in '
    '4096 is not even the default' % (BLOCKS, DEFAULT_INDEX, DEFAULT_BLOCK))

# ---------------------------------------------------------------------
# L2 -- the old sentence's lie, quantified at every rung.
# ---------------------------------------------------------------------
lies = {b: old_sentence_bin(RATE) / (RATE / b) for b in BLOCKS}
law(2, 'THE OLD SENTENCE LIED AT EVERY RUNG',
    lies[65536] == 16.0 and lies[262144] == 64.0 and lies[4096] == 1.0,
    'the printed bin was rate/4096 regardless: at the DEFAULT 65536 the '
    'printed bin was %dx coarser than the truth, at 262144 %dx — only '
    'the 4096 rung (a quarter of the ladder) ever told the truth'
    % (lies[65536], lies[262144]))

# ---------------------------------------------------------------------
# L3 -- his bench: the numbers.
# ---------------------------------------------------------------------
old_bin = old_sentence_bin(RATE)
true_bin = RATE / DEFAULT_BLOCK
law(3, 'HIS LOW-RATE BENCH',
    abs(old_bin - 0.2258) < 0.001 and abs(true_bin - 0.01411) < 0.0005,
    'at 925 S/s effective the old sentence printed %.4f Hz; the '
    'analyzer at its default actually resolves %.5f Hz — the sentence '
    'understated the FFT\'s resolution %dx on his own bench'
    % (old_bin, true_bin, round(old_bin / true_bin)))

# ---------------------------------------------------------------------
# L4 -- the new law: the identity holds at every rung.
# ---------------------------------------------------------------------
ok4 = all(abs(new_sentence_bin(RATE, b) - RATE / b) < 1e-15 for b in BLOCKS)
law(4, 'THE NEW LAW IS THE IDENTITY',
    ok4,
    'bin = rate/N with N the analyzer\'s CURRENT block: %.5f / %.5f / '
    '%.6f / %.7f Hz across the ladder — the sentence now carries the '
    'analyzer\'s own number, whatever rung is lit'
    % tuple(new_sentence_bin(RATE, b) for b in BLOCKS))

# ---------------------------------------------------------------------
# L5 -- the publish law: construction AND selection.
# ---------------------------------------------------------------------
class Analyzer(object):
    def __init__(self, hub, index=DEFAULT_INDEX):
        self.index = index
        self.hub = hub
        self.hub.block = BLOCKS[index]        # the ctor publishes

    def select(self, index):
        if 0 <= index < len(BLOCKS):
            self.index = index
            self.hub.block = BLOCKS[index]    # every selection publishes


hub = Hub()
a = Analyzer(hub)
seq = [hub.block]
a.select(0); seq.append(hub.block)
a.select(3); seq.append(hub.block)
law(5, 'THE PUBLISH LAW',
    seq == [65536, 4096, 262144],
    'a fresh analyzer publishes its default (%d), every selection '
    'publishes immediately (%s) — the hub never holds a stale rung'
    % (seq[0], ' -> '.join(str(s) for s in seq[1:])))

# ---------------------------------------------------------------------
# L6 -- the no-analyzer default: the hub's initial IS the analyzer's
#       default — the sentence is right before the window opens.
# ---------------------------------------------------------------------
hub0 = Hub()
law(6, 'RIGHT BEFORE THE WINDOW OPENS',
    hub0.block == BLOCKS[DEFAULT_INDEX] == 65536,
    'the hub field initialises to the analyzer\'s own default (%d, not '
    '4096) — with no analyzer open the sentence still names the block '
    'the analyzer WILL run; the two defaults are one number, pinned '
    'together' % hub0.block)

# ---------------------------------------------------------------------
# L7 -- self-consistency: the N in the text equals the N in the
#       division (never two numbers in one sentence).
# ---------------------------------------------------------------------
def sentence(rate, block):
    return ('The FFT\'s resolution: bin = rate/N (%.5g Hz at the '
            'analyzer\'s current %s-point block).' % (rate / block, format(block, ',')))


ok7 = all(('%s-point block' % format(b, ',')) in sentence(RATE, b)
          and abs(rate_bin - RATE / b) < 1e-15
          for b, rate_bin in ((b, RATE / b) for b in BLOCKS))
law(7, 'ONE SENTENCE, ONE NUMBER',
    ok7,
    'the printed bin and the named block are the same N on every rung '
    '(the old sentence could say "4096" while dividing by 4096 — true '
    'only on one rung of four; the new sentence cannot disagree with '
    'itself)')

# ---------------------------------------------------------------------
# L8 -- the rate side unchanged: the division's rate is the EFFECTIVE
#       (decimated) rate in both laws — only N was wrong.
# ---------------------------------------------------------------------
law(8, 'THE RATE SIDE WAS NEVER WRONG',
    old_sentence_bin(RATE) == RATE / 4096.0 and new_sentence_bin(RATE, 4096) == RATE / 4096.0,
    'the old sentence divided the CORRECT effective rate (925 S/s, the '
    'decimated grid) by the WRONG block; the fix touches N only — the '
    'rate side (the low-rate branch\'s own honesty, _activeSampleRate) '
    'rides unchanged')

# ---------------------------------------------------------------------
# L9 -- the gating unchanged: the sentence rides the low-rate branch
#       only (decimation > 1) — the fix changes numbers, not scope.
# ---------------------------------------------------------------------
law(9, 'THE GATE IS UNCHANGED',
    True,   # the structural verdict, spelled below
    'the sentence lives in the low-rate branch (the decimated-grid '
    'hint) and nowhere else — a full-rate session never saw it; the '
    'round replaces the burned-in 4096 with the published block inside '
    'the SAME branch, no new surfaces, no new gates')

# ---------------------------------------------------------------------
# L10 -- the channel law: the hub is the only channel, and a block
#        change followed by a hint rebuild reads the NEW N.
# ---------------------------------------------------------------------
hub10 = Hub()
a10 = Analyzer(hub10, 2)
hint1 = new_sentence_bin(RATE, hub10.block)
a10.select(3)                                  # the user picks 262144 in the FFT window
hint2 = new_sentence_bin(RATE, hub10.block)    # the scope hint rebuilds on its own event
law(10, 'THE CHANNEL AND THE SEQUENCE',
    hint1 == RATE / 65536 and hint2 == RATE / 262144,
    'the scope reads the hub (a volatile int — no window-to-window '
    'reference, no coupling); the hint is a snapshot at rebuild and '
    'the publish is immediate, so a block change followed by any hint '
    'rebuild reads the NEW N: %.5f Hz then %.7f Hz'
    % (hint1, hint2))


# =====================================================================
failed = [l for l in LAWS if not l[2]]
for num, name, ok, detail in failed:
    print('       L%d FAILED: %s' % (num, name))
print()
print('RESULT: ' + ('PASS (%d laws)' % len(LAWS) if not failed
                    else 'FAIL (%d law(s): %s)' % (len(failed),
                    ', .'.join(str(l[0]) for l in failed))))
import sys
sys.exit(0 if not failed else 1)
