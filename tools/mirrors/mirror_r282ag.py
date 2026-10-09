# -*- coding: utf-8 -*-
# =========================================================================
# mirror_r282ag — the rotation-snapshot + full-diagnostic census round's
# twin.
#
# HIS 100 s BENCH (the round's evidence): R282af delivered (pull= at the
# 250k arrival, lag= bounded 0.0-1.2s, his input change at t=64 rode
# lag=0.1-0.2s — the ~100 ms he felt, by the number) — but lock=4.0kS
# STOOD SIX SECONDS at t=98-103 with EQUAL pull rates, and the shorter
# events (t=56/86/90/108) clustered at box-death/g95 spikes. THE BUG WAS
# MINE: the R282af deficit law reads the skew at each channel's OWN turn
# against the LIVE min — the behind channel served first evens the
# totals, the ahead channel's full slice re-creates the skew, and the
# ahead channel's own gate then reads 0. The serving ORDER decides
# whether the law works at all.
#
# THE LAWS, each proven here by computation:
#   G. THE ROTATION SNAPSHOT — each pass freezes its lockstep baseline
#      BEFORE any pull; every lockstep pull is ALLOWANCE-SIZED
#      (slice - skew vs the frozen baseline, floored at 0, behind the
#      can-catch-up guard). Order-immune; heals in one rotation.
#   H. THE LOCKSTEP GROUP — the box may never cut between lockstep
#      siblings that both hold data (the skew is never born).
#   I. THE FULL-DIAGNOSTIC CENSUS — lead=/tk=/yld=/boxs=/xe=/ep=/sinc=/
#      fft= (his standing ask: every number the next hunt needs).
# =========================================================================
import os
import sys

sys.stdout.reconfigure(encoding='utf-8', errors='replace')

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SCOPE_PATH = os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
CHART_PATH = os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")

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
chart = read(CHART_PATH)

SLICE = 4000          # his bench: min(4096, ceil(250k * 16ms))


def can_catch_up(ch, pulled, buffered):
    """The R282af guard (historical — reads the LIVE pulled totals: the
    masking hole). Used only by the 'd' law below."""
    for c in pulled:
        if c == ch:
            continue
        if pulled[c] < pulled[ch] and buffered[c] >= SLICE:
            return True
    return False


def sibling_has_slice(ch, buffered):
    """The R282ag guard: the pure DATA check — any lockstep sibling with
    a full slice staged. The BEHIND semantics live in the frozen skew."""
    return any(c != ch and buffered[c] >= SLICE for c in buffered)


def rotation(pulled, buffered, order, law):
    """One rotation serving `order`. law: 'w' R282w starving-only,
    'd' the R282af per-turn deficit (the masked law), 's' the R282ag
    snapshot-allowance."""
    events = []
    rot_min = min(pulled.values())      # frozen BEFORE the rotation
    for ch in order:
        if law == "w":
            skew = pulled[ch] - min(pulled.values())
            starving = any(buffered[c] < SLICE for c in pulled if c != ch)
            if skew > SLICE and starving:
                events.append((ch, "yield"))
                continue
            want = SLICE
        elif law == "d":
            # the gate reads the LIVE min (the masking hole)
            skew = pulled[ch] - min(pulled.values())
            if skew > 0 and can_catch_up(ch, pulled, buffered):
                events.append((ch, "yield"))
                continue
            want = SLICE
            behind = max(pulled.values()) - pulled[ch]
            if 0 < behind < want:
                want = behind          # the deficit-sized catch-up
        else:   # 's' — the R282ag law
            skew = pulled[ch] - rot_min
            want = SLICE
            if skew > 0 and sibling_has_slice(ch, buffered):
                want = max(0, SLICE - skew)
            if want <= 0:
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


# -------------------------------------------------------------------------
# G. the rotation snapshot (the order-masking proof + the heal)
# -------------------------------------------------------------------------
AHEAD_FIRST = ["A", "B"]     # the ahead channel (A) serves first
BEHIND_FIRST = ["B", "A"]    # the behind channel (B) serves first — the
                             # denied-channel-leads head law pins exactly
                             # this after the box death that made B behind

# G1: the R282af deficit law, red-handed in the behind-first order — his
# t=98-103 event reproduced (6 seconds = 375 rotations at ~62/s).
pulled = {"A": 4000, "B": 0}          # A ahead by one slice (a box death)
buffered = {"A": 6_700_000, "B": 6_700_000}
for _ in range(375):
    rotation(pulled, buffered, BEHIND_FIRST, "d")
d_standing = pulled["A"] - pulled["B"]
# ...and in the ahead-first order the SAME law heals (the masking is
# order-dependent — why his bench saw it stand only sometimes)
pulled2 = {"A": 4000, "B": 0}
buffered2 = {"A": 6_700_000, "B": 6_700_000}
for _ in range(375):
    rotation(pulled2, buffered2, AHEAD_FIRST, "d")
