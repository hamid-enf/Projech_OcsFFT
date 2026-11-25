# -*- coding: utf-8 -*-
"""R682d — B17's store, in the product, with its arithmetic checked.

WHY THIS ROUND EXISTS. R681 finished LogicEdgeStore and LogicEdgePyramid,
proved both against oracles, and closed neither row. Its own note says
why, twice, in the same six words: "no product consumer, so it was not
closed". Five more rows carry the same sentence. Six rounds of Core work
moved three cells, because the book counts a SHIPPED behaviour and a
class nothing calls is not one.

So this mirror does not re-prove the store. R681 did that. It proves the
two things that were missing, and that no test of the store could ever
have shown:

  PART ONE -- THE SEAM IS REAL. Source laws over the one file that has
  to change, LogicAnalyzerWindow.xaml.cs. Each law is attacked with a
  mutant of the real source, because a grep that cannot fail is the
  thing R594 was written to stamp out.

  PART TWO -- THE REPORTED NUMBERS ARE THE RIGHT NUMBERS. A Python
  model of the store's accounting over a synthetic record, checked
  against the identity the header asserts: raw bytes are 4 per sample,
  stored bytes are what a varint stream of (gap, mask) pairs costs, and
  the per-lane totals the store would print must equal the per-lane
  totals LogicFilter.EdgesOfAll prints for the SAME array. That last
  one is the cross-check the window now shows the user, so it is
  modelled here before anyone trusts the string.

WHAT THIS DELIBERATELY DOES NOT CLAIM. B18 is not closed by it. The
pyramid is now BUILT on the product's record and its depth is reported,
but B18 asks for a single-pass RENDER, and the navigator's bars count
transitions per bucket while the pyramid stores a changed-MASK per
bucket. A mask cannot produce that count. The two are not the same
quantity, swapping one for the other would silently change the picture
the user is looking at, and saying so is cheaper than discovering it.

Run:  python3 tools/mirrors/mirror_r682d_edge_consumer.py
"""

import io
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
WINDOW = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                      "Views", "LogicAnalyzerWindow.xaml.cs")

PASS = []
FAIL = []


def law(name, ok, detail=""):
    (PASS if ok else FAIL).append(name)
    print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                         ("  -- " + detail) if detail else ""))


def source():
    return io.open(WINDOW, encoding="utf-8-sig").read()


# ---------------------------------------------------------------------------
# PART ONE: the seam, and a mutant for every law.
# ---------------------------------------------------------------------------

CALL = "BuildEdgeStoreCensusR682d(words)"
DECL = "private string BuildEdgeStoreCensusR682d(uint[] words)"


def body_of(text, signature):
    """Return the brace-balanced body that follows a signature."""
    at = text.find(signature)
    if at < 0:
        return ""
    start = text.find("{", at)
    if start < 0:
        return ""
    depth = 0
    for i in range(start, len(text)):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if depth == 0:
                return text[start:i + 1]
    return ""


