# -*- coding: utf-8 -*-
"""
R149 mirror — the duty-precision law (his bench: the PWM measured on
the oscilloscope read duty with poor decimals; the demand: 3-decimal
duty, as accurate as the hardware allows, in GENERATION truths and in
READING alike).

THE AUDIT (what this mirror adjudicates):
  * DeepMeasure's per-cycle duty was an INTEGER ratio (f - r)/count —
    at 50 samples/period that is 2 % steps, and when fs/f is an exact
    integer the same phase repeats forever: a PERSISTENT bias of up
    to one sample per period that no averaging can wash out.
  * LaneMeasurements' duty was mean-high / mean-period over sample-
    grid edges — includes a trailing complete high the rise-to-rise
    span never saw; the honest sample-grid estimator is the SPAN
    RATIO (high samples inside [firstRise, lastRise] / span), whose
    resolution is exactly 1/span — and that resolution is REPORTED.
  * Every display showed F1 percent (one decimal) — invisible truth.

THE NEW LAW:
  * Analog: the cycle STAMPS stay the Schmitt (arm at mid, stamp at
    mid +/- 5% Vpp) integer indices (cycle slicing needs them; all
    existing cards keep their numbers) — but DUTY refines both edges
    to their MID-level crossings by linear interpolation (scanning
    back from the stamp to the mid straddle; a born-high epoch
    anchor sits at stamp - 0.5, the edge-share convention).
  * Digital: duty = high samples inside the first-to-last rising
    span / span samples; resolution = 100/span percent, reported;
    displays F3.
  * Displays: percent with three decimals everywhere duty is read.

This mirror replays the walker + both estimators on the card
fixtures (the exactness cards must survive: triangle 0.5, the
born-high 30 % fixture, the LA square/irregular) and on adversarial
shapes (phase-locked fs/f, finite slew, noise), printing old vs new
errors so the improvement is data, not adjectives.
"""
import sys, math, random

passed = failed = 0
def check(name, ok, info=""):
    global passed, failed
    if ok: passed += 1; print("PASS", name, info)
    else: failed += 1; print("FAIL", name, info)
def section(name, fn):
    print("==", name); fn()

# ---------------- the DeepMeasure walker, faithfully ----------------

def walk(samples, breaks=()):
    """-> (rising, falling, mid, band) — the R37/R58 Schmitt minting,
    with the R65 seam law: at a break the epoch re-arms (a born-high
    epoch marks its own rising anchor; no crossing spans the seam)."""
    vmin, vmax = min(samples), max(samples)
    mid = (vmin + vmax) / 2.0
    band = 0.05 * (vmax - vmin)
    rising, falling = [], []
    if samples[0] >= mid + band:
        rising.append(0); up = False
    else:
        up = True
    down = False
    brk = list(breaks)
    for i in range(1, len(samples)):
        if brk and brk[0] == i:
            brk.pop(0)
            if samples[i] >= mid + band:
                rising.append(i); up = False
            else:
                up = True
            down = False
            continue
        s_ = samples[i]
        if not up:
            if s_ < mid: up = True
        elif s_ >= mid + band:
            rising.append(i); up = False
        if not down:
            if s_ > mid: down = True
        elif s_ <= mid - band:
            falling.append(i); down = False
    return rising, falling, mid, band

def refine_rise(x, stamp, mid, limit):
    """The fractional MID crossing at/before a rising stamp."""
    if stamp == 0 or stamp <= limit:
        return stamp - 0.5          # born-high / epoch anchor
    j = stamp - 1
    while j > limit and j >= 0 and x[j] >= mid:
        j -= 1
    if j < 0 or x[j] >= mid:
        return stamp - 0.5          # no straddle inside the bound (anchor)
    return j + (mid - x[j]) / (x[j + 1] - x[j])

def refine_fall(x, stamp, mid, limit):
    j = stamp - 1
    while j > limit and j >= 0 and x[j] < mid:
        j -= 1
    if j < 0 or x[j] < mid:
        return stamp - 0.5
    return j + (x[j] - mid) / (x[j] - x[j + 1])

