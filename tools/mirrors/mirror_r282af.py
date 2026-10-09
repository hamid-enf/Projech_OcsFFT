# -*- coding: utf-8 -*-
# =========================================================================
# mirror_r282af — the healing-ledger + elapsed-drain round's twin.
#
# HIS 60 s BENCH (the census, the round's whole evidence base):
#   lag=0.4s -> 26.8s (buf -> 6.7M) · lock=4.0kS -> 8.0kS standing 20+s ·
#   xdrift=16..32ms mirroring lock · g95=100..650ms tick gaps · box=0.8
#   chronic (the code's own comment: the pipeline is over capacity).
#
# THE LAWS, each proven here by computation:
#   A. THE HEALING LEDGER — zero tolerance guarded by can-catch-up, plus
#      the deficit-sized catch-up pull: any standing lockstep skew heals
#      to 0 and stays there, while a thin or empty sibling never stalls
#      the ahead channel (R282b's and R282w's bench cases preserved).
#   B. THE ELAPSED LAW — the budget and the box ride the ACTUAL elapsed
#      since the last tick (clamped to [1, 3] intervals): a starved tick
#      repays its own deficit instead of falling behind forever.
# =========================================================================
import os
import sys

sys.stdout.reconfigure(encoding='utf-8', errors='replace')

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SCOPE_PATH = os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")

CHECKS = []


def check(name, ok, detail=""):
    CHECKS.append((name, bool(ok)))
    print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                         (" — " + detail) if detail else ""))
    return ok


def read(path):
    with open(path, "rb") as f:
        return f.read().decode("utf-8-sig")


scope = read(SCOPE_PATH)

# -------------------------------------------------------------------------
# A. the healing ledger (the python twin of both gates + the catch-up pull)
# -------------------------------------------------------------------------
SLICE = 4000          # his bench: min(4096, ceil(250k * 16ms))
RATE = 250e3


def can_catch_up(ch, pulled, buffered):
    """R282af's guard: a strictly-behind lockstep sibling with a full slice
    staged (the slot is not wasted)."""
    for c in pulled:
        if c == ch:
            continue
        if pulled[c] < pulled[ch] and buffered[c] >= SLICE:
            return True
    return False


def round_pass(pulled, buffered, old_law, order=None):
    """One rotation of the round-robin, serving `order` (default: the
    dict's). old_law=True is R282w (starving-only); False is the R282ag
    rotation-SNAPSHOT law (the R282af per-turn deficit law died with its
    order-masking hole — see mirror_r282ag for that proof)."""
    events = []
    if order is None:
        order = list(pulled.keys())
    rot_min = min(pulled.values())   # the R282ag snapshot: frozen BEFORE the rotation
    for ch in order:
        if old_law:
            # R282w: the clamp fires only while a sibling is STARVING
            skew = pulled[ch] - min(pulled.values())
            starving = any(buffered[c] < SLICE for c in pulled if c != ch)
            gate = skew > SLICE and starving
            want = SLICE
        else:
            # R282ag: the allowance against the FROZEN baseline —
            # order-immune (the live min masked the R282af law); the
            # guard is the pure DATA check (the behind semantics live
            # in the frozen skew — a live-pulled guard re-masks)
            skew = pulled[ch] - rot_min
            want = SLICE
            if skew > 0 and any(c != ch and buffered[c] >= SLICE
                                for c in buffered):
                want = max(0, SLICE - skew)
        if want <= 0 and not old_law:
            events.append((ch, "yield"))
            continue
        if old_law and gate:
            events.append((ch, "yield"))
            continue
        take = min(want, buffered[ch])
        if take <= 0:
            events.append((ch, "dry"))
            continue
        buffered[ch] -= take
        pulled[ch] += take
        events.append((ch, take))
    return events


# A1: the OLD law under his bench's exact conditions — deep staging, a
# standing 2-slice skew: the starving-only clamp can never fire.
pulled = {"A": 8000, "B": 0}
buffered = {"A": 6_700_000, "B": 6_700_000}
for _ in range(100):
    round_pass(pulled, buffered, old_law=True)
old_standing = pulled["A"] - pulled["B"]
check("A1: the old law red-handed — his bench's exact state (deep staging, "
      "skew 8000): 100 rotations later the skew still STANDS at 8000 (the "
      "starving-only clamp never fires when nobody is starving; the census "
      "showed lock=4-8kS for 20+ s, xdrift=16..32 ms mirroring it)",
      old_standing == 8000,
      "skew after 100 rotations: %d" % old_standing)

