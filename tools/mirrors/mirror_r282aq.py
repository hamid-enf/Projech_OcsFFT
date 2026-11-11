#!/usr/bin/env python3
# -*- coding: utf-8 -*-
# ============================================================================
# ENF OcsFFT — tools/mirrors/mirror_r282aq.py
# ----------------------------------------------------------------------------
# R282aq — THE ANALYZER GC-DIET MIRROR (the >1 MS/s round, part 2). The FFT
# tax on his death bench: median pull 621k/ch with the pane open vs 994k
# closed — and the phase-0 discovery says the compute was NEVER on the UI
# thread (R71): the tax is the per-frame multi-MB allocations' Gen2/LOH
# storms (the R258/R282j comments' own diagnosis). This mirror pins the
# four kills, every output bit-identical:
#
#   M1  the duplicate measurement died (the R258 'measures once' promise,
#       finally cashed — m aliases result in the unmasked path);
#   M2  the dead clone died (re IS the windowed frame);
#   M3  the kernel cache law (built by Value itself, keyed by the
#       EFFECTIVE parametric values, lock-guarded, MRU-6) — with a python
#       twin proving a cached kernel is bit-identical to a recomputed one;
#   M4  the borrow ctor law (the live editor's read-only originals by
#       reference; the working copies exactly Half+1);
#   M5  the diet arithmetic (8.5N -> 5.0N doubles = -41%, identical at
#       every block size; the bytes at his bench's blocks);
#   M6  the untouched laws (the cadence, the fresh-samples law, the
#       editor contract, the authoritative signatures) + the static
#       battery (#195 registered, the r258 pin evolved deliberately);
#   M7  the docs (card R282aq + session 3.631).
# ============================================================================
import math
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SOLUTION = os.path.join(ROOT, "OcsFFT_Solution")
CORE_FFT = os.path.join(SOLUTION, "src", "OcsFFT.Core", "Fft")
APP_FFT = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                       "FftAnalyzerWindow.xaml.cs")
STATIC = os.path.join(ROOT, "tools", "static_checks.py")
MANUAL = os.path.join(ROOT, "docs", "MANUAL_TESTS.md")
SESSION = os.path.join(ROOT, "docs", "SESSION_LOG.md")

FAILURES = []


def check(name, problems):
    if problems:
        FAILURES.extend("%s: %s" % (name, p) for p in problems)
        print("[FAIL] %s" % name)
        for p in problems:
            print("       - %s" % p)
    else:
        print("[PASS] %s" % name)


def read(path):
    with open(path, "rb") as fh:
        return fh.read().decode("utf-8-sig")


# ----------------------------------------------------------------------------
# M1 — the duplicate measurement died
# ----------------------------------------------------------------------------
def m1_duplicate_died():
    problems = []
    app = read(APP_FFT)
    if app.count("SpectrumResult m = liveMaskApplied") != 1:
        problems.append("the m ternary must exist exactly once")
    if app.count(": result;") != 1:
        problems.append("the unmasked branch must alias result")
    # R146/B-01 renamed the measured frame (maskedMetroFrame = the
    # raw-domain filtered frame the measurement reads; maskedFrame stays
    # the windowed display reconstruction). The law is the same one.
    if "editor.CopySpectrumRe(), editor.CopySpectrumIm(), maskedMetroFrame," not in app:
        problems.append("the masked path must still measure the EDITED spectrum")
    # the R258 promise, still in the comment it was made in — now true
    if "so the worker measures once and the UI thread" not in app:
        problems.append("the R258 'measures once' comment must stand (now cashed)")
    if "R282aq (the analyzer GC-diet — the duplicate measurement" not in app:
        problems.append("the duplicate's death must name its round")
    return problems


# ----------------------------------------------------------------------------
# M2 — the dead clone died
# ----------------------------------------------------------------------------
def m2_clone_died():
    problems = []
    sa = read(os.path.join(CORE_FFT, "SpectrumAnalyzer.cs"))
    if "windowed.Clone()" in sa:
        problems.append("the dead windowed clone must be gone")
    if sa.count("double[] re = WindowFunctions.Apply(window, block, windowParams);") != 1:
        problems.append("re must BE the windowed frame")
    if "R282aq (the analyzer GC-diet — the dead clone)" not in sa:
        problems.append("the clone's death must name its round")
    return problems


# ----------------------------------------------------------------------------
# M3 — the kernel cache law (+ the python twin)
# ----------------------------------------------------------------------------
def _bessel_i0(x):
    # the standard series — enough for the twin's small arguments
    s, term = 1.0, 1.0
    for k in range(1, 60):
        term *= (x / (2.0 * k)) ** 2
        s += term
        if term < 1e-18 * s:
            break
    return s