def anchor_frac(x, r, mid):
    """The born-high anchor's fractional rise (R150 adjudication —
    his bench selftest's CH2 card caught v1): the pulse started
    BEFORE the block, so the rise was never observed. v1 guessed
    stamp-0.5 flat — exact for a boundary-aligned square, but a
    sine born mid-pulse read 0.477 for a true 0.500 (the guess sat
    half a sample from the real crossing). v2: when the first step
    is still RISING (x[r+1] > x[r] > mid), extrapolate the edge
    back linearly, clamped to one sample; otherwise (flat/falling —
    the crossing is unknowable) keep the -0.5 edge-share."""
    if r + 1 < len(x):
        slope = x[r + 1] - x[r]
        if slope > 0 and x[r] > mid:
            frac = r - (x[r] - mid) / slope
            return max(r - 1.0, min(float(r), frac))
    return r - 0.5

def duties(samples, refined, breaks=(), anchor_v2=True):
    rising, falling, mid, band = walk(samples, breaks)
    out = []
    fc = 0
    prev_falling = 0
    brk = sorted(breaks)
    for k in range(len(rising) - 1):
        r, rn = rising[k], rising[k + 1]
        # a cycle may not span a seam
        if any(r < b <= rn for b in brk):
            continue
        epoch_start = max([b for b in brk if b <= r], default=0)
        while fc < len(falling) and falling[fc] <= r:
            prev_falling = falling[fc]; fc += 1
        f = falling[fc] if fc < len(falling) and falling[fc] < rn else -1
        count = rn - r
        if f < 0:
            out.append(None); continue
        if not refined:
            out.append((f - r) / count)
        else:
            if r == epoch_start:
                fr = anchor_frac(samples, r, mid) if anchor_v2 else r - 0.5
            else:
                fr = refine_rise(samples, r, mid, max(prev_falling, epoch_start - 1))
            ff = refine_fall(samples, f, mid, r)
            out.append(max(0.0, min(1.0, (ff - fr) / count)))
    return out

# ---------------- card fixtures must survive ----------------

