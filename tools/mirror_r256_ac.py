#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — tools/mirror_r256_ac.py
# ---------------------------------------------------------------------------
# R256: the AC-coupling mirror. Two jobs, both measurement (the mandate:
# no explanation without a measurement):
#
#  1. VALIDATE the shipped engines offline: ScopeChannel's AC high-pass
#     (the DC-blocker y[n] = a(y[n-1] + x[n] - x[n-1]), a = e^{-2*pi*fc*dt},
#     fc = 10 Hz) and RunningMeasurements (the Schmitt crossing law, the
#     median frequency, the edge-pair duty, Vpp/mean/RMS) are re-implemented
#     here EXACTLY as the C# reads, then checked against the self-test
#     expectations and against ENF's logged bench numbers.
#
#  2. PIN the expected numbers for the new R256 self-tests (the AC trigger
#     coupling on a live stream, the AC duty tilt at 50 Hz, the continuous
#     crossing rings) — the sandbox has no dotnet; this mirror is the
#     compiler's stand-in for behavioural expectations.
#
# Run: python3 tools/mirror_r256_ac.py
# =====================================================================
import math

AC_CORNER_HZ = 10.0


class ScopeChannelAc(object):
    """The exact C# DC-blocker (ScopeChannel.cs, coupling == AC)."""

    def __init__(self, fs):
        self.fs = fs
        self.a = math.exp(-2.0 * math.pi * AC_CORNER_HZ / fs)
        self.y = 0.0
        self.prev_x = 0.0

    def process(self, chunk):
        out = [0.0] * len(chunk)
        for i, v in enumerate(chunk):
            self.y = self.a * (self.y + v - self.prev_x)
            self.prev_x = v
            out[i] = self.y
        return out


