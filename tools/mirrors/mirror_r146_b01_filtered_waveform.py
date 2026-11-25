# -*- coding: utf-8 -*-
# mirror_r146_b01_filtered_waveform.py — R146 (R282.247), Report V3
# B-01: after ANY spectrum edit, TotalRms/DcOffset were computed on
# the WINDOWED frame (the edited IFFT lives in the windowed domain),
# so the readings jumped by the window's own scaling (Hann: RMS
# x0.61, DC x0.5) the moment IsModified flipped — even for a 0.999
# gain on one distant bin. (RenderEdited's own comment documented
# the jump: "RMS 0.7081 for the demo, not the windowed frame's
# 0.4336; once edited, the edited IFFT frame (as documented)".)
#
# THE FIX (adjudicated in-tree): every edit the editor can express
# is a per-bin complex gain (ApplyMask, ScaleBin, RotateBin), so
# the effective transfer G = Edited/Original is well defined
# (exact-zero originals cannot gain energy under multiplicative
# edits and take gain 1). SpectrumEditor.ToFilteredWaveform(raw)
# applies G to the UN-windowed transform of the raw block and
# inverts: the filtered signal in the raw domain, exact by
# construction. Both metrology sites (the worker's masked path
# and RenderEdited) feed it to MeasureFromSpectrum; the windowed
# ToWaveform stays for the compensated DISPLAY reconstruction.
import math, sys
from pathlib import Path
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
ED = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Fft/SpectrumEditor.cs").read_text(encoding="utf-8-sig")
WIN = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs").read_text(encoding="utf-8-sig")
SA = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Fft/SpectrumAnalyzer.cs").read_text(encoding="utf-8-sig")
ST = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs").read_text(encoding="utf-8-sig")

passed = failed = 0
def check(name, cond, detail=""):
    global passed, failed
    if cond: passed += 1; print(f"PASS {name}")
    else:    failed += 1; print(f"FAIL {name}  {detail}")
def section(name, fn):
    print(f"-- {name}")
    try: fn()
    except Exception as e: check(f"SECTION {name} raised", False, repr(e))

def dc_rms(x):
    return float(np.mean(x)), float(np.sqrt(np.mean(np.square(x))))

