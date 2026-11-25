# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r224.py
# ---------------------------------------------------------------------------
# THE MIRROR CONTRACT for R224 — THE EDITOR COMPLETION (the arb editor's
# seven remaining items, one round). Python twins written from the spec
# alone; every golden was simulated BEFORE the C# existed (the R220a
# law). Covers: the table math at the LCM beat (+, -, *; division
# refused), the smooth (the one kernel), the freehand gap fill, the
# undo/redo stack semantics, the dual-channel session mapping, the
# stereo WAV split, and the draw WYSIWYG inverse.
# =====================================================================

import math
import struct

TWO_PI = 2.0 * math.pi


# ── the table math (CombineLoop) ─────────────────────────────────────

def combine_loop(a, b, op, cap=16 * 1024 * 1024):
    if op not in "+-*":
        raise ValueError("ops are + - * (division refused)")
    n, m = len(a), len(b)
    lcm = n // math.gcd(n, m) * m
    truncated = lcm > cap
    total = min(lcm, cap)
    return [(a[i % n] + b[i % m]) if op == '+'
            else (a[i % n] - b[i % m]) if op == '-'
            else (a[i % n] * b[i % m])
            for i in range(total)], truncated, lcm


# ── the smooth (MathEngine.MovingAverage semantics) ──────────────────

def smooth(t, w):
    if w < 1:
        raise ValueError("window >= 1")
    n = len(t)
    left = w // 2
    right = w - 1 - left
    out = []
    for i in range(n):
        lo = max(0, i - left)
        hi = min(n - 1, i + right)
        out.append(sum(t[lo:hi + 1]) / (hi - lo + 1))
    return out


# ── the freehand gap fill ────────────────────────────────────────────

def gap_fill(table, prev_index, prev_value, index, value):
    out = list(table)
    n = len(out)
    if index < 0 or index >= n:
        return out
    has_prev = prev_index is not None and 0 <= prev_index < n
    if not has_prev or abs(index - prev_index) <= 1:
        out[index] = value
        return out
    lo, hi = min(prev_index, index), max(prev_index, index)
    v_lo = prev_value if prev_index < index else value
    v_hi = value if prev_index < index else prev_value
    for k in range(lo, hi + 1):
        f = (k - lo) / (hi - lo)
        out[k] = v_lo + (v_hi - v_lo) * f
    return out


# ── the undo/redo stack ──────────────────────────────────────────────

class EditStack:
    def __init__(self, cap=64):
        self.cap = cap
        self.past = []
        self.future = []

    def push(self, table, label):
        if len(self.past) == self.cap:
            self.past.pop(0)
        self.past.append((list(table), label))
        self.future = []

    def undo(self, current):
        if not self.past:
            return None
        e = self.past.pop()
        self.future.append((list(current), e[1]))
        return list(e[0]), e[1]

    def redo(self, current):
        if not self.future:
            return None
        e = self.future.pop()
        self.past.append((list(current), e[1]))
        return list(e[0]), e[1]


# ── the session mapping (the key contract) ───────────────────────────

SESSION_KEYS = ["a_scale", "a_offset", "a_invert", "a_points", "a_expression",
                "a_length", "a_source", "b_scale", "b_offset", "b_invert",
                "b_points", "b_expression", "b_length", "b_source"]


# ── the stereo split (16-bit interleaved frames) ─────────────────────

def stereo_split_bytes(sample_bytes):
    frames = len(sample_bytes) // 4
    left, right = [], []
    for f in range(frames):
        o = f * 4
        l = struct.unpack_from("<h", sample_bytes, o)[0]
        r = struct.unpack_from("<h", sample_bytes, o + 2)[0]
        left.append(l / 32768.0)
        right.append(r / 32768.0)
    return left, right


# ── the draw WYSIWYG inverse ─────────────────────────────────────────

def draw_inverse(y, scale, offset, invert):
    sign = -1.0 if invert else 1.0
    divisor = sign * scale
    if divisor == 0:
        return y
    return (y - offset) / divisor


# ── the pins ───────────────────────────────────────────────────────────

