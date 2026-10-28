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


class AnalogGapMetadata(unittest.TestCase):
    """Schema-1 loss declarations are validated, preserved raw and exposed typed."""

    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.target = os.path.join(self.tmp.name, "gaps.enfcap")

    def path_with_source(self, source, header_extra=None):
        raw = write_enfcap([0.0] * 8, 1000.0)
        length = struct.unpack_from("<i", raw, 7)[0]
        header = json.loads(raw[11:11 + length])
        header["source_params"] = source
        if header_extra is not None:
            header.update(header_extra)
        blob = json.dumps(header).encode("utf-8")
        with open(self.target, "wb") as handle:
            handle.write(b"ENFCAP1" + struct.pack("<i", len(blob)) + blob + raw[11 + length:])
        return self.target

    def test_valid_and_legacy_metadata_remain_available(self):
        cases = [
            (None, {}),
            ({"gaps": None, "gaps_total_missing": 0, "gaps_truncated": False},
             {"gaps": None, "gaps_total_missing": 0, "gaps_truncated": False}),
            ({"gaps": [[0, 1], [2, 3], [2, 1], [8, 2]], "gaps_total_missing": "7"},
             {"gaps": [[0, 1], [2, 3], [2, 1], [8, 2]], "gaps_total_missing": "7"}),
            ({"gaps": [], "gaps_total_missing": 5, "gaps_truncated": True},
             {"gaps": [], "gaps_total_missing": 5, "gaps_truncated": True}),
        ]
        for source, expected in cases:
            with self.subTest(source=source):
                path = self.path_with_source(source)
                self.assertEqual(enf.read_capture(path).source_params, expected)
                self.assertEqual(enf.read_unified(path).source_params, expected)

    def test_typed_v1_metadata_and_interrupted_prefix(self):
        source = {"gaps": [[0, 1], [2, 3], [8, 2]], "gaps_total_missing": 6}
        for flag in (True, "true", 1):
            with self.subTest(flag=flag):
                path = self.path_with_source(source, {"interrupted": flag})
                capture = enf.read_capture(path)
                unified = enf.read_unified(path)
                self.assertEqual(capture.gaps, ((0, 1), (2, 3), (8, 2)))
                self.assertEqual(capture.gaps_total_missing, 6)
                self.assertFalse(capture.gaps_truncated)
                self.assertTrue(capture.interrupted)
                self.assertEqual(unified.v1_gaps, capture.gaps)
                self.assertEqual(unified.v1_gaps_total_missing, 6)
                self.assertFalse(unified.v1_gaps_truncated)
                self.assertTrue(unified.interrupted)
                # Both time APIs remain on the retained grid, not wall time.
                self.assertEqual(capture.duration, 8 / 1000.0)
        for flag in (None, "maybe", 2, 0.0, 1.0):
            with self.subTest(invalid_flag=flag):
                path = self.path_with_source({}, {"interrupted": flag})
                for reader in (enf.read_capture, enf.read_unified):
                    with self.assertRaises(enf.EnfFormatError):
                        reader(path)

    def test_cli_warns_about_v1_gaps_and_interruption(self):
        import contextlib
        import io
        from enf.__main__ import describe
        path = self.path_with_source({"gaps": [[2, 3]], "gaps_total_missing": 3},
                                     {"interrupted": True})
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            self.assertEqual(describe(path), 0)
        text = out.getvalue()
        self.assertIn("interrupted", text)
        self.assertIn("retained samples", text)
        self.assertIn("header not covered", text)

    def test_inconsistent_metadata_is_refused_with_valid_payload_hash(self):
        limit = 2 ** 63 - 1
        cases = {
            "orphan total": {"gaps_total_missing": 5},
            "null list with total": {"gaps": None, "gaps_total_missing": 5},
            "orphan truncation": {"gaps_truncated": True},
            "ambiguous truncation": {"gaps": [], "gaps_truncated": "maybe"},
            "null flag": {"gaps_truncated": None},
            "non-object parameters": [1, 2],
            "non-list ledger": {"gaps": {}},
            "fractional index": {"gaps": [[1.5, 1]], "gaps_total_missing": 1},
            "floating integer index": {"gaps": [[1.0, 1]], "gaps_total_missing": 1},
            "fractional missing": {"gaps": [[1, 1.5]], "gaps_total_missing": 1},
            "floating integer total": {"gaps": [[1, 1]], "gaps_total_missing": 1.0},
            "floating false flag": {"gaps": [], "gaps_truncated": 0.0},
            "outside grid": {"gaps": [[9, 1]], "gaps_total_missing": 1},
            "descending": {"gaps": [[3, 1], [2, 1]], "gaps_total_missing": 2},
            "missing total": {"gaps": [[1, 1]]},
            "boolean total": {"gaps": [], "gaps_total_missing": False},
            "fractional total": {"gaps": [[1, 1]], "gaps_total_missing": 1.5},
            "unparseable total": {"gaps": [], "gaps_total_missing": "bad"},
            "truncated below sum": {"gaps": [[1, 2]], "gaps_total_missing": 1,
                                    "gaps_truncated": "true"},
            "overflow": {"gaps": [[1, limit], [1, limit], [2, 2]],
                         "gaps_total_missing": 0},
        }
        for name, source in cases.items():
            with self.subTest(name=name):
                path = self.path_with_source(source)
                for reader in (enf.read_capture, enf.read_unified):
                    with self.assertRaises(enf.EnfFormatError, msg=name + " / " + reader.__name__):
                        reader(path)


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