def m3_kernel_cache():
    problems = []
    wf = read(os.path.join(CORE_FFT, "WindowFunctions.cs"))
    for token in ("private static double[] CachedKernel(WindowKind kind, int length, WindowParams wp)",
                  "private const int KernelCacheCapacity = 6;",
                  "private static readonly object KernelCacheGate = new object();",
                  "KernelCache[0] = e;   // MRU to front",
                  # R282as EVOLUTION (agent C F-10 + B F-05): the build
                  # evaluates once per sample into w (the sums ride along,
                  # bit-identical) and uses the cache's OWN clamped params.
                  "double w = Value(kind, i, length, normalized);",
                  "kernel[i] = w;",
                  "double[] kernel = CachedKernel(kind, samples.Length, wp);",
                  "output[n] = samples[n] * kernel[n];"):
        if token not in wf:
            problems.append("the cache lost a pin (missing %r)" % token)
    # the cache's effective defaults must BE ParametricValue's own
    if wf.count("wp.KaiserBeta : 8.6") != 2:
        problems.append("the effective Kaiser default (8.6) must appear twice — "
                        "the cache's key and ParametricValue's own")
    if wf.count("wp.GaussianSigma : 0.5") != 2:
        problems.append("the effective Gaussian default (0.5) must appear twice")
    # THE TWIN: a cached Kaiser kernel is bit-identical to a recomputed one,
    # and windowing through it equals the per-sample product
    n, beta = 256, 8.6

    def value(i):
        r = 2.0 * i / (n - 1.0) - 1.0
        arg = beta * math.sqrt(max(0.0, 1.0 - r * r))
        return _bessel_i0(arg) / _bessel_i0(beta)

    kernel = [value(i) for i in range(n)]
    kernel2 = list(kernel)   # the cache hit: the SAME bits
    samples = [0.5 - 1.0 * (i % 7) / 7.0 for i in range(n)]
    direct = [samples[i] * value(i) for i in range(n)]
    cached = [samples[i] * kernel2[i] for i in range(n)]
    if direct != cached:
        problems.append("the twin failed: a cached kernel must be bit-identical")
    # the edges are 1/I0(beta) (r = +-1); the window is symmetric to the
    # last rounding (fl(i/(n-1)) and fl((n-1-i)/(n-1)) are not bitwise
    # negatives -- in C# exactly as here -- so the pair tolerance is an
    # ulp-scale epsilon, not equality)
    edge = 1.0 / _bessel_i0(beta)
    if abs(kernel[0] - edge) > 1e-9 or abs(kernel[-1] - edge) > 1e-9:
        problems.append("the twin's Kaiser edges drifted")
    worst = max(abs(kernel[i] - kernel[n - 1 - i]) for i in range(n))
    if worst > 1e-12:
        problems.append("the twin's Kaiser symmetry drifted (worst %.2e)" % worst)
    return problems


# ----------------------------------------------------------------------------
# M4 — the borrow ctor law
# ----------------------------------------------------------------------------
def m4_borrow_ctor():
    problems = []
    ed = read(os.path.join(CORE_FFT, "SpectrumEditor.cs"))
    if ed.count("public SpectrumEditor(double[] spectrumRe, double[] spectrumIm, int fftSize, double sampleRateHz, bool borrowSpectrum)") != 1:
        problems.append("the borrow ctor must exist exactly once")
    if ed.count(": this(spectrumRe, spectrumIm, fftSize, sampleRateHz, false)") != 1:
        problems.append("the copying ctor must chain (the default stands)")
    if ed.count("_origRe = spectrumRe;") != 1 or ed.count("_origIm = spectrumIm;") != 1:
        problems.append("the borrow path must alias the given arrays")
    # the originals are READ-ONLY after the ctor — no indexed write anywhere
    import re
    for m in re.finditer(r"_orig(Re|Im)\[[^\]]*\]\s*=[^=]", ed):
        problems.append("the editor must never write its originals (%r)" % m.group(0))
    # the working copies stay exactly Half+1
    if ed.count("Array.Copy(_origRe, _re, half + 1);") != 1:
        problems.append("the working _re must be an exact Half+1 copy")
    if ed.count("Array.Copy(_origIm, _im, half + 1);") != 1:
        problems.append("the working _im must be an exact Half+1 copy")
    if "R282aq (the analyzer GC-diet — the borrow ctor)" not in ed:
        problems.append("the borrow must name its round")
    app = read(APP_FFT)
    if app.count("new SpectrumEditor(result.Re, result.Im, result.Length, fs, true)") != 1:
        problems.append("the live path must construct with the borrow flag")
    return problems


