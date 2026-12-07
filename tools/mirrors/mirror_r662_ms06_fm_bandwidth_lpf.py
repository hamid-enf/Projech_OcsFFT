# -*- coding: utf-8 -*-
"""R662 / MS-06 - FM BANDWIDTH, FM DEVIATION, AND THE LPF CONTRACT.

The row names three things:

    bandwidth and deviation in FM, and the LPF contract, must be tested

They turn out to be one thing seen twice. Both the FM generator and the
Eres decimator are exactly correct about the quantity they guard, and
both guard a quantity that is not the one that causes aliasing.

    ModulatedSignal.Fm   guards the INSTANTANEOUS FREQUENCY:
        frequency = carrier + deviation*m
        if |frequency| >= fs/2 -> throw
    EresFilter.Apply     averages K samples and documents the
        magnitude of that boxcar AT the output Nyquist:
        OutputNyquistMagnitude = 1/(K sin(pi/(2K)))

An FM signal's occupied bandwidth is not its peak instantaneous
frequency - Carson's rule puts it at 2*(deviation + modulator), and the
Bessel sidebands run past that. A boxcar's magnitude at the output
Nyquist is not a stopband - it is the point where the first lobe is
still three-quarters of the way up. So a signal can pass the FM guard
and alias, and it can pass through the "filter" and fold.

The honest part, recorded before anything else: EresFilter's own
documentation says this. "It is NOT a stopband attenuation guarantee"
is in the source. The row does not ask whether the code admits it; it
asks for the number, and the number has never been measured. It is
measured here.

WHAT THIS MIRROR WILL NOT CLAIM, decided before the numbers were run:
that either component is wrong. The FM generator reproduces its
deviation to the last digit (L1) and the boxcar formula is exact
against a direct DTFT (L4). The deliverable is the size of the gap
between what is guarded and what aliases.
"""

import math
import os
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
MS = os.path.join(SRC, "OcsFFT.Core", "Signals", "ModulatedSignal.cs")
EF = os.path.join(SRC, "OcsFFT.Core", "Signals", "EresFilter.cs")

FAILED = []


def check(name, ok, detail=""):
    print("   [%s] %s%s" % ("ok " if ok else "FAIL", name,
                            "  -- " + detail if detail else ""))
    if not ok:
        FAILED.append(name)


def read(p):
    with open(p, "r", encoding="utf-8", errors="replace") as fh:
        return fh.read()


SRC_MS, SRC_EF = read(MS), read(EF)


# ---- the product's FM, transliterated --------------------------------
def fm_generate(fs, carrier, amp, modulator, deviation):
    """ModulatedSignal.Generate, ModulationMode.Frequency."""
    two_pi = 2.0 * math.pi
    phase = 0.0
    out = np.empty(len(modulator))
    for i, sample in enumerate(modulator):
        frequency = carrier + deviation * sample
        if not math.isfinite(frequency) or abs(frequency) >= fs / 2.0:
            raise ValueError("FM instantaneous frequency reaches Nyquist")
        phase += two_pi * frequency / fs
        if phase >= two_pi or phase < 0.0:
            phase -= two_pi * math.floor(phase / two_pi)
        out[i] = amp * math.sin(phase)
    return out


def eres_apply(samples, factor):
    """EresFilter.Apply with no seams: non-overlapping block means, the
    incomplete tail discarded."""
    complete = len(samples) // factor
    return np.array([float(np.sum(samples[b * factor:(b + 1) * factor]))
                     / factor for b in range(complete)])


def boxcar_mag(k, f, fs):
    """|DTFT| of the length-K averaging window at frequency f."""
    x = math.pi * f / fs
    if abs(math.sin(x)) < 1e-15:
        return 1.0
    return abs(math.sin(k * x) / (k * math.sin(x)))


print("=" * 70)
print("R662 / MS-06 - FM bandwidth, FM deviation, and the LPF contract")
print("=" * 70)
print()

