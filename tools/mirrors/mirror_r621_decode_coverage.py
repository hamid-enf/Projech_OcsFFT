#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R621 — §25.4 items 2 and 3: WHICH part of the record gets decoded.

Neither defect produced an error. Both produced a decode table that was
quietly about the wrong samples, which is indistinguishable from "the
decode is garbage" at the bench.

  item 2 — a LIVE plan must keep the NEWEST windows, not the oldest.
  item 3 — a capture gap must not end the SPI decode for the rest of
           the record when no CS is mapped.
"""
import io, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC  = os.path.join(ROOT, "OcsFFT_Solution", "src")
LA   = os.path.join(SRC, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs")
SPI  = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "SpiDecoder.cs")
PLAN = os.path.join(SRC, "OcsFFT.Core", "Signals", "DeepDecodePlanner.cs")
CASES = os.path.join(SRC, "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")

def strip(src):
    out, i, n = [], 0, len(src)
    while i < n:
        c = src[i]
        if c == '/' and i + 1 < n and src[i+1] == '/':
            j = src.find('\n', i); j = n if j < 0 else j
            out.append(' ' * (j - i)); i = j
        elif c == '/' and i + 1 < n and src[i+1] == '*':
            j = src.find('*/', i + 2); j = n if j < 0 else j + 2
            out.append(re.sub(r'[^\n]', ' ', src[i:j])); i = j
        elif c == '"':
            j = i + 1
            while j < n and src[j] != '"':
                if src[j] == '\\': j += 1
                j += 1
            j = min(j + 1, n)
            out.append(re.sub(r'[^\n]', ' ', src[i:j])); i = j
        else:
            out.append(c); i += 1
    return ''.join(out)

def main():
    for p in (LA, SPI, PLAN, CASES):
        if not os.path.isfile(p):
            print("mirror_r621: missing " + os.path.basename(p)); return 1
    la_raw = io.open(LA, encoding="utf-8-sig", newline="").read()
    spi_raw = io.open(SPI, encoding="utf-8-sig", newline="").read()
    la, spi, plan = strip(la_raw), strip(spi_raw), strip(
        io.open(PLAN, encoding="utf-8-sig", newline="").read())
    laws, bad = [], []
    def law(name, ok, detail=""):
        laws.append(name)
        if not ok: bad.append(name + ((" -- " + detail) if detail else ""))

    # ---------------- item 2 ------------------------------------------------
    law("r621: the planner still offers a newest-first scope",
        "NewestWindows" in plan)
    law("r621: WholeRecord really is oldest-first",
        re.search(r'else\s*\{\s*first = 0;\s*\}', plan) is not None,
        "the whole point of item 2 is that first = 0 is the oldest run")
    # R666 (A-PC-03) repoint: the ternary moved from the SCOPE argument to
    # the PLANNER itself -- live still asks for the newest windows, and the
    # frozen path now runs the resumable sweep (oldest-first AND carrying a
    # cursor, so the record is covered across passes instead of the same
    # oldest 4,096 windows forever). The law of item 2 is unchanged.
    law("r621: a live decode plan asks for the NEWEST windows",
        re.search(r'DeepDecodePlan decodePlan = liveSnapshot\s*\?\s*DeepDecodePlanner\.Build\(',
                  la) is not None
        and "DecodeScope.NewestWindows," in la,
        "WholeRecord on a live capture decodes the far end of the span while "
        "the chart draws the near end")
    law("r621: a frozen capture still decodes oldest-first",
        re.search(r':\s*DeepDecodePlanner\.BuildSweep\(', la) is not None
        and "_decodeSweepCursor," in la,
        "R666: the frozen branch is the sweep, which starts at the oldest "
        "undecoded window and reports where the next pass resumes")
    # the budget must still be stated to the user
    law("r621: an incomplete plan still says so",
        "INCOMPLETE" in io.open(PLAN, encoding="utf-8-sig", newline="").read())
    law("r621: the window budget is unchanged",
        "public const int DefaultMaxWindows = 4096;" in plan,
        "item 2 is about WHICH windows, not how many")

    # ---------------- item 3 ------------------------------------------------
    law("r621: the latch that skipped every remaining SAMPLE is gone",
        "unalignedWithoutCs" not in spi,
        "it was set at the first seam and never cleared, so the whole "
        "post-seam segment vanished, bit guides included")
    law("r621: a gap with no CS is counted",
        "gapResumesWithoutCs++" in spi)
    law("r621: and the decode resumes rather than stopping",
        not re.search(r'if \(\w*[Uu]naligned\w*\) continue;', spi))
    # R621b -- CORRECTING R621, which his self-test caught. A gap destroys
    # the word phase but not the bit cells, and those are separable.
    law("r621b: a gap with no CS stops WORDS",
        re.search(r'gapResumesWithoutCs\+\+;\s*wordsUnframed = true;', spi) is not None,
        "an unknown number of bits is missing, so restarting the bit count "
        "produces BIT-ROTATED bytes -- wrong values that merely look hedged")
    # R713 counts only words owned by this decode window. The old one-line
    # guard is now a braced branch, but emission remains in the ELSE branch.
    law("r621b: no word is emitted from a phase the gap destroyed",
        re.search(r'if \(wordsUnframed\)\s*\{\s*'
                  r'if \(result\.CountsSample\(start\)\) '
                  r'unframedWordsSuppressed\+\+;\s*\}\s*else if ', spi) is not None)
    law("r621b: but the bit guides keep being drawn",
        "bitCells.Add" in spi and not re.search(r'if \(wordsUnframed\) continue;', spi),
        "a bit cell is observed fact and does not depend on word framing; "
        "that is the half of the post-seam segment that IS recoverable")
    law("r621b: the suppressed words are counted, not quietly dropped",
        "unframedWordsSuppressed++" in spi
        and "unframedWordsSuppressed }" in spi,
        "R625 moved this count out of the rendered sentence and into the "
        "structured counted-warning channel so merged windows can add it; "
        "it must still be incremented AND still reach the owner")
    law("r621b: his audit law is still asserted by the self-test",
        "SPI without CS does not invent word alignment after a capture gap"
        in io.open(CASES, encoding="utf-8-sig", newline="").read(),
        "the mirror and the self-test must agree about this, or one of them "
        "is decoration")
    # THE INVARIANT RESUMING DEPENDS ON: alignmentUncertain, once true for a
    # cs == null capture, is never cleared. Checked structurally rather than
    # by nearby text, because the two real sites prove it in different ways.
    clears = [m.start() for m in re.finditer(r'alignmentUncertain = false;', spi)]
    law("r621: exactly the two known clearing sites exist", len(clears) == 2,
        "found %d -- a new one must be re-examined against the cs == null "
        "invariant by hand" % len(clears))
    ok_sites = 0
    for pos in clears:
        before = spi[:pos]
        guard = before.rfind("if (cs != null")
        neg = before.rfind("if (cs == null)")
        if guard > neg:
            ok_sites += 1                      # site inside an explicit cs != null test
        elif neg >= 0 and "else" in before[neg:]:
            ok_sites += 1                      # site inside the else of if (cs == null)
    law("r621: every clearing site is unreachable when cs is null",
        ok_sites == len(clears),
        "that invariant is WHY resuming after a gap is safe; if it breaks, "
        "so does item 3")
    law("r621: the user is told how many gaps were crossed blind",
        "capture gap(s) crossed with no CS mapped" in spi_raw)

    # ---------------- item 4: the silent duty gate ---------------------------
    law("r621: the duty gate records that it withheld a refresh",
        re.search(r'if \(now < _liveDecodeNextAllowedMs\) \{ _liveDecodePending = true; return; \}',
                  la) is not None,
        "a refusal that leaves no trace cannot be reported")
    law("r621: the designed 2 Hz floor is NOT reported as staleness",
        re.search(r'if \(now - _lastLiveDecodeScheduleMs < 500\) return;', la) is not None,
        "flagging the ordinary cadence would make the warning permanent "
        "and therefore meaningless")
    # NOTE: `la` is comment-stripped, so these two match the raw text --
    # they are about a specific site, identified by its comment.
    law("r621: a completed pass clears the held-refresh flag",
        "_liveDecodePending = false;     // R621: the held refresh ran" in la_raw)
    law("r621: a completed pass stamps when the table was built",
        "_lastDecodeCompletedMs = _liveClock.ElapsedMilliseconds;" in la)
    law("r621: the status line states the table's age",
        "table is " in la_raw and "s old" in la_raw)
    law("r621: and says so when a refresh is being held",
        "refresh pending" in la_raw)
    law("r621: the age is quiet during normal operation",
        re.search(r'if \(ageMs >= 1500L\)', la) is not None,
        "1.5 s is three normal cadences; below that there is nothing to say")
    law("r621: the live tick repaints the age without running a decode",
        re.search(r'_liveDecodePending && _liveClock\.IsRunning', la) is not None,
        "only a decode used to repaint this, and a decode is exactly what "
        "the gate is withholding -- the age could never appear when it mattered")
    law("r621: that repaint is throttled, not every frame",
        re.search(r'paintNow - _lastStalenessPaintMs >= 500L', la) is not None,
        "the tick is 33 ms; repainting every frame would reopen the cost "
        "the duty gate exists to close")
    law("r621: a new run starts with no staleness history",
        all(s in la_raw for s in ("_liveDecodePending = false;         // R621: no held refresh yet",
                                  "_lastDecodeCompletedMs = 0L;", "_lastStalenessPaintMs = 0L;")))

    for b in bad: print("  [FAIL] " + b)
    print("mirror_r621_decode_coverage: %d/%d" % (len(laws) - len(bad), len(laws)))
    return 1 if bad else 0

if __name__ == "__main__":
    sys.exit(main())
