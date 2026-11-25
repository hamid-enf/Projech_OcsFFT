#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R686 mirror - WHERE the scope's fold is still paid per sample, and
whether NativeEnvelopePyramid can be dropped in to cover it.

The ledger's next item said the pyramid "just needs a draw path". This
measures whether that is true. Nothing here changes product code; it
establishes what the next round must actually build, with numbers, and
is kept because the conclusion is a standing constraint.

THREE QUESTIONS.

1. WHERE DOES LiveEnvelopeIndex REFUSE? R683 wired LEI into the scope's
   fold behind two gates (SimpleLineChart.xaml.cs:1610):

       windowSamples >= 262144                        (LeiMinWindowSamples)
       windowSamples >= 4.0 * buckets * BlockSize     (BlockSize = 64)

   The second is a condition on the BUCKET WIDTH W = windowSamples /
   buckets: it says W >= 256. Below that the legacy per-sample loop
   runs, and the question is how much of the scope's real operating
   range that leaves uncovered.

2. WHAT WOULD THE PYRAMID BUY THERE? Its base block is 16 samples
   (BaseBlockLog = 4) against LEI's 64, so it can still answer buckets
   that are too narrow for a LEI block. This counts the reads
   ReduceRange performs -- the largest aligned stored block at each
   cursor step, plus the ragged ends -- against the W reads the
   per-sample fold performs. The read model is the same one R683's
   mirror used, re-derived here rather than imported, so the two are
   independent.

3. CAN IT BE DROPPED IN? No, and this is the finding. The live path is
   a RING with EPOCHS: it evicts from the head when it wraps, and it
   seals a block at an epoch boundary so that no block spans two time
   bases. LEI has EvictBefore and Seal for exactly that.
   NativeEnvelopePyramid has neither, and its own AppendTail header
   says the caller "must rebuild from scratch on any epoch or rate
   change". Rebuilding per frame is the cost the pyramid exists to
   avoid, so a drop-in is not available. This encodes that as an
   assertion against the two source files, so the claim cannot rot.
