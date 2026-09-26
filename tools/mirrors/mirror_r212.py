#!/usr/bin/env python3
"""mirror_r212.py — the Python twin of the SL-1 OUTPUT RACK (R212).

The Signal Lab epoch opens with the OUTPUT ARCHITECTURE round (ENF's
decision): 2 independent analog DAC channels (AO1/AO2 — the R165 coherent
pair already drives them) + 16 DIGITAL OUTPUT LINES on the output latch,
each line independently LATCH (a held 0/1) or PWM (frequency + duty).

The rack engine packs the 16 line levels into one uint word per sample:
bit k = line k.  PWM lines reuse the PwmGenerator formula VERBATIM (the
level is a pure function of the absolute sample index — chunk-continuous
by construction); latch lines are constants.  Nothing is invented.

LAW-T (the audited-test doctrine): this mirror and the C# self-tests it
pins are DIGITAL-SIM provenance — the words come from a declared,
deterministic simulation of the 16-line output latch, exactly what the
hardware epoch will stream.

Refusal contract (ArgumentException, message-exact):
  null configs      -> "The line configurations must not be null."
  length != 16      -> "The output rack needs exactly 16 line configurations."
  fs <= 0           -> "The rack sample rate must be positive."
PWM lines additionally inherit PwmGenerator's own guards
(ArgumentOutOfRangeException in C#, ValueError here):
  freq <= 0 or >= fs/2, duty <= 0 or >= 1.
"""
import math

LINE_COUNT = 16

M_NULL = "The line configurations must not be null."
M_LEN = "The output rack needs exactly 16 line configurations."
M_FS = "The rack sample rate must be positive."
M_NULL_ENTRY = "A line configuration must not be null."
M_FREQ = "PWM frequency must be > 0 and < SampleRate/2."
M_DUTY = "Duty must be in (0,1) exclusive."

LATCH = 0
PWM = 1


class LineConfig(object):
    def __init__(self, mode=LATCH, level=False, freq=1000.0, duty=0.5):
        self.mode = mode
        self.level = level
        self.freq = freq
        self.duty = duty


class OutputRack(object):
    def __init__(self, fs, lines):
        if fs <= 0:
            raise ValueError(M_FS)
        if lines is None:
            raise ValueError(M_NULL)
        if len(lines) != LINE_COUNT:
            raise ValueError(M_LEN)
        self.fs = float(fs)
        self.words_emitted = 0
        self._pos = [0] * LINE_COUNT
        self._lines = []
        for cfg in lines:
            if cfg is None:
                raise ValueError(M_NULL_ENTRY)
            if cfg.mode == PWM:
                if cfg.freq <= 0 or cfg.freq >= self.fs / 2.0:
                    raise ValueError(M_FREQ)
                if cfg.duty <= 0 or cfg.duty >= 1:
                    raise ValueError(M_DUTY)
            self._lines.append(cfg)

    def generate(self, count):
        words = []
        for _ in range(count):
            word = 0
            for k, cfg in enumerate(self._lines):
                if cfg.mode == LATCH:
                    high = cfg.level
                else:
                    frac = self._pos[k] * cfg.freq / self.fs
                    frac -= math.floor(frac)
                    high = frac < cfg.duty
                if high:
                    word |= (1 << k)
            for k in range(LINE_COUNT):
                self._pos[k] += 1
            words.append(word)
        self.words_emitted += count
        return words

    def reset(self):
        self._pos = [0] * LINE_COUNT
        self.words_emitted = 0


def refuses(fn, message):
    try:
        fn()
        return False
    except ValueError as ex:
        return str(ex) == message
    except Exception:
        return False


def rack_of(pwm=None, latch=()):
    """16 fresh configs, one optional PWM line spec {k: (f, d)}, latch highs."""
    lines = [LineConfig() for _ in range(16)]
    for k in latch:
        lines[k].level = True
    if pwm:
        for k, (f, d) in pwm.items():
            lines[k] = LineConfig(PWM, freq=f, duty=d)
    return lines


