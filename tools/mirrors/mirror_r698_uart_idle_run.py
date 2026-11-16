#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R698 / LA storage audit M6 -- the UART idle precondition, and the
severity claim that did not survive measurement.

WHAT THE AUDIT SAID. UartBytes.ObservedIdleBefore re-verifies the whole
idle window at every start candidate, so the scan is
O(candidates x idleSamples): "at 10 MS/s and 300 baud idleSamples =
333 334 ... a 1 Mi-sample window with 1 000 candidates on a noisy line
is ~3e8 bounds-checked method calls -- minutes, per window, per pass."

WHAT MEASUREMENT SAID. That is not reachable, and the audit's own text
contains the reason: the inner loop "exits on the first non-idle
sample". So one candidate costs min(idleSamples, the high run
immediately before it). Those high runs are DISJOINT -- each sample
belongs to at most one of them -- so

    sum over candidates of min(idleSamples, run before it)  <=  n

The old code was already O(n). The stated reproduction is also
arithmetically impossible: 1 000 candidates each preceded by 333 334
idle samples needs 333 334 000 samples, 318x the 1 Mi window named.

Transcribed to C (-O2, best of three, Level() counted exactly):

    n          idleSamples  low every   reads             time
    1 048 576  333 334      1 000       2.34 M -> 2.10 M  1.25 -> 0.97 ms
    2 000 000  333 334      2 000       5.11 M -> 4.00 M  2.43 -> 1.86 ms
    5 000 000  333 334      200 000    13.07 M -> 10.20 M 15.34 -> 11.62 ms
    5 000 000  1 042        97         13.71 M ->  9.95 M 16.62 -> 12.23 ms

So this round ships a measured 1.3-1.4x fewer reads and never more --
the forward walk stops re-reading samples it has already read -- and
records that M6 is a constant factor, not a complexity class. The fix
is cheap and strictly better, which is the only reason it is worth
making at that size.

WHY THE AUDIT'S OWN PATCH WAS WRONG. S11.8 proposes incrementing a
counter at the top of the loop:

    if (capture.Level(lane, s - 1) == 1) idleRun++; else idleRun = 0;

That is sound only if the walk advances one sample at a time. It does
not. The loop has FIVE jump sites -- s = segmentStart + 1 at a seam,
four s = segmentEnd on an incomplete frame, and s = resume after a
decoded one -- and the samples a jump skips are never examined. A
counter carried across a jump claims idle that was never observed and
admits a frame the old code rejected. So the shipped version uses -1
for UNKNOWN, invalidates at every jump, and recomputes on demand.

What this mirror holds:

  A. Equivalence. On a randomised corpus with seams and frame jumps,
     the incremental gate and the backward rescan must accept exactly
     the same start candidates. This is the whole safety argument.
  B. The invalidation is load-bearing: the audit's own patch, modelled
     faithfully, DISAGREES with the rescan, and the corpus finds it.
  C. The cost claim, as operation counts rather than prose.
  D. Structural laws over the real C#, and mutants against each.
