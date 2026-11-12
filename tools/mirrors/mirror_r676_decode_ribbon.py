#!/usr/bin/env python3
"""R676: an independent model of the decode ribbon.

The ribbon is the band the Encoder chart draws above each decoded frame:
a header naming the frame and a strip of per-byte cells under it. This
file re-derives that geometry from the owner's screenshot and the stated
rules, then checks the SHIPPED C# against it by EXECUTING the shipped C#
through cs_pure_eval -- not by re-reading it.

That distinction is the whole point. R675's control proved that a mirror
which only consults its own model is a tautology with good manners: it
passed 16/16 while seven deliberate defects sat in the implementation.
So every law below either runs NativeDecodeRibbon.Compute and friends,
or greps the surface for a statement, and the model exists only to
disagree with them.

THE DEFECT THIS ROUND EXISTS TO PREVENT is a dropped label. The vendor
chart elides -- "0x45 'E' . 0x4E 'N' . 0x4..." -- and the old native
guide renderer skipped the draw entirely when the text was too wide,
rendering an empty box. L5 and L6 make that unrepresentable.
"""
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)

import cs_pure_eval as E  # noqa: E402

RIBBON = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting.Native",
                      "NativeDecodeRibbon.cs")
SURFACE = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting.Native",
                       "NativeChartSurface.cs")

IMPL = E.load(RIBBON, required=("Compute", "TrySpan", "TryCell", "LabelWidth",
                                "BandFitsText", "TryFrameEdge", "TryByteEdge",
                                "SnapHairline"))

RESULTS = []


def law(ok, text, detail=""):
    RESULTS.append((bool(ok), text, detail))


def read(path):
    with open(path, encoding="utf-8-sig") as handle:
        return handle.read()


# --------------------------------------------------------------------
# The independent model. Written from the rules, not from the C#.
# --------------------------------------------------------------------
HEADER_H, CELL_H, GAP = 16.0, 14.0, 2.0
TOP_INSET, BOTTOM_INSET, PAD_X = 2.0, 3.0, 3.0
MIN_LABEL_W, MIN_ROW_H = 14.0, 24.0


def model_compute(row_top, row_height, x0, x1, want_cells):
    """Returns (header, cells) as (x, y, w, h) or None."""
    for v in (row_top, row_height, x0, x1):
        if v != v or v in (float("inf"), float("-inf")):
            return None, None
    width = x1 - x0
    if width <= 0.0 or row_height < MIN_ROW_H:
        return None, None
    ceiling = row_height * 0.5
    top = row_top + TOP_INSET
    if want_cells and HEADER_H + GAP + CELL_H + BOTTOM_INSET <= ceiling:
        return ((x0, top, width, HEADER_H),
                (x0, top + HEADER_H + GAP, width, CELL_H))
    if HEADER_H + BOTTOM_INSET <= ceiling:
        return (x0, top, width, HEADER_H), None
    return None, None


def has(rect):
    """The C# property, restated. cs_pure_eval models fields, not
    properties, so the mirror computes these the way the struct declares
    them -- and L15 pins that the declaration still says so. A helper
    that drifted from the property it stands for would be checking
    nothing."""
    return rect is not None and rect.Width > 0.0 and rect.Height > 0.0


def as_tuple(rect):
    if rect is None:
        return None
    if rect.Width <= 0.0 or rect.Height <= 0.0:
        return None
    return (rect.Left, rect.Top, rect.Width, rect.Height)


# --------------------------------------------------------------------
# L1 differential: the shipped arithmetic against the model
# --------------------------------------------------------------------
HEIGHTS = (0.0, 12.0, 23.9, 24.0, 30.0, 37.9, 38.0, 41.0, 70.0, 120.0, 400.0)
WIDTHS = (0.0, 0.5, 13.0, 14.0, 60.0, 500.0)

bad = []
for rh in HEIGHTS:
    for w in WIDTHS:
        for cells in (False, True):
            for top in (0.0, 37.5, 200.0):
                got = IMPL["Compute"](top, rh, 10.0, 10.0 + w, cells)
                want_h, want_c = model_compute(top, rh, 10.0, 10.0 + w, cells)
                if as_tuple(got.Header) != want_h or as_tuple(got.CellRow) != want_c:
                    bad.append((top, rh, w, cells,
                                as_tuple(got.Header), want_h,
                                as_tuple(got.CellRow), want_c))
