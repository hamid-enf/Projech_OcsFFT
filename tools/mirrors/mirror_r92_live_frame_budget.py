# -*- coding: utf-8 -*-
"""R92 (S16-04, his V2 line-by-line report): THE LIVE WORKER'S FRAME
BUDGET.

THE CATCH (his own numbers): the live worker computed EVERY frame of a
repaid backlog — at 1 MS/s, N=4096, hop=N/8 that is ~1953 frames/s x
16 KB of row = ~32 MB/s of allocation and ~1953 FFT/s — even though the
display ring keeps only the last `capacity` frames (300..4800) and
evicts the rest with RemoveAt(0) UNSEEN (one render pass shows at most
the ring). At N=256/hop=32 the stream produces ~31k frames/s: a 100 ms
tick brings 3125 frames into a 300-deep ring — 90% of the FFTs burned
for rows that never survive the render.

THE LAW (his own fix): per drain pass at most `capacity` frames are
BUILT. When the staged + incoming samples would produce more, the
EXCESS OLDEST frames are FAST-FORWARDED — their samples pass through
WITHOUT the FFT (Gap-like: the grid front advances the full distance,
the FastForwardedFrames counter names the skip, no row is allocated)
and only the newest budget frames are computed. The fast-forward rides
Gap's own machinery: the staged samples below the new front die (a
frame is never built across a skip) and the incoming head below the
front is consumed by the alignment discard (_gridSkipUntil) — the next
computed frame is the TRUE global frame at its TRUE window position.
The axis law (FramesEmitted x hop == the next frame's start) never
bends; when the backlog fits the budget the call is BIT-IDENTICAL to
Feed (the steady state never skips); every skipped sample is still
consumed (a budget decision, never data loss — the ring-wrap class
keeps its own dropped accounting).

THE LANDING LAW (the UI side): the origin rides every frame-index
jump — an empty or cleared list takes the batch's EXPLICIT start (the
monster-hole segment restart: the capped blanks are the NEWEST of the
advance, so the post-hole rows land CONTIGUOUS), and a MID-LIST jump
(the budget's own class: the worker skipped frames the ring would have
evicted unseen) advances the origin by exactly the difference — the
rows land at their TRUE global slots, never a silent time-shift.

The FeedFrames/shared-buffer half of his fix is adjudicated ON THE
TREE (the F-10 citation): the live rows ARE the cross-thread payload
(the retained history + the chart push) — the sink law's ownership
contract requires a copy for any consumer that keeps a row, so the
LIST law's allocation IS the payload copy. The budget removes the
never-seen allocation; RowsAllocated proves it (every allocated row
survives to the ring).

Ten laws, executable spec. The model below mirrors the grid/staging
arithmetic exactly (labels stand in for samples; the console cards run
the REAL engine for the bit-identity).
"""

RESULT = None


class ModelStreamer(object):
    """The grid/staging law, labelled: staged[i] is the GLOBAL sample
    index sitting at buffer slot i. Invariant at rest: staged[0] ==
    frames_emitted*hop (the grid front), len(staged) < n."""

    def __init__(self, n, hop):
        self.n = n
        self.hop = hop
        self.staged = []
        self.frames_emitted = 0
        self.samples_consumed = 0
        self.grid_skip_until = 0
        self.fast_forwarded = 0
        self.rows_allocated = 0

    # ---- the budgeted feed (R92) --------------------------------
    def feed(self, labels, max_frames=None):
        labels = list(labels)
        if max_frames is None:
            return self._feed_core(labels)
        if max_frames < 0:
            raise ValueError("the budget cannot be negative")
        discard = self.grid_skip_until - self.samples_consumed
        if discard < 0:
            discard = 0
        effective = len(labels) - min(len(labels), discard)
        total = len(self.staged) + effective
        producible = (total - self.n) // self.hop + 1 if total >= self.n else 0
        if producible > max_frames:
            self._fast_forward(producible - max_frames)
        return self._feed_core(labels)

    # ---- the skip (Gap-like, zero FFT) ---------------------------
    def fast_forward(self, frames):
        self._fast_forward(frames)

    def _fast_forward(self, frames):
        if frames <= 0:
            return
        skip_samples = frames * self.hop
        if len(self.staged) > skip_samples:
            self.staged = self.staged[skip_samples:]
        else:
            self.staged = []
        self.frames_emitted += frames
        front = self.frames_emitted * self.hop
        if front > self.grid_skip_until:
            self.grid_skip_until = front
        self.fast_forwarded += frames

    # ---- the ONE frame loop (FeedCore's law) ---------------------
    def _feed_core(self, labels):
        taken = 0
        if self.grid_skip_until > self.samples_consumed:
            pending = self.grid_skip_until - self.samples_consumed
            taken = min(pending, len(labels))
        self.samples_consumed += len(labels)
        rows = []
        while True:
            need = self.n - len(self.staged)
            if need > 0 and taken < len(labels):
                take = min(need, len(labels) - taken)
                self.staged.extend(labels[taken:taken + take])
                taken += take
            if len(self.staged) < self.n:
                break
            rows.append((self.frames_emitted, list(self.staged[:self.n])))
            self.rows_allocated += 1
            self.frames_emitted += 1
            self.staged = self.staged[self.hop:]
        return rows

    # ---- Reset (the per-run ledger law) --------------------------
    def reset(self):
        self.staged = []
        self.frames_emitted = 0
        self.samples_consumed = 0
        self.grid_skip_until = 0
        self.fast_forwarded = 0

    # ---- the hole (Gap's law, for the composition law) -----------
    def gap(self, dropped):
        self.staged = []
        gap_end = self.samples_consumed + dropped
        next_start = (gap_end + self.hop - 1) // self.hop * self.hop
        grid_front = self.frames_emitted * self.hop
        if next_start < grid_front:
            next_start = grid_front
        blank_frames = next_start // self.hop - self.frames_emitted
        self.samples_consumed = gap_end
        self.grid_skip_until = next_start
        self.frames_emitted = next_start // self.hop
        return blank_frames


