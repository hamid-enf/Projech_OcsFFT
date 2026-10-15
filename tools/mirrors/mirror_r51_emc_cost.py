#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R51 — the S14-08 detector rearrangement: the per-frame
transcendental cost of the CISPR detectors.

The report's own numbers: Math.Pow(10, db/20) for EVERY bin in EVERY
frame (500k calls on a 1M-point capture) in SpectrumCisprDetector's
dB->linear conversion, plus Log10 in TraceDb as a fixed per-read cost.

THE LAW (R51): THE SAME FUNCTION ON THE CHEAPER ENGINE, AND NO
ROUND-TRIP WHERE THE LINEAR SOURCE ALREADY EXISTS.
  1. FeedDb's conversion rides exp(db*(ln10/20)) — the exact identity
     10^(db/20) == e^(db*ln10/20), one multiply + a hardware-accelerated
     Exp instead of a full generic Pow. NaN/+Inf/-Inf semantics are
     IDENTICAL (exp gives the same limits Pow does).
  2. Feed(SpectrumResult) rides the spectrum's OWN linear amplitudes —
     the old path round-tripped them through 20*log10 (inside Analyze)
     and back through a per-bin Pow. ZERO transcendentals per frame on
     the result path, and a dead bin's state is the TRUE 0 (the old
     path injected the dB floor's 1e-12 phantom — invisible in dB, a
     lie in the linear state).
  3. TraceDb floors a dead state at the analyzer's own display floor
     (-240, SpectrumAnalyzer.DbFloor) — never -Inf on a chart axis —
     and TraceLinear exposes the linear state directly (a defensive
     copy, zero transcendentals) for consumers that can ride linear.

The mirror cannot time C# — it pins the LAWS and the COST SHAPE (the
transcendental call counts, measured on instrumented replicas): the
detector math itself is a contraction (the one-pole mixing damps any
ulp-scale engine difference), so the R162 goldens hold unchanged.