def pins():
    p = []

    def pin(name, ok, detail=""):
        p.append((name, bool(ok), detail))

    # the table math
    d, tr, lcm = combine_loop([1, 0], [0, 0.5, 0], '-')
    pin("Q1 A-B at LCM(2,3)=6 -> [1, -0.5, 1, 0, 0.5, 0]",
        lcm == 6 and not tr and
        all(abs(x - y) < 1e-12 for x, y in zip(d, [1, -0.5, 1, 0, 0.5, 0])))
    m, _, _ = combine_loop([1, 0], [0, 0.5, 0], '*')
    pin("Q2 A*B: only i=4 carries 0.5",
        m[4] == 0.5 and m[0] == 0 and m[1] == 0)
    de, _, le = combine_loop([1, 2], [3, 4], '-')
    pe, _, _ = combine_loop([1, 2], [3, 4], '*')
    pin("Q2b equal lengths combine element-wise",
        le == 2 and de == [-2, -2] and pe == [3, 8])
    try:
        combine_loop([1], [1], '/')
        pin("Q3 division refused", False)
    except ValueError:
        pin("Q3 division refused", True)

    # the smooth
    sm = smooth([0, 10, 0, 10], 3)
    pin("Q4 the centered moving average, partial edges",
        all(abs(a - b) < 1e-12 for a, b in zip(sm, [5, 10 / 3, 20 / 3, 5])))
    pin("Q4b window 1 is the identity",
        smooth([0, 10, 0, 10], 1) == [0, 10, 0, 10])

    # the gap fill
    canvas = [0.0] * 20
    canvas = gap_fill(canvas, None, 0, 10, 1.0)
    canvas = gap_fill(canvas, 10, 1.0, 14, 0.5)
    pin("Q5 the stroke fills gaps linearly (10->14)",
        canvas[10] == 1.0 and
        all(abs(canvas[k] - v) < 1e-12 for k, v in
            zip(range(11, 15), [0.875, 0.75, 0.625, 0.5])))
    off = gap_fill(canvas, 14, 0.5, 50, 9.0)
    pin("Q5b a hop outside the span is ignored",
        len(off) == 20 and off[19] == 0)
    back = gap_fill(canvas, 14, 0.5, 12, 2.0)
    pin("Q5c a BACKWARD hop fills too (14 -> 12: v goes 2.0 at 12 .. 0.5 at 14)",
        back[12] == 2.0 and abs(back[13] - 1.25) < 1e-12 and back[14] == 0.5)

    # the undo/redo stack; exercise TABLES, not only labels (SL-24).
    st = EditStack(64)
    st.push([1], "one"); st.push([2], "two"); st.push([3], "three")
    u3 = st.undo([4]); u2 = st.undo(u3[0]); r2 = st.redo(u2[0])
    pin("Q6 undo walks back, redo restores post-edit contents",
        u3 == ([3], "three") and u2 == ([2], "two") and r2 == ([3], "two"))
    st.push([9], "new")
    pin("Q6b a push clears the redo future", st.redo([10]) is None)
    cap = EditStack(3)
    for i in range(5):
        cap.push([i], "e%d" % i)
    current = [5]
    walk = []
    for _ in range(4):
        result = cap.undo(current)
        walk.append(result[1] if result else None)
        if result: current = result[0]
    pin("Q6c the cap evicts the OLDEST", walk == ["e4", "e3", "e2", None])
    iso = EditStack(8)
    shared = [1.0]
    iso.push(shared, "x")
    shared[0] = 99.0
    previous = iso.undo(shared)
    shared[0] = 42.0
    pin("Q6d snapshots and current redo state are clones",
        previous[0] == [1.0] and iso.redo(previous[0])[0] == [99.0])

    # the session mapping
    pin("Q7 the session carries both channels' 7 settings (14 keys)",
        len(SESSION_KEYS) == 14 and SESSION_KEYS[0] == "a_scale"
        and SESSION_KEYS[-1] == "b_source")

    # the stereo split
    left, right = stereo_split_bytes(struct.pack("<4h", 32767, 16384, -16384, 32767))
    pin("Q8 the stereo split: L=[32767,-16384], R=[16384,32767] normalized",
        abs(left[0] - 32767 / 32768) < 1e-12 and abs(left[1] + 0.5) < 1e-12
        and abs(right[0] - 0.5) < 1e-12 and abs(right[1] - 32767 / 32768) < 1e-12)

    # the draw WYSIWYG inverse
    pin("Q9 draw inverse: (y - dc)/(sign*scale)",
        abs(draw_inverse(-1.9, 2, 0.1, True) - 1.0) < 1e-12
        and abs(draw_inverse(1.1, 2, 0.1, True) - -0.5) < 1e-12
        and abs(draw_inverse(2.1, 2, 0.1, False) - 1.0) < 1e-12)
    pin("Q9b scale 0: the pen writes the raw value (no honest inverse)",
        draw_inverse(3.0, 0, 0.1, False) == 3.0)

    return p


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r224: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
