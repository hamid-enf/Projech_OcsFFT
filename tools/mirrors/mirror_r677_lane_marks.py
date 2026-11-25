#!/usr/bin/env python3
"""R677: an independent model of the Digital Output chart's lane marks.

The owner opened the new phase by naming two options the vendor chart
has and ours must have "or better": the CENTRE DASHED LINES (loop
boundaries of a repeating pattern) and the END/STOP MARKERS (where the
data stops, the dead zone past it, and its caption).

This file re-derives both from the VENDOR's own source -- SetLoopMarks
at DigitalLaneChart.xaml.cs:4066, SetDataEnd at :3921, NoDataPadFraction
at :3908 -- and then checks the shipped C# against that derivation by
EXECUTING NativeLaneMarks.cs through cs_pure_eval. The model never
stands in for the implementation; it only disagrees with it.

Two things make this worth writing rather than asserting by eye.

THE PARITY DIRECTION. A replacement chart fails in a way a from-scratch
chart does not: it looks right and behaves differently. If our no-data
pad were 5 % instead of 6 %, every view the user ever saved against the
vendor chart would restore a few pixels off and nobody would call it a
bug -- they would call the product sloppy. So the vendor's constants are
pinned here as NUMBERS, and the model computes the vendor's own
expressions independently.

THE IMPROVEMENT DIRECTION. We also claim to be better: the vendor emits
one annotation per loop boundary no matter how many land on a pixel, and
a long design at a wide zoom turns the plot grey. Ours thins. An
improvement is only real if it is BOUNDED and HONEST -- bounded, so the
work per frame cannot run away, and honest, so the chart can say which
stride it drew at instead of implying it drew them all. L6..L9 hold it
to both.
"""
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)

import cs_pure_eval as E  # noqa: E402

MARKS = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting.Native",
                     "NativeLaneMarks.cs")
SURFACE = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting.Native",
                       "NativeChartSurface.cs")
ADAPTER = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting",
                       "Views", "NativeDigitalLaneChart.cs")
VENDOR = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting",
                      "Views", "DigitalLaneChart.xaml.cs")

IMPL = E.load(MARKS, required=("MaxViewSeconds", "ProjectX", "LoopStride",
                               "LoopMarkCount", "LoopMarkTime",
                               "LoopMarksEnabled", "TimeInView",
                               "TryNoDataBand", "EndLabelRight",
                               "ClampViewStart"))

RESULTS = []


def law(ok, text, detail=""):
    RESULTS.append((bool(ok), text, detail))


def read(path):
    with open(path, encoding="utf-8-sig") as handle:
        return handle.read()


def close(a, b, tol=1e-9):
    return abs(a - b) <= tol


# ---------------------------------------------------------------- model

PAD = 0.06           # vendor NoDataPadFraction
MIN_SPACING = 6.0    # ours: closest two drawn marks may be
MAX_MARKS = 256      # ours: ceiling per frame


def model_max_view(end):
    """The vendor's rule: MaxViewSeconds is end * (1 + pad), 0 with no end."""
    return end * (1.0 + PAD) if end > 0 else 0.0


def model_project(t, v0, span, left, width):
    return left + (t - v0) / span * width if span > 0 and width > 0 else left


def model_stride(loop, span, width, count):
    """Thin so no two drawn marks are nearer than MIN_SPACING, and no
    more than MAX_MARKS are drawn."""
    if loop <= 0 or span <= 0 or width <= 0:
        return 1
    px = loop / span * width
    stride = 1
    if 0 < px < MIN_SPACING:
        stride = _ceil(MIN_SPACING / px)
    if count > 1 and (count - 1) // stride > MAX_MARKS:
        stride = _ceil((count - 1) / MAX_MARKS)
    return max(1, stride)


def _ceil(x):
    import math
    return int(math.ceil(x))


def model_drawn(loop, count, v0, span, width):
    stride = model_stride(loop, span, width, count)
    return sum(1 for i in range(stride, count, stride)
               if v0 <= loop * i <= v0 + span)


# ----------------------------------------------------------------- laws

def l1_pad_matches_the_vendor():
    """The 6 % no-data pad is the vendor's and must be identical."""
    vendor = read(VENDOR)
    declared = re.search(r"NoDataPadFraction\s*=\s*([0-9.]+)", vendor)
    ours = IMPL["MaxViewSeconds"](1.0)
    law(declared is not None and close(float(declared.group(1)), PAD),
        "the vendor still declares a %.2f no-data pad" % PAD,
        "vendor: %s" % (declared.group(1) if declared else "GONE"))
    law(close(ours, model_max_view(1.0)) and close(ours, 1.06),
        "MaxViewSeconds(1 s) = 1.06 s, the vendor's own value",
        "impl %r vs model %r" % (ours, model_max_view(1.0)))