law(not bad,
    "L1 the shipped ribbon arithmetic and an independently written model agree "
    "on both rows, at every row height, frame width and option -- the model is "
    "only evidence while something keeps it honest about the real code",
    "%d disagreements, first %s" % (len(bad), bad[0]) if bad
    else "%d combinations agree" % (len(HEIGHTS) * len(WIDTHS) * 2 * 3))

# L2: the two rows never overlap, and the cell row never precedes the header.
bad = []
for rh in HEIGHTS:
    for top in (0.0, 50.0):
        got = IMPL["Compute"](top, rh, 0.0, 300.0, True)
        if has(got.Header) and has(got.CellRow):
            if got.CellRow.Top < got.Header.Bottom:
                bad.append(("overlap", rh, got.Header.Bottom, got.CellRow.Top))
            if got.CellRow.Top - got.Header.Bottom < GAP - 1e-9:
                bad.append(("gap", rh, got.CellRow.Top - got.Header.Bottom))
law(not bad,
    "L2 the cell strip clears the header by a real gap -- two touching bands "
    "read as one, which is the complaint this engine already answered once for "
    "lane rows and must not reintroduce one level down",
    str(bad[:3]) if bad else "strict gap of %.1f held everywhere" % GAP)

# L3: cells are surrendered before the header; a header is never absent
# while cells are present.
bad = []
for rh in HEIGHTS:
    got = IMPL["Compute"](0.0, rh, 0.0, 300.0, True)
    if has(got.CellRow) and not has(got.Header):
        bad.append(rh)
law(not bad,
    "L3 the elaboration is surrendered before the thing it elaborates -- a byte "
    "strip with no frame header above it would be a row of numbers belonging to "
    "nothing",
    str(bad) if bad else "no height yields orphan cells")

# L4: the ribbon never takes more than half its row -- an annotation that
# leaves the trace nowhere to go has defeated itself.
bad = []
for rh in HEIGHTS:
    got = IMPL["Compute"](0.0, rh, 0.0, 300.0, True)
    if not has(got.Header) and not has(got.CellRow):
        continue
    bottom = got.CellRow.Bottom if has(got.CellRow) else got.Header.Bottom
    if bottom - 0.0 > rh * 0.5 + 1e-9:
        bad.append((rh, bottom))
law(not bad,
    "L4 the ribbon never consumes more than half its lane row -- the trace it "
    "annotates is the data, and an annotation that buries the signal has "
    "defeated its own purpose",
    str(bad) if bad else "every layout left at least half the row to the trace")

# --------------------------------------------------------------------
# L5/L6 the dropped-label defect
# --------------------------------------------------------------------
widths = [0.0, 1.0, 13.9, 14.0, 20.0, 200.0]
bad = []
for w in widths:
    band = E.Rect(0.0, 0.0, w, 16.0)
    got = IMPL["LabelWidth"](band)
    want = 0.0 if w < MIN_LABEL_W else max(0.0, w - 2.0 * PAD_X)
    if abs(got - want) > 1e-9:
        bad.append((w, got, want))
    if got < 0.0:
        bad.append(("negative", w, got))
law(not bad,
    "L5 a band wide enough for text reports a POSITIVE elision width rather "
    "than a verdict -- the caller is told how much room there is, never whether "
    "to bother, because 'whether to bother' is how a label gets dropped",
    str(bad) if bad else "widths %s behave" % (widths,))

surface = read(SURFACE)
stripped = re.sub(r"//[^\n]*", "", surface)
stripped = re.sub(r"/\*.*?\*/", "", stripped, flags=re.S)
# The old defect, verbatim: a width test guarding the draw of a guide label.
# PIN THE BEHAVIOUR, NOT THE OLD SPELLING OF IT. The first version of
# this law matched the defect's exact original text, so re-adding the
# same guard as an EXTRA condition walked straight past it -- the
# control caught that on its first run. Any comparison against the
# text's own width, anywhere near the draw, is the defect.
dropped = re.search(r"text\.Width\s*(?:<|<=|>|>=)", stripped) \
    or re.search(r"(?:<|<=|>|>=)\s*text\.Width", stripped)
