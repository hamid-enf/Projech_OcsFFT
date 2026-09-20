"""The enf SDK test suite.

Every golden value below is MIRRORED from the C# GoldenCorpusTests
(Core/SelfTest/SelfTestCases.cs) — the same fixtures, the same numbers,
so a format change on either side fails loudly. The synthetic-file
tests double as a byte-level writer mirror of the container format.

Run:  python3 sdk/python/test_reader.py
"""

from __future__ import annotations

import json
import os
import struct
import sys
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
CORPUS = os.path.normpath(os.path.join(
    HERE, "..", "..", "OcsFFT_Solution", "src", "OcsFFT.Core",
    "SelfTest", "GoldenCaptures"))

sys.path.insert(0, HERE)

import enf  # noqa: E402
from enf.reader import _fnv1a64_hex  # noqa: E402


def near(a, b, tol=1e-9):
    return abs(a - b) <= tol


class Goldens(unittest.TestCase):
    """The corpus fixtures, mirrored from GoldenCorpusTests."""

    @classmethod
    def setUpClass(cls):
        if not os.path.isdir(CORPUS):
            raise unittest.SkipTest("golden corpus not found at " + CORPUS)

    def test_sine_1khz(self):
        cap = enf.read_capture(os.path.join(CORPUS, "sine_1khz.enfcap"))
        self.assertEqual(cap.sample_rate, 100000.0)
        self.assertEqual(len(cap), 1000)
        self.assertEqual(cap.source_type, "corpus/sine")
        self.assertEqual(cap.samples[0], 0.0)
        self.assertTrue(near(cap.samples[25], 0.7))
        self.assertLess(abs(cap.samples[250]), 1e-12)
        rms = sum(s * s for s in cap.samples) / len(cap)
        self.assertTrue(near(rms ** 0.5, 0.4949747468305832))
        self.assertTrue(near(cap.duration, 0.01))
        # annotations: 2 points (first: "peak" @ 0.0025) + 1 region (0.01..0.015)
        ann = cap.annotations
        self.assertIsNotNone(ann)
        self.assertEqual(len(ann["points"]), 2)
        self.assertEqual(ann["points"][0]["label"], "peak")
        self.assertTrue(abs(ann["points"][0]["t"] - 0.0025) < 1e-12)
        self.assertEqual(len(ann["regions"]), 1)
        self.assertTrue(abs(ann["regions"][0]["start"] - 0.01) < 1e-12)
        self.assertTrue(abs(ann["regions"][0]["end"] - 0.015) < 1e-12)

    def test_square_edges(self):
        cap = enf.read_capture(os.path.join(CORPUS, "square_edges.enfcap"))
        self.assertEqual(cap.sample_rate, 1000000.0)
        self.assertEqual(len(cap), 1000)
        self.assertEqual(cap.samples[0], 1.0)
        self.assertEqual(cap.samples[30], 0.5)
        self.assertEqual(cap.samples[31], 0.0)
        self.assertEqual(cap.samples[90], 0.5)
        self.assertEqual(cap.samples[91], 1.0)

    def test_noisy_ramp(self):
        cap = enf.read_capture(os.path.join(CORPUS, "noisy_ramp.enfcap"))
        self.assertEqual(len(cap), 500)
        self.assertTrue(near(cap.samples[0], 0.0016461517941206694))
        self.assertTrue(near(cap.samples[123], 0.24675953226231173))
        self.assertTrue(near(cap.samples[499], 1.0085006815753876))

    def test_session_min(self):
        s = enf.read_session(os.path.join(CORPUS, "session_min.enfsession"))
        self.assertEqual(s.name, "corpus session")
        self.assertEqual(s.app_tag, "golden-corpus")
        self.assertEqual(len(s.captures), 2)
        first, second = s.captures
        self.assertEqual(first.label, "sine head")
        self.assertEqual(first.sample_rate, 1000.0)
        self.assertEqual(first.trigger_index, 25)
        self.assertEqual(second.label, "steps")
        self.assertEqual(second.trigger_index, -1)
        # payloads bit-faithful
        self.assertEqual(len(first.channels[0]), 100)
        self.assertTrue(near(first.channels[0][25], 0.7))
        self.assertTrue(near(first.channels[0][99], -0.043953363670519906))
        self.assertEqual(second.channels[0], [1.0, second.channels[0][1], 3.0])
        self.assertEqual(second.channels[0][0], 1.0)
        self.assertEqual(second.channels[0][2], 3.0)
        self.assertEqual(len(second.channels[0]), 3)
        # config scalars + the result pass tri-state
        self.assertEqual(len(s.config), 2)
        self.assertEqual(float(s.config["vdiv_ch1"]), 2.5)
        self.assertEqual(s.config["label"], "corpus")
        self.assertEqual(len(s.results), 2)
        self.assertEqual(s.results[0].name, "Vpp")
        self.assertIs(s.results[0].pass_, True)
        self.assertEqual(s.results[1].name, "mean")
        self.assertIsNone(s.results[1].pass_)

    def test_channel_by_name(self):
        s = enf.read_session(os.path.join(CORPUS, "session_min.enfsession"))
        first = s.captures[0]
        self.assertEqual(first.channel(first.channel_names[0]),
                         first.channels[0])


