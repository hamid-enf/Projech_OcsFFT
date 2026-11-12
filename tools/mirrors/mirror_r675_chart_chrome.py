#!/usr/bin/env python3
"""R675 mirror: the chart frame, and the retirement of Static I/O.

HOW THIS MIRROR LEARNED TO BITE. Its first version modelled the frame in
Python, asserted the model's invariants, and passed 16/16 on the first
run. The revert control then broke the SHIPPED C# twelve ways and seven
walked through untouched -- because every invariant was being evaluated
against the model, which never reads the implementation. A model that
only checks itself is a tautology with good manners.

So the laws below are evaluated against the C# ITSELF, transliterated
and executed by cs_pure_eval. The hand-written model survives as a
differential cross-check (L1): two independent derivations of the same
contract must agree on every input, which is what catches a
transliterator that quietly misreads its source.
"""
import os
import re
import subprocess
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import cs_pure_eval

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
NATIVE = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting.Native")
PASS, FAIL = [], []

# The shipped C#, transliterated and executable. Every geometry law below
# runs against THIS, not against the model.
IMPL, IMPL_ERROR = None, None
try:
    IMPL = cs_pure_eval.load(
        os.path.join(NATIVE, "NativeChartChrome.cs"),
        required=("Compute", "LaneSlot", "LaneBand", "LaneSeparatorY",
                  "RowFitsLabel", "SnapHairline"))
except Exception as exc:        # a mirror that dies reports nothing, and
    IMPL_ERROR = str(exc)       # reporting nothing reads exactly like passing


def impl_compute(width, height, header, sub, rail):
    """Call the real Compute and return bands as plain tuples/None."""
    frame = IMPL["Compute"](width, height, header, sub, rail)
    out = {}
    for key, field in (("header", "Header"), ("sub", "SubHeader"),
                       ("rail", "Rail"), ("plot", "Plot"), ("axis", "AxisBand")):
        rect = getattr(frame, field)
        out[key] = None if rect.IsEmpty else (rect.Left, rect.Top,
                                              rect.Width, rect.Height)
    return out


def impl_band(plot, i, n, which="LaneBand"):
    if plot is None:
        return None
    rect = IMPL[which](cs_pure_eval.Rect(plot[0], plot[1], plot[2], plot[3]), i, n)
    return None if rect.IsEmpty else (rect.Left, rect.Top, rect.Width, rect.Height)


def check(name, ok, detail=""):
    (PASS if ok else FAIL).append((name, detail))
    print("   [%s] %s" % ("ok" if ok else "FAIL", name))
    if detail:
        print("          " + detail)


def read(path):
    with open(path, encoding="utf-8-sig") as handle:
        return handle.read()


def strip_comments(text):
    """R674's lesson: a law can be refuted by its own documentation."""
    text = re.sub(r"/\*.*?\*/", " ", text, flags=re.S)
    return re.sub(r"//[^\n]*", " ", text)


# --------------------------------------------------------------------------
# The model. Written from the contract, not from the C#.
# --------------------------------------------------------------------------
HEADER_H, SUBHEADER_H, AXIS_H = 26.0, 18.0, 32.0
PAD_L, PAD_T, PAD_R, PAD_B = 10.0, 8.0, 12.0, 6.0
RAIL_GAP, ROW_INSET = 6.0, 1.0
MIN_W, MIN_H = 24.0, 24.0
EMPTY = None


def compute(width, height, want_header, want_sub, rail_width):
    """Returns dict of bands; a band is (x, y, w, h) or None."""
    out = {"header": EMPTY, "sub": EMPTY, "rail": EMPTY, "plot": EMPTY, "axis": EMPTY}
    for v in (width, height):
        if v != v or v in (float("inf"), float("-inf")):
            return out
    if rail_width < 0 or rail_width != rail_width:
        rail_width = 0.0

    inner_l, inner_r = PAD_L, width - PAD_R
    inner_t, inner_b = PAD_T, height - PAD_B
    inner_w = inner_r - inner_l
    if inner_w <= 0:
        return out

    header = want_header
    sub = want_sub and want_header          # never orphaned
    axis = True
    for _ in range(4):
        used = (HEADER_H if header else 0) + (SUBHEADER_H if sub else 0) \
             + (AXIS_H if axis else 0)
        if inner_b - inner_t - used >= MIN_H:
            break
        if sub:
            sub = False
            continue
        if header:
            header = False
            continue
        if axis:
            axis = False
            continue
        break

    y = inner_t
    if header:
        out["header"] = (inner_l, y, inner_w, HEADER_H)
        y += HEADER_H
    if sub:
        out["sub"] = (inner_l, y, inner_w, SUBHEADER_H)
        y += SUBHEADER_H

    plot_bottom = inner_b - (AXIS_H if axis else 0)
    plot_h = plot_bottom - y
    if plot_h < MIN_H:
        return out

    plot_l = inner_l
    if rail_width > 0 and inner_w - rail_width - RAIL_GAP >= MIN_W:
        out["rail"] = (inner_l, y, rail_width, plot_h)
        plot_l = inner_l + rail_width + RAIL_GAP
    plot_w = inner_r - plot_l
    if plot_w < MIN_W:
        out["rail"] = EMPTY
        plot_l, plot_w = inner_l, inner_w
        if plot_w < MIN_W:
            return out

    out["plot"] = (plot_l, y, plot_w, plot_h)
    if axis:
        out["axis"] = (plot_l, plot_bottom, plot_w, AXIS_H)
    return out


