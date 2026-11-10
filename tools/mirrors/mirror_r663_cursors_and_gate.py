#!/usr/bin/env python3
# =====================================================================
# R663 - SCOPE OPTION AUDIT, rows "A/B time cursors, C/D voltage
# cursors" and "Measurements gated by A/B" (both UNTESTED since
# R255-a; the R254-a audit's note on the cursors was "probably fine").
#
# What this mirror does NOT claim:
#   * it does not claim anything about where a cursor is DRAWN, how it
#     follows a drag, or the rolling slide - those are SciChart and
#     the bench;
#   * it does not claim CursorMath or MeasurementMath.GateWindow are
#     wrong. They are re-derived here and they are exact. The finding
#     is about the UNITS the readout hands them and prints back, and
#     about the gate the panel NAMES versus the gate it MEASURES.
#
# The chain under test, all four links from the C# source:
#   Transform(ch, raw) = (raw - position) / vdiv      -> DIVISIONS
#   ScopeChart.SetLineData(ch, Transform(...))        -> the mirror
#   TryGetDrawnValueAt(ch, t)                         -> DIVISIONS
#   FormatCursorVolts(x) = x.ToString("F3") + " V"    -> printed VOLTS
# =====================================================================
import io
import math
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                   "OscilloscopeWindow.xaml.cs")
XAML = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                    "OscilloscopeWindow.xaml")

FAILED = []

# The shipped ladder (OscilloscopeWindow.VdivValues) and the shipped
# default (the XAML slider's Value="8" -> 500 mV/div).
VDIV_LADDER = [0.001, 0.002, 0.005, 0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1, 2, 5,
               10, 20, 50, 100, 200, 500, 1000, 2000, 5000]
DEFAULT_VDIV_INDEX = 8


def check(name, ok, detail=""):
    print(("  [PASS] " if ok else "  [FAIL] ") + name + (("  -- " + detail) if detail else ""))
    if not ok:
        FAILED.append(name)


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as handle:
        return handle.read()


# ---------------------------------------------------------------------
# Ported laws
# ---------------------------------------------------------------------
def transform(raw, position_volts, vdiv):
    """OscilloscopeWindow.Transform: raw volts -> graticule divisions."""
    if vdiv == 0:
        vdiv = 1.0
    return [(v - position_volts) / vdiv for v in raw]


def value_at(x0, dx, ys, t):
    """CursorMath.ValueAt (the Core law, re-derived)."""
    n = len(ys)
    if n == 0:
        return None
    if n == 1:
        return ys[0] if t == x0 else None
    if dx <= 0:
        raise ValueError("dx")
    if math.isnan(t) or math.isinf(t):
        return None
    x_end = x0 + (n - 1) * dx
    if t < x0 or t > x_end:
        return None
    pos = (t - x0) / dx
    i = int(pos)
    if i >= n - 1:
        return ys[n - 1]
    frac = pos - i
    return ys[i] * (1.0 - frac) + ys[i + 1] * frac


def gate_window(fs, count, from_s, to_s):
    """MeasurementMath.GateWindow -> inclusive [i0, i1], or raises."""
    if math.isnan(fs) or math.isinf(fs) or fs <= 0:
        raise ValueError("Sample rate must be positive and finite.")
    if count < 1:
        raise ValueError("The capture needs at least one sample.")
    if math.isnan(from_s) or math.isnan(to_s) or not (from_s < to_s):
        raise ValueError("The gate must be a positive time span (from < to).")
    want0 = math.ceil(from_s * fs)
    want1 = math.floor(to_s * fs)
    if want0 > count - 1:
        raise ValueError("The gate starts after the capture end.")
    if want1 < 0:
        raise ValueError("The gate ends before the first sample.")
    if want0 < 0:
        want0 = 0
    if want1 > count - 1:
        want1 = count - 1
    i0, i1 = int(want0), int(want1)
    if i1 < i0:
        raise ValueError("The gate falls between two samples (no sample inside).")
    return i0, i1