def write_unified_enfcap(analog_specs, digital_specs, events=None,
                         schema=2, checksum=None, extra_tail=b""):
    """Byte-level writer mirror of Core/Capture/CaptureFile.Unified.cs (schema 2)."""
    payload_parts = []
    analog_hdr = []
    for spec in analog_specs:
        samples = spec["samples"]
        payload_parts.append(struct.pack("<%dd" % len(samples), *samples))
        analog_hdr.append({
            "name": spec["name"],
            "sample_rate": spec["sample_rate"],
            "sample_count": spec.get("sample_count", len(samples)),
            "probe_scale": spec.get("probe_scale", 1.0),
            "unit": spec.get("unit", "V"),
        })
    digital_hdr = []
    for spec in digital_specs:
        words = spec["words"]
        payload_parts.append(struct.pack("<%dI" % len(words), *words))
        entry = {
            "name": spec["name"],
            "lane_count": spec["lane_count"],
            "sample_rate": spec["sample_rate"],
            "sample_count": spec.get("sample_count", len(words)),
        }
        if schema == 3:
            entry["segment_count"] = spec.get("segment_count", len(spec.get("segment_starts", [])))
        digital_hdr.append(entry)
    if schema == 3:
        for spec in digital_specs:
            starts = spec.get("segment_starts", [])
            payload_parts.append(struct.pack("<%dI" % len(starts), *starts))
    payload = b"".join(payload_parts) + extra_tail
    header = {
        "schema_version": schema,
        "created_utc": "2026-10-24T12:00:00.0000000Z",
        "source_type": "stm32h743/mso",
        "source_params": {"board": "STM32H743IIT6"},
        "analog": analog_hdr,
        "digital": digital_hdr,
        "events": events or [],
        "trigger": "CH1 rising @ 1.65V",
        "notes": "R178 Python SDK v2 test",
        "checksum_fn": "fnv1a64",
        "payload_checksum": _fnv1a64_hex(payload) if checksum is None else checksum,
    }
    blob = json.dumps(header).encode("utf-8")
    return b"ENFCAP1" + struct.pack("<i", len(blob)) + blob + payload