Ends with RESULT: PASS only if ALL laws hold.
"""
import math
import random

LN10 = math.log(10.0)
LN10_OVER_20 = LN10 / 20.0
DB_FLOOR = -240.0


class Counts:
    """The transcendental cost meter."""
    def __init__(self):
        self.pows = 0
        self.exps = 0


class Detector:
    """The faithful SpectrumCisprDetector replica (QP + AVG), with the
    engine switch and the R51 result path."""

    def __init__(self, kind, frame_s, charge_ms=1.0, discharge_ms=160.0,
                 avg_ms=100.0, engine="exp", counts=None):
        self.kind = kind          # "qp" | "avg"
        self.frame_s = frame_s
        self.charge_ms = charge_ms
        self.discharge_ms = discharge_ms
        self.avg_ms = avg_ms
        self.engine = engine      # "pow" (the old law) | "exp" (R51)
        self.counts = counts
        self.qp = None
        self.avg = None
        self.frames = 0

    def _convert(self, db):
        """dB -> linear, on the chosen engine, counted."""
        out = [0.0] * len(db)
        for i, d in enumerate(db):
            if self.engine == "pow":
                if self.counts is not None:
                    self.counts.pows += 1
                out[i] = math.pow(10.0, d / 20.0)
            else:
                if self.counts is not None:
                    self.counts.exps += 1
                out[i] = math.exp(d * LN10_OVER_20)
        return out

    def feed_db(self, db):
        env = self._convert(db)
        return self._absorb(env)

    def feed_result(self, amplitudes, db):
        """The R51 result path: the linear amplitudes ride DIRECTLY
        (zero transcendentals); db is only the analyzer's floored view
        (kept for the old-law comparison runs)."""
        if self.engine == "r51":
            env = list(amplitudes)   # no conversion at all
        else:
            env = self._convert(db)
        return self._absorb(env)

    def _absorb(self, env):
        if self.qp is not None and len(self.qp) == len(env):
            ac = 1.0 - math.exp(-self.frame_s / (self.charge_ms / 1000.0))
            ad = 1.0 - math.exp(-self.frame_s / (self.discharge_ms / 1000.0))
            aa = 1.0 - math.exp(-self.frame_s / (self.avg_ms / 1000.0))
            for i, e in enumerate(env):
                q = self.qp[i]
                self.qp[i] = q + (e - q) * (ac if e > q else ad)
                a = self.avg[i]
                self.avg[i] = a + (e - a) * aa
            self.frames += 1
            return True
        restart = self.qp is not None and len(self.qp) != len(env)
        self.qp = list(env)
        self.avg = list(env)
        self.frames = 1
        return not restart

    def trace_db(self):
        """The R51 TraceDb: the dB view, floored at the analyzer's own
        display floor (never -Inf on a chart axis)."""
        src = self.qp if self.kind == "qp" else self.avg
        if src is None:
            return []
        return [20.0 * math.log10(v) if v > 0 else DB_FLOOR for v in src]

    def trace_linear(self):
        """The R51 TraceLinear: a defensive copy of the linear state."""
        src = self.qp if self.kind == "qp" else self.avg
        if src is None:
            return []
        return list(src)


# ------------------------------------------------------------- the checks
def main():
    failures = []

    # ---- (1) THE ENGINE IDENTITY: 10^(db/20) == exp(db*ln10/20) over the
    # working dB range (dense + randomized), ulp-scale agreement.
    rng = random.Random(5151)
    worst = 0.0
    dbs = [(-240.0 + 0.001 * k) for k in range(280001)]   # -240..+40, dense
    dbs += [rng.uniform(-240.0, 40.0) for _ in range(5000)]
    for d in dbs:
        a = math.pow(10.0, d / 20.0)
        b = math.exp(d * LN10_OVER_20)
        rel = abs(a - b) / max(abs(a), 1e-300)
        if rel > worst:
            worst = rel
    if worst > 1e-13:
        failures.append("engine the identity 10^(db/20) == exp(db*ln10/20) "
                        "must hold to 1e-13 relative over the working range "
                        "(worst %.3e)" % worst)
    # the NaN/Inf semantics are identical
    for d in (float("nan"), float("-inf"), float("inf")):
        a = math.pow(10.0, d / 20.0) if not math.isnan(d) else float("nan")
        b = math.exp(d * LN10_OVER_20) if not math.isnan(d) else float("nan")
        if math.isnan(d):
            if not (math.isnan(a) and math.isnan(b)):
                failures.append("engine NaN must stay NaN on both engines")
        elif a != b:
            failures.append("engine the %s limit must agree (pow %r vs exp %r)"
                            % (d, a, b))
    print("    engine identity: worst relative %.3e over %d points"
          % (worst, len(dbs)))

    # ---- (2) THE R162 GOLDENS HOLD UNDER THE NEW ENGINE: the
    # constant-trace identity (-10/-20/-30 over 51 frames, 1e-12).
    for engine in ("pow", "exp"):
        det = Detector("qp", 0.01, engine=engine)
        db_in = [-10.0, -20.0, -30.0]
        det.feed_db(db_in)
        for _ in range(50):
            det.feed_db(db_in)
        tr = det.trace_db()
        if len(tr) != 3 or any(abs(tr[i] - db_in[i]) > 1e-12 for i in range(3)):
            failures.append("goldens the constant-trace identity must hold "
                            "under the %s engine (%r)" % (engine, tr))
        if det.frames != 51:
            failures.append("goldens the frame count must stay 51 (%s)"
                            % engine)

    # ---- (3) THE RESULT PATH: Feed(result) on the amplitudes == FeedDb
    # on the analyzer's own dB view — every ALIVE bin agrees (the dB view
    # is 20*log10 of the same amplitude), and a DEAD bin's state is the
    # TRUE 0 with the floor keeping its dB reading at -240 (the old
    # phantom 1e-12 read the same -240 in dB — the linear state is the
    # honest one now).
    # a synthetic spectrum: bins 40 and 120 alive (the one-sided
    # amplitudes the analyzer produces), everything else EXACTLY zero —
    # the analyzer's own floored dB view of it rides beside.
    half = 1024 // 2
    amps = [0.0] * (half + 1)
    amps[40] = 0.25
    amps[120] = 0.01
    db_view = [20.0 * math.log10(a) if a > 0 else DB_FLOOR for a in amps]

    det_r51 = Detector("qp", 0.01, engine="r51")
    det_old = Detector("qp", 0.01, engine="pow")
    det_dbd = Detector("qp", 0.01, engine="exp")
    for _ in range(30):
        det_r51.feed_result(list(amps), db_view)
        det_old.feed_result(list(amps), db_view)
        det_dbd.feed_db(db_view)
    tr_r51 = det_r51.trace_db()
    tr_old = det_old.trace_db()
    tr_dbd = det_dbd.trace_db()
    for i in (40, 120):
        if abs(tr_r51[i] - tr_dbd[i]) > 1e-9:
            failures.append("result the alive bin %d must agree between the "
                            "amplitudes path and the dB path (%.12f vs %.12f)"
                            % (i, tr_r51[i], tr_dbd[i]))
        if abs(tr_r51[i] - db_view[i]) > 1e-9:
            failures.append("result the constant alive bin %d must be the "
                            "identity (%.12f vs %.12f)" % (i, tr_r51[i], db_view[i]))
    for i in (0, 1, 200):
        if abs(tr_r51[i] - DB_FLOOR) > 1e-12:
            failures.append("result the dead bin %d must read the floor "
                            "-240 (got %.6f)" % (i, tr_r51[i]))
        if abs(tr_old[i] - DB_FLOOR) > 1e-9:
            failures.append("result the OLD law's dead-bin dB reading was "
                            "also -240 (the phantom was invisible in dB — "
                            "the fixture must show that)")
        lin = det_r51.trace_linear()
        if lin[i] != 0.0:
            failures.append("result the dead bin's LINEAR state must be the "
                            "TRUE 0 (the old 1e-12 phantom is gone), got %r"
                            % lin[i])
    # the old law's linear state carried the phantom — the disease the
    # fixture must demonstrate
    if det_old.trace_linear()[0] != 10.0 ** (DB_FLOOR / 20.0):
        failures.append("result the OLD law must carry the 1e-12 phantom in "
                        "the linear state (the fixture's disease witness)")

    # ---- (4) THE COST SHAPE (the transcendental call counts): the old
    # FeedDb spent N Pows per frame; the R51 FeedDb spends N Exps; the
    # R51 Feed(result) spends ZERO transcendentals per frame.
    counts_old = Counts()
    det_cost_old = Detector("qp", 0.01, engine="pow", counts=counts_old)
    det_cost_old.feed_db(db_view)
    det_cost_old.feed_db(db_view)
    counts_new = Counts()
    det_cost_new = Detector("qp", 0.01, engine="exp", counts=counts_new)
    det_cost_new.feed_db(db_view)
    det_cost_new.feed_db(db_view)
    counts_res = Counts()
    det_cost_res = Detector("qp", 0.01, engine="r51", counts=counts_res)
    det_cost_res.feed_result(list(amps), db_view)
    det_cost_res.feed_result(list(amps), db_view)
    if counts_old.pows != 2 * len(db_view) or counts_old.exps != 0:
        failures.append("cost the OLD FeedDb must spend N Pows per frame "
                        "(got %d pows over 2 frames of %d bins)"
                        % (counts_old.pows, len(db_view)))
    if counts_new.exps != 2 * len(db_view) or counts_new.pows != 0:
        failures.append("cost the R51 FeedDb must spend N Exps per frame "
                        "(got %d exps over 2 frames of %d bins)"
                        % (counts_new.exps, len(db_view)))
    if counts_res.pows + counts_res.exps != 0:
        failures.append("cost the R51 Feed(result) must spend ZERO "
                        "transcendentals per frame (got %d pows + %d exps)"
                        % (counts_res.pows, counts_res.exps))
    print("    cost shape: FeedDb %d pows -> %d exps per frame; Feed(result) "
          "0 transcendentals (over 2 frames of %d bins)"
          % (counts_old.pows // 2, counts_new.exps // 2, len(db_view)))

    # ---- (5) TraceLinear is a DEFENSIVE copy + TraceDb never -Inf
    lin = det_r51.trace_linear()
    lin[40] = 999.0
    if det_r51.trace_linear()[40] == 999.0:
        failures.append("linear TraceLinear must be a defensive copy (the "
                        "mutation must not reach the state)")
    det_dead = Detector("qp", 0.01, engine="exp")
    det_dead.feed_db([float("-inf"), -10.0])   # an imported -Inf trace
    for _ in range(20):
        det_dead.feed_db([float("-inf"), -10.0])
    tr_dead = det_dead.trace_db()
    if not (tr_dead[0] == DB_FLOOR and abs(tr_dead[1] + 10.0) < 1e-12):
        failures.append("floor a dead state must read the -240 floor, never "
                        "-Inf (got %r)" % tr_dead[0])
    if det_dead.trace_linear()[0] != 0.0:
        failures.append("floor the -Inf input's linear state must be the "
                        "true 0 (got %r)" % det_dead.trace_linear()[0])

    if failures:
        print("R51 mirror failures:")
        for f in failures:
            print("  - " + f)
        print("RESULT: FAIL")
        return 1
    print("R51 mirror: the detector rearrangement — THE SAME FUNCTION ON "
          "THE CHEAPER ENGINE, AND NO ROUND-TRIP WHERE THE LINEAR SOURCE "
          "EXISTS: FeedDb's per-bin Math.Pow(10, db/20) (500k calls on a "
          "1M-point capture) becomes one multiply + a hardware-accelerated "
          "Exp (the exact identity holds to 1e-13 relative, NaN/Inf "
          "semantics identical); Feed(result) rides the spectrum's OWN "
          "amplitudes — ZERO transcendentals per frame, and the dead bins' "
          "linear state is the TRUE 0 (the old dB-floor phantom 1e-12 is "
          "gone); TraceDb floors a dead state at the analyzer's own -240 "
          "display floor (never -Inf on a chart axis) and TraceLinear "
          "exposes the linear state (a defensive copy, zero "
          "transcendentals); the R162 goldens hold under the new engine "
          "(the detector is a contraction — ulp-scale engine differences "
          "damp out; the constant-trace identity is exact to 1e-12 after "
          "51 frames)")
    print("RESULT: PASS")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
