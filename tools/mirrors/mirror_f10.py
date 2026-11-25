#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_f10 — the GPT-F10 twin: the finite rate/frequency guards.

The C# law (this round):
  * The old guards tested only '<= 0' (or '!(x > 0)') — NaN <= 0 is FALSE
    and +Infinity passes both, so a NaN or +Inf sample rate walked into
    the analyzers, the generators and the charts, where dt = 1/Fs became
    0 or NaN and the frequency/time coordinates turned invalid. The
    '!(x > 0)' half-form rejected NaN but still admitted +Inf
    (DistortionMetrics' old shape — the report's exact asymmetry).
  * THE LAW: NumericGuard (Core) — PositiveFinite / NonNegativeFinite
    reject NaN, +Inf and -Inf FIRST, at the public API boundary, before
    any allocation or state change, naming the caller's own parameter.
    Charting keeps its own LOCAL copy of the condition (the report's
    layering ask). The exception CONTRACT is preserved: the sites that
    threw ArgumentException with a message keep their type (the
    condition is upgraded in place); the ArgumentOutOfRangeException
    sites call the helper.

Proofs:
  T1  the truth table — both guards' exact reject/accept sets
  T2  the OLD-law counterfactual, by number — the '<= 0' arithmetic
      admitted NaN and +Inf; dt = 1/Fs then produced 0 and NaN
      coordinates (the exact downstream catch, by construction); the
      '!(> 0)' half-form's asymmetry
  T3  the ORDER law — the guard fires before the allocation (the
      witness stays untouched when the guard throws)
  T4  the layering equivalence — the Charting-local predicate and the
      Core helper predicate agree on every shape of the value grid
  T5  the exception-contract preservation — the ArgumentException
      family keeps its type and message, only the condition widens
  T6  the API-boundary twin — the report's acceptance (Fs = 0, -1,
      NaN, +Inf, -Inf) against a guarded generator twin: the same
      specific error, before any state change
