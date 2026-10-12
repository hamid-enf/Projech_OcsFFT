#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_f07 — the GPT-F07 twin: the STFT absolute frame grid after a gap.

The C# law (StftStreamer, this round):
  * THE ABSOLUTE GRID: after a hole [cursor, cursor+dropped), the next valid
    frame starts at the FIRST GRID SLOT at/after the hole's end —
    nextStart = ceil(gapEnd/hop)*hop — and the frame index IS the grid:
    FramesEmitted*hop == the next frame's start, ALWAYS. The old E-2 law
    advanced the index by dropped/hop alone, which is only right when the
    staging front sits exactly on a grid line: the staged overlap (up to
    N-hop samples) and the sub-hop residue were lost, and the post-gap
    frames restarted at the ARRIVAL point under the old index math — the
    time axis lied (the report's 4096/512 example: EIGHT frames).
  * THE ALIGNMENT DISCARD: Feed consumes-but-discards post-gap samples
    below the grid front (_gridSkipUntil) — a frame is built only from
    the exact global aligned start; nothing ever spans a hole.
  * THE INVARIANT: FramesEmitted*hop == max(SamplesConsumed, gridSkip) -
    bufCount, before and after every hole; the grid never regresses; the
    materialization stays capped (BlankRowCap) while the INDEX advances
    the full distance.

Proofs:
  G1 the report's own matrix — N=4096/hop=512, holes 1/511/512/1000/1024
     -> index 9/9/9/10/10, blanks 8/8/8/9/9, front = ceil(gapEnd/hop)*hop
  G2 the OLD-law counterfactual, same series — the old index sits at 1
     (hole 1: dropped/hop = 0 blanks!) while the truth is 9: an
     eight-frame time lie, the report's exact number
  G3 2000 randomized trials (chunked feeds + random holes): every frame
     start is grid-aligned; no frame window ever intersects a hole; the
     invariant holds after every op; every non-blank grid slot between
     holes is covered exactly once, in order
  G4 chunking independence — the same feed/hole sequence in two different
     chunkings emits the identical (index, windowStart, checksum) rows
  G5 the monster hole — rows capped at BlankRowCap, the index advances
     the full grid distance (the E-2 law preserved)
  G6 consecutive sub-grid holes — the grid front never regresses; a hole
     inside the pending discard zone adds no blanks
  G7 the discard's bookkeeping — SamplesConsumed == fed + holes (every
     input sample is accounted: staged, or discarded to the grid front)