def lane_slot(plot, i, n):
    if plot is EMPTY or n <= 0 or not (0 <= i < n):
        return EMPTY
    pitch = plot[3] / n
    return (plot[0], plot[1] + i * pitch, plot[2], pitch)


def lane_band(plot, i, n):
    slot = lane_slot(plot, i, n)
    if slot is EMPTY:
        return EMPTY
    inset = ROW_INSET if slot[3] > 4.0 * ROW_INSET else 0.0
    return (slot[0], slot[1] + inset, slot[2], slot[3] - 2.0 * inset)


def overlaps(a, b):
    if a is EMPTY or b is EMPTY:
        return False
    ax, ay, aw, ah = a
    bx, by, bw, bh = b
    return ax < bx + bw and bx < ax + aw and ay < by + bh and by < ay + ah


def main():
    print("=" * 70)
    print("mirror_r675_chart_chrome")
    print("=" * 70)

    if IMPL is None:
        for law in ("L1", "L2", "L3", "L4", "L5", "L6", "L7", "L8", "L9",
                    "L10", "L11"):
            check("%s the frame could not be executed at all" % law, False,
                  IMPL_ERROR)
        return run_text_laws()

    sizes = [(1200.0, 800.0), (900.0, 600.0), (640.0, 480.0), (400.0, 300.0),
             (320.0, 200.0), (260.0, 120.0), (200.0, 90.0), (120.0, 60.0),
             (60.0, 40.0), (30.0, 30.0)]
    combos = [(h, s, r) for h in (False, True) for s in (False, True)
              for r in (0.0, 40.0, 96.0, 400.0)]

    # ---- L1 the differential: two derivations, one answer ---------------
    disagree = []
    for w, ht in sizes:
        for h, s, r in combos:
            got = impl_compute(w, ht, h, s, r)
            want = compute(w, ht, h, s, r)
            for key in ("header", "sub", "rail", "plot", "axis"):
                a, b = got[key], want[key]
                if (a is None) != (b is None):
                    disagree.append((w, ht, h, s, r, key, a, b))
                elif a is not None and max(abs(x - y) for x, y in zip(a, b)) > 1e-9:
                    disagree.append((w, ht, h, s, r, key, a, b))
    check("L1 the shipped C# and an independently written model agree on "
          "every band, for every size and option - the model is only "
          "evidence while something keeps it honest about the real code",
          not disagree,
          str(disagree[:2]) if disagree
          else "%d size x option combinations, 5 bands each, exact agreement"
               % (len(sizes) * len(combos)))

    # Everything below runs against the TRANSLITERATED IMPLEMENTATION.
    # That is the whole point: a law evaluated on the model cannot fail
    # when the implementation breaks.

    # ---- L2 no two bands ever share a pixel ------------------------------
    bad = []
    for w, ht in sizes:
        for h, s, r in combos:
            f = impl_compute(w, ht, h, s, r)
            names = ["header", "sub", "rail", "plot", "axis"]
            for i in range(len(names)):
                for j in range(i + 1, len(names)):
                    if overlaps(f[names[i]], f[names[j]]):
                        bad.append((w, ht, h, s, r, names[i], names[j]))
    check("L2 no two bands of the frame ever overlap - a header that can "
          "cover a sample is worse than no header",
          not bad, str(bad[:3]) if bad
          else "%d combinations, 10 band pairs each" % (len(sizes) * len(combos)))

    # ---- L3 no band is ever negative or non-finite ------------------------
    bad = []
    for w, ht in sizes:
        for h, s, r in combos:
            for name, band in impl_compute(w, ht, h, s, r).items():
                if band is None:
                    continue
                if band[2] < 0 or band[3] < 0 or any(v != v for v in band):
                    bad.append((w, ht, name, band))
    for nonsense in (float("nan"), float("inf"), float("-inf")):
        f = impl_compute(nonsense, 600.0, True, True, 96.0)
        if f["plot"] is not None:
            bad.append(("non-finite width accepted", nonsense))
        f = impl_compute(900.0, nonsense, True, True, 96.0)
        if f["plot"] is not None:
            bad.append(("non-finite height accepted", nonsense))
    check("L3 a band is either absent or positive - never a negative Rect "
          "handed to a renderer, and a non-finite size yields nothing "
          "rather than a NaN that poisons every coordinate after it",
          not bad, str(bad[:2]) if bad else "all bands positive or absent; NaN and both infinities refused")

    # ---- L4 the surrender order -------------------------------------------
    seen_sub_first = seen_header_before_plot = False
    orphans = []
    for ht in [float(x) for x in range(28, 400)]:
        f = impl_compute(800.0, ht, True, True, 96.0)
        if f["header"] is not None and f["sub"] is None:
            seen_sub_first = True
        if f["plot"] is not None and f["header"] is None:
            seen_header_before_plot = True
        # The orphan can only appear when a subtitle is supplied WITHOUT a
        # title, so the sweep has to ask for that case -- a law that never
        # presents the input it forbids is a law about nothing.
        for want_h, want_s in ((True, True), (False, True)):
            g = impl_compute(800.0, ht, want_h, want_s, 96.0)
            if g["sub"] is not None and g["header"] is None:
                orphans.append((ht, want_h, want_s))
    check("L4 decoration is surrendered before data, in order: sub-header, "
          "then header, then the axis band - and a sub-header is NEVER "
          "drawn without the header it belongs to",
          seen_sub_first and seen_header_before_plot and not orphans,
          "orphaned sub-header at heights %s" % orphans[:3] if orphans
          else "both intermediate states observed across 372 heights, no orphan")

    # ---- L5 the rail yields before the plot -------------------------------
    bad = []
    for w in [float(x) for x in range(20, 700)]:
        f = impl_compute(w, 600.0, True, True, 400.0)
        if f["rail"] is not None and f["plot"] is None:
            bad.append(("rail outlived the plot", w))
        if f["plot"] is not None and f["plot"][2] < MIN_W:
            bad.append(("sliver plot", w, f["plot"][2]))
    check("L5 the rail yields before the plot does - names are worth less "
          "than the signal they name, and a plot narrower than its minimum "
          "is reported absent rather than drawn as an unreadable sliver",
          not bad, str(bad[:3]) if bad else "680 widths, no sliver and no orphaned rail")

    # ---- L6 rows never share a pixel with their neighbour -----------------
    bad = []
    plot = impl_compute(1000.0, 700.0, True, True, 96.0)["plot"]
    for n in (1, 2, 3, 4, 8, 16, 32):
        for i in range(n - 1):
            a, b = impl_band(plot, i, n), impl_band(plot, i + 1, n)
            # Strictly greater than zero. "Does not overlap" is satisfied by
            # bands that share an edge, and two bands sharing an edge are
            # drawn as one tall band -- which is the defect, not the fix.
            if b[1] - (a[1] + a[3]) <= 0.0:
                bad.append((n, i, "gap %g" % (b[1] - (a[1] + a[3]))))
        slot = impl_band(plot, 0, n, "LaneSlot")
        band = impl_band(plot, 0, n)
        if n <= 16 and not (band[1] > slot[1] and
                            band[1] + band[3] < slot[1] + slot[3]):
            bad.append((n, "band is not strictly inside its slot"))
    check("L6 adjacent lane bands are separated by a real gap and each band "
          "sits strictly inside its slot - two touching bands read as one "
          "tall band, which is the complaint this round answers",
          not bad, str(bad[:2]) if bad else "7 lane counts, every neighbour gapped")

    # ---- L7 rows tile their plot exactly ----------------------------------
    bad = []
    plot = impl_compute(1000.0, 700.0, False, False, 0.0)["plot"]
    for n in (1, 2, 5, 16):
        slots = [impl_band(plot, i, n, "LaneSlot") for i in range(n)]
        if abs(sum(sl[3] for sl in slots) - plot[3]) > 1e-9:
            bad.append(("sum", n, sum(sl[3] for sl in slots), plot[3]))
        if abs(slots[0][1] - plot[1]) > 1e-9:
            bad.append(("top gap", n))
        if abs(slots[-1][1] + slots[-1][3] - (plot[1] + plot[3])) > 1e-9:
            bad.append(("bottom overflow", n))
    check("L7 the lane slots tile the plot exactly - no gap at the top, no "
          "overflow at the bottom, the heights sum to the plot",
          not bad, str(bad[:3]) if bad else "slots tile exactly for 1, 2, 5 and 16 lanes")

    # ---- L8 the separator never lands on the plot border ------------------
    bad = []
    for n in (1, 4, 16):
        last = IMPL["LaneSeparatorY"](
            cs_pure_eval.Rect(plot[0], plot[1], plot[2], plot[3]), n - 1, n)
        if last == last:                       # NaN is the only right answer
            bad.append(("last lane produced a separator", n, last))
        for i in range(n - 1):
            y = IMPL["LaneSeparatorY"](
                cs_pure_eval.Rect(plot[0], plot[1], plot[2], plot[3]), i, n)
            if not (plot[1] < y < plot[1] + plot[3] + 1e-9):
                bad.append(("outside the plot", n, i, y))
    check("L8 no separator is drawn below the last lane - the plot's own "
          "border closes the stack, and a separator on top of a border is "
          "a two-pixel smear",
          not bad, str(bad[:2]) if bad else "last lane yields NaN at 1, 4 and 16 lanes")

    # ---- L9 a blank title costs the plot nothing --------------------------
    no_title = impl_compute(900.0, 600.0, False, False, 96.0)
    with_title = impl_compute(900.0, 600.0, True, False, 96.0)
    check("L9 a blank title costs the plot nothing - the band is not "
          "reserved for a header that will not be drawn",
          abs((no_title["plot"][3] - with_title["plot"][3]) - HEADER_H) < 1e-9
          and no_title["plot"][1] < with_title["plot"][1],
          "plot height %g without a title, %g with one"
          % (no_title["plot"][3], with_title["plot"][3]))

    # ---- L10 the plot stays inside the padded box -------------------------
    bad = []
    for w, ht in sizes:
        for h, s, r in combos:
            f = impl_compute(w, ht, h, s, r)
            if f["plot"] is None:
                continue
            x, y, pw, ph = f["plot"]
            if (x < PAD_L - 1e-9 or x + pw > w - PAD_R + 1e-9
                    or y < PAD_T - 1e-9 or y + ph > ht - PAD_B + 1e-9):
                bad.append((w, ht, f["plot"]))
    check("L10 the plot sits inside the padded box on every side, at every "
          "size - ink that touches an edge is the look this round replaces",
          not bad, str(bad[:2]) if bad else "no plot escapes its padding in %d combinations"
          % (len(sizes) * len(combos)))

    # ---- L11 hairline snapping is a real half-pixel offset ----------------
    snap = IMPL["SnapHairline"]
    bad = []
    for dpi in (1.0, 1.5, 2.0):
        for v in (0.0, 10.0, 10.4, 99.9):
            got = snap(v, dpi)
            if abs((got * dpi) - (round(got * dpi - 0.5) + 0.5)) > 1e-9:
                bad.append((v, dpi, got))
    check("L11 a hairline is snapped to a half device pixel - a 1px line "
          "on an integer coordinate straddles two device rows and renders "
          "as two grey smears, which is most of why a guide looks blurry",
          not bad and snap(10.0, 0.0) == 10.0,
          str(bad[:3]) if bad else "half-pixel centres at 1x, 1.5x and 2x; a zero DPI is passed through untouched")

    return run_text_laws()


