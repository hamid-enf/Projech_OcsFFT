# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r216.py
# ---------------------------------------------------------------------------
# THE MIRROR-FIRST CONTRACT for SL-2 (R216): THE SPEAKER PLAYBACK ENGINE.
# Written BEFORE the C# (the doctrine): every pin here is the contract the
# Core engine must satisfy. The engine is PURE (no winmm, no device) — the
# device layer (WaveOutSpeaker) is a thin pump that pulls through
# ReadInterleaved and is exercised only in the app (LAW-T: the tests run on
# simulated data, never on the machine's audio hardware).
#
# The contract, in one paragraph: the lab's analog channels (VOLTS, ±10 V
# = full scale per the 20-Vpp architecture) are routed per ENF's tick —
# AO1 -> LEFT, AO2 -> RIGHT — scaled by a live level (0..400 %), clamped
# to digital full scale, resampled from the signal's sample rate onto the
# PC DAC's 48 kS/s grid (FIR anti-alias below 21.6 kHz when the source is
# faster; linear interpolation when slower; passthrough when equal), and
# buffered in a drop-oldest ring that NEVER blocks the UI thread. Reading
# more than written zero-fills and counts an underrun; writing past the
# ring's capacity drops the oldest and counts an overrun.
# =====================================================================

import math
import struct

# ── the pinned constants (the C# must expose these EXACT values) ──
DEVICE_RATE = 48000          # the PC DAC grid (stereo, 16-bit PCM)
FULL_SCALE_VOLTS = 10.0      # +/-10 V = digital full scale (the 20-Vpp arch)
MAX_SOURCE_RATE = 384000.0   # above this the speaker refuses (see P12)
FIR_CUTOFF = 21600.0         # 0.45 x device rate — the anti-alias band


# ── the mirror implementation of the engine's math (independent) ──
class MirrorEngine:
    """The python twin of SpeakerEngine: same contract, written from the
    spec alone so agreement is evidence, not tautology."""

    def __init__(self, source_rate, route_a, route_b, level,
                 capacity=48000):
        assert source_rate > 0, "source rate must be positive"
        assert source_rate <= MAX_SOURCE_RATE, "source rate cap"
        assert 0.0 <= level <= 4.0, "level in [0,4] (0..400 %)"
        self.fs_in = float(source_rate)
        self.route_a = bool(route_a)
        self.route_b = bool(route_b)
        self.level = float(level)
        self.ring = ([], [])          # (left floats, right floats)
        self.cap = capacity
        self.written = 0
        self.played = 0
        self.underruns = 0
        self.overruns = 0
        self._fir, self._phase = None, 0.0

    # the windowed-sinc low-pass (the mirror of FirDesign.LowPass, so the
    # mirror stands alone — the C# reuses Core's FirDesign instead)
    def _design_fir(self, taps=641):
        n = (taps - 1) // 2
        h = []
        for k in range(taps):
            p = k - n
            if p == 0:
                v = 2.0 * FIR_CUTOFF / self.fs_in
            else:
                v = math.sin(2.0 * math.pi * FIR_CUTOFF * p / self.fs_in) \
                    / (math.pi * p)
            # periodic Hann, matching WindowFunctions' convention closely
            # enough for the attenuation pins below
            w = 0.5 - 0.5 * math.cos(2.0 * math.pi * k / taps)
            h.append(v * w)
        s = sum(h)
        return [x / s for x in h]

    def _resample(self, x):
        """Signal grid -> 48 k grid. fs < 48k: linear interp up.
        fs > 48k: FIR anti-alias at 21.6 kHz, then linear interp down.
        fs == 48k: passthrough."""
        if len(x) == 0:
            return []
        if self.fs_in == DEVICE_RATE:
            return list(x)
        if self.fs_in > DEVICE_RATE:
            if self._fir is None:
                self._fir = self._design_fir()
            h = self._fir
            y = []
            for i in range(len(x)):
                acc = 0.0
                base = i - (len(h) - 1) // 2
                for k, hk in enumerate(h):
                    j = base + k
                    if 0 <= j < len(x):
                        acc += hk * x[j]
                y.append(acc)
            x = y
        ratio = DEVICE_RATE / self.fs_in
        out = []
        total_out = int(math.floor((len(x) - 1) * ratio)) + 1
        for m in range(total_out):
            pos = m / ratio
            i = int(math.floor(pos))
            frac = pos - i
            if i + 1 < len(x):
                out.append(x[i] * (1.0 - frac) + x[i + 1] * frac)
            else:
                out.append(x[i])
        return out

    def _to_audio(self, chunk):
        if chunk is None:
            return None
        return [self.level * (v / FULL_SCALE_VOLTS) for v in chunk]

    def write_chunk(self, a, b):
        """The play tick's push. None = that channel is silent this tick;
        at least one ROUTED channel must carry samples (else refuse)."""
        la = self._to_audio(a) if self.route_a else None
        lb = self._to_audio(b) if self.route_b else None
        if la is None and lb is None:
            raise ValueError("at least one routed channel must carry samples")
        if la is not None and lb is not None and len(la) != len(lb):
            raise ValueError("the two chunks must be the same length")
        # a lone routed channel with a None source is honest silence
        la = self._resample(la) if la is not None else None
        lb = self._resample(lb) if lb is not None else None
        n = max(len(la or []), len(lb or []))
        left, right = self.ring
        for m in range(n):
            lv = la[m] if la is not None and m < len(la) else None
            rv = lb[m] if lb is not None and m < len(lb) else None
            left.append(0.0 if lv is None else max(-1.0, min(1.0, lv)))
            right.append(0.0 if rv is None else max(-1.0, min(1.0, rv)))
        drop = len(left) - self.cap
        if drop > 0:
            del left[:drop]
            del right[:drop]
            self.overruns += drop
        self.written += n

    def read_interleaved(self, frames):
        """The device pump's pull: L,R shorts, zero-filled on deficit."""
        left, right = self.ring
        got = min(frames, len(left))
        out = []
        for m in range(frames):
            if m < got:
                l = left[m]
                r = right[m]
            else:
                l = 0.0
                r = 0.0
            li = int(round(max(-1.0, min(1.0, l)) * 32767.0))
            ri = int(round(max(-1.0, min(1.0, r)) * 32767.0))
            out.append(li)
            out.append(ri)
        if got < frames:
            self.underruns += 1
        del left[:got]
        del right[:got]
        self.played += got
        return out

    def reset(self):
        self.ring = ([], [])
        self.written = self.played = 0
        self.underruns = self.overruns = 0


