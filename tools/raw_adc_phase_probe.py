#!/usr/bin/env python3
"""Bounded, index-aligned phase probe for two sealed ENFRAW1 ADC journals.

Measures the fundamental at a KNOWN input frequency in windows of actual ADC
codes; it does not infer phase from a rendered Scope trace or certify the DAC
pins. A missing/estimated index rejects that window rather than joining it.
Only O(windows * window-samples) work is spent on trigonometry; every archive
block is nevertheless CRC/length/grid checked. Standard library only.
"""
import argparse
from bisect import bisect_left
import math
from pathlib import Path
import struct
import sys
import zlib

MAGIC = b"ENFRAW1\n"


def inspect_windows(path, starts, size, frequency):
    """Return (rate, label, phasors) indexed by shared ADC sample index."""
    accum = {start: [0.0, 0.0, 0.0, 0] for start in starts}
    with open(path, "rb") as file:
        if file.read(8) != MAGIC:
            raise ValueError(f"{path}: not an ENFRAW1 file")
        metadata = file.read(11)
        if len(metadata) != 11:
            raise ValueError(f"{path}: short header")
        resolution, bits, rate, label_len = struct.unpack("<BBdB", metadata)
        label = file.read(label_len)
        check = file.read(4)
        if (not 1 <= label_len <= 64 or len(label) != label_len or len(check) != 4
                or zlib.crc32(metadata + label) != struct.unpack("<I", check)[0]
                or bits not in (8, 16) or not 8 <= resolution <= bits
                or not math.isfinite(rate) or rate <= 0):
            raise ValueError(f"{path}: invalid header")
        next_index = None
        samples = 0
        while True:
            length_bytes = file.read(4)
            if len(length_bytes) != 4:
                raise ValueError(f"{path}: missing seal or truncated block")
            (length,) = struct.unpack("<i", length_bytes)
            if length == -1:
                seal = file.read(8)
                if len(seal) != 8 or struct.unpack("<q", seal)[0] != samples or file.read(1):
                    raise ValueError(f"{path}: invalid seal / trailing bytes")
                break
            if not 13 + bits // 8 <= length <= 13 + 8192 * 2:
                raise ValueError(f"{path}: invalid block size {length}")
            body, crc = file.read(length), file.read(4)
            if len(body) != length or len(crc) != 4 or zlib.crc32(body) != struct.unpack("<I", crc)[0]:
                raise ValueError(f"{path}: truncated / corrupt block")
            index, estimated, count = struct.unpack_from("<qBi", body)
            if (estimated not in (0, 1) or not 1 <= count <= 8192 or index < 0
                    or index + count > 2**63 - 1 or length != 13 + count * (bits // 8)
                    or (next_index is not None and index < next_index)):
                raise ValueError(f"{path}: invalid block grid")
            # Only windows that intersect this block, not every requested
            # second of a potentially multi-hour recording.
            for start in starts[bisect_left(starts, index - size + 1):]:
                if start >= index + count:
                    break
                value = accum[start]
                left = max(index, start)
                right = min(index + count, start + size)
                if right <= left or estimated:
                    continue
                for i in range(left, right):
                    sample = struct.unpack_from("<b" if bits == 8 else "<h",
                                                body, 13 + (i - index) * (bits // 8))[0]
                    angle = -2 * math.pi * frequency * ((i - start) / rate)
                    value[0] += sample * math.cos(angle)
                    value[1] += sample * math.sin(angle)
                    value[2] += sample
                    value[3] += 1
            next_index = index + count
            samples += count
    return rate, label.decode("utf-8", errors="replace"), accum


def wrap(degrees):
    return (degrees + 180) % 360 - 180


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("channel_1", type=Path)
    parser.add_argument("channel_2", type=Path)
    parser.add_argument("--hz", type=float, required=True, help="known analog tone frequency in Hz")
    parser.add_argument("--every", type=float, default=1.0, help="seconds between windows (default: 1)")
    parser.add_argument("--windows", type=int, default=30)
    parser.add_argument("--samples", type=int, default=4096, help="samples per window (default: 4096)")
    args = parser.parse_args()
    if (not math.isfinite(args.hz) or args.hz <= 0 or not math.isfinite(args.every)
            or args.every <= 0 or not 1 <= args.windows <= 10000
            or not 16 <= args.samples <= 8192):
        parser.error("invalid frequency, spacing, window count or size")
    # The header is read once to build the common sample-grid positions.
    with args.channel_1.open("rb") as f:
        header = f.read(18)
    if len(header) < 18 or header[:8] != MAGIC:
        parser.error("channel 1 is not an ENFRAW1 file")
    rate = struct.unpack_from("<d", header, 10)[0]
    if not math.isfinite(rate) or rate <= 0 or args.hz >= rate / 2:
        parser.error("tone must be below the archived Nyquist rate")
    starts = [round(n * args.every * rate) for n in range(args.windows)]
    if len(set(starts)) != len(starts):
        parser.error("windows overlap at this rate / spacing")
    rate1, name1, a = inspect_windows(args.channel_1, starts, args.samples, args.hz)
    rate2, name2, b = inspect_windows(args.channel_2, starts, args.samples, args.hz)
    if rate1 != rate2:
        parser.error("different ADC sample rates: not a shared grid")
    print(f"{name1} vs {name2}: fs={rate1:g} Hz, tone={args.hz:g} Hz; delta = channel 2 minus channel 1")
    print("start-index   time(s)   phase-delta(deg)   amplitude1/code   amplitude2/code")
    # The same DC-leakage projection applies to every window on this grid.
    dc_cos = sum(math.cos(-2 * math.pi * args.hz * j / rate1) for j in range(args.samples))
    dc_sin = sum(math.sin(-2 * math.pi * args.hz * j / rate1) for j in range(args.samples))
    valid = 0
    for start in starts:
        x, y = a[start], b[start]
        if x[3] != args.samples or y[3] != args.samples:
            print(f"{start:11d} {start / rate1:9.3f}   SKIP (gap, estimated index or end)")
            continue
        # The DC term leaks into a non-integer-cycle window; subtract its
        # projection exactly rather than assuming the tone has zero mean.
        def phasor(v):
            real = v[0] - (v[2] / args.samples) * dc_cos
            imag = v[1] - (v[2] / args.samples) * dc_sin
            return math.atan2(imag, real), 2 * math.hypot(real, imag) / args.samples
        p1, amp1 = phasor(x)
        p2, amp2 = phasor(y)
        if min(amp1, amp2) < 1.0:  # signed ADC code, not volts
            print(f"{start:11d} {start / rate1:9.3f}   SKIP (fundamental < 1 ADC code)")
            continue
        print(f"{start:11d} {start / rate1:9.3f} {wrap(math.degrees(p2 - p1)):18.3f} {amp1:17.2f} {amp2:17.2f}")
        valid += 1
    print(f"usable={valid}/{len(starts)}; wrapped phase, not proof of DAC-pin timing or physical ADC completeness")


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError) as exc:
        sys.exit(str(exc))