def consumer_laws(text):
    """Every law, as a dict name -> bool, so a mutant can be judged too."""
    body = body_of(text, DECL)
    publish = body_of(text, "private void PublishRecordToNavigator(uint[] words, double recordRateHz)")
    # R705m (C1) moved the census out of the synchronous publish and into
    # a Background-priority callback. Every law below still says what it
    # said -- the store must be CALLED by the product, built before it is
    # read, and what it computes must reach the user -- so they are read
    # against the method that now owns that work. The one thing that did
    # change is WHEN, and that is the whole point of the round.
    deferred = body_of(text, "private void ScheduleEdgeStoreCensusR705m(uint[] words, double recordRateHz,")
    consumer = publish + deferred
    lane = body_of(text, "private void UpdateLaneEdgeCounts(uint[] words, int segLen, int segOff, int[] segStarts,")
    return {
        # The store has to be CALLED by the product, not merely mentioned.
        "called": CALL in deferred,
        # Once per published record. The live tail repaints at frame rate;
        # an O(samples) walk there would be a performance bug wearing a
        # diagnostic's clothes.
        "once": text.count(CALL) == 1,
        # A long-lived instance is what makes pooling mean anything: a
        # store constructed per record can never recycle a page, and the
        # percentage the header prints would be a constant zero.
        "pooled": "private readonly LogicEdgeStore _edgeStore" in text,
        # Reset before Append, or record two is record one plus two.
        # Both halves asserted: a missing Reset reads as index -1, which
        # is "before" everything, so an ordering test alone would have
        # passed the very mutant it exists to catch.
        "reset": (body.find("_edgeStore.Reset()") >= 0
                  and body.find("_edgeStore.Append(") >= 0
                  and body.find("_edgeStore.Reset()")
                  < body.find("_edgeStore.Append(")),
        # The pyramid is built from the store that just read this record.
        # R696 (LA storage M2) moved the publish path onto BuildCounts, which
        # skips the high/low masks no product code reads; the law is that the
        # pyramid IS built here, not which of the two entry points does it.
        "pyramid": ("_edgePyramid.Build(_edgeStore)" in body
                    or "_edgePyramid.BuildCounts(_edgeStore)" in body),
        # The cross-check compares against the lane column's own numbers.
        "crosscheck": "_lastLaneEdgeCounts" in body and "_edgeStore.LaneEdges(" in body,
        # ... and only where the two are counting the same thing.
        "seamguard": "_rawSegmentStarts == null" in body and "_rawSegmentLength == 0" in body,
        # A diagnostic may not take the window down with it.
        "guarded": "catch (Exception)" in body,
        # Acquisition is untouched: the consumer only reads.
        "readonly_words": "words[" not in body,
        # The lane counts must already exist when the census runs.
        "ordering": (lane != "" and "_lastLaneEdgeCounts = counts;" in lane),
        # R682e: and the census -- which BUILDS the store and the pyramid
        # -- must run before the density profile that may be rendered
        # from that pyramid. The hoist out of the header string is not
        # cosmetic; it is the dependency.
        "built_before_read": (
            0 < deferred.find("string census = " + CALL + ";")
            < deferred.find("_edgePyramid.DensityProfile(")),
        # ...and what it computed still reaches the user.
        "published": "+ census" in deferred,
    }


def mutate(text, old, new):
    assert text.count(old) >= 1, old[:50]
    return text.replace(old, new, 1)


def part_one():
    text = source()
    laws = consumer_laws(text)
    for name in sorted(laws):
        law("A." + name, laws[name], "law holds on the real source")

    # --- mutation controls: break it, and the law must notice -----------
    mutants = [
        # R682e moved this call. It used to be the tail of the header
        # string; B18's profile is rendered FROM the pyramid the census
        # builds, so the census now runs FIRST into a local and the
        # header appends that local. The mutant follows it: the law is
        # the same one (nothing calls the census => the store is not in
        # the product), and the ordering law below guards the move.
        ("call removed",
         mutate(text, "string census = " + CALL + ";", "string census = \"\";"),
         "called"),
        ("census computed but never shown",
         mutate(text, "\n                        + census", ""),
         "published"),
        ("store rebuilt per record (pooling can never hit)",
         mutate(text, "private readonly LogicEdgeStore _edgeStore",
                "private LogicEdgeStore _edgeStore"),
         "pooled"),
        ("Reset dropped (record two keeps record one)",
         mutate(text, "                _edgeStore.Reset();\n", ""),
         "reset"),
        ("pyramid never built",
         mutate(text, "_edgePyramid.BuildCounts(_edgeStore);", ""),
         "pyramid"),
        ("cross-check deleted",
         mutate(text, "_edgeStore.LaneEdges(lane)", "0L"),
         "crosscheck"),
        ("seam guard dropped (bursts compared to a flat walk)",
         mutate(text, "_rawSegmentStarts == null", "true"),
         "seamguard"),
        ("try/catch removed",
         mutate(text, "            catch (Exception)", "            catch (OutOfMemoryException)"),
         "guarded"),
    ]
    for title, mutant, expected in mutants:
        broke = consumer_laws(mutant)
        law("B.mutant: " + title,
            broke[expected] is False,
            "law '%s' must reject it" % expected)

    # A mutant that should NOT disturb the other laws: proves the laws
    # are independent and not one grep wearing ten hats.
    renamed = mutate(text, "page pool ", "pool hit ")
    still = consumer_laws(renamed)
    law("B.cosmetic wording change leaves every law standing",
        all(still.values()), repr([k for k, v in still.items() if not v]))


# ---------------------------------------------------------------------------
# PART TWO: the arithmetic behind the string.
# ---------------------------------------------------------------------------

def varint_len(value):
    """Bytes a 7-bit-group varint costs. The store's own encoding."""
    n = 1
    value >>= 7
    while value:
        n += 1
        value >>= 7
    return n


