#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R106 mirror — the LA acquisition/session/perf cluster (wave 4 of the
open-36: S17b3-02 + S17b3-03 + S17b4-03 + S17b4-04 + the S17b5-03
dismissal). Written BEFORE any C# edit.

  S17b3-02 THE LOOP HOTSPOTS (all live):
  * LogicTrigger.Find called capture.Level per SAMPLE per LANE (two
    range/index checks each; N x lanes calls at 50M x 16 scale). LAW:
    the masks are computed ONCE — one word read per sample, the
    qualifiers as bit tests: high -> (w & must1) == must1;
    low -> (w & must0) == 0; rising -> (~prev & w & rise) == rise;
    falling -> (prev & ~w & fall) == fall. First-match semantics
    IDENTICAL.
  * SnapToEdge scanned every edge linearly (O(E) per marker move;
    Indices is sorted). LAW: binary search the insertion point and
    compare the two neighbours — with the TIE law preserved: an
    equidistant pair keeps the SMALLER index (the old strict-<
    first-wins).
  * TriggeredWordAcquisition ran two Queue<uint> rings
    (Enqueue/Dequeue per word). LAW: circular arrays (head/count),
    zero allocation in the steady state, the drain in ORDER — the
    queue semantics exactly.

  S17b3-03 THE CONCRETE SOURCE (live, structural half): Capture took
  the CONCRETE DigitalBusGenerator — no hardware word stream could
  ever land on the acquisition. LAW: an IWordSource interface (the
  Generate contract); DigitalBusGenerator implements it; Capture
  takes the interface. (The hardware-input half is open-list item 5
  — held for the hardware epoch; the chunk.Length==0 break was
  adjudicated CORRECT in R97 — a finite source's honest end.)

  S17b4-03 THE HALF SESSION (live): CollectSessionConfig wrote only
  the SELECTED instance's pins + the global combo indices; the
  multi-instance stack and the per-instance options (LIN, CAN FD,
  NEC, DMX, SMBus, I2S, Manchester, cs-polarity, bits) were never
  saved — while the load message said "the decoder setup restored".
  LAW: the whole stack serialises as FLAT scalar keys
  (instance.<i>.decoder / .pin.<role> / .opt.<key>, instance.count,
  instance.selected) — the proven opaque-scalar contract, no nested
  types; old sessions (no instance.* keys) load exactly as before;
  new sessions still carry the legacy top-level keys so older builds
  keep reading the selected instance.

  S17b4-04 THE DISCARDED PRE-TRIGGER (live half): the trigger sliced
  from triggerIndex on — zero pre-trigger. LAW: a pre-trigger option
  (samples kept before the match): the window starts at
  max(0, trigger - pre), the readout names the trigger's in-window
  index and the kept pre count. (The Task.Run/Statistics half is
  P3-now/P2-at-hardware-depth by his own text — held for the
  hardware epoch. The per-move Edges() recompute IS fixed now: a
  per-(capture, lane) cache, invalidated on every new capture, so a
  marker move costs O(log E), not O(N + E).)

  S17b5-03 THE HOVER REBUILD (dead on the tree): OnChartHover,
  _hoverCanvas and _laneEdges no longer exist — the R85/R271
  rewrites replaced the hover machinery; the surviving hotspot of
  that family is the marker path (the Edges cache + the binary
  snap). CLOSED ON TREE.
"""

import random
import sys

FAILS = []


def law(n, title, ok, why):
    print("%s %s" % ("PASS" if ok else "FAIL", title))
    if not ok:
        FAILS.append(n)
        print("     %s" % why)


# ------------------------------------------------------------------
# SnapToEdge: the old linear scan vs the binary law

def snap_old(indices, sample):
    if not indices:
        return -1
    best = indices[0]
    best_distance = abs(best - sample)
    for i in range(1, len(indices)):
        distance = abs(indices[i] - sample)
        if distance < best_distance:      # strict: the FIRST of a tie wins
            best = indices[i]
            best_distance = distance
    return best


def snap_new(indices, sample):
    if not indices:
        return -1
    # binary search the first index >= sample
    lo, hi = 0, len(indices)
    while lo < hi:
        mid = (lo + hi) // 2
        if indices[mid] < sample:
            lo = mid + 1
        else:
            hi = mid
    # the neighbours: lo-1 (below) and lo (at/above)
    if lo <= 0:
        return indices[0]
    if lo >= len(indices):
        return indices[-1]
    below = indices[lo - 1]
    above = indices[lo]
    db = sample - below
    da = above - sample
    if db <= da:          # the tie keeps the SMALLER index
        return below
    return above


rng = random.Random(20261018)
snap_ok = True
snap_worst = None
for trial in range(3000):
    count = rng.randrange(1, 40)
    indices = sorted(rng.randrange(0, 200) for _ in range(count))
    sample = rng.randrange(-10, 210)
    a, b = snap_old(indices, sample), snap_new(indices, sample)
    if a != b:
        snap_ok = False
        snap_worst = (indices, sample, a, b)
        break
law(1, "THE BINARY SNAP: 3000 random sorted edge lists x random samples "
       "(ties, before-first, after-last, exact hits included) — the binary "
       "law is answer-identical to the old linear scan%s"
    % ("" if snap_worst is None else " (first miss: %r)" % (snap_worst,)),
    snap_ok,
    "the tie keeps the SMALLER index (the old strict-< first-wins), the "
    "ends clamp to the first/last edge")

law(2, "THE KNOWN PINS: edges [4, 6, 12] — sample 5 (equidistant) -> 4 "
       "(the tie law), 0 -> 4, 7 -> 6, 13 -> 12, 12 -> 12, 6 -> 6",
    snap_new([4, 6, 12], 5) == 4 and snap_new([4, 6, 12], 0) == 4
    and snap_new([4, 6, 12], 7) == 6 and snap_new([4, 6, 12], 13) == 12
    and snap_new([4, 6, 12], 12) == 12 and snap_new([4, 6, 12], 6) == 6,
    "the shipped self-test card must keep passing byte-for-byte")

# ------------------------------------------------------------------
# LogicTrigger.Find: the per-lane walk vs the mask law

IGNORE, LOW, HIGH, RISING, FALLING = 0, 1, 2, 3, 4


def find_old(words, lanes, start):
    n = len(words)
    # the shipped C# shape: an edge qualifier needs a predecessor, so a
    # search from 0 starts one sample later
    has_edge = any(q in (RISING, FALLING) for q in lanes)
    if has_edge and start == 0:
        start = 1
    for s in range(start, n):
        match = True
        for lane in range(len(lanes)):
            q = lanes[lane]
            if q == IGNORE:
                continue
            level = (words[s] >> lane) & 1
            if q == LOW:
                if level != 0:
                    match = False
                    break
            elif q == HIGH:
                if level != 1:
                    match = False
                    break
            elif q == RISING:
                if not (((words[s - 1] >> lane) & 1) == 0 and level == 1):
                    match = False
                    break
            elif q == FALLING:
                if not (((words[s - 1] >> lane) & 1) == 1 and level == 0):
                    match = False
                    break
        if match:
            return s
    return -1


def find_new(words, lanes, start):
    must1 = must0 = rise = fall = 0
    has_edge = False
    for lane in range(len(lanes)):
        q = lanes[lane]
        bit = 1 << lane
        if q == LOW:
            must0 |= bit
        elif q == HIGH:
            must1 |= bit
        elif q == RISING:
            rise |= bit
            has_edge = True
        elif q == FALLING:
            fall |= bit
            has_edge = True
    s = start if not has_edge else max(start, 1)
    prev = words[s - 1] if s > 0 else 0
    for s in range(s, len(words)):
        w = words[s]
        if ((w & must1) == must1 and (w & must0) == 0
                and (~prev & w & rise) == rise
                and (prev & ~w & fall) == fall):
            return s
        prev = w
    return -1


find_ok = True
find_worst = None
patterns = [
    [HIGH] + [IGNORE] * 15,
    [LOW, HIGH] + [IGNORE] * 14,
    [RISING, IGNORE, LOW] + [IGNORE] * 13,
    [FALLING, HIGH, IGNORE, RISING] + [IGNORE] * 12,
    [IGNORE, IGNORE, IGNORE, LOW, HIGH, RISING, FALLING] + [IGNORE] * 9,
]
for trial in range(2000):
    words = [rng.getrandbits(16) for _ in range(rng.randrange(4, 60))]
    lanes = patterns[rng.randrange(len(patterns))]
    start = rng.randrange(0, 4)
    a = find_old(words, lanes, start) if not (start >= len(words)) else -1
    b = find_new(words, lanes, start) if start < len(words) else -1
    if a != b:
        find_ok = False
        find_worst = (words[:8], lanes[:4], start, a, b)
        break
law(3, "THE MASK WALK: 2000 random 16-lane captures x 5 patterns (levels, "
       "mixed edges, X-heavy) x varied starts — the single-word-read mask "
       "law returns the SAME first sample as the per-lane walk%s"
    % ("" if find_worst is None else " (first miss: %r)" % (find_worst,)),
    find_ok,
    "the masks are computed once; high/low/rise/fall are bit tests on one "
    "word read per sample — the semantics are the walk's own")

# ------------------------------------------------------------------
# TriggeredWordAcquisition: the Queue rings vs the circular arrays

def acquire(source, trigger, pre, post, chunk, use_ring):
    """The acquisition walk. source(count) -> list of words;
    trigger(i, w) -> bool. use_ring False = the Queue shape,
    True = the circular-array shape. Both must return the same
    window."""
    pre_q = []
    tail_q = []
    examined = 0
    if pre < 0:
        pre = 0

    def q_push(q, cap, w):
        q.append(w)
        while len(q) > cap:
            q.pop(0)

    def ring_push(state, cap, w):
        # state = [buf, head, count]
        buf, head, count = state
        if cap <= 0:
            return
        if count < cap:
            buf[(head + count) % cap] = w
            state[2] = count + 1
        else:
            buf[head] = w                    # overwrite the oldest
            state[0] = buf
            state[1] = (head + 1) % cap

    def ring_drain(state):
        buf, head, count = state
        return [buf[(head + i) % len(buf)] for i in range(count)]

    pre_state = [[0] * max(1, pre), 0, 0] if use_ring else None
    tail_state = [[0] * max(1, pre + post), 0, 0] if use_ring else None

    while True:
        c = source(chunk)
        if len(c) == 0:
            break
        if use_ring:
            for w in c:
                ring_push(tail_state, pre + post, w)
        else:
            for w in c:
                q_push(tail_q, pre + post, w)
        local = -1
        for i in range(len(c)):
            if trigger(examined + i, c[i]):
                local = i
                break
        if local < 0:
            if use_ring:
                for w in c:
                    ring_push(pre_state, pre, w)
            else:
                for w in c:
                    q_push(pre_q, pre, w)
            examined += len(c)
            continue
        if local > 0:
            head = c[:local]
            if use_ring:
                for w in head:
                    ring_push(pre_state, pre, w)
            else:
                for w in head:
                    q_push(pre_q, pre, w)
        if use_ring:
            window = ring_drain(pre_state)
        else:
            window = list(pre_q)
        trig_idx = len(window)
        for i in range(local, len(c)):
            if len(window) >= pre + post:
                break
            window.append(c[i])
        while len(window) < pre + post:
            nxt = source(chunk)
            if len(nxt) == 0:
                break
            for i in range(len(nxt)):
                if len(window) < pre + post:
                    window.append(nxt[i])
        return (True, trig_idx, window, examined + local + 1)
    if use_ring:
        return (False, -1, ring_drain(tail_state), examined)
    return (False, -1, list(tail_q), examined)


# a canned deterministic source: 256 words, lane 2 rises at word 4
CANNED = [((i + 8) & 0xFF) for i in range(256)]


def canned_source_factory(words):
    pos = [0]
    def gen(count):
        at = pos[0]
        pos[0] += count
        return words[at:at + count]
    return gen


def trig(i, w):
    return ((w >> 2) & 3) == 1 and i > 0 and ((CANNED[i - 1] >> 2) & 3) != 1 \
        if i < len(CANNED) else False


# simpler deterministic trigger: fires at absolute index 40
def trig_at_40(i, w):
    return i == 40


ring_ok = True
ring_worst = None
for pre, post, chunk in [(4, 8, 8192), (4, 8, 1), (0, 8, 7), (3, 8, 5),
                         (16, 4, 3), (8, 8, 128), (1, 1, 1)]:
    a = acquire(canned_source_factory(CANNED), trig_at_40, pre, post, chunk, False)
    b = acquire(canned_source_factory(CANNED), trig_at_40, pre, post, chunk, True)
    if a != b:
        ring_ok = False
        ring_worst = (pre, post, chunk, a, b)
        break
law(4, "THE RING ACQUISITION: the queue shape and the circular-array shape "
       "agree on every (pre, post, chunk) mix — the window, the in-window "
       "trigger index, the honest short post and the examined count%s"
    % ("" if ring_worst is None else " (first miss: %r)" % (ring_worst,)),
    ring_ok,
    "the ring overwrites the oldest when full and drains in ORDER — the "
    "queue's own semantics, zero allocation in the steady state")

# chunk invariance survives the rewrite (the shipped card's law)
c1 = acquire(canned_source_factory(CANNED), trig_at_40, 4, 8, 1, True)
c2 = acquire(canned_source_factory(CANNED), trig_at_40, 4, 8, 8192, True)
law(5, "THE CHUNK INVARIANCE: the ring acquisition at chunk 1 and chunk "
       "8192 returns the same window (the shipped card's law, kept)",
    c1 == c2 and c1[0] and c1[1] == 4 and len(c1[2]) == 12,
    "chunking is invisible to the result")

# the no-trigger tail: the ring drains the LAST pre+post words in order
# (a FINITE quiet source — the C# walk's cancellation path is the UI's
# concern; the honest-exhaustion break ends the model's loop)
quiet = [0] * 400
tail = acquire(canned_source_factory(quiet), (lambda i, w: False), 4, 8, 64, True)
law(6, "THE HONEST TAIL: no trigger on a quiet stream — the tail ring "
       "drains the last pre+post words in order (12 real zeros), "
       "Triggered = False, the in-window index -1",
    # R594 audit: the 4th slot read `448 if False else tail[3]`, which
    # compares tail[3] with ITSELF -- a tautology that could not fail.
    # The masked 448 was simply wrong; the examined count over a 400-word
    # quiet stream is 400, measured.
    tail == (False, -1, [0] * 12, 400) and len(tail[2]) == 12,
    "the tail is the acquisition's own contract (the shipped quiet-bus "
    "card)")

# ------------------------------------------------------------------
# L7 — THE ABSTRACT SOURCE: any word stream, not the concrete generator

class CannedSource(object):
    def __init__(self, words):
        self.words = words
        self.pos = 0
    def generate(self, count):
        at = self.pos
        self.pos += count
        return self.words[at:at + count]


class OtherSource(object):        # NOT a DigitalBusGenerator shape at all
    def __init__(self):
        self.i = 0
    def generate(self, count):
        out = []
        for _ in range(count):
            out.append(0x10 | (self.i & 0xF))    # lane 4 always high
            self.i += 1
        return out


def acquire_iface(source, trigger, pre, post, chunk):
    """The C# shape after the fix: Capture takes the INTERFACE — any
    object with generate(count)."""
    return acquire(lambda c: source.generate(c), trigger, pre, post, chunk, True)


r_iface = acquire_iface(CannedSource(CANNED), trig_at_40, 4, 8, 64)
r_other = acquire_iface(OtherSource(), lambda i, w: (w & 0x10) != 0 and i > 0, 3, 8, 16)
law(7, "THE ABSTRACT SOURCE: the acquisition runs on ANY word stream — a "
       "canned list and a synthetic generator that is NOT a "
       "DigitalBusGenerator both drive it (the hardware word stream lands "
       "here the day it exists)",
    r_iface[0] and r_iface[1] == 4
    and r_other[0] and r_other[2][r_other[1]] & 0x10 != 0,
    "IWordSource is the Generate contract — the concrete type is an "
    "implementation detail")

# ------------------------------------------------------------------
# L8 — THE FULL SESSION STACK: the flat-key collector/apply pair

def session_collect(instances, selected, legacy_selected_keys):
    """instances = list of (decoder_index, pins_dict, options_dict)."""
    config = dict(legacy_selected_keys)
    config["instance.count"] = len(instances)
    config["instance.selected"] = selected
    for i, (di, pins, opts) in enumerate(instances):
        config["instance.%d.decoder" % i] = di
        for role, lane in pins.items():
            config["instance.%d.pin.%s" % (i, role)] = lane
        for key, value in opts.items():
            config["instance.%d.opt.%s" % (i, key)] = str(value)
    return config


def session_apply(config):
    instances = []
    selected = -1
    count = config.get("instance.count", 0)
    if isinstance(count, int) and count > 0:
        for i in range(count):
            di = config.get("instance.%d.decoder" % i, 0)
            pins = {}
            opts = {}
            for key in config:
                if key.startswith("instance.%d.pin." % i):
                    pins[key.split("pin.", 1)[1]] = config[key]
                elif key.startswith("instance.%d.opt." % i):
                    opts[key.split("opt.", 1)[1]] = config[key]
            instances.append((di, pins, opts))
        sel = config.get("instance.selected", -1)
        selected = sel if -1 < sel < len(instances) else 0
    return instances, selected


STACK = [
    (2, {"scl": 0, "sda": 1}, {}),
    (1, {"rx": 0, "tx": 3}, {"baud": "115200", "parity": "odd"}),
    (7, {"mosi": 1, "miso": 2, "cs": 3, "sclk": 0},
     {"cpol": "1", "cs-polarity": "high", "bits": "16"}),
    (11, {"rx": 5}, {"baud": "19200", "length": "auto", "checksum": "enhanced"}),
]
config = session_collect(STACK, 2, {"decoder": 7, "baud": "9600"})
back, sel = session_apply(config)
law(8, "THE FULL SESSION STACK: four instances (SPI with cs-polarity/bits, "
       "UART with parity, LIN with checksum, I2C) round-trip through FLAT "
       "scalar keys — every decoder index, every pin lane, every option, "
       "and the selection (index 2)",
    back == STACK and sel == 2
    and all(isinstance(v, (int, str)) for v in config.values()),
    "instance.<i>.decoder / .pin.<role> / .opt.<key> — the opaque-scalar "
    "contract, no nested types, the whole stack survives")

# old sessions (no instance.* keys) load exactly as before
old_config = {"decoder": 1, "baud": "9600", "pin.rx": 0}
back_old, sel_old = session_apply(old_config)
law(9, "THE OLD SESSION: a config with no instance.* keys rebuilds NOTHING "
       "and selects NOTHING (the legacy path is untouched — an old session "
       "loads exactly as before)",
    back_old == [] and sel_old == -1,
    "backward compatibility is the document contract's own law")

# a truncated stack (fewer instances than the selection) clamps honestly
trunc = dict(config)
trunc["instance.count"] = 2
back_t, sel_t = session_apply(trunc)
law(10, "THE HONEST CLAMP: a session claiming more instances than its keys "
        "carry rebuilds only what exists and clamps the selection to the "
        "first (never an out-of-range index)",
    len(back_t) == 2 and sel_t == 0,
    "a corrupt session degrades to the truth, never to a crash")

# ------------------------------------------------------------------
# L11 — THE PRE-TRIGGER SLICE

def slice_with_pre(words, trigger_index, pre):
    start = max(0, trigger_index - pre)
    window = words[start:]
    in_window = trigger_index - start
    return window, in_window, trigger_index - start


WORDS = list(range(100))
w, iw, kept = slice_with_pre(WORDS, 30, 10)
w0, iw0, kept0 = slice_with_pre(WORDS, 30, 0)
w5, iw5, kept5 = slice_with_pre(WORDS, 3, 10)
law(11, "THE PRE-TRIGGER SLICE: a trigger at 30 with pre 10 keeps the 10 "
        "samples before the match (the window starts at 20, the trigger "
        "sits at in-window index 10); pre 0 is the old shape (index 30 -> "
        "in-window 0); a trigger nearer than pre keeps what exists "
        "(trigger 3, pre 10 -> start 0, in-window 3)",
    w[0] == 20 and iw == 10 and len(w) == 80
    and w0[0] == 30 and iw0 == 0
    and w5[0] == 0 and iw5 == 3,
    "max(0, trigger - pre): the pre-trigger samples are KEPT, never "
    "discarded — and the readout names the in-window index")

print()
if FAILS:
    print("RESULT: FAIL (%d law(s): %s)" % (len(FAILS), ",".join(str(f) for f in FAILS)))
    raise SystemExit(1)
print("RESULT: PASS (11 laws)")
