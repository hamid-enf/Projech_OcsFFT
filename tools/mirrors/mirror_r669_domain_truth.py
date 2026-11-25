# -*- coding: utf-8 -*-
"""R669 — B11, SL-21 and B24: three claims made in the wrong domain.

B11. The DAC planner pre-compensates for the calibration trim
(V_cmd = (V_target - offset) / gain) and then encodes V_cmd into 12-bit
codes. Everything after that point describes the COMMAND. But
MinPinVolts/MaxPinVolts were computed from the TARGET, and the summary
printed them, clamped into [0, Vref] for display. So the one operation
that could hide the failure was applied to the one number that could
reveal it: a command the register cannot hold was pulled silently back
inside the range and shown as if the pin had obeyed, beside a clip count
with nothing to explain it. Modelled below: GainTrim 0.90, a full-scale
3.3 V request, pin lands at 2.9693 V - 331 mV low - under a printed
"pin 0.00..3.30 V".

SL-21. The speaker engine's contract said upsampling had "no aliasing
possible". Folding, no; images, yes. Linear interpolation attenuates
the source's spectral images by the triangular kernel, it does not
remove them. Measured here by DFT on the engine's own arithmetic, with
a whole number of cycles so no window is needed: an 8 kS/s 3.5 kHz tone
played at 48 kS/s keeps 0.518 of its amplitude while its image at
4.5 kHz keeps 0.317 - 4.27 dB under the surviving tone, 61 % of it, in
the audio band.

B24. R661 adjudicated the Manchester convention against IEEE 802.3 and
repaired five wave builders. A sixth existed: the Logic Analyzer's own
demo source, which emitted G.E. Thomas polarity, labelled itself
IEEE 802.3, and pinned the convention combo to ieee8023. The menu item
therefore shipped a stream that decoded to the COMPLEMENT of its own
name - 'ENF' came back as 0xBA 0xB1 0xB9 - with no error, because
nothing compared the demo's bytes with the label printed beside them.
"""
import cmath
import io
import math
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
DAC = os.path.join(SRC, "OcsFFT.Core", "Signals", "SignalLabDacPlanner.cs")
SPK = os.path.join(SRC, "OcsFFT.Core", "Audio", "SpeakerEngine.cs")
LAW = os.path.join(SRC, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs")
MAN = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "ManchesterDecoder.cs")
STC = os.path.join(SRC, "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")

PASS, FAIL = [], []


def check(cid, ok, text):
    (PASS if ok else FAIL).append(cid)
    print("[%s] %s %s" % ("PASS" if ok else "FAIL", cid, text))


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as h:
        return h.read()


def code_only(text):
    out, i, n = [], 0, len(text)
    while i < n:
        if text.startswith("//", i):
            j = text.find("\n", i)
            i = n if j < 0 else j
        elif text.startswith("/*", i):
            j = text.find("*/", i)
            i = n if j < 0 else j + 2
        else:
            out.append(text[i])
            i += 1
    return "".join(out)


# =====================================================================
# 1. B11 — the two domains, numerically
# =====================================================================
VREF = 3.3


def plan(targets, gain, offset):
    """The planner's arithmetic: pre-compensate, quantize, clamp, and
    then run the quantized command FORWARD through the pin's model."""
    clipped = 0
    achieved, worst = [], 0.0
    for t in targets:
        cmd = (t - offset) / gain
        code = int(math.floor(cmd / VREF * 4096.0 + 0.5))
        if code < 0:
            code, clipped = 0, clipped + 1
        elif code > 4095:
            code, clipped = 4095, clipped + 1
        pin = (code / 4096.0 * VREF) * gain + offset
        achieved.append(pin)
        worst = max(worst, abs(pin - t))
    return achieved, clipped, worst


# 3.2 V, deliberately NOT full scale: the 12-bit encoder rounds exactly
# Vref to code 4096, which is one past the register, so a full-scale
# request clips under ANY trim and could not isolate the trim's effect.
targets = [0.0, 1.6, 3.2]
ach, clipped, worst = plan(targets, 0.90, 0.0)

check("D01", clipped > 0,
      "GainTrim 0.90 with a 3.2 V request clips the COMMAND (%d point(s)): "
      "3.2 / 0.90 = 3.556 V, which the 0..3.3 V register cannot hold" % clipped)
check("D02", abs(max(ach) - 2.9693) < 1e-3,
      "the requested maximum is 3.200 V and the pin actually reaches %.4f V"
      % max(ach))
check("D03", abs(worst - 0.2307) < 1e-3,
      "the worst error is %.0f mV - the number the old summary could not "
      "show, because it printed the request" % (worst * 1000.0))

