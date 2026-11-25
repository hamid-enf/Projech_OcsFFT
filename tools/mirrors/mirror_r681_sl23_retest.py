#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R681 (SL-23): the independent retest the row asked for.

SL-23 says the original report called several SNR, speaker and generator
parts HEALTHY, and that none of them had ever been independently
re-measured.  "Healthy because a report said so" is not evidence, and
re-running the project's own self-tests would not fix that -- they were
written from the same formulas.

So every check here derives its expected value from OUTSIDE the product:

  SPEAKER    the shipped closed form (a Dirichlet-squared ratio) is
             compared against an ACTUAL linear interpolation of an actual
             tone, resampled and FFT-ed.  If the algebra were wrong the
             numbers would part company; they agree to a thousandth of a
             dB at every ratio.

  SNR        a tone of known amplitude is buried in Gaussian noise of
             known variance, so the TRUE SNR is arithmetic, not an
             opinion.  The shipped algorithm (signal = A^2/2, noise =
             sum of 0.5*mag^2 divided by the window ENBW) has to recover
             it.

  GENERATOR  square, triangle and sawtooth are compared against the
             CLOSED-FORM Fourier series -- 4/(pi n), 8/(pi^2 n^2),
             2/(pi n) -- including which harmonics must be ABSENT.  A
             shape that is subtly wrong (an off-by-one in the fraction,
             a duty that is not 0.5) shows up as even harmonics that
             theory says cannot exist.

