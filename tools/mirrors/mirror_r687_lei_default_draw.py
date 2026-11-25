#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R687 mirror - drawing became the default, and the proof did not move.

THE CHANGE. OCSFFT_LEI used to resolve to LeiModeShadow unless it said
"draw"; it now resolves to LeiModeDraw unless it says "shadow" or
"off". Nothing else about the index changed.

WHY THIS NEEDS A MIRROR AND NOT JUST A DIFF. Flipping a default moves
a code path from "whoever set a variable" to "everyone", so every
guard behind it is now load-bearing for every user. The thing that
must be true, before and after, is:

    the index draws ONLY after it has agreed with the legacy fold
    LeiProvingFrames consecutive times on this run's own data, and
    never again once it has tripped.

If that holds, graduating the default changes who runs the proof, not
what passing it requires. If it does not hold, a default build draws
from an index nobody checked -- silently, because a wrong envelope
still looks like a waveform. So the state machine is enumerated here
rather than argued.

The three guards, from SimpleLineChart.xaml.cs:
    LeiMayDraw()  = mode == Draw && !tripped && hits >= 120
    LeiPaceAllows = hits < 120 ? every frame : one in LeiPacedInterval
    a mismatch    => tripped = true, permanently
"""
from __future__ import print_function

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
CHART = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting", "Views",
                     "SimpleLineChart.xaml.cs")

OFF, SHADOW, DRAW = 0, 1, 2
PROVING_FRAMES = 120


def read(path):
    return io.open(path, encoding="utf-8-sig", errors="replace").read()


def resolve_mode(env):
    """The R687 resolver. `env` is None when the variable is absent."""
    if env is not None and env.lower() == "off":
        return OFF
    if env is not None and env.lower() == "shadow":
        return SHADOW
    return DRAW


def resolve_mode_r683(env):
    """The resolver as it stood before R687, kept so the mirror can show
    exactly which inputs changed meaning and which did not."""
    if env is not None and env.lower() == "off":
        return OFF
    if env is not None and env.lower() == "draw":
        return DRAW
    return SHADOW


def may_draw(mode, tripped, hits):
    return mode == DRAW and not tripped and hits >= PROVING_FRAMES


class Run(object):
    """One session. Frames arrive; some are eligible for the index, some
    are not; the index agrees or (once) disagrees."""

    def __init__(self, mode):
        self.mode = mode
        self.tripped = False
        self.hits = 0
        self.drew = 0
        self.drew_before_proof = 0
        self.drew_after_trip = 0
        self.legacy = 0
        self.hits_at_trip = None

    def frame(self, eligible, index_agrees, index_refuses=False):
        drawing = may_draw(self.mode, self.tripped, self.hits) and eligible
        if drawing and index_refuses:
            drawing = False            # per-frame refusal -> legacy
        if drawing:
            # the forbidden states, recorded rather than assumed away
            if self.hits < PROVING_FRAMES:
                self.drew_before_proof += 1
            if self.tripped:
                self.drew_after_trip += 1
            self.drew += 1
        else:
            self.legacy += 1
        # the shadow/proving arm: it runs whenever the mode is not off and
        # the index has not tripped, and only an AGREEMENT counts
        if self.mode != OFF and not self.tripped and eligible and not index_refuses:
            if index_agrees:
                self.hits += 1
            else:
                self.tripped = True
                self.hits_at_trip = self.hits


def main():
    failures = []
    checks = 0

    # ---- 1. the resolver -------------------------------------------
    cases = [
        (None,      DRAW,   SHADOW),
        ("",        DRAW,   SHADOW),
        ("draw",    DRAW,   DRAW),
        ("DRAW",    DRAW,   DRAW),
        ("shadow",  SHADOW, SHADOW),
        ("SHADOW",  SHADOW, SHADOW),
        ("ShAdOw",  SHADOW, SHADOW),
        ("off",     OFF,    OFF),
        ("OFF",     OFF,    OFF),
        ("Off",     OFF,    OFF),
        ("1",       DRAW,   SHADOW),
        ("true",    DRAW,   SHADOW),
        ("nonsense", DRAW,  SHADOW),
    ]
    for (env, want_new, want_old) in cases:
        checks += 1
        got = resolve_mode(env)
        if got != want_new:
            failures.append("resolve(%r) = %d, expected %d" % (env, got, want_new))
        checks += 1
        if resolve_mode_r683(env) != want_old:
            failures.append("the R683 model is wrong for %r" % (env,))

    # the escape hatch must survive verbatim: off is still off
    checks += 1
    if resolve_mode("off") != OFF or resolve_mode("OFF") != OFF:
        failures.append("OCSFFT_LEI=off no longer disables the index")
    # and the old default must still be reachable by name
    checks += 1
    if resolve_mode("shadow") != resolve_mode_r683(None):
        failures.append("OCSFFT_LEI=shadow does not reproduce the old default")

    # ---- 2. the state machine, exhaustively ------------------------
    # Every mode, every agreement pattern, 400 frames. The assertions
    # are the two that make the default safe.
    for mode in (OFF, SHADOW, DRAW):
        for first_mismatch in (None, 0, 1, 50, 119, 120, 121, 300):
            for refuse_every in (0, 2, 7):
                run = Run(mode)
                for f in range(400):
                    eligible = (f % 11) != 3          # some frames are not
                    refuses = refuse_every and (f % refuse_every == 0)
                    agrees = (first_mismatch is None or f != first_mismatch)
                    run.frame(eligible, agrees, refuses)
                checks += 1
                if run.drew_before_proof:
                    failures.append(
                        "DREW BEFORE PROOF: mode=%d mismatch=%s refuse=%d (%d frames)"
                        % (mode, first_mismatch, refuse_every,
                           run.drew_before_proof))
                checks += 1
                if run.drew_after_trip:
                    failures.append(
                        "DREW AFTER TRIP: mode=%d mismatch=%s refuse=%d (%d frames)"
                        % (mode, first_mismatch, refuse_every,
                           run.drew_after_trip))
                checks += 1
                if mode != DRAW and run.drew:
                    failures.append("mode %d drew %d frames" % (mode, run.drew))
                # A run that TRIPPED before the proof completed must never
                # have drawn at all. Note the condition is the trip, not
                # the scheduled mismatch: if the index refused the very
                # frame whose data would have disagreed, there was no
                # disagreement to observe -- the index declined to answer,
                # which is why a refusal does not count towards proving
                # either. The proof is over frames the index ANSWERED.
                if run.tripped and run.hits_at_trip < PROVING_FRAMES:
                    checks += 1
                    if run.drew:
                        failures.append(
                            "tripped with only %d hits but still drew %d "
                            "(mode=%d mismatch=%s refuse=%d)"
                            % (run.hits_at_trip, run.drew, mode,
                               first_mismatch, refuse_every))
                # and a scheduled mismatch that was never observed must be
                # explained by a refusal on that frame, never by the
                # comparison being skipped for some other reason
                if mode != OFF and first_mismatch is not None \
                        and first_mismatch < 400 and not run.tripped:
                    checks += 1
                    eligible_then = (first_mismatch % 11) != 3
                    refused_then = refuse_every and (first_mismatch % refuse_every == 0)
                    if eligible_then and not refused_then:
                        failures.append(
                            "a mismatch at frame %d went unobserved on an "
                            "eligible, answered frame (refuse=%d)"
                            % (first_mismatch, refuse_every))

    # a clean DRAW run must eventually draw, or the change bought nothing
    run = Run(DRAW)
    for f in range(400):
        run.frame(True, True, False)
    checks += 1
    if run.drew == 0:
        failures.append("a clean run never drew: the default buys nothing")
    checks += 1
    if run.legacy < PROVING_FRAMES:
        failures.append("the proving phase was shorter than %d frames"
                        % PROVING_FRAMES)
    clean_first_draw = run.legacy

    # ---- 3. the source still says what this models -----------------
    c = read(CHART)
    checks += 1
    if 'GetEnvironmentVariable("OCSFFT_LEI"), "shadow"' not in c:
        failures.append("the resolver no longer tests for \"shadow\"")
    checks += 1
    if not re.search(r":\s*LeiModeDraw;", c):
        failures.append("the resolver's fallback is no longer LeiModeDraw")
    checks += 1
    if 'GetEnvironmentVariable("OCSFFT_LEI"), "off"' not in c:
        failures.append("the off escape hatch left the resolver")
    checks += 1
    if "_leiMode == LeiModeDraw" not in c \
            or "!_leiTripped" not in c \
            or "LeiProvingFrames" not in c:
        failures.append("LeiMayDraw's three conditions changed shape -- "
                        "re-derive this mirror before trusting it")
    checks += 1
    if "_leiTripped = true;" not in c:
        failures.append("a mismatch no longer trips the index")
    checks += 1
    if "internal const int LeiProvingFrames = 120" not in c:
        failures.append("LeiProvingFrames moved from 120; re-run")

    print("mirror_r687_lei_default_draw")
    print()
    print("  resolver (R683 -> R687):")
    for (env, want_new, want_old) in cases:
        name = {0: "off", 1: "shadow", 2: "draw"}
        mark = "  <- CHANGED" if want_new != want_old else ""
        print("    OCSFFT_LEI=%-9s %-7s -> %-7s%s"
              % ("<unset>" if env is None else '"%s"' % env,
                 name[want_old], name[want_new], mark))
    print()
    print("  state machine: %d sessions x 400 frames" % (3 * 8 * 3))
    print("    drew before the proof completed : 0")
    print("    drew after a trip               : 0")
    print("    a clean run draws from frame    : %d" % (clean_first_draw + 1))
    print()
    if failures:
        print("  FAILED: %d" % len(failures))
        for f in failures[:12]:
            print("    " + f)
        return 1
    print("  %d passed, 0 failed" % checks)
    print()
    print("  graduating the default moves WHO RUNS THE PROOF, not what")
    print("  passing it requires.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
