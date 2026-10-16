#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R61 mirror — THE WIRE-EDGES ROUND (S1-07 + S13-07, and the S13-04
DISMISSAL). Written BEFORE any C# edit: the executable spec with the
exact numbers.

  S1-07   The protocol's payload builders cast SILENTLY at the wire
          edge: (ushort)Points, (ushort)Psc, (ushort)Arr,
          (byte)Channel, (uint)TargetHz*1000, (byte)ResolutionBits,
          (ushort)SampleTimeX10. A scheduler one bit past the wire's
          width never hears a refusal — the firmware receives a WRONG
          waveform length and the machine says nothing (the same
          silence class as S13-03). THE LAW: the builder validates
          BEFORE the cast and refuses with the parameter's name;
          in-range bytes stay byte-identical (the goldens are the
          compatibility proof).
  S13-04  DISMISSED at adjudication — both halves are already answered
          in the tree: the 'harmonics above Nyquist are dropped'
          complaint died with the R50/S14-10 ALIAS LAW (a harmonic
          beyond Nyquist folds and is MEASURED at its alias), and the
          'no default interpolation' complaint died with R270 (the UI
          default IS WindowMatched — the window's own lobe). The
          dismissal is proven with numbers here, not with memory.
  S13-07  FftaSession.GetSpectrumRe() and GetSpectrumIm() each run the
          FULL native call and return one array — every both-parts
          consumer paid double; and IsAvailable re-probes on every
          access after a failure (a first-chance exception storm in a
          debugger, per-access DllNotFound scans). THE FIX: the paired
          GetSpectrum(out re, out im) — one call — and a 2-second
          failure-retry window (a newly built DLL is still picked up
          without an app restart; the storm dies).
"""
import math
import numpy as np

FAILS = []


def law(idx, name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("[%s] L%-2d %s%s" % (tag, idx, name, (" -- " + detail) if detail else ""))
    if not ok:
        FAILS.append(idx)


# =====================================================================
# PART 1 — S1-07: THE SILENT TRUNCATIONS AT THE WIRE EDGE
# =====================================================================
def old_cast(v, bits):
    return v & ((1 << bits) - 1)          # the C# (ushort)/(byte) cut, verbatim


# L1: the old wire's silent bytes — what the firmware would have received.
rows = [
    ("Points", 70000, 16, 4464),
    ("Psc", 65536, 16, 0),
    ("Arr", -1, 16, 65535),
    ("Channel", 300, 8, 44),
    ("ResolutionBits", 256, 8, 0),
    ("TargetHz(-1 MHz)*1000 as u32", -1000, 32, 0xFFFFFC18),
]
ok1 = all(old_cast(v, b) == want for _, v, b, want in rows)
law(1, "THE OLD WIRE: 70000 Points silently became 4464, 65536 Psc became 0, "
       "-1 Arr became 65535, 300 Channel became 44, 256 bits became 0",
    ok1, "; ".join("%s=%d->%d" % (n, v, old_cast(v, b)) for n, v, b, _ in rows)
    + " -- the firmware gets a WRONG waveform length and nothing refuses")


# L2: the honest refusal — the new law validates before the cast.
def validate(name, v, lo, hi):
    if not (lo <= v <= hi):
        raise ValueError("%s must be %d..%d, got %d" % (name, lo, hi, v))
    return v


refused = False
try:
    validate("Points", 70000, 0, 65535)
except ValueError as ex:
    refused = "Points must be 0..65535, got 70000" in str(ex)
law(2, "THE HONEST REFUSAL: 70000 Points raises 'Points must be 0..65535, got 70000'",
    refused, "the builder names the parameter and the legal range -- the wire "
    "edge is the last line of defence (the scheduler usually keeps in range; "
    "'usually' is not a law)")

# L3: the bounds are INCLUSIVE and the bytes never move — 0 and the
# wire's max are legal configurations (the goldens stay byte-identical).
ok3 = (validate("Points", 0, 0, 65535) == 0
       and validate("Points", 65535, 0, 65535) == 65535
       and validate("ResolutionBits", 8, 0, 255) == 8
       and validate("SampleTimeX10", 0, 0, 65535) == 0)
law(3, "THE BOUNDS ARE INCLUSIVE: 0 and 65535 (and 255, and 0 tenths) are legal",
    ok3, "a guard that ate the legal edges would change the wire bytes -- "
    "the existing byte-exact goldens are the compatibility proof")

# =====================================================================
# PART 2 — S13-04 DISMISSED: both halves already answered (with numbers)
# =====================================================================
# L4: the alias law — the audit's 'dropped above Nyquist' is stale.
f0 = 49200.0 / 7.0
h7 = 7.0 * f0
f = h7 % 48000.0
if f > 24000.0:
    f = 48000.0 - f
law(4, "THE FOLD LAW (R50/S14-10): the 49.2 kHz 7th on a 48 kS/s run IS the "
       "%.0f Hz bin — measured, never dropped" % f,
    abs(f - 1200.0) < 1e-9,
    "the audit's 'bin < half zeroes them' line predates the alias law -- "
    "THD under-reads no more")

# L5: the scalloping phenomenon the audit named is real.
N = 1024
i = np.arange(N)


def scalloping(win):
    k, d = 100, 0.5
    tone = np.sin(2.0 * np.pi * (k + d) * i / N)
    x = np.abs(np.fft.rfft(tone * win))
    if win[0] == 1.0:
        amp = x[k] * (2.0 / N)                     # rect: cg = 1
    else:
        amp = x[k] * (2.0 / N) / np.mean(win)      # cg-compensated
    return 20.0 * np.log10(amp)


hann = 0.5 - 0.5 * np.cos(2.0 * np.pi * i / N)
s_hann = scalloping(hann)
s_rect = scallobing = scalloping(np.ones(N))
law(5, "THE SCALLOPING IS REAL: Hann k+0.5 reads %.4f dB, rect %.4f dB "
       "(the audit's own numbers)" % (s_hann, s_rect),
    abs(s_hann + 1.4236) < 0.002 and abs(s_rect + 3.9036) < 0.002,
    "the audit's phenomenon -- but it only bites when the estimator is "
    "None/linear, which is no longer the default")

# L6: the window's OWN lobe is the exact correction — the WindowMatched
# premise (R270), proven independently: the lobe gain from PURE WINDOW
# MATH (a direct sum, no signal) equals the FFT-measured bin amplitude,
# and the quotient recovers the true 1.000000 V.
k, d = 100, 0.5
gain = abs(np.sum(hann * np.exp(2j * np.pi * d * i / N))) / (N * np.mean(hann))
tone = np.sin(2.0 * np.pi * (k + d) * i / N)
measured = np.abs(np.fft.rfft(tone * hann))[k] * (2.0 / N) / np.mean(hann)
law(6, "THE WINDOW'S OWN LOBE IS THE CORRECTION: window-math gain %.9f vs "
       "FFT-measured %.9f (agree to %.1e); quotient = %.9f V (the true 1.0)"
       % (gain, measured, abs(gain - measured), measured / gain),
    abs(gain - measured) < 1e-7 and abs(measured / gain - 1.0) < 1e-7,
    "the mirror's first draft claimed exactness at 1e-9 and the number "
    "refused: the ~5e-8 floor is the NEGATIVE-frequency image's Hann skirt "
    "(|W(2k+1-0.5)| ~ 1/201^3 ~ 1e-7 leaking into bin k) -- a real physical "
    "term the pure window sum does not carry; recorded at the measured size")


# =====================================================================
# PART 3 — S13-07: THE PAIRED SPECTRUM + THE RETRY WINDOW
# =====================================================================
# L7: the double native call — a mock session with a call counter.
class MockSession:
    def __init__(self, data):
        self.data = data
        self.calls = 0
        self.allocs = 0

    def _get_spectrum(self):
        self.calls += 1
        self.allocs += 2
        return list(self.data), list(self.data)

    def get_spectrum_re(self):            # the old shape
        re, _ = self._get_spectrum()
        return re

    def get_spectrum_im(self):            # the old shape
        _, im = self._get_spectrum()
        return im

    def get_spectrum_pair(self):          # the new shape
        return self._get_spectrum()


mock = MockSession([3.0, 4.0, 5.0])
old_re = mock.get_spectrum_re()
old_im = mock.get_spectrum_im()
old_calls, old_allocs = mock.calls, mock.allocs
mock2 = MockSession([3.0, 4.0, 5.0])
new_re, new_im = mock2.get_spectrum_pair()
law(7, "THE PAIRED CALL: old Re+Im = %d native calls / %d arrays; the pair = "
       "%d / %d -- and the CONTENT is identical" % (old_calls, old_allocs, mock2.calls, mock2.allocs),
    old_calls == 2 and old_allocs == 4 and mock2.calls == 1 and mock2.allocs == 2
    and old_re == new_re and old_im == new_im,
    "every both-parts consumer paid double; the singles stay as the "
    "documented one-array convenience")

# L8: the 2-second failure-retry window (the injected clock).
class Availability:
    RETRY_S = 2.0

    def __init__(self, dll_present):
        self.dll_present = dll_present
        self.available = None
        self.last_failed_probe = None
        self.probes = 0

    def is_available(self, now):
        if self.available is True:
            return True
        if (self.available is False and self.last_failed_probe is not None
                and now - self.last_failed_probe < self.RETRY_S):
            return False                      # inside the window: NO probe
        self.probes += 1
        if self.dll_present:
            self.available = True
            return True
        self.available = False
        self.last_failed_probe = now
        return False


av = Availability(False)
av.is_available(0.0)                          # the failing probe
probes_after_window = [av.is_available(0.5), av.is_available(1.9)]
probes_in_window = av.probes
av.dll_present = True                         # the DLL gets built at t=2
picked_up = av.is_available(2.5)
law(8, "THE RETRY WINDOW: a failure at t=0 -> t=0.5 and t=1.9 answer false "
       "with ZERO further probes; the DLL built at t=2 is picked up at t=2.5",
    probes_after_window == [False, False] and probes_in_window == 1 and picked_up,
    "the old shape re-probed (and threw first-chance) on EVERY access; a "
    "hard cache would need an app restart -- the window keeps the feature "
    "and kills the storm")

# L9: success caches forever.
cached = av.is_available(1000.0) and av.is_available(2000.0)
law(9, "SUCCESS CACHES FOREVER: no re-probe at t=1000 or t=2000",
    cached and av.probes == 2,
    "probe count stays at 2 (the t=0 failure + the t=2.5 pickup) -- a "
    "working DLL is never probed again")

print()
if FAILS:
    print("RESULT: FAIL (%d law(s): %s)" % (len(FAILS), ",".join(str(f) for f in FAILS)))
    raise SystemExit(1)
print("RESULT: PASS (9 laws)")
