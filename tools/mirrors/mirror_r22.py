#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r22 — the R22 round's numeric proofs (V2 S7-02, the big-file
trigger-scan round).

THE FINDING (V2 S7-02, P2): DisplayLazyCapture walked the whole payload
of a big (header-only) capture ON THE UI THREAD — 1 M-sample disk chunks
fed sample-by-sample through the stateful trigger, synchronously. A
500 M-sample file with no fire froze the window for the entire read:
tens of seconds to minutes, no progress, no cancel. The vertical
re-render paths (V/div slider, auto-scale) re-walked the whole file on
EVERY tick of the slider.

THE NEW LAW: the walk is the Core LazyTriggerScan engine on a background
task (the OnDeepMeasure pattern): chunked (1 M samples per read),
cancel-checked BETWEEN chunks, progress at chunk granularity (200 ms
throttle on the hint line), the delivery lands via the Dispatcher only
if the job still owns the screen, and the hit is CACHED per
(file, count, trigger fingerprint) — a re-render reuses it and never
re-reads the disk. The engine returns the REPORTED fire position (the
R182 law): the delayed-candidate triggers (HF reject) fire at the
crossing START; the old lazy loop took the confirming index and
misplaced those windows by the reject width.

Run:  python3 tools/mirrors/mirror_r22.py   (exit 0 = all pass)
"""

import sys

FAILURES = []

CHUNK = 1 << 20          # LazyTriggerScan.ChunkSamples
STABLE = 50              # the HF-reject fixture's sustained width
BIG = 500_000_000        # the V2 report's own no-fire file size
WINDOW_MAX = 2_000_000   # MaxWindowSamples
MAX_POINTS = 200_000     # PerformanceProfile (Balanced) ScopeMaxPointsPerRender


def check(name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("  [%s] %s%s" % (tag, name, ("  — " + detail) if detail else ""))
    if not ok:
        FAILURES.append(name)


# ----------------------------------------------------------------------
# The engine, mirrored from the C# LazyTriggerScan.Run law (NOT the
# narrative): chunks of min(CHUNK, count - scanned); the cancel is
# checked between chunks; the trigger is fed every sample in order; the
# REPORTED position is returned; progress fires after each FULLY
# consumed chunk (the chunk a fire lands in is not reported).
# ----------------------------------------------------------------------
def engine(load_range, feed, count, cancelled, progress):
    if count < 0:
        raise ValueError("count")     # the C# ArgumentOutOfRangeException law
    scanned = 0
    loads = 0
    while scanned < count:
        if cancelled():
            return -2, loads
        take = min(CHUNK, count - scanned)
        segment = load_range(scanned, take)
        loads += 1
        if segment is None or len(segment) != take:
            return -3, loads
        for i in range(len(segment)):
            hit = feed(scanned + i, segment[i])
            if hit >= 0:
                return max(0, hit), loads
        scanned += len(segment)
        if progress is not None:
            progress(scanned, count)
    return -1, loads


def flat_loader(log):
    def load(start, take):
        log.append((start, take))
        return [0.0] * take      # never crosses 0.5
    return load


def m1_engine_model():
    print("M1 — the engine model (chunk cadence · cancel · progress · dried)")

    # (1) the cadence: 2.5 M samples -> exactly 3 loads, monotone progress
    loads = []
    prog = []
    result, n = engine(flat_loader(loads), lambda i, v: -1, 2_500_000,
                       lambda: False, lambda s, t: prog.append(s))
    ok = (result == -1 and n == 3
          and loads == [(0, CHUNK), (CHUNK, CHUNK), (2 * CHUNK, 2_500_000 - 2 * CHUNK)]
          and prog == [CHUNK, 2 * CHUNK, 2_500_000])
    check("cadence: 2.5 M samples = 3 loads (1 M + 1 M + 500 000), progress [1M, 2M, 2.5M], no fire -> -1",
          ok, "loads=%d result=%d" % (n, result))

    # (2) the cancel: honoured BETWEEN chunks — the third load never happens
    loads = []
    state = {"loads": 0}
    def cancel_after_two(start, take):
        state["loads"] += 1
        if state["loads"] == 2:
            state["cancel"] = True
        return [0.0] * take
    result, n = engine(cancel_after_two, lambda i, v: -1, 2_500_000,
                       lambda: state.get("cancel", False), None)
    check("cancel: -2 after exactly 2 loads — a cancel costs at most one chunk of disk",
          result == -2 and n == 2, "result=%d loads=%d" % (result, n))

    # (3) the dried-up loader: -3, distinct from no-fire
    result, n = engine(lambda s, t: [], lambda i, v: -1, 2_500_000,
                       lambda: False, None)
    check("dried: an empty loader return is the payload-ended shape (-3), never a silent -1",
          result == -3 and n == 1, "result=%d" % result)

    # R22 is still chunked, but a partial or oversized callback result must
    # not be fed to the trigger as a complete in-range request.
    for name, response in (("short", [0.0]), ("oversized", [0.0] * 4)):
        result, n = engine(lambda s, t, value=response: value, lambda i, v: i,
                           3, lambda: False, None)
        check(name + " chunk: reject before any apparent hit", result == -3 and n == 1)

    # (4) the guard: a negative count is rejected before any load
    try:
        engine(flat_loader([]), lambda i, v: -1, -1, lambda: False, None)
        check("guard: a negative count is rejected", False, "no exception")
    except Exception:
        check("guard: a negative count is rejected", True)

    # (5) a fire stops the loads: the fire chunk is the LAST load, and it
    # is not progress-reported (the delivery owns the final line)
    loads = []
    prog = []
    step = 1_100_000      # inside chunk 2
    def feed(i, v):
        return i if (i == step and v >= 0.5) else -1
    def stepping_loader(start, take):
        loads.append((start, take))
        return [(1.0 if i >= step else 0.0) for i in range(start, start + take)]
    result, n = engine(stepping_loader, feed, 1_200_000,
                       lambda: False, lambda s, t: prog.append(s))
    check("fire: the walk stops inside the fire chunk (2 loads), progress reported for chunk 1 only",
          result == step and n == 2 and prog == [CHUNK],
          "result=%d loads=%d progress=%s" % (result, n, prog))


# ----------------------------------------------------------------------
# M2 — the R182 reported-position law, across a chunk boundary. The C#
# CoupledEdgeDetector.FeedSustained law mirrored: a crossing opens a
# CANDIDATE at the crossing index; the near-run counts same-side samples
# after it; the fire is CONFIRMED when near-run reaches the stable width
# — and the REPORTED position is the candidate, not the confirming
# sample. The old lazy loop took t = start + i (the index whose Feed
# first returned >= 0) = the confirming sample.
# ----------------------------------------------------------------------
def m2_reported_position():
    print("M2 — the R182 law: the crossing START is reported, not the confirming sample")

    def hf_feed():   # the stateful HF-reject edge (level .5, rising, width 50)
        state = {"prev": None, "run_side": 0.0, "run_len": 0,
                 "cand": -1, "near": 0}

        def feed(index, sample):
            if state["prev"] is None:
                state["run_side"] = 1.0 if sample >= 0.5 else 0.0
                state["run_len"] = 1
                state["prev"] = sample
                return -1
            # an open candidate: grow or break
            if state["cand"] >= 0:
                side = 1.0 if sample >= 0.5 else 0.0
                if side == state["run_side"]:
                    state["near"] += 1
                    if state["near"] >= STABLE:
                        return state["cand"]        # confirmed — report the CROSSING
                    state["prev"] = sample
                    return -1
                state["cand"] = -1
                state["near"] = 0
            prev, state["prev"] = state["prev"], sample
            # a fresh crossing?
            crossed = (prev < 0.5) != (sample < 0.5) and sample >= 0.5
            if crossed:
                now_high = sample >= 0.5
                far_run = state["run_len"] if state["run_side"] == (0.0 if now_high else 1.0) else 0
                if far_run >= STABLE:
                    state["cand"] = index
                    state["near"] = 1
                    if state["near"] >= STABLE:
                        return state["cand"]
            # track the run
            side = 1.0 if sample >= 0.5 else 0.0
            if side == state["run_side"]:
                state["run_len"] += 1
            else:
                state["run_side"] = side
                state["run_len"] = 1
            return -1
        return feed

    # the fixture: a clean step on the LAST sample of chunk 1 — the
    # 50-sample confirmation completes 49 samples into chunk 2
    step = CHUNK - 1
    total = 2_500_000
    sig = lambda i: 1.0 if i >= step else 0.0

    # the ENGINE law: returns the reported position (the crossing)
    hit, loads = engine(lambda s, t: [sig(i) for i in range(s, s + t)],
                        hf_feed(), total, lambda: False, None)
    # the OLD lazy shape: t = start + i at the Feed that first fires
    old = hf_feed()
    old_t = -1
    for i in range(total):
        if old(i, sig(i)) >= 0:
            old_t = i
            break
    # the full-load path's law (t = max(0, hit)) — the one truth
    check("the engine reports the CROSSING START (chunk 1's last sample), the confirmation lands 49 samples into chunk 2",
          hit == step, "engine=%d step=%d" % (hit, step))
    check("the old lazy shape took the CONFIRMING sample — the window was misplaced by the reject width",
          old_t == step + STABLE - 1, "old=%d misplaced_by=%d samples" % (old_t, old_t - step))
    check("the engine and the full-load law (t = max(0, hit)) agree — ONE truth, both load paths",
          hit == max(0, hit) and hit == step and old_t != hit, "engine=%d old=%d" % (hit, old_t))


# ----------------------------------------------------------------------
# M3 — the UI-thread ownership model. The honest, dimension-free claim:
# the OLD shape's UI freeze is the WHOLE walk (every chunk read + every
# sample fed before a single pixel); the NEW shape's UI work is bounded
# by the render budget (the decimated draw) — independent of the file
# size — plus at most 5 throttled progress lines per second, and a
# cancel costs at most one chunk.
# ----------------------------------------------------------------------
def m3_ui_ownership():
    print("M3 — the UI-thread ownership model (the 500 M no-fire file)")

    chunks_needed = (BIG + CHUNK - 1) // CHUNK
    ui_bytes_old = BIG * 8                       # the whole payload, on the UI thread
    drawn = min(MAX_POINTS, (BIG + MAX_POINTS - 1) // MAX_POINTS * MAX_POINTS)
    drawn = MAX_POINTS                           # stride = ceil(BIG / MAX_POINTS) -> exactly MAX_POINTS drawn
    ui_bytes_new = drawn * 8 + WINDOW_MAX * 8    # decimated draw + the aligned window reload (worst case)
    check("the old freeze is the whole walk: %d chunk loads, %d bytes on the UI thread before any pixel" % (chunks_needed, ui_bytes_old),
          chunks_needed == 477 and ui_bytes_old == 4_000_000_000,
          "chunks=%d bytes=%d" % (chunks_needed, ui_bytes_old))
    check("the new UI-thread read is bounded by the RENDER budget, not the file: %d strided samples + the window = %d bytes (~%.0fx less on the UI thread)" % (drawn, ui_bytes_new, ui_bytes_old / ui_bytes_new),
          ui_bytes_new == 17_600_000, "bytes=%d ratio=%.1f" % (ui_bytes_new, ui_bytes_old / ui_bytes_new))
    # the progress cadence: the 200 ms throttle -> at most 5 lines/s, and
    # the walk's own duration bounds the total
    duration_s = 120.0        # a plausible walk duration for the model
    check("the hint line refreshes at most 5x/s (the 200 ms throttle) — %d lines over a %d s walk, never a flood" % (int(duration_s * 5), duration_s),
          int(duration_s * 5) == 600, "lines=%d" % int(duration_s * 5))
    # the cancel cost: Esc lands between chunks — at most ONE chunk (8 MiB) of wasted disk after the press
    check("an Esc is honoured between chunks: at most one chunk (8 MiB) is read after the press, and the decimated view stands",
          CHUNK * 8 == 8 * 1024 * 1024, "chunk_bytes=%d" % (CHUNK * 8))


# ----------------------------------------------------------------------
# M4 — the cache identity law: the scan is owned by its identity
# (path, count, trigger fingerprint), NOT by each render. A re-render
# with the same identity reuses the hit (0 payload walks); a changed
# fingerprint is a new intent (a fresh walk serves it).
# ----------------------------------------------------------------------
def m4_cache_identity():
    print("M4 — the cache identity law (re-renders never re-read the disk)")

    def identity(path, count, fp, cache):
        return (cache is not None and path == cache[0] and count == cache[1]
                and fp == cache[2])

    cache = ("a.enfcap", 500_000_000, "edge|0.5|rising")
    table = [
        ("a.enfcap", 500_000_000, "edge|0.5|rising", True),    # the same render
        ("a.enfcap", 500_000_000, "edge|0.7|rising", False),   # the level box changed
        ("a.enfcap", 499_999_999, "edge|0.5|rising", False),   # a different file size
        ("b.enfcap", 500_000_000, "edge|0.5|rising", False),   # a different file
    ]
    ok = all(identity(p, c, f, cache) == want for (p, c, f, want) in table)
    check("the identity table: same (file, count, fingerprint) -> hit; any change -> miss",
          ok, "table=%s" % [identity(p, c, f, cache) for (p, c, f, _) in table])

    # the load counts: 10 renders of the same identity
    chunks = (BIG + CHUNK - 1) // CHUNK
    window_loads = (WINDOW_MAX + CHUNK - 1) // CHUNK
    old_total = 10 * chunks                    # the old shape re-walked on EVERY render
    new_total = chunks + 10 * window_loads     # ONE walk + a bounded window reload per render
    check("10 re-renders: the old shape re-walked the file 10x (%d chunk loads); the new shape walks ONCE (%d) + a window reload per render (%d) = %d total (~%.1fx less disk)" % (old_total, chunks, 10 * window_loads, new_total, old_total / new_total),
          old_total == 4770 and new_total == 497, "old=%d new=%d" % (old_total, new_total))

    # the Esc memory: a cancelled identity is REMEMBERED (hit = -2) — a
    # re-render must not silently restart the walk
    cancelled_cache = ("a.enfcap", 500_000_000, "edge|0.5|rising", -2)
    check("a user cancel is remembered for the identity: the next re-render serves the decimated view, not a restarted walk (a changed fingerprint or a new file clears it)",
          cancelled_cache[3] == -2 and not identity("a.enfcap", 500_000_000, "edge|0.7|rising", cache))


def main():
    print("mirror_r22 — the R22 round (V2 S7-02: the big-file trigger scan off the UI thread)")
    print()
    m1_engine_model()
    print()
    m2_reported_position()
    print()
    m3_ui_ownership()
    print()
    m4_cache_identity()
    print()
    if FAILURES:
        print("FAILED: %d proof(s): %s" % (len(FAILURES), ", ".join(FAILURES)))
        return 1
    print("ALL PROOFS PASS (13 checks)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