# A BARE NEEDLE IS SATISFIED BY A DUPLICATE. R675's chrome also elides,
# so "CharacterEllipsis appears in the surface" stayed true after the
# guide path lost its own call -- the control caught that too. Pin the
# ellipsis to THIS draw by requiring it inside the block that asked the
# ribbon how much room it had.
guide = stripped.find("NativeDecodeRibbon.LabelWidth")
elided = (guide >= 0
          and "TextTrimming.CharacterEllipsis" in stripped[guide:guide + 600])
law(dropped is None and elided,
    "L6 the guide renderer no longer SKIPS a label that does not fit -- the "
    "vendor chart elides with an ellipsis and shows the protocol, the preset "
    "and the first bytes; the old code drew an empty box and the user could see "
    "that something decoded but not what",
    ("a width comparison against text.Width guards the draw again"
     if dropped else "elision was removed from the surface") if (dropped or not elided)
    else "no width-guarded draw; the label is elided with an ellipsis")

# --------------------------------------------------------------------
# L7 spans: clipping is reported, never faked
# --------------------------------------------------------------------
plot = E.Rect(100.0, 0.0, 400.0, 300.0)
cases = [
    (0.25, 0.75, True, 200.0, 400.0, False, False),
    (-1.0, 0.5, True, 100.0, 300.0, True, False),
    (0.5, 9.0, True, 300.0, 500.0, False, True),
    (-1.0, 9.0, True, 100.0, 500.0, True, True),
    (2.0, 3.0, False, 0.0, 0.0, False, False),
    (-3.0, -2.0, False, 0.0, 0.0, False, False),
    (0.5, 0.5, False, 0.0, 0.0, False, False),
    (0.75, 0.25, False, 0.0, 0.0, False, False),
]
bad = []
for start, end, ok, ex0, ex1, cs, ce in cases:
    got = IMPL["TrySpan"](plot, 0.0, 1.0, start, end)
    if got[0] != ok:
        bad.append(("ok", start, end, got[0], ok))
    elif ok and (abs(got[1] - ex0) > 1e-9 or abs(got[2] - ex1) > 1e-9
                 or got[3] != cs or got[4] != ce):
        bad.append(("value", start, end, got[1:], (ex0, ex1, cs, ce)))
law(not bad,
    "L7 a clipped end is REPORTED as clipped -- a frame running off the left of "
    "the viewport must not grow a start cap it never had, which would tell the "
    "eye the capture began exactly there",
    str(bad) if bad else "%d span cases exact" % len(cases))

# L8: a cell is clamped to its frame's strip, or refused outright.
row = E.Rect(100.0, 50.0, 200.0, 14.0)
bad = []
for x0, x1, ok in ((110.0, 150.0, True), (50.0, 150.0, True),
                   (250.0, 400.0, True), (0.0, 50.0, False),
                   (400.0, 500.0, False), (150.0, 150.0, False),
                   (160.0, 120.0, False)):
    got = IMPL["TryCell"](row, x0, x1)
    if got[0] != ok:
        bad.append((x0, x1, got[0], ok))
        continue
    if ok:
        cell = got[1]
        if cell.Left < row.Left - 1e-9 or cell.Right > row.Right + 1e-9:
            bad.append(("escaped", x0, x1, cell.Left, cell.Right))
        if abs(cell.Top - row.Top) > 1e-9 or abs(cell.Height - row.Height) > 1e-9:
            bad.append(("row", x0, x1))
law(not bad,
    "L8 a byte cell is clamped inside its own frame's strip or refused -- a cell "
    "drawn past its frame makes the ribbon claim the frame covers time it does "
    "not, and the metadata is then arguing with itself on screen",
    str(bad) if bad else "7 cell cases clamp or refuse correctly")