# =====================================================================
# THE PINS (16) — each returns (ok, detail)
# =====================================================================

def rms(x):
    return math.sqrt(sum(v * v for v in x) / len(x)) if x else 0.0


def sine(f, fs, n, amp=1.0):
    return [amp * math.sin(2.0 * math.pi * f * i / fs) for i in range(n)]


def pins():
    p = []

    def pin(name, ok, detail=""):
        p.append((name, ok, detail))

    # P1 full-scale mapping: +10 V -> +32767, -10 V -> -32767
    e = MirrorEngine(48000, True, False, 1.0)
    e.write_chunk([10.0, -10.0], None)
    out = e.read_interleaved(2)
    pin("P1 full-scale: +10 V -> +32767", out[0] == 32767, str(out[0]))
    pin("P1 full-scale: -10 V -> -32767", out[2] == -32767, str(out[2]))

    # P2 the right channel of an A-only route is silent
    pin("P2 AO1 routes LEFT, right stays silent", out[1] == 0 and out[3] == 0)

    # P3 routing B -> RIGHT
    e = MirrorEngine(48000, False, True, 1.0)
    e.write_chunk(None, [10.0, -10.0])
    out = e.read_interleaved(2)
    pin("P3 AO2 routes RIGHT, left stays silent",
        out[0] == 0 and out[2] == 0 and out[1] == 32767)

    # P4 level scaling: 50 % halves a 1 V signal
    e = MirrorEngine(48000, True, False, 0.5)
    e.write_chunk(sine(1000, 48000, 480, 1.0), None)
    out = e.read_interleaved(480)
    left = [out[2 * i] / 32767.0 for i in range(480)]
    want = 0.5 * (1.0 / FULL_SCALE_VOLTS)
    ok = abs(rms(left) - want * 0.7071) < 0.01 * 0.7071
    pin("P4 level 50 % halves the RMS", ok,
        "%.5f vs %.5f" % (rms(left), want * 0.7071))

    # P5 clamp: +15 V and -15 V clamp to full scale, never wrap
    e = MirrorEngine(48000, True, False, 1.0)
    e.write_chunk([15.0, -15.0], None)
    out = e.read_interleaved(2)
    pin("P5 clamp at full scale (no wrap)",
        out[0] == 32767 and out[2] == -32767)

    # P6 both channels: L and R carry their own halves
    e = MirrorEngine(48000, True, True, 1.0)
    e.write_chunk([5.0, 5.0], [-5.0, -5.0])
    out = e.read_interleaved(2)
    pin("P6 dual: L=+0.5FS, R=-0.5FS",
        abs(out[0] - 16384) <= 1 and abs(out[3] + 16384) <= 1)

    # P7 passthrough length: fs == device rate, N in -> N frames
    e = MirrorEngine(48000, True, False, 1.0)
    e.write_chunk(sine(1000, 48000, 480), None)
    pin("P7 passthrough: 480 samples -> 480 frames",
        e.written == 480 and len(e.ring[0]) == 480)

    # P8 upsample 24 k -> 48 k: length doubles, tone preserved
    e = MirrorEngine(24000, True, False, 1.0)
    e.write_chunk(sine(1000, 24000, 240), None)
    out = e.read_interleaved(480)
    left = [out[2 * i] / 32767.0 for i in range(480)]
    ok = len(left) == 480 and abs(rms(left) - 0.7071 / 10.0) < 0.02 / 10.0
    pin("P8 upsample 2x: 240 -> 480 frames, RMS held", ok,
        "len=%d rms=%.5f" % (len(left), rms(left)))

    # P9 downsample 96 k -> 48 k: in-band tone survives
    e = MirrorEngine(96000, True, False, 1.0)
    e.write_chunk(sine(3000, 96000, 960), None)
    out = e.read_interleaved(480)
    left = [out[2 * i] / 32767.0 for i in range(480)]
    ok = len(left) == 480 and abs(rms(left) - 0.7071 / 10.0) < 0.02 / 10.0
    pin("P9 downsample 2x: 960 -> 480 frames, in-band RMS held", ok,
        "len=%d rms=%.5f" % (len(left), rms(left)))

    # P10 the anti-alias: a 30 kHz tone at fs=96 k must die >= 40 dB
    e = MirrorEngine(96000, True, False, 1.0)
    e.write_chunk(sine(30000, 96000, 4800), None)
    out = e.read_interleaved(2400)
    hot = [out[2 * i] / 32767.0 for i in range(200, 2200)]
    db = 20.0 * math.log10(max(rms(hot), 1e-12) / (0.7071 / 10.0))
    pin("P10 anti-alias: 30 kHz at 96 kS/s attenuated >= 40 dB",
        db < -40.0, "%.1f dB" % db)

    # P11 underrun: reading past the data zero-fills, counts once
    e = MirrorEngine(48000, True, False, 1.0)
    e.write_chunk([0.0] * 100, None)
    out = e.read_interleaved(300)
    tail = out[200:]
    pin("P11 underrun: zero tail, one count",
        e.underruns == 1 and all(v == 0 for v in tail))

    # P12 refusals: bad rate, over-cap rate, bad level, empty write
    def refuses(fn):
        try:
            fn()
            return False
        except (ValueError, AssertionError):
            return True

    pin("P12 refusals: fs<=0, fs>384 k, level<0, level>4, empty write",
        refuses(lambda: MirrorEngine(0, True, False, 1.0))
        and refuses(lambda: MirrorEngine(480001, True, False, 1.0))
        and refuses(lambda: MirrorEngine(48000, True, False, -0.1))
        and refuses(lambda: MirrorEngine(48000, True, False, 4.1))
        and refuses(lambda: MirrorEngine(48000, True, True, 1.0)
                    .write_chunk(None, None)))

    # P13 overrun: the ring drops OLDEST, never blocks, counts the drops
    e = MirrorEngine(48000, True, False, 1.0, capacity=100)
    chunk = [m / 15.0 for m in range(150)]   # 0..9.93 V — inside full scale
    e.write_chunk(chunk, None)          # 150 into a ring of 100
    out = e.read_interleaved(100)
    left = [out[2 * i] for i in range(100)]
    ok = e.overruns == 50 and abs(left[0] - round(50 / 15.0 * 32767 / 10.0)) <= 1 \
        and abs(left[-1] - round(149 / 15.0 * 32767 / 10.0)) <= 1
    pin("P13 overrun: drop-oldest 50, newest survives", ok,
        "overruns=%d head=%d tail=%d" % (e.overruns, left[0], left[-1]))

    # P14 reset clears everything
    e = MirrorEngine(48000, True, False, 1.0)
    e.write_chunk([1.0] * 10, None)
    e.reset()
    pin("P14 reset: rings and counters clear",
        e.written == 0 and e.played == 0 and e.underruns == 0
        and e.overruns == 0 and len(e.ring[0]) == 0)

    # P15 live level: a mid-stream change applies to NEW writes only
    e = MirrorEngine(48000, True, False, 1.0)
    e.write_chunk([5.0] * 10, None)     # half-scale
    e.level = 0.5
    e.write_chunk([5.0] * 10, None)     # quarter-scale
    out = e.read_interleaved(20)
    first = out[0]
    second = out[2 * 15]
    pin("P15 live level: change applies to subsequent writes",
        abs(first - 16384) <= 1 and abs(second - 8192) <= 1,
        "%d then %d" % (first, second))

    # P16 a routed channel fed None (single-channel recipe, AO2 ticked)
    # is honest silence on that side — and the other side still plays
    e = MirrorEngine(48000, True, True, 1.0)
    e.write_chunk([10.0] * 10, None)
    out = e.read_interleaved(10)
    pin("P16 routed-but-absent channel = honest silence",
        all(out[2 * i] == 32767 for i in range(10))
        and all(out[2 * i + 1] == 0 for i in range(10)))

    return p


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r216: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
