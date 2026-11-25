#!/usr/bin/env python3
# R249 scratch: decode ENF's Vpp panel. Hypothesis: the panel is the ENF
# board channel with AC COUPLING on. The app's ScopeChannel.Process runs
# a 10 Hz one-pole DC remover (y[n] = a*(y[n-1] + x[n] - x[n-1]),
# a = exp(-2*pi*10/fs)) with ZERO initial state at run start — the board
# tone (0.237..3.069 V, mid 1.653, amp 1.416 — the bench capture) then
# shows a startup transient while the capacitor charges, and the
# since-run min/max remember it forever.

import math

FS = 200000.0
A = math.exp(-2.0 * math.pi * 10.0 / FS)   # the app's exact HPF coefficient
MID = (0.237 + 3.069) / 2.0                # 1.653
AMP = (3.069 - 0.237) / 2.0                # 1.416


def run(phase_deg, noise_rms=0.010, seed=1, seconds=2.0, estimator="median"):
    import random
    rng = random.Random(seed)
    n = int(FS * seconds)
    y = 0.0
    prev_x = 0.0
    mn = mx = None
    s = 0.0
    ss = 0.0
    above = 0
    # the Schmitt/median frequency law (round 6)
    smin = smax = None
    srev = 0.0
    sp = 0.0
    sp2 = 0.0
    has1 = has2 = False
    above_band = False
    ring = [0] * 64
    ncross = 0
    head = 0
    ph = math.radians(phase_deg)
    for i in range(n):
        x = MID + AMP * math.sin(2 * math.pi * 50.0 * i / FS + ph)
        x += rng.gauss(0.0, noise_rms)
        # the AC coupling
        y = A * (y + x - prev_x)
        prev_x = x
        v = y
        # stats (the running measurements)
        mn = v if mn is None or v < mn else mn
        mx = v if mx is None or v > mx else mx
        s += v
        ss += v * v
        # schmitt state on the AC-coupled stream
        if smin is None:
            smin = smax = v
        else:
            if v < smin:
                smin = v
            if v > smax:
                smax = v
        mid = 0.5 * (smin + smax)
        if v >= mid:
            above += 1
        if has1:
            if has2:
                r = min(abs(v - sp), abs(sp - sp2))
                if r > srev:
                    srev = r
            sp2 = sp
            has2 = True
        sp = v
        has1 = True
        if smax > smin:
            band = max(0.05 * (smax - smin), 2.0 * srev)
            if (not above_band) and v >= mid + band:
                above_band = True
                ring[head] = i
                head = (head + 1) % 64
                if ncross < 64:
                    ncross += 1
            elif above_band and v < mid - band:
                above_band = False
    if ncross < 2:
        freq = 0.0
    else:
        xs = [ring[(head - ncross + k) % 64] for k in range(ncross)]
        per = sorted(xs[i + 1] - xs[i] for i in range(len(xs) - 1))
        m = len(per)
        med = per[m // 2] if m % 2 else 0.5 * (per[m // 2 - 1] + per[m // 2])
        freq = FS / med
    return dict(mn=mn, mx=mx, vpp=mx - mn, mean=s / n, rms=math.sqrt(ss / n),
                duty=above / n, freq=freq)


print("the app's AC coupling (10 Hz) on the board tone 0.237..3.069 V, 200 kS/s")
print("target (ENF's panel): Vpp 4.2788  Vmin -1.3919  Vmax 2.8869  Mean 0.0002  RMS 0.9768  Freq 50.0  Duty 31.9%")
print()
print(f"{'phase':>6} {'Vpp':>8} {'Vmin':>8} {'Vmax':>8} {'Mean':>8} {'RMS':>7} {'Freq':>7} {'Duty':>6}")
for phase in (0, 30, 60, 90, 120, 150, 180, 270):
    r = run(phase)
    print(f"{phase:>5}° {r['vpp']:8.4f} {r['mn']:8.4f} {r['mx']:8.4f} {r['mean']:8.4f} "
          f"{r['rms']:7.4f} {r['freq']:7.2f} {r['duty']*100:5.1f}%")

print()
print("DC coupling (the same tone, coupling off) — what the panel reads on DC:")
r = run(0)
dc = dict(mn=0.237 - 0.01, mx=3.069 + 0.01)
print("  Vpp ~2.83  Vmin ~0.24  Vmax ~3.07  Duty ~50%  Freq 50.0")