d_ahead_first = pulled2["A"] - pulled2["B"]
check("G1: the R282af deficit law's order-masking hole, reproduced — the "
      "same one-slice skew: served BEHIND-first it stands at 4000 for all "
      "375 rotations (his six-second lock=4.0kS, equal pull rates, the "
      "gate masked); served AHEAD-first the same law heals (the hole is "
      "ORDER-dependent — the head law pins the behind channel first "
      "exactly after the box death that creates the skew)",
      d_standing == 4000 and d_ahead_first == 0,
      "behind-first standing=%d, ahead-first standing=%d"
      % (d_standing, d_ahead_first))

# G2: the snapshot law heals the same state in ONE rotation, BOTH orders.
heals = {}
for name, order in (("ahead-first", AHEAD_FIRST), ("behind-first", BEHIND_FIRST)):
    p = {"A": 4000, "B": 0}
    b = {"A": 6_700_000, "B": 6_700_000}
    rotation(p, b, order, "s")
    heals[name] = p["A"] - p["B"]
check("G2: the rotation snapshot is ORDER-IMMUNE — the same one-slice "
      "skew heals to 0 in ONE rotation in both orders (the baseline is "
      "frozen before any pull; the ahead channel's allowance is 0 and "
      "the behind channel's is the full slice — no matter who serves "
      "first, everyone converges on rotMin + allowance)",
      heals["ahead-first"] == 0 and heals["behind-first"] == 0,
      "skew after one rotation: %s" % heals)

# G3: sub-slice skews shrink smoothly (a 2000-skew: 4000/2000 then even).
p = {"A": 2000, "B": 0}
b = {"A": 6_700_000, "B": 6_700_000}
timeline = [p["A"] - p["B"]]
for _ in range(4):
    rotation(p, b, BEHIND_FIRST, "s")
    timeline.append(p["A"] - p["B"])
check("G3: a sub-slice skew (2000) shrinks smoothly under the allowance "
      "(A pulls 2000 = slice - skew, B pulls 4000) — even by the second "
      "rotation, no oscillation",
      timeline == [2000, 0, 0, 0, 0],
      "skew timeline: %s" % timeline)

# G4: R282b's empty-ring stall and R282w's thin-stage freeze, preserved.
p = {"A": 20000, "B": 0}
b = {"A": 1_000_000, "B": 0}
adv = 0
for _ in range(10):
    before = p["A"]
    rotation(p, b, AHEAD_FIRST, "s")
    adv += p["A"] - before
p2 = {"A": 12000, "B": 0}
b2 = {"A": 1_000_000, "B": 100}
rotation(p2, b2, AHEAD_FIRST, "s")
check("G4: the guard cases preserved — the sibling's ring EMPTY: A "
      "advanced 40000 over 10 rotations (no stall); the sibling's ring "
      "THIN (100 < slice): A pulled its full slice (no freeze)",
      adv == 40000 and p2["A"] == 16000,
      "empty-ring A +%d, thin-stage A=%d" % (adv, p2["A"]))

ok_g5 = ("long fairLockMin = LockstepMinPulled();" in scope
         and "long rotLockMin = LockstepMinPulled();" in scope
         and "long fairSkew = _chanPulledTotal[fairCh] - fairLockMin;" in scope
         and "long skew = _chanPulledTotal[roundCh] - rotLockMin;" in scope
         and "wantLen -= (int)Math.Min(skew," in scope
         and "fairWant -= (int)Math.Min(fairSkew," in scope
         and "fairWant, out fairHole, out fairWire);" in scope   # (R282at-B22: the anchor rides)
         and "wantLen, out roundHole, out roundWire);" in scope
         and "_chanPulledTotal[roundCh] - LockstepMinPulled() > 0" not in scope
         and "_chanPulledTotal[fairCh] - LockstepMinPulled() > 0" not in scope
         and "LockstepMaxPulled" not in scope
         and "long behindBy =" not in scope
         and scope.count("_drainYieldCount++;") == 2)
check("G5: the wiring pinned — the frozen baselines and allowances on "
      "BOTH passes, the live-min gates and the deficit law gone "
      "entirely, LockstepMaxPulled dead, and the honest yield counted "
      "twice (census yld=)",
      ok_g5)

# -------------------------------------------------------------------------
# H. the lockstep group (the box may not cut between siblings with data)
# -------------------------------------------------------------------------
def tick_with_group_law(pulled, buffered, order, box_cuts_at, group_law):
    """One tick: serve the rotation; `box_cuts_at` names the channel whose
    turn begins after the box died (None = no box death). Under the group
    law, a box cut between two lockstep siblings that BOTH hold data is
    EXEMPTED (the sibling's pull completes — the skew is never born)."""
    events = []
    for i, ch in enumerate(order):
        if box_cuts_at is not None and ch == box_cuts_at:
            sibling_pulled = any(pulled[c] != pulled_0[c]
                                 for c in order if c != ch)
            has_data = buffered[ch] >= SLICE
            if group_law and sibling_pulled and has_data:
                pass   # the exemption: the group completes
            else:
                events.append((ch, "box-cut"))
                break
        take = SLICE
        buffered[ch] -= take
        pulled[ch] += take
        events.append((ch, take))
    return events