# the request on its own fits: the trim alone caused the clip
clipped_no_trim = 0
for t in targets:
    code = int(math.floor(t / VREF * 4096.0 + 0.5))
    if code < 0 or code > 4095:
        clipped_no_trim += 1
check("D04", clipped_no_trim == 0,
      "the same request with an identity trim clips nothing - so the clip is "
      "attributable to the trim, which is what TrimCausedClipping asserts")

# an identity trim must stay within a half LSB
ach_id, clip_id, worst_id = plan(targets, 1.0, 0.0)
check("D05", clip_id == 0 and worst_id <= VREF / 4096.0 + 1e-12,
      "with an identity trim the achieved range matches the request to within "
      "half an LSB (%.3f mV) - the new fields do not invent a discrepancy"
      % (worst_id * 1000.0))

dac = read(DAC)
dac_code = code_only(dac)
check("D06", "public double MinAchievedPinVolts;" in dac_code
      and "public double MaxAchievedPinVolts;" in dac_code,
      "the plan carries the ACHIEVED range as its own field")
check("D07", "public double WorstPinErrorVolts;" in dac_code
      and "public bool TrimCausedClipping;" in dac_code,
      "with the worst error and the attribution beside it")
check("D08", "double cmdQuant = codes[i] / 4096.0 * vrefVolts;" in dac_code,
      "the achieved value starts from the QUANTIZED CODE, not from the "
      "floating command - the code is what the register will hold")
check("D09", "? cmdQuant * dacCal.GainTrim + dacCal.OffsetVolts" in dac_code,
      "and is run FORWARD through the same physical model the "
      "pre-compensation inverted")
check("D10", "double vMinClamped = plan.MinAchievedPinVolts;" in dac_code
      and "double vMaxClamped = plan.MaxAchievedPinVolts;" in dac_code,
      "the summary's pin range IS the achieved range")
check("D11", "Math.Max(0.0, Math.Min(plan.VrefVolts, plan.MinPinVolts))" not in dac_code,
      "the display clamp that hid the overshoot is gone - pinning the "
      "ABSENCE of the operation, not merely the presence of the new one")
check("D12", "TRIM EXCEEDS THE REGISTER" in dac,
      "and the case the old line could not express is named outright")
check("D13", "result.TrimCausedClipping = applyDacTrim && clipped > 0 && clippedWithoutTrim == 0;"
      in dac_code,
      "the attribution is EARNED: it requires that the untrimmed request "
      "would not have clipped")

# =====================================================================
# 2. SL-21 — the images the comment denied
# =====================================================================
def dft_bin(x, k):
    n = len(x)
    acc = 0j
    for i, v in enumerate(x):
        acc += v * cmath.exp(-2j * math.pi * k * i / n)
    return abs(acc) * 2.0 / n


FSRC, FDEV, F0 = 8000.0, 48000.0, 3500.0
L, N = 6, 480                      # 3500 * 480 / 8000 = 210 whole cycles
src = [math.sin(2.0 * math.pi * F0 * i / FSRC) for i in range(N)]
out = []
for m in range(L * N):
    s = m / float(L)
    i0 = int(math.floor(s)) % N
    frac = s - math.floor(s)
    out.append(src[i0] + (src[(i0 + 1) % N] - src[i0]) * frac)

M = len(out)
k_tone = int(round(F0 * M / FDEV))
k_img = int(round((FSRC - F0) * M / FDEV))
a_tone = dft_bin(out, k_tone)
a_img = dft_bin(out, k_img)
supp_db = 20.0 * math.log10(a_tone / a_img)
droop_db = 20.0 * math.log10(a_tone)

check("D14", a_img > 0.25,
      "the 4.5 kHz image survives linear interpolation at amplitude %.4f - "
      "'no aliasing possible' was false" % a_img)
check("D15", 4.0 < supp_db < 4.6,
      "it sits only %.2f dB under the surviving tone (%.0f %% of it), inside "
      "the audio band" % (supp_db, 100.0 * a_img / a_tone))
check("D16", -6.0 < droop_db < -5.4,
      "and the wanted tone is itself %.2f dB down" % droop_db)


def triangle_response(f, ratio):
    """The engine's own formula, reimplemented from the standard
    triangular-kernel transform: the Dirichlet ratio SQUARED."""
    theta = math.pi * f / ratio
    if abs(math.sin(theta)) < 1e-15:
        return 1.0
    h = math.sin(theta * ratio) / (ratio * math.sin(theta))
    return h * h


ht = triangle_response(0.4375, 6.0)
hi = triangle_response(1.0 - 0.4375, 6.0)
formula_supp = 20.0 * math.log10(ht / hi)
formula_droop = 20.0 * math.log10(ht)