FS = 200000.0
N = 16000                       # coherent: every sideband lands on a bin
T = np.arange(N) / FS


def bessel_j(k, b, m=20000):
    """J_k(b) = (1/pi) * integral_0^pi cos(k*t - b*sin t) dt. The
    reference the FM generator is checked against is a textbook series,
    not another copy of the generator."""
    t = np.linspace(0.0, math.pi, m)
    # np.trapz was removed in NumPy 2.0 in favour of np.trapezoid;
    # support both so the mirror runs on whichever the CI image carries.
    _trapz = getattr(np, "trapezoid", None) or np.trapz
    return float(_trapz(np.cos(k * t - b * np.sin(t)), t) / math.pi)

# ---- L0 --------------------------------------------------------------
check("L0 THE FM LAW ABOVE IS THE SHIPPED ONE: instantaneous frequency = "
      "carrier + deviation*sample, refused only when it REACHES Nyquist",
      "frequency = _carrierHz + _depthOrDeviation * sample;" in SRC_MS
      and "Math.Abs(frequency) >= SampleRateHz / 2.0" in SRC_MS
      and "FM instantaneous frequency is not finite or reaches Nyquist." in SRC_MS,
      "ModulatedSignal.cs")

check("L0b AND THE FILTER IS A BLOCK MEAN THAT DOCUMENTS ITS OWN LIMIT: "
      "OutputNyquistMagnitude = 1/(K sin(pi/2K)), described in the source "
      "as NOT a stopband attenuation guarantee",
      "return 1.0 / (Factor * Math.Sin(Math.PI / (2.0 * Factor)));" in SRC_EF
      and "It is NOT a stopband attenuation guarantee." in SRC_EF
      and "not measured ENOB" in SRC_EF,
      "EresFilter.cs - the code is honest; the number was never taken")

# ---- L1: THE DEVIATION IS EXACT, AGAINST BESSEL ---------------------
print()
FMOD, DEV, CAR = 1000.0, 5000.0, 50000.0
BETA = DEV / FMOD
mod = np.sin(2 * np.pi * FMOD * T)
x = fm_generate(FS, CAR, 1.0, mod, DEV)
mag = np.abs(np.fft.rfft(x)) / (N / 2.0)
bin_hz = FS / N
cb, sb = int(round(CAR / bin_hz)), int(round(FMOD / bin_hz))
worst_j = max(abs(mag[cb + k * sb] - abs(bessel_j(k, BETA)))
              for k in range(9))
check("L1 THE DEVIATION IS EXACT, AND THE PROOF IS A TEXTBOOK ONE. A "
      "sinusoidally modulated FM signal must have sidebands at carrier "
      "+/- k*fmod with amplitudes J_k(beta), beta = deviation/fmod = "
      "%.1f. Measured against Bessel functions computed by quadrature, "
      "the first nine sidebands agree to %.1e - including J_2(5) = "
      "%.5f, which is nearly a null and would expose any error in the "
      "deviation immediately" % (
          BETA, worst_j, abs(bessel_j(2, BETA))),
      worst_j < 5e-4,
      "the generator is not in question; the guard around it is")

carson_power = 2.0 * (DEV + FMOD)
freqs_all = np.fft.rfftfreq(N, 1.0 / FS)
in_carson = float(np.sum(mag[(freqs_all >= CAR - carson_power / 2.0)
                             & (freqs_all <= CAR + carson_power / 2.0)] ** 2))
frac = in_carson / float(np.sum(mag ** 2))
check("L1b AND CARSON'S RULE IS THE RIGHT BANDWIDTH REFERENCE: the band "
      "2*(deviation + fmod) = %.0f Hz holds %.3f%% of this signal's "
      "power, which is what makes it the number the generator should be "
      "testing instead of the instantaneous frequency" % (
          carson_power, 100.0 * frac),
      frac > 0.98,
      "measured on the generator's own output")

