#!/usr/bin/env python3
"""Standard-library regression checks for raw_adc_phase_probe.py."""
import math
from pathlib import Path
import struct
import tempfile
import unittest
import zlib

import raw_adc_phase_probe as probe


def journal(path, values, estimated=False, first=0):
    metadata = struct.pack("<BBdB", 8, 8, 1_000_000.0, 3) + b"CH1"
    body = struct.pack("<qBi", first, int(estimated), len(values)) + bytes(v & 255 for v in values)
    with open(path, "wb") as f:
        f.write(probe.MAGIC + metadata + struct.pack("<I", zlib.crc32(metadata)))
        f.write(struct.pack("<i", len(body)) + body + struct.pack("<I", zlib.crc32(body)))
        f.write(struct.pack("<iq", -1, len(values)))


class PhaseProbeTest(unittest.TestCase):
    def test_real_index_phase_and_rejected_estimate(self):
        with tempfile.TemporaryDirectory() as d:
            a, b = Path(d) / "a.enfraw", Path(d) / "b.enfraw"
            samples = 2000
            journal(a, [round(90 * math.sin(2 * math.pi * 100_000 * j / 1_000_000))
                        for j in range(samples)])
            journal(b, [round(90 * math.sin(2 * math.pi * 100_000 * j / 1_000_000 + math.pi / 3))
                        for j in range(samples)])
            _, _, x = probe.inspect_windows(a, [100], 1000, 100_000)
            _, _, y = probe.inspect_windows(b, [100], 1000, 100_000)
            delta = probe.wrap(math.degrees(math.atan2(y[100][1], y[100][0])
                                                 - math.atan2(x[100][1], x[100][0])))
            self.assertAlmostEqual(delta, 60, delta=1)
            journal(b, [1] * samples, estimated=True)
            _, _, rejected = probe.inspect_windows(b, [100], 1000, 100_000)
            self.assertEqual(rejected[100][3], 0)

    def test_crc_refusal_and_gap(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "bad.enfraw"
            journal(p, [10] * 100, first=50)
            _, _, windows = probe.inspect_windows(p, [0, 50], 100, 100_000)
            self.assertEqual(windows[0][3], 50)
            self.assertEqual(windows[50][3], 100)
            data = bytearray(p.read_bytes())
            data[-17] ^= 0x01  # flip a body byte without recomputing its CRC
            p.write_bytes(data)
            with self.assertRaises(ValueError):
                probe.inspect_windows(p, [50], 100, 100_000)


if __name__ == "__main__":
    unittest.main()
