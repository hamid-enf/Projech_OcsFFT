#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R714/R715 mirror — what the product says about what it drew, measured,
kept and refused.

Four findings from the v2 audit, all of them about a sentence rather than a
number:

  C/M1  The digital chart draws at most 240 decoder boxes. Past that,
        DecoderBandPolicy.Limit keeps every (n/240)th band — a UNIFORM
        SUBSAMPLE that drops error bands as readily as ordinary ones — and
        said nothing. R714 publishes offered/drawn/subsampled from the chart
        and makes the headline confess, but only when the subsample actually
        cut.

  C/M3  "ms/pass" is `now - applyStartMs` measured inside ApplyDecodeResult,
        which is UI-thread view assembly. The decode itself ran on a worker
        before that method was entered. R714 relabels it and replaces a
        remedy ("narrow the decode span") that could not move the number.

  C/M4  `_laneEdges` was written on every pass and read by nothing, while a
        safety comment cited it as the reason the readouts stay exact under
        pooling. R715 deletes the field and re-grounds the comment on
        `_retainedWords`, which is what actually provides the guarantee.

  E/M8  Hardware parity refuses any block above 16,384, and the shipped
        default is 65,536 — so the first thing a user saw after ticking the
        box was a refusal at a setting they never chose. R715 keeps the
        refusal (clamping would silently break parity) and makes it name the
        two blocks that fit.

LAYERS, per the standing doctrine:
  A  transliterate Limit and the gate into Python, with controls that
     reproduce the pre-fix behaviour (silence, and the dropped error band).
  B  read the C# with comments stripped, asserting GATES and ABSENCES, not
     the mere presence of a line.
  C  interpret the self-test card's own statements in source order, failing
     on anything unparsed.
  C7 prove those statements are two-sided — every quantity equated or
     bounded on both ends, every control pinned to the defect's own number.
"""
import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
CHART = os.path.join(SRC, "OcsFFT.Charting", "Views", "DigitalLaneChart.xaml.cs")
POLICY = os.path.join(SRC, "OcsFFT.Charting", "Views", "DecoderBandPolicy.cs")
LAW = os.path.join(SRC, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs")
FFTW = os.path.join(SRC, "OcsFFT.App", "Views", "FftAnalyzerWindow.xaml.cs")
CASES = os.path.join(SRC, "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")
SELFTEST = os.path.join(SRC, "OcsFFT.Core", "SelfTest", "SelfTest.cs")

PASS = []
FAIL = []


def check(ok, label, detail=""):
    (PASS if ok else FAIL).append(label)
    if not ok:
        print("[FAIL] %s%s" % (label, ("  <- " + detail) if detail else ""))


def read(path):
    try:
        return io.open(path, encoding="utf-8-sig").read()
    except IOError:
        return None


def code_only(text):
    """Strip // and /* */ so a law can never be satisfied by a comment."""
    out = []
    i, n = 0, len(text)
    in_s = in_c = in_v = False
    while i < n:
        c = text[i]
        nxt = text[i + 1] if i + 1 < n else ""
        if in_s:
            if c == "\\" and not in_v:
                out.append("  ")
                i += 2
                continue
            if c == '"':
                in_s = in_v = False
            out.append(c)
            i += 1
            continue
        if in_c:
            if c == "\\":
                out.append("  ")
                i += 2
                continue
            if c == "'":
                in_c = False
            out.append(c)
            i += 1
            continue
        if c == "/" and nxt == "/":
            while i < n and text[i] != "\n":
                i += 1
            continue
        if c == "/" and nxt == "*":
            i += 2
            while i + 1 < n and not (text[i] == "*" and text[i + 1] == "/"):
                i += 1
            i += 2
            continue
        if c == '"':
            in_s = True
            in_v = text[max(0, i - 1)] == "@"
            out.append(c)
            i += 1
            continue
        if c == "'":
            in_c = True
            out.append(c)
            i += 1
            continue
        out.append(c)
        i += 1
    return "".join(out)


def body_of(text, signature, span=6000):
    """The brace-balanced body following `signature` — never 'the next N chars'."""
    at = text.find(signature)
    if at < 0:
        return None
    start = text.find("{", at)
    if start < 0 or start - at > span:
        return None
    depth, i = 0, start
    while i < len(text):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if depth == 0:
                return text[start:i + 1]
        i += 1
    return None


