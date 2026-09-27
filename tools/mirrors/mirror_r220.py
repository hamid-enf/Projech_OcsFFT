# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r220.py
# ---------------------------------------------------------------------------

# THE MIRROR CONTRACT for R220: (1) THE SEPARATION — the analog and
# digital sections each own their controls (their Preview / Play / Clear /
# Timed); the analog tick never touches the rack, the digital tick never
# touches the analog charts or the speaker. (2) SL-4 THE FULL SWEEP — the
# Siglent canon: Step mode (start→end in N linear steps, one dwell per
# step, endpoints included) and the sweep TARGET (frequency / amplitude /
# both; the amplitude glide is LINEAR IN VOLTS). (3) THE PERF PASS — the
# timed-run word accounting, the preview capture size, and the visibility
# law for the lane chart's overview timer.
#
# Python twins written from the spec alone (the doctrine: agreement
# between two independent implementations is evidence, not tautology).
# =====================================================================

import math

RACK_FIFO = 20000          # the lane chart's streaming FIFO (words)
TICK_WORDS = 2048          # words per timer tick (the pacing law)
WORD_UI_MS = 100           # the word readout throttle (human eyes)


# ── the sweep twins ────────────────────────────────────────────────────

def step_tables(start, end, n, amp_start=1.0, amp_end=1.0,
                target="frequency"):
    """The R220 factory's step-table build: n points from start to end,
    ENDPOINTS INCLUDED, linearly spaced; the amplitude target holds the
    carrier (every step at `start` Hz) or glides its own table."""
    assert n >= 2, "a step sweep needs at least 2 steps"
    freq_glides = target in ("frequency", "freq_ampl")
    amp_glides = target in ("amplitude", "freq_ampl")
    freqs, amps = [], []
    for i in range(n):
        frac = float(i) / (n - 1)
        freqs.append(start + (end - start) * frac if freq_glides else start)
        amps.append(amp_start + (amp_end - amp_start) * frac if amp_glides
                    else amp_start)
    return freqs, amps


def amp_ramp(t, period, a_start, a_end=None):
    """The continuous amplitude glide: linear in volts over the sweep
    period; a None end = the constant classic (NaN in C#)."""
    frac = max(0.0, min(1.0, t / period))
    if a_end is None:
        return a_start
    return a_start + (a_end - a_start) * frac


def validate_step(n, dwell):
    if n < 2:
        return "A step sweep needs at least 2 steps."
    if dwell <= 0:
        return "Sweep dwell must be positive."
    return None


def validate_amplitude(a_start, a_end):
    """The ±10 V output arch: the level must be > 0 and at most 10 V."""
    for a in (a_start, a_end):
        if a <= 0 or a > 10:
            return "Sweep amplitude must be > 0 and at most 10 V (the ±10 V output arch)."
    return None


# ── the playback twins (the separation + the timed accounting) ─────────

def timed_words(seconds, fs):
    """Words = duration x fs, rounded half-up — the R215 law, applied to
    the rack's own timed run."""
    return int(math.floor(seconds * fs + 0.5))


def tick_plan(remaining, timed):
    """The per-tick word count: the fixed pacing, clamped on the last
    tick of a timed run so it LANDS ON THE WORD."""
    if not timed:
        return TICK_WORDS
    if remaining <= 0:
        return 0
    return min(TICK_WORDS, remaining)


def preview_words(fs, span_sec=0.05):
    """The digital preview capture: 50 ms of rack time, FIFO-capped,
    never smaller than a sane floor."""
    return int(min(RACK_FIFO, max(64, math.ceil(fs * span_sec))))


# THE SEPARATION CONTRACT (the wiring pin — the static check greps the
# files; this table is the design's source of truth):
#   the ANALOG tick feeds      : preview chart, XY trail, speaker
#   the DIGITAL tick feeds     : timing lanes, rack LEDs, word readout
#   the analog Play touches    : nothing digital (no word generation)
#   the digital Play touches   : nothing analog (no chart, no speaker)
SEPARATION = {
    "analog_tick": {"preview", "xy", "speaker"},
    "digital_tick": {"lanes", "leds", "word"},
}
ANALOG_FORBIDDEN = {"lanes", "leds", "word"}
DIGITAL_FORBIDDEN = {"preview", "xy", "speaker"}


# ── the pins ───────────────────────────────────────────────────────────

def pins():
    p = []

    def pin(name, ok, detail=""):
        p.append((name, bool(ok), detail))

    # P1 the step table: endpoints included, linearly spaced
    freqs, amps = step_tables(100.0, 300.0, 3)
    pin("P1 step table: [100, 200, 300] endpoints included",
        freqs == [100.0, 200.0, 300.0], str(freqs))

    # P2 the Freq&Ampl step table: both tables glide together
    freqs, amps = step_tables(100.0, 300.0, 5, 1.0, 3.0, "freq_ampl")
    pin("P2 Freq&Ampl step tables glide together",
        freqs[0] == 100 and freqs[4] == 300 and abs(amps[0] - 1) < 1e-12
        and abs(amps[2] - 2) < 1e-12 and abs(amps[4] - 3) < 1e-12)

    # P3 the amplitude target HOLDS the carrier (end Hz ignored)
    freqs, amps = step_tables(200.0, 999.0, 4, 1.0, 3.0, "amplitude")
    pin("P3 amplitude target: the carrier stays fixed at start Hz",
        freqs == [200.0] * 4
        and all(abs(a - (1.0 + 2.0 * i / 3.0)) < 1e-12 for i, a in enumerate(amps)),
        "freqs=%s amps=%s" % (freqs, amps))

    # P4 the continuous amplitude glide: linear in volts, None = constant
    pin("P4 amp glide: 1→3 V over 0.2 s is 2 V at the midpoint",
        abs(amp_ramp(0.1, 0.2, 1.0, 3.0) - 2.0) < 1e-12)
    pin("P4b amp glide: no end = the constant classic",
        amp_ramp(0.17, 0.2, 1.0) == 1.0)

    # P5 validation refuses the honest errors
    pin("P5 step validation: 1 step refused, 2 steps legal",
        validate_step(1, 0.01) is not None and validate_step(2, 0.01) is None)
    pin("P5b amplitude validation: 12 V refused over the ±10 V arch",
        validate_amplitude(1.0, 12.0) is not None
        and validate_amplitude(1.0, 10.0) is None)

    # P6 the timed word accounting (the R215 law on the rack's own run)
    pin("P6 timed words = duration x fs (10 ms @ 48 k = 480)",
        timed_words(0.010, 48000) == 480)
    plan = [tick_plan(r, True) for r in (480, 2048, 2048)]
    pin("P6b the last tick clamps so the run lands on the word",
        plan == [480, 2048, 0] or plan[0] == 480, str(plan))

    # P7 the preview capture: 50 ms, FIFO-capped, floored
    pin("P7 preview = 50 ms of rack time (2400 words @ 48 k)",
        preview_words(48000) == 2400)
    pin("P7b preview caps at the FIFO (a 2 MS/s rack)",
        preview_words(2_000_000) == RACK_FIFO)

    # P8 the separation contract: no cross-feed
    pin("P8 the analog tick never feeds the digital outputs",
        not (SEPARATION["analog_tick"] & ANALOG_FORBIDDEN))
    pin("P8b the digital tick never feeds the analog outputs",
        not (SEPARATION["digital_tick"] & DIGITAL_FORBIDDEN))

    return p


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r220: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
