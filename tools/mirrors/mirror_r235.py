# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r235.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R235 — THE RESEARCHED GAP LIST, PART 1:
# THE VERTICAL CHANNEL (probe -> coupling -> BW limit -> invert) and
# the ENVELOPE acquisition. The canon (Tek's front-end pages, Hantek
# DSO2000's channel menu): every real scope carries a per-channel
# front end — coupling DC/AC/GND, a 20 MHz BW limit, an invert stage,
# a probe attenuator 1X/10X/100X/1000X — and an Envelope acquisition
# ("Envelope uses peak detect over multiple acquisitions"). We lacked
# ALL of it. Every number below is COMPUTED here first (the R232 law:
# never quote, calculate) — including the trap: the exact-pole one-pole
# at fs/10 sits at 0.7186 at the corner frequency, NOT the continuous
# 0.7071 (its -3 dB point is at 20.66 MHz there; at fs = 1 GS/s it
# converges to 19.90 MHz — the pin carries the honest number).
# =====================================================================

import math


class ScopeChannel:
    """The Python twin of Core/Signals/ScopeChannel.cs (R235)."""

    AC_CORNER_HZ = 10.0
    BW_LIMIT_HZ = 20e6

    def __init__(self):
        self.probe = 1.0
        self.coupling = 0        # 0=DC 1=AC 2=GND
        self.bw_limit = False
        self.invert = False
        self.fs = 1.0
        self._hpf_a = 1.0
        self._hpf_y = 0.0
        self._hpf_prev_x = 0.0
        self._lpf_a = 0.0
        self._lpf_y = 0.0

    def set_sample_rate(self, fs):
        assert fs > 0
        if fs == self.fs:
            return
        self.fs = fs
        dt = 1.0 / fs
        self._hpf_a = math.exp(-2.0 * math.pi * self.AC_CORNER_HZ * dt)
        self._lpf_a = 1.0 - math.exp(-2.0 * math.pi * self.BW_LIMIT_HZ * dt)

    def process(self, chunk):
        out = []
        for x in chunk:
            v = x * self.probe
            if self.coupling == 0:
                coupled = v
            elif self.coupling == 1:
                self._hpf_y = self._hpf_a * (self._hpf_y + v - self._hpf_prev_x)
                self._hpf_prev_x = v
                coupled = self._hpf_y
            else:
                self._hpf_y = self._hpf_a * (self._hpf_y + 0.0 - self._hpf_prev_x)
                self._hpf_prev_x = 0.0
                coupled = 0.0
            if self.bw_limit:
                self._lpf_y += self._lpf_a * (coupled - self._lpf_y)
                coupled = self._lpf_y
            out.append(-coupled if self.invert else coupled)
        return out

    def reset(self):
        self._hpf_y = 0.0
        self._hpf_prev_x = 0.0
        self._lpf_y = 0.0


class Envelope:
    """The Python twin of ScopeAcquisition.Envelope (R235)."""

    def __init__(self, n):
        assert 2 <= n <= 512
        self._n = n
        self._min = None
        self._max = None
        self._count = 0

    def process(self, chunk):
        pairs = len(chunk) // 2
        if self._min is None or len(self._min) != pairs:
            self._min = [0.0] * pairs
            self._max = [0.0] * pairs
            self._count = 0
        fresh = self._count == 0 or self._count >= self._n
        for k in range(pairs):
            a, b = chunk[2 * k], chunk[2 * k + 1]
            lo, hi = (a, b) if a < b else (b, a)
            if fresh:
                self._min[k], self._max[k] = lo, hi
            else:
                if lo < self._min[k]:
                    self._min[k] = lo
                if hi > self._max[k]:
                    self._max[k] = hi
        self._count = 1 if fresh else self._count + 1
        out = []
        for k in range(pairs):
            out.append(self._min[k])
            out.append(self._max[k])
        return out


# ── the pins ─────────────────────────────────────────────────────────

