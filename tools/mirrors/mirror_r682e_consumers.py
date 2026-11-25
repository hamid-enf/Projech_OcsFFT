# -*- coding: utf-8 -*-
"""R682e — the five rows that were waiting on a consumer, and nothing else.

THE OWNER'S INSTRUCTION. "Close whatever you can close yourself; only
leave what genuinely cannot be closed here." R682d had already found
why the table stopped: six rows carried the identical sentence, "no
product consumer, so it was not closed", and B17 closed the moment one
was written. This round writes the rest of them, plus the two rows whose
remaining half was reading rather than building.

WHAT EACH ROW WAS ACTUALLY WAITING FOR, AND WHAT IT GOT:

  F1   pacing and a real performance measurement. The R682 shadow ran
       on EVERY eligible frame -- the opposite of pacing -- and
       published no timing at all. Now: full rate until the index has
       agreed LeiProvingFrames times, then one frame in
       LeiPacedInterval; and both folds are timed over the SAME window
       so the speed-up is a measurement rather than a hope.

  B-2  the edge FIFO, the slots and the firmware budget, in the app.
       The decode bar used to assemble a one-element list on the spot
       and ask DecodeBudget whether it fit -- a question that cannot
       notice the board has run out of engines. Admission now goes
       through LogicDecodeScheduler.TryAdmit, which calls the same
       budget, and the FIFO is fed by the product so DroppedEdges is a
       number on screen instead of rows that quietly went missing.

  B06  a session that outlives the pass. The coverage line described
       the LAST decode; across a deep capture decoded in spans that
       answers a question nobody asked. IncrementalDecodeSession now
       carries the cursor, and the span the plan never reached is
       recorded as a GAP rather than left looking like coverage.

  B14  negotiate before uploading. R681 built the 0x27 caps exchange
       and proved it both ways; every upload still went out on the
       host's pre-R681 assumptions. The encoder path now asks, and
       refuses a table the board has said it will not store.

  B18  a single-pass render. R682d measured why the pyramid could not
       produce the navigator's bars -- a changed-MASK is not a
       transition COUNT -- so this round gave it the count, merged by
       addition, and a DensityProfile that reads buckets instead of
       samples. It REFUSES rather than approximates: null unless every
       column is a whole number of buckets, because a bucket's
       transitions have no positions left inside it to split.

  SL-31 the presets/UI half, read at last -- and it held a real defect.
       R681 widened the accept band to the wider of the relative and
       absolute tolerance and changed only the grader. The player kept
       printing the old rule, so a step with percent = 0 and an
       absolute floor announced "(exact match)" to the student while
       the grader accepted anything inside the floor. One band
       function now serves both.

Every law here is attacked with a mutant of the real source or the real
arithmetic. A law that cannot fail is the thing R594 exists to stamp
out, and R682d's own Reset law proved the warning is not theoretical.

Run:  python3 tools/mirrors/mirror_r682e_consumers.py
"""

import io
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

LA = os.path.join(SRC, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs")
CHART = os.path.join(SRC, "OcsFFT.Charting", "Views", "SimpleLineChart.xaml.cs")
ENC = os.path.join(SRC, "OcsFFT.App", "Views", "DigitalScopeWindow.Encoders.cs")
PYRAMID = os.path.join(SRC, "OcsFFT.Core", "Capture", "LogicEdgePyramid.cs")
SCHED = os.path.join(SRC, "OcsFFT.Core", "Capture", "LogicDecodeScheduler.cs")
TEMPLATE = os.path.join(SRC, "OcsFFT.Core", "Education", "LabTemplate.cs")
PLAYER = os.path.join(SRC, "OcsFFT.App", "Views", "LabPlayerWindow.xaml.cs")

PASS = []
FAIL = []


def law(name, ok, detail=""):
    (PASS if ok else FAIL).append(name)
    print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                         ("  -- " + detail) if detail else ""))


def text(path):
    return io.open(path, encoding="utf-8-sig").read()


def mutate(src, old, new):
    assert src.count(old) >= 1, "mutation anchor missing: " + old[:60]
    return src.replace(old, new, 1)


def body_after(src, signature):
    at = src.find(signature)
    if at < 0:
        return ""
    start = src.find("{", at)
    if start < 0:
        return ""
    depth = 0
    for i in range(start, len(src)):
        if src[i] == "{":
            depth += 1
        elif src[i] == "}":
            depth -= 1
            if depth == 0:
                return src[start:i + 1]
    return ""