def write_enfcap(samples, sample_rate, schema=1, sample_count=None,
                 checksum=None):
    """The byte-level WRITER mirror of the C# container (test helper)."""
    payload = struct.pack("<%dd" % len(samples), *samples)
    header = {
        "schema_version": schema,
        "sample_rate": sample_rate,
        "sample_count": len(samples) if sample_count is None else sample_count,
        "created_utc": "2026-09-20T12:00:00.0000000Z",
        "source_type": "synthetic",
        "source_params": {},
        "checksum_fn": "fnv1a64",
        "payload_checksum": _fnv1a64_hex(payload) if checksum is None else checksum,
    }
    blob = json.dumps(header).encode("utf-8")
    return b"ENFCAP1" + struct.pack("<i", len(blob)) + blob + payload


class Honesty(unittest.TestCase):
    """Every corruption must raise — never a silent partial read."""

    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)

    def path(self, data):
        target = os.path.join(self.tmp.name, "t.enfcap")
        with open(target, "wb") as handle:
            handle.write(data)
        return target

    def test_round_trip(self):
        cap = enf.read_capture(self.path(write_enfcap([1.0, -2.5, 3.25], 1000.0)))
        self.assertEqual(cap.samples, [1.0, -2.5, 3.25])
        self.assertEqual(cap.sample_rate, 1000.0)

    def test_bad_magic(self):
        with self.assertRaises(enf.EnfFormatError):
            enf.read_capture(self.path(b"ENFXXXX" + b"\x00" * 32))

    def test_damaged_payload(self):
        data = bytearray(write_enfcap([1.0, 2.0, 3.0], 1000.0))
        data[-1] ^= 0x01   # flip one payload byte
        with self.assertRaises(enf.EnfFormatError):
            enf.read_capture(self.path(bytes(data)))

    def test_wrong_schema(self):
        with self.assertRaises(enf.EnfSchemaError):
            enf.read_capture(self.path(write_enfcap([1.0], 1000.0, schema=2)))

    def test_count_mismatch(self):
        with self.assertRaises(enf.EnfFormatError):
            enf.read_capture(self.path(
                write_enfcap([1.0, 2.0], 1000.0, sample_count=3)))

    def test_truncated_payload(self):
        data = write_enfcap([1.0, 2.0, 3.0], 1000.0)
        with self.assertRaises(enf.EnfFormatError):
            enf.read_capture(self.path(data[:-4]))


class OptionalNumpy(unittest.TestCase):
    """numpy helpers — skipped gracefully when numpy is absent."""

    def test_numpy(self):
        try:
            import numpy
        except ImportError:
            self.skipTest("numpy not installed")
        cap = enf.read_capture(os.path.join(CORPUS, "sine_1khz.enfcap"))
        array = cap.numpy()
        self.assertEqual(array.dtype, numpy.float64)
        self.assertTrue(numpy.array_equal(array[:26], numpy.asarray(cap.samples[:26])))
        axis = cap.time_axis()
        self.assertTrue(near(float(axis[25]), 25 / 100000.0))


if __name__ == "__main__":
    unittest.main(verbosity=2)
