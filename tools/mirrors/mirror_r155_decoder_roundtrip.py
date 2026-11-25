#!/usr/bin/env python3
"""R155 mirror — the decoder round trip (build -> decode -> compare).

His plan: the protocols are implemented; they will be bench-tested on the
logic analyzer. Before any wire exists, the two halves we own must agree:
  * the GENERATORS (I2cPattern / SpiPattern / PwmPatterns.UartDuties), and
  * the DECODERS (I2cDecoder / SpiDecoder / UartDecoder),
so a bench mismatch can only be electrical.

This mirror re-implements BOTH sides from the C# sources (line by line)
and asserts the round trips the C# self-test card asserts:
  1. I2C  0x50 W + 0x41 0x42  -> START, 0x50 W, 0x41, 0x42, STOP
  2. UART "ENF" @ 8N1         -> 0x45 'E', 0x4E 'N', 0x46 'F'
  3. SPI  0xA5 0x5A mode 0/0  -> 0xA5, 0x5A
  4. SPI  0x3C mode 1/1       -> 0x3C
The builders and the decoders are transcribed from:
  OcsFFT.Core/Signals/ProtocolPatterns.cs      (I2C / SPI)
  OcsFFT.Core/Signals/PwmPatterns.cs           (UartDuties)
  OcsFFT.Core/Signals/Decoders/I2cDecoder.cs   (the R105 walk)
  OcsFFT.Core/Signals/Decoders/SpiDecoder.cs   (the edge walk)
  OcsFFT.Core/Signals/Decoders/UartDecoder.cs  (the centre-of-bit walk)
"""
import sys

passed = 0
failed = 0


def law(n, title, ok, why=""):
    global passed, failed
    if ok:
        passed += 1
        print("PASS  %s" % title)
    else:
        failed += 1
        print("FAIL  %s%s" % (title, ("  [" + why + "]") if why else ""))


# ----------------------------------------------------------------- builders
def i2c_words(address_byte, data, spb):
    words = []

    def emit(scl, sda, n=spb):
        for _ in range(n):
            words.append((scl & 1) | ((sda & 1) << 1))

    emit(1, 1, spb)                    # lead idle (SDA/SCL high)
    emit(1, 0, spb)                    # START: SDA falls while SCL high
    for byte in [address_byte] + list(data):
        for b in range(7, -1, -1):
            bit = (byte >> b) & 1
            emit(0, bit)               # clock low: set
            emit(1, bit)               # clock high: stable
        emit(0, 0)                     # ACK slot, driven low
        emit(1, 0)
    emit(1, 0, spb)                    # STOP setup
    emit(1, 1, spb)                    # STOP: SDA rises while SCL high
    emit(1, 1, spb)                    # trail idle
    return words


def spi_words(data, spb, cpol, cpha):
    idle = 1 if cpol == 1 else 0
    active = 0 if idle == 1 else 1
    words = []

    def emit(sclk, mosi, cs, n=spb):
        for _ in range(n):
            words.append((sclk & 1) | ((mosi & 1) << 1) | ((cs & 1) << 2))

    emit(idle, 0, 1)                   # idle lead
    emit(idle, 0, 0)                   # CS falls
    for byte in data:
        for b in range(7, -1, -1):
            bit = (byte >> b) & 1
            if cpha == 0:
                emit(idle, bit, 0)
                emit(active, bit, 0)
            else:
                emit(active, bit, 0)
                emit(idle, bit, 0)
    emit(idle, 0, 0)
    emit(idle, 0, 1)                   # CS rises
    return words


def uart_words(text):
    """PwmPatterns.UartDuties with idle=1 (TTL, idle high), 8N1 LSB first."""
    levels = [1]
    for ch in text:
        value = ord(ch)
        levels.append(0)                                  # start
        for b in range(8):
            levels.append((value >> b) & 1)               # LSB first
        levels.append(1)                                  # stop
        levels.append(1)                                  # one idle bit
    return levels