def t_cards():
    # the triangle (SelfTestCases: duty exactly 0.50 by the band law)
    tri = []
    for i in range(400):
        m = i % 100
        tri.append(-1.0 + 4.0 * m / 100.0 if m <= 50 else 3.0 - 4.0 * m / 100.0)
    old, new = duties(tri, False), duties(tri, True)
    check("triangle: old law 0.5 exact", abs(old[0] - 0.5) < 1e-12, f"{old[0]!r}")
    check("triangle: refined 0.5 exact", abs(new[0] - 0.5) < 1e-12, f"{new[0]!r}")
    # the born-high 30% fixture (exactly 0.3 on all 9 cycles)
    d3 = [1.0 if (i % 10) < 3 else 0.0 for i in range(100)]
    old, new = duties(d3, False), duties(d3, True)
    check("30%: 9 cycles both laws", len(old) == 9 and len(new) == 9)
    check("30%: old exact", all(abs(v - 0.3) < 1e-12 for v in old))
    check("30%: refined exact (born-high anchor)",
          all(abs(v - 0.3) < 1e-12 for v in new), f"{new[0]!r}")
    # mixed amplitudes: big 0..10 then small 4..6 (cycle 2 = the small)
    mx = [(0.0 if (i % 10) < 5 else 10.0) for i in range(20)] +          [(4.0 if (i % 10) < 5 else 6.0) for i in range(20, 40)]
    new = duties(mx, True)
    check("mx: 3 cycles, cycle2 duty 0.5 exact", len(new) == 3 and abs(new[2] - 0.5) < 1e-12, f"{new}")
    # the R65 seam: 8-sample square, samples 12..15 dropped, seam at 12
    sq65 = [1.0 if (i % 8) < 4 else 0.0 for i in range(32)]
    sewn = sq65[:12] + sq65[16:]
    new = duties(sewn, True, breaks=[12])
    check("seam65: cycle1 duty 0.5 exact (epoch anchor)", len(new) == 2 and abs(new[1] - 0.5) < 1e-12, f"{new}")
    # the rotary fixture: 30 high of every 100, starting at index 1
    rot = [0.0] * 1001
    for c in range(10):
        for i in range(30):
            rot[1 + c * 100 + i] = 1.0
    new = duties(rot, True)
    check("rotary: 9 cycles of exactly 0.3", len(new) == 9 and all(abs(v - 0.3) < 1e-12 for v in new))
    # R150: the CH2-class fixture his selftest runs (5 kHz sine at
    # 100 kS/s = 20 samples/period, +0.3 phase, 20k cycles): EVERY
    # cycle within 0.02 of 0.5 (v1's flat -0.5 anchor failed cycle 0
    # at 0.0227 — the only failure; the extrapolation lands it)
    ch2 = [math.sin(2.0 * math.pi * 5000.0 * i / 100000.0 + 0.3) for i in range(4000)]
    new = duties(ch2, True)
    worst = max(abs(v - 0.5) for v in new)
    check("CH2 sine: every cycle within 0.02 (anchor v2)", worst <= 0.02, f"worst {worst:.4f} first {new[0]:.4f}")
    # born at other phases: the anchor cycle measures the OBSERVED
    # segment (its rise precedes the block — unknowable), so the law
    # pins: every OBSERVED-rise cycle within 0.02, and the anchor
    # extrapolation never worse than the flat -0.5 guess
    for ph in (0.8, 1.2, 2.0):
        xx = [math.sin(2.0 * math.pi * 5000.0 * i / 100000.0 + ph) for i in range(2000)]
        dd = duties(xx, True)
        d1 = duties(xx, True, anchor_v2=False)
        w = max(abs(v - 0.5) for v in dd[1:])
        check(f"sine phase {ph}: observed cycles within 0.02", w <= 0.02, f"worst {w:.4f}")
        check(f"sine phase {ph}: anchor v2 never worse than v1",
              abs(dd[0] - 0.5) <= abs(d1[0] - 0.5) + 1e-12,
              f"v2 {dd[0]:.4f} v1 {d1[0]:.4f}")
    # the plain 50% square
    sq = [1.0 if (i % 20) < 10 else 0.0 for i in range(200)]
    new = duties(sq, True)
    check("square 50%: refined exact", all(abs(v - 0.5) < 1e-12 for v in new))

# ---------------- adversarial: where the integer law lies ----------------

def analog_pwm(n_periods, fs_over_f, duty, slew_samples, noise=0.0, seed=7):
    """A square wave sampled honestly: the continuous signal has its
    MID-level crossings exactly at the period start (rising) and at
    duty*period (falling); around each crossing the level ramps
    LINEARLY over slew_samples, centred on the crossing (what any
    real analog path does to a PWM edge before an ADC sees it).
    slew 0 = a hard step between neighbours (the crossing then sits
    anywhere inside one sample interval — genuinely ambiguous)."""
    rnd = random.Random(seed)
    period = fs_over_f
    total = int(n_periods * period) + 8
    x = []
    for i in range(total):
        t = i % period
        fall_at = duty * period
        if slew_samples <= 0:
            v = 1.0 if t < fall_at else 0.0
        else:
            # signed distance to the falling crossing (periodic-safe:
            # both crossings are > slew apart in every case here)
            def ramp(dist):   # dist>0 before the crossing
                return max(0.0, min(1.0, 0.5 + dist / slew_samples))
            if t < fall_at:
                v = ramp(fall_at - t) if fall_at - t < slew_samples else 1.0
                d_rise = t  # distance after the rising crossing at 0
                if d_rise < slew_samples:
                    v = min(v, ramp(-d_rise) if False else max(0.0, min(1.0, 0.5 + d_rise / slew_samples)))
            else:
                v = ramp(fall_at - t)  # negative distance -> below mid
                d_next = period - t    # distance to the next rising crossing
                if d_next < slew_samples:
                    v = max(v, max(0.0, min(1.0, 0.5 - d_next / slew_samples)))
        x.append(v + (rnd.uniform(-noise, noise) if noise else 0.0))
    return x