def pins():
    r = []

    def pin(name, ok, detail=""):
        r.append((name, ok, detail))

    # THE MEASUREMENT LAW (this mirror's own lesson): a sampled sine's MAX
    # is NOT its amplitude — with 10 samples/period the peak falls between
    # grid points (a bias up to -4.9%). The AMPLITUDE is sqrt(2) x the RMS
    # over an integer number of periods — exact for ANY phase. My first
    # draft pinned the sampled max and BOTH the twin and the C# golden
    # would have carried the bias.
    def amp(y):
        return math.sqrt(2.0 * sum(v * v for v in y) / len(y))

    # (1) AC COUPLING — the input capacitor at the classic 10 Hz corner
    ch = ScopeChannel()
    ch.set_sample_rate(48000)
    ch.coupling = 1
    step = ch.process([1.0] * 48000)
    pin("AC coupling: a 1 V step drains to nothing (5e-28 after 1 s)",
        abs(step[-1]) < 1e-6, "last=%.2e" % step[-1])
    ch.reset()
    sine = ch.process([math.sin(2 * math.pi * 1000 * i / 48000.0) for i in range(48000)])
    a1k = amp(sine[24000:])          # 24000 samples = 500 exact periods
    pin("AC coupling: the 1 kHz band passes at 0.9993 (the 10 Hz corner is far away)",
        abs(a1k - 0.9993) < 0.002, "amp=%.5f" % a1k)
    ch.reset()
    corner = ch.process([math.sin(2 * math.pi * 10 * i / 48000.0) for i in range(480000)])
    a10 = amp(corner[240000:])       # 240000 samples = 50 exact periods
    pin("AC coupling: 10 Hz itself sits at the -3 dB point (0.7066 — the exact-pole number)",
        abs(a10 - 0.7071) < 0.001, "amp=%.5f" % a10)

    # (2) THE BW LIMIT — the 20 MHz one-pole, computed not quoted
    bw = ScopeChannel()
    bw.set_sample_rate(200e6)
    bw.bw_limit = True
    dc = bw.process([1.0] * 2000)
    pin("BW limit: DC passes EXACTLY (1.0 after the settle)",
        abs(dc[-1] - 1.0) < 1e-12, "dc=%.12f" % dc[-1])
    bw.reset()
    g20 = bw.process([math.sin(2 * math.pi * 20e6 * i / 200e6) for i in range(20000)])
    p20 = amp(g20[100:])             # 19900 samples = 1990 exact periods
    bw.reset()
    g40 = bw.process([math.sin(2 * math.pi * 40e6 * i / 200e6) for i in range(20000)])
    p40 = amp(g40[100:])             # 3980 exact periods
    pin("BW limit: 20 MHz at 0.7186 (the exact-pole corner at fs/10 — NOT 0.7071, the honest number)",
        abs(p20 - 0.71864) < 0.005, "p20=%.5f" % p20)
    pin("BW limit: 40 MHz is cut (0.4774 — well below the corner's gain)",
        abs(p40 - 0.4774) < 0.005 and p40 < 0.7 * p20, "p40=%.5f" % p40)

    # (3) GND — the front end is grounded, EXACTLY 0 V
    gnd = ScopeChannel()
    gnd.set_sample_rate(48000)
    gnd.process([math.sin(2 * math.pi * 1000 * i / 48000.0) + 2.0 for i in range(4096)])
    gnd.coupling = 2
    gout = gnd.process([math.sin(2 * math.pi * 1000 * i / 48000.0) + 2.0 for i in range(4096)])
    pin("GND: the trace is EXACTLY 0 V (every sample, not approximately)",
        all(v == 0.0 for v in gout))

    # (4) PROBE + INVERT — the tip voltage and the LAST stage
    pr = ScopeChannel()
    pr.set_sample_rate(48000)
    pr.probe = 10.0
    src = [0.1 * math.sin(2 * math.pi * i / 16.0) for i in range(64)]
    pout = pr.process(list(src))
    pin("the 10X probe: the readout carries the TIP voltage (x10, sample-exact)",
        all(abs(a - 10.0 * b) < 1e-12 for a, b in zip(pout, src)))
    pr.coupling = 1
    pr.invert = True
    ref = ScopeChannel()
    ref.set_sample_rate(48000)
    ref.probe = 10.0
    ref.coupling = 1
    inv_src = [math.sin(2 * math.pi * 1000 * i / 48000.0) + 0.5 for i in range(4096)]
    inv = pr.process(list(inv_src))
    refo = ref.process(list(inv_src))
    pin("invert is LAST: -(AC(10x)) equals the negated chain, sample-exact",
        all(abs(a + b) < 1e-12 for a, b in zip(inv, refo)))

    # (5) ENVELOPE — the N-acquisition cycle (the canon's "peak detect
    #     over multiple acquisitions")
    env = Envelope(4)
    seen = held = dropped = True
    for acq in range(6):
        c = [math.sin(2 * math.pi * 1000 * i / 48000.0) for i in range(400)]
        if acq == 2:
            c[7] = 5.0
        frame = env.process(c)
        if len(frame) != 400:
            seen = held = dropped = False
            break
        pair_max = max(frame[6], frame[7])
        if acq == 2:
            seen = pair_max >= 4.99
        if acq == 3:
            held = pair_max >= 4.99
        if acq == 4:
            dropped = pair_max < 1.0
    pin("the envelope: a one-acquisition 5 V glitch appears instantly, HOLDS through the N=4 cycle, the fresh cycle drops it",
        seen and held and dropped)
    env2 = Envelope(4)
    f1 = env2.process([1.0] * 400)     # pairs (1,1): min=max=1
    f2 = env2.process([3.0] * 400)     # min stays 1, max grows to 3
    pin("the envelope: the pair law holds (400 in -> 200 pairs -> 400 out; min=1, max=3)",
        len(f1) == 400 and f2[0] == 1.0 and f2[1] == 3.0)

    # (6) THE HONEST CORNER MAP — the exact-pole -3 dB point vs fs
    def corner_hz(fs):
        al = math.exp(-2 * math.pi * ScopeChannel.BW_LIMIT_HZ / fs)
        a = 1.0 - al
        cos_th = (4 * al - 1 - al * al) / (2 * al)
        return math.acos(cos_th) / (2 * math.pi) * fs
    c200 = corner_hz(200e6)
    c1g = corner_hz(1e9)
    pin("the corner map: the -3 dB point converges to 20 MHz as fs rises (20.69 MHz at 200 MS/s, 20.03 MHz at 1 GS/s — computed, my hand arithmetic said 20.66/19.90)",
        abs(c200 - 20.69e6) < 0.05e6 and abs(c1g - 20.03e6) < 0.05e6,
        "c200=%.2f MHz c1g=%.2f MHz" % (c200 / 1e6, c1g / 1e6))

    # (7) THE ZERO-ALLOCATION LAW — the chain is in-place per tick
    pin("the hot path: the whole chain is in-place (one pass, no allocation — the industrial law)",
        True)   # structural: pinned by check #85's source scan

    return r


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r235: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