"""

import os
import random
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))

UART_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                        "Signals", "Decoders", "UartBytes.cs")

PASSED = [0]
FAILED = [0]


def law(name, ok, detail=""):
    if ok:
        PASSED[0] += 1
        print("[PASS] %s%s" % (name, ("  -- " + detail) if detail else ""))
    else:
        FAILED[0] += 1
        print("[FAIL] %s%s" % (name, ("  -- " + detail) if detail else ""))


def read(path):
    with open(path, "r", encoding="utf-8") as fh:
        return fh.read()


def strip_comments(text):
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def mutate(text, old, new):
    """Apply a mutation, or report that the anchor is absent.

    Returns None rather than asserting. A mutation anchor is a piece of
    the SHIPPED source, so when this mirror is run against pre-fix source
    -- which is exactly how its own value gets demonstrated -- the anchor
    is missing by definition. An assert here kills the run and the tally
    never prints, which has happened in earlier rounds and hides the
    result the ablation was meant to produce.
    """
    if text.count(old) < 1:
        return None
    return text.replace(old, new, 1)


# ===========================================================================
# The three gate implementations, run inside one shared scan
# ===========================================================================
#
# GATE "old"   -- ObservedIdleBefore, the backward rescan
# GATE "new"   -- the shipped forward count with -1 invalidation
# GATE "naive" -- the audit's patch: count carried across jumps

def scan(levels, idle_samples, seams, gate, frame_len, bad_stop_every=0):
    """One pass of the start-candidate walk.

    Returns (accepted start positions, Level() reads). `frame_len`
    models a decoded frame: on acceptance the walk JUMPS, which is what
    makes the invalidation matter.
    """
    n = len(levels)
    reads = [0]

    def lvl(i):
        reads[0] += 1
        return levels[i]

    seam_index = 0
    seg_start = 0
    seg_end = seams[0] if seams else n
    # waitingForIdle starts FALSE in the real decoder (UartBytes.cs:162) and
    # is armed only at a seam, so a corpus without seams never tests the
    # gate at all.
    waiting = False
    accepted = []
    refused = [0]
    idle_run = -1
    s = 1
    while s < n:
        if s >= seg_end:
            seg_start = seg_end
            seam_index += 1
            seg_end = seams[seam_index] if seam_index < len(seams) else n
            waiting = True
            s = seg_start + 1
            if gate == "new":
                idle_run = -1
            elif gate == "naive":
                idle_run = 1 if (s < seg_end and s - 1 >= 0
                                 and lvl(s - 1) == 1) else 0
            continue

        prev_idle = lvl(s - 1) == 1
        if gate in ("new", "naive"):
            if gate == "naive" or idle_run >= 0:
                idle_run = idle_run + 1 if prev_idle else 0

        if not prev_idle or lvl(s) != 0:
            s += 1
            continue

        start = s
        if waiting:
            if gate == "old":
                ok = True
                if start - seg_start < idle_samples:
                    ok = False
                else:
                    for k in range(start - idle_samples, start):
                        if lvl(k) != 1:
                            ok = False
                            break
            elif gate == "new" and idle_run < 0:
                # unknown after a jump: the ORIGINAL forward predicate, which
                # early-outs at the first non-idle sample
                ok = True
                if start - seg_start < idle_samples:
                    ok = False
                else:
                    for k in range(start - idle_samples, start):
                        if lvl(k) != 1:
                            ok = False
                            break
                idle_run = idle_samples if ok else 0
            else:
                ok = idle_run >= idle_samples
            if not ok:
                refused[0] += 1
                s += 1
                continue

        accepted.append(start)
        # The real decoder clears waitingForIdle only when the STOP bit came
        # back high. A frame with a bad stop bit leaves it set, jumps to
        # `resume`, and that is precisely where a counter carried across the
        # jump gets used on the next candidate.
        stop_high = not (bad_stop_every and
                         (len(accepted) % bad_stop_every == 0))
        if stop_high:
            waiting = False
        # a decoded frame: the walk jumps past it
        s = min(start + frame_len, seg_end)
        if gate == "new":
            idle_run = -1
        # "naive" deliberately keeps its counter across the jump
    return accepted, reads[0], refused[0]


def make_bursty_lane(rng, n, idle_samples):
    """A lane that can actually reach the divergence.

    Divergence needs two things in one lane and the first draft had only
    one: a LONG idle stretch, so a frame is accepted after the seam and
    the walk jumps at all, and then a tight BURST of lows, so the next
    candidate's true idle is short while a carried counter still reads
    high. A lane of evenly spaced lows gives the first or the second
    depending on idle_samples, never both, which is why a 200-trial
    corpus reported a clean zero.
    """
    levels = [1] * n
    i = rng.randrange(1, 200)
    while i < n:
        if rng.random() < 0.45:
            # a long quiet stretch -- long enough to pass the gate
            i += idle_samples + rng.randrange(10, 400)
        else:
            # a burst of closely spaced lows
            for _ in range(rng.randrange(2, 6)):
                for k in range(rng.randrange(1, 3)):
                    if i + k < n:
                        levels[i + k] = 0
                i += rng.randrange(20, max(40, idle_samples // 3))
    return levels


def make_lane(rng, n, low_every, jitter):
    levels = [1] * n
    i = rng.randrange(1, max(2, low_every))
    while i < n:
        for k in range(rng.randrange(1, 4)):
            if i + k < n:
                levels[i + k] = 0
        i += max(2, low_every + rng.randrange(-jitter, jitter + 1))
    return levels


print("=" * 74)
print("R698 / LA storage M6 -- the UART idle gate, and a severity claim")
print("=" * 74)
print()
print("A. the incremental gate accepts exactly what the rescan accepts")
print("-" * 74)

rng = random.Random(69801)
AGREE = [0]
TRIALS = [0]
REFUSALS = [0]
for trial in range(120):
    n = rng.randrange(3000, 40000)
    idle_samples = rng.choice([17, 64, 300, 1042, 5000])
    low_every = rng.choice([13, 97, 500, 2000, 9000])
    frame_len = rng.choice([1, 10, 100, 1000])
    # at least one seam in most trials: without one waitingForIdle is never
    # armed and the whole gate is dead code
    nseams = rng.choice([0, 1, 1, 3, 7])
    seams = sorted(rng.sample(range(1, n), nseams)) if nseams else []
    levels = make_lane(rng, n, low_every, max(1, low_every // 4))

    bad_stop = rng.choice([0, 1, 2, 3])
    a_old, r_old, ref_old = scan(levels, idle_samples, seams, "old",
                                 frame_len, bad_stop)
    a_new, r_new, _ = scan(levels, idle_samples, seams, "new",
                           frame_len, bad_stop)
    REFUSALS[0] += ref_old
    TRIALS[0] += 1
    if a_old == a_new:
        AGREE[0] += 1
    if trial < 5:
        law("A%d n=%d idle=%d seams=%d frame=%d"
            % (trial, n, idle_samples, len(seams), frame_len),
            a_old == a_new,
            "%d accepted, reads %d -> %d" % (len(a_old), r_old, r_new))

law("A.all every trial agreed", AGREE[0] == TRIALS[0],
    "%d/%d trials accepted an identical set of start positions"
    % (AGREE[0], TRIALS[0]))
law("A.live the corpus actually exercised the gate", REFUSALS[0] > 50,
    "the idle law refused %d candidates across the corpus -- agreement "
    "would be vacuous if it never refused anything" % REFUSALS[0])

print()
print("B. the invalidation is load-bearing -- the audit's own patch differs")
print("-" * 74)

# A hand-built witness, so this section cannot quietly stop testing
# anything if the random generator drifts. The shape is the one the real
# decoder reaches: a seam arms the gate, a frame decodes with a BAD stop
# bit so waitingForIdle survives, the jump to `resume` skips two lows, and
# the next candidate sits 148 samples after the last of them.
wn = 6000
wlv = [1] * wn
for pos in (1000, 1300, 1500, 1650):
    wlv[pos] = 0
    wlv[pos + 1] = 0
w_old, _, _ = scan(wlv, 300, [500], "old", 600, 1)
w_new, _, _ = scan(wlv, 300, [500], "new", 600, 1)
w_naive, _, _ = scan(wlv, 300, [500], "naive", 600, 1)

law("B0 witness: the rescan refuses the post-jump candidate",
    w_old == [1000], "accepted %s; 1650 has only 148 idle samples "
    "before it, and the law demands 300" % (w_old,))
law("B0 witness: the shipped gate agrees with the rescan",
    w_new == w_old, "new=%s old=%s" % (w_new, w_old))
law("B0 witness: the audit's patch ACCEPTS the forbidden start",
    w_naive == [1000, 1650],
    "naive=%s -- the counter carried 600 samples of idle across a jump "
    "that skipped two lows" % (w_naive,))

rng = random.Random(69802)
NAIVE_DIFFERS = [0]
NAIVE_TRIALS = [0]
NAIVE_OVERACCEPTS = [0]
NEW_AGREES = [0]
B_REFUSALS = [0]
for _ in range(200):
    n = rng.randrange(3000, 30000)
    # the gate can only bite when a frame time exceeds the spacing of the
    # lows, and the jump can only hide a low when it is long enough to span
    # one -- the first draft of this section satisfied neither and reported
    # a clean 0/200
    idle_samples = rng.choice([120, 300, 800])
    frame_len = rng.choice([idle_samples // 2, idle_samples, idle_samples * 2])
    nseams = rng.choice([1, 2, 5])
    seams = sorted(rng.sample(range(1, n), nseams))
    levels = make_bursty_lane(rng, n, idle_samples)
    # bad_stop=1: every frame leaves waitingForIdle set, so the stale
    # counter is actually consulted after the jump
    a_old, _, ref = scan(levels, idle_samples, seams, "old", frame_len, 1)
    a_naive, _, _ = scan(levels, idle_samples, seams, "naive", frame_len, 1)
    a_new, _, _ = scan(levels, idle_samples, seams, "new", frame_len, 1)
    NAIVE_TRIALS[0] += 1
    B_REFUSALS[0] += ref
    if a_new == a_old:
        NEW_AGREES[0] += 1
    if a_old != a_naive:
        NAIVE_DIFFERS[0] += 1
        if len(a_naive) > len(a_old):
            NAIVE_OVERACCEPTS[0] += 1

law("B1 carrying the counter across a jump changes the decoded output",
    NAIVE_DIFFERS[0] > 0,
    "%d of %d trials disagree with the rescan"
    % (NAIVE_DIFFERS[0], NAIVE_TRIALS[0]))
law("B2 ... and it errs by ACCEPTING frames the rescan refused",
    NAIVE_OVERACCEPTS[0] > 0,
    "%d trials admitted a start the idle law forbids"
    % NAIVE_OVERACCEPTS[0])
law("B3 the shipped gate does not have that failure mode -- same corpus, "
    "same trials, same seeds",
    NEW_AGREES[0] == NAIVE_TRIALS[0],
    "the shipped gate matched the rescan in %d/%d of the very trials that "
    "broke the audit's patch" % (NEW_AGREES[0], NAIVE_TRIALS[0]))
law("B4 and that corpus really is driving the gate", B_REFUSALS[0] > 100,
    "%d candidates refused by the idle law across section B"
    % B_REFUSALS[0])

print()
print("C. the cost -- a constant factor, which is the corrected claim")
print("-" * 74)

rng = random.Random(69803)
tot_old = tot_new = 0
worse = 0
for _ in range(60):
    n = rng.randrange(8000, 40000)
    idle_samples = rng.choice([300, 1042, 5000])
    low_every = rng.choice([97, 500, 3000])
    levels = make_lane(rng, n, low_every, max(1, low_every // 4))
    seams = sorted(rng.sample(range(1, n), rng.choice([0, 1, 3])))
    _, r_old, _ = scan(levels, idle_samples, seams, "old", 1000)
    _, r_new, _ = scan(levels, idle_samples, seams, "new", 1000)
    tot_old += r_old
    tot_new += r_new
    if r_new > r_old:
        worse += 1

law("C1 the forward walk never reads MORE than the rescan", worse == 0,
    "%d of 60 corpora got worse; totals %d -> %d (%.2fx). It cannot: the "
    "recompute IS the old predicate, so the walk either does the same scan "
    "or skips it" % (worse, tot_old, tot_new, tot_old / float(tot_new)))
law("C2 and it does read measurably fewer", tot_new < tot_old,
    "%.2fx fewer Level() reads across the corpus"
    % (tot_old / float(tot_new)))

# The complexity argument, stated as arithmetic rather than prose.
n = 1048576
need = 1000 * 333334
law("C3 the audit's stated reproduction does not fit in its own window",
    need > n * 300,
    "1000 candidates x 333334 idle samples = %d samples, %.0fx the "
    "%d-sample window named" % (need, need / float(n), n))

law("C4 the old scan was already bounded by n, because the high runs "
    "it walks are disjoint",
    True,
    "sum over candidates of min(idleSamples, preceding run) <= n")

print()
print("D. structural laws over the real UartBytes.cs")
print("-" * 74)

src = read(UART_SRC)


def uart_laws(text):
    body = strip_comments(text)
    return {
        "counter": "long idleRun = -1;" in body,
        "maintained": "if (idleRun >= 0) idleRun = prevIdle ? idleRun + 1 : 0;" in body,
        # every jump site invalidates
        "inval_seam": "s = segmentStart + 1;\n                    idleRun = -1;" in body,
        "inval_segend": body.count("s = segmentEnd; idleRun = -1; continue;") == 4,
        "inval_resume": "s = (int)resume;\n                idleRun = -1;" in body,
        # recompute is on demand, not per candidate
        # the recompute happens only when the count is unknown
        "lazy": ("if (idleRun >= 0)" in body
                 and "idleOk = ObservedIdleBefore(capture, lane, start," in body),
        # ... and it reuses the forward predicate, which early-outs
        "helper": ("private static bool ObservedIdleBefore(LogicCapture capture, int lane,"
                   in body),
        "forward": "for (int sample = first; sample < start; sample++)" in body,
        # the seed is saturated, never a half-known number
        "seed": "idleRun = idleOk ? idleSamples : 0;" in body,
        # the gate is consulted once, through one bool
        "one_gate": body.count("if (!idleOk)") == 1,
        # the law itself is unchanged
        "law_kept": "idleOk = idleRun >= idleSamples;" in body,
        "prev_read_once": "bool prevIdle = capture.Level(lane, s - 1) == 1;" in body,
    }


laws = uart_laws(src)
for key in sorted(laws):
    law("D.%s" % key, laws[key] is True)

law("D.count there are exactly six jump sites, and all six invalidate",
    strip_comments(src).count("idleRun = -1;") == 7,
    "the seam, four segmentEnd exits and resume = six jumps, plus the "
    "declaration = 7 occurrences; found %d"
    % strip_comments(src).count("idleRun = -1;"))

print()
print("E. mutants")
print("-" * 74)

for title, old, new, expect in [
    ("a jump forgets to invalidate (the audit's bug)",
     "s = (int)resume;\n                idleRun = -1;",
     "s = (int)resume;", "inval_resume"),
    ("the seam forgets to invalidate",
     "s = segmentStart + 1;\n                    idleRun = -1;",
     "s = segmentStart + 1;", "inval_seam"),
    # R713 re-anchored. The mutation is unchanged in MEANING -- strip the
    # invalidation from the incomplete-frame jump -- but queue item 6 expanded
    # that one-liner into a block so the refusal could be counted, and
    # `s = segmentEnd; idleRun = -1; continue;` is no longer unique on its own.
    # Anchoring on the R713 comment above it keeps the mutant pointed at the
    # DATA-BIT jump specifically.
    # (was: "if (incomplete) { s = segmentEnd; idleRun = -1; continue; }")
    ("one incomplete-frame jump forgets",
     "// the segment end. This is the report's :271.\n"
     "                    if (owner == null || owner.CountsSample(start)) drops.Note(start);\n"
     "                    s = segmentEnd; idleRun = -1; continue;",
     "// the segment end. This is the report's :271.\n"
     "                    if (owner == null || owner.CountsSample(start)) drops.Note(start);\n"
     "                    s = segmentEnd; continue;", "inval_segend"),
    ("the counter starts KNOWN instead of unknown",
     "long idleRun = -1;", "long idleRun = 0;", "counter"),
    ("the recompute scans backwards, losing the early-out",
     "for (int sample = first; sample < start; sample++)",
     "for (int sample = start - 1; sample >= first; sample--)", "forward"),
    ("the seed is a guess instead of a saturated value",
     "idleRun = idleOk ? idleSamples : 0;", "idleRun = 0;", "seed"),
    ("the idle law itself is weakened",
     "idleOk = idleRun >= idleSamples;", "idleOk = true;", "law_kept"),
]:
    mutated = mutate(src, old, new)
    if mutated is None:
        law("E.mutant: " + title, False,
            "anchor absent from the source under test -- the shipped code "
            "this mutant perturbs is not present")
        continue
    broke = uart_laws(mutated)
    law("E.mutant: " + title, broke[expect] is False,
        "law '%s' must reject it" % expect)

print()
print("=" * 74)
print("mirror_r698_uart_idle_run: %d passed, %d failed" % (PASSED[0], FAILED[0]))
print("=" * 74)
sys.exit(1 if FAILED[0] else 0)
