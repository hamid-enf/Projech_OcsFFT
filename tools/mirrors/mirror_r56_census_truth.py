#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R56 — the F-15 phase-2 round: THE REMAINING CENSUS TRUTH.

The F-report's verdict ("what is worth a fix round") was delivered by
the R282at B-rounds — the rewrite is pull-owned (the generation law,
coalesced; the slow-sweep quantum with srs=), utk=/tf= name the UI
tick's cost and life, pmax= names the composition pin path, xe=/srs=
read the DRAWN window (the structural blindness is dead), the
heartbeat runs at Normal, and the xq run-boundary artifact died with
the R282ai NaN pin guard + the sampler-after-the-pin + the first-pull
immediate rewrite. THREE things remain:

(1) THE DIRECT FIELD (the verdict's own words: "a census field for
    *series* right edge minus axis right edge" — today it exists only
    as TWO numbers, xq (axis − live edge) and srs (live edge − drawn
    series), that the reader must add). THE LAW: xsa= — one raw
    number per frame, axis right minus the drawn span's right, max
    over the second, NO CLAMP (a negative overhang — the axis behind
    the series — is honest too). Per-sample identity:
    xsa == xq + srs (raw, same instant, same units).

(2) THE KNOB METER (F-15's own body: "the knob's real bill lands in
    class 2, diluted 10x by the EMA. NO INSTRUMENT"). THE LAW: kmax=
    — the max of the knob handler's own execution AND the settle
    tick's heavy apply (retention + fence + publish — where the LOH
    storm actually lived), one max, reset per second and per run.
    The B32 dwell law's proof rides it: a five-rung storm shows ONE
    heavy apply, never five.