# L9: frame edges span the plot; byte edges span only their lane.
plot = E.Rect(100.0, 10.0, 400.0, 300.0)
fe = IMPL["TryFrameEdge"](plot, 250.0)
be = IMPL["TryByteEdge"](plot, 250.0, 60.0, 40.0)
ok = (fe[0] and abs(fe[1].Y - plot.Top) < 1e-9 and abs(fe[2].Y - plot.Bottom) < 1e-9
      and be[0] and abs(be[1].Y - 60.0) < 1e-9 and abs(be[2].Y - 100.0) < 1e-9)
outside = (not IMPL["TryFrameEdge"](plot, 99.0)[0]
           and not IMPL["TryFrameEdge"](plot, 501.0)[0])
# A row that STRADDLES the top of the plot is clamped to it; a row
# entirely above the plot has no visible part and is refused. The first
# version of this law asserted the second case should clamp, which would
# have demanded a zero-height line drawn at the plot edge -- the mirror
# was wrong, not the implementation, and it is recorded here because
# "the control may be wrong" is the lesson that keeps costing rounds.
straddle = IMPL["TryByteEdge"](plot, 250.0, -100.0, 200.0)
above = IMPL["TryByteEdge"](plot, 250.0, -100.0, 80.0)
ok_clamp = (straddle[0] and abs(straddle[1].Y - plot.Top) < 1e-9
            and abs(straddle[2].Y - 100.0) < 1e-9 and not above[0])
law(ok and outside and ok_clamp,
    "L9 a frame boundary runs the whole plot and a byte boundary runs only its "
    "lane -- a full-height rule for a byte would claim every other lane shares "
    "that boundary, and an edge outside the plot is refused rather than drawn "
    "over the chrome",
    "frame=%s byte=%s outside-refused=%s straddle-clamped=%s above-refused=%s"
    % (fe[0], be[0], outside, straddle[0], not above[0]))

# L10: non-finite inputs yield nothing, never a NaN rectangle.
bad = []
nan, inf = float("nan"), float("inf")
for args in ((nan, 80.0, 0.0, 100.0, True), (0.0, nan, 0.0, 100.0, True),
             (0.0, 80.0, nan, 100.0, True), (0.0, 80.0, 0.0, nan, True),
             (inf, 80.0, 0.0, 100.0, True), (0.0, inf, 0.0, 100.0, True)):
    got = IMPL["Compute"](*args)
    if has(got.Header) or has(got.CellRow):
        bad.append(args)
for args in ((plot, nan, 1.0, 0.0, 1.0), (plot, 0.0, 1.0, nan, 1.0),
             (plot, 0.0, 1.0, 0.0, inf)):
    if IMPL["TrySpan"](*args)[0]:
        bad.append(("span", args[1:]))
law(not bad,
    "L10 a non-finite input yields nothing rather than a NaN rectangle -- one "
    "NaN coordinate poisons every coordinate derived from it and the failure "
    "surfaces somewhere else entirely",
    str(bad) if bad else "every non-finite input refused")

# L11: hairline snapping, same law as the chrome's.
bad = []
for value, dpi, want in ((10.0, 1.0, 10.5), (10.4, 1.0, 10.5), (10.6, 1.0, 11.5),
                         (10.0, 2.0, 10.25)):
    got = IMPL["SnapHairline"](value, dpi)
    if abs(got - want) > 1e-9:
        bad.append((value, dpi, got, want))
if IMPL["SnapHairline"](nan, 1.0) == IMPL["SnapHairline"](nan, 1.0):
    bad.append("NaN should pass through as NaN")
law(not bad,
    "L11 a one-pixel rule is snapped to a half device pixel -- an integer "
    "coordinate straddles two device rows and renders as two grey smears, which "
    "is most of why a thin guide looks blurry",
    str(bad) if bad else "4 snap cases plus NaN passthrough")

# L12: every constant the model used is the one the source declares.
declared = dict((m.group(1), float(m.group(2)))
                for m in re.finditer(
                    r"public const double (\w+)\s*=\s*([-\d.]+)", read(RIBBON)))