class Editor:
    """Faithful numpy twin of SpectrumEditor's arithmetic."""
    def __init__(self, windowed_spectrum_half):
        self.orig = windowed_spectrum_half.copy()
        self.spec = windowed_spectrum_half.copy()
    def apply_mask(self, g): self.spec = self.spec * g
    def scale_bin(self, k, g): self.spec[k] *= g
    def rotate_bin(self, k, ph): self.spec[k] *= np.exp(1j * ph)
    @staticmethod
    def _waveform_from(half_spec, n):
        h = half_spec.copy()
        h[0] = h[0].real; h[n // 2] = h[n // 2].real
        full = np.empty(n, complex)
        full[: n // 2 + 1] = h
        full[n // 2 + 1:] = np.conj(h[1: n // 2][::-1])
        return np.fft.ifft(full).real * 1.0  # FftEngine.Inverse: 1/N included in numpy ifft
    def to_waveform(self, n): return self._waveform_from(self.spec, n)
    def to_filtered_waveform(self, raw, n):
        X = np.fft.fft(raw)[: n // 2 + 1]
        den = (self.orig.real ** 2 + self.orig.imag ** 2)
        G = np.where(den > 0, self.spec / np.where(den > 0, self.orig, 1.0), 1.0 + 0j)
        return self._waveform_from(X * G, n)

N = 4096
def hann(n): return 0.5 - 0.5 * np.cos(2 * np.pi * np.arange(n) / n)

def make(tone_bin=128, dc=0.7, amp=1.0):
    i = np.arange(N)
    x = dc + amp * np.sin(2 * np.pi * tone_bin * i / N)
    spec = np.fft.fft(x * hann(N))[: N // 2 + 1]
    return x, Editor(spec)

def t_report_acceptance():
    x, ed = make()
    g = np.ones(N // 2 + 1); g[1500] = 0.999   # one distant bin, 0.999 (the report's case)
    ed.apply_mask(g)
    dc_old, rms_old = dc_rms(ed.to_waveform(N))
    dc_new, rms_new = dc_rms(ed.to_filtered_waveform(x, N))
    true_rms = math.sqrt(0.7071067811865476 ** 2 + 0.7 ** 2)
    check("OLD path (windowed IFFT): the jump is real — DC halves, RMS reads ~x0.61",
          abs(dc_old - 0.35) < 0.02 and rms_old < 0.75 * true_rms,
          f"dc={dc_old:.4f} rms={rms_old:.4f} true={true_rms:.4f}")
    check("NEW path: RMS within 0.5% of truth after a 0.999 distant-bin edit (report acceptance)",
          abs(rms_new - true_rms) / true_rms < 0.005, f"rms={rms_new:.5f} true={true_rms:.5f}")
    check("NEW path: DC within 0.5% of truth", abs(dc_new - 0.7) / 0.7 < 0.005, f"dc={dc_new:.5f}")

def t_identity_and_transfer():
    x, ed = make()
    y = ed.to_filtered_waveform(x, N)
    check("unmodified editor: the filtered waveform IS the raw block (fp-clean)",
          float(np.max(np.abs(y - x))) < 1e-12, f"maxerr={np.max(np.abs(y-x)):.3g}")
    # kill the tone bin entirely (gain 0 over the Hann mainlobe, bins 126..130)
    x, ed = make()
    g = np.ones(N // 2 + 1); g[126:131] = 0.0
    ed.apply_mask(g)
    dc_new, rms_new = dc_rms(ed.to_filtered_waveform(x, N))
    check("tone killed through the transfer: RMS collapses to |DC| (the edit is real, not cosmetic)",
          abs(rms_new - 0.7) < 0.01 and abs(dc_new - 0.7) < 0.005,
          f"rms={rms_new:.4f} dc={dc_new:.4f}")
    # rotate the tone bin by 90 degrees: RMS/DC invariant
    x, ed = make()
    ed.rotate_bin(128, math.pi / 2)
    dc_new, rms_new = dc_rms(ed.to_filtered_waveform(x, N))
    true_rms = math.sqrt(0.5 + 0.49)
    check("RotateBin rides the same transfer: RMS/DC invariant to 0.5%",
          abs(rms_new - true_rms) / true_rms < 0.005 and abs(dc_new - 0.7) < 0.004,
          f"rms={rms_new:.5f} dc={dc_new:.5f}")

def t_noncentered():
    i = np.arange(N)
    x = 0.7 + np.sin(2 * np.pi * 128.3 * i / N)   # leaking tone
    spec = np.fft.fft(x * hann(N))[: N // 2 + 1]
    ed = Editor(spec)
    g = np.ones(N // 2 + 1); g[1500] = 0.999
    ed.apply_mask(g)
    _, rms_old = dc_rms(ed.to_waveform(N))
    _, rms_new = dc_rms(ed.to_filtered_waveform(x, N))
    _, rms_raw = dc_rms(x)
    check("leaking tone: NEW tracks the raw RMS (<1%), OLD is still off by the window (>20%)",
          abs(rms_new - rms_raw) / rms_raw < 0.01 and abs(rms_old - rms_raw) / rms_raw > 0.20,
          f"raw={rms_raw:.4f} new={rms_new:.4f} old={rms_old:.4f}")

def t_source_laws():
    check("SpectrumEditor.ToFilteredWaveform exists, deriving the transfer Edited/Original",
          "public double[] ToFilteredWaveform(double[] rawBlock)" in ED
          and "FftEngine.Forward(re, im);" in ED)
    check("both metrology sites feed the filtered waveform (worker masked + RenderEdited)",
          WIN.count("ToFilteredWaveform(") >= 2)
    check("MeasureFromSpectrum's doc names the raw-domain law (never the windowed frame)",
          "never the windowed" in SA and "ToFilteredWaveform" in SA)
    check("RenderEdited's stale '(as documented)' jump confession is gone",
          "(as documented)" not in WIN.split("private void RenderEdited()")[1].split("}")[0]
          if "private void RenderEdited()" in WIN else False)
    check("the bench carries the R146 cards", "R146/B-01" in ST)

for name, fn in [("report acceptance fixture", t_report_acceptance),
                 ("identity + the transfer is real", t_identity_and_transfer),
                 ("non-centered tone", t_noncentered),
                 ("source laws", t_source_laws)]:
    section(name, fn)

print(f"TOTAL {passed} passed, {failed} failed")
print("R146 MIRROR: ALL PASS" if failed == 0 else "R146 MIRROR: FAULT")
sys.exit(0 if failed == 0 else 1)