def l2_no_end_means_no_bound():
    """Zero, not 'a tiny window'. A chart with no declared end must not
    invent one -- the vendor returns 0.0 and every clamp keys off it."""
    law(close(IMPL["MaxViewSeconds"](0.0), 0.0)
        and close(IMPL["MaxViewSeconds"](-5.0), 0.0),
        "no data end declared => MaxViewSeconds is exactly 0")
    law(close(IMPL["ClampViewStart"](40.0, 10.0, 0.0), 40.0),
        "with no data end the view clamp leaves the window alone")


def l3_clamp_keeps_the_view_inside_the_pad():
    """The vendor's ClampViewToData, independently derived."""
    for start, span, end in ((1.04, 0.1, 1.0), (0.5, 0.2, 1.0), (10.0, 1.0, 1.0)):
        got = IMPL["ClampViewStart"](start, span, end)
        want = min(start, model_max_view(end) - span)
        if want < 0:
            want = 0.0
        law(close(got, want),
            "view %.2f..%.2f against a %.0f s capture clamps to %.4f"
            % (start, start + span, end, want),
            "impl %r" % got)


def l4_the_band_is_the_dead_zone_only():
    """The NO-DATA band runs from the end to the pad edge, clipped to the
    plot -- never over live data, never off the plot."""
    ok, left, width = IMPL["TryNoDataBand"](1.0, 0.0, 1.2, 100.0, 800.0)
    x_end = model_project(1.0, 0.0, 1.2, 100.0, 800.0)
    x_pad = model_project(model_max_view(1.0), 0.0, 1.2, 100.0, 800.0)
    law(ok and close(left, x_end) and close(width, x_pad - x_end),
        "the band spans exactly end..pad (x %.4f, w %.4f)" % (x_end, x_pad - x_end),
        "impl ok=%s left=%r width=%r" % (ok, left, width))
    law(not IMPL["TryNoDataBand"](1.0, 0.0, 0.5, 100.0, 800.0)[0],
        "zoomed inside the data, there is no band to draw")
    law(not IMPL["TryNoDataBand"](0.0, 0.0, 1.0, 100.0, 800.0)[0],
        "no data end => no band")


def l5_the_caption_stays_on_screen():
    """The vendor right-anchors the label at the pad edge so it sits
    inside the band at every zoom. Clamped into the plot, it can never
    be pushed out of sight."""
    right = IMPL["EndLabelRight"](1.0, 0.0, 1.2, 100.0, 800.0)
    law(close(right, model_project(model_max_view(1.0), 0.0, 1.2, 100.0, 800.0)),
        "the END caption's right edge is the pad edge",
        "impl %r" % right)
    far = IMPL["EndLabelRight"](1.0, 0.0, 0.2, 100.0, 800.0)
    law(100.0 <= far <= 900.0,
        "zoomed far in, the caption is clamped into the plot, not lost",
        "impl %r (plot 100..900)" % far)


def l6_vendor_rules_for_when_marks_appear():
    """A non-positive loop or a single repetition draws nothing: a line
    on the data's own end is the END marker's job, not a loop mark's."""
    law(not IMPL["LoopMarksEnabled"](0.1, 1), "one repetition draws no loop mark")
    law(not IMPL["LoopMarksEnabled"](0.0, 10), "a zero loop draws no loop mark")
    law(not IMPL["LoopMarksEnabled"](-1.0, 10), "a negative loop draws no loop mark")
    law(IMPL["LoopMarksEnabled"](0.1, 2), "two repetitions do draw a loop mark")


def l7_marks_are_at_the_boundaries():
    """Mark i sits at loop * i, starting at 1 -- the boundary BETWEEN
    repetitions, not the start of the first."""
    law(IMPL["LoopMarkTime"](0.1, 1) == 0.1 and close(IMPL["LoopMarkTime"](0.1, 3), 0.30000000000000004),
        "mark i is at loop*i and the first is at loop, not at 0")
    nan = IMPL["LoopMarkTime"](0.1, 0)
    law(nan != nan, "there is no mark 0: the capture's start is not a boundary")


def l8_thinning_is_bounded():
    """The improvement over the vendor: marks that would overdraw are
    decimated by a whole stride, and the per-frame count is capped."""
    for loop, count, span, width in ((1e-3, 1000, 1.0, 800.0),
                                     (1e-6, 1000000, 1.0, 800.0),
                                     (0.1, 10, 1.0, 800.0)):
        stride = IMPL["LoopStride"](loop, span, width, count)
        drawn = IMPL["LoopMarkCount"](loop, count, 0.0, span, width)
        law(stride == model_stride(loop, span, width, count)
            and drawn == model_drawn(loop, count, 0.0, span, width),
            "loop %g x%d over %gs/%gpx => stride %d, %d marks"
            % (loop, count, span, width, stride, drawn),
            "model stride %d drawn %d"
            % (model_stride(loop, span, width, count),
               model_drawn(loop, count, 0.0, span, width)))
        law(drawn <= MAX_MARKS,
            "that frame draws %d marks, within the %d ceiling" % (drawn, MAX_MARKS))
        if drawn > 1:
            law(stride * loop / span * width >= MIN_SPACING - 1e-9,
                "drawn marks are at least %.0f px apart" % MIN_SPACING,
                "spacing %.3f px" % (stride * loop / span * width))


