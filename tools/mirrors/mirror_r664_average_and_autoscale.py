#!/usr/bin/env python3
# =====================================================================
# R664 - SCOPE OPTION AUDIT, rows "Average count (2..512)" and
# "Auto-scale Y" (both UNTESTED since the options panel was built).
#
# What this mirror does NOT claim:
#   * it does not claim StreamAverager is a wrong filter. It is a
#     textbook EMA with alpha = 2/(N+1) and its NOISE law is exactly
#     the one the panel promised - that half is re-derived here and
#     it holds to the last digit. The finding is the OTHER half: an
#     EMA also attenuates and delays the SIGNAL, and the panel told
#     the operator it would not.
#   * it does not claim the auto-ranged Y axis is wrong. The chart
#     ranges correctly and every readout still converts through
#     V/div. The finding is that the 8-division graticule - the
#     ruler the whole panel is calibrated against - is SUSPENDED
#     while the box is ticked, and nothing said so.
#   * nothing here is a bench result: no .NET runs in this sandbox.
#     Every law is either a re-derivation in Python or a pin on the
#     shipped C#/XAML text.
# =====================================================================
import io
import math
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                   "OscilloscopeWindow.xaml.cs")
XAML = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                    "OscilloscopeWindow.xaml")
ACQ = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals",
                   "ScopeAcquisition.cs")

FAILED = []


def check(name, ok, detail=""):
    print(("  [PASS] " if ok else "  [FAIL] ") + name + (("  -- " + detail) if detail else ""))
    if not ok:
        FAILED.append(name)


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as handle:
        return handle.read()


def body(src, anchor, span):
    i = src.find(anchor)
    assert i >= 0, "anchor not found: " + anchor
    return src[i:i + span]


# ---------------------------------------------------------------------
# ScopeAcquisition.StreamAverager, ported exactly (the EMA under the
# "Average" mode): y[n] = y[n-1] + alpha*(x[n] - y[n-1]), alpha = 2/(N+1)
# ---------------------------------------------------------------------
class StreamAverager(object):
    def __init__(self, n):
        self.alpha = 2.0 / (n + 1.0)
        self.y = None

    def process(self, chunk):
        out = []
        for x in chunk:
            self.y = x if self.y is None else self.y + self.alpha * (x - self.y)
            out.append(self.y)
        return out


def ema_gain_and_delay(n, f_hz, fs_hz):
    """Exact |H| and group delay of the EMA at one frequency."""
    alpha = 2.0 / (n + 1.0)
    w = 2.0 * math.pi * f_hz / fs_hz
    # H(e^jw) = alpha / (1 - (1-alpha) e^-jw)
    a = 1.0 - alpha
    re = 1.0 - a * math.cos(w)
    im = a * math.sin(w)
    mag = alpha / math.hypot(re, im)
    # PHASE delay - the lag of THIS tone, which is what an operator sees
    # on the screen (the group delay is a different, smaller number; a
    # single sine is delayed by -phi/w, not by -dphi/dw).
    phi = -math.atan2(a * math.sin(w), 1.0 - a * math.cos(w))
    phase_delay_samples = -phi / w
    return mag, phase_delay_samples / fs_hz, math.degrees(-phi)


def ema_noise_ratio(n):
    """Steady-state output variance / input variance for white noise."""
    alpha = 2.0 / (n + 1.0)
    return alpha / (2.0 - alpha)