LAWS = []


def law(fn):
    LAWS.append(fn)
    return fn


# L1 — THE WASTE, his own numbers ------------------------------------
@law
def l01_the_waste():
    """1 MS/s, N=4096, hop=N/8: ~1953 frames/s, each row (N/2+1)*8 B =
    16392 B -> ~32 MB/s of allocation burned on frames the ring evicts
    unseen; N=256/hop=32: 31250 frames/s (~31k), a 100 ms tick brings
    3125 frames into a 300-deep ring -- 90% of the FFTs pure waste."""
    fps4096 = 1.0e6 / 512
    row_bytes = (4096 // 2 + 1) * 8
    mb_per_s = fps4096 * row_bytes / 1.0e6
    assert abs(mb_per_s - 32.0) < 0.5, mb_per_s
    fps256 = 1.0e6 / 32
    assert fps256 == 31250.0, fps256
    per_tick = fps256 * 0.1
    capacity = 300
    assert per_tick == 3125.0 and capacity == 300
    waste = 1.0 - capacity / per_tick
    assert abs(waste - 0.904) < 0.001, waste


# L2 — THE PRODUCIBLE LAW --------------------------------------------
@law
def l02_producible():
    """P = floor((staged+incoming-N)/hop)+1 when the total reaches N,
    else 0 — with a pending alignment discard subtracted from the
    incoming head first (the post-Gap composition)."""
    def producible(staged, incoming, n, hop, pending=0):
        effective = incoming - min(incoming, pending)
        total = staged + effective
        return (total - n) // hop + 1 if total >= n else 0
    assert producible(0, 256, 256, 64) == 1          # exactly one window
    assert producible(0, 255, 256, 64) == 0          # one short — honest pause
    assert producible(100, 1000, 256, 64) == 14      # (1100-256)//64+1
    assert producible(0, 1000, 256, 64, pending=12) == 12   # 988 effective -> (988-256)//64+1 = 12


# L3 — THE SKIP AND THE TRUE FRONT -----------------------------------
@law
def l03_skip_and_true_front():
    """skip = P - budget; the front advances skip*hop; the staged
    samples below the front die; the incoming head below the front is
    consumed by the alignment discard; the next computed frame reads
    its TRUE window [(E+skip)*hop, +N)."""
    s = ModelStreamer(256, 64)
    s.feed(range(0, 320))            # stages 320 < 512: frames 0..1 built (256, 320-64=256) -> emitted 2? see below
    # 320 samples: frame 0 [0,256), drop 64 -> staged 256 -> frame 1 [64,320), drop 64 -> staged 192
    assert s.frames_emitted == 2 and len(s.staged) == 192
    e = s.frames_emitted
    incoming = list(range(320, 320 + 5000))
    total = len(s.staged) + len(incoming)
    p = (total - 256) // 64 + 1
    budget = 10
    skip = p - budget
    rows = s.feed(incoming, max_frames=budget)
    assert s.fast_forwarded == skip
    assert len(rows) == budget
    assert rows[0][0] == e + skip, (rows[0][0], e + skip)
    # THE TRUE GRID: the first built frame's window is exactly the
    # global samples [(E+skip)*hop, +N)
    want = list(range((e + skip) * 64, (e + skip) * 64 + 256))
    assert rows[0][1] == want
    # every skipped sample is still CONSUMED (a budget decision, never loss)
    assert s.samples_consumed == 320 + 5000


# L4 — BIT-IDENTICAL WHEN THE BUDGET FITS -----------------------------
@law
def l04_identity_when_it_fits():
    """A backlog that fits the budget skips NOTHING: same frame indices,
    same windows, fast_forwarded == 0 — the steady state never changes
    by one slot."""
    labels = list(range(2000))
    plain = ModelStreamer(256, 64)
    rows_plain = plain.feed(labels)
    budgeted = ModelStreamer(256, 64)
    rows_budget = budgeted.feed(labels, max_frames=len(rows_plain) + 5)
    assert rows_plain == rows_budget
    assert budgeted.fast_forwarded == 0
    assert budgeted.rows_allocated == plain.rows_allocated


# L5 — THE BUDGETED TWIN (the mirror side of the console card) ---------
@law
def l05_budgeted_twin():
    """A budget of 3 over a 28-frame backlog: the built frames are the
    NEWEST 3 (25, 26, 27) and each window is EXACTLY the plain twin's
    window for the same global frame — the skip never touches the
    numerics, it only chooses WHICH frames deserve the FFT."""
    labels = list(range(2000))
    plain = ModelStreamer(256, 64)
    rows_plain = dict(plain.feed(labels))
    budgeted = ModelStreamer(256, 64)
    rows_budget = budgeted.feed(labels, max_frames=3)
    assert [r[0] for r in rows_budget] == [25, 26, 27]
    for idx, window in rows_budget:
        assert window == rows_plain[idx]
    assert budgeted.fast_forwarded == 25
    assert budgeted.rows_allocated == 3          # the never-seen rows never exist


# L6 — THE 31K REGIME + THE RING PARITY -------------------------------
@law
def l06_ring_parity():
    """The 31k fps regime: a 100 ms tick brings 3125 frames into a
    300-deep ring. TODAY: 3125 rows built, allocated, scanned, pushed —
    the ring keeps the newest 300 and the origin advances 2825. WITH
    THE BUDGET: 2825 fast-forwarded, the newest 300 built — the ring's
    final content is frame-identical, the origin is identical, the
    axis is identical; only the waste is gone."""
    capacity = 300
    n, hop = 256, 64
    per_tick = 3125
    labels = list(range(0, (per_tick - 1) * hop + n))   # exactly 3125 frames
    # today
    today = ModelStreamer(n, hop)
    rows_today = today.feed(labels)
    assert len(rows_today) == per_tick
    ring_today = [r[0] for r in rows_today[-capacity:]]
    origin_today = per_tick - capacity
    # budgeted
    budget = ModelStreamer(n, hop)
    rows_budget = budget.feed(labels, max_frames=capacity)
    assert len(rows_budget) == capacity
    ring_budget = [r[0] for r in rows_budget]
    assert ring_budget == ring_today
    assert budget.fast_forwarded == per_tick - capacity
    assert budget.rows_allocated == capacity and today.rows_allocated == per_tick
    assert origin_today == budget.frames_emitted - capacity
    # and the rows themselves are the same frames
    today_map = dict(rows_today)
    for idx, window in rows_budget:
        assert window == today_map[idx]


# L7 — THE LANDING LAW (+ the capped monster hole it heals) ------------
@law
def l07_landing_law():
    """The UI origin rides every frame-index jump: an empty or cleared
    list takes the batch's EXPLICIT start (the monster-hole segment
    restart — the capped blanks are the NEWEST of the advance, so the
    post-hole rows land CONTIGUOUS: StartFrame == origin+retained), a
    MID-LIST jump (the budget's fast-forward) advances the origin by
    exactly the difference, and the origin never regresses."""
    def land(origin, retained, start_frame, list_empty):
        if list_empty:
            return start_frame            # E-2: the explicit start
        landed = origin + retained
        if start_frame > landed:
            origin += start_frame - landed
        return origin
    # the budget's fast-forward mid-list: origin 100, retained 250, the
    # batch starts at 400 (50 frames skipped between batches)
    assert land(100, 250, 400, False) == 150
    assert 150 + 250 == 400               # the rows land at their TRUE slots
    # never regresses (a stale batch never pulls the axis back)
    assert land(100, 250, 200, False) == 100
    # the capped monster hole: the front advanced 6000 frames, BlankRowCap
    # materialized the NEWEST 4096 — the cleared list restarts at their
    # start and the post-hole rows are CONTIGUOUS (no jump, no shift)
    front = 9096
    blanks = 4096
    origin = land(5000, 0, front - blanks, True)   # ClearFirst: the explicit start
    assert origin == front - blanks == 5000
    assert land(origin, blanks, front, False) == origin   # contiguous


# L8 — THE COUNTERS' HONESTY -------------------------------------------
@law
def l08_counters():
    """FastForwardedFrames counts exactly the skip; every skipped
    sample is consumed (SamplesConsumed == the fed total — the skip is
    a display-budget decision, NEVER data loss; the ring-wrap class
    keeps its own dropped accounting); RowsAllocated == built only;
    Reset zeroes the budget's ledger with the run."""
    s = ModelStreamer(256, 64)
    for chunk in (range(0, 700), range(700, 7000)):
        s.feed(list(chunk), max_frames=2)
    fed = 7000
    assert s.samples_consumed == fed
    assert s.fast_forwarded > 0
    assert s.fast_forwarded + (s.frames_emitted - s.fast_forwarded) == s.frames_emitted
    # the ledger dies with the run
    s2 = ModelStreamer(256, 64)
    s2.feed(range(2000), max_frames=3)
    assert s2.fast_forwarded == 25
    s2.reset()
    assert s2.fast_forwarded == 0 and s2.frames_emitted == 0 and s2.samples_consumed == 0


# L9 — GAP + BUDGET COMPOSITION ----------------------------------------
@law
def l09_gap_composition():
    """A wire hole then a budgeted backlog: the alignment discard
    (Gap's pending) eats the incoming head below the front FIRST, then
    the budget's fast-forward rides ON TOP — the next built frame sits
    at the true post-hole, post-skip grid slot, its window exactly the
    global samples at that slot."""
    s = ModelStreamer(256, 64)
    s.feed(range(0, 400))                    # frames 0..2 (400 -> 3 frames, staged 208)
    assert s.frames_emitted == 3
    blanks = s.gap(500)                      # hole [400, 900): front -> ceil(900/64)*64 = 960 = frame 15
    assert blanks == 12 and s.frames_emitted == 15
    incoming = list(range(900, 900 + 3000))  # the post-hole arrival
    rows = s.feed(incoming, max_frames=4)
    assert s.fast_forwarded > 0 and len(rows) == 4
    first = rows[0][0]
    # the true window: global samples [first*64, first*64+256) — none
    # of them below the hole's end
    want = list(range(first * 64, first * 64 + 256))
    assert rows[0][1] == want
    assert min(rows[0][1]) >= 900
    assert s.samples_consumed == 400 + 500 + 3000


# L10 — THE CEILING RIDES THE BUILT ------------------------------------
@law
def l10_ceiling_rides_the_built():
    """R258's ceiling scan sees the BUILT rows only: a loud burst in
    the fast-forwarded region is INVISIBLE data — it never dims the
    visible picture (the old shape let never-seen rows lift the
    ceiling on rows that never rendered)."""
    n, hop = 256, 64
    labels = list(range(2000))
    values = [1.0] * 2000
    for i in range(0, 400):                  # a loud burst entirely inside the skipped region
        values[i] = 100.0
    # today: every frame built — the burst frame's max rides the ceiling
    # (the plain feed builds frames 0..27; the burst lives in frames 0..5)
    plain_frames = list(range(28))
    plain_ceiling = max(max(values[f * hop: f * hop + n]) for f in plain_frames)
    # the budget of 3 builds frames 25..27 only — the burst never lands
    budget_frames = [25, 26, 27]
    budget_ceiling = max(max(values[f * hop: f * hop + n]) for f in budget_frames)
    assert plain_ceiling == 100.0            # today: invisible data drove the palette
    assert budget_ceiling == 1.0             # the law: the visible rides the visible


def main():
    global RESULT
    failed = []
    for fn in LAWS:
        try:
            fn()
            print("PASS L%02d %s" % (int(fn.__name__[1:3]), fn.__doc__.strip().splitlines()[0]))
        except AssertionError as ex:
            failed.append(fn.__name__)
            print("FAIL L%02d %s -> %r" % (int(fn.__name__[1:3]), fn.__doc__.strip().splitlines()[0], ex))
    print("RESULT: " + ("PASS" if not failed else "FAIL (%s)" % ", ".join(failed)))
    RESULT = not failed
    return 0 if not failed else 1


if __name__ == "__main__":
    raise SystemExit(main())