def try_get_gate_seconds(cursor_a, cursor_b, t0, span, fs):
    """OscilloscopeWindow.TryGetGateSeconds -> (a, b, real_gate)."""
    a, b = min(cursor_a, cursor_b), max(cursor_a, cursor_b)
    if fs > 0 and span > 0:
        t1 = t0 + span
        real = (b - a) >= 1.0 / fs and b > t0 and a < t1
        if real:
            return a, b, True
        return t0, t1, False
    return a, b, (a != b)


def stats(xs, i0, i1):
    """MeasurementMath.Statistics (the finite law), the fields the panel shows."""
    vals = [v for v in xs[i0:i1 + 1] if not (math.isnan(v) or math.isinf(v))]
    if not vals:
        return dict(count=0, mean=float("nan"), min=float("nan"),
                    max=float("nan"), rms=float("nan"))
    n = len(vals)
    mean = sum(vals) / n
    return dict(count=n, mean=mean, min=min(vals), max=max(vals),
                rms=math.sqrt(sum(v * v for v in vals) / n))


def main():
    print("=" * 70)
    print("R663 - the A/B + C/D cursors and the A/B measurement gate")
    print("=" * 70)

    src = read(SRC)
    xaml = read(XAML)

    # -----------------------------------------------------------------
    # L1. The chain: what the chart holds is DIVISIONS.
    # -----------------------------------------------------------------
    doc = "Raw volts -> graticule divisions: (raw - position) / Vdiv." in src
    body = src[src.find("private double[] Transform(int ch, double[] raw, double[][] scratch"):][:900]
    law = "result[i] = (raw[i] - position) / vdiv;" in body
    y_div = "ScopeChart.SetYRange(-GraticuleHalfDivisions, GraticuleHalfDivisions);" in src
    check("L1 the chart's Y space is GRATICULE DIVISIONS, not volts "
          "(the transform and the Y range agree)",
          doc and law and y_div,
          "transform documented: %s, implemented: %s, Y range in divisions: %s"
          % (doc, law, y_div))

    # -----------------------------------------------------------------
    # L2. The default is NOT 1 V/div, so the error is on by default.
    # -----------------------------------------------------------------
    slider = re.search(r'x:Name="Ch1Vdiv"[^>]*Value="(\d+)"', xaml, re.S)
    readout = re.search(r'x:Name="Ch1VdivReadout" Text="([^"]+)"', xaml)
    idx = int(slider.group(1)) if slider else -1
    check("L2 the shipped default V/div is 500 mV, so a divisions-as-volts "
          "readout is wrong on a freshly opened window",
          idx == DEFAULT_VDIV_INDEX and VDIV_LADDER[idx] == 0.5,
          "slider Value=%s -> %s V/div, readout says %r"
          % (idx, VDIV_LADDER[idx] if idx >= 0 else "?",
             readout.group(1) if readout else "?"))

    # -----------------------------------------------------------------
    # L3. The size of the readout error across the ladder.
    # -----------------------------------------------------------------
    sample_volts = 1.0
    worst = max(VDIV_LADDER, key=lambda v: abs(math.log10(1.0 / v)))
    drawn_default = transform([sample_volts], 0.0, 0.5)[0]
    check("L3 printing the drawn value as volts multiplies every reading by "
          "1/Vdiv -- x2 at the default, x1000 and /5000 at the ladder ends",
          abs(drawn_default - 2.0) < 1e-12,
          "a %.3f V sample reads %.3f 'V' at 500 mV/div; the ladder spans "
          "%s..%s V/div, so the factor spans x%g..x%g"
          % (sample_volts, drawn_default, VDIV_LADDER[0], VDIV_LADDER[-1],
             1.0 / VDIV_LADDER[-1], 1.0 / VDIV_LADDER[0]))

    # -----------------------------------------------------------------
    # L4. Position enters too: the same sample, two readings.
    # -----------------------------------------------------------------
    pos_div = 2.0
    vdiv = 0.5
    pos_volts = pos_div * vdiv
    drawn = transform([sample_volts], pos_volts, vdiv)[0]
    check("L4 the Y POSITION knob moves the reading as well: the transform "
          "subtracts div x Vdiv before dividing",
          abs(drawn - 0.0) < 1e-12,
          "the same %.3f V sample at %.1f div of position reads %.3f 'V' "
          "-- the knob that moves a trace up the screen changed the "
          "measurement" % (sample_volts, pos_div, drawn))

    # -----------------------------------------------------------------
    # L5. THE CURE: the readout inverts the transform exactly.
    # -----------------------------------------------------------------
    def to_volts(div_value, vdiv_v, position_volts):
        return div_value * vdiv_v + position_volts

    worst_err = 0.0
    for v in VDIV_LADDER:
        for p_div in (-5.0, -0.3, 0.0, 1.7, 5.0):
            for raw in (-3.3, -0.001, 0.0, 0.25, 7.5):
                p = p_div * v
                back = to_volts(transform([raw], p, v)[0], v, p)
                scale = max(1.0, abs(raw), abs(p))
                worst_err = max(worst_err, abs(back - raw) / scale)
    inverted = ("atAValue * chVdiv + chPos" in src
                and "atBValue * chVdiv + chPos" in src)
    check("L5 the readout now converts back to VOLTS before it prints the "
          "letter V (drawn x Vdiv + position), exactly inverting the "
          "transform",
          inverted and worst_err < 1e-12,
          "round-trip over 21 ladder rungs x 5 positions x 5 samples: worst "
          "relative error %.3e (the double's own floor at a 25 kV position); source carries the inversion: %s"
          % (worst_err, inverted))

    # -----------------------------------------------------------------
    # L6. C/D are axis positions - divisions - and ONE pair cannot be
    #     volts for two channels at different V/div.
    # -----------------------------------------------------------------
    c_div, d_div = -0.5, 1.5
    v1, v2 = 0.5, 2.0
    dv1 = abs(d_div - c_div) * v1
    dv2 = abs(d_div - c_div) * v2
    named = ("FormatCursorDivisions(dDiv)" in src
             and "ΔV CH" in src
             and "FormatCursorVolts(dDiv * VdivOf(ch))" in src)
    check("L6 the C/D pair lives on ONE axis in divisions, so a single "
          "'ΔV ... V' cannot be true for two channels at once -- the "
          "readout names the divisions and converts PER CHANNEL",
          named,
          "C %.1f div, D %.1f div: the same drag is %.3f V on a %.1f V/div "
          "channel and %.3f V on a %.1f V/div one" % (c_div, d_div, dv1, v1, dv2, v2))

    # -----------------------------------------------------------------
    # L7. The two panels of one tab must now agree.
    # -----------------------------------------------------------------
    fs = 100000.0
    raw = [math.sin(2.0 * math.pi * 1000.0 * i / fs) for i in range(1000)]
    st = stats(raw, 0, len(raw) - 1)
    peak_i = max(range(len(raw)), key=lambda i: raw[i])
    drawn_peak = transform([raw[peak_i]], 0.0, 0.5)[0]
    cured = to_volts(drawn_peak, 0.5, 0.0)
    check("L7 the stats row (RAW volts) and the cursor readout (the drawn "
          "trace) describe the same sample in the same unit again",
          abs(cured - st["max"]) < 1e-12 and abs(drawn_peak - 2.0 * st["max"]) < 1e-9,
          "stats Max %.6f V; the cursor used to print %.6f 'V' on that very "
          "sample and now prints %.6f V" % (st["max"], drawn_peak, cured))

    # -----------------------------------------------------------------
    # L8. The gate the panel NAMES versus the gate it MEASURES.
    # -----------------------------------------------------------------
    t0, span, n = 0.0, 0.010, 1000          # a 10 ms triggered window
    a, b, real = try_get_gate_seconds(-10.0, 0.001, t0, span, fs)
    i0, i1 = gate_window(fs, n, a - t0, b - t0)
    named_span = b - a
    measured_span = (i1 - i0 + 1) / fs
    check("L8 a cursor pair that only OVERLAPS the window is accepted and "
          "silently clamped, so the label and the measurement disagreed by "
          "the whole overshoot",
          real and measured_span < named_span / 1000.0,
          "cursors [-10 .. 0.001] s over a 10 ms window: the gate is "
          "ACCEPTED, the label said %.6f s, the statistics cover %.6f s "
          "(%d samples)" % (named_span, measured_span, i1 - i0 + 1))

    effective = ("GateLabelSeconds" in src or "the effective gate" in src)
    check("L8b the label now prints the EFFECTIVE gate -- the span the "
          "numbers beside it were actually computed over",
          effective,
          "source carries the effective-gate label: %s" % effective)

    # -----------------------------------------------------------------
    # L9. GateWindow's own contract, re-derived.
    # -----------------------------------------------------------------
    ok_ceil = gate_window(1000.0, 100, 0.0015, 0.0025) == (2, 2)
    ok_incl = gate_window(1000.0, 100, 0.002, 0.003) == (2, 3)
    try:
        gate_window(1000.0, 100, 0.0021, 0.0029)
        sub = False
    except ValueError:
        sub = True
    check("L9 CONTROL: ceil at the start, floor at the end, inclusive, and "
          "a gate between two samples REFUSES (the row blanks instead of "
          "inventing a sample)",
          ok_ceil and ok_incl and sub,
          "[1.5..2.5] ms -> (2,2); [2..3] ms -> (2,3); [2.1..2.9] ms -> refused")

    # -----------------------------------------------------------------
    # L10. The no-gate law: no cursors -> the whole capture.
    # -----------------------------------------------------------------
    a2, b2, real2 = try_get_gate_seconds(0.0, 0.0, 0.25, 0.010, fs)
    i0b, i1b = gate_window(fs, n, a2 - 0.25, b2 - 0.25)
    check("L10 CONTROL: with no usable cursor gate the panel reads the WHOLE "
          "window and says so (the R282g bench law)",
          not real2 and (i0b, i1b) == (0, n - 1),
          "degenerate cursors -> gate %.3f..%.3f s -> samples [%d..%d] of %d"
          % (a2, b2, i0b, i1b, n))

    # -----------------------------------------------------------------
    # L11. CursorMath, re-derived (the readout's own interpolator).
    # -----------------------------------------------------------------
    ys = [0.0, 1.0, 2.0, 4.0, 8.0]
    check("L11 CONTROL: ValueAt interpolates linearly, is inclusive at both "
          "ends and is null outside - no invented sample under a cursor",
          value_at(0.0, 0.001, ys, 0.0025) == 3.0
          and value_at(0.0, 0.001, ys, 0.004) == 8.0
          and value_at(0.0, 0.001, ys, 0.0041) is None
          and value_at(0.0, 0.001, ys, -1e-4) is None,
          "midpoint 2..4 -> 3.0; the last grid point -> 8.0; outside -> None")

    # -----------------------------------------------------------------
    # L12. One window for both panels (the R282at-B3 memo).
    # -----------------------------------------------------------------
    upd = src.find("private void UpdateStatsPanel()")
    panel = src[upd:upd + 6500]
    dmm = src.find("private DmmReading DmmGateReading()")
    dmm_body = src[dmm:dmm + 2000]
    check("L12 CONTROL: the stats rows, the gate label and the DMM all read "
          "the SAME meter window (one copy per refresh), so they cannot "
          "describe three different spans",
          panel.count("MeterWindowCached(") >= 2
          and "MeterWindowCached(" in dmm_body,
          "stats panel reads the memo %d times; the DMM reads it too"
          % panel.count("MeterWindowCached("))

    # -----------------------------------------------------------------
    # L13. The 40/60 birth law (a cursor is always born on screen).
    # -----------------------------------------------------------------
    place = src[src.find("private void PlaceCursorsInDefaultPositions()"):][:700]
    check("L13 CONTROL: a newly enabled pair is born at 40 %% and 60 %% of "
          "the VISIBLE span, so it can never appear off screen",
          "_cursorTimeA = min + 0.4 * span;" in place
          and "_cursorTimeB = min + 0.6 * span;" in place,
          "placement law present")

    print("=" * 70)
    if FAILED:
        print("FAILED: %d" % len(FAILED))
        for f in FAILED:
            print("  - " + f)
        return 1
    print("all laws hold")
    return 0


if __name__ == "__main__":
    sys.exit(main())