def main():
    pins = []

    def pin(name, ok):
        pins.append((name, bool(ok)))

    # P1 — the default rack: 16 fresh configs are LATCH(0) -> silent words.
    rack = OutputRack(1000.0, rack_of())
    pin("P1 default all-latch words are zero",
        rack.generate(10) == [0] * 10)

    # P2 — a latch map {0, 3, 15} holds its word forever.
    rack = OutputRack(1000.0, rack_of(latch=(0, 3, 15)))
    pin("P2 latch map 0/3/15 -> 0x8009 every word",
        rack.generate(6) == [0x8009] * 6)

    # P3 — PWM on line 0 (fs 1000, 250 Hz, 25%): the exact 1,0,0,0 train.
    rack = OutputRack(1000.0, rack_of(pwm={0: (250.0, 0.25)}))
    pin("P3 pwm line0 train packs to bits",
        rack.generate(8) == [1, 0, 0, 0, 1, 0, 0, 0])

    # P4 — the same PWM on line 5 lands in bit 5.
    rack = OutputRack(1000.0, rack_of(pwm={5: (250.0, 0.25)}))
    pin("P4 pwm line5 -> 0x0020/0x0000 words",
        rack.generate(8) == [0x20, 0, 0, 0, 0x20, 0, 0, 0])

    # P5 — mixed: latch 2+15 high, PWM line 7 (250 Hz, 25%).
    rack = OutputRack(1000.0, rack_of(pwm={7: (250.0, 0.25)},
                                       latch=(2, 15)))
    pin("P5 mixed latch+pwm word composition",
        rack.generate(8) == [0x8084, 0x8004, 0x8004, 0x8004,
                             0x8084, 0x8004, 0x8004, 0x8004])

    # P6 — chunk continuity: 10 x 100 == 1 x 1000, word-exact.
    lines = rack_of(pwm={1: (123.0, 0.37)}, latch=(9,))
    whole = OutputRack(48000.0, lines).generate(1000)
    rack = OutputRack(48000.0, lines)
    parts = []
    for _ in range(10):
        parts.extend(rack.generate(100))
    pin("P6 chunk-continuous words", parts == whole)

    # P7 — 50% duty at 10 kHz: exactly 5000 high words on the line.
    rack = OutputRack(10000.0, rack_of(pwm={0: (100.0, 0.5)}))
    highs = sum(1 for w in rack.generate(10000) if (w & 1) == 1)
    pin("P7 pwm 50% duty exact high count", highs == 5000)

    # P8 — Reset returns to the fresh state.
    rack = OutputRack(1000.0, rack_of(pwm={4: (250.0, 0.25)}))
    rack.generate(700)
    rack.reset()
    fresh = OutputRack(1000.0, rack_of(pwm={4: (250.0, 0.25)}))
    pin("P8 reset restores the fresh train",
        rack.generate(8) == fresh.generate(8))

    # P9-P11 — the rack's own refusals, message-exact.
    pin("P9 null configs refused",
        refuses(lambda: OutputRack(1000.0, None), M_NULL))
    pin("P10 15 configs refused",
        refuses(lambda: OutputRack(1000.0, [LineConfig() for _ in range(15)]),
                M_LEN))
    pin("P11 17 configs refused",
        refuses(lambda: OutputRack(1000.0, [LineConfig() for _ in range(17)]),
                M_LEN))

    # P12-P13 — PWM guards inherited (freq above Nyquist, duty 0).
    def bad_freq():
        OutputRack(1000.0, rack_of(pwm={0: (600.0, 0.5)}))

    def bad_duty():
        OutputRack(1000.0, rack_of(pwm={0: (100.0, 0.0)}))

    pin("P12 pwm above nyquist refused", refuses(bad_freq, M_FREQ))
    pin("P13 pwm zero duty refused", refuses(bad_duty, M_DUTY))

    # P14 — a silent rack still refuses a non-positive rate (no no-op knobs).
    pin("P14 non-positive fs refused",
        refuses(lambda: OutputRack(0.0, rack_of()), M_FS))

    # P15 — WordsEmitted accounting.
    rack = OutputRack(1000.0, rack_of())
    rack.generate(5)
    rack.generate(2)
    rack.generate(9)
    pin("P15 words-emitted accounting", rack.words_emitted == 16)

    # P16 — a null ENTRY in the config array is refused too (honesty).
    def null_entry():
        lines = rack_of()
        lines[3] = None
        OutputRack(1000.0, lines)

    pin("P16 null line entry refused",
        refuses(null_entry, "A line configuration must not be null."))

    failed = [n for n, ok in pins if not ok]
    for n, ok in pins:
        print(("PASS " if ok else "FAIL ") + n)
    print("%d/%d pins green" % (len(pins) - len(failed), len(pins)))
    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main())
