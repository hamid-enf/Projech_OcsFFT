# R136 mirror -- independent verification of FftEngine (the last
# "unexamined" engine of the V3 adjudication's section B note: our own
# audit, since his B never arrived). Transform / Forward / Inverse /
# RealForward (the packed half-size path with the cached-twiddle
# fixup) / RealInverse are ported line-for-line from FftEngine.cs and
# judged by numpy. Also measured: the recursive-twiddle drift the
# S13-01 note calls "documented-harmless" (~6e-11 at k~5e5) -- claims
# get numbers here.
import math

import numpy as np

fails = []


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


def transform(re, im, sign):
    n = len(re)
    j = 0
    for i in range(1, n):
        bit = n >> 1
        while (j & bit) != 0:
            j ^= bit
            bit >>= 1
        j ^= bit
        if i < j:
            re[i], re[j] = re[j], re[i]
            im[i], im[j] = im[j], im[i]
    length = 2
    while length <= n:
        ang = sign * 2.0 * math.pi / length
        wr, wi = math.cos(ang), math.sin(ang)
        half = length >> 1
        for i in range(0, n, length):
            cr, ci = 1.0, 0.0
            for k in range(half):
                a = i + k
                b = a + half
                tr = re[b] * cr - im[b] * ci
                ti = re[b] * ci + im[b] * cr
                re[b] = re[a] - tr
                im[b] = im[a] - ti
                re[a] += tr
                im[a] += ti
                ncr = cr * wr - ci * wi
                ci = cr * wi + ci * wr
                cr = ncr
        length <<= 1
    return re, im


def forward(x):
    re = np.array(np.real(x), dtype=float)
    im = np.array(np.imag(x), dtype=float)
    transform(re, im, -1.0)
    return re + 1j * im


def inverse(x):
    re = np.array(np.real(x), dtype=float)
    im = np.array(np.imag(x), dtype=float)
    transform(re, im, +1.0)
    return (re + 1j * im) / len(re)


def real_forward(samples):
    n = len(samples)
    half = n // 2
    zr = np.array([samples[2 * j] for j in range(half)])
    zi = np.array([samples[2 * j + 1] for j in range(half)])
    transform(zr, zi, -1.0)
    tw_c = [math.cos(2.0 * math.pi * k / n) for k in range(half + 1)]
    tw_s = [-math.sin(2.0 * math.pi * k / n) for k in range(half + 1)]
    re = np.zeros(half + 1)
    im = np.zeros(half + 1)
    for k in range(half + 1):
        kk = k % half
        km = (half - k) % half
        c, s = tw_c[k], tw_s[k]
        ar = 0.5 * (zr[kk] + zr[km])
        ai = 0.5 * (zi[kk] - zi[km])
        dr = 0.5 * (zr[kk] - zr[km])
        di = 0.5 * (zi[kk] + zi[km])
        re[k] = ar + s * dr + c * di
        im[k] = ai + s * di - c * dr
    return re + 1j * im


def real_inverse(spec):
    half = len(spec) - 1
    n = 2 * half
    full = np.zeros(n, dtype=complex)
    full[:half + 1] = spec
    for k in range(half + 1, n):
        full[k] = np.conj(spec[n - k])
    return np.real(inverse(full))


rng = np.random.default_rng(136)

# ---- 1. Forward == numpy.fft (unscaled, e^-i convention) ----------------
for n in (2, 4, 8, 64, 256, 1024, 4096):
    x = rng.normal(size=n) + 1j * rng.normal(size=n)
    err = float(np.max(np.abs(forward(x) - np.fft.fft(x))))
    scale = float(np.max(np.abs(x))) * max(1, int(math.log2(n)))
    check("Forward == numpy.fft.fft at N=%d" % n, err <= 1e-11 * scale,
          "max|err|=%.3g" % err)

# ---- 2. Inverse(Forward(x)) == x ----------------------------------------
for n in (8, 512, 4096):
    x = rng.normal(size=n) + 1j * rng.normal(size=n)
    err = float(np.max(np.abs(inverse(forward(x)) - x)))
    check("Inverse o Forward = identity at N=%d" % n, err <= 1e-12,
          "max|err|=%.3g" % err)

# ---- 3. Inverse == numpy.ifft -------------------------------------------
x = rng.normal(size=1024) + 1j * rng.normal(size=1024)
err = float(np.max(np.abs(inverse(x) - np.fft.ifft(x))))
check("Inverse == numpy.fft.ifft (1/N included)", err <= 1e-12, "max|err|=%.3g" % err)

# ---- 4. Parseval ----------------------------------------------------------
x = rng.normal(size=2048) + 1j * rng.normal(size=2048)
X = forward(x)
check("Parseval: sum|x|^2 = sum|X|^2 / N",
      abs(float(np.sum(np.abs(x) ** 2)) - float(np.sum(np.abs(X) ** 2)) / 2048)
      <= 1e-9 * float(np.sum(np.abs(x) ** 2)))

# ---- 5. RealForward (packed) == numpy.rfft, incl. edge sizes --------------
for n in (2, 4, 16, 256, 2048):
    s = rng.normal(size=n)
    got = real_forward(s)
    want = np.fft.rfft(s)
    err = float(np.max(np.abs(got - want)))
    check("RealForward(packed) == numpy.rfft at N=%d" % n, err <= 1e-10,
          "max|err|=%.3g" % err)
    check("RealForward DC/Nyquist exactly real at N=%d" % n,
          abs(got[0].imag) == 0.0 and abs(got[n // 2].imag) <= 1e-12)
    back = real_inverse(got)
    err2 = float(np.max(np.abs(back - s)))
    check("RealInverse o RealForward = identity at N=%d" % n, err2 <= 1e-12,
          "max|err|=%.3g" % err2)

# ---- 6. structured inputs -------------------------------------------------
imp = np.zeros(256); imp[0] = 1.0
check("impulse -> flat ones (packed path)",
      float(np.max(np.abs(real_forward(imp) - 1.0))) <= 1e-12)
shift = np.zeros(256); shift[1] = 1.0
want = np.exp(-2j * np.pi * np.arange(129) / 256)
check("unit delay -> linear phase e^-2pi i k/N",
      float(np.max(np.abs(real_forward(shift) - want))) <= 1e-12)
dc = np.full(256, 3.0)
got = real_forward(dc)
check("DC 3.0 -> bin0 = 768, silence elsewhere",
      abs(got[0] - 768.0) <= 1e-9 and float(np.max(np.abs(got[1:]))) <= 1e-9)

# ---- 7. the recursive-twiddle drift, measured against the claim -----------
# The S13-01 note: Transform's recursive twiddle "drifts ~6e-11 at
# k~5e5" (documented-harmless for double). Measure the recurrence at
# the largest stage of a 2^20 transform (half = 2^19 steps).
n_big = 1 << 20
ang = -2.0 * math.pi / n_big
wr, wi = math.cos(ang), math.sin(ang)
cr, ci = 1.0, 0.0
max_drift = 0.0
for k in range(1, n_big // 2):
    ncr = cr * wr - ci * wi
    ci = cr * wi + ci * wr
    cr = ncr
    if k % 65521 == 0:
        exact = complex(math.cos(k * ang), math.sin(k * ang))
        max_drift = max(max_drift, abs(complex(cr, ci) - exact))
check("twiddle recurrence drift at 2^20 scale: %.2g <= 5e-10 (the note's ~6e-11 order)"
      % max_drift, max_drift <= 5e-10)

print()
print("R136 MIRROR: " + ("ALL PASS" if not fails else "FAILURES: %s" % fails))
raise SystemExit(1 if fails else 0)
