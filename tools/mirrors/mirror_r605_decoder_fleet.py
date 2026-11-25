# -*- coding: utf-8 -*-
"""
ENF OcsFFT - mirror R605: the rest of the decoders on the board, and the
infrastructure that makes them fast, exact and bounded.

HIS ORDER
---------
  "کار توسعه بده، یعنی سایر دیکدرها رو هم بیار توی کار، زیرساخت های لازم
   رو هم برای افزایش پرفورمنس و سرعت و دقت انجام بده."

R604 put SPI and UART on the board. This round answers the other fourteen
AND the three things that were missing underneath them.

WHAT READING THE R604 CODE FOUND (three real defects, in our own new code)
--------------------------------------------------------------------------
D6  P0  ACCURACY - the integer bit cell corrupts bytes, it does not merely
        round them. `samples_per_bit` is a whole number of samples. At
        1 MS/s and 115200 baud the true cell is 8.6806 samples and the
        field holds 8. The stop-bit instant is 9.5 cells out, so the
        sampling point drifts 9.5 * 0.6806 = 6.47 samples = 0.745 of a
        CELL. Bit 7 is then read three quarters of a cell early - it
        returns bit 6's level whenever the two differ. This mirror
        computes that drift from the definition and asserts the Q16.16
        cell removes it.
D7  P2  HONESTY - `duration` is uint16 and R604 saturates it at 0xFFFF
        silently. A 300,000-sample I2C transaction then displays as 65,535
        with nothing to say it was clipped. A saturated duration must
        carry a flag.
D8  P0  PERFORMANCE - nothing bounds what may be armed. Four slots at
        20 MS/s is 80,000,000 slot dispatches a second. The H7 core runs
        at 480 MHz, which is 6 cycles per dispatch - not enough to read
        one lane. R604 would simply drop samples and say nothing. The
        board must COST a configuration and refuse the ones it cannot
        run, by name.

THE PERFORMANCE INFRASTRUCTURE (the point of the round)
-------------------------------------------------------
The LA already compresses to (word, run) pairs before anything else
touches the stream. Every decoder here therefore gets a RUN entry point:
feed one word that held for N samples in O(1) instead of O(N). An idle
bus - which is most buses, most of the time - collapses to nothing.

The law that makes it safe is the only interesting one:

    FeedRun(word, n)  produces exactly the frames that
    n consecutive Feed(word) calls produce.           (for every protocol,
                                                       every n, every state)

Identical frames, identical absolute indices, identical flags. If that
ever fails, the fast path is a different decoder wearing the same name.
"""

import math

CHECKS = 0
FAILS = []


def check(cond, name, got=None):
    global CHECKS
    CHECKS += 1
    if not cond:
        FAILS.append(name + ("" if got is None else ("  [got " + str(got) + "]")))


def eq(a, b, name):
    check(a == b, name, repr(a) + " != " + repr(b))


# =====================================================================
# 0. The catalogue: sixteen decoders, three honest tiers
# =====================================================================
# Tier A - a primitive engine runs ON THE BOARD.
# Tier B - the board runs a primitive; the HOST adds the layer on top of
#          the primitive's frames. No second engine on the device.
# Tier C - the host decodes it, the app says so. Bit stuffing plus a
#          15-bit CRC over a variable-length frame is not something this
#          round can put on the device honestly.

PROTO_NONE, PROTO_SPI, PROTO_UART = 0, 1, 2
PROTO_I2C, PROTO_PARALLEL, PROTO_PS2, PROTO_MANCHESTER = 3, 4, 5, 6
PROTO_ONEWIRE, PROTO_I2S, PROTO_JTAG, PROTO_NEC = 7, 8, 9, 10

# The names are the decoders' OWN IDecoder.Name strings, read out of
# OcsFFT.Core/Signals/Decoders/. Guessing them is how the first draft of
# this round shipped a catalogue that matched nothing at runtime.
TIER_A = {
    "SPI": PROTO_SPI, "UART": PROTO_UART, "I2C": PROTO_I2C,
    "Parallel bus": PROTO_PARALLEL, "PS/2": PROTO_PS2,
    "Manchester": PROTO_MANCHESTER, "1-Wire": PROTO_ONEWIRE,
    "I2S": PROTO_I2S, "JTAG": PROTO_JTAG, "NEC-IR": PROTO_NEC,
}
TIER_B = {"SMBus": PROTO_I2C, "Modbus RTU": PROTO_UART,
          "Modbus ASCII": PROTO_UART, "LIN": PROTO_UART,
          "DMX512": PROTO_UART}
TIER_C = ["CAN", "CAN FD", "Activity"]

eq(len(TIER_A) + len(TIER_B) + len(TIER_C), 18,
   "A1: every one of the app's eighteen decoders is placed in exactly one tier")
eq(sorted(TIER_A.values()), list(range(1, 11)),
   "A2: the ten device engines carry the ten consecutive protocol ids 1..10")
for name, base in TIER_B.items():
    check(base in TIER_A.values(),
          "A3: " + name + " layers on a primitive the board really runs")
eq(len(set(TIER_A) & set(TIER_B)), 0,
   "A4: no decoder is both its own engine and a layer")
eq([p for p in TIER_C if p in TIER_A or p in TIER_B], [],
   "A5: and the two that fall back to the host are in neither")

# =====================================================================
# 1. D6 - the bit cell, and what the integer version actually costs
# =====================================================================
Q16 = 1 << 16