"""
from __future__ import print_function

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
CHART = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting", "Views",
                     "SimpleLineChart.xaml.cs")
LEI = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Streams",
                   "LiveEnvelopeIndex.cs")
PYR = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting.Native",
                   "NativeEnvelopePyramid.cs")

LEI_BLOCK = 64
LEI_MIN_WINDOW = 262144.0
LEI_GATE_FACTOR = 4.0
PYR_BASE_LOG = 4          # base block = 16 samples


def read(path):
    return io.open(path, encoding="utf-8-sig", errors="replace").read()


def lei_engages(window, buckets):
    """The gate as written at SimpleLineChart.xaml.cs:1610."""
    return (window >= LEI_MIN_WINDOW
            and window >= LEI_GATE_FACTOR * buckets * LEI_BLOCK)


def pyramid_reads(start, end, levels):
    """ReduceRange's cost: seed one sample, then repeatedly take the
    largest aligned stored block that starts at the cursor and ends at
    or before the range end; fall back to one sample when none fits."""
    if end <= start:
        return 0
    cursor = start + 1
    reads = 1
    while cursor < end:
        used = -1
        for lv in range(levels - 1, -1, -1):
            size = 1 << (PYR_BASE_LOG + lv)
            if cursor % size == 0 and cursor + size <= end:
                used = size
                break
        if used < 0:
            cursor += 1          # a ragged sample
        else:
            cursor += used       # one stored block
        reads += 1
    return reads


def lei_reads(start, end):
    """LiveEnvelopeIndex's cost for one bucket. ONE level, 64-sample
    blocks: take every whole aligned block inside the range and read
    the rest sample by sample. This is the comparison the pyramid has
    to beat where LEI already draws -- without it, "the pyramid is
    faster" only says it beats the per-sample loop, which LEI also
    does."""
    if end <= start:
        return 0
    first = ((start + LEI_BLOCK - 1) // LEI_BLOCK) * LEI_BLOCK
    last = (end // LEI_BLOCK) * LEI_BLOCK
    if last <= first:
        return end - start                  # no whole block fits
    blocks = (last - first) // LEI_BLOCK
    return (first - start) + blocks + (end - last)


def levels_for(n):
    lv = 0
    size = 1 << PYR_BASE_LOG
    while size <= n:
        lv += 1
        size <<= 1
    return max(1, lv)


def main():
    failures = []
    checks = 0

    # ---- 1. the uncovered band ------------------------------------
    # Sweep the scope's real geometry: chart widths that exist, and
    # window depths from a tight zoom to the live-tail cap.
    buckets_list = [800, 1280, 1600, 1920, 2560, 3840]
    windows = [4096, 8192, 16384, 32768, 65536, 131072, 262144,
               524288, 1048576]
    uncovered = []
    covered = []
    for buckets in buckets_list:
        for window in windows:
            checks += 1
            w = float(window) / buckets
            if lei_engages(window, buckets):
                covered.append((buckets, window, w))
                # the gate must imply a bucket at least 4 blocks wide,
                # which is the reason the factor is there at all
                if w < LEI_GATE_FACTOR * LEI_BLOCK - 1e-9:
                    failures.append(
                        "LEI engaged at W=%.1f, narrower than %d"
                        % (w, LEI_GATE_FACTOR * LEI_BLOCK))
            else:
                uncovered.append((buckets, window, w))

    # The headline case from the bottleneck investigation.
    checks += 1
    if lei_engages(65536, 1600):
        failures.append("LEI claimed the 65536/1600 case; the "
                        "investigation says the legacy fold runs there")

    # ---- 2. what the pyramid would buy in that band ----------------
    rows = []
    for w in (16, 24, 41, 64, 128, 256, 1024, 4096):
        n = 262144
        lv = levels_for(n)
        # average over every alignment of a W-wide bucket, which is what
        # an arbitrary window offset produces in practice
        total = 0
        lei_total = 0
        trials = 0
        for off in range(0, 512):
            s = off
            e = s + w
            if e > n:
                break
            total += pyramid_reads(s, e, lv)
            lei_total += lei_reads(s, e)
            trials += 1
        avg = float(total) / trials
        lei_avg = float(lei_total) / trials
        checks += 1
        if avg > w + 1e-9:
            failures.append("pyramid read more than the plain fold at W=%d "
                            "(%.1f vs %d)" % (w, avg, w))
        # and it must never be wrong about the count being positive
        checks += 1
        if avg < 1.0:
            failures.append("pyramid reported under one read at W=%d" % w)
        checks += 1
        if lei_avg > w + 1e-9:
            failures.append("LEI read more than the plain fold at W=%d" % w)
        # the whole premise of a dyadic ladder: it must never lose to a
        # single-level index of a coarser block
        checks += 1
        if avg > lei_avg + 1e-9:
            failures.append("the pyramid LOST to LEI at W=%d (%.1f vs %.1f)"
                            % (w, avg, lei_avg))
        rows.append((w, avg, w / avg, lei_avg, w / lei_avg,
                     lei_engages(w * 1600, 1600)))

    # ---- 3. the drop-in claim --------------------------------------
    pyr = read(PYR)
    lei = read(LEI)
    chart = read(CHART)

    checks += 1
    if "public void EvictBefore" not in lei:
        failures.append("LEI lost EvictBefore; the ring model changed")
    checks += 1
    if "public void Seal" not in lei:
        failures.append("LEI lost Seal; the epoch model changed")

    # the pyramid must still lack both, or this file's conclusion is stale
    checks += 1
    if re.search(r"public\s+void\s+EvictBefore", pyr):
        failures.append("the pyramid GAINED eviction -- re-open the "
                        "drop-in question, this mirror's conclusion is stale")
    checks += 1
    if re.search(r"public\s+void\s+Seal\b", pyr):
        failures.append("the pyramid GAINED sealing -- re-open the "
                        "drop-in question, this mirror's conclusion is stale")
    checks += 1
    if "must therefore rebuild from scratch on any epoch or" not in pyr:
        failures.append("the pyramid's statefulness warning moved or was "
                        "reworded; re-read it before trusting this result")

    # the gate constants this file models must still be the ones in force
    checks += 1
    if "4.0 * buckets * LiveEnvelopeIndex.BlockSize" not in chart:
        failures.append("the LEI draw gate changed shape; the coverage "
                        "numbers below no longer describe the product")
    checks += 1
    if "LeiMinWindowSamples = 262144.0" not in chart:
        failures.append("LeiMinWindowSamples changed; re-run the sweep")
    checks += 1
    if "public const int BlockSize = 64" not in lei:
        failures.append("LEI BlockSize changed; re-run the sweep")
    checks += 1
    if "public const int BaseBlockLog = 4" not in pyr:
        failures.append("the pyramid's base block changed; re-run the sweep")

    # ---- report ----------------------------------------------------
    print("mirror_r686_fold_coverage")
    print()
    print("  1. LEI draw coverage over the scope's real geometry")
    print("     gates: window >= %d AND window >= %.0f * buckets * %d"
          % (LEI_MIN_WINDOW, LEI_GATE_FACTOR, LEI_BLOCK))
    print("     => LEI needs a bucket at least %d samples wide"
          % int(LEI_GATE_FACTOR * LEI_BLOCK))
    print("     engaged in %d of %d geometries; the legacy per-sample "
          "fold runs in %d" % (len(covered), checks and len(covered) + len(uncovered),
                               len(uncovered)))
    print()
    print("     the scope's headline case, 65536 samples over 1600 buckets:")
    print("       bucket width W = %.1f samples -> LEI %s"
          % (65536 / 1600.0, "ENGAGES" if lei_engages(65536, 1600) else "REFUSES"))
    print()
    print("  2. reads per bucket, averaged over 512 alignments")
    print("     plain fold = W reads. LEI = one level of 64. Pyramid =")
    print("     dyadic from a %d-sample base." % (1 << PYR_BASE_LOG))
    print()
    print("       W     LEI reads  vs fold | PYR reads  vs fold | LEI drawing?")
    for (w, avg, ratio, lei_avg, lei_ratio, lei_ok) in rows:
        print("     %5d  %9.1f  %6.1fx | %9.1f  %6.1fx | %s"
              % (w, lei_avg, lei_ratio, avg, ratio,
                 "yes" if lei_ok else "NO - gap"))
    print()
    print("  3. drop-in: NO.")
    print("     The live path is a ring with epochs. LEI has EvictBefore")
    print("     and Seal; the pyramid has neither, and its own AppendTail")
    print("     header requires a rebuild from scratch on any epoch or")
    print("     rate change -- which is the cost it exists to avoid.")
    print("     Wiring it to the LIVE fold means giving it eviction and")
    print("     seam-sealing first. A FROZEN window has neither problem.")
    print()
    if failures:
        print("  FAILED: %d" % len(failures))
        for f in failures:
            print("    " + f)
        return 1
    print("  %d passed, 0 failed" % checks)
    return 0


if __name__ == "__main__":
    sys.exit(main())
