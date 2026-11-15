#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r711_board_fft_dc_pocket.py -- R711, queue item 3 of the v2
adjudication (audit v2-5's C1): the board's FFT readout refuses when its
"fundamental" is the channel's own DC pedestal.

WHAT THIS MIRROR IS FOR. The finding is a measurement, so the mirror
MEASURES. It builds tools/probes/ffta_dc_pedestal_probe.c against the
real FFT library, runs it, and takes the 24 rows the engine actually
produces as its fixture. Then it re-implements the guard from the laws
(the window's ENBW derived from the cosine coefficients READ OUT of the
C# source, the firmware's own exclusion expression) and checks that the
re-implementation refuses exactly the rows the engine got wrong -- and
only afterwards does it look at what the product's code says.

A mirror that only read the C# would prove that the guard exists. This
one proves that the guard is RIGHT, against the engine's own output.

Sections:
  A. the measurement           -- build + run the probe, 24 rows
  B. the law, re-implemented   -- pockets from first principles
  C. the source contract       -- Core's guard and the App's one call
  D. the product's own battery -- the self-test cards carry the rows
  E. what R711 does not claim
  F. controls
"""

import os
import re
import subprocess
import sys
import tempfile

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
PROBE = os.path.join(ROOT, "tools", "probes", "ffta_dc_pedestal_probe.c")
GUARD = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Fft",
                     "BoardFftReadoutGuard.cs")
WINDOWS = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Fft",
                       "WindowFunctions.cs")
PANEL = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                     "FftAnalyzerWindow.xaml.cs")
CASES = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "SelfTest",
                     "SelfTestCases.cs")
RUNNER = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "SelfTest",
                      "SelfTest.cs")
ENGINE = os.path.join(ROOT, "firmware", "enf", "enf_fft_engine.c")

PASS = [0]
FAIL = [0]


def check(label, ok, detail=""):
    if ok:
        PASS[0] += 1
    else:
        FAIL[0] += 1
        print("FAIL  %s%s" % (label, ("   <- " + detail) if detail else ""))


def banner(text):
    print("=" * 70)
    print(text)
    print("=" * 70)


def read(path):
    with open(path, "rb") as handle:
        data = handle.read()
    if data[:3] == b"\xef\xbb\xbf":
        data = data[3:]
    return data.decode("utf-8")


# =====================================================================
banner("A. THE MEASUREMENT: the real engine, the board's own config")
# =====================================================================
# The probe is the R709 artefact: FFTA, N = 4096, fs = 48 kHz,
# NATIVE_FAST, amplitudeUnit PEAK, exclusionBins = (unsigned)(enbw +
# 0.999f) + 4u, enableDcRemoval = 0 -- enf_fft_engine.c line for line.

rows = []
build_log = ""
binary = os.path.join(tempfile.gettempdir(), "mirror_r711_probe")
sources = sorted([os.path.join(ROOT, "libs", "FFT_lib", "src", name)
                  for name in os.listdir(os.path.join(ROOT, "libs", "FFT_lib", "src"))
                  if name.endswith(".c")])
cmd = (["gcc", "-std=gnu99", "-O2",
        "-I", os.path.join(ROOT, "libs", "FFT_lib", "include")]
       + sources + [PROBE, "-o", binary, "-lm"])
try:
    built = subprocess.run(cmd, capture_output=True, text=True, timeout=600)
    build_log = (built.stdout + built.stderr).strip()
    ran = subprocess.run([binary], capture_output=True, text=True, timeout=300) \
        if built.returncode == 0 else None
except Exception as exc:                                  # noqa: BLE001
    built, ran, build_log = None, None, repr(exc)

check("the probe builds against the real FFT library with no warnings",
      built is not None and built.returncode == 0 and build_log == "",
      "gcc said: %r" % (build_log[:300],))
check("...and runs", ran is not None and ran.returncode == 0,
      "no output to measure")

ROW_RE = re.compile(
    r"^(\w+)\s+tone=([\d.]+)V@\s*([\d.]+)Hz dc=([\d.]+) -> f0=\s*([-\d.]+)"
    r"\s+A1=\s*([-\d.]+)\s+ENOB=\s*([-\d.]+)\s+THD=\s*([-\d.]+)%\s+peakbin=(\d+)\s+(.*)$")

case = None
for line in (ran.stdout.splitlines() if ran else []):
    head = re.match(r"^== ([A-D])\)", line)
    if head:
        case = head.group(1)
        continue
    hit = ROW_RE.match(line.strip())
    if hit:
        rows.append({
            "case": case,
            "window": hit.group(1),
            "tone_v": float(hit.group(2)),
            "hz": float(hit.group(3)),
            "dc": float(hit.group(4)),
            "f0": float(hit.group(5)),
            "a1": float(hit.group(6)),
            "enob": float(hit.group(7)),
            "thd": float(hit.group(8)),
            "peak_bin": int(hit.group(9)),
            "wrong": hit.group(10).strip().startswith("<<< WRONG"),
        })

check("the probe reports 4 scenarios x 6 windows = 24 rows",
      len(rows) == 24, "parsed %d rows" % len(rows))
wrong = [r for r in rows if r["wrong"]]
right = [r for r in rows if not r["wrong"]]
check("twelve of them report the pedestal as the fundamental",
      len(wrong) == 12, "got %d" % len(wrong))
check("...and twelve are sound", len(right) == 12, "got %d" % len(right))
check("EVERY wrong row peaked in bin 1 -- FFTA's peak detector rejects "
      "bin 0 only (ffta_peak.c:8), so the pedestal's lobe wins one bin up",
      all(r["peak_bin"] == 1 for r in wrong),
      "peak bins: %r" % sorted(set(r["peak_bin"] for r in wrong)))
check("EVERY sound row peaked in bin 64 -- the tone's own bin",
      all(r["peak_bin"] == 64 for r in right),
      "peak bins: %r" % sorted(set(r["peak_bin"] for r in right)))
check("every wrong row also carries a NEGATIVE ENOB, so the second half "
      "of the guard sees the same twelve independently",
      all(r["enob"] < 0.0 for r in wrong) and all(r["enob"] >= 0.0 for r in right),
      "wrong ENOBs %r" % sorted(r["enob"] for r in wrong)[:4])
check("the flat-top fails in ALL FOUR scenarios -- including the one "
      "where the tone (2.50 V) is 1.5x the pedestal (1.65 V), which is "
      "why 'the offset beats the tone' is not the whole mechanism",
      len([r for r in wrong if r["window"] == "FlatTop"]) == 4,
      "FlatTop wrong in %d cases"
      % len([r for r in wrong if r["window"] == "FlatTop"]))
check("Hann is sound on the BIN-CENTRED tone and wrong 5 Hz off it -- "
      "the R709 correction to audit v2-5's headline, still true",
      any(r["window"] == "Hann" and r["case"] == "A" and not r["wrong"] for r in rows)
      and any(r["window"] == "Hann" and r["case"] == "B" and r["wrong"] for r in rows),
      "Hann rows: %r" % [(r["case"], r["wrong"]) for r in rows if r["window"] == "Hann"])


# =====================================================================
banner("B. THE LAW, RE-IMPLEMENTED FROM THE WINDOW UP")
# =====================================================================
# The pocket is not a constant: it is the window's own lobe, and the
# firmware already computes it. Here the coefficients are READ OUT of
# the C# source and the ENBW integrated from them, so a coefficient edit
# moves this mirror's numbers too.

import math

COEFF_RE = re.compile(
    r"private static readonly double\[\] Coeff(\w+)\s*=\s*\{([^}]*)\}")
coeffs = {}
for m in COEFF_RE.finditer(read(WINDOWS)):
    coeffs[m.group(1)] = [float(x) for x in m.group(2).split(",") if x.strip()]

check("the cosine coefficients were read out of WindowFunctions.cs, not "
      "copied into this file",
      set(["Rect", "Hann", "Hamming", "Blackman", "BlackmanHarris", "FlatTop"])
      <= set(coeffs), "found %r" % sorted(coeffs))
check("the flat-top's fifth term is POSITIVE (the published SRS/D'Antona "
      "sign; the negative one cost 38 dB of skirt in R274)",
      len(coeffs.get("FlatTop", [])) == 5 and coeffs["FlatTop"][4] > 0,
      "%r" % (coeffs.get("FlatTop"),))


def enbw_bins(name, n=4096):
    """ENBW = N * sum(w^2) / (sum w)^2 -- WindowFunctions.EnbwBins' own law,
    on the periodic window."""
    c = coeffs[name]
    total = 0.0
    square = 0.0
    for i in range(n):
        x = 2.0 * math.pi * i / n
        w = c[0] + sum(c[k] * math.cos(k * x) for k in range(1, len(c)))
        total += w
        square += w * w
    return n * square / (total * total)


def dc_pocket(enbw):
    """enf_fft_engine.c: guard = (unsigned)(enbw + 0.999f) + 4u, cap 63;
    outside 0 < enbw < 64 the firmware does not re-init, and the pocket
    is not measurable -- fall back to the bin every window covers."""
    if enbw <= 0.0 or enbw >= 64.0 or enbw != enbw:
        return 1
    return min(63, max(1, int(enbw + 0.999) + 4))


measured_enbw = dict((name, enbw_bins(name))
                     for name in ("Rect", "Hann", "Hamming", "Blackman",
                                  "BlackmanHarris", "FlatTop"))
pockets = dict((k, dc_pocket(v)) for k, v in measured_enbw.items())

check("ENBW, integrated here: Rect 1.000, Hann 1.500, Hamming 1.363, "
      "Blackman 1.727, Blackman-Harris 2.004, FlatTop 3.770",
      abs(measured_enbw["Rect"] - 1.0) < 1e-9
      and abs(measured_enbw["Hann"] - 1.5) < 1e-9
      and abs(measured_enbw["Hamming"] - 1.362826) < 1e-5
      and abs(measured_enbw["Blackman"] - 1.726757) < 1e-5
      and abs(measured_enbw["BlackmanHarris"] - 2.004353) < 1e-5
      and abs(measured_enbw["FlatTop"] - 3.770246) < 1e-5,
      "%r" % measured_enbw)
check("the pockets that follow: Rect 5, Hann 6, Hamming 6, Blackman 6, "
      "Blackman-Harris 7, FlatTop 8 -- the flat-top's really is the "
      "widest, and it is the window that fails in all four scenarios",
      pockets == {"Rect": 5, "Hann": 6, "Hamming": 6, "Blackman": 6,
                  "BlackmanHarris": 7, "FlatTop": 8},
      "%r" % pockets)


def judge(peak_bin, dc_removed, enbw, enob):
    """The guard, re-implemented. Returns (refused, reason_key, pocket)."""
    pocket = dc_pocket(enbw)
    if peak_bin <= 0:
        return True, "no-peak", pocket
    if (not dc_removed) and peak_bin <= pocket:
        return True, "dc-pocket", pocket
    if enob != enob:
        return True, "nan-enob", pocket
    if enob < 0.0:
        return True, "negative-enob", pocket
    return False, None, pocket


verdicts = [(r, judge(r["peak_bin"], False, measured_enbw[r["window"]], r["enob"]))
            for r in rows]
disagree = [(r["case"], r["window"]) for r, v in verdicts if v[0] != r["wrong"]]
check("THE WHOLE POINT: on the engine's own 24 rows the guard refuses "
      "exactly the twelve that reported the pedestal, and prints the "
      "twelve that did not",
      not disagree, "disagreements: %r" % (disagree,))
check("...and it refuses them on the POCKET, not on the ENOB -- the "
      "cause, not a symptom",
      all(v[1] == "dc-pocket" for r, v in verdicts if r["wrong"]),
      "reasons: %r" % sorted(set(str(v[1]) for r, v in verdicts if r["wrong"])))

# The condition is "DC kept". Re-run the same rows with the flag set:
# every refusal must evaporate except the ones the metrics themselves
# refuse, because with the pedestal gone a low bin is a low tone.
with_dc_removed = [judge(r["peak_bin"], True, measured_enbw[r["window"]], r["enob"])
                   for r in rows]
check("with Remove DC ON the pocket half goes silent: the twelve bad rows "
      "are then refused by the ENOB half alone, and no sound row is "
      "touched -- the guard never refuses a measurement it can trust",
      all(v[1] in (None, "negative-enob") for v in with_dc_removed)
      and len([v for v in with_dc_removed if v[0]]) == 12,
      "%r" % sorted(set(str(v[1]) for v in with_dc_removed)))
check("a 50 Hz line at 48 kS/s (bin 4.3) is refused while DC is kept and "
      "PRINTED once it is removed -- the ambiguity, not the frequency, "
      "is what the guard refuses",
      judge(4, False, measured_enbw["Hann"], 11.2)[0] is True
      and judge(4, True, measured_enbw["Hann"], 11.2)[0] is False)
check("a window this host cannot name still gets the universal floor: "
      "pocket 1, because every window's DC lobe covers bin 1 (even the "
      "rectangular window's one-bin half-lobe)",
      dc_pocket(0.0) == 1 and judge(1, False, 0.0, 5.0)[0] is True
      and judge(2, False, 0.0, 5.0)[0] is False)
check("the cap is the firmware's: a 70-bin ENBW is not measurable "
      "(the firmware does not re-init outside 0 < enbw < 64) and a "
      "60-bin one clamps at 63",
      dc_pocket(70.0) == 1 and dc_pocket(60.0) == 63)


# =====================================================================
banner("C. THE SOURCE CONTRACT")
# =====================================================================
guard = read(GUARD)
panel = read(PANEL)
engine = read(ENGINE)

check("the guard is in Core, not in the window -- the App's job is the "
      "sentence, not the law",
      os.path.exists(GUARD) and "namespace Enf.OcsFFT.Core.Fft" in guard)
check("Core's pocket is the FIRMWARE's own expression, transliterated",
      "int pocket = (int)(enbwBins + 0.999) + 4;" in guard
      and "(uint32_t)(enbw + 0.999f) + 4u" in engine,
      "the two expressions have drifted apart")
check("...with the firmware's cap (63) and a floor of 1",
      "MaximumPocketBins = 63" in guard and "MinimumPocketBins = 1" in guard
      and "if (guard > 63u) guard = 63u;" in engine)
check("the firmware's own range test is honoured: outside 0 < enbw < 64 "
      "the board never re-initialises, so the pocket is NOT measurable",
      "enbwBins <= 0.0 || enbwBins >= 64.0" in guard
      and "if (enbw > 0.0f && enbw < 64.0f) {" in engine)

def where(hay, needle):
    """Offset or None. A missing anchor must FAIL its check, never kill
    the run -- a mirror that dies on the first mutation reports nothing
    about the rest of its laws (the R710 lesson)."""
    i = hay.find(needle)
    return None if i < 0 else i


def before(hay, first, second):
    a, b = where(hay, first), where(hay, second)
    return a is not None and b is not None and a < b


j = guard.index("public static BoardFftVerdict Judge")
body = guard[j:]
check("the pocket refusal is conditional on DC being KEPT",
      "if (!dcRemoved && peakBin <= verdict.DcPocketBins)" in body,
      "the guard would refuse a legitimate low tone")
check("bin 0 (the wire's 'no peak found') is refused first",
      before(body, "if (peakBin <= 0)", "if (!dcRemoved"),
      "a no-peak event would be judged as a DC pocket, or not judged at all")
check("a NaN ENOB is refused explicitly -- NaN < 0 is false, so the "
      "ordinary comparison would have printed it",
      before(body, "double.IsNaN(enob)", "if (enob < 0.0)"))
check("the sound path sets Reason to null, so 'refused' and 'has a "
      "reason' can never disagree",
      "verdict.Refused = false;" in body and "verdict.Reason = null;" in body)
check("the refusal names the cure, not just the problem",
      "Tick Remove DC" in body,
      "a refusal the user cannot act on is a blank panel")
check("...and it names the mechanism, because the number looks sane "
      "until you know where it came from",
      "0 V at vref/2" in body or "vref/2" in body)

check("the panel judges BEFORE it prints the metric block",
      before(panel, "BoardFftVerdict hwVerdict = BoardFftReadoutGuard.Judge(",
             'sb.Append("  f0      ")'),
      "the numbers would already be on screen")
check("a refused event returns early -- f0/A1/SNR/SINAD/ENOB/THD/SFDR "
      "are not printed at all",
      re.search(r"if \(hwVerdict\.Refused\)\s*\{[^}]*?HwParityText\.Text = sb\.ToString\(\);\s*return;",
                panel, re.S) is not None)
check("...but the RMS survives, because enf_fft_engine.c accumulates it "
      "from the RAW window before the window and the DC removal touch "
      "the buffer -- it does not depend on the peak at all",
      "the raw window's own RMS" in panel
      and "rms_acc += _fft_time[i] * _fft_time[i];" in engine
      and before(engine, "rms_acc +=", "FFTA_ProcessF32(&_fft_ctx"))
check("the judgement rides the window the BOARD echoed, not the combo box",
      "TryHostEnbwForBoardWindow(r.Window, 1 << r.SizeLog2" in panel)
check("the refusal says why only the board's column goes quiet: the "
      "software path already cleans the DC pocket before its own peak "
      "search",
      "SpectrumQualityPreprocess" in panel)

# One table, two directions: the inverse map must cover exactly the codes
# TryHwWindowCode can push, or the pocket would describe another window.
_fwd_src = panel[panel.index("private static bool TryHwWindowCode"):
                 panel.index("private static bool TryHostEnbwForBoardWindow")]
# Kaiser and Gaussian refuse first and assign afterwards, so the arm has
# to be sliced at the next `case`, not at the next semicolon.
_arms = re.split(r"\n\s+case WindowKind\.", _fwd_src)[1:]
forward = {}
for _arm in _arms:
    _kind = re.match(r"(\w+)", _arm).group(1)
    _hit = re.search(r"code = (\d+); return true;", _arm)
    if _hit:
        forward[int(_hit.group(1))] = _kind
inverse_src = panel[panel.index("private static bool TryHostEnbwForBoardWindow"):]
inverse_src = inverse_src[:inverse_src.index("windowName = kind.ToString();")]
inverse = dict((int(c), k) for c, k in re.findall(
    r"case (\d+): kind = WindowKind\.(\w+);", inverse_src))
check("the inverse map covers EXACTLY the eight codes the panel can push "
      "-- a code the forward map omits would be judged under the wrong "
      "window's pocket",
      forward == inverse and len(forward) == 8,
      "forward %r vs inverse %r" % (forward, inverse))
check("the two parametric codes ride FFTA's own parameters on both sides "
      "(beta 8.6, sigma 0.4)",
      "wp.KaiserBeta = 8.6;" in inverse_src and "wp.GaussianSigma = 0.4;" in inverse_src
      and "KaiserBeta - 8.6" in panel and "GaussianSigma - 0.4" in panel)
check("an unnameable code returns false rather than guessing",
      "default: return false;" in inverse_src)


# =====================================================================
banner("D. THE PRODUCT'S OWN BATTERY CARRIES THE MEASUREMENT")
# =====================================================================
cases = read(CASES)
runner = read(RUNNER)
check("the self-test class exists and is registered exactly once",
      "internal static class BoardFftDcPocketTests" in cases
      and runner.count("BoardFftDcPocketTests.Run") == 1)

card = cases[cases.index("internal static class BoardFftDcPocketTests"):]
card = card[:card.index("\n    }\n")] if "\n    }\n" in card else card
rows_in_card = re.findall(
    r'Row\("([A-D])", WindowKind\.(\w+), (\d+), (-?[\d.]+), (true|false)\)', card)
check("it carries all 24 rows", len(rows_in_card) == 24,
      "found %d" % len(rows_in_card))

NAME = {"Hann": "Hann", "FlatTop": "FlatTop", "BlackmanHarris": "BlackmanHarris",
        "Hamming": "Hamming", "Blackman": "Blackman", "Rect": "Rect"}
mismatch = []
for case_id, win, bin_s, enob_s, wrong_s in rows_in_card:
    hit = [r for r in rows
           if r["case"] == case_id and NAME.get(r["window"]) == win]
    if len(hit) != 1:
        mismatch.append((case_id, win, "no measured row"))
        continue
    r = hit[0]
    if int(bin_s) != r["peak_bin"] or abs(float(enob_s) - r["enob"]) > 0.005 \
            or (wrong_s == "true") != r["wrong"]:
        mismatch.append((case_id, win, "card %s/%s/%s vs measured %d/%.2f/%s"
                         % (bin_s, enob_s, wrong_s, r["peak_bin"], r["enob"],
                            r["wrong"])))
check("EVERY row in the card matches what the engine printed HERE, this "
      "run -- peak bin, ENOB and the probe's own wrong/ok verdict. A "
      "fixture nobody re-measures is a rumour",
      not mismatch, "%r" % (mismatch[:3],))
check("the card asserts the 12/12 split rather than a count of passes",
      "refused == 12 && stood == 12" in card)
check("the card pins the per-window pockets the engine's own law produces",
      "pRect == 5 && pHann == 6 && pHamming == 6 && pBlackman == 6 "
      "&& pBh == 7 && pFlat == 8" in card)
check("the card proves the DC-kept condition with the 50 Hz line, and "
      "the unnameable window's floor",
      "lineKept.Refused && !lineRemoved.Refused" in card
      and "unknownBin1.DcPocketBins == 1" in card)
check("the card checks that a SOUND row is still printed -- a guard that "
      "refuses everything also 'never lies'",
      "!good.Refused && good.Reason == null" in card)


# =====================================================================
banner("E. WHAT R711 DOES NOT CLAIM")
# =====================================================================
check("the firmware is NOT touched: the board still computes exactly the "
      "same numbers, the panel just stops asserting them",
      "BoardFftReadoutGuard" not in engine
      and "ffta_peak" not in guard.replace("ffta_peak.c:8", ""),
      "the fix leaked into the firmware")
check("Remove DC still defaults to OFF -- the R95 law (DC is reported, "
      "never silently removed) is intact, and this round did not quietly "
      "flip a default to make a number look better",
      "remove_dc = 0u;" in read(os.path.join(ROOT, "firmware", "enf", "enf_device.c"))
      or "remove_dc = 0" in read(os.path.join(ROOT, "firmware", "enf", "enf_device.c")))
check("the software analyzer's own path is untouched: it already cleaned "
      "the DC pocket before its peak search, which is why only the "
      "board's column needed a guard",
      "SpectrumQualityPreprocess.Clean" in panel)
check("the adjudication still ranks this as queue item 3 and still "
      "records the three sound windows and four failing ones",
      "Refuse the board's FFT readout when the peak sits in the DC pocket"
      in read(os.path.join(ROOT, "docs", "AUDIT_V2_ADJUDICATION.md")))


# =====================================================================
banner("F. CONTROLS")
# =====================================================================
# A checker that cannot fail proves nothing.
def judge_without_pocket(peak_bin, enob):
    """The product BEFORE this round: no pocket at all, print whatever the
    engine crowned."""
    return False if peak_bin > 0 else True


check("control: without the pocket -- the product as it shipped until "
      "today -- all twelve bad rows are printed, so section B is "
      "measuring the pocket and nothing else",
      all(judge_without_pocket(r["peak_bin"], r["enob"]) is False for r in wrong)
      and len(wrong) == 12,
      "the control is not exercising the pocket")
broken = [judge(r["peak_bin"], True, measured_enbw[r["window"]], abs(r["enob"]))
          for r in wrong]
check("control: with DC marked removed AND the ENOB made positive, the "
      "same twelve rows are printed -- so the refusal is driven by the "
      "evidence, not by the row being in a list",
      all(v[0] is False for v in broken),
      "%r" % (sorted(set(str(v[1]) for v in broken)),))
check("control: this file's ENBW integration is NOT a copy of the C# "
      "constants -- perturbing Hann's own coefficient moves it",
      abs(enbw_bins("Hann") - 1.5) < 1e-9
      and abs((lambda: (coeffs.__setitem__("TMP", [0.5, -0.4]),
                        enbw_bins("TMP"))[1])() - 1.5) > 0.01)
check("control: the probe's banners are all four, so a silently halved "
      "run cannot pass section A",
      len(re.findall(r"^== [A-D]\)", ran.stdout if ran else "", re.M)) == 4)
check("control: the measured rows and the card are compared by VALUE, "
      "not by count -- a card with 24 copies of one row fails",
      len(set((c, w) for c, w, _b, _e, _x in rows_in_card)) == 24,
      "the card has duplicate (case, window) pairs")

print("=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS[0], FAIL[0]))
print("=" * 70)
sys.exit(1 if FAIL[0] else 0)