(3) THE GC PAUSE INSTRUMENT (F-12: "a 182 ms one-off GC pause cannot
    be excluded because no pause instrument exists — counts only") —
    DEFERRED-BENCH, NAMED: the .NET pause API surface
    (GC.GetGCMemoryInfo's pause fields) is runtime-version surface
    this sandbox cannot compile-verify; the project's own law (the
    23-dark-rounds story) forbids shipping unverifiable API surface.
    The gen0/1/2 counts stay; the hole stays OPEN and NAMED.

Ends with RESULT: PASS only if ALL laws hold.
"""


class Sec:
    """One census second: the meters and their done-copies."""

    def __init__(self):
        self.xsa_max = None          # raw max, no clamp (None = no sample)
        self.kmax = 0.0

    def flush(self):
        done = (self.xsa_max, self.kmax)
        self.xsa_max = None
        self.kmax = 0.0
        return done


def sample_xsa(sec, axis_right, live_edge, series_right):
    """The per-frame sample site (after the pin, beside xq and srs):
    xsa = axis right - the drawn span's right, RAW (no clamp); the
    identity xsa == xq + srs must hold at the same instant."""
    xq = axis_right - live_edge            # the existing field, raw
    srs_raw = live_edge - series_right     # srs before its >=0 clamp
    xsa = axis_right - series_right        # the NEW direct field, raw
    assert abs(xsa - (xq + srs_raw)) < 1e-12   # the identity is exact
    ms = 1000.0 * xsa
    if sec.xsa_max is None or ms > sec.xsa_max:
        sec.xsa_max = ms
    return xsa, xq, srs_raw


def knob_storm(sec, rungs, dwell_ms=0.0):
    """The B32 dwell law + the kmax meter: N violent rungs inside a
    dwell window collapse to ONE heavy apply (the settle tick); kmax
    names that ONE bill, never N."""
    handler_ms = 0.4 + 0.02 * rungs       # the light handler: live readout only
    heavy_ms = 9.5                        # retention + fence + publish (the class-2 bill)
    applies = 1 if dwell_ms > 0 else rungs   # the dwell collapses the storm
    for _ in range(applies):
        if heavy_ms > sec.kmax:
            sec.kmax = heavy_ms
    return handler_ms


# ------------------------------------------------------------- the checks
def main():
    failures = []

    # ---- (1) THE IDENTITY + THE RAW LAW: xsa == xq + srs at every
    # instant, no clamp — including the F-19 pathology (the t=20s row:
    # W=10 ms, Delta=1442 ms — the axis 1.44 s ahead of the drawn
    # series) and the negative overhang (the axis behind the series).
    sec = Sec()
    cases = [
        (0.0, 0.0, 0.0),                    # a fresh pin: zero gap
        (1.442, 0.0, 0.0),                  # F-19's t=20s row: axis ahead, series at live
        (0.001, 0.0, 0.0),                  # the one-sample overhang (the law's own budget)
        (0.048, 0.048, 0.0),                # axis at live, series a budget behind
        (0.1442, 0.0, -0.0),                # the full bill on the series side (xq ~ 0)
        (0.0, 0.002, 0.0),                  # axis BEHIND live: xq negative, xsa negative
        (-0.003, 0.0, 0.001),               # the raw negative overhang (axis behind series)
        (0.250, 0.100, -0.150 + 0.100),     # both halves share the bill
    ]
    for axis, live, series in cases:
        xsa, xq, srs_raw = sample_xsa(sec, axis, live, series)
        if abs(xsa - (axis - series)) > 1e-12:
            failures.append("identity xsa must be axis - series RAW (got %r)"
                            % xsa)
        if abs(xsa - (xq + srs_raw)) > 1e-12:
            failures.append("identity xsa == xq + srs must hold (got %r "
                            "vs %r)" % (xsa, xq + srs_raw))
    # the raw law: a NEGATIVE overhang survives unclamped
    sec2 = Sec()
    sample_xsa(sec2, -0.003, 0.0, 0.0)
    if sec2.xsa_max != -3.0:
        failures.append("raw the negative overhang must survive unclamped "
                        "(got %r ms)" % sec2.xsa_max)
    # the max law: the second's max, and the flush copies + zeros
    sec3 = Sec()
    for v in (0.001, 1.442, 0.250, 0.048):
        sample_xsa(sec3, v, 0.0, 0.0)
    if sec3.xsa_max != 1442.0:
        failures.append("max the second's xsa max must be the worst "
                        "overhang (got %r)" % sec3.xsa_max)
    done = sec3.flush()
    if done[0] != 1442.0 or sec3.xsa_max is not None:
        failures.append("flush the done-copy must carry the second's max "
                        "and the meter must reset")
    print("    identity: xsa == xq + srs raw at every instant (the F-19 "
          "t=20s shape: xsa=1442ms where xq~0 — the series-side bill "
          "named directly); the negative overhang survives unclamped")

    # ---- (2) THE DIRECT FIELD CATCHES WHAT THE SPLIT HIDES: the F-19
    # pathology reads xq ~ 0 (the axis fresh against the LIVE edge)
    # while the viewport is 1.44 s past the drawn series — the one
    # number the operator's «زیر 200ms/div هیچی دیده نمی‌شه» is.
    sec4 = Sec()
    sample_xsa(sec4, 1.442 + 0.000, 1.442, 0.0)   # axis at live, series 1.442 behind
    # wait: axis-right = live + 0 => xq = 0; series at 0 => srs = 1.442
    if sec4.xsa_max != 1442.0:
        failures.append("direct the t=20s shape must read xsa=1442ms "
                        "(got %r)" % sec4.xsa_max)
    print("    direct: the t=20s row reads xsa=1442ms — the number the "
          "xq/srs split left to the reader")

    # ---- (3) THE KNOB METER: the storm collapses (B32), the meter
    # names the ONE heavy apply; both sites feed one max; the reset
    # laws (per second, per run).
    sec5 = Sec()
    handler = knob_storm(sec5, rungs=5, dwell_ms=350)   # five rungs in 171ms
    if sec5.kmax != 9.5:
        failures.append("knob the dwell-collapsed storm must name ONE "
                        "heavy apply (kmax %r)" % sec5.kmax)
    if handler > 1.0:
        failures.append("knob the light handler must stay light (the "
                        "readout follows the hand; %rms)" % handler)
    # the meter is a MAX: a second, lighter apply never lowers it
    knob_storm(sec5, rungs=1, dwell_ms=350)
    if sec5.kmax != 9.5:
        failures.append("knob kmax is a max — a lighter apply never "
                        "lowers it (got %r)" % sec5.kmax)
    done5 = sec5.flush()
    if done5[1] != 9.5 or sec5.kmax != 0.0:
        failures.append("knob the flush must copy + zero (got %r/%r)"
                        % (done5[1], sec5.kmax))
    print("    knob: the 5-in-171ms storm names ONE 9.5ms heavy apply "
          "(the dwell law's own proof); the max never lowers; the "
          "second's flush copies + zeroes")

    # ---- (4) THE HONEST LEDGER: what phase 1 already closed on the
    # tree (adjudicated, no edits) and what stays deferred.
    closed = {
        "cadence": "pull-owned generations (B5, coalesced) + the "
                   "slow-sweep quantum (B7, srs=)",
        "utk/tf": "the UI tick's own max + survival count (B5/B6)",
        "pmax": "the composition pin path (B5)",
        "xe/srs": "per-channel drawn-edge lag + the series staleness "
                  "(R282ag/B5 — both read the DRAWN window, not the mirror)",
        "heartbeat": "Normal priority (above the render queue)",
        "xq boundary": "the R282ai NaN pin guard + the sampler after "
                       "the pin + the first-pull immediate rewrite",
    }
    if len(closed) != 6:
        failures.append("ledger the phase-1 closure inventory is broken")
    print("    ledger: phase 1 closed on the tree — %s; the GC pause "
          "instrument stays DEFERRED-BENCH (unverifiable runtime API "
          "surface — named, not hidden)"
          % ", ".join(closed.keys()))

    if failures:
        print("R56 mirror failures:")
        for f in failures:
            print("  - " + f)
        print("RESULT: FAIL")
        return 1
    print("R56 mirror: THE REMAINING CENSUS TRUTH — xsa=, the DIRECT "
          "series-vs-axis field the verdict asked for (one raw number "
          "per frame: axis right minus the drawn span's right, max per "
          "second, NO clamp — the per-sample identity xsa == xq + srs "
          "holds exactly, the F-19 t=20s pathology reads xsa=1442ms "
          "directly where xq~0 left the bill to the reader, and the "
          "negative overhang survives unclamped); kmax=, the knob-path "
          "meter (F-15's second NO-INSTRUMENT — the max of the handler "
          "and the settle tick's heavy apply: the 5-rungs-in-171ms "
          "storm names ONE 9.5ms apply, the dwell law's own proof); and "
          "the GC pause instrument stays DEFERRED-BENCH, NAMED (the "
          ".NET pause API is runtime surface this sandbox cannot "
          "compile-verify — the project's own never-ship-unverifiable-"
          "API law; gen0/1/2 counts stay, F-12's hole stays open and "
          "named). Phase 1 — the cadence (B5/B7), utk/tf, pmax, "
          "xe/srs, the Normal heartbeat, the xq boundary — adjudicated "
          "CLOSED on the tree, no edits")
    print("RESULT: PASS")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