def mean_duty(ds):
    vals = [d for d in ds if d is not None]
    return sum(vals) / len(vals) if vals else float('nan')

def t_adversarial():
    cases = [
        ("phase-locked 50 s/p, duty .33333, hard", 60, 50.0, 1/3, 0.0, 0.0, "ambiguous"),
        ("phase-locked 50 s/p, duty .30, slew 3", 60, 50.0, 0.30, 3.0, 0.0, "bounded"),
        ("47.3 s/p, duty .371, slew 2", 80, 47.3, 0.371, 2.0, 0.0, "precise"),
        ("120 s/p, duty .1234, slew 4", 40, 120.0, 0.1234, 4.0, 0.0, "precise"),
        ("50 s/p, duty .30, slew 3, noise 2%", 60, 50.0, 0.30, 3.0, 0.02, "better"),
    ]
    for name, nper, ratio, duty, slew, noise, mode in cases:
        x = analog_pwm(nper, ratio, duty, slew, noise)
        eo = abs(mean_duty(duties(x, False)) - duty)
        en = abs(mean_duty(duties(x, True)) - duty)
        print(f"   {name}: old err {eo*100:.4f}%  new err {en*100:.4f}%")
        if mode == "bounded":
            # the integer law is exact here ONLY because 0.30*50 is
            # representable; the refined law pays the first partial
            # cycle's half-sample anchor convention — assert the bound
            check(name + ": refined within 0.05%", en <= 0.0005, f"{en*100:.4f}%")
        elif mode == "ambiguous":
            # a hard edge at an integer ratio: the crossing hides
            # inside one sample interval; BOTH laws share that bound
            check(name + ": within the 1-sample ambiguity", en <= 1.0 / ratio + 1e-12)
        elif mode == "precise":
            check(name + ": refined beats integer", en < eo, f"{en:.2e} vs {eo:.2e}")
            check(name + ": refined within 0.05%", en <= 0.0005, f"{en*100:.4f}%")
        else:
            check(name + ": refined no worse under noise", en <= eo + 0.0005, f"{en:.2e} vs {eo:.2e}")

# ---------------- the digital (lane) estimator ----------------

def lane_old(words_bits):
    """mean-high / mean-period from sample-grid edges (the old law)."""
    edges = []
    for i in range(1, len(words_bits)):
        if words_bits[i] != words_bits[i-1]:
            edges.append((i, words_bits[i] == 1))
    highs, periods = [], []
    ris = [i for i, r in edges if r]
    for e in range(len(edges) - 1):
        if edges[e][1]:
            highs.append(edges[e+1][0] - edges[e][0])
    for k in range(len(ris) - 1):
        periods.append(ris[k+1] - ris[k])
    if not highs or not periods: return float('nan')
    return (sum(highs)/len(highs)) / (sum(periods)/len(periods))

def lane_new(words_bits):
    """The span ratio: high samples inside [firstRise, lastRise] / span."""
    ris = [i for i in range(1, len(words_bits))
           if words_bits[i] == 1 and words_bits[i-1] == 0]
    if len(ris) < 2: return float('nan'), 0
    a, b = ris[0], ris[-1]
    high = sum(words_bits[a:b])
    return high / (b - a), (b - a)