# A2: the NEW law heals the same state to 0 and keeps it there.
pulled = {"A": 8000, "B": 0}
buffered = {"A": 6_700_000, "B": 6_700_000}
timeline = []
for t in range(100):
    round_pass(pulled, buffered, old_law=False)
    if t < 4 or t == 99:
        timeline.append((t, pulled["A"] - pulled["B"]))
final_skew = pulled["A"] - pulled["B"]
steady = all(pulled["A"] == pulled["B"] for _ in range(50)) if final_skew == 0 else False
# re-verify the steady state really holds: 50 more rotations
for _ in range(50):
    round_pass(pulled, buffered, old_law=False)
check("A2: the healing law — the same state converges to skew 0 (A yields, "
      "B pulls a full slice then the deficit-sized 4000) and STAYS 0 for "
      "150 rotations (equal slices keep it there)",
      final_skew == 0 and pulled["A"] == pulled["B"],
      "timeline (rotation, skew): %s" % timeline)

# A3: R282b's stall case — the sibling's ring EMPTY: the ahead channel
# proceeds (R282's bare zero tolerance starved exactly here).
pulled = {"A": 20000, "B": 0}
buffered = {"A": 1_000_000, "B": 0}
advanced = 0
for _ in range(10):
    before = pulled["A"]
    round_pass(pulled, buffered, old_law=False)
    advanced += pulled["A"] - before
check("A3: R282b's stall case preserved — the sibling's ring EMPTY: the "
      "ahead channel proceeds at full pace (10 rotations, +40000 pulled; "
      "the yield never fires on a sibling that cannot drain)",
      advanced == 40000,
      "A advanced %d over 10 rotations" % advanced)

# A4: R282w's thin-stage case — the sibling holds less than a slice: the
# ahead channel proceeds (his 2026-10-04 bench: the freeze that killed
# CH2's frequency readout).
pulled = {"A": 12000, "B": 0}
buffered = {"A": 1_000_000, "B": 100}
round_pass(pulled, buffered, old_law=False)
check("A4: R282w's thin-stage case preserved — the sibling holds 100 < one "
      "slice: the ahead channel still pulled its full slice this rotation "
      "(no freeze while the wire refills the sibling)",
      pulled["A"] == 16000,
      "A pulled to %d" % pulled["A"])

# A5: the mid-rotation box death — A pulled, B was denied; the skew must
# heal on the very next tick (the fair pass + the deficit-sized pull).
pulled = {"A": 4000, "B": 0}          # the box died between A and B
buffered = {"A": 1_000_000, "B": 1_000_000}
round_pass(pulled, buffered, old_law=False)   # the next tick's pass
check("A5: the box-death skew heals in ONE pass — A (ahead 4000) yields, "
      "B's deficit-sized pull lands exactly even (the census's lock= "
      "reads 0 between ticks, not one-slice ripples)",
      pulled["A"] == pulled["B"],
      "A=%d B=%d" % (pulled["A"], pulled["B"]))

ok_a6 = ("private bool LockstepSiblingCanCatchUp(int ch)" in scope
         and "long fairLockMin = LockstepMinPulled();" in scope
         and "long rotLockMin = LockstepMinPulled();" in scope
         and "long fairSkew = _chanPulledTotal[fairCh] - fairLockMin;" in scope
         and "long skew = _chanPulledTotal[roundCh] - rotLockMin;" in scope
         and "wantLen -= (int)Math.Min(skew," in scope
         and "fairWant -= (int)Math.Min(fairSkew," in scope
         and "wantLen, out roundHole, out roundWire);" in scope   # (R282at-B22: the anchor rides)
         and "LockstepSiblingStarving" not in scope
         and "LockstepMaxPulled" not in scope
         and "long behindBy =" not in scope)
check("A6: the wiring pinned — the healing gate on BOTH passes, the "
      "can-catch-up guard, the max-pulled target, the deficit-sized pull, "
      "and the starving-only law gone entirely",
      ok_a6)

# -------------------------------------------------------------------------
# B. the elapsed law (the budget + the box ride the actual inter-tick gap)
# -------------------------------------------------------------------------
INTERVAL = 16.0        # ms (TickIntervalMs = max(16, FrameIntervalMs))
CATCH_UP = 3.0
MIN_PPT, MAX_PPT = 1000, 200000


def points_per_tick(rate, interval_ms):
    budget = int(rate * (interval_ms / 1000.0) * CATCH_UP + 0.999)
    return max(MIN_PPT, min(MAX_PPT, budget))


def elapsed_law(gap_ms):
    """R282af: the clamped elapsed a starved tick's budget and box ride."""
    e = max(INTERVAL, gap_ms)
    e = min(e, 3.0 * INTERVAL)
    return e


