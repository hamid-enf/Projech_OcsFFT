# -*- coding: utf-8 -*-
"""R669 — B8: the hysteresis knob reaches every trigger family, and
reaches each channel in that channel's own scale.

The Hysteresis box (R654) converts display volts into the trigger
channel's RAW counts and stamps the result onto a WaveformRule. Eleven
of the twelve families get it. Setup & Hold got a literal `0`.

That is the family that needs it most. Setup & hold judges TWO lines and
declares a violation from an edge on EITHER of them, so a single
chattering edge on either line manufactures a violation that never
happened — and the operator's remedy, the box sitting right there on the
panel, did nothing at all.

The second half is subtler and this mirror models it numerically. The
trigger carried ONE `_hysteresis` field and applied it to both the clock
and the data comparator. A band is a number of RAW counts, and raw
counts mean different volts on different channels: probe x, range and
offset are per-channel. One band for two channels is therefore the
correct band for at most one of them. On a 1X clock and a 10X data probe
the SAME raw number is a 10x different band in volts, so the line the
operator was not thinking about silently got a band ten times too wide
or ten times too narrow.
"""
import io
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
SH = os.path.join(SRC, "OcsFFT.Core", "Signals", "SetupHoldTrigger.cs")
OW = os.path.join(SRC, "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs")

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
# 1. the numeric model: one band, two scales
# =====================================================================
def raw_delta(volts, probe, full_scale_volts, counts):
    """Display volts -> raw counts on a channel with this probe factor.
    A 10X probe means the pin sees a tenth of the displayed volts, so a
    displayed band maps to a TENTH of the raw counts."""
    return volts / probe / full_scale_volts * counts


def detect_edges(samples, level, band):
    """The engine's own seeded detector: no edge without a known start
    side, then a crossing only when the sample clears level +/- band."""
    state, edges = 0, 0
    for v in samples:
        if v > level + band:
            if state == 0:
                state = 1
            elif state < 0:
                state = 1
                edges += 1
        elif v < level - band:
            if state == 0:
                state = -1
            elif state > 0:
                state = -1
                edges += 1
    return edges


FS_VOLTS = 1.0
COUNTS = 32768.0
BAND_VOLTS = 0.200          # what the operator typed

# the clock is a clean 1X square; the data is a 10X line with a dirty edge
clock_probe, data_probe = 1.0, 10.0
clock_raw_band = raw_delta(BAND_VOLTS, clock_probe, FS_VOLTS, COUNTS)
data_raw_band = raw_delta(BAND_VOLTS, data_probe, FS_VOLTS, COUNTS)

check("T01", abs(clock_raw_band - 6553.6) < 0.5 and abs(data_raw_band - 655.36) < 0.5,
      "the SAME 0.200 V band is %.1f raw counts on the 1X clock and %.1f on the "
      "10X data line - a 10x difference the single-field design could not express"
      % (clock_raw_band, data_raw_band))

# a dirty data edge: one 300-count excursion back across the threshold
data_line = [-1000.0] * 5 + [900.0, -300.0, 900.0] + [900.0] * 5
no_band = detect_edges(data_line, 0.0, 0.0)
right_band = detect_edges(data_line, 0.0, data_raw_band)
wrong_band = detect_edges(data_line, 0.0, clock_raw_band)

check("T02", no_band == 3,
      "with the band at zero - the literal the window used to pass - the "
      "chattering data edge counts %d transitions where one occurred" % no_band)
check("T03", right_band == 1,
      "with the DATA channel's own converted band the same wire counts 1")
check("T04", wrong_band == 0,
      "with the CLOCK channel's band applied to the data line the excursion "
      "AND the real edge both vanish (%d edges) - the opposite failure, equally "
      "silent: one band cannot be right for two scales" % wrong_band)

# =====================================================================
# 2. the trigger carries a band per channel
# =====================================================================
sh = read(SH)
sh_code = code_only(sh)

check("T05", "_clockHysteresis" in sh_code and "_dataHysteresis" in sh_code,
      "SetupHoldTrigger holds a band per channel")
check("T06", "private readonly double _hysteresis;" not in sh_code,
      "the single shared field is gone, not merely shadowed")
check("T07", "double clockHysteresis, double dataHysteresis, TriggerEdge clockEdge" in sh_code,
      "the new constructor takes both bands")
check("T08", ": this(sampleRateHz, setupSeconds, holdSeconds, clockLevel," in sh_code
      and "dataLevel, hysteresis, hysteresis, clockEdge)" in sh_code,
      "the historical 7-argument form still compiles, by delegating with the "
      "same band twice - correct exactly when the two channels share a scale")
check("T09", 'throw new ArgumentOutOfRangeException("clockHysteresis")' in sh_code
      and 'throw new ArgumentOutOfRangeException("dataHysteresis")' in sh_code,
      "each band is validated under its own name")

# the detector must be told WHICH band, not read a field
check("T10", "double hysteresis, EdgeDir dir)" in sh_code
      and "bool above = sample > level + hysteresis;" in sh_code
      and "bool below = sample < level - hysteresis;" in sh_code,
      "DetectEdge takes the band as a PARAMETER - the shape that makes it "
      "impossible to apply one line's band to the other")
check("T11", "DetectEdge(ref _dataState, data, _dataLevel, _dataHysteresis" in sh_code,
      "the data comparator is given the data band")
check("T12", "DetectEdge(ref _clockState, clock, _clockLevel, _clockHysteresis" in sh_code,
      "the clock comparator is given the clock band")
check("T13", "private static bool DetectEdge" in sh_code,
      "and the detector is STATIC, so it cannot reach a shared field at all "
      "- the defect is unreachable rather than merely absent")

# =====================================================================
# 3. the window converts twice and passes both
# =====================================================================
ow = read(OW)
ow_code = code_only(ow)

check("T14", "RawHysteresis(), RawHysteresisFor(dataChannel), _trigEdge));" in ow_code,
      "the Setup & Hold construction passes two converted bands")
check("T15", "_chanCfg[dataChannel].TriggerLevelFromVolts(_shDataLevel), 0, _trigEdge));"
      not in ow_code,
      "the literal zero that discarded the knob is gone")
check("T16", "private double RawHysteresisFor(int channel)" in ow_code,
      "the conversion is parameterised by channel")
check("T17", "int ch = Math.Max(0, Math.Min(_chanCfg.Length - 1, channel));" in ow_code,
      "and it clamps the NAMED channel, not the trigger channel")
check("T18", "return RawHysteresisFor(_trigChannel);" in ow_code,
      "RawHysteresis() is now defined as the trigger channel's case of the "
      "general rule - one conversion, so the two cannot drift")

# every other family still gets its band
for cid, needle in (
        ("T19", "Hyst(PulseWidthRule("),
        ("T20", "Hyst(RuntRule("),
        ("T21", "Hyst(GlitchRule("),
        ("T22", "Hyst(TimeoutRule("),
        ("T23", "Hyst(NthEdgeRule("),
        ("T24", "Hyst(RiseFallTimeRule("),
        ("T25", "Hyst(EdgeRule(")):
    check(cid, needle in ow_code,
          "the band still reaches %s" % needle.replace("Hyst(", "").rstrip("("))

check("T26", "_windowEvent, RawHysteresis());" in ow_code,
      "and the Window family keeps its own converted band")

print()
print("-" * 72)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