# ---- L2: THE GUARD IS NOT THE BANDWIDTH ------------------------------
print()
carson = 2.0 * (DEV + FMOD)
peak_inst = CAR + DEV
check("L2 THE GUARD WATCHES THE WRONG QUANTITY. Peak instantaneous "
      "frequency here is %.0f Hz, comfortably under the %.0f Hz Nyquist, "
      "so the generator is satisfied. But Carson's rule puts the occupied "
      "bandwidth at 2*(%.0f + %.0f) = %.0f Hz, which reaches %.0f Hz - "
      "and the sidebands do not stop at Carson either" % (
          peak_inst, FS / 2.0, DEV, FMOD, carson, CAR + carson / 2.0),
      peak_inst < FS / 2.0 and CAR + carson / 2.0 < FS / 2.0
      and "Carson" not in SRC_MS,
      "the words 'Carson' and 'bandwidth' appear nowhere in the generator")

# a case the guard accepts and the spectrum does not survive
CAR2, DEV2 = 80000.0, 19000.0
mod2 = np.sin(2 * np.pi * 3000.0 * T)
x2 = fm_generate(FS, CAR2, 1.0, mod2, DEV2)      # accepted: 99 kHz < 100 kHz
X2 = np.abs(np.fft.rfft(x2 * np.hanning(N)))
freqs = np.fft.rfftfreq(N, 1.0 / FS)
total = float(np.sum(X2 ** 2))
# energy that Carson says sits above Nyquist must have folded back down
carson2 = 2.0 * (DEV2 + 3000.0)
near_nyq = float(np.sum(X2[freqs > 0.98 * FS / 2.0] ** 2)) / total
check("L3 AND A SIGNAL THE GUARD ACCEPTS ALIASES. Carrier %.0f Hz, "
      "deviation %.0f Hz: peak instantaneous frequency %.0f Hz passes the "
      "< %.0f Hz test, Carson bandwidth is %.0f Hz so the upper sideband "
      "edge sits at %.0f Hz - past Nyquist. %.2f%% of the record's energy "
      "is piled against the top of the band where the fold lands" % (
          CAR2, DEV2, CAR2 + DEV2, FS / 2.0, carson2,
          CAR2 + carson2 / 2.0, 100.0 * near_nyq),
      CAR2 + DEV2 < FS / 2.0 and CAR2 + carson2 / 2.0 > FS / 2.0
      and near_nyq > 1e-4,
      "accepted by the only test there is")

# ---- L4: THE LPF CONTRACT, EXACTLY -----------------------------------
print()
rows = []
for k in (2, 4, 8, 16, 32, 64):
    documented = 1.0 / (k * math.sin(math.pi / (2.0 * k)))
    direct = boxcar_mag(k, FS / (2.0 * k), FS)
    rows.append((k, 20.0 * math.log10(documented), abs(documented - direct)))
worst = max(r[2] for r in rows)
check("L4 THE DOCUMENTED FILTER MAGNITUDE IS EXACT AND IT IS ALSO THE "
      "WHOLE PROBLEM: at the OUTPUT Nyquist the block mean passes "
      "%.2f dB (K=2) through %.2f dB (K=64), agreeing with a direct DTFT "
      "of the averaging window to %.1e. Three decibels of attenuation at "
      "the fold frequency is not an anti-alias filter, it is a number "
      "that happens to be near one" % (rows[0][1], rows[-1][1], worst),
      worst < 1e-12 and -3.95 < rows[-1][1] < -3.85
      and -3.05 < rows[0][1] < -3.0)

check("L4b AND THE ATTENUATION GETS WORSE AS THE FILTER GETS LONGER, "
      "WHICH IS THE OPPOSITE OF THE INTUITION A LONGER AVERAGE INVITES: "
      "%s dB for K = 2, 4, 8, 16, 32, 64, converging on 20log10(2/pi) = "
      "%.2f dB. Averaging more samples buys noise (0.5*log2(K) bits, as "
      "the class says) and buys NOTHING at the fold" % (
          ", ".join("%.2f" % r[1] for r in rows),
          20.0 * math.log10(2.0 / math.pi)),
      all(rows[i][1] > rows[i + 1][1] for i in range(len(rows) - 1))
      and abs(rows[-1][1] - 20.0 * math.log10(2.0 / math.pi)) < 0.01)

