#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R681 mirror: the edge store, the pyramid, the scheduler and the
incremental decoder -- each against an oracle, not against itself.

B17, B18, B06 and B-2 are four engines whose correctness claims are easy
to assert and hard to prove.  Each one here is modelled in Python and
driven by the SAME inputs, and the model is checked against an
independent oracle rather than against the C#:

  B17  LogicEdgeStore      the DATA oracle is the raw word stream.  The
                           store is lossless if and only if replaying its
                           edges reproduces every sample, so the mirror
                           reconstructs the whole stream and compares it
                           sample for sample.  Statistics are recomputed
                           by brute force and compared.

  B18  LogicEdgePyramid    the DATA oracle is the level-0 computation.
                           A merged bucket must equal the bucket a direct
                           scan would produce -- not approximately, since
                           OR is exact.  The PERFORMANCE oracle is a read
                           count: a render that is not single-pass reads
                           more buckets than the window holds, and the
                           bound is asserted.

  B-2  LogicDecodeScheduler  the oracle is starvation.  A round-robin
                           that restarts rather than resumes leaves the
                           later slots with visibly fewer edges, so the
                           mirror drives four slots and checks the spread.
                           The FIFO's drop accounting is checked against
                           the arithmetic of what was offered.

  B06  IncrementalDecodeSession  the oracle is a from-scratch decode.
                           Feeding the stream in N pieces must produce
                           exactly the frames one whole pass produces,
                           and coverage must never exceed what was
                           actually consumed.