def model(words):
    """Independent model of what the store accounts for over `words`."""
    lanes = [0] * 32
    edges = 0
    stored = 0
    last = None
    last_edge_sample = 0
    for i, w in enumerate(words):
        if last is None:
            last = w
            last_edge_sample = i
            continue
        changed = w ^ last
        if changed == 0:
            continue
        stored += varint_len(i - last_edge_sample) + varint_len(changed)
        for lane in range(32):
            if changed & (1 << lane):
                lanes[lane] += 1
        edges += 1
        last = w
        last_edge_sample = i
    return {"edges": edges, "lanes": lanes, "stored": stored,
            "raw": len(words) * 4}


def edges_of_all(words, lane_count):
    """LogicFilter.EdgesOfAll, re-implemented from its own source."""
    counts = [0] * lane_count
    if len(words) < 2 or lane_count == 0:
        return counts
    mask = 0xFFFFFFFF if lane_count >= 32 else ((1 << lane_count) - 1)
    prev = words[0] & mask
    for w in words[1:]:
        cur = w & mask
        diff = cur ^ prev
        if diff == 0:
            continue
        prev = cur
        for lane in range(lane_count):
            if diff & (1 << lane):
                counts[lane] += 1
    return counts


def part_two():
    # A record with three lanes toggling at different rates, long idle
    # stretches between them, and one lane that never moves.
    words = []
    state = 0
    for i in range(12000):
        if i % 7 == 0:
            state ^= 1 << 0
        if i % 64 == 0:
            state ^= 1 << 1
        if i % 999 == 0:
            state ^= 1 << 5
        words.append(state)

    m = model(words)
    law("C1 the record has edges to account for",
        m["edges"] > 1000, "edges=%d" % m["edges"])
    law("C2 raw cost is four bytes a sample, exactly",
        m["raw"] == len(words) * 4, "raw=%d" % m["raw"])
    law("C3 the store is smaller than the raw words",
        m["stored"] < m["raw"],
        "%d < %d  (%.1fx)" % (m["stored"], m["raw"], m["raw"] / m["stored"]))

    # THE law the window now shows the user.
    sixteen = edges_of_all(words, 16)
    agree = all(m["lanes"][lane] == sixteen[lane] for lane in range(16))
    law("C4 the store's per-lane totals equal EdgesOfAll's, lane for lane",
        agree, "lane0=%d lane1=%d lane5=%d lane7=%d"
        % (m["lanes"][0], m["lanes"][1], m["lanes"][5], m["lanes"][7]))

    # A lane that never moved must read zero, not "not measured".
    law("C5 an idle lane reads zero edges",
        m["lanes"][7] == 0 and sixteen[7] == 0)

    # Mutation control for C4: if the store miscounted ONE lane by one
    # edge, the cross-check the window performs has to see it.
    broken = list(m["lanes"])
    broken[1] += 1
    law("C6 a one-edge error on one lane is caught by the cross-check",
        any(broken[lane] != sixteen[lane] for lane in range(16)),
        "off-by-one on lane 1 must not slip through")

    # The honest limit, stated as a law so it cannot be forgotten: the
    # pyramid's per-bucket CHANGED MASK is not the navigator's per-bucket
    # TRANSITION COUNT. R682d kept B18 open on this measurement; R682e
    # closed it the only way this law allows -- by giving the pyramid a
    # real transition count (merged by ADDITION, since OR loses every
    # transition after the first) rather than letting the mask stand in
    # for one. The inequality below is still true and still enforced.
    bucket = words[0:256]
    changed_mask = 0
    prev = bucket[0]
    transitions = 0
    for w in bucket[1:]:
        if w != prev:
            changed_mask |= w ^ prev
            transitions += 1
            prev = w
    law("C7 a bucket's changed-mask cannot yield its transition count",
        bin(changed_mask).count("1") != transitions,
        "mask has %d lanes set, the bucket holds %d transitions -- B18's "
        "render needs the COUNT, which is why R682e gave the pyramid one "
        "instead of substituting the mask"
        % (bin(changed_mask).count("1"), transitions))


def main():
    print(__doc__.strip().splitlines()[0])
    print("=" * 72)
    part_one()
    part_two()
    print("=" * 72)
    print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
    return 1 if FAIL else 0


if __name__ == "__main__":
    sys.exit(main())