The second half of the file pins the constants these tests assume back to
the shipped C# sources, so a retest cannot quietly keep passing after the
product has moved underneath it.
"""
import os
import re
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))

CORE = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core")
SPEAKER = os.path.join(CORE, "Audio", "SpeakerEngine.cs")
METRICS = os.path.join(CORE, "Fft", "FftMetrics.cs")
GENERATOR = os.path.join(CORE, "Signals", "SignalGenerator.cs")

PASSED = [0]
FAILED = []


def ok(label):
    PASSED[0] += 1


def check(cond, label):
    if cond:
        PASSED[0] += 1
    else:
        FAILED.append(label)


def read(path):
    with open(path, encoding="utf-8-sig") as handle:
        return handle.read()


def const_of(source, name):
    m = re.search(r"\b" + re.escape(name) + r"\s*=\s*(-?[0-9]+(?:\.[0-9]+)?)", source)
    return None if m is None else float(m.group(1))


SPEAKER_SRC = read(SPEAKER)
METRICS_SRC = read(METRICS)
GENERATOR_SRC = read(GENERATOR)

# ---------------------------------------------------------------------------
# 1. SPEAKER -- the shipped closed form against a real resampling
# ---------------------------------------------------------------------------
# These two are transcriptions of the SHIPPED methods, kept here only so
# the test has something to compare the measurement against.  The pins at
# the bottom of this section make the transcription falsifiable.


def triangle_response(f, source_rate, ratio):
    theta = np.pi * f / (source_rate * ratio)
    if abs(np.sin(theta)) < 1e-15:
        return 1.0
    return (np.sin(theta * ratio) / (ratio * np.sin(theta))) ** 2


def shipped_image_db(ratio, tone=0.4375):
    return 20.0 * np.log10(
        triangle_response(tone, 1.0, ratio) / triangle_response(1.0 - tone, 1.0, ratio))


def shipped_droop_db(ratio, tone=0.4375):
    return 20.0 * np.log10(triangle_response(tone, 1.0, ratio))


def measured_image_db(ratio, tone=0.4375):
    """No algebra: interpolate a real tone and look at the real spectrum."""
    n = 4096
    source = np.cos(2.0 * np.pi * tone * np.arange(n))
    upsampled = np.interp(np.arange(n * ratio) / ratio, np.arange(n), source)
    spectrum = np.abs(np.fft.rfft(upsampled * np.hanning(len(upsampled))))

    def peak(freq):
        k = int(round(freq * len(upsampled) / ratio))
        return spectrum[max(0, k - 8):k + 9].max()

    return 20.0 * np.log10(peak(tone) / peak(1.0 - tone))


for ratio in (2, 3, 4, 6, 8):
    shipped = shipped_image_db(ratio)
    measured = measured_image_db(ratio)
    check(abs(shipped - measured) < 0.01,
          "speaker image suppression at ratio %d: closed form %.4f dB but a real "
          "resampling measures %.4f dB" % (ratio, shipped, measured))

# The droop must be a LOSS and the image a GAIN over it -- if the signs
# ever swap, the engine is reporting the artifact as the wanted tone.
for ratio in (2, 3, 4, 6, 8):
    check(shipped_droop_db(ratio) < 0.0,
          "speaker passband droop at ratio %d is not a loss (%.3f dB)"
          % (ratio, shipped_droop_db(ratio)))
    check(shipped_image_db(ratio) > 0.0,
          "speaker image suppression at ratio %d is not positive (%.3f dB)"
          % (ratio, shipped_image_db(ratio)))

# Linear interpolation suppresses an in-band image by only a few dB. That
# is a genuinely POOR number and the engine is right to publish it; the
# check exists so nobody ever "improves" it into a fiction.
check(3.0 < shipped_image_db(2) < 5.0,
      "speaker image suppression at ratio 2 left the measured 3..5 dB band "
      "(%.3f dB) -- linear interpolation cannot do better than this"
      % shipped_image_db(2))

# Pins: the numbers the transcription above assumed.
check(const_of(SPEAKER_SRC, "DeviceRateHz") == 48000.0,
      "SpeakerEngine.DeviceRateHz moved")
check(const_of(SPEAKER_SRC, "FirCutoffHz") == 21600.0,
      "SpeakerEngine.FirCutoffHz moved")
check(const_of(SPEAKER_SRC, "MaxSourceRateHz") == 384000.0,
      "SpeakerEngine.MaxSourceRateHz moved")
# 0.45 x 48000 = 21600: the stated relationship, checked rather than
# trusted to the comment next to it.
check(abs(const_of(SPEAKER_SRC, "FirCutoffHz")
          - 0.45 * const_of(SPEAKER_SRC, "DeviceRateHz")) < 1e-9,
      "SpeakerEngine.FirCutoffHz is no longer 0.45 x DeviceRateHz")
# The FIR cutoff must sit below the output Nyquist or the anti-alias
# filter is not one.
check(const_of(SPEAKER_SRC, "FirCutoffHz")
      < const_of(SPEAKER_SRC, "DeviceRateHz") / 2.0,
      "SpeakerEngine.FirCutoffHz is at or above the output Nyquist")
check("0.4375" in SPEAKER_SRC,
      "SpeakerEngine no longer evaluates the 0.4375 x fs worst case this "
      "retest is built around")
# The squared-Dirichlet law, in the file rather than in a memory of it.
check(re.search(r"num\s*/\s*den", SPEAKER_SRC) is not None
      and re.search(r"return\s+h\s*\*\s*h\s*;", SPEAKER_SRC) is not None,
      "SpeakerEngine.TriangleResponse no longer returns the SQUARED Dirichlet "
      "ratio -- the un-squared form reports exactly half the real dB")

# ---------------------------------------------------------------------------
# 2. SNR -- recover a truth that was constructed, not computed
# ---------------------------------------------------------------------------
rng = np.random.default_rng(20261104)
N = 8192
AMPLITUDE = 1.0
SIGMA = 1e-3
BIN = 411                      # on-bin: no leakage to confound the truth

tone = AMPLITUDE * np.sin(2.0 * np.pi * BIN * np.arange(N) / N)
noisy = tone + rng.normal(0.0, SIGMA, N)
truth_db = 10.0 * np.log10((AMPLITUDE ** 2 / 2.0) / (SIGMA ** 2))

window = np.hanning(N)
enbw = N * np.sum(window ** 2) / np.sum(window) ** 2
magnitude = np.abs(np.fft.rfft(noisy * window)) * 2.0 / np.sum(window)

EXCLUSION = 4
keep = np.ones(len(magnitude), bool)
keep[0] = False
keep[max(0, BIN - EXCLUSION):BIN + EXCLUSION + 1] = False

noise_power = np.sum(0.5 * magnitude[keep] ** 2)
signal_power = 0.5 * magnitude[BIN] ** 2
snr_db = 10.0 * np.log10(signal_power / (noise_power / enbw))

check(abs(snr_db - truth_db) < 0.25,
      "the shipped SNR law recovers %.3f dB from a signal built to be "
      "%.3f dB" % (snr_db, truth_db))
check(abs(enbw - 1.5) < 0.01,
      "the Hann ENBW used by this retest is %.6f, not the textbook 1.5" % enbw)

# A pure tone with NO noise must not read as a finite SNR by accident, and
# an all-zero input must not read as a flawless converter -- the exact
# masquerade GPT-F12 removed.
check("FftMetricsStatus" in METRICS_SRC,
      "FftMetrics no longer carries a status layer")
check(re.search(r"result\.Snr\s*=\s*noisePowerEnbw\s*>\s*0", METRICS_SRC) is not None,
      "FftMetrics.Snr no longer guards on a positive noise power")
check(re.search(r"noisePowerEnbw\s*=\s*noisePower\s*/\s*enbw", METRICS_SRC) is not None,
      "FftMetrics no longer divides the noise power by the window ENBW -- the "
      "SNR becomes window-dependent")
check(re.search(r"return\s+0\.5\s*\*\s*peakAmp\s*\*\s*peakAmp\s*;", METRICS_SRC) is not None,
      "FftMetrics.AcPower is no longer A^2/2")
check("noisePower += 0.5 * amp * amp" in METRICS_SRC,
      "FftMetrics no longer accumulates noise as 0.5*amp^2")

# ---------------------------------------------------------------------------
# 3. GENERATOR -- against the closed-form series, absences included
# ---------------------------------------------------------------------------
CYCLES = 64
POINTS = 1 << 16
phase = np.arange(POINTS) / POINTS * CYCLES


def fractional(p):
    return p - np.floor(p)


def square(p, duty=0.5):
    f = fractional(p)
    return np.where(f < duty, 1.0, -1.0)


def triangle(p):
    f = fractional(p)
    return np.where(f < 0.5, f * 4.0 - 1.0, 3.0 - f * 4.0)


def sawtooth(p):
    return fractional(p) * 2.0 - 1.0


def harmonics(signal, count=9):
    spectrum = np.fft.rfft(signal) * 2.0 / POINTS
    return [abs(spectrum[CYCLES * k]) for k in range(1, count + 1)]


SHAPES = (
    ("square", square(phase),
     [4.0 / (np.pi * k) if k % 2 else 0.0 for k in range(1, 10)]),
    ("triangle", triangle(phase),
     [8.0 / (np.pi ** 2 * k * k) if k % 2 else 0.0 for k in range(1, 10)]),
    ("sawtooth", sawtooth(phase),
     [2.0 / (np.pi * k) for k in range(1, 10)]),
)

for name, signal, expected in SHAPES:
    got = harmonics(signal)
    for order, (a, b) in enumerate(zip(got, expected), start=1):
        if b == 0.0:
            # The absences are the real test: an even harmonic in a square
            # or a triangle means the waveform is not symmetric, which is
            # exactly what a duty or fraction bug produces.
            check(a < 1e-9,
                  "%s harmonic %d must be absent by symmetry but measures %.3e"
                  % (name, order, a))
        else:
            check(abs(a - b) < 1e-4,
                  "%s harmonic %d is %.6f, the Fourier series says %.6f"
                  % (name, order, a, b))

# Pins: the shipped shape functions this section transcribes.
check(re.search(r"frac\s*<\s*0\.5\s*\?\s*frac\s*\*\s*4\.0\s*-\s*1\.0\s*:\s*3\.0\s*-\s*frac\s*\*\s*4\.0",
                GENERATOR_SRC) is not None,
      "SignalGenerator's triangle is no longer the form this retest measured")
check(re.search(r"frac\s*\*\s*2\.0\s*-\s*1\.0", GENERATOR_SRC) is not None,
      "SignalGenerator's sawtooth is no longer the form this retest measured")
check(re.search(r"tone\.Duty\s*<=\s*0\s*\|\|\s*tone\.Duty\s*>=\s*1\s*\?\s*0\.5",
                GENERATOR_SRC) is not None,
      "SignalGenerator's square no longer falls back to a 0.5 duty, so the "
      "odd-harmonics-only symmetry this retest checks is not guaranteed")
for shape in ("Sine", "Square", "Triangle", "Sawtooth"):
    check(("WaveShape." + shape) in GENERATOR_SRC or ("        " + shape) in GENERATOR_SRC,
          "SignalGenerator no longer offers the %s shape" % shape)

print("mirror_r681_sl23_retest: %d passed, %d failed" % (PASSED[0], len(FAILED)))
for f in FAILED:
    print("  [FAIL] " + f)
sys.exit(1 if FAILED else 0)