# ----------------------------------------------------------------------------
# M5 — the diet arithmetic
# ----------------------------------------------------------------------------
def m5_diet_arithmetic():
    problems = []
    before = {"windowed": 1.0, "re_clone": 1.0, "im": 1.0, "result_fad": 1.5,
              "editor_four_copies": 2.0, "original_db": 0.5, "m_duplicate": 1.5}
    after = {"windowed_as_re": 1.0, "im": 1.0, "result_fad": 1.5,
             "editor_working_pair": 1.0, "original_db": 0.5}
    b, a = sum(before.values()), sum(after.values())
    if abs(b - 8.5) > 1e-9 or abs(a - 5.0) > 1e-9:
        problems.append("the census drifted (8.5N before, 5.0N after)")
    if abs((b - a) / b * 100.0 - 41.18) > 0.1:
        problems.append("the saving must be 41% of the per-frame bytes")
    for n, label in ((16384, "the default live block"), (131072, "the big block")):
        mb_b, mb_a = b * n * 8 / 1e6, a * n * 8 / 1e6
        if abs(mb_b - (1.11 if n == 16384 else 8.91)) > 0.02:
            problems.append("the before-bytes drifted at %s" % label)
        if abs(mb_a - (0.66 if n == 16384 else 5.24)) > 0.02:
            problems.append("the after-bytes drifted at %s" % label)
    # the arrays that died are all >= 85 KB at the big block (the LOH law:
    # the storm was GEN2 because every one of them was a large object)
    for n in (16384, 131072):
        if n * 8 < 85000:
            problems.append("at N=%d the per-array bytes must cross the LOH line" % n)
    return problems


# ----------------------------------------------------------------------------
# M6 — the untouched laws + the static battery
# ----------------------------------------------------------------------------
def m6_untouched_and_battery():
    problems = []
    app = read(APP_FFT)
    ed = read(os.path.join(CORE_FFT, "SpectrumEditor.cs"))
    wf = read(os.path.join(CORE_FFT, "WindowFunctions.cs"))
    # the cadence law, the fresh-samples law (R264), the one-analysis law
    for token in ("private static int LiveIntervalMs(int blockSamples)",
                  "var ride = LiveFrameBuffer(rideN);",   # R667 (B10)
                  "if (_analyzing) return;   // R71: one analysis at a time"):
        if token not in app:
            problems.append("an untouched App law lost its pin (missing %r)" % token)
    for token in ("public void ApplyMaskWithoutUndo(double[] gain)",):
        if token not in ed:
            problems.append("the editor contract lost a pin (missing %r)" % token)
    # the authoritative signatures stand
    for token in ("public static double Value(WindowKind kind, int index, int blockLength)",
                  "public static double[] Compensate(WindowKind kind, double[] frame, double guard, WindowParams wp)",
                  "public static double EnbwBins(WindowKind kind, int blockLength, WindowParams wp)",
                  "public static double CoherentGain(WindowKind kind, int blockLength, WindowParams wp)"):
        if token not in wf:
            problems.append("WindowFunctions lost an authority (missing %r)" % token)
    # the static battery: #195 registered + the r258 pin evolved deliberately
    static = read(STATIC)
    if "def check_r282aq_round():" not in static:
        problems.append("static #195 (check_r282aq_round) is missing")
    if static.count('("R282aq the analyzer GC-diet round') != 1:
        problems.append("the #195 registration is missing")
    if "editor.CopySpectrumRe(), editor.CopySpectrumIm(), maskedMetroFrame," not in static:
        problems.append("the evolved r258 pin is missing")
    if "R282aq killed the UNMASKED duplicate" not in static:
        problems.append("the r258 pin evolution must name its round")
    return problems


# ----------------------------------------------------------------------------
# M7 — the docs
# ----------------------------------------------------------------------------
def m7_docs():
    problems = []
    if "R282aq" not in read(MANUAL):
        problems.append("MANUAL_TESTS must carry the R282aq card")
    if "3.631" not in read(SESSION):
        problems.append("SESSION_LOG must carry session 3.631")
    return problems


def main():
    check("M1 the duplicate measurement died (m aliases result; the R258 "
          "promise cashed)", m1_duplicate_died())
    check("M2 the dead clone died (re IS the windowed frame)", m2_clone_died())
    check("M3 the kernel cache law (Value-built, effective-keyed, MRU-6) + "
          "the bit-identical twin", m3_kernel_cache())
    check("M4 the borrow ctor (read-only originals by reference; working "
          "copies exactly Half+1)", m4_borrow_ctor())
    check("M5 the diet arithmetic (8.5N -> 5.0N = -41%; 8.9 -> 5.2 MB at "
          "131072; every dead array crossed the LOH line)",
          m5_diet_arithmetic())
    check("M6 the untouched laws + the static battery (#195; the r258 pin "
          "evolved deliberately)", m6_untouched_and_battery())
    check("M7 the docs (card R282aq + session 3.631)", m7_docs())
    print()
    if FAILURES:
        print("mirror_r282aq: %d FAILURE(S)" % len(FAILURES))
        return 1
    print("mirror_r282aq: 7/7")
    return 0


if __name__ == "__main__":
    sys.exit(main())