def run_text_laws():
    # ---- L12..L19: laws about the source, which hold even when the
    # frame cannot be executed -------------------------------------------
    chrome = read(os.path.join(NATIVE, "NativeChartChrome.cs"))
    code = strip_comments(chrome)
    missing = [c for c, v in (("HeaderHeight", HEADER_H), ("SubHeaderHeight", SUBHEADER_H),
                              ("AxisBandHeight", AXIS_H), ("PadLeft", PAD_L),
                              ("PadTop", PAD_T), ("PadRight", PAD_R),
                              ("PadBottom", PAD_B), ("RailGap", RAIL_GAP),
                              ("MinPlotWidth", MIN_W), ("MinPlotHeight", MIN_H))
               if ("%s = %g" % (c, v)) not in code.replace(".0", "")
               and ("%s = %s" % (c, v)) not in code]
    check("L12 every measurement the model used is the one the source "
          "declares - a frame whose numbers live in two places will "
          "disagree with itself",
          not missing, "missing or different: %s" % missing if missing
          else "10 constants matched")

    check("L13 the frame reads no clock, no DPI and no control state - it "
          "is pure arithmetic, which is the only reason this model can "
          "check it at all",
          not any(t in code for t in ("Stopwatch", "DateTime", "ActualWidth",
                                      "VisualTreeHelper", "InvalidateVisual")),
          "no ambient state in NativeChartChrome")

    surface = read(os.path.join(NATIVE, "NativeChartSurface.cs"))
    scode = strip_comments(surface)
    check("L14 the frame is OFF by default - switching it on moves the "
          "plot, and a reflow nobody asked for is how 207 existing "
          "assertions start answering a different question",
          "private bool _chromeEnabled;" in scode
          and "_chromeEnabled = true" not in scode.replace(" ", "")
                                                  .replace("_chromeEnabled=value", ""),
          "declared without an initialiser, so it is false")

    # Both call sites must ASK whether there is a title, not assert it.
    # Passing a literal true reserves the band for a header that will
    # never be drawn, and the plot pays for it in silence.
    asks = len(re.findall(r"_headerTitle\.Length\s*>\s*0", scode))
    asks_sub = len(re.findall(r"_headerSubtitle\.Length\s*>\s*0", scode))
    literal = re.search(r"NativeChartChrome\.Compute\([^;]*?\b(true|false)\b",
                        scode, re.S)
    check("L15 the surface computes the frame through NativeChartChrome and "
          "nowhere else, and both call sites ASK whether a title exists "
          "rather than asserting one - a second copy of the layout is a "
          "second place for the plot rectangle to be wrong, and a hard-coded "
          "'true' charges the plot for a header nobody will see",
          scode.count("NativeChartChrome.Compute(") == 2
          and "new Rect(left, 10," in scode
          and asks == 2 and asks_sub == 2 and literal is None,
          "%d call sites, %d title tests, %d subtitle tests, literal flag: %s"
          % (scode.count("NativeChartChrome.Compute("), asks, asks_sub,
             literal.group(1) if literal else "none"))

    check("L16 the rail's colour chip comes from the data's own pen "
          "selector - a legend built from its own copy of the palette "
          "drifts the first time a palette is added, and then it lies",
          "SeriesPen(i, digital)" in scode and "PenPalette()" not in scode,
          "rail chips resolve through SeriesPen")

    # ---- L17 Static I/O is gone, infrastructure included -----------------
    residue = []
    for base in ("OcsFFT_Solution",):
        for folder, _dirs, files in os.walk(os.path.join(ROOT, base)):
            if os.sep + "bin" in folder or os.sep + "obj" in folder:
                continue
            for name in files:
                if not name.endswith((".cs", ".xaml", ".csproj")):
                    continue
                full = os.path.join(folder, name)
                body = read(full)
                for hit in re.finditer(r"StaticIo|static-io", body):
                    line = body[:hit.start()].count("\n") + 1
                    if "RETIRED" in body.splitlines()[line - 1]:
                        continue
                    residue.append("%s:%d" % (os.path.relpath(full, ROOT), line))
    check("L17 Static I/O is retired with its infrastructure, not merely "
          "hidden - the window, its board model and its self-test case are "
          "gone. A retired feature left in the tree is a feature someone "
          "wires back up by accident",
          not residue, str(residue[:4]) if residue
          else "no StaticIo / static-io reference survives in the solution")

    check("L18 the three Static I/O files are deleted from disk",
          not [g for g in ("OcsFFT.App/Views/StaticIoWindow.xaml",
                           "OcsFFT.App/Views/StaticIoWindow.xaml.cs",
                           "OcsFFT.Core/StaticIo/StaticIoBoard.cs")
               if os.path.exists(os.path.join(ROOT, "OcsFFT_Solution", "src", g))],
          "window, code-behind and board model all absent")

    # ---- L16 the catalogue pin followed the registry down ----------------
    wb = read(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Workbench.cs"))
    shipped = len(re.findall(r"\bnew\s+Instrument\s*\(", wb))
    cases = read(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                              "SelfTest", "SelfTestCases.cs"))
    pins = [int(p) for p in re.findall(
        r"CheckEqual\(\s*(\d+)\s*,\s*WorkbenchInstruments\.All\.Length", cases)]
    check("L19 a registry that LOSES an item updates its pin too - the "
          "same law R170 wrote in reverse",
          shipped == 27 and pins == [27],
          "Workbench.cs ships %d entries, the pin(s) say %s" % (shipped, pins))

    return 0


def report():
    print()
    print("=" * 70)
    print("mirror_r675_chart_chrome: %d/%d laws hold"
          % (len(PASS), len(PASS) + len(FAIL)))
    print("=" * 70)
    return 1 if FAIL else 0


if __name__ == "__main__":
    main()
    sys.exit(report())
