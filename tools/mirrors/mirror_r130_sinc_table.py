# R130 mirror -- the sinc polyphase table (AUDIT V3 A-15)
# ResampleKernel evaluated 3 trig calls per tap per dense output. s = t-k
# with t = i/factor takes only factor x 2*Taps distinct values, so the
# (sinc, win) PAIRS table per (phase, tap) -- stored un-merged so the
# kernel's src*sinc*win association is preserved bitwise. For power-of-two
# factors (production: 2/4/8) the decomposition t = k0 + phase/factor is
# EXACT in IEEE doubles, so the tabled loop is bit-identical; other
# factors keep the direct loop (bit-identical by construction).
import math
import random
import struct

fails = []
TAPS = 12
trig_calls = [0]


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


def bits(x):
    return struct.pack("<d", x)


def kernel(src, factor, table=None):
    count = len(src)
    dense_n = (count - 1) * factor + 1
    out = [0.0] * dense_n
    for i in range(dense_n):
        t = i / factor
        k0 = math.floor(t)
        acc = 0.0
        for k in range(k0 - TAPS + 1, k0 + TAPS + 1):
            kk = min(max(k, 0), count - 1)
            s = t - k
            if s == 0.0:
                acc += src[kk]
                continue
            if table is not None:
                sinc, win = table[i % factor][k - (k0 - TAPS + 1)]
            else:
                trig_calls[0] += 3
                sinc = math.sin(math.pi * s) / (math.pi * s)
                win = 0.42 + 0.5 * math.cos(math.pi * s / TAPS) \
                    + 0.08 * math.cos(2.0 * math.pi * s / TAPS)
            acc += src[kk] * sinc * win
        out[i] = acc
    return out


def build_table(factor):
    table = []
    for p in range(factor):
        row = []
        for n in range(2 * TAPS):
            s = (p / factor) - (n - TAPS + 1)
            if s == 0.0:
                row.append((1.0, 1.0))
            else:
                row.append((math.sin(math.pi * s) / (math.pi * s),
                            0.42 + 0.5 * math.cos(math.pi * s / TAPS)
                            + 0.08 * math.cos(2.0 * math.pi * s / TAPS)))
        table.append(row)
    return table


random.seed(130)
src = [random.uniform(-5.0, 5.0) for _ in range(211)]

for factor in (2, 4, 8, 16):
    direct = kernel(src, factor)
    tabled = kernel(src, factor, build_table(factor))
    same = all(bits(a) == bits(b) for a, b in zip(direct, tabled))
    check("factor %d: tabled output BIT-IDENTICAL to the direct kernel (%d nodes)"
          % (factor, len(direct)), same)

# honest control: on-grid nodes are NOT bit-copies of src even directly
# (sin(pi*k) in doubles leaves ~1e-16 residuals) -- parity, not identity,
# is the law; the table matches the direct kernel there too (above).
d2 = kernel(src, 4)
check("control: the direct kernel's on-grid nodes already differ from src in the last ULPs (identity was never the law)",
      any(bits(d2[4 * i]) != bits(src[i]) for i in range(5, len(src) - 5)))

# cost census at a realistic render size: 10k samples x8 = 80k outputs
trig_calls[0] = 0
big = [random.uniform(-1.0, 1.0) for _ in range(2001)]
kernel(big, 8)
direct_trig = trig_calls[0]
check("cost: direct pays ~%dk trig calls per 2k-sample frame; the table pays %d ONCE per factor"
      % (direct_trig // 1000, 8 * 2 * TAPS * 3),
      direct_trig > 8 * 2 * TAPS * 3 * 100)

# why non-power-of-two cannot be tabled bit-exactly: the decomposition
# (i/3) - k vs (i%3)/3 - (k - floor(i/3)) differ in the last ULP for some i
differs = False
for i in range(5000):
    t = i / 3
    k0 = math.floor(t)
    if bits(t - (k0 - 5)) != bits((i % 3) / 3 - (-5)):
        differs = True
        break
check("factor 3: the phase decomposition is NOT bit-exact (fallback law justified)",
      differs)

print()
print("R130 MIRROR:", "ALL PASS" if not fails else "FAILURES: %s" % fails)
raise SystemExit(1 if fails else 0)