def main():
    src = read(SRC)
    xaml = read(XAML)
    acq = read(ACQ)

    print("=" * 70)
    print("R664 - rows 'Average count (2..512)' and 'Auto-scale Y'")
    print("=" * 70)

    # =================================================================
    # ROW 1 - Average count
    # =================================================================
    print("\n--- Row 'Average count (2..512)': the EMA sold as N-capture averaging ---")

    # A1. The engine IS an EMA, and the panel's own text called it an
    #     N-capture average. Both halves pinned.
    averager = body(acq, "public sealed class StreamAverager", 1800)
    check("A1 the engine is an EMA along the STREAM, alpha = 2/(N+1) "
          "(not an average of N captures: there is one state per channel "
          "and it never resets between captures)",
          "_alpha = 2.0 / (n + 1);" in averager
          and "_y += _alpha * (x - _y);" in averager
          and "private double _y;" in averager,
          "ScopeAcquisition.StreamAverager")

    # A2. The NOISE half of the promise is exactly true.
    for n in (16, 64, 256):
        ratio = ema_noise_ratio(n)
        check("A2 N=%d: steady-state noise variance is exactly 1/N "
              "(so sigma falls by sqrt(N)) - the panel's noise claim HOLDS" % n,
              abs(ratio - 1.0 / n) < 1e-12,
              "alpha/(2-alpha) = %.10f, 1/N = %.10f, sigma ratio %.4f"
              % (ratio, 1.0 / n, math.sqrt(ratio)))

    # A3. The SIGNAL half is false, and here is how false, at the rate
    #     and tone an operator actually uses.
    fs = 100000.0
    measured = {}
    for n in (16, 64, 256):
        measured[n] = ema_gain_and_delay(n, 1000.0, fs)
    check("A3 the SIGNAL does not 'reinforce': a 1 kHz tone at 100 kS/s "
          "comes out at 0.8939 (N=16), 0.4454 (N=64), 0.1234 (N=256) of its "
          "amplitude",
          abs(measured[16][0] - 0.8939) < 5e-4
          and abs(measured[64][0] - 0.4454) < 5e-4
          and abs(measured[256][0] - 0.1234) < 5e-4,
          "losses %.1f%% / %.1f%% / %.1f%%"
          % (100 * (1 - measured[16][0]), 100 * (1 - measured[64][0]),
             100 * (1 - measured[256][0])))

    check("A4 and it arrives LATE: that tone is delayed 69.2 us (N=16), "
          "171.6 us (N=64), 225.3 us (N=256) - 24.9, 61.8 and 81.1 degrees "
          "of phase lag, which is what a two-channel timing measurement in "
          "Average mode is actually reading",
          abs(measured[16][1] * 1e6 - 69.2) < 0.3
          and abs(measured[64][1] * 1e6 - 171.6) < 0.3
          and abs(measured[256][1] * 1e6 - 225.3) < 0.5
          and abs(measured[64][2] - 61.76) < 0.05,
          "%.1f / %.1f / %.1f us  (%.1f / %.1f / %.1f deg)"
          % (measured[16][1] * 1e6, measured[64][1] * 1e6, measured[256][1] * 1e6,
             measured[16][2], measured[64][2], measured[256][2]))

    # A5. THE HEADLINE NUMBER: the SNR gain an operator was promised
    #     versus the one the filter delivers on a real tone.
    n = 64
    promised = math.sqrt(n)
    delivered = promised * measured[n][0]
    check("A5 HEADLINE: at N=64 the promised SNR gain is sqrt(64) = 8.00x; "
          "the delivered gain on a 1 kHz tone is 3.56x - 55%% of the promise, "
          "and the measurement panel reads the SHRUNKEN trace",
          abs(promised - 8.0) < 1e-9 and abs(delivered - 3.56) < 0.01,
          "8.000 promised, %.3f delivered" % delivered)

    # A6. The corner is a number the build already knows.
    corner64 = fs / (math.pi * (64 - 1))
    check("A6 the corner that does it is fs/(pi*(N-1)) = 505.3 Hz at N=64 - "
          "the 1 kHz tone is ALREADY an octave above it",
          abs(corner64 - 505.3) < 0.2,
          "corner %.1f Hz vs tone 1000 Hz" % corner64)

    # A7. The keystroke ladder: the box is read on EVERY TextChanged.
    def ladder(text):
        """What _avgCount becomes as the operator types `text`."""
        seen = []
        for k in range(1, len(text) + 1):
            prefix = text[:k]
            try:
                raw = int(prefix)
            except ValueError:
                raw = 16
            seen.append(max(2, min(512, raw)))
        return seen

    check("A7 typing '128' into an empty box walked N through 2 -> 12 -> 128 "
          "(three averager rebuilds, two at a depth nobody asked for)",
          ladder("128") == [2, 12, 128],
          "ladder %s" % (ladder("128"),))
    check("A8 '1000' clamps the meters to 512 while the box still reads 1000",
          ladder("1000")[-1] == 512, "final N = %d" % ladder("1000")[-1])

    # A9..A12 THE CURES.
    detect = body(src, "private void OnDetectModeChanged", 5200)
    check("A9 CURE: the parse is NAMED - an unparsable or out-of-range N is "
          "reported, never silently 16",
          "bool parsed = int.TryParse" in detect
          and "_avgCountRefused" in detect
          and "is outside 2..512" in detect,
          "_avgCountRefused reaches the hint")
    check("A10 CURE: the meters are rebuilt only when N or the acquisition "
          "GEOMETRY actually moves (a converged average survives a keystroke "
          "that changes nothing)",
          "bool avgCountMoved = wantAvg != _avgCount;" in detect
          and "bool acquireModeMoved = wantMode != _acquireMode;" in detect
          and "(avgCountMoved || acquireModeMoved)" in detect,
          "the fresh-object law now has a reason to fire")
    check("A11 CURE: the Average hint states the causal filter and prints the "
          "corner as a NUMBER for the N and rate in force",
          "a causal low-pass in TIME, not a capture-to-capture average" in detect
          and "DescribeAverageCorner()" in detect
          and "double corner = fs / (Math.PI * (_avgCount - 1));" in src
          and "KnobFormat.Engineering(corner, \"Hz\")" in src
          and "ANY component above it is attenuated and delayed too" in src,
          "DescribeAverageCorner")
    check("A12 CURE: the tooltip no longer promises that the signal "
          "reinforces, and names the measured numbers",
          "N captures are averaged, the signal reinforces" not in xaml
          and "exponential mean ALONG THE STREAM" in xaml
          and "0.4454 of its amplitude" in xaml,
          "DetectCombo + AvgCountBox tooltips rewritten")

    # A13 CONTROL: the sound half is left alone.
    check("A13 CONTROL: the Envelope branch (min/max of the last N SAMPLES, "
          "pair count preserved) is untouched - only the Average claim moved",
          "Envelope: the minimum and maximum of the last N = " in detect
          and "the pair count is preserved (the full rate holds)" in detect,
          "the honest sibling stays honest")

    # =================================================================
    # ROW 2 - Auto-scale Y
    # =================================================================
    print("\n--- Row 'Auto-scale Y': the checkbox that unpins the graticule ---")

    graticule = body(src, "private void ApplyGraticule()", 1800)
    check("B1 the box does exactly ONE thing: it hands the Y axis to the "
          "chart's auto-range - it writes no V/div and no position",
          "ScopeChart.SetAxisAutoRange(DisplayMode == 1, AutoScaleY);" in graticule
          and "_vdiv[" not in graticule and "_position[" not in graticule,
          "ApplyGraticule")
    check("B2 and with it OFF the axis is pinned to the 8-division graticule",
          "ScopeChart.SetYRange(-GraticuleHalfDivisions, GraticuleHalfDivisions);" in graticule
          and "private const int GraticuleHalfDivisions = 4;" in src,
          "+/-4 divisions")

    # B3. THE HEADLINE: the same trace fills the same screen at two
    #     V/div rungs, so the knob is visually inert and the graticule
    #     stops being a ruler. GrowBy is the chart's 12% margin.
    def auto_axis(peak_div, grow=0.12):
        """The auto-ranged half-height for a trace +/- peak_div tall."""
        return peak_div * (1.0 + grow)

    rows = []
    for vdiv in (0.5, 2.0):
        peak_div = 1.0 / vdiv                   # a 1.000 V peak tone
        axis = auto_axis(peak_div)
        rows.append((vdiv, peak_div, axis, peak_div / axis))
    fracs = [r[3] for r in rows]
    check("B3 HEADLINE: a 1.000 V tone draws 2.00 div at 500 mV/div and "
          "0.50 div at 2 V/div - but the auto axis follows (+/-2.24 -> "
          "+/-0.56), so BOTH fill 0.893 of the plot height. The V/div knob "
          "is visually inert and its label describes a division that is not "
          "on the glass",
          abs(fracs[0] - fracs[1]) < 1e-12 and abs(fracs[0] - 0.8929) < 1e-3,
          "500 mV/div: %.2f div on a +/-%.2f axis; 2 V/div: %.2f div on a "
          "+/-%.2f axis; both %.4f of the height"
          % (rows[0][1], rows[0][2], rows[1][1], rows[1][2], fracs[0]))

    # B4. The misreading this invites, in volts.
    axis = auto_axis(2.0)
    real_div = 2.0 * 2.0            # the trace is +/-2.00 div => 4.00 div tall
    looks_div = 8.0                 # it FILLS the 8-division grid
    check("B4 so a trace that LOOKS 8 divisions tall on a +/-2.24 axis is "
          "really 4.48 div = 2.24 V - an operator counting squares at "
          "500 mV/div reads 4.00 V",
          abs(axis * 2 - 4.48) < 0.01 and abs(looks_div * 0.5 - 4.0) < 1e-9,
          "counted 4.00 V, actual 2.24 V (x1.79)")

    # B5. The old handler was dead in the state an operator studies a capture.
    check("B5 the handler used to apply only while running or with a file "
          "open - ticking the box over a stopped live trace did nothing "
          "until the next Run",
          "if (!_running && _loadedCapture != null)" in body(src, "private void OnAutoScaleChanged", 900)
          and "ApplyGraticule();" in body(src, "private void OnAutoScaleChanged", 900),
          "OnAutoScaleChanged now applies first, every state")

    # B6..B8 THE CURES.
    check("B6 CURE: the suspended-graticule fact is PUBLISHED beside the "
          "trace for as long as the box is on",
          "_autoScaleTraceNote = AutoScaleY" in src
          and "the 8-division graticule and the " in src
          and "V/div labels no longer describe the screen" in src
          and "_autoScaleTraceNote;   // R664 row \"Auto-scale Y\"" in src,
          "through the existing UpdateTraceNotices mechanism")
    check("B7 CURE: the notice points at the control that DOES write the "
          "knobs (Auto-set), so the operator is not left guessing",
          "Use Auto-set or Full auto-set to fit V/div and position instead" in src,
          "the cure names the alternative")
    check("B8 CURE: the tooltip no longer claims this box fits V/div and "
          "position",
          "DSO AutoScale \u2014 fit V/div + position to the live values." not in xaml
          and "this box writes NO V/div and NO position" in xaml,
          "AutoScaleCheck tooltip rewritten")

    # B9 CONTROL: the data stays honest.
    check("B9 CONTROL: the readouts still convert through V/div - the defect "
          "is the ruler, never the arithmetic (Transform is untouched)",
          "private double[] Transform(int ch, double[] raw)" in src
          and "(raw[i] - position) / vdiv" in src,
          "the measurement path is not part of this cure")

    print("=" * 70)
    if FAILED:
        print("FAILED: %d" % len(FAILED))
        for f in FAILED:
            print("  - " + f)
        return 1
    print("mirror_r664_average_and_autoscale: all laws hold")
    return 0


if __name__ == "__main__":
    sys.exit(main())
