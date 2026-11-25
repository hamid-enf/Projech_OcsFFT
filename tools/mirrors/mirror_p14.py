#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_p14 — THE WIRE-HOLE ROUND (P1-4, the cloud+GPT audit's tap item).
The audit's anchor: «تپ FFT/STFT از wire hole خبر ندارد. FeedChunk پیش از
منطق hole صدا زده می‌شود؛ mirror شکاف را NaN می‌کند، تپ نه. اثر: بلوک FFT
یا فریم STFT روی hole دوخته می‌شود و splatter و spur کاذب می‌سازد.» — and
its fix contract: «فقط متادیتا، نه مسیر داده‌ای موازی: GapSeq و اندیس
آخرین gap در تپ. SnapshotLatest طول "پس از آخرین gap" را برگرداند و STFT
از Gap() استفاده کند.»

THE DEFECTS, voted on the code before a line moved (both reproduced by
this mirror):
  (1) THE SEW: the scope's drain feeds the tap ring BEFORE the wire
      clock is consulted — the ring's own continuity lands the post-gap
      chunk contiguously behind the pre-gap tail, so an STFT frame (and
      the FFT's SnapshotLatest block) SEWS ACROSS the device's lost
      samples: a fabricated phase jump the scope's own mirror would
      never draw (it opens an epoch on the same jump).
  (2) THE E-2 CURSOR BUG (found by this round's 0-to-100 read, latent
      in the wrap-skip path): ReadNew clamps a behind cursor to the
      oldest retained sample and returns data starting THERE, but the
      live loop advanced its cursor by `got` alone — the same oldest
      block re-fed over and over, each pass firing another Gap(~backlog):
      duplicated rows and an axis that races ahead by whole screens.

THE LAW (metadata only — never a parallel data path):
  * the scope NAMES the hole before the post-gap chunk lands
    (NoteGap: a mark at the ring's write frontier, back-to-back holes
    merge); the ledger rebases when the output grid's rate changes (a
    new grid never compares against the old one's end);
  * SnapshotLatest caps the take at the post-gap tail (the length
    since the LAST gap — older holes are all before it by construction);
  * the STFT read (ReadNew + the reader's gap watermark) stops at the
    first UNCONSUMED mark, reports it, and the loop hands it to the
    streamer's Gap — the staged half-frame dies, the hole's duration
    becomes blank rows, the axis stays honest;
  * the watermark rises to the clamp when the wrap fires: the skip's
    ONE big Gap subsumes every hole at or below the oldest retained
    sample (a mark exactly AT the frontier still fires — the parked
    reader has pre-gap samples staged; that sew is the round's subject);
  * the wrap-skip now ADVANCES the cursor (skipped + got — the E-2
    re-feed dies).

The twins carry BOTH laws (old and new) so every proof is a same-data
comparison: the defect reproduced on the old law, the law green on the
new one, and the no-hole regression bit-identical between them.
"""
import sys


# ----------------------------------------------------------------------
# the ScopeTapChannel twin (the ring, the marks, the reads)
# ----------------------------------------------------------------------
class TapChannel(object):
    def __init__(self, capacity):
        self.cap = capacity
        self.buf = []          # the retained samples, oldest first: [oldest, written)
        self.written = 0       # the fed clock (total samples ever fed)
        self.marks = []        # [(fed_at, missing)] — the wire holes, ascending
        self.gap_seq = 0       # the holes ever noted (monotonic)
        self.last_read = []    # the data the last read returned (the feed payload)

    # ---- the writer side -------------------------------------------------
    def copy_in(self, samples):
        self.buf.extend(samples)
        self.written += len(samples)
        if len(self.buf) > self.cap:
            del self.buf[: len(self.buf) - self.cap]
        self._prune()

    def note_gap(self, missing):
        if missing <= 0:
            return
        self.gap_seq += 1
        if self.marks and self.marks[-1][0] == self.written:
            fed_at, m = self.marks[-1]
            self.marks[-1] = (fed_at, m + missing)   # back-to-back: no data between
        else:
            self.marks.append((self.written, missing))

    def _prune(self):
        held = self.written if self.written < self.cap else self.cap
        oldest = self.written - held
        while self.marks and self.marks[0][0] < oldest:
            self.marks.pop(0)

    # ---- the reader side: the OLD law (E-2's 3-arg read, pre-P1-4) -------
    def read_new_old(self, frm, dest_len):
        held = self.written if self.written < self.cap else self.cap
        oldest = self.written - held
        skipped = oldest - frm if frm < oldest else 0
        if frm < oldest:
            frm = oldest
        available = self.written - frm
        if available <= 0:
            self.last_read = []
            return 0, skipped
        want = available if available < dest_len else dest_len
        base = frm - oldest
        self.last_read = self.buf[base: base + want]
        return want, skipped

    # ---- the reader side: the NEW law (the gap-aware read) ---------------
    def read_new(self, frm, gaps_fed_up_to, dest_len):
        """Returns (got, skipped, gap_at, gap_missing). The data is ONE
        contiguous run starting at max(frm, oldest); gap_missing > 0
        names a hole that begins exactly at frm + got (or at frm when
        got == 0). The caller advances its cursor by skipped + got and
        its watermark to gap_at when it consumes the hole."""
        gap_at = 0
        gap_missing = 0
        held = self.written if self.written < self.cap else self.cap
        oldest = self.written - held
        skipped = oldest - frm if frm < oldest else 0
        if frm < oldest:
            frm = oldest
        # the first UNCONSUMED hole: past the watermark, and past the
        # clamp when the wrap fired (the skip's one big Gap subsumes
        # every hole at or below the oldest retained sample)
        thresh = gaps_fed_up_to
        if skipped > 0 and oldest > thresh:
            thresh = oldest
        gi = -1
        for i in range(len(self.marks)):
            if self.marks[i][0] > thresh:
                gi = i
                break
        # the belt: an unconsumed hole the cursor already passed (the
        # invariant says never — every jump raises the watermark)
        if gi >= 0 and self.marks[gi][0] < frm:
            self.last_read = []
            return 0, 0, self.marks[gi][0], self.marks[gi][1]
        available = self.written - frm
        if available <= 0 or (gi >= 0 and self.marks[gi][0] <= frm):
            if gi >= 0 and self.marks[gi][0] == frm:
                gap_at = frm
                gap_missing = self.marks[gi][1]
            self.last_read = []
            return 0, skipped, gap_at, gap_missing
        want = available if available < dest_len else dest_len
        if gi >= 0 and frm + want > self.marks[gi][0]:
            want = self.marks[gi][0] - frm
        if gi >= 0 and frm + want == self.marks[gi][0]:
            gap_at = self.marks[gi][0]
            gap_missing = self.marks[gi][1]
        if want <= 0:
            self.last_read = []
            return 0, skipped, gap_at, gap_missing
        base = frm - oldest
        self.last_read = self.buf[base: base + want]
        return want, skipped, gap_at, gap_missing

    # ---- the FFT's block: old (the sew) vs new (the post-gap tail) -------
    def snapshot_latest_old(self, n):
        if n <= 0 or not self.buf:
            return []
        return list(self.buf[-n:])

    def snapshot_latest_new(self, n):
        # the run starts at the OLDEST RETAINED sample when no mark sits
        # inside (the whole ring is one contiguous run — the mirror's own
        # catch: the first draft zeroed the no-marks tail)
        held = self.written if self.written < self.cap else self.cap
        cap = self.written - held
        if self.marks and self.marks[-1][0] > cap:
            cap = self.marks[-1][0]
        tail = self.written - cap
        want = n if n < tail else tail
        if want <= 0:
            return []
        return list(self.buf[len(self.buf) - want:])


# ----------------------------------------------------------------------
# the StftStreamer twin (the framing + the honest hole)
# ----------------------------------------------------------------------
class MiniStft(object):
    def __init__(self, n, hop):
        self.n = n
        self.hop = hop
        self.staged = []
        self.consumed = 0          # the fed samples handed to the streamer
        self.frames_emitted = 0
        self.frames = []           # (start_fed_position, sample_count)
        self.gap_events = []       # [dropped]

    def feed(self, samples):
        self.staged.extend(samples)
        self.consumed += len(samples)
        out = []
        while len(self.staged) >= self.n:
            start = self.consumed - len(self.staged)
            frame = list(self.staged[: self.n])
            out.append((start, frame))
            self.frames.append((start, frame))
            del self.staged[: self.hop]
            self.frames_emitted += 1
        return out

    def gap(self, dropped):
        self.staged = []
        blank = dropped // self.hop
        self.frames_emitted += blank
        self.gap_events.append(dropped)
        return blank


# ----------------------------------------------------------------------
# the reader loops (the SpectrogramWindow live drain, both laws)
# ----------------------------------------------------------------------
def drain_old_law(chan, stft, buf_len, cursor):
    """E-2's loop, verbatim semantics — the defect twin (the cursor
    advances by got alone; the hole metadata does not exist)."""
    while True:
        got, skipped = chan.read_new_old(cursor, buf_len)
        if got <= 0:
            break
        cursor += got                     # THE E-2 BUG: the skip never advances
        if skipped > 0:
            stft.gap(skipped)
        stft.feed(chan.last_read)
        if chan.written - cursor <= 0:
            break
    return cursor


def drain_new_law(chan, stft, buf_len, cursor, gapfed):
    """P1-4's loop: the gap watermark rides the cursor; the skip and the
    hole both advance their own clock; the feed order is skip-gap, data,
    boundary-gap (the staged half-frame dies AFTER the pre-gap run's own
    frames were emitted, exactly then)."""
    while True:
        got, skipped, gap_at, gap_missing = chan.read_new(cursor, gapfed, buf_len)
        if skipped > 0:
            cursor += skipped
            gapfed = cursor
            stft.gap(skipped)
        if got > 0:
            stft.feed(chan.last_read)
            cursor += got
        if gap_missing > 0:
            stft.gap(gap_missing)
            gapfed = gap_at
        if got <= 0 and gap_missing <= 0 and skipped <= 0:
            break
    return cursor, gapfed


# ----------------------------------------------------------------------
# the scope-side ledger twin (ProcessAcquiredChunk's tap block)
# ----------------------------------------------------------------------
def feed_chunk(chan, samples, wire_start, ledger, rate):
    """The drain's tap block: the wire ledger compares the chunk's OUTPUT-
    grid start against the previous chunk's end; a jump NAMES the hole
    before the chunk lands. A rate change rebases (no cross-grid
    comparison). ledger = (prev_end, prev_rate) or None."""
    if wire_start is not None:
        prev_end, prev_rate = ledger if ledger else (-1, -1.0)
        if rate == prev_rate and prev_end >= 0 and wire_start > prev_end:
            chan.note_gap(wire_start - prev_end)
        ledger = (wire_start + len(samples), rate)
    chan.copy_in(samples)
    return ledger


# ----------------------------------------------------------------------
# the proofs
# ----------------------------------------------------------------------
FAILURES = []


def check(name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("[%s] %s%s" % (tag, name, (" — " + detail) if detail and not ok else ""))
    if not ok:
        FAILURES.append(name)


def spans_boundary(frames, boundary, n):
    """True when any frame's sample range crosses the fed-position boundary."""
    for start, vals in frames:
        cnt = len(vals)
        if start < boundary and start + cnt > boundary:
            return True
    return False


def tone(w0, w1, wire_to_fed):
    """Sample values = the wire index (the identity signal: every sample
    carries its own true device position through the sew)."""
    return [float(wire_to_fed(w)) for w in range(w0, w1)]


# T1 + T2 + T3: the wire hole (rolling drain, one channel)
def t_sew_and_law():
    N, HOP, BUF = 64, 32, 4096
    wire_chunks = [(0, 100), (140, 240)]      # a 40-sample wire hole between them
    boundary_fed = 100                        # the fed position where the post-gap chunk begins

    # ---- the OLD world: no marks, the ring sews -------------------------
    old_chan = TapChannel(1 << 19)
    for w0, w1 in wire_chunks:
        old_chan.copy_in([float(w) for w in range(w0, w1)])
    old_stft = MiniStft(N, HOP)
    drain_old_law(old_chan, old_stft, BUF, 0)
    check("T1 the sew reproduced (a frame spans the hole)",
          spans_boundary(old_stft.frames, boundary_fed, N),
          "no spanning frame — the defect vanished")
    # the identity signal proof: a sewn frame carries wire 99 and wire 140
    # as ADJACENT samples (the 40-sample phase jump, inside one frame)
    sewn = [f for f in old_stft.frames if 99.0 in f[1] and 140.0 in f[1]]
    check("T1 the sewn frame joins wire 99 to wire 140",
          len(sewn) >= 1,
          "sewn frames: %r" % ([f[0] for f in old_stft.frames],))

    # ---- the NEW world: the ledger names the hole, the readers obey ------
    new_chan = TapChannel(1 << 19)
    ledger = None
    for w0, w1 in wire_chunks:
        ledger = feed_chunk(new_chan, [float(w) for w in range(w0, w1)],
                            w0, ledger, 100000.0)
    check("T2 the ledger named the hole (one mark, 40 samples)",
          new_chan.marks == [(boundary_fed, 40)] and new_chan.gap_seq == 1,
          "marks=%r seq=%d" % (new_chan.marks, new_chan.gap_seq))
    new_stft = MiniStft(N, HOP)
    cursor, gapfed = drain_new_law(new_chan, new_stft, BUF, 0, 0)
    check("T2 no frame spans the hole",
          not spans_boundary(new_stft.frames, boundary_fed, N),
          "frames=%r" % (new_stft.frames,))
    check("T2 the hole reached the streamer ONCE, exactly 40",
          new_stft.gap_events == [40], "gap_events=%r" % (new_stft.gap_events,))
    check("T2 the blank advance is 40//hop = 1 frame",
          new_stft.frames_emitted == len(new_stft.frames) + 1,
          "emitted=%d frames=%d" % (new_stft.frames_emitted, len(new_stft.frames)))
    check("T2 the post-gap frames restart at the boundary",
          all(f[0] >= boundary_fed for f in new_stft.frames if f[0] >= 64 - HOP and f[0] + N > boundary_fed) or
          all(f[0] >= boundary_fed for f in new_stft.frames if f[0] > boundary_fed - N),
          "frames=%r" % (new_stft.frames,))
    check("T2 the cursor caught up exactly (no re-feed)",
          cursor == new_chan.written and gapfed == boundary_fed,
          "cursor=%d written=%d gapfed=%d" % (cursor, new_chan.written, gapfed))

    # ---- T3: the FFT's block ---------------------------------------------
    blk = 150
    old_blk = old_chan.snapshot_latest_old(blk)
    new_blk = new_chan.snapshot_latest_new(blk)
    check("T3 the old FFT block spans the hole (wires 99|140 adjacent)",
          len(old_blk) == 150 and 99.0 in old_blk and 140.0 in old_blk,
          "len=%d" % len(old_blk))
    check("T3 the new FFT block is the exact post-gap tail",
          new_blk == [float(w) for w in range(140, 240)],
          "len=%d head=%r tail=%r" % (len(new_blk), new_blk[:2], new_blk[-2:]))
    check("T3 the cap is the length since the LAST gap",
          len(new_blk) == new_chan.written - new_chan.marks[-1][0],
          "len=%d" % len(new_blk))


# T4: the E-2 cursor bug (the wrap-skip re-feed)
def t_cursor_bug():
    cap, buf = 1000, 256
    old_chan = TapChannel(cap)
    new_chan = TapChannel(cap)
    data = [float(i) for i in range(3000)]
    old_chan.copy_in(data)
    new_chan.copy_in(data)      # written=3000, oldest=2000 in both

    old_stft = MiniStft(64, 32)
    drain_old_law(old_chan, old_stft, buf, 0)
    # coverage: the samples are the identity signal (value == absolute fed
    # position) — count how many times each position reached the streamer
    feed_log = []

    class LoggingStft(MiniStft):
        def feed(self, samples):
            feed_log.append(list(samples))
            return MiniStft.feed(self, samples)

    old2 = TapChannel(cap)
    old2.copy_in(data)
    st2 = LoggingStft(64, 32)
    drain_old_law(old2, st2, buf, 0)
    counts = {}
    for chunk_vals in feed_log:
        for v in chunk_vals:
            counts[v] = counts.get(v, 0) + 1
    check("T4 the old wrap-skip re-feeds the same oldest block",
          counts and max(counts.values()) > 2,
          "max coverage=%s" % (max(counts.values()) if counts else "none"))
    check("T4 the old loop fired a Gap per pass (the axis races)",
          len(st2.gap_events) > 1, "gap_events=%r" % (st2.gap_events,))

    new_stft = MiniStft(64, 32)
    drain_new_law(new_chan, new_stft, buf, 0, 0)
    feed_log2 = []

    class LoggingStft2(MiniStft):
        def feed(self, samples):
            feed_log2.append(list(samples))
            return MiniStft.feed(self, samples)

    new2 = TapChannel(cap)
    new2.copy_in(data)
    st3 = LoggingStft2(64, 32)
    drain_new_law(new2, st3, buf, 0, 0)
    counts2 = {}
    for chunk_vals in feed_log2:
        for v in chunk_vals:
            counts2[v] = counts2.get(v, 0) + 1
    check("T4 the new wrap-skip feeds every retained sample EXACTLY once",
          counts2 and max(counts2.values()) == 1 and min(counts2.keys()) == 2000
          and max(counts2.keys()) == 2999,
          "max=%s min_pos=%s max_pos=%s" % (max(counts2.values()) if counts2 else None,
                                            min(counts2.keys()) if counts2 else None,
                                            max(counts2.keys()) if counts2 else None))
    check("T4 the new skip is ONE honest Gap of the whole backlog",
          st3.gap_events == [2000], "gap_events=%r" % (st3.gap_events,))


# T5: the no-hole regression (new law == old law, bit for bit)
def t_regression():
    N, HOP, BUF = 64, 32, 100
    chunks = [[float(i * 37 % 101) for i in range(70)] for _ in range(6)]
    old_chan, new_chan = TapChannel(1 << 19), TapChannel(1 << 19)
    for c in chunks:
        old_chan.copy_in(c)
        new_chan.copy_in(c)
    old_stft, new_stft = MiniStft(N, HOP), MiniStft(N, HOP)
    drain_old_law(old_chan, old_stft, BUF, 0)
    drain_new_law(new_chan, new_stft, BUF, 0, 0)
    check("T5 no holes: the frames are bit-identical",
          old_stft.frames == new_stft.frames,
          "%r vs %r" % (old_stft.frames, new_stft.frames))
    check("T5 no holes: no gap events on either law",
          old_stft.gap_events == [] and new_stft.gap_events == [])
    check("T5 no marks: SnapshotLatest old == new",
          old_chan.snapshot_latest_old(128) == new_chan.snapshot_latest_new(128))


# T6: the parked reader (the frontier mark fires exactly once)
def t_parked_reader():
    N, HOP, BUF = 64, 32, 4096
    chan = TapChannel(1 << 19)
    stft = MiniStft(N, HOP)
    # session start: the rebuild zeroes cursor AND watermark to the ring's now
    chan.copy_in([float(w) for w in range(0, 100)])
    cursor, gapfed = drain_new_law(chan, stft, BUF, 0, 0)
    check("T6 the reader parked at the frontier", cursor == 100 and gapfed == 0,
          "cursor=%d gapfed=%d" % (cursor, gapfed))
    staged_before = len(stft.staged)
    check("T6 the streamer holds a pre-gap half-frame", staged_before == 36,
          "staged=%d" % staged_before)
    # the wire hole lands AT the frontier, then the post-gap chunk
    chan.note_gap(50)
    chan.copy_in([float(w) for w in range(150, 250)])
    cursor, gapfed = drain_new_law(chan, stft, BUF, cursor, gapfed)
    check("T6 the frontier mark fired (the staged half-frame died)",
          stft.gap_events == [50] and len(stft.staged) < 36 + 100,
          "gap_events=%r staged=%d" % (stft.gap_events, len(stft.staged)))
    check("T6 no frame spans the boundary at fed 100",
          not spans_boundary(stft.frames, 100, N),
          "frames=%r" % (stft.frames,))
    check("T6 the hole fired EXACTLY once (no double blank)",
          stft.gap_events.count(50) == 1, "gap_events=%r" % (stft.gap_events,))
    check("T6 the watermark passed the mark (no re-fire on the next drain)",
          gapfed == 100)
    chan.copy_in([float(w) for w in range(250, 300)])
    cursor, gapfed = drain_new_law(chan, stft, BUF, cursor, gapfed)
    check("T6 the later drain fires nothing",
          stft.gap_events == [50] and cursor == chan.written == 250,
          "gap_events=%r cursor=%d written=%d" % (stft.gap_events, cursor, chan.written))


# T7: two holes inside one unread range
def t_two_holes():
    N, HOP, BUF = 64, 32, 4096
    chan = TapChannel(1 << 19)
    ledger = None
    plan = [(0, 100, 0), (130, 230, 130), (300, 400, 300)]   # (w0, w1, wire_start)
    for w0, w1, ws in plan:
        ledger = feed_chunk(chan, [float(w) for w in range(w0, w1)], ws, ledger, 100000.0)
    check("T7 both holes named", chan.marks == [(100, 30), (200, 70)],
          "marks=%r" % (chan.marks,))
    stft = MiniStft(N, HOP)
    cursor, gapfed = drain_new_law(chan, stft, BUF, 0, 0)
    check("T7 the gaps fired in order with the exact sizes",
          stft.gap_events == [30, 70], "gap_events=%r" % (stft.gap_events,))
    check("T7 no frame spans either boundary",
          not spans_boundary(stft.frames, 100, N) and not spans_boundary(stft.frames, 200, N),
          "frames=%r" % (stft.frames,))
    check("T7 the blank advance is 30//32 + 70//32 = 0 + 2",
          stft.frames_emitted == len(stft.frames) + 2,
          "emitted=%d frames=%d" % (stft.frames_emitted, len(stft.frames)))


# T8: the rate rebase (a grid change never fires a phantom hole)
def t_rebase():
    chan = TapChannel(1 << 19)
    ledger = None
    ledger = feed_chunk(chan, [1.0] * 100, 0, ledger, 100000.0)
    # the grid changes (decimation toggled): the wire index jumps to a new
    # grid — the ledger must REBASE, not name a phantom hole
    ledger = feed_chunk(chan, [2.0] * 100, 240, ledger, 50000.0)
    check("T8 the rebase fired no phantom NoteGap",
          chan.marks == [] and chan.gap_seq == 0,
          "marks=%r seq=%d" % (chan.marks, chan.gap_seq))
    # and the ledger tracks the NEW grid from here on (a real 40-sample
    # hole on the new grid: prevEnd 340, the next chunk starts at 380)
    ledger = feed_chunk(chan, [3.0] * 100, 380, ledger, 50000.0)
    check("T8 the rebased ledger still names real holes on the new grid",
          chan.marks == [(200, 40)] and chan.gap_seq == 1,
          "marks=%r" % (chan.marks,))


# T9: the wrap interplay (the skip subsumes marks at/below the oldest)
def t_wrap_interplay():
    N, HOP, BUF = 32, 16, 4096
    cap = 500
    chan = TapChannel(cap)
    ledger = None
    ledger = feed_chunk(chan, [1.0] * 200, 0, ledger, 100000.0)     # fed [0,200)
    ledger = feed_chunk(chan, [2.0] * 200, 260, ledger, 100000.0)   # hole 60 at fed 200
    ledger = feed_chunk(chan, [3.0] * 2000, 2460, ledger, 100000.0) # wraps it all away
    # written = 2400, oldest = 1900: the mark at fed 200 is pruned
    check("T9 the wrapped-away mark is pruned",
          chan.marks == [], "marks=%r" % (chan.marks,))
    stft = MiniStft(N, HOP)
    cursor, gapfed = drain_new_law(chan, stft, BUF, 0, 0)
    check("T9 the stalled reader's skip is ONE Gap of the whole backlog",
          stft.gap_events == [1900], "gap_events=%r" % (stft.gap_events,))
    check("T9 the retained tail fed exactly the newest 500",
          cursor == 2400 and stft.consumed == 500,
          "cursor=%d consumed=%d" % (cursor, stft.consumed))

    # the mark exactly AT the oldest retained sample: the skip subsumes it
    chan2 = TapChannel(cap)
    ledger = None
    ledger = feed_chunk(chan2, [1.0] * 200, 0, ledger, 100000.0)
    ledger = feed_chunk(chan2, [2.0] * 200, 260, ledger, 100000.0)  # hole 60 at fed 200
    ledger = feed_chunk(chan2, [3.0] * 1700, 2460, ledger, 100000.0)
    # written = 2100, oldest = 1600 — the mark at 200 pruned; add one more
    # chunk so a NEW hole lands exactly at the future oldest = 2100-500+...
    # instead: craft directly — mark at exactly the oldest retained
    chan3 = TapChannel(cap)
    chan3.copy_in([1.0] * 500)          # fed [0,500) — fills the ring exactly
    chan3.note_gap(64)                   # a hole at fed 500 (the frontier)
    chan3.copy_in([2.0] * 500)          # fed [500,1000): written=1000, oldest=500
    # the mark at fed 500 == oldest: the skip must subsume it (ONE gap)
    stft3 = MiniStft(N, HOP)
    cursor, gapfed = drain_new_law(chan3, stft3, BUF, 0, 0)
    check("T9 a mark at exactly the oldest is SUBSUMED by the skip (no double)",
          stft3.gap_events == [500], "gap_events=%r" % (stft3.gap_events,))
    # and a mark just ABOVE the oldest still fires on its own
    chan4 = TapChannel(cap)
    chan4.copy_in([1.0] * 400)          # fed [0,400)
    chan4.note_gap(64)                   # hole at fed 400
    chan4.copy_in([2.0] * 200)          # fed [400,600)
    chan4.copy_in([3.0] * 400)          # fed [600,1000): oldest=500
    # the mark at 400 pruned; craft the above-oldest case directly:
    chan5 = TapChannel(cap)
    chan5.copy_in([1.0] * 600)          # fed [0,600)
    chan5.note_gap(48)                   # hole at fed 600
    chan5.copy_in([2.0] * 400)          # fed [600,1000): oldest=500, mark at 600 > oldest
    stft5 = MiniStft(N, HOP)
    cursor, gapfed = drain_new_law(chan5, stft5, BUF, 0, 0)
    check("T9 the skip and the above-oldest hole BOTH fire, in order",
          stft5.gap_events == [500, 48],
          "gap_events=%r" % (stft5.gap_events,))
    check("T9 no frame spans the above-oldest boundary at fed 600",
          not spans_boundary(stft5.frames, 600, N), "frames=%r" % (stft5.frames,))


# T10: back-to-back holes merge at the channel level
def t_merge():
    chan = TapChannel(1 << 19)
    chan.copy_in([1.0] * 50)
    chan.note_gap(30)
    chan.note_gap(70)      # no data between — ONE hole of 100
    chan.copy_in([2.0] * 50)
    check("T10 back-to-back holes merge into one mark",
          chan.marks == [(50, 100)] and chan.gap_seq == 2,
          "marks=%r seq=%d" % (chan.marks, chan.gap_seq))


# T11: the defensive belt (an unconsumed mark below the cursor)
def t_belt():
    chan = TapChannel(1 << 19)
    chan.copy_in([1.0] * 100)
    chan.note_gap(40)       # a mark at fed 100
    # the reader's cursor is ALREADY past it (the invariant broke) — the
    # belt must name it BEFORE any data (got=0), then progress
    got, skipped, gap_at, gap_missing = chan.read_new(150, 0, 4096)
    check("T11 the belt names the passed mark with no data",
          got == 0 and skipped == 0 and gap_at == 100 and gap_missing == 40,
          "got=%d skipped=%d gap_at=%d gap_missing=%d" % (got, skipped, gap_at, gap_missing))
    got, skipped, gap_at, gap_missing = chan.read_new(150, 100, 4096)
    check("T11 the raised watermark reads the data normally",
          got == 0 and gap_missing == 0,
          "got=%d gap_missing=%d" % (got, gap_missing))


# T12: SnapshotLatest with no marks is the old law, bit for bit (warm-up too)
def t_snapshot_regression():
    chan = TapChannel(1000)
    chan.copy_in([float(i) for i in range(600)])
    check("T12 snapshot (no marks, ring not full) old == new",
          chan.snapshot_latest_old(800) == chan.snapshot_latest_new(800)
          and len(chan.snapshot_latest_new(800)) == 600)
    chan.copy_in([float(i) for i in range(600, 1500)])
    check("T12 snapshot (no marks, wrapped) old == new",
          chan.snapshot_latest_old(700) == chan.snapshot_latest_new(700)
          and chan.snapshot_latest_new(700) == [float(i) for i in range(800, 1500)])


def main():
    t_sew_and_law()
    t_cursor_bug()
    t_regression()
    t_parked_reader()
    t_two_holes()
    t_rebase()
    t_wrap_interplay()
    t_merge()
    t_belt()
    t_snapshot_regression()
    if FAILURES:
        print("MIRROR P14 FAILED: %d proof(s): %s" % (len(FAILURES), ", ".join(FAILURES)))
        return 1
    print("MIRROR P14: all proofs passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