def l9_thinning_never_lies():
    """A chart that thins must be able to SAY it thinned. If the stride
    is reported as 1 while marks were dropped, the user is being told a
    density that is not on screen -- which is worse than the vendor's
    honest grey wash."""
    stride = IMPL["LoopStride"](1e-3, 1.0, 800.0, 1000)
    drawn = IMPL["LoopMarkCount"](1e-3, 1000, 0.0, 1.0, 800.0)
    law(stride > 1 and drawn < 999,
        "when marks are dropped the stride is >1, so the host can say so",
        "stride %d, drew %d of 999" % (stride, drawn))
    surface = read(SURFACE)
    law(re.search(r"public\s+int\s+LoopMarkStride", surface) is not None
        and re.search(r"public\s+int\s+LoopMarkCount", surface) is not None,
        "the surface publishes both the stride and the real drawn count")


def l10_the_renderer_uses_this_file():
    """A model with no caller is a feature the product does not have --
    R676 paid for that lesson. The renderer must go through these
    functions, not re-derive the geometry beside them."""
    surface = read(SURFACE)
    for name in ("LoopMarksEnabled", "LoopStride", "LoopMarkTime", "TimeInView",
                 "TryNoDataBand", "EndLabelRight", "ProjectX"):
        law("NativeLaneMarks.%s" % name in surface,
            "DrawLaneMarks consults NativeLaneMarks.%s" % name)
    law(re.search(r"DrawLaneMarks\s*\(\s*dc\s*,\s*plot\s*\)\s*;", surface) is not None,
        "DrawLaneMarks is actually called in the render pass")


def l11_the_adapter_carries_the_options_through():
    """The window calls SetLoopMarks/SetDataEnd on the chart; those must
    reach the engine rather than being swallowed by the adapter."""
    adapter = read(ADAPTER)
    law(re.search(r"_surface\.SetLoopMarks\s*\(", adapter) is not None,
        "the adapter forwards SetLoopMarks to the engine")
    law(re.search(r"_surface\.SetDataEnd\s*\(", adapter) is not None,
        "the adapter forwards SetDataEnd to the engine")
    law(re.search(r"_surface\.MaxViewSeconds", adapter) is not None,
        "MaxViewSeconds is read from the engine, not recomputed in the adapter")
    law("NativeLaneMarks.ClampViewStart" in adapter,
        "the adapter clamps a zoom request with the engine's own rule")


def l12_vendor_visual_constants_survive_the_port():
    """The dashes themselves. Parity here is what makes the swap
    invisible to the user: same colours, same dash patterns, same
    thicknesses as the control being removed."""
    surface = read(SURFACE)
    vendor = read(VENDOR)
    checks = (("loop mark dash {2,4}", r"2\.0,\s*4\.0", r"new double\[\]\s*\{\s*2,\s*4\s*\}"),
              ("data-end dash {4,3}", r"4\.0,\s*3\.0", r"new double\[\]\s*\{\s*4,\s*3\s*\}"))
    for label, ours_pat, vendor_pat in checks:
        law(re.search(ours_pat, surface) is not None,
            "ours keeps the %s" % label)
        law(re.search(vendor_pat, vendor) is not None,
            "the vendor really used the %s (parity is against the real thing)" % label)
    law(re.search(r"0x2A,\s*0xF0,\s*0x4A,\s*0x4A", surface) is not None,
        "the NO-DATA fill keeps the vendor's #2AF04A4A")
    law(re.search(r"0x66,\s*0xC8,\s*0xC8,\s*0xC8", surface) is not None,
        "the loop marks keep the vendor's #66C8C8C8")


def main():
    for fn in (l1_pad_matches_the_vendor, l2_no_end_means_no_bound,
               l3_clamp_keeps_the_view_inside_the_pad,
               l4_the_band_is_the_dead_zone_only,
               l5_the_caption_stays_on_screen,
               l6_vendor_rules_for_when_marks_appear,
               l7_marks_are_at_the_boundaries,
               l8_thinning_is_bounded, l9_thinning_never_lies,
               l10_the_renderer_uses_this_file,
               l11_the_adapter_carries_the_options_through,
               l12_vendor_visual_constants_survive_the_port):
        fn()
    width = 78
    print("=" * width)
    print("R677 -- lane marks: the vendor's loop marks and END marker, on our engine")
    print("=" * width)
    for ok, text, detail in RESULTS:
        print("   [%s] %s" % ("ok" if ok else "FAIL", text))
        if detail and not ok:
            print("          %s" % detail)
    passed = sum(1 for ok, _t, _d in RESULTS if ok)
    print()
    print("=" * width)
    print("mirror_r677_lane_marks: %d/%d laws hold" % (passed, len(RESULTS)))
    print("=" * width)
    return 0 if passed == len(RESULTS) else 1


if __name__ == "__main__":
    sys.exit(main())