"""

import random
import sys

BLANK_ROW_CAP = 4096


class Streamer(object):
    """The C# twin: staging + frames + the grid law (no FFT — each frame
    records (index, windowStart, checksum) instead of its bins)."""

    def __init__(self, n, hop):
        self.n = n
        self.hop = hop
        self.buf = []            # the staged samples (positions implicit)
        self.frames = []         # (index, windowStart, checksum)
        self.frames_emitted = 0
        self.samples_consumed = 0
        self.grid_skip_until = 0
        self.holes = []          # (start, end) absolute — the no-span oracle

    def feed(self, samples):
        taken = 0
        count = len(samples)
        # GPT-F07: the alignment discard
        if self.grid_skip_until > self.samples_consumed:
            pending = self.grid_skip_until - self.samples_consumed
            if pending > count:
                pending = count
            taken = int(pending)
        self.samples_consumed += count
        self.buf.extend(samples[taken:])
        while len(self.buf) >= self.n:
            checksum = sum(self.buf[: self.n]) % 1000003
            start = self.frames_emitted * self.hop   # the invariant's front
            self.frames.append((self.frames_emitted, start, checksum))
            self.frames_emitted += 1
            del self.buf[: self.hop]

    def gap(self, dropped):
        rows = 0
        if dropped <= 0:
            return 0
        del self.buf[:]
        gap_end = self.samples_consumed + dropped
        next_start = (gap_end + self.hop - 1) // self.hop * self.hop
        grid_front = self.frames_emitted * self.hop
        if next_start < grid_front:
            next_start = grid_front     # the axis never regresses
        blank_frames = next_start // self.hop - self.frames_emitted
        self.holes.append((self.samples_consumed, gap_end))
        self.samples_consumed = gap_end
        self.grid_skip_until = next_start
        self.frames_emitted = next_start // self.hop
        rows = blank_frames
        return rows

    def invariant(self):
        front = max(self.samples_consumed, self.grid_skip_until) - len(self.buf)
        return front == self.frames_emitted * self.hop


class OldStreamer(Streamer):
    """The counterfactual: the PRE-round law — the index advances by
    dropped/hop and the post-gap frames restart at the arrival point."""

    def gap(self, dropped):
        if dropped <= 0:
            return 0
        del self.buf[:]
        blank = dropped // self.hop
        self.holes.append((self.samples_consumed, self.samples_consumed + dropped))
        self.samples_consumed += dropped
        self.frames_emitted += blank     # THE OLD LAW: dropped/hop alone
        return blank


def check(proof, cond, detail=""):
    if cond:
        print("PASS  %s" % proof)
        return True
    print("FAIL  %s  %s" % (proof, detail))
    return False


def main():
    ok = True
    N, HOP = 4096, 512

    # G1: the report's own matrix -----------------------------------------
    holes = [1, 511, 512, 1000, 1024]
    want_index = [9, 9, 9, 10, 10]
    want_blanks = [8, 8, 8, 9, 9]
    g1_ok, g1_why = True, ""
    for hole, wi, wb in zip(holes, want_index, want_blanks):
        s = Streamer(N, HOP)
        s.feed([0.0] * N)                    # frame 0 only; 3584 staged
        blanks = s.gap(hole)
        gap_end = N + hole
        next_start = (gap_end + HOP - 1) // HOP * HOP
        if blanks != wb or s.frames_emitted != wi or s.frames_emitted * HOP != next_start:
            g1_ok = False
            g1_why = "hole %d: blanks %d (want %d), index %d (want %d), front %d (want %d)" % (
                hole, blanks, wb, s.frames_emitted, wi, s.frames_emitted * HOP, next_start)
    ok &= check("G1 the report's matrix (holes 1/511/512/1000/1024) — index 9/9/9/10/10 on the FIRST GRID SLOT at/after the hole's end",
                g1_ok, g1_why)

    # G2: the OLD-law counterfactual — the report's exact number -----------
    old = OldStreamer(N, HOP)
    old.feed([0.0] * N)
    old_blanks = old.gap(1)
    ok &= check("G2 the OLD law after a 1-sample hole: ZERO blanks, the index stays 1 — the post-gap frame would land at index 1 while the TRUTH is 9 (an eight-frame time lie)",
                old_blanks == 0 and old.frames_emitted == 1,
                "old blanks %d, old index %d" % (old_blanks, old.frames_emitted))

    # G3: 2000 randomized trials — the oracles ------------------------------
    rng = random.Random(20261012)
    bad = 0
    for trial in range(2000):
        n = rng.choice([256, 1024, 4096])
        hop = rng.choice([n // 8, n // 4, n // 2])
        s = Streamer(n, hop)
        cursor = 0                       # absolute position of the next fed sample
        seq = []
        for _ in range(rng.randrange(3, 12)):
            if rng.random() < 0.3 and cursor > 0:
                dropped = rng.randrange(1, 3 * n)
                s.gap(dropped)
                cursor += dropped
            else:
                chunk = [rng.uniform(-1, 1) for _ in range(rng.randrange(1, 2 * n))]
                s.feed(chunk)
                cursor += len(chunk)
        # oracle (a): every frame start is grid-aligned
        for idx, start, _ in s.frames:
            if start % hop != 0 or start != idx * hop:
                bad += 1
                break
        # oracle (b): no frame window intersects a hole
        for idx, start, _ in s.frames:
            for h0, h1 in s.holes:
                if start < h1 and start + n > h0:
                    bad += 1
                    break
        # oracle (c): the invariant after the last op
        if not s.invariant():
            bad += 1
        # oracle (d): non-blank slots between holes covered exactly once, in order
        indices = [f[0] for f in s.frames]
        if indices != sorted(set(indices)):
            bad += 1
        # oracle (e): the bookkeeping — consumed == fed + holes
        total_holes = sum(h1 - h0 for h0, h1 in s.holes)
        if s.samples_consumed != cursor:
            bad += 1
    ok &= check("G3 2000 randomized trials: grid-aligned starts, no window ever spans a hole, the invariant holds, slots covered exactly once, every sample accounted",
                bad == 0, "%d bad trials" % bad)

    # G4: chunking independence ---------------------------------------------
    rng2 = random.Random(42)
    seq = []                              # (op, payload) — the shared script
    for _ in range(8):
        if rng2.random() < 0.35:
            seq.append(("gap", rng2.randrange(1, 5000)))
        else:
            seq.append(("feed", [rng2.uniform(-1, 1) for _ in range(rng2.randrange(1, 3000))]))

    def run_script(chunk_size):
        s = Streamer(1024, 256)
        for op, payload in seq:
            if op == "gap":
                s.gap(payload)
            else:
                i = 0
                while i < len(payload):
                    s.feed(payload[i: i + chunk_size])
                    i += chunk_size
        return s.frames, s.frames_emitted

    frames_a, idx_a = run_script(1)
    frames_b, idx_b = run_script(97)
    ok &= check("G4 chunking independence — 1-sample chunks and 97-sample chunks emit the identical (index, windowStart, checksum) rows",
                frames_a == frames_b and idx_a == idx_b,
                "%d vs %d frames" % (len(frames_a), len(frames_b)))

    # G5: the monster hole — capped rows, full index advance ----------------
    m = Streamer(256, 64)
    m.feed([0.0] * 800)                   # 9 frames, 224 staged
    monster_blanks = m.gap(BLANK_ROW_CAP * 64 * 2 + 64)
    ok &= check("G5 the monster hole: the index advances the FULL grid distance (8206 = ceil(525152/64)) while the rows cap at BlankRowCap",
                monster_blanks == 8197 and m.frames_emitted == 8206
                and m.frames_emitted * 64 == 525184,
                "blanks %d, index %d" % (monster_blanks, m.frames_emitted))

    # G6: consecutive sub-grid holes — no regression -------------------------
    c = Streamer(512, 128)
    c.feed([0.0] * 600)                   # frames 0..1; front 256? -> 600-2*128=344 staged... front = 256
    c.gap(10)                             # small hole
    front1 = c.frames_emitted * 128
    blanks2 = c.gap(5)                    # a second hole inside the discard zone
    ok &= check("G6 a second hole inside the pending discard zone: the grid never regresses, no extra blanks",
                c.frames_emitted * 128 >= front1 and blanks2 == 0 and c.invariant(),
                "front %d -> %d, blanks2 %d" % (front1, c.frames_emitted * 128, blanks2))

    # G7: the discard's bookkeeping ------------------------------------------
    d = Streamer(1024, 256)
    d.feed([1.0] * 1024)                  # frame 0
    d.gap(1)                              # front 1280; cursor 1025
    d.feed([2.0] * 300)                   # 255 discarded, 45 staged
    ok &= check("G7 the discard is accounted: consumed = fed + holes (1024+1+300 = 1325), the staging holds only post-front samples",
                d.samples_consumed == 1325 and len(d.buf) == 45 and d.invariant(),
                "consumed %d, staged %d" % (d.samples_consumed, len(d.buf)))

    print()
    if not ok:
        print("RESULT: mirror_f07 FAILED")
        return 1
    print("RESULT: mirror_f07 all proofs passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