# ----------------------------------------------------------------- decoders
def i2c_walk(words):
    """The R105 I2C walk (condition margin + the centre law)."""
    scl = [(w >> 0) & 1 for w in words]
    sda = [(w >> 1) & 1 for w in words]
    n = len(scl)
    rows = []
    in_tx = False
    first_byte = False
    bits = 0
    value = 0
    i = 1
    while i < n:
        high = scl[i - 1] == 1 and scl[i] == 1
        falls = sda[i - 1] == 1 and sda[i] == 0
        rises = sda[i - 1] == 0 and sda[i] == 1
        scl_rise = scl[i - 1] == 0 and scl[i] == 1
        paused = high and ((i >= 2 and scl[i - 2] == 1)
                           or (i + 2 < n and scl[i + 1] == 1 and scl[i + 2] == 1))
        if paused and high and falls:
            rows.append(("i2c-start" if not in_tx else "i2c-restart",
                         "START" if not in_tx else "RESTART"))
            in_tx, first_byte, bits, value = True, True, 0, 0
            i += 1
            continue
        if paused and high and rises:
            rows.append(("i2c-stop", "STOP"))
            in_tx, bits, value = False, 0, 0
            i += 1
            continue
        if in_tx and scl_rise:
            j = i
            while j + 1 < n and scl[j + 1] == 1:
                j += 1
            bit = sda[i + (j - i) // 2]
            if bits == 8:
                if first_byte:
                    rows.append(("i2c-addr", "0x%02X %s" % (value >> 1, "R" if value & 1 else "W")))
                else:
                    rows.append(("i2c-data", "0x%02X" % value))
                first_byte, bits, value = False, 0, 0
            else:
                value = (value << 1) | bit
                bits += 1
        i += 1
    return rows


def spi_walk(words, cpol, cpha, word_bits=8):
    sclk = [(w >> 0) & 1 for w in words]
    mosi = [(w >> 1) & 1 for w in words]
    cs = [(w >> 2) & 1 for w in words]
    rows = []
    value = 0
    bits = 0
    for i in range(1, len(words)):
        if cs[i] == 1:
            value, bits = 0, 0
            continue
        edge = (sclk[i - 1] == 0 and sclk[i] == 1) if cpha == 0 \
            else (sclk[i - 1] == 1 and sclk[i] == 0)
        if not edge:
            continue
        value = (value << 1) | mosi[i]
        bits += 1
        if bits == word_bits:
            rows.append("0x%0*X" % ((word_bits + 3) // 4, value))
            value, bits = 0, 0
    return rows


def uart_walk(levels, spb):
    n = len(levels)
    rows = []
    i = 1
    while i < n:
        if levels[i - 1] == 1 and levels[i] == 0:      # start candidate
            d = int(spb // 4)

            def centre(idx):
                votes = [levels[idx]]
                if idx - d >= 0:
                    votes.append(levels[idx - d])
                if idx + d < n:
                    votes.append(levels[idx + d])
                ones = sum(votes)
                if ones * 2 > len(votes):
                    return 1
                if ones * 2 < len(votes):
                    return 0
                return levels[idx]

            ok = True
            value = 0
            for b in range(8):
                at = int(i + spb * (b + 1.5))
                if at >= n:
                    ok = False
                    break
                value |= centre(at) << b
            stop_at = int(i + spb * 9.5)
            if not ok or stop_at >= n or centre(stop_at) != 1:
                i += 1
                continue
            rows.append("0x%02X" % value)
            i = int(i + spb * 10)
            continue
        i += 1
    return rows


# ----------------------------------------------------------------- the laws
print("R155 — the decoder round trip (build -> decode -> compare)\n")

# 1. I2C
w = i2c_words(0x50 << 1, [0x41, 0x42], 4)
rows = i2c_walk(w)
kinds = [k for k, _ in rows]
texts = [t for _, t in rows]
law(1, "I2C: the builder's frame opens with START and closes with STOP",
    kinds[0] == "i2c-start" and kinds[-1] == "i2c-stop", str(kinds))
law(2, "I2C: the address byte decodes as 0x50 W (7-bit address + R/W bit)",
    "0x50 W" in texts, str(texts))
law(3, "I2C: both data bytes come back in order (0x41, 0x42)",
    texts[2:4] == ["0x41", "0x42"], str(texts))
law(4, "I2C: the ACK slots ride the wire as a 9th clock per byte",
    len(w) == 4 * (18 * 3 + 5), "len=%d" % len(w))
law(5, "I2C: 0x50 R flips the LSB of the address byte",
    "0x50 R" in [t for _, t in i2c_walk(i2c_words((0x50 << 1) | 1, [0x01], 4))])

# 2. UART
# the table is ONE entry per bit; the capture runs at baud*spb, so each
# bit is expanded to spb samples (the R155 harness bug this mirror caught:
# a 1-sample-per-bit stream decoded at spb=4 is a compressed, wrong frame).
SPB = 4
levels = uart_words("ENF")
law(6, "UART: idle high, then start(0)+8 data LSB-first+stop(1) per character",
    levels[0] == 1 and levels[1] == 0 and len(levels) == 1 + 3 * 11, str(len(levels)))
expanded = []
for level in levels:
    expanded.extend([level] * SPB)
got = uart_walk(expanded, SPB)
law(7, "UART: 'ENF' decodes back as 0x45 0x4E 0x46",
    got == ["0x45", "0x4E", "0x46"], str(got))

# 3. SPI mode 0/0
sp = spi_walk(spi_words([0xA5, 0x5A], 4, 0, 0), 0, 0)
law(8, "SPI 0/0: the burst decodes as 0xA5 0x5A (MSB first, sampled on the rising edge)",
    sp == ["0xA5", "0x5A"], str(sp))
law(9, "SPI 0/0: the frame is spb*(16*bytes+4) words (CS framing included)",
    len(spi_words([0xA5, 0x5A], 4, 0, 0)) == 4 * (16 * 2 + 4))

# 4. SPI mode 1/1 (CPOL=1 CPHA=1 — sampled on the falling edge)
sp11 = spi_walk(spi_words([0x3C], 4, 1, 1), 1, 1)
law(10, "SPI 1/1: the same builder serves CPOL=1/CPHA=1 (0x3C reads back)",
    sp11 == ["0x3C"], str(sp11))

# 4b. R156: a longer frame at a second baud (the centre law must not depend
#     on one lucky sampling rate)
levels2 = []
for level in uart_words("OcsFFT"):
    levels2.extend([level] * 6)
got2 = uart_walk(levels2, 6)
law(12, "UART: 'OcsFFT' at 9600 with 6 samples per bit reads back in order",
    got2 == ["0x%02X" % ord(c) for c in "OcsFFT"], str(got2))

# 4c. the READ direction (his bench will ask for it)
rows_r = i2c_walk(i2c_words((0x50 << 1) | 1, [0x01], 4))
law(13, "I2C: a READ transaction decodes as 0x50 R + the byte (the LSB flip)",
    "0x50 R" in [t for _, t in rows_r] and "0x01" in [t for _, t in rows_r],
    str([t for _, t in rows_r]))

# 5. the payload ceilings the panel shows
def max_payload(bus, spb, bits=8):
    unit = {"i2c": 18 * spb, "spi": 16 * spb, "i2s": bits * 2 * spb}[bus]
    units = 4096 // unit
    return units * 2 if bus == "i2s" else units


law(11, "R155: the payload ceiling is computed from the 4096-point table (I2C 56, SPI 64)",
    max_payload("i2c", 4) == 56 and max_payload("spi", 4) == 64,
    "i2c=%d spi=%d" % (max_payload("i2c", 4), max_payload("spi", 4)))

print("\n%d passed, %d failed" % (passed, failed))
sys.exit(0 if failed == 0 else 1)