def t_lane():
    # cards: the LA square (10 samples high/low at fs=100k, 9R/10F shape
    # approximated by starting high) and the irregular (30/40, 40/50, 50/50)
    sq = []
    sq += [1]*5
    for _ in range(9):
        sq += [0]*5 + [1]*5
    sq += [0]*5
    o, (n, span) = lane_old(sq), lane_new(sq)
    check("LA square: both 50%", abs(o-0.5) < 1e-12 and abs(n-0.5) < 1e-12, f"{o} {n}")
    irr = [0]*10
    for hi, lo in ((30,40),(40,50),(50,50)):
        irr += [1]*hi + [0]*lo
    irr += [1]*7  # the trailing incomplete high (a complete fall exists? no)
    o, (n, span) = lane_old(irr), lane_new(irr)
    expect = (30+40+50) / (70+90+100)
    check("LA irregular: span ratio == the card's 46.15%", abs(n-expect) < 1e-12, f"{n}")
    check("LA irregular: old == new here", abs(o-n) < 1e-9, f"{o} vs {n}")
    # a long odd-ratio capture: the sampled image of a true 1/3-duty
    # signal with a NON-integer period (49.3 samples), so the edges
    # WALK through the grid like a real LA capture. The sampled bits'
    # OWN duty is not exactly 1/3 (each edge's sample assignment is a
    # quantization; with a rational ratio the per-edge biases repeat
    # instead of averaging out) — the estimator's duty is to read the
    # BITS exactly and report its resolution, not to hallucinate the
    # pre-sampling truth.
    bits = []
    for i in range(200000):
        cyc = (i / 49.3) % 1.0
        bits.append(1 if cyc < 1.0 / 3.0 else 0)
    o, (n, span) = lane_old(bits), lane_new(bits)
    a = next(i for i in range(1, len(bits)) if bits[i] == 1 and bits[i-1] == 0)
    b = max(i for i in range(1, len(bits)) if bits[i] == 1 and bits[i-1] == 0)
    bit_duty = sum(bits[a:b]) / (b - a)
    print(f"   lane 200k odd-ratio: bits' own duty {bit_duty:.6f}, span-ratio {n:.6f}, pre-sampling 0.333333 (span {span}, 1-sample res {100/span:.5f}%)")
    check("lane: span ratio == the bits' own duty exactly", abs(n - bit_duty) < 1e-15)
    check("lane: resolution reaches 3 decimals at 100k span", 100.0 / span <= 0.001)
    # the trailing-high flaw the span ratio fixes: a complete high
    # AFTER the last rising edge must not enter the duty (the old
    # mean-ratio counts it — duty of a span it never measured)
    tb = [0]*10 + [1]*10 + [0]*10 + [1]*10 + [0]*10 + [1]*40 + [0]*10
    o2, (n2, _) = lane_old(tb), lane_new(tb)
    print(f"   trailing-high: old {o2:.4f} new {n2:.4f} (rise-span duty = 0.5000)")
    check("lane: trailing complete high excluded by the span", abs(n2 - 0.5) < 1e-12)
    check("lane: the old law indeed counted it (the flaw)", abs(o2 - 0.5) > 0.05)

# ---------------- the shipped source shape ----------------
import os
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

def _read(rel):
    with open(os.path.join(ROOT, rel), encoding="utf-8-sig") as f:
        return f.read()

def t_source():
    deep = _read("OcsFFT_Solution/src/OcsFFT.Core/Signals/DeepMeasure.cs")
    check("src: the refinement shipped", "RefineRiseAtMid" in deep and "DutyRefined" in deep)
    check("src: the integer duty law retired", "Duty = f >= 0 ? (double)(f - r) / count" not in deep)
    lane = _read("OcsFFT_Solution/src/OcsFFT.Core/Signals/LaneMeasurements.cs")
    check("src: span-ratio + resolution shipped",
          "DutyResolutionPercent" in lane and "100.0 * highSamples / spanSamples" in lane)
    check("src: lane summary F3", 'Format(DutyCyclePercent, "F3")' in lane)
    win = _read("OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.xaml.cs")
    check("src: rack duty shows 3 decimals", '(duty * 100.0).ToString("0.000"' in win)
    chart = _read("OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs")
    check("src: markers clamp to the view", "ClampTimeMarkersToView" in chart)
    check("src: X axis limited to the data", "axis.VisibleRangeLimit = _navX.Span > 0" in chart)
    wire = _read("OcsFFT_Solution/src/OcsFFT.Transport/WireSelfTest.cs")
    check("src: the v2 wire golden in the card", "F03FD89F" in wire
          and "the literal v1 frame (CRC-8) is rejected" in wire)

section("card fixtures survive", t_cards)
section("adversarial analog", t_adversarial)
section("digital lane estimator", t_lane)
section("source shape", t_source)

print(f"{passed} passed, {failed} failed")
sys.exit(1 if failed else 0)