class UnifiedV2Tests(unittest.TestCase):
    """R178 — Schema 2 (.enfcap v2) multi-channel analog + 13-lane digital parity."""

    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)

    def path(self, data, name="u.enfcap"):
        target = os.path.join(self.tmp.name, name)
        with open(target, "wb") as handle:
            handle.write(data)
        return target

    def test_v2_mixed_signal_odd_word_count(self):
        # 3 uint32 words = 12 bytes (NOT divisible by 8 — proves v2 bypasses v1's %8 rule)
        raw = write_unified_enfcap(
            analog_specs=[
                {"name": "CH1", "sample_rate": 100000.0, "samples": [0.1, 0.2, 0.3, 0.4], "probe_scale": 10.0, "unit": "V"},
                {"name": "CH2", "sample_rate": 100000.0, "samples": [-1.0, 0.0, 1.0, 0.0]},
            ],
            digital_specs=[
                {"name": "LA_H7", "lane_count": 13, "sample_rate": 1000000.0, "words": [0x0001, 0x0080, 0x1FFF]},
            ],
            events=[
                {"t": 0.00001, "kind": "trigger", "source": "scope", "label": "edge", "channel": 0, "lane": -1},
                {"t": 0.00002, "end": 0.00005, "kind": "decode", "source": "spi", "label": "0xA5", "channel": -1, "lane": 7},
            ],
        )
        uni = enf.read_unified(self.path(raw))
        self.assertEqual(uni.schema_version, 2)
        self.assertEqual(len(uni.analog), 2)
        self.assertEqual(len(uni.digital), 1)
        ch1 = uni.channel("CH1")
        self.assertEqual(ch1.probe_scale, 10.0)
        self.assertTrue(near(ch1.scaled_samples()[3], 4.0))
        la = uni.group("LA_H7")
        self.assertEqual(la.lane_count, 13)
        self.assertEqual(la.level(0, 0), 1)
        self.assertEqual(la.level(7, 1), 1)
        self.assertEqual(la.level(12, 2), 1)
        self.assertEqual(la.lane_bits(0), [1, 0, 1])
        self.assertEqual(len(uni.events), 2)
        self.assertFalse(uni.events[0].is_span)
        self.assertTrue(uni.events[1].is_span)
        self.assertEqual(len(uni.events_between(0.000015, 0.00003)), 1)

    def test_v1_transparent_upgrade(self):
        uni = enf.read_unified(os.path.join(CORPUS, "sine_1khz.enfcap"))
        self.assertEqual(uni.schema_version, 1)
        self.assertEqual(len(uni.analog), 1)
        self.assertEqual(uni.channel("CH1").sample_rate, 100000.0)
        self.assertEqual(len(uni.digital), 0)

    def test_v2_duplicate_name_rejected(self):
        raw = write_unified_enfcap(
            analog_specs=[{"name": "DUP", "sample_rate": 1000.0, "samples": [1.0, 2.0]}],
            digital_specs=[{"name": "DUP", "lane_count": 8, "sample_rate": 1000.0, "words": [1, 2]}],
        )
        with self.assertRaises(enf.EnfFormatError):
            enf.read_unified(self.path(raw))

    def test_v2_bad_lane_count_rejected(self):
        raw = write_unified_enfcap(
            analog_specs=[],
            digital_specs=[{"name": "LA", "lane_count": 33, "sample_rate": 1000.0, "words": [1]}],
        )
        with self.assertRaises(enf.EnfFormatError):
            enf.read_unified(self.path(raw))

    def test_v2_payload_mismatch_rejected(self):
        raw = write_unified_enfcap(
            analog_specs=[{"name": "CH1", "sample_rate": 1000.0, "samples": [1.0, 2.0]}],
            digital_specs=[],
            extra_tail=b"\x00\x00\x00\x00",
        )
        with self.assertRaises(enf.EnfFormatError):
            enf.read_unified(self.path(raw))

    def test_v2_bad_span_event_rejected(self):
        raw = write_unified_enfcap(
            analog_specs=[{"name": "CH1", "sample_rate": 1000.0, "samples": [1.0, 2.0]}],
            digital_specs=[],
            events=[{"t": 0.5, "end": 0.2, "kind": "decode", "label": "inverted"}],
        )
        with self.assertRaises(enf.EnfFormatError):
            enf.read_unified(self.path(raw))

    def test_future_schema_rejected(self):
        raw = write_unified_enfcap(
            analog_specs=[{"name": "CH1", "sample_rate": 1000.0, "samples": [1.0]}],
            digital_specs=[],
            schema=4,
        )
        with self.assertRaises(enf.EnfSchemaError):
            enf.read_unified(self.path(raw))

    def test_v3_segmented_groups_round_trip(self):
        raw = write_unified_enfcap(
            analog_specs=[{"name": "CH1", "sample_rate": 2.0, "samples": [0.5, 1.0]}],
            digital_specs=[
                {"name": "LA1", "lane_count": 2, "sample_rate": 10.0,
                 "words": [0, 1, 2, 3, 0, 1], "segment_starts": [2, 5]},
                {"name": "LA2", "lane_count": 1, "sample_rate": 20.0,
                 "words": [0, 1, 0], "segment_starts": [1]},
                {"name": "LA3", "lane_count": 1, "sample_rate": 30.0,
                 "words": [1, 0], "segment_starts": []},
            ], schema=3)
        cap = enf.read_unified(self.path(raw))
        self.assertEqual(cap.schema_version, 3)
        self.assertEqual(cap.group("LA1").segment_starts, [2, 5])
        self.assertEqual(cap.group("LA2").segment_starts, [1])
        self.assertEqual(cap.group("LA2").words, [0, 1, 0])
        self.assertEqual(cap.group("LA3").segment_starts, [])
        self.assertEqual(cap.group("LA3").words, [1, 0])

    def test_v3_rejects_missing_and_mistyped_counts_in_header(self):
        original = write_unified_enfcap(
            analog_specs=[], digital_specs=[{"name": "LA", "lane_count": 1,
                "sample_rate": 10.0, "words": [0, 1, 0], "segment_starts": [1]}], schema=3)
        magic_length = len(b"ENFCAP1")
        header_length = struct.unpack_from("<I", original, magic_length)[0]
        header_start = magic_length + 4
        payload = original[header_start + header_length:]
        for key, value in [("segment_count", None), ("segment_count", True),
                           ("segment_count", 1.5), ("segment_count", "1"),
                           ("segment_count", -1), ("segment_count", 3),
                           ("sample_count", None), ("sample_count", True),
                           ("sample_count", 3.0), ("sample_count", "3")]:
            header = json.loads(original[header_start:header_start + header_length])
            entry = header["digital"][0]
            if value is None:
                del entry[key]
            else:
                entry[key] = value
            encoded = json.dumps(header, separators=(",", ":")).encode("utf-8")
            modified = original[:magic_length] + struct.pack("<I", len(encoded)) + encoded + payload
            with self.subTest(key=key, value=value):
                with self.assertRaises(enf.EnfFormatError):
                    enf.read_unified(self.path(modified))

    def test_v3_rejects_invalid_seams_and_count(self):
        for starts, declared in [([0], 1), ([3], 1), ([2, 1], 2), ([1, 1], 2), ([1], 2)]:
            raw = write_unified_enfcap(
                analog_specs=[], digital_specs=[{"name": "LA", "lane_count": 1,
                    "sample_rate": 1.0, "words": [0, 1, 0],
                    "segment_starts": starts, "segment_count": declared}], schema=3)
            with self.subTest(starts=starts, declared=declared):
                with self.assertRaises(enf.EnfFormatError):
                    enf.read_unified(self.path(raw))

    def test_v3_seam_bytes_are_checksum_protected(self):
        raw = bytearray(write_unified_enfcap(
            analog_specs=[], digital_specs=[{"name": "LA", "lane_count": 1,
                "sample_rate": 10.0, "words": [0, 1, 0], "segment_starts": [1]}], schema=3))
        raw[-1] ^= 1
        with self.assertRaises(enf.EnfFormatError):
            enf.read_unified(self.path(raw))

    def test_cli_warns_that_gap_duration_is_unknown(self):
        import contextlib
        import io
        from enf import __main__ as cli
        p = self.path(write_unified_enfcap(
            analog_specs=[], digital_specs=[{"name": "LA", "lane_count": 1,
                "sample_rate": 10.0, "words": [0, 1, 0], "segment_starts": [1]}], schema=3))
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            self.assertEqual(cli.main([p]), 0)
        self.assertIn("1 gap boundary", out.getvalue())
        self.assertIn("missing time at gaps is unknown", out.getvalue())

    def test_cli_describes_v2(self):
        from enf import __main__ as cli
        p = self.path(write_unified_enfcap(
            analog_specs=[{"name": "CH1", "sample_rate": 50000.0, "samples": [0.0, 1.0]}],
            digital_specs=[{"name": "LA", "lane_count": 13, "sample_rate": 1000000.0, "words": [0x1FFF]}],
        ))
        rc = cli.main([p])
        self.assertEqual(rc, 0)
        unified = enf.read_unified(p)
        self.assertIsNone(unified.v1_gaps)
        self.assertIsNone(unified.v1_gaps_total_missing)
        self.assertIsNone(unified.v1_gaps_truncated)
        self.assertIsNone(unified.interrupted)


if __name__ == "__main__":
    unittest.main(verbosity=2)