check("D17", abs(formula_supp - supp_db) < 0.15,
      "the closed form the engine reports (%.2f dB) agrees with the measured "
      "DFT (%.2f dB) - the number is not a guess" % (formula_supp, supp_db))
check("D18", abs(formula_droop - droop_db) < 0.15,
      "and so does the droop (%.2f vs %.2f dB)" % (formula_droop, droop_db))
check("D19", abs(20.0 * math.log10(math.sqrt(ht) / math.sqrt(hi)) - supp_db) > 1.5,
      "taking a square root first would report %.2f dB - half the truth; the "
      "kernel transform IS the Dirichlet ratio squared"
      % (20.0 * math.log10(math.sqrt(ht) / math.sqrt(hi))))

spk = read(SPK)
spk_code = code_only(spk)
check("D20", "linear interpolation up (no aliasing possible)." not in spk,
      "the contract line no longer CLAIMS it (the phrase survives only "
      "inside the note recording that it was struck - a repair must leave "
      "its own evidence, so the needle pins the claim, not the word)")
check("D21", "public double ImageSuppressionDb" in spk_code
      and "public double PassbandDroopDb" in spk_code,
      "the engine reports both numbers")
check("D22", "return 20.0 * Math.Log10(ht / hi);" in spk_code
      and "return 20.0 * Math.Log10(h);" in spk_code,
      "without the spurious square root")
check("D23", "_ratio > 1.0 ? ImageSuppressionForRatio(_ratio) : 0.0" in spk_code,
      "and zero on the paths that do not interpolate - the FIR path is "
      "genuinely band-limited and must not be slandered")
check("D24", "SpeakerImagingNote" in read(os.path.join(
    SRC, "OcsFFT.App", "Views", "SignalLabWindow.xaml.cs")),
      "the Signal Lab status line that already admitted to resampling now "
      "names its cost")

# =====================================================================
# 3. B24 — the sixth wave builder
# =====================================================================
law = read(LAW)
law_code = code_only(law)

check("D25", "int lo = bit == 0 ? 1 : 0;" in law_code
      and "int hi = bit == 0 ? 0 : 1;" in law_code,
      "the demo builder emits a 0 as HIGH-then-LOW - IEEE 802.3")
check("D26", "int lo = bit == 0 ? 0 : 1;" not in law_code,
      "and the Thomas form is gone from it")

man = read(MAN)
man_code = code_only(man)
check("D27", "802.3: 0 = falling, 1 = rising" in man,
      "the decoder's own help string states the same convention")
check("D28", 'if (convention == "ieee8023")' in man_code
      and "bit = rising == 1 ? 1 : 0;" in man_code,
      "and the engine decodes a rising mid-bit as 1 under ieee8023")


def manchester_bits(value, bits=8):
    """The repaired generator, as the product now writes it."""
    levels = []
    for k in range(bits - 1, -1, -1):
        b = (value >> k) & 1
        lo = 1 if b == 0 else 0
        hi = 0 if b == 0 else 1
        levels.append((lo, hi))
    return levels


def decode_ieee(levels):
    """The decoder's rule: the mid-bit transition direction is the data,
    rising == 1."""
    out = 0
    for lo, hi in levels:
        out = (out << 1) | (1 if hi > lo else 0)
    return out


for cid, value in (("D29", 0x45), ("D30", 0x4E), ("D31", 0x46)):
    got = decode_ieee(manchester_bits(value))
    check(cid, got == value,
          "'%s' (0x%02X) round-trips through the repaired generator and the "
          "decoder's rule" % (chr(value), value))

# the control that proves the fix is not symmetric: the OLD generator
old_decoded = []
for value in (0x45, 0x4E, 0x46):
    levels = []
    for k in range(7, -1, -1):
        b = (value >> k) & 1
        lo = 0 if b == 0 else 1
        hi = 1 if b == 0 else 0
        levels.append((lo, hi))
    old_decoded.append(decode_ieee(levels))

check("D32", old_decoded == [0xBA, 0xB1, 0xB9],
      "the pre-R669 generator decoded to 0x%02X 0x%02X 0x%02X - the exact "
      "complement of 'ENF', silently, under a label that said IEEE 802.3"
      % tuple(old_decoded))

stc = read(STC)
check("D33", "IEEE 802.3: 0 = FALLING" in stc,
      "the self-test's own comment carries the adjudicated wording")
check("D34", "IEEE 802.3 (0 = falling mid-bit)" in stc,
      "and so does the round-trip case's name")
check("D35", "0 = rising mid-bit" not in law and "0 = rising;" not in stc,
      "no file still states the pre-R661 definition - a convention is wrong "
      "in every copy or in none")

print()
print("-" * 72)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