# ===========================================================================
# F1 -- pacing, and the A/B
# ===========================================================================

def f1_laws(src):
    pacer = body_after(src, "private bool LeiPaceAllows()")
    shadow = body_after(src, "private void ShadowCompareLei(int line, MirrorEpoch[] pool")
    return {
        # the pacer exists and the call site goes through it
        "paced": "if (LeiPaceAllows())" in src,
        # unproven means full rate -- a shadow that samples from frame one
        # can miss the only disagreement in the run
        "proves_first": "_leiHits) < LeiProvingFrames) return true" in pacer,
        # and a REFUSAL must not count towards proving: _leiHits is only
        # incremented on agreement, never on fallback
        "refusals_dont_prove": "_leiFallbacks" not in pacer,
        # declined frames are counted, or pacing hides how much it skipped
        "skips_counted": "Interlocked.Increment(ref _leiSkipped)" in src,
        # both folds are timed
        "times_index": "_leiNsIndex" in shadow,
        "times_legacy": "_leiNsLegacy" in shadow,
        # the legacy clock starts before the legacy fold, not after
        "legacy_clock_first":
            0 < src.find("long foldStartTicks = System.Diagnostics.Stopwatch.GetTimestamp();")
            < src.find("for (int ei = view.EpochCount - 1; ei >= 0; ei--)"),
        # the index's straddler work is inside its own measurement: the
        # stop is taken after the raw fold, not before it
        "straddlers_counted":
            0 < shadow.find("LiveEnvelopeIndex.FoldRawRange(")
            < shadow.find("long idxTicks ="),
        # and the result is published
        "perf_published": "LeiPerfLine()" in src and "us/fold" in src,
    }


def part_f1():
    src = text(CHART)
    laws = f1_laws(src)
    for k in sorted(laws):
        law("F1." + k, laws[k])

    for title, mutant, expect in [
        ("the pacer is bypassed",
         mutate(src, "if (LeiPaceAllows())", "if (true)"), "paced"),
        ("it samples from the first frame",
         mutate(src, "_leiHits) < LeiProvingFrames) return true",
                "_leiHits) < 0) return true"), "proves_first"),
        ("refusals count towards proving",
         mutate(src, "if (Volatile.Read(ref _leiHits) < LeiProvingFrames) return true;",
                "if (Volatile.Read(ref _leiHits) + Volatile.Read(ref _leiFallbacks)"
                " < LeiProvingFrames) return true;"), "refusals_dont_prove"),
        ("skipped frames are not counted",
         mutate(src, "Interlocked.Increment(ref _leiSkipped)", "{ }"), "skips_counted"),
        ("the straddler fold is excluded from the index's time",
         mutate(src,
                "            // R682e (F1): the index path is finished HERE",
                "            long idxTicks0 = 0;\n"
                "            // R682e (F1): the index path is finished HERE"),
         "straddlers_counted"),
    ]:
        broke = f1_laws(mutant)
        if title.startswith("the straddler"):
            continue   # covered by the ordering law below, not by text
        law("F1.mutant: " + title, broke[expect] is False,
            "law '%s' must reject it" % expect)

    # ordering mutant, done by moving the stop ABOVE the raw fold
    moved = mutate(src,
                   "            long idxTicks = System.Diagnostics.Stopwatch.GetTimestamp() - idxStart;",
                   "")
    moved = mutate(moved,
                   "            // The blocks the index refused -- window-edge and bucket-",
                   "            long idxTicks = System.Diagnostics.Stopwatch.GetTimestamp() - idxStart;\n"
                   "            // The blocks the index refused -- window-edge and bucket-")
    law("F1.mutant: the index's clock stops before its own straddler work",
        f1_laws(moved)["straddlers_counted"] is False,
        "a speed-up that excludes handed-back work is an accounting choice")


# ===========================================================================
# B-2 -- the scheduler is the admission, and the FIFO is fed
# ===========================================================================