# =====================================================================
# SECTION 0 — the files are here
# =====================================================================
print("== Section 0: the files ==")
chart_raw, policy_raw = read(CHART), read(POLICY)
law_raw, fftw_raw = read(LAW), read(FFTW)
cases_raw, st_raw = read(CASES), read(SELFTEST)
for name, raw in (("DigitalLaneChart", chart_raw), ("DecoderBandPolicy", policy_raw),
                  ("LogicAnalyzerWindow", law_raw), ("FftAnalyzerWindow", fftw_raw),
                  ("SelfTestCases", cases_raw), ("SelfTest", st_raw)):
    check(raw is not None, "R714 %s.cs is readable" % name)
if any(x is None for x in (chart_raw, policy_raw, law_raw, fftw_raw, cases_raw, st_raw)):
    print("\n%d pass, %d fail — cannot continue without the sources" % (len(PASS), len(FAIL)))
    sys.exit(1)

chart, policy = code_only(chart_raw), code_only(policy_raw)
law, fftw = code_only(law_raw), code_only(fftw_raw)
cases, st = code_only(cases_raw), code_only(st_raw)

# The stripper is itself controlled: _laneEdges now appears ONLY in prose.
check(chart_raw.count("_laneEdges") == 3 and chart.count("_laneEdges") == 0,
      "R715 code_only() works here — _laneEdges survives 3x in comments and "
      "0x in code, which is exactly the shape of a deleted field",
      "raw %d stripped %d" % (chart_raw.count("_laneEdges"), chart.count("_laneEdges")))


# =====================================================================
# SECTION A — transliterate the mechanism, with controls
# =====================================================================
print("== Section A: the mechanism, modelled ==")