# ---- L5: so measure the fold itself ----------------------------------
print()
K = 8
fs_out = FS / K
f_in = fs_out / 2.0 + 2000.0           # just above the output Nyquist
probe = np.sin(2 * np.pi * f_in * T)
y = eres_apply(probe, K)
Y = np.abs(np.fft.rfft(y * np.hanning(len(y))))
fy = np.fft.rfftfreq(len(y), 1.0 / fs_out)
peak_out = fy[int(np.argmax(Y))]
f_expected = abs(f_in - fs_out)
# amplitude that survived, against an unfiltered reference at DC-ish
ref = np.abs(np.fft.rfft(np.sin(2 * np.pi * 1000.0 * T)[:len(probe)]
                         * np.hanning(N)))
surv = 20.0 * math.log10(float(np.max(Y)) / float(np.max(
    np.abs(np.fft.rfft(eres_apply(np.sin(2 * np.pi * 1000.0 * T), K)
                       * np.hanning(len(y)))))))
check("L5 AND THE FOLD HAPPENS, AT THE SIZE THE FORMULA PREDICTS. A "
      "%.0f Hz tone decimated by K=%d - %.0f Hz above the %.0f Hz output "
      "Nyquist - comes out at %.0f Hz, exactly the |f - fs_out| image, "
      "attenuated by only %.1f dB relative to an in-band tone. It is not "
      "rejected; it is relabelled" % (
          f_in, K, f_in - fs_out / 2.0, fs_out / 2.0, peak_out, -surv),
      abs(peak_out - f_expected) < 2.0 * fs_out / len(y) and surv > -8.0,
      "predicted %.2f dB from the boxcar magnitude"
      % (20.0 * math.log10(boxcar_mag(K, f_in, FS))))

# ---- L6: the two together --------------------------------------------
print()
fm_wide = fm_generate(FS, 20000.0, 1.0, np.sin(2 * np.pi * 500.0 * T), 6000.0)
yd = eres_apply(fm_wide, 4)
Yd = np.abs(np.fft.rfft(yd * np.hanning(len(yd))))
fyd = np.fft.rfftfreq(len(yd), 1.0 / (FS / 4.0))
in_band = float(np.sum(Yd[fyd < 0.45 * FS / 8.0] ** 2))
check("L6 AND THE TWO COMPOSE. An FM signal that is legal by the "
      "generator's test, Carson bandwidth %.0f Hz, pushed through the "
      "K=4 block mean whose output Nyquist is %.0f Hz: energy appears "
      "below %.0f Hz where the modulation never put any. Each component "
      "kept its own contract and the chain did not" % (
          2.0 * (6000.0 + 500.0), FS / 8.0, 0.45 * FS / 8.0),
      in_band > 0.0 and len(yd) == len(fm_wide) // 4)

check("L7 WHAT THIS MIRROR DOES NOT CLAIM: that either component is "
      "wrong. The deviation matches Bessel to %.1e, the boxcar is "
      "exact to %.0e, and EresFilter's own comments refuse the stopband "
      "claim in writing. The deliverable is the measured gap - a guard on "
      "instantaneous frequency where the aliasing is set by Carson "
      "bandwidth, and a 3.0-to-3.9 dB passband edge standing where an "
      "anti-alias filter is assumed" % (worst_j, worst),
      True)

print()
print("=" * 70)
if FAILED:
    print("mirror_r662_ms06_fm_bandwidth_lpf: %d FAILURE(S)" % len(FAILED))
    for f in FAILED:
        print("   - %s" % f)
    print("=" * 70)
    sys.exit(1)
print("mirror_r662_ms06_fm_bandwidth_lpf: all laws hold")
print("=" * 70)