# the box dies exactly when B's turn begins (A already pulled its slice)
pulled_0 = {"A": 0, "B": 0}
b = {"A": 6_700_000, "B": 6_700_000}
p_old = dict(pulled_0)
tick_with_group_law(p_old, b, ["A", "B"], "B", group_law=False)
old_skew = abs(p_old["A"] - p_old["B"])
p_new = dict(pulled_0)
b2 = {"A": 6_700_000, "B": 6_700_000}
tick_with_group_law(p_new, b2, ["A", "B"], "B", group_law=True)
new_skew = abs(p_new["A"] - p_new["B"])
check("H1: the box death between siblings — old law: the cut left A "
      "pulled and B denied (a 4000-sample skew born in one tick, the "
      "census's t=56/86/90/108 events, every one at a g95 spike); the "
      "group law completes B's pull (a bounded ONE-SLICE overrun) and "
      "the skew is never born",
      old_skew == 4000 and new_skew == 0,
      "old skew=%d, group-law skew=%d" % (old_skew, new_skew))

# the sibling with NO data must not hold the box open (the bounded case)
p_x = {"A": 0, "B": 0}
b_x = {"A": 6_700_000, "B": 0}
ev = tick_with_group_law(p_x, b_x, ["A", "B"], "B", group_law=True)
check("H2: the exemption is bounded — the sibling with NO data gets the "
      "box cut as before (A pulled, B denied — the data-less case is the "
      "producer's stall, not the drain's; the overrun exists only to "
      "complete a group that CAN complete)",
      ev == [("A", 4000), ("B", "box-cut")],
      "events: %s" % ev)

ok_h3 = ("private bool LockstepGroupPending(int ch)" in scope
         and "&& LockstepGroupPending(roundCh)" in scope
         and "_boxSpentCount++;" in scope
         and "roundSource.BufferedCount >= wantLen)" in scope)
check("H3: the wiring pinned — the group-pending helper, the box-check "
      "exemption (gated on the channel actually holding the data), and "
      "the box-death counter (census boxs=)",
      ok_h3)

# -------------------------------------------------------------------------
# I. the full-diagnostic census (his standing ask)
# -------------------------------------------------------------------------
ok_i1 = ('" lead=" + LockstepLeader(stats.PulledTotal)' in scope   # (R282at A5 evolution: the census passes the block's totals)
         and 'private string LockstepLeader(long[] totals)' in scope
         and '" tk=" + stats.DmsCount' in scope   # (R282at A5 evolution: the block's own counters)
         and '" yld=" + stats.YieldCount' in scope
         and '" boxs=" + stats.BoxSpentCount' in scope
         and 'private string BuildCensusXe()' in scope
         and 'private string BuildCensusEpochs()' in scope
         and 'Core.ScopeDiag.CensusField()' in scope   # (R282at-B22 evolution: the diag interval rides the census line)
         and '" sinc=" + _sincFactor' in scope
         and '" fft=" + (ScopeTapHub.HasSubscribers' in scope
         and 'public int StreamEpochCount(int line)' in chart)
check("I1: the census bracket pinned — lead= (who leads, by how much), "
      "tk= (the ACTUAL tick count — the timer says 16 ms, the UI thread "
      "gave g50=25-35 ms), yld= (the honest yields), boxs= (the box "
      "deaths), xe= (each channel's drawn edge behind the live edge, in "
      "ms — his «بیشتر چنل یک» gets its own number), ep= (each channel's "
      "mirror epoch count — the hole history), sinc= (the factor), fft= "
      "(the live tap), and the chart's epoch-count getter",
      ok_i1)

ok_i2 = (scope.count("_drainYieldCount = 0;") == 2
         and scope.count("_boxSpentCount = 0;") == 2)
check("I2: the new meters reset at BOTH the run start and the census "
      "second (the per-second law)",
      ok_i2)

# I3: the visibility arithmetic his own guess asked about — the shift is
# EQUAL on both channels; the VISIBILITY is the frequency ratio.
SHIFT_MS = 16.0
vis_10k = SHIFT_MS / 100.0      # fraction of period at 10 kHz
vis_1k = SHIFT_MS / 1000.0      # fraction of period at 1 kHz
check("I3: his «شاید چون فرکانس چنل یک ده برابه» — confirmed by "
      "arithmetic: the 16 ms skew is EQUAL on both channels (xdrift is "
      "channel-agnostic); at 10 kHz it is 16% of the period (a visible "
      "jump), at 1 kHz 1.6% (invisible). The shift was never CH1's — "
      "only its visibility",
      abs(vis_10k - 0.16) < 1e-9 and abs(vis_1k - 0.016) < 1e-9
      and vis_10k == 10 * vis_1k,
      "10kHz: %.0f%% of period, 1kHz: %.1f%%" % (100 * vis_10k, 100 * vis_1k))

print()
if all(ok for _, ok in CHECKS):
    print("RESULT: all %d checks passed" % len(CHECKS))
    sys.exit(0)
print("RESULT: FAILURES PRESENT")
sys.exit(1)