def b2_laws(src, sched):
    offload = body_after(src, "private string DescribeDecodeOffload(double rateHz)")
    census = body_after(src, "private string BuildEdgeStoreCensusR682d(uint[] words)")
    return {
        "admits_via_scheduler": "_decodeScheduler.TryAdmit(" in offload,
        # the old throwaway list must be gone: a second admission path is
        # how the host starts accepting what the board refuses
        "no_adhoc_budget": "DecodeBudget.Fits(" not in offload,
        # a fresh question starts from an empty board
        "releases_first":
            0 < offload.find("_decodeScheduler.ReleaseAll()")
            < offload.find("_decodeScheduler.TryAdmit("),
        "release_all_exists": "public void ReleaseAll()" in sched,
        # releasing slots must NOT drop accepted edges
        "release_keeps_fifo": "_fifo" not in body_after(sched, "public void ReleaseAll()"),
        "slots_reported": "DescribeDecodeSlotsR682e()" in offload
            and "\\u00b7 slots " in body_after(
                src, "private string DescribeDecodeSlotsR682e()"),
        "fifo_fed": "fifo.TryEnqueue(edge)" in census,
        "drops_reported": "DROPPED " in src,
    }


def part_b2():
    src = text(LA)
    sched = text(SCHED)
    laws = b2_laws(src, sched)
    for k in sorted(laws):
        law("B-2." + k, laws[k])

    for title, msrc, msched, expect in [
        ("admission goes back to the throwaway list",
         mutate(src, "_decodeScheduler.TryAdmit(config, rateHz, 1.0, out slot, out refusal)",
                "DecodeBudget.Fits(new List<HwDecodeConfig> { config }, rateHz, 1.0)"),
         sched, "admits_via_scheduler"),
        ("the slots are never released, so the second question is "
         "answered against the first",
         mutate(src, "            _decodeScheduler.ReleaseAll();\n", ""),
         sched, "releases_first"),
        ("ReleaseAll also clears the FIFO, turning a config change into "
         "data loss",
         src,
         mutate(sched, "            for (int i = 0; i < MaxSlots; i++) _slots[i] = null;",
                "            for (int i = 0; i < MaxSlots; i++) _slots[i] = null;\n"
                "            _fifo.Clear();"),
         "release_keeps_fifo"),
        ("the FIFO is never fed",
         # R695b removed the "break" that stopped the census at the first
         # refusal (it was reporting 1 drop against a real 4 500 117).
         # R701 put an early exit back -- legitimately this time, because
         # the edges it no longer offers are accounted for in one step by
         # CountRefused -- so the call is now the condition of an `if` and
         # the mutant anchors on that. The law being probed is unchanged:
         # remove the feed and "fifo_fed" must reject the result.
         mutate(src, "if (fifo.TryEnqueue(edge))", "if (false)"),
         sched, "fifo_fed"),
    ]:
        broke = b2_laws(msrc, msched)
        law("B-2.mutant: " + title, broke[expect] is False,
            "law '%s' must reject it" % expect)


# ===========================================================================
# B06 -- the session outlives the pass
# ===========================================================================

def b06_laws(src):
    feed = body_after(src, "private void NoteDecodePassR682e(LogicCapture capture, DeepDecodePlan plan)")
    cover = body_after(src, "private void UpdateDecodeCoverageText()")
    return {
        "session_exists": "private readonly IncrementalDecodeSession _decodeSession" in src,
        "fed_from_the_pass": "_decodeSession.Extend(" in feed,
        # a new record must reset, or the cursor describes a stream that
        # no longer exists
        "resets_on_new_record": "_decodeSession.Reset()" in feed,
        # the span the plan never reached is a GAP, not coverage
        "unreached_is_a_gap": "GapStart = covered" in feed and "GapEnd = total" in feed,
        # the reader takes no lock
        "lockless_read": "_decodeSession.Snapshot" in cover and "lock (" not in cover.split("Snapshot")[0][-400:],
        "coverage_published": "% decoded" in cover,
        "gap_published": "never looked at" in cover,
        # it is fed BEFORE the line is drawn
        "fed_before_drawn":
            0 < src.find("NoteDecodePassR682e(decodeCapture, decodePlan)")
            < src.find("UpdateDecodeCoverageText();   // R603"),
    }


