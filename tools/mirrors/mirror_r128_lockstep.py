# R128 mirror -- the lockstep-truth round (AUDIT V3: A-08)
# CaptureMulti/CaptureMultiAdvanced claimed "lockstep keeps the channels
# aligned on absolute sample indices" but nothing enforced it: (1) sources
# own independent emitted clocks -- a channel consumed harder BEFORE the
# capture starts every window skewed; (2) a dry trigger round generated
# every channel's chunk and then DISCARDED them (continue) -- the other
# channels jumped ahead by a chunk per dry round. The new law: equalize
# the emitted clocks at entry (skip-generate the laggards to the leader),
# then trigger-led rounds (fill the trigger chunk FIRST; siblings fill to
# its length) -- surplus stays in the pumps, never consumed early.
# Fixture: value == absolute index (a ramp), so aligned windows are
# elementwise IDENTICAL and window[triggerIndex] == the level.
fails = []


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


LEVEL = 500.0
PRE, POST, CS = 100, 100, 64
N = 4000


class Src:
    def __init__(self, head0, refill):
        self.data = [float(i) for i in range(N)]
        self.emitted = 0
        self.head = head0          # samples on the wire so far
        self.refill = refill       # wire growth per Generate call

    def generate(self, count):
        n = max(0, min(count, self.head - self.emitted, N - self.emitted))
        out = self.data[self.emitted:self.emitted + n]
        self.emitted += n
        self.head += self.refill
        return out


def capture_old(srcs):
    pre0, pre1 = [], []
    while True:
        c0 = srcs[0].generate(CS)
        c1 = srcs[1].generate(CS)
        if len(c0) == 0:
            continue                       # old dry round: c1 discarded
        local = -1
        prev = pre0[-1] if pre0 else None
        seq = ([prev] if prev is not None else []) + c0
        for i in range(1, len(seq)):
            if seq[i - 1] < LEVEL <= seq[i]:
                local = i - (1 if prev is not None else 0)
                break
        if local < 0:
            pre0 += c0
            pre1 += c1
            continue
        pre0 += c0[:local]
        pre1 += c1[:local]
        post0 = c0[local:local + POST]
        post1 = c1[local:local + POST]
        while len(post0) < POST:
            post0 += srcs[0].generate(CS)
        while len(post1) < POST:
            post1 += srcs[1].generate(CS)
        w0 = pre0[-PRE:] + post0[:POST]
        w1 = pre1[-PRE:] + post1[:POST]
        return w0, w1, len(pre0[-PRE:])


def fill(src, target):
    acc = []
    while len(acc) < target:
        nxt = src.generate(target - len(acc))
        if not nxt:
            if src.head - src.emitted <= 0 and src.emitted >= N:
                break                    # finite end
            if not nxt and src.refill == 0:
                break                    # dry finite wire: honest short
            continue                     # live wait: the wire grows per call
        acc += nxt
    return acc


def capture_new(srcs):
    # entry equalization: laggards skip-generate to the leader's clock
    target = max(s.emitted for s in srcs)
    for s in srcs:
        while s.emitted < target:
            got = s.generate(min(CS, target - s.emitted))
            if not got:
                break
    pre0, pre1 = [], []
    while True:
        c0 = fill(srcs[0], CS)
        if not c0:
            break
        c1 = fill(srcs[1], len(c0))
        local = -1
        prev = pre0[-1] if pre0 else None
        seq = ([prev] if prev is not None else []) + c0
        for i in range(1, len(seq)):
            if seq[i - 1] < LEVEL <= seq[i]:
                local = i - (1 if prev is not None else 0)
                break
        if local < 0:
            pre0 += c0
            pre1 += c1
            continue
        pre0 += c0[:local]
        pre1 += c1[:local]
        post0 = c0[local:local + POST]
        post1 = c1[local:local + POST]
        while len(post0) < POST:
            post0 += srcs[0].generate(CS)
        while len(post1) < POST:
            post1 += srcs[1].generate(CS)
        w0 = pre0[-PRE:] + post0[:POST]
        w1 = pre1[-PRE:] + post1[:POST]
        return w0, w1, len(pre0[-PRE:])


def skew(w0, w1):
    return int(w1[0] - w0[0]) if w0 and w1 else None


# scenario 1: ch1 pre-advanced by 37 (uneven consumption before capture)
a, b = Src(N, 0), Src(N, 0)
b.generate(37)
w0, w1, ti = capture_old([a, b])
check("A-08 old (pre-diverged clocks): windows skew by the emitted difference",
      skew(w0, w1) == 37 and w0[ti] == LEVEL and w1[ti] == LEVEL + 37,
      "skew=%s" % skew(w0, w1))
a, b = Src(N, 0), Src(N, 0)
b.generate(37)
w0, w1, ti = capture_new([a, b])
check("A-08 new: entry equalization aligns the windows exactly",
      w0 == w1 and w0[ti] == LEVEL, "skew=%s ti-val=%s" % (skew(w0, w1), w0[ti]))

# scenario 2: the trigger wire starts dry (head 0), the sibling is full
a, b = Src(0, 200), Src(N, 0)
w0, w1, ti = capture_old([a, b])
check("A-08 old (dry rounds): the discarded sibling chunks bake in skew",
      skew(w0, w1) != 0, "skew=%s" % skew(w0, w1))
a, b = Src(0, 200), Src(N, 0)
w0, w1, ti = capture_new([a, b])
check("A-08 new: trigger-led fills never over-consume the sibling",
      w0 == w1 and w0[ti] == LEVEL, "skew=%s" % skew(w0, w1))

# scenario 3: symmetric healthy feeds -- old and new agree (no reward lost)
a, b = Src(N, 0), Src(N, 0)
wo = capture_old([a, b])
a, b = Src(N, 0), Src(N, 0)
wn = capture_new([a, b])
check("A-08 control: aligned sources capture bit-identically old vs new",
      wo == wn)

print()
print("R128 MIRROR:", "ALL PASS" if not fails else "FAILURES: %s" % fails)
raise SystemExit(1 if fails else 0)
