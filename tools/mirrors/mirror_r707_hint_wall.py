# -*- coding: utf-8 -*-
"""R707 mirror -- the LA status line stops growing, and the caveats get a
drawer instead of the window.

HIS REPORT: seven "Decoded 1 instance(s) ... sweep: 2 of 2 windows this
pass" blocks stacked behind ONE live-capture caveat, and the complaint
that they "become so many that they take over the whole page".

Those seven are not seven messages. They are seven successive decode
passes, each of which had appended itself to the one before:

    RunDecodersCore : HintBase = HintText.Text            (a snapshot)
    ApplyDecodePass : HintText.Text = HintBase + " . " + passSummary
    _autoDecodeTimer: every 200 ms for as long as Live runs

RunDecodersCore returns null on the async path, so the timer's own
`if (summary != null) HintText.Text = summary;` never fires, and nothing
else rewrites the line between passes. From the second pass onward the
"base" IS the previous pass's output. The line grows without bound --
about 3 575 characters per second -- and WPF re-measures a wrapped
TextBlock of that size on the UI thread at 5 Hz, which is the same UI
thread R609's duty gate exists to protect.

D-3 banned this class once already, when the wall was BuildInfo.Tag. It
came back dynamic. So the repair is in three parts and this mirror holds
all three:

  1. THE ROOT. A pass must never mistake its own output for a base.
  2. THE CEILING. HintText lives in a MaxHeight scroller, so none of the
     147 assignments in that window can move the layout again.
  3. THE DRAWER. The advisories are kept verbatim, folded only where
     identical, shut by default, and COUNTED in the headline -- because a
     caveat the reader cannot see is a caveat this product may not have.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r707_hint_wall.py
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
VIEWS = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views")
CS = os.path.join(VIEWS, "LogicAnalyzerWindow.xaml.cs")
XAML = os.path.join(VIEWS, "LogicAnalyzerWindow.xaml")

PASS = 0
FAIL = 0


def check(ok, label, detail=""):
    global PASS, FAIL
    if ok:
        PASS += 1
        print("PASS  " + label)
    else:
        FAIL += 1
        print("FAIL  " + label + ("   [" + detail + "]" if detail else ""))


def read(path):
    with io.open(path, encoding="utf-8-sig") as handle:
        return handle.read()


def strip_cs_comments(text):
    """Structural greps must run on CODE. The repair DOCUMENTS the defect
    it removed, quoting `HintBase = HintText.Text` in the comment that
    explains why it is gone -- a raw absence grep would find the
    explanation and report a fault that is not there."""
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def strip_xml_comments(text):
    return re.sub(r"<!--.*?-->", "", text, flags=re.S)


print("=" * 70)
print("R707 -- the status line stops growing; the caveats get a drawer")
print("=" * 70)

src = read(CS)
code = strip_cs_comments(src)
xaml_src = read(XAML)
xaml = strip_xml_comments(xaml_src)

# ---------------------------------------------------------------- A
print("\n--- A. THE ROOT: a pass cannot mistake its own output for a base ---")

check("HintBase = HintText.Text" not in code,
      "the pass no longer snapshots the base out of the control it is "
      "about to overwrite (the comment explaining the removal still "
      "names it, which is why this reads stripped source)")
check("HintBase = CurrentHintBaseR707()" in code,
      "...it asks for the standing base instead")
check("private string CurrentHintBaseR707()" in code
      and "private void RememberHintWrittenByPassR707()" in code,
      "both halves exist: one answers what the base is, the other "
      "records what we wrote")
check("string.Equals(shown, _hintWrittenByPassR707, StringComparison.Ordinal)" in code,
      "the base is decided by comparing against OUR last write -- an "
      "ordinal comparison, because this is identity, not collation")

applier = code[code.find("private void ApplyDecodePass(DecodePass pass)"):]
applier = applier[:applier.find("private string DescribeDecodeSweep")]
ix_write = applier.find("HintText.Text = passSummary;")
ix_remember = applier.find("RememberHintWrittenByPassR707();")
check(ix_write >= 0 and ix_remember > ix_write,
      "the applier prints the headline and THEN records it -- asserted "
      "by position, because recording a value before writing it would "
      "store the previous pass's text and re-arm the growth",
      "write at %d, remember at %d" % (ix_write, ix_remember))

# ---------------------------------------------------------------- B
print("\n--- B. EXECUTED: 300 passes, the old line against the new one ---")

CAVEAT = ("Live: collecting into a 100 MB host-side ring at the requested "
          "2 MS/s, 7-lane capture word (Port H). Press Stop to freeze the "
          "record. Poll gaps are marked; push stops on reported loss. On "
          "host overflow the retained queue prefix can drain before the "
          "error; the missing suffix is unknown. A zero counter does not "
          "prove lossless capture.")
# The two models do not share a summary, and that is half the repair.
# Before R707 the advisories WERE the status line; after it they are in
# the drawer and the line carries a count. Both strings below are copied
# from his report, the first verbatim.
SUMMARY_BEFORE = (
    "Decoded 1 instance(s) . SPI (!) SPI D1: 1 CS-framed transaction(s) "
    "observed. This counts words FRAMED BY AN OBSERVED CS ASSERTION only; "
    "words decoded outside an identified frame are not in it. . SPI (!) SPI "
    "D1: 1 bit-cell guide(s) omitted because a start or end boundary was not "
    "observed; decoded words are unaffected. . SPI (!) Bit cells: MEASURED - "
    "each cell is bounded by the observed SCK edges around the sampling edge. "
    ". SPI (!) This capture has 1 discontinuity/ies; no decoded row crossed "
    "one. . SPI 4 rows . R603 2 decode windows . 4 rows total . Live latest "
    "contiguous 144,802 samples at 2.000 MHz (one band colour per instance; "
    "errors stay red) . sweep: 2 of 2 windows this pass (100.0% of the record)")
SUMMARY_AFTER = (
    "Decoded 1 instance(s) . SPI 4 rows . R603 2 decode windows . 4 rows "
    "total . Live latest contiguous 144,802 samples at 2.000 MHz (one band "
    "colour per instance; errors stay red) . sweep: 2 of 2 windows this pass "
    "(100.0% of the record) . (!) 5 notes - button at right")


def shipped_before_r707(passes):
    """RunDecodersCore + ApplyDecodePass as they stood at R706."""
    hint = CAVEAT
    lengths = []
    for _ in range(passes):
        base = hint                       # HintBase = HintText.Text
        hint = base + "  .  " + SUMMARY_BEFORE   # HintText.Text = base + summary
        lengths.append(len(hint))
    return lengths


def shipped_after_r707(passes):
    """CurrentHintBaseR707 + the headline-only write."""
    hint = CAVEAT
    written = None
    stored = ""
    lengths = []
    bases = []
    for _ in range(passes):
        if written is not None and hint == written:
            base = stored                 # our own handwriting: base unchanged
        else:
            base = hint                   # somebody else spoke: that is the base
            stored = base
        bases.append(base)
        hint = SUMMARY_AFTER              # HintText.Text = passSummary
        written = hint
        lengths.append(len(hint))
    return lengths, bases


old = shipped_before_r707(300)
new, bases = shipped_after_r707(300)

expected = len(CAVEAT) + 300 * (len(SUMMARY_BEFORE) + 5)
check(old[-1] == expected and old[-1] > 150000,
      "the shipped-before line reaches %s characters after 300 passes "
      "(60 s of Live at the 200 ms timer)" % "{:,}".format(old[-1]),
      "only %d" % old[-1])
check(len(set(new)) == 1 and new[0] == len(SUMMARY_AFTER),
      "the repaired line is the same %d characters on pass 1 and on "
      "pass 300" % len(SUMMARY_AFTER),
      "lengths seen: %s" % sorted(set(new))[:5])
growth = (old[1] - old[0]) * 5
check(growth > 700,
      "growth rate before the repair: %s characters per second, without "
      "bound" % "{:,}".format(growth))
check(all(b == CAVEAT for b in bases),
      "...and across all 300 passes the base stays the ONE standing "
      "caveat -- it is never re-derived from our own output")

# ---------------------------------------------------------------- C
print("\n--- C. the base still follows somebody ELSE's write ---")

hint = CAVEAT
written, stored = None, ""
for _ in range(3):
    base = stored if (written is not None and hint == written) else hint
    stored = base
    hint = SUMMARY_AFTER
    written = hint
hint = "Fit: the whole 1.5 s record in view."      # another call site speaks
base = stored if (written is not None and hint == written) else hint
check(base == "Fit: the whole 1.5 s record in view.",
      "when any of the other 147 assignments writes the hint, THAT text "
      "becomes the new base on the next pass -- the rule is 'not our own "
      "handwriting', not 'never change'")

# ---------------------------------------------------------------- D
print("\n--- D. POSITIVE CONTROL: the comparison can fail ---")

check(old != new[:len(old)],
      "the two models disagree, so section B is a result and not two "
      "spellings of one function")


def naive_cap(passes, cap=4000):
    """A plausible wrong repair: keep appending, but truncate."""
    hint = CAVEAT
    for _ in range(passes):
        hint = (hint + "  .  " + SUMMARY_BEFORE)[-cap:]
    return hint


capped = naive_cap(300)
check(not capped.startswith("Decoded"),
      "a truncating 'fix' is caught: capping the tail leaves the reader "
      "mid-sentence and still re-flows a 4 000-character block every "
      "200 ms -- the growth was the bug, not the size", repr(capped[:40]))

# ---------------------------------------------------------------- E
print("\n--- E. THE DRAWER keeps everything, and is counted ---")


def publish(capture_note, notes):
    """PublishHintNotesR707, transliterated."""
    distinct, repeats = [], []
    if capture_note:
        distinct.append("before this decode \u2014 " + capture_note)
        repeats.append(1)
    for note in notes:
        if not note:
            continue
        if note in distinct:
            repeats[distinct.index(note)] += 1
        else:
            distinct.append(note)
            repeats.append(1)
    return distinct, repeats


raw = ["SPI (!) Bit cells: MEASURED",
       "SPI (!) 1 CS-framed transaction(s) observed",
       "SPI (!) Bit cells: MEASURED",
       "SPI (!) Bit cells: MEASURED",
       "SPI (!) this capture has 1 discontinuity/ies"]
distinct, repeats = publish(CAVEAT, raw)

check(set(raw).issubset(set(distinct)),
      "every distinct advisory survives verbatim -- folding is not "
      "dropping")
check(sum(repeats) == len(raw) + 1,
      "...and the repetitions are accounted for, not discarded "
      "(%d entries folded from %d + the standing caveat)"
      % (len(distinct), len(raw)))
check(repeats[distinct.index("SPI (!) Bit cells: MEASURED")] == 3,
      "a caveat raised three times is shown once with a count of 3")
check(distinct[0].startswith("before this decode"),
      "the standing hint is the drawer's first entry and is LABELLED as "
      "what it is, so the drawer is attributable even after the headline "
      "has moved on to a Fit or a rate change")

check("int noteCount = PublishHintNotesR707(pass.HintBase, notes);" in code,
      "the applier publishes the notes and takes the count back")
ix_publish = applier.find("int noteCount = PublishHintNotesR707(")
ix_summary = applier.find('string passSummary = "Decoded "')
check(ix_publish >= 0 and ix_summary > ix_publish,
      "...BEFORE the headline is composed -- asserted by position, since "
      "a count computed afterwards could not appear in it",
      "publish at %d, headline at %d" % (ix_publish, ix_summary))
check('"  \\u00b7  \\u26a0 " + noteCount.ToString(' in code,
      "the headline carries a warning sign and the count, appended to "
      "the pass summary itself")
check('+ (noteCount == 1 ? " note" : " notes")' in code,
      "...singular and plural, because a status line that says '1 notes' "
      "is a status line nobody trusts")

# the advisories must no longer be concatenated into the summary
check('Append(" (!) ").Append(warning)' not in code,
      "the warning loop no longer appends into the status line")
check(code.count("notes.Add(") >= 3,
      "...the three advisory classes all route to the drawer: decoder "
      "warnings, the per-instance guide cap and the spike census",
      "%d notes.Add call sites" % code.count("notes.Add("))

# an ERROR is NOT an advisory
check('summary.Append(decoder.Name).Append(": ").Append(result.Error)' in code,
      "an honest decoder ERROR still goes to the HEADLINE, not the "
      "drawer -- a failed instance is not a caveat")
check("threw" in code and 'summary.Append(decoder.Name).Append(" threw' in code,
      "...and so does a decoder that threw")

# ---------------------------------------------------------------- F
print("\n--- F. THE CEILING: no assignment can move the layout again ---")

m = re.search(r'<ScrollViewer x:Name="HintScroll"([^>]*)>', xaml)
check(m is not None, "HintText lives inside a named scroller")
if m:
    attrs = m.group(1)
    mh = re.search(r'MaxHeight="(\d+)"', attrs)
    check(mh is not None and int(mh.group(1)) <= 40,
          "...with a MaxHeight of %s px -- it must be about two lines at "
          "FontSize 11 and never more than 40, or the ceiling has stopped "
          "being a ceiling" % (mh.group(1) if mh else "none"))
    check('VerticalScrollBarVisibility="Auto"' in attrs,
          "...and a scrollbar when it is needed, so a long hint is "
          "reachable rather than lost")
scroll_at = xaml.find('x:Name="HintScroll"')
hint_at = xaml.find('x:Name="HintText"')
check(0 < scroll_at < hint_at,
      "HintText is INSIDE the scroller, not beside it -- asserted by "
      "position, because a ceiling on a sibling bounds nothing",
      "scroller at %d, HintText at %d" % (scroll_at, hint_at))

m = re.search(r'<ScrollViewer x:Name="HintNotesScroll"([^>]*)>', xaml)
check(m is not None and 'Visibility="Collapsed"' in m.group(1),
      "the drawer is SHUT when the window opens")
check(m is not None and re.search(r'MaxHeight="(\d+)"', m.group(1))
      and int(re.search(r'MaxHeight="(\d+)"', m.group(1)).group(1)) <= 200,
      "...and bounded even when open, so opening it cannot repeat the "
      "problem it was built to fix")
m = re.search(r'<Button x:Name="HintNotesButton"([^>]*)>', xaml, re.S)
check(m is not None and 'Visibility="Collapsed"' in m.group(1),
      "the button hides itself when a pass has nothing to qualify")
check(m is not None and 'Click="OnToggleHintNotesR707"' in m.group(1),
      "...and is wired to the latch")
check("private void OnToggleHintNotesR707(object sender, RoutedEventArgs e)" in code,
      "...which exists")
check("_hintNotesOpenR707" in code
      and "HintNotesScroll.Visibility = distinct.Count > 0 && _hintNotesOpenR707" in code,
      "the drawer's open state survives the next pass -- a decode that "
      "slammed it shut 5 times a second would be worse than the wall")

# D-3's original law must still hold: the hint carries the Id, not the Tag
check(re.search(r"\\.Text\\s*=\\s*[^;\\n]*BuildInfo\\.Tag", code) is None,
      "D-3's law is untouched: no UI .Text assignment in this window "
      "embeds the thousand-word build Tag. (The symbol itself is still "
      "here, once, as the session's AppTag provenance -- which check "
      "#256 explicitly allows, because a record is not a hint.)")
check('HintText.Text = "build " + BuildInfo.Id' in code,
      "...and the hint still carries the round Id (check #256)")

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