"""

import math
import sys


def positive_finite(value):
    """The twin of NumericGuard.PositiveFinite — returns (ok, reason)."""
    if value != value:                     # NaN
        return False, "NaN"
    if value in (float("inf"), float("-inf")):
        return False, "Inf"
    if value <= 0.0:
        return False, "nonpositive"
    return True, ""


def non_negative_finite(value):
    """The twin of NumericGuard.NonNegativeFinite."""
    if value != value:
        return False, "NaN"
    if value in (float("inf"), float("-inf")):
        return False, "Inf"
    if value < 0.0:
        return False, "negative"
    return True, ""


def charting_local(value):
    """The Charting-local predicate twin (no Core dependency — the same
    three clauses inline)."""
    if value != value:
        return False, "NaN"
    if value in (float("inf"), float("-inf")):
        return False, "Inf"
    if value <= 0.0:
        return False, "nonpositive"
    return True, ""


def check(proof, cond, detail=""):
    if cond:
        print("PASS  %s" % proof)
        return True
    print("FAIL  %s  %s" % (proof, detail))
    return False


def main():
    ok = True

    # T1: the truth table -------------------------------------------------
    rejects = [0.0, -1.0, float("nan"), float("inf"), float("-inf")]
    accepts = [1.0, 1e-300, 1e308, 48000.0, 2.5e6]
    t1 = all(positive_finite(v)[0] is False for v in rejects)
    t1 &= all(positive_finite(v)[0] for v in accepts)
    t1 &= all(non_negative_finite(v)[0] is False
              for v in [-1.0, float("nan"), float("inf"), float("-inf")])
    t1 &= all(non_negative_finite(v)[0] for v in [0.0, 1.0, 1e308])
    ok &= check("T1 the truth table — PositiveFinite rejects 0/-1/NaN/+Inf/-Inf and admits the finite positives; NonNegativeFinite keeps zero legal and rejects the non-finite set",
                t1)

    # T2: the OLD-law counterfactual, by number -----------------------------
    nan = float("nan")
    inf = float("inf")
    old_admitted_nan = not (nan <= 0)          # True: the old '<= 0' guard passed NaN
    old_admitted_inf = not (inf <= 0)          # True: and +Inf
    half_rejected_nan = not (nan > 0)          # True: the '!(>0)' form DID reject NaN
    half_admitted_inf = not (not (inf > 0))    # True: but admitted +Inf
    # the downstream catch, by construction: dt = 1/Fs on the admitted values
    dt_inf = 1.0 / inf                        # 0.0 — every x coordinate identical
    dt_nan = 1.0 / nan                        # NaN — every x coordinate NaN
    xs_old_inf = [i * dt_inf for i in range(4)]
    xs_old_nan = [i * dt_nan for i in range(4)]
    coords_broken_inf = all(x == 0.0 for x in xs_old_inf)
    coords_broken_nan = all(x != x for x in xs_old_nan)
    new_rejects = not positive_finite(nan)[0] and not positive_finite(inf)[0]
    ok &= check("T2 the OLD-law counterfactual, by number — '<= 0' admitted NaN and +Inf, dt=1/Fs then produced all-zero (Inf) and all-NaN (NaN) x coordinates; the '!(> 0)' half-form rejected NaN but admitted +Inf; the new law rejects the whole non-finite set",
                old_admitted_nan and old_admitted_inf and half_rejected_nan and half_admitted_inf
                and coords_broken_inf and coords_broken_nan and new_rejects,
                "dt_inf=%r dt_nan=%r" % (dt_inf, dt_nan))

    # T3: the ORDER law ------------------------------------------------------
    allocated = [False]
    def guarded_api(fs):
        """The boundary twin: the guard fires BEFORE the allocation."""
        good, _ = positive_finite(fs)
        if not good:
            raise ValueError("sampleRateHz")
        allocated[0] = True                    # the 'allocation' — only after the guard
        return [0.0] * 8
    order_ok = True
    for bad in rejects:
        try:
            guarded_api(bad)
            order_ok = False
        except ValueError:
            pass
    order_ok &= not allocated[0]               # NOTHING ran while rejecting
    guarded_api(1000.0)
    order_ok &= allocated[0]
    ok &= check("T3 the ORDER law — every rejection fires before the allocation (the witness stays untouched through all five rejects; the legal call runs)",
                order_ok)

    # T4: the layering equivalence --------------------------------------------
    grid = rejects + accepts + [0.0, -0.0, 5e-324, 1.7976931348623157e308]
    same = all(positive_finite(v)[0] == charting_local(v)[0] for v in grid)
    ok &= check("T4 the layering equivalence — the Charting-local predicate and the Core helper agree on every shape of the value grid (the local copy costs nothing in semantics)",
                same)

    # T5: the exception-contract preservation ----------------------------------
    def old_argument_exception_guard(fs):
        # the pre-F10 shape of the ArgumentException family
        if fs <= 0:
            raise TypeError("Sample rate must be positive.")
        return "work"
    def new_argument_exception_guard(fs):
        # the F10 shape: the condition widens, the TYPE and the message
        # contract stay
        if fs != fs or fs in (float("inf"), float("-inf")) or fs <= 0:
            raise TypeError("Sample rate must be positive.")
        return "work"
    contract = True
    for bad in rejects:
        old_threw = False
        new_threw = False
        try:
            old_argument_exception_guard(bad)
        except TypeError:
            old_threw = True
        try:
            new_argument_exception_guard(bad)
        except TypeError:
            new_threw = True
        # the old form missed NaN and +Inf; the new one catches all — but
        # every case the OLD form threw, the NEW form throws the SAME type
        if old_threw:
            contract &= new_threw
    for good in accepts:
        try:
            new_argument_exception_guard(good)
        except TypeError:
            contract = False
    ok &= check("T5 the exception-contract preservation — every case the old ArgumentException-family guard threw, the upgraded guard throws the SAME type (only the condition widens); the legal set still passes",
                contract)

    # T6: the API-boundary twin (the report's acceptance) ----------------------
    class GeneratorTwin(object):
        def __init__(self, fs):
            good, _ = positive_finite(fs)
            if not good:
                raise ValueError("sampleRateHz")
            self.fs = fs
            self.emitted = 0
    api_ok = True
    for bad in [0.0, -1.0, float("nan"), float("inf"), float("-inf")]:
        threw = False
        try:
            GeneratorTwin(bad)
        except ValueError as ex:
            threw = str(ex) == "sampleRateHz"
        api_ok &= threw
    g = GeneratorTwin(1000.0)
    api_ok &= g.emitted == 0 and g.fs == 1000.0
    ok &= check("T6 the API-boundary twin — Fs = 0, -1, NaN, +Inf, -Inf each raise the SAME specific error naming 'sampleRateHz' at the boundary, before any state exists",
                api_ok)

    print()
    if not ok:
        print("RESULT: mirror_f10 FAILED")
        return 1
    print("RESULT: mirror_f10 all proofs passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