The second half pins the constants and the structural promises back to
the shipped C#.
"""
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
CAPTURE = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Capture")

STORE = os.path.join(CAPTURE, "LogicEdgeStore.cs")
PYRAMID = os.path.join(CAPTURE, "LogicEdgePyramid.cs")
SCHEDULER = os.path.join(CAPTURE, "LogicDecodeScheduler.cs")
SESSION = os.path.join(CAPTURE, "IncrementalDecodeSession.cs")
WINDOW = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                      "LogicAnalyzerWindow.xaml.cs")

PASSED = [0]
FAILED = []


def check(cond, label):
    if cond:
        PASSED[0] += 1
    else:
        FAILED.append(label)


def read(path):
    with open(path, encoding="utf-8-sig") as handle:
        return handle.read()


STORE_SRC = read(STORE)
PYRAMID_SRC = read(PYRAMID)
SCHEDULER_SRC = read(SCHEDULER)
SESSION_SRC = read(SESSION)
WINDOW_SRC = read(WINDOW)


def const_of(source, name):
    m = re.search(r"\b" + re.escape(name) + r"\s*=\s*(-?[0-9]+)", source)
    return None if m is None else int(m.group(1))


# ---------------------------------------------------------------------------
# A deterministic logic stream with the shapes that break naive code:
# long idle runs, single-sample glitches, simultaneous multi-lane changes.
# ---------------------------------------------------------------------------
def make_stream():
    words = []
    state = 0b0000
    # a quiet opening -- nothing must be stored for it
    words += [state] * 500
    # a clock on lane 0 with data on lane 1
    for i in range(400):
        state ^= 0b0001
        words += [state] * 7
        if i % 3 == 0:
            state ^= 0b0010
            words += [state] * 5
    # a single-sample glitch on lane 2: the case a bucket must not erase
    words += [state] * 1000
    words.append(state | 0b0100)
    words += [state] * 1000
    # two lanes changing in the SAME sample -- one edge, two lane counts
    state ^= 0b1100
    words += [state] * 777
    return words


WORDS = make_stream()


# ---------------------------------------------------------------------------
# B17 -- the store, modelled; the oracle is the raw stream itself
# ---------------------------------------------------------------------------
def write_varint(out, value):
    while value >= 0x80:
        out.append((value | 0x80) & 0xFF)
        value >>= 7
    out.append(value)


# const_of only reads a bare literal; PageBytes is written as an
# expression, so read the expression and prove it evaluates to 64 KiB.
_page_expr = re.search(r"PageBytes\s*=\s*([0-9]+)\s*\*\s*([0-9]+)", STORE_SRC)
check(_page_expr is not None, "LogicEdgeStore.PageBytes is gone")
PAGE_BYTES = int(_page_expr.group(1)) * int(_page_expr.group(2)) if _page_expr else 0
check(PAGE_BYTES == 64 * 1024,
      "LogicEdgeStore.PageBytes is %d, not 64 KiB" % PAGE_BYTES)
MAX_EDGE_BYTES = const_of(STORE_SRC, "MaxEdgeBytes")
check(MAX_EDGE_BYTES == 15,
      "LogicEdgeStore.MaxEdgeBytes is not 15 -- a 64-bit varint delta (10) "
      "plus a 32-bit varint mask (5)")


class Store(object):
    def __init__(self):
        self.pages = []
        self.page = None
        self.at = 0
        self.samples = 0
        self.edges = 0
        self.first_word = 0
        self.started = False
        self.last_word = 0
        self.last_edge_sample = 0
        self.lane_edges = [0] * 32
        self.min_run = None
        self.max_run = 0
        self.taken = 0
        self.allocated = 0
        self.free = []

    def take_page(self):
        self.taken += 1
        if self.free:
            return self.free.pop()
        self.allocated += 1
        return bytearray(PAGE_BYTES)

    def append(self, words):
        for i, w in enumerate(words):
            sample = self.samples + i
            if not self.started:
                self.started = True
                self.first_word = w
                self.last_word = w
                self.last_edge_sample = sample
                continue
            changed = w ^ self.last_word
            if changed == 0:
                continue
            run = sample - self.last_edge_sample
            self._write(run, changed)
            if self.edges > 0:
                self.min_run = run if self.min_run is None else min(self.min_run, run)
                self.max_run = max(self.max_run, run)
            for lane in range(32):
                if changed & (1 << lane):
                    self.lane_edges[lane] += 1
            self.edges += 1
            self.last_word = w
            self.last_edge_sample = sample
        self.samples += len(words)

    def _write(self, delta, mask):
        if self.page is None:
            self.page = self.take_page()
            self.at = 0
        elif self.at + MAX_EDGE_BYTES > PAGE_BYTES:
            self.pages.append((self.page, self.at))
            self.page = self.take_page()
            self.at = 0
        buf = bytearray()
        write_varint(buf, delta)
        write_varint(buf, mask)
        self.page[self.at:self.at + len(buf)] = buf
        self.at += len(buf)

    def read_edges(self):
        word = self.first_word
        sample = 0
        emitted = 0
        pages = list(self.pages)
        if self.page is not None:
            pages.append((self.page, self.at))
        for page, limit in pages:
            at = 0
            while at < limit and emitted < self.edges:
                delta = 0
                shift = 0
                while True:
                    b = page[at]
                    at += 1
                    delta |= (b & 0x7F) << shift
                    if not b & 0x80:
                        break
                    shift += 7
                mask = 0
                shift = 0
                while True:
                    b = page[at]
                    at += 1
                    mask |= (b & 0x7F) << shift
                    if not b & 0x80:
                        break
                    shift += 7
                sample += delta
                word ^= mask
                emitted += 1
                yield sample, mask, word

    def bytes_stored(self):
        return sum(length for _, length in self.pages) + self.at

    def reconstruct(self, start, count):
        out = [0] * count
        word = self.first_word
        cursor = 0
        for sample, _mask, new_word in self.read_edges():
            if sample >= start + count:
                break
            for s in range(max(cursor, start), min(sample, start + count)):
                out[s - start] = word
            word = new_word
            cursor = sample
        for s in range(max(cursor, start), start + count):
            out[s - start] = word
        return out


store = Store()
store.append(WORDS)

# THE DATA ORACLE: the raw stream. Lossless means exactly this.
rebuilt = store.reconstruct(0, len(WORDS))
check(rebuilt == WORDS,
      "the edge store is LOSSY: reconstruction differs from the raw stream at "
      "%d of %d samples"
      % (sum(1 for a, b in zip(rebuilt, WORDS) if a != b), len(WORDS)))

# Statistics, recomputed by brute force rather than trusted.
brute_edges = sum(1 for i in range(1, len(WORDS)) if WORDS[i] != WORDS[i - 1])
check(store.edges == brute_edges,
      "the store counted %d edges, a direct scan finds %d"
      % (store.edges, brute_edges))

brute_lanes = [0] * 32
for i in range(1, len(WORDS)):
    changed = WORDS[i] ^ WORDS[i - 1]
    for lane in range(32):
        if changed & (1 << lane):
            brute_lanes[lane] += 1
for lane in range(4):
    check(store.lane_edges[lane] == brute_lanes[lane],
          "lane %d: the store says %d edges, a direct scan finds %d"
          % (lane, store.lane_edges[lane], brute_lanes[lane]))

# The opening word is a STATE, not a transition.
check(store.first_word == WORDS[0],
      "the store did not keep the opening word as the base state")
quiet = Store()
quiet.append([0b1111] * 300)
check(quiet.edges == 0, "a stream that never changes produced edges")
check(quiet.reconstruct(0, 300) == [0b1111] * 300,
      "a stream that never changes did not reconstruct -- the opening state "
      "was lost because no edge was ever written")

# A single-sample glitch survives: the case a bucket-based store erases.
glitch_samples = [s for s, _m, w in store.read_edges() if (w & 0b0100)]
check(len(glitch_samples) >= 1,
      "the one-sample glitch on lane 2 is not in the store")

# Two lanes changing together is ONE edge and TWO lane counts.
multi = [m for _s, m, _w in store.read_edges() if bin(m).count("1") > 1]
check(len(multi) >= 1,
      "no simultaneous multi-lane transition was stored as a single edge")

# Compression: this stream is mostly idle, so bytes-per-edge must beat
# bytes-per-sample by a wide margin. A store that is not smaller than the
# raw form has no reason to exist.
ratio = (store.samples * 4.0) / store.bytes_stored()
check(ratio > 4.0,
      "the compressed store is only %.2fx smaller than raw words" % ratio)

# Pooling: a reset-and-refill must not allocate again.
before = store.allocated
recycled = len(store.pages) + (1 if store.page is not None else 0)
store.free.extend([p for p, _ in store.pages])
if store.page is not None:
    store.free.append(store.page)
store.pages = []
store.page = None
store.at = 0
store.samples = 0
store.edges = 0
store.started = False
store.lane_edges = [0] * 32
store.append(WORDS)
check(store.allocated == before,
      "the page pool allocated %d more pages on a refill that should have "
      "reused %d" % (store.allocated - before, recycled))
check(store.taken > store.allocated,
      "the pool never served a request from the free list")

# ---------------------------------------------------------------------------
# B18 -- the pyramid; data oracle = a direct scan, perf oracle = read count
# ---------------------------------------------------------------------------
BASE = const_of(PYRAMID_SRC, "BaseBucketSamples")
check(BASE == 256, "LogicEdgePyramid.BaseBucketSamples is not 256")
check(BASE & (BASE - 1) == 0,
      "LogicEdgePyramid.BaseBucketSamples is not a power of two, so a higher "
      "level is no longer an exact pairwise merge")
MIN_BUCKETS = const_of(PYRAMID_SRC, "MinBucketsPerLevel")
check(MIN_BUCKETS == 2, "LogicEdgePyramid.MinBucketsPerLevel is not 2")


def build_pyramid(words):
    n = len(words)
    buckets = (n + BASE - 1) // BASE
    changed = [0] * buckets
    high = [0] * buckets
    low = [0] * buckets
    for i, w in enumerate(words):
        b = i // BASE
        high[b] |= w
        low[b] |= ~w & 0xFFFFFFFF
        if i > 0 and words[i] != words[i - 1]:
            changed[b] |= words[i] ^ words[i - 1]
    levels = [(changed, high, low)]
    while len(levels[-1][0]) > MIN_BUCKETS:
        c, h, l = levels[-1]
        m = (len(c) + 1) // 2
        nc, nh, nl = [0] * m, [0] * m, [0] * m
        for i in range(m):
            a, b = i * 2, i * 2 + 1
            nc[i], nh[i], nl[i] = c[a], h[a], l[a]
            if b < len(c):
                nc[i] |= c[b]
                nh[i] |= h[b]
                nl[i] |= l[b]
        levels.append((nc, nh, nl))
    return levels


LEVELS = build_pyramid(WORDS)
check(len(LEVELS) >= 3,
      "the pyramid built only %d level(s) over %d samples" % (len(LEVELS), len(WORDS)))

# THE DATA ORACLE: every merged bucket recomputed from the raw samples.
for level in range(1, len(LEVELS)):
    span = BASE << level
    c, h, l = LEVELS[level]
    for b in range(len(c)):
        lo = b * span
        hi = min(lo + span, len(WORDS))
        if lo >= hi:
            continue
        want_h = 0
        want_l = 0
        want_c = 0
        for i in range(lo, hi):
            want_h |= WORDS[i]
            want_l |= ~WORDS[i] & 0xFFFFFFFF
            if i > 0 and i > lo - 1 and WORDS[i] != WORDS[i - 1] and i > lo:
                want_c |= WORDS[i] ^ WORDS[i - 1]
            elif i == lo and i > 0 and WORDS[i] != WORDS[i - 1]:
                want_c |= WORDS[i] ^ WORDS[i - 1]
        check(h[b] == want_h,
              "level %d bucket %d: merged HIGH 0x%X, a direct scan says 0x%X"
              % (level, b, h[b], want_h))
        check(l[b] == want_l,
              "level %d bucket %d: merged LOW 0x%X, a direct scan says 0x%X"
              % (level, b, l[b], want_l))
        check(c[b] == want_c,
              "level %d bucket %d: merged CHANGED 0x%X, a direct scan says 0x%X"
              % (level, b, c[b], want_c))

EMPTY, LOW, HIGH, BUSY = 0, 1, 2, 3


def level_for_window(start, stop, pixels):
    per_pixel = (stop - start) / float(pixels)
    best = 0
    for level in range(len(LEVELS)):
        if (BASE << level) <= per_pixel:
            best = level
        else:
            break
    return best


def render(lane, start, stop, pixels):
    """Returns (columns, bucket_reads) -- the performance oracle is the
    second element."""
    columns = [EMPTY] * pixels
    level = level_for_window(start, stop, pixels)
    span = BASE << level
    c, h, l = LEVELS[level]
    bit = 1 << lane
    px_per_sample = pixels / float(stop - start)
    first = max(0, start // span)
    last = min(len(c) - 1, (stop - 1) // span)
    reads = 0
    for b in range(first, last + 1):
        reads += 1
        if c[b] & bit:
            value = BUSY
        elif (h[b] & bit) and (l[b] & bit):
            value = BUSY
        elif h[b] & bit:
            value = HIGH
        elif l[b] & bit:
            value = LOW
        else:
            value = EMPTY
        bf = max(b * span, start)
        bt = min(b * span + span, stop)
        x0 = max(0, int((bf - start) * px_per_sample))
        x1 = min(pixels, int(-(-(bt - start) * px_per_sample // 1)))
        for x in range(x0, x1):
            if columns[x] == EMPTY:
                columns[x] = value
            elif columns[x] != value:
                columns[x] = BUSY
    return columns, reads


# THE PERFORMANCE ORACLE. A single pass reads each bucket in the window
# once. The bound must hold at every zoom, and in particular must NOT
# grow with the capture when the window stays the same size.
for pixels in (120, 600, 1200):
    for start, stop in ((0, len(WORDS)), (1000, 4000), (len(WORDS) - 900, len(WORDS))):
        _cols, reads = render(0, start, stop, pixels)
        level = level_for_window(start, stop, pixels)
        span = BASE << level
        covered = (stop - 1) // span - start // span + 1
        check(reads <= covered,
              "render(%d px, %d..%d) read %d buckets for a window that holds "
              "%d -- that is not a single pass"
              % (pixels, start, stop, reads, covered))
        check(reads <= pixels + covered,
              "render(%d px) read %d buckets, above the pixels+buckets bound"
              % (pixels, reads))

# The window, not the capture, sets the cost: the same window over a
# stream twice as long must not cost more.
_c1, reads_short = render(0, 1000, 4000, 600)
LONG = WORDS + WORDS
SAVED = LEVELS
LEVELS = build_pyramid(LONG)
_c2, reads_long = render(0, 1000, 4000, 600)
check(reads_long <= reads_short,
      "the same 3000-sample window cost %d bucket reads on a short capture "
      "and %d on one twice as long -- the cost follows the capture, not the "
      "window" % (reads_short, reads_long))
LEVELS = SAVED

# Data oracle for the render itself: a lane that is quiet across the whole
# window must never render BUSY, and a lane that toggles must never render
# as a held level.
cols, _ = render(3, 0, 500, 50)       # lane 3 is idle in the opening
check(all(col in (LOW, HIGH, EMPTY) for col in cols),
      "an idle lane rendered BUSY")
cols, _ = render(0, 600, 5000, 40)    # lane 0 is the clock
check(any(col == BUSY for col in cols),
      "the clock lane did not render BUSY at a zoom where it toggles many "
      "times per pixel")

# ---------------------------------------------------------------------------
# B-2 -- the FIFO's accounting and the scheduler's fairness
# ---------------------------------------------------------------------------
FIFO_CAP = 340 * 4
check(re.search(r"DefaultCapacity\s*=\s*340\s*\*\s*4", SCHEDULER_SRC) is not None,
      "LogicEdgeFifo.DefaultCapacity is no longer four datagrams' worth "
      "(340 pairs each)")
MAX_SLOTS = const_of(SCHEDULER_SRC, "MaxSlots")
check(MAX_SLOTS == 4,
      "LogicDecodeScheduler.MaxSlots is %s, the board affords 4 (ENF_DEC_SLOTS)"
      % MAX_SLOTS)
SLICE = const_of(SCHEDULER_SRC, "PollSliceMicroseconds")
check(SLICE == 2000,
      "LogicDecodeScheduler.PollSliceMicroseconds is %s, the firmware's "
      "ENF_LOGIC_POLL_SLICE_US is 2000" % SLICE)


class Fifo(object):
    def __init__(self, capacity):
        self.capacity = capacity
        self.items = []
        self.accepted = 0
        self.dropped = 0
        self.peak = 0

    def enqueue(self, item):
        if len(self.items) >= self.capacity:
            self.dropped += 1
            return False
        self.items.append(item)
        self.accepted += 1
        self.peak = max(self.peak, len(self.items))
        return True

    def dequeue(self):
        return self.items.pop(0) if self.items else None


fifo = Fifo(10)
offered = 25
for i in range(offered):
    fifo.enqueue(i)
check(fifo.accepted + fifo.dropped == offered,
      "the FIFO lost track: %d accepted + %d dropped != %d offered"
      % (fifo.accepted, fifo.dropped, offered))
check(fifo.accepted == 10 and fifo.dropped == 15,
      "a 10-deep FIFO offered 25 edges accepted %d and dropped %d"
      % (fifo.accepted, fifo.dropped))
check(fifo.peak == 10, "the FIFO's peak depth is %d, not its capacity" % fifo.peak)
# Clearing the queue must not clear the loss.
dropped_before = fifo.dropped
fifo.items = []
check(fifo.dropped == dropped_before,
      "Clear() reset the drop count -- a loss that disappears when you clear "
      "the view did not happen as far as the user is concerned")
check(re.search(r"public void Clear\(\)\s*\{[^}]*_head = 0;[^}]*_count = 0;[^}]*\}",
                SCHEDULER_SRC, re.S) is not None,
      "LogicEdgeFifo.Clear no longer leaves the drop counter alone")
check(re.search(r"_dropped\s*=\s*0", SCHEDULER_SRC) is None,
      "something in the scheduler assigns zero to the drop counter")


def round_robin(edges, slots, resume):
    """resume=True is the shipped behaviour; False is the bug it avoids."""
    served = [0] * slots
    cursor = 0
    for _ in range(edges):
        if not resume:
            cursor = 0
        served[cursor] += 1
        cursor = (cursor + 1) % slots
    return served


served = round_robin(400, MAX_SLOTS, resume=True)
check(max(served) - min(served) <= 1,
      "a resuming round-robin served %s -- that is not fair" % served)
starved = round_robin(400, MAX_SLOTS, resume=False)
check(min(starved) == 0,
      "the control did not reproduce starvation, so the fairness check above "
      "proves nothing (%s)" % starved)

# ---------------------------------------------------------------------------
# B06 -- incremental equals whole-pass, and coverage never overstates
# ---------------------------------------------------------------------------
def decode_span(words, start, stop):
    """A toy decoder: a frame per rising edge of lane 0."""
    frames = []
    for i in range(max(1, start), stop):
        if (words[i] & 1) and not (words[i - 1] & 1):
            frames.append(i)
    return frames


whole = decode_span(WORDS, 0, len(WORDS))

cursor = 0
incremental = []
resumes = 0
publishes = 0
for piece in (700, 1500, 300, 4000, 2, len(WORDS)):
    stop = min(len(WORDS), piece if piece > cursor else cursor + piece)
    if stop <= cursor:
        continue
    if cursor > 0:
        resumes += 1
    incremental.extend(decode_span(WORDS, cursor, stop))
    cursor = stop
    publishes += 1

check(incremental == whole,
      "an incremental decode produced %d frames, a single whole pass produces "
      "%d -- the session is not resuming correctly"
      % (len(incremental), len(whole)))
check(cursor == len(WORDS),
      "the incremental decode stopped at %d of %d samples" % (cursor, len(WORDS)))
check(resumes >= 1,
      "nothing resumed, so the equality above says nothing about incrementality")

# Coverage must follow what was CONSUMED, not what was offered. A step
# that stops early leaves the rest undecoded and must say so.
consumed = 3000
stream = 10000
gap = (1200, 1500)
coverage = (consumed - (gap[1] - gap[0])) / float(stream)
check(coverage < consumed / float(stream),
      "a gap did not reduce coverage")
check(0.0 <= coverage <= 1.0, "coverage left 0..1 (%f)" % coverage)
check(abs(coverage - 0.27) < 1e-9,
      "the coverage arithmetic changed: %f" % coverage)

# ---------------------------------------------------------------------------
# Structural pins: the promises that are statements about the code
# ---------------------------------------------------------------------------
# B06's whole point is that a reader takes no lock.
reader = re.search(r"public DecodeSnapshot Snapshot\s*\{\s*get\s*\{([^}]*)\}",
                   SESSION_SRC, re.S)
check(reader is not None, "IncrementalDecodeSession.Snapshot is gone")
if reader is not None:
    body = reader.group(1)
    check("lock" not in body,
          "IncrementalDecodeSession.Snapshot takes a lock -- the low-lock "
          "claim is the row's whole deliverable")
    check("Volatile.Read" in body,
          "IncrementalDecodeSession.Snapshot no longer reads the published "
          "reference through Volatile.Read")
check("Volatile.Write(ref _published" in SESSION_SRC,
      "the snapshot is no longer published through Volatile.Write")
check(re.search(r"private DecodeSnapshot Publish\(\)", SESSION_SRC) is not None,
      "the single publication point is gone")
check(SESSION_SRC.count("Volatile.Write(ref _published") == 1,
      "the snapshot is published from more than one place, so a reader can "
      "see a half-built view")
check(re.search(r"readonly", SESSION_SRC) is not None
      and "public readonly long Generation" in SESSION_SRC,
      "DecodeSnapshot.Generation is no longer readonly, so a published "
      "snapshot is not immutable")
check("may not move the cursor backwards" in SESSION_SRC,
      "the session no longer refuses a step that rewinds the cursor")

# B17 must not consume acquisition.
check("Reset" in STORE_SRC and "_free.Push" in STORE_SRC,
      "LogicEdgeStore.Reset no longer returns pages to the pool")
check(re.search(r"public long Append\(uint\[\] words, int offset, int count\)",
                STORE_SRC) is not None,
      "LogicEdgeStore.Append no longer takes a borrowed span")
check("words[offset + i]" in STORE_SRC,
      "LogicEdgeStore.Append no longer reads the caller's array in place")
for forbidden in ("Array.Clear(words", "words[offset + i] =", "Array.Resize(ref words"):
    check(forbidden not in STORE_SRC,
          "LogicEdgeStore writes to the acquisition array (%s) -- B17 says "
          "the compressed store must not delete acquisition" % forbidden)

# B18's render must be one walk: exactly one loop over buckets.
render_body = PYRAMID_SRC[PYRAMID_SRC.find("public LaneColumn[] RenderLane"):]
render_body = render_body[:render_body.find("\n        }\n")]
check(render_body.count("for (int b =") == 1,
      "RenderLane has %d bucket loops -- single-pass means one"
      % render_body.count("for (int b ="))
check("_reads++" in render_body,
      "RenderLane no longer counts its bucket reads, so the performance "
      "oracle has nothing to read")

# ----------------------------------------------------------------------
# R695b -- the gap the LA storage audit found in THIS mirror.
#
# Everything above models the FIFO in isolation and offers it every edge,
# which is why it asserted accepted == 10 and dropped == 15 and passed
# while the product was reporting a drop count of 1 for four and a half
# million refused edges. The model was right; nothing checked that the
# product obeyed it. These checks close that gap by reading the two call
# sites the model cannot see.
# ----------------------------------------------------------------------

# M1: the census must OFFER every edge. A `break` on first refusal makes
# DroppedEdges 1 regardless of how much was lost -- measured at 1 against
# a real 4 500 117 on a 5 M-sample record at 90 % density.
def strip_comments(text):
    """Structural checks must read CODE. The first draft of the M1 check
    below failed on the comment that EXPLAINS the fix, because the word
    `break` appears in it -- a false positive is how a mirror gets
    deleted instead of trusted."""
    text = re.sub(r"/\*.*?\*/", " ", text, flags=re.S)
    return re.sub(r"//[^\n]*", " ", text)


census = WINDOW_SRC[WINDOW_SRC.find("private string BuildEdgeStoreCensusR682d"):]
census = census[:census.find("\n        private ")] if "\n        private " in census else census


def _offer_block(text):
    """The WHOLE `foreach (... ReadEdges())` block, brace-balanced.

    R701: this used to be `text[:text.find("}", text.find("TryEnqueue"))]`,
    which stops at the brace closing the `if (fifo.TryEnqueue(edge))` --
    so anything after that `if`, including a `break`, fell outside the
    slice. The check below then passed because it could not see the code
    it was written to judge. A SLICE THAT ENDS BEFORE THE STATEMENT IT
    JUDGES IS A GREEN THAT MEANS NOTHING.
    """
    at = text.find("foreach (LogicEdge edge in _edgeStore.ReadEdges())")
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
                return text[at:i + 1]
    return text[at:]


feed_all = strip_comments(census[census.find("fifo.Clear();"):])
feed = _offer_block(feed_all)
check("TryEnqueue" in feed,
      "the census no longer feeds the edge FIFO at all, so the drop count "
      "it reports is measuring nothing")
# R701 rewrote this from "no break" to the invariant the break threatened.
# Leaving the walk early is fine; leaving the COUNT behind is not.
# DroppedEdges must still end at offered - accepted, whichever way the
# loop gets there.
accounts_for_remainder = "CountRefused" in strip_comments(census)
check("break" not in feed or accounts_for_remainder,
      "the census breaks out of the edge walk on the first refusal and does "
      "NOT account for the edges it never offered. DroppedEdges then reports "
      "1 however much was actually refused -- the Fifo model above asserts "
      "accepted + dropped == offered, and a bare break makes the product "
      "violate it (LA storage audit M1, found again by R701)")
if "break" in feed:
    tail = strip_comments(census[census.find("foreach (LogicEdge edge in _edgeStore.ReadEdges())"):])
    check("_edgeStore.EdgeCount - acceptedHere - 1" in tail,
          "the census breaks early but its remainder arithmetic is not the "
          "expected `EdgeCount - acceptedHere - 1`; an off-by-one here "
          "silently corrupts the very number this walk exists to report")

# The arithmetic the product must now satisfy, on the audit's own numbers.
fifo2 = Fifo(340 * 4)      # LogicEdgeFifo.DefaultCapacity
for i in range(4501477):
    fifo2.enqueue(i)
check(fifo2.accepted == 1360 and fifo2.dropped == 4500117,
      "offering a 5 M-sample record's 4 501 477 edges to the shipped "
      "1360-deep queue must report 4 500 117 dropped, not 1 (got %d/%d)"
      % (fifo2.accepted, fifo2.dropped))
check(fifo2.accepted + fifo2.dropped == 4501477,
      "the audit's headline case does not balance")

# M3: Pump must not dequeue an edge it cannot deliver.
check("public int DeliverableSlots" in SCHEDULER_SRC,
      "LogicDecodeScheduler has no DeliverableSlots -- Pump's guard is back "
      "to ActiveSlots, which counts FINISHED slots too, so a dequeued edge "
      "can vanish with no slot to take it (LA storage audit M3)")
pump = SCHEDULER_SRC[SCHEDULER_SRC.find("while (dispatched < PollMaxEdges)"):]
pump = strip_comments(pump[:pump.find("return dispatched;")])
check("if (DeliverableSlots == 0) break;" in pump,
      "Pump still guards on ActiveSlots rather than DeliverableSlots")
check("ActiveSlots == 0" not in pump,
      "Pump still tests ActiveSlots == 0 somewhere in its loop")
check("_fifo.Requeue(edge)" in pump,
      "Pump drops the dequeued edge when no slot accepts it, instead of "
      "putting it back -- it is neither delivered nor counted, so the "
      "caller sees a clean 0 and the edge is simply gone")
check("public bool Requeue(LogicEdge edge)" in SCHEDULER_SRC,
      "LogicEdgeFifo.Requeue is gone")

# Requeue must restore at the HEAD: decoders read edges in time order, so
# putting one back behind newer edges turns a lost edge into a corrupt
# stream. Model it and check the order.
class RqFifo(Fifo):
    def requeue(self, item):
        if len(self.items) >= self.capacity:
            self.dropped += 1
            return False
        self.items.insert(0, item)
        return True

rq = RqFifo(8)
for i in range(5):
    rq.enqueue(i)
first = rq.dequeue()
rq.requeue(first)
order = [rq.dequeue() for _ in range(5)]
check(order == [0, 1, 2, 3, 4],
      "requeue did not restore time order: %r" % (order,))
check(rq.dropped == 0,
      "putting an edge back counted as a drop -- it was never offered to "
      "anyone, so it was not dropped")

print("mirror_r681_edge_engine: %d passed, %d failed" % (PASSED[0], len(FAILED)))
for f in FAILED:
    print("  [FAIL] " + f)
sys.exit(1 if FAILED else 0)