class RunningMeasurements(object):
    """The exact C# law (RunningMeasurements.cs): running min/max, sum,
    sumSquares, the 5%-of-Vpp Schmitt band with the 2x-max-reversal floor,
    the 64-deep up/down crossing rings, median frequency, edge-pair duty."""

    RING = 64

    def __init__(self):
        self.reset()

    def reset(self):
        self.count = 0
        self.min = 0.0
        self.max = 0.0
        self.sum = 0.0
        self.sum_squares = 0.0
        self.above = False
        self.prev = None
        self.prev2 = None
        self.max_reversal = 0.0
        self.ups = []
        self.downs = []
        self.abs_index = 0      # R256: the absolute sample clock (never reset per record)
        # R256 (the continuous-reference law): the Schmitt's mid/band ride a
        # RUN-CONTINUOUS min/max — a per-record rebuild mis-arms it (a window
        # that opens on the low phase puts mid ON the low level and mints a
        # FALSE up-crossing mid-phase; the mirror caught ups at the FALLING
        # edge and zero downs). The record's own min/max still feed Vpp.
        self.ref_min = 0.0
        self.ref_max = 0.0
        self.ref_has = False

    def reset_record(self):
        """R256: the per-RECORD stats reset (count/min/max/sum/sumSquares)
        — the crossing rings, the absolute clock, the Schmitt state and the
        RUN-CONTINUOUS reference all SURVIVE (the continuous edge-counter
        law: freq/duty converge across short trigger windows)."""
        self.count = 0
        self.min = 0.0
        self.max = 0.0
        self.sum = 0.0
        self.sum_squares = 0.0

    def add(self, samples):
        for v in samples:
            self._add_sample(v)
            self.abs_index += 1

    def _add_sample(self, s):
        if self.count == 0:
            self.min = s
            self.max = s
        else:
            if s < self.min:
                self.min = s
            if s > self.max:
                self.max = s
        self.sum += s
        self.sum_squares += s * s
        self.count += 1
        if not self.ref_has:
            self.ref_min = s
            self.ref_max = s
            self.ref_has = True
        else:
            if s < self.ref_min:
                self.ref_min = s
            if s > self.ref_max:
                self.ref_max = s
        mid = 0.5 * (self.ref_min + self.ref_max)
        if self.prev is not None:
            if self.prev2 is not None:
                step_in = abs(s - self.prev)
                step_out = abs(self.prev - self.prev2)
                reversal = min(step_in, step_out)
                if reversal > self.max_reversal:
                    self.max_reversal = reversal
            self.prev2 = self.prev
        self.prev = s
        if self.ref_max > self.ref_min:
            band = 0.05 * (self.ref_max - self.ref_min)
            if 2.0 * self.max_reversal > band:
                band = 2.0 * self.max_reversal
            idx = self.abs_index - 1
            if (not self.above) and s >= mid + band:
                self.above = True
                self.ups.append(idx)
                if len(self.ups) > self.RING:
                    self.ups.pop(0)
            elif self.above and s < mid - band:
                self.above = False
                self.downs.append(idx)
                if len(self.downs) > self.RING:
                    self.downs.pop(0)

    @property
    def vpp(self):
        return 0.0 if self.count == 0 else self.max - self.min

    @property
    def mean(self):
        return 0.0 if self.count == 0 else self.sum / self.count

    @property
    def rms(self):
        return 0.0 if self.count == 0 else math.sqrt(self.sum_squares / self.count)

    def frequency_hz(self, fs):
        if len(self.ups) < 2:
            return 0.0
        spans = [b - a for a, b in zip(self.ups, self.ups[1:])]
        spans.sort()
        n = len(spans)
        median = spans[n // 2] if n % 2 == 1 else 0.5 * (spans[n // 2 - 1] + spans[n // 2])
        return fs / median

    def duty(self):
        if self.count == 0:
            return 0.0
        if self.max == self.min:
            return 1.0
        if len(self.ups) < 2 or len(self.downs) < 1:
            return 0.0
        duties = []
        cursor = 0
        for k in range(len(self.ups) - 1):
            up = self.ups[k]
            next_up = self.ups[k + 1]
            while cursor < len(self.downs) and self.downs[cursor] <= up:
                cursor += 1
            if cursor >= len(self.downs):
                break
            down = self.downs[cursor]
            if down < next_up and next_up > up:
                duties.append((down - up) / float(next_up - up))
        if not duties:
            return 0.0
        duties.sort()
        n = len(duties)
        return duties[n // 2] if n % 2 == 1 else 0.5 * (duties[n // 2 - 1] + duties[n // 2])


class CoupledEdgeDetectorAc(object):
    """R256: the NEW AC trigger coupling — the same 10 Hz DC-blocker applied
    to the trigger signal, then the classic edge rule on the COUPLED sample
    (what a bench scope's AC trigger coupling physically is)."""

    def __init__(self, level, edge, fs):
        self.level = level
        self.edge = edge  # 'rise' | 'fall' | 'both'
        self.a = math.exp(-2.0 * math.pi * AC_CORNER_HZ / fs)
        self.y = 0.0
        self.prev_x = 0.0
        self.has_prev = False
        self.prev = 0.0

    @staticmethod
    def crossing(prev, cur, level, edge):
        if edge == "rise":
            return prev < level <= cur
        if edge == "fall":
            return prev >= level > cur
        return (prev < level <= cur) or (prev >= level > cur)

    def feed(self, index, sample):
        self.y = self.a * (self.y + sample - self.prev_x)
        self.prev_x = sample
        coupled = self.y
        result = -1
        if self.has_prev and self.crossing(self.prev, coupled, self.level, self.edge):
            result = index
        self.prev = coupled
        self.has_prev = True
        return result


def square(n_periods, period_samples, duty, low, high, phase_low=True):
    out = []
    for k in range(n_periods):
        high_len = int(round(period_samples * duty))
        if phase_low:
            out += [low] * (period_samples - high_len) + [high] * high_len
        else:
            out += [high] * high_len + [low] * (period_samples - high_len)
    return out


def main():
    print("=== 1. the shipped AC self-test cross-check (ScopeChannel) ===")
    # SelfTestCases 2088: 'a 1 V step drains to nothing at the classic 10 Hz
    # corner, the 1 kHz band passes at 0.9993'
    fs = 48000.0
    ac = ScopeChannelAc(fs)
    # a 1 V step held 1 s: the output decays to ~exp(-t/tau); tau = 1/(2pi*10)
    tau = 1.0 / (2.0 * math.pi * AC_CORNER_HZ)
    step = [1.0] * int(fs)
    y = ac.process(step)
    t = (len(y) - 1) / fs
    expect = math.exp(-t / tau)
    print("  1 V step after 1 s: mirror %.5f  (analog estimate %.5f)" % (y[-1], expect))
    # 1 kHz sine passes at ~0.9993
    ac2 = ScopeChannelAc(fs)
    n = int(fs * 1.0)
    sine = [math.sin(2 * math.pi * 1000.0 * i / fs) for i in range(n)]
    y2 = ac2.process(sine)
    # steady-state amplitude ratio (last half)
    amp = max(abs(v) for v in y2[n // 2:])
    print("  1 kHz sine steady amplitude: %.5f (self-test expects 0.9993)" % amp)

    print()
    print("=== 2. ENF's logged AC runs — can the SHIPPED pipeline reproduce them? ===")
    # The census showed (Vpp / mean / rms / freq / duty):
    #   500k: 4.24V / 0.024 / 0.984 / 50Hz / 32.1%
    #   100k: 3.63V / 0.018 / 0.982 / 50Hz / 40.0%
    #   200k: 4.45V / 0.031 / 0.988 / 50Hz / 29.0%
    # Sweep the plausible generator states (Vpp 1.5..5, duty 20..70) at the
    # coded 10 Hz corner and report which (if any) reproduces a logged line.
    targets = [
        (500e3, 4.24, 0.024, 0.984, 50.0, 32.1),
        (100e3, 3.63, 0.018, 0.982, 50.0, 40.0),
        (200e3, 4.45, 0.031, 0.988, 50.0, 29.0),
    ]
    # Simulated at 50 kS/s (the 10 Hz POLE is fs-invariant — a = e^{-2*pi*fc*dt}
    # maps to the same analog corner at any rate), so the sweep is fast; the
    # predictions carry to the logged 100k-500k runs unchanged.
    for fs_t, vpp_t, mean_t, rms_t, freq_t, duty_t in targets:
        best = None
        period = int(round(50000.0 / freq_t))
        for vpp10 in range(15, 51):
            vpp = vpp10 / 10.0
            for duty10 in range(20, 71, 1):
                duty = duty10 / 100.0
                sig = square(50, period, duty, 0.0, vpp)
                acx = ScopeChannelAc(50000.0)
                coupled = acx.process(sig)
                m = RunningMeasurements()
                m.add(coupled)
                # skip the first second's transient: report the LAST record
                # (the since-start meters keep the transient; emulate a
                # long run by measuring the whole thing)
                err = (abs(m.vpp - vpp_t) / vpp_t + abs(m.rms - rms_t) / rms_t
                       + abs(m.duty() * 100 - duty_t) / duty_t)
                if best is None or err < best[0]:
                    best = (err, vpp, duty, m.vpp, m.rms, m.duty() * 100,
                            m.frequency_hz(50000.0))
        err, vpp, duty, vpp_m, rms_m, duty_m, freq_m = best
        print("  target Vpp=%.2f rms=%.3f duty=%.1f%% -> best fit: generator Vpp=%.1f duty=%.0f%%"
              % (vpp_t, rms_t, duty_t, vpp, duty))
        print("      pipeline then reads: Vpp=%.2f rms=%.3f duty=%.1f%% freq=%.1f (fit err %.1f%%)"
              % (vpp_m, rms_m, duty_m, freq_m, err * 100))

    print()
    print("=== 3. the AC physics boundary (the card's discriminator) ===")
    # A 200 Hz square at 10 Hz corner: the corner is transparent (gain 0.999)
    # so duty/rms must read TRUE. This is the row ENF runs to separate
    # 'AC physics at 50 Hz' from 'a corner bug'.
    for hz in (50.0, 200.0):
        fs_t = 500e3
        period = int(round(fs_t / hz))
        sig = square(60, period, 0.30, 0.0, 4.0)
        acx = ScopeChannelAc(fs_t)
        m = RunningMeasurements()
        m.add(acx.process(sig))
        print("  %6.0f Hz square 0..4 V, duty 30%% -> Vpp %.2f  mean %+.3f  rms %.3f  duty %.1f%%  freq %.1f Hz"
              % (hz, m.vpp, m.mean, m.rms, m.duty() * 100, m.frequency_hz(fs_t)))

    print()
    print("=== 4. pinned numbers for the new R256 self-tests ===")
    # (a) the AC trigger coupling on a live stream: a 1..5 V offset square
    #     (mean 3 V) at 1 kS/s, 20 samples/period, duty 50% — DC at level
    #     1.0 can NEVER fire (min is 1); AC settles symmetric and fires.
    fs_t = 1000.0
    sig = square(10, 20, 0.5, 1.0, 5.0)
    det = CoupledEdgeDetectorAc(1.0, "rise", fs_t)
    fires = []
    for i, v in enumerate(sig):
        hit = det.feed(i, v)
        if hit >= 0:
            fires.append(hit)
    print("  (a) AC stream trigger, 1..5 V square @1 kS/s, level 1.0 rising:")
    print("      fires at %s  (DC can never fire: level 1.0 <= signal min 1.0)" % fires)

    # (b) the continuous crossing rings: per-capture windows of ONE 50 Hz
    #     cycle (20 ms) — the OLD law (Reset per capture) starved freq/duty
    #     to 0; the NEW law (ResetRecord) keeps the rings alive.
    fs_t = 500e3
    period = int(round(fs_t / 50.0))          # 10000 samples = 1 cycle
    one = square(1, period, 0.32, 0.0, 4.24)  # one captured window
    m_old = RunningMeasurements()
    m_old.add(one)
    print("  (b) ONE 20 ms window of a 50 Hz square, per-capture Reset (the OLD law):")
    print("      freq %.1f Hz  duty %.1f%%  <- starved: no complete cycle in one window"
          % (m_old.frequency_hz(fs_t), m_old.duty() * 100))
    m_new = RunningMeasurements()
    for _ in range(5):
        m_new.reset_record()
        m_new.add(one)
    print("      the NEW law (ResetRecord, 5 captures): freq %.1f Hz  duty %.1f%%"
          % (m_new.frequency_hz(fs_t), m_new.duty() * 100))
    print("      (per-record stats after the 5th capture: Vpp %.2f  mean %.3f)"
          % (m_new.vpp, m_new.mean))


if __name__ == "__main__":
    main()