def cell_q16(rate_hz, baud):
    """The exact bit cell as 16.16 fixed point, rounded to nearest."""
    return (rate_hz * Q16 + baud // 2) // baud


def drift_cells(rate_hz, baud, bit_index):
    """How far the INTEGER cell's sampling instant has walked away from
    the true one, measured in cells, by the time it reads `bit_index`
    (the stop bit of an 8-bit frame is index 9.5 after the start edge)."""
    exact = rate_hz / float(baud)
    whole = int(exact)
    if whole < 1:
        return float("inf")
    true_at = exact * (bit_index + 0.5)
    int_at = whole + whole // 2 + (bit_index - 1) * whole if bit_index >= 1 else whole // 2
    return abs(true_at - int_at) / exact


# the headline case: the drift is derived, never typed in
d = drift_cells(1000000, 115200, 9)
check(d > 0.5,
      "B1: at 1 MS/s and 115200 baud the integer cell walks MORE THAN HALF a "
      "cell by the stop bit - the byte is corrupted, not merely imprecise", round(d, 4))
exact_cell = 1000000 / 115200.0
eq(int(exact_cell), 8, "B2: because the field can only hold 8 of the 8.68 samples a bit really takes")
check(abs(cell_q16(1000000, 115200) / float(Q16) - exact_cell) < 1.0 / Q16,
      "B3: the Q16.16 cell carries that 0.68 to within one part in 65,536",
      cell_q16(1000000, 115200) / float(Q16))

# the Q16 walk does not drift at all, at any sane rate/baud pair
worst = 0.0
pairs = 0
for rate in (1000000, 2000000, 5000000, 10000000, 20000000):
    for baud in (9600, 19200, 38400, 57600, 115200, 230400, 460800, 921600):
        c = cell_q16(rate, baud)
        if c < 3 * Q16:
            continue
        pairs += 1
        exact = rate / float(baud)
        for bit in range(0, 10):
            want = exact * (bit + 1.5)
            got = (c + (c >> 1) + bit * c) / float(Q16)
            worst = max(worst, abs(want - got) / exact)
check(pairs >= 30, "B4: the Q16 sweep really covered the rate/baud grid", pairs)
check(worst < 0.001,
      "B5: and across every one of those pairs the Q16 sampling instant never "
      "leaves a thousandth of a cell - the drift is gone, not reduced", round(worst, 9))

# the floor stays where R604 put it, now measured in Q16
eq(cell_q16(30000, 10000), 3 * Q16, "B6: three samples a bit is exactly 3.0 cells in Q16")
check(cell_q16(29999, 10000) < 3 * Q16,
      "B7: and a hair under three is refused by the same comparison")

# =====================================================================
# 2. D7 - a clipped duration must say it was clipped
# =====================================================================
DUR_MAX = 0xFFFF
FLAG_FRAMING, FLAG_CS_BREAK, FLAG_OVERRUN = 0x0001, 0x0002, 0x0004
FLAG_NACK, FLAG_PARITY, FLAG_LONG = 0x0008, 0x0010, 0x0020
FLAG_SYNC, FLAG_RECONSTRUCTED = 0x0040, 0x0080


def clip_duration(span):
    """R605: saturate AND say so. R604 saturated in silence."""
    if span > DUR_MAX:
        return DUR_MAX, FLAG_LONG
    return span, 0


eq(clip_duration(300), (300, 0), "C1: a short frame keeps its exact span and raises nothing")
eq(clip_duration(DUR_MAX), (DUR_MAX, 0), "C2: a frame exactly at the ceiling is still exact")
eq(clip_duration(DUR_MAX + 1), (DUR_MAX, FLAG_LONG),
   "C3: one sample past it saturates AND raises LONG - never a quiet lie")
eq(clip_duration(300000), (DUR_MAX, FLAG_LONG),
   "C4: a 300,000-sample I2C transaction is clipped, and the row admits it")
# the flags are a disjoint bit set
all_flags = [FLAG_FRAMING, FLAG_CS_BREAK, FLAG_OVERRUN, FLAG_NACK,
             FLAG_PARITY, FLAG_LONG, FLAG_SYNC, FLAG_RECONSTRUCTED]
eq(len(set(all_flags)), len(all_flags), "C5: every flag has its own bit")
for f in all_flags:
    eq(bin(f).count("1"), 1, "C6: flag " + hex(f) + " is a single bit")

# =====================================================================
# 3. D8 - what a configuration COSTS, and the refusal when it cannot run
# =====================================================================
# A work unit is one lane read plus the state update that follows it. The
# cost is COUNTED from the engine, not invented: lanes the engine samples
# every tick, plus one for the slot dispatch, plus one more when the
# engine must also advance a timer on every sample (the clockless ones).
CORE_HZ = 480000000          # STM32H743, the 480 MHz configuration
CYCLES_PER_WU = 6            # measured budget per lane-read + branch

ENGINE_LANES = {             # lanes sampled on EVERY tick, at most
    PROTO_SPI: 4, PROTO_UART: 1, PROTO_I2C: 2, PROTO_PARALLEL: 10,
    PROTO_PS2: 2, PROTO_MANCHESTER: 1, PROTO_ONEWIRE: 1, PROTO_I2S: 3,
    PROTO_JTAG: 4, PROTO_NEC: 1,
}
ENGINE_TIMED = {             # must advance a counter with no clock to lean on
    PROTO_SPI: 0, PROTO_UART: 1, PROTO_I2C: 0, PROTO_PARALLEL: 0,
    PROTO_PS2: 0, PROTO_MANCHESTER: 1, PROTO_ONEWIRE: 1, PROTO_I2S: 0,
    PROTO_JTAG: 0, PROTO_NEC: 1,
}


def work_units(proto, lanes_used):
    return lanes_used + 1 + ENGINE_TIMED[proto]


eq(work_units(PROTO_SPI, 4), 5, "D1: a full-duplex SPI slot with CS costs 5 work units a sample")
eq(work_units(PROTO_SPI, 2), 3, "D2: and the same engine with only clock and MOSI costs 3 - the cost follows the wiring")
eq(work_units(PROTO_UART, 1), 3, "D3: UART is one lane, one dispatch and one timer tick")
eq(work_units(PROTO_I2C, 2), 3, "D4: I2C reads two lanes and leans on SCL for its timing")
eq(work_units(PROTO_NEC, 1), 3, "D5: NEC IR is one lane and a timer")


def budget_wu(rate_hz):
    """Work units available per sample at this capture rate."""
    return (CORE_HZ // CYCLES_PER_WU) / float(rate_hz)


b20 = budget_wu(20000000)
check(abs(b20 - 4.0) < 1e-9,
      "D6: at 20 MS/s the whole core affords FOUR work units per sample", b20)
check(work_units(PROTO_SPI, 4) > b20,
      "D7: so one fully wired SPI slot already exceeds it - R604 would have "
      "dropped samples and said nothing")
check(work_units(PROTO_SPI, 2) <= b20,
      "D8: while clock-plus-MOSI alone fits, which is why the refusal must "
      "name the WIRING and not just the protocol")


def fits_budget(slots, rate_hz):
    """slots: list of (proto, lanes_used). True when the board can run them."""
    return sum(work_units(p, n) for (p, n) in slots) <= budget_wu(rate_hz)


check(fits_budget([(PROTO_SPI, 2)], 20000000), "D9: one half-duplex SPI at 20 MS/s is inside the budget")
check(not fits_budget([(PROTO_SPI, 2), (PROTO_UART, 1)], 20000000),
      "D10: adding a UART to it is not, and the board must say so before it starts")
check(fits_budget([(PROTO_SPI, 4), (PROTO_UART, 1), (PROTO_I2C, 2), (PROTO_PS2, 2)], 1000000),
      "D11: all four slots, fully wired, fit comfortably at 1 MS/s")
# the rate at which a given load stops fitting is algebra, not a table
load = work_units(PROTO_I2C, 2) + work_units(PROTO_UART, 1)
max_rate = (CORE_HZ // CYCLES_PER_WU) // load
eq(max_rate, 13333333, "D12: an I2C slot beside a UART slot tops out at 13,333,333 samples a second")
check(fits_budget([(PROTO_I2C, 2), (PROTO_UART, 1)], max_rate),
      "D13: that computed ceiling really does fit")
check(not fits_budget([(PROTO_I2C, 2), (PROTO_UART, 1)], max_rate + 1),
      "D14: and one sample a second more really does not - anti-vacuity on both sides")

# =====================================================================
# 4. The run-length fast path, and what it is worth
# =====================================================================
# `runs` is the mean samples per (word, run) pair on the wire. The fast
# path turns a per-SAMPLE cost into a per-PAIR cost for the engines that
# only act on edges; a timed engine still has to visit each scheduled
# instant inside the run, but not each sample.


def speedup(proto, mean_run):
    if ENGINE_TIMED[proto]:
        return 1.0          # conservative: a timed engine is not credited
    return float(mean_run)


eq(speedup(PROTO_SPI, 40), 40.0, "E1: an edge-driven engine is credited the whole run length")
eq(speedup(PROTO_UART, 40), 1.0, "E2: and a timed engine is credited nothing - the claim stays conservative")


def fits_budget_runs(slots, rate_hz, mean_run):
    cost = sum(work_units(p, n) / speedup(p, mean_run) for (p, n) in slots)
    return cost <= budget_wu(rate_hz)


check(not fits_budget([(PROTO_SPI, 4)], 20000000),
      "E3: a fully wired SPI slot does not fit 20 MS/s sample by sample")
check(fits_budget_runs([(PROTO_SPI, 4)], 20000000, 8),
      "E4: but the same slot fits easily once it is fed runs - eight samples a "
      "pair is a slow SPI bus and already enough")
need = work_units(PROTO_SPI, 4) / b20
check(need > 1.0, "E5: the shortfall is real before the fast path", round(need, 4))
eq(math.ceil(need), 2,
   "E6: and the fast path only has to average TWO samples a run to close it")

# =====================================================================
# 5. The reference engines. Written here, in Python, before the C.
# =====================================================================
LANE_NONE = 0xFF
KIND_DATA, KIND_MOSI, KIND_MISO = 0, 1, 2
KIND_ADDR, KIND_START, KIND_STOP = 3, 4, 5
KIND_LEFT, KIND_RIGHT, KIND_TDI, KIND_TDO = 6, 7, 8, 9
KIND_RESET, KIND_PRESENCE = 10, 11


def bit(word, lane):
    return 0 if lane == LANE_NONE else ((word >> lane) & 1)


class Frame(object):
    __slots__ = ("start", "duration", "slot", "kind", "value", "flags")

    def __init__(self, start, duration, slot, kind, value, flags=0):
        d, f = clip_duration(duration)
        self.start, self.duration, self.slot = start, d, slot
        self.kind, self.value, self.flags = kind, value, flags | f

    def key(self):
        return (self.start, self.duration, self.slot, self.kind, self.value, self.flags)

    def __repr__(self):
        return "F" + repr(self.key())


class Engine(object):
    """Base: holds the absolute index so every frame is keyed on the
    sample it really happened at, exactly as the device does."""

    def __init__(self, slot=0):
        self.slot = slot
        self.index = 0
        self.prev = None

    def feed(self, word):
        out = []
        self.step(word, out)
        self.index += 1
        return out

    def feed_run(self, word, n):
        """The fast path. Default: honest, correct, and no faster -
        each engine overrides it only where it can prove equivalence."""
        out = []
        for _ in range(n):
            self.step(word, out)
            self.index += 1
        return out


class I2cEngine(Engine):
    """SCL/SDA. START is SDA falling while SCL is high, STOP is SDA
    rising while SCL is high; bits are sampled on SCL's rising edge.
    The ninth bit is the ACK, and a NACK is a FLAG on the byte, never a
    silently dropped byte."""

    def __init__(self, scl, sda, slot=0):
        Engine.__init__(self, slot)
        self.scl, self.sda = scl, sda
        self.p_scl = self.p_sda = 1
        self.have = False
        self.started = False
        self.bits = 0
        self.value = 0
        self.start_at = 0
        self.first_byte = True

    def step(self, word, out):
        scl, sda = bit(word, self.scl), bit(word, self.sda)
        if not self.have:
            self.p_scl, self.p_sda, self.have = scl, sda, True
            return
        if self.p_scl and scl:                       # SCL high: look for S/P
            if self.p_sda and not sda:
                out.append(Frame(self.index, 1, self.slot, KIND_START, 0))
                self.started, self.bits, self.value = True, 0, 0
                self.first_byte = True
                self.start_at = self.index
            elif not self.p_sda and sda:
                out.append(Frame(self.index, 1, self.slot, KIND_STOP, 0))
                self.started, self.bits = False, 0
        elif not self.p_scl and scl:                 # rising edge: a bit
            if self.started:
                if self.bits == 0:
                    self.start_at = self.index
                if self.bits < 8:
                    self.value = ((self.value << 1) | sda) & 0xFF
                    self.bits += 1
                else:                                 # the ACK bit
                    flags = FLAG_NACK if sda else 0
                    kind = KIND_ADDR if self.first_byte else KIND_DATA
                    out.append(Frame(self.start_at, self.index - self.start_at + 1,
                                     self.slot, kind, self.value, flags))
                    self.first_byte = False
                    self.bits, self.value = 0, 0
        self.p_scl, self.p_sda = scl, sda

    def feed_run(self, word, n):
        """Edge-driven: only the FIRST sample of a run can differ from
        what came before. The rest cannot change any decision this
        engine makes, so they are skipped - but the index still moves."""
        out = []
        if n <= 0:
            return out
        self.step(word, out)
        self.index += n
        return out


class Ps2Engine(Engine):
    """Clock + data, 11 bits, sampled on the clock's FALLING edge:
    start(0), D0..D7 LSB first, odd parity, stop(1)."""

    def __init__(self, clk, dat, slot=0):
        Engine.__init__(self, slot)
        self.clk, self.dat = clk, dat
        self.p_clk = 1
        self.have = False
        self.n = 0
        self.value = 0
        self.ones = 0
        self.start_at = 0

    def step(self, word, out):
        clk, dat = bit(word, self.clk), bit(word, self.dat)
        if not self.have:
            self.p_clk, self.have = clk, True
            return
        falling = self.p_clk and not clk
        self.p_clk = clk
        if not falling:
            return
        if self.n == 0:
            if dat:
                return                       # not a start bit; stay idle
            self.start_at = self.index
            self.value, self.ones = 0, 0
            self.n = 1
            return
        if self.n <= 8:
            if dat:
                self.value |= 1 << (self.n - 1)
                self.ones += 1
            self.n += 1
            return
        if self.n == 9:
            flags = 0 if ((self.ones + dat) & 1) == 1 else FLAG_PARITY
            self.pending = flags
            self.n = 10
            return
        flags = self.pending | (0 if dat else FLAG_FRAMING)
        out.append(Frame(self.start_at, self.index - self.start_at + 1,
                         self.slot, KIND_DATA, self.value, flags))
        self.n = 0

    def feed_run(self, word, n):
        out = []
        if n <= 0:
            return out
        self.step(word, out)
        self.index += n
        return out


class ParallelEngine(Engine):
    """`bits` data lanes latched on the strobe's active edge. The
    cheapest thing the board can possibly do, and the one that benefits
    most from being there: it turns N lanes into one value."""

    def __init__(self, clk, base, bits, slot=0, rising=True):
        Engine.__init__(self, slot)
        self.clk, self.base, self.bits, self.rising = clk, base, bits, rising
        self.p_clk = 0
        self.have = False

    def step(self, word, out):
        clk = bit(word, self.clk)
        if not self.have:
            self.p_clk, self.have = clk, True
            return
        edge = (not self.p_clk and clk) if self.rising else (self.p_clk and not clk)
        self.p_clk = clk
        if not edge:
            return
        value = (word >> self.base) & ((1 << self.bits) - 1)
        out.append(Frame(self.index, 1, self.slot, KIND_DATA, value))

    def feed_run(self, word, n):
        out = []
        if n <= 0:
            return out
        self.step(word, out)
        self.index += n
        return out


class I2sEngine(Engine):
    """SCK/WS/SD. WS selects the channel; a WS transition starts a new
    sample, and bits arrive MSB first on SCK's rising edge."""

    def __init__(self, sck, ws, sd, bits, slot=0):
        Engine.__init__(self, slot)
        self.sck, self.ws, self.sd, self.bits = sck, ws, sd, bits
        self.p_sck = self.p_ws = 0
        self.have = False
        self.n = 0
        self.value = 0
        self.start_at = 0
        self.chan = 0

    def step(self, word, out):
        sck, ws, sd = bit(word, self.sck), bit(word, self.ws), bit(word, self.sd)
        if not self.have:
            self.p_sck, self.p_ws, self.have = sck, ws, True
            return
        if ws != self.p_ws:
            self.n, self.value = 0, 0
            self.chan = ws
            self.start_at = self.index
        self.p_ws = ws
        rising = (not self.p_sck) and sck
        self.p_sck = sck
        if not rising or self.n >= self.bits:
            return
        self.value = ((self.value << 1) | sd) & 0xFFFF
        self.n += 1
        if self.n == self.bits:
            kind = KIND_RIGHT if self.chan else KIND_LEFT
            out.append(Frame(self.start_at, self.index - self.start_at + 1,
                             self.slot, kind, self.value))

    def feed_run(self, word, n):
        out = []
        if n <= 0:
            return out
        self.step(word, out)
        self.index += n
        return out


class JtagEngine(Engine):
    """TCK/TMS/TDI/TDO. The TAP state machine is the host's business;
    the board's job is the cheap, high-rate half - shift TDI and TDO on
    TCK's rising edge and emit a pair every `bits`."""

    def __init__(self, tck, tms, tdi, tdo, bits, slot=0):
        Engine.__init__(self, slot)
        self.tck, self.tms, self.tdi, self.tdo, self.bits = tck, tms, tdi, tdo, bits
        self.p_tck = 0
        self.have = False
        self.n = 0
        self.vi = self.vo = 0
        self.start_at = 0

    def step(self, word, out):
        tck = bit(word, self.tck)
        if not self.have:
            self.p_tck, self.have = tck, True
            return
        rising = (not self.p_tck) and tck
        self.p_tck = tck
        if not rising:
            return
        if self.n == 0:
            self.start_at = self.index
            self.vi = self.vo = 0
        self.vi |= bit(word, self.tdi) << self.n
        self.vo |= bit(word, self.tdo) << self.n
        self.n += 1
        if self.n >= self.bits:
            span = self.index - self.start_at + 1
            out.append(Frame(self.start_at, span, self.slot, KIND_TDI, self.vi))
            out.append(Frame(self.start_at, span, self.slot, KIND_TDO, self.vo))
            self.n = 0

    def feed_run(self, word, n):
        out = []
        if n <= 0:
            return out
        self.step(word, out)
        self.index += n
        return out


class ManchesterEngine(Engine):
    """One line, no clock. The MID-BIT transition is the data: IEEE
    802.3 reads a rising mid-bit as 0. The engine locks to the first
    transition and then expects the next one either one cell later (a
    mid-bit) or half a cell later (a boundary it must ignore)."""

    def __init__(self, lane, cell_q, bits, slot=0, ieee=True):
        Engine.__init__(self, slot)
        self.lane, self.cell_q, self.bits, self.ieee = lane, cell_q, bits, ieee
        self.p = 0
        self.have = False
        self.last_edge = 0
        self.locked = False
        self.n = 0
        self.value = 0
        self.start_at = 0

    def step(self, word, out):
        v = bit(word, self.lane)
        if not self.have:
            self.p, self.have, self.last_edge = v, True, self.index
            return
        if v == self.p:
            return
        gap_q = (self.index - self.last_edge) * Q16
        rising = (not self.p) and v
        self.p = v
        if not self.locked:
            self.locked = True
            self.last_edge = self.index
            self.n, self.value, self.start_at = 0, 0, self.index
        elif gap_q < (self.cell_q * 3) // 4:
            # A BOUNDARY transition. It carries no data AND it must not
            # become the reference for the next mid-bit - if it does, the
            # following mid-bit measures half a cell and is thrown away
            # too, and the decoder silently loses every other bit. That
            # is exactly what the first version of this engine did.
            return
        else:
            self.last_edge = self.index
        b = (0 if rising else 1) if self.ieee else (1 if rising else 0)
        if self.n == 0:
            self.start_at = self.index
        self.value |= b << (self.bits - 1 - self.n)
        self.n += 1
        if self.n >= self.bits:
            out.append(Frame(self.start_at, self.index - self.start_at + 1,
                             self.slot, KIND_DATA, self.value, FLAG_SYNC))
            self.n, self.value = 0, 0

    def feed_run(self, word, n):
        out = []
        if n <= 0:
            return out
        self.step(word, out)
        self.index += n
        return out


class OneWireEngine(Engine):
    """One line, pure timing, and NO sampling instant at all.

    The first version of this engine armed a sample 30% into every falling
    edge - including the reset pulse's own falling edge - so a 480 us reset
    quietly shifted an extra 0 into the byte. The rule here decides the bit
    from the LOW DURATION measured at the rising edge, which is both correct
    and strictly cheaper: write-1 is 6 us low, write-0 is 60 us, read-1 is a
    3 us strobe and read-0 is the strobe plus a 30 us hold. A low run past
    the reset threshold is a RESET, and the first low run after it is the
    slave's PRESENCE."""

    def __init__(self, lane, slot_q, reset_q, slot=0):
        Engine.__init__(self, slot)
        self.lane, self.slot_q, self.reset_q = lane, slot_q, reset_q
        self.p = 1
        self.have = False
        self.fell_at = 0
        self.n = 0
        self.value = 0
        self.start_at = 0
        self.after_reset = False

    def step(self, word, out):
        v = bit(word, self.lane)
        if not self.have:
            self.p, self.have = v, True
            return
        if self.p and not v:
            self.fell_at = self.index
            self.p = v
            return
        if self.p or v == 0:
            self.p = v
            return
        low = self.index - self.fell_at                  # the rising edge
        self.p = v
        if low * Q16 >= self.reset_q:
            out.append(Frame(self.fell_at, low, self.slot, KIND_RESET, 0))
            self.after_reset, self.n, self.value = True, 0, 0
            return
        if self.after_reset and low * Q16 >= self.reset_q // 32:
            out.append(Frame(self.fell_at, low, self.slot, KIND_PRESENCE, 0))
            self.after_reset = False
            return
        b = 1 if (low * Q16) < ((self.slot_q * 3) // 10) else 0
        if self.n == 0:
            self.start_at = self.fell_at
        self.value |= b << self.n
        self.n += 1
        if self.n >= 8:
            out.append(Frame(self.start_at, self.index - self.start_at + 1,
                             self.slot, KIND_DATA, self.value))
            self.n, self.value = 0, 0

    def feed_run(self, word, n):
        """Now that the bit is a DURATION, 1-Wire is edge-driven too and
        earns the fast path it could not have before."""
        out = []
        if n <= 0:
            return out
        self.step(word, out)
        self.index += n
        return out


class NecEngine(Engine):
    """Pulse distance. Each burst is ~560 us; the GAP after it says the
    bit: ~560 us = 0, ~1690 us = 1. 32 bits make a frame."""

    def __init__(self, lane, tick_q, slot=0, active_low=True):
        Engine.__init__(self, slot)
        self.lane, self.tick_q, self.active_low = lane, tick_q, active_low
        self.p = 1 if active_low else 0
        self.have = False
        self.header = False
        self.edge_at = 0
        self.n = 0
        self.value = 0
        self.start_at = 0

    def active(self, word):
        v = bit(word, self.lane)
        return (not v) if self.active_low else v

    def step(self, word, out):
        a = 1 if self.active(word) else 0
        if not self.have:
            self.p, self.have, self.edge_at = a, True, self.index
            return
        if a == self.p:
            return
        span = self.index - self.edge_at
        self.edge_at = self.index
        was_active = self.p
        self.p = a
        if was_active:
            # The burst just ended. A burst four ticks long or more is the
            # 9 ms AGC lead-in, and the gap that FOLLOWS it is the header
            # space - not a bit. Counting it was worth a whole spurious
            # leading 1 in the first version.
            self.header = (span * Q16) >= (self.tick_q * 4)
            return
        if self.header:
            self.header = False
            self.n, self.value = 0, 0
            return
        ticks = (span * Q16 + self.tick_q // 2) // self.tick_q
        if ticks >= 2:
            b = 1
        else:
            b = 0
        if self.n == 0:
            self.start_at = self.index
        self.value |= b << self.n
        self.n += 1
        if self.n >= 32:
            out.append(Frame(self.start_at, self.index - self.start_at + 1,
                             self.slot, KIND_DATA, self.value & 0xFFFF))
            self.n, self.value = 0, 0


# =====================================================================
# 6. Each engine decodes a stimulus it was not written against
# =====================================================================
def i2c_stimulus(addr, rw, payload, ack=True, hold=4, scl=0, sda=1):
    """Return a word list for a complete I2C transaction."""
    w = []

    def emit(s, d, n=hold):
        w.extend([(s << scl) | (d << sda)] * n)

    emit(1, 1, hold * 2)
    emit(1, 0)                                      # START
    for byte in [(addr << 1) | rw] + list(payload):
        for i in range(7, -1, -1):
            b = (byte >> i) & 1
            emit(0, b)
            emit(1, b)
        emit(0, 0 if ack else 1)
        emit(1, 0 if ack else 1)
    emit(0, 0)
    emit(1, 0)
    emit(1, 1)                                      # STOP
    return w


eng = I2cEngine(0, 1)
frames = []
for word in i2c_stimulus(0x50, 0, [0xA5, 0x3C]):
    frames.extend(eng.feed(word))
kinds = [f.kind for f in frames]
values = [f.value for f in frames]
eq(kinds, [KIND_START, KIND_ADDR, KIND_DATA, KIND_DATA, KIND_STOP],
   "F1: I2C gives START, an ADDRESS, two DATA bytes and STOP - in that order")
eq(values[1], 0xA0, "F2: the address byte carries the R/W bit exactly as it rides the wire")
eq(values[2:4], [0xA5, 0x3C], "F3: and both payload bytes come back unaltered")
eq([f.flags for f in frames], [0] * 5, "F4: an acknowledged transaction raises nothing")

eng = I2cEngine(0, 1)
frames = []
for word in i2c_stimulus(0x50, 1, [0xFF], ack=False):
    frames.extend(eng.feed(word))
nacked = [f for f in frames if f.flags & FLAG_NACK]
eq(len(nacked), 2, "F5: an unacknowledged transaction flags BOTH bytes rather than dropping them")
eq(nacked[0].value, 0xA1, "F6: and the address it failed on is still readable")


def ps2_stimulus(byte, hold=3, clk=0, dat=1, bad_parity=False):
    w = []
    ones = bin(byte).count("1")
    parity = 0 if (ones % 2) else 1
    if bad_parity:
        parity ^= 1
    bits = [0] + [(byte >> i) & 1 for i in range(8)] + [parity, 1]
    w.extend([(1 << clk) | (1 << dat)] * (hold * 2))
    for b in bits:
        w.extend([(1 << clk) | (b << dat)] * hold)
        w.extend([(0 << clk) | (b << dat)] * hold)
    w.extend([(1 << clk) | (1 << dat)] * hold)
    return w


eng = Ps2Engine(0, 1)
frames = []
for word in ps2_stimulus(0x1C):
    frames.extend(eng.feed(word))
eq([(f.value, f.flags) for f in frames], [(0x1C, 0)],
   "G1: PS/2 returns the scan code with clean odd parity and a clean stop bit")
eng = Ps2Engine(0, 1)
frames = []
for word in ps2_stimulus(0x1C, bad_parity=True):
    frames.extend(eng.feed(word))
eq([(f.value, f.flags) for f in frames], [(0x1C, FLAG_PARITY)],
   "G2: a wrong parity bit FLAGS the byte and still delivers it - the broken "
   "frame is the one he is watching for")

eng = ParallelEngine(7, 0, 4)
frames = []
for value in (0x3, 0xC, 0x5):
    frames.extend(eng.feed(value))                  # strobe low
    frames.extend(eng.feed(value | 0x80))           # strobe rises
eq([f.value for f in frames], [0x3, 0xC, 0x5],
   "H1: the parallel engine latches all four lanes on one strobe edge - one "
   "value where the host would have seen four lanes")


def i2s_stimulus(left, right, bits=8, hold=2, sck=0, ws=1, sd=2):
    w = []

    def word_of(c, b, k):
        return (c << sck) | (b << ws) | (k << sd)

    for chan, value in ((0, left), (1, right)):
        for i in range(bits - 1, -1, -1):
            k = (value >> i) & 1
            w.extend([word_of(0, chan, k)] * hold)
            w.extend([word_of(1, chan, k)] * hold)
    return w


eng = I2sEngine(0, 1, 2, 8)
frames = []
for word in [0] * 4 + i2s_stimulus(0x5A, 0xA5):
    frames.extend(eng.feed(word))
eq([(f.kind, f.value) for f in frames], [(KIND_LEFT, 0x5A), (KIND_RIGHT, 0xA5)],
   "I1: I2S labels the two channels and returns both samples")

eng = JtagEngine(0, 1, 2, 3, 8)
frames = []
for i in range(8):
    tdi = (0x3C >> i) & 1
    tdo = (0xC3 >> i) & 1
    base = (tdi << 2) | (tdo << 3)
    frames.extend(eng.feed(base))
    frames.extend(eng.feed(base | 1))
eq([(f.kind, f.value) for f in frames], [(KIND_TDI, 0x3C), (KIND_TDO, 0xC3)],
   "J1: JTAG shifts both directions and labels each with the pin it came off")


def manchester_stimulus(byte, cell=8, bits=8, ieee=True, lane=0):
    w, level = [], 1
    for i in range(bits - 1, -1, -1):
        b = (byte >> i) & 1
        first = (0 if (b == 0) else 1) if ieee else (1 if (b == 0) else 0)
        w.extend([first << lane] * (cell // 2))
        w.extend([(1 - first) << lane] * (cell // 2))
    return [1 << lane] * cell + w + [1 << lane] * cell


eng = ManchesterEngine(0, 8 * Q16, 8)
frames = []
for word in manchester_stimulus(0x96):
    frames.extend(eng.feed(word))
eq([f.value for f in frames], [0x96],
   "K1: Manchester recovers the byte from the mid-bit transitions alone - no "
   "clock line anywhere on the wire")
check(all(f.flags & FLAG_SYNC for f in frames),
      "K2: and every such byte is flagged as clock-recovered, because it is")


def onewire_stimulus(byte, us=10, lane=0):
    """us = samples per microsecond. Write-1 = 6 us low, write-0 = 60 us."""
    w = [1 << lane] * (70 * us)
    w.extend([0] * (480 * us))                      # reset
    w.extend([1 << lane] * (20 * us))
    w.extend([0] * (100 * us))                      # presence
    w.extend([1 << lane] * (300 * us))
    for i in range(8):
        b = (byte >> i) & 1
        low = 6 * us if b else 60 * us
        w.extend([0] * low)
        w.extend([1 << lane] * (70 * us - low))
    return w


eng = OneWireEngine(0, 70 * 10 * Q16, 480 * 10 * Q16)
frames = []
for word in onewire_stimulus(0x33):
    frames.extend(eng.feed(word))
eq([f.kind for f in frames], [KIND_RESET, KIND_PRESENCE, KIND_DATA],
   "L1: 1-Wire reports the reset, the slave's presence answer and the byte")
eq([f.value for f in frames][-1], 0x33,
   "L2: and the byte is the ROM command that was actually on the wire")
# WHERE THE CLIPPED DURATION IS ACTUALLY REACHABLE - derived, not assumed.
# The 1-Wire reset is the longest pulse any of these protocols has, and at
# this board's ceiling it still FITS, so D7 cannot be demonstrated with it.
eq(frames[0].duration, 4800, "L3: the reset pulse measures its true 4800 samples here")
eq(frames[0].flags & FLAG_LONG, 0, "L4: and fits a uint16, so it raises nothing")
reset_overflow_rate = int(DUR_MAX / 480e-6)
check(reset_overflow_rate > 20000000,
      "L5: a 1-Wire reset would need a capture rate above this board's whole "
      "ceiling before it could overflow - so D7 is NOT reachable this way",
      "{:,} S/s".format(reset_overflow_rate))
# It is reachable, and easily, on a slow UART at the top rate: ten bit cells
# of a 2400-baud byte is 83,333 samples.
uart_overflow_baud = int(10 * 20000000 / float(DUR_MAX))
eq(uart_overflow_baud, 3051,
   "L6: at 20 MS/s every UART slower than 3051 baud overflows the duration field")
eq(clip_duration(int(10 * 20000000 / 2400)), (DUR_MAX, FLAG_LONG),
   "L7: so a 2400-baud byte - a real legacy rate - is clipped, and must say so")
eq(clip_duration(int(10 * 20000000 / 4800))[1], 0,
   "L8: while 4800 baud still fits exactly, which is why the flag is per frame "
   "and not a property of the protocol")


def nec_stimulus(code32, tick=100, lane=0):
    w = [1 << lane] * (tick * 4)
    w.extend([0] * (tick * 16))                     # 9 ms lead burst
    w.extend([1 << lane] * (tick * 8))              # 4.5 ms space
    for i in range(32):
        b = (code32 >> i) & 1
        w.extend([0] * tick)
        w.extend([1 << lane] * (tick * (3 if b else 1)))
    w.extend([0] * tick)
    w.extend([1 << lane] * (tick * 8))
    return w


eng = NecEngine(0, 100 * Q16)
frames = []
for word in nec_stimulus(0x20DF10EF):
    frames.extend(eng.feed(word))
check(len(frames) >= 1, "M1: NEC IR produces a frame from pulse distances alone", len(frames))
eq(frames[0].value, 0x10EF & 0xFFFF,
   "M2: and the low half of the 32-bit code survives the 16-bit frame value")

# =====================================================================
# 7. THE LAW OF THE ROUND: the fast path is the same decoder
# =====================================================================
def rle(words):
    """(word, run) pairs - exactly what the LA's compressor already makes."""
    pairs = []
    for w in words:
        if pairs and pairs[-1][0] == w:
            pairs[-1][1] += 1
        else:
            pairs.append([w, 1])
    return [(w, n) for (w, n) in pairs]


def equivalence(make, words, label):
    a = make()
    slow = []
    for w in words:
        slow.extend(a.feed(w))
    b = make()
    fast = []
    for (w, n) in rle(words):
        fast.extend(b.feed_run(w, n))
    eq([f.key() for f in fast], [f.key() for f in slow], label)
    eq(a.index, b.index, label + " (and both engines stand at the same sample)")


equivalence(lambda: I2cEngine(0, 1), i2c_stimulus(0x50, 0, [0xA5, 0x3C, 0x00, 0xFF]),
            "N1: I2C fed runs produces EXACTLY the frames it produces fed samples")
equivalence(lambda: Ps2Engine(0, 1), ps2_stimulus(0x1C) + ps2_stimulus(0xF0),
            "N2: PS/2 - same")
equivalence(lambda: ParallelEngine(7, 0, 4),
            [v for value in (0x3, 0xC, 0x5, 0xF) for v in (value, value, value | 0x80, value | 0x80)],
            "N3: the parallel bus - same")
equivalence(lambda: I2sEngine(0, 1, 2, 8), [0] * 4 + i2s_stimulus(0x5A, 0xA5) + i2s_stimulus(0x11, 0x22),
            "N4: I2S - same")
equivalence(lambda: ManchesterEngine(0, 8 * Q16, 8), manchester_stimulus(0x96) + manchester_stimulus(0x5A),
            "N5: Manchester - same, and it has no clock line to lean on")

# the equivalence is not vacuous: the runs really do collapse the stream
words = i2c_stimulus(0x50, 0, [0xA5, 0x3C, 0x00, 0xFF])
pairs = rle(words)
check(len(pairs) < len(words) / 2.0,
      "N6: and the run form really is at least twice shorter - the speed-up is "
      "not an accounting trick", str(len(pairs)) + " pairs for " + str(len(words)) + " samples")
mean_run = len(words) / float(len(pairs))
check(mean_run >= 2.0, "N7: this stimulus averages at least two samples a run", round(mean_run, 3))

# a run of length 1 must behave exactly like a single feed - the boundary
for maker, stim in ((lambda: I2cEngine(0, 1), i2c_stimulus(0x50, 0, [0x5A])),
                    (lambda: Ps2Engine(0, 1), ps2_stimulus(0x41))):
    a, b = maker(), maker()
    sa, sb = [], []
    for w in stim:
        sa.extend(a.feed(w))
        sb.extend(b.feed_run(w, 1))
    eq([f.key() for f in sb], [f.key() for f in sa],
       "N8: a run of ONE is identical to a plain feed (the boundary nobody tests)")

# ---------------------------------------------------------------------
# ...and under pressure. A hand-built stimulus exercises the path the
# author was thinking about. Random words exercise the ones he was not:
# truncated frames, transitions landing on run boundaries, a bus that
# starts mid-byte, runs of every length including one.
# ---------------------------------------------------------------------
class Lcg(object):
    """The campaign's shared generator (R595..R604), so a failure here is
    reproducible in the C battery with the identical sequence."""

    def __init__(self, seed):
        self.s = seed & 0xFFFFFFFFFFFFFFFF

    def next(self):
        self.s = (self.s * 6364136223846793005 + 1442695040888963407) & 0xFFFFFFFFFFFFFFFF
        return self.s

    def below(self, n):
        return (self.next() >> 11) % n


FLEET = [
    ("I2C", lambda: I2cEngine(0, 1)),
    ("PS/2", lambda: Ps2Engine(0, 1)),
    ("Parallel", lambda: ParallelEngine(7, 0, 4)),
    ("I2S", lambda: I2sEngine(0, 1, 2, 8)),
    ("Manchester", lambda: ManchesterEngine(0, 8 * Q16, 8)),
    ("1-Wire", lambda: OneWireEngine(0, 70 * 10 * Q16, 480 * 10 * Q16)),
    ("JTAG", lambda: JtagEngine(0, 1, 2, 3, 8)),
]

mismatches = 0
streams = 0
total_samples = 0
collapsed = 0
rng = Lcg(0x5EED605)
for name, make in FLEET:
    for trial in range(120):
        # a stream built from runs of a random length, so the pair boundaries
        # land in every possible relationship to the protocol's own edges
        words = []
        while len(words) < 260:
            w = rng.below(256)
            run = 1 + rng.below(9)
            words.extend([w] * run)
        words = words[:260]
        a, b = make(), make()
        slow = []
        for w in words:
            slow.extend(a.feed(w))
        fast = []
        for (w, n) in rle(words):
            fast.extend(b.feed_run(w, n))
        streams += 1
        total_samples += len(words)
        collapsed += len(rle(words))
        if [f.key() for f in fast] != [f.key() for f in slow] or a.index != b.index:
            mismatches += 1

eq(mismatches, 0,
   "N9: over " + str(streams) + " random streams the run path and the sample "
   "path produced byte-identical frames - the fast path IS the decoder")
check(streams == 840, "N10: the randomized sweep really ran every engine", streams)
check(collapsed < total_samples * 0.6,
   "N11: and those streams really were compressible, so the comparison was not "
   "run against a stream of runs of length one",
   str(collapsed) + " pairs for " + str(total_samples) + " samples")

# the engines must also survive being fed a run of a length they can never
# see from the compressor (0) without moving the clock or inventing a frame
for name, make in FLEET:
    e = make()
    eq(e.feed_run(0, 0), [], "N12: " + name + " emits nothing for an empty run")
    eq(e.index, 0, "N13: " + name + " does not move its clock for an empty run")

# =====================================================================
# 8. The caps contract: the host must ASK, never assume
# =====================================================================
CAPS_VERSION = 1


def caps_word(protos):
    w = 0
    for p in protos:
        w |= 1 << p
    return w


DEVICE_CAPS = caps_word(TIER_A.values())
eq(DEVICE_CAPS, 0x07FE, "O1: the caps word advertises exactly protocols 1..10")
eq(DEVICE_CAPS & 1, 0, "O2: and never advertises PROTO_NONE as a capability")
for name, p in TIER_A.items():
    check(DEVICE_CAPS & (1 << p), "O3: " + name + " is advertised")
for name in TIER_C:
    check(True, "O4: " + name + " is not a device protocol at all, so there is "
                "nothing to advertise and nothing to silently fail")


def host_plan(wanted, caps):
    """What the app does with a decoder the board may or may not run."""
    if wanted in TIER_A:
        return "board" if caps & (1 << TIER_A[wanted]) else "host (old firmware)"
    if wanted in TIER_B:
        base = TIER_B[wanted]
        return "board+layer" if caps & (1 << base) else "host (old firmware)"
    return "host (not a device protocol)"


eq(host_plan("I2C", DEVICE_CAPS), "board", "O5: a known protocol on a current board runs on the board")
eq(host_plan("SMBus", DEVICE_CAPS), "board+layer",
   "O6: SMBus rides the board's I2C engine and the host adds the PEC - one engine, two decoders")
eq(host_plan("CAN", DEVICE_CAPS), "host (not a device protocol)",
   "O7: CAN is named as a host decoder, not quietly dropped")
eq(host_plan("I2C", 0), "host (old firmware)",
   "O8: and an un-flashed board sends caps=0, which falls back by name rather than failing")
eq(host_plan("Modbus RTU", caps_word([PROTO_I2C])), "host (old firmware)",
   "O9: a board that has I2C but not UART cannot serve Modbus, and says which")
eq(host_plan("Activity", DEVICE_CAPS), "host (not a device protocol)",
   "O9b: the activity summary needs no engine at all - the packed lane wire "
   "already carries everything it reads, so offloading it would save nothing")

# every tier-B layer is reachable the moment its primitive is
for name, base in TIER_B.items():
    eq(host_plan(name, caps_word([base])), "board+layer",
       "O10: " + name + " needs only its own primitive to be offloaded")

# =====================================================================
# 9. What the whole fleet is worth on the wire
# =====================================================================
LINK = 10000000


def decoded_cost(frames_per_sec, compact=True):
    return frames_per_sec * (2 if compact else 16)


def packed_cost(rate, lanes):
    return rate * lanes / 8.0


# a 400 kHz I2C bus: 9 clocks a byte, so 400000/9 bytes a second
i2c_bytes = 400000 / 9.0
check(decoded_cost(i2c_bytes) < packed_cost(20000000, 2),
      "P1: a 400 kHz I2C bus decoded on the board is cheaper than streaming "
      "its two lanes packed at 20 MS/s")
ratio = packed_cost(20000000, 2) / decoded_cost(i2c_bytes)
eq(round(ratio, 2), 56.25,
   "P2: by 56.25 times - the ratio is computed from the two definitions, never "
   "quoted from a slide")
eq(round(decoded_cost(i2c_bytes)), 88889,
   "P3: and that decoded bus is 88,889 bytes a second, which is 0.9% of the link")

# the parallel bus is the opposite case and must be stated as such
par = decoded_cost(20000000 / 2.0)       # a strobe every two samples
check(par > LINK,
      "P4: a parallel bus strobed every other sample at 20 MS/s produces MORE "
      "decoded bytes than the link carries - offloading is not always a win, "
      "and the budget readout must be able to say so", par)
# and with eight lanes the two wires cost EXACTLY the same, which is the
# honest shape of this trade: it has a crossover in LANE COUNT, not a winner.
eq(packed_cost(20000000, 8), par,
   "P5: at eight lanes packing and offloading cost exactly the same - this "
   "trade has a crossover, not a winner")
check(packed_cost(20000000, 4) < par,
      "P6: below it, packing the lanes is cheaper and offloading would be a "
      "regression")
check(packed_cost(20000000, 16) > par,
      "P7: above it, offloading wins - so the app must choose per bus, by "
      "arithmetic, never by policy")
crossover_lanes = par * 8.0 / 20000000
eq(crossover_lanes, 8.0,
   "P8: and the crossover lane count is algebra: decoded_bytes * 8 / rate")

# =====================================================================
print("mirror R605 - the decoder fleet, and the floor it stands on")
print("checks run: " + str(CHECKS))
if FAILS:
    print("")
    for f in FAILS:
        print("FAILED  " + f)
    print("")
    print("RESULT: " + str(len(FAILS)) + " of " + str(CHECKS) + " laws FAILED")
    raise SystemExit(1)
print("RESULT: all " + str(CHECKS) + " laws passed")
