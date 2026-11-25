# R126 mirror -- the rate-truth round (AUDIT V3: A-03, A-06, AS-01)
# A-03: the triggered path never called SetSampleRate -- the channel kept
# its field-initialized coefficients (_hpfA=1 -> AC passes DC unchanged;
# _lpfA=0 -> BW limit pins the output to 0). Model the exact recursions.
# A-06: the "BW 20 MHz" label must not claim action below Nyquist.
# AS-01: Autoset's raw min/max lets one spike own the scale; the robust
# levels (TopBase) don't -- and a true DC keeps span 0 (his R282y law).
import math

fails = []


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


FS = 48000.0
AC_HZ = 10.0
BW_HZ = 20e6


def coeffs(fs):
    dt = 1.0 / fs
    return (math.exp(-2 * math.pi * AC_HZ * dt),
            1.0 - math.exp(-2 * math.pi * BW_HZ * dt))


def run(xs, hpf_a, lpf_a, bw_on):
    y, px, lp, out = 0.0, 0.0, 0.0, []
    for v in xs:
        y = hpf_a * (y + v - px); px = v       # AC branch
        c = y
        if bw_on:
            lp += lpf_a * (c - lp); c = lp
        out.append(c)
    return out


sig = [1.5 + 0.5 * math.sin(2 * math.pi * 1000 * i / FS) for i in range(48000)]

# A-03 old: coefficients never set (hpfA=1.0 field init, lpfA=0.0)
old_ac = run(sig, 1.0, 0.0, bw_on=False)
old_bw = run(sig, 1.0, 0.0, bw_on=True)
check("A-03 old (rate never set): AC passes the 1.5 V DC untouched",
      abs(old_ac[-1] - sig[-1]) < 1e-12, "last=%.4f" % old_ac[-1])
check("A-03 old: BW limit pins the channel to a flat 0",
      all(v == 0.0 for v in old_bw))

# A-03 new: SetSampleRate(fs) before Process (the capturing source's clock)
ha, la = coeffs(FS)
new_ac = run(sig, ha, la, bw_on=False)
mean_tail = sum(new_ac[-4800:]) / 4800.0
check("A-03 new: the DC is drained (tail mean ~0), the tone survives",
      abs(mean_tail) < 1e-3 and max(abs(v) for v in new_ac[-4800:]) > 0.49,
      "mean=%.2e" % mean_tail)

# A-06: alpha(fs): at 1 MSa/s the one-pole is a passthrough -> no claim
def alpha(fs):
    return 1.0 - math.exp(-2 * math.pi * BW_HZ / fs)


check("A-06: at fs=1 MHz the BW one-pole is a numeric passthrough (alpha~1)",
      alpha(1e6) > 0.999999)
check("A-06: at fs=200 MHz the corner is real (20 MHz tone -> ~0.72 steady gain)",
      0.4 < alpha(200e6) < 0.5)
# label rule: inactive iff fs < 2*BW (Nyquist below the corner)
for fs, expect_active in ((1e6, False), (39.9e6, False), (40e6, True), (200e6, True)):
    check("A-06 label at fs=%.1f MHz -> %s" % (fs / 1e6, "BW 20 MHz" if expect_active else "inactive"),
          (fs >= 2 * BW_HZ) == expect_active)

# AS-01: raw min/max vs robust levels on sine + one 10 V spike
data = [math.sin(2 * math.pi * i / 200.0) for i in range(4096)]
data[1234] = 10.0
raw_span = max(data) - min(data)
srt = sorted(data)
def pct(p):
    return srt[max(0, min(len(srt) - 1, math.ceil(p * len(srt)) - 1))]
robust_span = pct(0.995) - pct(0.005)
check("AS-01: one spike inflates the raw span 5x; robust levels stay at the signal",
      raw_span > 10.9 and robust_span < 2.01,
      "raw=%.2f robust=%.2f" % (raw_span, robust_span))

# the DC law (R282y): a constant trace has top==base -> span 0 -> untouched
dc = [0.8] * 4096
srt = sorted(dc)
check("AS-01: a true DC keeps span exactly 0 (the never-touch branch survives)",
      pct(0.995) - pct(0.005) == 0.0)

print()
print("R126 MIRROR:", "ALL PASS" if not fails else "FAILURES: %s" % fails)
raise SystemExit(1 if fails else 0)