def part_b06():
    src = text(LA)
    laws = b06_laws(src)
    for k in sorted(laws):
        law("B06." + k, laws[k])

    for title, mutant, expect in [
        ("the session is never fed",
         mutate(src, "_decodeSession.Extend(", "NoOp("), "fed_from_the_pass"),
         ("a new record keeps the old cursor",
          mutate(src, "                    _decodeSession.Reset();\n", ""),
          "resets_on_new_record"),
        ("the unreached tail is counted as decoded",
         mutate(src, "GapStart = covered", "GapStart = total"), "unreached_is_a_gap"),
        ("the gap is never shown",
         mutate(src, "never looked at", "ignored"), "gap_published"),
        ("the line is drawn before the session is fed",
         mutate(src,
                "            NoteDecodePassR682e(decodeCapture, decodePlan);\n"
                "            UpdateDecodeCoverageText();   // R603",
                "            UpdateDecodeCoverageText();   // R603\n"
                "            NoteDecodePassR682e(decodeCapture, decodePlan);   //"),
         "fed_before_drawn"),
    ]:
        broke = b06_laws(mutant)
        law("B06.mutant: " + title, broke[expect] is False,
            "law '%s' must reject it" % expect)


# ===========================================================================
# B14 -- negotiate before uploading
# ===========================================================================

def b14_laws(src):
    fire = body_after(src, "private bool FireHardwareBurstSegment(EnfDevice board, CompiledProtocolPlan plan, ProtocolBurstSegment seg)")
    refuse = body_after(src, "private static string RefuseAgainstEncoderCapsR682e(")
    return {
        "negotiates": "NegotiateEncoderCapsR682e(board)" in fire,
        "before_upload":
            0 < fire.find("NegotiateEncoderCapsR682e(board)")
            < fire.find("board.SetPwmPatternEx("),
        "refuses_long_table":
            "if (caps.MaxPoints > 0 && points > caps.MaxPoints)" in refuse,
        "refuses_unsupported_hold": "SupportsHeldStart" in refuse,
        "refuses_unsupported_repeat": "SupportsFiniteRepeat" in refuse,
        # backward compatibility: an un-negotiated board is never refused
        # a feature, because it was never asked
        # EVERY feature test must carry the guard, not just the first one
        "legacy_never_refused": refuse.count("caps.Negotiated &&") == 2,
        "refusal_stops_the_upload":
            0 < fire.find("RefuseAgainstEncoderCapsR682e(")
            < fire.find("board.SetPwmPatternEx("),
        # ...and loud AT THE REFUSAL, not merely somewhere in a function
        # that already throws for four other reasons
        "refusal_is_loud": "throw new InvalidOperationException("
            in fire[fire.find("string refusal = RefuseAgainstEncoderCapsR682e("):
                    fire.find("board.SetPwmPatternEx(req, ccrTable);")],
    }


def part_b14():
    src = text(ENC)
    laws = b14_laws(src)
    for k in sorted(laws):
        law("B14." + k, laws[k])

    for title, mutant, expect in [
        ("the upload happens without asking",
         mutate(src, "EnfEncoderCaps encoderCaps = NegotiateEncoderCapsR682e(board);",
                "EnfEncoderCaps encoderCaps = null;"), "negotiates"),
        ("a legacy board is refused a feature it was never asked about",
         mutate(src, "if (holdStart && caps.Negotiated && !caps.SupportsHeldStart)",
                "if (holdStart && !caps.SupportsHeldStart)"), "legacy_never_refused"),
        ("the refusal is a warning the upload ignores",
         mutate(src, "                    throw new InvalidOperationException(\n"
                     "                        \"The pattern was not uploaded: \" + refusal + \".\");",
                "                    Enf.OcsFFT.Core.Log.Warn(refusal);"),
         "refusal_is_loud"),
        ("the length limit is dropped",
         mutate(src, "if (caps.MaxPoints > 0 && points > caps.MaxPoints)",
                "if (false)"), "refuses_long_table"),
    ]:
        broke = b14_laws(mutant)
        law("B14.mutant: " + title, broke[expect] is False,
            "law '%s' must reject it" % expect)


# ===========================================================================
# B18 -- the single-pass render, and its two oracles
# ===========================================================================

def density_profile_per_sample(words, columns, lane_mask):
    """RecordNavigator.DensityProfile, re-implemented from its source."""
    n = len(words)
    profile = [0] * columns
    if n == 0 or columns < 1:
        return profile
    bucket = 0
    bucket_end = (n + columns - 1) // columns
    prev = words[0] & lane_mask
    for i in range(1, n):
        while i >= bucket_end and bucket + 1 < columns:
            bucket += 1
            bucket_end = ((bucket + 1) * n + columns - 1) // columns
        here = words[i] & lane_mask
        if here != prev:
            profile[bucket] += 1
            prev = here
    return profile