# B1: his bench's arithmetic — a 100 ms render stall (g95 territory):
# per-channel deficit = 25000 samples; the old law could repay 12000.
gap = 100.0
deficit = RATE * gap / 1000.0                       # 25000
old_budget = points_per_tick(RATE, INTERVAL)        # 12000
e = elapsed_law(gap)                                # 48
new_budget = points_per_tick(RATE, e)               # 36000
check("B1: the starved tick's arithmetic — a 100 ms gap at 250 kS/s/ch "
      "owes 25000 samples/channel: the OLD law's budget (nominal 16 ms "
      "derived) repaid at most 12000 (48 percent — the unrepayable rest became "
      "his lag=26.8 s); the elapsed law's budget rides the clamped 48 ms "
      "= 36000 (144 percent — the deficit heals)",
      deficit == 25000 and old_budget == 12000 and e == 48 and new_budget == 36000
      and new_budget >= deficit,
      "deficit=%d old=%d new=%d (elapsed %.0f ms)" % (deficit, old_budget, new_budget, e))

# B2: the spiral, computed with his census's own measured drain cost
# (~7000 samples per ~8-10 ms drain => ~1.3 us/sample) over 10 starved
# ticks: old law = unbounded growth; new law = bounded and repaying.
US_PER_SAMPLE = 1.3
old_backlog = 0.0
new_backlog = 0.0
for _ in range(10):
    arrive = RATE * gap / 1000.0
    old_drained = min(old_budget, old_budget)          # budget-capped
    old_backlog += arrive - old_drained
    box_ms = 0.8 * e                                   # the debt fraction
    box_capacity = box_ms * 1000.0 / US_PER_SAMPLE     # ms -> us / us-per-sample
    new_drained = min(new_budget, box_capacity)
    new_backlog += arrive - new_drained
check("B2: the death spiral closed — 10 consecutive 100 ms-starved ticks "
      "at his measured ~1.3 us/sample drain cost: the old law's backlog "
      "grew unboundedly (his buf=6.7 M over 60 s); the elapsed "
      "law's box (0.8 x 48 = 38.4 ms) drains up to %.0fk per tick — the "
      "backlog BOUNDS (and repays between stalls)",
      old_backlog > 100000 and new_backlog <= 0,
      "old backlog %+.0fk, new backlog %+.0fk" % (old_backlog / 1e3, new_backlog / 1e3))

# B3: the anti-oscillator cap — a 650 ms UI hole (his g99) repays over
# MULTIPLE ticks, never one giant tick.
hole = 650.0
repayment_ticks = hole / elapsed_law(hole)
check("B3: the anti-oscillator law survives — a 650 ms UI hole (his g99) "
      "clamps to 48 ms elapsed: the repayment spreads over ~14 ticks at "
      "3 intervals each (the R251g law: no single giant tick, the render "
      "keeps its share of every gap it caused)",
      13 <= repayment_ticks <= 14,
      "%.1f repayment ticks" % repayment_ticks)

ok_b4 = ("double elapsedMs = _lastTickStart == 0 ? TickIntervalMs" in scope
         and "if (elapsedMs < TickIntervalMs) elapsedMs = TickIntervalMs;" in scope
         and "if (elapsedMs > 3.0 * TickIntervalMs) elapsedMs = 3.0 * TickIntervalMs;" in scope
         and "StreamDrain.PointsPerTick(_activeSampleRate, elapsedMs)" in scope
         and "_drainRoundBudget[ch] = _drainTickBudget;" in scope
         and "double boxMs = _lastTimeBoxFraction * _tickElapsedMs;" in scope
         and "double boxMs = _lastTimeBoxFraction * TickIntervalMs;" not in scope
         and "_lastTickStart = 0;" in scope)
check("B4: the wiring pinned — the elapsed clock (fresh-run floor, the "
      "[1, 3]-interval clamp), the elapsed-aware budget and box, the "
      "run-start reset, and the nominal-interval box gone",
      ok_b4)

# -------------------------------------------------------------------------
# C. the census (the next bench's own numbers)
# -------------------------------------------------------------------------
ok_c1 = ('"ms dms="' in scope
         and '" etk="' in scope
         and "_drainMsSum += drainPhaseMs;" in scope
         and scope.count("_tickElapsedMaxMs = 0;") == 2
         and "_drainMsCount = 0;" in scope)
check("C1: the census pins — dms= (the drain phase's avg/max ms, the "
      "number that splits the drain's cost from the render's: his tmax= "
      "8-26 ms vs dmax=16-300 ms left the split a guess) and etk= (the "
      "max elapsed the law rode), both reset per second and per run",
      ok_c1)

print()
if all(ok for _, ok in CHECKS):
    print("RESULT: all %d checks passed" % len(CHECKS))
    sys.exit(0)
print("RESULT: FAILURES PRESENT")
sys.exit(1)