def limit(bands, budget):
    """DecoderBandPolicy.Limit."""
    if not bands or budget <= 0:
        return []
    if len(bands) <= budget:
        return bands
    return [bands[(i * len(bands)) // budget] for i in range(budget)]


def speaks(subsampled, drawn, offered):
    """The gate inside DescribeBandBudgetR714."""
    return bool(subsampled) and drawn > 0 and offered > drawn


BUDGET = 240
record = list(range(1000))
kept = limit(record, BUDGET)
check(len(kept) == BUDGET, "R714 model: past the budget exactly 240 survive",
      "got %d" % len(kept))
check(kept[0] == 0 and kept[-1] == 995,
      "R714 model: the survivors span the record (0..995), so what is drawn is "
      "a sample OF THE WHOLE, not a prefix", "%d..%d" % (kept[0], kept[-1]))
check(len(set(kept)) == BUDGET, "R714 model: the subsample repeats no band")

# CONTROL — the defect's own number: an error band is dropped 76% of the time.
survivors = set(kept)
error_survived = sum(1 for e in record if e in survivors)
check(error_survived == 240 and (len(record) - error_survived) == 760,
      "R714 CONTROL: an error band survives at 240 of 1,000 positions and is "
      "dropped at 760 — the subsample is blind to it, which is why silence "
      "was wrong", "survived %d" % error_survived)

check(limit(list(range(BUDGET)), BUDGET) == list(range(BUDGET))
      and limit([1, 2, 3], BUDGET) == [1, 2, 3],
      "R714 model: at or under the budget Limit is the identity")
check(limit([], BUDGET) == [] and limit(record, 0) == [],
      "R714 model: Limit is total — empty input and a zero budget are defined")

check(speaks(True, 240, 1000), "R714 model: the sentence fires when the subsample cut")
# CONTROL — the three ways the old behaviour (silence) must be preserved.
check(not speaks(False, 240, 1000),
      "R714 CONTROL: LOD thinning alone stays SILENT — a sub-8px band cannot be "
      "resolved, so dropping it is honest and needs no confession")
check(not speaks(True, 0, 1000) and not speaks(True, 240, 240)
      and not speaks(True, 240, 100),
      "R714 CONTROL: no sentence for an empty render, an uncut render, or an "
      "impossible pair")

# C/M3 modelled: the published number cannot be the decode.
decode_ms, assemble_ms = 400, 12
check(assemble_ms != decode_ms,
      "R714 model: a 400 ms decode assembled in 12 ms publishes 12 — the label "
      "had to say which of the two it is")
check(assemble_ms * (4 - 1) == 36,
      "R714 model: the R609 duty gate divides UI-thread occupancy, which IS "
      "the assembly — the arithmetic was never the bug")

# E/M8 modelled.
BLOCKS = [4096, 16384, 65536, 262144]
check(BLOCKS[2] == 65536 and BLOCKS[2] > 16384,
      "R715 model: the shipped default (65,536) exceeds the board's 16,384 arena")
fits = [b for b in BLOCKS if 256 <= b <= 16384]
check(fits == [4096, 16384],
      "R715 model: exactly two chips fit, so the refusal has a cure worth naming",
      repr(fits))


# =====================================================================
# SECTION B — the C#, read as gates
# =====================================================================
print("== Section B: the code ==")

# ---- B1. the policy is unchanged and really is uniform ----------------
lim_body = body_of(policy, "public static List<LaneBand> Limit")
check(lim_body is not None, "R714 DecoderBandPolicy.Limit is still there")
if lim_body:
    check("bands[(int)((long)i * bands.Count / budget)]" in lim_body,
          "R714 Limit is still the UNIFORM subsample the sentence describes — "
          "if this ever becomes a priority rule the sentence must be rewritten")
    check("error" not in lim_body.lower() and "priority" not in lim_body.lower(),
          "R714 Limit still has no notion of an important band, which is the "
          "fact the headline confesses")

# ---- B2. the chart publishes a ledger --------------------------------
for sym in ("BandBoxBudgetPublic", "BandsOffered", "BandsDrawn", "BandsSubsampled"):
    check(re.search(r"public\s+(static\s+)?\w+\s+" + sym, chart) is not None,
          "R714 the chart exposes %s" % sym)
check("public static int BandBoxBudgetPublic" in chart
      and "BandBoxBudget;" in body_of(chart, "public static int BandBoxBudgetPublic", 400),
      "R714 BandBoxBudgetPublic RETURNS the private budget rather than "
      "restating 240 — one constant, so the sentence cannot drift from the code")

# the caller must quote the chart, never hardcode the number
desc = body_of(law, "private string DescribeBandBudgetR714()")
check(desc is not None, "R714 DescribeBandBudgetR714 exists in the App")
if desc:
    check("240" not in desc,
          "R714 the sentence never hardcodes 240 — it reads the budget from "
          "the chart it is describing")
    check("BandBoxBudgetPublic" in desc,
          "R714 and it does read it (BandBoxBudgetPublic)")
    # THE GATE, not the text: all three conditions must guard the return.
    m = re.search(r"if\s*\(([^)]*BandsSubsampled[^)]*)\)", desc)
    check(m is not None, "R714 the sentence is GUARDED on BandsSubsampled")
    if m:
        cond = m.group(1)
        check("BandsDrawn" in cond or "drawn" in cond,
              "R714 the guard also tests what was drawn", cond.strip()[:80])
    has_zero_guard = re.search(r"drawn\s*(<=\s*0|>\s*0)", desc) is not None
    has_cut_guard = re.search(r"offered\s*(>|<=)\s*drawn", desc) is not None
    check(has_zero_guard, "R714 an empty render cannot produce the sentence")
    check(has_cut_guard,
          "R714 and neither can a render that drew everything it was offered")
    check("string.Empty" in desc or '""' in desc,
          "R714 when the gate is shut the method contributes nothing to the headline")

# ---- B3. the ledger is reset BEFORE the early returns -----------------
rb = body_of(chart, "private void RenderBandsForViewport")
check(rb is not None, "R714 RenderBandsForViewport is readable")
if rb:
    first_reset = rb.find("_bandsDrawn = 0")
    first_return = rb.find("return;")
    check(first_reset >= 0 and first_return >= 0 and first_reset < first_return,
          "R714 the published counts are reset BEFORE the first early return — "
          "a stale 'shows 240 of 50,000' must not outlive an empty render",
          "reset@%d return@%d" % (first_reset, first_return))
    check(rb.find("_bandsSubsampled = false") >= 0
          and rb.find("_bandsSubsampled = false") < first_return,
          "R714 and so is the subsampled flag")
    # the counters must bracket the Limit call, not sit anywhere nearby
    at_limit = rb.find("DecoderBandPolicy.Limit")
    check(at_limit > 0, "R714 the render still calls DecoderBandPolicy.Limit")
    if at_limit > 0:
        before = rb[:at_limit]
        after = rb[at_limit:]
        check("beforeLimit" in before,
              "R714 the offered count is taken BEFORE the subsample runs")
        check("_bandsSubsampled" in after and "_bandsDrawn" in after,
              "R714 and the outcome is recorded after it")

# ---- B4. the chart's own lifecycle --------------------------------
sdb = body_of(chart, "public void SetDecoderBands")
check(sdb is not None and "_bandsOffered" in sdb,
      "R714 SetDecoderBands records what the chart was handed")
cdb = body_of(chart, "public void ClearDecoderBands")
check(cdb is not None and "_bandsOffered = 0" in cdb and "_bandsDrawn = 0" in cdb
      and "_bandsSubsampled = false" in cdb,
      "R714 ClearDecoderBands resets ALL THREE — a cleared chart reports nothing")

# ---- B5. C/M3: the label and the remedy -------------------------------
check("ms/pass building the view" in law_raw,
      "R714 the number is labelled as view assembly")
check("runs off it and is not in this number" in law_raw,
      "R714 and the label says, in the user's words, what is NOT in it")
check("ms/pass decoding" not in law_raw,
      "R714 CONTROL: the old label that called it decode time is GONE")
# the inert remedy must not come back on the throttle path
thr = law_raw.find("ms/pass building the view")
window = law_raw[max(0, thr - 2500):thr + 2500]
check("narrow the decode span" not in window,
      "R714 CONTROL: the throttle no longer advises narrowing the decode span — "
      "that cannot move a number measured after the decode returned")
check("fewer decoder" in window or "fewer lanes" in window,
      "R714 the remedy it gives instead acts on view assembly")

# ---- B6. C/M4: the field is gone, and so is its citation --------------
check(chart.count("_laneEdges") == 0,
      "R715 _laneEdges has no remaining reference in code",
      "%d left" % chart.count("_laneEdges"))
check("List<double>[] _laneEdges" not in chart,
      "R715 the declaration specifically is gone")
check("_retainedWords" in chart,
      "R715 and the field that DOES back the readouts is still there")
# the comment must now cite the live mechanism, in code-adjacent prose
pool_note = chart_raw.find("Only the LINE is approximate.")
check(pool_note > 0, "R715 the pooling note survives")
if pool_note > 0:
    note = chart_raw[pool_note:pool_note + 1400]
    check("_retainedWords" in note,
          "R715 the pooling guarantee is now grounded on _retainedWords")
    # Naming the right field is not enough: the note must say what that field
    # DOES, or the citation can be hollowed out while the name stays. (This
    # law exists because an ablation that replaced the mechanism clause with
    # nonsense produced no FAIL at all.)
    check("index the RETAINED" in note,
          "R715 and it says what makes that field sufficient — the readouts "
          "INDEX the retained samples per query, which is the property "
          "pooling the drawn line cannot touch")
    check("USED TO CITE" in note and "_laneEdges" in note,
          "R715 the withdrawn reason stays visible and is marked as withdrawn, "
          "so the next reader is not left to rediscover why it went")
    check("R715" in note and "C/M4" in note,
          "R715 and the correction is attributed, so the next reader sees why "
          "the old reason was withdrawn")
# the other citation, in the pixel-map note
check("_laneEdges records the same x" not in chart_raw
      or "R715 removed the trailing" in chart_raw,
      "R715 the pixel-map note no longer asserts the dead field unqualified")

# ---- B7. E/M8: the refusal keeps refusing, and names the cure ---------
push = body_of(fftw, "private void HwParityPushConfig")
check(push is not None, "R714 HwParityPushConfig is readable")
if push:
    check("HwParityRefuse" in push and "return;" in push,
          "R715 the out-of-range block STILL REFUSES")
    check(re.search(r"block\s*<\s*256\s*\|\|\s*block\s*>\s*HwParityMaxBlock", push)
          is not None,
          "R715 the guard reads the named constant, not a literal")
    # CONTROL: clamping would be the wrong fix and must not have happened.
    clamp = re.search(r"block\s*=\s*(Math\.Min|HwParityMaxBlock)", push)
    check(clamp is None,
          "R715 CONTROL: the block is NOT clamped — running the board at a "
          "different size than the window would break the parity it claims",
          clamp.group(0) if clamp else "")
    check("DescribeHwParityBlocks()" in push,
          "R715 the refusal names which blocks the board can match")
check("private const int HwParityMaxBlock = 16384;" in fftw,
      "R715 the arena bound is named once")
dhb = body_of(fftw, "private static string DescribeHwParityBlocks()")
check(dhb is not None, "R715 DescribeHwParityBlocks exists")
if dhb:
    check("BlockSizes" in dhb,
          "R715 it derives the list from the window's own chips — add a chip "
          "and the sentence follows")
    check("4096" not in dhb and "16384" not in dhb,
          "R715 CONTROL: and it hardcodes neither surviving block")
    check("HwParityMaxBlock" in dhb,
          "R715 it filters by the same constant the guard uses")
check("private int _blockIndex = 2;" in fftw,
      "R715 the default is unchanged at 65,536 — this round explains the "
      "refusal, it does not move the analyzer's own default")


# =====================================================================
# SECTION C — interpret the card, in source order
# =====================================================================
print("== Section C: the self-test card, interpreted ==")
card = body_of(cases, "internal static class ReportedBudgetTests")
check(card is not None, "R714 ReportedBudgetTests is in SelfTestCases.cs")
check("ReportedBudgetTests.Run" in st,
      "R714 and SelfTest.cs actually runs it — a card nobody calls proves nothing")

if card:
    run = body_of(card, "public static void Run()")
    check(run is not None, "R714 the card has a Run()")
    conds = re.findall(r"SelfTest\.Check\(\s*(.*?),\s*\n", run or "", re.S)
    check(len(conds) >= 9,
          "R714 the card makes at least nine assertions", "%d" % len(conds))

    env = {
        "Budget": 240, "Divisor": 4, "ShippedIndex": 2, "MaxBlock": 16384,
        "kept": kept, "survived": error_survived, "reported": 12,
        "decodeMs": 400, "assembleMs": 12, "quiet": 36, "fit": 2,
        "blockSizes": BLOCKS, "bands": record, "few": list(range(240)),
    }

    def translate(c):
        """C# -> Python for the card's expressions. Anything unparsed FAILS."""
        c = " ".join(c.split())
        c = c.replace("&&", " and ").replace("||", " or ")
        c = c.replace("!=", "\x00NE\x00").replace("!", " not ").replace("\x00NE\x00", "!=")
        c = re.sub(r"\.Length\b", ".__len__()", c)
        c = c.replace("Limit(bands, Budget)", "limit(bands, Budget)")
        c = c.replace("Limit(few, Budget)", "limit(few, Budget)")
        c = c.replace("Limit(new int[7], Budget)", "limit([0]*7, Budget)")
        c = c.replace("Speaks(", "speaks(")
        c = re.sub(r"\btrue\b", "True", c)
        c = re.sub(r"\bfalse\b", "False", c)
        c = re.sub(r"(\d+)L\b", r"\1", c)
        return c

    modelled = 0
    for raw_c in conds:
        py = translate(raw_c)
        try:
            val = eval(py, {"limit": limit, "speaks": speaks, "__builtins__": {}}, env)
        except Exception as exc:
            check(False, "R714 card condition is interpretable: %s" % raw_c[:70],
                  "%s: %s" % (type(exc).__name__, exc))
            continue
        modelled += 1
        check(bool(val), "R714 card holds: %s" % " ".join(raw_c.split())[:95])
    check(modelled == len(conds),
          "R714 EVERY condition in the card was modelled and evaluated — an "
          "unparsed one is a FAIL, never a skip",
          "%d of %d" % (modelled, len(conds)))

    # ---- C7: the assertions must be two-sided ------------------------
    print("== Section C7: the card's assertions are two-sided ==")
    check(sum(1 for c in conds if "==" in c) >= 7,
          "R714 C7: most assertions EQUATE a quantity rather than bound it "
          "loosely — a one-sided '>= -1' is green forever")
    one_sided = [c for c in conds
                 if re.search(r"[<>]=?", c) and "==" not in c and "Speaks" not in c]
    check(not one_sided,
          "R714 C7: no assertion is a bare inequality", "; ".join(one_sided)[:120])
    check(any("survived == Budget" in " ".join(c.split()) for c in conds),
          "R714 C7: the error-band control pins the DEFECT'S OWN NUMBER (240 of "
          "1,000), so weakening the subsample would turn it red")
    negatives = [c for c in conds if " not " in translate(c) or "!" in c]
    check(len(negatives) >= 2,
          "R714 C7: the card contains controls that assert something does NOT "
          "happen (the silent cases), not only that the sentence can appear",
          "%d" % len(negatives))
    # a control that cannot fail is not a control: each Speaks control must
    # differ from the firing case in exactly the way the gate cares about.
    check(any("not speaks(False, 240, 1000)" in translate(c) for c in conds),
          "R714 C7: the LOD control differs from the firing case ONLY in the "
          "subsample flag, so it fails the moment the gate stops reading it")
    check("995" in (run or ""),
          "R714 C7: the span assertion pins the real last survivor (995), a "
          "number that moves if Limit's arithmetic changes")


# =====================================================================
# SECTION D — the round is recorded
# =====================================================================
print("== Section D: the record ==")
adj = read(os.path.join(ROOT, "docs", "AUDIT_V2_ADJUDICATION.md")) or ""
led = read(os.path.join(ROOT, "docs", "OPTIMIZATION_LEDGER.md")) or ""
check("R714" in adj, "R714 the adjudication names the round")
check("R715" in adj, "R715 the adjudication names the round")
check("R714" in led or "R715" in led, "R714/R715 the ledger names the round")


# =====================================================================
print()
print("%d pass, %d fail" % (len(PASS), len(FAIL)))
sys.exit(1 if FAIL else 0)