expect = {"HeaderRowHeight": HEADER_H, "CellRowHeight": CELL_H, "RowGap": GAP,
          "TopInset": TOP_INSET, "BottomInset": BOTTOM_INSET,
          "TextPadX": PAD_X, "MinLabelWidth": MIN_LABEL_W,
          "MinRowHeight": MIN_ROW_H}
mismatch = [(k, declared.get(k), v) for k, v in expect.items()
            if declared.get(k) != v]
law(not mismatch,
    "L12 every measurement this model used is the one the source declares -- a "
    "ribbon whose numbers live in two places will disagree with itself",
    str(mismatch) if mismatch else "%d constants match" % len(expect))

# L13: the ribbon reads no clock, no DPI, no control state.
body = re.sub(r"//[^\n]*", "", read(RIBBON))
body = re.sub(r"/\*.*?\*/", "", body, flags=re.S)
impure = [n for n in ("DateTime", "Environment.TickCount", "Stopwatch",
                      "VisualTreeHelper", "ActualWidth", "ActualHeight",
                      "DrawingContext", "Dispatcher", "Random")
          if re.search(r"\b%s\b" % re.escape(n), body)]
law(not impure,
    "L13 the ribbon reads no clock, no DPI and no control state -- it is pure "
    "arithmetic, which is the only reason this model can execute it at all",
    str(impure) if impure else "no impure reference")

# L14: the surface routes ribbon geometry through this file and nowhere else.
# Counting the TYPE NAME is satisfied by any one surviving call, so
# replacing the geometry with inline arithmetic while leaving a single
# unrelated call behind escaped this law until the control found it.
# Name the calls the surface is required to make.
needed = ("NativeDecodeRibbon.LabelWidth", "NativeDecodeRibbon.BandFitsText")
absent = [n for n in needed if n not in stripped]
own = len(re.findall(r"NativeDecodeRibbon\.", stripped))
law(not absent,
    "L14 the surface actually CALLS the ribbon module -- a pure file nothing "
    "consults is a very well tested piece of dead code, and this engine has "
    "shipped one of those before",
    ("missing: %s" % absent) if absent else
    "%d call sites, including LabelWidth and BandFitsText" % own)


law(MIN_LABEL_W > 2.0 * PAD_X,
    "L16 the narrow-band floor exceeds the padding it must cover -- this is "
    "what makes LabelWidth's clamp unreachable rather than merely unused, and "
    "the day someone lowers the floor the clamp becomes the only thing "
    "standing between a renderer and a negative width",
    "MinLabelWidth %.1f > 2 x TextPadX %.1f" % (MIN_LABEL_W, 2.0 * PAD_X))

ribbon_src = re.sub(r"//[^\n]*", "", read(RIBBON))
props = {
    "HasHeader": r"HasHeader\s*\{\s*get\s*\{\s*return Header\.Width > 0\.0 && Header\.Height > 0\.0;",
    "HasCells": r"HasCells\s*\{\s*get\s*\{\s*return CellRow\.Width > 0\.0 && CellRow\.Height > 0\.0;",
    "IsEmpty": r"IsEmpty\s*\{\s*get\s*\{\s*return !HasHeader && !HasCells;",
}
missing = [k for k, pat in props.items() if not re.search(pat, ribbon_src)]
law(not missing,
    "L15 the struct's own predicates still mean what this model assumed -- the "
    "evaluator models fields and not properties, so the one place the mirror "
    "restates the implementation is pinned to the implementation's text",
    str(missing) if missing else "HasHeader, HasCells and IsEmpty verbatim")


def main():
    width = 70
    print("=" * width)
    print("mirror_r676_decode_ribbon: the ribbon the Encoder chart draws")
    print("=" * width)
    for ok, text, detail in RESULTS:
        print("   [%s] %s" % ("ok" if ok else "FAIL", text))
        if detail:
            print("          %s" % detail)
    passed = sum(1 for ok, _t, _d in RESULTS if ok)
    print()
    print("=" * width)
    print("mirror_r676_decode_ribbon: %d/%d laws hold" % (passed, len(RESULTS)))
    print("=" * width)
    return 0 if passed == len(RESULTS) else 1


if __name__ == "__main__":
    sys.exit(main())