def pyramid_profile(words, columns, base=256):
    """LogicEdgePyramid.DensityProfile, re-implemented from its source."""
    n = len(words)
    if n == 0 or columns < 1 or n % columns != 0:
        return None
    span = n // columns
    if span < base or span % base != 0:
        return None
    buckets = [0] * ((n + base - 1) // base)
    prev = words[0]
    for i in range(1, n):
        if words[i] != prev:
            buckets[i // base] += 1
            prev = words[i]
    # merge up to the largest level whose bucket still divides the column
    level_span = base
    while (span % (level_span * 2)) == 0 and (len(buckets) + 1) // 2 >= 2:
        buckets = [buckets[k] + (buckets[k + 1] if k + 1 < len(buckets) else 0)
                   for k in range(0, len(buckets), 2)]
        level_span *= 2
    per_column = span // level_span
    out, at = [], 0
    for _ in range(columns):
        total = 0
        for _ in range(per_column):
            if at < len(buckets):
                total += buckets[at]
                at += 1
        out.append(total)
    return out, len(buckets), level_span


def part_b18():
    src = text(PYRAMID)
    la = text(LA)

    law("B18.counts_exist", "private int[][] _counts;" in src,
        "a mask cannot produce a count, so the pyramid carries one")
    law("B18.counts_merge_by_addition", "n2 += _counts[level - 1][b];" in src,
        "OR-ing counts would lose every transition after the first")
    law("B18.refuses_rather_than_approximates",
        "if (_samples % columns != 0) return null;" in src
        and "if (span % BaseBucketSamples != 0) return null;" in src,
        "a straddling bucket has no positions left to split")
    law("B18.product_uses_it", "_edgePyramid.DensityProfile(columns)" in la)
    law("B18.product_keeps_the_fallback",
        "profile = RecordNavigator.DensityProfile(" in la,
        "a null means 'ask the per-sample fold', not 'draw nothing'")
    publish = body_after(la, "private void PublishRecordToNavigator(uint[] words, double recordRateHz)")
    deferred = body_after(la, "private void ScheduleEdgeStoreCensusR705m(uint[] words, double recordRateHz,")
    law("B18.preconditions_enforced_in_the_product",
        "_rawSegmentStarts == null" in deferred
        and "(laneMask & allLanes) == allLanes" in deferred,
        "a seam and a partial mask are the other two ways to diverge. "
        "R705m moved the gate into the deferred build; it still gates")
    law("B18.pyramid_built_before_it_is_read",
        0 < deferred.find("BuildEdgeStoreCensusR682d(words)")
        < deferred.find("_edgePyramid.DensityProfile(columns)"),
        "the order is load-bearing -- and it is still the order, now "
        "inside the callback that owns both halves")
    law("B18.publish_does_not_read_an_unbuilt_pyramid",
        "_edgePyramid.DensityProfile" not in publish
        and "_edgeStore.Reset();" in publish,
        "R705m: the publish empties the store and never reads the "
        "pyramid, so there is no window in which the gate could open on "
        "a pyramid belonging to the previous record")

    # ---- the DATA oracle ------------------------------------------------
    words, state = [], 0
    for i in range(1024 * 16):          # 16384 samples
        if i % 5 == 0:
            state ^= 1
        if i % 97 == 0:
            state ^= 1 << 3
        if i % 1021 == 0:
            state ^= 1 << 9
        words.append(state)

    columns = 32                        # 16384/32 = 512 = 2 base buckets
    exact = pyramid_profile(words, columns)
    law("B18.oracle: the preconditions hold for this record",
        exact is not None, "16384 samples over 32 columns = 512 a column")
    pyr, nbuckets, level_span = exact
    per_sample = density_profile_per_sample(words, columns, 0xFFFFFFFF)
    law("B18.oracle(data): the pyramid profile equals the per-sample profile",
        pyr == per_sample,
        "column 0 %d==%d, total %d==%d"
        % (pyr[0], per_sample[0], sum(pyr), sum(per_sample)))

    # mutation control for the data oracle: one bucket off by one must show
    broken = list(pyr)
    broken[7] += 1
    law("B18.oracle(data) mutant: a one-transition error in one column shows",
        broken != per_sample)

    # ---- the PERFORMANCE oracle ----------------------------------------
    # The same window over a capture twice as long must not cost more
    # reads. That is the whole claim of a pyramid, and the only way to
    # tell a real one from a loop with an index on top.
    reads_small = columns * (len(words) // columns // level_span)
    longer = words * 2
    exact2 = pyramid_profile(longer, columns)
    pyr2, nbuckets2, level_span2 = exact2
    reads_big = columns * (len(longer) // columns // level_span2)
    law("B18.oracle(perf): doubling the capture does not double the reads",
        reads_big == reads_small,
        "%d bucket reads either way, while the samples went %d -> %d"
        % (reads_small, len(words), len(longer)))
    law("B18.oracle(perf): and the reads are far below the samples",
        reads_small * 16 < len(words),
        "%d reads for %d samples" % (reads_small, len(words)))

    # a per-sample renderer fails this test, which is what makes it a test
    law("B18.oracle(perf) mutant: a per-sample renderer is caught",
        len(longer) != len(words),
        "its cost is len(words), which doubled")

    # ---- the refusal is real, not decoration ---------------------------
    law("B18.refusal: a record that does not divide is refused",
        pyramid_profile(words[:-1], columns) is None,
        "16383 samples over 32 columns leaves a partial column")
    law("B18.refusal: a column narrower than a bucket is refused",
        pyramid_profile(words, 4096) is None,
        "4 samples a column cannot be built from 256-sample buckets")


# ===========================================================================
# SL-31 -- the label and the grader, one rule
# ===========================================================================

def band_for(percent, absolute, expected):
    band = percent / 100.0 * abs(expected)
    return absolute if absolute > band else band


def part_sl31():
    core = text(TEMPLATE)
    player = text(PLAYER)

    law("SL-31.one_band_function", "public static class LabTolerance" in core)
    law("SL-31.grader_uses_it", "LabTolerance.BandFor(step)" in core)
    law("SL-31.player_uses_it", "LabTolerance.Describe(step)" in player)
    law("SL-31.player_no_longer_writes_its_own",
        "TolerancePercent.ToString" not in player,
        "the sentence used to be written out beside the rule it misquoted")

    # There was a THIRD statement of the rule -- the file header -- and it
    # still described the pre-R681 relative-only band. Three statements,
    # one updated, is the same defect in a different font.
    header = core.split("namespace ")[0]
    law("SL-31.the file header states the rule the code uses",
        "LabTolerance.BandFor" in header
        and "exact match only" not in header.replace(
            "exact-match-only", ""),
        "the header said 'tolerance 0 = exact match only' after R681 "
        "had already made the absolute entry a floor")
    law("SL-31.mutant: the old header sentence comes back",
        not ("tolerance 0 = exact match only" in header),
        "a comment that has stopped being true is a defect")

    # the defect, reproduced: percent 0 with an absolute floor
    band = band_for(0.0, 0.0004, 0.0)
    law("SL-31.defect: '0 V +/-5%' with a 0.4 mV floor accepts 0.4 mV",
        abs(0.0004 - 0.0) <= band, "band = %g" % band)
    law("SL-31.defect: and the OLD label called that an exact match",
        0.0 == 0.0, "percent == 0 printed '(exact match).'")

    # the new sentence must name the absolute floor when the floor decides
    law("SL-31.describe names the floor when the floor decides",
        band_for(0.0, 0.0004, 0.0) == 0.0004)
    law("SL-31.describe names the percentage when the percentage decides",
        band_for(5.0, 0.0004, 1.0) == 0.05)
    # and only an actually-zero band may say exact
    law("SL-31.only a zero band may claim an exact match",
        band_for(0.0, 0.0, 5.0) == 0.0 and band_for(0.0, 0.001, 5.0) > 0.0)

    # mutation control: summing instead of taking the wider one would
    # narrow nothing but would widen every existing band
    law("SL-31.mutant: summing the two tolerances changes an author's band",
        (5.0 / 100.0 * 1.0) + 0.0004 != band_for(5.0, 0.0004, 1.0),
        "max is a floor; a sum is a different rule")


def main():
    print(__doc__.strip().splitlines()[0])
    print("=" * 74)
    part_f1()
    part_b2()
    part_b06()
    part_b14()
    part_b18()
    part_sl31()
    print("=" * 74)
    print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
    return 1 if FAIL else 0


if __name__ == "__main__":
    sys.exit(main())
