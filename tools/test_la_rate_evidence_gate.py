#!/usr/bin/env python3
"""Synthetic negative/positive CONTRACT tests, never board measurements."""
import copy
import unittest
from la_rate_evidence_gate import validate, TIMER_HZ, SAFE_RING_SAMPLES


def synthetic_report():
    rate = TIMER_HZ / 8
    base = dict(lane_count=1, actual_rate_hz=rate, duration_s=.1,
                expected_samples=int(rate / 10), received_samples=int(rate / 10),
                expected_edges=1, received_edges=1, dropped_samples=0,
                dma_errors=0, max_reader_latency_us=100,
                measured_wire_bytes_per_second=4_000_000)
    return dict(board_id="SYNTHETIC TEST ONLY", firmware_revision="SYNTHETIC",
                reference_instrument="SYNTHETIC", timer_divisor=8,
                scenarios=[dict(base, name="quiet"),
                           dict(base, name="dense", expected_edges=int(rate / 10),
                                received_edges=int(rate / 10)),
                           dict(base, name="interference")])


class RateGateContract(unittest.TestCase):
    def test_no_evidence_fails_closed(self):
        self.assertTrue(validate({}))

    def test_synthetic_shape_only(self):
        self.assertEqual(validate(synthetic_report()), [])

    def test_new_dividers_are_reviewable_but_above_cap_is_not(self):
        report = synthetic_report()
        report["timer_divisor"] = 7
        rate = TIMER_HZ / 7
        for row in report["scenarios"]:
            row["actual_rate_hz"] = rate
            row["expected_samples"] = row["received_samples"] = int(rate * row["duration_s"])
        report["scenarios"][1]["expected_edges"] = int(rate * .1)
        report["scenarios"][1]["received_edges"] = int(rate * .1)
        self.assertEqual(validate(report), [])  # synthetic shape, NOT board approval
        report["timer_divisor"] = 6
        rate = TIMER_HZ / 6
        for row in report["scenarios"]:
            row["actual_rate_hz"] = rate
            row["expected_samples"] = row["received_samples"] = int(rate * row["duration_s"])
        report["scenarios"][1]["expected_edges"] = int(rate * .1)
        report["scenarios"][1]["received_edges"] = int(rate * .1)
        self.assertEqual(validate(report), [])  # synthetic shape, NOT board approval
        report["timer_divisor"] = 5
        self.assertTrue(validate(report))

    def test_missing_workload_and_separate_width(self):
        report = synthetic_report()
        report["scenarios"][2]["name"] = "quiet"
        report["scenarios"][1]["lane_count"] = 7
        self.assertGreaterEqual(len(validate(report)), 2)

    def test_loss_and_timing_and_link_do_not_pass(self):
        for key, value in (("dropped_samples", 1), ("received_edges", 0),
                           ("dma_errors", 1), ("max_reader_latency_us",
                                               SAFE_RING_SAMPLES * 1e6 / (TIMER_HZ / 8)),
                           ("measured_wire_bytes_per_second", 11_000_000)):
            with self.subTest(key=key):
                report = synthetic_report()
                report["scenarios"][1][key] = value
                self.assertTrue(validate(report))

    def test_timer_only_does_not_pass(self):
        report = copy.deepcopy(synthetic_report())
        report["scenarios"] = []
        self.assertTrue(validate(report))


if __name__ == "__main__":
    unittest.main()
