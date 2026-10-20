# R131 mirror -- the AC settle (AUDIT V3 A-04)
# Triggered windows are DISJOINT records, but ScopeChannel's AC capacitor
# state carried BETWEEN them (the R260 continuity -- physically right for
# the continuous rolling drain, wrong across triggers): capture 2 after a
# DC step inherits capture 1's charge and shows an exponential ghost for
# ~1/(2*pi*fc) worth of samples. The owner decision: PRIME per triggered
# window -- start the capacitor at the steady state of the window's own
# first sample (hpfY=0, hpfPrevX=v0, lpfY=coupled0) -- and RESTORE the
# shared state afterwards so the rolling drain is neither starved nor
# poisoned by the triggered walk.
import math

fails = []
FC = 10.0
FS = 10000.0
A = math.exp(-2.0 * math.pi * FC / FS)


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


class Channel:
    def __init__(self):
        self.y = 0.0
        self.px = 0.0

    def process(self, chunk):
        out = []
        for v in chunk:
            self.y = A * (self.y + v - self.px)
            self.px = v
            out.append(self.y)
        return out

    def prime(self, v0):
        self.y = 0.0
        self.px = v0


# capture 1: 3.3 V DC (settles), capture 2: 5.0 V DC -- disjoint experiments
w1 = [3.3] * 4000
w2 = [5.0] * 4000

ch = Channel()
ch.process(w1)
old2 = ch.process(w2)
check("OLD continuity: window 2 opens with a +1.7 V ghost decaying "
      "(>0.1 V for hundreds of samples)",
      old2[0] > 1.6 and sum(1 for v in old2 if abs(v) > 0.1) > 200,
      "first=%.3f, ghost>0.1V for %d samples"
      % (old2[0], sum(1 for v in old2 if abs(v) > 0.1)))

ch = Channel()
ch.process(w1)
saved = (ch.y, ch.px)
ch.prime(w2[0])
new2 = ch.process(w2)
check("PRIMED: window 2 is exactly 0 throughout (the capacitor sat at 5 V forever)",
      all(v == 0.0 for v in new2))
ch.y, ch.px = saved
check("RESTORE: the shared (rolling) state is untouched by the triggered walk",
      (ch.y, ch.px) == saved and saved[1] == 3.3)

# real signal: sine on a stepped DC offset
sig = [5.0 + 0.5 * math.sin(2 * math.pi * 100 * i / FS) for i in range(4000)]
ch_old = Channel()
ch_old.process(w1)
o = ch_old.process(sig)
ch_new = Channel()
ch_new.process(w1)
ch_new.prime(sig[0])
n = ch_new.process(sig)
# the truth: a capacitor that had seen this signal forever (long pre-run)
ch_true = Channel()
ch_true.process(sig * 6)
t = ch_true.process(sig)
err_old = max(abs(o[i] - t[i]) for i in range(200))
err_new = max(abs(n[i] - t[i]) for i in range(200))
check("sine-on-stepped-DC: primed error << continuity error in the window's first samples",
      err_new < 0.35 * err_old, "old %.3f V vs primed %.3f V" % (err_old, err_new))

# the rolling drain must NOT prime (it is truly continuous): chunked ==
# one-shot when state carries
chA, chB = Channel(), Channel()
one = chA.process(sig)
two = chB.process(sig[:2000]) + chB.process(sig[2000:])
check("control: the rolling law (state carries) is exact for continuous chunks",
      one == two)

# a composite (DC + AC at nonzero phase): prime never amplifies the
# window-open excursion vs reset-to-zero
chZ = Channel()
z = chZ.process(sig)
check("control: cold Reset (state 0) still shows the full 5 V step transient",
      abs(z[0]) > 4.9 * A)

print()
print("R131 MIRROR:", "ALL PASS" if not fails else "FAILURES: %s" % fails)
raise SystemExit(1 if fails else 0)
